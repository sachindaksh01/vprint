using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SunderImpose;

internal static class RepairSelfTest
{
	public static int Run()
	{
		int fail = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "repairtest_" + Guid.NewGuid().ToString("N").Substring(0, 6));
		try
		{
			Directory.CreateDirectory(text);
			AppSettingsStore.UseFolder(text);
			AppSettingsStore.Save(new AppSettings
			{
				FileSuffix = "_X",
				FilePrefix = "P_",
				KeepInTray = false,
				DieMarks = true,
				ShowPageNumbers = false,
				StartWithWindows = false,
				RecentFiles = new List<string> { "C:\\Jobs\\a.pdf" },
				LastRunVersion = "9.3.0",
				RuntimeBadReported = "10.0.15",
				ChatEnabled = true,
				ChatName = "Counter PC",
				ChatPinHash = "abc",
				ChatLockKind = "pin",
				HelpLang = "hi",
				SavedSheets = new List<SavedSheet>
				{
					new SavedSheet
					{
						Name = "Jaggi",
						WidthMm = 330.0,
						HeightMm = 480.0
					}
				},
				HotFolders = new List<HotFolder>
				{
					new HotFolder()
				}
			});
			string text2 = RepairKit.ResetSettings();
			AppSettings appSettings = AppSettingsStore.Load();
			AppSettings appSettings2 = new AppSettings();
			Check(text2 != null && File.Exists(text2) && File.ReadAllText(text2).Contains("_X"), "the old settings are kept in a copy before the reset");
			Check(appSettings.FileSuffix == appSettings2.FileSuffix && appSettings.FilePrefix == appSettings2.FilePrefix && appSettings.KeepInTray == appSettings2.KeepInTray && appSettings.DieMarks == appSettings2.DieMarks && appSettings.ShowPageNumbers == appSettings2.ShowPageNumbers && appSettings.StartWithWindows == appSettings2.StartWithWindows && appSettings.RecentFiles.Count == 0, "file names, marks, tray, start-with-Windows and the recent list are back to day one");
			Check(appSettings.LastRunVersion == "9.3.0" && appSettings.RuntimeBadReported == "10.0.15", "not a first run after it (no cloud restore undoing the reset), the runtime note stays");
			Check(appSettings.ChatEnabled && appSettings.ChatName == "Counter PC" && appSettings.ChatPinHash == "abc" && appSettings.ChatLockKind == "pin" && appSettings.HelpLang == "hi", "chat, its name and the chat lock stay; the help language stays");
			Check(appSettings.SavedSheets.Count == 1 && appSettings.SavedSheets[0].Name == "Jaggi" && appSettings.HotFolders.Count == 1, "saved sheet sizes and hot folders stay");
			string text3 = Path.Combine(text, "cache");
			Directory.CreateDirectory(Path.Combine(text3, "a", "b"));
			File.WriteAllText(Path.Combine(text3, "x.png"), "x");
			File.WriteAllText(Path.Combine(text3, "a", "b", "y.png"), "y");
			RepairKit.EmptyDir(text3);
			Check(Directory.Exists(text3) && Directory.GetFileSystemEntries(text3).Length == 0, "a cache folder is emptied (and itself kept)");
			RepairKit.EmptyDir(Path.Combine(text, "nothing"));
			Check(ok: true, "a cache folder that is not there is no error");
			Check(!RepairKit.Request(hard: false), "a dev build asks no repair (no launcher to repair from) and keeps running");
			RepairKit.FinishIfAsked();
			Check(RepairKit.Finished == null, "a dev build finishes no repair");
			string inst = Path.Combine(text, "install");
			Ver("9.2.2.0");
			Check(UpdateService.NewerWaitingIn(inst, "9.2.2.0") == null, "nothing waiting: the start goes on as it is");
			Ver("9.3.1.0");
			File.WriteAllText(Path.Combine(inst, "pending.json"), "{\"Version\":\"9.3.1.0\",\"Notes\":[]}");
			Check(UpdateService.NewerWaitingIn(inst, "9.2.2.0") == "9.3.1.0", "a staged newer version (pending.json) is found");
			Check(UpdateService.NewerWaitingIn(inst, "9.3.1.0") == null, "the waiting version itself is not newer than itself (no loop)");
			File.Delete(Path.Combine(inst, "pending.json"));
			File.WriteAllText(Path.Combine(inst, "state.json"), "{\"Current\":\"9.3.1.0\",\"LastGood\":\"9.3.1.0\"}");
			Check(UpdateService.NewerWaitingIn(inst, "9.2.2.0") == "9.3.1.0", "the launcher already on a newer version (state.json) is found");
			File.Delete(Path.Combine(inst, "app", "9.3.1.0", "SunderImpose.dll"));
			Check(UpdateService.NewerWaitingIn(inst, "9.2.2.0") == null, "a newer version that is not whole on disk is not handed to");
			File.WriteAllText(Path.Combine(inst, "state.json"), "{ broken");
			Check(UpdateService.NewerWaitingIn(inst, "9.2.2.0") == null && UpdateService.NewerWaitingIn(null, "9.2.2.0") == null, "a broken state file or a dev build: nothing, no error");
			string[] log = new string[16]
			{
				"2026-11-20 09:00:00.000  ===== Shell start =====  base=C:\\Users\\Rahul\\AppData\\Local\\Programs\\Sunder Impose  args: --tray", "2026-11-20 09:00:01.000  APPLIED pending update -> 9.3.3", "2026-11-20 09:00:02.000  runtime: Windows' own .NET 10", "2026-11-20 09:00:27.000    slow start (25 s) — waiting up to 60 s more", "2026-11-20 09:01:27.000    the copy that never came up was ended (pid 4411)", "2026-11-20 09:01:27.100  UNHEALTHY  9.3.3  -> Timeout", "2026-11-20 09:01:27.200  ROLLBACK -> 9.2.2", "2026-11-20 09:01:30.000  HEALTHY  9.2.2  (pid 5000)", "2026-11-20 09:01:31.000  STAGED update 9.3.3 (already on disk) — will apply on next launch", "2026-11-21 09:00:27.000    slow start (25 s) — waiting up to 60 s more",
				"2026-11-21 09:01:27.100  UNHEALTHY  9.3.3  -> Timeout", "2026-11-21 09:01:27.200  ROLLBACK -> 9.2.2", "2026-11-21 09:02:00.000  update: 9.3.3 is in use (pid 77) — its folder is left alone", "2026-11-21 09:02:01.000  INCOMPLETE  9.3.3  (missing SunderImpose.dll)", "2026-11-21 09:02:02.000  CHECKSUM MISMATCH for 9.3.3 (got abcdef012345…, expected 8594f6a96bcf…) — discarded", "a line without a time stamp"
			};
			var (list, text4) = ShellReport.Pick(log, "", new DateTime(2026, 11, 21, 12, 0, 0));
			Check(list.Count == 6 && list.Any((string l) => l.EndsWith("unhealthy 9.3.3 -> Timeout")) && list.Any((string l) => l.EndsWith("rollback to 9.2.2")) && list.Any((string l) => l.EndsWith("9.3.3 is in use")) && list.Any((string l) => l.Contains("incomplete 9.3.3 (missing SunderImpose.dll)")) && list.Any((string l) => l.EndsWith("checksum mismatch 9.3.3")) && list.Any((string l) => l.EndsWith("slow start 25 s")), "first report = the last day's trouble only: timeout, rollback, folder in use, incomplete, checksum", string.Join(" / ", list));
			Check(!list.Any((string l) => l.Contains("HEALTHY  9.2.2") || l.Contains("STAGED") || l.Contains("Users") || l.Contains("Shell start")), "a healthy start, a staging and the install path are not sent");
			Check(text4 == "2026-11-21 09:02:02.000", "the newest line read is remembered", text4);
			Check(ShellReport.Pick(log, text4, new DateTime(2026, 11, 21, 12, 0, 0)).Lines.Count == 0, "nothing is told twice");
			List<string> item = ShellReport.Pick(log, "2026-11-01 00:00:00.000", new DateTime(2026, 11, 21, 12, 0, 0)).Lines;
			Check(Enumerable.Count(item, (string l) => l.EndsWith("rollback to 9.2.2")) == 1 && item.Any((string l) => l.EndsWith("hung copy ended")), "a loop (the same rollback every day) is told once, with its newest time", string.Join(" / ", item));
			string text5 = Path.Combine(text, "unpacked");
			string text6 = Path.Combine(text, "target");
			Directory.CreateDirectory(text5);
			File.WriteAllText(Path.Combine(text5, "a.dll"), "x");
			FileStream hold = new FileStream(Path.Combine(text5, "a.dll"), FileMode.Open, FileAccess.Read, FileShare.Read);
			Task task = Task.Run(() =>
			{
				Thread.Sleep(1500);
				hold.Dispose();
			});
			Stopwatch stopwatch = Stopwatch.StartNew();
			ReleaseFolder.MoveIn(text5, text6);
			task.Wait();
			Check(File.Exists(Path.Combine(text6, "a.dll")) && !Directory.Exists(text5) && stopwatch.ElapsedMilliseconds >= 1000, "a folder held for 1.5 s (an antivirus reading it) is moved in once it is let go", stopwatch.ElapsedMilliseconds + " ms");
			Check(UpdateService.IdleMinutes() >= 0.0, "the PC's idle time is read (" + UpdateService.IdleMinutes().ToString("0.0") + " min)");
			string text7 = Path.Combine(text, "inst5");
			string text8 = Path.Combine(text7, "app", "9.3.5.0");
			string text9 = Path.Combine(text8, "launcher");
			Directory.CreateDirectory(text9);
			File.WriteAllText(Path.Combine(text9, "SunderImposeLauncher.exe"), "launcher-bytes");
			File.WriteAllText(Path.Combine(text9, "SunderImposeLauncher.exe.config"), "cfg");
			Check(RebrandHeal.RunsFrom(text7, text8) && RebrandHeal.RunsFrom(text7 + "\\", text8 + "\\") && !RebrandHeal.RunsFrom(text7, Path.Combine(text, "bin", "Release")), "a copy knows whether it runs from the install's own app folder");
			Check(RebrandHeal.HealLauncher(text7, text9, 10, out string told) && told == "launcher was missing: put back" && File.ReadAllText(Path.Combine(text7, "SunderImposeLauncher.exe")) == "launcher-bytes" && File.Exists(Path.Combine(text7, "SunderImposeLauncher.exe.config")), "a launcher that is gone is put back, and said", told);
			Check(!RebrandHeal.HealLauncher(text7, text9, 10, out told) && told == "", "a launcher that is there and the same is left alone, nothing said", told);
			File.WriteAllText(Path.Combine(text7, "SunderImposeLauncher.exe"), "older-launcher");
			File.WriteAllText(Path.Combine(text7, "SunderImposeLauncher.exe.123.old"), "a leftover of an earlier swap");
			Check(RebrandHeal.HealLauncher(text7, text9, 10, out told) && File.ReadAllText(Path.Combine(text7, "SunderImposeLauncher.exe")) == "launcher-bytes" && Directory.GetFiles(text7, "SunderImposeLauncher*.old").Length == 0 && Directory.GetFiles(text7, "SunderImposeLauncher*.new").Length == 0, "an older launcher is replaced whole, no .old / .new left behind", told);
			using (new FileStream(Path.Combine(text7, "SunderImposeLauncher.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				File.WriteAllText(Path.Combine(text9, "SunderImposeLauncher.exe"), "launcher-bytes-2");
				RebrandHeal.HealLauncher(text7, text9, 10, out told);
				Check(new FileInfo(Path.Combine(text7, "SunderImposeLauncher.exe")).Length > 0, "a launcher that cannot be swapped right now is never left empty or missing", told);
			}
			File.WriteAllText(Path.Combine(text9, "SunderImposeLauncher.exe"), "launcher-bytes");
			RebrandHeal.HealLauncher(text7, text9, 10, out string _);
			Check(File.ReadAllText(Path.Combine(text7, "SunderImposeLauncher.exe")) == "launcher-bytes" && Directory.GetFiles(text7, "SunderImposeLauncher*.old").Length == 0, "once free, the swap goes through and its leftovers are swept");
			string text10 = Path.Combine(text, "elsewhere", "launcher");
			Directory.CreateDirectory(text10);
			File.WriteAllText(Path.Combine(text10, "SunderImposeLauncher.exe"), "dev");
			File.Delete(Path.Combine(text7, "SunderImposeLauncher.exe"));
			Check(!RebrandHeal.HealLauncher(text7, text10, 10, out told) && !File.Exists(Path.Combine(text7, "SunderImposeLauncher.exe")), "a build run from elsewhere never writes a launcher into an install");
			Directory.Delete(text9, recursive: true);
			Check(!RebrandHeal.HealLauncher(text7, text9, 10, out told) && told.StartsWith("launcher missing: this version carries no copy"), "no copy to put back: said, not hidden", told);
			Check(RebrandHeal.HealFeed(text7, text8) && File.ReadAllText(Path.Combine(text7, "update.config")) == "https://printji.in/impose/releases", "a missing update.config is written again");
			File.WriteAllText(Path.Combine(text7, "update.config"), "https://sunderprinting.press/impose/releases/");
			Check(!RebrandHeal.HealFeed(text7, text8) && File.ReadAllText(Path.Combine(text7, "update.config")) == "https://printji.in/impose/releases", "the old feed address is still moved over");
			File.WriteAllText(Path.Combine(text7, "update.config"), "https://example.test/feed");
			RebrandHeal.HealFeed(text7, text8);
			Check(File.ReadAllText(Path.Combine(text7, "update.config")) == "https://example.test/feed", "any other feed address is left as it is");
			string text11 = Path.Combine(text, "inst6");
			Directory.CreateDirectory(text11);
			Check(!RebrandHeal.HealFeed(text11, Path.Combine(text, "bin")) && !File.Exists(Path.Combine(text11, "update.config")), "a build run from elsewhere writes no update.config");
			Check(UpdateService.QuietMoment(staged: true, 30.0, 6.0, hotBusy: false, given: false) && !UpdateService.QuietMoment(staged: true, 30.0, 4.0, hotBusy: false, given: false), "quiet restart: 5 idle minutes are enough, 4 are not");
			Check(UpdateService.QuietMoment(staged: true, 30.0, 0.0, hotBusy: false, given: true), "quiet restart: locked or back from sleep is a moment by itself");
			Check(!UpdateService.QuietMoment(staged: false, 30.0, 60.0, hotBusy: false, given: true) && !UpdateService.QuietMoment(staged: true, 10.0, 60.0, hotBusy: false, given: true) && !UpdateService.QuietMoment(staged: true, 30.0, 60.0, hotBusy: true, given: true), "quiet restart: never with nothing staged, in the first 20 minutes, or with a hot-folder file in hand");
			DateTime nowUtc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
			string inst7 = Path.Combine(text, "inst7");
			Ver7("9.3.5");
			Ver7("9.3.6");
			Ver7("9.3.7");
			Check(UpdateHold.SameVersion("9.3.6", "9.3.6.0") && !UpdateHold.SameVersion("9.3.6", "9.3.7") && !UpdateHold.SameVersion("x", "x"), "hold: 9.3.6 and 9.3.6.0 are one version");
			Check(UpdateHold.NoteFail(inst7, "9.3.6", nowUtc) == 1 && !UpdateHold.Held(inst7, "9.3.6", nowUtc), "hold: one failed start holds nothing (a bad moment is not a bad version)");
			Check(UpdateHold.NoteFail(inst7, "9.3.6.0", nowUtc) == 2 && UpdateHold.Held(inst7, "9.3.6", nowUtc.AddHours(23.0)), "hold: two failed starts hold that version for a day");
			Check(!UpdateHold.Held(inst7, "9.3.6", nowUtc.AddHours(24.1)), "hold: after 24 hours it gets its next try");
			Check(!UpdateHold.Held(inst7, "9.3.7", nowUtc.AddHours(1.0)), "hold: a newer version is never held by an older one's record");
			Check(!UpdateHold.Held(inst7, "9.3.6", nowUtc.AddHours(-3.0)), "hold: a record dated in the future (wrong PC clock) holds nothing");
			Check(UpdateHold.NoteFail(inst7, "9.3.6", nowUtc.AddHours(25.0)) == 3 && UpdateHold.Held(inst7, "9.3.6", nowUtc.AddHours(26.0)), "hold: a third failure holds it another day");
			File.WriteAllText(Path.Combine(inst7, "pending.json"), "{\"Version\":\"9.3.6\",\"Notes\":[]}");
			UpdateHold.Write(inst7, "9.3.6", 2, DateTime.UtcNow);
			Check(UpdateService.NewerWaitingIn(inst7, "9.3.5.0") == null, "a held version is not handed to at a start (no start-after-start loop)");
			UpdateHold.ClearUpTo(inst7, "9.3.5.0");
			Check(File.Exists(Path.Combine(inst7, "update_hold.json")), "hold: the record stays while an older version runs");
			UpdateHold.ClearUpTo(inst7, "9.3.6.0");
			Check(!File.Exists(Path.Combine(inst7, "update_hold.json")) && UpdateService.NewerWaitingIn(inst7, "9.3.5.0") == "9.3.6", "hold: gone once that version runs; the staged version is found again");
			File.WriteAllText(Path.Combine(inst7, "update_hold.json"), "not json");
			Check(UpdateHold.Read(inst7) == null && !UpdateHold.Held(inst7, "9.3.6", nowUtc) && UpdateHold.NoteFail(inst7, "9.3.6", nowUtc) == 1, "hold: an unreadable record is no record");
			File.Delete(Path.Combine(inst7, "update_hold.json"));
			Func<string, bool> held = (string _) => false;
			(UpdateService.Next, string) tuple2 = UpdateService.Decide("9.3.5.0", "9.3.7", "9.3.6", null, held);
			Check(tuple2.Item1 == UpdateService.Next.Stage && tuple2.Item2 == "9.3.7", "a version already staged no longer stops the newer one: 9.3.6 waits, the feed has 9.3.7 -> 9.3.7 is staged");
			tuple2 = UpdateService.Decide("9.3.5.0", "9.3.6", "9.3.6", null, held);
			Check(tuple2.Item1 == UpdateService.Next.Announce && tuple2.Item2 == "9.3.6", "the feed's latest is the one that waits: offered, not downloaded twice");
			tuple2 = UpdateService.Decide("9.3.5.0", null, "9.3.6", null, held);
			Check(tuple2.Item1 == UpdateService.Next.Announce && tuple2.Item2 == "9.3.6", "feed not reached: what waits on disk is still offered");
			tuple2 = UpdateService.Decide("9.3.5.0", "9.3.6", null, "9.3.7", held);
			Check(tuple2.Item1 == UpdateService.Next.Announce && tuple2.Item2 == "9.3.7", "the launcher already on a newer version than the feed names: that one");
			Check(UpdateService.Decide("9.3.5.0", null, null, null, held).Do == UpdateService.Next.Nothing && UpdateService.Decide("9.3.5.0", "9.3.5", null, null, held).Do == UpdateService.Next.Nothing, "up to date: nothing");
			tuple2 = UpdateService.Decide("9.3.5.0", "9.3.7", null, null, (string v) => v == "9.3.7");
			Check(tuple2.Item1 == UpdateService.Next.Held && tuple2.Item2 == "9.3.7", "the feed's latest is held and nothing else waits: held, told");
			tuple2 = UpdateService.Decide("9.3.5.0", "9.3.7", "9.3.6", null, (string v) => v == "9.3.7");
			Check(tuple2.Item1 == UpdateService.Next.Announce && tuple2.Item2 == "9.3.6", "the latest is held but an older staged one is not: the PC still moves forward");
			Check(UpdateService.PlanHop(0) == UpdateService.HopWay.Launcher && UpdateService.PlanHop(1) == UpdateService.HopWay.Launcher && UpdateService.PlanHop(2) == UpdateService.HopWay.Direct && UpdateService.PlanHop(3) == UpdateService.HopWay.Direct && UpdateService.PlanHop(4) == UpdateService.HopWay.Hold, "the way to a new version: launcher twice, straight twice, then held for a day");
			string[] array = UpdateService.Feeds("https://www.sunderprinting.press/impose/releases/");
			Check(array.Length == 2 && array[0] == "https://www.sunderprinting.press/impose/releases" && array[1] == "https://printji.in/impose/releases", "the feed has a second address; the install's own is asked first");
			Check(UpdateService.Feeds("https://example.test/feed").Length == 3, "an own feed address keeps both of ours behind it");
			File.WriteAllText(Path.Combine(inst7, "update_hop.json"), "{\"To\":\"9.3.6\",\"Tries\":1,\"LastUtc\":\"2026-12-01T10:00:00Z\"}");
			UpdateService.NoteStart(inst7, "9.3.5.0", nowUtc);
			UpdateService.HopNote? hopNote = UpdateService.ReadHop(inst7);
			Check(hopNote != null && hopNote.Tries == 1, "still on the old version after a try: the try stays counted");
			UpdateService.NoteStart(inst7, "9.3.6.0", nowUtc);
			Check(UpdateService.ReadHop(inst7) == null, "on the new version: the count is cleared");
			File.WriteAllText(Path.Combine(inst7, "state.json"), "{\"Current\":\"9.3.5\",\"LastGood\":\"9.3.5\"}");
			File.WriteAllText(Path.Combine(inst7, "pending.json"), "{\"Version\":\"9.3.6\",\"Notes\":[]}");
			Check(UpdateService.ClaimPointer(inst7, Path.Combine(inst7, "app", "9.3.6") + "\\") && File.ReadAllText(Path.Combine(inst7, "state.json")).Replace(" ", "") == "{\"Current\":\"9.3.6\",\"LastGood\":\"9.3.5\"}" && !File.Exists(Path.Combine(inst7, "pending.json")), "a copy that came up without the launcher moves its pointer; the old version stays the rollback point; nothing waits any more");
			Check(!UpdateService.ClaimPointer(inst7, Path.Combine(inst7, "app", "9.3.6")), "the pointer is on this version already: left alone");
			File.WriteAllText(Path.Combine(inst7, "state.json"), "{\"Current\":\"9.3.7\",\"LastGood\":\"9.3.6\"}");
			Check(!UpdateService.ClaimPointer(inst7, Path.Combine(inst7, "app", "9.3.6")) && File.ReadAllText(Path.Combine(inst7, "state.json")).Contains("9.3.7"), "the launcher is on a newer version: an older copy never pulls it back");
			Check(!UpdateService.ClaimPointer(inst7, Path.Combine(text, "bin", "Release")) && !UpdateService.ClaimPointer(inst7, Path.Combine(text, "other", "app", "9.9.9")), "a build run from elsewhere never writes the pointer");
			File.WriteAllText(Path.Combine(inst7, "state.json"), "garbage");
			Check(UpdateService.ClaimPointer(inst7, Path.Combine(inst7, "app", "9.3.7")) && File.ReadAllText(Path.Combine(inst7, "state.json")).Contains("\"Current\":\"9.3.7\""), "a broken pointer file is written afresh");
			File.WriteAllText(Path.Combine(inst7, "hop.wait"), "x");
			UpdateService.NoteStart(inst7, "9.3.5.0", nowUtc);
			Check(!File.Exists(Path.Combine(inst7, "hop.wait")), "a copy that comes up takes away the way-back marker (nothing is started a second time)");
			Check(UpdateService.WayBackSafe("C:\\Users\\Renu Devi\\AppData\\Local\\Programs\\Sunder Impose\\app\\9.3.6\\SunderImpose.exe") && !UpdateService.WayBackSafe("C:\\Users\\A&B\\x.exe") && !UpdateService.WayBackSafe("C:\\50%\\x.exe"), "the way back is only written for a path a command line carries unchanged");
			List<string> item2 = ShellReport.Pick(new string[2] { "2026-12-01 09:00:00.000  FAILED TRIAL 9.3.6 (Crashed), 2 times — held for 24 hours", "2026-12-01 09:00:01.000  HELD 9.3.6: it did not start here 2 times — not staged again before 2026-12-02 09:00" }, "2026-11-30 00:00:00.000", new DateTime(2026, 12, 1, 12, 0, 0)).Lines;
			Check(item2.Count == 2 && item2[0].EndsWith("trial failed 9.3.6 (Crashed), 2 times — held for 24 hours") && item2[1].EndsWith("held 9.3.6: it did not start here 2 times"), "the launcher's failed-trial and held lines reach the server", string.Join(" | ", item2));
			List<string> item3 = ShellReport.Pick(new string[8] { "2026-12-07 10:00:00.000    exited before it was up, code 0x8000809A after 0 s", "2026-12-07 10:00:01.000    first start on this PC: Crashed — once more in 3 s", "2026-12-07 10:00:02.000    died 3 s after it said it was up, code 0x00000005", "2026-12-07 10:00:03.000  the running copy stayed (PrintJi is open and in use) — 9.5.2 waits for the next start", "2026-12-07 10:00:04.000  card closed by the customer — the work carries on, PrintJi opens when it is done", "2026-12-07 10:00:05.000  CRASH: System.IO.IOException: The process cannot access the file", "2026-12-07 10:00:06.000  FATAL: PrintJi downloaded what it needs, but Windows did not let it put the files in place (BLOCKED: a file in the app folder is held (SunderImpose.dll)). This is usually the antivirus checking the new files.", "2026-12-07 10:00:07.000  FATAL: PrintJi could not download the app: please check the internet connection (printji.in) and open PrintJi again (The operation has timed out)." }, "2026-12-06 00:00:00.000", new DateTime(2026, 12, 7, 12, 0, 0)).Lines;
			string d = string.Join(" | ", item3);
			Check(item3.Count == 8 && item3[0].EndsWith("exited before up, code 0x8000809A") && item3[1].EndsWith("first start retry after Crashed") && item3[2].EndsWith("died 3 s after it said it was up, code 0x00000005") && item3[3].EndsWith("newer copy stepped back (PrintJi open and in use)") && item3[4].EndsWith("first-start card closed by the customer") && item3[5].Contains("launcher crash: System.IO.IOException"), "launcher 3.4's start lines reach the server (exit code, retry, died after up, stepped back, card closed, crash)", d);
			Check(item3[6].EndsWith("fatal (BLOCKED: a file in the app folder is held (SunderImpose.dll))") && item3[7].EndsWith("fatal (The operation has timed out)"), "a fatal is told by its reason — the (printji.in) in the text is not taken for it", d);
			void Ver(string v)
			{
				string text12 = Path.Combine(inst, "app", v);
				Directory.CreateDirectory(text12);
				string[] essentials = ReleaseFolder.Essentials;
				foreach (string path in essentials)
				{
					File.WriteAllText(Path.Combine(text12, path), "x");
				}
			}
			void Ver7(string v)
			{
				string text12 = Path.Combine(inst7, "app", v);
				Directory.CreateDirectory(text12);
				string[] essentials = ReleaseFolder.Essentials;
				foreach (string path in essentials)
				{
					File.WriteAllText(Path.Combine(text12, path), "x");
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("  FAIL  " + ex);
			fail++;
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
		Console.WriteLine((fail == 0) ? "REPAIR SELF-TEST PASS" : ("REPAIR SELF-TEST FAIL (" + fail + ")"));
		return (fail != 0) ? 1 : 0;
		void Check(bool ok, string what, object? obj2 = null)
		{
			Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what + ((ok || obj2 == null) ? "" : ("   [" + obj2?.ToString() + "]")));
			if (!ok)
			{
				fail++;
			}
		}
	}
}
