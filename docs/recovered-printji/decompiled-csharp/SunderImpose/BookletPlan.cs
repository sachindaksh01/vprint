using System;
using System.Collections.Generic;
using System.Linq;

namespace SunderImpose;

internal sealed class BookletPlan
{
	public Folding.Scheme Scheme;

	public int PageCount;

	public int PerSheet;

	public int SigSheets;

	public int SigPages;

	public int Signatures;

	public int Padded;

	public bool Perfect;

	public bool BlanksInMiddle;

	public bool RightToLeft;

	public readonly List<(int G, int K, int N, int S, int Start)> Sheets = new List<(int, int, int, int, int)>();

	public int Blanks => Padded - PageCount;

	public int Physical => Sheets.Count;

	public static BookletPlan For(int pageCount, ImpositionSettings s)
	{
		Folding.Scheme scheme = Folding.For(s.BookletUp);
		int num = Math.Max(1, pageCount);
		int perSheet = scheme.PerSheet;
		BookletPlan p = new BookletPlan
		{
			Scheme = scheme,
			PageCount = num,
			PerSheet = perSheet,
			Perfect = s.PerfectBound,
			BlanksInMiddle = s.BlanksInMiddle,
			RightToLeft = s.RightToLeft
		};
		if (!s.PerfectBound)
		{
			p.SigSheets = (int)Math.Ceiling((double)num / (double)perSheet);
			p.SigPages = p.SigSheets * perSheet;
			p.Signatures = 1;
			p.Padded = p.SigPages;
		}
		else
		{
			p.SigSheets = Math.Max(1, s.SheetsPerSignature);
			p.SigPages = p.SigSheets * perSheet;
			p.Signatures = (int)Math.Ceiling((double)num / (double)p.SigPages);
			int num2 = num - (p.Signatures - 1) * p.SigPages;
			p.Padded = (s.EvenSignatures ? (p.Signatures * p.SigPages) : ((p.Signatures - 1) * p.SigPages + (int)Math.Ceiling((double)num2 / (double)perSheet) * perSheet));
		}
		for (int i = 0; i < p.Signatures; i++)
		{
			int num3 = i * p.SigPages;
			int num4 = Math.Min(p.SigPages, p.Padded - num3);
			int num5 = num4 / perSheet;
			for (int j = 0; j < num5; j++)
			{
				p.Sheets.Add((i, j, num5, num4, num3));
			}
		}
		int half = perSheet / 2;
		if (p.Sheets.Count > 1 && p.Sheets.Any(Blank))
		{
			List<(int, int, int, int, int)> list = p.Sheets.Where(((int G, int K, int N, int S, int Start) sh2) => !Blank(sh2)).ToList();
			if (list.Count == 0)
			{
				list.Add(p.Sheets[0]);
			}
			p.Sheets.Clear();
			foreach (var sh in list)
			{
				p.Sheets.Add((sh.Item1, sh.Item2, Enumerable.Count(list, ((int G, int K, int N, int S, int Start) o) => o.G == sh.Item1), sh.Item4, sh.Item5));
			}
		}
		return p;
		bool Blank((int G, int K, int N, int S, int Start) tuple)
		{
			for (int k = 1; k <= half; k++)
			{
				if (p.Real(tuple.Start + tuple.K * half + k) != 0 || p.Real(tuple.Start + tuple.S - (tuple.K + 1) * half + k) != 0)
				{
					return false;
				}
			}
			return true;
		}
	}

	public int Real(int slot)
	{
		if (!BlanksInMiddle || Blanks == 0)
		{
			if (slot > PageCount)
			{
				return 0;
			}
			return slot;
		}
		int num = (Signatures - 1) * SigPages;
		int num2 = Padded - num;
		int num3 = PageCount - num;
		int num4 = (num3 + 1) / 2;
		if (slot <= num)
		{
			return slot;
		}
		int num5 = slot - num;
		if (num5 <= num4)
		{
			return num + num5;
		}
		int num6 = num3 - num4;
		if (num5 > num2 - num6)
		{
			return num + num4 + (num5 - (num2 - num6));
		}
		return 0;
	}

	public (int Page, int Rot, int SpineDir, int Depth, int Of, int Signature) Cell(int sheet, bool back, int c, int r)
	{
		(int, int, int, int, int) tuple = Sheets[Math.Clamp(sheet, 0, Sheets.Count - 1)];
		int cols = Scheme.Cols;
		int c2 = (RightToLeft ? (cols - 1 - c) : c);
		Folding.Face face = Scheme.At(back, c2, r);
		int num = PerSheet / 2;
		int num2 = ((face.Page <= num) ? (tuple.Item2 * num + face.Page) : (tuple.Item4 - (tuple.Item2 + 1) * num + (face.Page - num)));
		int item = (RightToLeft ? (-face.SpineDir) : face.SpineDir);
		return (Page: Real(tuple.Item5 + num2), Rot: face.Rot, SpineDir: item, Depth: tuple.Item2, Of: tuple.Item3, Signature: tuple.Item1);
	}

	public (int LeftCol, int Row) OutsideSpine()
	{
		Folding.Scheme scheme = Scheme;
		for (int i = 0; i < scheme.Rows; i++)
		{
			for (int j = 0; j + 1 < scheme.Cols; j++)
			{
				int page = scheme.At(back: false, RightToLeft ? (scheme.Cols - 1 - j) : j, i).Page;
				int page2 = scheme.At(back: false, RightToLeft ? (scheme.Cols - 2 - j) : (j + 1), i).Page;
				if ((page == 1 && page2 == PerSheet) || (page == PerSheet && page2 == 1))
				{
					return (LeftCol: j, Row: i);
				}
			}
		}
		return (LeftCol: -1, Row: -1);
	}

	public string FoldWords()
	{
		return string.Join(", then ", Scheme.Steps);
	}
}
