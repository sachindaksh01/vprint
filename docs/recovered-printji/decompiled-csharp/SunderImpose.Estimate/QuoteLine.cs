namespace SunderImpose.Estimate;

public sealed class QuoteLine
{
	public string Key { get; set; } = "";

	public string Section { get; set; } = "";

	public string Label { get; set; } = "";

	public string Detail { get; set; } = "";

	public double Qty { get; set; }

	public double Rate { get; set; }

	public double Amount { get; set; }

	public bool Overridden { get; set; }
}
