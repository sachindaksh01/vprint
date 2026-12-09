using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SunderImpose;

internal static class NativePin
{
	private static readonly string[] Libraries = new string[3] { "pdfium", "libSkiaSharp", "WebView2Loader" };

	private static bool _held;

	internal static int Loaded { get; private set; }

	public static void Hold()
	{
		if (_held)
		{
			return;
		}
		_held = true;
		Task.Run(() =>
		{
			int num = 0;
			string baseDirectory = AppContext.BaseDirectory;
			string[] libraries = Libraries;
			nint handle;
			foreach (string text in libraries)
			{
				string[] array = new string[2]
				{
					baseDirectory,
					Path.Combine(baseDirectory, "runtimes", "win-x64", "native")
				};
				for (int j = 0; j < array.Length; j++)
				{
					string text2 = Path.Combine(array[j], text + ".dll");
					try
					{
						if (File.Exists(text2) && NativeLibrary.TryLoad(text2, out handle))
						{
							num++;
							break;
						}
					}
					catch
					{
					}
				}
			}
			try
			{
				if (NativeLibrary.TryLoad("System.IO.Compression.Native", typeof(object).Assembly, DllImportSearchPath.AssemblyDirectory, out handle))
				{
					num++;
				}
			}
			catch
			{
			}
			Loaded = num;
		});
	}

	public static bool IsLoadFailure(Exception? ex)
	{
		int num = 0;
		while (ex != null && num < 4)
		{
			if ((ex is DllNotFoundException || ex is FileNotFoundException || ex is FileLoadException || ex is BadImageFormatException || ex is EntryPointNotFoundException) ? true : false)
			{
				return true;
			}
			num++;
			ex = ex.InnerException;
		}
		return false;
	}

	public static string WhatWasMissing(Exception? ex)
	{
		int num = 0;
		while (ex != null && num < 4)
		{
			string text = "";
			if (ex is FileNotFoundException ex2)
			{
				text = NameOnly(ex2.FileName, library: false);
			}
			else if (ex is FileLoadException ex3)
			{
				text = NameOnly(ex3.FileName, library: false);
			}
			else if (ex is BadImageFormatException ex4)
			{
				text = NameOnly(ex4.FileName, library: false);
			}
			else
			{
				if (!(ex is DllNotFoundException))
				{
					num++;
					ex = ex.InnerException;
					continue;
				}
				string text2 = ex.Message ?? "";
				int num2 = text2.IndexOf('\'');
				int num3 = ((num2 >= 0) ? text2.IndexOf('\'', num2 + 1) : (-1));
				if (num3 > num2 + 1)
				{
					int num4 = num2 + 1;
					text = NameOnly(text2.Substring(num4, num3 - num4), library: true);
				}
			}
			string text3 = "0x" + ex.HResult.ToString("x8");
			if (text.Length <= 0)
			{
				return text3;
			}
			return text + " " + text3;
		}
		return "";
	}

	private static string NameOnly(string? s, bool library)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return "";
		}
		s = s.Trim();
		int num = s.IndexOf(',');
		if (num > 0 && s.IndexOf('\\') < 0 && s.IndexOf('/') < 0 && s.Contains("Version=", StringComparison.Ordinal))
		{
			s = s.Substring(0, num).Trim();
		}
		else
		{
			string text = "";
			try
			{
				text = Path.GetExtension(s).ToLowerInvariant();
			}
			catch
			{
			}
			bool flag = s.IndexOfAny(new char[3] { '\\', '/', ':' }) < 0 && (library || text.Length == 0);
			bool flag2 = ((text == ".dll" || text == ".exe") ? true : false);
			if (!flag2 && !flag)
			{
				return "";
			}
			try
			{
				s = Path.GetFileNameWithoutExtension(s);
			}
			catch
			{
				return "";
			}
		}
		if (s.Length <= 40)
		{
			return s;
		}
		return s.Substring(0, 40);
	}

	public static void RestartAfterCrash(bool tray)
	{
		try
		{
			if (App.Exiting)
			{
				return;
			}
			string text = UpdateService.InstallRoot();
			if (text == null)
			{
				return;
			}
			string text2 = Path.Combine(text, "SunderImposeLauncher.exe");
			if (!File.Exists(text2))
			{
				return;
			}
			string path = TempFiles.In("restart_after_crash.txt");
			try
			{
				if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromMinutes(10L))
				{
					return;
				}
				File.WriteAllText(path, DateTime.UtcNow.ToString("o"));
			}
			catch
			{
			}
			Process.Start(new ProcessStartInfo
			{
				FileName = "cmd.exe",
				Arguments = "/c timeout /t 4 /nobreak >nul & start \"\" \"" + text2 + "\"" + (tray ? " --tray" : ""),
				UseShellExecute = false,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden
			});
			Telemetry.Log("restart", "", "after a load failure");
			Telemetry.FlushNow(1500);
		}
		catch
		{
		}
	}
}
