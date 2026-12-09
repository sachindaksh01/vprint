using System;
using System.Collections.Generic;
using System.Linq;

namespace SunderImpose;

public sealed class PlateResult
{
	public double SheetWpt;

	public double SheetHpt;

	public double GripperPt;

	public PlateScheme Scheme;

	public bool BackRotated;

	public int RunLength = 1;

	public (double X, double Y, double W, double H) FrontArea;

	public List<PlatePiece> Front { get; } = new List<PlatePiece>();

	public List<PlatePiece> BackPlate { get; } = new List<PlatePiece>();

	public Dictionary<int, int> Placed { get; } = new Dictionary<int, int>();

	public Dictionary<int, int> Overflow { get; } = new Dictionary<int, int>();

	public bool OnePlate
	{
		get
		{
			PlateScheme scheme = Scheme;
			if (scheme == PlateScheme.Single || (uint)(scheme - 2) <= 1u)
			{
				return true;
			}
			return false;
		}
	}

	public int Pieces => Enumerable.Count(Front, (PlatePiece p) => !p.IsBack);

	public double WasteFraction
	{
		get
		{
			double num = Front.Sum((PlatePiece p) => p.W * p.H) + BackPlate.Sum((PlatePiece p) => p.W * p.H);
			double num2 = SheetWpt * SheetHpt * (double)(OnePlate ? 1 : 2);
			if (!(num2 <= 0.0))
			{
				return Math.Max(0.0, 1.0 - num / num2);
			}
			return 0.0;
		}
	}
}
