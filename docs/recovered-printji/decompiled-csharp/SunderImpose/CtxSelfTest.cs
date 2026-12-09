using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace SunderImpose;

internal static class CtxSelfTest
{
	public static int Run()
	{
		int fails = 0;
		string dir = Path.Combine(Path.GetTempPath(), "SunderAI", "rotate_test_" + Environment.ProcessId);
		Directory.CreateDirectory(dir);
		try
		{
			string item = Make("scan.pdf", 5);
			List<string> files = new List<string> { item };
			Expect("odd pages, right 90°", CtxOps.Rotate(files, "right", "odd"), "_rotated_odd", "90,0,90,0,90");
			Expect("even pages, 180°", CtxOps.Rotate(files, "180", "even"), "_rotated_even", "0,180,0,180,0");
			Expect("pages 2-3, 5, left 90°", CtxOps.Rotate(files, "left", "2-3, 5"), "_rotated_pages_2-3,5", "0,270,270,0,270");
			Expect("pages 4-end", CtxOps.Rotate(files, "right", "4-end"), "_rotated_pages_4-end", "0,0,0,90,90");
			Expect("all pages (the four old menu entries)", CtxOps.Rotate(files, "right"), "_rotated", "90,90,90,90,90");
			Expect("all pages, said out loud", CtxOps.Rotate(files, "left"), "_rotated", "270,270,270,270,270");
			(bool, string, string) tuple = CtxOps.Rotate(files, "right", "9");
			Check(!tuple.Item1 && tuple.Item2.Contains("No pages match"), "a page the file does not have is refused, nothing written", tuple.Item2);
			string item2 = Make("cards.pdf", 3);
			(bool, string, string) tuple2 = CtxOps.Rotate(new List<string> { item, item2 }, "right", "even");
			Check(tuple2.Item1 && tuple2.Item2.Contains("3 page(s)") && tuple2.Item2.Contains("even pages"), "two files, even pages: each file counted on its own (2 + 1 = 3 pages)", tuple2.Item2);
			(bool, string, string) tuple3 = CtxOps.Rotate(new List<string> { item }, "right");
			Check(tuple3.Item1 && tuple3.Item2 == "1 file(s) rotated right 90°", "the old one-click entries say what they always said", tuple3.Item2);
			Check(CtxOps.RotatePick("odd", 1).Count == 1 && CtxOps.RotatePick("even", 1).Count == 0, "a one-page file: odd = page 1, even = nothing");
			Check(CtxOps.RotatePick("EVEN", 6).SetEquals(new int[3] { 1, 3, 5 }), "the choice is read whatever its case");
		}
		catch (Exception ex)
		{
			Check(ok: false, "no exception", ex.Message);
		}
		try
		{
			string op = "selftest_merge_" + Environment.ProcessId;
			List<string> files2 = Enumerable.Range(1, 3).Select((int i) =>
			{
				string text14 = Path.Combine(dir, "part" + i + ".pdf");
				File.WriteAllText(text14, "%PDF-1.4");
				return text14;
			}).ToList();
			List<string> got = null;
			Thread thread = new Thread(() =>
			{
				got = CtxOps.SpoolAndElect(op, files2[0], combine: true, 2);
			});
			Stopwatch stopwatch = Stopwatch.StartNew();
			thread.Start();
			Thread.Sleep(1600);
			List<string> list = CtxOps.SpoolAndElect(op, files2[1], combine: true, 2);
			Thread.Sleep(1600);
			List<string> list2 = CtxOps.SpoolAndElect(op, files2[2], combine: true, 2);
			thread.Join(30000);
			Check(list == null && list2 == null, "the later files hand themselves to the first one (no second job)");
			Check(got != null && got.Count == 3, "files 1.6 s apart: all three end up in one Merge", (got == null) ? "null" : (got.Count + " file(s)"));
			Check(stopwatch.ElapsedMilliseconds < 12000, "…and it does not wait for ever", stopwatch.ElapsedMilliseconds + " ms");
			string op2 = op + "_one";
			stopwatch.Restart();
			List<string> list3 = CtxOps.SpoolAndElect(op2, files2[0], combine: true, 2);
			Check(list3 != null && list3.Count == 1 && stopwatch.ElapsedMilliseconds >= 5000 && stopwatch.ElapsedMilliseconds < 9000, "one PDF alone: waited for a second one (5–9 s), then went on with the one", stopwatch.ElapsedMilliseconds + " ms, " + (list3?.Count ?? 0) + " file(s)");
			string op3 = op + "_rot";
			stopwatch.Restart();
			List<string> list4 = CtxOps.SpoolAndElect(op3, files2[0], combine: false, 1);
			Check(list4 != null && list4.Count == 1 && stopwatch.ElapsedMilliseconds < 2000, "a file-by-file job (rotate) is not slowed down", stopwatch.ElapsedMilliseconds + " ms");
		}
		catch (Exception ex2)
		{
			Check(ok: false, "collection: no exception", ex2.Message);
		}
		finally
		{
			try
			{
				Directory.Delete(dir, recursive: true);
			}
			catch
			{
			}
		}
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "cancel_test_" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			CtxCancel.Begin();
			string text2 = Path.Combine(text, "Merged_2_files.pdf");
			File.WriteAllText(text2, "an older merge of the customer's");
			string text3 = CtxOps.DedupePath(text2);
			Check(CtxCancel.Made.Count == 1 && CtxCancel.Made[0] == text3 && text3 != text2, "Cancel may remove only what the job picked: the free name is noted, the customer's existing file is not", string.Join(" | ", CtxCancel.Made));
			string text4 = Path.Combine(text, "out_new.pdf");
			string text5 = Path.Combine(text, "out_held.pdf");
			string text6 = Path.Combine(text, "out_old.pdf");
			string text7 = Path.Combine(text, "customer.pdf");
			string text8 = Path.Combine(text, "other.pdf");
			string[] array = new string[5] { text4, text5, text6, text7, text8 };
			for (int num = 0; num < array.Length; num++)
			{
				File.WriteAllText(array[num], "%PDF-1.4");
			}
			File.SetCreationTimeUtc(text6, DateTime.UtcNow.AddDays(-2.0));
			FileStream holder = new FileStream(text5, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
			Thread thread2 = new Thread(() =>
			{
				Thread.Sleep(1500);
				holder.Dispose();
			});
			thread2.Start();
			int num2 = CtxCancel.Clean(new CtxCancel.CleanupJob
			{
				Pid = -1,
				SinceUtc = DateTime.UtcNow.AddSeconds(-30.0),
				Outputs = new List<string> { text4, text5, text6, text7 },
				Inputs = new List<string> { text7 }
			}, 15000);
			thread2.Join();
			Check(num2 == 0 && !File.Exists(text4) && !File.Exists(text5), "the job's outputs are removed, one still being written as soon as it is let go");
			Check(File.Exists(text7), "an input of the job is never removed, even if the list names it");
			Check(File.Exists(text6), "a file older than the job is never removed");
			Check(File.Exists(text8) && File.Exists(text2), "files the job did not make stay");
			string text9 = Path.Combine(text, "victim");
			Directory.CreateDirectory(text9);
			string path = Path.Combine(text9, "New Mobile Gallery.pdf");
			File.WriteAllText(path, "%PDF-1.4 the customer's file");
			Process process = Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--ctx-selftest-victim \"" + text9 + "\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			});
			bool ok = process.WaitForExit(20000);
			string path2 = Path.Combine(text9, "Merged_2_files.pdf");
			string path3 = Path.Combine(text9, "engine.pid");
			int num3 = ((File.Exists(path3) && int.TryParse(File.ReadAllText(path3), out var result)) ? result : 0);
			DateTime dateTime = DateTime.UtcNow.AddSeconds(20.0);
			while (File.Exists(path2) && DateTime.UtcNow < dateTime)
			{
				Thread.Sleep(250);
			}
			Check(ok, "Cancel ends the job's process at once");
			Check(num3 > 0 && !Alive(num3), "…and the engine it had started", num3);
			Check(!File.Exists(path2), "the half-written merge is removed by the helper");
			Check(File.Exists(path) && File.ReadAllText(path) == "%PDF-1.4 the customer's file", "the customer's file is untouched");
			Thread.Sleep(500);
			string[] files3 = Directory.GetFiles(TempFiles.Dir, "cancel_" + process.Id + "_*");
			Check(files3.Length == 0, "the helper leaves nothing behind in the temp folder", string.Join(" | ", files3.Select(Path.GetFileName)));
		}
		catch (Exception ex3)
		{
			Check(ok: false, "cancel: no exception", ex3.Message);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		string text10 = Path.Combine(Path.GetTempPath(), "SunderAI", "export_cancel_" + Environment.ProcessId);
		Directory.CreateDirectory(text10);
		try
		{
			string text11 = Path.Combine(text10, "cards.pdf");
			PdfDocument pdfDocument = new PdfDocument();
			for (int num4 = 0; num4 < 4; num4++)
			{
				PdfPage pdfPage = pdfDocument.AddPage();
				pdfPage.Width = XUnit.FromMillimeter(90.0);
				pdfPage.Height = XUnit.FromMillimeter(54.0);
			}
			pdfDocument.Save(text11);
			CtxCancel.Begin();
			Preset p = new Preset
			{
				Id = "t",
				Name = "Cards 8-up",
				Mode = 0,
				Rows = 4.0,
				Columns = 2.0
			};
			(bool Ok, string Message, string OutPath) pr = PresetRunner.Run(p, text11);
			Check(pr.Ok && CtxCancel.Made.Any((string m) => string.Equals(m, pr.OutPath, StringComparison.OrdinalIgnoreCase)), "a right-click preset notes the sheet file it makes (the one file its Cancel may remove)", pr.Ok ? string.Join(" | ", CtxCancel.Made) : pr.Message);
			ImpositionSettings s = new ImpositionSettings
			{
				SheetWidthMm = 330.2,
				SheetHeightMm = 482.6,
				LayoutMode = LayoutMode.NUp,
				Rows = 4,
				Columns = 2
			};
			string text12 = Path.Combine(text10, "cards_imposed.pdf");
			File.WriteAllText(text12, "the export made yesterday");
			using (XPdfForm xPdfForm = XPdfForm.FromFile(text11))
			{
				using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
				cancellationTokenSource.Cancel();
				bool flag = false;
				try
				{
					ImpositionEngine.Impose(xPdfForm, xPdfForm.PageCount, text12, s, cancellationTokenSource.Token);
				}
				catch (OperationCanceledException)
				{
					flag = true;
				}
				Check(flag && File.ReadAllText(text12) == "the export made yesterday" && !File.Exists(text12 + ".part"), "export cancelled: the file already there stays as it was, nothing half-written beside it");
				using CancellationTokenSource cancellationTokenSource2 = new CancellationTokenSource();
				int num5 = ImpositionEngine.Impose(xPdfForm, xPdfForm.PageCount, text12, s, cancellationTokenSource2.Token);
				Check(num5 >= 1 && new FileInfo(text12).Length > 100 && File.ReadAllBytes(text12).Take(5).SequenceEqual("%PDF-"u8.ToArray()) && !File.Exists(text12 + ".part"), "export not cancelled: the new PDF takes the name, nothing left beside it", num5 + " sheet(s)");
			}
			using CancellationTokenSource cancellationTokenSource3 = new CancellationTokenSource();
			string text13 = Path.Combine(text10, "mid.part");
			bool flag2 = false;
			try
			{
				using CancelStream cancelStream = new CancelStream(new FileStream(text13, FileMode.Create), cancellationTokenSource3.Token);
				cancelStream.Write(new byte[1000]);
				cancellationTokenSource3.Cancel();
				cancelStream.Write(new byte[1000]);
			}
			catch (OperationCanceledException)
			{
				flag2 = true;
			}
			Check(flag2 && new FileInfo(text13).Length == 1000, "a Cancel during the write stops it at the next block", new FileInfo(text13).Length);
		}
		catch (Exception ex6)
		{
			Check(ok: false, "export cancel: no exception", ex6.ToString().Substring(0, Math.Min(300, ex6.ToString().Length)));
		}
		finally
		{
			try
			{
				Directory.Delete(text10, recursive: true);
			}
			catch
			{
			}
		}
		string pdir = Path.Combine(Path.GetTempPath(), "SunderAI", "img2pdf_test_" + Environment.ProcessId);
		try
		{
			Directory.CreateDirectory(pdir);
			(string, int, int, int)[] array2 = new (string, int, int, int)[9]
			{
				("a_wide.jpg", 600, 400, 1),
				("b_tall.jpg", 400, 600, 1),
				("c_phone_upright_6.jpg", 400, 600, 6),
				("d_phone_wide_6.jpg", 600, 400, 6),
				("e_phone_8.jpg", 400, 600, 8),
				("f_upside_3.jpg", 600, 400, 3),
				("g_mirror_2.jpg", 600, 400, 2),
				("h_mirror_turn_7.jpg", 400, 600, 7),
				("i_mirror_turn_5.jpg", 600, 400, 5)
			};
			List<string> list5 = array2.Select(((string Name, int W, int H, int O) c) => Photo(c.Name, c.W, c.H, c.O)).ToList();
			Check(ImageResize.ExifOrientation(list5[2]) == 6 && ImageResize.ExifOrientation(list5[0]) == 1, "the EXIF orientation is read from a phone-style JPEG (6), none = 1");
			(bool, string, string) tuple4 = CtxOps.ImagesToPdf(list5);
			Check(tuple4.Item1 && File.Exists(tuple4.Item3), "photos → one PDF made", tuple4.Item2);
			if (tuple4.Item1)
			{
				byte[] pdfAsByteArray = File.ReadAllBytes(tuple4.Item3);
				Check(Conversion.GetPageCount(pdfAsByteArray) == array2.Length, "one page per photo", Conversion.GetPageCount(pdfAsByteArray));
				for (int num6 = 0; num6 < array2.Length; num6++)
				{
					(string, int, int, int) tuple5 = array2[num6];
					using SKBitmap sKBitmap = Conversion.ToImage(pdfAsByteArray, num6, null, new PDFtoImage.RenderOptions(72));
					bool flag3 = tuple5.Item2 > tuple5.Item3;
					bool flag4 = (flag3 ? (sKBitmap.Width > sKBitmap.Height) : (sKBitmap.Height > sKBitmap.Width));
					double num7 = sKBitmap.Width;
					double num8 = sKBitmap.Height;
					double num9 = Math.Min((num7 - 36.0) / (double)tuple5.Item2, (num8 - 36.0) / (double)tuple5.Item3);
					double num10 = (double)tuple5.Item2 * num9;
					double num11 = (double)tuple5.Item3 * num9;
					double num12 = (num7 - num10) / 2.0;
					double num13 = (num8 - num11) / 2.0;
					SKColor pixel = sKBitmap.GetPixel((int)(num12 + num10 * 0.2), (int)(num13 + num11 * 0.2));
					SKColor pixel2 = sKBitmap.GetPixel((int)(num12 + num10 * 0.8), (int)(num13 + num11 * 0.2));
					SKColor pixel3 = sKBitmap.GetPixel((int)(num12 + num10 * 0.2), (int)(num13 + num11 * 0.8));
					SKColor pixel4 = sKBitmap.GetPixel((int)(num12 + num10 * 0.8), (int)(num13 + num11 * 0.8));
					Check(flag4 && Red(pixel) && Blue(pixel2) && Blue(pixel3) && Blue(pixel4), $"{tuple5.Item1}: {(flag3 ? "landscape" : "portrait")} page, the photo upright (EXIF {tuple5.Item4})", $"page {sKBitmap.Width}x{sKBitmap.Height}, tl {pixel} tr {pixel2} bl {pixel3} br {pixel4}");
				}
				Check(tuple4.Item2.Contains("landscape"), "the card says how many pages came out landscape", tuple4.Item2);
				Check(new FileInfo(tuple4.Item3).Length < 540000, "the JPEGs went in as they are (no re-compression blow-up)", new FileInfo(tuple4.Item3).Length);
			}
		}
		catch (Exception ex7)
		{
			Check(ok: false, "photos → one PDF: no exception", ex7.ToString().Substring(0, Math.Min(300, ex7.ToString().Length)));
		}
		finally
		{
			try
			{
				Directory.Delete(pdir, recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine((fails == 0) ? "ALL RIGHT-CLICK CHECKS PASSED" : (fails + " RIGHT-CLICK CHECK(S) FAILED"));
		return (fails != 0) ? 1 : 0;
		static bool Blue(SKColor c)
		{
			if (c.Blue > 150)
			{
				return c.Red < 110;
			}
			return false;
		}
		void Check(bool flag5, string what, object? d = null)
		{
			Console.WriteLine((flag5 ? "PASS  " : "FAIL  ") + what + ((flag5 || d == null) ? "" : ("   [" + d?.ToString() + "]")));
			if (!flag5)
			{
				fails++;
			}
		}
		void Expect(string what, (bool Ok, string Message, string OutPath) r, string tag, string want)
		{
			string text14 = (r.Ok ? Turns(r.OutPath) : "");
			Check(r.Ok && text14 == want && Path.GetFileNameWithoutExtension(r.OutPath).Contains(tag), what + " → " + want + "  (" + tag + ")", r.Ok ? (Path.GetFileName(r.OutPath) + " " + text14) : r.Message);
		}
		string Make(string name, int pages)
		{
			PdfDocument pdfDocument2 = new PdfDocument();
			for (int i = 0; i < pages; i++)
			{
				PdfPage pdfPage2 = pdfDocument2.AddPage();
				pdfPage2.Width = XUnit.FromMillimeter(210.0);
				pdfPage2.Height = XUnit.FromMillimeter(297.0);
			}
			string text14 = Path.Combine(dir, name);
			pdfDocument2.Save(text14);
			return text14;
		}
		string Photo(string name, int upW, int upH, int orient)
		{
			//IL_0071: Unknown result type (might be due to invalid IL or missing references)
			WriteableBitmap writeableBitmap = new WriteableBitmap(upW, upH, 96.0, 96.0, PixelFormats.Bgr32, null);
			int[] array3 = new int[upW * upH];
			for (int i = 0; i < upH; i++)
			{
				for (int j = 0; j < upW; j++)
				{
					array3[i * upW + j] = ((j < upW / 2 && i < upH / 2) ? 14684176 : 1061088);
				}
			}
			writeableBitmap.WritePixels(new Int32Rect(0, 0, upW, upH), array3, upW * 4, 0);
			int num14;
			switch (orient)
			{
			case 3:
			case 4:
				num14 = 180;
				break;
			case 6:
			case 7:
				num14 = 90;
				break;
			case 5:
			case 8:
				num14 = 270;
				break;
			default:
				num14 = 0;
				break;
			}
			double num15 = num14;
			bool flag5;
			switch (orient)
			{
			case 2:
			case 4:
			case 5:
			case 7:
				flag5 = true;
				break;
			default:
				flag5 = false;
				break;
			}
			bool flag6 = flag5;
			TransformGroup transformGroup = new TransformGroup();
			if (num15 != 0.0)
			{
				transformGroup.Children.Add(new RotateTransform(0.0 - num15));
			}
			if (flag6)
			{
				transformGroup.Children.Add(new ScaleTransform(-1.0, 1.0));
			}
			BitmapSource source = ((transformGroup.Children.Count == 0) ? ((BitmapSource)writeableBitmap) : ((BitmapSource)new TransformedBitmap(writeableBitmap, transformGroup)));
			BitmapMetadata bitmapMetadata = new BitmapMetadata("jpg");
			if (orient != 1)
			{
				bitmapMetadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)orient);
			}
			JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
			{
				QualityLevel = 95
			};
			jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(source, null, bitmapMetadata, null));
			string text14 = Path.Combine(pdir, name);
			using FileStream stream = File.Create(text14);
			jpegBitmapEncoder.Save(stream);
			return text14;
		}
		static bool Red(SKColor c)
		{
			if (c.Red > 150)
			{
				return c.Blue < 110;
			}
			return false;
		}
		static string Turns(string path4)
		{
			using PdfDocument pdfDocument2 = PdfReader.Open(path4, PdfDocumentOpenMode.Import);
			return string.Join(",", from PdfPage pg in pdfDocument2.Pages
				select pg.Rotate);
		}
	}

	private static bool Alive(int pid)
	{
		try
		{
			using Process process = Process.GetProcessById(pid);
			return !process.HasExited;
		}
		catch
		{
			return false;
		}
	}

	public static int Victim(string dir)
	{
		CtxCancel.Begin();
		string text = Path.Combine(dir, "New Mobile Gallery.pdf");
		string path = CtxOps.DedupePath(Path.Combine(dir, "Merged_2_files.pdf"));
		File.WriteAllText(contents: Process.Start(new ProcessStartInfo("ping", "-n 120 127.0.0.1")
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true
		}).Id.ToString(), path: Path.Combine(dir, "engine.pid"));
		FileStream writer = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
		byte[] block = new byte[262144];
		Thread thread = new Thread(() =>
		{
			try
			{
				while (true)
				{
					writer.Write(block);
					writer.Flush();
					Thread.Sleep(50);
				}
			}
			catch
			{
			}
		});
		thread.IsBackground = true;
		thread.Start();
		Thread.Sleep(1500);
		CtxCancel.StopNow(new string[1] { text });
		return 0;
	}
}
