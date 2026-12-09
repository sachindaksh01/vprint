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

internal static class DraftsSelfTest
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

	public static int Run(string? pictures = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "SunderAI-drafts-test-" + Guid.NewGuid().ToString("N").Substring(0, 6));
		Directory.CreateDirectory(text);
		PromptWindow.Headless = true;
		Drafts.UseFolder(Path.Combine(text, "drafts"));
		try
		{
			StoreRules();
			OwnerRules();
			CustNotesStore store = SeedStore(Path.Combine(text, "notes"));
			LanChat.Main = SeedChat(Path.Combine(text, "chat"));
			ChatDrafts();
			NoteDrafts();
			SheetDrafts(store);
			if (pictures != null)
			{
				Pictures(pictures, store);
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  threw: " + ex);
			_fails++;
		}
		Console.WriteLine((_fails == 0) ? "\nALL DRAFT CHECKS PASSED" : $"\n{_fails} CHECK(S) FAILED");
		return (_fails != 0) ? 1 : 0;
	}

	private static void OwnerRules()
	{
		Window owner = new Window();
		bool ok = false;
		try
		{
			new Window().Owner = owner;
		}
		catch (InvalidOperationException)
		{
			ok = true;
		}
		Check(ok, "owner: WPF itself refuses a never-shown window as an owner (the trap is real)");
		Window window = new Window
		{
			WindowStartupLocation = WindowStartupLocation.CenterOwner
		};
		bool flag = true;
		try
		{
			window.OwnedBy(owner);
		}
		catch
		{
			flag = false;
		}
		Check(flag && window.Owner == null && window.WindowStartupLocation == WindowStartupLocation.CenterScreen && window.Topmost, "owner: a dialog asked for from the tray (main window never shown) stands alone — centre of the screen, in front");
		Window window2 = new Window();
		try
		{
			window2.OwnedBy(null);
		}
		catch
		{
			flag = false;
		}
		Check(flag && window2.Owner == null, "owner: no owner at all is fine too");
		Check(!WindowOwner.Usable(owner) && !WindowOwner.Usable(null) && !WindowOwner.Usable(window, window), "owner: a never-shown window, nothing, or the dialog itself is never taken as an owner");
	}

	private static void StoreRules()
	{
		Drafts.Set("t:one", new Dictionary<string, string>
		{
			["text"] = "half a line",
			["files"] = "[]"
		});
		Dictionary<string, string> dictionary = Drafts.Get("t:one");
		Check(dictionary != null && dictionary.Count == 1 && dictionary["text"] == "half a line", "a draft keeps what was typed and drops the empty parts");
		Drafts.Set("t:one", new Dictionary<string, string>
		{
			["text"] = "   ",
			["files"] = "[]"
		});
		Check(!Drafts.Has("t:one"), "a box emptied by hand is no draft at all");
		string text = TempFiles.In("drafts_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".png");
		File.WriteAllBytes(text, new byte[4] { 1, 2, 3, 4 });
		string text2 = Drafts.Keep(text);
		Check(text2 != text && File.Exists(text2) && File.ReadAllBytes(text2).SequenceEqual(new byte[4] { 1, 2, 3, 4 }), "a pasted screenshot (temp folder) gets its own copy, safe from the temp sweep");
		string text3 = Path.Combine(Path.GetTempPath(), "not-in-app-temp-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".pdf");
		Check(Drafts.Keep(text3) == text3, "a file picked from the disk stays where it is (no copy)");
		Drafts.Set("t:two", new Dictionary<string, string>
		{
			["text"] = "र\u0947ट 650",
			["files"] = Drafts.List(new string[1] { text2 })
		});
		Drafts.Reload();
		Dictionary<string, string> d = Drafts.Get("t:two");
		Check(Drafts.Field(d, "text") == "र\u0947ट 650" && Drafts.ReadList(Drafts.Field(d, "files")).SequenceEqual(new string[1] { text2 }), "drafts survive closing and opening PrintJi (Hindi text too)");
		File.SetLastWriteTimeUtc(text2, DateTime.UtcNow.AddDays(-3.0));
		Drafts.Set("t:two", new Dictionary<string, string>
		{
			["text"] = "र\u0947ट 700",
			["files"] = Drafts.List(new string[1] { text2 })
		});
		Drafts.Flush();
		Check(File.Exists(text2), "a draft's file is never swept while the draft still has it, however old");
		Drafts.Clear("t:two");
		Drafts.Flush();
		Check(!File.Exists(text2), "once sent or saved, an old copy nobody points at is swept");
	}

	private static CustNotesStore SeedStore(string dir)
	{
		CustNotesStore custNotesStore = new CustNotesStore("http://127.0.0.1:9", "DRAFTS-TEST", "fp", "me", "Renu", dir);
		DateTime now = DateTime.UtcNow;
		long seq = 0L;
		custNotesStore.SeedForRender(new CnEvent[5]
		{
			E("shop", "shop-settings", new CnBody
			{
				shop = new CnShop
				{
					name = "Test Press",
					pfx = "TP",
					paper = "80"
				}
			}),
			E("item", "shop-settings", new CnBody
			{
				itm = new CnItem
				{
					iid = "i1",
					n = "Visiting cards 350 gsm matt",
					r = 130L,
					u = "pcs",
					tx = 1800
				}
			}),
			E("cust", "cust-a", new CnBody
			{
				name = "Ramesh Sharma",
				firm = "Sharma Stationers",
				mob = "98110 12345"
			}),
			E("cust", "cust-b", new CnBody
			{
				name = "Gupta Offset",
				mob = "98765 00000"
			}),
			E("note", "cust-b", new CnBody
			{
				text = "Plates ready."
			})
		}, new string[2] { "cust-a", "cust-b" });
		CustNotes.Main = custNotesStore;
		return custNotesStore;
		CnEvent E(string kind, string cid, CnBody body)
		{
			body.by = "Renu";
			seq++;
			return new CnEvent
			{
				Seq = seq,
				Eid = "ev" + seq,
				Kind = kind,
				Cid = cid,
				Author = "me",
				AtUtc = now.AddMinutes(seq - 100),
				Body = body
			};
		}
	}

	private static LanChat SeedChat(string dir)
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
			}
		}));
		return new LanChat("DRAFTS-TEST", "me", "Renu", dir, dir, loopbackTest: true, 47995);
	}

	private static void ChatDrafts()
	{
		ChatWindow chatWindow = new ChatWindow();
		chatWindow.RenderPrep(compact: false, onConv: true, tasks: false, "p1");
		chatWindow.TestChatText = "rate 650 for 500 cards";
		chatWindow.TestSwitch("p2");
		Pump();
		Check(chatWindow.TestChatText.Length == 0, "chat: another chat opens with an empty box — the words typed for Rahul never go to the press");
		Check(chatWindow.TestRowTexts().Any((string t) => t.Contains("Rahul") && t.Contains("Draft:") && t.Contains("rate 650")), "chat: the list shows “Draft: …” under the chat left half typed");
		chatWindow.TestSwitch("p1");
		Check(chatWindow.TestChatText == "rate 650 for 500 cards", "chat: back in that chat, the words are still in the box");
		chatWindow.Close();
		Drafts.Reload();
		ChatWindow chatWindow2 = new ChatWindow();
		chatWindow2.RenderPrep(compact: false, onConv: true, tasks: false, "p1");
		Check(chatWindow2.TestChatText == "rate 650 for 500 cards", "chat: …and after PrintJi is closed and opened again");
		chatWindow2.TestChatText = "";
		Check(!Drafts.Has("chat:p1"), "chat: clearing the box by hand ends the draft");
		chatWindow2.Close();
		ChatPopup chatPopup = ChatPopup.ForRender(new ChatMessage
		{
			Conv = "p2",
			FromId = "p2",
			FromName = "Press — Ryobi",
			Text = "Plate bent, reprint?",
			AtUtc = DateTime.UtcNow,
			Id = "m1"
		});
		chatPopup.TestType("haan reprint karo");
		chatPopup.Close();
		Check(Drafts.Field(Drafts.Get("chat:p2"), "text") == "haan reprint karo", "chat: a reply half typed in the pop-up by the clock moves into that chat's box when the card closes");
		Drafts.Clear("chat:p2");
	}

	private static void NoteDrafts()
	{
		ChatWindow chatWindow = new ChatWindow();
		chatWindow.RenderPrepCustomers(compact: false, onCustomer: true, "cust-a");
		chatWindow.TestNoteText = "asked for 1000 at 1,050";
		chatWindow.TestOpenCustomer("cust-b");
		Pump();
		Check(chatWindow.TestNoteText.Length == 0, "customer: another customer opens with an empty note box — never the last customer's words");
		Check(chatWindow.TestCustomerRows().Any((string t) => t.Contains("Ramesh Sharma") && t.Contains("Draft:") && t.Contains("1,050")), "customer: the list shows “Draft: …” for the customer left half written");
		chatWindow.TestOpenCustomer("cust-a");
		Check(chatWindow.TestNoteText == "asked for 1000 at 1,050", "customer: back on that customer, the note is still there");
		chatWindow.Close();
		Drafts.Clear("cn:note:cust-a");
	}

	private static void SheetDrafts(CustNotesStore store)
	{
		CustomerDialog customerDialog = CustomerDialog.ForTest(store);
		customerDialog.TestSetTexts("Mohan Lal", "Mohan Stores", "98111 22233");
		customerDialog.TestKeepDraft();
		customerDialog.Close();
		CustomerDialog customerDialog2 = CustomerDialog.ForTest(store);
		Check(customerDialog2.TestRestored && customerDialog2.TestTexts().SequenceEqual(new string[3] { "Mohan Lal", "Mohan Stores", "98111 22233" }), "new customer: closed half typed — name, company and mobile are back, with a line saying so");
		customerDialog2.TestStartFresh();
		Check(customerDialog2.TestTexts().All((string t) => t.Length == 0) && !Drafts.Has("cn:newcust"), "new customer: “Start fresh” empties the form and forgets the draft");
		customerDialog2.Close();
		CustSheet custSheet = (CustSheet)OrderDialog.ForRender(store, "cust-a");
		custSheet.TestSetTexts("Wedding cards", "300 gsm, gold foil", "250", "Deliver Monday");
		custSheet.TestKeepDraft();
		custSheet.Close();
		CustSheet custSheet2 = (CustSheet)OrderDialog.ForRender(store, "cust-a");
		Check(custSheet2.TestTexts().Take(4).SequenceEqual(new string[4] { "Wedding cards", "300 gsm, gold foil", "250", "Deliver Monday" }), "order: closed before saving — the order is back the next time “＋ Order” opens for that customer");
		custSheet2.Close();
		CustSheet custSheet3 = (CustSheet)OrderDialog.ForRender(store, "cust-b");
		Check(!custSheet3.TestRestored && custSheet3.TestTexts().All((string t) => t.Length == 0), "order: …for that customer only — another customer's order form is empty");
		custSheet3.Close();
	}

	private static void Pictures(string dir, CustNotesStore store)
	{
		Directory.CreateDirectory(dir);
		Drafts.Set("chat:p1", new Dictionary<string, string> { ["text"] = "rate 650 for 500 cards, deliver Friday" });
		ChatWindow chatWindow = new ChatWindow();
		chatWindow.RenderPrep(compact: false, onConv: true, tasks: false, "p2");
		Pump();
		Snap(chatWindow, "draft_chat_list");
		Drafts.Clear("chat:p1");
		Drafts.Set("cn:note:cust-a", new Dictionary<string, string> { ["text"] = "asked for 1000 at 1,050" });
		ChatWindow chatWindow2 = new ChatWindow();
		chatWindow2.RenderPrepCustomers(compact: false, onCustomer: true, "cust-b");
		Pump();
		Snap(chatWindow2, "draft_customer_list");
		Drafts.Clear("cn:note:cust-a");
		void Snap(Window win, string name, double? width = null)
		{
			//IL_0053: Unknown result type (might be due to invalid IL or missing references)
			//IL_006f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0074: Unknown result type (might be due to invalid IL or missing references)
			//IL_0093: Unknown result type (might be due to invalid IL or missing references)
			if (win.Content is FrameworkElement frameworkElement)
			{
				double num = width ?? ((win.Width > 0.0) ? win.Width : 520.0);
				frameworkElement.Measure(new Size(num, double.PositiveInfinity));
				double height;
				if (win.SizeToContent != SizeToContent.Height)
				{
					height = win.Height;
				}
				else
				{
					Size desiredSize = frameworkElement.DesiredSize;
					height = desiredSize.Height;
				}
				double num2 = height;
				frameworkElement.Arrange(new Rect(0.0, 0.0, num, num2));
				frameworkElement.UpdateLayout();
				RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(num * 2.0), (int)(num2 * 2.0), 192.0, 192.0, PixelFormats.Pbgra32);
				renderTargetBitmap.Render(frameworkElement);
				PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
				{
					Frames = { BitmapFrame.Create(renderTargetBitmap) }
				};
				using (FileStream stream = File.Create(Path.Combine(dir, name + ".png")))
				{
					pngBitmapEncoder.Save(stream);
				}
				win.Close();
			}
		}
	}
}
