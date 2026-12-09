using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace SunderImpose;

public static class ReleaseFolder
{
	public static readonly string[] Essentials = new string[4] { "SunderImpose.exe", "SunderImpose.dll", "SunderImpose.runtimeconfig.json", "SunderImpose.deps.json" };

	private static EventWaitHandle? _marker;

	public static bool IsComplete(string dir)
	{
		return Missing(dir) == null;
	}

	public static void MoveIn(string unpacked, string target)
	{
		DateTime dateTime = DateTime.UtcNow.AddSeconds(20.0);
		Exception ex = null;
		int num = 1;
		while (true)
		{
			try
			{
				Directory.Move(unpacked, target);
				return;
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) && Directory.Exists(unpacked))
			{
				ex = ex2;
				if (Directory.Exists(target) || DateTime.UtcNow > dateTime)
				{
					break;
				}
				Thread.Sleep(Math.Min(400 * num, 2500));
				goto IL_0089;
			}
			IL_0089:
			num++;
		}
		try
		{
			CopyIn(unpacked, target);
		}
		catch (Exception ex3)
		{
			throw new IOException("the new files could not be put in place (" + ex?.Message + "; then: " + ex3.Message + ")", ex3);
		}
		try
		{
			Directory.Delete(unpacked, recursive: true);
		}
		catch
		{
		}
	}

	public static void CopyIn(string from, string to)
	{
		string text = Path.GetFullPath(from).TrimEnd('\\');
		Directory.CreateDirectory(to);
		string[] directories = Directory.GetDirectories(text, "*", SearchOption.AllDirectories);
		foreach (string text2 in directories)
		{
			Directory.CreateDirectory(Path.Combine(to, text2.Substring(text.Length + 1)));
		}
		string[] files = Directory.GetFiles(text, "*", SearchOption.AllDirectories);
		directories = files;
		foreach (string text3 in directories)
		{
			string destFileName = Path.Combine(to, text3.Substring(text.Length + 1));
			int num = 1;
			while (true)
			{
				try
				{
					File.Copy(text3, destFileName, overwrite: true);
				}
				catch (Exception ex) when (num < 12 && (ex is IOException || ex is UnauthorizedAccessException))
				{
					Thread.Sleep(250 * num);
					goto IL_00d1;
				}
				break;
				IL_00d1:
				num++;
			}
		}
		directories = files;
		foreach (string text4 in directories)
		{
			string text5 = Path.Combine(to, text4.Substring(text.Length + 1));
			if (!File.Exists(text5) || new FileInfo(text5).Length != new FileInfo(text4).Length)
			{
				throw new IOException("copy is short of " + Path.GetFileName(text4));
			}
		}
	}

	public static string? Missing(string dir)
	{
		try
		{
			if (!Directory.Exists(dir))
			{
				return Essentials[0];
			}
			string[] essentials = Essentials;
			foreach (string text in essentials)
			{
				if (!File.Exists(Path.Combine(dir, text)))
				{
					return text;
				}
			}
			return null;
		}
		catch
		{
			return Essentials[0];
		}
	}

	public static int[] RunningFrom(string dir)
	{
		List<int> list = new List<int>();
		string value;
		try
		{
			value = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
		}
		catch
		{
			return list.ToArray();
		}
		Process[] processesByName;
		try
		{
			processesByName = Process.GetProcessesByName("SunderImpose");
		}
		catch
		{
			return list.ToArray();
		}
		Process[] array = processesByName;
		foreach (Process process in array)
		{
			try
			{
				string text = process.MainModule?.FileName;
				if (text != null && text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
				{
					list.Add(process.Id);
				}
			}
			catch
			{
				list.Add(process.Id);
			}
			finally
			{
				try
				{
					process.Dispose();
				}
				catch
				{
				}
			}
		}
		if (list.Count == 0 && MarkerHeld(dir))
		{
			list.Add(0);
		}
		return list.ToArray();
	}

	private static string MarkerName(string dir)
	{
		string text = Path.GetFullPath(dir).TrimEnd('\\').ToLowerInvariant();
		uint num = 2166136261u;
		string text2 = text;
		foreach (char c in text2)
		{
			num ^= c;
			num *= 16777619;
		}
		return "Local\\SunderAI_RunsFrom_" + num.ToString("x8");
	}

	public static void HoldMarker(string dir)
	{
		try
		{
			if (_marker == null)
			{
				_marker = new EventWaitHandle(initialState: false, EventResetMode.ManualReset, MarkerName(dir));
			}
		}
		catch
		{
		}
	}

	public static IDisposable? Claim(string dir)
	{
		try
		{
			return new EventWaitHandle(initialState: false, EventResetMode.ManualReset, MarkerName(dir));
		}
		catch
		{
			return null;
		}
	}

	private static bool MarkerHeld(string dir)
	{
		try
		{
			if (EventWaitHandle.TryOpenExisting(MarkerName(dir), out EventWaitHandle result))
			{
				result.Dispose();
				return true;
			}
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
		catch
		{
		}
		return false;
	}

	public static bool InUse(string dir)
	{
		return RunningFrom(dir).Length != 0;
	}
}
