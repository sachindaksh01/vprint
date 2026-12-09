using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose;

public static class Src
{
	public static bool Turned(XPdfForm form)
	{
		try
		{
			PdfPage page = form.Page;
			if (page == null)
			{
				return false;
			}
			int num = (page.Rotate % 360 + 360) % 360;
			return (num == 90 || num == 270) ? true : false;
		}
		catch
		{
			return false;
		}
	}

	public static double W(XPdfForm form)
	{
		if (!Turned(form))
		{
			return form.PointWidth;
		}
		return form.PointHeight;
	}

	public static double H(XPdfForm form)
	{
		if (!Turned(form))
		{
			return form.PointHeight;
		}
		return form.PointWidth;
	}

	public static void Draw(XGraphics gfx, XPdfForm form, double x, double y, double w, double h)
	{
		if (Turned(form))
		{
			gfx.DrawImage(form, x, y + (h - w), h, w);
		}
		else
		{
			gfx.DrawImage(form, x, y, w, h);
		}
	}
}
