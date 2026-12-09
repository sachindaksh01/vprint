using System;
using System.IO;
using PdfSharp.Drawing;

namespace SunderImpose;

public sealed class GangDesign
{
	public string Path = "";

	public string Name = "";

	public bool IsImage;

	public XPdfForm? Form;

	public XImage? Image;

	public double Wmm;

	public double Hmm;

	public int Qty = 1;

	public static GangDesign Load(string path, Func<string, string>? readable = null)
	{
		GangDesign gangDesign = new GangDesign
		{
			Path = path,
			Name = System.IO.Path.GetFileName(path)
		};
		if (System.IO.Path.GetExtension(path).ToLowerInvariant() == ".pdf")
		{
			XPdfForm xPdfForm = XPdfForm.FromFile((readable == null) ? path : readable(path));
			xPdfForm.PageNumber = 1;
			gangDesign.Form = xPdfForm;
			gangDesign.Wmm = Src.W(xPdfForm) / 72.0 * 25.4;
			gangDesign.Hmm = Src.H(xPdfForm) / 72.0 * 25.4;
		}
		else
		{
			XImage xImage = XImage.FromFile(ImageResize.XImageSafe(path));
			gangDesign.IsImage = true;
			gangDesign.Image = xImage;
			double num = ((xImage.HorizontalResolution >= 1.0) ? xImage.HorizontalResolution : 96.0);
			double num2 = ((xImage.VerticalResolution >= 1.0) ? xImage.VerticalResolution : 96.0);
			gangDesign.Wmm = (double)xImage.PixelWidth / num * 25.4;
			gangDesign.Hmm = (double)xImage.PixelHeight / num2 * 25.4;
		}
		return gangDesign;
	}
}
