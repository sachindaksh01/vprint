using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SunderImpose;

internal static class ShellReport
{
	private static readonly (Regex Rx, string Say)[] Rules = new (Regex, string)[34]
	{
		(new Regex("^UNHEALTHY\\s+(\\S+\\s+-> \\w+)"), "unhealthy {0}"),
		(new Regex("^ROLLBACK -> (\\S+)"), "rollback to {0}"),
		(new Regex("^FAILED TRIAL (\\S+ \\(\\w+\\), \\d+ times?(?: — held for 24 hours)?)"), "trial failed {0}"),
		(new Regex("^HELD (\\S+: it did not start here \\d+ times)"), "held {0}"),
		(new Regex("^pending (\\S+ held: it did not start here \\d+ times)"), "pending {0}"),
		(new Regex("^INCOMPLETE\\s+(\\S+\\s+\\(missing [^)]{1,60}\\))"), "incomplete {0}"),
		(new Regex("^REPAIRED -> (\\S+)"), "repaired {0}"),
		(new Regex("^repair of (\\S+) failed"), "repair of {0} failed"),
		(new Regex("^CHECKSUM MISMATCH for (\\S+)"), "checksum mismatch {0}"),
		(new Regex("^package (\\S+) is not a whole app"), "package {0} not whole"),
		(new Regex("^(?:update|repair|bootstrap): (\\S+ is in use)"), "{0}"),
		(new Regex("^(?:update|repair|bootstrap): (\\S+ started running meanwhile)"), "{0}"),
		(new Regex("^\\s*slow start \\((\\d+ s)\\)"), "slow start {0}"),
		(new Regex("^\\s*the copy that never came up was ended"), "hung copy ended"),
		(new Regex("^\\s*start exception: (.{1,70})"), "start exception: {0}"),
		(new Regex("^\\s*via the host: (\\w+)"), "host exe: {0}"),
		(new Regex("^runtime: Windows' own \\.NET (\\S+ (?:is missing|failed the app|marked).{0,70})"), ".NET {0}"),
		(new Regex("^runtime: (\\S+ died at start on Windows' own \\.NET \\S+)"), "{0}"),
		(new Regex("^runtime: (CHECKSUM MISMATCH|package not whole|private copy not fetched.{0,50})"), ".NET copy: {0}"),
		(new Regex("^runtime error: (.{1,70})"), ".NET copy error: {0}"),
		(new Regex("^((?:update|prune|repair|bootstrap|apply-pending|state read|state write) error: .{1,70})"), "{0}"),
		(new Regex("^pending (\\S+ is not whole on disk \\([^)]{1,50}\\))"), "pending {0}"),
		(new Regex("^state\\.json present but its version is missing"), "state points at a missing version"),
		(new Regex("^download error: (.{1,70})"), "download error: {0}"),
		(new Regex("^===== REPAIR(.{0,24}) ====="), "repair run{0}"),
		(new Regex("^\\s*exited before it was up, (code 0x[0-9A-F]{8})"), "exited before up, {0}"),
		(new Regex("^\\s*died (\\d+ s after it said it was up, code 0x[0-9A-F]{8})"), "died {0}"),
		(new Regex("^\\s*first start on this PC: (\\w+) — once more"), "first start retry after {0}"),
		(new Regex("^the running copy stayed"), "newer copy stepped back (PrintJi open and in use)"),
		(new Regex("^card closed by the customer"), "first-start card closed by the customer"),
		(new Regex("^CRASH(?: \\(window\\))?: (.{1,90})"), "launcher crash: {0}"),
		(new Regex("^FATAL: .*?\\((?!printji\\.in\\))((?:[^()]|\\([^()]{0,60}\\)){3,120})\\)"), "fatal ({0})"),
		(new Regex("^FATAL: (.{1,120})"), "fatal: {0}"),
		(new Regex("^RUN EXCEPTION: (.{1,90})"), "exception: {0}")
	};

	private static readonly Regex Stamp = new Regex("^(\\d{4}-\\d{2}-\\d{2} \\d{2}:\\d{2}:\\d{2}\\.\\d{3})  (.*)$");

	internal static (List<string> Lines, string Newest) Pick(IEnumerable<string> log, string seen, DateTime now)
	{
		List<string> list = new List<string>();
		string text = seen;
		string strB = ((seen.Length > 0) ? seen : now.AddDays(-1.0).ToString("yyyy-MM-dd HH:mm:ss.fff"));
		foreach (string item3 in log)
		{
			Match match = Stamp.Match(item3);
			if (!match.Success)
			{
				continue;
			}
			string value = match.Groups[1].Value;
			string value2 = match.Groups[2].Value;
			if (string.CompareOrdinal(value, strB) <= 0)
			{
				continue;
			}
			if (string.CompareOrdinal(value, text) > 0)
			{
				text = value;
			}
			(Regex, string)[] rules = Rules;
			for (int i = 0; i < rules.Length; i++)
			{
				(Regex, string) tuple = rules[i];
				Regex item = tuple.Item1;
				string item2 = tuple.Item2;
				Match match2 = item.Match(value2);
				if (match2.Success)
				{
					string arg = ((match2.Groups.Count > 1) ? Regex.Replace(match2.Groups[1].Value, "\\s+", " ").Trim() : "");
					list.Add(value.Substring(5, 11) + " " + string.Format(item2, arg).Trim());
					break;
				}
			}
		}
		return (Lines: (from l in list.AsEnumerable().Reverse()
			group l by l.Substring(12) into g
			select g.First()).Take(12).Reverse().ToList(), Newest: text);
	}

	public static void SendNew()
	{
		try
		{
			string text = UpdateService.InstallRoot();
			if (text == null)
			{
				return;
			}
			string path = Path.Combine(text, "shell.log");
			if (!File.Exists(path))
			{
				return;
			}
			string[] log;
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			{
				if (fileStream.Length > 400000)
				{
					fileStream.Seek(-400000L, SeekOrigin.End);
				}
				using StreamReader streamReader = new StreamReader(fileStream);
				log = (from l in streamReader.ReadToEnd().Split('\n')
					select l.TrimEnd('\r')).ToArray();
			}
			(List<string> Lines, string Newest) tuple = Pick(log, TelemetryState.ShellLogSeen, DateTime.Now);
			List<string> item = tuple.Lines;
			string item2 = tuple.Newest;
			StringBuilder stringBuilder = new StringBuilder();
			foreach (string item3 in item)
			{
				if (stringBuilder.Length > 0 && stringBuilder.Length + item3.Length + 3 > 180)
				{
					Telemetry.Log("launcher", "", stringBuilder.ToString());
					stringBuilder.Clear();
				}
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Append(" | ");
				}
				stringBuilder.Append(item3);
			}
			if (stringBuilder.Length > 0)
			{
				Telemetry.Log("launcher", "", stringBuilder.ToString());
			}
			if (item2 != TelemetryState.ShellLogSeen)
			{
				TelemetryState.ShellLogSeen = item2;
			}
		}
		catch
		{
		}
	}
}
