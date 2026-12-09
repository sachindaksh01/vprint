using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace SunderImpose;

internal static class MarksSelfTest
{
	private sealed class Page : IDisposable
	{
		public SKBitmap Bmp;

		public int D;

		public void Dispose()
		{
			Bmp.Dispose();
		}

		public (int R, int G, int B) At(double xMm, double yMm)
		{
			int x = Math.Clamp((int)Math.Round(xMm / 25.4 * (double)D), 0, Bmp.Width - 1);
			int y = Math.Clamp((int)Math.Round(yMm / 25.4 * (double)D), 0, Bmp.Height - 1);
			SKColor pixel = Bmp.GetPixel(x, y);
			return (R: pixel.Red, G: pixel.Green, B: pixel.Blue);
		}

		public bool Dark(double x, double y)
		{
			(int, int, int) tuple = At(x, y);
			if (tuple.Item1 < 90 && tuple.Item2 < 90)
			{
				return tuple.Item3 < 90;
			}
			return false;
		}

		public bool White(double x, double y)
		{
			(int, int, int) tuple = At(x, y);
			if (tuple.Item1 > 235 && tuple.Item2 > 235)
			{
				return tuple.Item3 > 235;
			}
			return false;
		}

		public bool Inked(double x, double y)
		{
			(int, int, int) tuple = At(x, y);
			return (tuple.Item1 + tuple.Item2 + tuple.Item3) / 3 < 200;
		}

		public bool DarkNear(double x, double y, double r = 0.6)
		{
			for (double num = 0.0 - r; num <= r; num += 0.15)
			{
				for (double num2 = 0.0 - r; num2 <= r; num2 += 0.15)
				{
					if (Inked(x + num2, y + num))
					{
						return true;
					}
				}
			}
			return false;
		}

		public bool WhiteAround(double x, double y, double r = 0.8)
		{
			for (double num = 0.0 - r; num <= r; num += 0.2)
			{
				for (double num2 = 0.0 - r; num2 <= r; num2 += 0.2)
				{
					if (!White(x + num2, y + num))
					{
						return false;
					}
				}
			}
			return true;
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

	private static Page Render(string pdf, int page, int dpi = 150)
	{
		return new Page
		{
			Bmp = Conversion.ToImage(File.ReadAllBytes(pdf), page, null, new RenderOptions(dpi)),
			D = dpi
		};
	}

	private static string Card(string dir, double wMm, double hMm, int pages, string name, bool spot)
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
			if (spot)
			{
				InkWriter inkWriter = new InkWriter(pdfPage);
				inkWriter.Fill(xGraphics.Transform, InkWriter.Rect(10.0, 10.0, 60.0, 20.0), "PANTONE 286 C", (C: 1.0, M: 0.66, Y: 0.0, K: 0.02));
				inkWriter.Flush(xGraphics);
			}
		}
		pdfDocument.Save(text);
		return text;
	}

