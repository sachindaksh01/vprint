namespace SunderImpose;

public sealed class PdfEditObj
{
	public string Kind = "text";

	public int PageIndex;

	public bool AllPages;

	public double Xmm;

	public double Ymm;

	public double Wmm = 60.0;

	public double Hmm = 12.0;

	public string Text = "New text";

	public string FontFamily = "Arial";

	public double SizePt = 14.0;

	public string ColorHex = "#111111";

	public string FillHex = "#FFFFFF";

	public bool Bold;

	public double StrokeW = 0.6;

	public int Rotation;

	public double Opacity = 1.0;

	public string ImagePath = "";

	public PdfEditObj Clone()
	{
		return (PdfEditObj)MemberwiseClone();
	}
}
