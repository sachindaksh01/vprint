using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SunderLicensing;

namespace SunderImpose;

public static class Telemetry
{
	private const string Endpoint = "https://printji.in/impose/api/telemetry.php";

	private static readonly object Gate = new object();

	private static string? _ver;

	private static bool _enabled;

	private static Timer? _timer;

	private static string? _testQueue;

	private static string QueueFile => _testQueue ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "telemetry.jsonl");

	internal static string SentFile => Path.Combine(Path.GetDirectoryName(QueueFile), "telemetry_sent.jsonl");

	public static bool Enabled => _enabled;

	public static string Version
	{
		get
		{
			string text = _ver;
			if (text == null)
			{
				Version version = Assembly.GetExecutingAssembly().GetName().Version;
				if ((object)version == null)
				{
					return "";
				}
				text = $"{version.Major}.{version.Minor}.{version.Build}";
			}
			return text;
		}
	}

	public static void Start(string version, string launch = "")
	{
		string value = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Sunder Impose");
		if (!AppContext.BaseDirectory.StartsWith(value, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		_enabled = true;
		_ver = version;
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			if (!string.IsNullOrEmpty(appSettings.LastRunVersion) && appSettings.LastRunVersion != version)
			{
				Log("update", "", appSettings.LastRunVersion + " -> " + version);
			}
			if (appSettings.LastRunVersion != version)
			{
				appSettings.LastRunVersion = version;
				AppSettingsStore.Save(appSettings);
			}
		}
		catch
		{
		}
		Log("open", "", launch);
		_timer = new Timer((object? _) =>
		{
			Flush();
		}, null, TimeSpan.FromSeconds(20L), TimeSpan.FromSeconds(90L));
	}

	public static void Log(string kind, string module = "", string info = "")
	{
		if (!_enabled)
		{
			return;
		}
		try
		{
			string line = JsonSerializer.Serialize(new
			{
				t = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"),
				kind = kind,
				module = module,
				info = PrivacyGuard.Clean(info, 190),
				ver = (_ver ?? "")
			});
			Queue(() =>
			{
				Directory.CreateDirectory(Path.GetDirectoryName(QueueFile));
				File.AppendAllText(QueueFile, line + "\n");
			});
		}
		catch
		{
		}
	}

	public static void Data(string kind, string module, object data)
	{
		if (!_enabled)
		{
			return;
		}
		try
		{
			string line = JsonSerializer.Serialize(new
			{
				t = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"),
				kind = kind,
				module = module,
				info = "",
				ver = (_ver ?? ""),
				data = data
			});
			Queue(() =>
			{
				Directory.CreateDirectory(Path.GetDirectoryName(QueueFile));
				File.AppendAllText(QueueFile, line + "\n");
			});
		}
		catch
		{
		}
	}

	internal static void BeginTest(string queue)
	{
		_testQueue = queue;
		_enabled = true;
		_ver = "9.9.9";
		try
		{
			File.Delete(queue);
		}
		catch
		{
		}
	}

	internal static void EndTest()
	{
		try
		{
			File.Delete(_testQueue);
			File.Delete(SentFile);
		}
		catch
		{
		}
		_enabled = false;
		_testQueue = null;
		_ver = null;
	}

	internal static string[] TestLines()
	{
		if (_testQueue == null || !File.Exists(_testQueue))
		{
			return Array.Empty<string>();
		}
		return File.ReadAllLines(_testQueue);
	}

	internal static (List<string> Sent, List<string> Waiting) ReadForPrivacy()
	{
		List<string> sent = new List<string>();
		List<string> waiting = new List<string>();
		try
		{
			Queue(() =>
			{
				if (File.Exists(SentFile))
				{
					sent.AddRange(from l in File.ReadAllLines(SentFile)
						where l.Trim().Length > 0
						select l);
				}
				if (File.Exists(QueueFile))
				{
					waiting.AddRange(from l in File.ReadAllLines(QueueFile)
						where l.Trim().Length > 0
						select l);
				}
			});
		}
		catch
		{
		}
		return (Sent: sent, Waiting: waiting);
	}

	private static void KeepSent(int taken)
	{
		try
		{
			List<string> list = (File.Exists(QueueFile) ? (from l in File.ReadLines(QueueFile).Take(taken)
				where l.Trim().Length > 0
				select l).ToList() : new List<string>());
			if (list.Count != 0)
			{
				List<string> list2 = (File.Exists(SentFile) ? File.ReadAllLines(SentFile).ToList() : new List<string>());
				list2.AddRange(list);
				if (list2.Count > 500)
				{
					list2 = list2.Skip(list2.Count - 500).ToList();
				}
				File.WriteAllLines(SentFile, list2);
			}
		}
		catch
		{
		}
	}

	public static void Error(string module, string message)
	{
		message = PrivacyGuard.Clean(message, 185);
		Log("error", module, message);
	}

	private static void Queue(Action work)
	{
		lock (Gate)
		{
			using Mutex mutex = new Mutex(initiallyOwned: false, "Local\\SunderAI.TelemetryQueue");
			bool flag = false;
			try
			{
				flag = mutex.WaitOne(3000);
			}
			catch (AbandonedMutexException)
			{
				flag = true;
			}
			try
			{
				work();
			}
			finally
			{
				if (flag)
				{
					try
					{
						mutex.ReleaseMutex();
					}
					catch
					{
					}
				}
			}
		}
	}

	public static void FlushNow(int timeoutMs = 4000)
	{
		try
		{
			Task.Run((Action)FlushCore).Wait(timeoutMs);
		}
		catch
		{
		}
	}

	public static void Flush()
	{
		Task.Run((Action)FlushCore);
	}

	private static void FlushCore()
	{
		if (!_enabled)
		{
			return;
		}
		try
		{
			string text = App.License?.Serial ?? "";
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			List<object> list = ReadBatch(out var taken);
			if (taken == 0)
			{
				return;
			}
			if (list.Count == 0)
			{
				DropSent(taken);
				return;
			}
			string content = JsonSerializer.Serialize(new
			{
				serial = text,
				fp = MachineFingerprint.Get(),
				events = list
			});
			using HttpClient httpClient = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(12L)
			};
			if (httpClient.PostAsync("https://printji.in/impose/api/telemetry.php", new StringContent(content, Encoding.UTF8, "application/json")).Result.IsSuccessStatusCode)
			{
				DropSent(taken);
			}
		}
		catch
		{
		}
	}

	private static List<object> ReadBatch(out int taken)
	{
		string[] lines = Array.Empty<string>();
		Queue(() =>
		{
			if (File.Exists(QueueFile))
			{
				lines = File.ReadAllLines(QueueFile);
			}
		});
		List<object> list = new List<object>();
		taken = 0;
		string[] array = lines;
		foreach (string text in array)
		{
			if (list.Count >= 200)
			{
				break;
			}
			taken++;
			if (text.Trim().Length != 0)
			{
				try
				{
					list.Add(JsonSerializer.Deserialize<JsonElement>(text));
				}
				catch
				{
				}
			}
		}
		return list;
	}

	internal static int SelfTest()
	{
		int fails = 0;
		_testQueue = Path.Combine(Path.GetTempPath(), "SunderAI", "telemetry_test_" + Environment.ProcessId + ".jsonl");
		Directory.CreateDirectory(Path.GetDirectoryName(_testQueue));
		try
		{
			File.Delete(_testQueue);
			_enabled = true;
			_ver = "9.9.9";
			Log("open", "", "tray");
			List<Thread> list = (from t in Enumerable.Range(0, 8)
				select new Thread(() =>
				{
					for (int i = 0; i < 50; i++)
					{
						Log("export", "nup", $"t{t}-{i}");
					}
				})).ToList();
			list.ForEach((Thread t) =>
			{
				t.Start();
			});
			list.ForEach((Thread t) =>
			{
				t.Join();
			});
			string[] array = File.ReadAllLines(_testQueue);
			int num = array.Count((string l) =>
			{
				try
				{
					JsonSerializer.Deserialize<JsonElement>(l);
					return true;
				}
				catch
				{
					return false;
				}
			});
			Check(array.Length == 401 && num == 401, "401 events from 8 threads at once: every line whole JSON", $"{array.Length} lines, {num} whole");
			Check(array[0].Contains("\"kind\":\"open\"") && array[0].Contains("\"info\":\"tray\"") && array[0].Contains("\"ver\":\"9.9.9\""), "the open says how the app started (tray)", array[0]);
			List<object> list2 = ReadBatch(out var taken);
			Check(list2.Count == 200 && taken == 200, "a send takes at most 200", $"{list2.Count}/{taken}");
			DropSent(taken);
			Check(File.ReadAllLines(_testQueue).Length == 201, "after a good send exactly those 200 lines are gone", File.ReadAllLines(_testQueue).Length);
			File.WriteAllLines(_testQueue, new string[5] { "{\"kind\":\"a\"}", "not json {", "", "{\"kind\":\"b\"}", "{\"kind\":\"c\"}" });
			list2 = ReadBatch(out taken);
			Check(list2.Count == 3 && taken == 5, "a broken and a blank line are taken but not sent", $"{list2.Count}/{taken}");
			File.AppendAllText(_testQueue, "{\"kind\":\"late\"}\n");
			DropSent(taken);
			string[] array2 = File.ReadAllLines(_testQueue);
			Check(array2.Length == 1 && array2[0].Contains("late"), "the event logged during the send stays queued, nothing sent is left", string.Join(" | ", array2));
		}
		catch (Exception ex)
		{
			Check(ok: false, "self-test crashed: " + ex.Message);
		}
		finally
		{
			_enabled = false;
			try
			{
				File.Delete(_testQueue);
				File.Delete(SentFile);
			}
			catch
			{
			}
			_testQueue = null;
		}
		Console.WriteLine();
		Console.WriteLine((fails == 0) ? "ALL TELEMETRY CHECKS PASSED" : $"{fails} TELEMETRY CHECK(S) FAILED");
		return (fails != 0) ? 1 : 0;
		void Check(bool ok, string what, object? d = null)
		{
			Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || d == null) ? "" : ("   [" + d?.ToString() + "]")));
			if (!ok)
			{
				fails++;
			}
		}
	}

	private static void DropSent(int taken)
	{
		Queue(() =>
		{
			KeepSent(taken);
			string[] array = (File.Exists(QueueFile) ? File.ReadAllLines(QueueFile) : Array.Empty<string>());
			string[] array2 = ((array.Length > taken) ? array[taken..] : Array.Empty<string>());
			if (array2.Length == 0)
			{
				File.Delete(QueueFile);
			}
			else
			{
				File.WriteAllLines(QueueFile, array2);
			}
		});
	}
}
