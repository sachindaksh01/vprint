using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SunderImpose.Estimate;
using SunderLicensing;
using Wpf.Ui.Appearance;

namespace SunderImpose;

public partial class App : Application
{
	internal const int StaysOldExitCode = 21332;

	private static Timer? _licHeartbeat;

	public static string? PendingOpenModule;

	public static string? PendingOpenFile;

	public const string PortalUrl = "https://printji.in/impose/portal/";

	private int _crashReports;

	private static readonly PropertyInfo? WpfShuttingDown = typeof(Application).GetProperty("IsShuttingDown", BindingFlags.Static | BindingFlags.NonPublic);

	public static LicenseInfo License { get; private set; } = new LicenseInfo();

	public static bool Exiting { get; private set; }

	public static bool TrayStart { get; private set; }

	public static bool ShuttingDown
	{
		get
		{
			if (Exiting)
			{
				return true;
			}
			Application current = Application.Current;
			if (current == null)
			{
				return true;
			}
			try
			{
				if (((DispatcherObject)current).Dispatcher.HasShutdownStarted)
				{
					return true;
				}
			}
			catch
			{
				return true;
			}
			try
			{
				object obj2 = WpfShuttingDown?.GetValue(null);
				return obj2 is bool && (bool)obj2;
			}
			catch
			{
				return false;
			}
		}
	}

	public static event Action? LicenseChanged;

	public static void SetLicense(LicenseInfo info)
	{
		License = info;
		LicenseChanged?.Invoke();
		try
		{
			ContextMenuService.Sync(PresetStore.MergeFactory());
		}
		catch
		{
		}
		try
		{
			Application current = Application.Current;
			if (current != null)
			{
				((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)new Action(ChatHub.ApplyLicence), Array.Empty<object>());
			}
		}
		catch
		{
		}
	}

