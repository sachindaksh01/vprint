using System;
using System.IO;
using PDFtoImage;
using SkiaSharp;

namespace SunderImpose;

internal static class PdfRaster
{
	public static SKBitmap Page(string path, int pageIndex, double dpi)
	{
		using FileStream pdfStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
		return Conversion.ToImage(pdfStream, pageIndex, leaveOpen: false, null, new RenderOptions((int)Math.Round(dpi)));
	}

	public static SKBitmap PageSafe(string path, int pageIndex, double dpi)
	{
		try
		{
			return Page(path, pageIndex, dpi);
		}
		catch (OutOfMemoryException)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			return Page(path, pageIndex, Math.Max(36.0, dpi * 0.6));
		}
	}

	public static SKBitmap Bytes(byte[] pdf, int pageIndex, double dpi)
	{
		try
		{
			return Conversion.ToImage(pdf, pageIndex, null, new RenderOptions((int)Math.Round(dpi)));
		}
		catch (OutOfMemoryException)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			return Conversion.ToImage(pdf, pageIndex, null, new RenderOptions((int)Math.Round(Math.Max(36.0, dpi * 0.6))));
		}
	}
}
