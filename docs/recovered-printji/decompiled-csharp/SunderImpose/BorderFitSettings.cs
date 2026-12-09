namespace SunderImpose;

public sealed class BorderFitSettings
{
	public string Size { get; set; } = "a4";

	public double CustomWMm { get; set; } = 210.0;

	public double CustomHMm { get; set; } = 297.0;

	public string Orientation { get; set; } = "auto";

	public double BorderMm { get; set; } = 3.0;

	public bool CutMarks { get; set; }

	public int RasterDpi { get; set; } = 200;

	public BorderFillSettings Fill { get; set; } = new BorderFillSettings();

	public BorderFitSettings Clone()
	{
		BorderFitSettings borderFitSettings = (BorderFitSettings)MemberwiseClone();
		borderFitSettings.Fill = Fill.Clone();
		return borderFitSettings;
	}
}
