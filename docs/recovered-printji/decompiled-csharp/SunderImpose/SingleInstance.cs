using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace SunderImpose;

internal static class SingleInstance
{
	public enum Outcome
	{
		Primary,
		HandedOver,
		StaysOld
	}

	public sealed class Request
	{
		public string Kind { get; set; } = "show";

		public string? Module { get; set; }

		public string? File { get; set; }

		public List<string>? Files { get; set; }

		public string? Version { get; set; }

		public DateTime Utc { get; set; }
	}

	private sealed class Info
	{
		public string Version { get; set; } = "";

		public int Pid { get; set; }

		public DateTime StartedUtc { get; set; }
	}

	private const string MutexName = "Local\\SunderAI_Main";

	private const string EventName = "Local\\SunderAI_ShowMain";

	private static Mutex? _mutex;

	private static EventWaitHandle? _event;

	internal static string? TestDataDir;

	private static string DataDir => TestDataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");

	private static string InfoPath => Path.Combine(DataDir, "instance.json");

	public static Outcome Claim(string myVersion, LaunchArgs launch, Request? handoff = null)
	{
		try
		{
			_mutex = new Mutex(initiallyOwned: true, "Local\\SunderAI_Main", out var createdNew);
			if (createdNew)
			{
				BecomePrimary(myVersion);
				return Outcome.Primary;
			}
		}
		catch
		{
			return Outcome.Primary;
		}
		string text = ReadHolderVersion();
		bool flag = text != null && Version.TryParse(Trim(myVersion), out Version result) && Version.TryParse(Trim(text), out Version result2) && result > result2;
		if (launch.Tray && !flag)
		{
			return Outcome.HandedOver;
		}
		if (flag)
		{
			Post(new Request
			{
				Kind = "newer",
				Version = myVersion
			});
			if (WaitForMutex(TimeSpan.FromSeconds(40L)))
			{
				BecomePrimary(myVersion);
				return Outcome.Primary;
			}
			if (!launch.Tray)
			{
				Post(new Request
				{
					Kind = "show"
				});
			}
			return Outcome.StaysOld;
		}
		if (handoff != null)
		{
			Post(handoff);
		}
		else if (launch.Payload.Length >= 3 && launch.Payload[0].Equals("--open-module", StringComparison.OrdinalIgnoreCase))
		{
			Post(new Request
			{
				Kind = "open",
				Module = launch.Payload[1],
				File = launch.Payload[2]
			});
		}
		else
		{
			Post(new Request
			{
				Kind = "show"
			});
		}
		return Outcome.HandedOver;
	}

	private static string Trim(string v)
	{
		if (v.Count((char c) => c == '.') != 3 || !v.EndsWith(".0"))
		{
			return v;
		}
		return v.Substring(0, v.Length - 2);
	}

	private static bool WaitForMutex(TimeSpan t)
	{
		try
		{
			return _mutex.WaitOne(t);
		}
		catch (AbandonedMutexException)
		{
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void BecomePrimary(string version)
	{
		try
		{
			Directory.CreateDirectory(DataDir);
			File.WriteAllText(InfoPath, JsonSerializer.Serialize(new Info
			{
				Version = version,
				Pid = Environment.ProcessId,
				StartedUtc = DateTime.UtcNow
			}));
		}
		catch
		{
		}
		try
		{
			_event = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\SunderAI_ShowMain");
			Thread thread = new Thread(() =>
			{
				while (true)
				{
					try
					{
						_event.WaitOne();
					}
					catch
					{
						break;
					}
					foreach (Request req in TakeRequests())
					{
						try
						{
							Application current = Application.Current;
							if (current != null)
							{
								((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
								{
									Handle(req);
								}), Array.Empty<object>());
							}
						}
						catch
						{
						}
					}
				}
			});
			thread.IsBackground = true;
			thread.Name = "single-instance";
			thread.Start();
		}
		catch
		{
		}
	}

	private static void Post(Request r)
	{
		try
		{
			WriteRequest(r);
			for (int i = 0; i < 25; i++)
			{
				try
				{
					using EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting("Local\\SunderAI_ShowMain");
					eventWaitHandle.Set();
					break;
				}
				catch (WaitHandleCannotBeOpenedException)
				{
					Thread.Sleep(200);
				}
			}
		}
		catch
		{
		}
	}

	internal static string WriteRequest(Request r)
	{
		r.Utc = DateTime.UtcNow;
		Directory.CreateDirectory(DataDir);
		string text = Path.Combine(DataDir, $"instance_request_{DateTime.UtcNow.Ticks}_{Environment.ProcessId}.json");
		string text2 = text + ".tmp";
		File.WriteAllText(text2, JsonSerializer.Serialize(r));
		File.Move(text2, text, overwrite: true);
		return text;
	}

	internal static List<Request> TakeRequests()
	{
		List<Request> list = new List<Request>();
		try
		{
			foreach (string item in Directory.GetFiles(DataDir, "instance_request*.json").OrderBy((string f) => f, StringComparer.Ordinal))
			{
				Request request = null;
				try
				{
					request = JsonSerializer.Deserialize<Request>(File.ReadAllText(item));
				}
				catch
				{
				}
				try
				{
					File.Delete(item);
				}
				catch
				{
				}
				if (request != null && (DateTime.UtcNow - request.Utc).TotalMinutes <= 2.0)
				{
					list.Add(request);
				}
			}
		}
		catch
		{
		}
		if (list.Count == 0)
		{
			list.Add(new Request());
		}
		return list;
	}

	private static string? ReadHolderVersion()
	{
		try
		{
			return JsonSerializer.Deserialize<Info>(File.ReadAllText(InfoPath))?.Version;
		}
		catch
		{
			return null;
		}
	}

	private static void Handle(Request r)
	{
		if (App.ShuttingDown)
		{
			return;
		}
		string kind = r.Kind;
		bool flag = ((kind == "open" || kind == "newer") ? true : false);
		using (UiActivity.Mark("instance." + (flag ? r.Kind : "show")))
		{
			MainWindow mainWindow = Application.Current?.MainWindow as MainWindow;
			kind = r.Kind;
			if (!(kind == "open"))
			{
				if (kind == "newer")
				{
					if (mainWindow == null || !mainWindow.IsVisible || UpdateService.LeavingFor(r.Version))
					{
						App.ExitNow();
						return;
					}
					TrayIcon.RestoreMain();
					UpdateService.AnnounceApplied(r.Version ?? "");
				}
				else
				{
					TrayIcon.RestoreMain();
				}
			}
			else
			{
				App.PendingOpenModule = r.Module;
				App.PendingOpenFile = r.File;
				TrayIcon.RestoreMain();
				(Application.Current?.MainWindow as MainWindow)?.ApplyPendingOpen();
			}
		}
	}
}
