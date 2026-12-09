using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class VdpJob
{
	public string Output { get; set; } = "";

	public string Units { get; set; } = "mm";

	public double[]? Page { get; set; }

	public string? Template { get; set; }

	public bool? Duplex { get; set; }

	public VdpData Data { get; set; } = new VdpData();

	public Dictionary<string, string>? Fonts { get; set; }

	public List<VdpField> Front { get; set; } = new List<VdpField>();

	public List<VdpField>? Back { get; set; }

	[JsonPropertyName("record_from")]
	public int? RecordFrom { get; set; }

	[JsonPropertyName("record_to")]
	public int? RecordTo { get; set; }

	[JsonPropertyName("image_dir")]
	public string? ImageDir { get; set; }

	[JsonPropertyName("image_dpi")]
	public int? ImageDpi { get; set; }

	public bool? Progress { get; set; }
}
