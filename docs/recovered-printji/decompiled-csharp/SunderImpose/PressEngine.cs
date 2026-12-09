using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SunderImpose;

internal static class PressEngine
{
	public sealed class PageFacts
	{
		[JsonPropertyName("n")]
		public int N { get; set; }

		[JsonPropertyName("rgb_ops")]
		public int RgbOps { get; set; }

		[JsonPropertyName("rgb_black_text")]
		public int RgbBlackText { get; set; }

		[JsonPropertyName("rich_text")]
		public int RichText { get; set; }

		[JsonPropertyName("rich_fine")]
		public int RichFine { get; set; }

		[JsonPropertyName("rgb_images")]
		public int RgbImages { get; set; }

		[JsonPropertyName("rgb_inline")]
		public int RgbInline { get; set; }

		[JsonPropertyName("rgb_groups")]
		public int RgbGroups { get; set; }

		[JsonPropertyName("unsafe")]
		public int Unsafe { get; set; }

		[JsonPropertyName("blend")]
		public int Blend { get; set; }

		[JsonPropertyName("spots")]
		public List<string> Spots { get; set; } = new List<string>();

		[JsonPropertyName("cov")]
		public double[]? Cov { get; set; }

		[JsonPropertyName("tac_max")]
		public double TacMax { get; set; }

		[JsonPropertyName("tac_over")]
		public double TacOver { get; set; }
	}

	public sealed class ScanResult
	{
		[JsonPropertyName("ok")]
		public bool Ok { get; set; }

		[JsonPropertyName("error")]
		public string Error { get; set; } = "";

		[JsonPropertyName("pages")]
		public List<PageFacts> Pages { get; set; } = new List<PageFacts>();

		[JsonPropertyName("rgb_shadings")]
		public int RgbShadings { get; set; }

		[JsonPropertyName("left_shadings")]
		public int LeftShadings { get; set; }

		[JsonPropertyName("spots")]
		public List<string> Spots { get; set; } = new List<string>();

		[JsonPropertyName("other")]
		public PageFacts? Other { get; set; }

		[JsonPropertyName("profile")]
		public string Profile { get; set; } = "";

		public bool AnyRgb => Sum((PageFacts p) => p.RgbOps + p.RgbImages + p.RgbInline + p.RgbGroups) + RgbShadings > 0;

		public bool AnyRich => Sum((PageFacts p) => p.RichText + p.RichFine) > 0;

		public int Sum(Func<PageFacts, int> f)
		{
			return Pages.Sum(f) + ((Other != null) ? f(Other) : 0);
		}
	}

	public sealed class FixResult
	{
		[JsonPropertyName("ok")]
		public bool Ok { get; set; }

		[JsonPropertyName("error")]
		public string Error { get; set; } = "";

		[JsonPropertyName("pages")]
		public int Pages { get; set; }

		[JsonPropertyName("changed")]
		public Dictionary<string, JsonElement> Changed { get; set; } = new Dictionary<string, JsonElement>();

		[JsonPropertyName("left")]
		public Dictionary<string, int> Left { get; set; } = new Dictionary<string, int>();

		[JsonPropertyName("profile")]
		public string Profile { get; set; } = "";

		[JsonPropertyName("look")]
		public List<LookPage> Look { get; set; } = new List<LookPage>();

		public bool Clean
		{
			get
			{
				if (Ok && Remaining("unsafe") == 0)
				{
					return Look.Count == 0;
				}
				return false;
			}
		}

		public int Did(string key)
		{
			if (!Changed.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.Number)
			{
				return 0;
			}
			return value.GetInt32();
		}

		public int Remaining(string key)
		{
			return Left.GetValueOrDefault(key);
		}

