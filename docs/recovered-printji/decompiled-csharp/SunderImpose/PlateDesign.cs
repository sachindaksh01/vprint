using System;

namespace SunderImpose;

public sealed class PlateDesign
{
	public GangDesign Front;

	public GangDesign? Back;

	public double TrimWmm;

	public double TrimHmm;

	public double BleedMm;

	public bool FileHasBleed;

	public bool MirrorEdges;

	public int Qty = 1;

	public PlateTurn Turn;

	public string Name => Front.Name;

	public double PieceWmm => TrimWmm + 2.0 * BleedMm;

	public double PieceHmm => TrimHmm + 2.0 * BleedMm;

	public static PlateDesign Load(string path)
	{
		GangDesign gangDesign = GangDesign.Load(path, CtxOps.ReadablePathKept);
		return new PlateDesign
		{
			Front = gangDesign,
			TrimWmm = Math.Round(gangDesign.Wmm, 2),
			TrimHmm = Math.Round(gangDesign.Hmm, 2)
		};
	}
}
