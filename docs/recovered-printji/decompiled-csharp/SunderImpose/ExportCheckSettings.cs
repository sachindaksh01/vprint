namespace SunderImpose;

public sealed class ExportCheckSettings
{
	public bool Sizes { get; set; } = true;

	public bool Slot { get; set; } = true;

	public bool OffSheet { get; set; } = true;

	public bool Pictures { get; set; } = true;

	public bool Forms { get; set; } = true;

	public bool Rgb { get; set; }

	public bool LowDpi { get; set; }

	public int MinDpi { get; set; } = 200;

	public ExportCheckSettings Clone()
	{
		return (ExportCheckSettings)MemberwiseClone();
	}
}
