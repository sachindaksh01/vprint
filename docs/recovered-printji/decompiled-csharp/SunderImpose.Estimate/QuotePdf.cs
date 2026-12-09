using System;
using System.Collections.Generic;
using System.Linq;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose.Estimate;

public static class QuotePdf
{
	public static void Save(Quote q, string path, string firmName = "", string firmContact = "")
	{
		PdfDocument pdfDocument = new PdfDocument();
		pdfDocument.Info.Title = "Quotation " + q.Id;
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Size = PageSize.A4;
		using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
		double point = pdfPage.Width.Point;
		double num = 42.0;
		double num2 = 0.0;
		XColor color = XColor.FromArgb(37, 99, 235);
		XColor color2 = XColor.FromArgb(29, 29, 31);
		XColor color3 = XColor.FromArgb(110, 110, 115);
		XColor color4 = XColor.FromArgb(226, 228, 234);
		XFont font = new XFont("Arial", 21.0, XFontStyleEx.Bold);
		XFont font2 = new XFont("Arial", 11.0, XFontStyleEx.Bold);
		XFont font3 = new XFont("Arial", 9.6, XFontStyleEx.Regular);
		XFont font4 = new XFont("Arial", 8.2, XFontStyleEx.Regular);
		XFont font5 = new XFont("Arial", 10.0, XFontStyleEx.Bold);
		xGraphics.DrawRectangle(new XSolidBrush(color), 0.0, 0.0, point, 96.0);
		xGraphics.DrawString(string.IsNullOrWhiteSpace(firmName) ? "QUOTATION" : firmName, font, XBrushes.White, new XRect(num, 22.0, point - 2.0 * num, 30.0), XStringFormats.TopLeft);
		xGraphics.DrawString(string.IsNullOrWhiteSpace(firmName) ? "" : "QUOTATION", font2, XBrushes.White, new XRect(num, 52.0, point - 2.0 * num, 16.0), XStringFormats.TopLeft);
		if (!string.IsNullOrWhiteSpace(firmContact))
		{
			xGraphics.DrawString(firmContact, font4, new XSolidBrush(XColor.FromArgb(230, 236, 255)), new XRect(num, 72.0, point - 2.0 * num, 12.0), XStringFormats.TopLeft);
		}
		xGraphics.DrawString(q.Id, font2, XBrushes.White, new XRect(num, 22.0, point - 2.0 * num, 14.0), XStringFormats.TopRight);
		xGraphics.DrawString(q.CreatedUtc.ToLocalTime().ToString("dd MMM yyyy"), font4, XBrushes.White, new XRect(num, 40.0, point - 2.0 * num, 12.0), XStringFormats.TopRight);
		num2 = 120.0;
		if (!string.IsNullOrWhiteSpace(q.Customer))
		{
			xGraphics.DrawString("To:  " + q.Customer, font2, new XSolidBrush(color2), new XPoint(num, num2));
			num2 += 20.0;
		}
		string text = string.Join("   ·   ", from kv in q.Inputs
			where kv.Key.StartsWith("s:")
			select kv.Value);
		if (text.Length > 0)
		{
			xGraphics.DrawString(text, font3, new XSolidBrush(color3), new XRect(num, num2, point - 2.0 * num, 26.0), XStringFormats.TopLeft);
			num2 += 26.0;
		}
		num2 += 6.0;
		xGraphics.DrawLine(new XPen(color4, 1.0), num, num2, point - num, num2);
		num2 += 8.0;
		xGraphics.DrawString("DESCRIPTION", font4, new XSolidBrush(color3), new XPoint(num, num2 + 8.0));
		xGraphics.DrawString("AMOUNT (₹)", font4, new XSolidBrush(color3), new XRect(num, num2, point - 2.0 * num, 12.0), XStringFormats.TopRight);
		num2 += 18.0;
		foreach (QuoteLine item in q.Lines.Where((QuoteLine l) => Math.Abs(l.Amount) > 0.001))
		{
			xGraphics.DrawString(item.Label, font3, new XSolidBrush(color2), new XPoint(num, num2 + 10.0));
			xGraphics.DrawString(item.Amount.ToString("#,##0"), font5, new XSolidBrush(color2), new XRect(num, num2, point - 2.0 * num, 13.0), XStringFormats.TopRight);
			num2 += 14.0;
			if (!string.IsNullOrWhiteSpace(item.Detail))
			{
				xGraphics.DrawString(item.Detail, font4, new XSolidBrush(color3), new XPoint(num + 10.0, num2 + 8.0));
				num2 += 13.0;
			}
			num2 += 5.0;
			xGraphics.DrawLine(new XPen(color4, 0.6), num, num2, point - num, num2);
			num2 += 4.0;
		}
		num2 += 8.0;
		xGraphics.DrawRoundedRectangle(new XSolidBrush(XColor.FromArgb(240, 244, 255)), point - num - 250.0, num2, 250.0, 56.0, 8.0, 8.0);
		xGraphics.DrawString("TOTAL", font2, new XSolidBrush(color), new XRect(point - num - 236.0, num2 + 10.0, 80.0, 16.0), XStringFormats.TopLeft);
		xGraphics.DrawString("₹ " + q.Total.ToString("#,##0"), new XFont("Arial", 15.0, XFontStyleEx.Bold), new XSolidBrush(color2), new XRect(point - num - 250.0, num2 + 8.0, 236.0, 20.0), XStringFormats.TopRight);
		if (q.Books > 1)
		{
			xGraphics.DrawString($"₹ {q.PerBook:#,##0.00} per {((q.Product == "box") ? "box" : "book")}  ·  {q.Books:#,##0} {((q.Product == "box") ? "boxes" : "books")}", font3, new XSolidBrush(color3), new XRect(point - num - 250.0, num2 + 34.0, 236.0, 14.0), XStringFormats.TopRight);
		}
		num2 += 74.0;
		if (!string.IsNullOrWhiteSpace(q.Notes))
		{
			xGraphics.DrawString("Notes", font2, new XSolidBrush(color2), new XPoint(num, num2));
			num2 += 15.0;
			foreach (string item2 in q.Notes.Split('\n').Take(6))
			{
				xGraphics.DrawString(item2.Trim(), font3, new XSolidBrush(color3), new XPoint(num, num2));
				num2 += 13.0;
			}
			num2 += 6.0;
		}
		xGraphics.DrawString("Rates are estimates based on the specifications above; final billing follows the actual job. Validity 7 days.", font4, new XSolidBrush(color3), new XPoint(num, pdfPage.Height.Point - 40.0));
		pdfDocument.Save(path);
	}
}
