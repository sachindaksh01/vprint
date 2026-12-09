using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class VdpResult
{
	public bool Ok { get; set; }

	public string? Output { get; set; }

	public int Records { get; set; }

	public int Pages { get; set; }

	public string? Error { get; set; }

	public string? Preview { get; set; }

	public VdpReport? Report { get; set; }

	[JsonIgnore]
	public bool Cancelled { get; set; }
}
