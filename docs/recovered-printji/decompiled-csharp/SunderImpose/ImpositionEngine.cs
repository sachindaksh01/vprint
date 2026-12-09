using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose;

public static class ImpositionEngine
{
	private sealed class Geometry
	{
		public double SheetW;

		public double SheetH;

		public double SlotW;

		public double SlotH;

		public double GapX;

		public double GapY;

		public double BlockW;

		public double BlockH;

		public double FullW;

		public double FullH;

		public double OriginX;

		public double OriginY;

		public int Rows = 1;

		public int Cols = 1;

		public int CopiesX = 1;

		public int CopiesY = 1;

		public int Turn;

		public int FillCount;

		public int PerSheet = 1;

		public double[] ColX = new double[1];

		public double[] RowY = new double[1];

		public bool[]? Empty;

		public double Gap => GapX;

		public double CopyX(int cx)
		{
			return (double)cx * (BlockW + GapX);
		}

		public double CopyY(int cy)
		{
			return (double)cy * (BlockH + GapY);
		}

		public int Index(int cx, int cy, int r, int c)
		{
			return ((cy * CopiesX + cx) * Rows + r) * Cols + c;
		}

		public bool IsEmpty(int cx, int cy, int r, int c)
		{
			if (Empty != null)
			{
				return Empty[Index(cx, cy, r, c)];
			}
			return false;
		}

		public (double X, double Y, double W, double H, int Rot) Place(double x, double y, double w, double h, bool back = false, bool tumble = false)
		{
			int num = (back ? ((360 - Turn) % 360) : Turn);
			bool flag = ((num == 90 || num == 270) ? true : false);
			bool flag2 = flag;
			double num2 = (flag2 ? FullH : FullW);
			double num3 = (flag2 ? FullW : FullH);
			double num4 = OriginX;
			double num5 = OriginY;
			if (back)
			{
				if (tumble)
				{
					num5 = SheetH - OriginY - num3;
				}
				else
				{
					num4 = SheetW - OriginX - num2;
				}
			}
			return num switch
			{
				180 => (X: num4 + FullW - x - w, Y: num5 + FullH - y - h, W: w, H: h, Rot: 180), 
				90 => (X: num4 + FullH - y - h, Y: num5 + x, W: h, H: w, Rot: 90), 
				270 => (X: num4 + y, Y: num5 + FullW - x - w, W: h, H: w, Rot: 270), 
				_ => (X: num4 + x, Y: num5 + y, W: w, H: h, Rot: 0), 
			};
		}
	}

	private readonly record struct GangSlot(double X, double Y, double W, double H, int Rotation);

	internal readonly record struct ShuffleToken(int N, bool Turn, bool Blank);

	internal static MarkReport? LastPreviewMarks { get; private set; }

	public static int PaddedToFour(int pageCount)
	{
		if (pageCount > 0)
		{
			return (pageCount + 3) / 4 * 4;
		}
		return 4;
	}

	public static int CountSheets(int pageCount, ImpositionSettings s)
	{
		return CountSheetsCore(pageCount, s, Math.Max(1, s.Rows) * Math.Max(1, s.Columns));
	}

	public static int CountSheets(int pageCount, ImpositionSettings s, XPdfForm form)
	{
		return CountSheetsCore(pageCount, s, PerSheet(form, s));
	}

	public static int PerSheet(XPdfForm form, ImpositionSettings s)
	{
		int result = Math.Max(1, s.Rows) * Math.Max(1, s.Columns);
		bool flag = !s.DieCutMarks;
		if (!flag)
		{
			LayoutMode layoutMode = s.LayoutMode;
			bool flag2 = (uint)(layoutMode - 2) <= 1u;
			flag = flag2;
		}
		if (flag)
		{
			return result;
		}
		try
		{
			return Math.Max(1, SheetGeometry(form, s).PerSheet);
		}
		catch
		{
			return result;
		}
	}

	private static int CountSheetsCore(int pageCount, ImpositionSettings s, int perSheet)
	{
		if (pageCount <= 0)
		{
			return 1;
		}
		if (s.LayoutMode == LayoutMode.SaddleStitch)
		{
			return BookletPlan.For(pageCount, s).Physical * ((s.BookletPrintAs != 0) ? 1 : 2);
		}
		if (s.LayoutMode == LayoutMode.GangUp)
		{
			if (!s.Duplex)
			{
				return 1;
			}
			return 2;
		}
		perSheet = Math.Max(1, perSheet);
		if (s.LayoutMode == LayoutMode.NUp && ParseShuffle(s.ShuffleRule) != null)
		{
			int num = Math.Max(1, (int)Math.Ceiling((double)pageCount / (double)perSheet));
			if (!s.Duplex)
			{
				return num;
			}
			return (num + 1) / 2 * 2;
		}
		int num2 = Math.Max(1, s.Copies);
		if (!s.Duplex)
		{
			return Math.Max(1, (int)Math.Ceiling((double)(pageCount * num2) / (double)perSheet));
		}
		int num3 = (pageCount + 1) / 2;
		return Math.Max(1, (int)Math.Ceiling((double)(num3 * num2) / (double)perSheet)) * 2;
	}

	public static void RenderSheet(XPdfForm form, int pageCount, string outputPath, ImpositionSettings s, int sheetIndex)
	{
		using PdfDocument pdfDocument = new PdfDocument();
		DrawSheet(pdfDocument, form, pageCount, s, sheetIndex);
		pdfDocument.Save(outputPath);
	}

	public static int Impose(XPdfForm form, int pageCount, string outputPath, ImpositionSettings s)
	{
		int num = CountSheets(pageCount, s, form);
		using PdfDocument pdfDocument = new PdfDocument();
		foreach (int item in SheetOrder(s, num))
		{
			DrawSheet(pdfDocument, form, pageCount, s, item);
		}
		pdfDocument.Save(outputPath);
		return num;
	}

	public static int Impose(XPdfForm form, int pageCount, string outputPath, ImpositionSettings s, CancellationToken ct)
	{
		int num = CountSheets(pageCount, s, form);
		using PdfDocument pdfDocument = new PdfDocument();
		foreach (int item in SheetOrder(s, num))
		{
			ct.ThrowIfCancellationRequested();
			DrawSheet(pdfDocument, form, pageCount, s, item);
		}
		ct.ThrowIfCancellationRequested();
		string text = outputPath + ".part";
		try
		{
			using (CancelStream stream = new CancelStream(new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None), ct))
			{
				pdfDocument.Save(stream);
			}
			ct.ThrowIfCancellationRequested();
			File.Move(text, outputPath, overwrite: true);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
		return num;
	}

	internal static IEnumerable<int> SheetOrder(ImpositionSettings s, int sheets)
	{
		bool num = (s.Duplex && s.LayoutMode != LayoutMode.SaddleStitch) || (s.LayoutMode == LayoutMode.SaddleStitch && s.BookletPrintAs == 0);
		IEnumerable<int> enumerable = Enumerable.Range(0, sheets);
		if (!num || s.SheetOrder == 0 || sheets < 2)
		{
			return enumerable;
		}
		List<int> first = enumerable.Where((int i) => i % 2 == 0).ToList();
		List<int> list = enumerable.Where((int i) => i % 2 == 1).ToList();
		return s.SheetOrder switch
		{
			1 => enumerable.Reverse(), 
			2 => first.Concat(list), 
			3 => first.Concat(Enumerable.Reverse(list)), 
			_ => enumerable, 
		};
	}

	public static int Impose(string inputPath, string outputPath, ImpositionSettings s)
	{
		using XPdfForm xPdfForm = XPdfForm.FromFile(inputPath);
		return Impose(xPdfForm, xPdfForm.PageCount, outputPath, s);
	}

	public static (double SheetWidthPt, double SheetHeightPt, List<PlacedPage> Pages) Layout(XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex)
	{
		List<PlacedPage> list = new List<PlacedPage>();
		Geometry geometry = SheetGeometry(form, s);
		ForEachSlot(form, pageCount, s, sheetIndex, geometry, (int pageNumber, int linkId, double x, double y, double w, double h, double rot) =>
		{
			list.Add(new PlacedPage(pageNumber, linkId, x, y, w, h, rot));
		});
		return (SheetWidthPt: geometry.SheetW, SheetHeightPt: geometry.SheetH, Pages: list);
	}

