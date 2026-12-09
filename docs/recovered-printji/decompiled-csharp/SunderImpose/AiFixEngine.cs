using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SunderImpose;

public static class AiFixEngine
{
	private const string Script = "aifix_cli.py";

	public const string SrZipUrl = "https://printji.in/impose/releases/engine/sunder_sr_win.zip";

	public const string FaceZipUrl = "https://printji.in/impose/releases/engine/sunder_face_win.zip";

	public static bool IsAvailable => Locate().HasValue;

	public static bool SrAvailable => SrDir() != null;

	public static bool FaceAvailable => FaceDir() != null;

	private static (string Exe, string ArgPrefix)? Locate()
	{
		string baseDirectory = AppContext.BaseDirectory;
		string text = Path.Combine(baseDirectory, "engine_scripts", "aifix_cli.py");
		string[] array = new string[2]
		{
			Path.Combine(baseDirectory, "engine"),
			VdpEngine.InstallDir
		};
		foreach (string path in array)
		{
			string text2 = Path.Combine(path, "python.exe");
			if (File.Exists(text2))
			{
				if (File.Exists(text))
				{
					return (text2, "\"" + text + "\" ");
				}
				string text3 = Path.Combine(path, "aifix_cli.py");
				if (File.Exists(text3))
				{
					return (text2, "\"" + text3 + "\" ");
				}
			}
		}
		string text4 = "D:\\Sunder Impose App\\SUNDER_VDP_ENGINE\\aifix_cli.py";
		if (File.Exists(text4))
		{
			return ("python", "\"" + text4 + "\" ");
		}
		return null;
	}

	public static Task<(bool Ok, string Message)> EnsureEngineAsync(IProgress<string>? p = null, bool force = false, CancellationToken ct = default(CancellationToken), IProgress<double>? pct = null)
	{
		return VdpEngine.EnsureEngineAsync(p, force, ct, pct);
	}

	public static string? SrDir()
	{
		string[] array = new string[3]
		{
			Path.Combine(AppContext.BaseDirectory, "engine", "sr"),
			Path.Combine(VdpEngine.InstallDir, "sr"),
			"D:\\Sunder Impose App\\vdp_bundle\\sr"
		};
		foreach (string text in array)
		{
			if (File.Exists(Path.Combine(text, "realesrgan-ncnn-vulkan.exe")) && File.Exists(Path.Combine(text, "models", "realesr-animevideov3-x2.param")))
			{
				return text;
			}
		}
		return null;
	}

	public static async Task<(bool Ok, string Message)> EnsureSrAsync(IProgress<string>? progress = null, bool force = false, CancellationToken ct = default(CancellationToken), IProgress<double>? pct = null)
	{
		if (!force && SrAvailable)
		{
			return (Ok: true, Message: "ready");
		}
		try
		{
			progress?.Report("Connecting…");
			string tmp = TempFiles.In("sunder_sr.zip");
			await PackDownload.FetchAsync("https://printji.in/impose/releases/engine/sunder_sr_win.zip", tmp, "Downloading the AI upscaler", progress, pct, ct);
			progress?.Report("Installing the AI upscaler…");
			if (force)
			{
				VdpEngine.RemovePackOnDisk("sr");
			}
			string dst = Path.Combine(VdpEngine.InstallDir, "sr");
			Directory.CreateDirectory(dst);
			await Task.Run(() =>
			{
				ZipFile.ExtractToDirectory(tmp, dst, overwriteFiles: true);
			});
			try
			{
				File.Delete(tmp);
			}
			catch
			{
			}
			return SrAvailable ? (Ok: true, Message: "installed") : (Ok: false, Message: "install incomplete");
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			return (Ok: false, Message: "cancelled");
		}
		catch (OperationCanceledException)
		{
			return (Ok: false, Message: "Network stalled — check the internet connection and try again.");
		}
		catch (Exception ex3)
		{
			return (Ok: false, Message: ex3.Message);
		}
	}

	public static string? FaceDir()
	{
		string[] array = new string[2]
		{
			Path.Combine(AppContext.BaseDirectory, "engine", "face"),
			Path.Combine(VdpEngine.InstallDir, "face")
		};
		foreach (string text in array)
		{
			if (File.Exists(Path.Combine(text, "GFPGANv1.4.onnx")) && File.Exists(Path.Combine(text, "yunet.onnx")))
			{
				return text;
			}
		}
		return null;
	}

