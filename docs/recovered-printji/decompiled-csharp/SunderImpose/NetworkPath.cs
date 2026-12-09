using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace SunderImpose;

public static class NetworkPath
{
	public static bool IsUnc(string path)
	{
		if (!string.IsNullOrWhiteSpace(path))
		{
			return path.StartsWith("\\\\", StringComparison.Ordinal);
		}
		return false;
	}

	public static string? ToUnc(string path)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				return null;
			}
			if (IsUnc(path))
			{
				return path;
			}
			string fullPath = Path.GetFullPath(path);
			if (fullPath.Length < 3 || fullPath[1] != ':')
			{
				return null;
			}
			string text = MappedTo(fullPath.Substring(0, 2));
			if (text != null)
			{
				return text.TrimEnd('\\') + fullPath.Substring(2);
			}
			return ThroughLocalShare(fullPath);
		}
		catch
		{
			return null;
		}
	}

	private static string? MappedTo(string drive)
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			int length = stringBuilder.Capacity;
			return (WNetGetConnection(drive, stringBuilder, ref length) == 0 && stringBuilder.Length > 0) ? stringBuilder.ToString() : null;
		}
		catch
		{
			return null;
		}
	}

	[DllImport("mpr.dll", CharSet = CharSet.Unicode)]
	private static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);

	private static string? ThroughLocalShare(string full)
	{
		try
		{
			string machineName = Environment.MachineName;
			(string, string) tuple = ("", "");
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT Name, Path, Type FROM Win32_Share");
			foreach (ManagementObject item in managementObjectSearcher.Get().Cast<ManagementObject>())
			{
				string text = ((item["Name"] as string) ?? "").Trim();
				string text2 = ((item["Path"] as string) ?? "").Trim();
				if (((item["Type"] is uint num) ? num : 999) == 0 && !text.EndsWith("$") && text2.Length >= 3 && full.StartsWith(text2.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && text2.Length > tuple.Item2.Length)
				{
					tuple = (text, text2);
				}
			}
			if (tuple.Item1.Length == 0)
			{
				return null;
			}
			string text3 = full.Substring(tuple.Item2.TrimEnd('\\').Length).TrimStart('\\');
			return "\\\\" + machineName + "\\" + tuple.Item1 + "\\" + text3;
		}
		catch
		{
			return null;
		}
	}

	public static string Pretty(string unc)
	{
		if (string.IsNullOrEmpty(unc))
		{
			return "";
		}
		string[] array = unc.TrimStart('\\').Split('\\');
		if (array.Length <= 3)
		{
			return unc;
		}
		return "\\\\" + array[0] + "\\" + array[1] + "\\…\\" + array[^1];
	}
}
