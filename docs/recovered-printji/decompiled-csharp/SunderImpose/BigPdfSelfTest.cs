using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using PDFtoImage;
using PdfSharp.Drawing;
using SkiaSharp;

namespace SunderImpose;

internal static class BigPdfSelfTest
{
	private sealed class Rely : IProgress<string>
	{
		private readonly Action<string> _on;

		public Rely(Action<string> on)
		{
			_on = on;
		}

		public void Report(string value)
		{
			_on(value);
		}
	}

	private static int _fails;

	private const string MakeScript = "\nimport sys, os, fitz\nout, pages, unique = sys.argv[1], int(sys.argv[2]), sys.argv[3] == '1'\nw, h = 600, 800\ndef pic():\n    return fitz.Pixmap(fitz.csRGB, w, h, os.urandom(w * h * 3), False).tobytes('jpeg')\nshared = [pic() for _ in range(3)]\ndoc = fitz.open()\nfor i in range(pages):\n    one = fitz.open()\n    pg = one.new_page(width=300, height=200)\n    x = 10 + (i * 0.01 if unique else 0)     # (the album: even the little drawing that places the picture differs per page)\n    for p in ([pic()] if unique else shared):\n        pg.insert_image(fitz.Rect(x, 10, x + 80, 120), stream=p)\n        x += 90\n    pg.insert_text((10, 160), 'Page %d of %d' % (i + 1, pages), fontsize=14)\n    doc.insert_pdf(one)\n    one.close()\ndoc.save(out, garbage=0, deflate=True)\nprint(doc.page_count)\n";

