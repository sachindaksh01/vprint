using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace SunderImpose;

internal static class DieMarksSelfTest
{
	private sealed class Page : IDisposable
	{
		public SKBitmap Bmp;

		public double Wmm;

		public double Hmm;

		public void Dispose()
		{
			Bmp.Dispose();
		}

		private (int X, int Y) Px(double xMm, double yMm)
		{
			return (X: (int)Math.Round(xMm / 25.4 * 150.0), Y: (int)Math.Round(yMm / 25.4 * 150.0));
		}

		public int Ink(double xMm, double yMm)
		{
			(int X, int Y) tuple = Px(xMm, yMm);
			int item = tuple.X;
			int item2 = tuple.Y;
			item = Math.Clamp(item, 0, Bmp.Width - 1);
			item2 = Math.Clamp(item2, 0, Bmp.Height - 1);
			SKColor pixel = Bmp.GetPixel(item, item2);
			return 255 - (pixel.Red + pixel.Green + pixel.Blue) / 3;
		}

		public bool Black(double xMm, double yMm)
		{
			(int X, int Y) tuple = Px(xMm, yMm);
			int item = tuple.X;
			int item2 = tuple.Y;
			SKColor pixel = Bmp.GetPixel(Math.Clamp(item, 0, Bmp.Width - 1), Math.Clamp(item2, 0, Bmp.Height - 1));
			if (pixel.Red < 60 && pixel.Green < 60)
			{
				return pixel.Blue < 60;
			}
			return false;
		}

		public bool White(double xMm, double yMm)
		{
			return Ink(xMm, yMm) < 12;
		}
	}

	private static int _fails;

	private const int Dpi = 150;

