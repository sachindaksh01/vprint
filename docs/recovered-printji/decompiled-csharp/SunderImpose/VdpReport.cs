using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class VdpReport
{
	public int Shrunk { get; set; }

	public int Overflow { get; set; }

	[JsonPropertyName("missing_images")]
	public int MissingImages { get; set; }

	[JsonPropertyName("bad_codes")]
	public int BadCodes { get; set; }

	[JsonPropertyName("shrunk_samples")]
	public List<VdpReportRow>? ShrunkSamples { get; set; }

	[JsonPropertyName("overflow_samples")]
	public List<VdpReportRow>? OverflowSamples { get; set; }

	[JsonPropertyName("missing_samples")]
	public List<VdpReportRow>? MissingSamples { get; set; }

	[JsonPropertyName("bad_code_samples")]
	public List<VdpReportRow>? BadCodeSamples { get; set; }

	public Dictionary<string, int>? Empty { get; set; }

	public Dictionary<string, VdpDupes>? Duplicates { get; set; }

	[JsonIgnore]
	public bool Clean
	{
		get
		{
			if (Shrunk == 0 && Overflow == 0 && MissingImages == 0 && BadCodes == 0 && (Empty == null || Empty.Count == 0))
			{
				if (Duplicates != null)
				{
					return Duplicates.Count == 0;
				}
				return true;
			}
			return false;
		}
	}
}
