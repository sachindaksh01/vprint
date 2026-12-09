using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace SunderImpose;

internal static class FreezeSelfTest
{
	private static int _fails;

	private static readonly ConcurrentQueue<(int Ms, string Why)> Reports = new ConcurrentQueue<(int, string)>();

	private static void Check(bool ok, string what)
	{
		Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
		if (!ok)
		{
			_fails++;
		}
	}

	private static void PumpFor(int ms)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Expected Obj, but got Unknown
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		DispatcherFrame frame = new DispatcherFrame();
		DispatcherTimer val = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), (DispatcherPriority)9, (EventHandler)((object? _, EventArgs _) =>
		{
			frame.Continue = false;
		}), Dispatcher.CurrentDispatcher);
		val.Start();
		Dispatcher.PushFrame(frame);
		val.Stop();
	}

	private static (int Ms, string Why)? NextReport(int waitMs)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (stopwatch.ElapsedMilliseconds < waitMs)
		{
			if (Reports.TryDequeue(out (int, string) result))
			{
				return result;
			}
			PumpFor(100);
		}
		if (!Reports.TryDequeue(out (int, string) result2))
		{
			return null;
		}
		return result2;
	}

	private static int CpuShare(string why)
	{
		Match match = Regex.Match(why, "cpu (\\d+)%");
		if (!match.Success)
		{
			return -1;
		}
		return int.Parse(match.Groups[1].Value);
	}

	private static void BusyTick(object? sender, EventArgs e)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		((DispatcherTimer)sender).Stop();
		using (UiActivity.Mark("selftest.busy"))
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			double num = 0.0;
			while (stopwatch.ElapsedMilliseconds < 2600)
			{
				num += Math.Sqrt(stopwatch.ElapsedTicks);
			}
			GC.KeepAlive(num);
		}
	}

	private static async Task WaitAfterAwait()
	{
		await Task.Delay(30);
		Thread.Sleep(2600);
	}

	private static void Nothing()
	{
	}

	public static int Run()
	{
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		_fails = 0;
		Dispatcher currentDispatcher = Dispatcher.CurrentDispatcher;
		Console.WriteLine("freeze self-test");
		FreezeWatch.TestSink = (int ms, string why) =>
		{
			Reports.Enqueue((ms, why));
		};
		FreezeWatch.Start(currentDispatcher);
		PumpFor(600);
		Check(FreezeWatch.CanName, "the dispatcher's operation can be named (WPF's fields are where FreezeWatch looks)");
		DispatcherTimer val = new DispatcherTimer((DispatcherPriority)9, currentDispatcher)
		{
			Interval = TimeSpan.FromMilliseconds(50L)
		};
		val.Tick += BusyTick;
		val.Start();
		(int, string)? tuple = NextReport(8000);
		Check(tuple.HasValue, "a 2.6 s busy freeze is reported");
		if (tuple.HasValue)
		{
			(int, string) valueOrDefault = tuple.GetValueOrDefault();
			Console.WriteLine("        " + valueOrDefault.Item2);
			var (num, _) = valueOrDefault;
			Check(num >= 2000 && num < 6000, "its length is measured (" + valueOrDefault.Item1 + " ms)");
			Check(valueOrDefault.Item2.Contains("act selftest.busy"), "it names the marked work");
			Check(valueOrDefault.Item2.Contains("call DispatcherTimer > FreezeSelfTest.BusyTick"), "it names the timer's handler as the queued call");
			Check(CpuShare(valueOrDefault.Item2) >= 50, "the thread was computing (cpu " + CpuShare(valueOrDefault.Item2) + "%)");
			Check(PrivacyGuard.Clean(valueOrDefault.Item2, 190) == valueOrDefault.Item2 && valueOrDefault.Item2.IndexOf('\\') < 0, "the line passes the scrubber unchanged");
		}
		PumpFor(700);
		WaitAfterAwait();
		(int, string)? tuple3 = NextReport(8000);
		Check(tuple3.HasValue, "a 2.6 s waiting freeze is reported");
		if (tuple3.HasValue)
		{
			(int, string) valueOrDefault2 = tuple3.GetValueOrDefault();
			Console.WriteLine("        " + valueOrDefault2.Item2);
			Check(valueOrDefault2.Item2.Contains("call FreezeSelfTest.WaitAfterAwait~async"), "it names the async method whose continuation stood still");
			int num = CpuShare(valueOrDefault2.Item2);
			Check(num >= 0 && num <= 30, "the thread was waiting, not computing (cpu " + CpuShare(valueOrDefault2.Item2) + "%)");
			Check(valueOrDefault2.Item2.Contains("act after selftest.busy") || valueOrDefault2.Item2.Contains("act -"), "nothing was marked: the last marked work is given");
		}
		PumpFor(700);
		currentDispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			Thread.Sleep(1200);
		}), Array.Empty<object>());
		Check(!NextReport(2600).HasValue, "a 1.2 s stall is not reported");
		PumpFor(700);
		long sleptFrom = 0L;
		UiClock.TestAdjust = (long real) =>
		{
			long num2 = Interlocked.Read(in sleptFrom);
			return (num2 != 0L) ? (real - Math.Clamp(real - num2 - 300, 0L, 2000L)) : real;
		};
		currentDispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			Interlocked.Exchange(ref sleptFrom, UiClock.RealMs);
			Thread.Sleep(2600);
		}), Array.Empty<object>());
		Check(!NextReport(4500).HasValue, "a stall that was mostly the PC asleep is not a freeze");
		PumpFor(400);
		UiClock.TestAdjust = null;
		PumpFor(800);
		(int, string) result;
		while (Reports.TryDequeue(out result))
		{
			Console.WriteLine("        (after the acted sleep) " + result.Item2);
		}
		Action d = () =>
		{
		};
		Check(FreezeWatch.Describe(d) == "FreezeSelfTest.Run", "a lambda is named by the method it was written in (" + FreezeWatch.Describe(d) + ")");
		Check(FreezeWatch.Describe(new Action(Nothing)) == "FreezeSelfTest.Nothing", "a method by its own name");
		string text = FreezeWatch.Why(12400, "chat.start", "MainWindow.OpenPdf~async/Normal", "0x0202", 120, 0, 0, 0, vis: true);
		Check(text == "12.4 s · act chat.start · call MainWindow.OpenPdf~async/Normal · msg 0x0202 · cpu 1% · shown", "the line reads as written (" + text + ")");
		Check(FreezeWatch.Why(5000, "", "", "", 0, 40, 1, 7200, vis: false).Contains("gc 40 ms/1 · slept 7 s · hidden"), "GC pauses and sleep are said");
		string path = Path.Combine(Path.GetTempPath(), "printji_quickpath_" + Environment.ProcessId + ".txt");
		File.WriteAllText(path, "x");
		Check(QuickPath.FileExists(path) && !QuickPath.IsRemote(path), "a file on this PC is asked at once");
		File.Delete(path);
		Check(QuickPath.IsRemote("\\\\192.0.2.1\\jobs\\card.pdf"), "a \\\\server path is a share");
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool flag = QuickPath.FileExists("\\\\192.0.2.1\\jobs\\card.pdf");
		long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
		stopwatch.Restart();
		bool flag2 = QuickPath.DirExists("\\\\192.0.2.1\\jobs");
		Check(!flag && !flag2 && elapsedMilliseconds < 1500 && stopwatch.ElapsedMilliseconds < 1500, $"a share that does not answer: 'not there' in {elapsedMilliseconds} ms, then {stopwatch.ElapsedMilliseconds} ms");
		string text2 = App.CrashLine(Caught(() =>
		{
			throw new DllNotFoundException();
		}));
		Check(text2.StartsWith("DllNotFoundException [0x80131524]") && text2.Contains("Dll was not found."), "a nameless missing DLL keeps its number (" + text2 + ")");
		string text3 = App.CrashLine(Caught(() =>
		{
			throw new DllNotFoundException("Unable to load DLL 'pdfium' or one of its dependencies: The specified module could not be found. (0x8007007E)");
		}));
		Check(text3.StartsWith("DllNotFoundException [pdfium 0x80131524]"), "a missing DLL is named (" + text3.Substring(0, Math.Min(60, text3.Length)) + "…)");
		Check(text3.Contains("@ FreezeSelfTest.") && text3.IndexOf('\\') < 0 && !text3.Contains(" in "), "the app frame is given, without the build's source path");
		string text4 = App.CrashLine(Caught(() =>
		{
			throw new FileNotFoundException("Could not find file.", "C:\\Users\\Renu Devi\\Jobs\\Sharma cards.pdf");
		}));
		Check(!text4.Contains("Sharma") && !text4.Contains("cards"), "a customer's missing file is never named (" + text4.Substring(0, Math.Min(70, text4.Length)) + "…)");
		string text5 = App.CrashLine(Caught(() =>
		{
			throw new FileNotFoundException("Could not load file or assembly.", "System.Management, Version=10.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51");
		}));
		Check(text5.StartsWith("FileNotFoundException [System.Management 0x80070002]"), "a missing assembly is named (" + text5.Substring(0, Math.Min(60, text5.Length)) + "…)");
		FileNotFoundException ex = new FileNotFoundException("Could not load file or assembly.", "Accessibility, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a");
		Check(RuntimeHealth.IsMissingFramework(ex) && RuntimeHealth.IsMissingFramework(new InvalidOperationException("x", ex)), "a missing Accessibility (also wrapped) is the runtime's");
		Check(!RuntimeHealth.IsMissingFramework(new FileNotFoundException("x", "C:\\Jobs\\cards.pdf")) && !RuntimeHealth.IsMissingFramework(new FileNotFoundException("x", "PDFtoImage, Version=5.2.1.0")) && !RuntimeHealth.IsMissingFramework(new InvalidOperationException()), "a customer's file, our own library, or any other error is not");
		Check(RuntimeHealth.MissingFramework(new FileNotFoundException("x", "System.Collections, Version=10.0.0.0")) == "System.Collections" && RuntimeHealth.IsMissingFramework(new FileLoadException("x", "System.IO.Packaging, Version=10.0.0.0")) && RuntimeHealth.IsMissingFramework(new FileNotFoundException("x", "wpfgfx_cor3.dll")), "any file of .NET's own lists is the runtime's (base, desktop, native)");
		Check(!RuntimeHealth.IsMissingFramework(new FileNotFoundException("x", "System.Management, Version=10.0.0.0")), "a System.* library PrintJi ships itself is not");
		Check(!RuntimeHealth.Mark(ex), "a dev build writes no runtime.bad (nothing to switch)");
		Check(NativePin.IsLoadFailure(new TypeInitializationException("X", new DllNotFoundException())) && !NativePin.IsLoadFailure(new InvalidOperationException()), "a load failure is told apart (also inside a type initialiser)");
		string l5 = "";
		Thread thread = new Thread(() =>
		{
			l5 = App.CrashLine(Caught(() =>
			{
				throw new DllNotFoundException();
			}));
		});
		thread.Name = "chat-udp";
		thread.Start();
		thread.Join();
		Check(l5.StartsWith("DllNotFoundException [0x80131524] on chat-udp:"), "a crash off the window's thread names the thread (" + l5.Substring(0, Math.Min(50, l5.Length)) + ")");
		NativePin.Hold();
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		while (NativePin.Loaded == 0 && stopwatch2.ElapsedMilliseconds < 5000)
		{
			Thread.Sleep(50);
		}
		Thread.Sleep(200);
		Check(NativePin.Loaded >= 3, "pdfium, Skia, the WebView2 loader and the zip library are loaded and kept (" + NativePin.Loaded + ")");
		Check(!App.ShuttingDown && App.TrySetShutdownMode(ShutdownMode.OnExplicitShutdown), "before closing: ShutdownMode is set");
		FreezeWatch.TestSink = null;
		Application.Current.Shutdown();
		Check(App.ShuttingDown, "after Shutdown(): the app knows it is closing");
		bool ok = false;
		try
		{
			Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
		}
		catch (InvalidOperationException)
		{
			ok = true;
		}
		Check(ok, "WPF's own setter throws now — the 9.0.0 crash, reproduced");
		bool flag3 = true;
		bool flag4 = true;
		try
		{
			flag3 = App.TrySetShutdownMode(ShutdownMode.OnMainWindowClose);
		}
		catch
		{
			flag4 = false;
		}
		Check(flag4 && !flag3, "App.TrySetShutdownMode neither throws nor sets (RestoreFromTray then shows nothing)");
		var (ok2, text6) = LatestOnly.SelfCheck();
		Check(ok2, "preview drawings: " + text6);
		Console.WriteLine((_fails == 0) ? "FREEZE SELF-TEST PASS" : $"FREEZE SELF-TEST FAIL ({_fails})");
		return (_fails != 0) ? 1 : 0;
	}

	private static Exception Caught(Action a)
	{
		try
		{
			a();
		}
		catch (Exception result)
		{
			return result;
		}
		return new Exception("nothing thrown");
	}
}