	private static string Stamp(string dir)
	{
		string text = Path.Combine(dir, "stamp.pdf");
		using PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromMillimeter(30.0);
		pdfPage.Height = XUnit.FromMillimeter(15.0);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(224, 32, 32)), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
		}
		pdfDocument.Save(text);
		return text;
	}

	private static string Text(string pdf)
	{
		return Encoding.Latin1.GetString(File.ReadAllBytes(pdf));
	}

	public static int Run()
	{
		_fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-marks-selftest-" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			Legacy();
			Variables();
			string card = Card(text, 90.0, 54.0, 1, "cards.pdf", spot: true);
			Offset(text, card);
			PressShift(text, card);
			Sides(text);
			Skips(text);
			Booklet(text);
			Dutch(text, card);
			Gang(text, card);
			DieCorners(text, card);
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
		Console.WriteLine((_fails == 0) ? "MARKS SELFTEST PASS" : $"MARKS SELFTEST FAILED ({_fails})");
		return (_fails != 0) ? 1 : 0;
	}

	private static void Legacy()
	{
		List<SheetMark> list = MarkSet.FromLegacy(outer: true, inner: false, reg: true, bar: true, new (string, double, int, int, double, double)[1] { ("(filename) (sheet)", 8.0, 7, 0, 0.0, 0.0) });
		Check(list.Select((SheetMark m) => m.Kind).SequenceEqual(new string[4] { "crop", "target", "bar", "text" }), "old switches + a signature line become crop, target, bar and text rows", string.Join(",", list.Select((SheetMark m) => m.Kind)));
		Check(list[0].Where == 0 && list[2].Tints == 2 && list[3].Pos == 7 && list.All((SheetMark m) => m.On), "outer-only crop, the old 12-patch bar, the line's position kept, all switched on");
		Preset preset = new Preset
		{
			Name = "t"
		};
		MarkSet.ToPreset(preset, list);
		int ok;
		if (preset.CropOuter && !preset.CropInner && preset.RegMarks && preset.ColorBar && preset.Marks.Count == 1)
		{
			List<SheetMark>? markList = preset.MarkList;
			ok = ((markList != null && markList.Count == 4) ? 1 : 0);
		}
		else
		{
			ok = 0;
		}
		Check((byte)ok != 0, "saving writes the list AND the old fields an older PrintJi reads");
		List<SheetMark> list2 = MarkSet.Clone(list);
		list2[1].On = false;
		Preset preset2 = new Preset();
		MarkSet.ToPreset(preset2, list2);
		Check(!preset2.RegMarks && !preset2.MarkList[1].On, "a switched-off row stays in the list but not in the old fields");
		Check(JsonSerializer.Serialize(MarkSet.FromPreset(JsonSerializer.Deserialize<List<Preset>>(JsonSerializer.Serialize(new List<Preset> { preset }))[0])) == JsonSerializer.Serialize(list), "a preset with a list survives saving and loading unchanged");
		Preset? p = JsonSerializer.Deserialize<Preset>("{\"Name\":\"old\",\"CropOuter\":true,\"CropInner\":true,\"RegMarks\":true,\"Marks\":[{\"Text\":\"(filename)\",\"Font\":9,\"Pos\":7}]}");
		List<SheetMark> list3 = MarkSet.FromPreset(p);
		Check(list3.Count == 3 && list3[0].Kind == "crop" && list3[0].Where == 2 && list3[1].Kind == "target" && list3[2].Text == "(filename)", "a preset saved before 8.3 (no list) opens as rows", string.Join(",", list3.Select((SheetMark m) => m.Kind + m.Where)));
		List<SheetMark>? markList2 = PresetRunner.ToSettings(p, "x.pdf").MarkList;
		Check(markList2 != null && markList2.Count == 3, "the right-click preset runner uses the same rows");
		List<SheetMark> list4 = MarkSet.Default();
		Check(list4.Count == 4 && list4.All((SheetMark m) => !m.On), "the first-run list: the four old marks, all OFF (an update changes nobody's output)");
	}

	private static void Variables()
	{
		Dictionary<string, string> values = new Dictionary<string, string>
		{
			["filename"] = "a.pdf",
			["sheet"] = "2",
			["sheets"] = "5",
			["side"] = "Back",
			["inks"] = "CMYK + X"
		};
		Check(SheetMarks.Expand("{filename} (sheet)/{sheets} {SIDE} {nope}", values) == "a.pdf 2/5 Back {nope}", "{name} and the old (name) both fill in; unknown words stay as typed");
		Check(SheetMarks.Expand("{spot-colors}", values) == "CMYK + X", "{spot-colors} is the same as {inks}");
		Check(MarkSet.NeedsSpotInks(new SheetMark[1]
		{
			new SheetMark
			{
				Kind = "text",
				Text = "inks: {inks}"
			}
		}) && !MarkSet.NeedsSpotInks(new SheetMark[1]
		{
			new SheetMark
			{
				Kind = "text",
				Text = "{filename}"
			}
		}), "the PDF is read for spot inks only when a mark wants them");
	}

	private static ImpositionSettings Sheet(int rows, int cols, double w, double h, double gap = 4.0)
	{
		return new ImpositionSettings
		{
			LayoutMode = LayoutMode.NUp,
			Rows = rows,
			Columns = cols,
			Copies = rows * cols,
			GapMm = gap,
			MarginMm = 0.0,
			SheetWidthMm = w,
			SheetHeightMm = h,
			FileName = "cards.pdf",
			ScaleMode = ScaleMode.ActualSize
		};
	}

	private static void Offset(string dir, string card)
	{
		List<SpotInk> list = SpotInks.Scan(card);
		Check(list.Count == 1 && list[0].Name == "PANTONE 286 C" && Math.Abs(list[0].M - 0.66) < 0.01, "the customer's spot ink is found, with its own CMYK look", string.Join(",", list.Select((SpotInk x) => x.Name)));
		SheetMark item = MarkKinds.New("crop");
		SheetMark item2 = MarkKinds.New("gap");
		SheetMark item3 = MarkKinds.New("target");
		SheetMark sheetMark = MarkKinds.New("bar");
		sheetMark.BarInks = 2;
		SheetMark sheetMark2 = MarkKinds.New("text");
		sheetMark2.FromBlock = true;
		sheetMark2.Pos = 0;
		SheetMark sheetMark3 = MarkKinds.New("code");
		sheetMark3.FromBlock = true;
		sheetMark3.Pos = 2;
		SheetMark item4 = MarkKinds.New("angle");
		SheetMark sheetMark4 = MarkKinds.New("perf");
		sheetMark4.Positions = "27";
		SheetMark sheetMark5 = MarkKinds.New("pic");
		sheetMark5.File = Stamp(dir);
		sheetMark5.Pos = 8;
		ImpositionSettings impositionSettings = Sheet(4, 3, 320.0, 450.0);
		impositionSettings.MarkList = new List<SheetMark> { item, item2, item3, sheetMark, sheetMark2, sheetMark3, item4, sheetMark4, sheetMark5 };
		impositionSettings.SpotInks = list;
		string text = Path.Combine(dir, "offset.pdf");
		ImpositionEngine.Impose(card, text, impositionSettings);
		string text2 = Text(text);
		Check(text2.Contains("/Separation") && text2.Contains("/All"), "registration marks are a real /All separation (every plate, spot plates too)");
		Check(text2.Contains("/PANTONE#20286#20C"), "the colour bar's spot patch is in the spot ink itself, by name");
		double num = 21.0;
		double num2 = 111.0;
		double num3 = 299.0;
		using Page page = Render(text, 0);
		Check(page.DarkNear(num, num2 - 4.0) && page.DarkNear(num + 90.0, num2 - 4.0) && page.DarkNear(num - 4.0, num2 + 54.0), "crop marks at the block's edge and at every inner cut, 2 mm off, outside the block");
		Check(page.DarkNear(num + 92.0, num2 + 56.0), "a gap cross in the middle of the 4 mm space between pages");
		Check(page.DarkNear(160.0, 6.0) && page.DarkNear(6.0, 225.0) && page.DarkNear(314.0, 225.0), "registration targets at the edge middles, 6 mm in");
		Check(!page.White(125.0, 446.0) && !page.White(195.0, 446.0), "the colour bar runs along the bottom, 2 mm in");
		Check(page.White(154.0, 446.0) && page.White(166.0, 446.0), "the bar breaks round the bottom registration target");
		Check(page.Dark(10.0, 440.0) && page.WhiteAround(4.0, 446.0, 0.6), "the angle mark sits in the bottom-left corner, 8 mm in");
		Check(page.DarkNear(num - 2.0 - 3.0, num2 + 27.0), "a perforation mark 27 mm down each page, outside the block");
		(int, int, int) tuple = page.At(300.0, 438.0);
		Check(tuple.Item1 > 180 && tuple.Item2 < 90, "the picture mark (a red stamp PDF) at the bottom right", tuple);
		Check(AnyInk(page, num, num2 - 15.0, num + 60.0, num2 - 9.5), "the slug line sits above the block's top-left, beyond the crop ticks");
		Check(AnyInk(page, num3 - 12.0, num2 - 23.0, num3, num2 - 10.0) && !AnyInk(page, num3 - 12.0, num2 - 9.6, num3 - 1.0, num2 - 6.5), "the QR code sits above the block's top-right, clear of the crop ticks");
		using Page page2 = Render(text, 0, 300);
		string text3 = Scan(page2.Bmp);
		Check(text3 == "cards.pdf 1", "the QR code scans back to the file name and sheet number", text3 ?? "(nothing read)");
	}

	private static bool AnyInk(Page pg, double x0, double y0, double x1, double y1)
	{
		for (double num = y0; num <= y1; num += 0.2)
		{
			for (double num2 = x0; num2 <= x1; num2 += 0.2)
			{
				if (!pg.White(num2, num))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static string? Scan(SKBitmap bmp)
	{
		RGBLuminanceSource.BitmapFormat bitmapFormat = ((bmp.ColorType == SKColorType.Rgba8888) ? RGBLuminanceSource.BitmapFormat.RGBA32 : RGBLuminanceSource.BitmapFormat.BGRA32);
		RGBLuminanceSource luminanceSource = new RGBLuminanceSource(bmp.Bytes, bmp.Width, bmp.Height, bitmapFormat);
		BarcodeReaderGeneric barcodeReaderGeneric = new BarcodeReaderGeneric();
		barcodeReaderGeneric.AutoRotate = false;
		barcodeReaderGeneric.Options = new DecodingOptions
		{
			TryHarder = true,
			PossibleFormats = new BarcodeFormat[1] { BarcodeFormat.QR_CODE }
		};
		return barcodeReaderGeneric.Decode(luminanceSource)?.Text;
	}

	private static void PressShift(string dir, string card)
	{
		ImpositionSettings impositionSettings = Sheet(2, 2, 320.0, 450.0);
		SheetMark item = MarkKinds.New("target");
		impositionSettings.MarkList = new List<SheetMark> { item };
		impositionSettings.PressOffsetXMm = 10.0;
		impositionSettings.PressOffsetYMm = 5.0;
		string text = Path.Combine(dir, "shift.pdf");
		ImpositionEngine.Impose(card, text, impositionSettings);
		using Page page = Render(text, 0);
		Check(page.DarkNear(170.0, 11.0) && page.WhiteAround(160.0, 6.0, 0.4), "the /All target moves with the press shift (10 mm right, 5 mm down)");
		impositionSettings.PressOffsetXMm = 0.0;
		impositionSettings.PressOffsetYMm = 0.0;
		impositionSettings.PressRotateDeg = 1.0;
		ImpositionEngine.Impose(card, text, impositionSettings);
		using Page page2 = Render(text, 0);
		Check(page2.DarkNear(163.9, 6.07, 0.8), "… and turns with the fine skew fix");
	}

	private static void Sides(string dir)
	{
		string text = Card(dir, 90.0, 54.0, 2, "two.pdf", spot: false);
		ImpositionSettings impositionSettings = Sheet(2, 2, 320.0, 450.0);
		impositionSettings.Duplex = true;
		SheetMark sheetMark = MarkKinds.New("angle");
		sheetMark.PrintOn = 1;
		sheetMark.Spots = 0;
		SheetMark sheetMark2 = MarkKinds.New("angle");
		sheetMark2.Spots = 2;
		impositionSettings.MarkList = new List<SheetMark> { sheetMark, sheetMark2 };
		string text2 = Path.Combine(dir, "sides.pdf");
		int num = ImpositionEngine.Impose(text, text2, impositionSettings);
		Check(num == 2, "duplex: a front and a back", num);
		using Page page = Render(text2, 0);
		using Page page2 = Render(text2, 1);
		Check(page.Dark(10.0, 10.0) && page2.WhiteAround(10.0, 10.0, 1.0), "a fronts-only mark is on the front and not on the back");
		Check(page.Dark(10.0, 440.0) && page2.Dark(310.0, 440.0) && page2.WhiteAround(10.0, 440.0, 1.0), "on the back the angle mark follows the work-and-turn flip to the other side");
		impositionSettings.MarkList = new List<SheetMark> { MarkKinds.New("target") };
		using XPdfForm form = XPdfForm.FromFile(text);
		string text3 = Path.Combine(dir, "duplex_preview.pdf");
		ImpositionEngine.RenderDuplexPreview(form, 2, text3, impositionSettings, 0);
		using Page page3 = Render(text3, 0);
		Check(page3.DarkNear(168.0, 14.0) && page3.DarkNear(518.0, 14.0), "the front + back preview shows the /All targets on both sheets");
	}

	private static void Skips(string dir)
	{
		string text = Card(dir, 160.0, 225.0, 1, "poster.pdf", spot: false);
		ImpositionSettings impositionSettings = Sheet(2, 2, 320.0, 450.0, 0.0);
		SheetMark item = MarkKinds.New("target");
		SheetMark sheetMark = MarkKinds.New("text");
		sheetMark.Pos = 1;
		impositionSettings.MarkList = new List<SheetMark> { item, sheetMark };
		using XPdfForm form = XPdfForm.FromFile(text);
		ImpositionEngine.RenderPreview(form, 1, Path.Combine(dir, "skip_preview.pdf"), impositionSettings, 0);
		MarkReport lastPreviewMarks = ImpositionEngine.LastPreviewMarks;
		Check(lastPreviewMarks != null && lastPreviewMarks.Skipped >= 5, "marks that would land on artwork are left out and counted for the status line", lastPreviewMarks?.Skipped);
		string text2 = Path.Combine(dir, "skip.pdf");
		ImpositionEngine.Impose(text, text2, impositionSettings);
		Check(!Text(text2).Contains("/All"), "… and none of them reaches the exported sheet");
	}

	private static void Booklet(string dir)
	{
		string inputPath = Card(dir, 148.0, 210.0, 8, "a5.pdf", spot: false);
		ImpositionSettings s = new ImpositionSettings
		{
			LayoutMode = LayoutMode.SaddleStitch,
			Rows = 1,
			Columns = 1,
			SheetWidthMm = 420.0,
			SheetHeightMm = 297.0,
			Landscape = true,
			FileName = "a5.pdf",
			MarkList = new List<SheetMark> { MarkKinds.New("fold") }
		};
		string text = Path.Combine(dir, "booklet.pdf");
		ImpositionEngine.Impose(inputPath, text, s);
		using Page page = Render(text, 0);
		double num = 43.5;
		Check(page.DarkNear(210.0, num - 2.0 - 2.0) && page.DarkNear(210.0, 297.0 - num + 2.0 + 2.0), "folding marks above and below the spine of the spread");
		Check(page.WhiteAround(150.0, num - 4.0, 1.0), "… and only there");
	}

	private static void Dutch(string dir, string card)
	{
		ImpositionSettings s = new ImpositionSettings
		{
			LayoutMode = LayoutMode.GangUp,
			Copies = 999,
			GapMm = 4.0,
			MarginMm = 10.0,
			SheetWidthMm = 320.0,
			SheetHeightMm = 450.0,
			FileName = "cards.pdf",
			MarkList = new List<SheetMark>
			{
				MarkKinds.New("crop"),
				MarkKinds.New("text")
			}
		};
		string text = Path.Combine(dir, "dutch.pdf");
		int num = ImpositionEngine.Impose(card, text, s);
		using Page page = Render(text, 0);
		bool flag = false;
		for (double num2 = 0.0; num2 < 320.0; num2 += 0.5)
		{
			if (flag)
			{
				break;
			}
			if (page.Dark(num2, 9.5))
			{
				flag = true;
			}
		}
		Check(num == 1, "Dutch cut exports with the marks list");
		using XPdfForm form = XPdfForm.FromFile(card);
		PlacedPage placedPage = (from p in ImpositionEngine.Layout(form, 1, s, 0).Pages
			orderby p.YPt, p.XPt
			select p).First();
		double num3 = placedPage.XPt / 72.0 * 25.4;
		double num4 = placedPage.YPt / 72.0 * 25.4;
		Check(page.DarkNear(num3, num4 - 2.0 - 2.0) || page.DarkNear(num3 - 2.0 - 2.0, num4), "corner crop ticks round the nested pieces");
	}

	private static void Gang(string dir, string card)
	{
		GangDesign gangDesign = GangDesign.Load(card);
		GangRun.SheetResult sheetResult = GangRun.PackOneSheet(new GangInput[1]
		{
			new GangInput(0, gangDesign.Wmm / 25.4 * 72.0, gangDesign.Hmm / 25.4 * 72.0, 4)
		}, 907.0866141732284, 1275.5905511811025, 11.338582677165354, 28.34645669291339, allowRotate: true);
		string text = Path.Combine(dir, "gang.pdf");
		SheetMark sheetMark = MarkKinds.New("text");
		GangRender.Export(new GangDesign[1] { gangDesign }, sheetResult, 907.0866141732284, 1275.5905511811025, text, cropTicks: true, regMarks: false, colorBar: false, dieMarks: false, new SheetMark[1] { sheetMark }, "gang.pdf");
		using Page page = Render(text, 0);
		GangPlacement gangPlacement = sheetResult.Placements[0];
		double num = gangPlacement.X / 72.0 * 25.4;
		double num2 = gangPlacement.Y / 72.0 * 25.4;
		Check(page.DarkNear(num - 1.5 - 2.0, num2) || page.DarkNear(num, num2 - 1.5 - 2.0), "a gang plate without its own crop mark keeps its corner cut ticks");
		SheetMark sheetMark2 = MarkKinds.New("target");
		GangRender.Export(new GangDesign[1] { gangDesign }, sheetResult, 907.0866141732284, 1275.5905511811025, text, cropTicks: true, regMarks: false, colorBar: false, dieMarks: false, new SheetMark[1] { sheetMark2 }, "gang.pdf");
		Check(Text(text).Contains("/All"), "… and prints the list's registration targets in /All");
		gangDesign.Form?.Dispose();
	}

	private static void DieCorners(string dir, string card)
	{
		ImpositionSettings impositionSettings = Sheet(2, 2, 320.0, 450.0);
		impositionSettings.DieCutMarks = true;
		SheetMark sheetMark = MarkKinds.New("text");
		sheetMark.Pos = 0;
		sheetMark.Text = "TOP LEFT SLUG";
		SheetMark sheetMark2 = MarkKinds.New("target");
		sheetMark2.Spots = 1;
		sheetMark2.DistanceMm = 8.0;
		impositionSettings.MarkList = new List<SheetMark> { sheetMark, sheetMark2 };
		string text = Path.Combine(dir, "die.pdf");
		ImpositionEngine.Impose(card, text, impositionSettings);
		using Page page = Render(text, 0);
		bool ok = true;
		for (double num = 0.5; num < 18.0; num += 0.5)
		{
			for (double num2 = 0.5; num2 < 18.0; num2 += 0.5)
			{
				if (Math.Pow(num2 - 12.5, 2.0) + Math.Pow(num - 12.5, 2.0) > 10.240000000000002 && !page.White(num2, num))
				{
					ok = false;
				}
			}
		}
		Check(ok, "with the die-cutter dots on, no text or target lands in their corner square");
		Check(!page.White(22.0, 6.0) || !page.White(24.0, 6.0) || !page.White(26.0, 6.0), "the top-left slug starts just past the corner square instead");
	}
}
