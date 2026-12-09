using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;

namespace SunderImpose;

internal static class ChatReceiptSelfTest
{
	public static int Run()
	{
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "receipts_" + Guid.NewGuid().ToString("N").Substring(0, 6));
		string text2 = Path.Combine(text, "a");
		string text3 = Path.Combine(text, "b");
		Directory.CreateDirectory(text2);
		Directory.CreateDirectory(text3);
		int num = 47901;
		int num2 = 47902;
		LanChat a = null;
		LanChat b = null;
		int fails = 0;
		try
		{
			a = new LanChat("SUNDER-TEST-RECEIPTS", "renu", "Renu", text2, text2, loopbackTest: true, num);
			b = new LanChat("SUNDER-TEST-RECEIPTS", "sonu", "Sonu", text3, text3, loopbackTest: true, num2);
			a.AddHelloTarget(new IPEndPoint(IPAddress.Loopback, num2));
			b.AddHelloTarget(new IPEndPoint(IPAddress.Loopback, num));
			a.Start();
			b.Start();
			bool flag = Wait(8000, () => a.Peers.Any((ChatPeer p) => p.Id == "sonu" && p.PubKey.Length > 0 && p.LanOnline) && b.Peers.Any((ChatPeer p) => p.Id == "renu" && p.PubKey.Length > 0 && p.LanOnline));
			Check(flag, "the two PCs found each other on the LAN (keys pinned)");
			if (!flag)
			{
				return 1;
			}
			a.Send("sonu", "Bhai job ready hai?");
			bool ok = Wait(4000, () => a.History("sonu").Any((ChatMessage m) => m.Mine && m.Text.Length > 0));
			Check(ok, "my line is in my own history right away");
			ChatMessage chatMessage = a.History("sonu").First((ChatMessage m) => m.Mine);
			Check(chatMessage.Ack == 0, "before any ack it sits at level 0 (single ✓)");
			bool ok2 = Wait(5000, () => b.History("renu").Any((ChatMessage m) => !m.Mine && m.Text == "Bhai job ready hai?"));
			Check(ok2, "the line reached the other PC");
			bool ok3 = Wait(5000, () => a.History("sonu").First((ChatMessage m) => m.Mine).Ack >= 1);
			Check(ok3, "delivered ack raised it to level 1 (grey ✓✓)");
			b.MarkRead("renu");
			bool ok4 = Wait(5000, () => a.History("sonu").First((ChatMessage m) => m.Mine).Ack >= 2);
			Check(ok4, "read ack raised it to level 2 (blue ✓✓)");
			b.MarkRead("renu");
			a.Send("sonu", "Dusra kaam bhi hai");
			Wait(5000, () => Enumerable.Count(b.History("renu"), (ChatMessage m) => !m.Mine) >= 2);
			b.MarkRead("renu");
			bool ok5 = Wait(5000, () => (from m in a.History("sonu")
				where m.Mine
				select m).All((ChatMessage m) => m.Ack >= 2));
			Check(ok5, "a single read ack blue-ticks every earlier line too");
			a.Send("*", "Sabke liye notice");
			Wait(3000, () => b.History("*").Any((ChatMessage m) => !m.Mine));
			Thread.Sleep(600);
			ChatMessage chatMessage2 = a.History("*").FirstOrDefault((ChatMessage m) => m.Mine && m.Text == "Sabke liye notice");
			Check(chatMessage2 != null && chatMessage2.Ack == 0, "a room line never gets a tick (Ack stays 0)");
			ChatMessage first = a.History("sonu").First((ChatMessage m) => m.Mine);
			int count = a.History("sonu").Count;
			int count2 = b.History("renu").Count;
			Check(b.MarkDone("renu", first.Id, done: true), "Sonu marks Renu's line done on his PC");
			bool flag2 = Wait(5000, () => a.History("sonu").First((ChatMessage m) => m.Id == first.Id).DoneAtUtc.HasValue);
			ChatMessage chatMessage3 = a.History("sonu").First((ChatMessage m) => m.Id == first.Id);
			Check(flag2 && chatMessage3.DoneBy == "Sonu", "…and the tick reaches Renu's PC, saying who marked it");
			Check(b.MarkDone("renu", first.Id, done: false), "Sonu takes the mark back");
			bool ok6 = Wait(5000, () => !a.History("sonu").First((ChatMessage m) => m.Id == first.Id).DoneAtUtc.HasValue);
			Check(ok6, "…and it goes on Renu's PC too");
			Check(!b.MarkDone("renu", first.Id, done: false), "taking back a mark that is not there changes nothing");
			Check(!b.MarkDone("renu", "no-such-line", done: true), "a line that is not in the chat cannot be marked");
			ChatMessage chatMessage4 = b.History("*").First((ChatMessage m) => !m.Mine && m.Text == "Sabke liye notice");
			Check(b.MarkDone("*", chatMessage4.Id, done: true), "a line of the room can be marked done too");
			bool ok7 = Wait(5000, () => a.History("*").First((ChatMessage m) => m.Text == "Sabke liye notice").DoneAtUtc.HasValue);
			Check(ok7, "…and the room line carries the tick on every PC");
			Thread.Sleep(400);
			Check(a.History("sonu").Count == count && b.History("renu").Count == count2, "a done mark never shows up as a message line (it is a control frame)");
			ChatPopup chatPopup = ChatPopup.ForRender(new ChatMessage
			{
				FromName = "Sonu",
				Text = "Job ready hai",
				AtUtc = DateTime.UtcNow
			});
			ChatPopup.TestUse(chatPopup);
			ChatPopup.CloseIfIdle();
			Check(!ChatPopup.TestShowing, "the popup closes itself once the chat window is in front");
			ChatPopup chatPopup2 = ChatPopup.ForRender(new ChatMessage
			{
				FromName = "Sonu",
				Text = "Job ready hai",
				AtUtc = DateTime.UtcNow
			});
			ChatPopup.TestUse(chatPopup2);
			chatPopup2.TestType("Haan bhej ");
			ChatPopup.CloseIfIdle();
			Check(ChatPopup.TestShowing, "a half-typed reply keeps the card — nothing typed is thrown away");
			ChatPopup.TestUse(null);
			try
			{
				chatPopup.Close();
				chatPopup2.Close();
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  threw: " + ex.Message);
			fails++;
		}
		finally
		{
			try
			{
				a?.Dispose();
			}
			catch
			{
			}
			try
			{
				b?.Dispose();
			}
			catch
			{
			}
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine((fails == 0) ? "\nALL RECEIPT CHECKS PASSED" : $"\n{fails} CHECK(S) FAILED");
		return (fails != 0) ? 1 : 0;
		void Check(bool flag3, string what)
		{
			Console.WriteLine((flag3 ? "PASS  " : "FAIL  ") + what);
			if (!flag3)
			{
				fails++;
			}
		}
	}

	private static bool Wait(int ms, Func<bool> cond)
	{
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(ms);
		while (DateTime.UtcNow < dateTime)
		{
			try
			{
				if (cond())
				{
					return true;
				}
			}
			catch
			{
			}
			Thread.Sleep(80);
		}
		try
		{
			return cond();
		}
		catch
		{
			return false;
		}
	}
}