	public static async Task<(bool Ok, string Message)> EnsureFaceAsync(IProgress<string>? progress = null, bool force = false, CancellationToken ct = default(CancellationToken), IProgress<double>? pct = null)
	{
		if (!force && FaceAvailable)
		{
			return (Ok: true, Message: "ready");
		}
		try
		{
			progress?.Report("Connecting… (one-time download)");
			string tmp = TempFiles.In("sunder_face.zip");
			await PackDownload.FetchAsync("https://printji.in/impose/releases/engine/sunder_face_win.zip", tmp, "Downloading the face-restore pack", progress, pct, ct);
			progress?.Report("Installing the face-restore pack…");
			if (force)
			{
				VdpEngine.RemovePackOnDisk("face");
			}
			string dst = Path.Combine(VdpEngine.InstallDir, "face");
			Directory.CreateDirectory(dst);
			await Task.Run(() =>
			{
				ZipFile.ExtractToDirectory(tmp, dst, overwriteFiles: true);
			});
			try
			{
				File.Delete(tmp);
			}
			catch
			{
			}
			return FaceAvailable ? (Ok: true, Message: "installed") : (Ok: false, Message: "install incomplete");
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			return (Ok: false, Message: "cancelled");
		}
		catch (OperationCanceledException)
		{
			return (Ok: false, Message: "Network stalled — check the internet connection and try again.");
		}
		catch (Exception ex3)
		{
			return (Ok: false, Message: ex3.Message);
		}
	}

