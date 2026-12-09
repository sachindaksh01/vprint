using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SunderLicensing;

namespace SunderImpose;

internal static class FeedbackClient
{
	internal sealed record Report(int Id, string Module, string ModuleName, string Text, string Status, string Reply, DateTime? RepliedUtc, bool ReplyNew, string FileName, string FileKeptUntil, bool FileDeleted, DateTime CreatedUtc);

	internal sealed record SendResult(bool Ok, int Id, string Error, bool Queued = false, bool FileSent = false);

	private sealed class ProgressContent(Stream src, long size, IProgress<double>? progress) : HttpContent
	{
		protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
		{
			byte[] buf = new byte[262144];
			long sent = 0L;
			double lastPct = -1.0;
			while (true)
			{
				int num;
				int n = (num = await src.ReadAsync(buf));
				if (num <= 0)
				{
					break;
				}
				await stream.WriteAsync(buf.AsMemory(0, n));
				sent += n;
				double num2 = ((size > 0) ? ((double)sent / (double)size) : 1.0);
				if (num2 - lastPct >= 0.01 || sent == size)
				{
					progress?.Report(num2);
					lastPct = num2;
				}
			}
		}

		protected override bool TryComputeLength(out long length)
		{
			length = size;
			return true;
		}
	}

	private static readonly string Api = "https://printji.in/impose/api/feedback.php";

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(25L)
	};

	internal const long MaxFileBytes = 157286400L;

	internal const int FileDays = 30;

	private static object Who(object extra)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["serial"] = App.License?.Serial ?? "",
			["fp"] = MachineFingerprint.Get()
		};
		PropertyInfo[] properties = extra.GetType().GetProperties();
		foreach (PropertyInfo propertyInfo in properties)
		{
			dictionary[propertyInfo.Name] = propertyInfo.GetValue(extra);
		}
		return dictionary;
	}

	private static Task<JsonElement?> Call(object payload, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run((Func<Task<JsonElement?>?>)(async () =>
		{
			using StringContent content = new StringContent(JsonSerializer.Serialize(Who(payload)), Encoding.UTF8, "application/json");
			using HttpResponseMessage resp = await Http.PostAsync(Api, content, ct);
			return JsonSerializer.Deserialize<JsonElement>(await resp.Content.ReadAsStringAsync(ct));
		}));
	}

	private static bool Ok(JsonElement? r)
	{
		if (r.HasValue && r.GetValueOrDefault().TryGetProperty("ok", out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static string Err(JsonElement? r)
	{
		if (!r.HasValue || !r.GetValueOrDefault().TryGetProperty("error", out var value))
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	public static async Task<SendResult> SendAsync(string module, string text, string? filePath, bool consent, IProgress<double>? progress, CancellationToken ct)
	{
		if (filePath != null && !consent)
		{
			return new SendResult(Ok: false, 0, "Tick the box to agree to share the file, or remove the file.");
		}
		long size = 0L;
		if (filePath != null)
		{
			try
			{
				size = new FileInfo(filePath).Length;
			}
			catch
			{
				return new SendResult(Ok: false, 0, "That file cannot be read any more.");
			}
			if (size <= 0)
			{
				return new SendResult(Ok: false, 0, "The file is empty.");
			}
			if (size > 157286400)
			{
				return new SendResult(Ok: false, 0, "Files up to 150 MB can be attached. Shrink it first, or send a few pages that show the problem.");
			}
		}
		JsonElement? r;
		try
		{
			r = await Call(new
			{
				action = "send",
				module = module,
				text = text,
				ver = Telemetry.Version,
				file = ((filePath == null) ? null : new
				{
					name = Path.GetFileName(filePath),
					size = size
				}),
				consent = ((filePath != null) & consent)
			}, ct);
		}
		catch (Exception) when (!ct.IsCancellationRequested)
		{
			if (filePath == null)
			{
				Telemetry.Log("feedback", module, text);
				return new SendResult(Ok: true, 0, "", Queued: true);
			}
			return new SendResult(Ok: false, 0, "No internet right now. Try again when this PC is online — the file is sent only then.");
		}
		if (!Ok(r))
		{
			string text2 = Err(r);
			return new SendResult(Ok: false, 0, (text2 != null && text2.Length > 0) ? text2 : "The report could not be sent — try again.");
		}
		int id = (r.Value.TryGetProperty("id", out var value) ? value.GetInt32() : 0);
		if (filePath == null)
		{
			return new SendResult(Ok: true, id, "");
		}
		string put = (r.Value.TryGetProperty("put_url", out var value2) ? (value2.GetString() ?? "") : "");
		if (put.Length == 0)
		{
			return new SendResult(Ok: true, id, "The report was sent, but the file could not be — send it again from a new report.");
		}
		string upErr = null;
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			try
			{
				await Upload(put, filePath, size, progress, ct);
				upErr = null;
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				try
				{
					await Call(new
					{
						action = "drop",
						id = id
					});
				}
				catch
				{
				}
				return new SendResult(Ok: true, id, "The report was sent without the file (the upload was stopped).");
			}
			catch (Exception ex3)
			{
				upErr = ex3.Message;
				await Task.Delay(1500 * attempt, CancellationToken.None);
				continue;
			}
			break;
		}
		if (upErr != null)
		{
			try
			{
				await Call(new
				{
					action = "drop",
					id = id
				});
			}
			catch
			{
			}
			return new SendResult(Ok: true, id, "The report was sent, but the file did not upload (" + PrivacyGuard.Clean(upErr, 80) + ").");
		}
		try
		{
			JsonElement? r2 = await Call(new
			{
				action = "done",
				id = id
			}, CancellationToken.None);
			if (!Ok(r2))
			{
				string text3 = Err(r2);
				return new SendResult(Ok: true, id, (text3 != null && text3.Length > 0) ? ("The report was sent. " + text3) : "The report was sent; the file could not be confirmed.");
			}
		}
		catch
		{
			return new SendResult(Ok: true, id, "The report was sent; the file could not be confirmed — check My reports later.");
		}
		return new SendResult(Ok: true, id, "", Queued: false, FileSent: true);
	}

	private static Task Upload(string url, string path, long size, IProgress<double>? progress, CancellationToken ct)
	{
		return Task.Run(async () =>
		{
			using HttpClient http = new HttpClient
			{
				Timeout = Timeout.InfiniteTimeSpan
			};
			await using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 262144, useAsync: true);
			using ProgressContent content = new ProgressContent(fs, size, progress);
			using HttpResponseMessage httpResponseMessage = await http.PutAsync(url, content, ct);
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				throw new HttpRequestException("storage said " + (int)httpResponseMessage.StatusCode);
			}
		});
	}

	public static async Task<List<Report>?> ListAsync()
	{
		try
		{
			JsonElement? r = await Call(new
			{
				action = "list"
			});
			if (!Ok(r) || !r.Value.TryGetProperty("reports", out var value))
			{
				return null;
			}
			List<Report> list = new List<Report>();
			foreach (JsonElement item in value.EnumerateArray())
			{
				JsonElement x = item;
				list.Add(new Report(x.GetProperty("id").GetInt32(), S("module"), S("module_name"), S("text"), S("status"), S("reply"), D("replied_utc"), B("reply_new"), S("file_name"), S("file_kept_until"), B("file_deleted"), D("created_utc") ?? DateTime.UtcNow));
				bool B(string k)
				{
					if (x.TryGetProperty(k, out var value2))
					{
						return value2.ValueKind == JsonValueKind.True;
					}
					return false;
				}
				DateTime? D(string k)
				{
					if (!DateTime.TryParse(S(k), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
					{
						return null;
					}
					return result;
				}
				string S(string k)
				{
					if (!x.TryGetProperty(k, out var value2) || value2.ValueKind != JsonValueKind.String)
					{
						return "";
					}
					return value2.GetString() ?? "";
				}
			}
			return list;
		}
		catch
		{
			return null;
		}
	}

	public static async Task<bool> SeenAsync(int id)
	{
		try
		{
			return Ok(await Call(new
			{
				action = "seen",
				id = id
			}));
		}
		catch
		{
			return false;
		}
	}

	public static async Task<bool> DropAsync(int id)
	{
		try
		{
			return Ok(await Call(new
			{
				action = "drop",
				id = id
			}));
		}
		catch
		{
			return false;
		}
	}
}
