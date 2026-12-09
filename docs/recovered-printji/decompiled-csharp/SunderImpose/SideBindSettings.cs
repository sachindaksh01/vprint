namespace SunderImpose;

public sealed class SideBindSettings
{
	public bool Duplex { get; set; }

	public string Edge { get; set; } = "left";

	public double StripMm { get; set; } = 10.0;

	public string Fill { get; set; } = "match";

	public double Smooth { get; set; } = 45.0;

	public string Color { get; set; } = "";

	public bool PinMarks { get; set; }

	public int Pins { get; set; } = 2;

	public double PinInsetMm { get; set; } = 5.0;

	public int RasterDpi { get; set; } = 200;

	public SideBindSettings Clone()
	{
		return (SideBindSettings)MemberwiseClone();
	}
}
