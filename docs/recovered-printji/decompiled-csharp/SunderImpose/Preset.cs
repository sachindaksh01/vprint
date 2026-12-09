using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class Preset
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public bool InContextMenu { get; set; }

	public bool Factory { get; set; }

	public int Mode { get; set; }

	public double Rows { get; set; } = 1.0;

	public double Columns { get; set; } = 1.0;

	public double Gap { get; set; }

	public double Margin { get; set; }

	public double Copies { get; set; } = 1.0;

	public int Unit { get; set; }

	public int SheetIndex { get; set; }

	public string SheetName { get; set; } = "";

	public double CustomW { get; set; }

	public double CustomH { get; set; }

	public bool Landscape { get; set; }

	public bool Duplex { get; set; }

	public bool GangBackRotate { get; set; }

	public bool ResizeEnabled { get; set; }

	public double ResizeW { get; set; }

	public double ResizeH { get; set; }

	public bool CropOuter { get; set; }

	public bool CropInner { get; set; }

	public bool RegMarks { get; set; }

	public bool ColorBar { get; set; }

	public bool? DieMarks { get; set; }

	public double CreepMm { get; set; }

	public bool RotatePages { get; set; }

	public bool TumbleBack { get; set; }

	public double PressX { get; set; }

	public double PressY { get; set; }

	public double PressRot { get; set; }

	public int PressTarget { get; set; }

	public List<MarkPreset> Marks { get; set; } = new List<MarkPreset>();

	public List<SheetMark>? MarkList { get; set; }

	public double? GapY { get; set; }

	public string GapList { get; set; } = "";

	public bool SideMargins { get; set; }

	public double MarginTop { get; set; }

	public double MarginBottom { get; set; }

	public double MarginLeft { get; set; }

	public double MarginRight { get; set; }

	public int Placement { get; set; }

	public int BlockTurn { get; set; }

	public bool TrimBox { get; set; }

	public string CutFlow { get; set; } = "DRW";

	public bool CutRightToLeft { get; set; }

	public bool CutBottomToTop { get; set; }

	public string FlipRule { get; set; } = "";

	public string ShuffleRule { get; set; } = "";

	public int LayoutCopiesX { get; set; } = 1;

	public int LayoutCopiesY { get; set; } = 1;

	public int SheetOrder { get; set; }

	public int BookletUp { get; set; } = 2;

	public bool PerfectBound { get; set; }

	public int SheetsPerSignature { get; set; } = 1;

	public bool EvenSignatures { get; set; } = true;

	public bool CollatingMarks { get; set; } = true;

	public int BookletPrintAs { get; set; }

	public bool RightToLeft { get; set; }

	public bool BlanksInMiddle { get; set; }

	public int CreepMode { get; set; }

	public double CreepTotalMm { get; set; }

	public List<PageStep>? PageSteps { get; set; }

	public string Kind { get; set; } = "";

	public BorderFitSettings? Border { get; set; }

	[JsonIgnore]
	public bool IsBorder => Kind == "border";

	[JsonIgnore]
	public string FactoryVis
	{
		get
		{
			if (!Factory)
			{
				return "Collapsed";
			}
			return "Visible";
		}
	}

	public string EnsureId()
	{
		if (string.IsNullOrEmpty(Id))
		{
			Id = Guid.NewGuid().ToString("N").Substring(0, 12);
		}
		return Id;
	}
}
