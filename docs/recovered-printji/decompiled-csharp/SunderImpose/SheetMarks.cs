using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using ZXing;
using ZXing.Common;
using ZXing.QrCode.Internal;

namespace SunderImpose;

internal static class SheetMarks
{
	private sealed class Ctx
	{
		public readonly XGraphics G;

		public readonly double Ox;

		public readonly double Oy;

		public readonly MarkSheet S;

		public readonly SheetMark M;

		private readonly InkWriter? _ink;

		private readonly MarkReport _rep;

		private readonly List<XRect> _skipped;

		public bool AnySkipped;

		public bool Reg => M.Ink == 0;

		public (double C, double M, double Y, double K) Cmyk => InkCmyk[Math.Clamp(M.Ink, 0, 4)];

		public XColor Colour => XColor.FromCmyk(Cmyk.C, Cmyk.M, Cmyk.Y, Cmyk.K);

		public Ctx(XGraphics g, double ox, double oy, MarkSheet s, SheetMark m, InkWriter? ink, MarkReport rep, List<XRect> skipped)
		{
			G = g;
			Ox = ox;
			Oy = oy;
			S = s;
			M = m;
			_ink = ink;
			_rep = rep;
			_skipped = skipped;
		}

		public bool Clear(XRect r, double clearMm = 0.3, bool info = false)
		{
			double d = P(clearMm);
			foreach (XRect piece in S.Pieces)
			{
				if (Overlap(b: Inflate(new XRect(piece.X + 0.2, piece.Y + 0.2, Math.Max(0.0, piece.Width - 0.4), Math.Max(0.0, piece.Height - 0.4)), d), a: r))
				{
					return false;
				}
			}
			if (S.DieCorners && DieMarks.HitsCorner(r.X, r.Y, r.Width, r.Height, S.W, S.H))
			{
				return false;
			}
			if (info)
			{
				foreach (XRect item in S.Taken)
				{
					if (Overlap(r, Inflate(item, P(0.5))))
					{
						return false;
					}
				}
			}
			return true;
		}

		public void Take(XRect r)
		{
			S.Taken.Add(r);
		}

		public Ctx At0()
		{
			return new Ctx(G, 0.0, 0.0, S, M, _ink, _rep, _skipped);
		}

		public bool OnSheet(XRect r)
		{
			if (r.X >= -0.5 && r.Y >= -0.5 && r.X + r.Width <= S.W + 0.5)
			{
				return r.Y + r.Height <= S.H + 0.5;
			}
			return false;
		}

		public void Skip(XRect r, string? why = null)
		{
			AnySkipped = true;
			_rep.Skipped++;
			_skipped.Add(r);
			if (why != null)
			{
				_rep.Note(why);
			}
		}

		public void Note(string s)
		{
			_rep.Note(s);
		}

		public void Line(double x1, double y1, double x2, double y2, double w, bool dashed = false)
		{
			if (Reg && _ink != null)
			{
				_ink.Stroke(G.Transform, InkWriter.Line(Ox + x1, Oy + y1, Ox + x2, Oy + y2), w, "All", (C: 1.0, M: 1.0, Y: 1.0, K: 1.0), dashed);
				return;
			}
			XPen xPen = new XPen(Colour, w)
			{
				LineCap = XLineCap.Flat
			};
			if (dashed)
			{
				xPen.DashStyle = XDashStyle.Dash;
			}
			G.DrawLine(xPen, Ox + x1, Oy + y1, Ox + x2, Oy + y2);
		}

		public void FillRect(double x, double y, double w, double h, double tint = 1.0)
		{
			if (Reg && _ink != null)
			{
				_ink.Fill(G.Transform, InkWriter.Rect(Ox + x, Oy + y, w, h), "All", (C: 1.0, M: 1.0, Y: 1.0, K: 1.0), tint);
				return;
			}
			(double, double, double, double) cmyk = Cmyk;
			G.DrawRectangle(new XSolidBrush(XColor.FromCmyk(cmyk.Item1 * tint, cmyk.Item2 * tint, cmyk.Item3 * tint, cmyk.Item4 * tint)), Ox + x, Oy + y, w, h);
		}

		public void FillCircle(double cx, double cy, double r, double tint = 1.0)
		{
			if (Reg && _ink != null)
			{
				_ink.Fill(G.Transform, InkWriter.Circle(Ox + cx, Oy + cy, r), "All", (C: 1.0, M: 1.0, Y: 1.0, K: 1.0), tint);
				return;
			}
			(double, double, double, double) cmyk = Cmyk;
			G.DrawEllipse(new XSolidBrush(XColor.FromCmyk(cmyk.Item1 * tint, cmyk.Item2 * tint, cmyk.Item3 * tint, cmyk.Item4 * tint)), Ox + cx - r, Oy + cy - r, 2.0 * r, 2.0 * r);
		}

		public void StrokeCircle(double cx, double cy, double r, double w)
		{
			if (Reg && _ink != null)
			{
				_ink.Stroke(G.Transform, InkWriter.Circle(Ox + cx, Oy + cy, r), w, "All", (C: 1.0, M: 1.0, Y: 1.0, K: 1.0), dashed: false);
			}
			else
			{
				G.DrawEllipse(new XPen(Colour, w), Ox + cx - r, Oy + cy - r, 2.0 * r, 2.0 * r);
			}
		}

		public void FillPoly((double X, double Y)[] pts)
		{
			if (Reg && _ink != null)
			{
				_ink.Fill(G.Transform, InkWriter.Poly(pts.Select(((double X, double Y) p) => (Ox + p.X, Oy + p.Y)).ToArray()), "All", (C: 1.0, M: 1.0, Y: 1.0, K: 1.0));
			}
			else
			{
				G.DrawPolygon(new XSolidBrush(Colour), pts.Select(((double X, double Y) p) => new XPoint(Ox + p.X, Oy + p.Y)).ToArray(), XFillMode.Winding);
			}
		}

		public void SpotRect(SpotInk s, double x, double y, double w, double h, double tint)
		{
			if (_ink != null)
			{
				_ink.Fill(G.Transform, InkWriter.Rect(Ox + x, Oy + y, w, h), s.Name, (C: s.C, M: s.M, Y: s.Y, K: s.K), tint);
			}
			else
			{
				G.DrawRectangle(new XSolidBrush(XColor.FromCmyk(s.C * tint, s.M * tint, s.Y * tint, s.K * tint)), Ox + x, Oy + y, w, h);
			}
		}
	}

