using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose;

public static class GangRender
{
	internal static MarkReport? LastPreviewMarks { get; private set; }

	private static void DrawDesign(XGraphics g, GangDesign d, double x, double y, double w, double h, int rot)
	{
		if (rot == 0)
		{
			if (d.Form != null)
			{
				Src.Draw(g, d.Form, x, y, w, h);
			}
			else if (d.Image != null)
			{
				g.DrawImage(d.Image, x, y, w, h);
			}
			return;
		}
		XGraphicsState state = g.Save();
		double num = x + w / 2.0;
		double num2 = y + h / 2.0;
		g.RotateAtTransform(rot, new XPoint(num, num2));
		if (rot == 90 || rot == 270)
		{
			if (d.Form != null)
			{
				Src.Draw(g, d.Form, num - h / 2.0, num2 - w / 2.0, h, w);
			}
			else if (d.Image != null)
			{
				g.DrawImage(d.Image, num - h / 2.0, num2 - w / 2.0, h, w);
			}
		}
		else if (d.Form != null)
		{
			Src.Draw(g, d.Form, x, y, w, h);
		}
		else if (d.Image != null)
		{
			g.DrawImage(d.Image, x, y, w, h);
		}
		g.Restore(state);
	}

	private static (MarkSheet Sheet, List<SheetMark> Marks) MarksFor(GangRun.SheetResult result, double sheetWpt, double sheetHpt, IReadOnlyList<SheetMark>? marks, bool cropTicks, bool regMarks, bool colorBar, bool dieMarks, bool preview, string fileName, int designs)
	{
		List<SheetMark> list = ((marks == null) ? MarkSet.FromLegacy(outer: false, inner: false, regMarks, colorBar, null) : MarkSet.Clone(marks));
		if (cropTicks && !list.Any((SheetMark m) => m.On && m.Kind == "crop"))
		{
			SheetMark sheetMark = MarkKinds.New("crop");
			sheetMark.LengthMm = 4.0;
			sheetMark.DistanceMm = 1.5;
			sheetMark.LineWidthPt = 0.5;
			sheetMark.Ink = 1;
			list.Insert(0, sheetMark);
		}
		List<XRect> list2 = new List<XRect>();
		foreach (GangPlacement placement in result.Placements)
		{
			list2.Add(new XRect(placement.X, placement.Y, placement.W, placement.H));
		}
		DateTime now = DateTime.Now;
		Dictionary<string, string> v = new Dictionary<string, string>
		{
			["filename"] = fileName,
			["date"] = now.ToString("dd-MM-yyyy"),
			["time"] = now.ToString("HH:mm"),
			["pages"] = designs.ToString(),
			["sheets"] = "1",
			["sheet"] = "1",
			["side"] = "Front",
			["layout"] = "Gang up",
			["sheetsize"] = string.Format(CultureInfo.InvariantCulture, "{0:0.#} × {1:0.#} mm", sheetWpt / 72.0 * 25.4, sheetHpt / 72.0 * 25.4),
			["copies"] = result.Placements.Count.ToString(),
			["inks"] = "CMYK"
		};
		return (Sheet: new MarkSheet
		{
			W = sheetWpt,
			H = sheetHpt,
			Pieces = list2,
			Grid = false,
			Preview = preview,
			DieCorners = dieMarks,
			Vars = (string t) => SheetMarks.Expand(t, v)
		}, Marks: list);
	}

