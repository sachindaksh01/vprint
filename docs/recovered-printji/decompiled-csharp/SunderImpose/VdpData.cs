using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class VdpData
{
	public string Type { get; set; } = "number";

	public int? Start { get; set; }

	public int? Step { get; set; }

	public int? Count { get; set; }

	public int? End { get; set; }

	public int? Pad { get; set; }

	public int? Repeat { get; set; }

	public string? Prefix { get; set; }

	public string? Suffix { get; set; }

	public string? Path { get; set; }

	public string? Sheet { get; set; }

	[JsonPropertyName("add_seq")]
	public bool? AddSeq { get; set; }

	[JsonPropertyName("seq_pad")]
	public int? SeqPad { get; set; }
}