	private const double Mm = 2.834645669291339;

	private static readonly (double C, double M, double Y, double K)[] InkCmyk = new (double, double, double, double)[5]
	{
		(1.0, 1.0, 1.0, 1.0),
		(0.0, 0.0, 0.0, 1.0),
		(1.0, 0.0, 0.0, 0.0),
		(0.0, 1.0, 0.0, 0.0),
		(0.0, 0.0, 1.0, 0.0)
	};

	public static readonly string[] VariableNames = new string[15]
	{
		"{filename}", "{sheet}", "{sheets}", "{side}", "{date}", "{time}", "{pages}", "{pagelist}", "{pagesize}", "{sheetsize}",
		"{copies}", "{rows}", "{columns}", "{layout}", "{inks}"
	};

	private static readonly Dictionary<string, (DateTime When, byte[] Bytes)> PicCache = new Dictionary<string, (DateTime, byte[])>(StringComparer.OrdinalIgnoreCase);

	private static double P(double mm)
	{
		return mm * 2.834645669291339;
	}

	public static List<SheetMark> Resolve(ImpositionSettings s)
	{
		return s.MarkList ?? MarkSet.FromLegacy(s);
	}

	public static string Expand(string text, IReadOnlyDictionary<string, string> values)
	{
		if (string.IsNullOrEmpty(text))
		{
			return text;
		}
		return Regex.Replace(text, "\\{([a-zA-Z\\-]+)\\}|\\(([a-zA-Z\\-]+)\\)", (Match m) =>
		{
			string text2 = (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToLowerInvariant();
			if (text2 == "spot-colors" || text2 == "spots")
			{
				text2 = "inks";
			}
			string value;
			return (!values.TryGetValue(text2, out value)) ? m.Value : value;
		});
	}

	public static MarkReport Draw(XGraphics g, double ox, double oy, MarkSheet sh, IEnumerable<SheetMark> marks, InkWriter? ink, bool under)
	{
		MarkReport markReport = new MarkReport();
		List<XRect> list = new List<XRect>();
		IReadOnlyList<SheetMark> source = (marks as IReadOnlyList<SheetMark>) ?? marks.ToList();
		sh.MidTargetMm = (from x in source
			where Prints(x) && x.Kind == "target" && !x.FromBlock && x.Spots != 1
			select x.SizeMm).DefaultIfEmpty(0.0).Max();
		sh.TickBandMm = (from x in source.Where((SheetMark x) =>
			{
				bool flag = Prints(x);
				if (flag)
				{
					bool flag2;
					switch (x.Kind)
					{
					case "crop":
					case "gap":
					case "perf":
					case "fold":
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				return flag;
			})
			select Math.Max(0.0, x.DistanceMm) + Math.Max(0.0, (x.Kind == "gap") ? (x.LengthMm * 2.0) : x.LengthMm)).DefaultIfEmpty(0.0).Max();
		if (!under)
		{
			sh.Taken.Clear();
		}
		foreach (SheetMark item in source.Where(Cutting).Concat(source.Where((SheetMark x) => !Cutting(x))))
		{
			if (!item.On || under != (item.Kind == "pic" && item.UnderPages) || (item.PrintOn == 1 && sh.IsBack) || (item.PrintOn == 2 && !sh.IsBack))
			{
				continue;
			}
			try
			{
				Ctx c = new Ctx(g, ox, oy, sh, item, ink, markReport, list);
				string kind = item.Kind;
				if (kind == null)
				{
					continue;
				}
				switch (kind.Length)
				{
				case 4:
					switch (kind[2])
					{
					case 'o':
						if (kind == "crop")
						{
							Crop(c);
						}
						break;
					case 'i':
						if (kind == "trim")
						{
							Trim(c);
						}
						break;
					case 'l':
						if (kind == "fold")
						{
							Fold(c);
						}
						break;
					case 'r':
						if (kind == "perf")
						{
							Perf(c);
						}
						break;
					case 'x':
						if (kind == "text")
						{
							Text(c);
						}
						break;
					case 'd':
						if (kind == "code")
						{
							Code(c);
						}
						break;
					}
					break;
				case 3:
					switch (kind[0])
					{
					case 'g':
						if (kind == "gap")
						{
							GapCrop(c);
						}
						break;
					case 'b':
						if (kind == "bar")
						{
							Bar(c);
						}
						break;
					case 'p':
						if (kind == "pic")
						{
							Picture(c);
						}
						break;
					}
					break;
				case 6:
					if (kind == "target")
					{
						Target(c);
					}
					break;
				case 5:
					if (kind == "angle")
					{
						Angle(c);
					}
					break;
				}
			}
			catch (Exception ex)
			{
				markReport.Skipped++;
				markReport.Note(item.Name + ": " + ex.Message);
			}
		}
		if (sh.Preview && list.Count > 0)
		{
			XPen pen = new XPen(XColor.FromArgb(229, 28, 28), 0.9)
			{
				DashStyle = XDashStyle.Dash
			};
			XSolidBrush brush = new XSolidBrush(XColor.FromArgb(38, 255, 45, 45));
			foreach (XRect item2 in list)
			{
				g.DrawRectangle(brush, ox + item2.X, oy + item2.Y, item2.Width, item2.Height);
				g.DrawRectangle(pen, ox + item2.X, oy + item2.Y, item2.Width, item2.Height);
			}
		}
		return markReport;
		static bool Cutting(SheetMark x)
		{
			switch (x.Kind)
			{
			case "crop":
			case "gap":
			case "trim":
			case "fold":
			case "perf":
				return true;
			default:
				return false;
			}
		}
		bool Prints(SheetMark x)
		{
			if (x.On && (x.PrintOn != 1 || !sh.IsBack))
			{
				if (x.PrintOn == 2)
				{
					return sh.IsBack;
				}
				return true;
			}
			return false;
		}
	}

	private static bool Overlap(XRect a, XRect b)
	{
		if (a.X < b.X + b.Width && a.X + a.Width > b.X && a.Y < b.Y + b.Height)
		{
			return a.Y + a.Height > b.Y;
		}
		return false;
	}

	private static XRect Inflate(XRect r, double d)
	{
		return new XRect(r.X - d, r.Y - d, r.Width + 2.0 * d, r.Height + 2.0 * d);
	}

	private static XRect LineBox(double x1, double y1, double x2, double y2, double w)
	{
		return new XRect(Math.Min(x1, x2) - w / 2.0, Math.Min(y1, y2) - w / 2.0, Math.Abs(x2 - x1) + w, Math.Abs(y2 - y1) + w);
	}

	private static void Tick(Ctx c, double x1, double y1, double x2, double y2, bool dashed = false)
	{
		double w = Math.Max(0.05, c.M.LineWidthPt);
		XRect r = LineBox(x1, y1, x2, y2, w);
		if (c.OnSheet(r))
		{
			if (!c.Clear(r, 0.0))
			{
				c.Skip(r);
				return;
			}
			c.Line(x1, y1, x2, y2, w, dashed);
			c.Take(r);
		}
	}

	private static (double L, double T, double R, double B) Bounds(IReadOnlyList<XRect> rs)
	{
		return (L: rs.Min((XRect r) => r.X), T: rs.Min((XRect r) => r.Y), R: rs.Max((XRect r) => r.X + r.Width), B: rs.Max((XRect r) => r.Y + r.Height));
	}

	private static List<double> Distinct(IEnumerable<double> v)
	{
		return (from x in v.Select((double x) => Math.Round(x, 2)).Distinct()
			orderby x
			select x).ToList();
	}

	private static void Crop(Ctx c)
	{
		SheetMark m = c.M;
		MarkSheet s = c.S;
		double num = P(Math.Max(0.0, m.DistanceMm));
		double num2 = P(Math.Max(0.5, m.LengthMm));
		List<XRect> list = ((s.Grid && !m.SkipEmpty && s.Cells.Count > 0) ? s.Cells : s.Pieces);
		if (list.Count == 0)
		{
			return;
		}
		if (!s.Grid)
		{
			CornerTicks(c, list, num, num2);
			return;
		}
		(double L, double T, double R, double B) tuple = Bounds(list);
		double item = tuple.L;
		double item2 = tuple.T;
		double item3 = tuple.R;
		double item4 = tuple.B;
		List<double> list2 = Distinct(list.SelectMany((XRect r) => new double[2]
		{
			r.X,
			r.X + r.Width
		}));
		List<double> list3 = Distinct(list.SelectMany((XRect r) => new double[2]
		{
			r.Y,
			r.Y + r.Height
		}));
		foreach (double item5 in list2)
		{
			if (Want(Outer(item5, item, item3)))
			{
				Tick(c, item5, item2 - num - num2, item5, item2 - num);
				Tick(c, item5, item4 + num, item5, item4 + num + num2);
			}
		}
		foreach (double item6 in list3)
		{
			if (Want(Outer(item6, item2, item4)))
			{
				Tick(c, item - num - num2, item6, item - num, item6);
				Tick(c, item3 + num, item6, item3 + num + num2, item6);
			}
		}
		if (!m.OutsideOnly && m.Where != 0)
		{
			CornerTicks(c, s.Pieces, num, num2, quiet: true);
		}
		static bool Outer(double v, double lo, double hi)
		{
			if (!(Math.Abs(v - lo) < 0.5))
			{
				return Math.Abs(v - hi) < 0.5;
			}
			return true;
		}
		bool Want(bool outer)
		{
			if (m.Where != 2)
			{
				return m.Where == 0 == outer;
			}
			return true;
		}
	}

	private static void CornerTicks(Ctx c, IReadOnlyList<XRect> rects, double off, double len, bool quiet = false)
	{
		double w = Math.Max(0.05, c.M.LineWidthPt);
		foreach (XRect rect in rects)
		{
			double x = rect.X;
			double num = rect.X + rect.Width;
			double y = rect.Y;
			double num2 = rect.Y + rect.Height;
			T(x - off - len, y, x - off, y);
			T(x, y - off - len, x, y - off);
			T(num + off, y, num + off + len, y);
			T(num, y - off - len, num, y - off);
			T(x - off - len, num2, x - off, num2);
			T(x, num2 + off, x, num2 + off + len);
			T(num + off, num2, num + off + len, num2);
			T(num, num2 + off, num, num2 + off + len);
		}
		void T(double x2, double y2, double x3, double y3)
		{
			XRect r = LineBox(x2, y2, x3, y3, w);
			if (!c.OnSheet(r) || !c.Clear(r, 0.0))
			{
				if (!quiet && c.OnSheet(r))
				{
					c.Skip(r);
				}
			}
			else
			{
				c.Line(x2, y2, x3, y3, w);
				c.Take(r);
			}
		}
	}

	private static void GapCrop(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		if (!s.Grid || s.Pieces.Count == 0)
		{
			c.Note("Gap crop marks need a grid layout (N-up, Cut stack, Booklet).");
			return;
		}
		List<XRect> list = ((s.Cells.Count > 0) ? s.Cells : s.Pieces);
		(double L, double T, double R, double B) tuple = Bounds(list);
		double item = tuple.L;
		double item2 = tuple.T;
		double item3 = tuple.R;
		double item4 = tuple.B;
		double num = P(Math.Max(0.3, m.LengthMm));
		double num2 = P(0.8);
		List<double> source = Distinct(list.Select((XRect xRect) => xRect.X));
		List<double> list2 = Distinct(list.Select((XRect xRect) => xRect.X + xRect.Width));
		List<double> source2 = Distinct(list.Select((XRect xRect) => xRect.Y));
		List<double> list3 = Distinct(list.Select((XRect xRect) => xRect.Y + xRect.Height));
		List<double> list4 = new List<double>();
		List<double> list5 = new List<double>();
		foreach (double r in list2)
		{
			double num3 = source.Where((double x) => x > r + 0.01).DefaultIfEmpty(double.NaN).Min();
			if (!double.IsNaN(num3) && num3 - r >= num2)
			{
				list4.Add((r + num3) / 2.0);
			}
		}
		foreach (double b in list3)
		{
			double num4 = source2.Where((double y) => y > b + 0.01).DefaultIfEmpty(double.NaN).Min();
			if (!double.IsNaN(num4) && num4 - b >= num2)
			{
				list5.Add((b + num4) / 2.0);
			}
		}
		if (list4.Count == 0 && list5.Count == 0)
		{
			c.Note("Gap crop marks: there is no space between the pages (Space between = 0).");
			return;
		}
		foreach (double item5 in list4)
		{
			foreach (double item6 in list5)
			{
				Tick(c, item5 - num, item6, item5 + num, item6);
				Tick(c, item5, item6 - num, item5, item6 + num);
			}
		}
		double num5 = P(Math.Max(0.0, m.DistanceMm));
		double num6 = P(Math.Max(1.0, m.LengthMm * 2.0));
		foreach (double item7 in list4)
		{
			Tick(c, item7, item2 - num5 - num6, item7, item2 - num5);
			Tick(c, item7, item4 + num5, item7, item4 + num5 + num6);
		}
		foreach (double item8 in list5)
		{
			Tick(c, item - num5 - num6, item8, item - num5, item8);
			Tick(c, item3 + num5, item8, item3 + num5 + num6, item8);
		}
	}

	private static void Trim(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		if (s.Pieces.Count == 0)
		{
			return;
		}
		double w = Math.Max(0.05, m.LineWidthPt);
		if (!m.OutsideOnly)
		{
			foreach (XRect piece in s.Pieces)
			{
				Box(piece);
			}
			return;
		}
		var (num, num2, num3, num4) = Bounds(s.Pieces);
		Box(new XRect(num, num2, num3 - num, num4 - num2));
		void Box(XRect r)
		{
			c.Line(r.X, r.Y, r.X + r.Width, r.Y, w, m.Dashed);
			c.Line(r.X + r.Width, r.Y, r.X + r.Width, r.Y + r.Height, w, m.Dashed);
			c.Line(r.X + r.Width, r.Y + r.Height, r.X, r.Y + r.Height, w, m.Dashed);
			c.Line(r.X, r.Y + r.Height, r.X, r.Y, w, m.Dashed);
		}
	}

	private static void Fold(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		if ((s.FoldXs.Count == 0 && s.FoldYs.Count == 0) || s.Pieces.Count == 0)
		{
			c.Note("Folding marks print on booklet spreads.");
			return;
		}
		List<XRect> list = ((s.Cells.Count > 0) ? s.Cells : s.Pieces);
		(double L, double T, double R, double B) tuple = Bounds(list);
		double item = tuple.L;
		double item2 = tuple.T;
		double item3 = tuple.R;
		double item4 = tuple.B;
		double num = P(Math.Max(0.0, m.DistanceMm));
		double num2 = P(Math.Max(0.5, m.LengthMm));
		List<double> source = Distinct(list.Select((XRect r) => r.Y));
		List<double> list2 = Distinct(list.Select((XRect r) => r.Y + r.Height));
		foreach (double foldX in s.FoldXs)
		{
			Tick(c, foldX, item2 - num - num2, foldX, item2 - num, m.Dashed);
			Tick(c, foldX, item4 + num, foldX, item4 + num + num2, m.Dashed);
			if (m.OutsideOnly)
			{
				continue;
			}
			foreach (double b in list2)
			{
				double num3 = source.Where((double y) => y > b + 0.01).DefaultIfEmpty(double.NaN).Min();
				if (!double.IsNaN(num3) && num3 - b >= P(1.0))
				{
					Tick(c, foldX, b + (num3 - b) * 0.2, foldX, num3 - (num3 - b) * 0.2, m.Dashed);
				}
			}
		}
		foreach (double foldY in s.FoldYs)
		{
			Tick(c, item - num - num2, foldY, item - num, foldY, m.Dashed);
			Tick(c, item3 + num, foldY, item3 + num + num2, foldY, m.Dashed);
		}
	}

	private static void Perf(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		if (s.Pieces.Count == 0)
		{
			return;
		}
		List<double> list = (from t in (m.Positions ?? "").Split(new char[3] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
			select (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)) ? double.NaN : result into v
			where !double.IsNaN(v) && v > 0.0
			select v).ToList();
		if (list.Count == 0)
		{
			c.Note("Perforation marks: type where the lines go, in mm from the page edge.");
			return;
		}
		(double L, double T, double R, double B) tuple = Bounds(s.Pieces);
		double item = tuple.L;
		double item2 = tuple.T;
		double item3 = tuple.R;
		double item4 = tuple.B;
		double num = P(Math.Max(0.0, m.DistanceMm));
		double num2 = P(Math.Max(0.5, m.LengthMm));
		bool dashed = m.Dashed;
		if (m.Across)
		{
			List<double> list2 = new List<double>();
			foreach (XRect piece in s.Pieces)
			{
				foreach (double item5 in list)
				{
					if (P(item5) < piece.Height)
					{
						list2.Add(piece.Y + P(item5));
					}
				}
			}
			{
				foreach (double item6 in Distinct(list2))
				{
					Tick(c, item - num - num2, item6, item - num, item6, dashed);
					Tick(c, item3 + num, item6, item3 + num + num2, item6, dashed);
					if (!m.OutsideOnly)
					{
						GapRuns(c, item6, across: true, dashed);
					}
				}
				return;
			}
		}
		bool flag = m.MirrorBacks && s.IsBack && !s.Tumble;
		List<double> list3 = new List<double>();
		foreach (XRect piece2 in s.Pieces)
		{
			foreach (double item7 in list)
			{
				if (P(item7) < piece2.Width)
				{
					list3.Add(flag ? (piece2.X + piece2.Width - P(item7)) : (piece2.X + P(item7)));
				}
			}
		}
		foreach (double item8 in Distinct(list3))
		{
			Tick(c, item8, item2 - num - num2, item8, item2 - num, dashed);
			Tick(c, item8, item4 + num, item8, item4 + num + num2, dashed);
			if (!m.OutsideOnly)
			{
				GapRuns(c, item8, across: false, dashed);
			}
		}
	}

	private static void GapRuns(Ctx c, double at, bool across, bool dashed)
	{
		List<(double, double)> list = (from p in c.S.Pieces.Where((XRect p) =>
			{
				if (!across)
				{
					if (at > p.X)
					{
						return at < p.X + p.Width;
					}
					return false;
				}
				return at > p.Y && at < p.Y + p.Height;
			})
			select (!across) ? (A: p.Y, Z: p.Y + p.Height) : (A: p.X, Z: p.X + p.Width) into p
			orderby p.A
			select p).ToList();
		for (int num = 0; num + 1 < list.Count; num++)
		{
			double item = list[num].Item2;
			double item2 = list[num + 1].Item1;
			if (!(item2 - item < P(1.0)))
			{
				if (across)
				{
					Tick(c, item + 0.5, at, item2 - 0.5, at, dashed);
				}
				else
				{
					Tick(c, at, item + 0.5, at, item2 - 0.5, dashed);
				}
			}
		}
	}

	private static void Target(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		double num = P(Math.Max(2.0, m.SizeMm));
		double num2 = P(Math.Max(0.0, m.DistanceMm));
		List<(double, double)> list = new List<(double, double)>();
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = s.W;
		double num6 = s.H;
		double num7 = num2;
		if (m.FromBlock && s.Pieces.Count > 0)
		{
			(double L, double T, double R, double B) tuple = Bounds(s.Pieces);
			num3 = tuple.L;
			num4 = tuple.T;
			num5 = tuple.R;
			num6 = tuple.B;
			num7 = 0.0 - Math.Max(num2, P(s.TickBandMm + 2.0) + num / 2.0);
		}
		double item = (num3 + num5) / 2.0;
		double item2 = (num4 + num6) / 2.0;
		int spots = m.Spots;
		if ((spots == 0 || spots == 2) ? true : false)
		{
			list.AddRange(new (double, double)[4]
			{
				(item, num4 + num7),
				(item, num6 - num7),
				(num3 + num7, item2),
				(num5 - num7, item2)
			});
		}
		spots = m.Spots;
		if ((uint)(spots - 1) <= 1u)
		{
			list.AddRange(new (double, double)[4]
			{
				(num3 + num7, num4 + num7),
				(num5 - num7, num4 + num7),
				(num3 + num7, num6 - num7),
				(num5 - num7, num6 - num7)
			});
		}
		foreach (var item5 in list)
		{
			double item3 = item5.Item1;
			double item4 = item5.Item2;
			XRect r = new XRect(item3 - num / 2.0, item4 - num / 2.0, num, num);
			if (!c.OnSheet(r) || !c.Clear(r, 0.3, info: true))
			{
				c.Skip(r);
				continue;
			}
			DrawTarget(c, item3, item4, num);
			c.Take(r);
		}
	}

	private static void DrawTarget(Ctx c, double x, double y, double size)
	{
		double w = Math.Max(0.1, c.M.LineWidthPt);
		double num = size / 2.0;
		switch (c.M.Style)
		{
		case 1:
			c.FillCircle(x, y, num * 0.78);
			c.FillCircle(x, y, num * 0.52, 0.0);
			c.FillCircle(x, y, num * 0.26);
			c.Line(x - num, y, x + num, y, w);
			c.Line(x, y - num, x, y + num, w);
			break;
		case 2:
		{
			for (int i = 0; i < 16; i += 2)
			{
				double num2 = (double)i * Math.PI * 2.0 / 16.0;
				double num3 = (double)(i + 1) * Math.PI * 2.0 / 16.0;
				c.FillPoly(new (double, double)[4]
				{
					(x, y),
					(x + num * 0.9 * Math.Cos(num2), y + num * 0.9 * Math.Sin(num2)),
					(x + num * 0.9 * Math.Cos((num2 + num3) / 2.0), y + num * 0.9 * Math.Sin((num2 + num3) / 2.0)),
					(x + num * 0.9 * Math.Cos(num3), y + num * 0.9 * Math.Sin(num3))
				});
			}
			c.StrokeCircle(x, y, num * 0.9, w);
			break;
		}
		default:
			c.StrokeCircle(x, y, num * 0.6, w);
			c.Line(x - num, y, x + num, y, w);
			c.Line(x, y - num, x, y + num, w);
			break;
		}
	}

	private static void Angle(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		double num = P(Math.Max(2.0, m.SizeMm));
		double num2 = P(Math.Max(0.0, m.DistanceMm));
		int num3 = Math.Clamp(m.Spots, 0, 3);
		bool flag = ((num3 == 1 || num3 == 3) ? true : false);
		bool flag2 = flag;
		flag = (uint)(num3 - 2) <= 1u;
		bool flag3 = flag;
		if (s.IsBack && m.MirrorBacks)
		{
			if (s.Tumble)
			{
				flag3 = !flag3;
			}
			else
			{
				flag2 = !flag2;
			}
		}
		double num4 = (flag2 ? (s.W - num2) : num2);
		double num5 = (flag3 ? (s.H - num2) : num2);
		double num6 = ((!flag2) ? 1 : (-1));
		double num7 = ((!flag3) ? 1 : (-1));
		(double, double)[] pts = new (double, double)[3]
		{
			(num4, num5),
			(num4 + num6 * num, num5),
			(num4, num5 + num7 * num)
		};
		XRect r = new XRect(Math.Min(num4, num4 + num6 * num), Math.Min(num5, num5 + num7 * num), num, num);
		if (!c.OnSheet(r) || !c.Clear(r, 0.3, info: true))
		{
			c.Skip(r);
			return;
		}
		c.FillPoly(pts);
		c.Take(r);
	}

	private static void Bar(Ctx c)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		List<(SpotInk?, (double, double, double, double), double)> list = new List<(SpotInk?, (double, double, double, double), double)>();
		bool num = m.BarInks != 1 || s.Spots.Count == 0;
		if (m.BarInks == 1 && s.Spots.Count == 0)
		{
			c.Note("Colour bar: this file has no spot inks, so the bar shows CMYK.");
		}
		if (num)
		{
			(double, double, double, double)[] array = new (double, double, double, double)[4]
			{
				(1.0, 0.0, 0.0, 0.0),
				(0.0, 1.0, 0.0, 0.0),
				(0.0, 0.0, 1.0, 0.0),
				(0.0, 0.0, 0.0, 1.0)
			};
			foreach ((double, double, double, double) item in array)
			{
				list.Add((null, item, 1.0));
			}
			if (m.Tints >= 1)
			{
				array = new (double, double, double, double)[4]
				{
					(0.5, 0.0, 0.0, 0.0),
					(0.0, 0.5, 0.0, 0.0),
					(0.0, 0.0, 0.5, 0.0),
					(0.0, 0.0, 0.0, 0.5)
				};
				foreach ((double, double, double, double) item2 in array)
				{
					list.Add((null, item2, 1.0));
				}
			}
			if (m.Tints >= 2)
			{
				array = new (double, double, double, double)[4]
				{
					(1.0, 1.0, 0.0, 0.0),
					(1.0, 0.0, 1.0, 0.0),
					(0.0, 1.0, 1.0, 0.0),
					(1.0, 1.0, 1.0, 0.0)
				};
				foreach ((double, double, double, double) item3 in array)
				{
					list.Add((null, item3, 1.0));
				}
			}
		}
		if (m.BarInks >= 1)
		{
			foreach (SpotInk spot in s.Spots)
			{
				list.Add((spot, default, 1.0));
				if (m.Tints >= 1)
				{
					list.Add((spot, default, 0.5));
				}
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		double pw = P(Math.Max(1.0, m.PatchWmm));
		double ph = P(Math.Max(1.0, m.PatchHmm));
		double d = P(Math.Max(0.0, m.DistanceMm));
		int num2 = Math.Clamp(m.Edge, 0, 3);
		bool flag = num2 <= 1;
		double num3 = (flag ? s.W : s.H);
		double num4 = P(s.DieCorners ? 20.0 : 12.0);
		double num5 = num4;
		double num6 = num3 - num4;
		if (m.FromBlock && s.Pieces.Count > 0)
		{
			(double L, double T, double R, double B) tuple = Bounds(s.Pieces);
			double item4 = tuple.L;
			double item5 = tuple.T;
			double item6 = tuple.R;
			double item7 = tuple.B;
			num5 = (flag ? item4 : item5);
			num6 = (flag ? item6 : item7);
		}
		if (num6 - num5 < pw * 2.0)
		{
			c.Note("Colour bar: the sheet is too small for the bar.");
			return;
		}
		int count = (m.Tiled ? Math.Max(list.Count, (int)Math.Floor((num6 - num5) / pw)) : list.Count);
		if ((double)count * pw > num6 - num5)
		{
			count = (int)Math.Floor((num6 - num5) / pw);
		}
		double num7 = (double)count * pw;
		double midGap = ((!m.Tiled && m.Along == 1 && !m.FromBlock && s.MidTargetMm > 0.0) ? P(Math.Max(16.0, s.MidTargetMm + 6.0)) : 0.0);
		double start = m.Along switch
		{
			0 => num5, 
			2 => num6 - num7 - midGap, 
			_ => (num5 + num6 - num7 - midGap) / 2.0, 
		};
		if (!Fits(num2, out var boxes))
		{
			if (!Fits(num2 switch
			{
				0 => 1, 
				1 => 0, 
				2 => 3, 
				_ => 2, 
			}, out var boxes2))
			{
				XRect r = boxes.Aggregate(XRect.Union);
				c.Skip(r, "Colour bar: no free margin on either edge — raise Edge margin or move the bar.");
				return;
			}
			boxes = boxes2;
			c.Note("Colour bar moved to the opposite edge — the asked edge touches artwork.");
		}
		XPen pen = new XPen(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0), 0.2);
		for (int j = 0; j < boxes.Count; j++)
		{
			(SpotInk?, (double, double, double, double), double) tuple2 = list[j % list.Count];
			SpotInk? item8 = tuple2.Item1;
			(double, double, double, double) item9 = tuple2.Item2;
			double item10 = tuple2.Item3;
			XRect r2 = boxes[j];
			if (item8.HasValue)
			{
				SpotInk valueOrDefault = item8.GetValueOrDefault();
				c.SpotRect(valueOrDefault, r2.X, r2.Y, r2.Width, r2.Height, item10);
			}
			else
			{
				c.G.DrawRectangle(new XSolidBrush(XColor.FromCmyk(item9.Item1, item9.Item2, item9.Item3, item9.Item4)), c.Ox + r2.X, c.Oy + r2.Y, r2.Width, r2.Height);
			}
			c.G.DrawRectangle(pen, c.Ox + r2.X, c.Oy + r2.Y, r2.Width, r2.Height);
			c.Take(r2);
		}
		if (m.BarInks >= 1 && s.Spots.Count > 0 && boxes.Count > 0 && num2 <= 1)
		{
			List<XRect> list2 = boxes;
			XRect xRect = list2[list2.Count - 1];
			string text = string.Join(" · ", s.Spots.Select((SpotInk x) => x.Name));
			XFont font = new XFont("Arial", 5.0);
			XSize xSize = c.G.MeasureString(text, font);
			XRect r3 = new XRect(xRect.X + xRect.Width + P(2.0), xRect.Y + (xRect.Height - xSize.Height) / 2.0, xSize.Width, xSize.Height);
			if (c.OnSheet(r3) && c.Clear(r3, 0.3, info: true))
			{
				c.G.DrawString(text, font, new XSolidBrush(XColor.FromCmyk(0.0, 0.0, 0.0, 1.0)), new XPoint(c.Ox + r3.X, c.Oy + r3.Y + xSize.Height * 0.8));
			}
		}
		bool Fits(int e, out List<XRect> reference)
		{
			reference = new List<XRect>();
			double num9;
			if (m.FromBlock && s.Pieces.Count > 0)
			{
				(double L, double T, double R, double B) tuple3 = Bounds(s.Pieces);
				double item11 = tuple3.L;
				double item12 = tuple3.T;
				double item13 = tuple3.R;
				double item14 = tuple3.B;
				double num8 = Math.Max(d, P(s.TickBandMm + 2.0));
				num9 = e switch
				{
					0 => item14 + num8, 
					1 => item12 - num8 - ph, 
					2 => item11 - num8 - ph, 
					_ => item13 + num8, 
				};
			}
			else
			{
				num9 = e switch
				{
					0 => s.H - d - ph, 
					1 => d, 
					2 => d, 
					_ => s.W - d - ph, 
				};
			}
			double num10 = start;
			for (int k = 0; k < count; k++)
			{
				if (midGap > 0.0 && k == count / 2)
				{
					num10 += midGap;
				}
				XRect item15 = ((e <= 1) ? new XRect(num10, num9, pw, ph) : new XRect(num9, num10, ph, pw));
				reference.Add(item15);
				num10 += pw;
			}
			return reference.All((XRect b) => c.OnSheet(b) && c.Clear(b, 0.3, info: true));
		}
	}

	private static (double Ax, double Ay, double Dx, double Dy) Place(Ctx c, double w, double h)
	{
		MarkSheet s = c.S;
		SheetMark m = c.M;
		int num = Math.Clamp(m.Pos, 0, 8) % 3;
		int num2 = Math.Clamp(m.Pos, 0, 8) / 3;
		double num4;
		double num5;
		double item5;
		double item6;
		if (m.FromBlock && s.Pieces.Count > 0)
		{
			(double L, double T, double R, double B) tuple = Bounds(s.Pieces);
			double item = tuple.L;
			double item2 = tuple.T;
			double item3 = tuple.R;
			double item4 = tuple.B;
			double num3 = P(Math.Max(2.0, s.TickBandMm + 2.0));
			num4 = num switch
			{
				1 => (item + item3) / 2.0, 
				0 => item, 
				_ => item3, 
			};
			num5 = num2 switch
			{
				1 => (item2 + item4) / 2.0, 
				0 => item2 - num3, 
				_ => item4 + num3, 
			};
			item5 = num switch
			{
				1 => (0.0 - w) / 2.0, 
				0 => 0.0, 
				_ => 0.0 - w, 
			};
			item6 = num2 switch
			{
				1 => (0.0 - h) / 2.0, 
				0 => 0.0 - h, 
				_ => 0.0, 
			};
			if (num2 == 1 && num != 1)
			{
				num4 = ((num == 0) ? (item - num3) : (item3 + num3));
				item5 = ((num == 0) ? (0.0 - w) : 0.0);
			}
		}
		else
		{
			double num6 = P(5.0);
			double num7 = ((s.DieCorners && num2 != 1) ? (DieMarks.KeepPt + P(2.0)) : num6);
			num4 = num switch
			{
				1 => s.W / 2.0, 
				0 => num7, 
				_ => s.W - num7, 
			};
			num5 = num2 switch
			{
				1 => s.H / 2.0, 
				0 => num6, 
				_ => s.H - num6, 
			};
			item5 = num switch
			{
				1 => (0.0 - w) / 2.0, 
				0 => 0.0, 
				_ => 0.0 - w, 
			};
			item6 = num2 switch
			{
				1 => (0.0 - h) / 2.0, 
				0 => 0.0, 
				_ => 0.0 - h, 
			};
		}
		return (Ax: num4 + P(m.OffXmm), Ay: num5 + P(m.OffYmm), Dx: item5, Dy: item6);
	}

	private static XRect Turned(double ax, double ay, double dx, double dy, double w, double h, int turn)
	{
		List<(double, double)> source = new (double, double)[4]
		{
			(dx, dy),
			(dx + w, dy),
			(dx, dy + h),
			(dx + w, dy + h)
		}.Select(((double, double) p) =>
		{
			var (num3, num4) = turn switch
			{
				1 => (0.0 - p.Item2, p.Item1), 
				2 => (0.0 - p.Item1, 0.0 - p.Item2), 
				3 => (p.Item2, 0.0 - p.Item1), 
				_ => (p.Item1, p.Item2), 
			};
			return (X: ax + num3, Y: ay + num4);
		}).ToList();
		double num = source.Min(((double X, double Y) p) => p.X);
		double num2 = source.Min(((double X, double Y) p) => p.Y);
		return new XRect(num, num2, source.Max(((double X, double Y) p) => p.X) - num, source.Max(((double X, double Y) p) => p.Y) - num2);
	}

	private static void Text(Ctx c)
	{
		SheetMark m = c.M;
		string text = c.S.Vars(m.Text ?? "");
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		XFont font = new XFont("Arial", Math.Clamp((m.FontPt <= 0.0) ? 8.0 : m.FontPt, 3.0, 200.0), m.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
		XSize xSize = c.G.MeasureString(text, font);
		int num = (m.Turn % 4 + 4) % 4;
		(double Ax, double Ay, double Dx, double Dy) tuple = Place(c, xSize.Width, xSize.Height);
		double item = tuple.Ax;
		double item2 = tuple.Ay;
		double item3 = tuple.Dx;
		double item4 = tuple.Dy;
		XRect r = Turned(item, item2, item3, item4, xSize.Width, xSize.Height, num);
		if (!c.OnSheet(r) || !c.Clear(r, 0.3, info: true))
		{
			c.Skip(r, c.OnSheet(r) ? null : (m.Name + ": off the sheet — change its position or nudge it in."));
			return;
		}
		c.Take(r);
		(double, double, double, double) tuple2 = InkCmyk[Math.Clamp(m.Ink, 0, 4)];
		XSolidBrush brush = new XSolidBrush(XColor.FromCmyk(tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4));
		XGraphicsState state = c.G.Save();
		c.G.TranslateTransform(c.Ox + item, c.Oy + item2);
		if (num != 0)
		{
			c.G.RotateTransform(num * 90);
		}
		c.G.DrawString(text, font, brush, new XRect(item3, item4, xSize.Width, xSize.Height), XStringFormats.TopLeft);
		c.G.Restore(state);
	}

	private static void Code(Ctx c)
	{
		SheetMark m = c.M;
		string text = c.S.Vars(m.Text ?? "").Trim();
		if (text.Length == 0)
		{
			return;
		}
		BarcodeFormat barcodeFormat = m.CodeType switch
		{
			1 => BarcodeFormat.DATA_MATRIX, 
			2 => BarcodeFormat.CODE_128, 
			3 => BarcodeFormat.CODE_39, 
			_ => BarcodeFormat.QR_CODE, 
		};
		switch (barcodeFormat)
		{
		case BarcodeFormat.CODE_39:
			text = new string((from ch in text.ToUpperInvariant()
				where (char.IsLetterOrDigit(ch) && ch < '\u0080') || " -.$/+%".IndexOf(ch) >= 0
				select ch).ToArray()).Trim();
			if (text.Length == 0)
			{
				c.Note(m.Name + ": Code 39 takes A–Z, 0–9 and - . $ / + % only.");
				return;
			}
			break;
		case BarcodeFormat.CODE_128:
			text = new string(text.Where((char ch) => ch >= ' ' && ch < '\u007f').ToArray());
			break;
		}
		Dictionary<EncodeHintType, object> dictionary = new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 0 };
		if (barcodeFormat == BarcodeFormat.QR_CODE)
		{
			dictionary[EncodeHintType.ERROR_CORRECTION] = ErrorCorrectionLevel.M;
		}
		BitMatrix bitMatrix;
		try
		{
			bitMatrix = new MultiFormatWriter().encode(text, barcodeFormat, 0, 0, dictionary);
		}
		catch (Exception ex)
		{
			c.Note(m.Name + ": " + ex.Message);
			return;
		}
		bool flag = ((barcodeFormat == BarcodeFormat.CODE_39 || barcodeFormat == BarcodeFormat.CODE_128) ? true : false);
		bool flag2 = flag;
		double num;
		double num2;
		double h;
		if (flag2)
		{
			num = Math.Max(P(0.25), P(Math.Max(5.0, m.SizeMm)) / (double)bitMatrix.Width);
			num2 = num * (double)bitMatrix.Width;
			h = Math.Max(P(5.0), num2 * 0.22);
		}
		else
		{
			num2 = (h = P(Math.Max(5.0, m.SizeMm)));
			num = num2 / (double)Math.Max(bitMatrix.Width, bitMatrix.Height);
		}
		int num3 = (m.Turn % 4 + 4) % 4;
		(double Ax, double Ay, double Dx, double Dy) tuple = Place(c, num2, h);
		double item = tuple.Ax;
		double item2 = tuple.Ay;
		double item3 = tuple.Dx;
		double item4 = tuple.Dy;
		XRect r = Turned(item, item2, item3, item4, num2, h, num3);
		XRect r2 = Inflate(r, flag2 ? P(2.0) : num);
		if (!c.OnSheet(r) || !c.Clear(r2, 0.0, info: true))
		{
			c.Skip(r);
			return;
		}
		c.Take(r2);
		XGraphicsState state = c.G.Save();
		c.G.TranslateTransform(c.Ox + item, c.Oy + item2);
		if (num3 != 0)
		{
			c.G.RotateTransform(num3 * 90);
		}
		Ctx ctx = c.At0();
		if (flag2)
		{
			int num4 = 0;
			while (num4 < bitMatrix.Width)
			{
				if (!bitMatrix[num4, 0])
				{
					num4++;
					continue;
				}
				int num5;
				for (num5 = num4; num5 < bitMatrix.Width && bitMatrix[num5, 0]; num5++)
				{
				}
				ctx.FillRect(item3 + (double)num4 * num, item4, (double)(num5 - num4) * num, h);
				num4 = num5;
			}
		}
		else
		{
			for (int num6 = 0; num6 < bitMatrix.Height; num6++)
			{
				int num7 = 0;
				while (num7 < bitMatrix.Width)
				{
					if (!bitMatrix[num7, num6])
					{
						num7++;
						continue;
					}
					int num8;
					for (num8 = num7; num8 < bitMatrix.Width && bitMatrix[num8, num6]; num8++)
					{
					}
					ctx.FillRect(item3 + (double)num7 * num, item4 + (double)num6 * num, (double)(num8 - num7) * num + 0.01, num + 0.01);
					num7 = num8;
				}
			}
		}
		c.G.Restore(state);
	}

	private static void Picture(Ctx c)
	{
		SheetMark m = c.M;
		string text = m.File ?? "";
		if (text.Length == 0)
		{
			c.Note(m.Name + ": choose a picture or PDF file.");
			return;
		}
		if (!File.Exists(text))
		{
			c.Note(m.Name + ": the file is missing — " + Path.GetFileName(text));
			return;
		}
		DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(text);
		byte[] item;
		lock (PicCache)
		{
			if (!PicCache.TryGetValue(text, out (DateTime, byte[]) value) || value.Item1 != lastWriteTimeUtc)
			{
				if (new FileInfo(text).Length > 62914560)
				{
					c.Note(m.Name + ": the file is too big for a mark (over 60 MB).");
					return;
				}
				value = (lastWriteTimeUtc, File.ReadAllBytes(text));
				PicCache[text] = value;
			}
			item = value.Item2;
		}
		bool flag = Path.GetExtension(text).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
		XPdfForm xPdfForm = null;
		XImage xImage = null;
		try
		{
			double num;
			double num2;
			if (flag)
			{
				xPdfForm = XPdfForm.FromStream(new MemoryStream(item, writable: false));
				xPdfForm.PageNumber = 1;
				num = Src.W(xPdfForm);
				num2 = Src.H(xPdfForm);
			}
			else
			{
				xImage = XImage.FromStream(new MemoryStream(item, writable: false));
				num = xImage.PointWidth;
				num2 = xImage.PointHeight;
			}
			if (num <= 0.0 || num2 <= 0.0)
			{
				return;
			}
			double num3 = P(Math.Max(2.0, m.SizeMm));
			double num4 = num3 * num2 / num;
			int num5 = (m.Turn % 4 + 4) % 4;
			(double Ax, double Ay, double Dx, double Dy) tuple = Place(c, num3, num4);
			double item2 = tuple.Ax;
			double item3 = tuple.Ay;
			double item4 = tuple.Dx;
			double item5 = tuple.Dy;
			XRect r = Turned(item2, item3, item4, item5, num3, num4, num5);
			if (!c.OnSheet(r) || (!m.UnderPages && !c.Clear(r, 0.3, info: true)))
			{
				c.Skip(r);
				return;
			}
			if (!m.UnderPages)
			{
				c.Take(r);
			}
			XGraphicsState state = c.G.Save();
			c.G.TranslateTransform(c.Ox + item2, c.Oy + item3);
			if (num5 != 0)
			{
				c.G.RotateTransform(num5 * 90);
			}
			if (xPdfForm != null)
			{
				Src.Draw(c.G, xPdfForm, item4, item5, num3, num4);
			}
			else
			{
				c.G.DrawImage(xImage, item4, item5, num3, num4);
			}
			c.G.Restore(state);
		}
		finally
		{
			xPdfForm?.Dispose();
			xImage?.Dispose();
		}
	}
}
