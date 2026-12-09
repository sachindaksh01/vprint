using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SunderImpose;

internal static class PressCheck
{
	public sealed class Finding
	{
		public string Level = "";

		public string What = "";

		public string Where = "";

		public string Fix = "";
	}

	public sealed class Report
	{
		public Preflight.Result? Pre;

		public PressEngine.ScanResult? Scan;

		public List<Finding> Findings = new List<Finding>();

		public int Stop;

		public int Check;

		public bool NoBleed;

		public bool Read
		{
			get
			{
				if (Pre == null)
				{
					return Scan != null;
				}
				return true;
			}
		}

		public string Verdict
		{
			get
			{
				if (Read)
				{
					if (Stop <= 0)
					{
						if (Check <= 0)
						{
							return "Press-ready";
						}
						return $"{Check} to check";
					}
					return $"{Stop} to fix" + ((Check > 0) ? $"  ·  {Check} to check" : "");
				}
				return "Could not be read";
			}
		}
	}

	public enum View
	{
		All,
		Cyan,
		Magenta,
		Yellow,
		Black,
		Heavy
	}

	private const double LowDpi = 150.0;

	private const double WarnDpi = 250.0;

	private const double SafeEdgeMm = 3.0;

	private static readonly (byte R, byte G, byte B)[] InkRgb = new (byte, byte, byte)[4]
	{
		(0, 174, 239),
		(236, 0, 140),
		(byte.MaxValue, 221, 0),
		(35, 31, 32)
	};

	public static Report Analyse(string pdf, double tac)
	{
		Task<Preflight.Result> task = Task.Run(() => Preflight.Analyse(pdf));
		Task<PressEngine.ScanResult> task2 = Task.Run(() => PressEngine.Scan(pdf, tac));
		InlineArray2<Task> buffer = default;
		buffer[0] = task;
		buffer[1] = task2;
		Task.WaitAll(buffer);
		Report report = new Report
		{
			Pre = task.Result
		};
		PressEngine.ScanResult result = task2.Result;
		report.Scan = ((result != null && result.Ok) ? result : null);
		Judge(report, tac);
		return report;
	}

