using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SunderImpose;

internal static class RebrandHeal
{
	private const string LauncherName = "SunderImposeLauncher.exe";

	private const string AppId = "{B2F4B0E1-9C3A-4E7D-9A11-5E2D7C8F1A66}";

	private static readonly string[] OldLauncherFiles = new string[3] { "SunderImposeLauncher.dll", "SunderImposeLauncher.deps.json", "SunderImposeLauncher.runtimeconfig.json" };

	private const string BrandName = "PrintJi";

	private static readonly string[] OldNames = new string[5] { "Sunder Impose", "SunderAI", "Sunder Impose (Demo)", "Sunder AI", "Sunder Labs" };

	public static volatile bool RecreateShortcuts;

	private const string Publisher = "Sunder AI Labs Private Limited";

	private static string InstallRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Sunder Impose");

	public static void Run()
	{
		Task.Run(() =>
		{
			bool flag = false;
			List<string> list = new List<string>();
			try
			{
				flag = HealLauncher(InstallRoot, Path.Combine(AppContext.BaseDirectory, "launcher"), 5000, out string told);
				if (told.Length > 0)
				{
					Telemetry.Log("updstage", "", told);
				}
			}
			catch
			{
			}
			try
			{
				HealShortcuts(list);
			}
			catch
			{
			}
			try
			{
				EnsureShortcuts(list);
			}
			catch
			{
			}
			try
			{
				HealUninstallEntry();
			}
			catch
			{
			}
			try
			{
				HealFeed();
			}
			catch
			{
			}
			if (flag)
			{
				list.Add(Path.Combine(InstallRoot, "SunderImposeLauncher.exe"));
			}
			if (list.Count > 0)
			{
				RefreshIcons(list);
			}
		});
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern void SHChangeNotify(int eventId, uint flags, string? item1, nint item2);

	private static void RefreshIcons(IEnumerable<string> paths)
	{
		try
		{
			foreach (string path in paths)
			{
				SHChangeNotify(8192, 5u, path, IntPtr.Zero);
			}
			SHChangeNotify(134217728, 0u, null, IntPtr.Zero);
		}
		catch
		{
		}
	}

	private static void HealFeed()
	{
		if (HealFeed(InstallRoot, AppContext.BaseDirectory))
		{
			Telemetry.Log("updstage", "", "update.config was missing: written again");
		}
	}

	internal static bool HealFeed(string InstallRoot, string versionDir)
	{
		string path = Path.Combine(InstallRoot, "update.config");
		if (!File.Exists(path))
		{
			if (!RunsFrom(InstallRoot, versionDir))
			{
				return false;
			}
			File.WriteAllText(path, "https://printji.in/impose/releases");
			return true;
		}
		if (!File.ReadAllText(path).Trim().TrimEnd('/')
			.Equals("https://sunderprinting.press/impose/releases", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		File.WriteAllText(path, "https://printji.in/impose/releases");
		return false;
	}

	private static byte[] Sha(string p)
	{
		using FileStream source = File.OpenRead(p);
		return SHA256.HashData(source);
	}

	internal static bool HealLauncher(string InstallRoot, string bundledDir, int waitMs, out string told)
	{
		told = "";
		bool flag = !File.Exists(Path.Combine(InstallRoot, "SunderImposeLauncher.exe"));
		if (flag && !RunsFrom(InstallRoot, Path.GetDirectoryName(Path.GetFullPath(bundledDir)) ?? ""))
		{
			return false;
		}
		if (!Directory.Exists(bundledDir) || !File.Exists(Path.Combine(bundledDir, "SunderImposeLauncher.exe")))
		{
			if (flag)
			{
				told = "launcher missing: this version carries no copy to put back";
			}
			return false;
		}
		string[] bundledFiles = (from f in Directory.GetFiles(bundledDir)
			select Path.GetFileName(f)).ToArray();
		bool flag2 = false;
		string[] array = bundledFiles;
		foreach (string path in array)
		{
			string p = Path.Combine(bundledDir, path);
			string text = Path.Combine(InstallRoot, path);
			try
			{
				if (!File.Exists(text) || !((ReadOnlySpan<byte>)Sha(text).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Sha(p)))
				{
					flag2 = true;
					break;
				}
			}
			catch
			{
				return false;
			}
		}
		if (flag2 && !flag && Older(Path.Combine(bundledDir, "SunderImposeLauncher.exe"), Path.Combine(InstallRoot, "SunderImposeLauncher.exe")))
		{
			flag2 = false;
		}
		List<string> list = OldLauncherFiles.Where((string f) => !bundledFiles.Contains(f, StringComparer.OrdinalIgnoreCase) && File.Exists(Path.Combine(InstallRoot, f))).ToList();
		if (!flag2 && list.Count == 0)
		{
			return false;
		}
		string text2 = "";
		SweepAside(InstallRoot);
		for (int num2 = 0; num2 < 12; num2++)
		{
			Thread.Sleep(waitMs);
			try
			{
				SwapIn(bundledDir, InstallRoot, bundledFiles);
				foreach (string item in list)
				{
					File.Delete(Path.Combine(InstallRoot, item));
				}
				if (flag)
				{
					Thread.Sleep(Math.Min(waitMs, 2000));
					if (!File.Exists(Path.Combine(InstallRoot, "SunderImposeLauncher.exe")))
					{
						told = "launcher missing: put back, taken away again (antivirus?)";
						return false;
					}
				}
				if (waitMs >= 1000)
				{
					try
					{
						AutoStart.Apply(AppSettingsStore.Load().StartWithWindows);
					}
					catch
					{
					}
				}
				if (flag)
				{
					told = "launcher was missing: put back";
				}
				return true;
			}
			catch (IOException ex)
			{
				text2 = ex.GetType().Name;
			}
			catch (UnauthorizedAccessException ex2)
			{
				text2 = ex2.GetType().Name;
			}
		}
		if (flag)
		{
			told = "launcher missing: could not be put back (" + text2 + ")";
		}
		return false;
	}

	internal static void SwapIn(string fromDir, string toDir, string[] files)
	{
		string[] array = files;
		foreach (string text in array)
		{
			string text2 = Path.Combine(fromDir, text);
			string text3 = Path.Combine(toDir, text + ".new");
			File.Copy(text2, text3, overwrite: true);
			if (!((ReadOnlySpan<byte>)Sha(text3).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Sha(text2)))
			{
				try
				{
					File.Delete(text3);
				}
				catch
				{
				}
				throw new IOException("the copy of " + text + " did not check out");
			}
		}
		string text4 = DateTime.UtcNow.Ticks.ToString("x");
		List<(string, string)> list = new List<(string, string)>();
		string text5 = null;
		string text6 = null;
		try
		{
			array = files;
			foreach (string path in array)
			{
				string text7 = Path.Combine(toDir, path);
				text6 = text7;
				text5 = null;
				if (File.Exists(text7))
				{
					text5 = text7 + "." + text4 + ".old";
					File.Move(text7, text5);
				}
				File.Move(text7 + ".new", text7);
				list.Add((text7, text5));
				text5 = null;
				text6 = null;
			}
		}
		catch
		{
			if (text6 != null && text5 != null)
			{
				try
				{
					if (!File.Exists(text6))
					{
						File.Move(text5, text6);
					}
				}
				catch
				{
				}
			}
			for (int num = list.Count - 1; num >= 0; num--)
			{
				var (text8, text9) = list[num];
				try
				{
					if (text9 != null)
					{
						File.Move(text8, text8 + "." + text4 + ".bad");
						File.Move(text9, text8);
					}
				}
				catch
				{
				}
			}
			array = files;
			foreach (string text10 in array)
			{
				try
				{
					File.Delete(Path.Combine(toDir, text10 + ".new"));
				}
				catch
				{
				}
			}
			throw;
		}
		foreach (var item2 in list)
		{
			string item = item2.Item2;
			if (item != null)
			{
				try
				{
					File.Delete(item);
				}
				catch
				{
				}
			}
		}
	}

	private static void SweepAside(string dir)
	{
		try
		{
			string[] files = Directory.GetFiles(dir, "SunderImposeLauncher*");
			foreach (string text in files)
			{
				if (text.EndsWith(".old", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".bad", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".new", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						File.Delete(text);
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

	internal static bool Older(string a, string b)
	{
		try
		{
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(a);
			FileVersionInfo versionInfo2 = FileVersionInfo.GetVersionInfo(b);
			Version version = new Version(versionInfo.FileMajorPart, versionInfo.FileMinorPart, versionInfo.FileBuildPart, versionInfo.FilePrivatePart);
			Version version2 = new Version(versionInfo2.FileMajorPart, versionInfo2.FileMinorPart, versionInfo2.FileBuildPart, versionInfo2.FilePrivatePart);
			return version < version2;
		}
		catch
		{
			return false;
		}
	}

	internal static bool RunsFrom(string root, string versionDir)
	{
		try
		{
			return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(versionDir))) ?? ""), Path.Combine(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)), "app"), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static void HealShortcuts(List<string> touched)
	{
		string text = Path.Combine(InstallRoot, "SunderImposeLauncher.exe");
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
		string text2 = Path.Combine(folderPath, "PrintJi");
		Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
		if ((object)typeFromProgID == null)
		{
			return;
		}
		dynamic shell = Activator.CreateInstance(typeFromProgID);
		List<string> list = new List<string>
		{
			Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
			folderPath
		};
		string[] oldNames = OldNames;
		foreach (string path in oldNames)
		{
			string text3 = Path.Combine(folderPath, path);
			if (!Directory.Exists(text3) || text3.Equals(text2, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				string[] fileSystemEntries = Directory.GetFileSystemEntries(text3);
				if (fileSystemEntries.Length == 0 || !fileSystemEntries.All((string e) => e.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && Ours(TargetOf(e))))
				{
					list.Add(text3);
					continue;
				}
				Directory.CreateDirectory(text2);
				string[] array = fileSystemEntries;
				foreach (string text4 in array)
				{
					MoveOrDrop(text4, Path.Combine(text2, Path.GetFileName(text4)));
				}
				Directory.Delete(text3);
			}
			catch
			{
				list.Add(text3);
			}
		}
		if (Directory.Exists(text2))
		{
			list.Add(text2);
		}
		foreach (string item in list)
		{
			if (!Directory.Exists(item))
			{
				continue;
			}
			oldNames = Directory.GetFiles(item, "*.lnk");
			foreach (string text5 in oldNames)
			{
				try
				{
					dynamic val = shell.CreateShortcut(text5);
					string text6 = (string)(val.TargetPath ?? "");
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text5);
					if (text6.EndsWith("SunderImposeLauncher.exe", StringComparison.OrdinalIgnoreCase) && ((string)(val.Arguments ?? "")).Trim().Length == 0)
					{
						string text7 = text + ",0";
						if ((string)(val.IconLocation ?? "") != text7 || (string)(val.Description ?? "") != "PrintJi — Print Production Studio")
						{
							val.IconLocation = text7;
							val.Description = "PrintJi — Print Production Studio";
							val.Save();
							touched.Add(text5);
						}
						if (OldNames.Contains(fileNameWithoutExtension))
						{
							string text8 = Path.Combine(item, "PrintJi.lnk");
							MoveOrDrop(text5, text8);
							touched.Add(text8);
						}
					}
					else if (Ours(text6) && fileNameWithoutExtension.StartsWith("Uninstall ", StringComparison.OrdinalIgnoreCase) && OldNames.Contains(fileNameWithoutExtension.Substring("Uninstall ".Length)))
					{
						MoveOrDrop(text5, Path.Combine(item, "Uninstall PrintJi.lnk"));
					}
				}
				catch
				{
				}
			}
		}
		static bool Ours(string target)
		{
			if (!target.EndsWith("SunderImposeLauncher.exe", StringComparison.OrdinalIgnoreCase))
			{
				return target.StartsWith(InstallRoot, StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		string TargetOf(string lnk)
		{
			try
			{
				return (string)(shell.CreateShortcut(lnk).TargetPath ?? "");
			}
			catch
			{
				return "";
			}
		}
	}

	private static void EnsureShortcuts(List<string> touched)
	{
		if (!RecreateShortcuts)
		{
			return;
		}
		string launcher = Path.Combine(InstallRoot, "SunderImposeLauncher.exe");
		if (!File.Exists(launcher))
		{
			return;
		}
		Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
		if ((object)typeFromProgID == null)
		{
			return;
		}
		dynamic shell = Activator.CreateInstance(typeFromProgID);
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PrintJi");
		if (RecreateShortcuts)
		{
			RecreateShortcuts = false;
			if (!HasPlain(text))
			{
				Write(Path.Combine(text, "PrintJi.lnk"), "", "PrintJi — Print Production Studio");
			}
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
			if (!HasPlain(folderPath))
			{
				Write(Path.Combine(folderPath, "PrintJi.lnk"), "", "PrintJi — Print Production Studio");
			}
		}
		bool HasPlain(string dir)
		{
			if (!Directory.Exists(dir))
			{
				return false;
			}
			string[] files = Directory.GetFiles(dir, "*.lnk");
			foreach (string text2 in files)
			{
				try
				{
					dynamic val = shell.CreateShortcut(text2);
					if (((string)(val.TargetPath ?? "")).EndsWith("SunderImposeLauncher.exe", StringComparison.OrdinalIgnoreCase) && ((string)(val.Arguments ?? "")).Trim().Length == 0)
					{
						return true;
					}
				}
				catch
				{
				}
			}
			return false;
		}
		void Write(string lnk, string args, string desc)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(lnk));
			dynamic val = shell.CreateShortcut(lnk);
			val.TargetPath = launcher;
			val.Arguments = args;
			val.WorkingDirectory = InstallRoot;
			val.IconLocation = launcher + ",0";
			val.Description = desc;
			val.Save();
			touched.Add(lnk);
		}
	}

	private static void MoveOrDrop(string from, string to)
	{
		if (!File.Exists(to))
		{
			File.Move(from, to);
		}
		else
		{
			File.Delete(from);
		}
	}

	private static void HealUninstallEntry()
	{
		string launcher = Path.Combine(InstallRoot, "SunderImposeLauncher.exe");
		string value = InstallRoot.TrimEnd('\\');
		string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
		StringBuilder notes = new StringBuilder();
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: true);
			if (registryKey == null)
			{
				notes.Append("no Uninstall key");
				return;
			}
			bool flag = false;
			try
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey("{B2F4B0E1-9C3A-4E7D-9A11-5E2D7C8F1A66}_is1", writable: true);
				if (registryKey2 != null)
				{
					Fix(registryKey2, "{B2F4B0E1-9C3A-4E7D-9A11-5E2D7C8F1A66}_is1");
					flag = true;
				}
			}
			catch (Exception ex)
			{
				notes.Append("own key: ").Append(ex.GetType().Name).Append(' ')
					.Append(ex.Message)
					.Append("; ");
			}
			if (flag)
			{
				return;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				try
				{
					using RegistryKey registryKey3 = registryKey.OpenSubKey(text, writable: true);
					if (registryKey3 != null)
					{
						string text2 = ((registryKey3.GetValue("InstallLocation") as string) ?? "").TrimEnd('\\');
						string text3 = (registryKey3.GetValue("UninstallString") as string) ?? "";
						if (text.StartsWith("{B2F4B0E1-9C3A-4E7D-9A11-5E2D7C8F1A66}", StringComparison.OrdinalIgnoreCase) || text2.Equals(value, StringComparison.OrdinalIgnoreCase) || text3.Contains(value, StringComparison.OrdinalIgnoreCase))
						{
							Fix(registryKey3, text);
						}
					}
				}
				catch (Exception ex2)
				{
					notes.Append(text).Append(": ").Append(ex2.GetType().Name)
						.Append("; ");
				}
			}
		}
		catch (Exception ex3)
		{
			notes.Append("Uninstall key: ").Append(ex3.GetType().Name).Append(' ')
				.Append(ex3.Message);
		}
		finally
		{
			try
			{
				File.AppendAllText(Path.Combine(InstallRoot, "heal.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {version} uninstall entry: {notes}{Environment.NewLine}");
			}
			catch
			{
			}
		}
		void Fix(RegistryKey key, string name)
		{
			if (key.GetValue("DisplayName") as string != "PrintJi")
			{
				key.SetValue("DisplayName", "PrintJi");
			}
			if (version.Length > 0 && key.GetValue("DisplayVersion") as string != version)
			{
				key.SetValue("DisplayVersion", version);
			}
			if (File.Exists(launcher))
			{
				key.SetValue("DisplayIcon", launcher + ",0");
			}
			if (key.GetValue("Publisher") as string != "Sunder AI Labs Private Limited")
			{
				key.SetValue("Publisher", "Sunder AI Labs Private Limited");
			}
			if (File.Exists(launcher))
			{
				string text4 = "\"" + launcher + "\" --repair";
				if (key.GetValue("ModifyPath") as string != text4)
				{
					key.SetValue("ModifyPath", text4);
				}
				object value2 = key.GetValue("NoModify");
				if (!(value2 is int) || (int)value2 != 0)
				{
					key.SetValue("NoModify", 0, RegistryValueKind.DWord);
				}
			}
			notes.Append(name).Append(" -> ").Append(key.GetValue("DisplayName"))
				.Append(' ')
				.Append(key.GetValue("DisplayVersion"))
				.Append("; ");
		}
	}
}
