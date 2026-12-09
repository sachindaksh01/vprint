using System;

namespace SunderImpose;

public sealed class DielineBox
{
	public string Key { get; set; } = "";

	public string Label { get; set; } = "";

	public double[] Defaults { get; set; } = Array.Empty<double>();

	public string[] Labels { get; set; } = Array.Empty<string>();

	public string Tag { get; set; } = "";

	public double Thickness { get; set; }

	public double ThicknessMin { get; set; }

	public double ThicknessMax { get; set; }
}
