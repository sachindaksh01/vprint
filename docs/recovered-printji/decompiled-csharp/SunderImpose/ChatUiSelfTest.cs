using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SunderImpose;

internal static class ChatUiSelfTest
{
	private static int _fails;

	private static void Check(bool ok, string what)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what);
		if (!ok)
		{
			_fails++;
		}
	}

	private static void Pump()
	{
		Dispatcher.CurrentDispatcher.Invoke((Action)(() =>
		{
		}), (DispatcherPriority)3);
	}

	public static int Run()
	{
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-chatui-test-" + Guid.NewGuid().ToString("N").Substring(0, 6));
		Directory.CreateDirectory(text);
		PromptWindow.Headless = true;
		Drafts.UseFolder(Path.Combine(text, "drafts"));
		AppSettings appSettings = AppSettingsStore.Load();
		bool chatCompact = appSettings.ChatCompact;
		bool chatFilesPanel = appSettings.ChatFilesPanel;
		bool chatPinned = appSettings.ChatPinned;
		try
		{
			LanChat.Main = Seed(Path.Combine(text, "chat"));
			Wide();
			Slim();
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  threw: " + ex);
			_fails++;
		}
		finally
		{
			AppSettings appSettings2 = AppSettingsStore.Load();
			appSettings2.ChatCompact = chatCompact;
			appSettings2.ChatFilesPanel = chatFilesPanel;
			appSettings2.ChatPinned = chatPinned;
			AppSettingsStore.Save(appSettings2);
			try
			{
				LanChat.Main?.Dispose();
			}
			catch
			{
			}
		}
		Console.WriteLine((_fails == 0) ? "\nALL CHAT UI CHECKS PASSED" : $"\n{_fails} CHECK(S) FAILED");
		return (_fails != 0) ? 1 : 0;
	}

	private static LanChat Seed(string dir)
	{
		Directory.CreateDirectory(dir);
		File.WriteAllText(Path.Combine(dir, "roster.json"), JsonSerializer.Serialize(new[]
		{
			new
			{
				Id = "p1",
				Name = "Rahul (Design)",
				AvatarHash = "",
				PubKey = "",
				SeenAnyUtc = DateTime.UtcNow,
				KeyChanged = false
			},
			new
			{
				Id = "p2",
				Name = "Press — Ryobi",
				AvatarHash = "",
				PubKey = "",
				SeenAnyUtc = DateTime.UtcNow.AddHours(-2.0),
				KeyChanged = false
			},
			new
			{
				Id = "p3",
				Name = "Sonu Accounts",
				AvatarHash = "",
				PubKey = "",
				SeenAnyUtc = DateTime.UtcNow.AddHours(-5.0),
				KeyChanged = false
			}
		}));
		DateTime atUtc = DateTime.UtcNow.AddMinutes(-30.0);
		string text = Path.Combine(dir, "Sharma cards.pdf");
		File.WriteAllText(text, "%PDF-1.4 test");
		List<ChatMessage> value = new List<ChatMessage>
		{
			new ChatMessage
			{
				Conv = "p1",
				FromId = "p1",
				FromName = "Rahul (Design)",
				Text = "Sharma ji ke cards bhej raha hoon",
				AtUtc = atUtc,
				Id = "a1"
			},
			new ChatMessage
			{
				Conv = "p1",
				FromId = "p1",
				FromName = "Rahul (Design)",
				FileName = "Sharma cards.pdf",
				FilePath = text,
				AtUtc = atUtc.AddMinutes(1.0),
				Id = "f1"
			},
			new ChatMessage
			{
				Conv = "p1",
				FromId = "me",
				FromName = "Renu",
				Text = "theek hai, print pe lagwa deta hoon",
				AtUtc = atUtc.AddMinutes(2.0),
				Id = "a2",
				Mine = true
			},
			new ChatMessage
			{
				Conv = "p1",
				FromId = "p1",
				FromName = "Rahul (Design)",
				FileName = "Gupta letterhead.pdf",
				FilePath = text,
				AtUtc = atUtc.AddMinutes(3.0),
				Id = "f2"
			}
		};
		DataSafety.SaveJson(Path.Combine(dir, "c_p1.json"), value);
		DataSafety.SaveJson(Path.Combine(dir, "c_p2.json"), new List<ChatMessage>
		{
			new ChatMessage
			{
				Conv = "p2",
				FromId = "p2",
				FromName = "Press — Ryobi",
				Text = "Plate bent, reprint?",
				AtUtc = atUtc.AddMinutes(5.0),
				Id = "b1"
			}
		});
		return new LanChat("CHATUI-TEST", "me", "Renu", dir, dir, loopbackTest: true, 47996);
	}

	private static ChatWindow Open(bool compact)
	{
		AppSettings appSettings = AppSettingsStore.Load();
		appSettings.ChatCompact = compact;
		appSettings.ChatFilesPanel = true;
		appSettings.ChatPinned = false;
		AppSettingsStore.Save(appSettings);
		ChatWindow chatWindow = new ChatWindow();
		chatWindow.Left = -20000.0;
		chatWindow.Top = -20000.0;
		chatWindow.ShowActivated = false;
		chatWindow.ShowInTaskbar = false;
		chatWindow.Show();
		Pump();
		return chatWindow;
	}

	private static void Wide()
	{
		ChatWindow chatWindow = Open(compact: false);
		Check(chatWindow.TestConv == "*", "wide: opens on Everyone");
		chatWindow.TestClickRow("p1");
		Pump();
		Check(chatWindow.TestConv == "p1", "wide: a click on Rahul's name opens Rahul's chat (was dead: rows are Focusable=False)");
		Check(chatWindow.TestSelectedRow == "p1", "wide: …and his row is lit as the open chat");
		Check(chatWindow.TestLinesShown == 4, "wide: his 4 lines are on screen");
		chatWindow.TestClickRow("p2");
		Pump();
		Check(chatWindow.TestConv == "p2" && chatWindow.TestLinesShown == 1, "wide: a click on the press opens the press's chat");
		chatWindow.TestClickRow("p1");
		Pump();
		Check(chatWindow.TestConv == "p1", "wide: and back to Rahul");
		Check(chatWindow.TestTickShown("f1") == false, "done: a file line carries a tick, hidden until marked");
		Check(!chatWindow.TestTickShown("a1").HasValue, "done: a plain text line has no tick");
		Check(chatWindow.TestMenuHeaders("f1").Contains("Mark as done"), "done: right-click on a file offers “Mark as done”");
		Check(!chatWindow.TestMenuHeaders("a1").Contains("done"), "done: a text line does not");
		Check(chatWindow.TestFilesPanelOn && chatWindow.TestFilesText().Contains("All · 2") && chatWindow.TestFilesText().Contains("To do · 2") && chatWindow.TestFilesText().Contains("Done · 0"), "files: the panel counts All 2 · To do 2 · Done 0");
		chatWindow.TestToggleDone("f1");
		Pump();
		ChatMessage chatMessage = LanChat.Main.History("p1").First((ChatMessage x) => x.Id == "f1");
		Check(chatMessage.DoneAtUtc.HasValue && chatMessage.DoneBy == "Renu", "done: marking writes when and who into the history");
		Check(chatWindow.TestTickShown("f1") == true, "done: the big green tick shows beside the file at once");
		Check(chatWindow.TestMenuHeaders("f1").Contains("Mark as not done"), "done: the menu now offers to take it back");
		Check(chatWindow.TestFilesText().Contains("To do · 1") && chatWindow.TestFilesText().Contains("Done · 1") && chatWindow.TestFilesText().Contains("Done · Renu"), "files: To do 1 · Done 1, and the card says who marked it");
		Shot(chatWindow, "chat-done-tick.png");
		string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_CHATUI_SHOT");
		if (environmentVariable != null && environmentVariable.Length > 0)
		{
			chatWindow.Width = 1100.0;
			chatWindow.Height = 640.0;
			Shot(chatWindow, "chat-done-tick-wide.png");
			chatWindow.Width = 860.0;
			chatWindow.Height = 560.0;
		}
		chatWindow.TestFilesFilter(1);
		Check(chatWindow.TestFilesText().Contains("Gupta letterhead") && !chatWindow.TestFilesText().Contains("Sharma cards"), "files: “To do” shows only the file still waiting");
		chatWindow.TestFilesFilter(2);
		Check(chatWindow.TestFilesText().Contains("Sharma cards") && !chatWindow.TestFilesText().Contains("Gupta letterhead"), "files: “Done” shows only the done one");
		chatWindow.TestFilesFilter(0);
		chatWindow.TestSwitch("p2");
		Pump();
		chatWindow.TestSwitch("p1");
		Pump();
		Check(chatWindow.TestTickShown("f1") == true, "done: the tick is still there after switching chats (it is in the history)");
		chatWindow.TestToggleDone("f1");
		Pump();
		Check(!LanChat.Main.History("p1").First((ChatMessage x) => x.Id == "f1").DoneAtUtc.HasValue && chatWindow.TestTickShown("f1") == false, "done: taking the mark back hides the tick and clears the history");
		chatWindow.TestFind("sharma");
		Pump();
		Check(chatWindow.TestLinesShown == 2 && chatWindow.TestFindCount == "2 lines", "find: “sharma” leaves the 2 lines that hold it (text + file name)");
		chatWindow.TestFind("zzz");
		Pump();
		Check(chatWindow.TestLinesShown == 0 && chatWindow.TestFindCount == "nothing found", "find: a word nowhere in the chat says so");
		chatWindow.TestCloseFind();
		Pump();
		Check(chatWindow.TestLinesShown == 4, "find: closing the search brings every line back");
		chatWindow.TestFind("print");
		chatWindow.TestClickRow("p2");
		Pump();
		Check(chatWindow.TestConv == "p2" && chatWindow.TestLinesShown == 1, "find: another person's chat opens whole (the search stays with its chat)");
		chatWindow.TestPeople("ryobi");
		Pump();
		Check(chatWindow.TestRowIds().SequenceEqual(new string[1] { "p2" }), "people: “ryobi” leaves only Press — Ryobi");
		chatWindow.TestPeople("xyz");
		Pump();
		Check(chatWindow.TestRowIds().Count == 0, "people: nobody matches → an empty list with a note");
		chatWindow.TestPeople("");
		Pump();
		Check(chatWindow.TestRowIds().Contains("p1") && chatWindow.TestRowIds().Contains("p3"), "people: clearing the box brings everyone back");
		chatWindow.Close();
	}

	private static void Shot(Window w, string name)
	{
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Expected Obj, but got Unknown
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_CHATUI_SHOT");
		if (string.IsNullOrEmpty(environmentVariable) || !(w.Content is FrameworkElement frameworkElement))
		{
			return;
		}
		Directory.CreateDirectory(environmentVariable);
		DispatcherFrame frame = new DispatcherFrame();
		DispatcherTimer val = new DispatcherTimer(TimeSpan.FromMilliseconds(700L), (DispatcherPriority)9, (EventHandler)((object? _, EventArgs _) =>
		{
			frame.Continue = false;
		}), Dispatcher.CurrentDispatcher);
		val.Start();
		Dispatcher.PushFrame(frame);
		val.Stop();
		Pump();
		double num = 2.0;
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * num), (int)(frameworkElement.ActualHeight * num), 96.0 * num, 96.0 * num, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(frameworkElement);
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
		using FileStream stream = File.Create(Path.Combine(environmentVariable, name));
		pngBitmapEncoder.Save(stream);
		Console.WriteLine("      shot: " + Path.Combine(environmentVariable, name));
	}

	private static void Slim()
	{
		ChatWindow chatWindow = Open(compact: true);
		Check(!chatWindow.TestOnConv, "slim: opens on the people list");
		chatWindow.TestClickRow("p1");
		Pump();
		Check(chatWindow.TestOnConv && chatWindow.TestConv == "p1", "slim: a click on a name still opens that chat (the old path keeps working)");
		chatWindow.Close();
	}
}
