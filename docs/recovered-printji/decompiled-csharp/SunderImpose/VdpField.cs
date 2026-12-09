using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class VdpField
{
	public string Kind { get; set; } = "text";

	public string? Name { get; set; }

	public double? X { get; set; }

	public double? Y { get; set; }

	public double? W { get; set; }

	public double? H { get; set; }

	public string? Text { get; set; }

	public string? Data { get; set; }

	public string? Src { get; set; }

	public string? Font { get; set; }

	public bool? Bold { get; set; }

	public bool? Italic { get; set; }

	public bool? Underline { get; set; }

	public double? Size { get; set; }

	public string? Align { get; set; }

	public string? Valign { get; set; }

	public string? Fit { get; set; }

	[JsonPropertyName("min_size")]
	public double? MinSize { get; set; }

	public int? Rotate { get; set; }

	public string? Color { get; set; }

	public string? Symbology { get; set; }

	public string? Level { get; set; }

	public string? Shape { get; set; }

	[JsonPropertyName("text_below")]
	public bool? TextBelow { get; set; }

	[JsonPropertyName("keep_proportion")]
	public bool? KeepProportion { get; set; }
}
