using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace SunderImpose;

internal static class OutputFile
{
	private const string InUseText = "That file is open in another program (like Adobe Reader), so Windows would not let it be replaced. Close it there and export again, or save under another name.";

	public static bool InUse(Exception? ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			bool flag = ex2 is IOException;
			if (flag)
			{
				int num = ex2.HResult & 0xFFFF;
				bool flag2 = (uint)(num - 32) <= 1u;
				flag = flag2;
			}
			if (flag)
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsLocked(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return false;
			}
			using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
			{
				return false;
			}
		}
		catch (Exception ex) when (InUse(ex))
		{
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static string NextFree(string path, params string[] alsoExt)
	{
		string path2 = Path.GetDirectoryName(path) ?? "";
		string text = Path.GetFileNameWithoutExtension(path);
		string extension = Path.GetExtension(path);
		int num = 2;
		Match match = Regex.Match(text, "^(.*) \\((\\d{1,3})\\)$");
		if (match.Success)
		{
			text = match.Groups[1].Value;
			num = int.Parse(match.Groups[2].Value) + 1;
		}
		for (int i = num; i < 1000; i++)
		{
			string p = Path.Combine(path2, $"{text} ({i}){extension}");
			if (!File.Exists(p) && Array.TrueForAll(alsoExt, (string x) => !File.Exists(Path.ChangeExtension(p, x))))
			{
				return p;
			}
		}
		return Path.Combine(path2, $"{text} {DateTime.Now:HHmmss}{extension}");
	}

	public static bool AnyLocked(string path, params string[] alsoExt)
	{
		if (!IsLocked(path))
		{
			return Array.Exists(alsoExt, (string x) => IsLocked(Path.ChangeExtension(path, x)));
		}
		return true;
	}

	public static string ResolveQuietly(string path, params string[] alsoExt)
	{
		if (!AnyLocked(path, alsoExt))
		{
			return path;
		}
		return NextFree(path, alsoExt);
	}

	public static SaveFileDialog Beside(this SaveFileDialog dlg, string? source)
	{
		try
		{
			string text = (string.IsNullOrEmpty(source) ? null : Path.GetDirectoryName(Path.GetFullPath(source)));
			if (text != null && Directory.Exists(text))
			{
				dlg.InitialDirectory = text;
			}
		}
		catch
		{
		}
		return dlg;
	}

	public static bool Pick(Window? owner, SaveFileDialog dlg, params string[] alsoExt)
	{
		if (dlg.ShowDialog() != true)
		{
			return false;
		}
		string fileName = dlg.FileName;
		if (!AnyLocked(fileName, alsoExt))
		{
			return true;
		}
		string text = NextFree(fileName, alsoExt);
		if (PromptWindow.Headless)
		{
			dlg.FileName = text;
			return true;
		}
		if (!PromptWindow.Ask(owner, "This file is open in another program", $"“{Path.GetFileName(fileName)}” is open in another program — like Adobe Reader or CorelDRAW — so Windows will not let it be replaced right now.\n\nSave the new one as “{Path.GetFileName(text)}”? Or cancel, close the file there, and export again.", "Save with the new name", "Cancel"))
		{
			return false;
		}
		dlg.FileName = text;
		return true;
	}

	public static string Explain(Exception ex, string prefix)
	{
		if (!(ex is OutOfMemoryException))
		{
			if (!InUse(ex))
			{
				return prefix + ex.Message;
			}
			return "That file is open in another program (like Adobe Reader), so Windows would not let it be replaced. Close it there and export again, or save under another name.";
		}
		return prefix + ex.Message;
	}

	public static string Explain(string err, string prefix)
	{
		if (!err.Contains("being used by another process", StringComparison.OrdinalIgnoreCase) && !err.Contains("PermissionError", StringComparison.Ordinal) && !err.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
		{
			return prefix + err;
		}
		return "That file is open in another program (like Adobe Reader), so Windows would not let it be replaced. Close it there and export again, or save under another name.";
	}
}
