using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace SunderImpose;

internal static class PrintDeskSelfTest
{
	private static int _fails;

	private const string PdfPrinter = "Microsoft Print to PDF";

	private static void Check(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_fails++;
		}
	}

	private static string Doc(string dir, string name, int pages, double wMm = 210.0, double hMm = 297.0)
	{
		string text = Path.Combine(dir, name);
		using PdfDocument pdfDocument = new PdfDocument();
		double num = 2.834645669291339;
		for (int i = 0; i < pages; i++)
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(wMm);
			pdfPage.Height = XUnit.FromMillimeter(hMm);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(200, 200, 200)), 0.0, 0.0, wMm * num, hMm * num);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(224, 16, 16)), 0.0, 0.0, wMm * num, 25.0 * num);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(16, 48, 224)), 0.0, 25.0 * num, 25.0 * num, (hMm - 25.0) * num);
		}
		pdfDocument.Save(text);
		return text;
	}

	private static bool Red(SKColor c)
	{
		if (c.Red > 170 && c.Green < 90)
		{
			return c.Blue < 90;
		}
		return false;
	}

	private static bool Blue(SKColor c)
	{
		if (c.Blue > 170 && c.Red < 90)
		{
			return c.Green < 110;
		}
		return false;
	}

	private static bool Grey(SKColor c)
	{
		if (Math.Abs(c.Red - c.Green) < 14)
		{
			return Math.Abs(c.Green - c.Blue) < 14;
		}
		return false;
	}

	private static bool White(SKColor c)
	{
		if (c.Red > 240 && c.Green > 240)
		{
			return c.Blue > 240;
		}
		return false;
	}

	private static SKColor At(SKBitmap b, double fx, double fy)
	{
		return b.GetPixel(Math.Clamp((int)(fx * (double)b.Width), 0, b.Width - 1), Math.Clamp((int)(fy * (double)b.Height), 0, b.Height - 1));
	}

	private static int PdfPages(string pdf)
	{
		using PdfDocument pdfDocument = PdfReader.Open(pdf, PdfDocumentOpenMode.Import);
		return pdfDocument.PageCount;
	}

	public static int Run()
	{
		string dir = Path.Combine(Path.GetTempPath(), "pj_pdtest_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(dir);
		int result;
		try
		{
			Check(PrintDesk.Pages("1-3, 5", 6).SequenceEqual(new int[4] { 1, 2, 3, 5 }), "range 1-3, 5 of 6");
			Check(PrintDesk.Pages("", 3).SequenceEqual(new int[3] { 1, 2, 3 }), "empty range = every page");
			Check(PrintDesk.Pages("9", 3).SequenceEqual(new int[3] { 1, 2, 3 }), "a range outside the file = every page");
			Check(PrintDesk.Pages("3-1", 3).SequenceEqual(new int[3] { 1, 2, 3 }), "a range typed backwards");
			Check(PrintDesk.Pages("2,2,1", 3).SequenceEqual(new int[2] { 2, 1 }), "a page typed twice counts once");
			PdFile pdFile = new PdFile
			{
				Id = 1,
				Kind = "pdf",
				Pages = 3,
				Opts = new PdOpts
				{
					Copies = 2,
					Sides = "2"
				}
			};
			(int, int) tuple = PrintDesk.Count(pdFile);
			Check(tuple.Item1 == 6 && tuple.Item2 == 4, "3 pages × 2 copies both sides = 6 pages on 4 sheets", PrintDesk.Count(pdFile));
			pdFile.Opts.Sides = "1";
			tuple = PrintDesk.Count(pdFile);
			Check(tuple.Item1 == 6 && tuple.Item2 == 6, "3 pages × 2 copies one side = 6 sheets", PrintDesk.Count(pdFile));
			Check(PrintDesk.Run(new List<int> { 1, 2, 3 }, 2, duplex: true).SequenceEqual(new int[7] { 1, 2, 3, 0, 1, 2, 3 }), "both sides, odd pages, 2 copies: a blank back between the copies");
			Check(PrintDesk.Run(new List<int> { 1, 2 }, 2, duplex: true).SequenceEqual(new int[4] { 1, 2, 1, 2 }), "both sides, even pages: no blank");
			Check(PrintDesk.Run(new List<int> { 1, 2, 3 }, 2, duplex: false).SequenceEqual(new int[6] { 1, 2, 3, 1, 2, 3 }), "one side: no blank");
			string path = Doc(dir, "doc.pdf", 3);
			using (SKBitmap sKBitmap = PrintDesk.Shaped(PrintDesk.RawPage(path, pdf: true, 1, 72, 1200), new PdOpts()))
			{
				bool ok = sKBitmap.Height > sKBitmap.Width;
				result = sKBitmap.Width;
				string text = result.ToString();
				result = sKBitmap.Height;
				Check(ok, "the page as it is: portrait", text + "x" + result);
				Check(Red(At(sKBitmap, 0.5, 0.03)) && Blue(At(sKBitmap, 0.04, 0.5)), "as it is: red on top, blue on the left");
			}
			using (SKBitmap sKBitmap2 = PrintDesk.Shaped(PrintDesk.RawPage(path, pdf: true, 1, 72, 1200), new PdOpts
			{
				Rot = 90
			}))
			{
				bool ok2 = sKBitmap2.Width > sKBitmap2.Height;
				result = sKBitmap2.Width;
				string text2 = result.ToString();
				result = sKBitmap2.Height;
				Check(ok2, "turned right: landscape", text2 + "x" + result);
				Check(Red(At(sKBitmap2, 0.97, 0.5)) && Blue(At(sKBitmap2, 0.5, 0.04)), "turned right: the top went to the right, the left went to the top");
			}
			using (SKBitmap b = PrintDesk.Shaped(PrintDesk.RawPage(path, pdf: true, 1, 72, 1200), new PdOpts
			{
				Rot = 180
			}))
			{
				Check(Red(At(b, 0.5, 0.97)) && Blue(At(b, 0.96, 0.5)), "upside down: red at the bottom, blue on the right");
			}
			using (SKBitmap b2 = PrintDesk.Shaped(PrintDesk.RawPage(path, pdf: true, 1, 72, 1200), new PdOpts
			{
				Rot = 270
			}))
			{
				Check(Red(At(b2, 0.03, 0.5)) && Blue(At(b2, 0.5, 0.96)), "turned left: red on the left, blue at the bottom");
			}
			using (SKBitmap sKBitmap3 = PrintDesk.RawPage(path, pdf: true, 1, 72, 1200))
			{
				using SKBitmap sKBitmap4 = PrintDesk.Shaped(PrintDesk.RawPage(path, pdf: true, 1, 72, 1200), new PdOpts
				{
					Crop = new double[4] { 0.5, 0.5, 0.5, 0.5 }
				});
				bool ok3 = Math.Abs(sKBitmap4.Width - sKBitmap3.Width / 2) <= 1 && Math.Abs(sKBitmap4.Height - sKBitmap3.Height / 2) <= 1;
				result = sKBitmap4.Width;
				string text3 = result.ToString();
				result = sKBitmap4.Height;
				Check(ok3, "crop to the bottom-right quarter: half the size", text3 + "x" + result);
				Check(Grey(At(sKBitmap4, 0.1, 0.1)) && Grey(At(sKBitmap4, 0.9, 0.9)) && !Red(At(sKBitmap4, 0.5, 0.02)), "the quarter has no red and no blue in it");
			}
			using (SKBitmap sKBitmap5 = PrintDesk.Shaped(PrintDesk.RawPage(path, pdf: true, 1, 72, 1200), new PdOpts
			{
				Rot = 90,
				Crop = new double[4] { 0.8, 0.0, 0.2, 1.0 }
			}))
			{
				Check(Red(At(sKBitmap5, 0.9, 0.5)) && sKBitmap5.Height > sKBitmap5.Width, "turn first, then crop: the right strip of the turned page holds the red");
			}
			string path2 = Path.Combine(dir, "photo.jpg");
			using (SKBitmap sKBitmap6 = new SKBitmap(1200, 800))
			{
				using (SKCanvas sKCanvas = new SKCanvas(sKBitmap6))
				{
					sKCanvas.Clear(new SKColor(200, 200, 200));
					sKCanvas.DrawRect(0f, 0f, 1200f, 120f, new SKPaint
					{
						Color = new SKColor(224, 16, 16)
					});
				}
				using SKData sKData = sKBitmap6.Encode(SKEncodedImageFormat.Jpeg, 92);
				File.WriteAllBytes(path2, sKData.ToArray());
			}
			using (SKBitmap sKBitmap7 = PrintDesk.RawPage(path2, pdf: false, 1, 300, 600))
			{
				bool ok4 = sKBitmap7.Width == 600 && sKBitmap7.Height == 400;
				result = sKBitmap7.Width;
				string text4 = result.ToString();
				result = sKBitmap7.Height;
				Check(ok4, "a photo is brought down to the size asked", text4 + "x" + result);
			}
			int n;
			if (!PrintDesk.Printers().Contains("Microsoft Print to PDF"))
			{
				Console.WriteLine("SKIP  \"Microsoft Print to PDF\" is not on this PC — the paper checks were not run");
				result = Done();
			}
			else
			{
				(bool, bool, bool) tuple2 = PrintDesk.Can("Microsoft Print to PDF");
				n = 0;
				(PrintDesk.PrintResult, string) tuple3 = Go(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3,
					Opts = new PdOpts
					{
						Colour = "col"
					}
				});
				Check(tuple3.Item1.Ok, "print 3 pages in colour", tuple3.Item1.Error);
				if (tuple3.Item1.Ok)
				{
					Check(PdfPages(tuple3.Item2) == 3 && tuple3.Item1.Sheets == 3, "3 pages came out on 3 sheets", PdfPages(tuple3.Item2) + " / " + tuple3.Item1.Sheets);
					using SKBitmap sKBitmap8 = Shot(tuple3.Item2, 1);
					Check(sKBitmap8.Height > sKBitmap8.Width, "a portrait page stays portrait on the paper", sKBitmap8.Width + "x" + sKBitmap8.Height);
					Check(Red(At(sKBitmap8, 0.5, 0.06)) && Blue(At(sKBitmap8, 0.08, 0.5)), "colour stays colour, the right way up", At(sKBitmap8, 0.5, 0.06).ToString() + " " + At(sKBitmap8, 0.08, 0.5));
				}
				(PrintDesk.PrintResult, string) tuple4 = Go(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3,
					Opts = new PdOpts
					{
						Colour = "bw",
						Range = "2"
					}
				});
				Check(tuple4.Item1.Ok && PdfPages(tuple4.Item2) == 1, "pages \"2\" prints one page", tuple4.Item1.Ok ? ((object)PdfPages(tuple4.Item2)) : tuple4.Item1.Error);
				if (tuple4.Item1.Ok)
				{
					using SKBitmap b3 = Shot(tuple4.Item2, 1);
					Check(Grey(At(b3, 0.5, 0.06)) && Grey(At(b3, 0.08, 0.5)) && At(b3, 0.5, 0.06).Red < 140, "black & white: the red and the blue came out grey", At(b3, 0.5, 0.06).ToString() + " " + At(b3, 0.08, 0.5));
				}
				(PrintDesk.PrintResult, string) tuple5 = Go(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3,
					Opts = new PdOpts
					{
						Copies = 2,
						Range = "1-2"
					}
				});
				Check(tuple5.Item1.Ok && tuple5.Item1.Sheets == 4, "2 pages × 2 copies = 4 sheets", tuple5.Item1.Ok ? ((object)tuple5.Item1.Sheets) : tuple5.Item1.Error);
				if (tuple5.Item1.Ok)
				{
					int num = PdfPages(tuple5.Item2);
					bool ok5 = ((num == 2 || num == 4) ? true : false);
					Check(ok5, "the copies reached the printer (4 pages, or 2 with the driver's own count)", PdfPages(tuple5.Item2));
				}
				(PrintDesk.PrintResult, string) tuple6 = Go(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3,
					Opts = new PdOpts
					{
						Sides = "2"
					}
				});
				if (!tuple2.Item2)
				{
					Check(tuple6.Item1.Ok && tuple6.Item1.Note.Length > 0 && tuple6.Item1.Sheets == 3, "both sides on a one-side printer: printed on 3 sheets and says so", tuple6.Item1.Note + tuple6.Item1.Error);
				}
				else
				{
					Check(tuple6.Item1.Ok && tuple6.Item1.Sheets == 2, "both sides: 3 pages on 2 sheets", tuple6.Item1.Sheets);
				}
				(PrintDesk.PrintResult, string) tuple7 = Go(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3,
					Opts = new PdOpts
					{
						Colour = "col",
						Rot = 90,
						Range = "1"
					}
				});
				Check(tuple7.Item1.Ok, "print a turned page", tuple7.Item1.Error);
				if (tuple7.Item1.Ok)
				{
					using SKBitmap sKBitmap9 = Shot(tuple7.Item2, 1);
					Check(sKBitmap9.Width > sKBitmap9.Height && Red(At(sKBitmap9, 0.93, 0.5)), "a turned page prints landscape with its top on the right", sKBitmap9.Width + "x" + sKBitmap9.Height + " " + At(sKBitmap9, 0.93, 0.5));
				}
				(PrintDesk.PrintResult, string) tuple8 = Go(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3,
					Opts = new PdOpts
					{
						Colour = "col",
						Crop = new double[4] { 0.5, 0.5, 0.5, 0.5 },
						Range = "1"
					}
				});
				if (tuple8.Item1.Ok)
				{
					using SKBitmap b4 = Shot(tuple8.Item2, 1);
					Check(Grey(At(b4, 0.5, 0.1)) && Grey(At(b4, 0.12, 0.5)) && Grey(At(b4, 0.5, 0.5)), "a cropped page: only the part kept is on the paper, made big", At(b4, 0.5, 0.1).ToString() + " " + At(b4, 0.12, 0.5));
				}
				else
				{
					Check(ok: false, "print a cropped page", tuple8.Item1.Error);
				}
				string path3 = Doc(dir, "small.pdf", 1, 100.0, 150.0);
				(PrintDesk.PrintResult, string) tuple9 = Go(path3, new PdFile
				{
					Kind = "pdf",
					Pages = 1,
					Opts = new PdOpts
					{
						Colour = "col",
						Fit = "real"
					}
				});
				if (tuple9.Item1.Ok)
				{
					using SKBitmap b5 = Shot(tuple9.Item2, 1);
					Check(White(At(b5, 0.15, 0.5)) && White(At(b5, 0.85, 0.5)) && Grey(At(b5, 0.5, 0.5)) && Blue(At(b5, 0.3, 0.5)), "100%: a 100 mm page is 100 mm on the A4, white around it", At(b5, 0.15, 0.5).ToString() + " " + At(b5, 0.3, 0.5));
				}
				else
				{
					Check(ok: false, "print at 100%", tuple9.Item1.Error);
				}
				(PrintDesk.PrintResult, string) tuple10 = Go(path3, new PdFile
				{
					Kind = "pdf",
					Pages = 1,
					Opts = new PdOpts
					{
						Colour = "col",
						Fit = "fit"
					}
				});
				if (tuple10.Item1.Ok)
				{
					using SKBitmap b6 = Shot(tuple10.Item2, 1);
					Check(Blue(At(b6, 0.12, 0.5)) && Grey(At(b6, 0.5, 0.5)), "fit: the small page grows to the sheet", At(b6, 0.12, 0.5));
				}
				else
				{
					Check(ok: false, "print on fit", tuple10.Item1.Error);
				}
				(PrintDesk.PrintResult, string) tuple11 = Go(path2, new PdFile
				{
					Kind = "jpg",
					Pages = 1,
					Opts = new PdOpts
					{
						Colour = "col"
					}
				});
				if (tuple11.Item1.Ok)
				{
					using SKBitmap sKBitmap10 = Shot(tuple11.Item2, 1);
					Check(sKBitmap10.Width > sKBitmap10.Height && Red(At(sKBitmap10, 0.5, 0.1)), "a wide photo prints on a landscape sheet", sKBitmap10.Width + "x" + sKBitmap10.Height);
				}
				else
				{
					Check(ok: false, "print a photo", tuple11.Item1.Error);
				}
				PrintDesk.PrintResult printResult = PrintDesk.Print(path, new PdFile
				{
					Kind = "pdf",
					Pages = 3
				}, "zz no such printer", "A4", "x", null, CancellationToken.None);
				Check(!printResult.Ok && printResult.Error.Contains("not available"), "a printer that is gone: says so, prints nothing", printResult.Error);
				using (CancellationTokenSource cancellationTokenSource = new CancellationTokenSource())
				{
					cancellationTokenSource.Cancel();
					string toFile = Path.Combine(dir, "stopped.pdf");
					PrintDesk.PrintResult printResult2 = PrintDesk.Print(path, new PdFile
					{
						Kind = "pdf",
						Pages = 3
					}, "Microsoft Print to PDF", "A4", "x", null, cancellationTokenSource.Token, toFile);
					Check(!printResult2.Ok && printResult2.Error.StartsWith("Stopped"), "Stop: the job ends and says so", printResult2.Error);
				}
				result = Done();
			}
			(PrintDesk.PrintResult R, string Out) Go(string path5, PdFile f)
			{
				string path4 = dir;
				int num2 = ++n;
				string text5 = Path.Combine(path4, "out" + num2 + ".pdf");
				PrintDesk.PrintResult item = PrintDesk.Print(path5, f, "Microsoft Print to PDF", "A4", "PrintJi self-test", null, CancellationToken.None, text5);
				for (int i = 0; i < 100; i++)
				{
					if (File.Exists(text5) && new FileInfo(text5).Length != 0L)
					{
						break;
					}
					Thread.Sleep(100);
				}
				for (int j = 0; j < 50; j++)
				{
					try
					{
						using (File.Open(text5, FileMode.Open, FileAccess.Read, FileShare.None))
						{
						}
					}
					catch
					{
						Thread.Sleep(100);
						continue;
					}
					break;
				}
				return (R: item, Out: text5);
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  the self-test itself broke: " + ex);
			result = 1;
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
		return result;
		static SKBitmap Shot(string pdf, int page1)
		{
			return PrintDesk.RawPage(pdf, pdf: true, page1, 50, 1200);
		}
	}

	public static int Live(string outDir)
	{
		try
		{
			Directory.CreateDirectory(outDir);
			var (pdShop, detail) = PrintDesk.ShopAsync().GetAwaiter().GetResult();
			Check(pdShop != null, "the desk answers for this licence", detail);
			if (pdShop == null)
			{
				return Done();
			}
			Console.WriteLine("      desk " + pdShop.Code + " · " + pdShop.Name + " · on=" + pdShop.IsOn + " · keep " + pdShop.KeepMin + " min");
			(PdShop? Shop, List<PdJob>? Jobs, string Error) result = PrintDesk.ListAsync().GetAwaiter().GetResult();
			List<PdJob> item = result.Jobs;
			string item2 = result.Error;
			Check(item != null, "the list comes", item2);
			PdJob pdJob = item?.FirstOrDefault((PdJob x) => x.Status == "waiting" && x.Name.StartsWith("zz-claude", StringComparison.OrdinalIgnoreCase));
			Check(pdJob != null, "the test customer's job is waiting in the list", (item == null) ? "" : string.Join(", ", item.Select((PdJob x) => x.Token + ":" + x.Name + ":" + x.Status)));
			if (pdJob == null)
			{
				return Done();
			}
			Console.WriteLine("      token " + pdJob.Token + " · " + pdJob.Name + " · " + pdJob.Mobile + " · note \"" + pdJob.Note + "\" · " + pdJob.Files.Count + " files");
			string result2 = PrintDesk.TakeAsync(pdJob.Id).GetAwaiter().GetResult();
			Check(result2.Length == 0, "take: the job is this PC's now", result2);
			string result3 = PrintDesk.TakeAsync(pdJob.Id).GetAwaiter().GetResult();
			Console.WriteLine("      a second take says: \"" + result3 + "\"");
			int num = 0;
			foreach (PdFile file in pdJob.Files)
			{
				Console.WriteLine("      file " + file.Name + " · " + file.Kind + " · " + file.Pages + " pages · copies " + file.Opts.Copies + " sides " + file.Opts.Sides + " " + file.Opts.Colour + " rot " + file.Opts.Rot + " crop " + ((file.Opts.Crop == null) ? "-" : string.Join("/", file.Opts.Crop)) + " range \"" + file.Opts.Range + "\"");
				var (text, detail2) = PrintDesk.LocalAsync(pdJob, file).GetAwaiter().GetResult();
				Check(text != null && new FileInfo(text).Length == file.Bytes, "fetched " + file.Name + " whole", detail2);
				if (text == null)
				{
					continue;
				}
				using (SKBitmap bitmap = PrintDesk.Shaped(PrintDesk.RawPage(text, file.IsPdf, 1, 110, 1100), file.Opts))
				{
					using SKImage sKImage = SKImage.FromBitmap(bitmap);
					using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 90);
					File.WriteAllBytes(Path.Combine(outDir, "preview" + ++num + ".png"), sKData.ToArray());
				}
				string text2 = Path.Combine(outDir, "printed" + num + ".pdf");
				PrintDesk.PrintResult printResult = PrintDesk.Print(text, file, "Microsoft Print to PDF", "A4", "PrintJi token " + pdJob.Token, null, CancellationToken.None, text2);
				for (int num2 = 0; num2 < 100; num2++)
				{
					if (File.Exists(text2) && new FileInfo(text2).Length != 0L)
					{
						break;
					}
					Thread.Sleep(100);
				}
				for (int num3 = 0; num3 < 50; num3++)
				{
					try
					{
						using (File.Open(text2, FileMode.Open, FileAccess.Read, FileShare.None))
						{
						}
					}
					catch
					{
						Thread.Sleep(100);
						continue;
					}
					break;
				}
				Check(printResult.Ok && PdfPages(text2) == PrintDesk.Count(file).Pages, "printed " + file.Name + ": " + PrintDesk.Count(file).Pages + " pages", printResult.Error + " " + (printResult.Ok ? PdfPages(text2) : 0));
			}
			string result4 = PrintDesk.DoneAsync(pdJob.Id).GetAwaiter().GetResult();
			Check(result4.Length == 0, "done: the customer's phone is told", result4);
			PrintDesk.Forget(pdJob.Id);
			return Done();
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  " + ex);
			return 1;
		}
	}

	private static int Done()
	{
		Console.WriteLine((_fails == 0) ? "PRINT DESK SELF-TEST: ALL PASS" : ("PRINT DESK SELF-TEST: " + _fails + " FAILED"));
		return (_fails != 0) ? 1 : 0;
	}
}
