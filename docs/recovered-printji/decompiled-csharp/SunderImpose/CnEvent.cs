using System;

namespace SunderImpose;

public sealed class CnEvent
{
	public long Seq { get; set; }

	public string Eid { get; set; } = "";

	public string Kind { get; set; } = "";

	public string Cid { get; set; } = "";

	public string Ref { get; set; } = "";

	public long No { get; set; }

	public string Fy { get; set; } = "";

	public string Author { get; set; } = "";

	public DateTime AtUtc { get; set; }

	public CnBody Body { get; set; } = new CnBody();

	public string Rejected { get; set; } = "";
}
