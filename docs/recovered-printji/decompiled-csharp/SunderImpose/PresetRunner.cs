using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PdfSharp.Drawing;
using SunderLicensing;

namespace SunderImpose;

public static class PresetRunner
{
	public sealed class RunOptions
	{
		public string? OutDir;

		public string? NamePattern;

		public string Source = "ctx";

		public bool Check;

		public bool SkipProblems;

		public CancellationToken Cancel;
	}

	public sealed record RunResult(bool Ok, string Message, string OutPath, string Note = "", bool Skipped = false);

	public static ImpositionSettings ToSettings(Preset p, string inputPath)
	{
		LengthUnit unit = (LengthUnit)p.Unit;
		ImpositionSettings impositionSettings = new ImpositionSettings();
		impositionSettings.LayoutMode = (LayoutMode)p.Mode;
		impositionSettings.Rows = Math.Max(1, (int)Math.Round(p.Rows));
		impositionSettings.Columns = Math.Max(1, (int)Math.Round(p.Columns));
		impositionSettings.GapMm = Units.ToMm(p.Gap, unit);
		impositionSettings.MarginMm = Units.ToMm(p.Margin, unit);
		impositionSettings.Landscape = p.Landscape;
		impositionSettings.Duplex = p.Duplex;
		impositionSettings.CropMarksOuter = p.CropOuter;
		impositionSettings.CropMarksInner = p.CropInner;
		impositionSettings.RegistrationMarks = p.RegMarks;
		impositionSettings.ColorBar = p.ColorBar;
		impositionSettings.DieCutMarks = p.DieMarks ?? AppSettingsStore.Load().DieMarks;
		impositionSettings.CreepMm = p.CreepMm;
		impositionSettings.RotatePages = p.RotatePages;
		impositionSettings.TumbleBack = p.TumbleBack;
		impositionSettings.PressOffsetXMm = p.PressX;
		impositionSettings.PressOffsetYMm = p.PressY;
		impositionSettings.PressRotateDeg = p.PressRot;
		impositionSettings.PressTarget = Math.Clamp(p.PressTarget, 0, 2);
		impositionSettings.Copies = Math.Max(1, (int)Math.Round(p.Copies));
		impositionSettings.GangBackRotate = p.GangBackRotate;
		impositionSettings.ResizeEnabled = p.ResizeEnabled;
		impositionSettings.ResizeWidthMm = Units.ToMm(p.ResizeW, unit);
		impositionSettings.ResizeHeightMm = Units.ToMm(p.ResizeH, unit);
		impositionSettings.ScaleMode = ScaleMode.ActualSize;
		impositionSettings.FileName = Path.GetFileName(inputPath);
		impositionSettings.Marks = (from m in p.Marks
			select new TextMark
			{
				Text = m.Text,
				FontSizePt = m.Font,
				Position = (MarkPosition)Math.Clamp(m.Pos, 0, 8),
				Rotation = Math.Clamp(m.Rot, 0, 3) * 90,
				OffsetXMm = m.OffX,
				OffsetYMm = m.OffY
			} into m
			where !string.IsNullOrWhiteSpace(m.Text)
			select m).ToList();
		impositionSettings.MarkList = MarkSet.FromPreset(p);
		double? gapY = p.GapY;
		double gapYMm;
		if (gapY.HasValue)
		{
			double valueOrDefault = gapY.GetValueOrDefault();
			gapYMm = Units.ToMm(valueOrDefault, unit);
		}
		else
		{
			gapYMm = double.NaN;
		}
		impositionSettings.GapYMm = gapYMm;
		impositionSettings.GapList = p.GapList ?? "";
		impositionSettings.SideMargins = p.SideMargins;
		impositionSettings.MarginTopMm = Units.ToMm(p.MarginTop, unit);
		impositionSettings.MarginBottomMm = Units.ToMm(p.MarginBottom, unit);
		impositionSettings.MarginLeftMm = Units.ToMm(p.MarginLeft, unit);
		impositionSettings.MarginRightMm = Units.ToMm(p.MarginRight, unit);
		impositionSettings.Placement = Math.Clamp(p.Placement, 0, 2);
		ImpositionSettings impositionSettings2 = impositionSettings;
		int blockTurn = p.BlockTurn;
		bool flag = ((blockTurn == 90 || blockTurn == 180) ? true : false);
		impositionSettings2.BlockTurn = (flag ? p.BlockTurn : 0);
		impositionSettings.TrimBox = p.TrimBox;
		impositionSettings.CutFlow = ImpositionEngine.NormaliseFlow(p.CutFlow);
		impositionSettings.CutRightToLeft = p.CutRightToLeft;
		impositionSettings.CutBottomToTop = p.CutBottomToTop;
		impositionSettings.FlipRule = p.FlipRule ?? "";
		impositionSettings.ShuffleRule = p.ShuffleRule ?? "";
		impositionSettings.LayoutCopiesX = Math.Max(1, p.LayoutCopiesX);
		impositionSettings.LayoutCopiesY = Math.Max(1, p.LayoutCopiesY);
		impositionSettings.SheetOrder = Math.Clamp(p.SheetOrder, 0, 3);
		impositionSettings.BookletUp = p.BookletUp;
		impositionSettings.PerfectBound = p.PerfectBound;
		impositionSettings.SheetsPerSignature = Math.Max(1, p.SheetsPerSignature);
		impositionSettings.EvenSignatures = p.EvenSignatures;
		impositionSettings.CollatingMarks = p.CollatingMarks;
		impositionSettings.BookletPrintAs = Math.Clamp(p.BookletPrintAs, 0, 2);
		impositionSettings.RightToLeft = p.RightToLeft;
		impositionSettings.BlanksInMiddle = p.BlanksInMiddle;
		impositionSettings.CreepMode = Math.Clamp(p.CreepMode, 0, 2);
		impositionSettings.CreepTotalMm = Math.Max(0.0, p.CreepTotalMm);
		ImpositionSettings impositionSettings3 = impositionSettings;
		if (MarkSet.NeedsSpotInks(impositionSettings3.MarkList))
		{
			impositionSettings3.SpotInks = SpotInks.Scan(inputPath);
		}
		if (p.SheetIndex >= 0 && p.SheetIndex < SheetSizes.Presets.Length)
		{
			SheetSize sheetSize = SheetSizes.Presets[p.SheetIndex];
			impositionSettings3.SheetWidthMm = sheetSize.WidthMm;
			impositionSettings3.SheetHeightMm = sheetSize.HeightMm;
		}
		else
		{
			impositionSettings3.SheetWidthMm = Math.Max(50.0, Units.ToMm(p.CustomW, unit));
			impositionSettings3.SheetHeightMm = Math.Max(50.0, Units.ToMm(p.CustomH, unit));
		}
		return impositionSettings3;
	}

