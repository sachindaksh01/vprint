using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;

namespace SunderImpose;

internal static class FileInUse
{
	private struct RM_UNIQUE_PROCESS
	{
		public int dwProcessId;

		public FILETIME ProcessStartTime;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct RM_PROCESS_INFO
	{
		public RM_UNIQUE_PROCESS Process;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		public string strAppName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string strServiceShortName;

		public int ApplicationType;

		public uint AppStatus;

		public uint TSSessionId;

		[MarshalAs(UnmanagedType.Bool)]
		public bool bRestartable;
	}

	internal static Func<string, string?>? TestHolder;

	public static bool IsOpen(string path)
	{
		if (TestHolder != null)
		{
			return TestHolder(path) != null;
		}
		if (!Held(path))
		{
			return false;
		}
		Thread.Sleep(250);
		if (!Held(path))
		{
			return false;
		}
		List<(int, string)> list = HolderPids(path);
		if (list.Count != 0)
		{
			return list.Any(((int Pid, string Name) p) => p.Pid != Environment.ProcessId);
		}
		return true;
	}

	private static bool Held(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return false;
			}
			using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
			{
				return false;
			}
		}
		catch (Exception ex) when (OutputFile.InUse(ex))
		{
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static string Holder(string path)
	{
		if (TestHolder != null)
		{
			return TestHolder(path) ?? "";
		}
		List<string> list = (from p in HolderPids(path)
			where p.Pid != Environment.ProcessId && p.Pid != 4
			select p.Name into n
			where n.Length > 0 && !n.Equals("System", StringComparison.OrdinalIgnoreCase)
			select n).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count != 0)
		{
			if (list.Count != 1)
			{
				return list[0] + " + " + (list.Count - 1) + " more";
			}
			return list[0];
		}
		return "";
	}

