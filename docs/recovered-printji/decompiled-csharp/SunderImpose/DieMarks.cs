using System;
using System.Collections.Generic;
using System.Linq;
using PdfSharp.Drawing;

namespace SunderImpose;

internal static class DieMarks
{
	public const double InsetMm = 12.5;

	public const double DiaMm = 5.0;

	public const double KeepMm = 18.0;

	public const double OrientDxMm = 4.75;

	public const double OrientDiaMm = 1.5;

	private static readonly XColor Ink = XColor.FromCmyk(0.0, 0.0, 0.0, 1.0);

	public static double KeepPt => Units.MmToPt(18.0);

	public static void Draw(XGraphics gfx, double ox, double oy, double sheetW, double sheetH)
	{
		XSolidBrush brush = new XSolidBrush(Ink);
		double num = Units.MmToPt(12.5);
		double num2 = Units.MmToPt(2.5);
		(double, double)[] array = new (double, double)[4]
		{
			(num, num),
			(sheetW - num, num),
			(num, sheetH - num),
			(sheetW - num, sheetH - num)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (num3, num4) = array[i];
			gfx.DrawEllipse(brush, ox + num3 - num2, oy + num4 - num2, 2.0 * num2, 2.0 * num2);
		}
		double num5 = Units.MmToPt(0.75);
		double num6 = sheetW - num + Units.MmToPt(4.75);
		double num7 = sheetH - num;
		gfx.DrawEllipse(brush, ox + num6 - num5, oy + num7 - num5, 2.0 * num5, 2.0 * num5);
	}

	public static void DrawKeepOut(XGraphics gfx, double ox, double oy, double sheetW, double sheetH, IReadOnlyList<(double X, double Y, double W, double H)>? pieces = null)
	{
		double z = KeepPt;
		XPen pen = new XPen(XColor.FromArgb(128, 224, 58, 78), 0.6)
		{
			DashStyle = XDashStyle.Dash
		};
		XPen pen2 = new XPen(XColor.FromArgb(229, 28, 28), 1.6);
		XSolidBrush brush = new XSolidBrush(XColor.FromArgb(51, 255, 45, 45));
		(double, double)[] array = new (double, double)[4]
		{
			(0.0, 0.0),
			(sheetW - z, 0.0),
			(0.0, sheetH - z),
			(sheetW - z, sheetH - z)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (qx, qy) = array[i];
			if (pieces != null && pieces.Any(((double X, double Y, double W, double H) p) => p.X < qx + z - 0.01 && p.X + p.W > qx + 0.01 && p.Y < qy + z - 0.01 && p.Y + p.H > qy + 0.01))
			{
				gfx.DrawRectangle(brush, ox + qx, oy + qy, z, z);
				gfx.DrawRectangle(pen2, ox + qx, oy + qy, z, z);
			}
			else
			{
				gfx.DrawRectangle(pen, ox + qx, oy + qy, z, z);
			}
		}
	}

	public static int DrawCollisions(XGraphics gfx, double ox, double oy, double sheetW, double sheetH, IReadOnlyList<(double X, double Y, double W, double H)> pieces)
	{
		XSolidBrush brush = new XSolidBrush(XColor.FromArgb(179, 255, 45, 45));
		XPen pen = new XPen(XColor.FromArgb(229, 28, 28), 1.6);
		int num = 0;
		foreach (var piece in pieces)
		{
			if (HitsCorner(piece.X, piece.Y, piece.W, piece.H, sheetW, sheetH))
			{
				gfx.DrawRectangle(brush, ox + piece.X, oy + piece.Y, piece.W, piece.H);
				gfx.DrawRectangle(pen, ox + piece.X, oy + piece.Y, piece.W, piece.H);
				num++;
			}
		}
		return num;
	}

	public static bool HitsCorner(double x, double y, double w, double h, double sheetW, double sheetH)
	{
		double keepPt = KeepPt;
		double num = 0.01;
		bool flag = x < keepPt - num;
		bool flag2 = x + w > sheetW - keepPt + num;
		bool flag3 = y < keepPt - num;
		bool flag4 = y + h > sheetH - keepPt + num;
		if (!(flag & flag3) && !(flag2 & flag3) && !(flag & flag4))
		{
			return flag2 & flag4;
		}
		return true;
	}

	public static bool LineHitsCorner(double x1, double y1, double x2, double y2, double sheetW, double sheetH)
	{
		return HitsCorner(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1), sheetW, sheetH);
	}
}
