using System;
using System.Collections.Generic;
using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class SideBind
{
	public const string ModuleId = "sidebind";

	public static readonly (string Key, string Label)[] Edges = new (string, string)[4]
	{
		("left", "Left"),
		("right", "Right"),
		("top", "Top (pad)"),
		("bottom", "Bottom")
	};

	public static readonly (string Key, string Label)[] Fills = new (string, string)[4]
	{
		("match", "Same colours as the edge"),
		("mirror", "Mirror the design (photos)"),
		("white", "White strip"),
		("colour", "One colour")
	};

	private static string Opposite(string e)
	{
		return e switch
		{
			"left" => "right", 
			"right" => "left", 
			"top" => "bottom", 
			"bottom" => "top", 
			_ => e, 
		};
	}

	public static string EdgeOf(SideBindSettings s, int index)
	{
		bool flag;
		switch (s.Edge)
		{
		case "right":
		case "top":
		case "bottom":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		string text = (flag ? s.Edge : "left");
		if (!s.Duplex || index % 2 != 1 || (!(text == "left") && !(text == "right")))
		{
			return text;
		}
		return Opposite(text);
	}

	private static BorderFitSettings Bf(SideBindSettings s)
	{
		BorderFitSettings borderFitSettings = new BorderFitSettings();
		borderFitSettings.Size = "keep";
		borderFitSettings.BorderMm = Strip(s);
		borderFitSettings.RasterDpi = Math.Clamp(s.RasterDpi, 72, 600);
		BorderFitSettings borderFitSettings2 = borderFitSettings;
		BorderFillSettings borderFillSettings = new BorderFillSettings();
		BorderFillSettings borderFillSettings2 = borderFillSettings;
		string fill;
		switch (s.Fill)
		{
		case "mirror":
			fill = "mirror";
			break;
		case "white":
		case "colour":
			fill = "solid";
			break;
		default:
			fill = "match";
			break;
		}
		borderFillSettings2.Fill = fill;
		borderFillSettings.Smooth = Math.Clamp(s.Smooth, 0.0, 100.0);
		BorderFillSettings borderFillSettings3 = borderFillSettings;
		string color;
		if (s.Fill == "white")
		{
			color = "#FFFFFF";
		}
		else
		{
			color = ((s.Fill == "colour") ? s.Color : "");
		}
		borderFillSettings3.Color1 = color;
		borderFitSettings2.Fill = borderFillSettings;
		return borderFitSettings;
	}

	public static double Strip(SideBindSettings s)
	{
		return Math.Clamp(s.StripMm, 0.0, 100.0);
	}

	public static (double WMm, double HMm, string Edge, double SrcWMm, double SrcHMm) Plan(BorderFit.Item it, SideBindSettings s, int index)
	{
		BorderFitSettings borderFitSettings = Bf(s);
		BorderFit.Plan plan = BorderFit.MakePlan(it, borderFitSettings, borderFitSettings.Fill);
		string text = EdgeOf(s, index);
		double num = Strip(s);
		bool flag = ((text == "left" || text == "right") ? true : false);
		bool flag2 = flag;
		return (WMm: plan.CropW + (flag2 ? num : 0.0), HMm: plan.CropH + (flag2 ? 0.0 : num), Edge: text, SrcWMm: plan.CropW, SrcHMm: plan.CropH);
	}

	public static void Export(IList<BorderFit.Item> items, SideBindSettings s, string outPdf, IProgress<string>? progress = null, int firstIndex = 0, bool preview = false)
	{
		if (items.Count == 0)
		{
			throw new InvalidOperationException("Nothing to export — add a PDF first.");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPdf)) ?? ".");
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "sidebind_" + Guid.NewGuid().ToString("N") + ".pdf");
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		string text2 = outPdf + ".part";
		try
		{
			BorderFitSettings bf = Bf(s);
			BorderFit.Export(items, bf, (int _) => bf.Fill, text, progress, preview);
			using PdfDocument pdfDocument = PdfReader.Open(text, PdfDocumentOpenMode.Modify);
			pdfDocument.Info.Creator = "PrintJi — Side Binding";
			double num = Units.MmToPt(Strip(s));
			for (int num2 = 0; num2 < pdfDocument.PageCount; num2++)
			{
				PdfPage pdfPage = pdfDocument.Pages[num2];
				double point = pdfPage.Width.Point;
				double point2 = pdfPage.Height.Point;
				string text3 = EdgeOf(s, firstIndex + num2);
				if (s.PinMarks && num > 0.0)
				{
					using XGraphics gfx = XGraphics.FromPdfPage(pdfPage, XGraphicsPdfPageOptions.Append);
					DrawPins(gfx, s, text3, point, point2, num);
				}
				double x = num;
				double y = num;
				double x2 = point - num;
				double y2 = point2 - num;
				switch (text3)
				{
				case "left":
					x = 0.0;
					break;
				case "right":
					x2 = point;
					break;
				case "top":
					y2 = point2;
					break;
				default:
					y = 0.0;
					break;
				}
				PdfRectangle trimBox = (pdfPage.CropBox = (pdfPage.MediaBox = new PdfRectangle(new XPoint(x, y), new XPoint(x2, y2))));
				pdfPage.TrimBox = trimBox;
			}
			pdfDocument.Save(text2);
			File.Move(text2, outPdf, overwrite: true);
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
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch
			{
			}
		}
	}

	public static List<(double X1, double Y1, double X2, double Y2)> PinLines(SideBindSettings s, string edge, double W, double H, double b)
	{
		List<(double, double, double, double)> list = new List<(double, double, double, double)>();
		int num = Math.Clamp(s.Pins, 1, 6);
		double num2 = Math.Clamp(Units.MmToPt(s.PinInsetMm), Units.MmToPt(1.0), Math.Max(Units.MmToPt(1.0), b - Units.MmToPt(1.0)));
		double val = Units.MmToPt(6.0);
		bool flag = ((edge == "left" || edge == "right") ? true : false);
		double num3 = (flag ? (H - 2.0 * b) : (W - 2.0 * b));
		val = Math.Min(val, num3 / ((double)num * 2.5));
		for (int i = 0; i < num; i++)
		{
			double num4 = b + num3 * ((double)i + 0.5) / (double)num;
			switch (edge)
			{
			case "left":
				list.Add((num2, num4 - val, num2, num4 + val));
				break;
			case "right":
				list.Add((W - num2, num4 - val, W - num2, num4 + val));
				break;
			case "top":
				list.Add((num4 - val, num2, num4 + val, num2));
				break;
			default:
				list.Add((num4 - val, H - num2, num4 + val, H - num2));
				break;
			}
		}
		return list;
	}

	private static void DrawPins(XGraphics gfx, SideBindSettings s, string edge, double W, double H, double b)
	{
		XPen pen = new XPen(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0), 0.4);
		double num = Units.MmToPt(1.2);
		foreach (var (num2, num3, num4, num5) in PinLines(s, edge, W, H, b))
		{
			gfx.DrawLine(pen, num2, num3, num4, num5);
			if (Math.Abs(num2 - num4) < 0.01)
			{
				gfx.DrawLine(pen, num2 - num, num3, num2 + num, num3);
				gfx.DrawLine(pen, num4 - num, num5, num4 + num, num5);
			}
			else
			{
				gfx.DrawLine(pen, num2, num3 - num, num2, num3 + num);
				gfx.DrawLine(pen, num4, num5 - num, num4, num5 + num);
			}
		}
	}

	public static string Describe(IList<BorderFit.Item> items, SideBindSettings s)
	{
		if (items.Count == 0)
		{
			return "";
		}
		(double, double, string, double, double) tuple = Plan(items[0], s, 0);
		string value = ((s.Duplex && EdgeOf(s, 0) != EdgeOf(s, 1)) ? ("fronts on the " + word(EdgeOf(s, 0)) + ", backs on the " + word(EdgeOf(s, 1))) : ("every page on the " + word(EdgeOf(s, 0))));
		int num = (s.Duplex ? ((items.Count + 1) / 2) : items.Count);
		return $"{items.Count} page{((items.Count == 1) ? "" : "s")} · {num} lea{((num == 1) ? "f" : "ves")} · {tuple.Item4:0.#} × {tuple.Item5:0.#} mm → {tuple.Item1:0.#} × {tuple.Item2:0.#} mm · {Strip(s):0.#} mm for the pins, {value}";
		static string word(string e)
		{
			return e switch
			{
				"left" => "left", 
				"right" => "right", 
				"top" => "top", 
				_ => "bottom", 
			};
		}
	}
}
