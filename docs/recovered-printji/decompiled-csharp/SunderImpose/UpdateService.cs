using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SunderImpose;

public static class UpdateService
{
	private struct LastInput
	{
		public uint Size;

		public uint Time;
	}

	internal enum Next
	{
		Nothing,
		Announce,
		Stage,
		Held
	}

	private sealed class PendingStamp
	{
		public string Version { get; set; } = "";

		public string[] Notes { get; set; } = Array.Empty<string>();
	}

	internal sealed class HopNote
	{
		public string To { get; set; } = "";

		public int Tries { get; set; }

		public DateTime LastUtc { get; set; }
	}

	internal enum HopWay
	{
		Launcher,
		Direct,
		Hold
	}

	internal enum Went
	{
		No,
		Launcher,
		Direct
	}

	private sealed class PointerStamp
	{
		public string Current { get; set; } = "";

		public string LastGood { get; set; } = "";
	}

	private static readonly HttpClient Http = MakeHttp();

	private static string _stageFailVer = "";

	private static int _stageFails;

	private static DateTime _stageRetryUtc;

	private static Timer? _timer;

	private static string _current = "";

	private static volatile bool _busy;

	private static string _announced = "";

	private static readonly DateTime StartedUtc = DateTime.UtcNow;

	private static int _feedMisses;

	private static readonly HashSet<string> Told = new HashSet<string>();

	private static Timer? _quiet;

	private static volatile bool _quietGoing;

	internal const string HopWaitFile = "hop.wait";

	private static DateTime _lastHopUtc = DateTime.MinValue;

	private static string _leaveFor = "";

	public static event Action<string, string[]>? UpdateReady;

	private static HttpClient MakeHttp()
	{
		HttpClientHandler httpClientHandler = new HttpClientHandler();
		try
		{
			httpClientHandler.UseProxy = true;
			httpClientHandler.DefaultProxyCredentials = CredentialCache.DefaultCredentials;
		}
		catch
		{
		}
		HttpClient httpClient = new HttpClient(httpClientHandler)
		{
			Timeout = TimeSpan.FromMinutes(10L)
		};
		try
		{
			httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("PrintJi-App/" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0"));
		}
		catch
		{
		}
		return httpClient;
	}

	private static void Tell(string key, string info)
	{
		lock (Told)
		{
			if (!Told.Add(key))
			{
				return;
			}
		}
		Telemetry.Log("updstage", "", info);
	}

	internal static string? InstallRoot()
	{
		return RootDir();
	}

	private static string? RootDir()
	{
		try
		{
			string fullPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory.TrimEnd('\\'), "..", ".."));
			return (File.Exists(Path.Combine(fullPath, "SunderImposeLauncher.exe")) && File.Exists(Path.Combine(fullPath, "update.config"))) ? fullPath : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Start(string currentVersion)
	{
		if (RootDir() == null && !RebrandHeal.RunsFrom(Path.Combine(AppContext.BaseDirectory, "..", ".."), AppContext.BaseDirectory))
		{
			return;
		}
		_current = currentVersion;
		try
		{
			string text = RootDir();
			if (text != null)
			{
				NoteStart(text, currentVersion, DateTime.UtcNow);
			}
		}
		catch
		{
		}
		_timer = new Timer((object? _) =>
		{
			Check();
		}, null, TimeSpan.FromSeconds(20L), TimeSpan.FromMinutes(10L));
		_quiet = new Timer((object? _) =>
		{
			QuietRestartIfIdle(given: false);
		}, null, TimeSpan.FromMinutes(1L), TimeSpan.FromMinutes(1L));
		try
		{
			SystemEvents.SessionSwitch += (object _, SessionSwitchEventArgs e) =>
			{
				if (e.Reason == SessionSwitchReason.SessionLock)
				{
					Task.Run(() =>
					{
						QuietRestartIfIdle(given: true);
					});
				}
			};
			SystemEvents.PowerModeChanged += (object _, PowerModeChangedEventArgs e) =>
			{
				if (e.Mode == PowerModes.Resume)
				{
					Task.Run(() =>
					{
						Thread.Sleep(15000);
						QuietRestartIfIdle(given: true);
					});
				}
			};
		}
		catch
		{
		}
	}

	internal static bool QuietMoment(bool staged, double upMinutes, double idleMinutes, bool hotBusy, bool given)
	{
		if (staged && upMinutes >= 20.0 && !hotBusy)
		{
			if (!given)
			{
				return idleMinutes >= 5.0;
			}
			return true;
		}
		return false;
	}

	private static void QuietRestartIfIdle(bool given)
	{
		try
		{
			if (_announced.Length == 0 || App.ShuttingDown || _quietGoing || !QuietMoment(staged: true, (DateTime.UtcNow - StartedUtc).TotalMinutes, IdleMinutes(), HotFolders.Busy, given) || (DateTime.UtcNow - _lastHopUtc).TotalMinutes < 20.0)
			{
				return;
			}
			string text = RootDir();
			if (text != null && UpdateHold.Held(text, _announced, DateTime.UtcNow))
			{
				return;
			}
			Application app = Application.Current;
			if (app != null && ((DispatcherObject)app).Dispatcher.Invoke<bool>((Func<bool>)(() => !app.Windows.Cast<Window>().Any((Window w) => w.IsVisible) && (!(app.MainWindow is MainWindow mainWindow) || !mainWindow.LongJobRunning))))
			{
				_quietGoing = true;
				Telemetry.Log("updstage", "", "quiet restart to " + _announced + (given ? " (locked / back from sleep)" : ""));
				Telemetry.FlushNow(3000);
				if (((DispatcherObject)app).Dispatcher.Invoke<Went>((Func<Went>)(() => GoToNewer(_announced, tray: true, atStart: false))) != Went.Launcher)
				{
					_quietGoing = false;
				}
			}
		}
		catch
		{
		}
	}

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInput info);

