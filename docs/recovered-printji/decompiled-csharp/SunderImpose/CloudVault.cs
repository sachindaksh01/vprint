using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SunderImpose;

public sealed class CloudVault
{
	public enum UpResult
	{
		Done,
		Offline,
		Full,
		TooBig,
		Refused
	}

	public enum DownResult
	{
		Done,
		Offline,
		Gone,
		Pending,
		Broken
	}

	private readonly byte[] _key;

	private readonly string _api;

	private readonly string _fp;

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(10L)
	};

	private const int Chunk = 1048576;

	public string Serial { get; }

	public string Person { get; }

	public CloudVault(string apiBase, string endpoint, string keyLabel, string serial, string fingerprint, string person)
	{
		Serial = ShopSerial.Canon(serial);
		_key = SHA256.HashData(Encoding.UTF8.GetBytes(keyLabel + "|" + Serial));
		_api = apiBase.TrimEnd('/') + "/" + endpoint;
		_fp = fingerprint;
		Person = person;
	}

	internal static CloudVault Offline(string keyLabel, string serial)
	{
		return new CloudVault("http://offline", "x", keyLabel, serial, "", "");
	}

	public JsonDocument? Call(object body)
	{
		try
		{
			JsonObject jsonObject = JsonSerializer.SerializeToNode(body).AsObject();
			jsonObject["serial"] = Serial;
			jsonObject["fingerprint"] = _fp;
			jsonObject["id"] = Person;
			using StringContent content = new StringContent(jsonObject.ToJsonString(), Encoding.UTF8, "application/json");
			using HttpResponseMessage httpResponseMessage = Http.PostAsync(_api, content).GetAwaiter().GetResult();
			return JsonDocument.Parse(httpResponseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult());
		}
		catch
		{
			return null;
		}
	}

	public static bool Ok(JsonDocument? d)
	{
		if (d != null && d.RootElement.TryGetProperty("ok", out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	public static bool Flag(JsonDocument? d, string name)
	{
		if (d != null && d.RootElement.TryGetProperty(name, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	public static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	public static long Num(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return 0L;
		}
		return value.GetInt64();
	}

	public string Seal(byte[] plain, string aad)
	{
		return Convert.ToBase64String(SealBytes(plain, Encoding.UTF8.GetBytes(aad)));
	}

	public byte[]? Open(string b64, string aad)
	{
		try
		{
			return OpenBytes(Convert.FromBase64String(b64), Encoding.UTF8.GetBytes(aad));
		}
		catch
		{
			return null;
		}
	}

	private byte[] SealBytes(ReadOnlySpan<byte> plain, byte[] aad)
	{
		byte[] bytes = RandomNumberGenerator.GetBytes(12);
		byte[] array = new byte[28 + plain.Length];
		bytes.CopyTo(array, 0);
		using AesGcm aesGcm = new AesGcm(_key, 16);
		aesGcm.Encrypt(bytes, plain, array.AsSpan(28), array.AsSpan(12, 16), aad);
		return array;
	}

	private byte[]? OpenBytes(byte[] frame, byte[] aad)
	{
		try
		{
			if (frame.Length < 28)
			{
				return null;
			}
			byte[] array = new byte[frame.Length - 28];
			using AesGcm aesGcm = new AesGcm(_key, 16);
			aesGcm.Decrypt(frame.AsSpan(0, 12), frame.AsSpan(28), frame.AsSpan(12, 16), array, aad);
			return array;
		}
		catch
		{
			return null;
		}
	}

	public UpResult Upload(string fid, string refId, string path, out string error)
	{
		error = "";
		string text = null;
		try
		{
			if (!File.Exists(path))
			{
				error = "The file is not on this PC any more.";
				return UpResult.Refused;
			}
			long length = new FileInfo(path).Length;
			if (length <= 0)
			{
				error = "Empty file.";
				return UpResult.Refused;
			}
			long num = SealedSize(length);
			using JsonDocument jsonDocument = Call(new
			{
				action = "file_begin",
				fid = fid,
				@ref = refId,
				fsize = length,
				upload_bytes = num
			});
			if (jsonDocument == null)
			{
				return UpResult.Offline;
			}
			if (Flag(jsonDocument, "already"))
			{
				return UpResult.Done;
			}
			if (!Ok(jsonDocument))
			{
				error = Str(jsonDocument.RootElement, "error");
				UpResult result;
				if (Flag(jsonDocument, "full"))
				{
					result = UpResult.Full;
				}
				else
				{
					result = (Flag(jsonDocument, "too_big") ? UpResult.TooBig : UpResult.Refused);
				}
				return result;
			}
			string text2 = Str(jsonDocument.RootElement, "put_url");
			if (text2.Length == 0)
			{
				return UpResult.Offline;
			}
			text = TempFiles.Work("vault_", ".bin");
			using (FileStream src = File.OpenRead(path))
			{
				using FileStream dst = File.Create(text);
				SealStream(src, dst, fid);
			}
			if (new FileInfo(text).Length != num)
			{
				error = "The file changed while it was being sealed.";
				return UpResult.Offline;
			}
			using (FileStream fileStream = File.OpenRead(text))
			{
				using StreamContent streamContent = new StreamContent(fileStream);
				streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
				streamContent.Headers.ContentLength = fileStream.Length;
				using HttpResponseMessage httpResponseMessage = Http.PutAsync(text2, streamContent).GetAwaiter().GetResult();
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					return UpResult.Offline;
				}
			}
			using JsonDocument d = Call(new
			{
				action = "file_done",
				fid = fid
			});
			return (!Ok(d)) ? UpResult.Offline : UpResult.Done;
		}
		catch
		{
			return UpResult.Offline;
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

	public DownResult Download(string fid, string dest, out int fileDays)
	{
		fileDays = 0;
		try
		{
			using JsonDocument jsonDocument = Call(new
			{
				action = "file_get",
				fid = fid
			});
			if (jsonDocument == null)
			{
				return DownResult.Offline;
			}
			if (Flag(jsonDocument, "gone"))
			{
				fileDays = (int)Num(jsonDocument.RootElement, "file_days");
				return DownResult.Gone;
			}
			if (Flag(jsonDocument, "pending"))
			{
				return DownResult.Pending;
			}
			if (!Ok(jsonDocument))
			{
				return DownResult.Offline;
			}
			string text = Str(jsonDocument.RootElement, "url");
			if (text.Length == 0)
			{
				return DownResult.Offline;
			}
			using HttpResponseMessage httpResponseMessage = Http.GetAsync(text, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				return DownResult.Offline;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(dest));
			string text2 = dest + ".part";
			bool flag;
			using (Stream src = httpResponseMessage.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
			{
				using FileStream dst = File.Create(text2);
				flag = OpenStream(src, dst, fid);
			}
			if (!flag)
			{
				try
				{
					File.Delete(text2);
				}
				catch
				{
				}
				return DownResult.Broken;
			}
			File.Move(text2, dest, overwrite: true);
			try
			{
				File.WriteAllText(dest + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
			}
			catch
			{
			}
			return DownResult.Done;
		}
		catch
		{
			return DownResult.Offline;
		}
	}

	public static long SealedSize(long size)
	{
		return size + (size + 1048576 - 1) / 1048576 * 32;
	}

	internal void SealStream(Stream src, Stream dst, string fid)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(fid);
		byte[] array = new byte[1048576];
		int length;
		while ((length = ReadFull(src, array)) > 0)
		{
			byte[] array2 = SealBytes(array.AsSpan(0, length), bytes);
			dst.Write(BitConverter.GetBytes(array2.Length));
			dst.Write(array2);
		}
	}

	private static int ReadFull(Stream s, byte[] buf)
	{
		int i;
		int num;
		for (i = 0; i < buf.Length; i += num)
		{
			num = s.Read(buf, i, buf.Length - i);
			if (num <= 0)
			{
				break;
			}
		}
		return i;
	}

	internal bool OpenStream(Stream src, Stream dst, string fid)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(fid);
		byte[] array = new byte[4];
		bool flag = false;
		while (true)
		{
			int num;
			for (int i = 0; i < 4; i += num)
			{
				num = src.Read(array, i, 4 - i);
				if (num <= 0)
				{
					if (flag)
					{
						return i == 0;
					}
					return false;
				}
			}
			int num2 = BitConverter.ToInt32(array);
			if (num2 <= 28 || num2 > 1048640)
			{
				return false;
			}
			byte[] array2 = new byte[num2];
			int num3;
			for (int i = 0; i < num2; i += num3)
			{
				num3 = src.Read(array2, i, num2 - i);
				if (num3 <= 0)
				{
					return false;
				}
			}
			byte[] array3 = OpenBytes(array2, bytes);
			if (array3 == null)
			{
				break;
			}
			dst.Write(array3);
			flag = true;
		}
		return false;
	}
}
