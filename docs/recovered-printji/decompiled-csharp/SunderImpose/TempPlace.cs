using System;
using System.IO;

namespace SunderImpose;

internal static class TempPlace
{
	internal const long MaxCopyBytes = 524288000L;

	public static bool Is(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}
		string fullPath;
		try
		{
			fullPath = Path.GetFullPath(path);
		}
		catch
		{
			return false;
		}
		string text = fullPath.ToLowerInvariant().Replace('/', '\\');
		string text2 = Norm(TempFiles.Dir);
		if (text2.Length > 0 && text.StartsWith(text2, StringComparison.Ordinal))
		{
			return false;
		}
		if (text.Contains("\\appdata\\local\\temp\\sunderai\\"))
		{
			return false;
		}
		if (text.Contains("\\appdata\\local\\temp\\"))
		{
			return true;
		}
		string text3 = Norm(Path.GetTempPath());
		if (text3.Length > 0 && text.StartsWith(text3, StringComparison.Ordinal))
		{
			return true;
		}
		if (text.Contains("\\inetcache\\"))
		{
			return true;
		}
		if (text.Contains("\\packages\\") && text.Contains("whatsapp"))
		{
			return true;
		}
		if (text.Contains("\\sunder impose\\chat_in\\"))
		{
			return true;
		}
		return false;
	}

	private static string Norm(string dir)
	{
		try
		{
			return Path.GetFullPath(dir).ToLowerInvariant().TrimEnd('\\') + "\\";
		}
		catch
		{
			return "";
		}
	}

	public static string? KeepCopy(string path)
	{
		try
		{
			if (!Is(path))
			{
				return null;
			}
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length == 0L || fileInfo.Length > 524288000)
			{
				return null;
			}
			string text = TempFiles.In($"open_{Environment.ProcessId}_{Guid.NewGuid().ToString("N").Substring(0, 8)}{fileInfo.Extension}");
			File.Copy(path, text, overwrite: false);
			return text;
		}
		catch
		{
			return null;
		}
	}

	internal static (bool Ok, string Why) SelfCheck()
	{
		string tempPath = Path.GetTempPath();
		(string, bool)[] array = new (string, bool)[10]
		{
			(Path.Combine(tempPath, "Temp1_cards.zip", "card.pdf"), true),
			("C:\\Users\\Ravi\\AppData\\Local\\Temp\\WhatsApp\\x.pdf", true),
			("C:\\Users\\Ravi\\AppData\\Local\\Packages\\5319275A.WhatsAppDesktop_cv1g1gvanyjgm\\LocalState\\shared\\transfers\\a.pdf", true),
			("C:\\Users\\Ravi\\AppData\\Local\\Microsoft\\Windows\\INetCache\\Content.Outlook\\AB12\\order.pdf", true),
			("C:\\Users\\Ravi\\AppData\\Local\\Sunder Impose\\chat_in\\ravi\\file.pdf", true),
			(Path.Combine(TempFiles.Dir, "open_1_abcd.pdf"), false),
			("C:\\Users\\Ravi\\Desktop\\card.pdf", false),
			("D:\\Jobs\\Dec\\card.pdf", false),
			("\\\\NAS\\print\\card.pdf", false),
			("", false)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (text, flag) = array[i];
			if (Is(text) != flag)
			{
				return (Ok: false, Why: (flag ? "not seen as temporary: " : "wrongly seen as temporary: ") + text);
			}
		}
		string text2 = Path.Combine(tempPath, "Temp9_zzselftest.zip");
		Directory.CreateDirectory(text2);
		string path = Path.Combine(text2, "card.pdf");
		File.WriteAllText(path, "%PDF-1.4 test");
		string text3 = KeepCopy(path);
		bool flag2 = text3 != null && File.Exists(text3) && File.ReadAllText(text3) == "%PDF-1.4 test" && text3.StartsWith(TempFiles.Dir, StringComparison.OrdinalIgnoreCase);
		try
		{
			Directory.Delete(text2, recursive: true);
		}
		catch
		{
		}
		if (!flag2)
		{
			return (Ok: false, Why: "no private copy of a file opened from a ZIP");
		}
		bool flag3 = File.Exists(text3);
		try
		{
			File.Delete(text3);
		}
		catch
		{
		}
		if (!flag3)
		{
			return (Ok: false, Why: "the copy went with the ZIP's folder");
		}
		if (KeepCopy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "zz-not-temp.pdf")) != null)
		{
			return (Ok: false, Why: "a copy was made of a file that is not in a temporary place");
		}
		return (Ok: true, Why: "ZIP / WhatsApp / e-mail / PrintJi Chat files get a private copy that outlives their folder; Desktop, D:, NAS files do not");
	}
}
