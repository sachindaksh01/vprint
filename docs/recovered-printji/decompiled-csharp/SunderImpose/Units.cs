namespace SunderImpose;

public static class Units
{
	public const double MmPerInch = 25.4;

	public const double MmPerCm = 10.0;

	public const double PtPerMm = 2.834645669291339;

	public static double ToMm(double value, LengthUnit unit)
	{
		return unit switch
		{
			LengthUnit.Millimeter => value, 
			LengthUnit.Centimeter => value * 10.0, 
			LengthUnit.Inch => value * 25.4, 
			LengthUnit.Point => value / 2.834645669291339, 
			_ => value, 
		};
	}

	public static double FromMm(double mm, LengthUnit unit)
	{
		return unit switch
		{
			LengthUnit.Millimeter => mm, 
			LengthUnit.Centimeter => mm / 10.0, 
			LengthUnit.Inch => mm / 25.4, 
			LengthUnit.Point => mm * 2.834645669291339, 
			_ => mm, 
		};
	}

	public static double MmToPt(double mm)
	{
		return mm * 2.834645669291339;
	}

	public static double PtToMm(double pt)
	{
		return pt / 2.834645669291339;
	}

	public static string Suffix(LengthUnit unit)
	{
		return unit switch
		{
			LengthUnit.Millimeter => "mm", 
			LengthUnit.Centimeter => "cm", 
			LengthUnit.Inch => "in", 
			LengthUnit.Point => "pt", 
			_ => "", 
		};
	}
}
