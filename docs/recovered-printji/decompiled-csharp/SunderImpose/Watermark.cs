using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SunderLicensing;

namespace SunderImpose;

public static class Watermark
{
	private const string Text = "PRINTJI — DEMO";

	public static bool ShouldApply
	{
		get
		{
			LicenseInfo license = App.License;
			if (license == null || !license.IsDemo)
			{
				return Environment.GetEnvironmentVariable("SUNDER_DEMO_WM") == "1";
			}
			return true;
		}
	}

	public static void ApplyPdfIfDemo(string pdfPath)
	{
		if (!ShouldApply)
		{
			return;
		}
		try
		{
			using PdfDocument pdfDocument = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Modify);
			foreach (PdfPage page in pdfDocument.Pages)
			{
				double point = page.Width.Point;
				double point2 = page.Height.Point;
				if (point <= 1.0 || point2 <= 1.0)
				{
					continue;
				}
				using XGraphics xGraphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
				double num = Math.Sqrt(point * point + point2 * point2);
				XFont font = new XFont("Arial", Math.Max(14.0, num / 16.0), XFontStyleEx.Bold);
				XSolidBrush brush = new XSolidBrush(XColor.FromArgb(52, 200, 30, 30));
				XStringFormat format = new XStringFormat
				{
					Alignment = XStringAlignment.Center,
					LineAlignment = XLineAlignment.Center
				};
				XGraphicsState state = xGraphics.Save();
				xGraphics.TranslateTransform(point / 2.0, point2 / 2.0);
				xGraphics.RotateTransform((0.0 - Math.Atan2(point2, point)) * 180.0 / Math.PI);
				for (int i = -1; i <= 1; i++)
				{
					xGraphics.DrawString("PRINTJI — DEMO", font, brush, new XPoint(0.0, (double)i * num / 4.5), format);
				}
				xGraphics.Restore(state);
			}
			pdfDocument.Save(pdfPath);
		}
		catch
		{
		}
	}

	public static void ApplySvgIfDemo(string svgPath)
	{
		if (!ShouldApply)
		{
			return;
		}
		try
		{
			string text = File.ReadAllText(svgPath);
			int num = text.LastIndexOf("</svg>", StringComparison.OrdinalIgnoreCase);
			if (num >= 0)
			{
				double num2 = 800.0;
				double num3 = 600.0;
				Match match = Regex.Match(text, "viewBox=\"([\\d.\\-]+) ([\\d.\\-]+) ([\\d.]+) ([\\d.]+)\"");
				if (match.Success)
				{
					num2 = double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
					num3 = double.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
				}
				double num4 = num2 / 2.0;
				double num5 = num3 / 2.0;
				double value = Math.Max(16.0, Math.Min(num2, num3) / 9.0);
				double value2 = (0.0 - Math.Atan2(num3, num2)) * 180.0 / Math.PI;
				string value3 = num4.ToString("0.##", CultureInfo.InvariantCulture);
				string value4 = num5.ToString("0.##", CultureInfo.InvariantCulture);
				string value5 = $"<text x=\"{value3}\" y=\"{value4}\" fill=\"#C81E1E\" fill-opacity=\"0.22\" font-family=\"Arial\" font-weight=\"bold\" font-size=\"{value:0.#}\" text-anchor=\"middle\" transform=\"rotate({value2:0.#} {value3} {value4})\">{"PRINTJI — DEMO"}</text>\n";
				File.WriteAllText(svgPath, text.Insert(num, value5));
			}
		}
		catch
		{
		}
	}
}
