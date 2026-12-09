using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace SunderImpose;

public static class HotFolders
{
	private static readonly object Gate = new object();

	private static readonly Dictionary<string, (HotFolder Cfg, FileSystemWatcher Watcher)> Watching = new Dictionary<string, (HotFolder, FileSystemWatcher)>();

	private static readonly BlockingCollection<(HotFolder Cfg, string Path)> Queue = new BlockingCollection<(HotFolder, string)>();

	private static readonly HashSet<string> Pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static Thread? _worker;

	private static List<HotLogEntry>? _log;

	private static HashSet<string>? _done;

	internal static string? TestDataDir;

	internal static Func<string, Preset?>? TestPresets;

	private static readonly object ApplyOne = new object();

	private static string DataDir => TestDataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");

	private static string LogPath => Path.Combine(DataDir, "hotfolders_log.json");

	private static string DonePath => Path.Combine(DataDir, "hotfolders_done.json");

	public static int WatchingCount
	{
		get
		{
			lock (Gate)
			{
				return Watching.Count;
			}
		}
	}

	public static bool Busy
	{
		get
		{
			lock (Gate)
			{
				return Pending.Count > 0;
			}
		}
	}

	public static event Action? Changed;

	public static bool IsWatching(string id)
	{
		lock (Gate)
		{
			return Watching.ContainsKey(id);
		}
	}

	public static void Apply(IEnumerable<HotFolder>? folders)
	{
		List<HotFolder> list = (folders ?? Enumerable.Empty<HotFolder>()).Where((HotFolder f) => f != null && f.On && !string.IsNullOrWhiteSpace(f.Folder)).ToList();
		lock (ApplyOne)
		{
			List<FileSystemWatcher> list2 = new List<FileSystemWatcher>();
			List<HotFolder> list3 = new List<HotFolder>();
			lock (Gate)
			{
				foreach (string id in Watching.Keys.ToList())
				{
					if (!list.Any((HotFolder f) => f.Id == id))
					{
						list2.Add(Watching[id].Watcher);
						Watching.Remove(id);
					}
				}
				foreach (HotFolder item in list)
				{
					if (Watching.TryGetValue(item.Id, out (HotFolder, FileSystemWatcher) value))
					{
						if (HotFolder.SamePath(value.Item1.Folder, item.Folder))
						{
							Watching[item.Id] = (item.Clone(), value.Item2);
							continue;
						}
						list2.Add(value.Item2);
						Watching.Remove(item.Id);
					}
					list3.Add(item);
				}
			}
			foreach (FileSystemWatcher item2 in list2)
			{
				try
				{
					item2.Dispose();
				}
				catch
				{
				}
			}
			foreach (HotFolder item3 in list3)
			{
				FileSystemWatcher fileSystemWatcher = null;
				try
				{
					if (!Directory.Exists(item3.Folder))
					{
						continue;
					}
					HotFolder cfg = item3.Clone();
					fileSystemWatcher = new FileSystemWatcher(item3.Folder)
					{
						IncludeSubdirectories = false,
						NotifyFilter = (NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite)
					};
					fileSystemWatcher.Created += (object _, FileSystemEventArgs e) =>
					{
						Arrived(cfg.Id, e.FullPath);
					};
					fileSystemWatcher.Renamed += (object _, RenamedEventArgs e) =>
					{
						Arrived(cfg.Id, e.FullPath);
					};
					fileSystemWatcher.Error += (object _, ErrorEventArgs _) =>
					{
					};
					lock (Gate)
					{
						Watching[item3.Id] = (cfg, fileSystemWatcher);
					}
					fileSystemWatcher.EnableRaisingEvents = true;
					fileSystemWatcher = null;
					foreach (string item4 in Directory.EnumerateFiles(item3.Folder, "*", SearchOption.TopDirectoryOnly))
					{
						Arrived(cfg.Id, item4);
					}
				}
				catch
				{
				}
				finally
				{
					try
					{
						fileSystemWatcher?.Dispose();
					}
					catch
					{
					}
				}
			}
			lock (Gate)
			{
				if (Watching.Count > 0 && _worker == null)
				{
					_worker = new Thread(Work)
					{
						IsBackground = true,
						Name = "Hot folders",
						Priority = ThreadPriority.BelowNormal
					};
					_worker.Start();
				}
			}
		}
	}

	public static void ApplySoon(IEnumerable<HotFolder>? folders)
	{
		List<HotFolder> copy = (folders ?? Enumerable.Empty<HotFolder>()).Select((HotFolder f) => f.Clone()).ToList();
		Task.Run(() =>
		{
			try
			{
				Apply(copy);
			}
			catch
			{
			}
			try
			{
				Changed?.Invoke();
			}
			catch
			{
			}
		});
	}

	public static void StopAll()
	{
		Apply(null);
	}

