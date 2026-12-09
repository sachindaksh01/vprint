using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace SunderImpose;

public static class UpdateHold
{
	public sealed class Entry
	{
		public string Version = "";

		public int Fails;

		public DateTime LastUtc;
	}

	public const string FileName = "update_hold.json";

	public const int FailsToHold = 2;

	public static readonly TimeSpan HoldFor = TimeSpan.FromHours(24);

	private static readonly Regex RxVersion = new Regex("\"Version\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);

	private static readonly Regex RxFails = new Regex("\"Fails\"\\s*:\\s*(\\d+)", RegexOptions.IgnoreCase);

	private static readonly Regex RxLast = new Regex("\"LastUtc\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);

	public static Version? Parse(string? v)
	{
		if (string.IsNullOrWhiteSpace(v) || !Version.TryParse(v.Trim(), out Version result) || (object)result == null)
		{
			return null;
		}
		return new Version(result.Major, result.Minor, Math.Max(result.Build, 0), Math.Max(result.Revision, 0));
	}

	public static bool SameVersion(string? a, string? b)
	{
		Version version = Parse(a);
		Version version2 = Parse(b);
		if ((object)version != null && (object)version2 != null)
		{
			return version == version2;
		}
		return false;
	}

	public static Entry? Read(string root)
	{
		try
		{
			string path = Path.Combine(root, "update_hold.json");
			if (!File.Exists(path))
			{
				return null;
			}
			string input = File.ReadAllText(path);
			Match match = RxVersion.Match(input);
			Match match2 = RxFails.Match(input);
			Match match3 = RxLast.Match(input);
			if (!match.Success || !match2.Success || (object)Parse(match.Groups[1].Value) == null)
			{
				return null;
			}
			DateTime.TryParse(match3.Success ? match3.Groups[1].Value : "", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result);
			return new Entry
			{
				Version = match.Groups[1].Value,
				Fails = int.Parse(match2.Groups[1].Value, CultureInfo.InvariantCulture),
				LastUtc = result
			};
		}
		catch
		{
			return null;
		}
	}

	public static bool Held(Entry? e, string version, DateTime nowUtc)
	{
		if (e != null && SameVersion(e.Version, version) && e.Fails >= 2 && nowUtc - e.LastUtc < HoldFor)
		{
			return e.LastUtc - nowUtc < TimeSpan.FromHours(1);
		}
		return false;
	}

	public static bool Held(string root, string version, DateTime nowUtc)
	{
		return Held(Read(root), version, nowUtc);
	}

	public static DateTime Until(Entry e)
	{
		return e.LastUtc + HoldFor;
	}

	public static void Write(string root, string version, int fails, DateTime nowUtc)
	{
		try
		{
			string contents = "{\"Version\":\"" + version.Replace("\"", "") + "\",\"Fails\":" + fails.ToString(CultureInfo.InvariantCulture) + ",\"LastUtc\":\"" + nowUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) + "\"}";
			string text = Path.Combine(root, "update_hold.json");
			string text2 = text + ".tmp";
			File.WriteAllText(text2, contents);
			if (File.Exists(text))
			{
				File.Delete(text);
			}
			File.Move(text2, text);
		}
		catch
		{
		}
	}

	public static int NoteFail(string root, string version, DateTime nowUtc)
	{
		Entry entry = Read(root);
		int num = ((entry == null || !SameVersion(entry.Version, version)) ? 1 : (entry.Fails + 1));
		Write(root, version, num, nowUtc);
		return num;
	}

	public static void ClearUpTo(string root, string runningVersion)
	{
		try
		{
			Entry entry = Read(root);
			Version version = Parse(runningVersion);
			Version version2 = ((entry == null) ? null : Parse(entry.Version));
			string path = Path.Combine(root, "update_hold.json");
			if (File.Exists(path) && ((object)version2 == null || ((object)version != null && version >= version2)))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}
}
