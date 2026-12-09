using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class PageSteps
{
	public sealed record PageBox(double W, double H, XRect Visible, XRect? Trim);

	public sealed class Item
	{
		public int Src;

		public double X;

		public double Y;

		public double W;

		public double H;

		public double Bleed;

		public bool Mirror;

		public int Rot;

		public double Scale = 1.0;

		public double FixW;

		public double FixH;

		public double ContentW => (((Rot % 180 == 0) ? W : H) + 2.0 * Bleed) * Scale;

		public double ContentH => (((Rot % 180 == 0) ? H : W) + 2.0 * Bleed) * Scale;

		public double OutW
		{
			get
			{
				if (!(FixW > 0.0))
				{
					return ContentW;
				}
				return FixW;
			}
		}

		public double OutH
		{
			get
			{
				if (!(FixH > 0.0))
				{
					return ContentH;
				}
				return FixH;
			}
		}

		public Item Copy()
		{
			return (Item)MemberwiseClone();
		}
	}

	public static readonly (string Id, string Title)[] Kinds = new (string, string)[9]
	{
		("keep", "Pages to use"),
		("size", "Cut size and bleed"),
		("scale", "Scale"),
		("same", "Same size for every page"),
		("turn", "Turn pages"),
		("clone", "Copies by pattern"),
		("cback", "Common back or front"),
		("groups", "Reorder in groups"),
		("slice", "Cut sheets back into pages")
	};

	private static readonly double Pt = 2.834645669291339;

	public static string Title(string kind)
	{
		return Kinds.FirstOrDefault(((string Id, string Title) k) => k.Id == kind).Title ?? kind;
	}

	public static PageStep New(string kind)
	{
		return kind switch
		{
			"keep" => new PageStep
			{
				Kind = kind,
				Pages = "1-end"
			}, 
			"size" => new PageStep
			{
				Kind = kind,
				CutFrom = 0,
				BleedFrom = 0,
				BleedMm = 2.0
			}, 
			"scale" => new PageStep
			{
				Kind = kind,
				ScaleBy = 0,
				Percent = 100.0,
				WidthMm = 90.0,
				HeightMm = 54.0
			}, 
			"same" => new PageStep
			{
				Kind = kind,
				WidthMm = 90.0,
				HeightMm = 54.0
			}, 
			"turn" => new PageStep
			{
				Kind = kind,
				Which = 2,
				Degrees = 90
			}, 
			"clone" => new PageStep
			{
				Kind = kind,
				Pattern = "2 1"
			}, 
			"cback" => new PageStep
			{
				Kind = kind,
				CommonPage = 0,
				AsFront = false
			}, 
			"groups" => new PageStep
			{
				Kind = kind,
				GroupSize = 2,
				GroupOrder = "2 1"
			}, 
			"slice" => new PageStep
			{
				Kind = kind,
				Rows = 2,
				Columns = 2
			}, 
			_ => new PageStep
			{
				Kind = "keep"
			}, 
		};
	}

	public static bool Any(IEnumerable<PageStep>? steps)
	{
		return steps?.Any((PageStep s) => s?.On ?? false) ?? false;
	}

	public static List<PageStep> CloneList(IEnumerable<PageStep>? steps)
	{
		return steps?.Where((PageStep s) => s != null).Select((PageStep s) => s.Clone()).ToList() ?? new List<PageStep>();
	}

	private static string N(double v)
	{
		return v.ToString("0.##", CultureInfo.InvariantCulture);
	}

	public static string Summary(PageStep s)
	{
		return s.Kind switch
		{
			"keep" => (s.Invert ? "Leave out " : "Use ") + (string.IsNullOrWhiteSpace(s.Pages) ? "—" : s.Pages.Trim()), 
			"size" => ((s.CutFrom == 0) ? "Trim box" : "Whole page") + " · " + ((s.BleedFrom == 2) ? "no bleed" : (N(s.BleedMm) + " mm bleed" + ((s.BleedFrom == 1) ? ", mirrored" : ""))), 
			"scale" => (s.ScaleBy == 0) ? (N(s.Percent) + " %") : ("Fit in " + N(s.WidthMm) + " × " + N(s.HeightMm) + " mm"), 
			"same" => N(s.WidthMm) + " × " + N(s.HeightMm) + " mm, centred", 
			"turn" => (new string[5] { "All pages", "Landscape pages", "Portrait pages", "Odd pages", "Even pages" })[Math.Clamp(s.Which, 0, 4)] + " by " + NormDeg(s.Degrees) + "°", 
			"clone" => "Copies " + (string.IsNullOrWhiteSpace(s.Pattern) ? "—" : s.Pattern.Trim()), 
			"cback" => ((s.CommonPage == 1) ? "First page" : "Last page") + " as the " + (s.AsFront ? "front" : "back") + " of every page", 
			"groups" => "Groups of " + Math.Max(1, s.GroupSize) + ", order " + (string.IsNullOrWhiteSpace(s.GroupOrder) ? "—" : s.GroupOrder.Trim()), 
			"slice" => Math.Max(1, s.Rows) + " × " + Math.Max(1, s.Columns) + " pieces from every page", 
			_ => "", 
		};
	}

	public static string UsageTag(IEnumerable<PageStep>? steps)
	{
		List<string> list = steps?.Where((PageStep s) => s?.On ?? false).Select((PageStep s) => s.Kind).Distinct()
			.ToList();
		if (list == null || list.Count <= 0)
		{
			return "";
		}
		return " · steps:" + string.Join("+", list);
	}

	private static int NormDeg(int d)
	{
		int num = (d / 90 * 90 % 360 + 360) % 360;
		if (num != 0)
		{
			return num;
		}
		return 90;
	}

	public static List<int> ParsePages(string? text, int count)
	{
		List<int> list = new List<int>();
		if (count <= 0)
		{
			return list;
		}
		text = (text ?? "").Trim().ToLowerInvariant();
		if (text.Length == 0 || text == "all")
		{
			for (int i = 0; i < count; i++)
			{
				list.Add(i);
			}
			return list;
		}
		text = Regex.Replace(text, "\\s*-\\s*", "-");
		string[] array = text.Split(new char[4] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		for (int j = 0; j < array.Length; j++)
		{
			string[] array2 = Regex.Replace(Regex.Replace(array[j].Replace(" ", ""), "(end|last)-(\\d+)", "e$2"), "(end|last)", "e0").Split('-');
			if (array2.Length == 1)
			{
				int? num = One(array2[0]);
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					if (valueOrDefault >= 1 && valueOrDefault <= count)
					{
						list.Add(valueOrDefault - 1);
					}
				}
			}
			else
			{
				if (array2.Length != 2)
				{
					continue;
				}
				int? num = One(array2[0]);
				if (!num.HasValue)
				{
					continue;
				}
				int valueOrDefault2 = num.GetValueOrDefault();
				num = One(array2[1]);
				if (!num.HasValue)
				{
					continue;
				}
				int valueOrDefault3 = num.GetValueOrDefault();
				valueOrDefault2 = Math.Clamp(valueOrDefault2, 1, count);
				valueOrDefault3 = Math.Clamp(valueOrDefault3, 1, count);
				if (valueOrDefault2 <= valueOrDefault3)
				{
					for (int k = valueOrDefault2; k <= valueOrDefault3; k++)
					{
						list.Add(k - 1);
					}
					continue;
				}
				for (int num2 = valueOrDefault2; num2 >= valueOrDefault3; num2--)
				{
					list.Add(num2 - 1);
				}
			}
		}
		return list;
		int? One(string t)
		{
			if (t.Length > 1 && t[0] == 'e' && int.TryParse(t.Substring(1), out var result))
			{
				return count - result;
			}
			if (!int.TryParse(t, out var result2))
			{
				return null;
			}
			return result2;
		}
	}

	public static List<PageBox> ReadBoxes(string path)
	{
		List<PageBox> list = new List<PageBox>();
		using PdfDocument pdfDocument = PdfReader.Open(path, PdfDocumentOpenMode.Import);
		for (int i = 0; i < pdfDocument.PageCount; i++)
		{
			PdfPage pg = pdfDocument.Pages[i];
			PdfRectangle mediaBox = pg.MediaBox;
			double mx0 = Math.Min(mediaBox.X1, mediaBox.X2);
			double my1 = Math.Max(mediaBox.Y1, mediaBox.Y2);
			double mw = Math.Abs(mediaBox.Width);
			double mh = Math.Abs(mediaBox.Height);
			int rot = (pg.Rotate % 360 + 360) % 360 / 90 * 90;
			int num = rot;
			bool flag = ((num == 90 || num == 270) ? true : false);
			bool flag2 = flag;
			double num2 = (flag2 ? mh : mw);
			double num3 = (flag2 ? mw : mh);
			XRect visible = Box("/CropBox") ?? new XRect(0.0, 0.0, num2, num3);
			XRect? trim = Box("/TrimBox");
			if (trim.HasValue)
			{
				XRect valueOrDefault = trim.GetValueOrDefault();
				if (valueOrDefault.Width >= num2 - 0.5 && valueOrDefault.Height >= num3 - 0.5)
				{
					trim = null;
				}
			}
			list.Add(new PageBox(num2, num3, visible, trim));
			XRect? Box(string key)
			{
				try
				{
					if (!pg.Elements.ContainsKey(key))
					{
						return null;
					}
					PdfRectangle rectangle = pg.Elements.GetRectangle(key);
					double num4 = Math.Max(Math.Min(rectangle.X1, rectangle.X2), mx0);
					double num5 = Math.Min(Math.Max(rectangle.X1, rectangle.X2), mx0 + mw);
					double num6 = Math.Max(Math.Min(rectangle.Y1, rectangle.Y2), my1 - mh);
					double num7 = Math.Min(Math.Max(rectangle.Y1, rectangle.Y2), my1);
					if (num5 - num4 < 1.0 || num7 - num6 < 1.0)
					{
						return null;
					}
					double num8 = num4 - mx0;
					double num9 = my1 - num7;
					double num10 = num5 - num4;
					double num11 = num7 - num6;
					var (x, y, width, height) = rot switch
					{
						90 => (mh - num9 - num11, num8, num11, num10), 
						180 => (mw - num8 - num10, mh - num9 - num11, num10, num11), 
						270 => (num9, mw - num8 - num10, num11, num10), 
						_ => (num8, num9, num10, num11), 
					};
					return new XRect(x, y, width, height);
				}
				catch
				{
					return null;
				}
			}
		}
		return list;
	}

	public static List<Item> Plan(IReadOnlyList<PageBox> boxes, IEnumerable<PageStep>? steps)
	{
		List<Item> list = boxes.Select((PageBox b, int i) => new Item
		{
			Src = i,
			X = 0.0,
			Y = 0.0,
			W = b.W,
			H = b.H
		}).ToList();
		if (steps == null)
		{
			return list;
		}
		foreach (PageStep step in steps)
		{
			if (step != null && step.On)
			{
				list = Step(step, list, boxes);
			}
		}
		return list;
	}

	private static List<int> Numbers(string? text)
	{
		return (from t in (text ?? "").Split(new char[3] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
			select (!int.TryParse(t, out var result)) ? (-1) : result into v
			where v >= 0
			select v).ToList();
	}

	private static List<Item> Step(PageStep s, List<Item> items, IReadOnlyList<PageBox> boxes)
	{
		switch (s.Kind)
		{
		case "keep":
		{
			List<int> list4 = ParsePages(s.Pages, items.Count);
			if (s.Invert)
			{
				HashSet<int> drop = new HashSet<int>(list4);
				return items.Where((Item _, int item7) => !drop.Contains(item7)).ToList();
			}
			return list4.Select((int index) => items[index].Copy()).ToList();
		}
		case "size":
		{
			double b = ((s.BleedFrom == 2) ? 0.0 : (Math.Clamp(s.BleedMm, 0.0, 50.0) * Pt));
			return items.Select((Item it) =>
			{
				PageBox pageBox = boxes[it.Src];
				XRect xRect = ((s.CutFrom != 0) ? pageBox.Visible : (pageBox.Trim ?? pageBox.Visible));
				Item item7 = it.Copy();
				item7.X = xRect.X;
				item7.Y = xRect.Y;
				item7.W = xRect.Width;
				item7.H = xRect.Height;
				item7.Bleed = b;
				item7.Mirror = s.BleedFrom == 1 && b > 0.0;
				return item7;
			}).ToList();
		}
		case "scale":
			return items.Select((Item it) =>
			{
				Item item7 = it.Copy();
				double num12;
				if (s.ScaleBy == 0)
				{
					num12 = Math.Clamp(s.Percent, 1.0, 1000.0) / 100.0;
				}
				else
				{
					double num13 = Math.Max(1.0, s.WidthMm) * Pt;
					num12 = Math.Min(val2: Math.Max(1.0, s.HeightMm) * Pt / Math.Max(1E-06, it.OutH), val1: num13 / Math.Max(1E-06, it.OutW));
				}
				item7.Scale *= num12;
				item7.FixW *= num12;
				item7.FixH *= num12;
				return item7;
			}).ToList();
		case "same":
			return items.Select((Item it) =>
			{
				Item item7 = it.Copy();
				item7.FixW = Math.Max(1.0, s.WidthMm) * Pt;
				item7.FixH = Math.Max(1.0, s.HeightMm) * Pt;
				return item7;
			}).ToList();
		case "turn":
		{
			int deg = NormDeg(s.Degrees);
			return items.Select((Item it, int num12) =>
			{
				bool flag = it.OutW > it.OutH + 0.5;
				bool flag2 = it.OutH > it.OutW + 0.5;
				if (!(s.Which switch
				{
					1 => flag, 
					2 => flag2, 
					3 => num12 % 2 == 0, 
					4 => num12 % 2 == 1, 
					_ => true, 
				}))
				{
					return it;
				}
				Item item7 = it.Copy();
				item7.Rot = (item7.Rot + deg) % 360;
				if (deg != 180 && item7.FixW > 0.0)
				{
					Item item8 = item7;
					Item item9 = item7;
					double fixH = item7.FixH;
					double fixW = item7.FixW;
					item8.FixW = fixH;
					item9.FixH = fixW;
				}
				return item7;
			}).ToList();
		}
		case "clone":
		{
			List<int> list6 = Numbers(s.Pattern);
			if (list6.Count == 0)
			{
				return items;
			}
			List<Item> list7 = new List<Item>();
			for (int num10 = 0; num10 < items.Count; num10++)
			{
				for (int num11 = 0; num11 < list6[num10 % list6.Count]; num11++)
				{
					list7.Add(items[num10].Copy());
				}
			}
			return list7;
		}
		case "cback":
		{
			if (items.Count < 2)
			{
				return items;
			}
			int num8 = ((s.CommonPage != 1) ? (items.Count - 1) : 0);
			Item item6 = items[num8];
			List<Item> list5 = new List<Item>();
			for (int num9 = 0; num9 < items.Count; num9++)
			{
				if (num9 != num8)
				{
					if (s.AsFront)
					{
						list5.Add(item6.Copy());
						list5.Add(items[num9].Copy());
					}
					else
					{
						list5.Add(items[num9].Copy());
						list5.Add(item6.Copy());
					}
				}
			}
			return list5;
		}
		case "groups":
		{
			int n = Math.Clamp(s.GroupSize, 1, 256);
			List<int> list2 = (from num12 in Numbers(s.GroupOrder)
				where num12 >= 1 && num12 <= n
				select num12).ToList();
			if (list2.Count == 0)
			{
				return items;
			}
			List<Item> list3 = new List<Item>();
			for (int num7 = 0; num7 < items.Count; num7 += n)
			{
				foreach (int item10 in list2)
				{
					if (num7 + item10 - 1 < items.Count)
					{
						list3.Add(items[num7 + item10 - 1].Copy());
					}
				}
			}
			return list3;
		}
		case "slice":
		{
			int num = Math.Clamp(s.Rows, 1, 50);
			int num2 = Math.Clamp(s.Columns, 1, 50);
			List<Item> list = new List<Item>();
			{
				foreach (Item item11 in items)
				{
					for (int i = 0; i < num; i++)
					{
						for (int j = 0; j < num2; j++)
						{
							double u = (double)j / (double)num2;
							double u2 = (double)(j + 1) / (double)num2;
							double v = (double)i / (double)num;
							double v2 = (double)(i + 1) / (double)num;
							(double X, double Y) tuple = Back(item11.Rot, u, v);
							double item = tuple.X;
							double item2 = tuple.Y;
							(double X, double Y) tuple2 = Back(item11.Rot, u2, v2);
							double item3 = tuple2.X;
							double item4 = tuple2.Y;
							double num3 = Math.Min(item, item3);
							double num4 = Math.Max(item, item3);
							double num5 = Math.Min(item2, item4);
							double num6 = Math.Max(item2, item4);
							Item item5 = item11.Copy();
							item5.X = item11.X + num3 * item11.W;
							item5.Y = item11.Y + num5 * item11.H;
							item5.W = (num4 - num3) * item11.W;
							item5.H = (num6 - num5) * item11.H;
							item5.Bleed = 0.0;
							item5.Mirror = false;
							item5.FixW = 0.0;
							item5.FixH = 0.0;
							list.Add(item5);
						}
					}
				}
				return list;
			}
		}
		default:
			return items;
		}
	}

	private static (double X, double Y) Back(int rot, double u, double v)
	{
		return rot switch
		{
			90 => (X: v, Y: 1.0 - u), 
			180 => (X: 1.0 - u, Y: 1.0 - v), 
			270 => (X: 1.0 - v, Y: u), 
			_ => (X: u, Y: v), 
		};
	}

	public static int Apply(string src, IReadOnlyList<PageStep> steps, string dst, CancellationToken ct = default(CancellationToken))
	{
		List<Item> list = Plan(ReadBoxes(src), steps);
		if (list.Count == 0)
		{
			throw new InvalidOperationException("The page steps leave no pages — look at “Pages to use”.");
		}
		using XPdfForm form = XPdfForm.FromFile(src);
		using PdfDocument pdfDocument = new PdfDocument();
		pdfDocument.Info.Creator = "PrintJi page steps";
		foreach (Item item in list)
		{
			ct.ThrowIfCancellationRequested();
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromPoint(Math.Max(1.0, item.OutW));
			pdfPage.Height = XUnit.FromPoint(Math.Max(1.0, item.OutH));
			using (XGraphics g = XGraphics.FromPdfPage(pdfPage))
			{
				Draw(g, form, item);
			}
			if (item.Bleed > 0.0 && item.FixW <= 0.0)
			{
				double num = item.Bleed * item.Scale;
				pdfPage.TrimBox = new PdfRectangle(new XRect(num, num, item.OutW - 2.0 * num, item.OutH - 2.0 * num));
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dst)) ?? ".");
		pdfDocument.Save(dst);
		return list.Count;
	}

	private static void Draw(XGraphics g, XPdfForm form, Item it)
	{
		form.PageNumber = it.Src + 1;
		double fw = form.PointWidth;
		double fh = form.PointHeight;
		g.TranslateTransform(it.OutW / 2.0, it.OutH / 2.0);
		if (it.Rot != 0)
		{
			g.RotateTransform(it.Rot);
		}
		g.ScaleTransform(it.Scale);
		double ox = 0.0 - (it.X + it.W / 2.0);
		double oy = 0.0 - (it.Y + it.H / 2.0);
		double num = it.W / 2.0;
		double num2 = it.H / 2.0;
		double bleed = it.Bleed;
		XRect rect = new XRect(0.0 - num, 0.0 - num2, it.W, it.H);
		if (it.Mirror && bleed > 0.0)
		{
			Strip(new XRect(0.0 - num - bleed, 0.0 - num2, bleed, it.H), flipX: true, flipY: false, 0.0 - num, 0.0);
			Strip(new XRect(num, 0.0 - num2, bleed, it.H), flipX: true, flipY: false, num, 0.0);
			Strip(new XRect(0.0 - num, 0.0 - num2 - bleed, it.W, bleed), flipX: false, flipY: true, 0.0, 0.0 - num2);
			Strip(new XRect(0.0 - num, num2, it.W, bleed), flipX: false, flipY: true, 0.0, num2);
			Strip(new XRect(0.0 - num - bleed, 0.0 - num2 - bleed, bleed, bleed), flipX: true, flipY: true, 0.0 - num, 0.0 - num2);
			Strip(new XRect(num, 0.0 - num2 - bleed, bleed, bleed), flipX: true, flipY: true, num, 0.0 - num2);
			Strip(new XRect(0.0 - num - bleed, num2, bleed, bleed), flipX: true, flipY: true, 0.0 - num, num2);
			Strip(new XRect(num, num2, bleed, bleed), flipX: true, flipY: true, num, num2);
			XGraphicsState state = g.Save();
			g.IntersectClip(rect);
			g.DrawImage(form, ox, oy, fw, fh);
			g.Restore(state);
		}
		else
		{
			XGraphicsState state2 = g.Save();
			g.IntersectClip(new XRect(0.0 - num - bleed, 0.0 - num2 - bleed, it.W + 2.0 * bleed, it.H + 2.0 * bleed));
			g.DrawImage(form, ox, oy, fw, fh);
			g.Restore(state2);
		}
		void Strip(XRect clip, bool flipX, bool flipY, double ex, double ey)
		{
			XGraphicsState state3 = g.Save();
			g.IntersectClip(clip);
			g.TranslateTransform(ex, ey);
			g.ScaleTransform((!flipX) ? 1 : (-1), (!flipY) ? 1 : (-1));
			g.TranslateTransform(0.0 - ex, 0.0 - ey);
			g.DrawImage(form, ox, oy, fw, fh);
			g.Restore(state3);
		}
	}
}