	private static PreviewInfo ComputePreview(XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex)
	{
		(double SheetWidthPt, double SheetHeightPt, List<PlacedPage> Pages) tuple = Layout(form, pageCount, s, sheetIndex);
		double item = tuple.SheetWidthPt;
		double item2 = tuple.SheetHeightPt;
		List<PlacedPage> item3 = tuple.Pages;
		double num = 0.0;
		double num2 = 0.0;
		double num3 = item;
		double num4 = item2;
		foreach (PlacedPage item4 in item3)
		{
			if (item4.XPt < num)
			{
				num = item4.XPt;
			}
			if (item4.YPt < num2)
			{
				num2 = item4.YPt;
			}
			if (item4.XPt + item4.WidthPt > num3)
			{
				num3 = item4.XPt + item4.WidthPt;
			}
			if (item4.YPt + item4.HeightPt > num4)
			{
				num4 = item4.YPt + item4.HeightPt;
			}
		}
		double num5 = Units.MmToPt(8.0);
		double num6 = 0.0 - num + num5;
		double num7 = 0.0 - num2 + num5;
		double canvasWpt = num3 - num + 2.0 * num5;
		double canvasHpt = num4 - num2 + 2.0 * num5;
		List<PlacedPage> list = new List<PlacedPage>(item3.Count);
		foreach (PlacedPage item5 in item3)
		{
			list.Add(item5 with
			{
				XPt = item5.XPt + num6,
				YPt = item5.YPt + num7
			});
		}
		return new PreviewInfo(canvasWpt, canvasHpt, num6, num7, item, item2, list);
	}

