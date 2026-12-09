using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using PdfSharp.Pdf;

namespace SunderImpose;

internal static class OutputFileSelfTest
{
	public static int Run()
	{
		int fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "output_test_" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			string path = Path.Combine(text, "Sharma cards_SunderImposed.pdf");
			File.WriteAllText(path, "%PDF-1.4 old export");
			Check(!OutputFile.IsLocked(path), "a file nobody holds is not locked");
			Check(!OutputFile.IsLocked(Path.Combine(text, "missing.pdf")), "a file that is not there is not locked");
			using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				Check(OutputFile.IsLocked(path), "a PDF open in a viewer is seen as locked");
				Check(Path.GetFileName(OutputFile.NextFree(path)) == "Sharma cards_SunderImposed (2).pdf", "the next name is “… (2).pdf”", OutputFile.NextFree(path));
				Check(Path.GetFileName(OutputFile.ResolveQuietly(path)) == "Sharma cards_SunderImposed (2).pdf", "with nobody to ask, the free name is taken");
				Exception ex = null;
				try
				{
					PdfDocument pdfDocument = new PdfDocument();
					pdfDocument.AddPage();
					pdfDocument.Save(path);
				}
				catch (Exception ex2)
				{
					ex = ex2;
				}
				Check(ex != null && OutputFile.InUse(ex), "PdfSharp's error over an open file is recognised", ex?.GetType().Name + ": " + ex?.Message);
				Check(ex != null && OutputFile.Explain(ex, "Export error: ").StartsWith("That file is open in another program"), "and explained in plain words", (ex == null) ? "" : OutputFile.Explain(ex, "Export error: "));
			}
			Check(!OutputFile.IsLocked(path), "closed in the viewer, it can be replaced again");
			File.WriteAllText(Path.Combine(text, "Sharma cards_SunderImposed (2).pdf"), "x");
			Check(Path.GetFileName(OutputFile.NextFree(path)) == "Sharma cards_SunderImposed (3).pdf", "an existing (2) moves on to (3)");
			Check(Path.GetFileName(OutputFile.NextFree(Path.Combine(text, "Sharma cards_SunderImposed (2).pdf"))) == "Sharma cards_SunderImposed (3).pdf", "“… (2).pdf” becomes “… (3).pdf”, never “… (2) (2).pdf”");
			string path2 = Path.Combine(text, "tuck_dieline.pdf");
			File.WriteAllText(path2, "x");
			File.WriteAllText(Path.Combine(text, "tuck_dieline (2).svg"), "x");
			Check(Path.GetFileName(OutputFile.NextFree(path2, ".svg", ".dxf")) == "tuck_dieline (3).pdf", "a dieline skips a name whose SVG is taken");
			using (new FileStream(Path.ChangeExtension(path2, ".dxf").Replace(".dxf", ".dxf"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
			{
				Check(OutputFile.AnyLocked(path2, ".svg", ".dxf"), "a dieline whose DXF is open counts as locked");
			}
			string text2 = Path.Combine(text, "cards_final.cdr");
			File.WriteAllText(text2, "corel job");
			Check(!FileInUse.IsOpen(text2), "link check: a closed file is not open");
			using (new FileStream(text2, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				Check(!FileInUse.IsOpen(text2), "…a file only this app itself holds does not count (the imposer may have it loaded)");
			}
			using (Process process = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"$f=[System.IO.File]::Open('" + text2.Replace("'", "''") + "','Open','ReadWrite','Read'); Write-Output held; Start-Sleep -Seconds 40\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true
			}))
			{
				try
				{
					string text3 = process?.StandardOutput.ReadLine();
					Check(text3 == "held" && FileInUse.IsOpen(text2), "…a file another program has open IS open", text3);
					string text4 = FileInUse.Holder(text2);
					Check(text4.Contains("PowerShell", StringComparison.OrdinalIgnoreCase), "…and the program that holds it is named", text4);
					(string, string, string, string) tuple = FileInUse.Words(new (string, string)[1] { ("cards_final.cdr", "CorelDRAW 2024") }, again: false, hindi: false);
					Check(tuple.Item1 == "Close the file first" && tuple.Item2.Contains("“cards_final.cdr” is open in CorelDRAW 2024 on this PC") && tuple.Item3 == "I have closed it" && tuple.Item4 == "Cancel", "…the popup names the file and the program and asks to close it", tuple.Item2);
					(string, string, string, string) tuple2 = FileInUse.Words(new (string, string)[2]
					{
						("a.cdr", "CorelDRAW 2024"),
						("b.pdf", "")
					}, again: true, hindi: false);
					Check(tuple2.Item1 == "The files are still open" && tuple2.Item2.Contains("a.cdr  —  CorelDRAW 2024") && tuple2.Item2.Contains("b.pdf") && tuple2.Item2.Contains("Send the file") && tuple2.Item3 == "Check again", "…looked at again and still open: it says so, and offers the way out (send the file itself)", tuple2.Item2);
					(string, string, string, string) tuple3 = FileInUse.Words(new (string, string)[1] { ("cards_final.cdr", "CorelDRAW 2024") }, again: false, hindi: true);
					Check(tuple3.Item1 == "पहल\u0947 फ\u093c\u093eइल ब\u0902द कर\u0947\u0902" && tuple3.Item2.Contains("CorelDRAW 2024") && tuple3.Item3 == "ब\u0902द कर द\u0940", "…in Hindi too");
				}
				finally
				{
					try
					{
						process?.Kill(entireProcessTree: true);
						process?.WaitForExit(5000);
					}
					catch
					{
					}
				}
			}
			string text5 = "\\\\localhost\\" + text2[0] + "$" + text2.Substring(2);
			if (File.Exists(text5))
			{
				using Process process2 = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"$f=[System.IO.File]::Open('" + text5.Replace("'", "''") + "','Open','ReadWrite','Read'); Write-Output held; Start-Sleep -Seconds 40\"")
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true
				});
				try
				{
					string text6 = process2?.StandardOutput.ReadLine();
					Check(text6 == "held" && FileInUse.IsOpen(text5) && FileInUse.IsOpen(text2), "…opened through the network path: open, whichever way the file is named", text6);
					Check(FileInUse.Holder(text5).Contains("PowerShell", StringComparison.OrdinalIgnoreCase), "…and the program is named from the network path", FileInUse.Holder(text5));
					Check(!FileInUse.Holder(text2).Contains("System", StringComparison.OrdinalIgnoreCase), "…Windows' own file server is never named as the program", FileInUse.Holder(text2));
				}
				finally
				{
					try
					{
						process2?.Kill(entireProcessTree: true);
						process2?.WaitForExit(5000);
					}
					catch
					{
					}
				}
			}
			else
			{
				Console.WriteLine("SKIP  no admin share on this PC — the network-path probe is not tested here");
			}
			bool flag = false;
			for (int i = 0; i < 20; i++)
			{
				if (flag)
				{
					break;
				}
				flag = !FileInUse.IsOpen(text2);
				if (!flag)
				{
					Thread.Sleep(150);
				}
			}
			Check(flag, "…once that program lets go, the file is closed again");
			Check(FileInUse.ConfirmClosed(null, new string[2]
			{
				text2,
				Path.Combine(text, "gone.cdr")
			}), "…and the link may go: nothing to ask");
			Check(OutputFile.Explain("PermissionError: [Errno 13] Permission denied: 'x.pdf'", "VDP failed: ").StartsWith("That file is open"), "an engine's permission error is explained too");
			Check(OutputFile.Explain(new InvalidOperationException("bad page"), "Export error: ") == "Export error: bad page", "other errors keep their own words");
		}
		catch (Exception ex3)
		{
			Check(ok: false, "self-test crashed", ex3.ToString());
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
		Console.WriteLine((fails == 0) ? "ALL OUTPUT-FILE CHECKS PASSED" : $"{fails} OUTPUT-FILE CHECK(S) FAILED");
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
}
