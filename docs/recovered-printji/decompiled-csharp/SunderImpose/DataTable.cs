using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace SunderImpose;

public static class DataTable
{
	public sealed class Table
	{
		public List<string> Headers { get; } = new List<string>();

		public List<string[]> Rows { get; } = new List<string[]>();

		public string Sheet { get; set; } = "";

		public int Count => Rows.Count;
	}

	private enum DateKind
	{
		Date,
		Time,
		DateTime
	}

	static DataTable()
	{
		try
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		}
		catch
		{
		}
	}

	public static bool IsExcel(string path)
	{
		if (!Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
		{
			return Path.GetExtension(path).Equals(".xlsm", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static Table Load(string path)
	{
		try
		{
			return IsExcel(path) ? LoadXlsx(path) : LoadCsv(path);
		}
		catch
		{
			return new Table();
		}
	}

	public static Table LoadCsv(string path)
	{
		Table table = new Table();
		string text = ReadText(path);
		char delim = Sniff(text);
		List<string[]> list = ParseCsv(text, delim);
		bool flag = false;
		foreach (string[] item in list)
		{
			if (item.All((string c) => c.Trim().Length == 0))
			{
				continue;
			}
			if (!flag)
			{
				for (int num = 0; num < item.Length; num++)
				{
					table.Headers.Add((item[num].Trim().Length > 0) ? item[num].Trim() : ("col" + (num + 1)));
				}
				flag = true;
				continue;
			}
			string[] array = new string[table.Headers.Count];
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				array[num2] = ((num2 < item.Length) ? item[num2].Trim() : "");
			}
			table.Rows.Add(array);
		}
		return table;
	}

	private static string ReadText(string path)
	{
		byte[] bytes = File.ReadAllBytes(path);
		try
		{
			return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\ufeff');
		}
		catch
		{
			try
			{
				return Encoding.GetEncoding(1252).GetString(bytes);
			}
			catch
			{
				return Encoding.Latin1.GetString(bytes);
			}
		}
	}

	private static char Sniff(string text)
	{
		string source = ((text.Length > 65536) ? text.Substring(0, 65536) : text);
		int num = source.Count((char ch) => ch == ',');
		int num2 = source.Count((char ch) => ch == ';');
		int num3 = source.Count((char ch) => ch == '\t');
		int val = source.Count((char ch) => ch == '|');
		int num4 = Math.Max(Math.Max(num, num2), Math.Max(num3, val));
		if (num4 == 0)
		{
			return ',';
		}
		if (num4 != num)
		{
			if (num4 != num2)
			{
				if (num4 != num3)
				{
					return '|';
				}
				return '\t';
			}
			return ';';
		}
		return ',';
	}

	public static List<string[]> ParseCsv(string text, char delim)
	{
		List<string[]> list = new List<string[]>();
		List<string> list2 = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = false;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (flag)
			{
				if (c == '"')
				{
					if (i + 1 < text.Length && text[i + 1] == '"')
					{
						stringBuilder.Append('"');
						i++;
					}
					else
					{
						flag = false;
					}
				}
				else
				{
					stringBuilder.Append(c);
				}
				continue;
			}
			if (c == '"')
			{
				flag = true;
				continue;
			}
			if (c == delim)
			{
				list2.Add(stringBuilder.ToString());
				stringBuilder.Clear();
				continue;
			}
			switch (c)
			{
			case '\n':
				list2.Add(stringBuilder.ToString());
				stringBuilder.Clear();
				list.Add(list2.ToArray());
				list2.Clear();
				break;
			default:
				stringBuilder.Append(c);
				break;
			case '\r':
				break;
			}
		}
		if (stringBuilder.Length > 0 || list2.Count > 0)
		{
			list2.Add(stringBuilder.ToString());
			list.Add(list2.ToArray());
		}
		return list;
	}

	public static Table LoadXlsx(string path)
	{
		Table table = new Table();
		using ZipArchive zipArchive = ZipFile.OpenRead(path);
		XNamespace xNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
		XNamespace xNamespace2 = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
		List<string> list = new List<string>();
		ZipArchiveEntry entry = zipArchive.GetEntry("xl/sharedStrings.xml");
		if (entry != null)
		{
			using Stream stream = entry.Open();
			foreach (XElement item in XDocument.Load(stream).Root.Elements(xNamespace + "si"))
			{
				list.Add(string.Concat(from x in item.Descendants(xNamespace + "t")
					select x.Value));
			}
		}
		Dictionary<int, DateKind> dictionary = DateStyles(zipArchive, xNamespace);
		bool date = false;
		string entryName = "xl/worksheets/sheet1.xml";
		try
		{
			ZipArchiveEntry entry2 = zipArchive.GetEntry("xl/workbook.xml");
			ZipArchiveEntry entry3 = zipArchive.GetEntry("xl/_rels/workbook.xml.rels");
			if (entry2 != null && entry3 != null)
			{
				using Stream stream2 = entry2.Open();
				XDocument xDocument = XDocument.Load(stream2);
				string text = ((string?)xDocument.Root.Element(xNamespace + "workbookPr")?.Attribute("date1904")) ?? "";
				bool flag = ((text == "1" || text == "true") ? true : false);
				date = flag;
				XElement xElement = xDocument.Root.Element(xNamespace + "sheets")?.Elements(xNamespace + "sheet").FirstOrDefault();
				if (xElement != null)
				{
					table.Sheet = ((string?)xElement.Attribute("name")) ?? "";
					string rid = ((string?)xElement.Attribute(xNamespace2 + "id")) ?? "";
					using Stream stream3 = entry3.Open();
					XDocument xDocument2 = XDocument.Load(stream3);
					XNamespace xNamespace3 = "http://schemas.openxmlformats.org/package/2006/relationships";
					string text2 = xDocument2.Root.Elements(xNamespace3 + "Relationship").FirstOrDefault((XElement r) => (string?)r.Attribute("Id") == rid)?.Attribute("Target")?.Value;
					if (!string.IsNullOrEmpty(text2))
					{
						entryName = (text2.StartsWith("/") ? text2.TrimStart('/') : ("xl/" + text2.TrimStart('/')));
					}
				}
			}
		}
		catch
		{
		}
		ZipArchiveEntry zipArchiveEntry = zipArchive.GetEntry(entryName) ?? zipArchive.Entries.FirstOrDefault((ZipArchiveEntry e) => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase));
		if (zipArchiveEntry == null)
		{
			return table;
		}
		using Stream stream4 = zipArchiveEntry.Open();
		XDocument xDocument3 = XDocument.Load(stream4);
		List<Dictionary<int, string>> list2 = new List<Dictionary<int, string>>();
		foreach (XElement item2 in xDocument3.Root.Element(xNamespace + "sheetData")?.Elements(xNamespace + "row") ?? Enumerable.Empty<XElement>())
		{
			Dictionary<int, string> dictionary2 = new Dictionary<int, string>();
			using (IEnumerator<XElement> enumerator2 = item2.Elements(xNamespace + "c").GetEnumerator())
			{
				int key;
				string value;
				for (; enumerator2.MoveNext(); dictionary2[key] = value)
				{
					XElement current3 = enumerator2.Current;
					key = ColumnIndex(((string?)current3.Attribute("r")) ?? "");
					string text3 = ((string?)current3.Attribute("t")) ?? "";
					if (text3 == "inlineStr")
					{
						value = string.Concat(from x in current3.Descendants(xNamespace + "t")
							select x.Value);
						continue;
					}
					string text4 = current3.Element(xNamespace + "v")?.Value ?? "";
					bool flag;
					switch (text3)
					{
					case "s":
					{
						value = ((int.TryParse(text4, out var result) && result >= 0 && result < list.Count) ? list[result] : "");
						continue;
					}
					case "b":
						value = ((text4 == "1") ? "TRUE" : "FALSE");
						continue;
					case "d":
						value = IsoDate(text4);
						continue;
					default:
						if (text3.Length != 0)
						{
							goto case null;
						}
						goto IL_050d;
					case null:
						{
							if (!(text3 == "n"))
							{
								flag = false;
								break;
							}
							goto IL_050d;
						}
						IL_050d:
						flag = true;
						break;
					}
					value = ((!flag || !int.TryParse((string?)current3.Attribute("s"), out var result2) || !dictionary.TryGetValue(result2, out var value2)) ? NiceNumber(text4) : SerialDate(text4, value2, date));
				}
			}
			list2.Add(dictionary2);
		}
		int num = list2.FindIndex((Dictionary<int, string> r) => r.Values.Any((string v) => v.Trim().Length > 0));
		if (num < 0)
		{
			return table;
		}
		int val = list2.Max((Dictionary<int, string> r) => (r.Count != 0) ? r.Keys.Max() : (-1));
		Dictionary<int, string> dictionary3 = list2[num];
		int num2 = Math.Max((dictionary3.Count == 0) ? (-1) : dictionary3.Keys.Max(), val) + 1;
		for (int num3 = 0; num3 < num2; num3++)
		{
			table.Headers.Add((dictionary3.TryGetValue(num3, out var value3) && value3.Trim().Length > 0) ? value3.Trim() : ("col" + (num3 + 1)));
		}
		foreach (Dictionary<int, string> item3 in list2.Skip(num + 1))
		{
			if (item3.Values.Any((string v) => v.Trim().Length > 0))
			{
				string[] array = new string[num2];
				for (int num4 = 0; num4 < num2; num4++)
				{
					array[num4] = (item3.TryGetValue(num4, out var value4) ? value4.Trim() : "");
				}
				table.Rows.Add(array);
			}
		}
		return table;
	}

	private static Dictionary<int, DateKind> DateStyles(ZipArchive zip, XNamespace ns)
	{
		Dictionary<int, DateKind> dictionary = new Dictionary<int, DateKind>();
		try
		{
			ZipArchiveEntry entry = zip.GetEntry("xl/styles.xml");
			if (entry == null)
			{
				return dictionary;
			}
			using Stream stream = entry.Open();
			XDocument xDocument = XDocument.Load(stream);
			Dictionary<int, string> dictionary2 = new Dictionary<int, string>();
			foreach (XElement item in xDocument.Root.Element(ns + "numFmts")?.Elements(ns + "numFmt") ?? Enumerable.Empty<XElement>())
			{
				if (int.TryParse((string?)item.Attribute("numFmtId"), out var result))
				{
					dictionary2[result] = ((string?)item.Attribute("formatCode")) ?? "";
				}
			}
			int num = 0;
			foreach (XElement item2 in xDocument.Root.Element(ns + "cellXfs")?.Elements(ns + "xf") ?? Enumerable.Empty<XElement>())
			{
				if (int.TryParse((string?)item2.Attribute("numFmtId"), out var result2))
				{
					DateKind? dateKind = (dictionary2.TryGetValue(result2, out var value) ? KindOfFormat(value) : BuiltInKind(result2));
					if (dateKind.HasValue)
					{
						dictionary[num] = dateKind.Value;
					}
				}
				num++;
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static DateKind? BuiltInKind(int id)
	{
		switch (id)
		{
		case 14:
		case 15:
		case 16:
		case 17:
			return DateKind.Date;
		case 18:
		case 19:
		case 20:
		case 21:
			return DateKind.Time;
		case 22:
			return DateKind.DateTime;
		case 27:
		case 28:
		case 29:
		case 30:
		case 31:
			return DateKind.Date;
		case 32:
		case 33:
		case 34:
		case 35:
			return DateKind.Time;
		case 36:
			return DateKind.Date;
		case 45:
		case 46:
		case 47:
			return DateKind.Time;
		case 50:
		case 51:
		case 52:
		case 53:
		case 54:
		case 55:
		case 56:
		case 57:
		case 58:
			return DateKind.Date;
		default:
			return null;
		}
	}

	private static DateKind? KindOfFormat(string code)
	{
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = false;
		bool flag2 = false;
		for (int i = 0; i < code.Length; i++)
		{
			char c = code[i];
			if (c == '"')
			{
				flag = !flag;
			}
			else
			{
				if (flag)
				{
					continue;
				}
				switch (c)
				{
				case '\\':
					i++;
					continue;
				case '[':
					flag2 = true;
					continue;
				case ']':
					flag2 = false;
					continue;
				}
				if (!flag2)
				{
					stringBuilder.Append(char.ToLowerInvariant(c));
				}
			}
		}
		string text = stringBuilder.ToString();
		if (text.Contains("general"))
		{
			return null;
		}
		bool flag3 = text.Contains('d') || text.Contains('y');
		bool flag4 = text.Contains('h') || text.Contains('s');
		if (!flag3 && !flag4 && text.Contains('m'))
		{
			flag3 = true;
		}
		if (flag3 & flag4)
		{
			return DateKind.DateTime;
		}
		if (flag3)
		{
			return DateKind.Date;
		}
		if (!flag4)
		{
			return null;
		}
		return DateKind.Time;
	}

	private static string SerialDate(string v, DateKind kind, bool date1904)
	{
		if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return v;
		}
		if (result < 0.0 || result > 2958465.0)
		{
			return NiceNumber(v);
		}
		try
		{
			if (kind == DateKind.Time && result < 1.0)
			{
				return DateTime.MinValue.AddDays(result).AddSeconds(0.5).ToString("HH:mm", CultureInfo.InvariantCulture);
			}
			DateTime dateTime = (date1904 ? new DateTime(1904, 1, 1).AddDays(result) : new DateTime(1899, 12, 30).AddDays((result < 60.0) ? (result + 1.0) : result)).AddSeconds(0.5);
			bool flag = kind != DateKind.Date && Math.Abs(result - Math.Floor(result)) > 1E-06;
			return dateTime.ToString(flag ? "dd-MM-yyyy HH:mm" : "dd-MM-yyyy", CultureInfo.InvariantCulture);
		}
		catch
		{
			return NiceNumber(v);
		}
	}

	private static string IsoDate(string v)
	{
		if (!DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
		{
			return v;
		}
		return result.ToString((result.TimeOfDay.TotalSeconds >= 1.0) ? "dd-MM-yyyy HH:mm" : "dd-MM-yyyy", CultureInfo.InvariantCulture);
	}

	private static int ColumnIndex(string cellRef)
	{
		int num = 0;
		foreach (char c in cellRef)
		{
			if (c < 'A' || c > 'Z')
			{
				break;
			}
			num = num * 26 + (c - 65 + 1);
		}
		return Math.Max(0, num - 1);
	}

	private static string NiceNumber(string v)
	{
		if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			if (Math.Abs(result - Math.Round(result)) < 1E-09 && Math.Abs(result) < 1000000000000000.0)
			{
				return ((long)Math.Round(result)).ToString();
			}
			return Math.Round(result, 6).ToString(CultureInfo.InvariantCulture);
		}
		return v;
	}

	public static void WriteCsv(Table t, string path)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(string.Join(",", t.Headers.Select(Q))).Append("\r\n");
		foreach (string[] row in t.Rows)
		{
			stringBuilder.Append(string.Join(",", row.Select(Q))).Append("\r\n");
		}
		File.WriteAllText(path, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
		static string Q(string s)
		{
			if (s.IndexOfAny(new char[4] { ',', '"', '\n', '\r' }) < 0)
			{
				return s;
			}
			return "\"" + s.Replace("\"", "\"\"") + "\"";
		}
	}
}