	public static PreviewInfo RenderPreview(XPdfForm form, int pageCount, string outputPath, ImpositionSettings s, int sheetIndex)
	{
		PreviewInfo previewInfo = ComputePreview(form, pageCount, s, sheetIndex);
		using PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromPoint(previewInfo.CanvasWpt);
		pdfPage.Height = XUnit.FromPoint(previewInfo.CanvasHpt);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(233, 233, 235)), 0.0, 0.0, previewInfo.CanvasWpt, previewInfo.CanvasHpt);
			LastPreviewMarks = DrawWorktable(xGraphics, form, s, previewInfo, sheetIndex + 1, pageCount, 0.0, 0.0);
		}
		pdfDocument.Save(outputPath);
		var (sdx, sdy, _) = PressShift(s, sheetIndex);
		if (sdx != 0.0 || sdy != 0.0)
		{
			previewInfo = new PreviewInfo(previewInfo.CanvasWpt, previewInfo.CanvasHpt, previewInfo.SheetXPt, previewInfo.SheetYPt, previewInfo.SheetWpt, previewInfo.SheetHpt, previewInfo.Pages.Select((PlacedPage p) => p with
			{
				XPt = p.XPt + sdx,
				YPt = p.YPt + sdy
			}).ToList());
		}
		return previewInfo;
	}

	public static PreviewInfo RenderDuplexPreview(XPdfForm form, int pageCount, string outputPath, ImpositionSettings s, int physicalIndex)
	{
		PreviewInfo info = ComputePreview(form, pageCount, s, physicalIndex * 2);
		PreviewInfo info2 = ComputePreview(form, pageCount, s, physicalIndex * 2 + 1);
		double num = Units.MmToPt(14.0);
		double num2 = info.CanvasWpt + num + info2.CanvasWpt;
		double num3 = Math.Max(info.CanvasHpt, info2.CanvasHpt);
		double num4 = 0.0;
		double num5 = (num3 - info.CanvasHpt) / 2.0;
		double num6 = info.CanvasWpt + num;
		double num7 = (num3 - info2.CanvasHpt) / 2.0;
		using PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromPoint(num2);
		pdfPage.Height = XUnit.FromPoint(num3);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(233, 233, 235)), 0.0, 0.0, num2, num3);
			MarkReport markReport = DrawWorktable(xGraphics, form, s, info, physicalIndex * 2 + 1, pageCount, num4, num5);
			MarkReport markReport2 = DrawWorktable(xGraphics, form, s, info2, physicalIndex * 2 + 2, pageCount, num6, num7);
			markReport.Skipped += markReport2.Skipped;
			foreach (string note in markReport2.Notes)
			{
				markReport.Note(note);
			}
			LastPreviewMarks = markReport;
		}
		pdfDocument.Save(outputPath);
		List<PlacedPage> list = new List<PlacedPage>(info.Pages.Count + info2.Pages.Count);
		var (num8, num9, _) = PressShift(s, physicalIndex * 2);
		var (num10, num11, _) = PressShift(s, physicalIndex * 2 + 1);
		foreach (PlacedPage page in info.Pages)
		{
			list.Add(page with
			{
				XPt = page.XPt + num4 + num8,
				YPt = page.YPt + num5 + num9
			});
		}
		foreach (PlacedPage page2 in info2.Pages)
		{
			list.Add(page2 with
			{
				XPt = page2.XPt + num6 + num10,
				YPt = page2.YPt + num7 + num11
			});
		}
		return new PreviewInfo(num2, num3, num4 + info.SheetXPt, num5 + info.SheetYPt, info.SheetWpt, info.SheetHpt, list);
	}

	private static MarkReport DrawWorktable(XGraphics gfx, XPdfForm form, ImpositionSettings s, PreviewInfo info, int sheetNumber, int pageCount, double ox, double oy)
	{
		double num = ox + info.SheetXPt;
		double num2 = oy + info.SheetYPt;
		double sheetWpt = info.SheetWpt;
		double sheetHpt = info.SheetHpt;
		for (int num3 = 14; num3 >= 1; num3--)
		{
			double num4 = (double)num3 / 14.0;
			double num5 = 14.0 * num4;
			byte alpha = (byte)(4.0 + 11.0 * (1.0 - num4));
			gfx.DrawRectangle(new XSolidBrush(XColor.FromArgb(alpha, 42, 42, 40)), num - num5, num2 - num5 + 4.0, sheetWpt + 2.0 * num5, sheetHpt + 2.0 * num5);
		}
		gfx.DrawRectangle(XBrushes.White, num, num2, sheetWpt, sheetHpt);
		(double DxPt, double DyPt, double RotDeg) tuple = PressShift(s, sheetNumber - 1);
		double item = tuple.DxPt;
		double item2 = tuple.DyPt;
		double item3 = tuple.RotDeg;
		XGraphicsState xGraphicsState = null;
		if (item != 0.0 || item2 != 0.0 || item3 != 0.0)
		{
			xGraphicsState = gfx.Save();
			gfx.TranslateTransform(item, item2);
			if (item3 != 0.0)
			{
				gfx.RotateAtTransform(item3, new XPoint(num + sheetWpt / 2.0, num2 + sheetHpt / 2.0));
			}
		}
		Geometry g = SheetGeometry(form, s);
		List<XRect> pieces = info.Pages.Select((PlacedPage p) => new XRect(p.XPt - info.SheetXPt, p.YPt - info.SheetYPt, p.WidthPt, p.HeightPt)).ToList();
		MarkSheet sh = BuildMarkSheet(form, pageCount, s, sheetNumber - 1, g, pieces, info.Pages.Select((PlacedPage p) => p.PageNumber), preview: true);
		List<SheetMark> marks = SheetMarks.Resolve(s);
		PdfPage pdfPage = gfx.PdfPage;
		InkWriter inkWriter = ((pdfPage != null) ? new InkWriter(pdfPage) : null);
		SheetMarks.Draw(gfx, num, num2, sh, marks, inkWriter, under: true);
		foreach (PlacedPage page in info.Pages)
		{
			DrawPageImage(gfx, form, page.PageNumber, ox + page.XPt, oy + page.YPt, page.WidthPt, page.HeightPt, page.Rotation);
		}
		if (s.LayoutMode == LayoutMode.GangUp)
		{
			List<(double, double, double, double)> cards = info.Pages.Select((PlacedPage p) => (XPt: p.XPt, YPt: p.YPt, WidthPt: p.WidthPt, HeightPt: p.HeightPt)).ToList();
			DrawGuillotineLines(gfx, cards, ox, oy);
		}
		MarkReport result = SheetMarks.Draw(gfx, num, num2, sh, marks, inkWriter, under: false);
		DrawCollating(gfx, num, num2, s, pageCount, sheetNumber - 1, g);
		if (s.DieCutMarks)
		{
			List<(double, double, double, double)> pieces2 = info.Pages.Select((PlacedPage p) => (p.XPt - info.SheetXPt, p.YPt - info.SheetYPt, WidthPt: p.WidthPt, HeightPt: p.HeightPt)).ToList();
			DieMarks.DrawCollisions(gfx, num, num2, sheetWpt, sheetHpt, pieces2);
			DieMarks.DrawKeepOut(gfx, num, num2, sheetWpt, sheetHpt, pieces2);
			if (!IsBack(s, sheetNumber - 1))
			{
				DieMarks.Draw(gfx, num, num2, sheetWpt, sheetHpt);
			}
		}
		if (xGraphicsState != null)
		{
			gfx.Restore(xGraphicsState);
		}
		gfx.DrawRectangle(new XPen(XColor.FromArgb(136, 136, 136), 1.0), ox + info.SheetXPt, oy + info.SheetYPt, info.SheetWpt, info.SheetHpt);
		inkWriter?.Flush(gfx);
		return result;
	}

	private static MarkSheet BuildMarkSheet(XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex, Geometry g, List<XRect> pieces, IEnumerable<int> pages, bool preview)
	{
		MarkSheet markSheet = new MarkSheet
		{
			W = g.SheetW,
			H = g.SheetH,
			Pieces = pieces,
			Grid = (s.LayoutMode != LayoutMode.GangUp),
			IsBack = IsBack(s, sheetIndex),
			Tumble = (s.TumbleBack && s.LayoutMode != LayoutMode.SaddleStitch),
			Preview = preview,
			DieCorners = s.DieCutMarks
		};
		IReadOnlyList<SpotInk> spotInks = s.SpotInks;
		markSheet.Spots = spotInks ?? Array.Empty<SpotInk>();
		MarkSheet markSheet2 = markSheet;
		if (markSheet2.Grid)
		{
			bool flag = s.LayoutMode == LayoutMode.SaddleStitch;
			bool flag2 = IsBack(s, sheetIndex);
			bool flag3 = (!flag & flag2) && ParseShuffle(s.ShuffleRule) == null;
			for (int i = 0; i < g.CopiesY; i++)
			{
				for (int j = 0; j < g.CopiesX; j++)
				{
					for (int k = 0; k < g.Rows; k++)
					{
						for (int l = 0; l < g.Cols; l++)
						{
							if (g.IsEmpty(j, i, k, l))
							{
								continue;
							}
							double num = g.CopyX(j) + g.ColX[l];
							double num2 = g.CopyY(i) + g.RowY[k];
							if (flag3)
							{
								if (s.TumbleBack)
								{
									num2 = g.FullH - num2 - g.SlotH;
								}
								else
								{
									num = g.FullW - num - g.SlotW;
								}
							}
							(double, double, double, double, int) tuple = g.Place(num, num2, g.SlotW, g.SlotH, flag2 && (flag | flag3), s.TumbleBack & flag3);
							markSheet2.Cells.Add(new XRect(tuple.Item1, tuple.Item2, tuple.Item3, tuple.Item4));
						}
					}
				}
			}
			if (flag)
			{
				FoldLines(s, g, flag2, markSheet2);
			}
		}
		int num3 = CountSheetsCore(pageCount, s, g.PerSheet);
		double w;
		double h;
		try
		{
			form.PageNumber = 1;
			w = (s.ResizeEnabled ? s.ResizeWidthMm : (Src.W(form) / 72.0 * 25.4));
			h = (s.ResizeEnabled ? s.ResizeHeightMm : (Src.H(form) / 72.0 * 25.4));
		}
		catch
		{
			w = (h = 0.0);
		}
		DateTime now = DateTime.Now;
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		dictionary["filename"] = s.FileName ?? "";
		dictionary["date"] = now.ToString("dd-MM-yyyy");
		dictionary["time"] = now.ToString("HH:mm");
		dictionary["pages"] = pageCount.ToString();
		dictionary["sheets"] = num3.ToString();
		dictionary["sheet"] = (sheetIndex + 1).ToString();
		dictionary["pagelist"] = string.Join(", ", pages.Distinct());
		dictionary["side"] = (markSheet2.IsBack ? "Back" : "Front");
		dictionary["sheetsize"] = Mm(g.SheetW / 72.0 * 25.4, g.SheetH / 72.0 * 25.4);
		dictionary["pagesize"] = Mm(w, h);
		dictionary["copies"] = Math.Max(1, s.Copies).ToString();
		dictionary["rows"] = Math.Max(1, s.Rows).ToString();
		dictionary["columns"] = Math.Max(1, s.Columns).ToString();
		Dictionary<string, string> dictionary2 = dictionary;
		dictionary2["layout"] = s.LayoutMode switch
		{
			LayoutMode.CutStack => "Cut stack", 
			LayoutMode.SaddleStitch => "Booklet", 
			LayoutMode.GangUp => "Dutch cut", 
			_ => "N-up", 
		};
		List<SpotInk> spotInks2 = s.SpotInks;
		dictionary["inks"] = ((spotInks2 != null && spotInks2.Count > 0) ? ("CMYK + " + string.Join(", ", spotInks2.Select((SpotInk x) => x.Name))) : "CMYK");
		Dictionary<string, string> v = dictionary;
		markSheet2.Vars = (string t) => SheetMarks.Expand(t, v);
		return markSheet2;
		static string Mm(double num4, double num5)
		{
			return string.Format(CultureInfo.InvariantCulture, "{0:0.#} × {1:0.#} mm", num4, num5);
		}
	}

	private static bool IsBack(ImpositionSettings s, int sheetIndex)
	{
		if (sheetIndex % 2 == 1)
		{
			if (!s.Duplex || s.LayoutMode == LayoutMode.SaddleStitch)
			{
				if (s.LayoutMode == LayoutMode.SaddleStitch)
				{
					return s.BookletPrintAs == 0;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static int DieConflicts(XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex)
	{
		if (!s.DieCutMarks)
		{
			return 0;
		}
		(double, double, List<PlacedPage>) tuple = Layout(form, pageCount, s, sheetIndex);
		var (sw, sh, _) = tuple;
		return Enumerable.Count(tuple.Item3, (PlacedPage p) => DieMarks.HitsCorner(p.XPt, p.YPt, p.WidthPt, p.HeightPt, sw, sh));
	}

	public static (int Rows, int Cols, bool Turn, int Count) BestDieGrid(XPdfForm form, ImpositionSettings s)
	{
		double num = s.SheetWidthMm;
		double num2 = s.SheetHeightMm;
		if (s.Landscape && num < num2)
		{
			double num3 = num2;
			num2 = num;
			num = num3;
		}
		double sheetW = Units.MmToPt(num);
		double sheetH = Units.MmToPt(num2);
		double gap = Units.MmToPt(s.GapMm);
		double gapY = Units.MmToPt(GapYOf(s));
		(double L, double T, double R, double B) tuple = MarginsPt(s);
		double item = tuple.L;
		double item2 = tuple.T;
		double item3 = tuple.R;
		double item4 = tuple.B;
		form.PageNumber = 1;
		double num4 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(form));
		double num5 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(form));
		double uw = Math.Max(0.0, sheetW - item - item3);
		double uh = Math.Max(0.0, sheetH - item2 - item4);
		(int, int, int) tuple2 = Best(num4, num5);
		(int, int, int) tuple3 = Best(num5, num4);
		if (tuple3.Item3 <= tuple2.Item3)
		{
			return (Rows: tuple2.Item1, Cols: tuple2.Item2, Turn: false, Count: tuple2.Item3);
		}
		return (Rows: tuple3.Item1, Cols: tuple3.Item2, Turn: true, Count: tuple3.Item3);
		(int R, int C, int N) Best(double w, double h)
		{
			(int, int, int) result = (0, 0, 0);
			if (w <= 0.0 || h <= 0.0)
			{
				return result;
			}
			int num6 = (int)Math.Floor((uw + gap) / (w + gap));
			int num7 = (int)Math.Floor((uh + gapY) / (h + gapY));
			for (int i = 1; i <= num7; i++)
			{
				for (int j = 1; j <= num6; j++)
				{
					int num8 = DieValid(i, j, w, h, gap, gapY, sheetW, sheetH);
					if (num8 > result.Item3 || (num8 == result.Item3 && num8 > 0 && i * j < result.Item1 * result.Item2))
					{
						result = (i, j, num8);
					}
				}
			}
			return result;
		}
	}

	private static int DieValid(int rows, int cols, double w, double h, double gap, double gapY, double sheetW, double sheetH)
	{
		double num = (double)cols * w + (double)(cols - 1) * gap;
		double num2 = (double)rows * h + (double)(rows - 1) * gapY;
		double num3 = (sheetW - num) / 2.0;
		double num4 = (sheetH - num2) / 2.0;
		double keepPt = DieMarks.KeepPt;
		double num5 = 0.01;
		int num6 = 0;
		int num7 = 0;
		for (int i = 0; i < cols; i++)
		{
			double num8 = num3 + (double)i * (w + gap);
			if (num8 < keepPt - num5 || num8 + w > sheetW - keepPt + num5)
			{
				num6++;
			}
		}
		for (int j = 0; j < rows; j++)
		{
			double num9 = num4 + (double)j * (h + gapY);
			if (num9 < keepPt - num5 || num9 + h > sheetH - keepPt + num5)
			{
				num7++;
			}
		}
		return rows * cols - num6 * num7;
	}

	internal static (double DxPt, double DyPt, double RotDeg) PressShift(ImpositionSettings s, int sheetIndex)
	{
		if (s.PressOffsetXMm == 0.0 && s.PressOffsetYMm == 0.0 && s.PressRotateDeg == 0.0)
		{
			return (DxPt: 0.0, DyPt: 0.0, RotDeg: 0.0);
		}
		bool flag = IsBack(s, sheetIndex);
		if (!(s.PressTarget switch
		{
			1 => !flag, 
			2 => flag, 
			_ => true, 
		}))
		{
			return (DxPt: 0.0, DyPt: 0.0, RotDeg: 0.0);
		}
		double num = Units.MmToPt(s.PressOffsetXMm);
		double num2 = Units.MmToPt(s.PressOffsetYMm);
		double num3 = s.PressRotateDeg;
		if ((s.PressTarget == 0) & flag)
		{
			if (s.TumbleBack)
			{
				num2 = 0.0 - num2;
			}
			else
			{
				num = 0.0 - num;
			}
			num3 = 0.0 - num3;
		}
		return (DxPt: num, DyPt: num2, RotDeg: num3);
	}

	private static void DrawSheet(PdfDocument output, XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex)
	{
		Geometry geometry = SheetGeometry(form, s);
		PdfPage pdfPage = output.AddPage();
		pdfPage.Width = XUnit.FromPoint(geometry.SheetW);
		pdfPage.Height = XUnit.FromPoint(geometry.SheetH);
		using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
		List<(int Page, double X, double Y, double W, double H, double Rot)> slots = new List<(int, double, double, double, double, double)>();
		ForEachSlot(form, pageCount, s, sheetIndex, geometry, (int pageNumber, int linkId, double x, double y, double w, double h, double rot) =>
		{
			slots.Add((pageNumber, x, y, w, h, rot));
		});
		MarkSheet sh = BuildMarkSheet(form, pageCount, s, sheetIndex, geometry, slots.Select(((int Page, double X, double Y, double W, double H, double Rot) t) => new XRect(t.X, t.Y, t.W, t.H)).ToList(), slots.Select(((int Page, double X, double Y, double W, double H, double Rot) t) => t.Page), preview: false);
		List<SheetMark> marks = SheetMarks.Resolve(s);
		InkWriter inkWriter = new InkWriter(pdfPage);
		(double DxPt, double DyPt, double RotDeg) tuple = PressShift(s, sheetIndex);
		double item = tuple.DxPt;
		double item2 = tuple.DyPt;
		double item3 = tuple.RotDeg;
		XGraphicsState xGraphicsState = null;
		if (item != 0.0 || item2 != 0.0 || item3 != 0.0)
		{
			xGraphicsState = xGraphics.Save();
			xGraphics.TranslateTransform(item, item2);
			if (item3 != 0.0)
			{
				xGraphics.RotateAtTransform(item3, new XPoint(geometry.SheetW / 2.0, geometry.SheetH / 2.0));
			}
		}
		SheetMarks.Draw(xGraphics, 0.0, 0.0, sh, marks, inkWriter, under: true);
		foreach (var item4 in slots)
		{
			DrawPageImage(xGraphics, form, item4.Page, item4.X, item4.Y, item4.W, item4.H, item4.Rot);
		}
		SheetMarks.Draw(xGraphics, 0.0, 0.0, sh, marks, inkWriter, under: false);
		DrawCollating(xGraphics, 0.0, 0.0, s, pageCount, sheetIndex, geometry);
		if (s.DieCutMarks && !IsBack(s, sheetIndex))
		{
			DieMarks.Draw(xGraphics, 0.0, 0.0, geometry.SheetW, geometry.SheetH);
		}
		if (xGraphicsState != null)
		{
			xGraphics.Restore(xGraphicsState);
		}
		inkWriter.Flush(xGraphics);
		if (s.TrimBox && slots.Count > 0)
		{
			double value = slots.Min(((int Page, double X, double Y, double W, double H, double Rot) t) => t.X) + item;
			double value2 = slots.Min(((int Page, double X, double Y, double W, double H, double Rot) t) => t.Y) + item2;
			double value3 = slots.Max(((int Page, double X, double Y, double W, double H, double Rot) t) => t.X + t.W) + item;
			double value4 = slots.Max(((int Page, double X, double Y, double W, double H, double Rot) t) => t.Y + t.H) + item2;
			value = Math.Clamp(value, 0.0, geometry.SheetW);
			value3 = Math.Clamp(value3, 0.0, geometry.SheetW);
			value2 = Math.Clamp(value2, 0.0, geometry.SheetH);
			value4 = Math.Clamp(value4, 0.0, geometry.SheetH);
			if (value3 - value > 1.0 && value4 - value2 > 1.0)
			{
				pdfPage.TrimBox = new PdfRectangle(new XPoint(value, geometry.SheetH - value4), new XPoint(value3, geometry.SheetH - value2));
			}
		}
	}

	private static void DrawCollating(XGraphics gfx, double ox, double oy, ImpositionSettings s, int pageCount, int sheetIndex, Geometry g)
	{
		if (s.LayoutMode != LayoutMode.SaddleStitch || !s.PerfectBound || !s.CollatingMarks)
		{
			return;
		}
		BookletPlan bookletPlan = BookletPlan.For(pageCount, s);
		int num = ((s.BookletPrintAs == 0) ? (sheetIndex / 2) : sheetIndex);
		if (num >= bookletPlan.Physical || (s.BookletPrintAs == 0 && sheetIndex % 2 == 1))
		{
			return;
		}
		(int, int, int, int, int) tuple = bookletPlan.Sheets[num];
		if (tuple.Item2 != 0)
		{
			return;
		}
		var (num2, num3) = bookletPlan.OutsideSpine();
		if (num2 < 0 || num2 + 1 >= g.Cols)
		{
			return;
		}
		double num4 = Units.MmToPt(2.5);
		double num5 = Units.MmToPt(6.0);
		double num6 = Units.MmToPt(3.0);
		double num7 = g.SlotH - num5 - 2.0 * num6;
		double num8 = ((num7 > 0.0) ? ((double)tuple.Item1 * num5 % (num7 + 0.001)) : 0.0);
		XSolidBrush brush = new XSolidBrush(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0));
		double num9 = g.ColX[num2] + g.SlotW + (g.ColX[num2 + 1] - g.ColX[num2] - g.SlotW) / 2.0;
		for (int i = 0; i < g.CopiesY; i++)
		{
			for (int j = 0; j < g.CopiesX; j++)
			{
				if (!g.IsEmpty(j, i, 0, 0))
				{
					(double, double, double, double, int) tuple3 = g.Place(g.CopyX(j) + num9 - num4 / 2.0, g.CopyY(i) + g.RowY[num3] + num6 + num8, num4, num5);
					gfx.DrawRectangle(brush, ox + tuple3.Item1, oy + tuple3.Item2, tuple3.Item3, tuple3.Item4);
				}
			}
		}
	}

	private static void FoldLines(ImpositionSettings s, Geometry g, bool backSide, MarkSheet ms)
	{
		Folding.Scheme scheme = Folding.For(s.BookletUp);
		for (int i = 0; i < g.CopiesY; i++)
		{
			for (int j = 0; j < g.CopiesX; j++)
			{
				if (g.IsEmpty(j, i, 0, 0))
				{
					continue;
				}
				for (int k = 0; k + 1 < g.Cols; k++)
				{
					if ((k + 1) % scheme.Cols != 0)
					{
						double x = g.CopyX(j) + g.ColX[k] + g.SlotW + (g.ColX[k + 1] - g.ColX[k] - g.SlotW) / 2.0;
						AddFold(ms, g.Place(x, g.CopyY(i), 0.0, g.BlockH, backSide));
					}
				}
				for (int l = 0; l + 1 < g.Rows; l++)
				{
					if ((l + 1) % scheme.Rows != 0)
					{
						double y = g.CopyY(i) + g.RowY[l] + g.SlotH + (g.RowY[l + 1] - g.RowY[l] - g.SlotH) / 2.0;
						AddFold(ms, g.Place(g.CopyX(j), y, g.BlockW, 0.0, backSide));
					}
				}
			}
		}
		static void AddFold(MarkSheet m, (double X, double Y, double W, double H, int Rot) p)
		{
			if (p.W < 0.01)
			{
				if (!m.FoldXs.Any((double v) => Math.Abs(v - p.X) < 0.5))
				{
					m.FoldXs.Add(p.X);
				}
			}
			else if (p.H < 0.01 && !m.FoldYs.Any((double v) => Math.Abs(v - p.Y) < 0.5))
			{
				m.FoldYs.Add(p.Y);
			}
		}
	}

	private static void DrawPageImage(XGraphics gfx, XPdfForm form, int pageNumber, double x, double y, double w, double h, double rotation)
	{
		form.PageNumber = pageNumber;
		int num = ((int)Math.Round(rotation) % 360 + 360) % 360;
		if (num == 0)
		{
			Src.Draw(gfx, form, x, y, w, h);
			return;
		}
		XGraphicsState state = gfx.Save();
		double num2 = x + w / 2.0;
		double num3 = y + h / 2.0;
		gfx.RotateAtTransform(num, new XPoint(num2, num3));
		if (num == 90 || num == 270)
		{
			Src.Draw(gfx, form, num2 - h / 2.0, num3 - w / 2.0, h, w);
		}
		else
		{
			Src.Draw(gfx, form, x, y, w, h);
		}
		gfx.Restore(state);
	}

	private static void DrawGuillotineLines(XGraphics gfx, List<(double X, double Y, double W, double H)> cards, double ox, double oy)
	{
		XPen pen = new XPen(XColor.FromArgb(0, 134, 139), 0.7)
		{
			DashStyle = XDashStyle.Dash
		};
		foreach (var card in cards)
		{
			gfx.DrawRectangle(pen, ox + card.X, oy + card.Y, card.W, card.H);
		}
	}

	private static List<GangSlot> NestRegion(double ox, double oy, double regW, double regH, double cardW, double cardH, double gap, int depth)
	{
		List<GangSlot> list = new List<GangSlot>();
		double num = Math.Min(cardW, cardH);
		if (regW < num - 0.01 || regH < num - 0.01)
		{
			return list;
		}
		(double, double, int)[] array = ((!(Math.Abs(cardW - cardH) < 0.01)) ? new (double, double, int)[2]
		{
			(cardW, cardH, 0),
			(cardH, cardW, 90)
		} : new (double, double, int)[1] { (cardW, cardH, 0) });
		for (int i = 0; i < array.Length; i++)
		{
			(double, double, int) tuple = array[i];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			int item3 = tuple.Item3;
			int num2 = (int)Math.Floor((regW + gap) / (item + gap));
			int num3 = (int)Math.Floor((regH + gap) / (item2 + gap));
			if (num2 <= 0 || num3 <= 0)
			{
				continue;
			}
			List<GangSlot> list2 = new List<GangSlot>(num2 * num3);
			for (int j = 0; j < num3; j++)
			{
				for (int k = 0; k < num2; k++)
				{
					list2.Add(new GangSlot(ox + (double)k * (item + gap), oy + (double)j * (item2 + gap), item, item2, item3));
				}
			}
			double num4 = (double)num2 * item + (double)(num2 - 1) * gap;
			double num5 = (double)num3 * item2 + (double)(num3 - 1) * gap;
			List<GangSlot> list3 = new List<GangSlot>(list2);
			if (depth > 0)
			{
				List<GangSlot> list4 = new List<GangSlot>();
				list4.AddRange(NestRegion(ox + num4 + gap, oy, regW - num4 - gap, regH, cardW, cardH, gap, depth - 1));
				list4.AddRange(NestRegion(ox, oy + num5 + gap, num4, regH - num5 - gap, cardW, cardH, gap, depth - 1));
				List<GangSlot> list5 = new List<GangSlot>();
				list5.AddRange(NestRegion(ox, oy + num5 + gap, regW, regH - num5 - gap, cardW, cardH, gap, depth - 1));
				list5.AddRange(NestRegion(ox + num4 + gap, oy, regW - num4 - gap, num5, cardW, cardH, gap, depth - 1));
				list3.AddRange((list4.Count >= list5.Count) ? list4 : list5);
			}
			if (list3.Count > list.Count)
			{
				list = list3;
			}
		}
		return list;
	}

	private static (List<GangSlot> Slots, double SheetW, double SheetH) GangArrange(XPdfForm form, ImpositionSettings s)
	{
		double num = s.SheetWidthMm;
		double num2 = s.SheetHeightMm;
		if (s.Landscape && num < num2)
		{
			double num3 = num2;
			num2 = num;
			num = num3;
		}
		double sheetW = Units.MmToPt(num);
		double sheetH = Units.MmToPt(num2);
		double gap = Units.MmToPt(s.GapMm);
		double num4 = Units.MmToPt(s.MarginMm);
		form.PageNumber = 1;
		double cardW = Math.Max(1.0, s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(form));
		double cardH = Math.Max(1.0, s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(form));
		double num5 = Math.Max(0.0, sheetW - 2.0 * num4);
		double num6 = Math.Max(0.0, sheetH - 2.0 * num4);
		List<GangSlot> list = Arrange(num5, num6);
		if (s.DieCutMarks)
		{
			double num7 = 2.0 * DieMarks.KeepPt;
			(double, double)[] array = new (double, double)[2]
			{
				(Math.Min(num5, sheetW - num7), num6),
				(num5, Math.Min(num6, sheetH - num7))
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (num8, num9) = array[i];
				if (!(num8 <= 0.0) && !(num9 <= 0.0) && (!(num8 >= num5) || !(num9 >= num6)))
				{
					List<GangSlot> list2 = Arrange(num8, num9);
					if (list2.Count > list.Count && !list2.Any((GangSlot p) => DieMarks.HitsCorner(p.X, p.Y, p.W, p.H, sheetW, sheetH)))
					{
						list = list2;
					}
				}
			}
		}
		return (Slots: list, SheetW: sheetW, SheetH: sheetH);
		List<GangSlot> Arrange(double regW, double regH)
		{
			List<GangSlot> list3 = NestRegion(0.0, 0.0, regW, regH, cardW, cardH, gap, 4);
			if (list3.Count == 0)
			{
				return list3;
			}
			double num10 = list3.Min((GangSlot p) => p.X);
			double num11 = list3.Min((GangSlot p) => p.Y);
			double num12 = list3.Max((GangSlot p) => p.X + p.W);
			double num13 = list3.Max((GangSlot p) => p.Y + p.H);
			double dx = (sheetW - (num12 - num10)) / 2.0 - num10;
			double dy = (sheetH - (num13 - num11)) / 2.0 - num11;
			list3 = list3.Select((GangSlot p) => p with
			{
				X = p.X + dx,
				Y = p.Y + dy
			}).ToList();
			if (s.DieCutMarks)
			{
				List<GangSlot> list4 = list3.Where((GangSlot p) => !DieMarks.HitsCorner(p.X, p.Y, p.W, p.H, sheetW, sheetH)).ToList();
				if (list4.Count > 0)
				{
					list3 = list4;
				}
			}
			return (from p in list3
				orderby Math.Round(p.Y, 1), Math.Round(p.X, 1)
				select p).ToList();
		}
	}

	public static (int Capacity, int Placed, int Upright, int Rotated) GangFit(XPdfForm form, ImpositionSettings s)
	{
		(List<GangSlot> Slots, double SheetW, double SheetH) tuple = GangArrange(form, s);
		int count = tuple.Slots.Count;
		int num = Math.Min(Math.Max(1, s.Copies), Math.Max(1, count));
		int num2 = tuple.Slots.Take(num).Count((GangSlot p) => p.Rotation != 0);
		return (Capacity: count, Placed: num, Upright: num - num2, Rotated: num2);
	}

	internal static double GapYOf(ImpositionSettings s)
	{
		if (!double.IsNaN(s.GapYMm) && !(s.GapYMm < 0.0))
		{
			return s.GapYMm;
		}
		return s.GapMm;
	}

	internal static (double L, double T, double R, double B) MarginsPt(ImpositionSettings s)
	{
		if (!s.SideMargins)
		{
			return (L: Units.MmToPt(s.MarginMm), T: Units.MmToPt(s.MarginMm), R: Units.MmToPt(s.MarginMm), B: Units.MmToPt(s.MarginMm));
		}
		return (L: Units.MmToPt(Math.Max(0.0, s.MarginLeftMm)), T: Units.MmToPt(Math.Max(0.0, s.MarginTopMm)), R: Units.MmToPt(Math.Max(0.0, s.MarginRightMm)), B: Units.MmToPt(Math.Max(0.0, s.MarginBottomMm)));
	}

	private static IEnumerable<string> Tokens(string? t)
	{
		return (t ?? "").Split(new char[4] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
	}

	internal static List<double>? ParseGapList(string? t)
	{
		List<double> list = new List<double>();
		foreach (string item in Tokens(t))
		{
			if (double.TryParse(item, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result >= 0.0)
			{
				list.Add(result);
				continue;
			}
			return null;
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return list;
	}

	internal static List<bool>? ParseFlip(string? t)
	{
		List<bool> list = (from x in Tokens(t)
			select x == "1" || x.Equals("y", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count <= 0 || !list.Any((bool b) => b))
		{
			return null;
		}
		return list;
	}

	internal static List<ShuffleToken>? ParseShuffle(string? t)
	{
		List<ShuffleToken> list = new List<ShuffleToken>();
		foreach (string item in Tokens(t))
		{
			if (item.Equals("x", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(new ShuffleToken(0, Turn: false, Blank: true));
				continue;
			}
			bool flag = item.EndsWith('*');
			string s;
			if (!flag)
			{
				s = item;
			}
			else
			{
				string text = item;
				s = text.Substring(0, text.Length - 1);
			}
			if (!int.TryParse(s, out var result) || result < 1)
			{
				return null;
			}
			list.Add(new ShuffleToken(result, flag, Blank: false));
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return list;
	}

	internal static string NormaliseFlow(string? f)
	{
		f = (f ?? "").ToUpperInvariant();
		if (f.Length != 3 || !f.Contains('D') || !f.Contains('R') || !f.Contains('W'))
		{
			return "DRW";
		}
		return f;
	}

	internal static double CreepShiftPt(ImpositionSettings s, int depth, int of)
	{
		if (of <= 1)
		{
			return 0.0;
		}
		double num = ((s.CreepTotalMm > 0.0) ? s.CreepTotalMm : (s.CreepMm * (double)(of - 1)));
		if (num <= 0.0)
		{
			return 0.0;
		}
		double num2 = ((s.CreepTotalMm > 0.0) ? (num * (double)depth / (double)(of - 1)) : (s.CreepMm * (double)depth));
		return Units.MmToPt(s.CreepMode switch
		{
			1 => 0.0 - (num - num2), 
			2 => num2 - num / 2.0, 
			_ => num2, 
		});
	}

	public static (int Padded, int Blanks, int Physical, int Signatures, int SigSheets, int PerSheet, string Folds, int Plates) BookletSummary(int pageCount, ImpositionSettings s)
	{
		BookletPlan bookletPlan = BookletPlan.For(pageCount, s);
		return (Padded: bookletPlan.Padded, Blanks: bookletPlan.Blanks, Physical: bookletPlan.Physical, Signatures: bookletPlan.Signatures, SigSheets: bookletPlan.SigSheets, PerSheet: bookletPlan.PerSheet, Folds: bookletPlan.FoldWords(), Plates: bookletPlan.Physical * ((s.BookletPrintAs != 0) ? 1 : 2));
	}

	internal static (double OverWmm, double OverHmm, string? Error) BlockOver(XPdfForm form, ImpositionSettings s)
	{
		if (s.LayoutMode == LayoutMode.GangUp)
		{
			return (OverWmm: 0.0, OverHmm: 0.0, Error: null);
		}
		try
		{
			Geometry geometry = SheetGeometry(form, s);
			double num = ((geometry.Turn == 90) ? geometry.FullH : geometry.FullW);
			double num2 = ((geometry.Turn == 90) ? geometry.FullW : geometry.FullH);
			double pt = Math.Max(0.0, 0.0 - geometry.OriginX) + Math.Max(0.0, geometry.OriginX + num - geometry.SheetW);
			return new ValueTuple<double, double, string>(item2: Units.PtToMm(Math.Max(0.0, 0.0 - geometry.OriginY) + Math.Max(0.0, geometry.OriginY + num2 - geometry.SheetH)), item1: Units.PtToMm(pt), item3: null);
		}
		catch (Exception ex)
		{
			return (OverWmm: 0.0, OverHmm: 0.0, Error: ex.Message);
		}
	}

	public static (double Scale, double NeedWmm, double NeedHmm, double SheetWmm, double SheetHmm) BookletFit(XPdfForm form, ImpositionSettings s)
	{
		return BookletFit(form, s, s.BookletPrintAs);
	}

	private static (double Scale, double NeedWmm, double NeedHmm, double SheetWmm, double SheetHmm) BookletFit(XPdfForm form, ImpositionSettings s, int printAs)
	{
		double num = s.SheetWidthMm;
		double num2 = s.SheetHeightMm;
		if (s.Landscape && num < num2)
		{
			double num3 = num2;
			num2 = num;
			num = num3;
		}
		Folding.Scheme scheme = Folding.For(s.BookletUp);
		int num4 = scheme.Cols * ((printAs != 1) ? 1 : 2) * Math.Max(1, s.Columns);
		int num5 = scheme.Rows * ((printAs != 2) ? 1 : 2) * Math.Max(1, s.Rows);
		form.PageNumber = 1;
		double num6 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(form));
		double num7 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(form));
		double num8 = Units.MmToPt(s.GapMm);
		double num9 = Units.MmToPt(GapYOf(s));
		(double L, double T, double R, double B) tuple = MarginsPt(s);
		double item = tuple.L;
		double item2 = tuple.T;
		double item3 = tuple.R;
		double item4 = tuple.B;
		double pt = (double)num4 * num6 + (double)(num4 - 1) * num8 + item + item3;
		double pt2 = (double)num5 * num7 + (double)(num5 - 1) * num9 + item2 + item4;
		double num10 = Units.MmToPt(num);
		double num11 = Units.MmToPt(num2);
		return (Scale: (s.Placement == 2) ? 1.0 : Math.Min(1.0, Math.Min(Math.Max(0.0, num10 - item - item3 - (double)(num4 - 1) * num8) / Math.Max(1.0, (double)num4 * num6), Math.Max(0.0, num11 - item2 - item4 - (double)(num5 - 1) * num9) / Math.Max(1.0, (double)num5 * num7))), NeedWmm: Units.PtToMm(pt), NeedHmm: Units.PtToMm(pt2), SheetWmm: num, SheetHmm: num2);
	}

	public static string? BookletFitWarning(XPdfForm form, ImpositionSettings s)
	{
		if (s.LayoutMode != LayoutMode.SaddleStitch)
		{
			return null;
		}
		(double, double, double, double, double) tuple = BookletFit(form, s);
		if (tuple.Item1 >= 0.97)
		{
			return null;
		}
		Folding.Scheme scheme = Folding.For(s.BookletUp);
		int value = scheme.Cols * scheme.Rows * ((s.BookletPrintAs == 0) ? 1 : 2) * Math.Max(1, s.Columns) * Math.Max(1, s.Rows);
		string value2 = $"{value} pages on one side need about {N(tuple.Item2)} × {N(tuple.Item3)} mm; the sheet is {N(tuple.Item4)} × {N(tuple.Item5)} mm";
		string value3 = ((s.ScaleMode == ScaleMode.FitToCell) ? ("the pages would shrink to " + N(tuple.Item1 * 100.0) + " %") : "the pages would run off the sheet");
		string value4;
		if (s.BookletPrintAs != 0)
		{
			value4 = ((BookletFit(form, s, 0).Scale >= 0.97) ? "Choose Sheetwise (front and back on separate sides) — then it fits at 100 %." : "Choose Sheetwise, fewer pages a side, or a bigger sheet.");
			return $"⚠ {((s.BookletPrintAs == 1) ? "Turn" : "Tumble")} puts the front and the back on one side: {value2}, so {value3}. {value4}";
		}
		value4 = "Choose fewer pages a side or a bigger sheet.";
		return $"⚠ Too big for the sheet: {value2}, so {value3}. {value4}";
		static string N(double v)
		{
			return v.ToString("0", CultureInfo.InvariantCulture);
		}
	}

	private static Geometry SheetGeometry(XPdfForm form, ImpositionSettings s)
	{
		double num = s.SheetWidthMm;
		double num2 = s.SheetHeightMm;
		if (s.Landscape && num < num2)
		{
			double num3 = num2;
			num2 = num;
			num = num3;
		}
		double num4 = Units.MmToPt(num);
		double num5 = Units.MmToPt(num2);
		double num6 = Units.MmToPt(s.GapMm);
		double num7 = Units.MmToPt(GapYOf(s));
		var (num8, num9, num10, num11) = MarginsPt(s);
		if (s.LayoutMode == LayoutMode.GangUp)
		{
			(List<GangSlot>, double, double) tuple2 = GangArrange(form, s);
			double num12 = 0.0;
			double num13 = 0.0;
			double num14 = 0.0;
			double num15 = 0.0;
			if (tuple2.Item1.Count > 0)
			{
				num12 = tuple2.Item1.Min((GangSlot p) => p.X);
				num13 = tuple2.Item1.Min((GangSlot p) => p.Y);
				num14 = tuple2.Item1.Max((GangSlot p) => p.X + p.W);
				num15 = tuple2.Item1.Max((GangSlot p) => p.Y + p.H);
			}
			return new Geometry
			{
				SheetW = num4,
				SheetH = num5,
				OriginX = num12,
				OriginY = num13,
				SlotW = num14 - num12,
				SlotH = num15 - num13,
				BlockW = num14 - num12,
				BlockH = num15 - num13,
				FullW = num14 - num12,
				FullH = num15 - num13,
				GapX = num6,
				GapY = num6,
				FillCount = tuple2.Item1.Count,
				PerSheet = 1
			};
		}
		bool flag = s.LayoutMode == LayoutMode.SaddleStitch;
		int num16;
		int num17;
		int num18;
		int num19;
		if (flag)
		{
			Folding.Scheme scheme = Folding.For(s.BookletUp);
			num16 = scheme.Cols * ((s.BookletPrintAs != 1) ? 1 : 2);
			num17 = scheme.Rows * ((s.BookletPrintAs != 2) ? 1 : 2);
			num18 = Math.Max(1, s.Columns);
			num19 = Math.Max(1, s.Rows);
		}
		else
		{
			num17 = Math.Max(1, s.Rows);
			num16 = Math.Max(1, s.Columns);
			num18 = Math.Max(1, s.LayoutCopiesX);
			num19 = Math.Max(1, s.LayoutCopiesY);
		}
		form.PageNumber = 1;
		double num20 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(form));
		double num21 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(form));
		if (s.RotatePages && !flag)
		{
			double num22 = num21;
			num21 = num20;
			num20 = num22;
		}
		double num23;
		double num24;
		if (s.ScaleMode == ScaleMode.FitToCell)
		{
			num23 = (num4 - num8 - num10 - num6 * (double)(num16 * num18 - 1)) / (double)(num16 * num18);
			num24 = (num5 - num9 - num11 - num7 * (double)(num17 * num19 - 1)) / (double)(num17 * num19);
		}
		else
		{
			num23 = num20;
			num24 = num21;
		}
		if (num23 <= 0.0 || num24 <= 0.0)
		{
			throw new InvalidOperationException("Sheet is too small for the chosen rows, columns, gap and margin.");
		}
		List<double> list = (flag ? null : ParseGapList(s.GapList));
		double[] array = new double[num16];
		for (int num25 = 1; num25 < num16; num25++)
		{
			array[num25] = array[num25 - 1] + num23 + ((list != null) ? Units.MmToPt(list[(num25 - 1) % list.Count]) : num6);
		}
		double[] array2 = new double[num17];
		for (int num26 = 1; num26 < num17; num26++)
		{
			array2[num26] = array2[num26 - 1] + num24 + num7;
		}
		double num27 = array[num16 - 1] + num23;
		double num28 = array2[num17 - 1] + num24;
		double num29 = (double)num18 * num27 + (double)(num18 - 1) * num6;
		double num30 = (double)num19 * num28 + (double)(num19 - 1) * num7;
		int blockTurn = s.BlockTurn;
		bool flag2 = ((blockTurn == 90 || blockTurn == 180) ? true : false);
		int num31 = (flag2 ? s.BlockTurn : 0);
		double num32 = ((num31 == 90) ? num30 : num29);
		double num33 = ((num31 == 90) ? num29 : num30);
		double originX;
		double originY;
		switch (s.Placement)
		{
		case 1:
			originX = num8;
			originY = num9;
			break;
		case 2:
			num4 = num32 + num8 + num10;
			num5 = num33 + num9 + num11;
			originX = num8;
			originY = num9;
			break;
		default:
			originX = num8 + (num4 - num8 - num10 - num32) / 2.0;
			originY = num9 + (num5 - num9 - num11 - num33) / 2.0;
			break;
		}
		Geometry geometry = new Geometry
		{
			SheetW = num4,
			SheetH = num5,
			SlotW = num23,
			SlotH = num24,
			GapX = num6,
			GapY = num7,
			Rows = num17,
			Cols = num16,
			CopiesX = num18,
			CopiesY = num19,
			ColX = array,
			RowY = array2,
			BlockW = num27,
			BlockH = num28,
			FullW = num29,
			FullH = num30,
			Turn = num31,
			OriginX = originX,
			OriginY = originY,
			FillCount = num17 * num16
		};
		if (s.DieCutMarks)
		{
			bool[] array3 = new bool[num18 * num19 * num17 * num16];
			for (int num34 = 0; num34 < num19; num34++)
			{
				for (int num35 = 0; num35 < num18; num35++)
				{
					bool flag3 = false;
					for (int num36 = 0; num36 < num17; num36++)
					{
						for (int num37 = 0; num37 < num16; num37++)
						{
							(double, double, double, double, int) tuple3 = geometry.Place(geometry.CopyX(num35) + array[num37], geometry.CopyY(num34) + array2[num36], num23, num24);
							bool flag4 = DieMarks.HitsCorner(tuple3.Item1, tuple3.Item2, tuple3.Item3, tuple3.Item4, num4, num5);
							array3[geometry.Index(num35, num34, num36, num37)] = flag4;
							flag3 |= flag4;
						}
					}
					if (!(flag & flag3))
					{
						continue;
					}
					for (int num38 = 0; num38 < num17; num38++)
					{
						for (int num39 = 0; num39 < num16; num39++)
						{
							array3[geometry.Index(num35, num34, num38, num39)] = true;
						}
					}
				}
			}
			if (array3.Any((bool e) => e) && !array3.All((bool e) => e))
			{
				geometry.Empty = array3;
			}
		}
		int num40 = 0;
		for (int num41 = 0; num41 < num17; num41++)
		{
			for (int num42 = 0; num42 < num16; num42++)
			{
				if (!geometry.IsEmpty(0, 0, num41, num42))
				{
					num40++;
				}
			}
		}
		geometry.PerSheet = Math.Max(1, flag ? (num17 * num16) : num40);
		return geometry;
	}

	private static void ForEachSlot(XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex, Geometry g, Action<int, int, double, double, double, double, double> place)
	{
		if (s.LayoutMode == LayoutMode.GangUp)
		{
			(List<GangSlot>, double, double) tuple = GangArrange(form, s);
			int count = tuple.Item1.Count;
			int num = Math.Min(Math.Max(1, s.Copies), Math.Max(1, count));
			bool flag = s.Duplex && sheetIndex % 2 == 1;
			int num2 = ((!flag) ? 1 : 2);
			if (num2 > pageCount)
			{
				return;
			}
			int num3 = ((flag && s.GangBackRotate) ? 180 : 0);
			for (int i = 0; i < num && i < tuple.Item1.Count; i++)
			{
				GangSlot gangSlot = tuple.Item1[i];
				double arg = (flag ? (tuple.Item2 - gangSlot.X - gangSlot.W) : gangSlot.X);
				int num4 = gangSlot.Rotation + num3;
				bool flag2 = flag;
				if (flag2)
				{
					int rotation = gangSlot.Rotation;
					bool flag3 = ((rotation == 90 || rotation == 270) ? true : false);
					flag2 = flag3;
				}
				double arg2 = (num4 + (flag2 ? 180 : 0)) % 360;
				place(num2, i, arg, gangSlot.Y, gangSlot.W, gangSlot.H, arg2);
			}
			return;
		}
		if (s.LayoutMode == LayoutMode.SaddleStitch)
		{
			BookletSlots(form, pageCount, s, sheetIndex, g, place);
			return;
		}
		int perSheet = g.PerSheet;
		int num5 = Math.Max(1, s.Copies);
		bool duplex = s.Duplex;
		bool flag4 = s.LayoutMode == LayoutMode.CutStack;
		int num6 = CountSheetsCore(pageCount, s, perSheet);
		int depthCount = (duplex ? Math.Max(1, num6 / 2) : num6);
		List<bool> list = ParseFlip(s.FlipRule);
		List<ShuffleToken> list2 = (flag4 ? null : ParseShuffle(s.ShuffleRule));
		bool flag5 = duplex && sheetIndex % 2 == 1;
		bool flag6 = flag5 && list2 == null;
		string flow = NormaliseFlow(s.CutFlow);
		bool plainFlow = (flow == "DRW" && !s.CutRightToLeft && !s.CutBottomToTop) || g.Empty != null;
		int num7 = -1;
		for (int j = 0; j < g.Rows; j++)
		{
			for (int k = 0; k < g.Cols; k++)
			{
				if (g.IsEmpty(0, 0, j, k))
				{
					continue;
				}
				int num8 = ++num7;
				int num9 = j * g.Cols + k;
				double num10 = 0.0;
				bool flag7 = false;
				int num11;
				int arg3;
				if (list2 != null)
				{
					ShuffleToken shuffleToken = list2[num9 % list2.Count];
					if (shuffleToken.Blank)
					{
						continue;
					}
					num11 = sheetIndex * perSheet + shuffleToken.N;
					if (num11 < 1 || num11 > pageCount)
					{
						continue;
					}
					if (shuffleToken.Turn)
					{
						num10 = 180.0;
					}
					arg3 = sheetIndex * perSheet + num9;
				}
				else if (!duplex)
				{
					int num12 = (flag4 ? CutUnit(num8, j, k, sheetIndex, num6) : (sheetIndex * perSheet + num8));
					if (num12 >= pageCount * num5)
					{
						continue;
					}
					num11 = num12 / num5 + 1;
					arg3 = num12;
				}
				else
				{
					int num13 = sheetIndex / 2;
					int num14 = (pageCount + 1) / 2;
					int num15 = (flag4 ? CutUnit(num8, j, k, num13, depthCount) : (num13 * perSheet + num8));
					if (num15 >= num14 * num5)
					{
						continue;
					}
					int num16 = num15 / num5;
					num11 = (flag5 ? (2 * num16 + 2) : (2 * num16 + 1));
					if (num11 > pageCount)
					{
						continue;
					}
					if (flag5 && s.TumbleBack)
					{
						num10 = 180.0;
						flag7 = true;
					}
					arg3 = num15;
				}
				if (list != null && list[num9 % list.Count])
				{
					num10 += 180.0;
				}
				form.PageNumber = num11;
				double num17 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(form));
				double num18 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(form));
				if (s.RotatePages)
				{
					double num19 = num18;
					num18 = num17;
					num17 = num19;
					num10 += (double)(flag5 ? 270 : 90);
				}
				if (num17 <= 0.0 || num18 <= 0.0)
				{
					continue;
				}
				double num21;
				double num22;
				if (s.ScaleMode == ScaleMode.FitToCell)
				{
					double num20 = Math.Min(g.SlotW / num17, g.SlotH / num18);
					num21 = num17 * num20;
					num22 = num18 * num20;
				}
				else
				{
					num21 = num17;
					num22 = num18;
				}
				for (int l = 0; l < g.CopiesY; l++)
				{
					for (int m = 0; m < g.CopiesX; m++)
					{
						if (g.IsEmpty(m, l, j, k))
						{
							continue;
						}
						double num23 = g.CopyX(m) + g.ColX[k] + (g.SlotW - num21) / 2.0;
						double num24 = g.CopyY(l) + g.RowY[j] + (g.SlotH - num22) / 2.0;
						if (flag6)
						{
							if (flag7)
							{
								num24 = g.FullH - num24 - num22;
							}
							else
							{
								num23 = g.FullW - num23 - num21;
							}
						}
						(double, double, double, double, int) tuple2 = g.Place(num23, num24, num21, num22, flag6, flag7);
						place(num11, arg3, tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4, ((int)Math.Round(num10) + tuple2.Item5) % 360);
					}
				}
			}
		}
		int CutUnit(int num25, int r, int c, int depth, int num26)
		{
			if (plainFlow)
			{
				return num25 * num26 + depth;
			}
			int num27 = (s.CutBottomToTop ? (g.Rows - 1 - r) : r);
			int num28 = (s.CutRightToLeft ? (g.Cols - 1 - c) : c);
			int num29 = 0;
			int num30 = 1;
			string text = flow;
			foreach (char c2 in text)
			{
				num29 += c2 switch
				{
					'R' => num28, 
					'D' => depth, 
					_ => num27, 
				} * num30;
				num30 *= c2 switch
				{
					'R' => g.Cols, 
					'D' => num26, 
					_ => g.Rows, 
				};
			}
			return num29;
		}
	}

	private static void BookletSlots(XPdfForm form, int pageCount, ImpositionSettings s, int sheetIndex, Geometry g, Action<int, int, double, double, double, double, double> place)
	{
		BookletPlan bookletPlan = BookletPlan.For(pageCount, s);
		Folding.Scheme scheme = bookletPlan.Scheme;
		int bookletPrintAs = s.BookletPrintAs;
		int num = ((bookletPrintAs == 0) ? (sheetIndex / 2) : sheetIndex);
		if (num >= bookletPlan.Physical)
		{
			return;
		}
		bool flag = bookletPrintAs == 0 && sheetIndex % 2 == 1;
		for (int i = 0; i < g.CopiesY; i++)
		{
			for (int j = 0; j < g.CopiesX; j++)
			{
				if (g.IsEmpty(j, i, 0, 0))
				{
					continue;
				}
				for (int k = 0; k < g.Rows; k++)
				{
					for (int l = 0; l < g.Cols; l++)
					{
						bool back = flag;
						int c = l;
						int r = k;
						int num2 = 0;
						int num3 = 1;
						if (bookletPrintAs == 1 && l >= scheme.Cols)
						{
							back = true;
							c = l - scheme.Cols;
						}
						else if (bookletPrintAs == 2 && k >= scheme.Rows)
						{
							back = true;
							c = scheme.Cols - 1 - l;
							r = scheme.Rows - 1 - (k - scheme.Rows);
							num2 = 180;
							num3 = -1;
						}
						(int, int, int, int, int, int) tuple = bookletPlan.Cell(num, back, c, r);
						if (tuple.Item1 >= 1 && tuple.Item1 <= pageCount)
						{
							form.PageNumber = tuple.Item1;
							double num4 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(form));
							double num5 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(form));
							if (!(num4 <= 0.0) && !(num5 <= 0.0))
							{
								double num6 = g.CopyX(j) + g.ColX[l] + (g.SlotW - num4) / 2.0;
								double y = g.CopyY(i) + g.RowY[k] + (g.SlotH - num5) / 2.0;
								num6 += (double)(tuple.Item3 * num3) * CreepShiftPt(s, tuple.Item4, tuple.Item5);
								(double, double, double, double, int) tuple2 = g.Place(num6, y, num4, num5, flag);
								int num7 = (flag ? (k * g.Cols + (g.Cols - 1 - l)) : (k * g.Cols + l));
								int arg = (i * g.CopiesX + j) * 1000 + num7;
								place(tuple.Item1, arg, tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4, (tuple.Item2 + num2 + tuple2.Item5) % 360);
							}
						}
					}
				}
			}
		}
	}
}
