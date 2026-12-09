using System.Collections.Generic;

namespace SunderImpose;

public sealed class CnBill
{
	public List<CnLine> lines { get; set; } = new List<CnLine>();

	public long sub { get; set; }

	public long disc { get; set; }

	public string taxm { get; set; } = "";

	public bool igst { get; set; }

	public List<CnTax> taxes { get; set; } = new List<CnTax>();

	public long tax { get; set; }

	public long rnd { get; set; }

	public long total { get; set; }

	public List<CnPaid> paid { get; set; } = new List<CnPaid>();

	public string date { get; set; } = "";

	public string note { get; set; } = "";

	public string pfx { get; set; } = "";

	public string cname { get; set; } = "";

	public string cmob { get; set; } = "";

	public string gstin { get; set; } = "";

	public string oref { get; set; } = "";
}