	private static void Check(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_fails++;
		}
	}

	internal static string? MakeMerge(string dir)
	{
		try
		{
			string text = VdpEngine.PythonExe();
			if (text == null)
			{
				return null;
			}
			string text2 = Path.Combine(dir, "make.py");
			string text3 = Path.Combine(dir, "merge.pdf");
			File.WriteAllText(text2, "\nimport sys, os, fitz\nout, pages, unique = sys.argv[1], int(sys.argv[2]), sys.argv[3] == '1'\nw, h = 600, 800\ndef pic():\n    return fitz.Pixmap(fitz.csRGB, w, h, os.urandom(w * h * 3), False).tobytes('jpeg')\nshared = [pic() for _ in range(3)]\ndoc = fitz.open()\nfor i in range(pages):\n    one = fitz.open()\n    pg = one.new_page(width=300, height=200)\n    x = 10 + (i * 0.01 if unique else 0)     # (the album: even the little drawing that places the picture differs per page)\n    for p in ([pic()] if unique else shared):\n        pg.insert_image(fitz.Rect(x, 10, x + 80, 120), stream=p)\n        x += 90\n    pg.insert_text((10, 160), 'Page %d of %d' % (i + 1, pages), fontsize=14)\n    doc.insert_pdf(one)\n    one.close()\ndoc.save(out, garbage=0, deflate=True)\nprint(doc.page_count)\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			return (Proc.Run(text, $"\"{text2}\" \"{text3}\" 40 0", 300000).ExitCode == 0 && File.Exists(text3)) ? text3 : null;
		}
		catch
		{
			return null;
		}
	}

	public static int Run(string? realFile, string? realOut)
	{
		PromptWindow.Headless = true;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-bigpdf-test-" + Guid.NewGuid().ToString("N").Substring(0, 6));
		Directory.CreateDirectory(text);
		long? hugeMbOverride = EnginePdf.HugeMbOverride;
		long pdfSharpLimit = EnginePdf.PdfSharpLimit;
		try
		{
			string text2 = VdpEngine.PythonExe();
			if (text2 == null)
			{
				Console.WriteLine("FAIL  no print engine on this PC — the big-file road cannot be tested");
				return 1;
			}
			string text3 = Path.Combine(text, "make.py");
			File.WriteAllText(text3, "\nimport sys, os, fitz\nout, pages, unique = sys.argv[1], int(sys.argv[2]), sys.argv[3] == '1'\nw, h = 600, 800\ndef pic():\n    return fitz.Pixmap(fitz.csRGB, w, h, os.urandom(w * h * 3), False).tobytes('jpeg')\nshared = [pic() for _ in range(3)]\ndoc = fitz.open()\nfor i in range(pages):\n    one = fitz.open()\n    pg = one.new_page(width=300, height=200)\n    x = 10 + (i * 0.01 if unique else 0)     # (the album: even the little drawing that places the picture differs per page)\n    for p in ([pic()] if unique else shared):\n        pg.insert_image(fitz.Rect(x, 10, x + 80, 120), stream=p)\n        x += 90\n    pg.insert_text((10, 160), 'Page %d of %d' % (i + 1, pages), fontsize=14)\n    doc.insert_pdf(one)\n    one.close()\ndoc.save(out, garbage=0, deflate=True)\nprint(doc.page_count)\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			string text4 = Path.Combine(text, "merge.pdf");
			string text5 = Path.Combine(text, "album.pdf");
			var (num, _, text6) = Proc.Run(text2, $"\"{text3}\" \"{text4}\" 40 0", 300000);
			var (num2, _, text7) = Proc.Run(text2, $"\"{text3}\" \"{text5}\" 24 1", 300000);
			Check(num == 0 && File.Exists(text4) && num2 == 0 && File.Exists(text5), $"two files made the CorelDRAW way: a 40-page merge sharing 3 pictures ({EnginePdf.Size(new FileInfo(text4).Length)}) and a 24-page album with its own picture on every page ({EnginePdf.Size(new FileInfo(text5).Length)})", text6 + text7);
			if (_fails > 0)
			{
				return 1;
			}
			EnginePdf.HugeMbOverride = 5L;
			int seenProgress = 0;
			Rely progress = new Rely((string text11) =>
			{
				seenProgress++;
			});
			Stopwatch stopwatch = Stopwatch.StartNew();
			int num3 = Directory.GetFiles(TempFiles.Dir).Length;
			using (CancellationTokenSource cancellationTokenSource = new CancellationTokenSource())
			{
				cancellationTokenSource.CancelAfter(300);
				bool flag = false;
				try
				{
					CtxOps.Open(text4, keep: false, null, cancellationTokenSource.Token);
				}
				catch (OperationCanceledException)
				{
					flag = true;
				}
				Thread.Sleep(500);
				int num4 = Directory.GetFiles(TempFiles.Dir).Length;
				Check(flag && num4 <= num3 + 1, "opening a huge file can be cancelled: the engine stops, no working copy is left", $"{num3} → {num4} temp files");
			}
			CtxOps.Opened opened = CtxOps.Open(text4, keep: false, progress);
			double totalSeconds = stopwatch.Elapsed.TotalSeconds;
			long length = new FileInfo(text4).Length;
			int ok;
			if (!string.Equals(opened.Path, text4, StringComparison.OrdinalIgnoreCase) && File.Exists(opened.Path))
			{
				EnginePdf.CompactResult compacted = opened.Compacted;
				ok = (((object)compacted != null && compacted.Ok && compacted.DstBytes > 0) ? 1 : 0);
			}
			else
			{
				ok = 0;
			}
			Check((byte)ok != 0, "a huge merge opens through a working copy", opened.Path);
			long num5 = (File.Exists(opened.Path) ? new FileInfo(opened.Path).Length : 0);
			Check(num5 > 0 && num5 * 10 < length, $"the copy is a fraction of the file ({EnginePdf.Size(length)} → {EnginePdf.Size(num5)}, {totalSeconds:0.0} s)", num5);
			EnginePdf.CompactResult? compacted2 = opened.Compacted;
			Check((object)compacted2 != null && compacted2.Pages == 40 && opened.Compacted.Dups >= 100, $"the engine says 40 pages, {opened.Compacted?.Dups} objects shared", opened.Compacted);
			Check(seenProgress >= 1, "progress was reported while it worked", seenProgress);
			using (XPdfForm xPdfForm = XPdfForm.FromFile(opened.Path))
			{
				xPdfForm.PageNumber = 1;
				Check(xPdfForm.PageCount == 40 && Math.Abs(xPdfForm.PointWidth - 300.0) < 0.5 && Math.Abs(xPdfForm.PointHeight - 200.0) < 0.5, "PdfSharp opens the copy: 40 pages of 300 × 200 pt", (xPdfForm.PageCount, xPdfForm.PointWidth, xPdfForm.PointHeight));
			}
			byte[] pdfAsByteArray = File.ReadAllBytes(text4);
			byte[] pdfAsByteArray2 = File.ReadAllBytes(opened.Path);
			int num6 = 0;
			int[] array = new int[3] { 0, 19, 39 };
			foreach (int num8 in array)
			{
				using SKBitmap sKBitmap = Conversion.ToImage(pdfAsByteArray, num8, null, new RenderOptions(72));
				using SKBitmap sKBitmap2 = Conversion.ToImage(pdfAsByteArray2, num8, null, new RenderOptions(72));
				if (sKBitmap.Width == sKBitmap2.Width && sKBitmap.Height == sKBitmap2.Height && ((ReadOnlySpan<byte>)sKBitmap.Bytes.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)sKBitmap2.Bytes))
				{
					num6++;
				}
			}
			Check(num6 == 3, "pages 1, 20 and 40 of the copy are pixel for pixel the file's pages", num6);
			string text8 = Path.Combine(text, "merge_cutstack.pdf");
			ImpositionSettings s = new ImpositionSettings
			{
				LayoutMode = LayoutMode.CutStack,
				Rows = 2,
				Columns = 2,
				SheetWidthMm = 330.0,
				SheetHeightMm = 483.0,
				GapMm = 3.0,
				MarginMm = 8.0,
				CropMarksOuter = true
			};
			int num9 = ImpositionEngine.Impose(opened.Path, text8, s);
			long length2 = new FileInfo(text8).Length;
			Check(num9 == 10 && length2 < length / 5, $"cut stack 2 × 2 from the copy: 10 sheets, {EnginePdf.Size(length2)} (the file was {EnginePdf.Size(length)})", (num9, length2));
			Check(Conversion.GetPageCount(File.ReadAllBytes(text8)) == 10, "…and the export has its 10 pages");
			int num10 = Directory.GetFiles(TempFiles.Dir, "fix_*").Length + Directory.GetFiles(TempFiles.Dir, "open_*").Length;
			CtxOps.Opened opened2 = CtxOps.Open(text5, keep: false, null);
			int num11 = Directory.GetFiles(TempFiles.Dir, "fix_*").Length + Directory.GetFiles(TempFiles.Dir, "open_*").Length;
			Check(string.Equals(opened2.Path, text5, StringComparison.OrdinalIgnoreCase) && (object)opened2.Compacted == null && num11 == num10, "a huge album with nothing repeated opens as it is — no copy is written", (opened2.Path, num10, num11));
			EnginePdf.PdfSharpLimit = 5000000L;
			string text9 = "";
			try
			{
				CtxOps.Open(text5, keep: false, null);
			}
			catch (Exception ex2)
			{
				text9 = ex2.Message;
			}
			Check(text9.Contains("repeats from page to page") && text9.Contains("two halves"), "past the limit with nothing worth sharing: told in plain words what to do", text9);
			EnginePdf.PdfSharpLimit = 500000L;
			text9 = "";
			try
			{
				CtxOps.Open(text4, keep: false, null);
			}
			catch (Exception ex3)
			{
				text9 = ex3.Message;
			}
			Check(text9.Contains("kept once it would be"), "past the limit even after the pictures are shared: says so, with the size it would be", text9);
			EnginePdf.PdfSharpLimit = pdfSharpLimit;
			CtxOps.Opened opened3 = CtxOps.Open(text4, keep: true, null);
			CtxOps.Opened opened4 = CtxOps.Open(text4, keep: true, null);
			Check((object)opened3.Compacted != null && (object)opened4.Compacted == null && string.Equals(opened3.Path, opened4.Path, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(opened3.Path).StartsWith("open_"), "a file kept open for a window is prepared once and reused (an open_ copy, not a job's fix_ scratch)", (opened3.Path, opened4.Path));
			try
			{
				File.Delete(opened3.Path);
			}
			catch
			{
			}
			EnginePdf.HugeMbOverride = hugeMbOverride;
			(bool, string, string) tuple3 = CtxOps.ShrinkAll(new List<string> { text4, text5 });
			string text10 = Path.Combine(text, "merge_small.pdf");
			Check(tuple3.Item1 && File.Exists(text10) && new FileInfo(text10).Length * 10 < length && tuple3.Item2.Contains("had nothing to shrink"), $"right-click Shrink on both: merge_small.pdf beside the merge ({EnginePdf.Size(File.Exists(text10) ? new FileInfo(text10).Length : 0)}), the album left alone — \"{tuple3.Item2}\"", tuple3);
			Check(!File.Exists(Path.Combine(text, "album_small.pdf")) && Conversion.GetPageCount(File.ReadAllBytes(text10)) == 40, "…no album_small.pdf was written, and merge_small.pdf has its 40 pages");
			(bool, string, string) tuple4 = CtxOps.ShrinkAll(new List<string> { text5 });
			Check(!tuple4.Item1 && tuple4.Item2.Contains("Nothing to shrink"), "right-click Shrink on the album alone says there is nothing to shrink", tuple4.Item2);
			if (realFile != null && File.Exists(realFile) && realOut != null)
			{
				EnginePdf.HugeMbOverride = hugeMbOverride;
				long length3 = new FileInfo(realFile).Length;
				Console.WriteLine("      real file: " + Path.GetFileName(realFile) + " — " + EnginePdf.Size(length3));
				stopwatch.Restart();
				Rely progress2 = new Rely((string text11) =>
				{
					Console.WriteLine("      " + text11);
				});
				CtxOps.Opened opened5 = CtxOps.Open(realFile, keep: false, progress2);
				Console.WriteLine($"      prepared in {stopwatch.Elapsed.TotalSeconds:0.0} s: {(((object)opened5.Compacted == null) ? "as it is" : $"{opened5.Compacted.Pages} pages, {opened5.Compacted.Dups} shared objects, copy {EnginePdf.Size(opened5.Compacted.DstBytes)}")}");
				using XPdfForm xPdfForm2 = XPdfForm.FromFile(opened5.Path);
				xPdfForm2.PageNumber = 1;
				double num12 = xPdfForm2.PointWidth / 72.0 * 25.4;
				double num13 = xPdfForm2.PointHeight / 72.0 * 25.4;
				Console.WriteLine($"      PdfSharp: {xPdfForm2.PageCount} pages of {num12:0.0} × {num13:0.0} mm");
				ImpositionSettings impositionSettings = new ImpositionSettings
				{
					LayoutMode = LayoutMode.CutStack,
					SheetWidthMm = 330.2,
					SheetHeightMm = 482.6,
					Columns = Math.Max(1, (int)(314.2 / (num12 + 3.0))),
					Rows = Math.Max(1, (int)(466.6 / (num13 + 3.0))),
					GapMm = 3.0,
					MarginMm = 8.0,
					CropMarksOuter = true
				};
				stopwatch.Restart();
				int num14 = ImpositionEngine.Impose(xPdfForm2, xPdfForm2.PageCount, realOut, impositionSettings);
				Console.WriteLine($"      cut stack {impositionSettings.Rows} × {impositionSettings.Columns} on 13 × 19: {num14} sheets, {EnginePdf.Size(new FileInfo(realOut).Length)}, {stopwatch.Elapsed.TotalSeconds:0.0} s → {realOut}");
				Check(num14 == (int)Math.Ceiling((double)xPdfForm2.PageCount / (double)(impositionSettings.Rows * impositionSettings.Columns)) && new FileInfo(realOut).Length > 0, "the real file imposes from its working copy");
				using FileStream pdfStream = new FileStream(realFile, FileMode.Open, FileAccess.Read, FileShare.Read);
				using SKBitmap sKBitmap3 = Conversion.ToImage(pdfStream, xPdfForm2.PageCount - 1, leaveOpen: true, null, new RenderOptions(72));
				using SKBitmap sKBitmap4 = Conversion.ToImage(File.ReadAllBytes(opened5.Path), xPdfForm2.PageCount - 1, null, new RenderOptions(72));
				Check(sKBitmap3.Width == sKBitmap4.Width && sKBitmap3.Height == sKBitmap4.Height && ((ReadOnlySpan<byte>)sKBitmap3.Bytes.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)sKBitmap4.Bytes), "the real file's last page is pixel for pixel the same in the copy");
				if ((object)opened5.Compacted != null)
				{
					try
					{
						File.Delete(opened5.Path);
					}
					catch
					{
					}
				}
			}
		}
		catch (Exception ex4)
		{
			Console.WriteLine("FAIL  threw: " + ex4);
			_fails++;
		}
		finally
		{
			EnginePdf.HugeMbOverride = hugeMbOverride;
			EnginePdf.PdfSharpLimit = pdfSharpLimit;
			TempFiles.PurgeWorkFiles();
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine((_fails == 0) ? "\nALL BIG-PDF CHECKS PASSED" : $"\n{_fails} CHECK(S) FAILED");
		return (_fails != 0) ? 1 : 0;
	}
}
