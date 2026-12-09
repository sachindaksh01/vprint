using System.Collections.Generic;

namespace SunderImpose;

public sealed class LedgerView
{
	public List<LedgerLine> Lines { get; } = new List<LedgerLine>();

	public long Billed { get; set; }

	public long Received { get; set; }

	public long Charged { get; set; }

	public long Credited { get; set; }

	public long Balance { get; set; }

	public int Bills { get; set; }

	public int Entries { get; set; }

	public Dictionary<string, long> BillDue { get; } = new Dictionary<string, long>();

	public Dictionary<string, CnEvent> Voids { get; } = new Dictionary<string, CnEvent>();

	public CnEvent? LastPayment { get; set; }
}
