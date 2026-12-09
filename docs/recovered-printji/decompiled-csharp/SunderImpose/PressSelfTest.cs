using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace SunderImpose;

internal static class PressSelfTest
{
	public static int Run()
	{
		//IL_1772: Unknown result type (might be due to invalid IL or missing references)
		int fails = 0;
		try
		{
			Console.OutputEncoding = Encoding.UTF8;
		}
		catch
		{
		}
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "press_test_" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		PromptWindow.Headless = true;
		try
		{
			if (!PressEngine.Available)
			{
				Console.WriteLine("SKIP  the print engine is not installed on this PC — Press Check cannot be tested here");
				Console.WriteLine("ALL PRESS CHECKS PASSED (engine checks skipped)");
				return 0;
			}
			double num = 2.834645669291339;
			string text2 = Path.Combine(text, "customer_rgb.pdf");
			string path = PlateSelfTest.Photo(Path.Combine(text, "photo.jpg"), 900, 600);
			using (PdfDocument pdfDocument = new PdfDocument())
			{
				PdfPage pdfPage = pdfDocument.AddPage();
				pdfPage.Width = XUnit.FromMillimeter(148.0);
				pdfPage.Height = XUnit.FromMillimeter(210.0);
				using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(255, 244, 214)), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(230, 30, 40)), 20.0 * num, 20.0 * num, 40.0 * num, 30.0 * num);
				xGraphics.DrawRectangle(XBrushes.Black, 80.0 * num, 20.0 * num, 40.0 * num, 30.0 * num);
				xGraphics.DrawString("Black text in RGB", new XFont("Arial", 14.0, XFontStyleEx.Regular), XBrushes.Black, 20.0 * num, 70.0 * num);
				using XImage image = XImage.FromFile(path);
				xGraphics.DrawImage(image, 20.0 * num, 90.0 * num, 90.0 * num, 60.0 * num);
				pdfDocument.Save(text2);
			}
			PressEngine.ScanResult scanResult = PressEngine.Scan(text2);
			Check(scanResult?.Ok ?? false, "scan: the file is read");
			if (scanResult == null)
			{
				throw new Exception("no scan");
			}
			Check(scanResult.Sum((PressEngine.PageFacts p) => p.RgbOps) >= 3, "…RGB colours are found", scanResult.Sum((PressEngine.PageFacts p) => p.RgbOps));
			Check(scanResult.Sum((PressEngine.PageFacts p) => p.RgbBlackText) >= 1, "…black text in RGB is found");
			Check(scanResult.Sum((PressEngine.PageFacts p) => p.RgbImages) == 1, "…the RGB picture is found", scanResult.Sum((PressEngine.PageFacts p) => p.RgbImages));
			Check(scanResult.Sum((PressEngine.PageFacts p) => p.RgbGroups) == 1, "…and the page that blends its transparency in RGB");
			int ok;
			if (scanResult.Pages.Count == 1)
			{
				double[] cov = scanResult.Pages[0].Cov;
				if (cov != null && cov.Length == 4)
				{
					ok = ((scanResult.Pages[0].TacMax > 100.0) ? 1 : 0);
					goto IL_041b;
				}
			}
			ok = 0;
			goto IL_041b;
			IL_0802:
			int ok2;
			Preflight.Result result;
			Check((byte)ok2 != 0, "…and the old page is the trim box", result?.Pages.FirstOrDefault()?.BleedMm);
			string text3 = Path.Combine(text, "customer_press.pdf");
			string text4;
			PressEngine.FixResult fixResult = PressEngine.Fix(text4, text3, cmyk: true, kBlack: true, richText: true);
			Check(fixResult.Ok && File.Exists(text3), "fix: a press-ready copy is written", fixResult.Error);
			Check(fixResult.Did("rgb_ops") >= 3 && fixResult.Did("rgb_images") == 1, "…colours and the picture converted", fixResult.Summary());
			Check(fixResult.Left.Values.Sum() == 0, "…nothing RGB left", string.Join(",", from kv in fixResult.Left
				where kv.Value > 0
				select kv.Key));
			Check(fixResult.Look.Count == 0, "…and no page changed its look beyond the colours", fixResult.Look.Count);
			int ok3;
			if (new FileInfo(text2).Length > 0)
			{
				FileProps fileProps = FileProps.Of(text2);
				ok3 = (((object)fileProps != null && fileProps.Pages == 1) ? 1 : 0);
			}
			else
			{
				ok3 = 0;
			}
			Check((byte)ok3 != 0, "…the customer's own file untouched");
			PressEngine.Ink ink = PressEngine.Seps(text3, 0, 72.0);
			if (ink == null)
			{
				throw new Exception("no separations after the fix");
			}
			(int, int, int, int) tuple = At(ink.Seps, 103.0, 38.0, 154.0, 216.0);
			Check(tuple.Item1 == 0 && tuple.Item2 == 0 && tuple.Item3 == 0 && tuple.Item4 >= 250, "the plates after: the black block is on K alone, solid", tuple);
			(int, int, int, int) tuple2 = At(ink.Seps, 43.0, 38.0, 154.0, 216.0);
			Check(tuple2.Item2 > 200 && tuple2.Item3 > 180 && tuple2.Item1 < 30 && tuple2.Item4 < 30, "…the red is magenta + yellow, no cyan, no black", tuple2);
			int num2 = 0;
			int num3 = 0;
			PlateInk.Separations seps = ink.Seps;
			int num4 = (int)(35.0 / 108.0 * (double)seps.Height);
			int num5 = (int)(77.0 / 216.0 * (double)seps.Height);
			int num6 = (int)(23.0 / 154.0 * (double)seps.Width);
			int num7 = (int)(465.0 / 1023.0 * (double)seps.Width);
			for (int num8 = num4; num8 < num5; num8++)
			{
				for (int num9 = num6; num9 < num7; num9++)
				{
					int num10 = num8 * seps.Width + num9;
					if (seps.Ink[3][num10] > num2)
					{
						num2 = seps.Ink[3][num10];
						num3 = Math.Max(seps.Ink[0][num10], seps.Ink[1][num10]);
					}
				}
			}
			Check(num2 > 120 && num3 < 12, "…the text is black ink with no cyan or magenta under it", num2 + "/" + num3);
			PressEngine.ScanResult scanResult2 = PressEngine.Scan(text3);
			Check(scanResult2 != null && scanResult2.Ok && !scanResult2.AnyRgb && !scanResult2.AnyRich, "…and a second scan finds nothing to convert");
			using (SKBitmap bmp = PdfRaster.Page(text4, 0, 36.0))
			{
				using SKBitmap bmp2 = PdfRaster.Page(text3, 0, 36.0);
				double num11 = Mean(bmp, 0.25, 0.52, 0.65, 0.66);
				double num12 = Mean(bmp2, 0.25, 0.52, 0.65, 0.66);
				Check(Math.Abs(num11 - num12) < 30.0 && num12 > 110.0, "…the photo looks the same in the PDF viewer (not inverted)", $"{num11:0} → {num12:0}");
			}
			(int, int, int, int) tuple3 = At(ink.Seps, 60.0, 140.0, 154.0, 216.0);
			Check(tuple3.Item1 <= 3 && tuple3.Item2 <= 3 && tuple3.Item3 <= 3 && tuple3.Item4 > 40 && tuple3.Item4 < 200, "…and its grey is K alone on the plates", tuple3);
			string text5 = Path.Combine(text, "rich.pdf");
			using (PdfDocument pdfDocument2 = new PdfDocument())
			{
				pdfDocument2.Options.ColorMode = PdfColorMode.Cmyk;
				PdfPage pdfPage2 = pdfDocument2.AddPage();
				pdfPage2.Width = XUnit.FromMillimeter(148.0);
				pdfPage2.Height = XUnit.FromMillimeter(210.0);
				using XGraphics xGraphics2 = XGraphics.FromPdfPage(pdfPage2);
				XSolidBrush brush = new XSolidBrush(XColor.FromCmyk(0.75, 0.68, 0.67, 0.9));
				xGraphics2.DrawString("Four-colour black text", new XFont("Arial", 14.0, XFontStyleEx.Regular), brush, 20.0 * num, 30.0 * num);
				xGraphics2.DrawRectangle(brush, 20.0 * num, 40.0 * num, 60.0 * num, 40.0 * num);
				xGraphics2.DrawRectangle(brush, 20.0 * num, 90.0 * num, 80.0 * num, 0.4 * num);
				xGraphics2.DrawRectangle(new XSolidBrush(XColor.FromCmyk(1.0, 1.0, 1.0, 0.0)), 20.0 * num, 100.0 * num, 4.0 * num, 4.0 * num);
				xGraphics2.DrawRectangle(new XSolidBrush(XColor.FromCmyk(1.0, 1.0, 1.0, 1.0)), 30.0 * num, 100.0 * num, 4.0 * num, 4.0 * num);
				xGraphics2.DrawRectangle(new XSolidBrush(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0)), 40.0 * num, 100.0 * num, 4.0 * num, 4.0 * num);
				pdfDocument2.Save(text5);
			}
			PressEngine.ScanResult scanResult3 = PressEngine.Scan(text5);
			Check(scanResult3 != null && scanResult3.Ok && !scanResult3.AnyRgb && scanResult3.Sum((PressEngine.PageFacts p) => p.RichText) >= 1 && scanResult3.Sum((PressEngine.PageFacts p) => p.RichFine) >= 1, "a CMYK file: four-colour black text and a fine rule are found, nothing RGB", (scanResult3 == null) ? "" : (scanResult3.Sum((PressEngine.PageFacts p) => p.RichText) + "/" + scanResult3.Sum((PressEngine.PageFacts p) => p.RichFine) + " rgb " + scanResult3.AnyRgb));
			string text6 = Path.Combine(text, "rich_press.pdf");
			PressEngine.FixResult fixResult2 = PressEngine.Fix(text5, text6, cmyk: false, kBlack: false, richText: true);
			PressEngine.Ink ink2 = (fixResult2.Ok ? PressEngine.Seps(text6, 0, 144.0) : null);
			Check(fixResult2.Ok && ink2 != null, "…fixed", fixResult2.Error);
			if (ink2 != null)
			{
				(int, int, int, int) tuple4 = At(ink2.Seps, 50.0, 60.0, 148.0, 210.0);
				Check(tuple4.Item1 > 150 && tuple4.Item2 > 150 && tuple4.Item4 > 200, "…the big solid keeps its rich black", tuple4);
				(int, int, int, int) tuple5 = At(ink2.Seps, 60.0, 90.2, 148.0, 210.0);
				Check(tuple5.Item1 == 0 && tuple5.Item2 == 0 && tuple5.Item3 == 0 && tuple5.Item4 > 100, "…the hairline is on K alone", tuple5);
				(int, int, int, int) tuple6 = At(ink2.Seps, 22.0, 102.0, 148.0, 210.0);
				Check(tuple6.Item1 > 240 && tuple6.Item2 > 240 && tuple6.Item3 > 240 && tuple6.Item4 == 0, "…the CMY patch is left as it was", tuple6);
				(int, int, int, int) tuple7 = At(ink2.Seps, 32.0, 102.0, 148.0, 210.0);
				Check(tuple7.Item1 > 240 && tuple7.Item2 > 240 && tuple7.Item3 > 240 && tuple7.Item4 > 240, "…the registration colour stays on every plate", tuple7);
				int num13 = 0;
				int num14 = 0;
				PlateInk.Separations seps2 = ink2.Seps;
				for (int num15 = (int)(5.0 / 42.0 * (double)seps2.Height); num15 < (int)(31.0 / 210.0 * (double)seps2.Height); num15++)
				{
					for (int num16 = (int)(0.13513513513513514 * (double)seps2.Width); num16 < (int)(0.5405405405405406 * (double)seps2.Width); num16++)
					{
						int num17 = num15 * seps2.Width + num16;
						if (seps2.Ink[3][num17] > num13)
						{
							num13 = seps2.Ink[3][num17];
							num14 = Math.Max(seps2.Ink[0][num17], Math.Max(seps2.Ink[1][num17], seps2.Ink[2][num17]));
						}
					}
				}
				Check(num13 > 200 && num14 == 0, "…the text is on K alone", num13 + "/" + num14);
			}
			string text7 = Path.Combine(text, "ok.pdf");
			using (PdfDocument pdfDocument3 = new PdfDocument())
			{
				pdfDocument3.Options.ColorMode = PdfColorMode.Cmyk;
				PdfPage pdfPage3 = pdfDocument3.AddPage();
				pdfPage3.Width = XUnit.FromMillimeter(100.0);
				pdfPage3.Height = XUnit.FromMillimeter(100.0);
				using XGraphics xGraphics3 = XGraphics.FromPdfPage(pdfPage3);
				xGraphics3.DrawString("K-only text", new XFont("Arial", 12.0, XFontStyleEx.Regular), new XSolidBrush(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0)), 20.0 * num, 30.0 * num);
				xGraphics3.DrawRectangle(new XSolidBrush(XColor.FromCmyk(1.0, 0.0, 0.0, 0.0)), 20.0 * num, 40.0 * num, 30.0 * num, 30.0 * num);
				pdfDocument3.Save(text7);
			}
			PressCheck.Report report = PressCheck.Analyse(text7, 300.0);
			Check(report.Read && report.Findings.All((PressCheck.Finding f) => f.Fix.Length == 0), "a press-ready file: nothing to fix", string.Join(" | ", report.Findings.Select((PressCheck.Finding f) => f.What)));
			PressEngine.Ink ink3 = PressEngine.Seps(text7, 0, 72.0);
			Check(ink3 != null && ink3.Seps.Coverage[1] < 0.001 && ink3.Seps.Coverage[2] < 0.001 && ink3.Seps.Coverage[0] > 0.05, "…a solid cyan is cyan and nothing else on the plates", (ink3 == null) ? "" : PlateInk.CoverageText(ink3.Seps));
			BitmapSource bitmapSource = PressCheck.Picture(ink.Seps, PressCheck.View.Black, 300.0);
			Check(bitmapSource.PixelWidth == ink.Seps.Width && bitmapSource.PixelHeight == ink.Seps.Height, "the plate pictures are the size of the separations");
			PressEngine.Ink ink4;
			BitmapSource bitmapSource2 = PressCheck.Picture(ink4.Seps, PressCheck.View.Heavy, 200.0);
			byte[] array = new byte[4];
			bitmapSource2.CopyPixels(new Int32Rect((int)(0.6756756756756757 * (double)ink4.Seps.Width), (int)(1.0 / 6.0 * (double)ink4.Seps.Height), 1, 1), array, 4, 0);
			Check(array[2] > 200 && array[0] < 80, "…and heavy ink shows red where the four inks pile up", array[2] + "," + array[1] + "," + array[0]);
			goto end_IL_004b;
			IL_041b:
			Check((byte)ok != 0, "…with the ink of the page measured", scanResult.Pages.Count);
			Check(scanResult.Profile.Length > 0, "…against a press profile", scanResult.Profile);
			PressCheck.Report report2 = PressCheck.Analyse(text2, 300.0);
			Check(report2.Read && report2.Stop >= 2, "the verdict: things to fix", report2.Verdict);
			Check(report2.Findings.Any((PressCheck.Finding f) => f.Fix == "k") && report2.Findings.Any((PressCheck.Finding f) => f.Fix == "cmyk"), "…the black and the RGB each name their fix");
			Check(report2.NoBleed && report2.Findings.Any((PressCheck.Finding f) => f.Fix == "bleed"), "…and the ink at the cut asks for bleed");
			ink4 = PressEngine.Seps(text2, 0, 72.0);
			Check(ink4?.Seps.Exact ?? false, "the plates of the page come from the engine");
			if (ink4 == null)
			{
				throw new Exception("no separations");
			}
			(int, int, int, int) tuple8 = At(ink4.Seps, 100.0, 35.0, 148.0, 210.0);
			Check(tuple8.Item1 > 120 && tuple8.Item2 > 120 && tuple8.Item3 > 120 && tuple8.Item4 > 150, "…an RGB black block sits on all four plates, as the RIP will make it", tuple8);
			text4 = Path.Combine(text, "bled.pdf");
			(bool, string) tuple9 = PressEngine.Bleed(text2, text4, 3.0);
			FileProps fileProps2 = FileProps.Of(text4);
			Check(tuple9.Item1 && (object)fileProps2 != null && fileProps2.Pages == 1 && (double)Math.Abs(fileProps2.PageWmm - 154) < 0.6 && (double)Math.Abs(fileProps2.PageHmm - 216) < 0.6, "bleed: 3 mm round the page", fileProps2?.PageWmm + "x" + fileProps2?.PageHmm + " " + tuple9.Item2);
			PressEngine.Ink ink5 = PressEngine.Seps(text4, 0, 72.0);
			(int, int, int, int) tuple10 = ((ink5 == null) ? default((int, int, int, int)) : At(ink5.Seps, 1.0, 100.0, 154.0, 216.0));
			Check(ink5 != null && tuple10.Item3 > 20, "…the cream runs on into the bleed (mirrored)", tuple10);
			result = Preflight.Analyse(text4);
			if (result != null)
			{
				List<Preflight.PageInfo> pages = result.Pages;
				if (pages != null && pages.Count == 1 && result.Pages[0].HasTrim)
				{
					ok2 = ((Math.Abs(result.Pages[0].BleedMm - 3.0) < 0.3) ? 1 : 0);
					goto IL_0802;
				}
			}
			ok2 = 0;
			goto IL_0802;
			end_IL_004b:;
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
		Console.WriteLine((fails == 0) ? "ALL PRESS CHECKS PASSED" : $"{fails} PRESS CHECK(S) FAILED");
		return (fails != 0) ? 1 : 0;
		static (int C, int M, int Y, int K) At(PlateInk.Separations s, double xmm, double ymm, double wmm, double hmm)
		{
			int num18 = Math.Clamp((int)(xmm / wmm * (double)s.Width), 0, s.Width - 1);
			int num19 = Math.Clamp((int)(ymm / hmm * (double)s.Height), 0, s.Height - 1) * s.Width + num18;
			return (C: s.Ink[0][num19], M: s.Ink[1][num19], Y: s.Ink[2][num19], K: s.Ink[3][num19]);
		}
		void Check(bool flag, string what, object? d = null)
		{
			Console.WriteLine((flag ? "PASS  " : "FAIL  ") + what + ((flag || d == null) ? "" : ("   [" + d?.ToString() + "]")));
			if (!flag)
			{
				fails++;
			}
		}
		static double Mean(SKBitmap sKBitmap, double fx0, double fy0, double fx1, double fy1)
		{
			double num18 = 0.0;
			int num19 = 0;
			for (int i = (int)(fy0 * (double)sKBitmap.Height); i < (int)(fy1 * (double)sKBitmap.Height); i++)
			{
				for (int j = (int)(fx0 * (double)sKBitmap.Width); j < (int)(fx1 * (double)sKBitmap.Width); j++)
				{
					SKColor pixel = sKBitmap.GetPixel(j, i);
					num18 += (double)(pixel.Red + pixel.Green + pixel.Blue) / 3.0;
					num19++;
				}
			}
			if (num19 != 0)
			{
				return num18 / (double)num19;
			}
			return 0.0;
		}
	}
}
