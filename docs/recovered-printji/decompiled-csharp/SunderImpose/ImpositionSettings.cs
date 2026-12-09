using System.Collections.Generic;

namespace SunderImpose;

public sealed class ImpositionSettings
{
	public double SheetWidthMm { get; set; } = 297.0;

	public double SheetHeightMm { get; set; } = 420.0;

	public LayoutMode LayoutMode { get; set; }

	public int Rows { get; set; } = 1;

	public int Columns { get; set; } = 1;

	public double GapMm { get; set; }

	public double MarginMm { get; set; }

	public bool Landscape { get; set; }

	public ScaleMode ScaleMode { get; set; }

	public bool CropMarksOuter { get; set; }

	public bool CropMarksInner { get; set; }

	public bool RotatePages { get; set; }

	public bool RegistrationMarks { get; set; }

	public bool ColorBar { get; set; }

	public bool DieCutMarks { get; set; }

	public double CreepMm { get; set; }

	public bool Duplex { get; set; }

	public int Copies { get; set; } = 1;

	public bool GangBackRotate { get; set; }

	public bool TumbleBack { get; set; }

	public double PressOffsetXMm { get; set; }

	public double PressOffsetYMm { get; set; }

	public double PressRotateDeg { get; set; }

	public int PressTarget { get; set; }

	public bool ResizeEnabled { get; set; }

	public double ResizeWidthMm { get; set; }

	public double ResizeHeightMm { get; set; }

	public string FileName { get; set; } = "";

	public List<TextMark> Marks { get; set; } = new List<TextMark>();

	public List<SheetMark>? MarkList { get; set; }

	public List<SpotInk>? SpotInks { get; set; }

	public double GapYMm { get; set; } = double.NaN;

	public string GapList { get; set; } = "";

	public bool SideMargins { get; set; }

	public double MarginTopMm { get; set; }

	public double MarginBottomMm { get; set; }

	public double MarginLeftMm { get; set; }

	public double MarginRightMm { get; set; }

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

	public string UsageTags()
	{
		string text = "";
		if (LayoutMode == LayoutMode.SaddleStitch && (BookletUp > 2 || PerfectBound || BookletPrintAs != 0 || RightToLeft || BlanksInMiddle))
		{
			text = text + " · booklet:" + BookletUp + (PerfectBound ? "pb" : "ss") + ((BookletPrintAs == 1) ? "-turn" : ((BookletPrintAs == 2) ? "-tumble" : ""));
		}
		if (Placement == 0 && BlockTurn == 0 && !SideMargins && !TrimBox && double.IsNaN(GapYMm) && string.IsNullOrWhiteSpace(GapList) && string.IsNullOrWhiteSpace(FlipRule) && string.IsNullOrWhiteSpace(ShuffleRule) && LayoutCopiesX <= 1 && LayoutCopiesY <= 1 && SheetOrder == 0 && (LayoutMode != LayoutMode.CutStack || (!(CutFlow != "DRW") && !CutRightToLeft && !CutBottomToTop)))
		{
			return text;
		}
		return text + " · layout+";
	}
}
