using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Drawing.Layout;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class PdfEditEngine
{
	public static XColor Hex(string hex, double opacity = 1.0)
	{
		try
		{
			Color color = (Color)ColorConverter.ConvertFromString(hex);
			return XColor.FromArgb((int)Math.Round(opacity * 255.0), color.R, color.G, color.B);
		}
		catch
		{
			return XColor.FromArgb((int)Math.Round(opacity * 255.0), 0, 0, 0);
		}
	}

	private static bool NeedsShaping(string s)
	{
		return s.Any((char ch) => ch > '\u007f' && ch != '₹' && ch != '·' && ch != '—' && ch != '°');
	}

	private static byte[]? TextToPng(PdfEditObj o)
	{
		//IL_0100: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			double num = 3.7795275590551185;
			double num2 = Math.Max(4.0, o.Wmm * num);
			double num3 = Math.Max(4.0, o.Hmm * num);
			Typeface typeface = new Typeface(new FontFamily(o.FontFamily + ", Nirmala UI, Segoe UI"), FontStyles.Normal, o.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
			Color color = (Color)ColorConverter.ConvertFromString(o.ColorHex);
			FormattedText formattedText = new FormattedText(o.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, o.SizePt * 96.0 / 72.0, new SolidColorBrush(color), 1.0)
			{
				MaxTextWidth = num2,
				MaxTextHeight = num3,
				Trimming = TrimmingBehavior()
			};
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawText(formattedText, new Point(0.0, 0.0));
			}
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)Math.Ceiling(num2 * 600.0 / 96.0), (int)Math.Ceiling(num3 * 600.0 / 96.0), 600.0, 600.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(drawingVisual);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
			using MemoryStream memoryStream = new MemoryStream();
			pngBitmapEncoder.Save(memoryStream);
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static TextTrimming TrimmingBehavior()
	{
		return TextTrimming.None;
	}

	private static void DrawOne(XGraphics gfx, PdfEditObj o)
	{
		double num = Units.MmToPt(o.Xmm);
		double num2 = Units.MmToPt(o.Ymm);
		double num3 = Units.MmToPt(o.Wmm);
		double num4 = Units.MmToPt(o.Hmm);
		XGraphicsState xGraphicsState = null;
		if (o.Rotation != 0)
		{
			xGraphicsState = gfx.Save();
			gfx.RotateAtTransform(o.Rotation, new XPoint(num + num3 / 2.0, num2 + num4 / 2.0));
		}
		switch (o.Kind)
		{
		case "white":
			gfx.DrawRectangle(new XSolidBrush(Hex(o.FillHex, o.Opacity)), num, num2, num3, num4);
			break;
		case "box":
			if (!string.IsNullOrEmpty(o.FillHex) && o.FillHex != "none")
			{
				gfx.DrawRectangle(new XSolidBrush(Hex(o.FillHex, o.Opacity * 0.999)), num, num2, num3, num4);
			}
			if (o.StrokeW > 0.0)
			{
				gfx.DrawRectangle(new XPen(Hex(o.ColorHex, o.Opacity), Units.MmToPt(o.StrokeW)), num, num2, num3, num4);
			}
			break;
		case "line":
			gfx.DrawLine(new XPen(Hex(o.ColorHex, o.Opacity), Units.MmToPt(o.StrokeW)), num, num2, num + num3, num2 + num4);
			break;
		case "image":
			if (File.Exists(o.ImagePath))
			{
				using XImage image2 = XImage.FromFile(o.ImagePath);
				gfx.DrawImage(image2, num, num2, num3, num4);
			}
			break;
		default:
			if (NeedsShaping(o.Text))
			{
				byte[] array = TextToPng(o);
				if (array == null)
				{
					break;
				}
				using MemoryStream stream = new MemoryStream(array);
				using XImage image = XImage.FromStream(stream);
				gfx.DrawImage(image, num, num2, num3, num4);
			}
			else
			{
				XFont font = new XFont(o.FontFamily, o.SizePt, o.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
				XSolidBrush brush = new XSolidBrush(Hex(o.ColorHex, o.Opacity));
				XRect layoutRectangle = new XRect(num, num2, num3, num4);
				XTextFormatter xTextFormatter = new XTextFormatter(gfx);
				xTextFormatter.Alignment = XParagraphAlignment.Left;
				xTextFormatter.DrawString(o.Text, font, brush, layoutRectangle);
			}
			break;
		}
		if (xGraphicsState != null)
		{
			gfx.Restore(xGraphicsState);
		}
	}

	public static int Save(string srcPath, string outPath, IReadOnlyList<PdfEditObj> objects)
	{
		string text = outPath + ".part";
		try
		{
			int result = SaveTo(srcPath, text, objects);
			File.Move(text, outPath, overwrite: true);
			return result;
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
	}

	private static int SaveTo(string srcPath, string outPath, IReadOnlyList<PdfEditObj> objects)
	{
		File.Copy(srcPath, outPath, overwrite: true);
		using PdfDocument pdfDocument = PdfReader.Open(outPath, PdfDocumentOpenMode.Modify);
		int p;
		for (p = 0; p < pdfDocument.PageCount; p++)
		{
			PdfPage page = pdfDocument.Pages[p];
			List<PdfEditObj> list = objects.Where((PdfEditObj o) => o.AllPages || o.PageIndex == p).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			using XGraphics gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
			foreach (PdfEditObj item in list)
			{
				DrawOne(gfx, item);
			}
		}
		int pageCount = pdfDocument.PageCount;
		pdfDocument.Save(outPath);
		return pageCount;
	}
}
