using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SkiaSharp;

namespace SunderImpose;

internal static class PlateSelfTest
{
	public static int Run()
	{
		int fails = 0;
		try
		{
			Console.OutputEncoding = Encoding.UTF8;
		}
		catch
		{
		}
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "plate_test_" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		PromptWindow.Headless = true;
		try
		{
			string path = CardPdf(Path.Combine(text, "card.pdf"));
			string path2 = Photo(Path.Combine(text, "label.jpg"), 1200, 800);
			PlateDesign plateDesign = PlateDesign.Load(path);
			Check(Math.Abs(plateDesign.TrimWmm - 210.0) < 0.5 && Math.Abs(plateDesign.TrimHmm - 297.0) < 0.5, "a PDF job: the page is the trim", plateDesign.TrimWmm + "x" + plateDesign.TrimHmm);
			PlateDesign plateDesign2 = PlateDesign.Load(path2);
			Check(plateDesign2.Front.IsImage && Math.Abs(plateDesign2.TrimWmm - 101.6) < 0.5, "a picture job: its size from its DPI", plateDesign2.TrimWmm);
			plateDesign.TrimWmm = 90.0;
			plateDesign.TrimHmm = 55.0;
			plateDesign.BleedMm = 3.0;
			plateDesign.Qty = 6;
			plateDesign2.TrimWmm = 100.0;
			plateDesign2.TrimHmm = 70.0;
			plateDesign2.Qty = 4;
			plateDesign2.Back = GangDesign.Load(path);
			Check(Math.Abs(plateDesign.PieceWmm - 96.0) < 0.01 && Math.Abs(plateDesign.PieceHmm - 61.0) < 0.01, "the footprint is trim + bleed on every side");
			PlateDesign[] designs = new PlateDesign[2] { plateDesign, plateDesign2 };
			double num = 740.0;
			double H = 530.0;
			double grip = 10.0;
			PlateResult plateResult = PlateLayout.Compute(designs, num, H, grip, 3.0, 3.0, PlateScheme.Single, autoFill: false, allowRotate: true, backRotated: false);
			Check(plateResult.Pieces == 10 && plateResult.Front.All((PlatePiece p) => !p.IsBack), "single: 6 cards + 4 labels, no backs", plateResult.Pieces);
			Check(plateResult.Front.All((PlatePiece p) => p.Y + p.H <= Units.MmToPt(H - grip) + 0.01), "…nothing in the gripper band");
			Check(plateResult.Front.All((PlatePiece p) => p.X >= Units.MmToPt(3.0) - 0.01 && p.Y >= Units.MmToPt(3.0) - 0.01), "…and inside the plate margin");
			PlateResult sw = PlateLayout.Compute(designs, num, H, grip, 3.0, 3.0, PlateScheme.Sheetwise, autoFill: false, allowRotate: true, backRotated: false);
			Check(sw.Front.Count == 10 && sw.BackPlate.Count == 10 && !sw.OnePlate, "sheetwise: a back plate with every piece");
			PlatePiece platePiece = sw.Front[0];
			PlatePiece platePiece2 = sw.BackPlate[0];
			Check(Math.Abs(platePiece2.X - (sw.SheetWpt - platePiece.X - platePiece.W)) < 0.01 && Math.Abs(platePiece2.Y - platePiece.Y) < 0.01, "…backs mirrored across the vertical centre, same height from the gripper");
			PlateResult plateResult2 = PlateLayout.Compute(designs, num, H, grip, 3.0, 3.0, PlateScheme.WorkAndTurn, autoFill: false, allowRotate: true, backRotated: false);
			Check(Enumerable.Count(plateResult2.Front, (PlatePiece p) => !p.IsBack) == 10 && Enumerable.Count(plateResult2.Front, (PlatePiece p) => p.IsBack) == 10 && plateResult2.OnePlate, "work & turn: fronts and backs on ONE plate");
			Check(plateResult2.Front.Where((PlatePiece p) => !p.IsBack).All((PlatePiece p) => p.X + p.W <= sw.SheetWpt / 2.0 + 0.01), "…fronts on the lay half");
			PlatePiece wf = plateResult2.Front.First((PlatePiece p) => !p.IsBack);
			PlatePiece platePiece3 = plateResult2.Front.First((PlatePiece p) => p.IsBack && p.Design == wf.Design);
			Check(Math.Abs(platePiece3.X - (plateResult2.SheetWpt - wf.X - wf.W)) < 0.01 && Math.Abs(platePiece3.Y - wf.Y) < 0.01, "…each back mirrored across the vertical axis");
			PlateResult tu = PlateLayout.Compute(designs, num, H, grip, 3.0, 3.0, PlateScheme.WorkAndTumble, autoFill: false, allowRotate: true, backRotated: true);
			Check(Enumerable.Count(tu.Front, (PlatePiece p) => p.IsBack) == 10, "work & tumble: backs on the same plate");
			Check(tu.Front.Where((PlatePiece p) => !p.IsBack).All((PlatePiece p) => p.Y >= tu.SheetHpt / 2.0 - 0.01), "…fronts by the gripper (the lower half)");
			PlatePiece tf = tu.Front.First((PlatePiece p) => !p.IsBack);
			PlatePiece platePiece4 = tu.Front.First((PlatePiece p) => p.IsBack && p.Design == tf.Design);
			Check(Math.Abs(platePiece4.X - tf.X) < 0.01 && Math.Abs(platePiece4.Y - (tu.SheetHpt - tf.Y - tf.H)) < 0.01, "…each back mirrored across the horizontal axis, same side-lay distance");
			int rotation = platePiece4.Rotation;
			int rotation2 = tf.Rotation;
			int rotation3 = tf.Rotation;
			bool flag = ((rotation3 == 90 || rotation3 == 270) ? true : false);
			Check(rotation == (rotation2 + ((!flag) ? 180 : 0)) % 360, "…and turned 180° so the piece reads like a page");
			Check(HeadsMeet(sw.Front, sw.BackPlate, tumble: false) && HeadsMeet(plateResult2.Front.Where((PlatePiece p) => !p.IsBack), plateResult2.Front.Where((PlatePiece p) => p.IsBack), tumble: false), "turned side to side: every back reads the same way up as its front, upright or on its side");
			Check(HeadsMeet(tu.Front.Where((PlatePiece p) => !p.IsBack), tu.Front.Where((PlatePiece p) => p.IsBack), tumble: true), "tumbled: the same, for upright pieces and pieces on their side");
			PlateTurn turn = plateDesign.Turn;
			plateDesign.Turn = PlateTurn.Turned;
			PlateResult plateResult3 = PlateLayout.Compute(new PlateDesign[1] { plateDesign }, num, H, grip, 3.0, 3.0, PlateScheme.Sheetwise, autoFill: false, allowRotate: true, backRotated: false);
			PlateResult plateResult4 = PlateLayout.Compute(new PlateDesign[1] { plateDesign }, num, H, grip, 3.0, 3.0, PlateScheme.WorkAndTumble, autoFill: false, allowRotate: true, backRotated: true);
			plateDesign.Turn = turn;
			Check(plateResult3.Front.Count > 0 && plateResult3.Front.All((PlatePiece p) =>
			{
				int rotation4 = p.Rotation;
				return (rotation4 == 90 || rotation4 == 270) ? true : false;
			}) && HeadsMeet(plateResult3.Front, plateResult3.BackPlate, tumble: false), "a piece laid on its side, sheetwise: its back is turned the half turn that makes it read with the front");
			Check(plateResult4.Front.Any((PlatePiece p) => p.IsBack) && HeadsMeet(plateResult4.Front.Where((PlatePiece p) => !p.IsBack), plateResult4.Front.Where((PlatePiece p) => p.IsBack), tumble: true), "a piece laid on its side, work & tumble: its back needs no half turn, and gets none");
			plateDesign.Turn = PlateTurn.Upright;
			Check(PlateLayout.Compute(new PlateDesign[1] { plateDesign }, 200.0, 300.0, grip, 3.0, 3.0, PlateScheme.Single, autoFill: false, allowRotate: true, backRotated: false).Front.All((PlatePiece p) => p.Rotation == 0), "pinned upright: no piece turns");
			plateDesign.Turn = PlateTurn.Turned;
			Check(PlateLayout.Compute(new PlateDesign[1] { plateDesign }, 200.0, 300.0, grip, 3.0, 3.0, PlateScheme.Single, autoFill: false, allowRotate: true, backRotated: false).Front.All((PlatePiece p) => p.Rotation == 90 && Math.Abs(p.W - Units.MmToPt(61.0)) < 0.01), "pinned turned: every piece on its side");
			plateDesign.Turn = PlateTurn.Auto;
			plateDesign.Qty = 500;
			PlateResult plateResult5 = PlateLayout.Compute(new PlateDesign[1] { plateDesign }, 300.0, 200.0, grip, 3.0, 3.0, PlateScheme.Single, autoFill: false, allowRotate: true, backRotated: false);
			Check(plateResult5.Overflow[0] > 0 && plateResult5.Pieces + plateResult5.Overflow[0] == 500, "pieces that do not fit are reported", plateResult5.Pieces + "+" + plateResult5.Overflow[0]);
			plateDesign.Qty = 6;
			PlateResult plateResult6 = PlateLayout.Compute(new PlateDesign[1]
			{
				new PlateDesign
				{
					Front = plateDesign.Front,
					TrimWmm = 90.0,
					TrimHmm = 55.0,
					BleedMm = 3.0,
					Qty = 3000
				}
			}, num, H, grip, 3.0, 3.0, PlateScheme.Single, autoFill: true, allowRotate: true, backRotated: false);
			Check(plateResult6.Pieces > 20 && plateResult6.RunLength >= 1 && plateResult6.Pieces * plateResult6.RunLength >= 3000, "auto: the plate fills and the run covers the total", plateResult6.Pieces + " × " + plateResult6.RunLength);
			plateDesign.MirrorEdges = true;
			PlateMarks marks = new PlateMarks
			{
				Job = "Sharma cards + labels"
			};
			string text2 = Path.Combine(text, "plate.pdf");
			int num2 = PlateRender.Export(designs, sw, marks, text2);
			FileProps fileProps = FileProps.Of(text2);
			Check(num2 == 2 && (object)fileProps != null && fileProps.Pages == 2 && Math.Abs((double)fileProps.PageWmm - num) <= 1.0 && Math.Abs((double)fileProps.PageHmm - H) <= 1.0, "sheetwise export: two pages at sheet size", fileProps?.Pages + " " + fileProps?.PageWmm + "x" + fileProps?.PageHmm);
			string text3 = Path.Combine(text, "preview.pdf");
			PlateRender.BuildPreview(designs, plateResult2, marks, text3);
			Check(File.Exists(text3) && new FileInfo(text3).Length > 1000, "the preview draws (work & turn, lot-pit axis)");
			using (SKBitmap bmp = PdfRaster.Page(text2, 0, 30.0))
			{
				Check(PageColour.IsColour(bmp), "…the plate has the work on it");
			}
			PlateInk.Separations front = PlateInk.Analyse(text2, 0);
			Check(front.Width > 100 && front.Height > 100 && front.Ink.All((byte[] k) => k.Length == front.Width * front.Height), "ink: four separations at the CIP3 grid", front.Width + "x" + front.Height);
			Check(front.Coverage[3] > 0.0002 && front.Coverage.Sum() > 0.02, "…there is ink on the plate, the marks' black among it", PlateInk.CoverageText(front) + " K " + front.Coverage[3].ToString("0.0000"));
			string text4 = Path.Combine(text, "ink.pdf");
			using (PdfDocument pdfDocument = new PdfDocument())
			{
				pdfDocument.Options.ColorMode = PdfColorMode.Cmyk;
				PdfPage pdfPage = pdfDocument.AddPage();
				pdfPage.Width = XUnit.FromMillimeter(200.0);
				pdfPage.Height = XUnit.FromMillimeter(100.0);
				using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromCmyk(1.0, 0.0, 0.0, 0.0)), 0.0, 0.0, pdfPage.Width.Point / 2.0, pdfPage.Height.Point);
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0)), pdfPage.Width.Point * 0.6, 0.0, pdfPage.Width.Point * 0.1, pdfPage.Height.Point);
				pdfDocument.Save(text4);
			}
			PlateInk.Separations separations = PlateInk.Estimate(text4, 0);
			Check(separations.Coverage[0] > 0.4 && separations.Coverage[2] < 0.05 && separations.Coverage[3] > 0.08 && separations.Coverage[3] < 0.2 && !separations.Exact, "without the engine: half cyan + a tenth black is estimated as C ~50 %, K ~10 %", PlateInk.CoverageText(separations));
			PlateInk.Separations separations2 = PlateInk.Analyse(text4, 0);
			Check(separations2.Ink[3][separations2.Width * (separations2.Height / 2) + (int)((double)separations2.Width * 0.65)] > 240 && separations2.Ink[0][separations2.Width * (separations2.Height / 2) + separations2.Width / 4] > 200, "the right pixels carry the ink (255 = solid)");
			if (PressEngine.Available)
			{
				Check(separations2.Exact && Math.Abs(separations2.Coverage[0] - 0.5) < 0.01 && separations2.Coverage[1] < 0.001 && separations2.Coverage[2] < 0.001 && Math.Abs(separations2.Coverage[3] - 0.1) < 0.01, "with the engine: exactly C 50 %, M 0, Y 0, K 10 %", PlateInk.CoverageText(separations2));
				PlateDesign plateDesign3 = PlateDesign.Load(text4);
				plateDesign3.Qty = 2;
				PlateResult r = PlateLayout.Compute(new PlateDesign[1] { plateDesign3 }, num, H, grip, 3.0, 3.0, PlateScheme.Single, autoFill: false, allowRotate: true, backRotated: false);
				string text5 = Path.Combine(text, "plate_cmyk.pdf");
				PlateRender.Export(new PlateDesign[1] { plateDesign3 }, r, marks, text5);
				PressEngine.ScanResult scanResult = PressEngine.Scan(text5);
				Check(scanResult != null && scanResult.Ok && !scanResult.AnyRgb, "the plate's own marks are CMYK and the page does not blend in RGB", (scanResult == null) ? "no scan" : (scanResult.Sum((PressEngine.PageFacts p) => p.RgbOps) + " rgb ops, " + scanResult.Sum((PressEngine.PageFacts p) => p.RgbGroups) + " rgb groups"));
				PlateInk.Separations separations3 = PlateInk.Analyse(text5, 0);
				Check(separations3.Coverage[1] > 0.0002 && separations3.Coverage[2] > 0.0002 && separations3.Coverage[1] < 0.02, "…the colour bar and the registration marks put a little magenta and yellow on their plates — the cyan work none", PlateInk.CoverageText(separations3));
				string dst = Path.Combine(text, "plate_press.pdf");
				PressEngine.FixResult fixResult = PressEngine.Fix(text2, dst, cmyk: true, kBlack: true, richText: true);
				Check(fixResult.Ok && fixResult.Left.Values.Sum() == 0 && fixResult.Look.Count == 0, "press colours on the plate: RGB jobs converted, nothing left, the look unchanged", fixResult.Ok ? fixResult.Summary() : fixResult.Error);
			}
			else
			{
				Console.WriteLine("SKIP  the print engine is not installed — true separations and press colours not tested here");
			}
			string path3 = Path.Combine(text, "plate.ppf");
			PlateInk.WritePpf(path3, "Sharma cards", sw.SheetWpt, sw.SheetHpt, front, PlateInk.Analyse(text2, 1), inverted: false);
			byte[] array = File.ReadAllBytes(path3);
			string text6 = Encoding.ASCII.GetString(array, 0, Math.Min(array.Length, 1200));
			Check(text6.StartsWith("%!PS-Adobe-3.0\n%%CIP3-File Version 2.1") && text6.Contains("CIP3BeginSheet") && text6.Contains("/CIP3AdmSheetLay /Left def") && text6.Contains("/CIP3TransferPlateCurveData [ 0 0 1 1 ] def"), "CIP3: the PPF header the presses' own producers write");
			string text7 = Encoding.Latin1.GetString(array);
			Check(text7.Split("CIP3BeginSeparation").Length - 1 == 8 && text7.Contains("CIP3BeginBack") && text7.Contains("%%CIP3EndOfFile"), "…front + back, four separations each, closed");
			Check(text7.Contains("/CIP3PreviewImageDataSize " + front.Ink[0].Length + " def"), "…with the exact data size declared");
			int startIndex = 0;
			int num3 = 0;
			bool flag2 = true;
			bool ok = true;
			while (true)
			{
				int num4 = text7.IndexOf("CIP3PreviewImage\n", startIndex, StringComparison.Ordinal);
				if (num4 < 0)
				{
					break;
				}
				int num5 = num4 + "CIP3PreviewImage\n".Length;
				int num6 = front.Ink[0].Length;
				if (num5 + num6 + 1 > array.Length || text7.Substring(num5 + num6, "\nCIP3EndSeparation".Length) != "\nCIP3EndSeparation")
				{
					flag2 = false;
				}
				if (num3 == 0)
				{
					for (int num7 = 0; num7 < num6; num7++)
					{
						if (array[num5 + num7] != (byte)(255 - front.Ink[0][num7]))
						{
							ok = false;
							break;
						}
					}
					if (array[num5] != byte.MaxValue)
					{
						ok = false;
					}
				}
				if (num3 == 3)
				{
					bool flag3 = false;
					for (int num8 = 0; num8 < num6; num8++)
					{
						if (array[num5 + num8] < 64)
						{
							flag3 = true;
							break;
						}
					}
					if (!flag3)
					{
						ok = false;
					}
				}
				num3++;
				startIndex = num5 + num6;
			}
			Check((num3 == 8) & flag2, "…every separation's bytes sit exactly between the keywords", num3);
			Check(ok, "…0 = full ink, 255 = none: the exact negative of the coverage, solid black present");
		}
		catch (Exception ex)
		{
			Check(ok: false, "self-test crashed", ex.ToString());
		}
		finally
		{
			if (Environment.GetEnvironmentVariable("SUNDER_SELFTEST_KEEP") == "1")
			{
				Console.WriteLine("kept " + text);
			}
			else
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch
				{
				}
			}
		}
		Console.WriteLine((fails == 0) ? "ALL PLATE CHECKS PASSED" : $"{fails} PLATE CHECK(S) FAILED");
		return (fails != 0) ? 1 : 0;
		void Check(bool flag4, string what, object? d = null)
		{
			Console.WriteLine((flag4 ? "PASS  " : "FAIL  ") + what + ((flag4 || d == null) ? "" : ("   [" + d?.ToString() + "]")));
			if (!flag4)
			{
				fails++;
			}
		}
		static bool HeadsMeet(IEnumerable<PlatePiece> fronts, IEnumerable<PlatePiece> backs, bool tumble)
		{
			return fronts.All((PlatePiece fp) => backs.Where((PlatePiece bp) => bp.Design == fp.Design).Any((PlatePiece bp) =>
			{
				int num9 = (bp.Rotation - fp.Rotation + 360) % 360;
				bool flag4 = tumble;
				int rotation4 = fp.Rotation;
				bool flag5 = ((rotation4 == 90 || rotation4 == 270) ? true : false);
				return num9 == ((flag4 != flag5) ? 180 : 0);
			}));
		}
	}

	private static string CardPdf(string path)
	{
		GlobalFontSettings.UseWindowsFontsUnderWindows = true;
		PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromMillimeter(210.0);
		pdfPage.Height = XUnit.FromMillimeter(297.0);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			XSolidBrush brush = new XSolidBrush(XColor.FromArgb(85, 85, 85));
			xGraphics.DrawString("Agreement — page 1", new XFont("Arial", 14.0, XFontStyleEx.Bold), brush, 60.0, 70.0);
			for (int i = 0; i < 28; i++)
			{
				xGraphics.DrawRectangle(brush, 60.0, 100 + i * 22, 300 + i * 37 % 180, 6.0);
			}
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(37, 99, 235)), 380.0, 60.0, 160.0, 90.0);
		}
		pdfDocument.Save(path);
		return path;
	}

	internal static string Photo(string path, int w, int h)
	{
		using SKBitmap sKBitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
		Random random = new Random(3);
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				byte b = (byte)(120 + random.Next(90));
				sKBitmap.SetPixel(j, i, (i < h / 4) ? new SKColor(220, (byte)(60 + random.Next(30)), 40) : new SKColor(b, b, b));
			}
		}
		using SKImage sKImage = SKImage.FromBitmap(sKBitmap);
		using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Jpeg, 90);
		using FileStream fileStream = File.Create(path);
		sKData.SaveTo(fileStream);
		fileStream.Dispose();
		byte[] array = File.ReadAllBytes(path);
		if (array.Length > 20 && array[2] == byte.MaxValue && array[3] == 224)
		{
			array[13] = 1;
			array[14] = 1;
			array[15] = 44;
			array[16] = 1;
			array[17] = 44;
			File.WriteAllBytes(path, array);
		}
		return path;
	}
}
