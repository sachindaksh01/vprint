using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

public static class Drafts
{
	private static readonly object Gate;

	private static string _root;

	private static Dictionary<string, Dictionary<string, string>>? _all;

	private static Timer? _writer;

	private static bool _dirty;

	private static string FilePath => Path.Combine(_root, "drafts.json");

	private static string FilesDir => Path.Combine(_root, "files");

	private static Dictionary<string, Dictionary<string, string>> All
	{
		get
		{
			if (_all != null)
			{
				return _all;
			}
			_all = DataSafety.LoadJson<Dictionary<string, Dictionary<string, string>>>(FilePath) ?? new Dictionary<string, Dictionary<string, string>>();
			return _all;
		}
	}

	public static event Action<string>? Changed;

	static Drafts()
	{
		Gate = new object();
		_root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "drafts");
		AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) =>
		{
			try
			{
				Flush();
			}
			catch
			{
			}
		};
	}

	public static Dictionary<string, string>? Get(string key)
	{
		lock (Gate)
		{
			Dictionary<string, string> value;
			return All.TryGetValue(key, out value) ? new Dictionary<string, string>(value) : null;
		}
	}

	public static bool Has(string key)
	{
		lock (Gate)
		{
			return All.ContainsKey(key);
		}
	}

	public static List<(string Key, Dictionary<string, string> Fields)> WithPrefix(string prefix)
	{
		lock (Gate)
		{
			return (from kv in All
				where kv.Key.StartsWith(prefix, StringComparison.Ordinal)
				select (Key: kv.Key, new Dictionary<string, string>(kv.Value))).ToList();
		}
	}

	public static void Set(string key, Dictionary<string, string> fields)
	{
		Dictionary<string, string> kept = fields.Where((KeyValuePair<string, string> f) => !IsEmpty(f.Value)).ToDictionary((KeyValuePair<string, string> f) => f.Key, (KeyValuePair<string, string> f) => f.Value);
		if (kept.Count == 0)
		{
			Clear(key);
			return;
		}
		lock (Gate)
		{
			if (All.TryGetValue(key, out Dictionary<string, string> value) && value.Count == kept.Count && value.All((KeyValuePair<string, string> o) => kept.TryGetValue(o.Key, out var value2) && value2 == o.Value))
			{
				return;
			}
			All[key] = kept;
			ScheduleWrite();
		}
		RaiseChanged(key);
	}

	public static void Clear(string key)
	{
		lock (Gate)
		{
			if (!All.Remove(key))
			{
				return;
			}
			ScheduleWrite();
		}
		RaiseChanged(key);
	}

	public static string Keep(string path)
	{
		try
		{
			string value = Path.GetFullPath(TempFiles.Dir).TrimEnd('\\') + "\\";
			if (!Path.GetFullPath(path).StartsWith(value, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
			{
				return path;
			}
			Directory.CreateDirectory(FilesDir);
			string text = Path.Combine(FilesDir, Guid.NewGuid().ToString("N").Substring(0, 8) + "_" + Path.GetFileName(path));
			File.Copy(path, text, overwrite: true);
			File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
			return text;
		}
		catch
		{
			return path;
		}
	}

	public static string Field(Dictionary<string, string>? d, string name)
	{
		if (d == null || !d.TryGetValue(name, out string value))
		{
			return "";
		}
		return value;
	}

	public static string List(IEnumerable<string> items)
	{
		return JsonSerializer.Serialize(items.ToList());
	}

	public static List<string> ReadList(string json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return new List<string>();
		}
		try
		{
			return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	public static string Json<T>(T value)
	{
		return JsonSerializer.Serialize(value);
	}

	public static T? ReadJson<T>(string json) where T : class
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<T>(json);
		}
		catch
		{
			return null;
		}
	}

	private static bool IsEmpty(string? v)
	{
		if (!string.IsNullOrWhiteSpace(v) && !(v == "[]"))
		{
			return v == "{}";
		}
		return true;
	}

	private static void ScheduleWrite()
	{
		_dirty = true;
		if (_writer == null)
		{
			_writer = new Timer((object? _) =>
			{
				Flush();
			}, null, -1, -1);
		}
		_writer.Change(400, -1);
	}

	public static void Flush()
	{
		lock (Gate)
		{
			if (_dirty && _all != null)
			{
				_dirty = false;
				DataSafety.SaveJson(FilePath, _all);
				SweepFiles();
			}
		}
	}

	private static void SweepFiles()
	{
		try
		{
			if (!Directory.Exists(FilesDir))
			{
				return;
			}
			string text = JsonSerializer.Serialize(_all);
			string[] files = Directory.GetFiles(FilesDir);
			foreach (string path in files)
			{
				string fileName = Path.GetFileName(path);
				if (!text.Contains(fileName, StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1.0))
				{
					try
					{
						File.Delete(path);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	private static void RaiseChanged(string key)
	{
		try
		{
			Changed?.Invoke(key);
		}
		catch
		{
		}
	}

	internal static void UseFolder(string dir)
	{
		lock (Gate)
		{
			Flush();
			_root = dir;
			_all = null;
			_dirty = false;
		}
		string full = Path.GetFullPath(dir);
		string fullPath = Path.GetFullPath(Path.GetTempPath());
		if (!full.StartsWith(fullPath, StringComparison.OrdinalIgnoreCase) || full.Length <= fullPath.Length)
		{
			return;
		}
		AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) =>
		{
			try
			{
				lock (Gate)
				{
					_dirty = false;
				}
				if (Directory.Exists(full))
				{
					Directory.Delete(full, recursive: true);
				}
			}
			catch
			{
			}
		};
	}

	internal static void Reload()
	{
		lock (Gate)
		{
			Flush();
			_all = null;
		}
	}
}
