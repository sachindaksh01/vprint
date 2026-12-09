using System.Collections.Generic;

namespace SunderImpose;

internal sealed class VdpJobFile
{
	public int Version { get; set; } = 1;

	public bool DataFile { get; set; }

	public string? DataPath { get; set; }

	public int Start { get; set; } = 1;

	public int Count { get; set; } = 100;

	public int Step { get; set; } = 1;

	public int Pad { get; set; } = 4;

	public string? Prefix { get; set; }

	public string? Suffix { get; set; }

	public int Repeat { get; set; } = 1;

	public double PageW { get; set; } = 148.0;

	public double PageH { get; set; } = 105.0;

	public string? Template { get; set; }

	public string? PhotoDir { get; set; }

	public int NextStart { get; set; }

	public List<VdpRowState> Fields { get; set; } = new List<VdpRowState>();
}
