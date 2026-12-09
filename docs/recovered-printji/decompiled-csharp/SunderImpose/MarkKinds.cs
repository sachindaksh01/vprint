using System.Linq;

namespace SunderImpose;

public static class MarkKinds
{
	public sealed record Info(string Id, string Title, string Group, string Glyph, string Colour);

	public static readonly Info[] All = new Info[11]
	{
		new Info("crop", "Crop marks", "Cutting", "\ue7a8", "#1D1D1F"),
		new Info("gap", "Gap crop marks", "Cutting", "\ue710", "#3A3A40"),
		new Info("trim", "Trim line", "Cutting", "\ue739", "#008A8F"),
		new Info("perf", "Perforation marks", "Cutting", "\ue76f", "#6B4FD8"),
		new Info("fold", "Folding marks", "Cutting", "\ue736", "#9A5A00"),
		new Info("target", "Registration targets", "Press", "\ue7b7", "#D0006F"),
		new Info("angle", "Angle mark", "Press", "\ue76c", "#C2410C"),
		new Info("bar", "Colour bar", "Press", "\ue790", "#0A8FB8"),
		new Info("text", "Text", "Job information", "\ue8d2", "#0A6CFF"),
		new Info("code", "QR / barcode", "Job information", "\ued14", "#2B2B2E"),
		new Info("pic", "Picture or PDF", "Job information", "\ueb9f", "#1F9D55")
	};

	public static Info Of(string kind)
	{
		return All.FirstOrDefault((Info i) => i.Id == kind) ?? All[0];
	}

	public static SheetMark New(string kind)
	{
		SheetMark sheetMark = new SheetMark
		{
			Kind = kind,
			Name = Of(kind).Title,
			On = true
		};
		switch (kind)
		{
		case "crop":
			sheetMark.Where = 2;
			sheetMark.LengthMm = 4.0;
			sheetMark.DistanceMm = 2.0;
			sheetMark.LineWidthPt = 0.25;
			sheetMark.Ink = 0;
			break;
		case "gap":
			sheetMark.LengthMm = 1.6;
			sheetMark.LineWidthPt = 0.25;
			sheetMark.Ink = 0;
			break;
		case "trim":
			sheetMark.LineWidthPt = 0.1;
			sheetMark.Ink = 1;
			sheetMark.OutsideOnly = false;
			sheetMark.SkipEmpty = true;
			break;
		case "perf":
			sheetMark.LengthMm = 6.0;
			sheetMark.DistanceMm = 2.0;
			sheetMark.LineWidthPt = 0.3;
			sheetMark.Dashed = true;
			sheetMark.Positions = "50";
			sheetMark.Ink = 0;
			break;
		case "fold":
			sheetMark.LengthMm = 4.0;
			sheetMark.DistanceMm = 2.0;
			sheetMark.LineWidthPt = 0.3;
			sheetMark.Dashed = true;
			sheetMark.Ink = 0;
			break;
		case "target":
			sheetMark.Style = 0;
			sheetMark.Spots = 0;
			sheetMark.SizeMm = 8.0;
			sheetMark.DistanceMm = 6.0;
			sheetMark.LineWidthPt = 0.4;
			sheetMark.Ink = 0;
			break;
		case "angle":
			sheetMark.Spots = 2;
			sheetMark.SizeMm = 12.0;
			sheetMark.DistanceMm = 8.0;
			sheetMark.Ink = 1;
			break;
		case "bar":
			sheetMark.BarInks = 0;
			sheetMark.Tints = 1;
			sheetMark.PatchWmm = 6.0;
			sheetMark.PatchHmm = 4.0;
			sheetMark.Edge = 0;
			sheetMark.Along = 1;
			sheetMark.DistanceMm = 2.0;
			sheetMark.Ink = 1;
			break;
		case "text":
			sheetMark.Text = "{filename} · Sheet {sheet} of {sheets} · {side} · {date}";
			sheetMark.FontPt = 8.0;
			sheetMark.Pos = 6;
			sheetMark.Ink = 1;
			sheetMark.FromBlock = false;
			sheetMark.Name = "Job slug";
			break;
		case "code":
			sheetMark.Text = "{filename} {sheet}";
			sheetMark.CodeType = 0;
			sheetMark.SizeMm = 12.0;
			sheetMark.Pos = 2;
			sheetMark.Ink = 1;
			sheetMark.Name = "QR code";
			break;
		case "pic":
			sheetMark.SizeMm = 30.0;
			sheetMark.Pos = 8;
			sheetMark.Ink = 1;
			break;
		}
		return sheetMark;
	}
}
