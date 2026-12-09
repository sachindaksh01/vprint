using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

public sealed class ChatBackupStore
{
	private sealed class Mark
	{
		public long Ticks { get; set; }

		public List<string> Ids { get; set; } = new List<string>();
	}

	private sealed class Pending
	{
		public string Fid { get; set; } = "";

		public string Path { get; set; } = "";

		public DateTime NotBeforeUtc { get; set; }
	}

	private sealed class State
	{
		public Dictionary<string, Mark> Marks { get; set; } = new Dictionary<string, Mark>();

		public List<Pending> Files { get; set; } = new List<Pending>();

		public bool Restored { get; set; }

		public long RestoreCursor { get; set; }

		public long Lines { get; set; }

		public DateTime LastUtc { get; set; }

		public int FileDays { get; set; }

		public long StorageMb { get; set; } = 10240L;

		public long UsedBytes { get; set; }
	}

	public sealed class Person
	{
		public string Id { get; set; } = "";

		public string Name { get; set; } = "";

		public int Lines { get; set; }

		public DateTime LastUtc { get; set; }
	}

	public const string KeyLabel = "SunderAI-chatbackup";

	private const int ReceiverDelayMinutes = 10;

	private const long MaxFile = 104857600L;

	private readonly CloudVault _vault;

	private readonly LanChat _chat;

	private readonly string _me;

	private readonly string _statePath;

	private readonly object _lock = new object();

	private Timer? _timer;

	private int _busy;

	private DateTime _nextRound = DateTime.MinValue;

	private State _st;

	public string Status { get; private set; } = "";

	public bool NotInPlan { get; private set; }

	public long LinesBackedUp => _st.Lines;

	public DateTime LastBackupUtc => _st.LastUtc;

	public int FilesWaiting
	{
		get
		{
			lock (_lock)
			{
				return _st.Files.Count;
			}
		}
	}

	public bool Restored => _st.Restored;

	public int FileDays => _st.FileDays;

	public long StorageMb => _st.StorageMb;

	public long UsedBytes => _st.UsedBytes;

	public bool IsAdmin { get; private set; }

	public long ShopLines { get; private set; }

	public event Action? StatusChanged;

	public ChatBackupStore(string apiBase, string serial, string fingerprint, string person, LanChat chat, string historyDir)
	{
		_vault = new CloudVault(apiBase, "chatbackup.php", "SunderAI-chatbackup", serial, fingerprint, person);
		_chat = chat;
		_me = person;
		_statePath = Path.Combine(historyDir, "backup_state.json");
		_st = DataSafety.LoadJson<State>(_statePath) ?? new State();
	}

	public void Start()
	{
		_nextRound = DateTime.UtcNow.AddSeconds(20.0);
		if (_timer == null)
		{
			_timer = new Timer((object? _) =>
			{
				Tick();
			}, null, 5000, 15000);
		}
	}

	public void Stop()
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

	public void Kick()
	{
		DateTime dateTime = DateTime.UtcNow.AddSeconds(20.0);
		if (_nextRound > dateTime)
		{
			_nextRound = dateTime;
		}
	}

	internal bool RoundBlocking(bool restore = true)
	{
		while (Interlocked.Exchange(ref _busy, 1) == 1)
		{
			Thread.Sleep(50);
		}
		try
		{
			bool flag = BackupNew();
			RunFiles(ignoreDelay: true);
			if (restore & flag)
			{
				flag = RestoreMine();
			}
			return flag;
		}
		finally
		{
			Interlocked.Exchange(ref _busy, 0);
		}
	}

	private void Tick()
	{
		if (DateTime.UtcNow < _nextRound || Interlocked.Exchange(ref _busy, 1) == 1)
		{
			return;
		}
		try
		{
			bool flag = BackupNew();
			if (flag)
			{
				RunFiles(ignoreDelay: false);
			}
			if (flag && !_st.Restored)
			{
				RestoreMine();
			}
			_nextRound = DateTime.UtcNow.AddSeconds(flag ? 60 : 120);
		}
		catch
		{
			_nextRound = DateTime.UtcNow.AddSeconds(120.0);
		}
		finally
		{
			Interlocked.Exchange(ref _busy, 0);
		}
	}

