using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose;

public static class PlateRender
{
	private static readonly XColor Grey = XColor.FromArgb(136, 136, 136);

	public static (double CanvasWpt, double CanvasHpt) BuildPreview(IReadOnlyList<PlateDesign> designs, PlateResult r, PlateMarks marks, string outPath, bool backPlate = false)
	{
		double num = Units.MmToPt(10.0);
		double sheetWpt = r.SheetWpt;
		double sheetHpt = r.SheetHpt;
		double num2 = sheetWpt + 2.0 * num;
		double num3 = sheetHpt + 2.0 * num;
		using PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromPoint(num2);
		pdfPage.Height = XUnit.FromPoint(num3);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(233, 233, 235)), 0.0, 0.0, num2, num3);
			for (int num4 = 12; num4 >= 1; num4--)
			{
				double num5 = (double)num4 / 12.0;
				double num6 = 12.0 * num5;
				xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb((byte)(4.0 + 10.0 * (1.0 - num5)), 42, 42, 40)), num - num6, num - num6 + 3.0, sheetWpt + 2.0 * num6, sheetHpt + 2.0 * num6);
			}
			xGraphics.DrawRectangle(XBrushes.White, num, num, sheetWpt, sheetHpt);
			List<PlatePiece> pieces = (backPlate ? r.BackPlate : r.Front);
			DrawPieces(xGraphics, designs, pieces, num, num, marks, r, backPlate, preview: true);
			XSolidBrush brush = new XSolidBrush(XColor.FromArgb(48, 180, 83, 9));
			xGraphics.DrawRectangle(brush, num, num + sheetHpt - r.GripperPt, sheetWpt, r.GripperPt);
			XFont font = new XFont("Arial", 7.0, XFontStyleEx.Regular);
			xGraphics.DrawString($"GRIPPER  {Units.PtToMm(r.GripperPt):0} mm", font, new XSolidBrush(XColor.FromArgb(180, 83, 9)), new XRect(num, num + sheetHpt - r.GripperPt, sheetWpt, r.GripperPt), XStringFormats.Center);
			XPen pen = new XPen(XColor.FromArgb(194, 65, 12), 0.9)
			{
				DashStyle = XDashStyle.Dash
			};
			if (r.Scheme == PlateScheme.WorkAndTurn)
			{
				xGraphics.DrawLine(pen, num + sheetWpt / 2.0, num, num + sheetWpt / 2.0, num + sheetHpt);
			}
			if (r.Scheme == PlateScheme.WorkAndTumble)
			{
				xGraphics.DrawLine(pen, num, num + sheetHpt / 2.0, num + sheetWpt, num + sheetHpt / 2.0);
			}
			xGraphics.DrawRectangle(new XPen(Grey, 1.0), num, num, sheetWpt, sheetHpt);
		}
		pdfDocument.Save(outPath);
		return (CanvasWpt: num2, CanvasHpt: num3);
	}

	public static int Export(IReadOnlyList<PlateDesign> designs, PlateResult r, PlateMarks marks, string outPath)
	{
		using PdfDocument pdfDocument = new PdfDocument();
		pdfDocument.Options.ColorMode = PdfColorMode.Cmyk;
		int num = 0;
		bool[] array = (r.OnePlate ? new bool[1] : new bool[2] { false, true });
		foreach (bool flag in array)
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromPoint(r.SheetWpt);
			pdfPage.Height = XUnit.FromPoint(r.SheetHpt);
			using XGraphics g = XGraphics.FromPdfPage(pdfPage);
			DrawPieces(g, designs, flag ? r.BackPlate : r.Front, 0.0, 0.0, marks, r, flag, preview: false);
			num++;
		}
		pdfDocument.Save(outPath);
		return num;
	}

	private static void DrawPieces(XGraphics g, IReadOnlyList<PlateDesign> designs, List<PlatePiece> pieces, double ox, double oy, PlateMarks marks, PlateResult r, bool backPlate, bool preview)
	{
		double sheetWpt = r.SheetWpt;
		double sheetHpt = r.SheetHpt;
		foreach (PlatePiece piece in pieces)
		{
			if (piece.Design < 0 || piece.Design >= designs.Count)
			{
				continue;
			}
			PlateDesign plateDesign = designs[piece.Design];
			GangDesign gangDesign = (piece.IsBack ? plateDesign.Back : plateDesign.Front);
			double num = Units.MmToPt(plateDesign.BleedMm);
			if (gangDesign == null)
			{
				if (preview)
				{
					g.DrawRectangle(new XSolidBrush(XColor.FromArgb(243, 244, 246)), ox + piece.X, oy + piece.Y, piece.W, piece.H);
					g.DrawString("back: blank", new XFont("Arial", 7.0, XFontStyleEx.Regular), new XSolidBrush(Grey), new XRect(ox + piece.X, oy + piece.Y, piece.W, piece.H), XStringFormats.Center);
				}
			}
			else
			{
				DrawArt(g, gangDesign, plateDesign, ox + piece.X, oy + piece.Y, piece.W, piece.H, piece.Rotation, num);
			}
			if (preview)
			{
				XPen pen = new XPen(XColor.FromArgb(0, 134, 139), 0.8)
				{
					DashStyle = XDashStyle.Dash
				};
				_ = piece.Rotation % 180;
				g.DrawRectangle(pen, ox + piece.X + num, oy + piece.Y + num, piece.W - 2.0 * num, piece.H - 2.0 * num);
				if (piece.IsBack)
				{
					g.DrawString("B", new XFont("Arial", 6.5, XFontStyleEx.Bold), new XSolidBrush(XColor.FromArgb(194, 65, 12)), ox + piece.X + num + 2.0, oy + piece.Y + num + 8.0);
				}
			}
		}
		List<(double, double, double, double)> avoid = pieces.Select((PlatePiece p) => (X: p.X, Y: p.Y, W: p.W, H: p.H)).ToList();
		if (marks.CutTicks)
		{
			CutTicks(g, designs, pieces, ox, oy);
		}
		if (marks.Registration)
		{
			PrintersMarks.DrawRegistration(g, ox, oy, sheetWpt, sheetHpt - r.GripperPt, avoid);
		}
		if (marks.ColourBar)
		{
			PrintersMarks.DrawColorBar(g, ox, oy, sheetWpt, sheetHpt - r.GripperPt, avoid, marks.Registration ? 16 : 0);
		}
		if (marks.Centre)
		{
			CentreMarks(g, ox, oy, sheetWpt, sheetHpt, r.GripperPt);
		}
		if (marks.SideLay)
		{
			SideLay(g, ox, oy, sheetWpt, sheetHpt, r.GripperPt);
		}
		if (marks.Slug)
		{
			Slug(g, ox, oy, sheetWpt, sheetHpt, r, marks, backPlate);
		}
	}

	private static void DrawArt(XGraphics g, GangDesign art, PlateDesign d, double x, double y, double w, double h, int rot, double bleed)
	{
		XGraphicsState state = g.Save();
		double num = x + w / 2.0;
		double num2 = y + h / 2.0;
		if (rot != 0)
		{
			g.RotateAtTransform(rot, new XPoint(num, num2));
		}
		bool flag = rot % 180 != 0;
		double num3 = (flag ? h : w);
		double num4 = (flag ? w : h);
		double num5 = num - num3 / 2.0;
		double num6 = num2 - num4 / 2.0;
		if (d.FileHasBleed || bleed <= 0.01)
		{
			Draw(g, art, num5, num6, num3, num4);
		}
		else
		{
			double num7 = num5 + bleed;
			double num8 = num6 + bleed;
			double num9 = num3 - 2.0 * bleed;
			double num10 = num4 - 2.0 * bleed;
			if (d.MirrorEdges)
			{
				Strip(g, art, new XRect(num5, num8, bleed, num10), num7 - num9, num8, num9, num10, flipX: true);
				Strip(g, art, new XRect(num7 + num9, num8, bleed, num10), num7 + num9, num8, num9, num10, flipX: true);
				Strip(g, art, new XRect(num7, num6, num9, bleed), num7, num8 - num10, num9, num10, flipX: false, flipY: true);
				Strip(g, art, new XRect(num7, num8 + num10, num9, bleed), num7, num8 + num10, num9, num10, flipX: false, flipY: true);
				Strip(g, art, new XRect(num5, num6, bleed, bleed), num7 - num9, num8 - num10, num9, num10, flipX: true, flipY: true);
				Strip(g, art, new XRect(num7 + num9, num6, bleed, bleed), num7 + num9, num8 - num10, num9, num10, flipX: true, flipY: true);
				Strip(g, art, new XRect(num5, num8 + num10, bleed, bleed), num7 - num9, num8 + num10, num9, num10, flipX: true, flipY: true);
				Strip(g, art, new XRect(num7 + num9, num8 + num10, bleed, bleed), num7 + num9, num8 + num10, num9, num10, flipX: true, flipY: true);
			}
			Draw(g, art, num7, num8, num9, num10);
		}
		g.Restore(state);
	}

	private static void Draw(XGraphics g, GangDesign art, double x, double y, double w, double h)
	{
		if (art.Form != null)
		{
			Src.Draw(g, art.Form, x, y, w, h);
		}
		else if (art.Image != null)
		{
			g.DrawImage(art.Image, x, y, w, h);
		}
	}

	private static void Strip(XGraphics g, GangDesign art, XRect clip, double x, double y, double w, double h, bool flipX = false, bool flipY = false)
	{
		XGraphicsState state = g.Save();
		g.IntersectClip(clip);
		double num = x + w / 2.0;
		double num2 = y + h / 2.0;
		g.TranslateTransform(num, num2);
		g.ScaleTransform((!flipX) ? 1 : (-1), (!flipY) ? 1 : (-1));
		g.TranslateTransform(0.0 - num, 0.0 - num2);
		Draw(g, art, x, y, w, h);
		g.Restore(state);
	}

	private static void CutTicks(XGraphics g, IReadOnlyList<PlateDesign> designs, List<PlatePiece> pieces, double ox, double oy)
	{
		double num = Units.MmToPt(1.5);
		double num2 = Units.MmToPt(4.0);
		XPen pen = new XPen(XColors.Black, 0.5);
		foreach (PlatePiece piece in pieces)
		{
			double num3 = ((piece.Design >= 0 && piece.Design < designs.Count) ? Units.MmToPt(designs[piece.Design].BleedMm) : 0.0);
			double num4 = piece.X + num3;
			double num5 = piece.X + piece.W - num3;
			double num6 = piece.Y + num3;
			double num7 = piece.Y + piece.H - num3;
			double num8 = num + num3;
			Hl(num4 - num8 - num2, num4 - num8, num6);
			Vl(num4, num6 - num8 - num2, num6 - num8);
			Hl(num5 + num8, num5 + num8 + num2, num6);
			Vl(num5, num6 - num8 - num2, num6 - num8);
			Hl(num4 - num8 - num2, num4 - num8, num7);
			Vl(num4, num7 + num8, num7 + num8 + num2);
			Hl(num5 + num8, num5 + num8 + num2, num7);
			Vl(num5, num7 + num8, num7 + num8 + num2);
		}
		bool Covered(double px, double py)
		{
			return pieces.Any((PlatePiece r) => px > r.X + 0.2 && px < r.X + r.W - 0.2 && py > r.Y + 0.2 && py < r.Y + r.H - 0.2);
		}
		void Hl(double x1, double x2, double yy)
		{
			if (!Covered((x1 + x2) / 2.0, yy))
			{
				g.DrawLine(pen, ox + x1, oy + yy, ox + x2, oy + yy);
			}
		}
		void Vl(double xx, double y1, double y2)
		{
			if (!Covered(xx, (y1 + y2) / 2.0))
			{
				g.DrawLine(pen, ox + xx, oy + y1, ox + xx, oy + y2);
			}
		}
	}

	private static void CentreMarks(XGraphics g, double ox, double oy, double W, double H, double gripper)
	{
		XPen pen = new XPen(XColors.Black, 0.5);
		double num = Units.MmToPt(5.0);
		double num2 = Units.MmToPt(1.5);
		g.DrawLine(pen, ox + W / 2.0, oy + num2, ox + W / 2.0, oy + num2 + num);
		g.DrawLine(pen, ox + num2, oy + (H - gripper) / 2.0, ox + num2 + num, oy + (H - gripper) / 2.0);
		g.DrawLine(pen, ox + W - num2 - num, oy + (H - gripper) / 2.0, ox + W - num2, oy + (H - gripper) / 2.0);
	}

	private static void SideLay(XGraphics g, double ox, double oy, double W, double H, double gripper)
	{
		double num = Units.MmToPt(3.0);
		double num2 = ox + Units.MmToPt(4.0);
		double num3 = oy + H - gripper / 2.0;
		g.DrawPolygon(XBrushes.Black, new XPoint[3]
		{
			new XPoint(num2, num3 - num),
			new XPoint(num2, num3 + num),
			new XPoint(num2 + num * 1.3, num3)
		}, XFillMode.Winding);
	}

	private static void Slug(XGraphics g, double ox, double oy, double W, double H, PlateResult r, PlateMarks marks, bool backPlate)
	{
		string text = r.Scheme switch
		{
			PlateScheme.Single => "single-sided", 
			PlateScheme.Sheetwise => backPlate ? "BACK plate (sheetwise)" : "FRONT plate (sheetwise)", 
			PlateScheme.WorkAndTurn => "work & turn (side lot-pit) · one plate, both sides", 
			_ => "work & tumble (gripper lot-pit) · one plate, both sides", 
		};
		string text2 = string.Join("   ·   ", new string[5]
		{
			(marks.Job.Trim().Length > 0) ? marks.Job.Trim() : "PrintJi plate",
			text,
			$"sheet {Units.PtToMm(W):0} × {Units.PtToMm(H):0} mm",
			(marks.Press.Length > 0) ? marks.Press : "",
			DateTime.Now.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture)
		}.Where((string s) => s.Length > 0));
		XFont font = new XFont("Arial", 6.5, XFontStyleEx.Regular);
		g.DrawString(text2, font, XBrushes.Black, new XRect(ox + Units.MmToPt(12.0), oy + H - r.GripperPt, W - Units.MmToPt(24.0), r.GripperPt), XStringFormats.CenterLeft);
	}
}