	public static void Judge(Report r, double tac)
	{
		List<Finding> list = r.Findings;
		list.Clear();
		r.Stop = (r.Check = 0);
		PressEngine.ScanResult scan = r.Scan;
		if (scan != null)
		{
			List<PressEngine.PageFacts> list2 = scan.Pages.Where((PressEngine.PageFacts p) => p.RgbBlackText > 0).ToList();
			if (list2.Count > 0)
			{
				Add("stop", "Black text is RGB — the RIP makes it four-colour black, and it fringes", Pages(list2.Select((PressEngine.PageFacts p) => p.N)), "k");
			}
			List<PressEngine.PageFacts> list3 = scan.Pages.Where((PressEngine.PageFacts p) => p.RichText + p.RichFine > 0).ToList();
			if (list3.Count > 0)
			{
				Add("stop", "Black text or fine lines are built from four inks — they belong on K alone", Pages(list3.Select((PressEngine.PageFacts p) => p.N)) + $"  ·  {list3.Sum((PressEngine.PageFacts p) => p.RichText + p.RichFine)} place(s)", "rich");
			}
			int num = scan.Sum((PressEngine.PageFacts p) => p.RgbOps);
			int num2 = scan.Sum((PressEngine.PageFacts p) => p.RgbImages) + scan.Sum((PressEngine.PageFacts p) => p.RgbInline);
			int rgbShadings = scan.RgbShadings;
			if (num + num2 + rgbShadings > 0)
			{
				List<string> list4 = new List<string>();
				if (num > 0)
				{
					list4.Add($"{num} colour{((num == 1) ? "" : "s")}");
				}
				if (num2 > 0)
				{
					list4.Add($"{num2} picture{((num2 == 1) ? "" : "s")}");
				}
				if (rgbShadings > 0)
				{
					list4.Add($"{rgbShadings} gradient{((rgbShadings == 1) ? "" : "s")}");
				}
				IEnumerable<int> enumerable = from p in scan.Pages
					where p.RgbOps + p.RgbImages + p.RgbInline > 0
					select p.N;
				Add("check", "RGB in the file — every RIP converts it its own way", string.Join(", ", list4) + (enumerable.Any() ? ("  ·  " + Pages(enumerable)) : ""), "cmyk");
			}
			else if (scan.Sum((PressEngine.PageFacts p) => p.RgbGroups) > 0)
			{
				Add("check", "Transparency is blended in RGB — a K-only black can come back as four inks", Pages(from p in scan.Pages
					where p.RgbGroups > 0
					select p.N), "cmyk");
			}
			List<PressEngine.PageFacts> list5 = scan.Pages.Where((PressEngine.PageFacts p) => p.Blend > 0).ToList();
			if (list5.Count > 0)
			{
				Add("check", "Blend modes (Screen, Overlay, Difference …) — they give another result in press inks, so these pages are not converted here", Pages(list5.Select((PressEngine.PageFacts p) => p.N)));
			}
			if (scan.Spots.Count > 0)
			{
				Add("check", $"{scan.Spots.Count} spot ink{((scan.Spots.Count == 1) ? "" : "s")} — each is one more plate unless the RIP converts it", string.Join(", ", scan.Spots.Take(4)) + ((scan.Spots.Count > 4) ? "…" : ""));
			}
			List<PressEngine.PageFacts> list6 = scan.Pages.Where((PressEngine.PageFacts p) => p.TacOver >= 0.5).ToList();
			if (list6.Count > 0)
			{
				PressEngine.PageFacts pageFacts = list6.OrderByDescending((PressEngine.PageFacts p) => p.TacMax).First();
				Add("check", $"Ink is heavier than {tac:0} % — it will set off and dry slowly", $"up to {pageFacts.TacMax:0} % on page {pageFacts.N}" + ((list6.Count > 1) ? $"  ·  {list6.Count} pages" : ""));
			}
		}
		else if (r.Pre != null)
		{
			Add("check", "The colours could not be read — RGB, black build and ink weight are not checked", PressEngine.Available ? "the print engine gave no answer for this file" : "the print engine is not installed");
		}
		Preflight.Result pre = r.Pre;
		if (pre != null)
		{
			if (pre.Encrypted)
			{
				Add("stop", "The PDF is password-protected — a RIP may refuse it", "whole file");
			}
			if (pre.Repaired)
			{
				Add("check", "The file was damaged and had to be repaired to read it", "whole file");
			}
			List<(int N, Preflight.Img i)> source = (from x in pre.Pages.SelectMany((Preflight.PageInfo p) => p.Images.Select((Preflight.Img i) => (N: p.N, i: i)))
				where x.i.Dpi > 0.0
				orderby x.i.Dpi
				select x).ToList();
			List<(int, Preflight.Img)> list7 = source.Where(((int N, Preflight.Img i) x) => x.i.Dpi < 150.0).ToList();
			List<(int, Preflight.Img)> list8 = source.Where(((int N, Preflight.Img i) x) => x.i.Dpi >= 150.0 && x.i.Dpi < 250.0).ToList();
			if (list7.Count > 0)
			{
				Add("stop", $"{list7.Count} picture{((list7.Count == 1) ? "" : "s")} below {150.0:0} dpi — will print soft", $"worst {list7[0].Item2.Dpi:0} dpi on page {list7[0].Item1}");
			}
			if (list8.Count > 0)
			{
				Add("check", $"{list8.Count} picture{((list8.Count == 1) ? "" : "s")} under {250.0:0} dpi — not press-sharp", Pages(list8.Select(((int N, Preflight.Img i) x) => x.N)));
			}
			List<Preflight.PageInfo> list9 = pre.Pages.Where((Preflight.PageInfo p) => !p.Empty && p.EdgeMm < 3.0 && p.BleedMm < 1.0).ToList();
			r.NoBleed = list9.Count > 0;
			if (list9.Count > 0)
			{
				Add("stop", "Ink runs to the cut and the file has no bleed", Pages(list9.Select((Preflight.PageInfo p) => p.N)), "bleed");
			}
			List<string> list10 = pre.Pages.SelectMany((Preflight.PageInfo p) => p.FontsMissing).Distinct().ToList();
			if (list10.Count > 0)
			{
				Add("stop", $"{list10.Count} font{((list10.Count == 1) ? " is" : "s are")} not embedded — the text may change at the RIP", string.Join(", ", list10.Take(3)));
			}
			List<string> list11 = pre.Pages.Select((Preflight.PageInfo p) => $"{p.WMm:0.#}×{p.HMm:0.#}").Distinct().ToList();
			if (list11.Count > 1)
			{
				Add("check", $"Pages are not all one size ({list11.Count} sizes)", string.Join(" · ", list11.Take(4)));
			}
			int num3 = Enumerable.Count(pre.Pages, (Preflight.PageInfo p) => p.Empty);
			if (num3 > 0)
			{
				Add("check", $"{num3} blank page{((num3 == 1) ? "" : "s")}", "");
			}
		}
		if (r.Read && list.Count == 0)
		{
			Add("ok", "Nothing found — this file is press-ready", "");
		}
		Dictionary<string, int> order = new Dictionary<string, int>
		{
			["stop"] = 0,
			["check"] = 1,
			["ok"] = 2
		};
		List<Finding> collection = list.OrderBy((Finding f) => order.GetValueOrDefault(f.Level, 3)).ToList();
		list.Clear();
		list.AddRange(collection);
		void Add(string level, string what, string where, string fix = "")
		{
			list.Add(new Finding
			{
				Level = level,
				What = what,
				Where = where,
				Fix = fix
			});
			if (level == "stop")
			{
				r.Stop++;
			}
			else if (level == "check")
			{
				r.Check++;
			}
		}
		static string Pages(IEnumerable<int> ns)
		{
			List<int> list12 = (from n in ns.Distinct()
				orderby n
				select n).ToList();
			if (list12.Count != 0)
			{
				if (list12.Count != 1)
				{
					if (list12.Count > 4)
					{
						return $"pages {list12[0]}, {list12[1]}, {list12[2]} and {list12.Count - 3} more";
					}
					return "pages " + string.Join(", ", list12);
				}
				return "page " + list12[0];
			}
			return "";
		}
	}

