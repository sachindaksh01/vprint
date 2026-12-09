namespace SunderImpose;

public sealed class SheetMark
{
	public string Kind { get; set; } = "crop";

	public string Name { get; set; } = "";

	public bool On { get; set; } = true;

	public int PrintOn { get; set; }

	public int Ink { get; set; } = 1;

	public bool FromBlock { get; set; }

	public int Where { get; set; } = 2;

	public double LengthMm { get; set; } = 4.0;

	public double DistanceMm { get; set; } = 2.0;

	public double LineWidthPt { get; set; } = 0.25;

	public bool SkipEmpty { get; set; } = true;

	public bool OutsideOnly { get; set; } = true;

	public bool Dashed { get; set; }

	public bool Across { get; set; } = true;

	public string Positions { get; set; } = "";

	public bool MirrorBacks { get; set; } = true;

	public int Style { get; set; }

	public int Spots { get; set; }

	public double SizeMm { get; set; } = 8.0;

	public int BarInks { get; set; }

	public int Tints { get; set; } = 1;

	public double PatchWmm { get; set; } = 6.0;

	public double PatchHmm { get; set; } = 4.0;

	public int Edge { get; set; }

	public int Along { get; set; } = 1;

	public bool Tiled { get; set; }

	public string Text { get; set; } = "";

	public double FontPt { get; set; } = 8.0;

	public bool Bold { get; set; }

	public int Pos { get; set; } = 7;

	public int Turn { get; set; }

	public double OffXmm { get; set; }

	public double OffYmm { get; set; }

	public int CodeType { get; set; }

	public string File { get; set; } = "";

	public bool UnderPages { get; set; }

	public SheetMark Clone()
	{
		return (SheetMark)MemberwiseClone();
	}
}
