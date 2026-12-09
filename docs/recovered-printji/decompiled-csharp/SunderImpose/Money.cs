using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SunderImpose;

public static class Money
{
	private static readonly Regex Lead = new Regex("^(₹|rs\\.?|inr)\\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static string Clean(string? s)
	{
		string input = (s ?? "").Trim();
		input = Lead.Replace(input, "");
		if (input.EndsWith("/-"))
		{
			string text = input;
			input = text.Substring(0, text.Length - 2);
		}
		return input.Replace(",", "").Replace(" ", "");
	}

	public static long Paise(string? s)
	{
		string text = Clean(s);
		if (text.Length == 0 || text == "." || !Regex.IsMatch(text, "^[0-9]{0,11}(\\.[0-9]*)?\\z"))
		{
			return -1L;
		}
		int num = text.IndexOf('.');
		string text2 = ((num < 0) ? text : text.Substring(0, num));
		string text3 = ((num < 0) ? "" : text.Substring(num + 1));
		text3 = (text3 + "000").Substring(0, 3);
		long num2 = ((text2.Length == 0) ? 0 : long.Parse(text2, CultureInfo.InvariantCulture));
		int num3 = int.Parse(text3, CultureInfo.InvariantCulture);
		return num2 * 100 + num3 / 10 + ((num3 % 10 >= 5) ? 1 : 0);
	}

	public static long QtyMilli(string? s)
	{
		string text = (s ?? "").Trim().Replace(",", "").Replace(" ", "");
		if (text.Length == 0 || text == "." || !Regex.IsMatch(text, "^[0-9]{0,9}(\\.[0-9]*)?\\z"))
		{
			return -1L;
		}
		int num = text.IndexOf('.');
		string text2 = ((num < 0) ? text : text.Substring(0, num));
		string text3 = ((num < 0) ? "" : text.Substring(num + 1));
		text3 = (text3 + "0000").Substring(0, 4);
		long num2 = ((text2.Length == 0) ? 0 : long.Parse(text2, CultureInfo.InvariantCulture));
		int num3 = int.Parse(text3, CultureInfo.InvariantCulture);
		return num2 * 1000 + num3 / 10 + ((num3 % 10 >= 5) ? 1 : 0);
	}

	public static string Group(long n)
	{
		string text = Math.Abs(n).ToString(CultureInfo.InvariantCulture);
		if (text.Length > 3)
		{
			string text2 = text;
			string text3 = text2.Substring(0, text2.Length - 3);
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < text3.Length; i++)
			{
				if (i > 0 && (text3.Length - i) % 2 == 0)
				{
					stringBuilder.Append(',');
				}
				stringBuilder.Append(text3[i]);
			}
			string text4 = stringBuilder?.ToString();
			string text5 = text;
			text = text4 + "," + text5.Substring(text5.Length - 3);
		}
		if (n >= 0)
		{
			return text;
		}
		return "-" + text;
	}

	public static string Rs(long paise)
	{
		long num = Math.Abs(paise);
		string text = "₹" + Group(num / 100) + ((num % 100 != 0L) ? ("." + (num % 100).ToString("00", CultureInfo.InvariantCulture)) : "");
		if (paise >= 0)
		{
			return text;
		}
		return "-" + text;
	}

	public static string Amount(long paise)
	{
		long num = Math.Abs(paise);
		string text = Group(num / 100) + "." + (num % 100).ToString("00", CultureInfo.InvariantCulture);
		if (paise >= 0)
		{
			return text;
		}
		return "-" + text;
	}

	public static string Input(long paise)
	{
		if (paise >= 0)
		{
			if (paise % 100 != 0L)
			{
				return (paise / 100).ToString(CultureInfo.InvariantCulture) + "." + (paise % 100).ToString("00", CultureInfo.InvariantCulture);
			}
			return (paise / 100).ToString(CultureInfo.InvariantCulture);
		}
		return "";
	}

	public static string Rate(long paise)
	{
		if (paise % 100 != 0L)
		{
			return Amount(paise);
		}
		return Group(paise / 100);
	}

	public static string Qty(string q)
	{
		long num = QtyMilli(q);
		if (num < 0)
		{
			return q;
		}
		string text = Group(num / 1000);
		long num2 = num % 1000;
		if (num2 != 0L)
		{
			return text + "." + num2.ToString("000", CultureInfo.InvariantCulture).TrimEnd('0');
		}
		return text;
	}

	public static string Pct(int bp)
	{
		return ((bp % 100 == 0) ? (bp / 100).ToString(CultureInfo.InvariantCulture) : ((decimal)bp / 100m).ToString("0.##", CultureInfo.InvariantCulture)) + "%";
	}
}