	internal static double IdleMinutes()
	{
		try
		{
			LastInput info = new LastInput
			{
				Size = (uint)Marshal.SizeOf<LastInput>()
			};
			if (!GetLastInputInfo(ref info))
			{
				return 0.0;
			}
			return (double)((uint)Environment.TickCount - info.Time) / 60000.0;
		}
		catch
		{
			return 0.0;
		}
	}

	internal static string? NewerWaiting(string current)
	{
		return NewerWaitingIn(RootDir(), current);
	}

	internal static string? NewerWaitingIn(string? root, string current)
	{
		if (root == null)
		{
			return null;
		}
		try
		{
			(string, string)[] array = new (string, string)[2]
			{
				("pending.json", "Version"),
				("state.json", "Current")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				string path = Path.Combine(root, item);
				if (!File.Exists(path))
				{
					continue;
				}
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
				string text = (jsonDocument.RootElement.TryGetProperty(item2, out var value) ? (value.GetString() ?? "") : "");
				if (text.Length > 0 && IsNewer(text, current) && ReleaseFolder.IsComplete(Path.Combine(root, "app", text)) && !UpdateHold.Held(root, text, DateTime.UtcNow))
				{
					return text;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private static bool IsNewer(string candidate, string current)
	{
		if (Version.TryParse(candidate, out Version result) && Version.TryParse(current, out Version result2))
		{
			return result > result2;
		}
		return false;
	}

	public static void AnnounceApplied(string version)
	{
		if (version.Length > 0 && IsNewer(version, _current))
		{
			Announce(version, Array.Empty<string>());
		}
	}

	private static string? ShellCurrent(string root)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "state.json")));
			JsonElement value;
			return jsonDocument.RootElement.TryGetProperty("Current", out value) ? value.GetString() : null;
		}
		catch
		{
			return null;
		}
	}

	private static void Check()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			string root = RootDir();
			if (root == null)
			{
				Tell("noroot " + DateTime.UtcNow.ToString("yyyyMMdd"), "install not whole: launcher or update.config missing, no update check");
				return;
			}
			DateTime now = DateTime.UtcNow;
			if (_announced.Length > 0 && UpdateHold.Held(root, _announced, now))
			{
				_announced = "";
			}
			bool flag = TryReadPending(root, out string version, out string[] notes);
			string text = ShellCurrent(root);
			if (text != null && (!IsNewer(text, _current) || !ReleaseFolder.IsComplete(Path.Combine(root, "app", text)) || UpdateHold.Held(root, text, now)))
			{
				text = null;
			}
			string text2 = File.ReadAllText(Path.Combine(root, "update.config")).Trim().TrimEnd('/');
			string text3 = "";
			string text4 = "";
			string sha = "";
			string text5 = "";
			string[] notes2 = Array.Empty<string>();
			if (text2.StartsWith("http", StringComparison.OrdinalIgnoreCase))
			{
				string text6 = null;
				Exception ex = null;
				string[] array = Feeds(text2);
				foreach (string text7 in array)
				{
					try
					{
						string result = Http.GetStringAsync(text7 + "/updates.json?t=" + now.Ticks).GetAwaiter().GetResult();
						using (JsonDocument jsonDocument = JsonDocument.Parse(result))
						{
							if (!jsonDocument.RootElement.TryGetProperty("versions", out var _))
							{
								throw new FormatException("not the feed");
							}
						}
						text6 = result;
						text5 = text7;
					}
					catch (Exception ex2)
					{
						ex = ex2;
						continue;
					}
					break;
				}
				if (text6 == null)
				{
					if (++_feedMisses == 3)
					{
						Tell("feed " + now.ToString("yyyyMMdd"), "feed not reached 3 checks in a row (both addresses): " + (ex?.GetType().Name ?? "?"));
					}
				}
				else
				{
					_feedMisses = 0;
					if (!string.Equals(text5, text2, StringComparison.OrdinalIgnoreCase))
					{
						Tell("feed2 " + now.ToString("yyyyMMdd"), "feed answered on its second address only");
					}
					using JsonDocument jsonDocument2 = JsonDocument.Parse(text6);
					text3 = (jsonDocument2.RootElement.TryGetProperty("latest", out var value2) ? (value2.GetString() ?? "") : "");
					if (text3.Length > 0 && IsNewer(text3, _current))
					{
						foreach (JsonElement item in jsonDocument2.RootElement.GetProperty("versions").EnumerateArray())
						{
							if (!string.Equals(item.GetProperty("version").GetString(), text3, StringComparison.OrdinalIgnoreCase))
							{
								continue;
							}
							text4 = (item.TryGetProperty("url", out var value3) ? (value3.GetString() ?? "") : "");
							sha = (item.TryGetProperty("sha256", out var value4) ? (value4.GetString() ?? "") : "");
							if (item.TryGetProperty("notes", out var value5) && value5.ValueKind == JsonValueKind.Array)
							{
								notes2 = (from x in value5.EnumerateArray()
									select x.GetString() ?? "").ToArray();
							}
							break;
						}
					}
					if (text4.Length == 0)
					{
						text3 = "";
					}
				}
			}
			var (next, text8) = Decide(_current, (text3.Length > 0) ? text3 : null, flag ? version : null, text, (string v) => UpdateHold.Held(root, v, now));
			switch (next)
			{
			case Next.Announce:
				Announce(text8, (flag && UpdateHold.SameVersion(text8, version)) ? notes : Array.Empty<string>());
				break;
			case Next.Stage:
			{
				if (UpdateHold.SameVersion(_stageFailVer, text8) && now < _stageRetryUtc)
				{
					break;
				}
				if (Stage(root, text5, text8, text4, sha, notes2, out string why) && TryReadPending(root, out version, out notes))
				{
					_stageFailVer = "";
					_stageFails = 0;
					Tell("staged " + text8, "staged " + text8);
					Announce(version, notes);
					break;
				}
				if (!UpdateHold.SameVersion(_stageFailVer, text8))
				{
					_stageFailVer = text8;
					_stageFails = 0;
				}
				_stageFails++;
				_stageRetryUtc = now.AddMinutes((_stageFails == 1) ? 10 : ((_stageFails == 2) ? 30 : 120));
				Tell("failed " + text8 + " " + why, "failed " + text8 + ": " + why + ((_stageFails > 1) ? (" (try " + _stageFails + ")") : ""));
				break;
			}
			case Next.Held:
			{
				UpdateHold.Entry entry = UpdateHold.Read(root);
				Tell("held " + text8 + " " + now.ToString("yyyyMMdd"), "held " + text8 + ": it did not start on this PC " + (entry?.Fails ?? 0) + " times, next try after " + ((entry == null) ? "?" : UpdateHold.Until(entry).ToString("MM-dd HH:mm")) + " UTC");
				break;
			}
			}
			if (next != Next.Nothing && (now - StartedUtc).TotalHours >= 24.0)
			{
				Tell("behind " + now.ToString("yyyyMMdd"), "behind a day or more: on " + _current + ", " + text8 + " " + ((next == Next.Held) ? "is held" : ((next == Next.Stage && _announced.Length == 0) ? "could not be staged" : ("waits — " + WhyWaiting()))));
			}
		}
		catch
		{
		}
		finally
		{
			_busy = false;
		}
	}

	internal static string[] Feeds(string own)
	{
		List<string> list = new List<string> { own.TrimEnd('/') };
		string[] array = new string[2] { "https://printji.in/impose/releases", "https://www.sunderprinting.press/impose/releases" };
		foreach (string text in array)
		{
			if (!list.Contains(text, StringComparer.OrdinalIgnoreCase))
			{
				list.Add(text);
			}
		}
		return list.ToArray();
	}

	internal static (Next Do, string Version) Decide(string current, string? feedLatest, string? pending, string? shellCurrent, Func<string, bool> held)
	{
		string text = pending;
		if (shellCurrent != null && (text == null || IsNewer(shellCurrent, text)))
		{
			text = shellCurrent;
		}
		if (feedLatest != null && IsNewer(feedLatest, current) && (text == null || IsNewer(feedLatest, text)))
		{
			if (!held(feedLatest))
			{
				return (Do: Next.Stage, Version: feedLatest);
			}
			if (text == null)
			{
				return (Do: Next.Held, Version: feedLatest);
			}
			return (Do: Next.Announce, Version: text);
		}
		if (text == null)
		{
			return (Do: Next.Nothing, Version: "");
		}
		return (Do: Next.Announce, Version: text);
	}

	private static string WhyWaiting()
	{
		try
		{
			Application app = Application.Current;
			if (app == null)
			{
				return "no quiet moment yet";
			}
			return ((DispatcherObject)app).Dispatcher.Invoke<string>((Func<string>)(() =>
			{
				string result = ((!(app.MainWindow is MainWindow { LongJobRunning: not false })) ? ((!app.Windows.Cast<Window>().Any((Window w) => w.IsVisible)) ? ((!HotFolders.Busy) ? "no quiet moment yet" : "hot folders are busy") : "a window is open (asked once a day)") : "a job is running");
				return result;
			}));
		}
		catch
		{
			return "no quiet moment yet";
		}
	}

	private static void Announce(string version, string[] notes)
	{
		if (!string.Equals(_announced, version, StringComparison.OrdinalIgnoreCase))
		{
			_announced = version;
			UpdateReady?.Invoke(version, notes);
		}
	}

	private static bool TryReadPending(string root, out string version, out string[] notes)
	{
		version = "";
		notes = Array.Empty<string>();
		try
		{
			string path = Path.Combine(root, "pending.json");
			if (!File.Exists(path))
			{
				return false;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
			version = (jsonDocument.RootElement.TryGetProperty("Version", out var value) ? (value.GetString() ?? "") : "");
			if (jsonDocument.RootElement.TryGetProperty("Notes", out var value2) && value2.ValueKind == JsonValueKind.Array)
			{
				notes = (from x in value2.EnumerateArray()
					select x.GetString() ?? "").ToArray();
			}
			return version.Length > 0 && IsNewer(version, _current) && ReleaseFolder.IsComplete(Path.Combine(root, "app", version)) && !UpdateHold.Held(root, version, DateTime.UtcNow);
		}
		catch
		{
			return false;
		}
	}

	private static bool Stage(string root, string feed, string version, string url, string sha256, string[] notes, out string why)
	{
		why = "";
		string text = Path.Combine(root, "app", version);
		try
		{
			if (string.Equals(Path.GetFullPath(text), Path.GetFullPath(AppContext.BaseDirectory.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase))
			{
				why = "own folder";
				return false;
			}
			if (Directory.Exists(text))
			{
				if (ReleaseFolder.IsComplete(text))
				{
					WritePending(root, version, notes);
					return true;
				}
				if (ReleaseFolder.InUse(text))
				{
					why = "half folder in use";
					return false;
				}
			}
		}
		catch (Exception ex)
		{
			why = ex.GetType().Name;
			return false;
		}
		string text2 = Path.Combine(root, "dl");
		string text3 = DateTime.UtcNow.Ticks.ToString("x");
		string text4 = Path.Combine(text2, version + "_a" + text3 + ".zip");
		string text5 = Path.Combine(text2, version + "_ax" + text3);
		string text6 = "download";
		try
		{
			Directory.CreateDirectory(text2);
			string requestUri = (url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url : (feed + "/" + url.TrimStart('/')));
			byte[] result = Http.GetByteArrayAsync(requestUri).GetAwaiter().GetResult();
			text6 = "save";
			File.WriteAllBytes(text4, result);
			if (!string.IsNullOrEmpty(sha256))
			{
				text6 = "verify";
				using FileStream fileStream = File.OpenRead(text4);
				if (!string.Equals(Convert.ToHexString(SHA256.HashData(fileStream)).ToLowerInvariant(), sha256, StringComparison.OrdinalIgnoreCase))
				{
					fileStream.Dispose();
					TryDelete(text4);
					why = "checksum";
					return false;
				}
			}
			text6 = "unpack";
			ZipFile.ExtractToDirectory(text4, text5);
			if (!ReleaseFolder.IsComplete(text5))
			{
				Directory.Delete(text5, recursive: true);
				TryDelete(text4);
				why = "package not whole";
				return false;
			}
			if (Directory.Exists(text))
			{
				text6 = "replace";
				if (ReleaseFolder.IsComplete(text))
				{
					try
					{
						Directory.Delete(text5, recursive: true);
					}
					catch
					{
					}
					TryDelete(text4);
					WritePending(root, version, notes);
					return true;
				}
				if (ReleaseFolder.InUse(text))
				{
					Directory.Delete(text5, recursive: true);
					TryDelete(text4);
					why = "folder in use";
					return false;
				}
				string text7 = text + "." + text3 + ".old";
				Directory.Move(text, text7);
				try
				{
					Directory.Delete(text7, recursive: true);
				}
				catch
				{
				}
			}
			text6 = "move-in";
			ReleaseFolder.MoveIn(text5, text);
			TryDelete(text4);
			text6 = "pending";
			WritePending(root, version, notes);
			return true;
		}
		catch (Exception ex2)
		{
			string text8 = text6;
			string name = ex2.GetType().Name;
			bool flag = ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false);
			why = text8 + ": " + name + (flag ? (" 0x" + ex2.HResult.ToString("x8")) : "");
			try
			{
				if (Directory.Exists(text5))
				{
					Directory.Delete(text5, recursive: true);
				}
			}
			catch
			{
			}
			TryDelete(text4);
			return false;
		}
	}

	private static void WritePending(string root, string version, string[] notes)
	{
		File.WriteAllText(Path.Combine(root, "pending.json"), JsonSerializer.Serialize(new PendingStamp
		{
			Version = version,
			Notes = notes
		}, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
	}

	private static void TryDelete(string p)
	{
		try
		{
			File.Delete(p);
		}
		catch
		{
		}
	}

	private static string HopPath(string root)
	{
		return Path.Combine(root, "update_hop.json");
	}

	internal static bool WayBackSafe(string path)
	{
		return path.IndexOfAny(new char[5] { '"', '%', '^', '&', '!' }) < 0;
	}

	internal static HopNote? ReadHop(string root)
	{
		try
		{
			string path = HopPath(root);
			return File.Exists(path) ? JsonSerializer.Deserialize<HopNote>(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteHop(string root, HopNote h)
	{
		try
		{
			File.WriteAllText(HopPath(root), JsonSerializer.Serialize(h));
		}
		catch
		{
		}
	}

	internal static HopWay PlanHop(int triesSoFar)
	{
		if (triesSoFar >= 2)
		{
			if (triesSoFar >= 4)
			{
				return HopWay.Hold;
			}
			return HopWay.Direct;
		}
		return HopWay.Launcher;
	}

	internal static bool LeavingFor(string? version)
	{
		if (_leaveFor.Length > 0)
		{
			return UpdateHold.SameVersion(_leaveFor, version);
		}
		return false;
	}

	internal static void NoteStart(string root, string current, DateTime nowUtc)
	{
		HopNote hopNote = ReadHop(root);
		if (hopNote != null && !IsNewer(hopNote.To, current))
		{
			if (hopNote.Tries > 1)
			{
				Telemetry.Log("updstage", "", "on " + hopNote.To + " after " + hopNote.Tries + " tries");
			}
			TryDelete(HopPath(root));
		}
		UpdateHold.ClearUpTo(root, current);
		TryDelete(Path.Combine(root, "hop.wait"));
	}

	internal static Went GoToNewer(string version, bool tray, bool atStart)
	{
		try
		{
			string text = RootDir();
			if (text == null || version.Length == 0)
			{
				return Went.No;
			}
			DateTime utcNow = DateTime.UtcNow;
			if (UpdateHold.Held(text, version, utcNow))
			{
				return Went.No;
			}
			HopNote hopNote = ReadHop(text);
			int num = ((hopNote != null && UpdateHold.SameVersion(hopNote.To, version)) ? hopNote.Tries : 0);
			if (hopNote != null && hopNote.LastUtc != default(DateTime) && utcNow - hopNote.LastUtc > TimeSpan.FromDays(1))
			{
				num = 0;
			}
			switch (PlanHop(num))
			{
			case HopWay.Hold:
				UpdateHold.Write(text, version, Math.Max(2, num), utcNow);
				TryDelete(HopPath(text));
				if (UpdateHold.SameVersion(_announced, version))
				{
					_announced = "";
				}
				Telemetry.Log("updstage", "", "held " + version + ": " + num + " tries (launcher, then straight) did not bring it up — next try in 24 hours");
				return Went.No;
			case HopWay.Direct:
			{
				if (atStart)
				{
					return Went.No;
				}
				string text2 = Path.Combine(text, "app", version, "SunderImpose.exe");
				if (!ReleaseFolder.IsComplete(Path.Combine(text, "app", version)))
				{
					return Went.No;
				}
				WriteHop(text, new HopNote
				{
					To = version,
					Tries = num + 1,
					LastUtc = utcNow
				});
				_lastHopUtc = utcNow;
				Telemetry.Log("updstage", "", "straight start of " + version + " (try " + (num + 1) + "): the launcher did not bring it up");
				_leaveFor = version;
				Process p = Process.Start(new ProcessStartInfo
				{
					FileName = text2,
					Arguments = (tray ? "--tray" : ""),
					UseShellExecute = false,
					WorkingDirectory = Path.GetDirectoryName(text2)
				});
				if (p == null)
				{
					_leaveFor = "";
					return Went.No;
				}
				Task.Run(() =>
				{
					try
					{
						if (p.WaitForExit(120000) && !App.ShuttingDown)
						{
							_leaveFor = "";
							Telemetry.Log("updstage", "", "straight start of " + version + " ended by itself (code " + p.ExitCode + ")");
							if (!tray)
							{
								Application current = Application.Current;
								if (current != null)
								{
									((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
									{
										TrayIcon.RestoreMain();
									}), Array.Empty<object>());
								}
							}
						}
					}
					catch
					{
					}
				});
				return Went.Direct;
			}
			default:
				WriteHop(text, new HopNote
				{
					To = version,
					Tries = num + 1,
					LastUtc = utcNow
				});
				_lastHopUtc = utcNow;
				RestartViaLauncher(tray);
				return Went.Launcher;
			}
		}
		catch
		{
			return Went.No;
		}
	}

	internal static bool ApplyOnOpen()
	{
		try
		{
			if (_announced.Length == 0 || App.ShuttingDown || HotFolders.Busy)
			{
				return false;
			}
			Application current = Application.Current;
			if (current == null)
			{
				return false;
			}
			if (current.Windows.Cast<Window>().Any((Window w) => w.IsVisible))
			{
				return false;
			}
			if (current.MainWindow is MainWindow { LongJobRunning: not false })
			{
				return false;
			}
			if ((DateTime.UtcNow - _lastHopUtc).TotalMinutes < 3.0)
			{
				return false;
			}
			Telemetry.Log("updstage", "", "opened from the tray: moving to " + _announced + " first");
			Telemetry.FlushNow(2000);
			return GoToNewer(_announced, tray: false, atStart: false) != Went.No;
		}
		catch
		{
			return false;
		}
	}

	public static void ClaimPointerLater(bool startedByLauncher)
	{
		if (startedByLauncher)
		{
			return;
		}
		Task.Run(() =>
		{
			try
			{
				Thread.Sleep(60000);
				if (!App.ShuttingDown)
				{
					string text = RootDir();
					string text2 = AppContext.BaseDirectory.TrimEnd('\\');
					if (text != null && ClaimPointer(text, text2))
					{
						Telemetry.Log("updstage", "", "came up without the launcher: its pointer now names " + Path.GetFileName(text2));
					}
				}
			}
			catch
			{
			}
		});
	}

	internal static bool ClaimPointer(string root, string versionDir)
	{
		string fileName = Path.GetFileName(versionDir.TrimEnd('\\'));
		if ((object)UpdateHold.Parse(fileName) == null)
		{
			return false;
		}
		if (!string.Equals(Path.GetFullPath(Path.Combine(root, "app", fileName)), Path.GetFullPath(versionDir.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string text = Path.Combine(root, "state.json");
		string text2 = "";
		string text3 = "";
		try
		{
			if (File.Exists(text))
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(text));
				text2 = (jsonDocument.RootElement.TryGetProperty("Current", out var value) ? (value.GetString() ?? "") : "");
				text3 = (jsonDocument.RootElement.TryGetProperty("LastGood", out var value2) ? (value2.GetString() ?? "") : "");
			}
		}
		catch
		{
		}
		if (text2.Length > 0 && !IsNewer(fileName, text2))
		{
			return false;
		}
		string lastGood;
		if (text2.Length > 0 && ReleaseFolder.IsComplete(Path.Combine(root, "app", text2)))
		{
			lastGood = text2;
		}
		else
		{
			lastGood = ((text3.Length > 0 && ReleaseFolder.IsComplete(Path.Combine(root, "app", text3))) ? text3 : fileName);
		}
		string text4 = text + ".tmp";
		File.WriteAllText(text4, JsonSerializer.Serialize(new PointerStamp
		{
			Current = fileName,
			LastGood = lastGood
		}));
		File.Move(text4, text, overwrite: true);
		try
		{
			string path = Path.Combine(root, "pending.json");
			if (File.Exists(path))
			{
				using JsonDocument jsonDocument2 = JsonDocument.Parse(File.ReadAllText(path));
				if (!IsNewer(jsonDocument2.RootElement.TryGetProperty("Version", out var value3) ? (value3.GetString() ?? "") : "", fileName))
				{
					File.Delete(path);
				}
			}
		}
		catch
		{
		}
		return true;
	}

	public static void RestartToUpdate(bool tray = false)
	{
		string text = ((_announced.Length > 0) ? _announced : (NewerWaiting(_current) ?? ""));
		if (text.Length == 0)
		{
			RestartViaLauncher(tray);
		}
		else if (GoToNewer(text, tray, atStart: false) == Went.No)
		{
			Telemetry.Log("updstage", "", "restart to " + text + " asked, not possible now (held, or not whole on disk)");
		}
	}

	public static void RestartViaLauncher(bool tray = false)
	{
		string text = RootDir();
		if (text == null)
		{
			return;
		}
		string text2 = Path.Combine(text, "SunderImposeLauncher.exe");
		string text3 = Path.Combine(AppContext.BaseDirectory, "SunderImpose.exe");
		string text4 = Path.Combine(text, "hop.wait");
		string text5 = "";
		try
		{
			File.WriteAllText(text4, DateTime.UtcNow.ToString("o"));
			if (File.Exists(text3) && WayBackSafe(text4) && WayBackSafe(text3))
			{
				text5 = " & ping -n 180 127.0.0.1 >nul & if exist \"" + text4 + "\" (del \"" + text4 + "\" & start \"\" \"" + text3 + "\" --tray)";
			}
		}
		catch
		{
		}
		ProcessStartInfo processStartInfo = new ProcessStartInfo();
		processStartInfo.FileName = "cmd.exe";
		processStartInfo.Arguments = "/c timeout /t 1 /nobreak >nul & start \"\" \"" + text2 + "\"" + (tray ? " --tray" : "") + text5;
		processStartInfo.UseShellExecute = false;
		processStartInfo.CreateNoWindow = true;
		processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
		Process.Start(processStartInfo);
		Application.Current.Shutdown();
	}
}
