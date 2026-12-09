using System;

namespace SunderImpose;

public sealed class BorderFillSettings
{
	public string Fill { get; set; } = "match";

	public double Smooth { get; set; } = 45.0;

	public string Color1 { get; set; } = "";

	public string Color2 { get; set; } = "";

	public int GradientDir { get; set; }

	public double TrimTopMm { get; set; }

	public double TrimBottomMm { get; set; }

	public double TrimLeftMm { get; set; }

	public double TrimRightMm { get; set; }

	public BorderFillSettings Clone()
	{
		return (BorderFillSettings)MemberwiseClone();
	}

	public bool SameAs(BorderFillSettings o)
	{
		if (Fill == o.Fill && Math.Abs(Smooth - o.Smooth) < 0.01 && Color1 == o.Color1 && Color2 == o.Color2 && GradientDir == o.GradientDir && Math.Abs(TrimTopMm - o.TrimTopMm) < 0.001 && Math.Abs(TrimBottomMm - o.TrimBottomMm) < 0.001 && Math.Abs(TrimLeftMm - o.TrimLeftMm) < 0.001)
		{
			return Math.Abs(TrimRightMm - o.TrimRightMm) < 0.001;
		}
		return false;
	}
}
