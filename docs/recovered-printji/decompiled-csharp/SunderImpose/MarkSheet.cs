using System;
using System.Collections.Generic;
using PdfSharp.Drawing;

namespace SunderImpose;

internal sealed class MarkSheet
{
	public double W;

	public double H;

	public List<XRect> Pieces = new List<XRect>();

	public List<XRect> Cells = new List<XRect>();

	public bool Grid;

	public List<double> FoldXs = new List<double>();

	public List<double> FoldYs = new List<double>();

	public bool IsBack;

	public bool Tumble;

	public bool Preview;

	public bool DieCorners;

	public Func<string, string> Vars = (string s) => s;

	public IReadOnlyList<SpotInk> Spots = Array.Empty<SpotInk>();

	public double MidTargetMm;

	public double TickBandMm;

	public readonly List<XRect> Taken = new List<XRect>();
}
