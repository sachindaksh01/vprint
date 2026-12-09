using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

internal static class PdfRepairSelfTest
{
	public static int Run()
	{
		int fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "repair_test_" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "brochure.pdf");
			File.WriteAllBytes(text2, BrokenPdf(4));
			Check(VdpEngine.PythonExe() != null, "the engine's Python is here (it repairs the file)");
			int num = 0;
			try
			{
				using XPdfForm xPdfForm = XPdfForm.FromFile(text2);
				num = xPdfForm.PageCount;
			}
			catch (Exception ex)
			{
				Check(ok: false, "opens", ex.Message);
			}
			Check(num == 4, "PdfSharp opens the damaged file, 4 pages (the window shows it)", num);
			ImpositionSettings s = new ImpositionSettings
			{
				LayoutMode = LayoutMode.SaddleStitch,
				BookletUp = 2
			};
			string outputPath = Path.Combine(text, "plain_out.pdf");
			Exception ex2 = null;
			try
			{
				using XPdfForm xPdfForm2 = XPdfForm.FromFile(text2);
				ImpositionEngine.Impose(xPdfForm2, xPdfForm2.PageCount, outputPath, s, CancellationToken.None);
			}
			catch (Exception ex3)
			{
				ex2 = ex3;
			}
			Check(ex2 != null && CtxOps.IsStructureError(ex2), "the booklet export trips on it as at the shop (a structure error)", ex2?.GetType().Name + ": " + ex2?.Message);
			string outPdf = Path.Combine(text, "booklet_out.pdf");
			int num2 = -1;
			string value = "";
			try
			{
				num2 = CtxOps.WithRepairedRetry(text2, "booklet", (string from) =>
				{
					using XPdfForm xPdfForm3 = XPdfForm.FromFile(from);
					return ImpositionEngine.Impose(xPdfForm3, xPdfForm3.PageCount, outPdf, s, CancellationToken.None);
				});
			}
			catch (Exception ex4)
			{
				value = ex4.Message;
			}
			int num3 = 0;
			try
			{
				using PdfDocument pdfDocument = PdfReader.Open(outPdf, PdfDocumentOpenMode.Import);
				num3 = pdfDocument.PageCount;
			}
			catch
			{
			}
			Check(num2 > 0 && num3 > 0, "with the retry the booklet is written from the repaired copy", $"sheets {num2}, pages in file {num3} {value}");
			Check(!CtxOps.IsStructureError(new IOException("The process cannot access the file because it is being used by another process.")), "a file in use is not a damaged PDF");
			Check(!CtxOps.IsStructureError(new OperationCanceledException()), "a cancel is not a damaged PDF");
			Check(!CtxOps.IsStructureError(new FileNotFoundException("gone")), "a missing file is not a damaged PDF");
			int runs = 0;
			try
			{
				CtxOps.WithRepairedRetry(text2, "booklet", (Func<string, int>)((string _) =>
				{
					runs++;
					throw new IOException("being used by another process");
				}), default(CancellationToken));
			}
			catch (IOException)
			{
			}
			Check(runs == 1, "a file in use is not exported a second time", runs);
			string text3 = "";
			try
			{
				CtxOps.WithRepairedRetry(text2, "booklet", (Func<string, int>)((string _) =>
				{
					throw new KeyNotFoundException("The given key '1282 0' was not present in the dictionary.");
				}), default(CancellationToken));
			}
			catch (Exception ex6)
			{
				text3 = ex6.Message;
			}
			Check(text3.Contains("brochure.pdf") && text3.Contains("Save the PDF again"), "when even the copy fails, the customer reads what to do", text3);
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
		Console.WriteLine((fails == 0) ? "ALL PASS" : (fails + " FAILED"));
		return (fails != 0) ? 1 : 0;
		void Check(bool ok, string what, object? d = null)
		{
			Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || d == null) ? "" : ("   [" + d?.ToString() + "]")));
			if (!ok)
			{
				fails++;
			}
		}
	}

	private static byte[] BrokenPdf(int n)
	{
		List<string> list = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler;
		for (int i = 0; i < n; i++)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
			handler.AppendFormatted(4 + i * 2);
			handler.AppendLiteral(" 0 R ");
			stringBuilder3.Append(ref handler);
		}
		list.Add("<< /Type /Catalog /Pages 2 0 R >>");
		list.Add($"<< /Type /Pages /Kids [{stringBuilder}] /Count {n} >>");
		list.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
		for (int j = 0; j < n; j++)
		{
			list.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 420 595] /Resources << /Font << /F1 3 0 R >> /XObject << /X1 1282 0 R >> >> /Contents {5 + j * 2} 0 R >>");
			string text = $"BT /F1 48 Tf 150 300 Td (Page {j + 1}) Tj ET";
			list.Add($"<< /Length {text.Length} >>\nstream\n{text}\nendstream");
		}
		StringBuilder stringBuilder4 = new StringBuilder("%PDF-1.4\n");
		List<int> list2 = new List<int>();
		for (int k = 0; k < list.Count; k++)
		{
			list2.Add(Encoding.ASCII.GetByteCount(stringBuilder4.ToString()));
			stringBuilder2 = stringBuilder4;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(15, 2, stringBuilder2);
			handler.AppendFormatted(k + 1);
			handler.AppendLiteral(" 0 obj\n");
			handler.AppendFormatted(list[k]);
			handler.AppendLiteral("\nendobj\n");
			stringBuilder5.Append(ref handler);
		}
		int byteCount = Encoding.ASCII.GetByteCount(stringBuilder4.ToString());
		stringBuilder2 = stringBuilder4;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(28, 1, stringBuilder2);
		handler.AppendLiteral("xref\n0 ");
		handler.AppendFormatted(list.Count + 1);
		handler.AppendLiteral("\n0000000000 65535 f \n");
		stringBuilder6.Append(ref handler);
		foreach (int item in list2)
		{
			stringBuilder2 = stringBuilder4;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
			handler.AppendFormatted(item, "D10");
			handler.AppendLiteral(" 00000 n \n");
			stringBuilder7.Append(ref handler);
		}
		stringBuilder2 = stringBuilder4;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(50, 2, stringBuilder2);
		handler.AppendLiteral("trailer\n<< /Size ");
		handler.AppendFormatted(list.Count + 1);
		handler.AppendLiteral(" /Root 1 0 R >>\nstartxref\n");
		handler.AppendFormatted(byteCount);
		handler.AppendLiteral("\n%%EOF\n");
		stringBuilder8.Append(ref handler);
		return Encoding.ASCII.GetBytes(stringBuilder4.ToString());
	}
}