	private static bool Matches(string path, string mask)
	{
		string fileName = Path.GetFileName(path);
		if (fileName.StartsWith("~") || fileName.StartsWith("."))
		{
			return false;
		}
		string[] array = (string.IsNullOrWhiteSpace(mask) ? "*.pdf" : mask).Split(new char[3] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			string pattern = "^" + Regex.Escape(text.Trim()).Replace("\\*", ".*").Replace("\\?", ".") + "$";
			if (Regex.IsMatch(fileName, pattern, RegexOptions.IgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static void Arrived(string folderId, string path)
	{
		HotFolder hotFolder;
		lock (Gate)
		{
			object obj;
			if (Watching.TryGetValue(folderId, out (HotFolder, FileSystemWatcher) value))
			{
				(obj, _) = value;
			}
			else
			{
				obj = null;
			}
			hotFolder = (HotFolder)obj;
		}
		if (hotFolder == null || !Matches(path, hotFolder.Mask) || Directory.Exists(path))
		{
			return;
		}
		lock (Gate)
		{
			if (!Pending.Add(path))
			{
				return;
			}
		}
		Queue.Add((hotFolder, path));
	}

	private static void Work()
	{
		foreach (var (hotFolder, text) in Queue.GetConsumingEnumerable())
		{
			try
			{
				bool flag;
				lock (Gate)
				{
					flag = Watching.ContainsKey(hotFolder.Id);
				}
				if (flag && Settle(text, Math.Clamp(hotFolder.WaitSeconds, 1, 600)))
				{
					Process(hotFolder, text);
				}
			}
			catch
			{
			}
			finally
			{
				lock (Gate)
				{
					Pending.Remove(text);
				}
			}
		}
	}

	private static bool Settle(string path, int seconds)
	{
		long num = -1L;
		DateTime dateTime = default;
		DateTime utcNow = DateTime.UtcNow;
		DateTime dateTime2 = DateTime.UtcNow.AddMinutes(30.0);
		while (DateTime.UtcNow < dateTime2)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(path);
				if (!fileInfo.Exists)
				{
					return false;
				}
				if (fileInfo.Length != num || fileInfo.LastWriteTimeUtc != dateTime)
				{
					num = fileInfo.Length;
					dateTime = fileInfo.LastWriteTimeUtc;
					utcNow = DateTime.UtcNow;
				}
				else if (num > 0 && (DateTime.UtcNow - utcNow).TotalSeconds >= (double)seconds)
				{
					using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
					{
					}
					return true;
				}
			}
			catch
			{
				utcNow = DateTime.UtcNow;
			}
			Thread.Sleep((TestDataDir == null) ? 500 : 100);
		}
		return false;
	}

	private static string Key(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return path.ToLowerInvariant() + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks;
		}
		catch
		{
			return path.ToLowerInvariant();
		}
	}

	internal static HotLogEntry Process(HotFolder cfg, string path)
	{
		string text = Key(path);
		lock (Gate)
		{
			if (_done == null)
			{
				_done = DataSafety.LoadJson<HashSet<string>>(DonePath) ?? new HashSet<string>();
			}
			if (_done.Contains(text))
			{
				return new HotLogEntry
				{
					State = "skipped",
					File = Path.GetFileName(path),
					Text = "already done"
				};
			}
		}
		HotLogEntry hotLogEntry = new HotLogEntry
		{
			At = DateTime.Now,
			FolderId = cfg.Id,
			Folder = cfg.Label(),
			File = Path.GetFileName(path),
			State = "waiting",
			Text = "Imposing…"
		};
		Changed?.Invoke();
		Preset preset = null;
		string text3;
		try
		{
			string text2 = Path.ChangeExtension(path, ".sunderpreset");
			if (cfg.PresetFileWins && File.Exists(text2))
			{
				preset = ReadPresetFile(text2);
			}
			if (preset == null)
			{
				preset = ((TestPresets != null) ? TestPresets(cfg.PresetId) : PresetStore.MergeFactory().FirstOrDefault((Preset p) => p.Id == cfg.PresetId));
			}
			if (preset == null)
			{
				text3 = "The folder's preset no longer exists — pick one in Hot folders.";
			}
			else if (!PresetRunner.LicenceAllows(App.License, PresetRunner.ModuleIdFor(preset)))
			{
				text3 = "Your licence does not include the " + PresetRunner.ModuleIdFor(preset) + " module this preset uses.";
			}
			else
			{
				PresetRunner.RunResult runResult = PresetRunner.RunWith(preset, path, new PresetRunner.RunOptions
				{
					OutDir = cfg.OutDir(),
					NamePattern = (string.IsNullOrWhiteSpace(cfg.NamePattern) ? "{name}_{preset}" : cfg.NamePattern),
					Source = "hot",
					Check = true,
					SkipProblems = false
				});
				if (runResult.Ok)
				{
					string text4 = AfterwardsOk(cfg, path);
					hotLogEntry.State = ((runResult.Note.Length > 0) ? "note" : "ok");
					hotLogEntry.Text = Path.Combine(Path.GetFileName(Path.GetDirectoryName(runResult.OutPath) ?? ""), Path.GetFileName(runResult.OutPath)) + " · " + runResult.Message + text4 + ((runResult.Note.Length > 0) ? (" · Look: " + runResult.Note) : "");
					Finish(hotLogEntry, File.Exists(path) ? text : null);
					Tell(cfg.Label(), Path.GetFileName(path) + " is ready — " + runResult.Message + ".");
					return hotLogEntry;
				}
				text3 = runResult.Message;
			}
		}
		catch (Exception ex)
		{
			text3 = ex.Message;
		}
		hotLogEntry.State = "failed";
		hotLogEntry.Text = text3 + Failed(cfg, path, text3);
		Finish(hotLogEntry, File.Exists(path) ? text : null);
		Tell(cfg.Label(), Path.GetFileName(path) + " could not be imposed — " + text3);
		return hotLogEntry;
	}

	private static Preset? ReadPresetFile(string file)
	{
		try
		{
			string text = File.ReadAllText(file).TrimStart();
			if (text.StartsWith("["))
			{
				return JsonSerializer.Deserialize<List<Preset>>(text)?.FirstOrDefault();
			}
			return JsonSerializer.Deserialize<Preset>(text);
		}
		catch
		{
			return null;
		}
	}

	private static string Unique(string dir, string name)
	{
		Directory.CreateDirectory(dir);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		string extension = Path.GetExtension(name);
		string text = Path.Combine(dir, name);
		int num = 2;
		while (File.Exists(text) && num < 1000)
		{
			text = Path.Combine(dir, $"{fileNameWithoutExtension} ({num}){extension}");
			num++;
		}
		return text;
	}

	private static string AfterwardsOk(HotFolder cfg, string path)
	{
		try
		{
			switch (cfg.After)
			{
			case 1:
				File.Move(path, Unique(Path.Combine(cfg.Folder, "Done"), Path.GetFileName(path)));
				return " · original moved to Done";
			case 2:
				File.Delete(path);
				return " · original deleted";
			default:
				return "";
			}
		}
		catch (Exception ex)
		{
			return " · the original could not be moved (" + ex.Message + ")";
		}
	}

	private static string Failed(HotFolder cfg, string path, string why)
	{
		if (!cfg.FailedFolder)
		{
			return "";
		}
		try
		{
			string text = Unique(Path.Combine(cfg.Folder, "Failed"), Path.GetFileName(path));
			File.Move(path, text);
			File.WriteAllText(Path.ChangeExtension(text, ".txt"), $"PrintJi could not impose {Path.GetFileName(path)} ({DateTime.Now:d MMM yyyy, h:mm tt}).\r\n\r\n{why}\r\n\r\nFix the file and copy it into the folder again.\r\n");
			return " · moved to Failed with a note";
		}
		catch
		{
			return "";
		}
	}

	private static void Finish(HotLogEntry e, string? key)
	{
		lock (Gate)
		{
			if (key != null)
			{
				if (_done == null)
				{
					_done = new HashSet<string>();
				}
				_done.Add(key);
				if (_done.Count > 5000)
				{
					_done = new HashSet<string>(_done.Skip(_done.Count - 4000));
				}
				try
				{
					DataSafety.SaveJson(DonePath, _done);
				}
				catch
				{
				}
			}
			List<HotLogEntry> list = LoadLog();
			list.Insert(0, e);
			if (list.Count > 300)
			{
				list.RemoveRange(300, list.Count - 300);
			}
			try
			{
				DataSafety.SaveJson(LogPath, list);
			}
			catch
			{
			}
		}
		Changed?.Invoke();
	}

	private static List<HotLogEntry> LoadLog()
	{
		if (_log == null)
		{
			_log = DataSafety.LoadJson<List<HotLogEntry>>(LogPath) ?? new List<HotLogEntry>();
		}
		return _log;
	}

	public static List<HotLogEntry> Log(int max = 100)
	{
		lock (Gate)
		{
			return LoadLog().Take(max).ToList();
		}
	}

	public static int DoneToday(string? folderId = null)
	{
		lock (Gate)
		{
			return Enumerable.Count(LoadLog(), (HotLogEntry e) =>
			{
				bool flag = e.At.Date == DateTime.Today;
				if (flag)
				{
					string state = e.State;
					bool flag2 = ((state == "ok" || state == "note") ? true : false);
					flag = flag2;
				}
				return flag && (folderId == null || e.FolderId == folderId);
			});
		}
	}

	public static DateTime? LastAt(string folderId)
	{
		lock (Gate)
		{
			return LoadLog().FirstOrDefault((HotLogEntry e) => e.FolderId == folderId)?.At;
		}
	}

	private static void Tell(string title, string text)
	{
		if (TestDataDir != null)
		{
			return;
		}
		try
		{
			Application current = Application.Current;
			if (current != null)
			{
				((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
				{
					TrayIcon.Balloon("Hot folder · " + title, text, 5000);
				}), Array.Empty<object>());
			}
		}
		catch
		{
		}
	}

	internal static void ResetForTest()
	{
		lock (Gate)
		{
			_log = null;
			_done = null;
		}
	}
}