	private static void ApplyCardRule(ImpositionSettings s, int pageCount, XPdfForm form)
	{
		if (pageCount > 0 && pageCount <= 2 && (s.LayoutMode == LayoutMode.NUp || s.LayoutMode == LayoutMode.CutStack))
		{
			int num = ImpositionEngine.PerSheet(form, s);
			s.Copies = ((s.Copies == s.Rows * s.Columns) ? num : Math.Max(s.Copies, num));
		}
	}

	public static string ModuleIdFor(Preset p)
	{
		if (p.IsBorder)
		{
			return "borderfit";
		}
		return (LayoutMode)p.Mode switch
		{
			LayoutMode.CutStack => "cutstack", 
			LayoutMode.SaddleStitch => "booklet", 
			LayoutMode.GangUp => "dutchcut", 
			_ => "nup", 
		};
	}

	public static bool LicenceAllows(LicenseInfo? lic, string module)
	{
		if (lic == null || lic.IsDemo || !lic.CanUse || lic.Modules.Length == 0)
		{
			return true;
		}
		if (lic.HasModule(module))
		{
			return true;
		}
		if (module == "borderfit" && lic.HasModule("aifix"))
		{
			return lic.IssuedUtc < new DateTime(2026, 9, 11, 12, 30, 0, DateTimeKind.Utc);
		}
		return false;
	}

	public static (bool Ok, string Message, string OutPath) Run(Preset p, string inputPdf)
	{
		RunResult runResult = RunWith(p, inputPdf, new RunOptions());
		return (Ok: runResult.Ok, Message: runResult.Message, OutPath: runResult.OutPath);
	}

