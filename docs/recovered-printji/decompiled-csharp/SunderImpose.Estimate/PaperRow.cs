using System;

namespace SunderImpose.Estimate;

public sealed class PaperRow
{
	public string Brand { get; set; } = "Art Paper";

	public string Parent { get; set; } = "23x36";

	public double Gsm { get; set; } = 130.0;

	public double RateKg { get; set; } = 90.0;

	public (double W, double H) ParentIn => EstimateMath.ParseSize(Parent);

	public double RimKg
	{
		get
		{
			var (num, num2) = ParentIn;
			return Math.Round(num * 0.0254 * num2 * 0.0254 * Gsm / 1000.0 * 500.0, 1);
		}
	}

	public double PerParentSheetGst => Math.Round(RimKg * RateKg * 1.18 / 500.0, 2);

	public string Label => $"{Brand} · {Parent} · {Gsm:0} GSM  =  ₹{PerParentSheetGst:0.00}/parent";
}