	public static bool ConfirmClosed(Window? owner, IEnumerable<string> paths, bool hindi = false)
	{
		if (PromptWindow.Headless)
		{
			return true;
		}
		List<string> source = paths.Where((string p) => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		bool again = false;
		while (true)
		{
			List<(string, string)> list = (from p in source.Where(IsOpen)
				select (Name: Path.GetFileName(p), By: Holder(p))).ToList();
			if (list.Count == 0)
			{
				return true;
			}
			var (title, message, primary, secondary) = Words(list, again, hindi);
			if (!PromptWindow.Ask(owner, title, message, primary, secondary))
			{
				break;
			}
			again = true;
		}
		return false;
	}

	internal static (string Title, string Message, string Primary, string Secondary) Words(IReadOnlyList<(string Name, string By)> open, bool again, bool hindi)
	{
		StringBuilder stringBuilder = new StringBuilder();
		if (open.Count == 1)
		{
			var (value, text) = open[0];
			if (hindi)
			{
				stringBuilder.Append('“').Append(value).Append("” ")
					.Append((text.Length > 0) ? ("इस PC पर " + text + " म\u0947\u0902 ") : "क\u093fस\u0940 प\u094dर\u094bग\u094dर\u093eम म\u0947\u0902 ")
					.Append(again ? "अब भ\u0940 ख\u0941ल\u0940 ह\u0948।" : "ख\u0941ल\u0940 ह\u0948।");
			}
			else
			{
				stringBuilder.Append('“').Append(value).Append("” is ")
					.Append(again ? "still open" : "open")
					.Append((text.Length > 0) ? (" in " + text + " on this PC.") : " in another program — on this PC, or on another PC of the shop.");
			}
		}
		else
		{
			StringBuilder stringBuilder2 = stringBuilder;
			string value2;
			if (hindi)
			{
				value2 = (again ? "य\u0947 फ\u093c\u093eइल\u0947\u0902 अब भ\u0940 ख\u0941ल\u0940 ह\u0948\u0902:" : "य\u0947 फ\u093c\u093eइल\u0947\u0902 ख\u0941ल\u0940 ह\u0948\u0902:");
			}
			else
			{
				value2 = (again ? "These files are still open:" : "These files are open:");
			}
			stringBuilder2.Append(value2);
			foreach (var (value3, text2) in open.Take(8))
			{
				stringBuilder.Append("\n•  ").Append(value3).Append((text2.Length > 0) ? ("  —  " + text2) : "");
			}
			if (open.Count > 8)
			{
				stringBuilder.Append(hindi ? $"\n…और {open.Count - 8}" : $"\n…and {open.Count - 8} more");
			}
		}
		stringBuilder.Append("\n\n");
		bool flag = open.Count == 1;
		if (hindi)
		{
			stringBuilder.Append("जब तक ").Append(flag ? "यह ख\u0941ल\u0940 ह\u0948" : "य\u0947 ख\u0941ल\u0940 ह\u0948\u0902").Append(", द\u0942सर\u093e PC ")
				.Append(flag ? "इस\u0947" : "इन\u094dह\u0947\u0902")
				.Append(" ठ\u0940क स\u0947 नह\u0940\u0902 ख\u094bल प\u093eएग\u093e — और ज\u094b अभ\u0940 स\u0947व नह\u0940\u0902 ह\u0941आ वह फ\u093c\u093eइल म\u0947\u0902 ह\u0948 ह\u0940 नह\u0940\u0902।\n\n")
				.Append("स\u0947व करक\u0947 ब\u0902द कर\u0947\u0902, फ\u093fर “ब\u0902द कर द\u0940” दब\u093eए\u0901।");
			if (again)
			{
				stringBuilder.Append("\n\nअभ\u0940 ब\u0902द नह\u0940\u0902 कर सकत\u0947? “रहन\u0947 द\u0947\u0902” दब\u093eकर “फ\u093c\u093eइल भ\u0947ज\u0947\u0902” च\u0941न\u0947\u0902 — द\u0942सर\u0947 PC क\u094b अपन\u0940 क\u0949प\u0940 म\u093fल ज\u093eएग\u0940।");
			}
			string item;
			if (again)
			{
				item = (flag ? "फ\u093c\u093eइल अब भ\u0940 ख\u0941ल\u0940 ह\u0948" : "फ\u093c\u093eइल\u0947\u0902 अब भ\u0940 ख\u0941ल\u0940 ह\u0948\u0902");
			}
			else
			{
				item = (flag ? "पहल\u0947 फ\u093c\u093eइल ब\u0902द कर\u0947\u0902" : "पहल\u0947 फ\u093c\u093eइल\u0947\u0902 ब\u0902द कर\u0947\u0902");
			}
			return (Title: item, Message: stringBuilder.ToString(), Primary: again ? "फ\u093fर द\u0947ख\u0947\u0902" : "ब\u0902द कर द\u0940", Secondary: "रहन\u0947 द\u0947\u0902");
		}
		StringBuilder stringBuilder3 = stringBuilder.Append("While ").Append(flag ? "it is" : "they are").Append(" open, the other PC cannot open ")
			.Append(flag ? "it" : "them")
			.Append(" properly — and anything not saved yet is not in the file.\n\n")
			.Append("Save and close ")
			.Append(flag ? "it" : "them")
			.Append(", then press “");
		string value4;
		if (again)
		{
			value4 = "Check again";
		}
		else
		{
			value4 = (flag ? "I have closed it" : "I have closed them");
		}
		stringBuilder3.Append(value4).Append("”.");
		if (again)
		{
			stringBuilder.Append("\n\nCannot close ").Append(flag ? "it" : "them").Append(" right now? Cancel, and choose “Send the file” instead — the other PC then gets its own copy.");
		}
		string text3;
		if (again)
		{
			text3 = (flag ? "The file is still open" : "The files are still open");
		}
		else
		{
			text3 = (flag ? "Close the file first" : "Close the files first");
		}
		string item2 = text3;
		string item3 = stringBuilder.ToString();
		string item4;
		if (again)
		{
			item4 = "Check again";
		}
		else
		{
			item4 = (flag ? "I have closed it" : "I have closed them");
		}
		return (Title: item2, Message: item3, Primary: item4, Secondary: "Cancel");
	}

	private static List<(int Pid, string Name)> HolderPids(string path)
	{
		List<(int, string)> list = HoldersOf(path);
		try
		{
			string text = NetworkPath.ToUnc(path);
			if (text != null && !text.Equals(path, StringComparison.OrdinalIgnoreCase))
			{
				foreach (var h in HoldersOf(text))
				{
					if (!list.Any(((int Pid, string Name) a) => a.Pid == h.Pid))
					{
						list.Add(h);
					}
				}
			}
		}
		catch
		{
		}
		return list;
	}

	private static List<(int Pid, string Name)> HoldersOf(string path)
	{
		List<(int, string)> list = new List<(int, string)>();
		uint pSessionHandle = 0u;
		try
		{
			StringBuilder strSessionKey = new StringBuilder(64);
			if (RmStartSession(out pSessionHandle, 0, strSessionKey) != 0)
			{
				return list;
			}
			if (RmRegisterResources(pSessionHandle, 1u, new string[1] { path }, 0u, null, 0u, null) != 0)
			{
				return list;
			}
			uint pnProcInfoNeeded = 0u;
			uint pnProcInfo = 0u;
			uint lpdwRebootReasons = 0u;
			if (RmGetList(pSessionHandle, out pnProcInfoNeeded, ref pnProcInfo, null, ref lpdwRebootReasons) != 234 || pnProcInfoNeeded == 0)
			{
				return list;
			}
			RM_PROCESS_INFO[] array = new RM_PROCESS_INFO[pnProcInfoNeeded];
			pnProcInfo = pnProcInfoNeeded;
			if (RmGetList(pSessionHandle, out pnProcInfoNeeded, ref pnProcInfo, array, ref lpdwRebootReasons) != 0)
			{
				return list;
			}
			for (int i = 0; i < pnProcInfo; i++)
			{
				int dwProcessId = array[i].Process.dwProcessId;
				string text = Tidy(array[i].strAppName ?? "");
				if (text.Length == 0)
				{
					try
					{
						text = Process.GetProcessById(dwProcessId).ProcessName;
					}
					catch
					{
					}
				}
				list.Add((dwProcessId, text));
			}
		}
		catch
		{
		}
		finally
		{
			if (pSessionHandle != 0)
			{
				try
				{
					RmEndSession(pSessionHandle);
				}
				catch
				{
				}
			}
		}
		return list;
	}

	private static string Tidy(string app)
	{
		return Regex.Replace(app, "\\s*\\((?:64|32)[- ]?bit\\)\\s*$", "", RegexOptions.IgnoreCase).Trim();
	}

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, StringBuilder strSessionKey);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmEndSession(uint pSessionHandle);

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications, [In] RM_UNIQUE_PROCESS[]? rgApplications, uint nServices, string[]? rgsServiceNames);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo, [In][Out] RM_PROCESS_INFO[]? rgAffectedApps, ref uint lpdwRebootReasons);
}