	public static RunResult RunWith(Preset p, string inputPdf, RunOptions o)
	{
		if (p.IsBorder)
		{
			return RunBorder(p, inputPdf, o);
		}
		string text = null;
		string text2 = null;
		try
		{
			if (!File.Exists(inputPdf))
			{
				return new RunResult(Ok: false, "The PDF file was not found:\n" + inputPdf, "");
			}
			ImpositionSettings s = ToSettings(p, inputPdf);
			JobMeter jobMeter = JobMeter.Start(ModuleIdFor(p), (o.Source == "ctx") ? "preset" : o.Source, FileProps.Of(inputPdf));
			try
			{
				string src;
				text2 = (src = CtxOps.ReadablePath(inputPdf));
				if (PageSteps.Any(p.PageSteps))
				{
					text = TempFiles.Work("fix_", ".pdf");
					PageSteps.Apply(text2, p.PageSteps, text, o.Cancel);
					src = text;
				}
				XPdfForm form = XPdfForm.FromFile(src);
				try
				{
					ApplyCardRule(s, form.PageCount, form);
					string text3 = "";
					if (o.Check)
					{
						List<CheckFinding> list = (from f in ExportCheck.Run(form, s, ExportCheck.Current(), inputPdf)
							where f.Problem
							select f).ToList();
						if (list.Count > 0)
						{
							text3 = string.Join("  ·  ", list.Select((CheckFinding f) => f.Text));
							if (o.SkipProblems)
							{
								jobMeter.Finish(ok: false, "skipped: " + text3);
								return new RunResult(Ok: false, text3, "", text3, Skipped: true);
							}
						}
					}
					bool flag = o.NamePattern?.Contains("{sheets}", StringComparison.OrdinalIgnoreCase) ?? false;
					string outPath = OutputPath(inputPdf, p, o, form.PageCount, flag ? (-1) : 0);
					int num = CtxOps.WithRepairedRetry(src, ModuleIdFor(p), (string from) =>
					{
						if (string.Equals(from, src, StringComparison.OrdinalIgnoreCase))
						{
							return ImpositionEngine.Impose(form, form.PageCount, outPath, s, o.Cancel);
						}
						using XPdfForm xPdfForm = XPdfForm.FromFile(from);
						return ImpositionEngine.Impose(xPdfForm, xPdfForm.PageCount, outPath, s, o.Cancel);
					}, o.Cancel);
					if (flag)
					{
						string text4 = OutputPath(inputPdf, p, o, form.PageCount, num);
						File.Move(outPath, text4);
						outPath = text4;
					}
					string text5 = (s.DieCutMarks ? " · die-marks" : "") + s.UsageTags() + PageSteps.UsageTag(p.PageSteps);
					jobMeter.Finish(ok: true, "", num, MainWindow.SizeMbOf(outPath), $"{s.Rows}x{s.Columns}" + text5);
					Watermark.ApplyPdfIfDemo(outPath);
					Telemetry.Log("export", ModuleIdFor(p), o.Source + ":" + p.Name + text5);
					return new RunResult(Ok: true, $"{num} sheet(s) ready", outPath, text3);
				}
				finally
				{
					if (form != null)
					{
						((IDisposable)form).Dispose();
					}
				}
			}
			catch (Exception ex)
			{
				jobMeter.Finish(ok: false, (ex is OperationCanceledException) ? "cancelled" : ex.Message);
				throw;
			}
		}
		catch (OperationCanceledException)
		{
			return new RunResult(Ok: false, "Stopped.", "");
		}
		catch (Exception ex3)
		{
			Telemetry.Error(ModuleIdFor(p), o.Source + ": " + ex3.Message);
			return new RunResult(Ok: false, ex3.Message, "");
		}
		finally
		{
			if (text != null)
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
			if (text2 != null && !string.Equals(text2, inputPdf, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					File.Delete(text2);
				}
				catch
				{
				}
			}
		}
	}

	public static string ExpandName(string pattern, string baseName, string preset, int pages, int sheets, DateTime? when = null)
	{
		DateTime dateTime = when ?? DateTime.Now;
		string text = pattern.Replace("{name}", baseName, StringComparison.OrdinalIgnoreCase).Replace("{preset}", preset, StringComparison.OrdinalIgnoreCase).Replace("{date}", dateTime.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
			.Replace("{time}", dateTime.ToString("HHmm"), StringComparison.OrdinalIgnoreCase)
			.Replace("{pages}", (pages > 0) ? pages.ToString() : "", StringComparison.OrdinalIgnoreCase)
			.Replace("{sheets}", (sheets > 0) ? sheets.ToString() : "", StringComparison.OrdinalIgnoreCase);
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			text = text.Replace(oldChar, '_');
		}
		text = text.Trim().TrimEnd('.');
		if (text.Length != 0)
		{
			return text;
		}
		return baseName;
	}

