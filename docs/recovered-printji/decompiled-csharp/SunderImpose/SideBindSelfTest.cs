using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace SunderImpose;

internal static class SideBindSelfTest
{
	private sealed class Shot : IDisposable
	{
		public SKBitmap Bmp;

		public double WMm;

		public double HMm;

		public SKColor At(double xMm, double yMm)
		{
			return Bmp.GetPixel(Math.Clamp((int)(xMm / WMm * (double)Bmp.Width), 0, Bmp.Width - 1), Math.Clamp((int)(yMm / HMm * (double)Bmp.Height), 0, Bmp.Height - 1));
		}

		public void Dispose()
		{
			Bmp.Dispose();
		}
	}

	private static int _fails;

	private const double PW = 100.0;

	private const double PH = 150.0;

	private static void Check(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_fails++;
		}
	}

	private static string Book(string dir, string name, int pages, bool lying = false)
	{
		string text = Path.Combine(dir, name);
		using PdfDocument pdfDocument = new PdfDocument();
		for (int i = 0; i < pages; i++)
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(100.0);
			pdfPage.Height = XUnit.FromMillimeter(150.0);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			double num = 2.834645669291339;
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(200, 200, 200)), 0.0, 0.0, 100.0 * num, 150.0 * num);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(224, 16, 16)), 0.0, 0.0, 20.0 * num, 150.0 * num);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(16, 48, 224)), 80.0 * num, 0.0, 20.0 * num, 150.0 * num);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(16, 176, 48)), 20.0 * num, 0.0, 60.0 * num, 12.0 * num);
			xGraphics.DrawRectangle(XBrushes.Black, 30.0 * num, 30.0 * num, 10.0 * num, 10.0 * num);
		}
		pdfDocument.Save(text);
		return text;
	}

	private static Shot Page(string pdf, int page)
	{
		byte[] pdfAsByteArray = File.ReadAllBytes(pdf);
		SizeF pageSize = Conversion.GetPageSize(pdfAsByteArray, page);
		SKBitmap bmp = Conversion.ToImage(pdfAsByteArray, page, null, new RenderOptions(100));
		return new Shot
		{
			Bmp = bmp,
			WMm = (double)pageSize.Width / 72.0 * 25.4,
			HMm = (double)pageSize.Height / 72.0 * 25.4
		};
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

	private static bool Green(SKColor c)
	{
		if (c.Green > 130 && c.Red < 90)
		{
			return c.Blue < 110;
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

	private static bool Black(SKColor c)
	{
		if (c.Red < 70 && c.Green < 70)
		{
			return c.Blue < 70;
		}
		return false;
	}

	private static bool Near(double a, double b, double tol = 0.3)
	{
		return Math.Abs(a - b) <= tol;
	}

	public static int Run()
	{
		_fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-sidebind-selftest-" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Book(text, "book.pdf", 5);
			List<BorderFit.Item> list = BorderFit.Expand(new string[1] { text2 });
			Check(list.Count == 5, "a 5-page book is five pages to bind", list.Count);
			SideBindSettings one = new SideBindSettings
			{
				Duplex = false,
				Edge = "left",
				StripMm = 10.0
			};
			SideBindSettings s = new SideBindSettings
			{
				Duplex = true,
				Edge = "left",
				StripMm = 10.0
			};
			Check(Enumerable.Range(0, 6).All((int i) => SideBind.EdgeOf(one, i) == "left"), "one-sided: every page binds on the left");
			Check(SideBind.EdgeOf(s, 0) == "left" && SideBind.EdgeOf(s, 1) == "right" && SideBind.EdgeOf(s, 2) == "left" && SideBind.EdgeOf(s, 3) == "right", "two-sided: fronts on the left, backs on the right, turn about");
			SideBindSettings s2 = new SideBindSettings
			{
				Duplex = true,
				Edge = "top",
				StripMm = 8.0
			};
			Check(SideBind.EdgeOf(s2, 0) == "top" && SideBind.EdgeOf(s2, 1) == "top", "a pad bound along the top: backs stay on the top (the sheet turns side to side)");
			Check(SideBind.EdgeOf(new SideBindSettings
			{
				Duplex = true,
				Edge = "right"
			}, 1) == "left", "bound on the right: backs on the left");
			string text3 = Path.Combine(text, "one.pdf");
			SideBind.Export(list, one, text3);
			using (Shot shot = Page(text3, 0))
			{
				using Shot shot2 = Page(text3, 1);
				Check(Near(shot.WMm, 110.0) && Near(shot.HMm, 150.0) && Near(shot2.WMm, 110.0), "one-sided: every page is 10 mm wider, no taller", $"{shot.WMm:0.##} x {shot.HMm:0.##}");
				Check(Red(shot.At(3.0, 75.0)) && Red(shot.At(8.0, 140.0)) && Red(shot2.At(3.0, 75.0)), "…the strip carries the left edge's own colour (red)", shot.At(3.0, 75.0));
				Check(Black(shot.At(45.0, 35.0)) && !Black(shot.At(35.0, 35.0)) && Black(shot2.At(45.0, 35.0)), "…and the design sits 10 mm in from the new edge, nothing lost", shot.At(45.0, 35.0));
				Check(Blue(shot.At(107.0, 75.0)), "…the far edge is still the page's own right edge (blue)");
			}
			Check(PageCount(text3) == 5, "…five pages out", PageCount(text3));
			string text4 = Path.Combine(text, "two.pdf");
			SideBind.Export(list, s, text4);
			using (Shot shot3 = Page(text4, 0))
			{
				using Shot shot4 = Page(text4, 1);
				using Shot shot5 = Page(text4, 2);
				Check(Near(shot4.WMm, 110.0) && Near(shot4.HMm, 150.0), "two-sided: a back is 10 mm wider too", $"{shot4.WMm:0.##}");
				Check(Red(shot3.At(3.0, 75.0)) && Black(shot3.At(45.0, 35.0)), "…a front: strip on the left, design moved in by it");
				Check(Blue(shot4.At(107.0, 75.0)) && Blue(shot4.At(102.0, 140.0)), "…a back: strip on the RIGHT, in the right edge's colour (blue)", shot4.At(107.0, 75.0));
				Check(Black(shot4.At(35.0, 35.0)) && Red(shot4.At(3.0, 75.0)), "…and the back's design has not moved: its own left edge is still at the left");
				Check(Red(shot5.At(3.0, 75.0)) && Black(shot5.At(45.0, 35.0)), "…page 3 is a front again");
			}
			string text5 = Path.Combine(text, "white.pdf");
			SideBind.Export(list.Take(2).ToList(), new SideBindSettings
			{
				Duplex = true,
				Edge = "left",
				StripMm = 12.0,
				Fill = "white"
			}, text5);
			using (Shot shot6 = Page(text5, 0))
			{
				using Shot shot7 = Page(text5, 1);
				Check(White(shot6.At(4.0, 75.0)) && Red(shot6.At(16.0, 75.0)) && White(shot7.At(108.0, 75.0)) && Blue(shot7.At(96.0, 75.0)), "a white strip: white on the binding side, the design untouched beside it");
			}
			string text6 = Path.Combine(text, "colour.pdf");
			SideBind.Export(list.Take(1).ToList(), new SideBindSettings
			{
				Edge = "left",
				StripMm = 10.0,
				Fill = "colour",
				Color = "#10B030"
			}, text6);
			using (Shot shot8 = Page(text6, 0))
			{
				Check(Green(shot8.At(4.0, 75.0)), "one colour: the strip is the colour named", shot8.At(4.0, 75.0));
			}
			string text7 = Path.Combine(text, "mirror.pdf");
			SideBind.Export(list.Take(1).ToList(), new SideBindSettings
			{
				Edge = "left",
				StripMm = 30.0,
				Fill = "mirror"
			}, text7);
			using (Shot shot9 = Page(text7, 0))
			{
				Check(Red(shot9.At(28.0, 75.0)) && Red(shot9.At(12.0, 75.0)) && !Red(shot9.At(4.0, 75.0)), "mirror: the design reflected into the strip (red 20 mm, then what lay beside it)", shot9.At(4.0, 75.0));
			}
			string text8 = Path.Combine(text, "top.pdf");
			SideBind.Export(list.Take(2).ToList(), s2, text8);
			using (Shot shot10 = Page(text8, 0))
			{
				using Shot shot11 = Page(text8, 1);
				Check(Near(shot10.WMm, 100.0) && Near(shot10.HMm, 158.0) && Near(shot11.HMm, 158.0), "top binding: 8 mm taller, no wider", $"{shot10.WMm:0.##} x {shot10.HMm:0.##}");
				Check(Green(shot10.At(50.0, 3.0)) && Green(shot11.At(50.0, 3.0)) && Black(shot10.At(35.0, 43.0)), "…the strip is along the top in the top edge's colour, on fronts and backs");
			}
			SideBindSettings s3 = new SideBindSettings
			{
				Duplex = true,
				Edge = "left",
				StripMm = 12.0,
				Fill = "white",
				PinMarks = true,
				Pins = 2,
				PinInsetMm = 5.0
			};
			string text9 = Path.Combine(text, "pins.pdf");
			SideBind.Export(list.Take(2).ToList(), s3, text9);
			using (Shot s4 = Page(text9, 0))
			{
				using Shot s5 = Page(text9, 1);
				Check(Dark(s4, 5.0, 37.5) && Dark(s4, 5.0, 112.5) && !Dark(s4, 5.0, 75.0), "two pins on a front: 5 mm in from the left, a quarter in from each end");
				Check(Dark(s5, 107.0, 37.5) && Dark(s5, 107.0, 112.5) && !Dark(s5, 5.0, 37.5), "…and on a back: 5 mm in from the RIGHT, so they meet through the leaf");
			}
			List<(double, double, double, double)> list2 = SideBind.PinLines(new SideBindSettings
			{
				Pins = 3,
				PinInsetMm = 4.0
			}, "left", 300.0, 640.0, 20.0);
			Check(list2.Count == 3 && Near((list2[0].Item2 + list2[0].Item4) / 2.0, 120.0, 0.01) && Near((list2[1].Item2 + list2[1].Item4) / 2.0, 320.0, 0.01), "three pins: a sixth, a half and five sixths down the page");
			string text10 = Path.Combine(text, "nopins.pdf");
			SideBind.Export(list.Take(1).ToList(), new SideBindSettings
			{
				Edge = "left",
				StripMm = 12.0,
				Fill = "white"
			}, text10);
			using (Shot shot12 = Page(text10, 0))
			{
				Check(White(shot12.At(5.0, 37.5)), "no pin marks unless asked for");
			}
			string text11 = Path.Combine(text, "lying.pdf");
			using (PdfDocument pdfDocument = PdfReader.Open(text2, PdfDocumentOpenMode.Modify))
			{
				pdfDocument.Pages[0].Rotate = 90;
				pdfDocument.Save(text11);
			}
			List<BorderFit.Item> list3 = BorderFit.Expand(new string[1] { text11 });
			(double, double, string, double, double) tuple = SideBind.Plan(list3[0], one, 0);
			Check(Near(tuple.Item1, 160.0) && Near(tuple.Item2, 100.0), "a page stored with /Rotate 90 is bound as it shows (150 wide + 10, 100 high)", $"{tuple.Item1:0.#} x {tuple.Item2:0.#}");
			string text12 = Path.Combine(text, "lying_out.pdf");
			SideBind.Export(list3.Take(1).ToList(), one, text12);
			using (Shot shot13 = Page(text12, 0))
			{
				Check(Near(shot13.WMm, 160.0) && Near(shot13.HMm, 100.0), "…and comes out that size", $"{shot13.WMm:0.#} x {shot13.HMm:0.#}");
			}
			string text13 = Path.Combine(text, "zero.pdf");
			SideBind.Export(list.Take(1).ToList(), new SideBindSettings
			{
				Edge = "left",
				StripMm = 0.0
			}, text13);
			using (Shot shot14 = Page(text13, 0))
			{
				Check(Near(shot14.WMm, 100.0) && Red(shot14.At(3.0, 75.0)) && Black(shot14.At(35.0, 35.0)), "a strip of 0 leaves the page as it was");
			}
			string text14 = SideBind.Describe(list, s);
			Check(text14.Contains("5 pages") && text14.Contains("3 leaves") && text14.Contains("100 × 150 mm → 110 × 150 mm") && text14.Contains("fronts on the left, backs on the right"), "the readout says what will be made", text14);
			Check(SideBind.Describe(list, one).Contains("5 leaves") && SideBind.Describe(list, one).Contains("every page on the left"), "…one-sided: every page a leaf, all on the left");
			Check(!Directory.GetFiles(text, "*.part").Any(), "nothing half-written is left beside the files");
			using (PdfDocument pdfDocument2 = PdfReader.Open(text4, PdfDocumentOpenMode.Import))
			{
				Check(pdfDocument2.PageCount == 5 && Near(pdfDocument2.Pages[1].Width.Point / 72.0 * 25.4, 110.0), "the finished file opens for imposition at its new size", pdfDocument2.Pages[1].Width.Point);
			}
			using XPdfForm form = XPdfForm.FromFile(text4);
			ImpositionSettings s6 = new ImpositionSettings
			{
				SheetWidthMm = 240.0,
				SheetHeightMm = 170.0,
				Rows = 1,
				Columns = 2,
				GapMm = 4.0,
				MarginMm = 5.0,
				Duplex = true
			};
			List<PlacedPage> item = ImpositionEngine.Layout(form, 5, s6, 0).Pages;
			Check(item.Count == 2 && Near(item[0].WidthPt / 72.0 * 25.4, 110.0, 0.05) && item[0].XPt + item[0].WidthPt <= item[1].XPt + 0.01, "…and lays out two up at 110 mm each", item.Count);
		}
		catch (Exception ex)
		{
			Check(ok: false, "the test ran to its end", ex.GetType().Name + ": " + ex.Message);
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
		Console.WriteLine((_fails == 0) ? "SIDE BINDING SELFTEST PASS" : (_fails + " SIDE BINDING CHECK(S) FAILED"));
		return (_fails != 0) ? 1 : 0;
		static bool Dark(Shot shot15, double x, double y)
		{
			for (double num = -0.6; num <= 0.6; num += 0.2)
			{
				if (shot15.At(x + num, y).Red < 150)
				{
					return true;
				}
			}
			return false;
		}
	}

	private static int PageCount(string pdf)
	{
		using PdfDocument pdfDocument = PdfReader.Open(pdf, PdfDocumentOpenMode.Import);
		return pdfDocument.PageCount;
	}
}