	public static BitmapSource Picture(PlateInk.Separations s, View view, double tac)
	{
		int width = s.Width;
		int height = s.Height;
		int num = width * height;
		byte[] array = new byte[num * 4];
		switch (view)
		{
		case View.Heavy:
		{
			int num5 = (int)Math.Round(tac * 255.0 / 100.0);
			byte[] array3 = s.Ink[0];
			byte[] array4 = s.Ink[1];
			byte[] array5 = s.Ink[2];
			byte[] array6 = s.Ink[3];
			for (int j = 0; j < num; j++)
			{
				int num6 = array3[j] + array4[j] + array5[j] + array6[j];
				int num7 = j * 4;
				if (num6 > num5)
				{
					array[num7] = 40;
					array[num7 + 1] = 40;
					array[num7 + 2] = 235;
				}
				else
				{
					byte b = (byte)(255 - Math.Min(255, num6) * 150 / 1020 - ((num6 > 0) ? 12 : 0));
					array[num7] = (array[num7 + 1] = (array[num7 + 2] = b));
				}
				array[num7 + 3] = byte.MaxValue;
			}
			break;
		}
		case View.All:
		{
			byte[] array7 = s.Ink[0];
			byte[] array8 = s.Ink[1];
			byte[] array9 = s.Ink[2];
			byte[] array10 = s.Ink[3];
			for (int k = 0; k < num; k++)
			{
				double r = 255.0;
				double g = 255.0;
				double b2 = 255.0;
				Lay(array7[k], InkRgb[0]);
				Lay(array8[k], InkRgb[1]);
				Lay(array9[k], InkRgb[2]);
				Lay(array10[k], InkRgb[3]);
				int num8 = k * 4;
				array[num8] = (byte)b2;
				array[num8 + 1] = (byte)g;
				array[num8 + 2] = (byte)r;
				array[num8 + 3] = byte.MaxValue;
				void Lay(byte cov, (byte R, byte G, byte B) ink)
				{
					if (cov != 0)
					{
						double num9 = (double)(int)cov / 255.0;
						r *= 1.0 - num9 * (1.0 - (double)(int)ink.R / 255.0);
						g *= 1.0 - num9 * (1.0 - (double)(int)ink.G / 255.0);
						b2 *= 1.0 - num9 * (1.0 - (double)(int)ink.B / 255.0);
					}
				}
			}
			break;
		}
		default:
		{
			int num2 = (int)(view - 1);
			(byte, byte, byte) tuple = InkRgb[num2];
			byte[] array2 = s.Ink[num2];
			for (int i = 0; i < num; i++)
			{
				int num3 = array2[i];
				int num4 = i * 4;
				array[num4] = (byte)(255 - num3 * (255 - tuple.Item3) / 255);
				array[num4 + 1] = (byte)(255 - num3 * (255 - tuple.Item2) / 255);
				array[num4 + 2] = (byte)(255 - num3 * (255 - tuple.Item1) / 255);
				array[num4 + 3] = byte.MaxValue;
			}
			break;
		}
		}
		BitmapSource bitmapSource = BitmapSource.Create(width, height, 96.0, 96.0, PixelFormats.Bgra32, null, array, width * 4);
		((Freezable)bitmapSource).Freeze();
		return bitmapSource;
	}
}
