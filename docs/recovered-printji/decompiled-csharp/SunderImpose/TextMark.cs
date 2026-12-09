namespace SunderImpose;

public sealed class TextMark
{
	public string Text { get; set; } = "";

	public double FontSizePt { get; set; } = 8.0;

	public MarkPosition Position { get; set; } = MarkPosition.BottomCenter;

	public int Rotation { get; set; }

	public double OffsetXMm { get; set; }

	public double OffsetYMm { get; set; }
}