	private static void Check(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_fails++;
		}
	}

	private static string Label(string dir, double wMm, double hMm, int pages, bool blue = false)
	{
		string text = Path.Combine(dir, $"label_{wMm}x{hMm}_{pages}{(blue ? "_b" : "")}.pdf");
		using PdfDocument pdfDocument = new PdfDocument();
		for (int i = 0; i < pages; i++)
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(wMm);
			pdfPage.Height = XUnit.FromMillimeter(hMm);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			xGraphics.DrawRectangle(new XSolidBrush((i == 0 && !blue) ? XColor.FromArgb(224, 58, 122) : XColor.FromArgb(42, 138, 224)), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
		}
		pdfDocument.Save(text);
		return text;
	}

	private static Page Render(string pdf, int page)
	{
		SKBitmap sKBitmap = Conversion.ToImage(File.ReadAllBytes(pdf), page, null, new RenderOptions(150));
		return new Page
		{
			Bmp = sKBitmap,
			Wmm = (double)sKBitmap.Width * 25.4 / 150.0,
			Hmm = (double)sKBitmap.Height * 25.4 / 150.0
		};
	}

	private static void CheckFront(Page pg, string label, double shiftXmm = 0.0, double shiftYmm = 0.0)
	{
		double wmm = pg.Wmm;
		double hmm = pg.Hmm;
		double num = 12.5;
		(double, double)[] array = new (double, double)[4]
		{
			(num, num),
			(wmm - num, num),
			(num, hmm - num),
			(wmm - num, hmm - num)
		};
		bool ok = true;
		bool ok2 = true;
		(double, double)[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			(double, double) tuple = array2[i];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			double num2 = item + shiftXmm;
			double num3 = item2 + shiftYmm;
			(double, double)[] array3 = new (double, double)[5]
			{
				(0.0, 0.0),
				(1.9, 0.0),
				(-1.9, 0.0),
				(0.0, 1.9),
				(0.0, -1.9)
			};
			for (int j = 0; j < array3.Length; j++)
			{
				var (num4, num5) = array3[j];
				if (!pg.Black(num2 + num4, num3 + num5))
				{
					ok = false;
				}
			}
			array3 = new (double, double)[4]
			{
				(3.4, 0.0),
				(0.0, 3.4),
				(0.0, -3.4),
				(-3.4, 0.0)
			};
			for (int j = 0; j < array3.Length; j++)
			{
				var (num6, num7) = array3[j];
				if (!pg.White(num2 + num6, num3 + num7) && (!(item > wmm / 2.0) || !(item2 > hmm / 2.0) || !(num6 > 0.0)))
				{
					ok2 = false;
				}
			}
		}
		Check(ok, label + ": four solid 5 mm dots, centred 12.5 mm in from each corner");
		Check(ok2, label + ": each dot is a clean circle (white just outside it)");
		double num8 = wmm - num + 4.75 + shiftXmm;
		double num9 = hmm - num + shiftYmm;
		Check(pg.Black(num8, num9) && pg.White(num8 + 1.3, num9) && pg.White(num8, num9 - 1.3), label + ": the 1.5 mm direction dot sits 4.75 mm right of the bottom-right dot");
		Check(pg.White(num + 4.75 + shiftXmm, hmm - num + shiftYmm) && pg.White(wmm - num + 4.75 + shiftXmm, num + shiftYmm) && pg.White(num + 4.75 + shiftXmm, num + shiftYmm) && pg.White(num - 4.75 + shiftXmm, hmm - num + shiftYmm), label + ": no direction dot at any other corner (the camera tells the sheet's way round)");
		int num10 = 0;
		double num11 = 18.0;
		array2 = new (double, double)[4]
		{
			(0.0, 0.0),
			(wmm - num11, 0.0),
			(0.0, hmm - num11),
			(wmm - num11, hmm - num11)
		};
		for (int i = 0; i < array2.Length; i++)
		{
			(double, double) tuple4 = array2[i];
			double item3 = tuple4.Item1;
			double item4 = tuple4.Item2;
			for (double y = item4 + 0.3; y < item4 + num11 - 0.3; y += 0.5)
			{
				double x;
				for (x = item3 + 0.3; x < item3 + num11 - 0.3; x += 0.5)
				{
					if (!array.Any(((double, double) c) => Math.Pow(x - c.Item1 - shiftXmm, 2.0) + Math.Pow(y - c.Item2 - shiftYmm, 2.0) < 10.240000000000002) && !(Math.Pow(x - num8, 2.0) + Math.Pow(y - num9, 2.0) < 1.9599999999999997) && !pg.White(x, y) && x - shiftXmm > 0.5 && y - shiftYmm > 0.5)
					{
						num10++;
					}
				}
			}
		}
		Check(num10 == 0, label + ": the four 18 mm corner squares hold nothing but the marks (no piece, crop tick or text)", num10 + " inked spots");
	}

	public static int Run()
	{
		_fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "diemarks_" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			List<(double, double, double, double)> list = new List<(double, double, double, double)>();
			for (int i = 0; i < 5; i++)
			{
				for (int j = 0; j < 5; j++)
				{
					list.Add((27.6 + (double)(55 * j), 18.8 + (double)(89 * i), 55.0, 89.0));
				}
			}
			(string? Plt, string Why) tuple = VulcanPlt.Build(330.2, 482.6, list);
			string item = tuple.Plt;
			string item2 = tuple.Why;
			string text2 = ((item == null) ? item2 : Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(item))).ToLowerInvariant());
			Check(text2 == "a5292522f0f64dc7890a25e77d542758c341088f2cee9971fce7be3e2e9f8030", "Vulcan PLT: the confirmed 5 × 5 snake cut comes out byte for byte", text2);
			List<(double, double, double, double)> pieces = new List<(double, double, double, double)>
			{
				(20.0, 20.0, 50.0, 50.0),
				(72.0, 20.0, 50.0, 50.0)
			};
			Check(VulcanPlt.Build(330.2, 482.6, pieces).Plt == null, "Vulcan PLT: pieces with a gap between them are refused (one cut cannot serve two edges)");
			Check(VulcanPlt.Build(482.6, 330.2, list).Plt == null, "Vulcan PLT: a landscape sheet is refused (the file is made for portrait)");
			using (XPdfForm xPdfForm = XPdfForm.FromFile(Label(text, 50.0, 50.0, 1)))
			{
				ImpositionSettings impositionSettings = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.NUp,
					Rows = 9,
					Columns = 6,
					DieCutMarks = true
				};
				Check(ImpositionEngine.PerSheet(xPdfForm, impositionSettings) == 50, "13×19, 50 mm labels, 9 × 6: the 4 corner slots stay empty → 50 on the sheet", ImpositionEngine.PerSheet(xPdfForm, impositionSettings));
				(int, int, bool, int) tuple2 = ImpositionEngine.BestDieGrid(xPdfForm, impositionSettings);
				Check(tuple2.Item4 == 50, $"Fill sheet with the marks on picks the grid that places the most: {tuple2.Item1} × {tuple2.Item2} → {tuple2.Item4}", tuple2);
				impositionSettings.Rows = tuple2.Item1;
				impositionSettings.Columns = tuple2.Item2;
				impositionSettings.RotatePages = tuple2.Item3;
				impositionSettings.Copies = tuple2.Item4;
				impositionSettings.CropMarksOuter = true;
				impositionSettings.CropMarksInner = true;
				impositionSettings.GapMm = 0.0;
				impositionSettings.Marks = new List<TextMark>
				{
					new TextMark
					{
						Text = "(filename) sheet (sheet)",
						Position = MarkPosition.TopLeft
					},
					new TextMark
					{
						Text = "BR",
						Position = MarkPosition.BottomRight
					}
				};
				string text3 = Path.Combine(text, "nup_13x19.pdf");
				int num = ImpositionEngine.Impose(xPdfForm, xPdfForm.PageCount, text3, impositionSettings);
				Check(num == 1, "50 copies fill exactly one sheet (the empty corners are not counted as slots)", num);
				var (lw, lh, list2) = ImpositionEngine.Layout(xPdfForm, 1, impositionSettings, 0);
				Check(list2.Count == 50 && !list2.Any((PlacedPage p) => DieMarks.HitsCorner(p.XPt, p.YPt, p.WidthPt, p.HeightPt, lw, lh)), "no label reaches into a corner square", list2.Count);
				Check(ImpositionEngine.DieConflicts(xPdfForm, 1, impositionSettings, 0) == 0, "the status line has nothing to warn about");
				using (Page pg = Render(text3, 0))
				{
					CheckFront(pg, "13×19 N-up (crop marks + corner signatures on)");
				}
				ImpositionSettings s = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.NUp,
					Rows = 9,
					Columns = 6,
					Copies = 54
				};
				string text4 = Path.Combine(text, "nup_off.pdf");
				ImpositionEngine.Impose(xPdfForm, 1, text4, s);
				using (Page page = Render(text4, 0))
				{
					Check(ImpositionEngine.PerSheet(xPdfForm, s) == 54 && !page.Black(12.5, 12.5) && page.Ink(16.0, 17.0) > 40, "switch off: 54 labels, the corner holds artwork and no dot (nothing changes for offset jobs)");
				}
				ImpositionSettings s2 = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.NUp,
					Rows = tuple2.Item1,
					Columns = tuple2.Item2,
					Copies = tuple2.Item4,
					DieCutMarks = true,
					PressOffsetXMm = 2.0,
					PressOffsetYMm = -1.5
				};
				string text5 = Path.Combine(text, "nup_shift.pdf");
				ImpositionEngine.Impose(xPdfForm, 1, text5, s2);
				using Page page2 = Render(text5, 0);
				Check(page2.Black(14.5, 11.0) && page2.Black(page2.Wmm - 12.5 + 2.0 + 1.9, page2.Hmm - 12.5 - 1.5) && page2.White(9.6, 12.5), "press shift 2 / −1.5 mm: the dots move with the artwork");
			}
			(string, double, double, bool)[] array = new (string, double, double, bool)[4]
			{
				("12×18", 304.8, 457.2, false),
				("A3", 297.0, 420.0, false),
				("A4 landscape", 210.0, 297.0, true),
				("custom 300 × 400", 300.0, 400.0, false)
			};
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				var (text6, num3, num4, flag) = array[num2];
				using XPdfForm form = XPdfForm.FromFile(Label(text, 90.0, 54.0, 1));
				ImpositionSettings impositionSettings2 = new ImpositionSettings
				{
					SheetWidthMm = num3,
					SheetHeightMm = num4,
					Landscape = flag,
					LayoutMode = LayoutMode.NUp,
					DieCutMarks = true,
					GapMm = 3.0
				};
				(int, int, bool, int) tuple5 = ImpositionEngine.BestDieGrid(form, impositionSettings2);
				impositionSettings2.Rows = Math.Max(1, tuple5.Item1);
				impositionSettings2.Columns = Math.Max(1, tuple5.Item2);
				impositionSettings2.RotatePages = tuple5.Item3;
				impositionSettings2.Copies = Math.Max(1, tuple5.Item4);
				string text7 = Path.Combine(text, "sheet_" + text6.Replace(' ', '_').Replace('×', 'x') + ".pdf");
				ImpositionEngine.Impose(form, 1, text7, impositionSettings2);
				using Page page3 = Render(text7, 0);
				double num5 = (flag ? Math.Max(num3, num4) : num3);
				double num6 = (flag ? Math.Min(num3, num4) : num4);
				Check(Math.Abs(page3.Wmm - num5) < 0.6 && Math.Abs(page3.Hmm - num6) < 0.6, $"{text6}: the export is the sheet itself ({num5} × {num6} mm)", $"{page3.Wmm:0.0} × {page3.Hmm:0.0}");
				CheckFront(page3, text6 + $" ({tuple5.Item4} cards)");
			}
			using (XPdfForm form2 = XPdfForm.FromFile(Label(text, 50.0, 50.0, 2)))
			{
				ImpositionSettings s3 = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.NUp,
					Rows = 9,
					Columns = 6,
					Duplex = true,
					DieCutMarks = true,
					Copies = 50
				};
				string text8 = Path.Combine(text, "duplex.pdf");
				int num7 = ImpositionEngine.Impose(form2, 2, text8, s3);
				Check(num7 == 2, "duplex 2-page card, 50 per sheet: one front + one back", num7);
				using (Page pg2 = Render(text8, 0))
				{
					CheckFront(pg2, "duplex front");
				}
				using (Page page4 = Render(text8, 1))
				{
					Check(page4.White(12.5, 12.5) && page4.White(page4.Wmm - 12.5, page4.Hmm - 12.5) && page4.White(16.0, 17.0) && page4.Ink(page4.Wmm / 2.0, page4.Hmm / 2.0) > 40, "duplex back: no dots, corners empty, the backs printed");
				}
				var (bw, bh, list3) = ImpositionEngine.Layout(form2, 2, s3, 1);
				Check(list3.Count == 50 && !list3.Any((PlacedPage p) => DieMarks.HitsCorner(p.XPt, p.YPt, p.WidthPt, p.HeightPt, bw, bh)), "every back lands in a slot clear of the corners (50)", list3.Count);
				ImpositionSettings s4 = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.CutStack,
					Rows = 9,
					Columns = 6,
					DieCutMarks = true,
					Copies = 50
				};
				Check(ImpositionEngine.CountSheets(1, s4, form2) == 1 && ImpositionEngine.Layout(form2, 1, s4, 0).Pages.Count == 50, "cut stack counts only the slots in use");
			}
			using (XPdfForm form3 = XPdfForm.FromFile(Label(text, 70.0, 50.0, 1)))
			{
				ImpositionSettings impositionSettings3 = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.GangUp,
					DieCutMarks = true,
					Copies = 999
				};
				ImpositionSettings s5 = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.GangUp,
					Copies = 999
				};
				(int, int, int, int) tuple7 = ImpositionEngine.GangFit(form3, impositionSettings3);
				(int, int, int, int) tuple8 = ImpositionEngine.GangFit(form3, s5);
				(impositionSettings3.Copies, _, _, _) = tuple7;
				var (sw, sh, source) = ImpositionEngine.Layout(form3, 1, impositionSettings3, 0);
				Check(tuple7.Item1 > 0 && tuple7.Item1 <= tuple8.Item1 && !source.Any((PlacedPage p) => DieMarks.HitsCorner(p.XPt, p.YPt, p.WidthPt, p.HeightPt, sw, sh)), $"Dutch cut 70 × 50 on 13×19: {tuple7.Item1} with the marks (was {tuple8.Item1}), none in a corner");
				string text9 = Path.Combine(text, "dutch.pdf");
				impositionSettings3.CropMarksOuter = true;
				ImpositionEngine.Impose(form3, 1, text9, impositionSettings3);
				using Page pg3 = Render(text9, 0);
				CheckFront(pg3, "Dutch cut");
			}
			double num8 = 2.834645669291339;
			double W = 330.2 * num8;
			double H = 482.6 * num8;
			List<GangInput> list4 = new List<GangInput>
			{
				new GangInput(0, 90.0 * num8, 54.0 * num8, 12),
				new GangInput(1, 60.0 * num8, 60.0 * num8, 10),
				new GangInput(2, 100.0 * num8, 70.0 * num8, 6)
			};
			GangRun.SheetResult sheetResult = GangRun.PackOneSheet(list4, W, H, 3.0 * num8, 0.0, allowRotate: true);
			GangRun.SheetResult sheetResult2 = GangRun.PackOneSheet(list4, W, H, 3.0 * num8, 0.0, allowRotate: true, DieMarks.KeepPt);
			Check(!sheetResult2.Placements.Any((GangPlacement p) => DieMarks.HitsCorner(p.X, p.Y, p.W, p.H, W, H)), $"Gang up: {sheetResult2.Placements.Count} of 28 placed, none in a corner (without the marks {sheetResult.Placements.Count})");
			bool flag2 = false;
			for (int num9 = 0; num9 < sheetResult2.Placements.Count; num9++)
			{
				for (int num10 = num9 + 1; num10 < sheetResult2.Placements.Count; num10++)
				{
					GangPlacement gangPlacement = sheetResult2.Placements[num9];
					GangPlacement gangPlacement2 = sheetResult2.Placements[num10];
					if (gangPlacement.X < gangPlacement2.X + gangPlacement2.W - 0.01 && gangPlacement2.X < gangPlacement.X + gangPlacement.W - 0.01 && gangPlacement.Y < gangPlacement2.Y + gangPlacement2.H - 0.01 && gangPlacement2.Y < gangPlacement.Y + gangPlacement.H - 0.01)
					{
						flag2 = true;
					}
				}
			}
			Check(!flag2 && sheetResult2.Placements.All((GangPlacement p) => p.X >= -0.01 && p.Y >= -0.01 && p.X + p.W <= W + 0.01 && p.Y + p.H <= H + 0.01), "Gang up: no two pieces overlap, all on the sheet");
			GangRun.SheetResult sheetResult3 = GangRun.OptimizeOneSheet(list4.Select((GangInput gangInput) => gangInput with
			{
				Qty = 500
			}).ToList(), W, H, 3.0 * num8, 0.0, allowRotate: true, DieMarks.KeepPt);
			Check(sheetResult3.Placements.Count > 0 && !sheetResult3.Placements.Any((GangPlacement p) => DieMarks.HitsCorner(p.X, p.Y, p.W, p.H, W, H)), $"Gang up auto (500 each): {sheetResult3.Placements.Count} on the plate, run {sheetResult3.RunLength}, none in a corner");
			using (XPdfForm form4 = XPdfForm.FromFile(Label(text, 320.0, 470.0, 1, blue: true)))
			{
				ImpositionSettings s6 = new ImpositionSettings
				{
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					LayoutMode = LayoutMode.NUp,
					Rows = 1,
					Columns = 1,
					DieCutMarks = true
				};
				Check(ImpositionEngine.DieConflicts(form4, 1, s6, 0) == 1 && ImpositionEngine.PerSheet(form4, s6) == 1, "a 320 × 470 poster on 13×19 covers the corners: it is still placed, and the status line counts 1 on the marks");
				string text10 = Path.Combine(text, "poster_preview.pdf");
				PreviewInfo previewInfo = ImpositionEngine.RenderPreview(form4, 1, text10, s6, 0);
				using (Page page5 = Render(text10, 0))
				{
					double num11 = previewInfo.SheetXPt / 72.0 * 25.4 + 16.5;
					double num12 = previewInfo.SheetYPt / 72.0 * 25.4 + 8.0;
					SKColor pixel = page5.Bmp.GetPixel((int)Math.Round(num11 / 25.4 * 150.0), (int)Math.Round(num12 / 25.4 * 150.0));
					Check(pixel.Red > pixel.Blue + 40, "preview: the piece on the mark turns red", $"rgb {pixel.Red},{pixel.Green},{pixel.Blue}");
					double num13 = previewInfo.SheetXPt / 72.0 * 25.4 + 165.0;
					double num14 = previewInfo.SheetYPt / 72.0 * 25.4 + 240.0;
					SKColor pixel2 = page5.Bmp.GetPixel((int)Math.Round(num13 / 25.4 * 150.0), (int)Math.Round(num14 / 25.4 * 150.0));
					Check(pixel2.Red > 92, "preview: the whole colliding piece is tinted red, not only its corner", $"rgb {pixel2.Red},{pixel2.Green},{pixel2.Blue}");
				}
				string text11 = Path.Combine(text, "poster_export.pdf");
				ImpositionEngine.Impose(form4, 1, text11, s6);
				using Page page6 = Render(text11, 0);
				SKColor pixel3 = page6.Bmp.GetPixel((int)Math.Round(97.44094488188978), (int)Math.Round(47.24409448818898));
				Check(pixel3.Blue > pixel3.Red + 40, "export: no red anywhere — the file carries the artwork and the black dots only", $"rgb {pixel3.Red},{pixel3.Green},{pixel3.Blue}");
			}
			Check(!JsonSerializer.Deserialize<Preset>("{\"Name\":\"old\",\"RegMarks\":true}").DieMarks.HasValue, "a preset saved before this version has no die-mark value (it follows Global settings)");
		}
		catch (Exception ex)
		{
			Check(ok: false, "self-test crashed: " + ex.GetType().Name + ": " + ex.Message, ex.StackTrace?.Split('\n').FirstOrDefault());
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
		Console.WriteLine();
		Console.WriteLine((_fails == 0) ? "ALL DIE-MARK CHECKS PASSED" : $"{_fails} DIE-MARK CHECK(S) FAILED");
		return (_fails != 0) ? 1 : 0;
	}
}
