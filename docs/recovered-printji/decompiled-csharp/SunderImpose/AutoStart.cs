using System;
using System.IO;
using Microsoft.Win32;

namespace SunderImpose;

public static class AutoStart
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string Name = "SunderAI";

	public static void Apply(bool on)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			if (registryKey == null)
			{
				return;
			}
			if (on)
			{
				string text = Path.Combine(AppContext.BaseDirectory, "SunderImpose.exe");
				string text2 = LauncherTarget() ?? (File.Exists(text) ? text : (Environment.ProcessPath ?? ""));
				if (text2.Length != 0)
				{
					registryKey.SetValue("SunderAI", "\"" + text2 + "\" --tray", RegistryValueKind.String);
				}
			}
			else
			{
				registryKey.DeleteValue("SunderAI", throwOnMissingValue: false);
			}
		}
		catch
		{
		}
	}

	public static bool IsRegistered()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			return registryKey?.GetValue("SunderAI") is string text && text.Length > 0;
		}
		catch
		{
			return false;
		}
	}

	private static string? LauncherTarget()
	{
		try
		{
			string fullPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory.TrimEnd('\\'), "..", ".."));
			string text = Path.Combine(fullPath, "SunderImposeLauncher.exe");
			return (File.Exists(text) && Directory.Exists(Path.Combine(fullPath, "app"))) ? text : null;
		}
		catch
		{
			return null;
		}
	}
}