		public string Summary()
		{
			List<string> list = new List<string>();
			int num = Did("rgb_ops");
			int num2 = Did("rgb_images");
			int num3 = Did("rgb_shadings") - Did("left_shadings");
			List<string> list2 = new List<string>();
			if (num > 0)
			{
				list2.Add($"{num} colour{((num == 1) ? "" : "s")}");
			}
			if (num2 > 0)
			{
				list2.Add($"{num2} picture{((num2 == 1) ? "" : "s")}");
			}
			if (num3 > 0)
			{
				list2.Add($"{num3} gradient{((num3 == 1) ? "" : "s")}");
			}
			if (list2.Count > 0)
			{
				list.Add(string.Join(", ", list2) + " → press CMYK");
			}
			int num4 = Did("rgb_black_text") + Did("rich_text") + Did("rich_fine");
			if (num4 > 0)
			{
				list.Add($"black on K alone in {num4} place{((num4 == 1) ? "" : "s")}");
			}
			int num5 = Remaining("rgb_inline") + Remaining("rgb_shadings") + Remaining("rgb_images") + Remaining("rgb_ops");
			if (num5 > 0)
			{
				list.Add($"{num5} item{((num5 == 1) ? "" : "s")} left in RGB for the RIP");
			}
			int num6 = Remaining("blend");
			int num7 = Math.Max(0, Remaining("unsafe") - num6);
			if (num6 > 0)
			{
				list.Add($"{num6} page{((num6 == 1) ? "" : "s")} left as {((num6 == 1) ? "it is" : "they are")} — a blend mode there would print differently in press inks");
			}
			if (num7 > 0)
			{
				list.Add($"{num7} page{((num7 == 1) ? "" : "s")} left as {((num7 == 1) ? "it is" : "they are")} — too unusual to convert safely");
			}
			int num8 = Remaining("rgb_groups");
			if (num8 > 0 && num6 + num7 == 0)
			{
				list.Add($"see-through artwork still blends in RGB in {num8} place{((num8 == 1) ? "" : "s")} — switching it would have changed the picture");
			}
			if (list.Count != 0)
			{
				return string.Join("  ·  ", list);
			}
			return "nothing needed changing";
		}
	}

	public sealed class LookPage
	{
		[JsonPropertyName("n")]
		public int N { get; set; }

		[JsonPropertyName("pct")]
		public double Pct { get; set; }
	}

	public sealed class Ink
	{
		public PlateInk.Separations Seps = new PlateInk.Separations();

		public double TacMax;

		public double TacOverPct;

		public int Pages;
	}

	private const string Script = "press_cli.py";

	private const string NoEngine = "The print engine is not installed yet — open PrintJi once (About → AI Models & Engine → Download), then try again.";

	public const double DefaultTac = 300.0;

	public static bool Available => Locate().HasValue;

	private static (string Py, string Script)? Locate()
	{
		string text = VdpEngine.PythonExe();
		if (text == null)
		{
			return null;
		}
		string text2 = Path.Combine(AppContext.BaseDirectory, "engine_scripts", "press_cli.py");
		if (File.Exists(text2))
		{
			return (text, text2);
		}
		string text3 = "D:\\Sunder Impose App\\SUNDER_VDP_ENGINE\\press_cli.py";
		if (!File.Exists(text3))
		{
			return null;
		}
		return (text, text3);
	}