	private static string F(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	public static AiFixResult Fix(string src, double wMm, double hMm, double bleedMm, int dpi, string mode, bool sharpen, bool denoise, bool marks, string? pdf, string? jpg, string? previewPng, bool demoWm = false, bool aiUpscale = false, bool cmyk = false, bool crisp = true, bool proof = false, string? comparePng = null, int page = 0, bool trimWhite = false, string srModel = "auto", double clean = -1.0, bool autoColor = true, bool face = false, double inkLimit = 300.0, bool richBlack = true, bool skinGuard = true, bool deskew = false, double descreen = 0.0, bool dust = false, bool perspective = false, bool cutout = false, string? cutoutBg = null, string? sheet = null, string? sheetTitle = null, string? sheetNote = null)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return new AiFixResult
			{
				Ok = false,
				Error = "AI Fix engine not found — download the engine first."
			};
		}
		string text = $"--in \"{src}\" --w {F(wMm)} --h {F(hMm)} --bleed {F(bleedMm)} --dpi {dpi} --mode {mode}";
		if (page > 0)
		{
			text += $" --page {page}";
		}
		if (trimWhite)
		{
			text += " --trim-white";
		}
		if (!string.IsNullOrEmpty(pdf))
		{
			text = text + " --out \"" + pdf + "\"";
		}
		if (!string.IsNullOrEmpty(jpg))
		{
			text = text + " --jpg \"" + jpg + "\"";
		}
		if (!string.IsNullOrEmpty(previewPng))
		{
			text = text + " --png \"" + previewPng + "\"";
		}
		if (!string.IsNullOrEmpty(comparePng))
		{
			text = text + " --compare-png \"" + comparePng + "\"";
		}
		if (!sharpen)
		{
			text += " --no-sharpen";
		}
		if (!denoise)
		{
			text += " --no-denoise";
		}
		if (!marks)
		{
			text += " --no-marks";
		}
		if (demoWm)
		{
			text += " --wm";
		}
		if (aiUpscale)
		{
			string text2 = SrDir();
			if (text2 != null)
			{
				text = text + " --sr --sr-dir \"" + text2 + "\" --sr-model " + srModel;
			}
		}
		if (cmyk)
		{
			text += " --cmyk";
		}
		if (!crisp)
		{
			text += " --no-crisp";
		}
		if (proof)
		{
			text += " --proof";
		}
		if (clean >= 0.0)
		{
			text = text + " --clean " + F(clean);
		}
		if (!autoColor)
		{
			text += " --no-auto-color";
		}
		if (face)
		{
			string text3 = FaceDir();
			if (text3 != null)
			{
				text = text + " --face --face-dir \"" + text3 + "\"";
			}
		}
		if (Math.Abs(inkLimit - 300.0) > 0.01)
		{
			text = text + " --ink-limit " + F(inkLimit);
		}
		if (!richBlack)
		{
			text += " --no-rich-black";
		}
		if (!skinGuard)
		{
			text += " --no-skin-guard";
		}
		if (deskew)
		{
			text += " --deskew";
		}
		if (perspective)
		{
			text += " --perspective";
		}
		if (dust)
		{
			text += " --dust";
		}
		if (descreen > 0.0)
		{
			text = text + " --descreen " + F(descreen);
		}
		if (cutout)
		{
			text += " --cutout";
			if (!string.IsNullOrWhiteSpace(cutoutBg))
			{
				text = text + " --cutout-bg \"" + cutoutBg + "\"";
			}
		}
		if (!string.IsNullOrEmpty(sheet))
		{
			text = text + " --sheet \"" + sheet + "\"";
			if (!string.IsNullOrWhiteSpace(sheetTitle))
			{
				text = text + " --sheet-title \"" + sheetTitle + "\"";
			}
			if (!string.IsNullOrWhiteSpace(sheetNote))
			{
				text = text + " --sheet-note \"" + sheetNote + "\"";
			}
		}
		ProcessStartInfo startInfo = new ProcessStartInfo
		{
			FileName = tuple.Value.Item1,
			Arguments = tuple.Value.Item2 + text,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true
		};
		try
		{
			using Process process = Process.Start(startInfo);
			string text4 = process.StandardOutput.ReadToEnd();
			string text5 = process.StandardError.ReadToEnd();
			process.WaitForExit();
			string text6 = (from l in text4.Split('\n')
				select l.Trim()).LastOrDefault((string l) => l.StartsWith("{"));
			if (text6 == null)
			{
				return new AiFixResult
				{
					Ok = false,
					Error = "No result from the AI Fix engine. " + text5.Trim()
				};
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(text6);
			JsonElement rootElement = jsonDocument.RootElement;
			AiFixResult aiFixResult = new AiFixResult
			{
				Ok = (rootElement.TryGetProperty("ok", out var value) && value.GetBoolean())
			};
			if (rootElement.TryGetProperty("error", out var value2))
			{
				aiFixResult.Error = value2.GetString();
			}
			if (rootElement.TryGetProperty("src_px", out var value3))
			{
				aiFixResult.SrcPx = (from x in value3.EnumerateArray()
					select x.GetInt32()).ToArray();
			}
			if (rootElement.TryGetProperty("final_px", out var value4))
			{
				aiFixResult.FinalPx = (from x in value4.EnumerateArray()
					select x.GetInt32()).ToArray();
			}
			if (rootElement.TryGetProperty("dpi_before", out var value5))
			{
				aiFixResult.DpiBefore = value5.GetInt32();
			}
			if (rootElement.TryGetProperty("dpi_after", out var value6))
			{
				aiFixResult.DpiAfter = value6.GetInt32();
			}
			if (rootElement.TryGetProperty("scale", out var value7))
			{
				aiFixResult.Scale = value7.GetDouble();
			}
			if (rootElement.TryGetProperty("warnings", out var value8))
			{
				aiFixResult.Warnings = (from x in value8.EnumerateArray()
					select x.GetString() ?? "").ToArray();
			}
			if (rootElement.TryGetProperty("pdf", out var value9))
			{
				aiFixResult.Pdf = value9.GetString();
			}
			if (rootElement.TryGetProperty("jpg", out var value10))
			{
				aiFixResult.Jpg = value10.GetString();
			}
			if (rootElement.TryGetProperty("preview", out var value11))
			{
				aiFixResult.Preview = value11.GetString();
			}
			if (rootElement.TryGetProperty("compare", out var value12))
			{
				aiFixResult.Compare = value12.GetString();
			}
			if (rootElement.TryGetProperty("cmyk_profile", out var value13))
			{
				aiFixResult.CmykProfile = value13.GetString();
			}
			if (rootElement.TryGetProperty("sheet", out var value14))
			{
				aiFixResult.Sheet = value14.GetString();
			}
			if (rootElement.TryGetProperty("repairs", out var value15) && value15.ValueKind == JsonValueKind.Array)
			{
				aiFixResult.Repairs = (from x in value15.EnumerateArray()
					select x.GetString() ?? "" into x
					where x.Length > 0
					select x).ToArray();
			}
			if (rootElement.TryGetProperty("transparent", out var value16) && value16.ValueKind == JsonValueKind.True)
			{
				aiFixResult.Transparent = true;
			}
			if (rootElement.TryGetProperty("cutout", out var value17) && value17.ValueKind == JsonValueKind.Object)
			{
				aiFixResult.CutoutDone = value17.TryGetProperty("found", out var value18) && value18.ValueKind == JsonValueKind.True;
				if (value17.TryGetProperty("why", out var value19))
				{
					aiFixResult.CutoutWhy = value19.GetString();
				}
			}
			if (rootElement.TryGetProperty("ink", out var value20) && value20.ValueKind == JsonValueKind.Object && value20.TryGetProperty("max", out var value21))
			{
				aiFixResult.InkMax = value21.GetDouble();
			}
			if (rootElement.TryGetProperty("ink_limit", out var value22))
			{
				aiFixResult.InkLimit = value22.GetDouble();
			}
			if (rootElement.TryGetProperty("palette", out var value23) && value23.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in value23.EnumerateArray())
				{
					aiFixResult.Palette.Add(new AiFixPaletteEntry
					{
						Hex = (item.GetProperty("hex").GetString() ?? "#000000"),
						C = item.GetProperty("c").GetInt32(),
						M = item.GetProperty("m").GetInt32(),
						Y = item.GetProperty("y").GetInt32(),
						K = item.GetProperty("k").GetInt32(),
						Share = (item.TryGetProperty("share", out var value24) ? value24.GetInt32() : 0)
					});
				}
			}
			return aiFixResult;
		}
		catch (Exception ex)
		{
			return new AiFixResult
			{
				Ok = false,
				Error = ex.Message
			};
		}
	}
}
