using System.Linq;

namespace SunderImpose;

internal sealed class PdOpts
{
	public int Copies { get; set; } = 1;

	public string Sides { get; set; } = "1";

	public string Colour { get; set; } = "bw";

	public string Range { get; set; } = "";

	public int Rot { get; set; }

	public string Fit { get; set; } = "fit";

	public double[]? Crop { get; set; }

	public PdOpts Clone()
	{
		return new PdOpts
		{
			Copies = Copies,
			Sides = Sides,
			Colour = Colour,
			Range = Range,
			Rot = Rot,
			Fit = Fit,
			Crop = Crop?.ToArray()
		};
	}

	public object Wire()
	{
		return new
		{
			copies = Copies,
			sides = Sides,
			colour = Colour,
			range = Range,
			rot = Rot,
			fit = Fit,
			crop = Crop
		};
	}
}
