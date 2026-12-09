using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class PdfToolkit
{
	public sealed class SrcFile
	{
		public string Path = "";

		public int PageCount;

		public string Range = "";

		public string Name => System.IO.Path.GetFileName(Path);
	}

	public readonly record struct Pick(int FileIndex, int PageIndex, int Rotate);

	public enum Op
	{
		MergeOnly,
		CommonBack,
		RepeatEachPage,
		RepeatWholeFile,
		Reverse,
		OddPages,
		EvenPages,
		CustomOrder,
		RotatePages,
		SplitParts
	}

	public static int CountPages(string path)
	{
		try
		{
			using PdfDocument pdfDocument = PdfReader.Open(path, PdfDocumentOpenMode.Import);
			return pdfDocument.PageCount;
		}
		catch
		{
			return 0;
		}
	}

	public static List<int> ParseRange(string text, int pageCount)
	{
		List<int> list = new List<int>();
		if (pageCount <= 0)
		{
			return list;
		}
		text = (text ?? "").Trim().ToLowerInvariant();
		if (text.Length == 0 || text == "all" || text == "1-end")
		{
			for (int i = 0; i < pageCount; i++)
			{
				list.Add(i);
			}
			return list;
		}
		string[] array = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		for (int j = 0; j < array.Length; j++)
		{
			string text2 = array[j].Replace("end", pageCount.ToString());
			int num = text2.IndexOf('-');
			if (num < 0)
			{
				if (int.TryParse(text2, out var result) && result >= 1 && result <= pageCount)
				{
					list.Add(result - 1);
				}
			}
			else
			{
				if (!int.TryParse(text2.Substring(0, num), out var result2) || !int.TryParse(text2.Substring(num + 1), out var result3) || Math.Min(result2, result3) > pageCount)
				{
					continue;
				}
				result2 = Math.Clamp(result2, 1, pageCount);
				result3 = Math.Clamp(result3, 1, pageCount);
				if (result2 <= result3)
				{
					for (int k = result2; k <= result3; k++)
					{
						list.Add(k - 1);
					}
					continue;
				}
				for (int num2 = result2; num2 >= result3; num2--)
				{
					list.Add(num2 - 1);
				}
			}
		}
		return list;
	}

	private static List<Pick> BaseSequence(IReadOnlyList<SrcFile> files, int skipLast = 0)
	{
		List<Pick> list = new List<Pick>();
		for (int i = 0; i < files.Count - skipLast; i++)
		{
			foreach (int item in ParseRange(files[i].Range, files[i].PageCount))
			{
				list.Add(new Pick(i, item, 0));
			}
		}
		return list;
	}

	public static List<Pick> BuildPlan(Op op, IReadOnlyList<SrcFile> files, int n = 2, bool backFirst = false, string order = "", int rotate = 180, string rotateWhich = "all")
	{
		if (files.Count == 0)
		{
			return new List<Pick>();
		}
		switch (op)
		{
		case Op.CommonBack:
		{
			if (files.Count < 2)
			{
				throw new InvalidOperationException("Add the fronts file first, then the common back file (last in the list).");
			}
			List<Pick> list4 = BaseSequence(files, 1);
			int num = files.Count - 1;
			List<int> list5 = ParseRange(files[num].Range, files[num].PageCount);
			if (list5.Count == 0)
			{
				throw new InvalidOperationException("The back file has no pages selected.");
			}
			List<Pick> list6 = new List<Pick>(list4.Count * 2);
			for (int num2 = 0; num2 < list4.Count; num2++)
			{
				Pick item = new Pick(num, list5[num2 % list5.Count], 0);
				if (backFirst)
				{
					list6.Add(item);
					list6.Add(list4[num2]);
				}
				else
				{
					list6.Add(list4[num2]);
					list6.Add(item);
				}
			}
			return list6;
		}
		case Op.RepeatEachPage:
		{
			List<Pick> list7 = BaseSequence(files);
			List<Pick> list8 = new List<Pick>(list7.Count * Math.Max(1, n));
			{
				foreach (Pick item2 in list7)
				{
					for (int num3 = 0; num3 < Math.Max(1, n); num3++)
					{
						list8.Add(item2);
					}
				}
				return list8;
			}
		}
		case Op.RepeatWholeFile:
		{
			List<Pick> list9 = BaseSequence(files);
			List<Pick> list10 = new List<Pick>(list9.Count * Math.Max(1, n));
			for (int num4 = 0; num4 < Math.Max(1, n); num4++)
			{
				list10.AddRange(list9);
			}
			return list10;
		}
		case Op.Reverse:
		{
			List<Pick> list2 = BaseSequence(files);
			list2.Reverse();
			return list2;
		}
		case Op.OddPages:
			return BaseSequence(files).Where((Pick _, int num5) => num5 % 2 == 0).ToList();
		case Op.EvenPages:
			return BaseSequence(files).Where((Pick _, int num5) => num5 % 2 == 1).ToList();
		case Op.CustomOrder:
		{
			List<Pick> seq = BaseSequence(files);
			List<int> list3 = ParseRange(order, seq.Count);
			if (list3.Count == 0)
			{
				throw new InvalidOperationException("Type the page order, e.g.  5,1-3,9-end");
			}
			return list3.Select((int index) => seq[index]).ToList();
		}
		case Op.RotatePages:
		{
			List<Pick> list = BaseSequence(files);
			for (int i = 0; i < list.Count; i++)
			{
				if ((rotateWhich == "odd") ? (i % 2 == 0) : (!(rotateWhich == "even") || i % 2 == 1))
				{
					list[i] = list[i] with
					{
						Rotate = (rotate % 360 + 360) % 360
					};
				}
			}
			return list;
		}
		default:
			return BaseSequence(files);
		}
	}

	public static int Execute(IReadOnlyList<SrcFile> files, IReadOnlyList<Pick> plan, string outPath)
	{
		Dictionary<int, PdfDocument> dictionary = new Dictionary<int, PdfDocument>();
		try
		{
			using PdfDocument pdfDocument = new PdfDocument();
			foreach (Pick item in plan)
			{
				if (!dictionary.TryGetValue(item.FileIndex, out var value))
				{
					value = PdfReader.Open(files[item.FileIndex].Path, PdfDocumentOpenMode.Import);
					dictionary[item.FileIndex] = value;
				}
				if (item.PageIndex >= 0 && item.PageIndex < value.PageCount)
				{
					PdfPage pdfPage = pdfDocument.AddPage(value.Pages[item.PageIndex]);
					if (item.Rotate != 0)
					{
						pdfPage.Rotate = (pdfPage.Rotate + item.Rotate) % 360;
					}
				}
			}
			int pageCount = pdfDocument.PageCount;
			pdfDocument.Save(outPath);
			return pageCount;
		}
		finally
		{
			foreach (PdfDocument value2 in dictionary.Values)
			{
				value2.Dispose();
			}
		}
	}

	public static List<string> ExecuteSplit(IReadOnlyList<SrcFile> files, IReadOnlyList<Pick> plan, string outPath, int per)
	{
		per = Math.Max(1, per);
		List<string> list = new List<string>();
		string path = Path.GetDirectoryName(outPath) ?? "";
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(outPath);
		int num = (plan.Count + per - 1) / per;
		for (int i = 0; i < num; i++)
		{
			List<Pick> plan2 = plan.Skip(i * per).Take(per).ToList();
			string text = Path.Combine(path, $"{fileNameWithoutExtension}_part{i + 1:00}.pdf");
			Execute(files, plan2, text);
			list.Add(text);
		}
		return list;
	}
}
