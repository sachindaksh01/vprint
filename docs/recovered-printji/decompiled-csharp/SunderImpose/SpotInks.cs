using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class SpotInks
{
	private static readonly Dictionary<string, List<SpotInk>> Cache = new Dictionary<string, List<SpotInk>>(StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> Process = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Cyan", "Magenta", "Yellow", "Black", "All", "None" };

	public static List<SpotInk> Scan(string? path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return new List<SpotInk>();
		}
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length > 419430400)
			{
				return new List<SpotInk>();
			}
			string key = path + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks;
			lock (Cache)
			{
				if (Cache.TryGetValue(key, out List<SpotInk> value))
				{
					return value;
				}
			}
			Dictionary<string, SpotInk> dictionary = new Dictionary<string, SpotInk>(StringComparer.OrdinalIgnoreCase);
			using (PdfDocument pdfDocument = PdfReader.Open(path, PdfDocumentOpenMode.Import))
			{
				int num = Math.Min(pdfDocument.PageCount, 40);
				HashSet<object> seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
				for (int i = 0; i < num; i++)
				{
					Walk(pdfDocument.Pages[i].Elements.GetDictionary("/Resources"), dictionary, seen, 0);
				}
			}
			List<SpotInk> list = dictionary.Values.OrderBy((SpotInk s) => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
			lock (Cache)
			{
				Cache[key] = list;
			}
			return list;
		}
		catch
		{
			return new List<SpotInk>();
		}
	}

	private static void Walk(PdfDictionary? res, Dictionary<string, SpotInk> found, HashSet<object> seen, int depth)
	{
		if (res == null || depth > 2 || !seen.Add(res))
		{
			return;
		}
		PdfDictionary dictionary = res.Elements.GetDictionary("/ColorSpace");
		if (dictionary != null)
		{
			foreach (string key in dictionary.Elements.Keys)
			{
				Read(Deref(dictionary.Elements[key]), found, 0);
			}
		}
		if (depth >= 2)
		{
			return;
		}
		PdfDictionary dictionary2 = res.Elements.GetDictionary("/XObject");
		if (dictionary2 == null)
		{
			return;
		}
		foreach (string key2 in dictionary2.Elements.Keys)
		{
			if (Deref(dictionary2.Elements[key2]) is PdfDictionary pdfDictionary && pdfDictionary.Elements.GetName("/Subtype") == "/Form")
			{
				Walk(pdfDictionary.Elements.GetDictionary("/Resources"), found, seen, depth + 1);
			}
		}
	}

	private static PdfItem? Deref(PdfItem? item)
	{
		if (!(item is PdfReference pdfReference))
		{
			return item;
		}
		return pdfReference.Value;
	}

	private static void Read(PdfItem? item, Dictionary<string, SpotInk> found, int depth)
	{
		if (!(item is PdfArray pdfArray) || pdfArray.Elements.Count < 2 || depth > 2)
		{
			return;
		}
		string text = (Deref(pdfArray.Elements[0]) as PdfName)?.Value ?? "";
		if (text == "/Separation" && Deref(pdfArray.Elements[1]) is PdfName pdfName)
		{
			string text2 = Decode(pdfName.Value);
			if (!Process.Contains(text2) && !found.ContainsKey(text2))
			{
				found[text2] = Alt(text2, (pdfArray.Elements.Count > 2) ? Deref(pdfArray.Elements[2]) : null, (pdfArray.Elements.Count > 3) ? Deref(pdfArray.Elements[3]) : null);
			}
			return;
		}
		if (text == "/DeviceN" && Deref(pdfArray.Elements[1]) is PdfArray pdfArray2)
		{
			{
				foreach (PdfItem element in pdfArray2.Elements)
				{
					if (Deref(element) is PdfName pdfName2)
					{
						string text3 = Decode(pdfName2.Value);
						if (!Process.Contains(text3) && !found.ContainsKey(text3))
						{
							found[text3] = new SpotInk(text3, 0.0, 0.0, 0.0, 0.5);
						}
					}
				}
				return;
			}
		}
		if (text == "/Indexed" && pdfArray.Elements.Count > 1)
		{
			Read(Deref(pdfArray.Elements[1]), found, depth + 1);
		}
	}

	private static string Decode(string pdfName)
	{
		string text = (pdfName.StartsWith('/') ? pdfName.Substring(1) : pdfName);
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < text.Length; i++)
		{
			if (text[i] == '#' && i + 2 < text.Length && int.TryParse(text.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var result))
			{
				stringBuilder.Append((char)result);
				i += 2;
			}
			else
			{
				stringBuilder.Append(text[i]);
			}
		}
		return stringBuilder.ToString();
	}

	private static SpotInk Alt(string name, PdfItem? altSpace, PdfItem? fn)
	{
		try
		{
			string text = (altSpace as PdfName)?.Value ?? ((!(altSpace is PdfArray pdfArray) || pdfArray.Elements.Count <= 0) ? "" : ((Deref(pdfArray.Elements[0]) as PdfName)?.Value ?? ""));
			PdfArray c1;
			if (fn is PdfDictionary pdfDictionary && pdfDictionary.Elements.GetInteger("/FunctionType") == 2)
			{
				c1 = pdfDictionary.Elements.GetArray("/C1");
				if (c1 != null)
				{
					if (text == "/DeviceCMYK" && c1.Elements.Count >= 4)
					{
						return new SpotInk(name, V(0), V(1), V(2), V(3));
					}
					if (text == "/DeviceRGB" && c1.Elements.Count >= 3)
					{
						double num = V(0);
						double num2 = V(1);
						double num3 = V(2);
						double num4 = 1.0 - Math.Max(num, Math.Max(num2, num3));
						if (num4 >= 0.999)
						{
							return new SpotInk(name, 0.0, 0.0, 0.0, 1.0);
						}
						return new SpotInk(name, (1.0 - num - num4) / (1.0 - num4), (1.0 - num2 - num4) / (1.0 - num4), (1.0 - num3 - num4) / (1.0 - num4), num4);
					}
					if (text == "/DeviceGray" && c1.Elements.Count >= 1)
					{
						return new SpotInk(name, 0.0, 0.0, 0.0, 1.0 - V(0));
					}
				}
			}
			double V(int i)
			{
				if (i >= c1.Elements.Count)
				{
					return 0.0;
				}
				return Num(Deref(c1.Elements[i]));
			}
		}
		catch
		{
		}
		return new SpotInk(name, 0.0, 0.0, 0.0, 0.5);
	}

	private static double Num(PdfItem? i)
	{
		if (!(i is PdfReal { Value: var value }))
		{
			if (i is PdfInteger pdfInteger)
			{
				return pdfInteger.Value;
			}
			return 0.0;
		}
		return value;
	}
}
