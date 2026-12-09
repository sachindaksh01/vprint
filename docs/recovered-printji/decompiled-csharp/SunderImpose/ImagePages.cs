using System.Collections.Generic;
using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose;

internal static class ImagePages
{
	public static bool IsImage(string f)
	{
		switch (Path.GetExtension(f).ToLowerInvariant())
		{
		case ".jpg":
		case ".jpeg":
		case ".png":
		case ".tif":
		case ".tiff":
		case ".bmp":
			return true;
		default:
			return false;
		}
	}

	public static string Wrap(IEnumerable<string> images)
	{
		PdfDocument pdfDocument = new PdfDocument();
		foreach (string image in images)
		{
			using XImage xImage = XImage.FromFile(ImageResize.XImageSafe(image));
			double num = ((xImage.HorizontalResolution >= 1.0) ? xImage.HorizontalResolution : 96.0);
			double num2 = ((xImage.VerticalResolution >= 1.0) ? xImage.VerticalResolution : 96.0);
			double num3 = (double)xImage.PixelWidth / num * 72.0;
			double num4 = (double)xImage.PixelHeight / num2 * 72.0;
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromPoint(num3);
			pdfPage.Height = XUnit.FromPoint(num4);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			xGraphics.DrawImage(xImage, 0.0, 0.0, num3, num4);
		}
		string text = TempFiles.Work("pages_", ".pdf");
		pdfDocument.Save(text);
		return text;
	}
}
