namespace SunderImpose;

public sealed class PageStep
{
	public string Kind { get; set; } = "keep";

	public bool On { get; set; } = true;

	public string Pages { get; set; } = "1-end";

	public bool Invert { get; set; }

	public int CutFrom { get; set; }

	public int BleedFrom { get; set; }

	public double BleedMm { get; set; } = 2.0;

	public int ScaleBy { get; set; }

	public double Percent { get; set; } = 100.0;

	public double WidthMm { get; set; } = 90.0;

	public double HeightMm { get; set; } = 54.0;

	public int Which { get; set; } = 2;

	public int Degrees { get; set; } = 90;

	public string Pattern { get; set; } = "2 1";

	public int CommonPage { get; set; }

	public bool AsFront { get; set; }

	public int GroupSize { get; set; } = 2;

	public string GroupOrder { get; set; } = "2 1";

	public int Rows { get; set; } = 2;

	public int Columns { get; set; } = 2;

	public PageStep Clone()
	{
		return (PageStep)MemberwiseClone();
	}
}
