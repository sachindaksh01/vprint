namespace SunderImpose.Estimate;

public readonly record struct SheetSizeIn(double W, double H)
{
	public string Key => $"{W:0.##}x{H:0.##}";

	public override string ToString()
	{
		return $"{W:0.##} × {H:0.##} in";
	}

	public double KgPerSheet(double gsm)
	{
		return W * 0.0254 * (H * 0.0254) * gsm / 1000.0;
	}
}
