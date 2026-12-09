using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

internal static class PrivacySelfTest
{
	public static int Run()
	{
		int fails = 0;
		(string, string)[] array = new (string, string)[12]
		{
			("ctx-split:1 Rs. 50.pdf: this PDF could not be read", "ctx-split:1 Rs. [file]: this PDF could not be read"),
			("Could not open C:\\Users\\Ankit\\Desktop\\F.pdf now", "Could not open [path] now"),
			("\\\\PRESS-PC\\Jobs\\2026\\cards_20up.cdr missing", "[path] missing"),
			("mail ankit@sunder.in call 9876543210", "mail [email] call [phone]"),
			("InvalidOperationException: Cannot set Owner @ PinWindow.Ask(Window owner)", "InvalidOperationException: Cannot set Owner @ PinWindow.Ask(Window owner)"),
			("compacted: 3700 MB -> 25 MB, 750 pages", "compacted: 3700 MB -> 25 MB, 750 pages"),
			("13x19 9 × 6 · 50 sheet(s) · die-marks", "13x19 9 × 6 · 50 sheet(s) · die-marks"),
			("Access to the path 'D:\\Jobs\\x.pdf' is denied.", "Access to the path '[path]' is denied."),
			("Sharma ji 98765 43210 / +91 98765-43210 / 09876543210", "Sharma ji [phone] / [phone] / [phone]"),
			("order 1234567890 · 2140 pages · v7.4.1", "order 1234567890 · 2140 pages · v7.4.1"),
			("repaired: The process cannot access the file 'C:\\Users\\Renu Devi\\Desktop\\Temp\\Jaggi\\26-9-26\\Small 4 by 6.pdf' because it is being used by another process.", "repaired: The process cannot access the file '[path]' because it is being used by another process."),
			("Could not open C:\\Users\\Renu Devi\\Jobs\\Ram Kumar Sharma\\cards.pdf now", "Could not open [path] now")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string) tuple = array[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string text = PrivacyGuard.Scrub(item);
			Check(text == item2, "scrub " + JsonSerializer.Serialize(item), "got " + JsonSerializer.Serialize(text));
		}
		Check(PrivacyGuard.Clean("a\r\n  b\tc " + new string('x', 300), 20).Length == 20 && PrivacyGuard.Clean("a\r\n  b", 20) == "a b", "Clean: one line, cut to the limit");
		string text2 = Path.Combine(Path.GetTempPath(), "SunderAI", "privacy_test_" + Environment.ProcessId, "Ramesh Kumar Secret Jobs");
		Directory.CreateDirectory(text2);
		FileProps.TestSalt = "test-salt";
		bool? forceTight = Machine.ForceTight;
		Telemetry.BeginTest(Path.Combine(Path.GetTempPath(), "SunderAI", "privacy_queue_" + Environment.ProcessId + ".jsonl"));
		try
		{
			string text3 = Path.Combine(text2, "Sharma Wedding Cards FINAL.pdf");
			File.Copy(App.MakeSamplePdf(), text3, overwrite: true);
			FileProps fileProps = FileProps.Of(text3);
			Check((object)fileProps != null && fileProps.Kind == "pdf" && fileProps.Pages > 0 && fileProps.PageWmm > 0 && fileProps.PageHmm > 0, "a PDF reports kind, pages and page size", ((object)fileProps == null) ? "null" : $"{fileProps.Kind} {fileProps.Pages}p {fileProps.PageWmm}x{fileProps.PageHmm}");
			Check((object)fileProps != null && fileProps.Id.Length == 12 && fileProps.Id.All(Uri.IsHexDigit), "the private id is 12 hex", fileProps?.Id);
			Check((object)fileProps != null && FileProps.Of(text3)?.Id == fileProps.Id, "the same file gives the same id");
			string text4 = JsonSerializer.Serialize(fileProps);
			Check(!text4.Contains("Sharma") && !text4.Contains("Wedding") && !text4.Contains("Ramesh") && !text4.Contains("Secret"), "nothing in the properties names the file or its folder", text4);
			Check((object)FileProps.Of(Path.Combine(text2, "gone.pdf")) == null, "a file that is not there gives nothing");
			string path = Path.Combine(text2, "Gupta ji logo.cdr");
			File.WriteAllBytes(path, new byte[4096]);
			FileProps fileProps2 = FileProps.Of(path);
			Check((object)fileProps2 != null && fileProps2.Kind == "cdr" && fileProps2.Pages == 0 && fileProps2.Bytes == 4096, "a CorelDRAW file reports its kind and size only", JsonSerializer.Serialize(fileProps2));
			string path2 = Path.Combine(text2, "sneaky.pdf");
			File.WriteAllText(path2, "%PDF-1.7\n1 0 obj << /Producer (C:\\\\Users\\\\Ramesh\\\\Desktop\\\\secret order.pdf) /Creator (Sharma Wedding.cdr) >> endobj\n%%EOF\n", Encoding.Latin1);
			FileProps fileProps3 = FileProps.Of(path2);
			Check((object)fileProps3 != null && fileProps3.PdfVer == "1.7" && !fileProps3.Producer.Contains("Ramesh") && !fileProps3.Producer.Contains("secret") && !JsonSerializer.Serialize(fileProps3).Contains("Sharma"), "a Producer with a path in it is scrubbed; the Creator is never read", JsonSerializer.Serialize(fileProps3));
			string text5 = JsonSerializer.Serialize(new
			{
				FilePrefix = "SP_",
				RecentFiles = new string[1] { "D:\\Jobs\\Sharma Wedding Cards FINAL.pdf" },
				ChatPinHash = "abc123",
				ChatLockKind = "pin",
				ChatName = "Counter",
				TelemetrySalt = "k",
				SpecsHash = "h"
			});
			string text6 = CloudBackup.ForCloud(text5);
			Check(!text6.Contains("Sharma") && !text6.Contains("abc123") && !text6.Contains("TelemetrySalt") && text6.Contains("SP_") && text6.Contains("Counter"), "the settings backup leaves the recent files, the chat lock and the usage key on this PC", text6);
			Check(CloudBackup.ForCloud("not json {") == "{}", "a settings file that cannot be read is never sent as it is");
			string text7 = CloudBackup.MergeRestore(JsonSerializer.Serialize(new
			{
				FilePrefix = "NEW_",
				RecentFiles = new string[1] { "x" },
				ChatPinHash = "other"
			}), text5);
			Check(text7.Contains("NEW_") && text7.Contains("Sharma") && text7.Contains("abc123") && !text7.Contains("other"), "a restore takes the shop's settings but keeps this PC's recent files and chat lock", text7);
			JobMeter jobMeter = JobMeter.Start("nup", "export", fileProps);
			Thread.Sleep(650);
			jobMeter.Finish(ok: false, "Could not write D:\\Jobs\\Sharma\\out.pdf — disk full", 12, 3.456, "13x19 mm 4x2");
			string[] array2 = Telemetry.TestLines();
			string text8 = array2.LastOrDefault((string l) => l.Contains("\"kind\":\"job\"")) ?? "";
			Check(text8.Length > 0, "a finished job writes one \"job\" line", array2.Length + " line(s)");
			if (text8.Length > 0)
			{
				JsonElement property = JsonSerializer.Deserialize<JsonElement>(text8).GetProperty("data");
				Check(property.GetProperty("op").GetString() == "export" && property.GetProperty("pages").GetInt32() == fileProps.Pages && property.GetProperty("file_kind").GetString() == "pdf", "the line carries the op, the pages and the kind", text8);
				Check(property.GetProperty("ms").GetInt64() >= 600 && property.GetProperty("peak_ram_mb").GetInt64() > 0, "the line carries the time and the memory", text8);
				Check(!property.GetProperty("ok").GetBoolean() && property.GetProperty("err").GetString().Contains("[path]") && !text8.Contains("Sharma"), "a failed job's error is scrubbed", property.GetProperty("err").GetString());
				Check(Math.Abs(property.GetProperty("out_mb").GetDouble() - 3.5) < 0.01 && property.GetProperty("out_pages").GetInt32() == 12, "out pages and size", text8);
			}
			int num = Telemetry.TestLines().Length;
			JobMeter.Start("nup", "preview", null, 0, quietUnlessSlow: true).Finish(ok: true);
			Check(Telemetry.TestLines().Length == num, "a quick preview that went well writes nothing");
			Check(JobMeter.Current == null, "no job is left running");
			double canvasHpt = 1368.0;
			Machine.ForceTight = true;
			double num2 = Machine.PreviewDpi(936.0, canvasHpt);
			Machine.ForceTight = false;
			double num3 = Machine.PreviewDpi(936.0, canvasHpt);
			double num4 = Machine.PreviewDpi(8640.0, 2880.0);
			Check(num2 <= 96.0 && 13.0 * num2 * 19.0 * num2 <= 6000000.0, "small PC: 13×19 preview stays within 6 MP", num2);
			Check(num3 <= 120.0 && 13.0 * num3 * 19.0 * num3 <= 14000000.0 && num3 >= num2, "big PC: within 14 MP, never below the small PC", num3);
			Check(num4 >= 36.0 && 120.0 * num4 * 40.0 * num4 <= 14000000.0, "a 120×40 in banner stays within 14 MP (no 100 MB bitmap)", num4);
			Check(Machine.PreviewDpi(28800.0, 28800.0) == 36.0, "a giant canvas stops at the 36 dpi floor");
		}
		catch (Exception ex)
		{
			Check(ok: false, "self-test crashed", ex.ToString());
		}
		finally
		{
			Telemetry.EndTest();
			FileProps.TestSalt = null;
			Machine.ForceTight = forceTight;
			try
			{
				Directory.Delete(Path.GetDirectoryName(text2), recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine((fails == 0) ? "PRIVACY SELF-TEST PASSED" : $"{fails} PRIVACY CHECK(S) FAILED");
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
