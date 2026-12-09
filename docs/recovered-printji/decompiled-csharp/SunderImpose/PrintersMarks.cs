using System;
using System.Collections.Generic;
using PdfSharp.Drawing;

namespace SunderImpose;

internal static class PrintersMarks
{
	private static readonly XColor RegistrationBlack = XColor.FromCmyk(1.0, 1.0, 1.0, 1.0);

	private static bool Blocked(double x, double y, double clearance, IReadOnlyList<(double X, double Y, double W, double H)> avoid)
	{
		foreach (var item in avoid)
		{
			if (x + clearance > item.X && x - clearance < item.X + item.W && y + clearance > item.Y && y - clearance < item.Y + item.H)
			{
				return true;
			}
		}
		return false;
	}

	public static void DrawRegistration(XGraphics gfx, double ox, double oy, double sheetW, double sheetH, IReadOnlyList<(double X, double Y, double W, double H)> avoid)
	{
		double num = Units.MmToPt(5.0);
		double num2 = Units.MmToPt(2.0);
		double num3 = Units.MmToPt(3.4);
		XPen pen = new XPen(RegistrationBlack, 0.6);
		(double, double)[] array = new (double, double)[4]
		{
			(sheetW / 2.0, num),
			(sheetW / 2.0, sheetH - num),
			(num, sheetH / 2.0),
			(sheetW - num, sheetH / 2.0)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (num4, num5) = array[i];
			if (!Blocked(num4, num5, num3 + Units.MmToPt(1.0), avoid))
			{
				gfx.DrawEllipse(pen, ox + num4 - num2, oy + num5 - num2, 2.0 * num2, 2.0 * num2);
				gfx.DrawLine(pen, ox + num4 - num3, oy + num5, ox + num4 + num3, oy + num5);
				gfx.DrawLine(pen, ox + num4, oy + num5 - num3, ox + num4, oy + num5 + num3);
			}
		}
	}

	public static void DrawColorBar(XGraphics gfx, double ox, double oy, double sheetW, double sheetH, IReadOnlyList<(double X, double Y, double W, double H)> avoid, double clearCentreMm = 0.0)
	{
		XColor[] patches = new XColor[12]
		{
			XColor.FromCmyk(1.0, 0.0, 0.0, 0.0),
			XColor.FromCmyk(0.0, 1.0, 0.0, 0.0),
			XColor.FromCmyk(0.0, 0.0, 1.0, 0.0),
			XColor.FromCmyk(0.0, 0.0, 0.0, 1.0),
			XColor.FromCmyk(0.5, 0.0, 0.0, 0.0),
			XColor.FromCmyk(0.0, 0.5, 0.0, 0.0),
			XColor.FromCmyk(0.0, 0.0, 0.5, 0.0),
			XColor.FromCmyk(0.0, 0.0, 0.0, 0.5),
			XColor.FromCmyk(1.0, 1.0, 0.0, 0.0),
			XColor.FromCmyk(1.0, 0.0, 1.0, 0.0),
			XColor.FromCmyk(0.0, 1.0, 1.0, 0.0),
			XColor.FromCmyk(1.0, 1.0, 1.0, 0.0)
		};
		double pw = Units.MmToPt(6.0);
		double ph = Units.MmToPt(4.0);
		double num = Units.MmToPt(2.0);
		double num2 = Units.MmToPt(clearCentreMm);
		double num3 = (double)patches.Length * pw + num2;
		if (num3 > sheetW - Units.MmToPt(30.0))
		{
			return;
		}
		double[] xs = new double[patches.Length];
		if (num2 > 0.0)
		{
			int num4 = patches.Length / 2;
			double num5 = sheetW / 2.0 - num2 / 2.0 - (double)num4 * pw;
			double num6 = sheetW / 2.0 + num2 / 2.0;
			for (int i = 0; i < patches.Length; i++)
			{
				xs[i] = ((i < num4) ? (num5 + (double)i * pw) : (num6 + (double)(i - num4) * pw));
			}
		}
		else
		{
			double num7 = (sheetW - num3) / 2.0;
			for (int j = 0; j < patches.Length; j++)
			{
				xs[j] = num7 + (double)j * pw;
			}
		}
		double clear = Units.MmToPt(1.0);
		double num8 = sheetH - num - ph;
		double num9 = num;
		double num10;
		if (!RowBlocked(num8))
		{
			num10 = num8;
		}
		else
		{
			if (RowBlocked(num9))
			{
				return;
			}
			num10 = num9;
		}
		XPen pen = new XPen(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0), 0.3);
		for (int k = 0; k < patches.Length; k++)
		{
			gfx.DrawRectangle(new XSolidBrush(patches[k]), ox + xs[k], oy + num10, pw, ph);
			gfx.DrawRectangle(pen, ox + xs[k], oy + num10, pw, ph);
		}
		bool RowBlocked(double y)
		{
			for (int l = 0; l < patches.Length; l++)
			{
				if (Blocked(xs[l] + pw / 2.0, y + ph / 2.0, Math.Max(pw, ph) / 2.0 + clear, avoid))
				{
					return true;
				}
			}
			return false;
		}
	}
}