	public static (double CanvasWpt, double CanvasHpt) BuildPreview(IReadOnlyList<GangDesign> designs, GangRun.SheetResult result, double sheetWpt, double sheetHpt, string outPath, bool regMarks = false, bool colorBar = false, bool dieMarks = false, IReadOnlyList<SheetMark>? marks = null, string fileName = "")
	{
		double num = Units.MmToPt(10.0);
		double num2 = sheetWpt + 2.0 * num;
		double num3 = sheetHpt + 2.0 * num;
		using PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromPoint(num2);
		pdfPage.Height = XUnit.FromPoint(num3);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(233, 233, 235)), 0.0, 0.0, num2, num3);
			for (int num4 = 12; num4 >= 1; num4--)
			{
				double num5 = (double)num4 / 12.0;
				double num6 = 12.0 * num5;
				byte alpha = (byte)(4.0 + 10.0 * (1.0 - num5));
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(alpha, 42, 42, 40)), num - num6, num - num6 + 3.0, sheetWpt + 2.0 * num6, sheetHpt + 2.0 * num6);
			}
			xGraphics.DrawRectangle(XBrushes.White, num, num, sheetWpt, sheetHpt);
			(MarkSheet Sheet, List<SheetMark> Marks) tuple = MarksFor(result, sheetWpt, sheetHpt, marks, cropTicks: false, regMarks, colorBar, dieMarks, preview: true, fileName, designs.Count);
			MarkSheet item = tuple.Sheet;
			List<SheetMark> item2 = tuple.Marks;
			InkWriter inkWriter = new InkWriter(pdfPage);
			SheetMarks.Draw(xGraphics, num, num, item, item2, inkWriter, under: true);
			XPen pen = new XPen(XColor.FromArgb(0, 134, 139), 0.8)
			{
				DashStyle = XDashStyle.Dash
			};
			foreach (GangPlacement placement in result.Placements)
			{
				if (placement.Id >= 0 && placement.Id < designs.Count)
				{
					DrawDesign(xGraphics, designs[placement.Id], num + placement.X, num + placement.Y, placement.W, placement.H, placement.Rotation);
					xGraphics.DrawRectangle(pen, num + placement.X, num + placement.Y, placement.W, placement.H);
				}
			}
			LastPreviewMarks = SheetMarks.Draw(xGraphics, num, num, item, item2, inkWriter, under: false);
			if (dieMarks)
			{
				List<(double, double, double, double)> pieces = result.Placements.Select((GangPlacement p) => (X: p.X, Y: p.Y, W: p.W, H: p.H)).ToList();
				DieMarks.DrawCollisions(xGraphics, num, num, sheetWpt, sheetHpt, pieces);
				DieMarks.DrawKeepOut(xGraphics, num, num, sheetWpt, sheetHpt, pieces);
				DieMarks.Draw(xGraphics, num, num, sheetWpt, sheetHpt);
			}
			xGraphics.DrawRectangle(new XPen(XColor.FromArgb(136, 136, 136), 1.0), num, num, sheetWpt, sheetHpt);
			inkWriter.Flush(xGraphics);
		}
		pdfDocument.Save(outPath);
		return (CanvasWpt: num2, CanvasHpt: num3);
	}

	public static void Export(IReadOnlyList<GangDesign> designs, GangRun.SheetResult result, double sheetWpt, double sheetHpt, string outPath, bool cropTicks, bool regMarks = false, bool colorBar = false, bool dieMarks = false, IReadOnlyList<SheetMark>? marks = null, string fileName = "")
	{
		using PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromPoint(sheetWpt);
		pdfPage.Height = XUnit.FromPoint(sheetHpt);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			(MarkSheet Sheet, List<SheetMark> Marks) tuple = MarksFor(result, sheetWpt, sheetHpt, marks, cropTicks, regMarks, colorBar, dieMarks, preview: false, fileName, designs.Count);
			MarkSheet item = tuple.Sheet;
			List<SheetMark> item2 = tuple.Marks;
			InkWriter inkWriter = new InkWriter(pdfPage);
			SheetMarks.Draw(xGraphics, 0.0, 0.0, item, item2, inkWriter, under: true);
			foreach (GangPlacement placement in result.Placements)
			{
				if (placement.Id >= 0 && placement.Id < designs.Count)
				{
					DrawDesign(xGraphics, designs[placement.Id], placement.X, placement.Y, placement.W, placement.H, placement.Rotation);
				}
			}
			SheetMarks.Draw(xGraphics, 0.0, 0.0, item, item2, inkWriter, under: false);
			if (dieMarks)
			{
				DieMarks.Draw(xGraphics, 0.0, 0.0, sheetWpt, sheetHpt);
			}
			inkWriter.Flush(xGraphics);
		}
		pdfDocument.Save(outPath);
	}
}
