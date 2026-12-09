using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SunderImpose;

public static class DielineEngine
{
	private const string Script = "dieline_cli.py";

	public static bool IsAvailable => Locate().HasValue;

	public static bool UsesInstalledEngine
	{
		get
		{
			(string, string)? tuple = Locate();
			if (tuple.HasValue)
			{
				return tuple.Value.Item2.Contains(VdpEngine.InstallDir, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}

	public static int Look { get; private set; } = 2;

	public static bool BoardAware { get; private set; }

	private static (string Exe, string ArgPrefix)? Locate()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_DIELINE_ENGINE_DIR");
		if (!string.IsNullOrWhiteSpace(environmentVariable) && File.Exists(Path.Combine(environmentVariable, "dieline_cli.py")))
		{
			return (new string[2]
			{
				Path.Combine(environmentVariable, "python.exe"),
				Path.Combine(VdpEngine.InstallDir, "python.exe")
			}.FirstOrDefault(File.Exists) ?? "python", "\"" + Path.Combine(environmentVariable, "dieline_cli.py") + "\" ");
		}
		string baseDirectory = AppContext.BaseDirectory;
		string[] array = new string[2]
		{
			Path.Combine(baseDirectory, "engine"),
			VdpEngine.InstallDir
		};
		foreach (string path in array)
		{
			string text = Path.Combine(path, "python.exe");
			string text2 = Path.Combine(path, "dieline_cli.py");
			if (File.Exists(text) && File.Exists(text2))
			{
				return (text, "\"" + text2 + "\" ");
			}
		}
		string text3 = "D:\\Sunder Impose App\\SUNDER_DIELINE_ENGINE\\dieline_cli.py";
		if (File.Exists(text3))
		{
			return ("python", "\"" + text3 + "\" ");
		}
		return null;
	}

	public static async Task<(bool Ok, string Message)> EnsureEngineAsync(IProgress<string>? progress = null)
	{
		if (IsAvailable)
		{
			return (Ok: true, Message: "ready");
		}
		(bool, string) tuple = await VdpEngine.EnsureEngineAsync(progress);
		return IsAvailable ? (Ok: true, Message: "installed") : (Ok: false, Message: tuple.Item2);
	}

	private static string F(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	public static List<DielineBox> Catalog()
	{
		string text = RunJson("--list");
		List<DielineBox> list = new List<DielineBox>();
		if (text == null)
		{
			return list;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			Look = ((jsonDocument.RootElement.TryGetProperty("look", out var value) && value.TryGetInt32(out var value2)) ? value2 : 2);
			if (jsonDocument.RootElement.TryGetProperty("boxes", out var value3))
			{
				foreach (JsonElement item in value3.EnumerateArray())
				{
					list.Add(new DielineBox
					{
						Key = (item.GetProperty("key").GetString() ?? ""),
						Label = (item.GetProperty("label").GetString() ?? ""),
						Defaults = (from x in item.GetProperty("defaults").EnumerateArray()
							select x.GetDouble()).ToArray(),
						Labels = (from x in item.GetProperty("labels").EnumerateArray()
							select x.GetString() ?? "").ToArray(),
						Tag = (item.TryGetProperty("tag", out var value4) ? (value4.GetString() ?? "") : ""),
						Thickness = ((item.TryGetProperty("thickness", out var value5) && value5.TryGetDouble(out var value6)) ? value6 : 0.0),
						ThicknessMin = ((item.TryGetProperty("thickness_range", out var value7) && value7.ValueKind == JsonValueKind.Array && value7.GetArrayLength() == 2) ? value7[0].GetDouble() : 0.0),
						ThicknessMax = ((item.TryGetProperty("thickness_range", out var value8) && value8.ValueKind == JsonValueKind.Array && value8.GetArrayLength() == 2) ? value8[1].GetDouble() : 0.0)
					});
				}
			}
		}
		catch
		{
		}
		BoardAware = list.Any((DielineBox b) => b.Thickness > 0.0);
		return list;
	}

	public static DielineResult Preview(string box, double l, double w, double d, string outPng, double zoom = 1.6, bool card = false, double thickness = 0.0)
	{
		return Parse(RunJson($"--box {box} --dims {F(l)} {F(w)} {F(d)} --preview \"{outPng}\" --zoom {F(zoom)}" + ((card && Look >= 3) ? " --thumb" : "") + Board(thickness)));
	}

	private static string Board(double thickness)
	{
		if (!BoardAware || !(thickness > 0.0))
		{
			return "";
		}
		return " --thickness " + F(thickness);
	}

	public static DielineResult Generate(string box, double l, double w, double d, string pdf, string? svg, string? dxf = null, double thickness = 0.0)
	{
		string text = $"--box {box} --dims {F(l)} {F(w)} {F(d)} --out \"{pdf}\"" + Board(thickness);
		if (!string.IsNullOrEmpty(svg))
		{
			text = text + " --svg \"" + svg + "\"";
		}
		if (!string.IsNullOrEmpty(dxf))
		{
			text = text + " --dxf \"" + dxf + "\"";
		}
		return Parse(RunJson(text));
	}

	private static string? RunJson(string args)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return null;
		}
		ProcessStartInfo startInfo = new ProcessStartInfo
		{
			FileName = tuple.Value.Item1,
			Arguments = tuple.Value.Item2 + args,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true
		};
		try
		{
			using Process process = Process.Start(startInfo);
			string text = process.StandardOutput.ReadToEnd();
			process.StandardError.ReadToEnd();
			process.WaitForExit();
			return (from l in text.Split('\n')
				select l.Trim()).LastOrDefault((string l) => l.StartsWith("{"));
		}
		catch
		{
			return null;
		}
	}

	private static DielineResult Parse(string? json)
	{
		if (json == null)
		{
			return new DielineResult
			{
				Ok = false,
				Error = "Dieline engine not found or no output."
			};
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			DielineResult dielineResult = new DielineResult
			{
				Ok = (rootElement.TryGetProperty("ok", out var value) && value.GetBoolean())
			};
			if (rootElement.TryGetProperty("error", out var value2))
			{
				dielineResult.Error = value2.GetString();
			}
			if (rootElement.TryGetProperty("box", out var value3))
			{
				dielineResult.Box = value3.GetString();
			}
			if (rootElement.TryGetProperty("output", out var value4))
			{
				dielineResult.Output = value4.GetString();
			}
			if (rootElement.TryGetProperty("svg", out var value5))
			{
				dielineResult.Svg = value5.GetString();
			}
			if (rootElement.TryGetProperty("preview", out var value6))
			{
				dielineResult.Preview = value6.GetString();
			}
			if (rootElement.TryGetProperty("size_mm", out var value7) && value7.ValueKind == JsonValueKind.Array)
			{
				dielineResult.SizeMm = (from x in value7.EnumerateArray()
					select x.GetDouble()).ToArray();
			}
			if (rootElement.TryGetProperty("thickness", out var value8) && value8.TryGetDouble(out var value9))
			{
				dielineResult.Thickness = value9;
			}
			if (rootElement.TryGetProperty("crease_mm", out var value10) && value10.ValueKind == JsonValueKind.Array)
			{
				dielineResult.CreaseMm = (from x in value10.EnumerateArray()
					select x.GetDouble()).ToArray();
			}
			if (rootElement.TryGetProperty("page_mm", out var value11) && value11.ValueKind == JsonValueKind.Array)
			{
				dielineResult.PageMm = (from x in value11.EnumerateArray()
					select x.GetDouble()).ToArray();
			}
			if (rootElement.TryGetProperty("check", out var value12) && value12.ValueKind == JsonValueKind.Object)
			{
				dielineResult.Checked = true;
				if (value12.TryGetProperty("free_knife_ends", out var value13) && value13.TryGetInt32(out var value14))
				{
					dielineResult.OpenKnifeEnds = value14;
				}
				if (value12.TryGetProperty("crease_through_knife", out var value15) && value15.TryGetInt32(out var value16))
				{
					dielineResult.CreaseThroughKnife = value16;
				}
			}
			return dielineResult;
		}
		catch (Exception ex)
		{
			return new DielineResult
			{
				Ok = false,
				Error = ex.Message
			};
		}
	}
}
