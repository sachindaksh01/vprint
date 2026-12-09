using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SunderImpose;

public static class MarkSet
{
	public static readonly string[] Starters = new string[4] { "Offset sheet", "Digital cards", "Booklet", "Empty list" };

	public static readonly string[] InkNames = new string[5] { "Reg", "K", "C", "M", "Y" };

	public static readonly string[] InkLong = new string[5] { "Registration (every plate)", "Black (K)", "Cyan (C)", "Magenta (M)", "Yellow (Y)" };

	private static readonly string[] PosNames = new string[9] { "top left", "top centre", "top right", "middle left", "centre", "middle right", "bottom left", "bottom centre", "bottom right" };

	private static readonly string[] CodeNames = new string[4] { "QR", "Data Matrix", "Code 128", "Code 39" };

	private static readonly string[] Corner = new string[4] { "Top left", "Top right", "Bottom left", "Bottom right" };

	private static readonly string[] EdgeNames = new string[4] { "bottom", "top", "left", "right" };

	public static List<SheetMark> Clone(IEnumerable<SheetMark>? list)
	{
		return list?.Select((SheetMark m) => m.Clone()).ToList() ?? new List<SheetMark>();
	}

	public static List<SheetMark> Default()
	{
		SheetMark sheetMark = MarkKinds.New("crop");
		sheetMark.On = false;
		sheetMark.Where = 0;
		SheetMark sheetMark2 = MarkKinds.New("target");
		sheetMark2.On = false;
		SheetMark sheetMark3 = MarkKinds.New("bar");
		sheetMark3.On = false;
		SheetMark sheetMark4 = MarkKinds.New("text");
		sheetMark4.On = false;
		return new List<SheetMark> { sheetMark, sheetMark2, sheetMark3, sheetMark4 };
	}

	public static List<SheetMark> Starter(int which)
	{
		switch (which)
		{
		case 0:
		{
			SheetMark item2 = MarkKinds.New("crop");
			SheetMark item3 = MarkKinds.New("target");
			SheetMark sheetMark5 = MarkKinds.New("bar");
			sheetMark5.BarInks = 2;
			SheetMark sheetMark6 = MarkKinds.New("text");
			sheetMark6.FromBlock = true;
			sheetMark6.Pos = 0;
			SheetMark item4 = MarkKinds.New("angle");
			return new List<SheetMark> { item2, item3, sheetMark5, sheetMark6, item4 };
		}
		case 1:
		{
			SheetMark sheetMark3 = MarkKinds.New("crop");
			sheetMark3.Ink = 1;
			sheetMark3.Where = 2;
			SheetMark sheetMark4 = MarkKinds.New("text");
			sheetMark4.Text = "{filename} · {sheet}/{sheets} · {date}";
			sheetMark4.FontPt = 6.0;
			return new List<SheetMark> { sheetMark3, sheetMark4 };
		}
		case 2:
		{
			SheetMark sheetMark = MarkKinds.New("crop");
			sheetMark.Where = 0;
			SheetMark item = MarkKinds.New("fold");
			SheetMark sheetMark2 = MarkKinds.New("text");
			sheetMark2.Text = "{filename} · Sheet {sheet} of {sheets} · {side}";
			return new List<SheetMark> { sheetMark, item, sheetMark2 };
		}
		default:
			return new List<SheetMark>();
		}
	}

	public static List<SheetMark> FromLegacy(bool outer, bool inner, bool reg, bool bar, IEnumerable<(string Text, double Font, int Pos, int Rot, double OffX, double OffY)>? lines)
	{
		List<SheetMark> list = new List<SheetMark>();
		if (outer | inner)
		{
			SheetMark sheetMark = MarkKinds.New("crop");
			sheetMark.Where = ((outer & inner) ? 2 : ((!outer) ? 1 : 0));
			sheetMark.LengthMm = 4.0;
			sheetMark.DistanceMm = 2.0;
			sheetMark.LineWidthPt = 0.5;
			sheetMark.Ink = 1;
			sheetMark.SkipEmpty = false;
			list.Add(sheetMark);
		}
		if (reg)
		{
			SheetMark sheetMark2 = MarkKinds.New("target");
			sheetMark2.SizeMm = 6.8;
			sheetMark2.DistanceMm = 5.0;
			sheetMark2.LineWidthPt = 0.6;
			list.Add(sheetMark2);
		}
		if (bar)
		{
			SheetMark sheetMark3 = MarkKinds.New("bar");
			sheetMark3.Tints = 2;
			sheetMark3.DistanceMm = 2.0;
			list.Add(sheetMark3);
		}
		if (lines != null)
		{
			foreach (var line in lines)
			{
				if (!string.IsNullOrWhiteSpace(line.Text))
				{
					SheetMark sheetMark4 = MarkKinds.New("text");
					sheetMark4.Name = "Text";
					sheetMark4.Text = line.Text;
					sheetMark4.FontPt = ((line.Font <= 0.0) ? 8.0 : line.Font);
					sheetMark4.Pos = Math.Clamp(line.Pos, 0, 8);
					sheetMark4.Turn = Math.Clamp(line.Rot, 0, 3);
					sheetMark4.OffXmm = line.OffX;
					sheetMark4.OffYmm = line.OffY;
					sheetMark4.FromBlock = false;
					list.Add(sheetMark4);
				}
			}
		}
		return list;
	}

