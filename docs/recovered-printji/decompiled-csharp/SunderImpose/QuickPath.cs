using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SunderImpose;

internal static class QuickPath
{
	public const int WaitMs = 250;

	private const int FreshMs = 5000;

	private static readonly ConcurrentDictionary<string, (bool There, long At)> Known = new ConcurrentDictionary<string, (bool, long)>(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<string, Task<bool>> Asking = new ConcurrentDictionary<string, Task<bool>>(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<char, (bool Remote, long At)> Drives = new ConcurrentDictionary<char, (bool, long)>();

	public static bool FileExists(string? path, int waitMs = 250)
	{
		return Ask(path, dir: false, waitMs);
	}

	public static bool DirExists(string? path, int waitMs = 250)
	{
		return Ask(path, dir: true, waitMs);
	}

	public static bool IsRemote(string path)
	{
		if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
		{
			return true;
		}
		if (path.Length < 2 || path[1] != ':' || !char.IsLetter(path[0]))
		{
			return false;
		}
		char c = char.ToUpperInvariant(path[0]);
		long tickCount = Environment.TickCount64;
		if (Drives.TryGetValue(c, out (bool, long) value) && tickCount - value.Item2 < 60000)
		{
			return value.Item1;
		}
		bool flag;
		try
		{
			flag = GetDriveTypeW(c + ":\\") == 4;
		}
		catch
		{
			flag = false;
		}
		Drives[c] = (flag, tickCount);
		return flag;
	}

	private static bool Ask(string? path, bool dir, int waitMs)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}
		if (!IsRemote(path))
		{
			if (!dir)
			{
				return File.Exists(path);
			}
			return Directory.Exists(path);
		}
		string key = (dir ? "d|" : "f|") + path;
		long tickCount = Environment.TickCount64;
		if (Known.TryGetValue(key, out (bool, long) value) && tickCount - value.Item2 < 5000)
		{
			return value.Item1;
		}
		if (!Asking.TryGetValue(key, out Task<bool> value2) || value2.IsCompleted)
		{
			value2 = Task.Run(() =>
			{
				bool flag;
				try
				{
					flag = (dir ? Directory.Exists(path) : File.Exists(path));
				}
				catch
				{
					flag = false;
				}
				Known[key] = (flag, Environment.TickCount64);
				return flag;
			});
			Asking[key] = value2;
		}
		try
		{
			if (waitMs > 0 && value2.Wait(waitMs))
			{
				return value2.Result;
			}
		}
		catch
		{
		}
		if (Known.TryGetValue(key, out value))
		{
			return value.Item1;
		}
		return false;
	}

	public static void Forget(string path)
	{
		Known.TryRemove("f|" + path, out (bool, long) value);
		Known.TryRemove("d|" + path, out value);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern uint GetDriveTypeW(string root);
}
