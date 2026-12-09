using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Annotations;
using SkiaSharp;

namespace SunderImpose;

internal static class AutomationSelfTest
{
	private const double Mm = 2.834645669291339;

	private static string Pdf(string dir, string name, params (double W, double H)[] pages)
	{
		string text = Path.Combine(dir, name);
		using PdfDocument pdfDocument = new PdfDocument();
		for (int i = 0; i < pages.Length; i++)
		{
			(double W, double H) tuple = pages[i];
			double item = tuple.W;
			double item2 = tuple.H;
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(item);
			pdfPage.Height = XUnit.FromMillimeter(item2);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(42, 138, 224)), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
		}
		pdfDocument.Save(text);
		return text;
	}

	private static ImpositionSettings Nup(int rows, int cols)
	{
		return new ImpositionSettings
		{
			LayoutMode = LayoutMode.NUp,
			Rows = rows,
			Columns = cols,
			SheetWidthMm = 330.2,
			SheetHeightMm = 482.6,
			FileName = "x.pdf",
			ScaleMode = ScaleMode.ActualSize
		};
	}

	public static void Run(string dir, CheckFn check)
	{
		Names(check);
		CommandLine(dir, check);
		Checks(dir, check);
		Hot(dir, check);
	}

	private static void Names(CheckFn check)
	{
		DateTime value = new DateTime(2026, 10, 20, 13, 42, 0);
		string text = PresetRunner.ExpandName("{name}_{preset}_{date}_{pages}p_{sheets}", "Sharma cards", "Cards 12-up", 6, 1, value);
		check(text == "Sharma cards_Cards 12-up_2026-10-20_6p_1", "file name pattern: {name} {preset} {date} {pages} {sheets}", text);
		check(PresetRunner.ExpandName("{name}/{preset}:", "a", "b", 1, 1, value) == "a_b_", "file name pattern: characters Windows refuses become _", PresetRunner.ExpandName("{name}/{preset}:", "a", "b", 1, 1, value));
	}

	private static void CommandLine(string dir, CheckFn check)
	{
		string text = Path.Combine(dir, "jobs");
		Directory.CreateDirectory(text);
		string[] array = new string[3] { "b.pdf", "a.pdf", "notes.txt" };
		foreach (string path in array)
		{
			File.WriteAllText(Path.Combine(text, path), "x");
		}
		List<string> values = App.ExpandInputs(text).Select(Path.GetFileName).ToList();
		check(string.Join(",", values) == "a.pdf,b.pdf", "command line: a folder means its PDFs, in name order", string.Join(",", values));
		List<string> values2 = App.ExpandInputs(Path.Combine(text, "b*.pdf")).Select(Path.GetFileName).ToList();
		check(string.Join(",", values2) == "b.pdf", "command line: a wildcard", string.Join(",", values2));
		check(App.ExpandInputs(Path.Combine(text, "a.pdf")).Count == 1, "command line: one file is one file");
	}

	private static void Checks(string dir, CheckFn check)
	{
		ExportCheckSettings c = new ExportCheckSettings
		{
			Rgb = true,
			LowDpi = true
		};
		string text = Pdf(dir, "clean.pdf", (90.0, 54.0), (90.0, 54.0), (90.0, 54.0));
		using (XPdfForm form = XPdfForm.FromFile(text))
		{
			List<CheckFinding> list = ExportCheck.Run(form, Nup(4, 3), c, text);
			check(list.Count > 0 && list.All((CheckFinding x) => !x.Problem), "a clean file: every check says all clear", string.Join(" | ", list.Select((CheckFinding x) => x.Text)));
			List<CheckFinding> source = ExportCheck.Run(form, Nup(9, 6), c, text);
			check(source.Any((CheckFinding x) => x.Key == "off" && x.Problem && x.Text.Contains("too wide")), "6 × 90 mm across a 330 mm sheet: the layout runs off the sheet", string.Join(" | ", from x in source
				where x.Problem
				select x.Text));
			check(ExportCheck.Run(form, Nup(4, 3), new ExportCheckSettings
			{
				Sizes = false,
				Slot = false,
				OffSheet = false,
				Pictures = false,
				Forms = false
			}, text).Count == 0, "checks switched off say nothing");
		}
		string text2 = Pdf(dir, "mixed.pdf", (90.0, 54.0), (90.0, 54.0), (94.0, 58.0), (90.0, 54.0), (210.0, 297.0));
		using (XPdfForm form2 = XPdfForm.FromFile(text2))
		{
			List<CheckFinding> source2 = ExportCheck.Run(form2, Nup(4, 3), c, text2);
			CheckFinding checkFinding = source2.FirstOrDefault((CheckFinding x) => x.Key == "sizes");
			check((object)checkFinding != null && checkFinding.Problem && checkFinding.Text.Contains("3 sizes") && checkFinding.Text.Contains("3 × 90 × 54 mm"), "mixed sizes are named, the common one first", checkFinding?.Text);
			CheckFinding checkFinding2 = source2.FirstOrDefault((CheckFinding x) => x.Key == "slot");
			check((object)checkFinding2 != null && checkFinding2.Problem && checkFinding2.Text.StartsWith("2 pages are bigger") && checkFinding2.Text.Contains("pages 3, 5"), "pages bigger than the 90 × 54 slot: pages 3 and 5", checkFinding2?.Text);
			ImpositionSettings impositionSettings = Nup(4, 3);
			impositionSettings.ResizeEnabled = true;
			impositionSettings.ResizeWidthMm = 90.0;
			impositionSettings.ResizeHeightMm = 54.0;
			check(!ExportCheck.Run(form2, impositionSettings, c, text2).Any((CheckFinding x) => x.Key == "slot"), "with every page resized there is no slot check");
		}
		List<SheetMark> list2 = new List<SheetMark> { MarkKinds.New("pic") };
		list2[0].File = Path.Combine(dir, "no_such_logo.png");
		list2[0].Name = "Shop logo";
		list2[0].On = true;
		using (XPdfForm form3 = XPdfForm.FromFile(text))
		{
			ImpositionSettings impositionSettings2 = Nup(4, 3);
			impositionSettings2.MarkList = list2;
			CheckFinding checkFinding3 = ExportCheck.Run(form3, impositionSettings2, c, text).FirstOrDefault((CheckFinding x) => x.Key == "pictures");
			check((object)checkFinding3 != null && checkFinding3.Problem && checkFinding3.Text.Contains("“Shop logo”"), "a picture mark without its file is named", checkFinding3?.Text);
		}
		string text3 = Path.Combine(dir, "noted.pdf");
		using (PdfDocument pdfDocument = new PdfDocument())
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(90.0);
			pdfPage.Height = XUnit.FromMillimeter(54.0);
			using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
			{
				using SKBitmap sKBitmap = new SKBitmap(100, 100);
				sKBitmap.Erase(new SKColor(224, 48, 48));
				using SKData sKData = sKBitmap.Encode(SKEncodedImageFormat.Png, 100);
				using XImage image = XImage.FromStream(new MemoryStream(sKData.ToArray()));
				xGraphics.DrawImage(image, 14.173228346456694, 14.173228346456694, 141.73228346456693, 85.03937007874016);
			}
			PdfTextAnnotation pdfTextAnnotation = new PdfTextAnnotation
			{
				Title = "Customer",
				Contents = "Please check the phone number",
				Icon = PdfTextAnnotationIcon.Note
			};
			pdfTextAnnotation.Rectangle = new PdfRectangle(new XRect(10.0, 10.0, 20.0, 20.0));
			pdfPage.Annotations.Add(pdfTextAnnotation);
			pdfDocument.Save(text3);
		}
		using XPdfForm form4 = XPdfForm.FromFile(text3);
		List<CheckFinding> source3 = ExportCheck.Run(form4, Nup(4, 3), c, text3);
		CheckFinding checkFinding4 = source3.FirstOrDefault((CheckFinding x) => x.Key == "forms");
		check((object)checkFinding4 != null && checkFinding4.Problem && checkFinding4.Text.Contains("1 comment"), "a comment in the PDF: it will not print", checkFinding4?.Text);
		CheckFinding checkFinding5 = source3.FirstOrDefault((CheckFinding x) => x.Key == "rgb");
		check((object)checkFinding5 != null && checkFinding5.Problem && checkFinding5.Text.StartsWith("1 picture is RGB"), "an RGB picture is found", checkFinding5?.Text);
		CheckFinding checkFinding6 = source3.FirstOrDefault((CheckFinding x) => x.Key == "dpi");
		check((object)checkFinding6 != null && checkFinding6.Problem && checkFinding6.Text.Contains("under 200 dpi"), "a 100 px picture over 50 mm is under 200 dpi", checkFinding6?.Text);
		check(!ExportCheck.Run(form4, Nup(4, 3), new ExportCheckSettings(), text3).Any((CheckFinding x) =>
		{
			string key = x.Key;
			return (key == "rgb" || key == "dpi") ? true : false;
		}), "RGB and resolution are off by default");
	}

	private static bool WaitFor(Func<bool> done, int ms = 20000)
	{
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(ms);
		while (DateTime.UtcNow < dateTime)
		{
			if (done())
			{
				return true;
			}
			Thread.Sleep(100);
		}
		return done();
	}

	private static void Hot(string dir, CheckFn check)
	{
		string text = Path.Combine(dir, "hotdata");
		string hot = Path.Combine(dir, "hot");
		Directory.CreateDirectory(text);
		Directory.CreateDirectory(hot);
		HotFolders.TestDataDir = text;
		HotFolders.ResetForTest();
		Preset preset = new Preset
		{
			Id = "hot",
			Name = "Cards 2-up",
			Mode = 0,
			Rows = 2.0,
			Columns = 1.0,
			SheetIndex = -1,
			CustomW = 200.0,
			CustomH = 200.0
		};
		HotFolders.TestPresets = (string id) => (!(id == "hot")) ? null : preset;
		try
		{
			string sourceFileName = Pdf(dir, "card.pdf", (90.0, 54.0), (90.0, 54.0), (90.0, 54.0), (90.0, 54.0));
			HotFolder hotFolder = new HotFolder
			{
				Id = "h1",
				Folder = hot,
				PresetId = "hot",
				After = 1,
				WaitSeconds = 1,
				OutFolder = hot
			};
			check(HotFolder.SamePath(hotFolder.OutDir(), Path.Combine(hot, "Ready")), "the output folder is never the watched folder itself", hotFolder.OutDir());
			string text2 = Path.Combine(hot, "Sharma cards.pdf");
			File.Copy(sourceFileName, text2);
			HotLogEntry hotLogEntry = HotFolders.Process(hotFolder, text2);
			check(hotLogEntry.State == "ok" && File.Exists(Path.Combine(hot, "Ready", "Sharma cards_Cards 2-up.pdf")) && File.Exists(Path.Combine(hot, "Done", "Sharma cards.pdf")) && !File.Exists(text2), "a file in the folder: imposed into Ready, the original moved to Done", (hotLogEntry.State, hotLogEntry.Text));
			HotFolders.Apply(new HotFolder[1] { hotFolder });
			check(HotFolders.IsWatching("h1"), "the folder is watched");
			File.Copy(sourceFileName, Path.Combine(hot, "Gupta cards.pdf"));
			check(WaitFor(() => File.Exists(Path.Combine(hot, "Ready", "Gupta cards_Cards 2-up.pdf")) && File.Exists(Path.Combine(hot, "Done", "Gupta cards.pdf"))), "a file copied in while watching is imposed by itself");
			File.Copy(sourceFileName, Path.Combine(hot, "Gupta cards.pdf"));
			check(WaitFor(() => File.Exists(Path.Combine(hot, "Ready", "Gupta cards_Cards 2-up (2).pdf"))), "the same file sent again: imposed again, under a new number (never replaced)");
			File.WriteAllText(Path.Combine(hot, "broken.pdf"), "this is not a pdf");
			check(WaitFor(() => File.Exists(Path.Combine(hot, "Failed", "broken.pdf")) && File.Exists(Path.Combine(hot, "Failed", "broken.txt"))), "a file that fails goes to Failed with a note saying why");
			File.WriteAllText(Path.Combine(hot, "notes.txt"), "ignored");
			Thread.Sleep(1800);
			check(File.Exists(Path.Combine(hot, "notes.txt")), "a file the mask leaves out is not touched");
			Preset value = new Preset
			{
				Id = "side",
				Name = "One up",
				Mode = 0,
				Rows = 1.0,
				Columns = 1.0,
				SheetIndex = -1,
				CustomW = 200.0,
				CustomH = 200.0
			};
			File.WriteAllText(Path.Combine(hot, "Verma.sunderpreset"), JsonSerializer.Serialize(value));
			File.Copy(sourceFileName, Path.Combine(hot, "Verma.pdf"));
			check(WaitFor(() => File.Exists(Path.Combine(hot, "Ready", "Verma_One up.pdf"))), "a .sunderpreset beside the PDF wins over the folder's preset");
			HotFolders.StopAll();
			check(!HotFolders.IsWatching("h1"), "switched off: no longer watched");
			List<HotLogEntry> list = HotFolders.Log();
			check(list.Count >= 5 && list[0].File == "Verma.pdf" && list.Any((HotLogEntry x) => x.State == "failed" && x.File == "broken.pdf"), "the log has every file, newest first", string.Join(", ", list.Select((HotLogEntry x) => x.File + ":" + x.State)));
			check(HotFolders.DoneToday("h1") >= 4, "files done today are counted per folder", HotFolders.DoneToday("h1"));
			HotFolder cfg = new HotFolder
			{
				Id = "h2",
				Folder = hot,
				PresetId = "hot",
				After = 0,
				WaitSeconds = 1
			};
			string text3 = Path.Combine(hot, "Bansal.pdf");
			File.Copy(sourceFileName, text3);
			HotLogEntry hotLogEntry2 = HotFolders.Process(cfg, text3);
			HotFolders.ResetForTest();
			HotLogEntry hotLogEntry3 = HotFolders.Process(cfg, text3);
			check(hotLogEntry2.State == "ok" && hotLogEntry3.State == "skipped" && File.Exists(text3), "a file that stays in the folder is never imposed twice, even after a restart", (hotLogEntry2.State, hotLogEntry3.State));
		}
		finally
		{
			HotFolders.StopAll();
			HotFolders.TestPresets = null;
			HotFolders.TestDataDir = null;
			HotFolders.ResetForTest();
		}
	}
}