	private static string F(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	public static Ink? Seps(string pdf, int page, double dpi, double tac = 300.0)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return null;
		}
		string text = TempFiles.Work("seps_", ".raw");
		try
		{
			JsonElement? jsonElement = LastJson(Proc.Run(tuple.Value.Item1, $"\"{tuple.Value.Item2}\" seps --in \"{EnginePdf.LongSafe(pdf)}\" --page {page} --dpi {F(dpi)} --out \"{text}\" --tac {F(tac)}", 300000).StdOut);
			if (!jsonElement.HasValue || !jsonElement.Value.TryGetProperty("ok", out var value) || !value.GetBoolean() || !File.Exists(text))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(text);
			if (array.Length < 16 || array[0] != 83 || array[1] != 69 || array[2] != 80 || array[3] != 49)
			{
				return null;
			}
			int num = BitConverter.ToInt32(array, 4);
			int num2 = BitConverter.ToInt32(array, 8);
			int num3 = num * num2;
			if (num <= 0 || num2 <= 0 || array.Length < 16 + 4L * (long)num3)
			{
				return null;
			}
			PlateInk.Separations separations = new PlateInk.Separations
			{
				Width = num,
				Height = num2,
				Exact = true
			};
			double[] array2 = (from x in jsonElement.Value.GetProperty("cov").EnumerateArray()
				select x.GetDouble()).ToArray();
			for (int num4 = 0; num4 < 4; num4++)
			{
				separations.Ink[num4] = new byte[num3];
				Buffer.BlockCopy(array, 16 + num4 * num3, separations.Ink[num4], 0, num3);
				separations.Coverage[num4] = ((num4 < array2.Length) ? array2[num4] : 0.0);
			}
			JsonElement value2;
			return new Ink
			{
				Seps = separations,
				TacMax = jsonElement.Value.GetProperty("tac_max").GetDouble(),
				TacOverPct = jsonElement.Value.GetProperty("tac_over").GetDouble(),
				Pages = ((!jsonElement.Value.TryGetProperty("pages", out value2)) ? 1 : value2.GetInt32())
			};
		}
		catch (Exception ex)
		{
			Telemetry.Error("presscheck", "seps: " + ex.Message);
			return null;
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static ScanResult? Scan(string pdf, double tac = 300.0)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return null;
		}
		(int ExitCode, string StdOut, string StdErr) tuple2 = Proc.Run(tuple.Value.Item1, $"\"{tuple.Value.Item2}\" scan --in \"{EnginePdf.LongSafe(pdf)}\" --tac {F(tac)}", 1200000);
		string item = tuple2.StdOut;
		string item2 = tuple2.StdErr;
		string text = LastLine(item);
		if (text == null)
		{
			Telemetry.Error("presscheck", "scan: " + Short(item2));
			return null;
		}
		try
		{
			ScanResult scanResult = JsonSerializer.Deserialize<ScanResult>(text);
			if (scanResult != null && !scanResult.Ok)
			{
				Telemetry.Error("presscheck", "scan: " + Short(scanResult.Error));
			}
			return scanResult;
		}
		catch (Exception ex)
		{
			Telemetry.Error("presscheck", "scan: " + ex.Message);
			return null;
		}
	}

	public static FixResult Fix(string src, string dst, bool cmyk, bool kBlack, bool richText)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return new FixResult
			{
				Error = "The print engine is not installed yet — open PrintJi once (About → AI Models & Engine → Download), then try again."
			};
		}
		string value = (cmyk ? " --cmyk" : "") + (kBlack ? " --kblack" : "") + (richText ? " --richtext" : "");
		(int ExitCode, string StdOut, string StdErr) tuple2 = Proc.Run(tuple.Value.Item1, $"\"{tuple.Value.Item2}\" fix --in \"{EnginePdf.LongSafe(src)}\" --out \"{EnginePdf.LongSafe(dst)}\"{value}", 3600000);
		string item = tuple2.StdOut;
		string item2 = tuple2.StdErr;
		string text = LastLine(item);
		if (text == null)
		{
			return new FixResult
			{
				Error = ((item2.Trim().Length > 0) ? Short(item2) : "The engine gave no answer.")
			};
		}
		try
		{
			return JsonSerializer.Deserialize<FixResult>(text) ?? new FixResult
			{
				Error = "The engine gave no answer."
			};
		}
		catch (Exception ex)
		{
			return new FixResult
			{
				Error = ex.Message
			};
		}
	}

	public static (bool Ok, string Message) Bleed(string src, string dst, double mm)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return (Ok: false, Message: "The print engine is not installed yet — open PrintJi once (About → AI Models & Engine → Download), then try again.");
		}
		(int ExitCode, string StdOut, string StdErr) tuple2 = Proc.Run(tuple.Value.Item1, $"\"{tuple.Value.Item2}\" bleed --in \"{EnginePdf.LongSafe(src)}\" --out \"{EnginePdf.LongSafe(dst)}\" --mm {F(mm)}", 1800000);
		string item = tuple2.StdOut;
		string item2 = tuple2.StdErr;
		JsonElement? jsonElement = LastJson(item);
		JsonElement value2;
		if (!jsonElement.HasValue || !jsonElement.Value.TryGetProperty("ok", out var value) || !value.GetBoolean())
		{
			return (Ok: false, Message: (jsonElement.HasValue && jsonElement.Value.TryGetProperty("error", out value2)) ? (value2.GetString() ?? "") : Short(item2));
		}
		return (Ok: true, Message: "");
	}

	private static string Short(string s)
	{
		s = s.Trim();
		if (s.Length <= 160)
		{
			return s;
		}
		return s.Substring(0, 160);
	}

	private static string? LastLine(string so)
	{
		return (from l in so.Split('\n')
			select l.Trim()).LastOrDefault((string l) => l.StartsWith("{", StringComparison.Ordinal));
	}

	private static JsonElement? LastJson(string so)
	{
		string text = LastLine(so);
		if (text == null)
		{
			return null;
		}
		try
		{
			return JsonDocument.Parse(text).RootElement.Clone();
		}
		catch
		{
			return null;
		}
	}
}