	public static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
	}

	internal static string MakeSamplePdf()
	{
		GlobalFontSettings.UseWindowsFontsUnderWindows = true;
		string text = Path.Combine(Path.GetTempPath(), "sunder_uishot_sample.pdf");
		PdfDocument pdfDocument = new PdfDocument();
		PdfPage pdfPage = pdfDocument.AddPage();
		pdfPage.Width = XUnit.FromMillimeter(148.0);
		pdfPage.Height = XUnit.FromMillimeter(105.0);
		using (XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage))
		{
			double point = pdfPage.Width.Point;
			double point2 = pdfPage.Height.Point;
			XLinearGradientBrush brush = new XLinearGradientBrush(new XPoint(0.0, 0.0), new XPoint(point, point2), XColor.FromArgb(37, 99, 235), XColor.FromArgb(124, 58, 237));
			xGraphics.DrawRectangle(brush, 0.0, 0.0, point, point2);
			xGraphics.DrawRoundedRectangle(new XSolidBrush(XColor.FromArgb(255, 255, 255)), 18.0, 18.0, point - 36.0, point2 - 36.0, 14.0, 14.0);
			XFont font = new XFont("Arial", 22.0, XFontStyleEx.Bold);
			XFont font2 = new XFont("Arial", 11.0, XFontStyleEx.Regular);
			xGraphics.DrawString("Sunder Printing Press", font, new XSolidBrush(XColor.FromArgb(29, 29, 31)), new XRect(0.0, point2 * 0.3, point, 30.0), XStringFormats.Center);
			xGraphics.DrawString("Premium offset · packaging · design", font2, new XSolidBrush(XColor.FromArgb(110, 110, 115)), new XRect(0.0, point2 * 0.3 + 34.0, point, 20.0), XStringFormats.Center);
			XColor[] array = new XColor[4]
			{
				XColor.FromArgb(0, 174, 239),
				XColor.FromArgb(236, 0, 140),
				XColor.FromArgb(255, 242, 0),
				XColor.FromArgb(35, 31, 32)
			};
			for (int i = 0; i < 4; i++)
			{
				xGraphics.DrawRectangle(new XSolidBrush(array[i]), 26 + i * 24, point2 - 40.0, 20.0, 10.0);
			}
		}
		pdfDocument.Save(text);
		return text;
	}

	private static void HarnessFolders()
	{
		Drafts.UseFolder(Path.Combine(Path.GetTempPath(), "SunderAI-harness-drafts-" + Environment.ProcessId));
		string dir = Path.Combine(Path.GetTempPath(), "SunderAI-harness-settings-" + Environment.ProcessId);
		try
		{
			Directory.CreateDirectory(dir);
			if (File.Exists(AppSettingsStore.FilePath))
			{
				File.Copy(AppSettingsStore.FilePath, Path.Combine(dir, "settings.json"), overwrite: true);
			}
			AppSettingsStore.UseFolder(dir);
			AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) =>
			{
				try
				{
					Directory.Delete(dir, recursive: true);
				}
				catch
				{
				}
			};
		}
		catch
		{
		}
	}

	private void RunPresetHeadless(string presetId, string inputPdf, string? outDir = null, string? name = null)
	{
		string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");
		string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
		LicenseInfo info = new LicenseManager(dataDir, "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n").GetInfo();
		if (info.State != LicenseState.Active && info.State != LicenseState.Demo)
		{
			PromptWindow.Info(null, "PrintJi", "Open PrintJi once and activate the licence — after that the right-click menu works from anywhere.");
			Shutdown();
			return;
		}
		if (!info.HasFeature("ctxmenu"))
		{
			ContextMenuService.Remove();
			PromptWindow.Info(null, "PrintJi", "The right-click tools are not included in your plan.\nCall Sunder AI Labs to enable them.");
			Shutdown();
			return;
		}
		License = info;
		Telemetry.Start(version, "preset");
		List<Preset> list = PresetStore.MergeFactory();
		Preset preset = list.FirstOrDefault((Preset p) => p.Id == presetId) ?? list.FirstOrDefault((Preset p) => string.Equals(p.Name, presetId, StringComparison.OrdinalIgnoreCase));
		if (preset == null)
		{
			ContextMenuService.Sync(list);
			PromptWindow.Info(null, "PrintJi", "This preset no longer exists. The right-click menu has been refreshed — try again.");
			Shutdown();
			return;
		}
		string text = PresetRunner.ModuleIdFor(preset);
		if (!PresetRunner.LicenceAllows(info, text))
		{
			PromptWindow.Info(null, "PrintJi", "Your licence does not include the " + text + " module used by this preset.\nCall Sunder AI Labs to add it.");
			Shutdown();
			return;
		}
		List<string> list2 = ExpandInputs(inputPdf);
		bool flag = list2.Count != 1 || outDir != null || name != null;
		if (list2.Count == 0)
		{
			PromptWindow.Info(null, "PrintJi", "No PDF files were found at:\n" + inputPdf);
			Environment.Exit(1);
			return;
		}
		RunPresetWindow runPresetWindow = (RunPresetWindow)(MainWindow = (flag ? new RunPresetWindow(preset, list2, new PresetRunner.RunOptions
		{
			OutDir = outDir,
			NamePattern = name,
			Source = "cli"
		}) : new RunPresetWindow(preset, list2[0])));
		TrySetShutdownMode(ShutdownMode.OnMainWindowClose);
		runPresetWindow.Show();
	}

	internal static List<string> ExpandInputs(string input)
	{
		try
		{
			if (Directory.Exists(input))
			{
				return Directory.GetFiles(input, "*.pdf", SearchOption.TopDirectoryOnly).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToList();
			}
			if (input.IndexOfAny(new char[2] { '*', '?' }) >= 0)
			{
				string directoryName = Path.GetDirectoryName(input);
				return Directory.GetFiles((directoryName != null && directoryName.Length > 0) ? directoryName : Environment.CurrentDirectory, Path.GetFileName(input), SearchOption.TopDirectoryOnly).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToList();
			}
		}
		catch
		{
			return new List<string>();
		}
		return new List<string> { input };
	}

	private async void FetchPackHeadless(string which)
	{
		StreamWriter sw = new StreamWriter(TempFiles.In("pack_fetch.log"), append: false)
		{
			AutoFlush = true
		};
		Progress<string> progress = new Progress<string>((string s) =>
		{
			sw.WriteLine($"{DateTime.Now:HH:mm:ss}  {s}");
		});
		(bool, string) tuple2;
		try
		{
			string text = which.ToLowerInvariant();
			(bool, string) tuple;
			if (text == "sr")
			{
				tuple = await AiFixEngine.EnsureSrAsync(progress, force: true);
			}
			else
			{
				tuple = ((!(text == "face")) ? (await VdpEngine.EnsureEngineAsync(progress, force: true)) : (await AiFixEngine.EnsureFaceAsync(progress, force: true)));
			}
			tuple2 = tuple;
		}
		catch (Exception ex)
		{
			tuple2 = (false, ex.Message);
		}
		sw.WriteLine((tuple2.Item1 ? "OK " : "FAIL ") + tuple2.Item2);
		sw.Dispose();
		Environment.Exit((!tuple2.Item1) ? 1 : 0);
	}

	private void ReportCrash(string where, Exception? ex)
	{
		try
		{
			if (ex != null && ++_crashReports <= 5)
			{
				string text = CrashLine(ex);
				Telemetry.Log("crash", where, (text.Length > 185) ? text.Substring(0, 185) : text);
				Telemetry.FlushNow(3500);
				if (where == "fatal" && NativePin.IsLoadFailure(ex))
				{
					NativePin.RestartAfterCrash(TrayStart);
				}
			}
		}
		catch
		{
		}
	}

	internal static string CrashLine(Exception ex)
	{
		string text = "";
		List<string> list = new List<string>();
		string[] array = (ex.StackTrace ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			int num = text2.IndexOf(" in ", StringComparison.Ordinal);
			if (num > 0)
			{
				text2 = text2.Substring(0, num);
			}
			if (text2.StartsWith("at ", StringComparison.Ordinal))
			{
				text2 = text2.Substring(3);
			}
			if (text2.Length != 0)
			{
				if (text2.StartsWith("SunderImpose.", StringComparison.Ordinal))
				{
					text = text2.Substring("SunderImpose.".Length);
					break;
				}
				if (list.Count < 2)
				{
					list.Add((text2.Length > 70) ? text2.Substring(0, 70) : text2);
				}
			}
		}
		string text3 = ex.GetType().Name;
		string text4 = NativePin.WhatWasMissing(ex);
		if (text4.Length > 0)
		{
			text3 = text3 + " [" + text4 + "]";
		}
		Exception innerException = ex.InnerException;
		if (innerException != null)
		{
			text3 = text3 + " <- " + innerException.GetType().Name;
		}
		Thread currentThread = Thread.CurrentThread;
		bool flag = false;
		try
		{
			Application current = Application.Current;
			flag = ((current != null) ? ((DispatcherObject)current).Dispatcher.Thread : null) == currentThread;
		}
		catch
		{
		}
		string text5 = (flag ? "" : (" on " + ((!string.IsNullOrEmpty(currentThread.Name)) ? currentThread.Name : (currentThread.IsThreadPoolThread ? "pool" : "thread"))));
		string text6 = text3 + text5 + ": " + (ex.Message ?? "").Split('\n')[0].Trim();
		if (text.Length > 0)
		{
			text6 = text6 + " @ " + text;
		}
		else if (list.Count > 0)
		{
			text6 = text6 + " @@ " + string.Join(" < ", list);
		}
		return text6;
	}

	private static void RenderDialogs(string dir, Action<IReadOnlyList<(string Name, Func<Window> Make)>>? audit = null)
	{
		//IL_0f3a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f59: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f5e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f81: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Directory.CreateDirectory(dir);
			string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");
			LicenseManager mgr = new LicenseManager(dataDir, "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n");
			HttpLicenseServer server = new HttpLicenseServer("https://printji.in/impose/api", "render");
			LanChat shopChat = null;
			LanChat emptyChat = null;
			string assets = Path.Combine(Path.GetTempPath(), "SunderAI", "render_assets");
			Directory.CreateDirectory(assets);
			(string, Func<Window>)[] array = new (string, Func<Window>)[73]
			{
				("prompt", () => new PromptWindow("Delete this preset?", "\"Visiting card 20-up\" will be removed from this PC and from the right-click menu. Your cloud backup keeps a copy.", "Delete", "Cancel")),
				("license", () => new LicenseWindow()),
				("activation", () => new ActivationWindow(mgr, server)),
				("activation-earlybird", () => ActivationWindow.ForRender(mgr, server, offer: true)),
				("earlybird-form", () => EarlyBirdWindow.ForRender(1)),
				("earlybird-code", () => EarlyBirdWindow.ForRender(2)),
				("earlybird-code-wait", () => EarlyBirdWindow.ForRender(4)),
				("earlybird-done", () => EarlyBirdWindow.ForRender(3)),
				("license-offer", () => LicenseWindow.ForRenderOffer()),
				("help-en", () => MakeHelp("en")),
				("help-hi", () => MakeHelp("hi")),
				("chat-slim-people", () => MakeChat(compact: true, onConv: false)),
				("chat-slim-conv", () => MakeChat(compact: true, onConv: true)),
				("chat-slim-everyone", () => MakeChat(compact: true, onConv: true, tasks: false, empty: false, "*")),
				("chat-slim-conv-new", () => MakeChat(compact: true, onConv: true, tasks: false, empty: false, "p2")),
				("chat-slim-tasks", () => MakeChat(compact: true, onConv: false, tasks: true)),
				("chat-full", () => MakeChat(compact: false, onConv: true)),
				("chat-popup", () => ChatPopup.ForRender(new ChatMessage
				{
					FromName = "Rahul (Design)",
					Text = "Bhai ye job aaj hi chahiye",
					AtUtc = DateTime.UtcNow
				}, new ChatMessage
				{
					FromName = "Rahul (Design)",
					Text = "cards_20up_12x18.cdr",
					AtUtc = DateTime.UtcNow,
					LinkPath = "\\\\PRESS-PC\\Jobs\\2026\\September\\cards_20up_12x18.cdr",
					LinkName = "cards_20up_12x18.cdr"
				})),
				("chat-popup-picture", () => ChatPopup.ForRender(new ChatMessage
				{
					FromName = "Rahul (Design)",
					Text = "ye dekh, proof aisa aa raha hai",
					AtUtc = DateTime.UtcNow
				}, new ChatMessage
				{
					FromName = "Rahul (Design)",
					FileName = "screenshot_20260908_161204.png",
					FilePath = FakeShot(assets),
					AtUtc = DateTime.UtcNow
				})),
				("shop-settings", () =>
				{
					MakeChat(compact: true, onConv: false);
					LanChat.Main.TestSetShop("me", "Renu", "admin", 3);
					return ShopSettingsWindow.ForRender(LanChat.Main);
				}),
				("chat-empty-people", () => MakeChat(compact: true, onConv: false, tasks: false, empty: true)),
				("chat-empty-everyone", () => MakeChat(compact: true, onConv: true, tasks: false, empty: true, "*")),
				("cust-slim-list", () => MakeCust(compact: true, onRecord: false)),
				("cust-slim-record", () => MakeCust(compact: true, onRecord: true)),
				("cust-full", () => MakeCust(compact: false, onRecord: true)),
				("cust-new-similar", () =>
				{
					MakeCust(compact: true, onRecord: false);
					return CustomerDialog.ForRender(CustNotes.Main, "M/s Sharma Stationery", "", "0981101 2345");
				}),
				("cust-order", () =>
				{
					MakeCust(compact: true, onRecord: false);
					return OrderDialog.ForRender(CustNotes.Main, "cust-sharma");
				}),
				("backup-viewer", () =>
				{
					if (shopChat == null)
					{
						MakeChat(compact: true, onConv: false);
					}
					string text2 = Path.Combine(Path.GetTempPath(), "SunderAI", "render_backup_" + Guid.NewGuid().ToString("N").Substring(0, 6));
					Directory.CreateDirectory(text2);
					ChatBackupStore backup = new ChatBackupStore("http://127.0.0.1:9", "RENDER-ONLY", "fp", "me", shopChat, text2);
					DateTime lastUtc = DateTime.UtcNow.AddDays(-40.0);
					List<ChatBackupStore.Person> people = new List<ChatBackupStore.Person>
					{
						new ChatBackupStore.Person
						{
							Id = "me",
							Name = "Renu",
							Lines = 1840,
							LastUtc = DateTime.UtcNow
						},
						new ChatBackupStore.Person
						{
							Id = "p1",
							Name = "Rahul (Design)",
							Lines = 1212,
							LastUtc = DateTime.UtcNow.AddHours(-2.0)
						},
						new ChatBackupStore.Person
						{
							Id = "old-pc",
							Name = "Counter (old PC)",
							Lines = 486,
							LastUtc = lastUtc
						}
					};
					List<ChatMessage> history = new List<ChatMessage>
					{
						new ChatMessage
						{
							Conv = "me",
							FromId = "old-pc",
							FromName = "Counter (old PC)",
							Text = "Sharma ji ka advance ₹2,000 cash mila",
							AtUtc = lastUtc.AddHours(-3.0),
							Mine = true,
							Id = "b1",
							FromBackup = true
						},
						new ChatMessage
						{
							Conv = "me",
							FromId = "me",
							FromName = "Renu",
							Text = "Theek hai, bill me likh dena",
							AtUtc = lastUtc.AddHours(-2.9),
							Mine = false,
							Id = "b2",
							FromBackup = true
						},
						new ChatMessage
						{
							Conv = "me",
							FromId = "old-pc",
							FromName = "Counter (old PC)",
							FileName = "sharma_quote.pdf",
							AtUtc = lastUtc.AddHours(-2.0),
							Mine = true,
							Id = "b3",
							FromBackup = true
						},
						new ChatMessage
						{
							Conv = "me",
							FromId = "old-pc",
							FromName = "Counter (old PC)",
							Text = "cards_final.cdr",
							LinkPath = "\\\\DESIGN-PC\\Jobs\\sharma\\cards_final.cdr",
							LinkName = "cards_final.cdr",
							AtUtc = lastUtc.AddHours(-1.0),
							Mine = true,
							Id = "b4",
							FromBackup = true
						},
						new ChatMessage
						{
							Conv = "*",
							FromId = "old-pc",
							FromName = "Counter (old PC)",
							Text = "Aaj 6 baje tak dukaan khuli hai",
							AtUtc = lastUtc.AddDays(-1.0),
							Mine = true,
							Id = "b5",
							FromBackup = true
						}
					};
					return BackupViewerWindow.ForRender(backup, people, "old-pc", history);
				}),
				("about", () => new AboutWindow()),
				("packs", () => new EnginePacksWindow()),
				("feedback", () => FeedbackWindow.ForRender(mine: false, MakeSamplePdf())),
				("feedback-empty", () => FeedbackWindow.ForRender(mine: false)),
				("feedback-mine", () => FeedbackWindow.ForRender(mine: true)),
				("privacy", () => PrivacyWindow.ForRender()),
				("restore-cloud", () => new RestoreCloudWindow()),
				("update", () => new UpdateWindow()),
				("ctx-resize", () => new CtxOpsWindow("resize", new List<string> { "C:\\Jobs\\cards_20up.pdf", "C:\\Jobs\\labels.pdf" })),
				("ctx-split", () => new CtxOpsWindow("split", new List<string> { "C:\\Jobs\\school_diary.pdf" })),
				("ctx-rotate", () => new CtxOpsWindow("rotatepick", new List<string> { "C:\\Jobs\\duplex_scan.pdf" })),
				("ctx-running", () =>
				{
					CtxOpsWindow.RenderOnly = true;
					return new CtxOpsWindow("merge", new List<string> { "C:\\Jobs\\New Mobile Gallery.pdf", "C:\\Jobs\\Veer Ji.pdf" });
				}),
				("run-preset", () => new RunPresetWindow(new Preset
				{
					Id = "p",
					Name = "Cards 24-up (13×19, duplex)",
					Mode = 0,
					Rows = 8.0,
					Columns = 3.0,
					Factory = true
				}, "C:\\Jobs\\cards_20up.pdf")),
				("rates", () => new RatesWindow(new RateCard
				{
					FirmName = "Sunder Printing Press"
				})),
				("pin", () => PinWindow.ForRender(set: true)),
				("pin-pattern", () => PinWindow.ForRender(set: true, "pattern")),
				("pin-unlock-pattern", () => PinWindow.ForRender(set: false, "pattern")),
				("prompt-long", () => new PromptWindow("Restore this backup?", "This PC's presets, rate card and settings will be replaced by the copy saved from PRESS-PC on 6 September 2026 at 4:12 pm.\n\nThe files here now are copied to a dated folder first, so nothing is lost — you can put them back from that folder at any time.\n\nPrintJi Chat keys are never restored: every PC keeps its own, so a restored PC still has to be trusted once from the other side. Nothing is sent anywhere while this runs.", "Restore", "Cancel")),
				("prompt-file-open", () => new PromptWindow("This file is open in another program", "“Sharma cards_SunderImposed.pdf” is open in another program — like Adobe Reader or CorelDRAW — so Windows will not let it be replaced right now.\n\nSave the new one as “Sharma cards_SunderImposed (2).pdf”? Or cancel, close the file there, and export again.", "Save with the new name", "Cancel")),
				("prompt-link-open", () =>
				{
					(string, string, string, string) tuple2 = FileInUse.Words(new (string, string)[1] { ("cards_20up_12x18.cdr", "CorelDRAW 2024") }, again: false, hindi: false);
					return new PromptWindow(tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4);
				}),
				("prompt-link-still", () =>
				{
					(string, string, string, string) tuple2 = FileInUse.Words(new (string, string)[2]
					{
						("cards_20up_12x18.cdr", "CorelDRAW 2024"),
						("Sharma letterhead.pdf", "Adobe Acrobat")
					}, again: true, hindi: false);
					return new PromptWindow(tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4);
				}),
				("prompt-link-open-hi", () =>
				{
					(string, string, string, string) tuple2 = FileInUse.Words(new (string, string)[1] { ("cards_20up_12x18.cdr", "CorelDRAW 2024") }, again: false, hindi: true);
					return new PromptWindow(tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4);
				}),
				("batch", () => BatchWindow.ForRender()),
				("hot-folders", () => HotFoldersWindow.ForRender()),
				("print-desk", () => PrintDeskWindow.ForRender()),
				("print-desk-empty", () => PrintDeskWindow.ForRender(empty: true)),
				("print-desk-setup", () => PdSetupWindow.ForRender()),
				("export-check", () => ExportCheckWindow.ForRender()),
				("global-settings", () => MakeGlobal(0, 120.0, atEnd: false)),
				("global-settings-end", () => MakeGlobal(0, 120.0, atEnd: true)),
				("global-settings-lines", () => MakeGlobal(3, 120.0, atEnd: true)),
				("global-settings-small", () => MakeGlobal(3, 560.0, atEnd: false)),
				("marks-panel", () => MakeMarks(120.0, "crop", empty: false)),
				("marks-panel-target", () => MakeMarks(120.0, "target", empty: false)),
				("marks-panel-bar", () => MakeMarks(120.0, "bar", empty: false)),
				("marks-panel-text", () => MakeMarks(120.0, "text", empty: false)),
				("marks-panel-code", () => MakeMarks(120.0, "code", empty: false)),
				("marks-panel-pic", () => MakeMarks(120.0, "pic", empty: false)),
				("marks-panel-perf", () => MakeMarks(120.0, "perf", empty: false)),
				("marks-panel-small", () => MakeMarks(560.0, "text", empty: false)),
				("marks-panel-empty", () => MakeMarks(120.0, "", empty: true)),
				("intro-1", () => MakeIntro(1.05)),
				("intro-2", () => MakeIntro(2.3)),
				("intro-3", () => MakeIntro(3.6)),
				("intro-4", () => MakeIntro(4.85))
			};
			if (audit != null)
			{
				List<(string, Func<Window>)> obj = new List<(string, Func<Window>)>(array)
				{
					("preferences", () => new PreferencesWindow()),
					("organize", () => new OrganizeWindow(new List<string> { MakeSamplePdf() })),
					("phones", () =>
					{
						MakeChat(compact: true, onConv: false);
						return PhonesWindow.ForRender(withCode: false);
					}),
					("phones-code", () =>
					{
						MakeChat(compact: true, onConv: false);
						return PhonesWindow.ForRender(withCode: true);
					}),
					("phones-notadmin", () =>
					{
						MakeChat(compact: true, onConv: false);
						return PhonesWindow.ForRender(withCode: false, admin: false);
					}),
					("security-p1", () =>
					{
						MakeChat(compact: true, onConv: false);
						return SecurityWindow.ForRender("p1");
					}),
					("security-everyone", () =>
					{
						MakeChat(compact: true, onConv: false);
						return SecurityWindow.ForRender("*");
					}),
					("box3d", () => new Box3DWindow(220.0, 160.0, 90.0)),
					("image-viewer", () => ImageViewer.ForRender(FakeShot(assets), "screenshot_20260908_161204.png"))
				};
				audit(obj);
				return;
			}
			array = array.Concat(new (string, Func<Window>)[1] { ("cust-full-tall", () =>
			{
				Window window2 = MakeCust(compact: false, onRecord: true);
				window2.Height = 1500.0;
				return window2;
			}) }).ToArray();
			string path = Path.Combine(dir, "render_log.txt");
			File.WriteAllText(path, "");
			(string, Func<Window>)[] array2 = array;
			for (int num = 0; num < array2.Length; num++)
			{
				var (text, func) = array2[num];
				try
				{
					Window window = func();
					if (!(window.Content is FrameworkElement frameworkElement))
					{
						File.AppendAllText(path, text + ": no content\n");
						continue;
					}
					double num2 = ((window.Width > 0.0) ? window.Width : 520.0);
					frameworkElement.Measure(new Size(num2, double.PositiveInfinity));
					double height;
					if (window.SizeToContent != SizeToContent.Height)
					{
						height = window.Height;
					}
					else
					{
						Size desiredSize = frameworkElement.DesiredSize;
						height = desiredSize.Height;
					}
					double num3 = height;
					frameworkElement.Arrange(new Rect(0.0, 0.0, num2, num3));
					frameworkElement.UpdateLayout();
					RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(num2 * 2.0), (int)(num3 * 2.0), 192.0, 192.0, PixelFormats.Pbgra32);
					renderTargetBitmap.Render(frameworkElement);
					PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
					pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
					using (FileStream stream = File.Create(Path.Combine(dir, text + ".png")))
					{
						pngBitmapEncoder.Save(stream);
					}
					window.Close();
					File.AppendAllText(path, text + ": ok " + num2 + "x" + num3 + "\n");
				}
				catch (Exception ex)
				{
					File.AppendAllText(path, text + ": FAIL " + ex?.ToString() + "\n");
				}
			}
			Window MakeChat(bool compact, bool onConv, bool tasks = false, bool empty = false, string? conv = null)
			{
				if (!empty)
				{
					if (shopChat != null)
					{
						LanChat.Main = shopChat;
					}
					if (shopChat == null)
					{
						string text2 = Path.Combine(Path.GetTempPath(), "SunderAI", "render_chat_" + Guid.NewGuid().ToString("N").Substring(0, 6));
						Directory.CreateDirectory(text2);
						DateTime utcNow = DateTime.UtcNow;
						string avatarHash = FakeAvatar(text2, "p1");
						File.WriteAllText(Path.Combine(text2, "roster.json"), JsonSerializer.Serialize(new[]
						{
							new
							{
								Id = "p1",
								Name = "Rahul (Design)",
								AvatarHash = avatarHash,
								PubKey = "x",
								SeenAnyUtc = utcNow,
								KeyChanged = false,
								OwnerId = ""
							},
							new
							{
								Id = "p2",
								Name = "Press — Ryobi",
								AvatarHash = "",
								PubKey = "x",
								SeenAnyUtc = utcNow.AddHours(-3.0),
								KeyChanged = false,
								OwnerId = ""
							},
							new
							{
								Id = "p3",
								Name = "Counter",
								AvatarHash = "",
								PubKey = "",
								SeenAnyUtc = utcNow.AddDays(-2.0),
								KeyChanged = false,
								OwnerId = ""
							},
							new
							{
								Id = "ph-raju",
								Name = "Raju (Delivery)",
								AvatarHash = "",
								PubKey = "x",
								SeenAnyUtc = utcNow.AddMinutes(-40.0),
								KeyChanged = false,
								OwnerId = "mu1"
							}
						}));
						List<ChatMessage> value = new List<ChatMessage>
						{
							new ChatMessage
							{
								Conv = "p1",
								FromId = "p1",
								FromName = "Rahul (Design)",
								Text = "Bhai 500 cards ka job ready hai, 12x18 pe 20-up laga du?",
								AtUtc = utcNow.AddDays(-1.0).AddMinutes(-9.0),
								Id = "a",
								E2E = true
							},
							new ChatMessage
							{
								Conv = "p1",
								FromId = "me",
								FromName = "Me",
								Text = "Haan, duplex — back side flip check kar lena",
								AtUtc = utcNow.AddMinutes(-7.0),
								Id = "b",
								Mine = true,
								E2E = true,
								Ack = 2
							},
							new ChatMessage
							{
								Conv = "p1",
								FromId = "p1",
								FromName = "Rahul (Design)",
								FileName = "cards_20up_12x18.pdf",
								FilePath = "C:\\x\\cards_20up_12x18.pdf",
								AtUtc = utcNow.AddMinutes(-2.0),
								Id = "c",
								E2E = true
							},
							new ChatMessage
							{
								Conv = "p1",
								FromId = "me",
								FromName = "Me",
								Text = "Isko aaj hi plate pe bhej dena",
								AtUtc = utcNow.AddMinutes(-1.0),
								Id = "d",
								Mine = true,
								E2E = true,
								Ack = 1,
								ReplyTo = "c",
								ReplyText = "\ud83d\udcc4 cards_20up_12x18.pdf",
								ReplyName = "Rahul (Design)"
							},
							new ChatMessage
							{
								Conv = "p1",
								FromId = "p1",
								FromName = "Rahul (Design)",
								Text = "Rate card 2026 — 130 gsm art paper: https://sunderprinting.press/impose",
								AtUtc = utcNow,
								Id = "e",
								E2E = true,
								ForwardFrom = "Counter"
							},
							new ChatMessage
							{
								Conv = "p1",
								FromId = "p1",
								FromName = "Rahul (Design)",
								FileName = "screenshot_20260908_161204.png",
								FilePath = FakeShot(text2),
								AtUtc = utcNow,
								Id = "g",
								E2E = true
							}
						};
						File.WriteAllText(Path.Combine(text2, "c_p1.json"), JsonSerializer.Serialize(value));
						File.WriteAllText(Path.Combine(text2, "unread.json"), "{\"p1\":2,\"*\":1}");
						List<TaskItem> value2 = new List<TaskItem>
						{
							new TaskItem
							{
								Id = "t1",
								Title = "500 visiting cards, duplex, 12×18",
								Note = "Customer wants it by 4 pm",
								FromId = "p1",
								FromName = "Rahul (Design)",
								ToId = "me",
								ToName = "Renu",
								Status = "pending",
								CreatedUtc = utcNow.AddMinutes(-40.0),
								UpdatedUtc = utcNow.AddMinutes(-40.0),
								Log = 
								{
									new TaskLog
									{
										AtUtc = utcNow.AddMinutes(-40.0),
										ById = "p1",
										ByName = "Rahul (Design)",
										Status = "created"
									}
								}
							},
							new TaskItem
							{
								Id = "t2",
								Title = "Plates for the school diary — 4 forms",
								FromId = "me",
								FromName = "Renu",
								ToId = "p2",
								ToName = "Press — Ryobi",
								Status = "inprogress",
								CreatedUtc = utcNow.AddHours(-3.0),
								UpdatedUtc = utcNow.AddHours(-1.0),
								Log = 
								{
									new TaskLog
									{
										AtUtc = utcNow.AddHours(-3.0),
										ById = "me",
										ByName = "Renu",
										Status = "created"
									},
									new TaskLog
									{
										AtUtc = utcNow.AddHours(-1.0),
										ById = "p2",
										ByName = "Press — Ryobi",
										Status = "inprogress"
									}
								}
							},
							new TaskItem
							{
								Id = "t3",
								Title = "Order 130 gsm art paper, 20 reams",
								FromId = "me",
								FromName = "Renu",
								ToId = "me",
								ToName = "Renu",
								Status = "done",
								CreatedUtc = utcNow.AddDays(-1.0),
								UpdatedUtc = utcNow.AddHours(-5.0),
								DoneUtc = utcNow.AddHours(-5.0),
								Log = 
								{
									new TaskLog
									{
										AtUtc = utcNow.AddDays(-1.0),
										ById = "me",
										ByName = "Renu",
										Status = "created"
									},
									new TaskLog
									{
										AtUtc = utcNow.AddHours(-5.0),
										ById = "me",
										ByName = "Renu",
										Status = "done"
									}
								}
							}
						};
						File.WriteAllText(Path.Combine(text2, "tasks.json"), JsonSerializer.Serialize(value2));
						LanChat lanChat = new LanChat("RENDER-ONLY", "me", "Renu", text2, text2, loopbackTest: true, 47999);
						LanChat.Main = (shopChat = lanChat);
						TaskStore.Init(text2);
					}
					ChatWindow chatWindow = new ChatWindow();
					chatWindow.RenderPrep(compact, onConv, tasks, conv);
					return chatWindow;
				}
				if (emptyChat == null)
				{
					string text3 = Path.Combine(Path.GetTempPath(), "SunderAI", "render_empty_" + Guid.NewGuid().ToString("N").Substring(0, 6));
					Directory.CreateDirectory(text3);
					emptyChat = new LanChat("RENDER-ONLY", "me", "Renu", text3, text3, loopbackTest: true, 47998);
				}
				LanChat.Main = emptyChat;
				ChatWindow chatWindow2 = new ChatWindow();
				chatWindow2.RenderPrep(compact, onConv, tasks, conv);
				return chatWindow2;
			}
			Window MakeCust(bool compact, bool onRecord)
			{
				if (shopChat == null)
				{
					MakeChat(compact: true, onConv: false);
				}
				LanChat.Main = shopChat;
				long seq;
				string fy;
				if (CustNotes.Main == null)
				{
					string dir2 = Path.Combine(Path.GetTempPath(), "SunderAI", "render_notes_" + Guid.NewGuid().ToString("N").Substring(0, 6));
					CustNotesStore custNotesStore = new CustNotesStore("http://127.0.0.1:9", "RENDER-ONLY", "fp", "me", "Renu", dir2);
					DateTime now = DateTime.UtcNow;
					seq = 0L;
					CnFile cnFile = new CnFile
					{
						fid = "shot00000001",
						name = "whatsapp_sample.png",
						size = 184320L
					};
					List<CnEvent> list = new List<CnEvent>
					{
						E("cust", "cust-sharma", "me", "Renu", now.AddDays(-3.0), new CnBody
						{
							name = "Sharma Stationers",
							firm = "Sharma & Sons",
							mob = "+91 98110 12345"
						}),
						E("cust", "cust-gupta", "p1", "Rahul (Design)", now.AddDays(-9.0), new CnBody
						{
							name = "Gupta Offset",
							firm = "Gupta Printers Pvt Ltd",
							mob = "98765 00000"
						}),
						E("cust", "cust-verma", "me", "Renu", now.AddDays(-20.0), new CnBody
						{
							name = "Verma Traders",
							mob = "99100 22233"
						}),
						E("cust", "cust-anand", "p2", "Press — Ryobi", now.AddDays(-30.0), new CnBody
						{
							name = "Anand Printing Works",
							firm = "Anand PW"
						}),
						E("note", "cust-sharma", "p1", "Rahul (Design)", now.AddDays(-2.0).AddHours(-3.0), new CnBody
						{
							text = "Customer wants 500 visiting cards, 350 gsm matt lam. Sample came on WhatsApp.",
							files = { cnFile }
						}),
						E("note", "cust-sharma", "me", "Renu", now.AddDays(-1.0).AddHours(-2.0), new CnBody
						{
							text = "Rate given ₹650 for 500. Delivery Friday."
						}),
						E("order", "cust-sharma", "me", "Renu", now.AddDays(-1.0).AddHours(-1.0), new CnBody
						{
							oname = "Visiting cards",
							item = "350 gsm, matt lamination",
							qty = "500",
							det = "Both sides, 90 × 55 mm. Deliver Friday.",
							print = "digital",
							wid = "p2",
							wname = "Press — Ryobi",
							links = 
							{
								new CnLink
								{
									path = "\\\\DESIGN-PC\\Jobs\\sharma\\cards_print.pdf",
									name = "cards_print.pdf"
								}
							}
						}),
						E("note", "cust-sharma", "me", "Renu", now.AddHours(-3.0), new CnBody
						{
							text = "Customer asked for 1000 instead — rate ₹1,050"
						}),
						E("strike", "cust-sharma", "me", "Renu", now.AddHours(-2.0), new CnBody(), "ev8"),
						E("note", "cust-sharma", "p1", "Rahul (Design)", now.AddHours(-1.0), new CnBody
						{
							text = "Proof approved ✔ — https://sunderprinting.press/proof/8842"
						}),
						E("assign", "cust-sharma", "p1", "Rahul (Design)", now.AddMinutes(-40.0), new CnBody
						{
							wid = "me",
							wname = "Renu"
						}, "ev7"),
						E("note", "cust-gupta", "p2", "Press — Ryobi", now.AddDays(-1.0), new CnBody
						{
							text = "Plates ready for the calendar job."
						}),
						E("note", "cust-gupta", "p1", "Rahul (Design)", now.AddHours(-5.0), new CnBody
						{
							text = "Gupta ji called — wants the proof by evening."
						}),
						E("order", "cust-verma", "me", "Renu", now.AddDays(-5.0), new CnBody
						{
							oname = "Diwali calendar",
							item = "Wall calendar, 12 sheets, 170 gsm art",
							qty = "2000",
							det = "Wire-O binding. Advance ₹10,000 received.",
							print = "offset"
						})
					};
					fy = LedgerMath.Fy(Day(now));
					list.Add(E("shop", "shop-settings", "me", "Renu", now.AddDays(-40.0), new CnBody
					{
						shop = new CnShop
						{
							name = "Sunder Printing Press",
							addr = "Shop 12, Railway Road, Karnal",
							phone = "98110 12345",
							gstin = "06ABCDE1234F1Z5",
							pfx = "SPP",
							foot = "Thank you! Printed goods cannot be returned.",
							paper = "80",
							taxm = "excl",
							upi = "sunderprinting@okicici"
						}
					}));
					(string, string, long, string)[] array3 = new (string, string, long, string)[6]
					{
						("i1", "Visiting cards 350 gsm matt", 130L, "pcs"),
						("i2", "Letterhead A4 100 gsm", 90L, "pcs"),
						("i3", "Flex banner", 1800L, "sq ft"),
						("i4", "Wedding cards", 4500L, "pcs"),
						("i5", "Photocopy B/W", 200L, "page"),
						("i6", "Lamination A4", 2000L, "pcs")
					};
					for (int i = 0; i < array3.Length; i++)
					{
						var (iid, n, r, u) = array3[i];
						list.Add(E("item", "shop-settings", "me", "Renu", now.AddDays(-39.0), new CnBody
						{
							itm = new CnItem
							{
								iid = iid,
								n = n,
								r = r,
								u = u,
								tx = 1800,
								h = "4911"
							}
						}));
					}
					list.Add(E("adj", "cust-sharma", "me", "Renu", now.AddMinutes(-35.0), new CnBody
					{
						adj = new CnAdj
						{
							amt = 450000L,
							side = "dr",
							atype = "open",
							date = Day(now.AddDays(-3.0)),
							note = "Old khata till August"
						}
					}));
					list.Add(Numbered(E("bill", "cust-sharma", "me", "Renu", now.AddMinutes(-30.0), new CnBody
					{
						bill = Bill(now.AddMinutes(-30.0), "excl", new CnLine[2]
						{
							Ln("Visiting cards 350 gsm matt", "500", 130L),
							Ln("Letterhead A4 100 gsm", "1000", 90L)
						}, new CnPaid[1]
						{
							new CnPaid
							{
								m = "upi",
								a = 50000L,
								@ref = "4521"
							}
						})
					}), 41L));
					CnEvent cnEvent = Numbered(E("bill", "cust-sharma", "p1", "Rahul (Design)", now.AddMinutes(-25.0), new CnBody
					{
						bill = Bill(now.AddMinutes(-25.0), "excl", new CnLine[1] { Ln("Visiting cards 350 gsm matt", "500", 150L) }, Array.Empty<CnPaid>())
					}), 42L);
					list.Add(cnEvent);
					list.Add(E("void", "cust-sharma", "p1", "Rahul (Design)", now.AddMinutes(-24.0), new CnBody
					{
						why = "Rate was wrong — billed again as 41"
					}, cnEvent.Eid));
					list.Add(Numbered(E("pay", "cust-sharma", "me", "Renu", now.AddMinutes(-10.0), new CnBody
					{
						pay = new CnPay
						{
							amt = 200000L,
							mode = "cash",
							date = Day(now),
							pfx = "SPP",
							note = "Paid at the counter"
						}
					}), 12L));
					list.Add(Numbered(E("bill", "cust-verma", "me", "Renu", now.AddDays(-5.0).AddMinutes(3.0), new CnBody
					{
						bill = Bill(now.AddDays(-5.0), "excl", new CnLine[1] { Ln("Wall calendar 12 sheets 170 gsm", "2000", 3500L) }, new CnPaid[1]
						{
							new CnPaid
							{
								m = "bank",
								a = 1000000L,
								@ref = "NEFT 8841"
							}
						})
					}), 38L));
					list.Add(Numbered(E("bill", "walkin-sales", "me", "Renu", now.AddHours(-2.0), new CnBody
					{
						bill = ((Func<CnBill>)(() =>
						{
							CnBill cnBill = Bill(now.AddHours(-2.0), "", new CnLine[1] { Ln("Photocopy B/W", "130", 200L, 0, "page", "") }, new CnPaid[1]
							{
								new CnPaid
								{
									m = "cash",
									a = 26000L
								}
							});
							cnBill.cname = "Ramesh";
							return cnBill;
						}))()
					}), 39L));
					list.Add(Numbered(E("bill", "walkin-sales", "p2", "Press — Ryobi", now.AddHours(-1.0), new CnBody
					{
						bill = Bill(now.AddHours(-1.0), "excl", new CnLine[1] { Ln("Lamination A4", "4", 2000L) }, new CnPaid[1]
						{
							new CnPaid
							{
								m = "upi",
								a = 9400L
							}
						})
					}), 40L));
					custNotesStore.SeedForRender(list, new string[3] { "cust-sharma", "cust-verma", "cust-anand" });
					custNotesStore.SeedFile(cnFile, FakeShot(assets));
					custNotesStore.SeedAdmin(admin: true);
					CustNotes.Main = custNotesStore;
				}
				ChatWindow chatWindow = new ChatWindow();
				chatWindow.RenderPrepCustomers(compact, onRecord, "cust-sharma");
				return chatWindow;
				CnEvent E(string kind, string cid, string author, string by, DateTime at, CnBody body, string refId = "")
				{
					body.by = by;
					seq++;
					return new CnEvent
					{
						Seq = seq,
						Eid = "ev" + seq,
						Kind = kind,
						Cid = cid,
						Ref = refId,
						Author = author,
						AtUtc = at,
						Body = body
					};
				}
				CnEvent Numbered(CnEvent e, long no)
				{
					e.No = no;
					e.Fy = fy;
					return e;
				}
			}
		}
		catch (Exception ex2)
		{
			try
			{
				File.WriteAllText(Path.Combine(dir, "render_log.txt"), "SETUP FAIL " + ex2);
			}
			catch
			{
			}
		}
		static CnBill Bill(DateTime at, string taxm, IEnumerable<CnLine> lines, params CnPaid[] paid)
		{
			CnBill cnBill = new CnBill
			{
				date = Day(at),
				taxm = taxm,
				pfx = "SPP",
				lines = lines.ToList(),
				paid = paid.ToList()
			};
			LedgerMath.Compute(cnBill);
			return cnBill;
		}
		static string Day(DateTime utc)
		{
			return utc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		}
		static string FakeAvatar(string path2, string peerId)
		{
			//IL_0081: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				LinearGradientBrush brush = new LinearGradientBrush(Color.FromRgb(247, 165, 92), Color.FromRgb(217, 83, 79), 45.0);
				SolidColorBrush brush2 = new SolidColorBrush(Color.FromRgb(byte.MaxValue, 241, 230));
				drawingContext.DrawRectangle(brush, null, new Rect(0.0, 0.0, 96.0, 96.0));
				drawingContext.DrawEllipse(brush2, null, new Point(48.0, 38.0), 17.0, 17.0);
				drawingContext.DrawEllipse(brush2, null, new Point(48.0, 96.0), 34.0, 30.0);
			}
			RenderTargetBitmap renderTargetBitmap2 = new RenderTargetBitmap(96, 96, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap2.Render(drawingVisual);
			JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
			{
				QualityLevel = 85
			};
			jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap2));
			using MemoryStream memoryStream = new MemoryStream();
			jpegBitmapEncoder.Save(memoryStream);
			byte[] array3 = memoryStream.ToArray();
			string text2 = Convert.ToHexString(SHA256.HashData(array3)).Substring(0, 8);
			File.WriteAllBytes(Path.Combine(path2, "av_" + peerId + "_" + text2 + ".jpg"), array3);
			return text2;
		}
		static string FakeShot(string path2)
		{
			//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f1: Unknown result type (might be due to invalid IL or missing references)
			//IL_012e: Unknown result type (might be due to invalid IL or missing references)
			//IL_016c: Unknown result type (might be due to invalid IL or missing references)
			string text2 = Path.Combine(path2, "screenshot_20260908_161204.png");
			if (File.Exists(text2))
			{
				return text2;
			}
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(243, 244, 247));
				Pen pen = new Pen(new SolidColorBrush(Color.FromArgb(48, 0, 0, 0)), 1.0);
				SolidColorBrush brush2 = new SolidColorBrush(Color.FromRgb(213, 216, 222));
				SolidColorBrush brush3 = new SolidColorBrush(Color.FromRgb(10, 132, byte.MaxValue));
				drawingContext.DrawRectangle(brush, null, new Rect(0.0, 0.0, 640.0, 400.0));
				drawingContext.DrawRectangle(Brushes.White, pen, new Rect(24.0, 24.0, 592.0, 352.0));
				for (int i = 0; i < 6; i++)
				{
					drawingContext.DrawRectangle(brush2, null, new Rect(48.0, (double)(60 + i * 44), (double)(300 + i % 3 * 80), 14.0));
				}
				drawingContext.DrawRectangle(brush3, null, new Rect(48.0, 330.0, 120.0, 30.0));
			}
			RenderTargetBitmap renderTargetBitmap2 = new RenderTargetBitmap(640, 400, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap2.Render(drawingVisual);
			PngBitmapEncoder pngBitmapEncoder2 = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap2) }
			};
			using FileStream stream2 = File.Create(text2);
			pngBitmapEncoder2.Save(stream2);
			return text2;
		}
		static CnLine Ln(string n, string q, long r, int tx = 1800, string u = "pcs", string h = "4911")
		{
			return new CnLine
			{
				n = n,
				q = q,
				r = r,
				tx = tx,
				u = u,
				h = h
			};
		}
		static Window MakeGlobal(int lines, double top, bool atEnd)
		{
			//IL_0085: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
			GlobalPanel globalPanel = new GlobalPanel();
			globalPanel.ResizeCheck.IsChecked = lines > 0;
			globalPanel.ResizePanel.Visibility = ((lines <= 0) ? Visibility.Collapsed : Visibility.Visible);
			globalPanel.DieMarksCheck.IsChecked = true;
			globalPanel.FnPrefixBox.Text = "SP_";
			globalPanel.FnSuffixBox.Text = "_ready";
			globalPanel.FnExample.Text = "Example:  SP_card_24up_ready.pdf   (applies to app exports and right-click outputs)";
			globalPanel.PrepareToOpen(top);
			globalPanel.Measure(new Size(globalPanel.Width, double.PositiveInfinity));
			double width = globalPanel.Width;
			Size desiredSize2 = globalPanel.DesiredSize;
			globalPanel.Arrange(new Rect(0.0, 0.0, width, desiredSize2.Height));
			globalPanel.UpdateLayout();
			globalPanel.RefreshHint();
			if (atEnd)
			{
				globalPanel.ScrollToEndNow();
			}
			return new Window
			{
				Width = 556.0,
				WindowStyle = WindowStyle.None,
				SizeToContent = SizeToContent.Height,
				Content = new Border
				{
					Background = new SolidColorBrush(Color.FromRgb(237, 237, 240)),
					Padding = new Thickness(26.0, 22.0, 26.0, 26.0),
					Child = globalPanel
				}
			};
		}
		static Window MakeHelp(string lang)
		{
			HelpWindow helpWindow = new HelpWindow();
			helpWindow.ForceLang(lang);
			return helpWindow;
		}
		static Window MakeIntro(double t)
		{
			IntroWindow introWindow = new IntroWindow();
			introWindow.SetTime(t);
			return introWindow;
		}
		static Window MakeMarks(double top, string kind, bool empty)
		{
			//IL_00dc: Unknown result type (might be due to invalid IL or missing references)
			//IL_0100: Unknown result type (might be due to invalid IL or missing references)
			//IL_0105: Unknown result type (might be due to invalid IL or missing references)
			//IL_010e: Unknown result type (might be due to invalid IL or missing references)
			MarksPanel marksPanel = new MarksPanel();
			List<SheetMark> list = (empty ? new List<SheetMark>() : MarkSet.Starter(0));
			if (!empty)
			{
				SheetMark sheetMark = MarkKinds.New("gap");
				sheetMark.On = false;
				list.Insert(1, sheetMark);
				list.Add(MarkKinds.New("code"));
				SheetMark sheetMark2 = MarkKinds.New("trim");
				sheetMark2.On = false;
				list.Add(sheetMark2);
				list.Add(MarkKinds.New("perf"));
				SheetMark sheetMark3 = MarkKinds.New("pic");
				sheetMark3.File = "D:/Shop/approved_stamp.pdf";
				sheetMark3.Name = "Approved stamp";
				list.Add(sheetMark3);
			}
			marksPanel.Load(list, list.FirstOrDefault((SheetMark m) => m.Kind == kind));
			marksPanel.PrepareToOpen(top);
			marksPanel.Measure(new Size(marksPanel.Width, double.PositiveInfinity));
			double width = marksPanel.Width;
			Size desiredSize2 = marksPanel.DesiredSize;
			marksPanel.Arrange(new Rect(0.0, 0.0, width, desiredSize2.Height));
			marksPanel.UpdateLayout();
			return new Window
			{
				Width = marksPanel.Width + 52.0,
				WindowStyle = WindowStyle.None,
				SizeToContent = SizeToContent.Height,
				Content = new Border
				{
					Background = new SolidColorBrush(Color.FromRgb(237, 237, 240)),
					Padding = new Thickness(26.0, 22.0, 26.0, 26.0),
					Child = marksPanel
				}
			};
		}
	}

	public static bool TrySetShutdownMode(ShutdownMode mode)
	{
		if (ShuttingDown)
		{
			return false;
		}
		try
		{
			Application.Current.ShutdownMode = mode;
			return true;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	public static void ExitNow()
	{
		Exiting = true;
		try
		{
			ChatHub.Shutdown();
		}
		catch
		{
		}
		TrayIcon.Dispose();
		try
		{
			Application.Current.Shutdown();
		}
		catch
		{
		}
	}

	internal static MainWindow EnsureMain()
	{
		if (Application.Current.MainWindow is MainWindow result)
		{
			return result;
		}
		MainWindow built = null;
		UiActivity.Step("mainwindow.late", () =>
		{
			built = new MainWindow();
		});
		Application.Current.MainWindow = built;
		built.PrepareTrayStart();
		return built;
	}

	protected override void OnStartup(StartupEventArgs e)
	{
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Expected Obj, but got Unknown
		//IL_156e: Unknown result type (might be due to invalid IL or missing references)
		//IL_1573: Unknown result type (might be due to invalid IL or missing references)
		//IL_1585: Expected Obj, but got Unknown
		base.OnStartup(e);
		ReleaseFolder.HoldMarker(AppContext.BaseDirectory);
		GlobalFontSettings.UseWindowsFontsUnderWindows = true;
		BorderFit.PdfPathFixer = CtxOps.ReadablePathKept;
		NavyCaption.Register();
		DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs e2) =>
		{
			ReportCrash("ui", e2.Exception);
			e2.Handled = true;
			if (RuntimeHealth.Mark(e2.Exception))
			{
				Window mainWindow = MainWindow;
				RuntimeHealth.Offer((mainWindow is MainWindow mainWindow2 && mainWindow.IsLoaded) ? mainWindow2 : null);
			}
			else if (!RuntimeHealth.IsMissingFramework(e2.Exception))
			{
				try
				{
					if (MainWindow is MainWindow { IsLoaded: not false } mainWindow3)
					{
						PromptWindow.Info(mainWindow3, "Something went wrong", "That last action hit a problem and was cancelled — your file is untouched.\n\nThe details were sent to Sunder AI Labs automatically so it gets fixed.");
					}
				}
				catch
				{
				}
			}
		};
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs e2) =>
		{
			ReportCrash("fatal", e2.ExceptionObject as Exception);
			RuntimeHealth.Mark(e2.ExceptionObject as Exception);
		};
		TaskScheduler.UnobservedTaskException += (object? _, UnobservedTaskExceptionEventArgs e2) =>
		{
			ReportCrash("task", e2.Exception);
			e2.SetObserved();
			if (RuntimeHealth.Mark(e2.Exception))
			{
				try
				{
					((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
					{
						Window mainWindow = MainWindow;
						RuntimeHealth.Offer((mainWindow is MainWindow mainWindow2 && mainWindow.IsLoaded) ? mainWindow2 : null);
					}), Array.Empty<object>());
				}
				catch
				{
				}
			}
		};
		LaunchArgs launchArgs = LaunchArgs.Parse(e.Args);
		string[] args = launchArgs.Payload;
		TrayStart = launchArgs.Tray;
		if (args.Length >= 1 && args[0] == "--chat-receipts")
		{
			Environment.Exit(ChatReceiptSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--chatui-selftest")
		{
			Environment.Exit(ChatUiSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--drafts-selftest")
		{
			Environment.Exit(DraftsSelfTest.Run((args.Length >= 2) ? args[1] : null));
		}
		if (args.Length >= 1 && args[0] == "--cloud-selftest")
		{
			Environment.Exit(CloudSelfTest.Run(args));
		}
		if (args.Length >= 1 && args[0] == "--telemetry-selftest")
		{
			Environment.Exit(Telemetry.SelfTest());
		}
		if (args.Length >= 1 && args[0] == "--earlybird-selftest")
		{
			Environment.Exit(EarlyBirdSelfTest.Run(args));
		}
		if (args.Length >= 1 && args[0] == "--repair-selftest")
		{
			Environment.Exit(RepairSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--freeze-selftest")
		{
			Environment.Exit(FreezeSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--privacy-selftest")
		{
			Environment.Exit(PrivacySelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--output-selftest")
		{
			Environment.Exit(OutputFileSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--plate-selftest")
		{
			Environment.Exit(PlateSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--press-selftest")
		{
			Environment.Exit(PressSelfTest.Run());
		}
		bool flag = args.Length >= 1;
		if (flag)
		{
			string text = args[0];
			bool flag2 = ((text == "--ctx-selftest" || text == "--rotate-selftest") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			Environment.Exit(CtxSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--pdfrepair-selftest")
		{
			Environment.Exit(PdfRepairSelfTest.Run());
		}
		if (args.Length >= 2 && args[0] == "--ctx-cleanup")
		{
			Environment.Exit(CtxCancel.RunCleanup(args[1]));
		}
		if (args.Length >= 2 && args[0] == "--ctx-selftest-victim")
		{
			Environment.Exit(CtxSelfTest.Victim(args[1]));
		}
		if (args.Length >= 1 && args[0] == "--diemarks-selftest")
		{
			Environment.Exit(DieMarksSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--layout-selftest")
		{
			Environment.Exit(LayoutSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--open-selftest")
		{
			HarnessFolders();
			Environment.Exit(SunderImpose.MainWindow.RunOpenSelfTest());
		}
		if (args.Length >= 1 && args[0] == "--printdesk-selftest")
		{
			Environment.Exit(PrintDeskSelfTest.Run());
		}
		if (args.Length >= 2 && args[0] == "--printdesk-live")
		{
			License = new LicenseManager(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose"), "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n").GetInfo();
			string pdOut = args[1];
			Environment.Exit(Task.Run(() => PrintDeskSelfTest.Live(pdOut)).GetAwaiter().GetResult());
		}
		if (args.Length >= 1 && args[0] == "--sidebind-selftest")
		{
			Environment.Exit(SideBindSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--steps-selftest")
		{
			Environment.Exit(StepsSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--marks-selftest")
		{
			Environment.Exit(MarksSelfTest.Run());
		}
		if (args.Length >= 1 && args[0] == "--bigpdf-selftest")
		{
			Environment.Exit(BigPdfSelfTest.Run((args.Length >= 3) ? args[1] : null, (args.Length >= 3) ? args[2] : null));
		}
		if (args.Length >= 1 && args[0] == "--vdp-selftest")
		{
			HarnessFolders();
			Environment.Exit(SunderImpose.MainWindow.VdpSelfTest());
		}
		if (args.Length >= 4 && args[0] == "--guide-shots")
		{
			PromptWindow.Headless = true;
			HarnessFolders();
			try
			{
				SunderImpose.MainWindow.GuideShots(args[1], args[2], args.Skip(3).ToArray(), 1440, 820);
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("guide shots failed: " + ex);
			}
			Shutdown();
			return;
		}
		if (args.Length >= 2 && args[0] == "--ui-shot")
		{
			PromptWindow.Headless = true;
			HarnessFolders();
			try
			{
				int px = ((args.Length > 2) ? int.Parse(args[2]) : 1280);
				int py = ((args.Length > 3) ? int.Parse(args[3]) : 800);
				string text2 = ((args.Length > 4) ? args[4] : null);
				if (text2 == "sample")
				{
					text2 = MakeSamplePdf();
				}
				SunderImpose.MainWindow.RenderUiShot(args[1], px, py, text2);
			}
			catch (Exception ex2)
			{
				Console.Error.WriteLine("ui shot failed: " + ex2.Message);
			}
			Shutdown();
			return;
		}
		if (args.Length >= 8 && args[0] == "--box3d-shot")
		{
			try
			{
				CultureInfo invariantCulture = CultureInfo.InvariantCulture;
				Box3DWindow.RenderShot(args[1], double.Parse(args[2], invariantCulture), double.Parse(args[3], invariantCulture), double.Parse(args[4], invariantCulture), double.Parse(args[5], invariantCulture), args[6], args[7], 920, 660, (args.Length > 8) ? double.Parse(args[8], invariantCulture) : 36.0, (args.Length > 9) ? double.Parse(args[9], invariantCulture) : (-14.0));
			}
			catch (Exception ex3)
			{
				Console.Error.WriteLine("shot failed: " + ex3.Message);
			}
			Shutdown();
			return;
		}
		if (args.Length >= 6 && args[0] == "--studio-shot")
		{
			CultureInfo invariantCulture2 = CultureInfo.InvariantCulture;
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			try
			{
				StudioWindow studioWindow = new StudioWindow(args[1], args[1], double.Parse(args[2], invariantCulture2), double.Parse(args[3], invariantCulture2), double.Parse(args[4], invariantCulture2), Array.Empty<string>());
				studioWindow.ShotWhenReady(args[5], (args.Length > 6 && args[6] != "-") ? args[6] : null, (bool ok) =>
				{
					Console.WriteLine(ok ? "STUDIO SHOT OK" : "STUDIO SHOT FAILED");
					Shutdown((!ok) ? 1 : 0);
				}, (args.Length > 7) ? double.Parse(args[7], invariantCulture2) : (-1.0));
				studioWindow.Show();
				return;
			}
			catch (Exception ex4)
			{
				Console.Error.WriteLine("studio shot failed: " + ex4.Message);
				Shutdown(1);
				return;
			}
		}
		try
		{
			ApplicationAccentColorManager.Apply(Color.FromRgb(204, 74, 12));
		}
		catch
		{
		}
		if (args.Length >= 3 && args[0] == "--run-preset")
		{
			TempFiles.Sweep();
			string outDir = null;
			string name = null;
			for (int num = 3; num + 1 < args.Length; num += 2)
			{
				if (args[num] == "--out")
				{
					outDir = args[num + 1];
				}
				else if (args[num] == "--name")
				{
					name = args[num + 1];
				}
			}
			RunPresetHeadless(args[1], args[2], outDir, name);
			return;
		}
		if (args.Length >= 1 && args[0] == "--sync-menu")
		{
			TempFiles.Sweep();
			try
			{
				ContextMenuService.Sync(PresetStore.MergeFactory());
			}
			catch
			{
			}
			Thread.Sleep(600);
			Shutdown();
			return;
		}
		if (args.Length >= 2 && args[0] == "--fetch-pack")
		{
			TempFiles.Sweep();
			FetchPackHeadless(args[1]);
			return;
		}
		if (args.Length >= 3 && args[0] == "--open-module")
		{
			PendingOpenModule = args[1];
			PendingOpenFile = args[2];
		}
		if (args.Length >= 2 && args[0] == "--render-dialogs")
		{
			PromptWindow.Headless = true;
			HarnessFolders();
			RenderDialogs(args[1]);
			Shutdown();
			return;
		}
		if (args.Length >= 2 && args[0] == "--audit-windows")
		{
			PromptWindow.Headless = true;
			HarnessFolders();
			int problems = -1;
			string filter = ((args.Length > 2) ? args[2] : null);
			try
			{
				RenderDialogs(args[1], (IReadOnlyList<(string Name, Func<Window> Make)> shots) =>
				{
					string samplePdf = MakeSamplePdf();
					IEnumerable<WindowAudit.Case> cases = shots.Select(((string Name, Func<Window> Make) s) => new WindowAudit.Case(s.Name, s.Make)).Concat(SunderImpose.MainWindow.AuditCases(samplePdf));
					problems = WindowAudit.Run(args[1], cases, filter);
				});
			}
			catch (Exception ex5)
			{
				File.WriteAllText(Path.Combine(args[1], "audit_crash.txt"), ex5.ToString());
			}
			Shutdown((problems != 0) ? 1 : 0);
			return;
		}
		if (args.Length >= 2 && args[0] == "--audit-keys")
		{
			PromptWindow.Headless = true;
			HarnessFolders();
			int problems2 = -1;
			string filter2 = ((args.Length > 2) ? args[2] : null);
			try
			{
				RenderDialogs(args[1], (IReadOnlyList<(string Name, Func<Window> Make)> shots) =>
				{
					string samplePdf = MakeSamplePdf();
					IEnumerable<WindowAudit.Case> cases = shots.Select(((string Name, Func<Window> Make) s) => new WindowAudit.Case(s.Name, s.Make)).Concat(SunderImpose.MainWindow.AuditCases(samplePdf));
					problems2 = KeyAudit.Run(args[1], cases, filter2);
				});
			}
			catch (Exception ex6)
			{
				File.WriteAllText(Path.Combine(args[1], "keys_crash.txt"), ex6.ToString());
			}
			Shutdown((problems2 != 0) ? 1 : 0);
			return;
		}
		if (args.Length >= 2 && args[0] == "--audit-live")
		{
			PromptWindow.Headless = true;
			HarnessFolders();
			int num2 = 99;
			try
			{
				num2 = WindowAudit.RunLive(args[1]);
			}
			catch (Exception ex7)
			{
				File.WriteAllText(Path.Combine(args[1], "live_crash.txt"), ex7.ToString());
			}
			Shutdown((num2 != 0) ? 1 : 0);
			return;
		}
		if (args.Length >= 3 && args[0] == "--ctx-op")
		{
			TempFiles.Sweep();
			List<string> list = CtxOps.SpoolAndElect(args[1], args[2]);
			if (list == null || list.Count == 0)
			{
				Shutdown();
				return;
			}
			LicenseInfo info = new LicenseManager(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose"), "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n").GetInfo();
			if (info.State != LicenseState.Active && info.State != LicenseState.Demo)
			{
				PromptWindow.Info(null, "PrintJi", "Open PrintJi once and activate the licence — after that the right-click tools work from anywhere.");
				Shutdown();
				return;
			}
			if (!info.HasFeature("ctxmenu"))
			{
				ContextMenuService.Remove();
				PromptWindow.Info(null, "PrintJi", "The right-click tools are not included in your plan.\nCall Sunder AI Labs to enable them.");
				Shutdown();
				return;
			}
			License = info;
			if (args[1] == "chat" && (!info.CanUse || string.IsNullOrWhiteSpace(info.Serial) || !info.HasFeature("chat")))
			{
				PromptWindow.Info(null, "PrintJi Chat", "PrintJi Chat needs an activated licence.\nOpen PrintJi → Chat once on every PC of your shop, then try again.");
				Shutdown();
				return;
			}
			string text3 = CtxOpsWindow.ModuleForOp(args[1]);
			if (text3 == "chat")
			{
				text3 = "";
			}
			if (text3.Length > 0 && !info.IsDemo && info.Modules.Length != 0 && !info.Modules.Contains("*") && !info.Modules.Contains(text3))
			{
				PromptWindow.Info(null, "PrintJi", "Your licence does not include the " + text3 + " module used by this tool.\nCall Sunder AI Labs to add it.");
				Shutdown();
				return;
			}
			Telemetry.Start(Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "", "ctx-" + args[1]);
			if (args[1] == "preflight" && args.Length >= 4)
			{
				(bool Ok, string Message, string OutPath) tuple = CtxOps.PreflightAll(list);
				Console.WriteLine(tuple.Message);
				Telemetry.FlushNow(2000);
				Environment.Exit((!tuple.Ok) ? 1 : 0);
			}
			if (args[1] == "split" && args.Length >= 4)
			{
				(bool Ok, string Message, string OutPath) tuple2 = CtxOps.Split(list, args[3]);
				Console.WriteLine(tuple2.Message);
				Telemetry.FlushNow(2000);
				Environment.Exit((!tuple2.Ok) ? 1 : 0);
			}
			if (args[1] == "repeat" && args.Length >= 4)
			{
				(bool Ok, string Message, string OutPath) tuple3 = CtxOps.RepeatCommon(list, args[3].Equals("last", StringComparison.OrdinalIgnoreCase), args.Length < 5 || !args[4].Equals("before", StringComparison.OrdinalIgnoreCase));
				Console.WriteLine(tuple3.Message);
				Telemetry.FlushNow(2000);
				Environment.Exit((!tuple3.Ok) ? 1 : 0);
			}
			if (args[1] == "insert" && args.Length >= 5)
			{
				(bool Ok, string Message, string OutPath) tuple4 = CtxOps.Insert(list, args[3], (!int.TryParse(args[4], out var result)) ? 1 : result, (args.Length < 6 || !int.TryParse(args[5], out var result2)) ? 1 : result2);
				Console.WriteLine(tuple4.Message);
				Telemetry.FlushNow(2000);
				Environment.Exit((!tuple4.Ok) ? 1 : 0);
			}
			Window window = (MainWindow = ((args[1] == "organize") ? ((Window)new OrganizeWindow(list)) : ((Window)new CtxOpsWindow(args[1], list))));
			TrySetShutdownMode(ShutdownMode.OnMainWindowClose);
			window.Show();
			return;
		}
		if (args.Length >= 1 && args[0] == "--counter")
		{
			Shutdown();
			return;
		}
		string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");
		string text4 = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
		if (launchArgs.HealthEvent == null && launchArgs.IsPlain && launchArgs.AfterStopPid == 0)
		{
			string text5 = UpdateService.NewerWaiting(text4);
			if (text5 != null && UpdateService.GoToNewer(text5, TrayStart, atStart: true) == UpdateService.Went.Launcher)
			{
				return;
			}
		}
		SingleInstance.Outcome outcome = SingleInstance.Claim(text4, launchArgs);
		if (outcome != SingleInstance.Outcome.Primary)
		{
			if (outcome == SingleInstance.Outcome.HandedOver)
			{
				ShellHandshake.SignalReady();
			}
			Shutdown((outcome == SingleInstance.Outcome.StaysOld) ? 21332 : 0);
			return;
		}
		ShellHandshake.SignalReady();
		RepairKit.FinishIfAsked();
		UpdateService.Start(text4);
		UpdateService.ClaimPointerLater(launchArgs.HealthEvent != null);
		RebrandHeal.Run();
		TempFiles.Sweep();
		AutoStart.Apply(AppSettingsStore.Load().StartWithWindows);
		LicenseManager mgr = new LicenseManager(dataDir, "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n");
		HttpLicenseServer server = new HttpLicenseServer("https://printji.in/impose/api", text4);
		LicenseInfo licenseInfo = mgr.GetInfo();
		if (licenseInfo.State == LicenseState.Locked)
		{
			for (int num3 = 0; num3 < ((!TrayStart) ? 1 : 4); num3++)
			{
				if (licenseInfo.State != LicenseState.Locked)
				{
					break;
				}
				if (num3 > 0)
				{
					Thread.Sleep(15000);
				}
				try
				{
					licenseInfo = mgr.Sync(server);
				}
				catch
				{
				}
			}
		}
		if (licenseInfo.State == LicenseState.Locked)
		{
			if (TrayStart)
			{
				Shutdown();
				return;
			}
			PromptWindow.Info(null, "PrintJi", licenseInfo.Message);
			Shutdown();
			return;
		}
		if (licenseInfo.State == LicenseState.NotActivated || licenseInfo.State == LicenseState.Invalid)
		{
			ActivationWindow activationWindow = new ActivationWindow(mgr, server, (licenseInfo.State == LicenseState.Invalid) ? licenseInfo.Message : null);
			if (activationWindow.ShowDialog() != true)
			{
				Shutdown();
				return;
			}
			licenseInfo = activationWindow.Result ?? mgr.GetInfo();
		}
		License = licenseInfo;
		bool flag3 = string.IsNullOrEmpty(AppSettingsStore.Load().LastRunVersion);
		bool flag4 = !File.Exists(PresetStore.FilePath) && !File.Exists(AppSettingsStore.FilePath);
		if (flag4 && licenseInfo.CanUse)
		{
			CloudBackup.Hold();
		}
		Telemetry.Start(text4, TrayStart ? "tray" : "");
		RuntimeHealth.ReportOnce();
		Task.Run((Action)ShellReport.SendNew);
		string repaired = RepairKit.Finished;
		if (repaired != null)
		{
			Telemetry.Log("repair", "", "done " + repaired);
			Task.Run(async () =>
			{
				await Task.Delay(6000);
				await ((DispatcherObject)this).Dispatcher.InvokeAsync((Action)(() =>
				{
					Window mainWindow = MainWindow;
					if (mainWindow is MainWindow owner && mainWindow.IsLoaded)
					{
						PromptWindow.Info(owner, "PrintJi is repaired", "A fresh copy of PrintJi is in place and .NET is checked." + ((repaired == "hard") ? "\n\nThe settings are back to day one (a copy of the old ones is kept in the settings folder)." : "\n\nYour settings are as they were."));
					}
				}));
			});
		}
		FreezeWatch.Start(((DispatcherObject)this).Dispatcher);
		UiActivity.Set("start.services");
		UiActivity.Step("native", NativePin.Hold);
		UiActivity.Step("specs", PcSpecs.SendIfChanged);
		UiActivity.Step("backup", CloudBackup.Start);
		try
		{
			HotFolders.ApplySoon(AppSettingsStore.Load().HotFolders);
		}
		catch
		{
		}
		Task.Run(() =>
		{
			try
			{
				ContextMenuService.Sync(PresetStore.MergeFactory());
			}
			catch
			{
			}
		});
		if (flag4 && licenseInfo.CanUse)
		{
			Task.Run(async () =>
			{
				_ = 3;
				try
				{
					await Task.Delay(9000);
					if ((await CloudBackup.ListAsync()).Count != 0)
					{
						for (int i = 0; i < 60; i++)
						{
							Window mainWindow = MainWindow;
							if (mainWindow != null && mainWindow.IsLoaded)
							{
								break;
							}
							await Task.Delay(1000);
						}
						await ((DispatcherObject)this).Dispatcher.InvokeAsync((Action)(() =>
						{
							if (MainWindow != null && MainWindow.IsLoaded && PromptWindow.Ask(MainWindow, "Your cloud backup is here", "This serial has presets and settings backed up from another PC.\nBring them onto this machine now?", "Restore", "Not now"))
							{
								RestoreCloudWindow restoreCloudWindow = new RestoreCloudWindow();
								restoreCloudWindow.Owner = MainWindow;
								restoreCloudWindow.ShowDialog();
							}
						}));
					}
				}
				catch
				{
				}
				finally
				{
					CloudBackup.Release();
				}
			});
		}
		UiActivity.Set("start.mainwindow");
		Task.Run(() =>
		{
			try
			{
				SetLicense(mgr.Sync(server));
			}
			catch
			{
			}
		});
		_licHeartbeat = new Timer((object? _) =>
		{
			try
			{
				SetLicense(mgr.Sync(server));
			}
			catch
			{
			}
		}, null, TimeSpan.FromMinutes(30L), TimeSpan.FromMinutes(30L));
		if (TrayStart)
		{
			TrySetShutdownMode(ShutdownMode.OnExplicitShutdown);
			UiActivity.Step("tray", TrayIcon.Ensure);
			UiActivity.Step("chat", () =>
			{
				try
				{
					ChatHub.StartServiceSoon();
				}
				catch
				{
				}
			});
			UiActivity.Step("printdesk", () =>
			{
				try
				{
					PrintDeskWindow.WireAlerts();
					PrintDeskService.StartIfWanted();
				}
				catch
				{
				}
			});
			DispatcherTimer later = new DispatcherTimer((DispatcherPriority)2)
			{
				Interval = TimeSpan.FromSeconds(6L)
			};
			later.Tick += (object? _, EventArgs _) =>
			{
				later.Stop();
				EnsureMain();
			};
			later.Start();
			UiActivity.Set("");
			return;
		}
		MainWindow main = null;
		UiActivity.Step("mainwindow.new", () =>
		{
			main = new MainWindow();
		});
		MainWindow = main;
		TrySetShutdownMode(ShutdownMode.OnMainWindowClose);
		UiActivity.Step("tray", TrayIcon.Ensure);
		if (flag3)
		{
			main.Loaded += (object _, RoutedEventArgs _) =>
			{
				FirstRun.FetchEngineQuietly(main);
			};
		}
		if (AppSettingsStore.Load().ChatEnabled && ChatHub.Allowed)
		{
			main.Loaded += (object _, RoutedEventArgs _) =>
			{
				try
				{
					ChatHub.StartServiceSoon();
				}
				catch
				{
				}
			};
		}
		main.Loaded += (object _, RoutedEventArgs _) =>
		{
			try
			{
				PrintDeskWindow.WireAlerts();
				PrintDeskService.StartIfWanted();
			}
			catch
			{
			}
		};
		UiActivity.Set("start.show");
		if (PendingOpenModule != null)
		{
			main.Show();
			main.Activate();
			main.ApplyPendingOpen();
		}
		else
		{
			IntroWindow introWindow = new IntroWindow();
			introWindow.Show();
			introWindow.Completed += () =>
			{
				using (UiActivity.Mark("start.mainshow"))
				{
					main.Show();
					main.Activate();
				}
			};
		}
		UiActivity.Set("");
	}
}
