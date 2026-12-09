using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;

namespace SunderImpose;

internal static class RepairKit
{
	public const string DoneFile = "repair_done.txt";

	public static string? Finished { get; private set; }

	public static bool Request(bool hard)
	{
		string text = UpdateService.InstallRoot();
		if (text == null)
		{
			return false;
		}
		string text2 = Path.Combine(text, "SunderImposeLauncher.exe");
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = "cmd.exe",
				Arguments = "/c timeout /t 1 /nobreak >nul & start \"\" \"" + text2 + "\" --repair" + (hard ? " --hard" : ""),
				UseShellExecute = false,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden
			});
		}
		catch
		{
			return false;
		}
		Application.Current.Shutdown();
		return true;
	}

	public static void FinishIfAsked()
	{
		string text = UpdateService.InstallRoot();
		if (text == null)
		{
			return;
		}
		string path = Path.Combine(text, "repair_done.txt");
		string text2;
		try
		{
			if (!File.Exists(path))
			{
				return;
			}
			text2 = ((File.ReadAllText(path).Trim() == "hard") ? "hard" : "safe");
			File.Delete(path);
		}
		catch
		{
			return;
		}
		Finish(text2 == "hard");
		Finished = text2;
	}

	internal static void Finish(bool hard)
	{
		if (hard)
		{
			try
			{
				ResetSettings();
			}
			catch
			{
			}
			try
			{
				PresetStore.RestoreFactory();
			}
			catch
			{
			}
		}
		try
		{
			ClearCaches();
		}
		catch
		{
		}
		RebrandHeal.RecreateShortcuts = true;
	}

	internal static string? ResetSettings()
	{
		string filePath = AppSettingsStore.FilePath;
		if (!File.Exists(filePath))
		{
			return null;
		}
		AppSettings old = AppSettingsStore.Load();
		string text = Path.Combine(Path.GetDirectoryName(filePath), "settings.before-reset-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
		File.Copy(filePath, text, overwrite: true);
		AppSettingsStore.Save(Keep(old));
		return text;
	}

	internal static AppSettings Keep(AppSettings old)
	{
		return new AppSettings
		{
			LastRunVersion = old.LastRunVersion,
			RuntimeBadReported = old.RuntimeBadReported,
			ChatEnabled = old.ChatEnabled,
			ChatName = old.ChatName,
			ChatPinHash = old.ChatPinHash,
			ChatLockKind = old.ChatLockKind,
			HelpLang = old.HelpLang,
			SavedSheets = (old.SavedSheets ?? new List<SavedSheet>()),
			HotFolders = (old.HotFolders ?? new List<HotFolder>())
		};
	}

	internal static void ClearCaches()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sunder Impose");
		EmptyDir(Path.Combine(path, "thumbs"));
		EmptyDir(Path.Combine(path, "engine", "thumbs"));
		EmptyDir(TempFiles.Dir);
		string path2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");
		try
		{
			string[] files = Directory.GetFiles(path2, "instance_request_*.json");
			for (int i = 0; i < files.Length; i++)
			{
				TryDelete(files[i]);
			}
		}
		catch
		{
		}
	}

	internal static void EmptyDir(string dir)
	{
		try
		{
			if (!Directory.Exists(dir))
			{
				return;
			}
			string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
			for (int i = 0; i < files.Length; i++)
			{
				TryDelete(files[i]);
			}
			foreach (string item in from x in Directory.GetDirectories(dir)
				orderby x.Length descending
				select x)
			{
				try
				{
					Directory.Delete(item, recursive: true);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	private static void TryDelete(string f)
	{
		try
		{
			File.Delete(f);
		}
		catch
		{
		}
	}

	public static void Ask(Window owner)
	{
		if (UpdateService.InstallRoot() == null)
		{
			PromptWindow.Info(owner, "Repair PrintJi", "Repair works on an installed PrintJi only — this copy runs from a build folder.");
		}
		else if (PromptWindow.Ask(owner, "Repair PrintJi", "PrintJi will close and repair itself:\n\n•  a fresh copy of PrintJi is downloaded\n•  .NET is checked (PrintJi's own copy is fetched again if needed)\n•  the right-click menu, shortcuts and picture caches are made again\n\nYour files, presets, customers, chat and licence are not touched. It takes about a minute with internet.", "Repair now", "Cancel"))
		{
			bool flag = !PromptWindow.Ask(owner, "Settings too?", "Also put PrintJi's settings back to how they were on day one (file names, marks, export checks, window and tray choices)?\n\nChat, the chat lock, saved sheet sizes and hot folders stay. A copy of the old settings is kept.", "Keep my settings", "Reset settings too");
			Telemetry.Log("repair", "", flag ? "asked hard" : "asked");
			Telemetry.FlushNow(2500);
			Request(flag);
		}
	}
}
