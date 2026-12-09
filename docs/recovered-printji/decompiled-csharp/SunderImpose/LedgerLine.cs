namespace SunderImpose;

public sealed class LedgerLine
{
	public CnEvent Ev { get; init; }

	public string Date { get; init; } = "";

	public string Kind { get; init; } = "";

	public string Text { get; init; } = "";

	public long Dr { get; init; }

	public long Cr { get; init; }

	public long Balance { get; set; }

	public CnEvent? Void { get; init; }
}
