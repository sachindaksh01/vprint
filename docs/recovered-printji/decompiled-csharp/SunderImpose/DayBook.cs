using System.Collections.Generic;

namespace SunderImpose;

public sealed class DayBook
{
	public string Date { get; init; } = "";

	public List<(CnEvent Ev, string Customer, CnEvent? Void)> Entries { get; } = new List<(CnEvent, string, CnEvent)>();

	public long Sales { get; set; }

	public long Collected { get; set; }

	public long DueAdded { get; set; }

	public Dictionary<string, long> ByMode { get; } = new Dictionary<string, long>();

	public int Bills { get; set; }

	public int Cancelled { get; set; }
}
