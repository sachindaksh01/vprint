using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class VdpPageInfo
{
	public bool Ok { get; set; }

	public int Pages { get; set; }

	[JsonPropertyName("w_mm")]
	public double WMm { get; set; }

	[JsonPropertyName("h_mm")]
	public double HMm { get; set; }

	public int Rotation { get; set; }
}
