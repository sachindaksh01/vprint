namespace SunderImpose;

internal sealed class VdpRowState
{
	public string Kind { get; set; } = "text";

	public bool Back { get; set; }

	public double X { get; set; }

	public double Y { get; set; }

	public double W { get; set; }

	public double H { get; set; }

	public string Content { get; set; } = "";

	public double? Size { get; set; }

	public string? Color { get; set; }

	public bool Bold { get; set; }

	public bool Italic { get; set; }

	public bool Underline { get; set; }

	public string Align { get; set; } = "left";

	public string VAlign { get; set; } = "middle";

	public string Fit { get; set; } = "";

	public int Rotate { get; set; }

	public string? Font { get; set; }

	public string? Symbology { get; set; }

	public string? Level { get; set; }

	public string? Shape { get; set; }

	public bool Locked { get; set; }

	public bool ManualSize { get; set; }
}