	public static List<SheetMark> FromLegacy(ImpositionSettings s)
	{
		return FromLegacy(s.CropMarksOuter, s.CropMarksInner, s.RegistrationMarks, s.ColorBar, s.Marks?.Select((TextMark m) => (Text: m.Text, FontSizePt: m.FontSizePt, (int)m.Position, m.Rotation / 90, OffsetXMm: m.OffsetXMm, OffsetYMm: m.OffsetYMm)));
	}

	public static List<SheetMark> FromPreset(Preset p)
	{
		List<SheetMark> markList = p.MarkList;
		if (markList == null)
		{
			return FromLegacy(p.CropOuter, p.CropInner, p.RegMarks, p.ColorBar, p.Marks?.Select((MarkPreset m) => (Text: m.Text, Font: m.Font, Pos: m.Pos, Rot: m.Rot, OffX: m.OffX, OffY: m.OffY)));
		}
		return Clone(markList);
	}

	public static void ToPreset(Preset p, IReadOnlyList<SheetMark> list)
	{
		p.MarkList = Clone(list);
		List<SheetMark> source = list.Where((SheetMark m) => m.On).ToList();
		p.CropOuter = source.Any((SheetMark m) => m.Kind == "crop" && m.Where != 1);
		p.CropInner = source.Any((SheetMark m) => m.Kind == "crop" && m.Where != 0);
		p.RegMarks = source.Any((SheetMark m) => m.Kind == "target");
		p.ColorBar = source.Any((SheetMark m) => m.Kind == "bar");
		p.Marks = (from m in source
			where m.Kind == "text" && !string.IsNullOrWhiteSpace(m.Text)
			select new MarkPreset
			{
				Text = m.Text,
				Font = m.FontPt,
				Pos = m.Pos,
				Rot = m.Turn,
				OffX = m.OffXmm,
				OffY = m.OffYmm
			}).ToList();
	}

	public static bool NeedsSpotInks(IEnumerable<SheetMark>? list)
	{
		return list?.Any((SheetMark m) =>
		{
			bool flag = m.On;
			if (flag)
			{
				bool flag2 = m.Kind == "bar" && m.BarInks > 0;
				if (!flag2)
				{
					string kind = m.Kind;
					bool flag3 = ((kind == "text" || kind == "code") ? true : false);
					flag2 = flag3 && Regex.IsMatch(m.Text ?? "", "[\\{\\(](inks|spots|spot-colors)[\\}\\)]", RegexOptions.IgnoreCase);
				}
				flag = flag2;
			}
			return flag;
		}) ?? false;
	}

	public static string Summary(SheetMark m)
	{
		string text = InkNames[Math.Clamp(m.Ink, 0, 4)];
		string text2 = m.Kind switch
		{
			"crop" => $"{((m.Where == 0) ? "Outer" : ((m.Where == 1) ? "Inner" : "Outer + inner"))} · {N(m.LengthMm)} mm · {text}", 
			"gap" => "Crosses in the gaps · " + N(m.LengthMm) + " mm · " + text, 
			"trim" => $"{N(m.LineWidthPt)} pt · {(m.OutsideOnly ? "outer edge" : "every page")} · {text}", 
			"perf" => $"{(m.Across ? "Across" : "Down")} at {(string.IsNullOrWhiteSpace(m.Positions) ? "—" : m.Positions.Trim())} mm · {(m.Dashed ? "dashed" : "dotted")}", 
			"fold" => "Spine of each spread · " + N(m.LengthMm) + " mm", 
			"target" => ((m.Style == 1) ? "Bull's-eye" : ((m.Style == 2) ? "Star" : "Registration")) + " · " + ((m.Spots == 1) ? "corners" : ((m.Spots == 2) ? "edges + corners" : "edge middles")), 
			"angle" => Corner[Math.Clamp(m.Spots, 0, 3)] + " · " + N(m.SizeMm) + " mm", 
			"bar" => ((m.BarInks == 1) ? "File's spot inks" : ((m.BarInks == 2) ? "CMYK + spot inks" : "CMYK")) + " · " + EdgeNames[Math.Clamp(m.Edge, 0, 3)], 
			"text" => string.IsNullOrWhiteSpace(m.Text) ? "No text yet" : m.Text.Trim(), 
			"code" => CodeNames[Math.Clamp(m.CodeType, 0, 3)] + " · " + (string.IsNullOrWhiteSpace(m.Text) ? "no contents" : m.Text.Trim()), 
			"pic" => string.IsNullOrWhiteSpace(m.File) ? "No file chosen" : Path.GetFileName(m.File), 
			_ => "", 
		};
		if (m.PrintOn == 1)
		{
			text2 += " · fronts";
		}
		else if (m.PrintOn == 2)
		{
			text2 += " · backs";
		}
		return text2;
		static string N(double v)
		{
			return v.ToString("0.##", CultureInfo.InvariantCulture);
		}
	}

	public static string PosName(int pos)
	{
		return PosNames[Math.Clamp(pos, 0, 8)];
	}
}
