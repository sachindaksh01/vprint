using System.Collections.Generic;

namespace SunderImpose;

public sealed class DielineResult
{
	public bool Ok { get; set; }

	public string? Box { get; set; }

	public string? Output { get; set; }

	public string? Svg { get; set; }

	public string? Preview { get; set; }

	public double[]? SizeMm { get; set; }

	public double[]? PageMm { get; set; }

	public double Thickness { get; set; }

	public double[]? CreaseMm { get; set; }

	public string? Error { get; set; }

	public bool Checked { get; set; }

	public int OpenKnifeEnds { get; set; }

	public int CreaseThroughKnife { get; set; }

	public bool DieClean
	{
		get
		{
			if (Checked)
			{
				if (OpenKnifeEnds == 0)
				{
					return CreaseThroughKnife == 0;
				}
				return false;
			}
			return true;
		}
	}

	public string CheckText()
	{
		List<string> list = new List<string>();
		if (OpenKnifeEnds > 0)
		{
			list.Add((OpenKnifeEnds == 1) ? "1 knife line ends in the air" : $"{OpenKnifeEnds} knife lines end in the air");
		}
		if (CreaseThroughKnife > 0)
		{
			list.Add((CreaseThroughKnife == 1) ? "1 crease crosses a knife line" : $"{CreaseThroughKnife} creases cross a knife line");
		}
		return string.Join(" and ", list);
	}
}