	private static string OutputPath(string input, Preset p, RunOptions o, int pages, int sheets)
	{
		string text = (string.IsNullOrWhiteSpace(o.OutDir) ? (Path.GetDirectoryName(input) ?? ".") : o.OutDir);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(input);
		if (string.IsNullOrWhiteSpace(o.NamePattern))
		{
			if (!string.IsNullOrWhiteSpace(o.OutDir))
			{
				Directory.CreateDirectory(text);
			}
			string text2 = new string(p.Name.Where(char.IsLetterOrDigit).ToArray());
			if (text2.Length == 0)
			{
				text2 = "preset";
			}
			if (text2.Length > 24)
			{
				text2 = text2.Substring(0, 24);
			}
			(string Pre, string Suf) tuple = CtxOps.Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			string text3 = Path.Combine(text, $"{item}{fileNameWithoutExtension}_{text2}{item2}.pdf");
			int num = 2;
			while (File.Exists(text3) && num < 100)
			{
				text3 = Path.Combine(text, $"{item}{fileNameWithoutExtension}_{text2}{item2}({num}).pdf");
				num++;
			}
			if (o.Source == "ctx")
			{
				CtxCancel.Note(text3);
			}
			return text3;
		}
		Directory.CreateDirectory(text);
		if (sheets < 0)
		{
			return Path.Combine(text, $"~{fileNameWithoutExtension}_{Guid.NewGuid().ToString("N").Substring(0, 8)}.pdf");
		}
		string text4 = ExpandName(o.NamePattern, fileNameWithoutExtension, p.Name, pages, sheets);
		string text5 = Path.Combine(text, text4 + ".pdf");
		int num2 = 2;
		while (File.Exists(text5) && num2 < 1000)
		{
			text5 = Path.Combine(text, $"{text4} ({num2}).pdf");
			num2++;
		}
		return text5;
	}

	private static RunResult RunBorder(Preset p, string input, RunOptions o)
	{
		try
		{
			if (!File.Exists(input))
			{
				return new RunResult(Ok: false, "The file was not found:\n" + input, "");
			}
			if (!BorderFit.Accepts(input))
			{
				return new RunResult(Ok: false, "Border Fit takes PDF, JPG, PNG or TIFF files.", "");
			}
			BorderFitSettings settings = p.Border ?? new BorderFitSettings();
			List<BorderFit.Item> list = BorderFit.Expand(new string[1] { input });
			if (list.Count == 0)
			{
				return new RunResult(Ok: false, "Could not open " + Path.GetFileName(input), "");
			}
			string text = new string(p.Name.Where(char.IsLetterOrDigit).ToArray());
			if (text.Length == 0)
			{
				text = "border";
			}
			if (text.Length > 24)
			{
				text = text.Substring(0, 24);
			}
			var (text2, text3) = CtxOps.Fixes();
			string text4;
			if (string.IsNullOrWhiteSpace(o.OutDir) && string.IsNullOrWhiteSpace(o.NamePattern))
			{
				text4 = BorderFit.OutputPathFor(input, text, text2, text3);
			}
			else
			{
				string text5 = (string.IsNullOrWhiteSpace(o.OutDir) ? (Path.GetDirectoryName(input) ?? ".") : o.OutDir);
				Directory.CreateDirectory(text5);
				string text6 = (string.IsNullOrWhiteSpace(o.NamePattern) ? $"{text2}{Path.GetFileNameWithoutExtension(input)}_{text}{text3}" : ExpandName(o.NamePattern, Path.GetFileNameWithoutExtension(input), p.Name, list.Count, list.Count));
				text4 = Path.Combine(text5, text6 + ".pdf");
				int num = 2;
				while (File.Exists(text4) && num < 1000)
				{
					text4 = Path.Combine(text5, $"{text6} ({num}).pdf");
					num++;
				}
			}
			if (o.Source == "ctx")
			{
				CtxCancel.Note(text4);
			}
			BorderFit.Export(list, settings, (int _) => settings.Fill, text4);
			Watermark.ApplyPdfIfDemo(text4);
			Telemetry.Log("export", "borderfit", o.Source + ":" + p.Name);
			return new RunResult(Ok: true, (list.Count == 1) ? "1 page ready" : $"{list.Count} pages ready", text4);
		}
		catch (Exception ex)
		{
			Telemetry.Error("borderfit", o.Source + ": " + ex.Message);
			return new RunResult(Ok: false, ex.Message, "");
		}
	}
}
