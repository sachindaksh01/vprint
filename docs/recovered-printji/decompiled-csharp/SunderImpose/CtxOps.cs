using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class CtxOps
{
	internal sealed record Opened(string Path, EnginePdf.CompactResult? Compacted);

	private sealed class Relay : IProgress<double>
	{
		private readonly Action<double> _on;

		public Relay(Action<double> on)
		{
			_on = on;
		}

		public void Report(double value)
		{
			try
			{
				_on(value);
			}
			catch
			{
			}
		}
	}

	internal readonly record struct PhotoPlace(double PageW, double PageH, double RawW, double RawH, double Angle, bool Mirror);

	private static readonly Dictionary<string, string> Kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static string SpoolPath(string op)
	{
		return TempFiles.In("ctx_" + op + ".spool");
	}

	public static List<string>? SpoolAndElect(string op, string file)
	{
		bool combine = ((op == "merge" || op == "img2pdf") ? true : false);
		return SpoolAndElect(op, file, combine, (!(op == "merge")) ? 1 : 2);
	}

	internal static List<string>? SpoolAndElect(string op, string file, bool combine, int need)
	{
		Mutex mutex = new Mutex(initiallyOwned: false, "SunderAI_ctx_gate_" + op);
		mutex.WaitOne(3000);
		try
		{
			File.AppendAllText(SpoolPath(op), file + "\n");
		}
		finally
		{
			mutex.ReleaseMutex();
		}
		Mutex mutex2 = new Mutex(initiallyOwned: true, "SunderAI_ctx_owner_" + op, out var createdNew);
		if (!createdNew)
		{
			mutex2.Dispose();
			return null;
		}
		int num = -1;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		while (true)
		{
			int num6 = (combine ? Math.Min(60000, Math.Max(6000, 3000 + Math.Max(num, 1) * 2000)) : Math.Max(6000, 6000 + num * 100));
			int num7 = ((num >= 20) ? 1500 : 600);
			if (combine)
			{
				num7 = Math.Max(num7, Math.Min(5000, Math.Max(1500, num5 * 5 / 2)));
			}
			if (num < need)
			{
				num7 = int.MaxValue;
			}
			if (num3 >= num6 || num2 >= num7)
			{
				break;
			}
			Thread.Sleep(200);
			num3 += 200;
			num4 += 200;
			int num8 = 0;
			mutex.WaitOne(3000);
			try
			{
				num8 = (File.Exists(SpoolPath(op)) ? File.ReadAllLines(SpoolPath(op)).Count((string l) => l.Trim().Length > 0) : 0);
			}
			finally
			{
				mutex.ReleaseMutex();
			}
			if (num8 == num)
			{
				num2 += 200;
				continue;
			}
			if (num > 0)
			{
				num5 = Math.Max(num5, num4);
			}
			num2 = 0;
			num = num8;
			num4 = 0;
		}
		mutex.WaitOne(3000);
		try
		{
			List<string> result = (from l in File.ReadAllLines(SpoolPath(op))
				where l.Trim().Length > 0
				select l).Distinct().Where(File.Exists).OrderBy((string f) => Path.GetFileName(f), NaturalOrder.Instance)
				.ToList();
			File.Delete(SpoolPath(op));
			return result;
		}
		finally
		{
			mutex.ReleaseMutex();
			try
			{
				mutex2.ReleaseMutex();
			}
			catch
			{
			}
			mutex2.Dispose();
		}
	}

	internal static (string Pre, string Suf) Fixes()
	{
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			return (Pre: MainWindow.FnClean(appSettings.FilePrefix), Suf: MainWindow.FnClean(appSettings.FileSuffix));
		}
		catch
		{
			return (Pre: "", Suf: "");
		}
	}

	internal static int PagesOf(string f)
	{
		if (!EnginePdf.IsHuge(f))
		{
			try
			{
				using PdfDocument pdfDocument = PdfReader.Open(f, PdfDocumentOpenMode.Import);
				return pdfDocument.PageCount;
			}
			catch
			{
			}
		}
		try
		{
			string text = VdpEngine.PythonExe();
			if (text == null)
			{
				return 0;
			}
			int result;
			return int.TryParse((from l in Proc.Run(text, "-c \"import sys,fitz; fitz.TOOLS.mupdf_display_errors(False); print(fitz.open(sys.argv[1]).page_count)\" \"" + EnginePdf.LongSafe(f) + "\"", 120000).StdOut.Split('\n')
				select l.Trim()).LastOrDefault((string l) => l.Length > 0 && l.All(char.IsDigit)) ?? "", out result) ? result : 0;
		}
		catch
		{
			return 0;
		}
	}

	private static PdfDocument OpenPdf(string f)
	{
		try
		{
			return PdfReader.Open(f, PdfDocumentOpenMode.Import);
		}
		catch (Exception ex)
		{
			string text = Repair(f);
			if (text != null)
			{
				try
				{
					PdfDocument result = PdfReader.Open(text, PdfDocumentOpenMode.Import);
					Telemetry.Log("module", "pdftool", "repaired: " + ex.Message);
					return result;
				}
				catch
				{
				}
			}
			throw new Exception(Path.GetFileName(f) + ": this PDF could not be read even after a repair attempt — it may be damaged or password-protected.");
		}
	}

	internal static string ReadablePath(string src)
	{
		return Open(src, keep: false, null).Path;
	}

	internal static string ReadablePathKept(string src)
	{
		return Open(src, keep: true, null).Path;
	}

	internal static Opened Open(string src, bool keep, IProgress<string>? progress, CancellationToken ct = default(CancellationToken))
	{
		if (!EnginePdf.IsHuge(src))
		{
			try
			{
				using (PdfReader.Open(src, PdfDocumentOpenMode.Import))
				{
					return new Opened(src, null);
				}
			}
			catch
			{
				return new Opened(Repair(src) ?? src, null);
			}
		}
		FileInfo fileInfo = new FileInfo(src);
		long length = fileInfo.Length;
		string fileName = Path.GetFileName(src);
		string text = EnginePdf.Size(length);
		string key = $"{fileInfo.FullName}|{length}|{fileInfo.LastWriteTimeUtc.Ticks}";
		if (keep)
		{
			lock (Kept)
			{
				if (Kept.TryGetValue(key, out string value) && File.Exists(value))
				{
					return new Opened(value, null);
				}
			}
		}
		if (!EnginePdf.Available)
		{
			if (length < EnginePdf.PdfSharpLimit)
			{
				return new Opened(src, null);
			}
			throw new InvalidOperationException(fileName + " is " + text + " — more than the 2 GB PrintJi can open as it is. The print engine makes a working copy of such a file: About → AI Models & Engine → Download (one time, internet needed).");
		}
		string text2 = (keep ? TempFiles.In($"open_{Environment.ProcessId}_{Guid.NewGuid().ToString("N").Substring(0, 8)}.pdf") : TempFiles.Work("fix_", ".pdf"));
		EnginePdf.CompactResult compactResult = EnginePdf.Compact(src, text2, (progress == null) ? null : new Relay((double f) =>
		{
			progress.Report($"reading {f * 100.0:0} %");
		}), ct);
		if (ct.IsCancellationRequested)
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
			throw new OperationCanceledException(ct);
		}
		if (compactResult.Ok && compactResult.DstBytes > 0 && compactResult.DstBytes < EnginePdf.PdfSharpLimit && (length >= EnginePdf.PdfSharpLimit || (double)compactResult.DstBytes < (double)length * 0.8))
		{
			Telemetry.Log("module", "pdftool", $"compacted: {length / 1000000} MB -> {compactResult.DstBytes / 1000000} MB, {compactResult.Pages} pages, {compactResult.Dups} shared, {compactResult.Seconds:0} s");
			if (keep)
			{
				lock (Kept)
				{
					Kept[key] = text2;
				}
			}
			return new Opened(text2, compactResult);
		}
		try
		{
			File.Delete(text2);
		}
		catch
		{
		}
		if (length < EnginePdf.PdfSharpLimit)
		{
			return new Opened(src, null);
		}
		if (!compactResult.Ok)
		{
			throw new InvalidOperationException($"{fileName} is {text} — more than the 2 GB PrintJi can open as it is, and a working copy could not be made ({compactResult.Why}).");
		}
		if (compactResult.DstBytes > 0 && (double)compactResult.DstBytes < (double)length * 0.8)
		{
			throw new InvalidOperationException($"{fileName} is {text}. Even with its repeated pictures kept once it would be {EnginePdf.Size(compactResult.DstBytes)} — " + "still more than the 2 GB PrintJi can open. Export it from CorelDRAW with the pictures compressed (JPEG), or in two halves.");
		}
		throw new InvalidOperationException(fileName + " is " + text + ". PrintJi opens PDFs up to 2 GB, and nothing of any size in this file repeats from page to page, so it cannot be made smaller — export it from CorelDRAW with the pictures compressed (JPEG), or in two halves.");
	}

	private static string? Repair(string src)
	{
		try
		{
			string text = VdpEngine.PythonExe();
			if (text == null)
			{
				return null;
			}
			if (EnginePdf.IsHuge(src))
			{
				return null;
			}
			string text2 = TempFiles.Work("fix_", ".pdf");
			return (Proc.Run(text, "-c \"import sys,fitz; d=fitz.open(sys.argv[1]); d.save(sys.argv[2], garbage=3, clean=True); print(len(d))\" " + $"\"{EnginePdf.LongSafe(src)}\" \"{text2}\"", 120000).ExitCode == 0 && File.Exists(text2) && new FileInfo(text2).Length > 0) ? text2 : null;
		}
		catch
		{
			return null;
		}
	}

	internal static bool IsStructureError(Exception ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			if ((ex2 is OperationCanceledException || ex2 is OutOfMemoryException || ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
				return false;
			}
			if (ex2 is KeyNotFoundException)
			{
				return true;
			}
			if ((ex2.StackTrace ?? "").Contains("at PdfSharp.Pdf.", StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	internal static T WithRepairedRetry<T>(string src, string module, Func<string, T> run, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			return run(src);
		}
		catch (Exception ex) when (!ct.IsCancellationRequested && IsStructureError(ex))
		{
			string text = Repair(src);
			Telemetry.Log("module", module, ((text == null) ? "export: repair not possible: " : "export repaired: ") + ex.Message);
			if (text != null)
			{
				try
				{
					return run(text);
				}
				catch (Exception ex2) when (!ct.IsCancellationRequested && IsStructureError(ex2))
				{
				}
			}
			throw new InvalidOperationException(Path.GetFileName(src) + " has a damaged part PrintJi could not read" + ((text == null && VdpEngine.PythonExe() == null) ? " — the print engine, which repairs such files, is not installed yet (About → AI Models & Engine → Download)." : ".") + " Save the PDF again (in Acrobat: File → Save As, or print it to \"Microsoft Print to PDF\") and export that copy.", ex);
		}
	}

	internal static string DedupePath(string path)
	{
		return Dedupe(path);
	}

	public static (bool Ok, string Message, string OutPath) ShrinkAll(List<string> files)
	{
		if (!EnginePdf.Available)
		{
			return (Ok: false, Message: "The print engine is not installed yet — open PrintJi once (About → AI Models & Engine → Download), then try again.", OutPath: "");
		}
		try
		{
			long num = 0L;
			long num2 = 0L;
			int num3 = 0;
			int num4 = 0;
			string text = "";
			foreach (string file in files)
			{
				if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string text2 = TempFiles.Work("fix_", ".pdf");
				EnginePdf.CompactResult compactResult = EnginePdf.Compact(file, text2);
				if (!compactResult.Ok)
				{
					try
					{
						File.Delete(text2);
					}
					catch
					{
					}
					return (Ok: false, Message: Path.GetFileName(file) + ": " + compactResult.Why, OutPath: "");
				}
				if (compactResult.DstBytes > 0 && (double)compactResult.DstBytes < (double)compactResult.SrcBytes * 0.95)
				{
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + "_small.pdf"));
					File.Move(text2, text);
					Watermark.ApplyPdfIfDemo(text);
					num3++;
					num += compactResult.SrcBytes;
					num2 += compactResult.DstBytes;
				}
				else
				{
					try
					{
						File.Delete(text2);
					}
					catch
					{
					}
					num4++;
				}
			}
			string text3;
			switch (num3)
			{
			case 0:
				return (Ok: false, Message: (num4 == 1) ? "Nothing to shrink — nothing in this file repeats from page to page (every picture is different)." : "Nothing to shrink — nothing in these files repeats from page to page.", OutPath: "");
			default:
				text3 = $"{num3} files, {EnginePdf.Size(num)} → {EnginePdf.Size(num2)}";
				break;
			case 1:
				text3 = EnginePdf.Size(num) + " → " + EnginePdf.Size(num2);
				break;
			}
			string text4 = text3;
			return (Ok: true, Message: text4 + ((num4 > 0) ? $" ({num4} had nothing to shrink)" : ""), OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	private static string Dedupe(string path)
	{
		string directoryName = Path.GetDirectoryName(path);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
		string extension = Path.GetExtension(path);
		int num = 2;
		while (File.Exists(path) && num < 100)
		{
			path = Path.Combine(directoryName, $"{fileNameWithoutExtension}({num}){extension}");
			num++;
		}
		CtxCancel.Note(path);
		return path;
	}

	public static (bool Ok, string Message, string OutPath) Merge(List<string> files)
	{
		try
		{
			if (files.Count < 2)
			{
				return (Ok: false, Message: "Select two or more PDF files, then Merge.", OutPath: "");
			}
			var (value, value2) = Fixes();
			if (EnginePdf.AnyHuge(files) && EnginePdf.Available)
			{
				List<EnginePdf.Step> list = new List<EnginePdf.Step>();
				for (int i = 0; i < files.Count; i++)
				{
					int num = PagesOf(files[i]);
					for (int j = 0; j < num; j++)
					{
						list.Add(new EnginePdf.Step(i, j, 0));
					}
				}
				string text = Dedupe(Path.Combine(Path.GetDirectoryName(files[0]), $"{value}Merged_{files.Count}_files{value2}.pdf"));
				int num2 = EnginePdf.Run(files, list, text);
				if (num2 < 0)
				{
					return (Ok: false, Message: "These files are very large and could not be merged — " + EnginePdf.FailReason(), OutPath: "");
				}
				Watermark.ApplyPdfIfDemo(text);
				return (Ok: true, Message: $"{files.Count} files → {num2} pages", OutPath: text);
			}
			PdfDocument pdfDocument = new PdfDocument();
			foreach (string file in files)
			{
				using PdfDocument pdfDocument2 = OpenPdf(file);
				foreach (PdfPage page in pdfDocument2.Pages)
				{
					pdfDocument.AddPage(page);
				}
			}
			(string Pre, string Suf) tuple2 = Fixes();
			string item = tuple2.Pre;
			string item2 = tuple2.Suf;
			string text2 = Dedupe(Path.Combine(Path.GetDirectoryName(files[0]), $"{item}Merged_{files.Count}_files{item2}.pdf"));
			int pageCount = pdfDocument.PageCount;
			pdfDocument.Save(text2);
			Watermark.ApplyPdfIfDemo(text2);
			return (Ok: true, Message: $"{files.Count} files → {pageCount} pages", OutPath: text2);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static HashSet<int> RotatePick(string pages, int count)
	{
		HashSet<int> hashSet = new HashSet<int>();
		string text = (pages ?? "").Trim().ToLowerInvariant();
		if (((text != null && text.Length == 0) || text == "all") ? true : false)
		{
			for (int i = 0; i < count; i++)
			{
				hashSet.Add(i);
			}
		}
		else if (text == "odd")
		{
			for (int j = 0; j < count; j += 2)
			{
				hashSet.Add(j);
			}
		}
		else if (text == "even")
		{
			for (int k = 1; k < count; k += 2)
			{
				hashSet.Add(k);
			}
		}
		else
		{
			hashSet.UnionWith(PdfToolkit.ParseRange(text, count));
		}
		return hashSet;
	}

	public static (bool Ok, string Message, string OutPath) Rotate(List<string> files, string kind, string pages = "all")
	{
		try
		{
			string text = "";
			(string Pre, string Suf) tuple = Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			int num = 0;
			string text2 = (pages ?? "").Trim().ToLowerInvariant();
			bool flag = (((text2 != null && text2.Length == 0) || text2 == "all") ? true : false);
			bool flag2 = flag;
			string text3 = string.Join("", text2.Where((char c) =>
			{
				bool flag4 = char.IsDigit(c);
				if (!flag4)
				{
					bool flag5;
					switch (c)
					{
					case ',':
					case '-':
					case 'd':
					case 'e':
					case 'n':
						flag5 = true;
						break;
					default:
						flag5 = false;
						break;
					}
					flag4 = flag5;
				}
				return flag4;
			}));
			string text4;
			if (flag2)
			{
				text4 = "_rotated";
			}
			else
			{
				flag = ((text2 == "odd" || text2 == "even") ? true : false);
				text4 = (flag ? ("_rotated_" + text2) : ("_rotated_pages_" + text3));
			}
			string text5 = text4;
			foreach (string file in files)
			{
				if (EnginePdf.IsHuge(file) && EnginePdf.Available)
				{
					int num2 = PagesOf(file);
					HashSet<int> pickBig = RotatePick(pages ?? "all", num2);
					if (pickBig.Count == 0)
					{
						return (Ok: false, Message: $"No pages match “{pages}” in {Path.GetFileName(file)} ({num2} pages).", OutPath: "");
					}
					int deg = kind switch
					{
						"left" => 270, 
						"180" => 180, 
						"auto" => 0, 
						_ => 90, 
					};
					if (kind == "auto")
					{
						deg = 90;
					}
					List<EnginePdf.Step> plan = (from i in Enumerable.Range(0, num2)
						select new EnginePdf.Step(0, i, pickBig.Contains(i) ? deg : 0)).ToList();
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + text5 + item2 + ".pdf"));
					if (EnginePdf.Run(new string[1] { file }, plan, text) < 0)
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": this file is very large and could not be rotated — " + EnginePdf.FailReason(), OutPath: "");
					}
					num += pickBig.Count;
					Watermark.ApplyPdfIfDemo(text);
					continue;
				}
				using PdfDocument pdfDocument = OpenPdf(file);
				HashSet<int> hashSet = RotatePick(pages ?? "all", pdfDocument.Pages.Count);
				if (hashSet.Count == 0)
				{
					return (Ok: false, Message: $"No pages match “{pages}” in {Path.GetFileName(file)} ({pdfDocument.Pages.Count} pages).", OutPath: "");
				}
				bool flag3 = pdfDocument.Pages.Count > 0 && Landscape(pdfDocument.Pages[0]);
				PdfDocument pdfDocument2 = new PdfDocument();
				int num3 = 0;
				foreach (PdfPage page in pdfDocument.Pages)
				{
					PdfPage pdfPage = pdfDocument2.AddPage(page);
					int num4 = (hashSet.Contains(num3++) ? (kind switch
					{
						"left" => 270, 
						"180" => 180, 
						"auto" => (Landscape(page) != flag3) ? 90 : 0, 
						_ => 90, 
					}) : 0);
					int num5 = num4;
					if (num5 != 0)
					{
						pdfPage.Rotate = (pdfPage.Rotate + num5) % 360;
						num++;
					}
				}
				text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + text5 + item2 + ".pdf"));
				pdfDocument2.Save(text);
				Watermark.ApplyPdfIfDemo(text);
			}
			string value = kind switch
			{
				"left" => "rotated left 90°", 
				"180" => "rotated 180°", 
				"auto" => $"straightened — {num} page(s) turned to match page 1", 
				_ => "rotated right 90°", 
			};
			if (flag2 || kind == "auto")
			{
				return (Ok: true, Message: $"{files.Count} file(s) {value}", OutPath: text);
			}
			if (text2 == "odd")
			{
				text4 = "odd pages";
			}
			else
			{
				text4 = ((!(text2 == "even")) ? ("pages " + pages.Trim()) : "even pages");
			}
			string value2 = text4;
			return (Ok: true, Message: $"{files.Count} file(s): {num} page(s) {value} — {value2}", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
		static bool Landscape(PdfPage p)
		{
			bool flag4 = p.Width.Point > p.Height.Point;
			if (p.Rotate % 180 != 0)
			{
				return !flag4;
			}
			return flag4;
		}
	}

	public static (double WMm, double HMm) FirstPageSizeMm(List<string> files)
	{
		try
		{
			using PdfDocument pdfDocument = OpenPdf(files[0]);
			PdfPage pdfPage = pdfDocument.Pages[0];
			double num = pdfPage.Width.Point * 25.4 / 72.0;
			double num2 = pdfPage.Height.Point * 25.4 / 72.0;
			return (pdfPage.Rotate % 180 == 0) ? (WMm: num, HMm: num2) : (WMm: num2, HMm: num);
		}
		catch
		{
			return (WMm: 0.0, HMm: 0.0);
		}
	}

	public static (bool Ok, string Message, string OutPath) PreflightAll(List<string> files)
	{
		try
		{
			if (!EnginePdf.Available)
			{
				return (Ok: false, Message: "The Sunder engine is not installed yet — open PrintJi once (it downloads itself), then try again.", OutPath: "");
			}
			string item = "";
			int num = 0;
			int num2 = 0;
			List<string> list = new List<string>();
			foreach (string file in files)
			{
				var (flag, text, text2) = Preflight.Report(file);
				if (!flag)
				{
					return (Ok: false, Message: text, OutPath: "");
				}
				item = text2;
				list.Add(Path.GetFileName(file) + ": " + text);
				if (int.TryParse(new string(text.TakeWhile(char.IsDigit).ToArray()), out var result))
				{
					num += result;
				}
				if (!text.Contains("press-ready", StringComparison.OrdinalIgnoreCase))
				{
					num2++;
				}
			}
			string item2 = ((files.Count == 1) ? list[0].Substring(list[0].IndexOf(": ", StringComparison.Ordinal) + 2) : $"{files.Count} files checked ({num} pages) — {((num2 == 0) ? "all press-ready" : (num2 + " need attention"))}");
			return (Ok: true, Message: item2, OutPath: item);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static (bool Ok, string Message, string OutPath) RepeatCommon(List<string> files, bool useLast, bool after)
	{
		try
		{
			string text = "";
			(string Pre, string Suf) tuple = Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			int num = 0;
			foreach (string file in files)
			{
				if (EnginePdf.IsHuge(file) && EnginePdf.Available)
				{
					int num2 = PagesOf(file);
					if (num2 < 2)
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": this PDF has only one page — there is nothing to repeat it against.", OutPath: "");
					}
					int num3 = (useLast ? (num2 - 1) : 0);
					List<EnginePdf.Step> list = new List<EnginePdf.Step>();
					for (int i = 0; i < num2; i++)
					{
						if (i != num3)
						{
							if (!after)
							{
								list.Add(new EnginePdf.Step(0, num3, 0));
							}
							list.Add(new EnginePdf.Step(0, i, 0));
							if (after)
							{
								list.Add(new EnginePdf.Step(0, num3, 0));
							}
						}
					}
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_commonback" + item2 + ".pdf"));
					int num4 = EnginePdf.Run(new string[1] { file }, list, text);
					if (num4 < 0)
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": this file is very large and could not be processed — " + EnginePdf.FailReason(), OutPath: "");
					}
					num += num4;
					Watermark.ApplyPdfIfDemo(text);
					continue;
				}
				using PdfDocument pdfDocument = OpenPdf(file);
				int count = pdfDocument.Pages.Count;
				if (count < 2)
				{
					return (Ok: false, Message: Path.GetFileName(file) + ": this PDF has only one page — there is nothing to repeat it against.", OutPath: "");
				}
				int num5 = (useLast ? (count - 1) : 0);
				PdfDocument pdfDocument2 = new PdfDocument();
				for (int j = 0; j < count; j++)
				{
					if (j != num5)
					{
						if (!after)
						{
							pdfDocument2.AddPage(pdfDocument.Pages[num5]);
						}
						pdfDocument2.AddPage(pdfDocument.Pages[j]);
						if (after)
						{
							pdfDocument2.AddPage(pdfDocument.Pages[num5]);
						}
						num += 2;
					}
				}
				text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_commonback" + item2 + ".pdf"));
				pdfDocument2.Save(text);
				Watermark.ApplyPdfIfDemo(text);
			}
			string value = (useLast ? "last" : "first");
			return (Ok: true, Message: $"{num / Math.Max(1, files.Count)} page(s) — {value} page repeated {(after ? "after" : "before")} every other page", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static (bool Ok, string Message, string OutPath) Insert(List<string> files, string insertPath, int where, int afterPage)
	{
		try
		{
			if (!File.Exists(insertPath))
			{
				return (Ok: false, Message: "Pick the PDF you want to insert.", OutPath: "");
			}
			string text = "";
			(string Pre, string Suf) tuple = Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			int num = 0;
			foreach (string file in files)
			{
				if ((EnginePdf.IsHuge(file) || EnginePdf.IsHuge(insertPath)) && EnginePdf.Available)
				{
					int num2 = PagesOf(file);
					int num3 = PagesOf(insertPath);
					int num4 = where switch
					{
						0 => 0, 
						1 => num2, 
						_ => Math.Clamp(afterPage, 0, num2), 
					};
					List<EnginePdf.Step> list = new List<EnginePdf.Step>();
					for (int i = 0; i < num4; i++)
					{
						list.Add(new EnginePdf.Step(0, i, 0));
					}
					for (int j = 0; j < num3; j++)
					{
						list.Add(new EnginePdf.Step(1, j, 0));
					}
					for (int k = num4; k < num2; k++)
					{
						list.Add(new EnginePdf.Step(0, k, 0));
					}
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_inserted" + item2 + ".pdf"));
					if (EnginePdf.Run(new string[2] { file, insertPath }, list, text) < 0)
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": these files are very large and could not be combined — " + EnginePdf.FailReason(), OutPath: "");
					}
					num += num3;
					Watermark.ApplyPdfIfDemo(text);
					continue;
				}
				using PdfDocument pdfDocument = OpenPdf(file);
				using PdfDocument pdfDocument2 = OpenPdf(insertPath);
				int num5 = where switch
				{
					0 => 0, 
					1 => pdfDocument.Pages.Count, 
					_ => Math.Clamp(afterPage, 0, pdfDocument.Pages.Count), 
				};
				PdfDocument pdfDocument3 = new PdfDocument();
				for (int l = 0; l < num5; l++)
				{
					pdfDocument3.AddPage(pdfDocument.Pages[l]);
				}
				foreach (PdfPage page in pdfDocument2.Pages)
				{
					pdfDocument3.AddPage(page);
					num++;
				}
				for (int m = num5; m < pdfDocument.Pages.Count; m++)
				{
					pdfDocument3.AddPage(pdfDocument.Pages[m]);
				}
				text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_inserted" + item2 + ".pdf"));
				pdfDocument3.Save(text);
				Watermark.ApplyPdfIfDemo(text);
			}
			string value = where switch
			{
				0 => "at the start", 
				1 => "at the end", 
				_ => $"after page {afterPage}", 
			};
			return (Ok: true, Message: $"{num / Math.Max(1, files.Count)} page(s) inserted {value} in {files.Count} file(s)", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static (bool Ok, string Message, string OutPath) Split(List<string> files, string rangeText)
	{
		try
		{
			string text = "";
			(string Pre, string Suf) tuple = Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			int num = 0;
			string text2 = string.Join("", (rangeText ?? "").Where((char c) =>
			{
				bool flag = char.IsDigit(c);
				if (!flag)
				{
					bool flag2;
					switch (c)
					{
					case ',':
					case '-':
					case 'd':
					case 'e':
					case 'n':
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				return flag;
			}));
			foreach (string file in files)
			{
				if (EnginePdf.IsHuge(file) && EnginePdf.Available)
				{
					int num2 = PagesOf(file);
					List<int> list = PdfToolkit.ParseRange(rangeText, num2);
					if (list.Count == 0)
					{
						return (Ok: false, Message: $"No pages match “{rangeText}” in {Path.GetFileName(file)} ({num2} pages).", OutPath: "");
					}
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_pages_" + text2 + item2 + ".pdf"));
					List<EnginePdf.Step> plan = list.Select((int i) => new EnginePdf.Step(0, i, 0)).ToList();
					int num3 = EnginePdf.Run(new string[1] { file }, plan, text);
					if (num3 < 0)
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": this file is very large and could not be split — " + EnginePdf.FailReason(), OutPath: "");
					}
					num += num3;
					Watermark.ApplyPdfIfDemo(text);
					continue;
				}
				using PdfDocument pdfDocument = OpenPdf(file);
				List<int> list2 = PdfToolkit.ParseRange(rangeText, pdfDocument.Pages.Count);
				if (list2.Count == 0)
				{
					return (Ok: false, Message: $"No pages match “{rangeText}” in {Path.GetFileName(file)} ({pdfDocument.Pages.Count} pages).", OutPath: "");
				}
				PdfDocument pdfDocument2 = new PdfDocument();
				foreach (int item3 in list2)
				{
					pdfDocument2.AddPage(pdfDocument.Pages[item3]);
				}
				num += list2.Count;
				text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_pages_" + text2 + item2 + ".pdf"));
				pdfDocument2.Save(text);
				Watermark.ApplyPdfIfDemo(text);
			}
			return (Ok: true, Message: $"{num} page(s) pulled into {files.Count} new file(s)", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static (bool Ok, string Message, string OutPath) ImagesToPdf(List<string> files)
	{
		try
		{
			if (files.Count == 0)
			{
				return (Ok: false, Message: "No image files found.", OutPath: "");
			}
			PdfDocument pdfDocument = new PdfDocument();
			int num = 0;
			foreach (string file in files)
			{
				int orient = ImageResize.ExifOrientation(file);
				using XImage xImage = XImage.FromFile(ImageResize.XImageSafe(file));
				PhotoPlace photoPlace = PhotoPlacement(xImage.PointWidth, xImage.PointHeight, orient, 595.27, 841.89, 18.0);
				if (photoPlace.PageW > photoPlace.PageH)
				{
					num++;
				}
				PdfPage pdfPage = pdfDocument.AddPage();
				pdfPage.Width = XUnit.FromPoint(photoPlace.PageW);
				pdfPage.Height = XUnit.FromPoint(photoPlace.PageH);
				using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
				XGraphicsState state = xGraphics.Save();
				xGraphics.TranslateTransform(photoPlace.PageW / 2.0, photoPlace.PageH / 2.0);
				if (photoPlace.Angle != 0.0)
				{
					xGraphics.RotateTransform(photoPlace.Angle);
				}
				if (photoPlace.Mirror)
				{
					xGraphics.ScaleTransform(-1.0, 1.0);
				}
				xGraphics.DrawImage(xImage, (0.0 - photoPlace.RawW) / 2.0, (0.0 - photoPlace.RawH) / 2.0, photoPlace.RawW, photoPlace.RawH);
				xGraphics.Restore(state);
			}
			(string Pre, string Suf) tuple = Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			string text = Dedupe(Path.Combine(Path.GetDirectoryName(files[0]), $"{item}Photos_{files.Count}_files{item2}.pdf"));
			pdfDocument.Save(text);
			Watermark.ApplyPdfIfDemo(text);
			return (Ok: true, Message: $"{files.Count} photo(s) → one PDF" + ((num > 0 && num < files.Count) ? $" ({num} landscape page(s))" : ""), OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	internal static PhotoPlace PhotoPlacement(double imgW, double imgH, int orient, double a4Short, double a4Long, double margin)
	{
		bool flag = (uint)(orient - 5) <= 3u;
		bool flag2 = flag;
		double num = (flag2 ? imgH : imgW);
		double num2 = (flag2 ? imgW : imgH);
		bool flag3 = num > num2;
		double num3 = (flag3 ? a4Long : a4Short);
		double num4 = (flag3 ? a4Short : a4Long);
		double num5 = Math.Min((num3 - 2.0 * margin) / num, (num4 - 2.0 * margin) / num2);
		int num6;
		switch (orient)
		{
		case 3:
		case 4:
			num6 = 180;
			break;
		case 6:
		case 7:
			num6 = 90;
			break;
		case 5:
		case 8:
			num6 = 270;
			break;
		default:
			num6 = 0;
			break;
		}
		double angle = num6;
		switch (orient)
		{
		case 2:
		case 4:
		case 5:
		case 7:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool mirror = flag;
		return new PhotoPlace(num3, num4, imgW * num5, imgH * num5, angle, mirror);
	}

	public static (bool Ok, string Message, string OutPath) CmykAll(List<string> files)
	{
		if (!AiFixEngine.IsAvailable)
		{
			return (Ok: false, Message: "The Sunder engine is not installed yet — open the AI Fix module once (it downloads itself), then try again.", OutPath: "");
		}
		try
		{
			string text = "";
			int num = 0;
			(string Pre, string Suf) tuple = Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			bool isDemo = App.License.IsDemo;
			foreach (string file in files)
			{
				if (file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
				{
					if (PressEngine.Available)
					{
						string text2 = TempFiles.Work("fix_", ".pdf");
						PressEngine.FixResult fixResult = PressEngine.Fix(file, text2, cmyk: true, kBlack: true, richText: true);
						if (fixResult.Ok && fixResult.Remaining("unsafe") == 0 && fixResult.Look.Count == 0)
						{
							text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_cmyk" + item2 + ".pdf"));
							File.Move(text2, text);
							Watermark.ApplyPdfIfDemo(text);
							num++;
							continue;
						}
						try
						{
							File.Delete(text2);
						}
						catch
						{
						}
					}
					if (EnginePdf.IsHuge(file))
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": this PDF is too large to convert page by page — split it first.", OutPath: "");
					}
					List<(double, double)> list = new List<(double, double)>();
					using (PdfDocument pdfDocument = OpenPdf(file))
					{
						foreach (PdfPage page in pdfDocument.Pages)
						{
							list.Add((page.Width.Point / 72.0 * 25.4, page.Height.Point / 72.0 * 25.4));
						}
					}
					List<string> list2 = new List<string>();
					for (int i = 0; i < list.Count; i++)
					{
						string text3 = TempFiles.Work("fix_", ".pdf");
						AiFixResult aiFixResult = AiFixEngine.Fix(file, list[i].Item1, list[i].Item2, 0.0, 300, "fit", sharpen: false, denoise: false, marks: false, text3, null, null, demoWm: false, aiUpscale: false, cmyk: true, crisp: true, proof: false, null, i, trimWhite: false, "auto", 0.0, autoColor: false);
						if (!aiFixResult.Ok)
						{
							return (Ok: false, Message: $"{Path.GetFileName(file)} page {i + 1}: " + (aiFixResult.Error ?? "engine error"), OutPath: "");
						}
						list2.Add(text3);
					}
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_cmyk" + item2 + ".pdf"));
					using (PdfDocument pdfDocument2 = new PdfDocument())
					{
						foreach (string item3 in list2)
						{
							using PdfDocument pdfDocument3 = PdfReader.Open(item3, PdfDocumentOpenMode.Import);
							foreach (PdfPage page2 in pdfDocument3.Pages)
							{
								pdfDocument2.AddPage(page2);
							}
						}
						pdfDocument2.Save(text);
					}
					Watermark.ApplyPdfIfDemo(text);
				}
				else
				{
					ImageResize.Physical physical = ImageResize.Measure(file);
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_cmyk" + item2 + ".tif"));
					AiFixResult aiFixResult2 = AiFixEngine.Fix(file, Math.Max(5.0, physical.WMm), Math.Max(5.0, physical.HMm), 0.0, 300, "fit", sharpen: false, denoise: false, marks: false, null, text, null, isDemo, aiUpscale: false, cmyk: true, crisp: true, proof: false, null, 0, trimWhite: false, "auto", 0.0, autoColor: false);
					if (!aiFixResult2.Ok)
					{
						return (Ok: false, Message: Path.GetFileName(file) + ": " + (aiFixResult2.Error ?? "engine error"), OutPath: "");
					}
				}
				num++;
			}
			return (Ok: true, Message: $"{num} file(s) converted to CMYK — black text is now 100% K", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static (bool Ok, string Message, string OutPath) FixPhotos(List<string> files)
	{
		if (!AiFixEngine.IsAvailable)
		{
			return (Ok: false, Message: "The Sunder engine is not installed yet — open the AI Fix module once (it downloads itself), then try again.", OutPath: "");
		}
		try
		{
			string text = "";
			int num = 0;
			var (text2, text3) = Fixes();
			foreach (string file in files)
			{
				ImageResize.Physical physical = ImageResize.Measure(file);
				double wMm = Math.Max(20.0, physical.WMm);
				double hMm = Math.Max(20.0, physical.HMm);
				text = Dedupe(Path.Combine(Path.GetDirectoryName(file), text2 + Path.GetFileNameWithoutExtension(file) + "_press" + text3 + ".jpg"));
				AiFixResult aiFixResult = AiFixEngine.Fix(file, wMm, hMm, 0.0, 300, "fit", sharpen: true, denoise: true, marks: false, null, text, null, App.License.IsDemo, AiFixEngine.SrAvailable, cmyk: false, crisp: true, proof: false, null, 0, trimWhite: false, "auto", 0.6, autoColor: true, AiFixEngine.FaceAvailable);
				if (aiFixResult.Ok)
				{
					num++;
					continue;
				}
				return (Ok: false, Message: Path.GetFileName(file) + ": " + (aiFixResult.Error ?? "engine error"), OutPath: "");
			}
			return (Ok: true, Message: $"{num} photo(s) press-cleaned (300 dpi)", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}

	public static (bool Ok, string Message, string OutPath) Resize(List<string> files, double wMm, double hMm)
	{
		try
		{
			double num = wMm * 72.0 / 25.4;
			double num2 = hMm * 72.0 / 25.4;
			string text = "";
			var (text2, text3) = Fixes();
			foreach (string file in files)
			{
				if (ImageResize.IsImageFile(file))
				{
					text = Dedupe(Path.Combine(Path.GetDirectoryName(file), text2 + Path.GetFileNameWithoutExtension(file) + $"_resized_{Math.Round(wMm)}x{Math.Round(hMm)}mm" + text3 + Path.GetExtension(file)));
					ImageResize.Resize(file, wMm, hMm, text);
					continue;
				}
				using XPdfForm xPdfForm = XPdfForm.FromFile(ReadablePath(file));
				PdfDocument pdfDocument = new PdfDocument();
				for (int i = 1; i <= xPdfForm.PageCount; i++)
				{
					xPdfForm.PageNumber = i;
					PdfPage pdfPage = pdfDocument.AddPage();
					pdfPage.Width = XUnit.FromPoint(num);
					pdfPage.Height = XUnit.FromPoint(num2);
					using XGraphics gfx = XGraphics.FromPdfPage(pdfPage);
					double num3 = Math.Min(num / Src.W(xPdfForm), num2 / Src.H(xPdfForm));
					double num4 = Src.W(xPdfForm) * num3;
					double num5 = Src.H(xPdfForm) * num3;
					Src.Draw(gfx, xPdfForm, (num - num4) / 2.0, (num2 - num5) / 2.0, num4, num5);
				}
				text = Dedupe(Path.Combine(Path.GetDirectoryName(file), text2 + Path.GetFileNameWithoutExtension(file) + $"_resized_{Math.Round(wMm)}x{Math.Round(hMm)}mm" + text3 + ".pdf"));
				pdfDocument.Save(text);
				Watermark.ApplyPdfIfDemo(text);
			}
			return (Ok: true, Message: $"{files.Count} file(s) resized to {Math.Round(wMm)}×{Math.Round(hMm)} mm", OutPath: text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
	}
}
