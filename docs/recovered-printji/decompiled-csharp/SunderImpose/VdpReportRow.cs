namespace SunderImpose;

public sealed class VdpReportRow
{
	public int Record { get; set; }

	public string? Field { get; set; }

	public string? Text { get; set; }

	public double From { get; set; }

	public double To { get; set; }

	public string? Src { get; set; }

	public string? Value { get; set; }

	public string? Why { get; set; }
}
