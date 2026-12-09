using System;

namespace SunderImpose;

public sealed class CnCustomer
{
	public string Cid { get; set; } = "";

	public string Name { get; set; } = "";

	public string Mobile { get; set; } = "";

	public string Firm { get; set; } = "";

	public string AddedBy { get; set; } = "";

	public DateTime CreatedUtc { get; set; }

	public DateTime LastUtc { get; set; }

	public string LastLine { get; set; } = "";

	public long LastSeq { get; set; }

	public int NewCount { get; set; }

	public int Entries { get; set; }

	public string GstIn { get; set; } = "";

	public string Addr { get; set; } = "";

	public long Due { get; set; }

	public bool HasLedger { get; set; }
}
