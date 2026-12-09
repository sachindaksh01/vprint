using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace SunderImpose;

internal static class LayoutSelfTest
{
	private sealed class Leaf
	{
		public int X;

		public int Y;

		public int Layer;

		public int A = 1;

		public int D = 1;

		public (int P, int Rot) Up;

		public (int P, int Rot) Down;
	}

	private static int _fails;

	private const double Mm = 2.834645669291339;

	private static void Check(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_fails++;
		}
	}

	private static string Pdf(string dir, string name, double wMm, double hMm, int pages)
	{
		string text = Path.Combine(dir, name);
		using PdfDocument pdfDocument = new PdfDocument();
		for (int i = 0; i < pages; i++)
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(wMm);
			pdfPage.Height = XUnit.FromMillimeter(hMm);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(42, 138, 224)), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
		}
		pdfDocument.Save(text);
		return text;
	}

	public static int Run()
	{
		_fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-layout-selftest-" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			FoldBack();
			Plans();
			string a = Pdf(text, "a5.pdf", 148.0, 210.0, 24);
			string a2 = Pdf(text, "a6.pdf", 105.0, 148.0, 64);
			BookletSheets(text, a, a2);
			BookletFits(a);
			string card = Pdf(text, "card.pdf", 90.0, 54.0, 16);
			Placement(text, card);
			TurnRegisters(card);
			Gaps(card);
			Flows(card);
			FlipAndShuffle(card);
			CopiesTrimOrder(text, card);
			UnitsAndPresets();
		}
		catch (Exception ex)
		{
			Check(ok: false, "self-test crashed", ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine((_fails == 0) ? "LAYOUT SELFTEST PASS" : $"LAYOUT SELFTEST FAILED ({_fails})");
		return (_fails != 0) ? 1 : 0;
	}

	private static void FoldBack()
	{
		int[] array = new int[5] { 2, 4, 8, 16, 32 };
		foreach (int num in array)
		{
			Folding.Scheme scheme = Folding.For(num);
			List<Leaf> list = new List<Leaf>();
			for (int j = 0; j < scheme.Rows; j++)
			{
				for (int k = 0; k < scheme.Cols; k++)
				{
					Folding.Face face = scheme.At(back: true, k, j);
					Folding.Face face2 = scheme.At(back: false, scheme.Cols - 1 - k, j);
					list.Add(new Leaf
					{
						X = k,
						Y = j,
						Up = (P: face.Page, Rot: face.Rot),
						Down = (P: face2.Page, Rot: face2.Rot)
					});
				}
			}
			string[] folds = scheme.Folds;
			foreach (string text in folds)
			{
				int num2 = list.Min((Leaf v) => v.X);
				int num3 = list.Max((Leaf v) => v.X);
				int num4 = list.Min((Leaf v) => v.Y);
				int num5 = list.Max((Leaf v) => v.Y);
				int num6 = list.Max((Leaf v) => v.Layer);
				int num7 = num3 - num2 + 1;
				int num8 = num5 - num4 + 1;
				foreach (Leaf item in list)
				{
					if ((text == "L>R") ? (item.X < num2 + num7 / 2) : (item.Y < num4 + num8 / 2))
					{
						if (text == "L>R")
						{
							item.X = num2 + num3 - item.X;
							item.A = -item.A;
						}
						else
						{
							item.Y = num4 + num5 - item.Y;
							item.D = -item.D;
						}
						Leaf leaf = item;
						(int, int) down = item.Down;
						(int, int) up = item.Up;
						item.Up = down;
						leaf.Down = up;
						item.Layer = num6 + 1 + (num6 - item.Layer);
					}
				}
			}
			List<Leaf> list2 = list.OrderByDescending((Leaf v) => v.Layer).ToList();
			List<int> list3 = new List<int>();
			bool ok = true;
			foreach (Leaf item2 in list2)
			{
				list3.Add(item2.Up.P);
				list3.Add(item2.Down.P);
				if (item2.Up.Rot == 180 != (item2.D == -1) || item2.Down.Rot == 180 != (item2.D == -1))
				{
					ok = false;
				}
			}
			Check(list3.SequenceEqual(Enumerable.Range(1, scheme.PerSheet)), $"{scheme.PerSheet}-page signature ({num} a side): folded back, the pages read 1 … {scheme.PerSheet}", string.Join(" ", list3));
			Check(ok, $"{scheme.PerSheet}-page signature: every page comes out upright");
		}
		Folding.Scheme s8 = Folding.For(4);
		Check(F(back: false) == "5* 4* 8 1" && F(back: true) == "3* 6* 2 7", "the 8-page sheet is the standard one: front 5* 4* / 8 1, back 3* 6* / 2 7", F(back: false) + " | " + F(back: true));
		Folding.Scheme scheme2 = Folding.For(2);
		Check(scheme2.Front[0].Page == 4 && scheme2.Front[1].Page == 1 && scheme2.Back[0].Page == 2 && scheme2.Back[1].Page == 3, "the 4-page sheet is 8.3's: front 4 | 1, back 2 | 3");
		string F(bool back)
		{
			return string.Join(" ", Enumerable.Range(0, 4).Select((int num9) =>
			{
				Folding.Face face3 = (back ? s8.Back : s8.Front)[num9];
				return face3.Page + ((face3.Rot == 180) ? "*" : "");
			}));
		}
	}

	private static void Plans()
	{
		ImpositionSettings impositionSettings = new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch,
			BookletUp = 2
		};
		BookletPlan bookletPlan = BookletPlan.For(22, impositionSettings);
		Check(bookletPlan.Padded == 24 && bookletPlan.Physical == 6 && bookletPlan.Signatures == 1, "saddle stitch, 22 pages: 24 slots, 6 nested sheets", $"{bookletPlan.Padded} {bookletPlan.Physical}");
		List<int> list = new List<int>();
		for (int i = 0; i < bookletPlan.Physical; i++)
		{
			bool[] array = new bool[2] { false, true };
			foreach (bool back in array)
			{
				for (int k = 0; k < 2; k++)
				{
					list.Add(bookletPlan.Cell(i, back, k, 0).Page);
				}
			}
		}
		Check((from x in list
			where x > 0
			orderby x
			select x).SequenceEqual(Enumerable.Range(1, 22)) && Enumerable.Count(list, (int x) => x == 0) == 2, "every page once, two blanks");
		Check(bookletPlan.Cell(0, back: false, 0, 0).Page == 0 && bookletPlan.Cell(0, back: false, 1, 0).Page == 1 && bookletPlan.Cell(5, back: false, 0, 0).Page == 14 && bookletPlan.Cell(5, back: false, 1, 0).Page == 11, "outer sheet carries 24 | 1 (24 blank), the inner one 14 | 11");
		impositionSettings.BlanksInMiddle = true;
		bookletPlan = BookletPlan.For(22, impositionSettings);
		Check(bookletPlan.Cell(0, back: false, 0, 0).Page == 22 && bookletPlan.Cell(5, back: false, 0, 0).Page == 12 && bookletPlan.Cell(5, back: true, 0, 0).Page == 0 && bookletPlan.Cell(5, back: true, 1, 0).Page == 0, "blanks in the middle: the back cover keeps the last page, the centre spread gets the blanks", $"{bookletPlan.Cell(0, back: false, 0, 0).Page} {bookletPlan.Cell(5, back: false, 0, 0).Page} {bookletPlan.Cell(5, back: true, 0, 0).Page} {bookletPlan.Cell(5, back: true, 1, 0).Page}");
		ImpositionSettings s = new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch,
			BookletUp = 32,
			PerfectBound = true,
			SheetsPerSignature = 1
		};
		bookletPlan = BookletPlan.For(100, s);
		Check(bookletPlan.PerSheet == 64 && bookletPlan.Scheme.Cols == 8 && bookletPlan.Scheme.Rows == 4 && bookletPlan.Scheme.Folds.Length == 5 && bookletPlan.Signatures == 2 && bookletPlan.Physical == 2 && bookletPlan.Padded == 128, "32 a side: 64 pages a sheet in 8 × 4, five folds; 100 pages = 2 signatures", $"{bookletPlan.PerSheet} {bookletPlan.Scheme.Cols}x{bookletPlan.Scheme.Rows} {bookletPlan.Scheme.Folds.Length} {bookletPlan.Signatures} {bookletPlan.Physical} {bookletPlan.Padded}");
		List<int> list2 = new List<int>();
		for (int num = 0; num < bookletPlan.Physical; num++)
		{
			bool[] array = new bool[2] { false, true };
			foreach (bool back2 in array)
			{
				for (int num2 = 0; num2 < 4; num2++)
				{
					for (int num3 = 0; num3 < 8; num3++)
					{
						list2.Add(bookletPlan.Cell(num, back2, num3, num2).Page);
					}
				}
			}
		}
		Check((from x in list2
			where x > 0
			orderby x
			select x).SequenceEqual(Enumerable.Range(1, 100)) && Enumerable.Count(list2, (int x) => x == 0) == 28, "32 a side: every page once, 28 blanks at the end");
		Check(bookletPlan.OutsideSpine().LeftCol >= 0, "32 a side: page 1 and page 64 sit side by side on the front (the outside spine)", bookletPlan.OutsideSpine());
		ImpositionSettings impositionSettings2 = new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch,
			BookletUp = 4,
			PerfectBound = true,
			SheetsPerSignature = 2,
			EvenSignatures = true
		};
		bookletPlan = BookletPlan.For(50, impositionSettings2);
		Check(bookletPlan.SigPages == 16 && bookletPlan.Signatures == 4 && bookletPlan.Padded == 64 && bookletPlan.Physical == 7, "perfect bound, 50 pages, 8 a sheet, 2 sheets a signature: 4 signatures of 16, 7 sheets (the last signature's inner sheet would be blank: not printed)", $"{bookletPlan.SigPages} {bookletPlan.Signatures} {bookletPlan.Padded} {bookletPlan.Physical}");
		bool ok = true;
		for (int num4 = 0; num4 < bookletPlan.Physical; num4++)
		{
			bool[] array = new bool[2] { false, true };
			foreach (bool back3 in array)
			{
				for (int num5 = 0; num5 < 2; num5++)
				{
					for (int num6 = 0; num6 < 2; num6++)
					{
						(int, int, int, int, int, int) tuple = bookletPlan.Cell(num4, back3, num6, num5);
						if (tuple.Item1 > 0 && (tuple.Item1 <= tuple.Item6 * 16 || tuple.Item1 > (tuple.Item6 + 1) * 16))
						{
							ok = false;
						}
					}
				}
			}
		}
		Check(ok, "each signature carries only its own 16 pages");
		impositionSettings2.EvenSignatures = false;
		bookletPlan = BookletPlan.For(50, impositionSettings2);
		Check(bookletPlan.Padded == 56 && bookletPlan.Physical == 7, "uneven signatures: the last one only as big as it needs (56 slots, 7 sheets)", $"{bookletPlan.Padded} {bookletPlan.Physical}");
		(int, int) tuple2 = bookletPlan.OutsideSpine();
		Check(tuple2.Item1 == 0 && tuple2.Item2 == 1, "the outside spine of an 8-page sheet sits between its last and first page (bottom row)", bookletPlan.OutsideSpine());
	}

	private static void BookletSheets(string dir, string a5, string a6)
	{
		XPdfForm f5 = XPdfForm.FromFile(a5);
		try
		{
			ImpositionSettings impositionSettings = new ImpositionSettings
			{
				LayoutMode = LayoutMode.SaddleStitch,
				SheetWidthMm = 650.0,
				SheetHeightMm = 480.0,
				Landscape = true,
				CreepMm = 0.2
			};
			Check(ImpositionEngine.CountSheets(24, impositionSettings, f5) == 12, "sheetwise booklet, 24 pages: front + back for each of 6 sheets");
			double value = Spread(impositionSettings, 0);
			double num = Spread(impositionSettings, 10);
			Check(Math.Abs(value) < 0.01 && Math.Abs(num + 2.0) < 0.02, "creep inner-in: outer sheet untouched, innermost pages 1 mm each toward the spine", $"{value:0.###} {num:0.###}");
			impositionSettings.CreepMode = 1;
			Check(Math.Abs(Spread(impositionSettings, 0) - 2.0) < 0.02 && Math.Abs(Spread(impositionSettings, 10)) < 0.02, "creep outer-out: the outer sheet's pages move 1 mm away, the inner stays", $"{Spread(impositionSettings, 0):0.###} {Spread(impositionSettings, 10):0.###}");
			impositionSettings.CreepMode = 2;
			Check(Math.Abs(Spread(impositionSettings, 0) - 1.0) < 0.02 && Math.Abs(Spread(impositionSettings, 10) + 1.0) < 0.02, "creep both: half out at the outside, half in at the centre");
			impositionSettings.CreepMode = 0;
			impositionSettings.CreepMm = 0.0;
			impositionSettings.CreepTotalMm = 0.8;
			Check(Math.Abs(Spread(impositionSettings, 10) + 1.6) < 0.02, "a total creep of 0.8 mm: the innermost pages move 0.8 mm each");
			impositionSettings.CreepTotalMm = 0.0;
			List<PlacedPage> item = ImpositionEngine.Layout(f5, 24, impositionSettings, 1).Pages;
			impositionSettings.RightToLeft = true;
			List<PlacedPage> item2 = ImpositionEngine.Layout(f5, 24, impositionSettings, 1).Pages;
			impositionSettings.RightToLeft = false;
			Check((from p in item
				orderby p.XPt
				select p.PageNumber).SequenceEqual(from p in item2
				orderby p.XPt descending
				select p.PageNumber), "right-to-left binding is the left-to-right sheet mirrored");
			impositionSettings.BookletPrintAs = 1;
			Check(ImpositionEngine.CountSheets(24, impositionSettings, f5) == 6, "work and turn: one plate a sheet (6)");
			List<PlacedPage> item3 = ImpositionEngine.Layout(f5, 24, impositionSettings, 5).Pages;
			Check((from p in item3
				select p.PageNumber into x
				orderby x
				select x).SequenceEqual(new int[4] { 11, 12, 13, 14 }), "work and turn: the innermost plate carries 11 12 13 14 (front and back together)", string.Join(",", item3.Select((PlacedPage p) => p.PageNumber)));
			impositionSettings.BookletPrintAs = 2;
			List<PlacedPage> item4 = ImpositionEngine.Layout(f5, 24, impositionSettings, 5).Pages;
			Check(Enumerable.Count(item4, (PlacedPage p) => (int)p.Rotation % 360 == 180) == 2, "work and tumble: the back half is upside down", string.Join(",", item4.Select((PlacedPage p) => p.Rotation)));
			impositionSettings.BookletPrintAs = 0;
			using XPdfForm form = XPdfForm.FromFile(a6);
			ImpositionSettings s = new ImpositionSettings
			{
				LayoutMode = LayoutMode.SaddleStitch,
				BookletUp = 8,
				PerfectBound = true,
				SheetsPerSignature = 1,
				CollatingMarks = true,
				SheetWidthMm = 520.0,
				SheetHeightMm = 360.0,
				Landscape = true,
				MarkList = new List<SheetMark> { MarkKinds.New("fold") }
			};
			string text = Path.Combine(dir, "sig16.pdf");
			int num2 = ImpositionEngine.Impose(form, 64, text, s);
			Check(num2 == 8, "64 pages, 16-page signatures: 4 sheets, front and back", num2);
			List<PlacedPage> item5 = ImpositionEngine.Layout(form, 64, s, 2).Pages;
			Check((from p in item5
				select p.PageNumber into x
				orderby x
				select x).SequenceEqual(new int[8] { 17, 20, 21, 24, 25, 28, 29, 32 }), "signature 2's front carries 17 20 21 24 25 28 29 32", string.Join(",", from p in item5
				select p.PageNumber into x
				orderby x
				select x));
			byte[] array = File.ReadAllBytes(text);
			using SKBitmap b = Conversion.ToImage(array, 0, null, new RenderOptions(100));
			using SKBitmap b2 = Conversion.ToImage(array, 2, null, new RenderOptions(100));
			List<PlacedPage> item6 = ImpositionEngine.Layout(form, 64, s, 0).Pages;
			PlacedPage placedPage = item6.First((PlacedPage p) => p.PageNumber == 1);
			PlacedPage placedPage2 = item6.First((PlacedPage p) => p.PageNumber == 16);
			double xm = (Math.Min(placedPage.XPt, placedPage2.XPt) + Math.Max(placedPage.WidthPt, placedPage2.WidthPt)) / 2.834645669291339;
			double num3 = placedPage.YPt / 2.834645669291339;
			Check(Dark(b, xm, num3 + 3.0 + 3.0), "a collating mark on the outside spine of signature 1");
			Check(!Dark(b2, xm, num3 + 3.0 + 1.0) && Dark(b2, xm, num3 + 3.0 + 6.0 + 3.0), "… and one step lower on signature 2");
			Check(Encoding.Latin1.GetString(array).Contains("/Separation"), "folding marks print (in registration ink)");
		}
		finally
		{
			if (f5 != null)
			{
				((IDisposable)f5).Dispose();
			}
		}
		static bool Dark(SKBitmap sKBitmap, double num4, double ym)
		{
			SKColor pixel = sKBitmap.GetPixel((int)(num4 / 25.4 * 100.0), (int)(ym / 25.4 * 100.0));
			if (pixel.Red < 60 && pixel.Green < 60)
			{
				return pixel.Blue < 60;
			}
			return false;
		}
		double Spread(ImpositionSettings st, int sheet)
		{
			List<PlacedPage> list = ImpositionEngine.Layout(f5, 24, st, sheet).Pages.OrderBy((PlacedPage p) => p.XPt).ToList();
			return (list[1].XPt - (list[0].XPt + list[0].WidthPt)) / 2.834645669291339;
		}
	}

	private static void BookletFits(string a5)
	{
		using XPdfForm form = XPdfForm.FromFile(a5);
		ImpositionSettings impositionSettings = new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch,
			SheetWidthMm = 297.0,
			SheetHeightMm = 420.0,
			BookletUp = 4
		};
		Check(ImpositionEngine.BookletFitWarning(form, impositionSettings) == null, "A5 booklet, 4 a side, sheetwise on A3: fits, no warning", ImpositionEngine.BookletFitWarning(form, impositionSettings));
		impositionSettings.BookletPrintAs = 1;
		(double, double, double, double, double) tuple = ImpositionEngine.BookletFit(form, impositionSettings);
		string text = ImpositionEngine.BookletFitWarning(form, impositionSettings);
		Check(Math.Abs(tuple.Item1 - 297.0 / 592.0) < 0.01, "work and turn on A3: 8 A5 pages on one side need 592 mm across, so 50 %", tuple.Item1);
		Check(text != null && text.Contains("Choose Sheetwise") && text.Contains("8 pages on one side"), "work and turn on A3: the warning names the cause and says Sheetwise fits", text);
		impositionSettings.ScaleMode = ScaleMode.FitToCell;
		text = ImpositionEngine.BookletFitWarning(form, impositionSettings);
		Check(text?.Contains("shrink to 50 %") ?? false, "fit to cell: the warning says how far the pages shrink", text);
		impositionSettings.ScaleMode = ScaleMode.ActualSize;
		impositionSettings.BookletPrintAs = 2;
		Check(ImpositionEngine.BookletFitWarning(form, impositionSettings)?.StartsWith("⚠ Tumble") ?? false, "work and tumble on A3: warned too");
		List<CheckFinding> source = ExportCheck.Run(form, impositionSettings, new ExportCheckSettings(), null);
		Check(source.Any((CheckFinding x) => x.Key == "off" && x.Problem && x.Text.Contains("Sheetwise")), "the check before export carries the same warning", string.Join(" | ", source.Select((CheckFinding x) => x.Text)));
		impositionSettings.BookletPrintAs = 1;
		impositionSettings.SheetWidthMm = 650.0;
		impositionSettings.SheetHeightMm = 480.0;
		impositionSettings.Landscape = true;
		Check(ImpositionEngine.BookletFitWarning(form, impositionSettings) == null, "work and turn on a 650 × 480 sheet: fits, no warning");
		impositionSettings.BookletPrintAs = 0;
		impositionSettings.SheetWidthMm = 210.0;
		impositionSettings.SheetHeightMm = 297.0;
		impositionSettings.Landscape = false;
		text = ImpositionEngine.BookletFitWarning(form, impositionSettings);
		Check(text?.StartsWith("⚠ Too big") ?? false, "sheetwise on A4: too big, says choose fewer pages or a bigger sheet", text);
		impositionSettings.LayoutMode = LayoutMode.NUp;
		Check(ImpositionEngine.BookletFitWarning(form, impositionSettings) == null, "not a booklet: never warned");
	}

	private static ImpositionSettings Cards(Action<ImpositionSettings>? f = null)
	{
		ImpositionSettings impositionSettings = new ImpositionSettings
		{
			Rows = 3,
			Columns = 2,
			GapMm = 4.0,
			MarginMm = 10.0,
			SheetWidthMm = 330.0,
			SheetHeightMm = 480.0,
			Copies = 1
		};
		f?.Invoke(impositionSettings);
		return impositionSettings;
	}

	private static (double L, double T, double R, double B) Block(List<PlacedPage> pages)
	{
		return (L: pages.Min((PlacedPage p) => p.XPt) / 2.834645669291339, T: pages.Min((PlacedPage p) => p.YPt) / 2.834645669291339, R: pages.Max((PlacedPage p) => p.XPt + p.WidthPt) / 2.834645669291339, B: pages.Max((PlacedPage p) => p.YPt + p.HeightPt) / 2.834645669291339);
	}

	private static void Placement(string dir, string card)
	{
		using XPdfForm form = XPdfForm.FromFile(card);
		(double, double, double, double) tuple = Block(ImpositionEngine.Layout(form, 16, Cards(), 0).Pages);
		Check(Math.Abs(tuple.Item1 - 73.0) < 0.01, "centred, as before: the 184 mm block 73 mm from the left", tuple.Item1);
		List<PlacedPage> item = ImpositionEngine.Layout(form, 16, Cards((ImpositionSettings s) =>
		{
			s.Placement = 1;
		}), 0).Pages;
		Check(Math.Abs(Block(item).L - 10.0) < 0.01 && Math.Abs(Block(item).T - 10.0) < 0.01, "top left: the block starts at the 10 mm margins");
		var (num, num2, pages) = ImpositionEngine.Layout(form, 16, Cards((ImpositionSettings s) =>
		{
			s.Placement = 2;
			s.SideMargins = true;
			s.MarginLeftMm = 5.0;
			s.MarginRightMm = 7.0;
			s.MarginTopMm = 3.0;
			s.MarginBottomMm = 9.0;
		}), 0);
		Check(Math.Abs(num / 2.834645669291339 - 196.0) < 0.01 && Math.Abs(num2 / 2.834645669291339 - 182.0) < 0.01 && Math.Abs(Block(pages).L - 5.0) < 0.01, "trim to pages: the sheet becomes the block plus its four margins (196 × 182 mm)", $"{num / 2.834645669291339:0.##} {num2 / 2.834645669291339:0.##}");
		Check(Math.Abs(Block(ImpositionEngine.Layout(form, 16, Cards((ImpositionSettings s) =>
		{
			s.SideMargins = true;
			s.MarginLeftMm = 40.0;
			s.MarginRightMm = 0.0;
			s.MarginTopMm = 10.0;
			s.MarginBottomMm = 10.0;
		}), 0).Pages).L - 93.0) < 0.01, "centred between unequal margins");
		string text = Path.Combine(dir, "trim.pdf");
		ImpositionEngine.Impose(form, 16, text, Cards((ImpositionSettings s) =>
		{
			s.Placement = 2;
			s.MarginMm = 6.0;
			s.TrimBox = true;
		}));
		using PdfDocument pdfDocument = PdfReader.Open(text, PdfDocumentOpenMode.Import);
		PdfPage pdfPage = pdfDocument.Pages[0];
		Check(Math.Abs(pdfPage.Width.Point / 2.834645669291339 - 196.0) < 0.05 && Math.Abs(pdfPage.Height.Point / 2.834645669291339 - 182.0) < 0.05, "the exported sheet is the trimmed size");
		PdfRectangle trimBox = pdfPage.TrimBox;
		Check(Math.Abs(trimBox.X1 / 2.834645669291339 - 6.0) < 0.05 && Math.Abs(trimBox.Width / 2.834645669291339 - 184.0) < 0.05, "the trim box sits round the pages", $"{trimBox.X1 / 2.834645669291339:0.##} {trimBox.Width / 2.834645669291339:0.##}");
	}

	private static void TurnRegisters(string card)
	{
		using XPdfForm form = XPdfForm.FromFile(card);
		int[] array = new int[2] { 90, 180 };
		foreach (int turn in array)
		{
			bool[] array2 = new bool[2] { false, true };
			foreach (bool tumble in array2)
			{
				ImpositionSettings s = Cards((ImpositionSettings x) =>
				{
					x.Duplex = true;
					x.BlockTurn = turn;
					x.Placement = 1;
					x.TumbleBack = tumble;
					x.Columns = 3;
					x.GapList = "4 9";
				});
				(double SheetWidthPt, double SheetHeightPt, List<PlacedPage> Pages) tuple = ImpositionEngine.Layout(form, 16, s, 0);
				double item = tuple.SheetWidthPt;
				double item2 = tuple.SheetHeightPt;
				List<PlacedPage> item3 = tuple.Pages;
				List<PlacedPage> item4 = ImpositionEngine.Layout(form, 16, s, 1).Pages;
				bool ok = item3.Count == item4.Count && item3.Count > 0;
				foreach (PlacedPage fp in item3)
				{
					PlacedPage placedPage = item4.FirstOrDefault((PlacedPage b) => b.LinkId == fp.LinkId);
					if (placedPage.WidthPt == 0.0)
					{
						ok = false;
						break;
					}
					double num = (tumble ? fp.XPt : (item - fp.XPt - fp.WidthPt));
					double num2 = (tumble ? (item2 - fp.YPt - fp.HeightPt) : fp.YPt);
					if (Math.Abs(placedPage.XPt - num) > 0.05 || Math.Abs(placedPage.YPt - num2) > 0.05 || Math.Abs(placedPage.WidthPt - fp.WidthPt) > 0.05)
					{
						ok = false;
					}
				}
				Check(ok, $"block turned {turn}°, top left, gaps one by one, {(tumble ? "tumble" : "work and turn")}: every back lands behind its front");
			}
		}
		Check(ImpositionEngine.Layout(form, 16, Cards((ImpositionSettings impositionSettings) =>
		{
			impositionSettings.BlockTurn = 90;
		}), 0).Pages.All((PlacedPage p) => Math.Abs(p.WidthPt / 2.834645669291339 - 54.0) < 0.01 && (int)p.Rotation == 90), "turned 90°: every card lies on its side");
		string path = Path.Combine(Path.GetDirectoryName(card), "card_rotate90.pdf");
		using (PdfDocument pdfDocument = new PdfDocument())
		{
			for (int num3 = 0; num3 < 16; num3++)
			{
				PdfPage pdfPage = pdfDocument.AddPage();
				pdfPage.Width = XUnit.FromMillimeter(54.0);
				pdfPage.Height = XUnit.FromMillimeter(90.0);
				pdfPage.Rotate = 90;
			}
			pdfDocument.Save(path);
		}
		using XPdfForm xPdfForm = XPdfForm.FromFile(path);
		xPdfForm.PageNumber = 1;
		Check(Math.Abs(Src.W(xPdfForm) / 2.834645669291339 - 90.0) < 0.01 && Math.Abs(Src.H(xPdfForm) / 2.834645669291339 - 54.0) < 0.01, "a /Rotate 90 page is measured as it shows (90 × 54, not the stored 54 × 90)", $"{Src.W(xPdfForm) / 2.834645669291339:0.#} x {Src.H(xPdfForm) / 2.834645669291339:0.#}");
		List<PlacedPage> item5 = ImpositionEngine.Layout(xPdfForm, 16, new ImpositionSettings
		{
			SheetWidthMm = 330.0,
			SheetHeightMm = 480.0,
			Rows = 4,
			Columns = 3,
			GapMm = 2.0,
			MarginMm = 5.0
		}, 0).Pages;
		bool flag = true;
		for (int num4 = 0; num4 < item5.Count; num4++)
		{
			for (int num5 = num4 + 1; num5 < item5.Count; num5++)
			{
				if (Math.Min(item5[num4].XPt + item5[num4].WidthPt, item5[num5].XPt + item5[num5].WidthPt) - Math.Max(item5[num4].XPt, item5[num5].XPt) > 0.1 && Math.Min(item5[num4].YPt + item5[num4].HeightPt, item5[num5].YPt + item5[num5].HeightPt) - Math.Max(item5[num4].YPt, item5[num5].YPt) > 0.1)
				{
					flag = false;
				}
			}
		}
		Check(((item5.Count == 12) & flag) && item5.All((PlacedPage p) => Math.Abs(p.WidthPt / 2.834645669291339 - 90.0) < 0.01), "…and N-up gives it a slot of that size: 12 up, none over another", item5.Count);
	}

	private static void Gaps(string card)
	{
		using XPdfForm form = XPdfForm.FromFile(card);
		List<PlacedPage> item = ImpositionEngine.Layout(form, 16, Cards((ImpositionSettings s) =>
		{
			s.Columns = 4;
			s.Rows = 2;
			s.GapList = "2 8";
			s.GapYMm = 11.0;
			s.SheetWidthMm = 480.0;
		}), 0).Pages;
		List<double> list = (from x in item.Select((PlacedPage p) => Math.Round(p.XPt / 2.834645669291339, 2)).Distinct()
			orderby x
			select x).ToList();
		List<double> list2 = (from x in item.Select((PlacedPage p) => Math.Round(p.YPt / 2.834645669291339, 2)).Distinct()
			orderby x
			select x).ToList();
		Check(list.Count == 4 && Math.Abs(list[1] - list[0] - 92.0) < 0.02 && Math.Abs(list[2] - list[1] - 98.0) < 0.02 && Math.Abs(list[3] - list[2] - 92.0) < 0.02, "gaps one by one across: 2, 8, 2 mm", string.Join(" ", list));
		Check(list2.Count == 2 && Math.Abs(list2[1] - list2[0] - 65.0) < 0.02, "space down on its own: 11 mm", string.Join(" ", list2));
	}

	private static void Flows(string card)
	{
		XPdfForm f = XPdfForm.FromFile(card);
		try
		{
			Check(Sheet("DRW") == "1 3 5 7", "deep, right, down (8.3): sheet 1 carries 1 3 5 7", Sheet("DRW"));
			Check(Sheet("RWD") == "1 2 3 4", "right, down, deep: plain reading order", Sheet("RWD"));
			Check(Sheet("WRD") == "1 3 2 4", "down, right, deep: down the columns", Sheet("WRD"));
			Check(Sheet("DWR") == "1 5 3 7", "deep, down, right", Sheet("DWR"));
			Check(Sheet("RDW") == "1 2 5 6", "right, deep, down", Sheet("RDW"));
			Check(Sheet("WDR") == "1 5 2 6", "down, deep, right", Sheet("WDR"));
			Check(Sheet("DRW", rtl: true) == "3 1 7 5" && Sheet("DRW", rtl: false, btu: true) == "5 7 1 3", "right to left and bottom to top", Sheet("DRW", rtl: true) + " | " + Sheet("DRW", rtl: false, btu: true));
		}
		finally
		{
			if (f != null)
			{
				((IDisposable)f).Dispose();
			}
		}
		string Sheet(string flow, bool rtl = false, bool btu = false)
		{
			ImpositionSettings s = Cards((ImpositionSettings x) =>
			{
				x.LayoutMode = LayoutMode.CutStack;
				x.Rows = 2;
				x.Columns = 2;
				x.CutFlow = flow;
				x.CutRightToLeft = rtl;
				x.CutBottomToTop = btu;
			});
			List<PlacedPage> item = ImpositionEngine.Layout(f, 8, s, 0).Pages;
			return string.Join(" ", from p in item
				orderby Math.Round(p.YPt), p.XPt
				select p.PageNumber);
		}
	}

	private static void FlipAndShuffle(string card)
	{
		XPdfForm f = XPdfForm.FromFile(card);
		try
		{
			List<int> list = (from p in ImpositionEngine.Layout(f, 16, Cards((ImpositionSettings s) =>
				{
					s.Rows = 2;
					s.Columns = 2;
					s.FlipRule = "0 1";
				}), 0).Pages
				orderby Math.Round(p.YPt), p.XPt
				select (int)p.Rotation).ToList();
			Check(list.SequenceEqual(new int[4] { 0, 180, 0, 180 }), "turn pieces 0 1: every second piece upside down", string.Join(" ", list));
			Check(Order(0, "4* 3* 1 2") == "4* 3* 1 2" && Order(1, "4* 3* 1 2") == "8* 7* 5 6", "page order 4* 3* 1 2: sheet 1 then sheet 2 the same way", Order(0, "4* 3* 1 2") + " | " + Order(1, "4* 3* 1 2"));
			Check(Order(0, "1 X 2 X") == "1 2", "X leaves a slot blank", Order(0, "1 X 2 X"));
			Check(ImpositionEngine.CountSheets(16, Cards((ImpositionSettings s) =>
			{
				s.Rows = 2;
				s.Columns = 2;
				s.ShuffleRule = "1 2 3 4";
				s.Copies = 9;
			}), f) == 4, "with a page order, copies are left aside: 16 pages → 4 sheets");
		}
		finally
		{
			if (f != null)
			{
				((IDisposable)f).Dispose();
			}
		}
		string Order(int sheet, string rule)
		{
			List<PlacedPage> item = ImpositionEngine.Layout(f, 16, Cards((ImpositionSettings s) =>
			{
				s.Rows = 2;
				s.Columns = 2;
				s.ShuffleRule = rule;
			}), sheet).Pages;
			return string.Join(" ", from p in item
				orderby Math.Round(p.YPt), p.XPt
				select p.PageNumber + (((int)p.Rotation == 180) ? "*" : ""));
		}
	}

	private static void CopiesTrimOrder(string dir, string card)
	{
		using XPdfForm form = XPdfForm.FromFile(card);
		List<PlacedPage> item = ImpositionEngine.Layout(form, 16, Cards((ImpositionSettings impositionSettings2) =>
		{
			impositionSettings2.Rows = 1;
			impositionSettings2.Columns = 2;
			impositionSettings2.LayoutCopiesX = 1;
			impositionSettings2.LayoutCopiesY = 3;
		}), 0).Pages;
		Check(item.Count == 6 && Enumerable.Count(item, (PlacedPage p) => p.PageNumber == 1) == 3, "the layout three times down the sheet: pages 1 and 2, three times each", item.Count);
		ImpositionSettings impositionSettings = Cards((ImpositionSettings x) =>
		{
			x.Duplex = true;
		});
		Check(string.Join(",", ImpositionEngine.SheetOrder(impositionSettings, 6)) == "0,1,2,3,4,5", "sheet order: front, back … as before");
		impositionSettings.SheetOrder = 2;
		Check(string.Join(",", ImpositionEngine.SheetOrder(impositionSettings, 6)) == "0,2,4,1,3,5", "all fronts, then all backs");
		impositionSettings.SheetOrder = 3;
		Check(string.Join(",", ImpositionEngine.SheetOrder(impositionSettings, 6)) == "0,2,4,5,3,1", "all fronts, then backs reversed");
		impositionSettings.SheetOrder = 1;
		Check(string.Join(",", ImpositionEngine.SheetOrder(impositionSettings, 4)) == "3,2,1,0", "reversed");
		impositionSettings.Duplex = false;
		Check(string.Join(",", ImpositionEngine.SheetOrder(impositionSettings, 3)) == "0,1,2", "one-sided work is always in order");
		ImpositionSettings s = Cards((ImpositionSettings x) =>
		{
			x.Duplex = true;
			x.Rows = 1;
			x.Columns = 1;
			x.SheetOrder = 2;
		});
		string outputPath = Path.Combine(dir, "order.pdf");
		int num = ImpositionEngine.Impose(form, 16, outputPath, s);
		Check(num == 16, "16 sides exported", num);
	}

	private static void UnitsAndPresets()
	{
		Check(Math.Abs(Units.ToMm(72.0, LengthUnit.Point) - 25.4) < 1E-09 && Math.Abs(Units.FromMm(25.4, LengthUnit.Point) - 72.0) < 1E-09 && Units.Suffix(LengthUnit.Point) == "pt", "points: 72 pt = 25.4 mm");
		ImpositionSettings impositionSettings = PresetRunner.ToSettings(JsonSerializer.Deserialize<Preset>(JsonSerializer.Serialize(new Preset
		{
			Unit = 0,
			Rows = 2.0,
			Columns = 2.0,
			Gap = 3.0,
			GapY = 7.0,
			GapList = "3 6",
			Placement = 1,
			BlockTurn = 90,
			TrimBox = true,
			CutFlow = "WRD",
			FlipRule = "0 1",
			ShuffleRule = "2 1",
			LayoutCopiesX = 2,
			SheetOrder = 3,
			BookletUp = 8,
			PerfectBound = true,
			SheetsPerSignature = 3,
			BookletPrintAs = 1,
			RightToLeft = true,
			CreepMode = 2,
			CreepTotalMm = 0.6,
			SideMargins = true,
			MarginLeft = 12.0
		})), "x.pdf");
		Check(impositionSettings.GapYMm == 7.0 && impositionSettings.GapList == "3 6" && impositionSettings.Placement == 1 && impositionSettings.BlockTurn == 90 && impositionSettings.TrimBox && impositionSettings.CutFlow == "WRD" && impositionSettings.FlipRule == "0 1" && impositionSettings.ShuffleRule == "2 1" && impositionSettings.LayoutCopiesX == 2 && impositionSettings.SheetOrder == 3, "a preset carries every layout option to the right-click runner");
		Check(impositionSettings.BookletUp == 8 && impositionSettings.PerfectBound && impositionSettings.SheetsPerSignature == 3 && impositionSettings.BookletPrintAs == 1 && impositionSettings.RightToLeft && impositionSettings.CreepMode == 2 && Math.Abs(impositionSettings.CreepTotalMm - 0.6) < 1E-09 && impositionSettings.SideMargins && impositionSettings.MarginLeftMm == 12.0, "… and every booklet option");
		ImpositionSettings impositionSettings2 = PresetRunner.ToSettings(JsonSerializer.Deserialize<Preset>("{\"Name\":\"old\",\"Rows\":2,\"Columns\":3,\"Gap\":4}"), "x.pdf");
		Check(double.IsNaN(impositionSettings2.GapYMm) && impositionSettings2.BookletUp == 2 && impositionSettings2.CutFlow == "DRW" && impositionSettings2.Placement == 0 && impositionSettings2.LayoutCopiesX == 1 && impositionSettings2.EvenSignatures && impositionSettings2.CollatingMarks, "a preset from before 8.4 opens with the defaults that draw the 8.3 sheet");
		Check(impositionSettings2.UsageTags() == "", "an 8.3-style job adds nothing to the export line", impositionSettings2.UsageTags());
		Check(impositionSettings.UsageTags() == " · layout+", "a moved layout option shows as layout+", impositionSettings.UsageTags());
		ImpositionSettings impositionSettings3 = new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch,
			BookletUp = 8,
			PerfectBound = true,
			BookletPrintAs = 1
		};
		Check(impositionSettings3.UsageTags() == " · booklet:8pb-turn", "a Booklet 2.0 job shows as booklet:8pb-turn", impositionSettings3.UsageTags());
		Check(new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch
		}.UsageTags() == "", "the plain 2-up saddle book adds nothing");
	}
}
