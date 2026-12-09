using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace SunderImpose;

internal static class StepsSelfTest
{
	private static int _fails;

	private const double Mm = 2.834645669291339;

	private static readonly XColor[] Fills = new XColor[8]
	{
		XColor.FromArgb(32, 96, 224),
		XColor.FromArgb(16, 160, 96),
		XColor.FromArgb(224, 128, 16),
		XColor.FromArgb(128, 48, 192),
		XColor.FromArgb(0, 144, 160),
		XColor.FromArgb(96, 96, 96),
		XColor.FromArgb(160, 80, 32),
		XColor.FromArgb(48, 48, 144)
	};

	private static void Check(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_fails++;
		}
	}

	private static string Numbered(string dir, string name, int pages, Func<int, (double W, double H)>? size = null, bool trim = false)
	{
		string text = Path.Combine(dir, name);
		using PdfDocument pdfDocument = new PdfDocument();
		for (int i = 1; i <= pages; i++)
		{
			(double W, double H) valueTuple = size?.Invoke(i) ?? (100 + i, 60 + i);
			double item = valueTuple.W;
			double item2 = valueTuple.H;
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(item);
			pdfPage.Height = XUnit.FromMillimeter(item2);
			using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
			{
				xGraphics.DrawRectangle(new XSolidBrush(Fills[(i - 1) % Fills.Length]), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(255, 0, 0)), 0.0, 0.0, 34.01574803149607, 34.01574803149607);
				if (trim)
				{
					XSolidBrush brush = new XSolidBrush(XColors.White);
					xGraphics.DrawRectangle(brush, 0.0, 0.0, pdfPage.Width.Point, 8.503937007874017);
					xGraphics.DrawRectangle(brush, 0.0, pdfPage.Height.Point - 8.503937007874017, pdfPage.Width.Point, 8.503937007874017);
					xGraphics.DrawRectangle(brush, 0.0, 0.0, 8.503937007874017, pdfPage.Height.Point);
					xGraphics.DrawRectangle(brush, pdfPage.Width.Point - 8.503937007874017, 0.0, 8.503937007874017, pdfPage.Height.Point);
					xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(255, 0, 0)), 8.503937007874017, 8.503937007874017, 34.01574803149607, 34.01574803149607);
				}
			}
			if (trim)
			{
				pdfPage.TrimBox = new PdfRectangle(new XRect(8.503937007874017, 8.503937007874017, pdfPage.Width.Point - 17.007874015748033, pdfPage.Height.Point - 17.007874015748033));
			}
		}
		pdfDocument.Save(text);
		return text;
	}

	private static int Who(PageSteps.Item it)
	{
		return it.Src + 1;
	}

	private static string Seq(IEnumerable<PageSteps.Item> items)
	{
		return string.Join(" ", items.Select(Who));
	}

	private static List<PageSteps.Item> PlanOf(string pdf, params PageStep[] steps)
	{
		return PageSteps.Plan(PageSteps.ReadBoxes(pdf), steps);
	}

	private static (double W, double H) MmOf(PageSteps.Item it)
	{
		return (W: Math.Round(it.OutW / 2.834645669291339, 1), H: Math.Round(it.OutH / 2.834645669291339, 1));
	}

	public static int Run()
	{
		_fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-steps-selftest-" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			string eight = Numbered(text, "eight.pdf", 8);
			Order(eight);
			Geometry(text);
			Pixels(text);
			Presets(text, eight);
			AutomationSelfTest.Run(text, Check);
		}
		catch (Exception detail)
		{
			Check(ok: false, "steps self-test crashed", detail);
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
		Console.WriteLine((_fails == 0) ? "STEPS SELFTEST PASS" : $"STEPS SELFTEST FAIL ({_fails})");
		return (_fails != 0) ? 1 : 0;
	}

	private static void Order(string eight)
	{
		Check(Seq(PlanOf(eight)) == "1 2 3 4 5 6 7 8", "no steps: the pages as they are", Seq(PlanOf(eight)));
		PageStep pageStep = PageSteps.New("keep");
		pageStep.Pages = "1";
		pageStep.On = false;
		Check(Seq(PlanOf(eight, pageStep)) == "1 2 3 4 5 6 7 8", "a step switched off changes nothing");
		Check(K("2-end") == "2 3 4 5 6 7 8", "pages to use: 2-end", K("2-end"));
		Check(K("1-4, 9, 7") == "1 2 3 4 7", "pages to use: ranges, a page past the end is left out", K("1-4, 9, 7"));
		Check(K("end-1") == "7", "pages to use: end-1 is the page before the last", K("end-1"));
		Check(K("end, 1") == "8 1", "pages to use: in the order written", K("end, 1"));
		Check(K("3-1") == "3 2 1", "pages to use: a range written backwards runs backwards", K("3-1"));
		Check(K("1, end", inv: true) == "2 3 4 5 6 7", "leave these out instead: 1 and the last", K("1, end", inv: true));
		Check(K("2-end-1") == "2 3 4 5 6 7", "pages to use: 2-end-1", K("2-end-1"));
		PageStep pageStep2 = PageSteps.New("clone");
		pageStep2.Pattern = "2 1";
		PageStep pageStep3 = PageSteps.New("keep");
		pageStep3.Pages = "1-3";
		Check(Seq(PlanOf(eight, pageStep3, pageStep2)) == "1 1 2 3 3", "copies by pattern 2 1 repeats: 1 1 2 3 3", Seq(PlanOf(eight, pageStep3, pageStep2)));
		pageStep2.Pattern = "0 1";
		Check(Seq(PlanOf(eight, pageStep3, pageStep2)) == "2", "copies 0 1: page 1 and 3 left out, 2 kept", Seq(PlanOf(eight, pageStep3, pageStep2)));
		PageStep pageStep4 = PageSteps.New("keep");
		pageStep4.Pages = "1-4";
		PageStep pageStep5 = PageSteps.New("cback");
		Check(Seq(PlanOf(eight, pageStep4, pageStep5)) == "1 4 2 4 3 4", "common back: the last page behind every page", Seq(PlanOf(eight, pageStep4, pageStep5)));
		pageStep5.CommonPage = 1;
		pageStep5.AsFront = true;
		Check(Seq(PlanOf(eight, pageStep4, pageStep5)) == "1 2 1 3 1 4", "common front: the first page before every page", Seq(PlanOf(eight, pageStep4, pageStep5)));
		PageStep pageStep6 = PageSteps.New("groups");
		pageStep6.GroupSize = 4;
		pageStep6.GroupOrder = "4 1 2 3";
		Check(Seq(PlanOf(eight, pageStep6)) == "4 1 2 3 8 5 6 7", "groups of 4, order 4 1 2 3", Seq(PlanOf(eight, pageStep6)));
		pageStep6.GroupSize = 3;
		pageStep6.GroupOrder = "3 2 1";
		Check(Seq(PlanOf(eight, pageStep6)) == "3 2 1 6 5 4 8 7", "groups of 3 reversed; the short last group keeps what it has", Seq(PlanOf(eight, pageStep6)));
		Check(PageSteps.UsageTag(new PageStep[3] { pageStep4, pageStep5, pageStep }) == " · steps:keep+cback", "the export line names the steps that are on", PageSteps.UsageTag(new PageStep[3] { pageStep4, pageStep5, pageStep }));
		Check(PageSteps.UsageTag(new PageStep[1] { pageStep }) == "", "no steps on: nothing on the export line");
		string K(string list, bool inv = false)
		{
			PageStep pageStep7 = PageSteps.New("keep");
			pageStep7.Pages = list;
			pageStep7.Invert = inv;
			return Seq(PlanOf(eight, pageStep7));
		}
	}

	private static void Geometry(string dir)
	{
		string pdf = Numbered(dir, "mixed.pdf", 3, (int i) =>
		{
			(int, int) tuple2 = ((i == 2) ? (54, 90) : (90, 54));
			return ((double W, double H))(W: tuple2.Item1, H: tuple2.Item2);
		});
		PageStep pageStep = PageSteps.New("turn");
		List<PageSteps.Item> list = PlanOf(pdf, pageStep);
		Check(list.Select(MmOf).All(((double W, double H) s) =>
		{
			(double, double) tuple2 = s;
			return tuple2.Item1 == 90.0 && tuple2.Item2 == 54.0;
		}) && list[1].Rot == 90 && list[0].Rot == 0, "turn portrait pages: page 2 turned, all landscape now", string.Join(", ", list.Select(MmOf)));
		pageStep.Which = 3;
		pageStep.Degrees = 180;
		list = PlanOf(pdf, pageStep);
		Check(list[0].Rot == 180 && list[1].Rot == 0 && list[2].Rot == 180, "turn odd pages by 180°", string.Join(",", list.Select((PageSteps.Item x) => x.Rot)));
		PageStep pageStep2 = PageSteps.New("scale");
		pageStep2.Percent = 50.0;
		List<PageSteps.Item> list2 = PlanOf(pdf, pageStep2);
		(double, double) tuple = MmOf(list2[0]);
		Check(tuple.Item1 == 45.0 && tuple.Item2 == 27.0, "scale 50 %", MmOf(list2[0]));
		PageStep pageStep3 = PageSteps.New("scale");
		pageStep3.ScaleBy = 1;
		pageStep3.WidthMm = 45.0;
		pageStep3.HeightMm = 45.0;
		list2 = PlanOf(pdf, pageStep3);
		tuple = MmOf(list2[0]);
		int ok;
		if (tuple.Item1 == 45.0 && tuple.Item2 == 27.0)
		{
			tuple = MmOf(list2[1]);
			ok = ((tuple.Item1 == 27.0 && tuple.Item2 == 45.0) ? 1 : 0);
		}
		else
		{
			ok = 0;
		}
		Check((byte)ok != 0, "fit in 45 × 45 keeps the proportions", string.Join(", ", list2.Select(MmOf)));
		PageStep pageStep4 = PageSteps.New("same");
		pageStep4.WidthMm = 85.0;
		pageStep4.HeightMm = 50.0;
		list2 = PlanOf(pdf, pageStep4);
		Check(list2.All((PageSteps.Item x) =>
		{
			(double, double) tuple2 = MmOf(x);
			return tuple2.Item1 == 85.0 && tuple2.Item2 == 50.0;
		}) && Math.Abs(list2[0].Scale - 1.0) < 1E-09, "same size: every page 85 × 50, art not scaled", string.Join(", ", list2.Select(MmOf)));
		string text = Numbered(dir, "trimmed.pdf", 2, (int _) => (W: 96.0, H: 60.0), trim: true);
		List<PageSteps.PageBox> list3 = PageSteps.ReadBoxes(text);
		XRect? trim = list3[0].Trim;
		int ok2;
		if (trim.HasValue)
		{
			XRect valueOrDefault = trim.GetValueOrDefault();
			if (Math.Abs(valueOrDefault.Width / 2.834645669291339 - 90.0) < 0.1)
			{
				ok2 = ((Math.Abs(valueOrDefault.X / 2.834645669291339 - 3.0) < 0.1) ? 1 : 0);
				goto IL_0459;
			}
		}
		ok2 = 0;
		goto IL_0459;
		IL_0459:
		Check((byte)ok2 != 0, "the trim box is read (90 × 54 at 3 mm)", list3[0].Trim);
		PageStep pageStep5 = PageSteps.New("size");
		pageStep5.BleedFrom = 2;
		tuple = MmOf(PlanOf(text, pageStep5)[0]);
		Check(tuple.Item1 == 90.0 && tuple.Item2 == 54.0, "cut size from the trim box, no bleed: 90 × 54", MmOf(PlanOf(text, pageStep5)[0]));
		pageStep5.BleedFrom = 0;
		pageStep5.BleedMm = 2.0;
		tuple = MmOf(PlanOf(text, pageStep5)[0]);
		Check(tuple.Item1 == 94.0 && tuple.Item2 == 58.0, "…with 2 mm bleed from the file: 94 × 58", MmOf(PlanOf(text, pageStep5)[0]));
		pageStep5.CutFrom = 1;
		pageStep5.BleedFrom = 2;
		tuple = MmOf(PlanOf(text, pageStep5)[0]);
		Check(tuple.Item1 == 96.0 && tuple.Item2 == 60.0, "whole page: 96 × 60", MmOf(PlanOf(text, pageStep5)[0]));
		string pdf2 = Numbered(dir, "plain.pdf", 1, (int _) => (W: 90.0, H: 54.0));
		pageStep5.CutFrom = 0;
		pageStep5.BleedFrom = 2;
		tuple = MmOf(PlanOf(pdf2, pageStep5)[0]);
		Check(tuple.Item1 == 90.0 && tuple.Item2 == 54.0, "no trim box in the file: the whole page is the cut size", MmOf(PlanOf(pdf2, pageStep5)[0]));
		string pdf3 = Numbered(dir, "sheet.pdf", 1, (int _) => (W: 200.0, H: 100.0));
		PageStep pageStep6 = PageSteps.New("slice");
		pageStep6.Rows = 2;
		pageStep6.Columns = 2;
		List<PageSteps.Item> list4 = PlanOf(pdf3, pageStep6);
		Check(list4.Count == 4 && list4.All((PageSteps.Item x) =>
		{
			(double, double) tuple2 = MmOf(x);
			return tuple2.Item1 == 100.0 && tuple2.Item2 == 50.0;
		}) && Math.Abs(list4[1].X / 2.834645669291339 - 100.0) < 0.1 && Math.Abs(list4[2].Y / 2.834645669291339 - 50.0) < 0.1, "cut a 200 × 100 sheet back into 4 pages of 100 × 50, left to right, top to bottom", string.Join(", ", list4.Select((PageSteps.Item x) => (MmOf(x), Math.Round(x.X / 2.834645669291339), Math.Round(x.Y / 2.834645669291339)))));
		PageStep pageStep7 = PageSteps.New("turn");
		pageStep7.Which = 0;
		pageStep7.Degrees = 90;
		list4 = PlanOf(pdf3, pageStep7, pageStep6);
		Check(list4.Count == 4 && list4.All((PageSteps.Item x) =>
		{
			(double, double) tuple2 = MmOf(x);
			return tuple2.Item1 == 50.0 && tuple2.Item2 == 100.0;
		}), "turned first, then cut: pieces follow the turned page", string.Join(", ", list4.Select(MmOf)));
		(string, string)[] kinds = PageSteps.Kinds;
		for (int num = 0; num < kinds.Length; num++)
		{
			string item = kinds[num].Item1;
			PageStep pageStep8 = PageSteps.New(item);
			Check(pageStep8.Kind == item && PageSteps.Summary(pageStep8).Length > 0, "step “" + PageSteps.Title(item) + "” has a summary: " + PageSteps.Summary(pageStep8));
		}
	}

	private static SKColor Px(string pdf, int page, double xMm, double yMm, int dpi = 72)
	{
		using SKBitmap sKBitmap = Conversion.ToImage(File.ReadAllBytes(pdf), page, null, new RenderOptions(dpi));
		int x = (int)Math.Clamp(xMm / 25.4 * (double)dpi, 0.0, sKBitmap.Width - 1);
		int y = (int)Math.Clamp(yMm / 25.4 * (double)dpi, 0.0, sKBitmap.Height - 1);
		return sKBitmap.GetPixel(x, y);
	}

	private static bool Red(SKColor c)
	{
		if (c.Red > 200 && c.Green < 60)
		{
			return c.Blue < 60;
		}
		return false;
	}

	private static void Pixels(string dir)
	{
		string src = Numbered(dir, "pix.pdf", 2, (int i) =>
		{
			(int, int) tuple = ((i == 2) ? (54, 90) : (90, 54));
			return ((double W, double H))(W: tuple.Item1, H: tuple.Item2);
		});
		string text = Path.Combine(dir, "pix_out.pdf");
		PageStep pageStep = PageSteps.New("turn");
		int num = PageSteps.Apply(src, new PageStep[1] { pageStep }, text);
		Check(num == 2, "apply writes 2 pages", num);
		using (PdfDocument pdfDocument = PdfReader.Open(text, PdfDocumentOpenMode.Import))
		{
			Check(Math.Abs(pdfDocument.Pages[1].Width.Point / 2.834645669291339 - 90.0) < 0.2 && Math.Abs(pdfDocument.Pages[1].Height.Point / 2.834645669291339 - 54.0) < 0.2, "the turned page is 90 × 54 mm", (pdfDocument.Pages[1].Width.Point / 2.834645669291339, pdfDocument.Pages[1].Height.Point / 2.834645669291339));
		}
		Check(Red(Px(text, 0, 4.0, 4.0)), "page 1 untouched: red corner top left", Px(text, 0, 4.0, 4.0));
		Check(Red(Px(text, 1, 86.0, 4.0)) && !Red(Px(text, 1, 4.0, 4.0)), "turned 90° clockwise: the red corner is now top right", (Px(text, 1, 86.0, 4.0), Px(text, 1, 4.0, 4.0)));
		string src2 = Numbered(dir, "mir.pdf", 1, (int _) => (W: 90.0, H: 54.0));
		PageStep pageStep2 = PageSteps.New("size");
		pageStep2.BleedFrom = 1;
		pageStep2.BleedMm = 3.0;
		string text2 = Path.Combine(dir, "mir_out.pdf");
		PageSteps.Apply(src2, new PageStep[1] { pageStep2 }, text2);
		Check(Red(Px(text2, 0, 1.5, 6.0, 144)) && Red(Px(text2, 0, 6.0, 1.5, 144)) && Red(Px(text2, 0, 1.5, 1.5, 144)), "mirrored bleed: the left, top and corner strips continue the red corner", (Px(text2, 0, 1.5, 6.0, 144), Px(text2, 0, 6.0, 1.5, 144)));
		Check(!Red(Px(text2, 0, 94.5, 6.0, 144)), "…and the right strip mirrors the right edge (no red)", Px(text2, 0, 94.5, 6.0, 144));
		using (PdfDocument pdfDocument2 = PdfReader.Open(text2, PdfDocumentOpenMode.Import))
		{
			Check(Math.Abs(pdfDocument2.Pages[0].TrimBox.Width / 2.834645669291339 - 90.0) < 0.2, "the page with bleed keeps a 90 mm trim box", pdfDocument2.Pages[0].TrimBox.Width / 2.834645669291339);
		}
		string src3 = Numbered(dir, "tb.pdf", 1, (int _) => (W: 96.0, H: 60.0), trim: true);
		PageStep pageStep3 = PageSteps.New("size");
		pageStep3.BleedFrom = 0;
		pageStep3.BleedMm = 2.0;
		string text3 = Path.Combine(dir, "tb_out.pdf");
		PageSteps.Apply(src3, new PageStep[1] { pageStep3 }, text3);
		SKColor item = Px(text3, 0, 1.0, 20.0, 144);
		Check(item.Red > 240 && item.Green > 240 && item.Blue > 240 && Red(Px(text3, 0, 4.0, 4.0, 144)), "bleed from the file: the file's own edge shows, the art starts 2 mm in", (item, Px(text3, 0, 4.0, 4.0, 144)));
		string src4 = Numbered(dir, "sl.pdf", 1, (int _) => (W: 200.0, H: 100.0));
		PageStep pageStep4 = PageSteps.New("slice");
		string text4 = Path.Combine(dir, "sl_out.pdf");
		Check(PageSteps.Apply(src4, new PageStep[1] { pageStep4 }, text4) == 4 && Red(Px(text4, 0, 4.0, 4.0)) && !Red(Px(text4, 3, 4.0, 4.0)), "cut back: the first piece has the corner, the last does not");
		PageStep pageStep5 = PageSteps.New("keep");
		pageStep5.Pages = "99";
		string text5 = Path.Combine(dir, "none.pdf");
		try
		{
			PageSteps.Apply(src4, new PageStep[1] { pageStep5 }, text5);
			Check(ok: false, "no pages left must stop");
		}
		catch (InvalidOperationException ex)
		{
			Check(!File.Exists(text5) && ex.Message.Contains("Pages to use"), "no pages left: stops with a message that says where to look", ex.Message);
		}
	}

	private static void Presets(string dir, string eight)
	{
		Preset? preset = JsonSerializer.Deserialize<Preset>(JsonSerializer.Serialize(new Preset
		{
			Id = "t",
			Name = "Steps test",
			Mode = 0,
			Rows = 2.0,
			Columns = 2.0,
			SheetIndex = -1,
			CustomW = 330.0,
			CustomH = 480.0,
			PageSteps = new List<PageStep>
			{
				new PageStep
				{
					Kind = "keep",
					Pages = "1-4"
				},
				new PageStep
				{
					Kind = "cback",
					CommonPage = 0
				}
			}
		}));
		List<PageStep> pageSteps = preset.PageSteps;
		Check(pageSteps != null && pageSteps.Count == 2 && pageSteps[0].Pages == "1-4" && pageSteps[1].Kind == "cback", "a preset keeps its page steps through save and load");
		Preset preset2 = JsonSerializer.Deserialize<Preset>("{\"Name\":\"old\",\"Rows\":2,\"Columns\":3}");
		Check(preset2.PageSteps == null && !PageSteps.Any(preset2.PageSteps), "a preset from before 8.5 has no page steps");
		string text = Path.Combine(dir, "run_in.pdf");
		File.Copy(eight, text, overwrite: true);
		PresetRunner.RunResult runResult = PresetRunner.RunWith(preset, text, new PresetRunner.RunOptions
		{
			OutDir = Path.Combine(dir, "out"),
			NamePattern = "{name}_{preset}_{pages}p",
			Source = "batch"
		});
		Check(runResult.Ok && File.Exists(runResult.OutPath) && Path.GetFileName(runResult.OutPath) == "run_in_Steps test_6p.pdf", "the runner uses the steps (1-4 + common back = 6 pages) and the name pattern", (runResult.Ok, runResult.Message, Path.GetFileName(runResult.OutPath)));
		Check(runResult.Ok && runResult.Message.StartsWith("2 sheet"), "…6 pages 2 × 2 one side = 2 sheets", runResult.Message);
		PresetRunner.RunResult runResult2 = PresetRunner.RunWith(preset, text, new PresetRunner.RunOptions
		{
			OutDir = Path.Combine(dir, "out"),
			NamePattern = "{name}_{preset}_{pages}p",
			Source = "batch"
		});
		Check(runResult2.Ok && Path.GetFileName(runResult2.OutPath) == "run_in_Steps test_6p (2).pdf", "the same name again gets a number, never replaces", Path.GetFileName(runResult2.OutPath));
		Check(File.Exists(text) && new FileInfo(text).Length == new FileInfo(eight).Length, "the original PDF is never changed");
		Check(!Directory.GetFiles(TempFiles.Dir, "fix_" + Environment.ProcessId + "_*").Any(), "the stepped copy is gone after the run");
	}
}
