using System;
using System.Collections.Generic;

namespace SunderImpose;

public sealed class AiFixResult
{
	public bool Ok { get; set; }

	public string? Error { get; set; }

	public int[]? SrcPx { get; set; }

	public int[]? FinalPx { get; set; }

	public int DpiBefore { get; set; }

	public int DpiAfter { get; set; }

	public double Scale { get; set; }

	public string[] Warnings { get; set; } = Array.Empty<string>();

	public string? Pdf { get; set; }

	public string? Jpg { get; set; }

	public string? Preview { get; set; }

	public string? Compare { get; set; }

	public string? Sheet { get; set; }

	public string[] Repairs { get; set; } = Array.Empty<string>();

	public bool CutoutDone { get; set; }

	public string? CutoutWhy { get; set; }

	public bool Transparent { get; set; }

	public double InkMax { get; set; }

	public double InkLimit { get; set; }

	public string? CmykProfile { get; set; }

	public List<AiFixPaletteEntry> Palette { get; set; } = new List<AiFixPaletteEntry>();
}