	private void Save()
	{
		lock (_lock)
		{
			DataSafety.SaveJson(_statePath, _st);
		}
	}

	private void Say(string s)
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

	internal static string LineId(string conv, ChatMessage m)
	{
		if (m.Id.Length >= 8 && m.Id.All((char ch) =>
		{
			bool flag = char.IsLetterOrDigit(ch);
			if (!flag)
			{
				bool flag2 = ((ch == '-' || ch == '_') ? true : false);
				flag = flag2;
			}
			return flag;
		}))
		{
			return m.Id;
		}
		string s = conv + "|" + m.FromId + "|" + m.AtUtc.Ticks + "|" + m.Text + "|" + m.FileName;
		return "old" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 29).ToLowerInvariant();
	}

	internal static (string A, string B) Parties(string me, string conv, ChatMessage m)
	{
		if (conv == "*")
		{
			return (A: m.Mine ? me : m.FromId, B: "*");
		}
		if (!m.Mine)
		{
			return (A: m.FromId, B: me);
		}
		return (A: me, B: conv);
	}

	private bool BackupNew()
	{
		List<(string Conv, List<ChatMessage> Lines)> list = _chat.AllConversations();
		bool flag = true;
		bool result;
		foreach (var item4 in list)
		{
			string conv = item4.Conv;
			List<ChatMessage> item = item4.Lines;
			Mark mark;
			lock (_lock)
			{
				mark = (_st.Marks.TryGetValue(conv, out Mark value) ? value : new Mark());
			}
			List<ChatMessage> list2 = (from m in item
				where !m.Sys && !m.FromBackup && (m.Mine || m.FromId.Length > 0)
				where m.AtUtc.Ticks > mark.Ticks || (m.AtUtc.Ticks == mark.Ticks && !mark.Ids.Contains(LineId(conv, m)))
				orderby m.AtUtc
				select m).ToList();
			for (int num = 0; num < list2.Count; num += 200)
			{
				List<ChatMessage> list3 = list2.Skip(num).Take(200).ToList();
				var lines = list3.Select((ChatMessage m) =>
				{
					string text = LineId(conv, m);
					(string A, string B) tuple = Parties(_me, conv, m);
					string item2 = tuple.A;
					string item3 = tuple.B;
					BackupLine value2 = new BackupLine
					{
						id = text,
						fr = item2,
						fn = (m.Mine ? _chat.SelfName : m.FromName),
						tx = m.Text,
						fl = m.FileName,
						fs = FileSize(m.FilePath),
						lp = m.LinkPath,
						ln = m.LinkName,
						rt = m.ReplyTo,
						rq = m.ReplyText,
						rn = m.ReplyName,
						fo = m.ForwardFrom,
						tk = m.TaskId,
						at = m.AtUtc,
						ee = m.E2E
					};
					return new
					{
						mid = text,
						a = item2,
						b = item3,
						at = m.AtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
						@sealed = _vault.Seal(JsonSerializer.SerializeToUtf8Bytes(value2), text),
						file = (m.FileName.Length > 0)
					};
				}).ToList();
				using JsonDocument jsonDocument = _vault.Call(new
				{
					action = "push",
					lines = lines
				});
				if (jsonDocument == null)
				{
					Say("Chat backup is waiting for internet");
					result = false;
					goto IL_0485;
				}
				if (!CloudVault.Ok(jsonDocument))
				{
					NotInPlan = CloudVault.Flag(jsonDocument, "not_in_plan");
					Say(CloudVault.Str(jsonDocument.RootElement, "error"));
					result = false;
					goto IL_0485;
				}
				NotInPlan = false;
				lock (_lock)
				{
					long num2 = list3.Max((ChatMessage m) => m.AtUtc.Ticks);
					if (num2 > mark.Ticks)
					{
						mark.Ticks = num2;
						mark.Ids.Clear();
					}
					foreach (ChatMessage item5 in list3.Where((ChatMessage m) => m.AtUtc.Ticks == mark.Ticks))
					{
						mark.Ids.Add(LineId(conv, item5));
					}
					_st.Marks[conv] = mark;
					_st.Lines += list3.Count;
					_st.LastUtc = DateTime.UtcNow;
					foreach (ChatMessage item6 in list3.Where((ChatMessage m) => m.FileName.Length > 0 && File.Exists(m.FilePath)))
					{
						long num3 = FileSize(item6.FilePath);
						if (num3 > 0 && num3 <= 104857600)
						{
							string fid = LineId(conv, item6);
							if (!_st.Files.Any((Pending f) => f.Fid == fid))
							{
								_st.Files.Add(new Pending
								{
									Fid = fid,
									Path = item6.FilePath,
									NotBeforeUtc = (item6.Mine ? DateTime.MinValue : item6.AtUtc.AddMinutes(10.0))
								});
							}
						}
					}
				}
				Save();
			}
		}
		if (flag)
		{
			Say("");
		}
		return flag;
		IL_0485:
		return result;
	}

	private static long FileSize(string path)
	{
		try
		{
			return (path.Length > 0 && File.Exists(path)) ? new FileInfo(path).Length : 0;
		}
		catch
		{
			return 0L;
		}
	}

	private void RunFiles(bool ignoreDelay)
	{
		List<Pending> list;
		lock (_lock)
		{
			list = _st.Files.Where((Pending pending) => ignoreDelay || pending.NotBeforeUtc <= DateTime.UtcNow).ToList();
		}
		foreach (Pending f in list)
		{
			CloudVault.UpResult upResult = _vault.Upload(f.Fid, f.Fid, f.Path, out string error);
			if (upResult == CloudVault.UpResult.Offline)
			{
				break;
			}
			lock (_lock)
			{
				_st.Files.RemoveAll((Pending x) => x.Fid == f.Fid);
			}
			Save();
			if (upResult == CloudVault.UpResult.Full)
			{
				Say(error);
			}
		}
	}

	private ChatMessage? ToMessage(JsonElement l, string viewer)
	{
		string text = CloudVault.Str(l, "mid");
		string text2 = CloudVault.Str(l, "a");
		string text3 = CloudVault.Str(l, "b");
		byte[] array = _vault.Open(CloudVault.Str(l, "sealed"), text);
		if (array == null)
		{
			return null;
		}
		BackupLine backupLine;
		try
		{
			backupLine = JsonSerializer.Deserialize<BackupLine>(array);
		}
		catch
		{
			backupLine = null;
		}
		if (backupLine == null)
		{
			return null;
		}
		bool flag = text2 == viewer;
		return new ChatMessage
		{
			Id = text,
			Conv = ((text3 == "*") ? "*" : (flag ? text3 : text2)),
			FromId = text2,
			FromName = backupLine.fn,
			Text = backupLine.tx,
			FileName = backupLine.fl,
			LinkPath = backupLine.lp,
			LinkName = backupLine.ln,
			ReplyTo = backupLine.rt,
			ReplyText = backupLine.rq,
			ReplyName = backupLine.rn,
			ForwardFrom = backupLine.fo,
			TaskId = backupLine.tk,
			AtUtc = backupLine.at,
			Mine = flag,
			E2E = backupLine.ee,
			FromBackup = true,
			Ack = (flag ? 2 : 0)
		};
	}

	private bool RestoreMine()
	{
		long num = _st.RestoreCursor;
		for (int i = 0; i < 500; i++)
		{
			using JsonDocument jsonDocument = _vault.Call(new
			{
				action = "pull_mine",
				cursor = num
			});
			if (jsonDocument == null || !CloudVault.Ok(jsonDocument))
			{
				return false;
			}
			List<ChatMessage> list = new List<ChatMessage>();
			if (jsonDocument.RootElement.TryGetProperty("lines", out var value))
			{
				foreach (JsonElement item in value.EnumerateArray())
				{
					ChatMessage chatMessage = ToMessage(item, _me);
					if (chatMessage != null)
					{
						list.Add(chatMessage);
					}
				}
			}
			if (list.Count > 0)
			{
				_chat.ImportHistory(list);
				lock (_lock)
				{
					foreach (IGrouping<string, ChatMessage> item2 in from m in list
						group m by m.Conv)
					{
						Mark mark = (_st.Marks.TryGetValue(item2.Key, out Mark value2) ? value2 : new Mark());
						long top = item2.Max((ChatMessage m) => m.AtUtc.Ticks);
						if (top > mark.Ticks)
						{
							mark.Ticks = top;
							mark.Ids = (from m in item2
								where m.AtUtc.Ticks == top
								select m.Id).ToList();
						}
						_st.Marks[item2.Key] = mark;
					}
				}
			}
			num = CloudVault.Num(jsonDocument.RootElement, "cursor");
			_st.RestoreCursor = num;
			if (!CloudVault.Flag(jsonDocument, "more"))
			{
				_st.Restored = true;
				Save();
				return true;
			}
			Save();
		}
		return true;
	}

	public string? FetchFile(ChatMessage m, string dest)
	{
		int fileDays;
		return _vault.Download(m.Id, dest, out fileDays) switch
		{
			CloudVault.DownResult.Done => null, 
			CloudVault.DownResult.Gone => (fileDays > 0) ? $"Removed from the cloud — your plan keeps files for {fileDays} days." : "Removed from the cloud.", 
			CloudVault.DownResult.Pending => "This file never reached the cloud backup.", 
			CloudVault.DownResult.Broken => "The backup copy could not be opened.", 
			_ => "No internet right now — try again.", 
		};
	}

	public List<Person>? Persons(out string error)
	{
		error = "";
		using JsonDocument jsonDocument = _vault.Call(new
		{
			action = "persons"
		});
		if (jsonDocument == null)
		{
			error = "No internet right now.";
			return null;
		}
		if (!CloudVault.Ok(jsonDocument))
		{
			error = CloudVault.Str(jsonDocument.RootElement, "error");
			return null;
		}
		List<Person> list = new List<Person>();
		foreach (JsonElement item in jsonDocument.RootElement.GetProperty("persons").EnumerateArray())
		{
			DateTime.TryParse(CloudVault.Str(item, "last"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result);
			list.Add(new Person
			{
				Id = CloudVault.Str(item, "id"),
				Name = CloudVault.Str(item, "name"),
				Lines = (int)CloudVault.Num(item, "lines"),
				LastUtc = result
			});
		}
		return list;
	}

	public List<ChatMessage>? PersonHistory(string person, out string error)
	{
		error = "";
		List<ChatMessage> list = new List<ChatMessage>();
		long cursor = 0L;
		for (int i = 0; i < 1000; i++)
		{
			using JsonDocument jsonDocument = _vault.Call(new
			{
				action = "pull_person",
				person = person,
				cursor = cursor
			});
			if (jsonDocument == null)
			{
				error = "No internet right now.";
				return null;
			}
			if (!CloudVault.Ok(jsonDocument))
			{
				error = CloudVault.Str(jsonDocument.RootElement, "error");
				return null;
			}
			foreach (JsonElement item in jsonDocument.RootElement.GetProperty("lines").EnumerateArray())
			{
				ChatMessage chatMessage = ToMessage(item, person);
				if (chatMessage != null)
				{
					list.Add(chatMessage);
				}
			}
			cursor = CloudVault.Num(jsonDocument.RootElement, "cursor");
			if (!CloudVault.Flag(jsonDocument, "more"))
			{
				break;
			}
		}
		return list.OrderBy((ChatMessage m) => m.AtUtc).ToList();
	}

	public void RefreshStatus()
	{
		using JsonDocument jsonDocument = _vault.Call(new
		{
			action = "status"
		});
		if (CloudVault.Ok(jsonDocument))
		{
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.TryGetProperty("plan", out var value))
			{
				_st.FileDays = (int)CloudVault.Num(value, "file_days");
				_st.StorageMb = CloudVault.Num(value, "storage_mb");
				_st.UsedBytes = CloudVault.Num(value, "used_bytes");
			}
			IsAdmin = CloudVault.Flag(jsonDocument, "admin");
			ShopLines = CloudVault.Num(rootElement, "shop");
			Save();
		}
	}
}
