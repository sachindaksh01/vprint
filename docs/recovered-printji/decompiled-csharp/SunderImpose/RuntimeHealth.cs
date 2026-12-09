using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace SunderImpose;

internal static class RuntimeHealth
{
	public const string MarkerName = "runtime.bad";

	private static readonly string[] Framework = new string[14]
	{
		"Accessibility", "PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml", "UIAutomationTypes", "UIAutomationProvider", "UIAutomationClient", "ReachFramework", "System.Windows.Forms",
		"System.Printing", "PresentationFramework.Aero2", "PresentationUI", "DirectWriteForwarder"
	};

	private static readonly Regex DepsFile = new Regex("\"([A-Za-z0-9_.\\-]+)\\.dll\"\\s*:\\s*\\{", RegexOptions.Compiled);

	private static HashSet<string>? _names;

	private static bool _asked;

	private static HashSet<string> Names()
	{
		if (_names != null)
		{
			return _names;
		}
		HashSet<string> hashSet = new HashSet<string>(Framework, StringComparer.OrdinalIgnoreCase);
		try
		{
			(string, string)[] array = new (string, string)[2]
			{
				(Path.GetDirectoryName(typeof(object).Assembly.Location), "Microsoft.NETCore.App"),
				(Path.GetDirectoryName(typeof(Window).Assembly.Location), "Microsoft.WindowsDesktop.App")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				string path = Path.Combine(item ?? "", item2 + ".deps.json");
				if (!File.Exists(path))
				{
					continue;
				}
				foreach (Match item3 in DepsFile.Matches(File.ReadAllText(path)))
				{
					hashSet.Add(item3.Groups[1].Value);
				}
			}
			string[] files = Directory.GetFiles(AppContext.BaseDirectory, "*.deps.json");
			for (int i = 0; i < files.Length; i++)
			{
				foreach (Match item4 in Regex.Matches(File.ReadAllText(files[i]), "/([A-Za-z0-9_.\\-]+)\\.dll\""))
				{
					if (!Framework.Contains(item4.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
					{
						hashSet.Remove(item4.Groups[1].Value);
					}
				}
			}
		}
		catch
		{
		}
		return _names = hashSet;
	}

	public static string? MissingFramework(Exception? ex)
	{
		int num = 0;
		while (ex != null && num < 5)
		{
			string text;
			if (ex is FileNotFoundException ex2)
			{
				text = ex2.FileName;
			}
			else if (ex is FileLoadException ex3)
			{
				text = ex3.FileName;
			}
			else
			{
				text = ((!(ex is BadImageFormatException ex4)) ? null : ex4.FileName);
			}
			string text2 = text;
			if (text2 != null)
			{
				string text3 = text2.Split(',')[0].Trim();
				if (text3.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
				{
					text = text3;
					text3 = text.Substring(0, text.Length - 4);
				}
				if (text3.Length != 0 && text3.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Names().Contains(text3))
				{
					return text3;
				}
			}
			num++;
			ex = ex.InnerException;
		}
		return null;
	}

	public static bool IsMissingFramework(Exception? ex)
	{
		return MissingFramework(ex) != null;
	}

	internal static string? GlobalDesktopDir()
	{
		try
		{
			string text = Path.GetDirectoryName(typeof(Window).Assembly.Location) ?? "";
			string[] array = new string[2]
			{
				Environment.GetEnvironmentVariable("ProgramW6432"),
				Environment.GetEnvironmentVariable("ProgramFiles")
			};
			foreach (string text2 in array)
			{
				if (!string.IsNullOrEmpty(text2))
				{
					string value = Path.Combine(text2, "dotnet") + Path.DirectorySeparatorChar;
					if (text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
					{
						return text;
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static bool Mark(Exception? ex)
	{
		if (_asked)
		{
			return false;
		}
		string text = MissingFramework(ex);
		if (text == null)
		{
			return false;
		}
		string text2 = GlobalDesktopDir();
		string text3 = UpdateService.InstallRoot();
		if (text2 == null || text3 == null)
		{
			return false;
		}
		try
		{
			File.WriteAllText(Path.Combine(text3, "runtime.bad"), Path.GetFileName(text2));
		}
		catch
		{
			return false;
		}
		_asked = true;
		Telemetry.Log("runtime", "", "Windows .NET " + Path.GetFileName(text2) + " lacks " + text + " - switched to own copy");
		return true;
	}

	public static void ReportOnce()
	{
		try
		{
			string text = UpdateService.InstallRoot();
			if (text == null)
			{
				return;
			}
			string path = Path.Combine(text, "runtime.bad");
			if (File.Exists(path))
			{
				string text2 = File.ReadAllText(path).Trim();
				AppSettings appSettings = AppSettingsStore.Load();
				if (!(appSettings.RuntimeBadReported == text2))
				{
					Telemetry.Log("runtime", "", "on own .NET copy - Windows .NET " + text2 + " marked bad; now " + Environment.Version);
					appSettings.RuntimeBadReported = text2;
					AppSettingsStore.Save(appSettings);
				}
			}
		}
		catch
		{
		}
	}

	public static void Offer(Window? owner)
	{
		try
		{
			if (PromptWindow.Ask(owner, "A part of Windows is missing", "Windows' own .NET on this PC is missing a file, so menus and pop-ups cannot open.\n\nPrintJi will start on its own copy of .NET instead (a one-time download of about 75 MB). Nothing in Windows is changed and your files are untouched.", "Restart PrintJi now", "Later"))
			{
				UpdateService.RestartViaLauncher();
			}
		}
		catch
		{
		}
	}
}
