using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace SunderImpose;

internal sealed class InkWriter
{
	private readonly PdfPage _page;

	private readonly double _pageH;

	private readonly StringBuilder _ops = new StringBuilder();

	private readonly Dictionary<string, string> _spaces = new Dictionary<string, string>(StringComparer.Ordinal);

	public bool Any => _ops.Length > 0;

	public InkWriter(PdfPage page)
	{
		_page = page;
		_pageH = page.Height.Point;
	}

	private static string F(double v)
	{
		return Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
	}

	private string Space(string ink, double c, double m, double y, double k)
	{
		if (_spaces.TryGetValue(ink, out string value))
		{
			return value;
		}
		PdfDocument owner = _page.Owner;
		PdfResources resources = _page.Resources;
		PdfDictionary pdfDictionary = resources.Elements.GetDictionary("/ColorSpace");
		if (pdfDictionary == null)
		{
			pdfDictionary = new PdfDictionary(owner);
			resources.Elements["/ColorSpace"] = pdfDictionary;
		}
		PdfDictionary pdfDictionary2 = new PdfDictionary(owner);
		pdfDictionary2.Elements["/FunctionType"] = new PdfInteger(2);
		pdfDictionary2.Elements["/Domain"] = new PdfArray(owner, new PdfReal(0.0), new PdfReal(1.0));
		pdfDictionary2.Elements["/C0"] = new PdfArray(owner, new PdfReal(0.0), new PdfReal(0.0), new PdfReal(0.0), new PdfReal(0.0));
		pdfDictionary2.Elements["/C1"] = new PdfArray(owner, new PdfReal(c), new PdfReal(m), new PdfReal(y), new PdfReal(k));
		pdfDictionary2.Elements["/N"] = new PdfReal(1.0);
		value = "/SuInk" + _spaces.Count;
		while (pdfDictionary.Elements.ContainsKey(value))
		{
			value += "x";
		}
		pdfDictionary.Elements[value] = new PdfArray(owner, new PdfName("/Separation"), new PdfName("/" + ink), new PdfName("/DeviceCMYK"), pdfDictionary2);
		_spaces[ink] = value;
		return value;
	}

	private string Cm(XMatrix t)
	{
		return $"{F(t.M11)} {F(0.0 - t.M12)} {F(t.M21)} {F(0.0 - t.M22)} {F(t.OffsetX)} {F(_pageH - t.OffsetY)} cm";
	}

	public void Fill(XMatrix t, string path, string ink, (double C, double M, double Y, double K) alt, double tint = 1.0)
	{
		string value = Space(ink, alt.C, alt.M, alt.Y, alt.K);
		_ops.Append("q ").Append(Cm(t)).Append(' ')
			.Append(value)
			.Append(" cs ")
			.Append(F(tint))
			.Append(" scn ")
			.Append(path)
			.Append(" f Q\n");
	}

	public void Stroke(XMatrix t, string path, double widthPt, string ink, (double C, double M, double Y, double K) alt, bool dashed, double tint = 1.0)
	{
		string value = Space(ink, alt.C, alt.M, alt.Y, alt.K);
		_ops.Append("q ").Append(Cm(t)).Append(' ')
			.Append(value)
			.Append(" CS ")
			.Append(F(tint))
			.Append(" SCN ")
			.Append(F(widthPt))
			.Append(" w 0 J ")
			.Append(dashed ? $"[{F(widthPt * 6.0 + 1.5)} {F(widthPt * 4.0 + 1.2)}] 0 d " : "[] 0 d ")
			.Append(path)
			.Append(" S Q\n");
	}

	public void Flush(XGraphics g)
	{
		if (_ops.Length != 0)
		{
			g.DrawRectangle(new XSolidBrush(XColor.FromCmyk(0.0, 0.0, 0.0, 0.0)), 0.0, 0.0, 0.0, 0.0);
			g.Internals.ContentStringBuilder.Append('\n').Append(_ops);
			_ops.Clear();
		}
	}

	public static string Rect(double x, double y, double w, double h)
	{
		return $"{F(x)} {F(y)} {F(w)} {F(h)} re";
	}

	public static string Line(double x1, double y1, double x2, double y2)
	{
		return $"{F(x1)} {F(y1)} m {F(x2)} {F(y2)} l";
	}

	public static string Poly(params (double X, double Y)[] p)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < p.Length; i++)
		{
			stringBuilder.Append(F(p[i].X)).Append(' ').Append(F(p[i].Y))
				.Append((i == 0) ? " m " : " l ");
		}
		return stringBuilder.Append('h').ToString();
	}

	public static string Circle(double cx, double cy, double r)
	{
		double num = r * 0.5522847498;
		return $"{F(cx + r)} {F(cy)} m {F(cx + r)} {F(cy + num)} {F(cx + num)} {F(cy + r)} {F(cx)} {F(cy + r)} c {F(cx - num)} {F(cy + r)} {F(cx - r)} {F(cy + num)} {F(cx - r)} {F(cy)} c {F(cx - r)} {F(cy - num)} {F(cx - num)} {F(cy - r)} {F(cx)} {F(cy - r)} c {F(cx + num)} {F(cy - r)} {F(cx + r)} {F(cy - num)} {F(cx + r)} {F(cy)} c h";
	}
}
