using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

public static class TaskCloud
{
	private sealed class PendingUpload
	{
		public string TaskId { get; set; } = "";

		public string EntryId { get; set; } = "";

		public string Path { get; set; } = "";
	}

	private static string? _api;

	private static string? _serial;

	private static string? _fp;

	private static string? _dir;

	private static byte[]? _key;

	private static byte[]? _keyOld;

	private static Timer? _timer;

	private static int _busy;

	private static DateTime _nextPull = DateTime.MinValue;

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(10L)
	};

	private const int Chunk = 1048576;

	private static readonly List<PendingUpload> _uploads = new List<PendingUpload>();

	private static readonly object UpLock = new object();

	public static DateTime LastPushUtc { get; private set; }

	public static DateTime LastPullUtc { get; private set; }

	public static string Status { get; private set; } = "";

	public static bool Enabled => _api != null;

	private static string UploadsPath => Path.Combine(_dir ?? Path.GetTempPath(), "task_uploads.json");

	public static event Action? StatusChanged;

	public static void Configure(string serial, string? dir = null)
	{
		_serial = ShopSerial.Canon(serial);
		_key = SHA256.HashData(Encoding.UTF8.GetBytes("SunderAI-tasks|" + _serial));
		string text = (serial ?? "").Trim();
		_keyOld = (string.Equals(text, _serial, StringComparison.Ordinal) ? null : SHA256.HashData(Encoding.UTF8.GetBytes("SunderAI-tasks|" + text)));
		if (dir != null)
		{
			_dir = dir;
		}
	}

	public static void Start(string apiBase, string serial, string fingerprint, string dir)
	{
		Configure(serial, dir);
		_api = apiBase.TrimEnd('/') + "/tasks_sync.php";
		_fp = fingerprint;
		_nextPull = DateTime.UtcNow;
		LoadUploads();
		if (_timer == null)
		{
			_timer = new Timer((object? _) =>
			{
				Tick();
			}, null, 5000, 10000);
		}
	}

	public static void Stop()
	{
		try
		{
			_timer?.Dispose();
		}
		catch
		{
		}
		_timer = null;
	}

	public static void PullNow()
	{
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			if (Interlocked.Exchange(ref _busy, 1) == 1)
			{
				return;
			}
			try
			{
				Pull();
			}
			finally
			{
				Interlocked.Exchange(ref _busy, 0);
			}
		});
	}

	internal static bool RunUploadsBlocking()
	{
		RunUploads();
		lock (UpLock)
		{
			return _uploads.Count == 0;
		}
	}

	internal static bool PullBlocking()
	{
		return Pull();
	}

	public static bool PushNow()
	{
		List<TaskItem> list = TaskStore.TakeDirty();
		if (list.Count == 0)
		{
			return true;
		}
		if (Push(list))
		{
			return true;
		}
		TaskStore.MarkDirty(list);
		return false;
	}

	private static void Tick()
	{
		if (_api == null || Interlocked.Exchange(ref _busy, 1) == 1)
		{
			return;
		}
		try
		{
			if (DateTime.UtcNow >= _nextPull)
			{
				_nextPull = DateTime.UtcNow.AddMinutes(Pull() ? 30 : 2);
			}
			RunUploads();
			PushNow();
		}
		catch
		{
		}
		finally
		{
			Interlocked.Exchange(ref _busy, 0);
		}
	}

	private static JsonDocument? Call(object body)
	{
		if (_api == null)
		{
			return null;
		}
		try
		{
			using StringContent content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
			using HttpResponseMessage httpResponseMessage = Http.PostAsync(_api, content).GetAwaiter().GetResult();
			return JsonDocument.Parse(httpResponseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult());
		}
		catch
		{
			return null;
		}
	}

	private static bool Ok(JsonDocument? d)
	{
		if (d != null && d.RootElement.TryGetProperty("ok", out var value))
		{
			return value.GetBoolean();
		}
		return false;
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private static string Utc(DateTime t)
	{
		return t.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.fff");
	}

	private static bool Push(List<TaskItem> items)
	{
		if (_key == null)
		{
			return false;
		}
		foreach (TaskItem[] item in items.Chunk(150))
		{
			var items2 = item.Select((TaskItem t) => new
			{
				id = t.Id,
				updated = Utc(t.UpdatedUtc),
				blob = Seal(t)
			}).ToList();
			using JsonDocument d = Call(new
			{
				action = "push",
				serial = _serial,
				fingerprint = _fp,
				items = items2
			});
			if (!Ok(d))
			{
				SetStatus("Cloud backup waiting for internet");
				return false;
			}
		}
		LastPushUtc = DateTime.UtcNow;
		SetStatus("Backed up to your PrintJi cloud · just now");
		return true;
	}

	private static bool Pull()
	{
		if (_key == null)
		{
			return false;
		}
		using JsonDocument jsonDocument = Call(new
		{
			action = "pull",
			serial = _serial,
			fingerprint = _fp
		});
		if (!Ok(jsonDocument))
		{
			SetStatus("Cloud backup waiting for internet");
			return false;
		}
		int num = 0;
		if (jsonDocument.RootElement.TryGetProperty("items", out var value))
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				TaskItem taskItem = Open(Str(item, "blob"), Str(item, "id"));
				if (taskItem != null && TaskStore.MergeFromCloud(taskItem))
				{
					num++;
				}
			}
		}
		LastPullUtc = DateTime.UtcNow;
		SetStatus((num > 0) ? $"Restored {num} task(s) from your cloud" : "Backed up to your PrintJi cloud · just now");
		return true;
	}

	private static void SetStatus(string s)
	{
		Status = s;
		try
		{
			StatusChanged?.Invoke();
		}
		catch
		{
		}
	}

	private static void LoadUploads()
	{
		lock (UpLock)
		{
			_uploads.Clear();
			try
			{
				_uploads.AddRange(DataSafety.LoadJson<List<PendingUpload>>(UploadsPath) ?? new List<PendingUpload>());
			}
			catch
			{
			}
		}
	}

	private static void SaveUploads()
	{
		lock (UpLock)
		{
			try
			{
				DataSafety.SaveJson(UploadsPath, _uploads.ToList());
			}
			catch
			{
			}
		}
	}

	public static void QueueUpload(string taskId, string entryId, string localPath)
	{
		lock (UpLock)
		{
			if (!_uploads.Any((PendingUpload u) => u.EntryId == entryId))
			{
				_uploads.Add(new PendingUpload
				{
					TaskId = taskId,
					EntryId = entryId,
					Path = localPath
				});
			}
		}
		SaveUploads();
	}

	public static bool IsUploading(string entryId)
	{
		lock (UpLock)
		{
			return _uploads.Any((PendingUpload u) => u.EntryId == entryId);
		}
	}

	private static void RunUploads()
	{
		List<PendingUpload> list;
		lock (UpLock)
		{
			list = _uploads.ToList();
		}
		foreach (PendingUpload u in list)
		{
			if (!File.Exists(u.Path))
			{
				lock (UpLock)
				{
					_uploads.RemoveAll((PendingUpload x) => x.EntryId == u.EntryId);
				}
				SaveUploads();
				continue;
			}
			string text = UploadSealed(u.TaskId, u.EntryId, u.Path);
			if (text == null)
			{
				break;
			}
			lock (UpLock)
			{
				_uploads.RemoveAll((PendingUpload x) => x.EntryId == u.EntryId);
			}
			SaveUploads();
			TaskStore.MarkStored(u.TaskId, u.EntryId, text);
		}
	}

	private static string? UploadSealed(string taskId, string entryId, string path)
	{
		if (_key == null || _api == null)
		{
			return null;
		}
		string text = null;
		try
		{
			long length = new FileInfo(path).Length;
			text = TempFiles.Work("fix_", ".bin");
			using (FileStream src = File.OpenRead(path))
			{
				using FileStream dst = File.Create(text);
				SealStream(src, dst, entryId);
			}
			long length2 = new FileInfo(text).Length;
			using JsonDocument jsonDocument = Call(new
			{
				action = "file_begin",
				serial = _serial,
				fingerprint = _fp,
				task_id = taskId,
				entry_id = entryId,
				fsize = length,
				upload_bytes = length2
			});
			if (!Ok(jsonDocument))
			{
				return null;
			}
			string text2 = Str(jsonDocument.RootElement, "put_url");
			string text3 = Str(jsonDocument.RootElement, "key");
			if (text2.Length == 0 || text3.Length == 0)
			{
				return null;
			}
			using (FileStream fileStream = File.OpenRead(text))
			{
				using StreamContent streamContent = new StreamContent(fileStream);
				streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
				streamContent.Headers.ContentLength = fileStream.Length;
				using HttpResponseMessage httpResponseMessage = Http.PutAsync(text2, streamContent).GetAwaiter().GetResult();
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					return null;
				}
			}
			using JsonDocument d = Call(new
			{
				action = "file_done",
				serial = _serial,
				fingerprint = _fp,
				task_id = taskId,
				entry_id = entryId
			});
			return Ok(d) ? text3 : null;
		}
		catch
		{
			return null;
		}
		finally
		{
			if (text != null)
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
		}
	}

	public static string? Download(string taskId, TaskEntry e)
	{
		if (_key == null || _api == null || !e.Stored)
		{
			return null;
		}
		string text = TaskStore.LocalPath(taskId, e);
		if (File.Exists(text))
		{
			return text;
		}
		try
		{
			using JsonDocument jsonDocument = Call(new
			{
				action = "file_get",
				serial = _serial,
				fingerprint = _fp,
				task_id = taskId,
				entry_id = e.Id
			});
			if (!Ok(jsonDocument))
			{
				return null;
			}
			string text2 = Str(jsonDocument.RootElement, "url");
			if (text2.Length == 0)
			{
				return null;
			}
			using HttpResponseMessage httpResponseMessage = Http.GetAsync(text2, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				return null;
			}
			using Stream src = httpResponseMessage.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
			string text3 = text + ".part";
			using (FileStream fileStream = File.Create(text3))
			{
				if (!OpenStream(src, fileStream, e.Id, e.Size))
				{
					fileStream.Dispose();
					try
					{
						File.Delete(text3);
					}
					catch
					{
					}
					return null;
				}
			}
			File.Move(text3, text, overwrite: true);
			try
			{
				File.WriteAllText(text + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
			}
			catch
			{
			}
			return text;
		}
		catch
		{
			return null;
		}
	}

	public static string Seal(TaskItem t)
	{
		if (_key == null)
		{
			throw new InvalidOperationException("TaskCloud not configured");
		}
		return Convert.ToBase64String(SealBytes(JsonSerializer.SerializeToUtf8Bytes(new TaskItem
		{
			Id = t.Id,
			Title = t.Title,
			Note = t.Note,
			FromId = t.FromId,
			FromName = t.FromName,
			ToId = t.ToId,
			ToName = t.ToName,
			Status = t.Status,
			CreatedUtc = t.CreatedUtc,
			UpdatedUtc = t.UpdatedUtc,
			DoneUtc = t.DoneUtc,
			Log = t.Log,
			Entries = t.Entries,
			Dismissed = false
		}), Encoding.UTF8.GetBytes(t.Id)));
	}

	public static TaskItem? Open(string blobB64, string id)
	{
		if (_key == null || blobB64.Length == 0)
		{
			return null;
		}
		try
		{
			byte[] array = OpenBytes(Convert.FromBase64String(blobB64), Encoding.UTF8.GetBytes(id));
			if (array == null)
			{
				return null;
			}
			TaskItem taskItem = JsonSerializer.Deserialize<TaskItem>(array);
			return (taskItem == null || taskItem.Id != id) ? null : taskItem;
		}
		catch
		{
			return null;
		}
	}

	private static byte[] SealBytes(ReadOnlySpan<byte> plain, byte[] aad)
	{
		byte[] bytes = RandomNumberGenerator.GetBytes(12);
		byte[] array = new byte[28 + plain.Length];
		bytes.CopyTo(array, 0);
		using AesGcm aesGcm = new AesGcm(_key, 16);
		aesGcm.Encrypt(bytes, plain, array.AsSpan(28), array.AsSpan(12, 16), aad);
		return array;
	}

	private static byte[]? OpenBytes(byte[] frame, byte[] aad)
	{
		return OpenWith(_key, frame, aad) ?? OpenWith(_keyOld, frame, aad);
	}

	private static byte[]? OpenWith(byte[]? key, byte[] frame, byte[] aad)
	{
		if (key == null)
		{
			return null;
		}
		try
		{
			if (frame.Length < 28)
			{
				return null;
			}
			byte[] array = new byte[frame.Length - 28];
			using AesGcm aesGcm = new AesGcm(key, 16);
			aesGcm.Decrypt(frame.AsSpan(0, 12), frame.AsSpan(28), frame.AsSpan(12, 16), array, aad);
			return array;
		}
		catch
		{
			return null;
		}
	}

	private static void SealStream(Stream src, Stream dst, string entryId)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(entryId);
		byte[] array = new byte[1048576];
		int length;
		while ((length = src.Read(array, 0, array.Length)) > 0)
		{
			byte[] array2 = SealBytes(array.AsSpan(0, length), bytes);
			dst.Write(BitConverter.GetBytes(array2.Length));
			dst.Write(array2);
		}
	}

	private static bool OpenStream(Stream src, Stream dst, string entryId, long expected)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(entryId);
		long num = 0L;
		byte[] array = new byte[4];
		while (true)
		{
			int num2;
			for (int i = 0; i < 4; i += num2)
			{
				num2 = src.Read(array, i, 4 - i);
				if (num2 <= 0)
				{
					if (num != expected)
					{
						return expected <= 0;
					}
					return true;
				}
			}
			int num3 = BitConverter.ToInt32(array);
			if (num3 <= 0 || num3 > 1048640)
			{
				return false;
			}
			byte[] array2 = new byte[num3];
			int num4;
			for (int i = 0; i < num3; i += num4)
			{
				num4 = src.Read(array2, i, num3 - i);
				if (num4 <= 0)
				{
					return false;
				}
			}
			byte[] array3 = OpenBytes(array2, bytes);
			if (array3 == null)
			{
				return false;
			}
			num += array3.Length;
			if (expected > 0 && num > expected + 1048576)
			{
				break;
			}
			dst.Write(array3);
		}
		return false;
	}
}
