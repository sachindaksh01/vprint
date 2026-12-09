using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SunderImpose;

internal static class CloudSelfTest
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

	public static int Run(string[] args)
	{
		_fails = 0;
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "cloudtest_" + Guid.NewGuid().ToString("N").Substring(0, 6));
		Directory.CreateDirectory(text);
		try
		{
			Offline(text);
			LedgerChecks(text);
			if (args.Length >= 7 && args[1] == "live")
			{
				Live(text, args[2], args[3], args[4], args[5], args[6]);
			}
			if (args.Length >= 4 && args[1] == "interop")
			{
				Interop(args[2], args[3]);
			}
			if (args.Length >= 3 && args[1] == "ledger-vectors")
			{
				LedgerVectors(args[2]);
			}
			if (args.Length >= 3 && args[1] == "qr")
			{
				QrImages(args[2]);
			}
			if (args.Length >= 9 && args[1] == "portal-read")
			{
				PortalRead(text, args[2], args[3], args[4], args[5], args[6], args[7], args[8]);
			}
			if (args.Length >= 6 && args[1] == "relay-live")
			{
				RelayLive(text, args[2], args[3], args[4], args[5]);
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  threw: " + ex);
			_fails++;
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
		Console.WriteLine((_fails == 0) ? "\nALL CLOUD CHECKS PASSED" : $"\n{_fails} CHECK(S) FAILED");
		return (_fails != 0) ? 1 : 0;
	}

	private static void Offline(string root)
	{
		CloudVault cloudVault = CloudVault.Offline("SunderAI-custnotes", "SUNDER-TEST-RELAY-0001");
		byte[] bytes = Encoding.UTF8.GetBytes("{\"text\":\"500 cards, rate 650\"}");
		string b = cloudVault.Seal(bytes, "eid-1234567");
		byte[]? array = cloudVault.Open(b, "eid-1234567");
		Check(array != null && array.SequenceEqual(bytes), "seal → open round trip");
		Check(cloudVault.Open(b, "eid-other00") == null, "a blob moved to another entry id does not open");
		Check(CloudVault.Offline("SunderAI-custnotes", "OTHER-SHOP-SERIAL").Open(b, "eid-1234567") == null, "another shop's key cannot open it");
		Check(CloudVault.Offline("SunderAI-custnotes", "sunder-test-relay-0001").Open(b, "eid-1234567") != null, "the serial's spelling does not change the key");
		Check(CloudVault.Offline("SunderAI-chatbackup", "SUNDER-TEST-RELAY-0001").Open(b, "eid-1234567") == null, "notes and chat backup use different keys");
		long[] array2 = new long[5] { 1L, 1048575L, 1048576L, 1048577L, 3146245L };
		for (int i = 0; i < array2.Length; i++)
		{
			long num = array2[i];
			string text = Path.Combine(root, "f" + num);
			string text2 = text + ".sealed";
			string path = text + ".back";
			byte[] bytes2 = RandomNumberGenerator.GetBytes((int)num);
			File.WriteAllBytes(text, bytes2);
			using (FileStream src = File.OpenRead(text))
			{
				using FileStream dst = File.Create(text2);
				cloudVault.SealStream(src, dst, "fid-abcdefgh");
			}
			bool flag = new FileInfo(text2).Length == CloudVault.SealedSize(num);
			bool flag2;
			using (FileStream src2 = File.OpenRead(text2))
			{
				using FileStream dst2 = File.Create(path);
				flag2 = cloudVault.OpenStream(src2, dst2, "fid-abcdefgh");
			}
			Check((flag & flag2) && File.ReadAllBytes(path).SequenceEqual(bytes2), $"sealed stream of {num} bytes: exact predicted size, opens back byte-for-byte");
		}
		List<CnEntry> source = CustNotesStore.BuildTimeline(new List<CnEvent>
		{
			E(1L, "cust", "renu", "", new CnBody
			{
				name = "Sharma"
			}),
			E(2L, "note", "renu", "", new CnBody
			{
				text = "rate 650"
			}),
			E(3L, "order", "sonu", "", new CnBody
			{
				oname = "Cards",
				wid = "sonu",
				wname = "Sonu"
			}),
			E(4L, "strike", "sonu", "e2"),
			E(5L, "assign", "renu", "e3", new CnBody
			{
				wid = "rahul",
				wname = "Rahul"
			}),
			E(6L, "strike", "renu", "e2"),
			E(7L, "assign", "renu", "e2", new CnBody
			{
				wid = "x",
				wname = "X"
			})
		});
		CnEntry cnEntry = source.First((CnEntry x) => x.Ev.Eid == "e2");
		CnEntry cnEntry2 = source.First((CnEntry x) => x.Ev.Eid == "e3");
		Check(cnEntry.Strike?.Author == "renu", "only the writer's strike marks a note struck");
		Check(cnEntry2.WorkerName == "Rahul", "an assign line moves the order to its new handler");
		Check(Enumerable.Count(source, (CnEntry x) => x.Ev.Kind == "strike") == 0 && source.Any((CnEntry x) => x.Ev.Kind == "assign"), "strikes fold onto their entry; assign lines stay visible");
		Check(CustNotesStore.MobileKey("+91 98110-12345") == CustNotesStore.MobileKey("09811012345"), "mobile numbers match on their last ten digits");
		CustNotesStore sim = new CustNotesStore("http://127.0.0.1:9", "SUNDER-TEST-RELAY-0001", "fp", "me", "Renu", Path.Combine(root, "sim"));
		sim.AddCustomer("Sharma Stationers", "+91 98110 12345", "Sharma & Sons");
		sim.AddCustomer("Gupta Printers", "9876500000", "Gupta Offset");
		Check(Why("Ramesh", "", "09811012345") == "Sharma Stationers:Same mobile number", "same mobile, written differently → caught  (" + Why("Ramesh", "", "09811012345") + ")");
		Check(Why("M/s Sharma Stationers", "", "") == "Sharma Stationers:Same name", "\"M/s\" does not hide the same name  (" + Why("M/s Sharma Stationers", "", "") + ")");
		Check(Why("sharma stationery", "", "") == "Sharma Stationers:Similar name", "a one-letter spelling slip → similar  (" + Why("sharma stationery", "", "") + ")");
		Check(Why("Sharma Stationers Karnal", "", "") == "Sharma Stationers:Similar name", "the same name with the town added → similar  (" + Why("Sharma Stationers Karnal", "", "") + ")");
		Check(Why("Ravi", "Gupta Offset Pvt Ltd", "") == "Gupta Printers:Same company", "\"Pvt Ltd\" does not hide the same company  (" + Why("Ravi", "Gupta Offset Pvt Ltd", "") + ")");
		Check(Why("Gupta Offset", "", "") == "Gupta Printers:Same as their company", "the firm typed in the name box → caught  (" + Why("Gupta Offset", "", "") + ")");
		Check(Why("Sharma", "", "") == "(none)", "a lone surname is not a match (every Sharma would be)");
		Check(Why("Verma Traders", "", "") == "(none)", "an unrelated name is not a match");
		ChatMessage m = new ChatMessage
		{
			Mine = true,
			FromId = "me",
			Id = "aaaaaaaaaaaa",
			AtUtc = DateTime.UtcNow
		};
		ChatMessage m2 = new ChatMessage
		{
			Mine = false,
			FromId = "sonu",
			Id = "bbbbbbbbbbbb",
			AtUtc = DateTime.UtcNow
		};
		(string, string) tuple = ChatBackupStore.Parties("me", "sonu", m);
		Check(tuple.Item1 == "me" && tuple.Item2 == "sonu", "my line to Sonu = me → sonu");
		tuple = ChatBackupStore.Parties("me", "sonu", m2);
		Check(tuple.Item1 == "sonu" && tuple.Item2 == "me", "Sonu's line to me = sonu → me");
		tuple = ChatBackupStore.Parties("me", "*", m2);
		Check(tuple.Item1 == "sonu" && tuple.Item2 == "*", "a room line = sender → *");
		ChatMessage m3 = new ChatMessage
		{
			FromId = "sonu",
			Text = "old line",
			AtUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)
		};
		string text3 = ChatBackupStore.LineId("sonu", m3);
		string text4 = ChatBackupStore.LineId("sonu", m3);
		int ok;
		if (text3 == text4)
		{
			int i = text3.Length;
			ok = ((i >= 8 && i <= 64) ? 1 : 0);
		}
		else
		{
			ok = 0;
		}
		Check((byte)ok != 0, "a line from before message ids gets a stable id");
		static CnEvent E(long seq, string kind, string author, string refId = "", CnBody? body = null)
		{
			return new CnEvent
			{
				Seq = seq,
				Eid = "e" + seq,
				Kind = kind,
				Cid = "c1",
				Ref = refId,
				Author = author,
				AtUtc = DateTime.UtcNow.AddMinutes(seq),
				Body = (body ?? new CnBody())
			};
		}
		string Why(string n, string c, string mobile)
		{
			return (from x in sim.FindSimilar(n, c, mobile)
				select x.Customer.Name + ":" + x.Why).FirstOrDefault() ?? "(none)";
		}
	}

	private static void LedgerChecks(string root)
	{
		Check(Money.Paise("1,180.50") == 118050 && Money.Paise("₹ 650") == 65000 && Money.Paise("650/-") == 65000 && Money.Paise("Rs.1.305") == 131 && Money.Paise(".5") == 50 && Money.Paise("abc") == -1 && Money.Paise("") == -1 && Money.Paise("-5") == -1, "amounts as people type them: 1,180.50 · ₹ 650 · 650/- · Rs.1.305 (rounds) · .5 — and nonsense refused");
		Check(Money.QtyMilli("500") == 500000 && Money.QtyMilli("2.5") == 2500 && Money.QtyMilli("1,000") == 1000000 && Money.QtyMilli("0.1235") == 124, "quantities: 500 · 2.5 · 1,000 · 0.1235 (rounds at the fourth decimal)");
		Check(Money.Rs(12345678L) == "₹1,23,456.78" && Money.Rs(118000L) == "₹1,180" && Money.Rs(-50000L) == "-₹500" && Money.Amount(5L) == "0.05" && Money.Rs(1234567800L) == "₹1,23,45,678", "Indian grouping: ₹1,23,456.78 · ₹1,180 · -₹500 · ₹1,23,45,678  (" + Money.Rs(12345678L) + ")");
		Check(Money.Qty("2.500") == "2.5" && Money.Qty("1000") == "1,000" && Money.Pct(1800) == "18%" && Money.Pct(25) == "0.25%", "quantities and rates in words");
		CnBill cnBill = new CnBill
		{
			lines = 
			{
				L("Visiting cards", "500", 130L),
				L("Letterheads", "1000", 90L)
			},
			disc = 5000L
		};
		LedgerMath.Compute(cnBill);
		Check(cnBill.sub == 155000 && cnBill.total == 150000 && cnBill.rnd == 0L && cnBill.tax == 0, "no GST: 500 × ₹1.30 + 1000 × ₹0.90 − ₹50 = ₹1,500  (" + Money.Rs(cnBill.total) + ")");
		CnBill cnBill2 = new CnBill
		{
			lines = { L("Cards", "333", 130L, 1800) },
			taxm = "excl"
		};
		LedgerMath.Compute(cnBill2);
		Check(cnBill2.sub == 43290 && cnBill2.taxes.Count == 1 && cnBill2.taxes[0].cgst == 3896 && cnBill2.taxes[0].sgst == 3896 && cnBill2.tax == 7792 && cnBill2.total == 51100 && cnBill2.rnd == 18, $"GST on top 18 %: ₹432.90 → CGST ₹38.96 + SGST ₹38.96, round-off +₹0.18 → ₹511  ({Money.Rs(cnBill2.total)}, rnd {cnBill2.rnd})");
		CnBill cnBill3 = new CnBill
		{
			lines = { L("Banner", "1", 118000L, 1800) },
			taxm = "incl"
		};
		LedgerMath.Compute(cnBill3);
		Check(cnBill3.total == 118000 && cnBill3.taxes[0].taxable == 100000 && cnBill3.taxes[0].cgst == 9000 && cnBill3.tax == 18000, "GST included 18 %: ₹1,180 = ₹1,000 + ₹90 + ₹90, the price stays ₹1,180  (" + Money.Rs(cnBill3.taxes[0].taxable) + ")");
		CnBill cnBill4 = new CnBill
		{
			lines = 
			{
				L("Offset job", "1", 100000L, 1800),
				L("Paper", "1", 50000L, 500)
			},
			disc = 15000L,
			taxm = "excl"
		};
		LedgerMath.Compute(cnBill4);
		CnTax cnTax = cnBill4.taxes.FirstOrDefault((CnTax t) => t.tx == 1800);
		CnTax cnTax2 = cnBill4.taxes.FirstOrDefault((CnTax t) => t.tx == 500);
		Check(cnTax != null && cnTax.taxable == 90000 && cnTax.cgst == 8100 && cnTax2 != null && cnTax2.taxable == 45000 && cnTax2.cgst == 1125 && cnBill4.tax == 18450 && cnBill4.total == 153500 && cnBill4.rnd == 50, "a ₹150 discount split 2:1 over 18 % and 5 % lines before GST; ₹1,534.50 rounds half up to ₹1,535  (" + Money.Rs(cnBill4.total) + ")");
		CnBill cnBill5 = new CnBill
		{
			lines = { L("Offset job", "1", 90000L, 1800) },
			taxm = "excl",
			igst = true
		};
		LedgerMath.Compute(cnBill5);
		Check(cnBill5.taxes[0].igst == 16200 && cnBill5.taxes[0].cgst == 0L && cnBill5.total == 106200, "another state: IGST 18 % instead of CGST + SGST");
		CnBill cnBill6 = new CnBill
		{
			lines = { L("Cards", "333", 130L, 1800) },
			taxm = "excl"
		};
		LedgerMath.Compute(cnBill6, round: false);
		Check(cnBill6.total == 51082 && cnBill6.rnd == 0, "a shop that keeps paise: no round-off");
		CnBill cnBill7 = new CnBill
		{
			lines = { L("Cards", "10", 1000L) },
			disc = 999999L
		};
		LedgerMath.Compute(cnBill7);
		Check(cnBill7.disc == 10000 && cnBill7.total == 0, "a discount can never be more than the bill");
		Check(LedgerMath.Fy("2026-03-31") == "25-26" && LedgerMath.Fy("2026-04-01") == "26-27", "financial year turns on 1 April");
		CnEvent e = new CnEvent
		{
			Kind = "bill",
			No = 42L,
			Fy = "26-27",
			Body = new CnBody
			{
				bill = new CnBill
				{
					pfx = "spp"
				}
			}
		};
		CnEvent e2 = new CnEvent
		{
			Kind = "pay",
			No = 7L,
			Fy = "26-27",
			Body = new CnBody
			{
				pay = new CnPay
				{
					pfx = "SPP"
				}
			}
		};
		Check(LedgerMath.BillNo(e) == "SPP/26-27/0042" && LedgerMath.ReceiptNo(e2) == "SPP/RC/26-27/0007" && LedgerMath.BillNo(new CnEvent
		{
			Kind = "bill",
			No = 0L,
			Body = new CnBody
			{
				bill = new CnBill()
			}
		}) == "", "bill SPP/26-27/0042 · receipt SPP/RC/26-27/0007 · no number before the portal gives one");
		long seq = 0L;
		CnBill cnBill8 = new CnBill
		{
			date = "2026-09-01",
			lines = { L("Banner", "1", 118000L) },
			paid = 
			{
				new CnPaid
				{
					m = "upi",
					a = 18000L
				}
			}
		};
		LedgerMath.Compute(cnBill8);
		CnBill cnBill9 = new CnBill
		{
			date = "2026-09-10",
			lines = { L("Cards", "590", 130L) }
		};
		LedgerMath.Compute(cnBill9);
		LedgerView ledgerView = LedgerMath.Fold(new List<CnEvent>
		{
			M("cust", "renu", new CnBody
			{
				name = "Sharma"
			}),
			M("adj", "renu", new CnBody
			{
				adj = new CnAdj
				{
					amt = 450000L,
					side = "dr",
					atype = "open",
					date = "2026-04-01"
				}
			}),
			M("bill", "renu", new CnBody
			{
				bill = cnBill8
			}),
			M("pay", "sonu", new CnBody
			{
				pay = new CnPay
				{
					amt = 50000L,
					mode = "cash",
					date = "2026-09-05"
				}
			}),
			M("bill", "sonu", new CnBody
			{
				bill = cnBill9
			}),
			M("void", "sonu", new CnBody
			{
				why = "Wrong customer"
			}, "m5"),
			M("adj", "renu", new CnBody
			{
				adj = new CnAdj
				{
					amt = 10000L,
					side = "cr",
					atype = "disc",
					date = "2026-09-12"
				}
			}),
			M("void", "renu", new CnBody
			{
				why = "second cancel of the same bill"
			}, "m5")
		});
		Check(ledgerView.Balance == 490000 && ledgerView.Billed == 118000 && ledgerView.Received == 68000 && ledgerView.Charged == 450000 && ledgerView.Credited == 10000, "account: ₹4,500 opening + ₹1,180 bill − ₹180 paid − ₹500 received − ₹100 discount = ₹4,900 due  (" + Money.Rs(ledgerView.Balance) + ")");
		Check(ledgerView.Voids.Count == 1 && ledgerView.Voids["m5"].Author == "sonu" && Enumerable.Count(ledgerView.Lines, (LedgerLine l) => l.Void != null) == 1, "a cancelled bill is listed, struck, and not counted; a second cancellation changes nothing");
		Check(ledgerView.BillDue.TryGetValue("m3", out var value) && value == 100000 && !ledgerView.BillDue.ContainsKey("m5"), "the ₹600 received settles the oldest dues (the opening balance) first: the bill still has ₹1,000 due  (" + Money.Rs(value) + ")");
		Check(ledgerView.Lines.Select((LedgerLine l) => l.Balance).SequenceEqual(new long[6] { 450000L, 568000L, 550000L, 500000L, 500000L, 490000L }), "running balance line by line: 4,500 · 5,680 · 5,500 · 5,000 · (cancelled) 5,000 · 4,900");
		CnBill cnBill10 = new CnBill
		{
			date = "2026-09-02",
			lines = { L("Cards", "1", 50000L) },
			paid = 
			{
				new CnPaid
				{
					m = "cash",
					a = 60000L
				}
			}
		};
		LedgerMath.Compute(cnBill10);
		LedgerView ledgerView2 = LedgerMath.Fold(new CnEvent[1] { M("bill", "renu", new CnBody
		{
			bill = cnBill10
		}) });
		Check(ledgerView2.Balance == -10000 && ledgerView2.BillDue[ledgerView2.Lines[0].Ev.Eid] == 0, "₹600 paid on a ₹500 bill: the bill is paid and ₹100 stays as an advance");
		CnBill cnBill11 = new CnBill
		{
			date = "2026-09-15",
			cname = "Ramesh",
			lines = { L("Photocopy", "130", 500L) },
			paid = 
			{
				new CnPaid
				{
					m = "cash",
					a = 65000L
				}
			}
		};
		LedgerMath.Compute(cnBill11);
		CnBill cnBill12 = new CnBill
		{
			date = "2026-09-15",
			lines = { L("Lamination", "2", 2000L) },
			paid = 
			{
				new CnPaid
				{
					m = "cash",
					a = 4000L
				}
			}
		};
		LedgerMath.Compute(cnBill12);
		List<CnEvent> list = new List<CnEvent>
		{
			M("bill", "renu", new CnBody
			{
				bill = cnBill11
			}),
			M("bill", "renu", new CnBody
			{
				bill = cnBill12
			})
		};
		list.Add(M("void", "renu", new CnBody
		{
			why = "Typed twice"
		}, list[1].Eid));
		List<CnEvent> item = new List<CnEvent> { M("pay", "renu", new CnBody
		{
			pay = new CnPay
			{
				amt = 50000L,
				mode = "upi",
				date = "2026-09-15"
			}
		}) };
		DayBook dayBook = LedgerMath.Day("2026-09-15", new (string, List<CnEvent>)[2]
		{
			("Walk-in", list),
			("Sharma", item)
		});
		Check(dayBook.Sales == 65000 && dayBook.Collected == 115000 && dayBook.ByMode.GetValueOrDefault("cash") == 65000 && dayBook.ByMode.GetValueOrDefault("upi") == 50000 && dayBook.Bills == 1 && dayBook.Cancelled == 1 && dayBook.Entries.Any(((CnEvent Ev, string Customer, CnEvent Void) x) => x.Customer == "Ramesh"), "the day: ₹650 sold, ₹1,150 in (₹650 cash + ₹500 UPI), one bill cancelled  (" + Money.Rs(dayBook.Collected) + ")");
		List<CnItem> list2 = LedgerMath.Items(new CnEvent[4]
		{
			M("item", "renu", new CnBody
			{
				itm = new CnItem
				{
					iid = "i1",
					n = "Visiting cards",
					r = 130L
				}
			}),
			M("item", "renu", new CnBody
			{
				itm = new CnItem
				{
					iid = "i2",
					n = "Letterhead",
					r = 90L
				}
			}),
			M("item", "sonu", new CnBody
			{
				itm = new CnItem
				{
					iid = "i1",
					n = "Visiting cards",
					r = 140L
				}
			}),
			M("item", "sonu", new CnBody
			{
				itm = new CnItem
				{
					iid = "i2",
					n = "Letterhead",
					off = true
				}
			})
		});
		Check(list2.Count == 1 && list2[0].r == 140, "item list: the latest rate wins, an item taken off is gone from the list");
		Check(LedgerMath.UpiLink(new CnShop
		{
			upi = "shop@upi",
			name = "Sunder Printing"
		}, 118000L, "Bill 26-27/0042") == "upi://pay?pa=shop@upi&pn=Sunder%20Printing&cu=INR&am=1180.00&tn=Bill%2026-27%2F0042", "UPI scan-to-pay link for the exact amount");
		CustNotesStore custNotesStore = new CustNotesStore("http://127.0.0.1:9", "SUNDER-TEST-RELAY-0001", "fp", "renu", "Renu", Path.Combine(root, "ledger"));
		string cid = custNotesStore.AddCustomer("Sharma Stationers", "9811012345", "");
		string eid = custNotesStore.AddBill(cid, new CnBill
		{
			lines = { L("Cards", "500", 130L) },
			paid = 
			{
				new CnPaid
				{
					m = "cash",
					a = 30000L
				}
			}
		});
		CnEvent cnEvent = custNotesStore.Entry(cid, eid);
		Check(cnEvent.Body.bill.total == 65000 && custNotesStore.Find(cid).Due == 35000 && custNotesStore.Find(cid).HasLedger, "a bill saved on this PC shows in the customer list at once: ₹350 due  (" + Money.Rs(custNotesStore.Find(cid).Due) + ")");
		Check(custNotesStore.CanVoid(cnEvent) && !custNotesStore.CanVoid(new CnEvent
		{
			Kind = "bill",
			Author = "someone-else"
		}), "this PC may cancel its own bill, not someone else's");
		Check(custNotesStore.Void(cid, eid, "Rate was wrong") && custNotesStore.Find(cid).Due == 0L && custNotesStore.Timeline(cid).First((CnEntry x) => x.Ev.Eid == eid).Void?.Body.why == "Rate was wrong", "cancelling it clears the due and keeps the bill with the reason");
		Check(!custNotesStore.Void(cid, eid, "again"), "a bill cannot be cancelled twice");
		byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new CnBody
		{
			text = "just a note"
		});
		Check(!Encoding.UTF8.GetString(bytes).Contains("\"bill\""), "a plain note carries no empty ledger parts");
		static CnLine L(string n, string q, long r, int tx = 0)
		{
			return new CnLine
			{
				n = n,
				q = q,
				r = r,
				tx = tx
			};
		}
		CnEvent M(string kind, string author, CnBody body, string refId = "")
		{
			return new CnEvent
			{
				Seq = ++seq,
				Eid = "m" + seq,
				Kind = kind,
				Cid = "c1",
				Ref = refId,
				Author = author,
				AtUtc = DateTime.UtcNow.AddMinutes(seq),
				Body = body
			};
		}
	}

	private static void LedgerVectors(string path)
	{
		Random random = new Random(20260915);
		List<object> list = new List<object>();
		string[] array = new string[15]
		{
			"1", "2", "3", "7", "10", "25", "100", "250", "333", "500",
			"1000", "2.5", "0.75", "1.125", "12.345"
		};
		int[] array2 = new int[7] { 0, 250, 500, 1200, 1800, 2800, 4000 };
		for (int i = 0; i < 400; i++)
		{
			CnBill cnBill = new CnBill();
			cnBill.taxm = (new string[3] { "", "excl", "incl" })[random.Next(3)];
			cnBill.igst = random.Next(4) == 0;
			CnBill cnBill2 = cnBill;
			int num = 1 + random.Next(5);
			for (int j = 0; j < num; j++)
			{
				cnBill2.lines.Add(new CnLine
				{
					n = "Item " + j,
					q = array[random.Next(array.Length)],
					r = ((random.Next(6) == 0) ? random.Next(1, 9999999) : random.Next(1, 200000)),
					tx = array2[random.Next(array2.Length)]
				});
			}
			long num2 = cnBill2.lines.Sum((CnLine l) => LedgerMath.LineAmount(l.q, l.r));
			cnBill2.disc = ((random.Next(3) == 0) ? ((long)((double)num2 * random.NextDouble() * 0.3)) : 0);
			if (random.Next(3) == 0)
			{
				cnBill2.paid.Add(new CnPaid
				{
					m = "upi",
					a = random.Next(1, 500000)
				});
			}
			bool round = random.Next(5) != 0;
			CnBill input = JsonSerializer.Deserialize<CnBill>(JsonSerializer.Serialize(cnBill2));
			LedgerMath.Compute(cnBill2, round);
			list.Add(new
			{
				input = input,
				round = round,
				output = cnBill2
			});
		}
		string[] source = new string[14]
		{
			"1,180.50", "₹ 650", "650/-", "Rs.1.305", ".5", "abc", "", "-5", "0.005", "0.004",
			"99999999999.99", "12.3456", "1 000", "INR 45"
		};
		string[] source2 = new string[9] { "500", "2.5", "1,000", "0.1235", "0.00049", "abc", "", "3.", "999999999.9999" };
		long[] source3 = new long[10] { 0L, 5L, 50L, 99L, 100L, 118000L, 12345678L, -50000L, 1234567800L, 99999999999L };
		List<CnEvent> list2 = new List<CnEvent>();
		long num3 = 0L;
		(string, CnBody)[] array3 = new (string, CnBody)[7]
		{
			("adj", new CnBody
			{
				adj = new CnAdj
				{
					amt = 450000L,
					side = "dr",
					atype = "open",
					date = "2026-04-01"
				}
			}),
			("bill", new CnBody
			{
				bill = ((Func<CnBill>)(() =>
				{
					CnBill cnBill3 = new CnBill
					{
						date = "2026-09-01",
						lines = 
						{
							new CnLine
							{
								n = "Banner",
								q = "1",
								r = 118000L
							}
						},
						paid = 
						{
							new CnPaid
							{
								m = "upi",
								a = 18000L
							}
						}
					};
					LedgerMath.Compute(cnBill3);
					return cnBill3;
				}))()
			}),
			("pay", new CnBody
			{
				pay = new CnPay
				{
					amt = 50000L,
					mode = "cash",
					date = "2026-09-05"
				}
			}),
			("bill", new CnBody
			{
				bill = ((Func<CnBill>)(() =>
				{
					CnBill cnBill3 = new CnBill
					{
						date = "2026-08-10",
						lines = 
						{
							new CnLine
							{
								n = "Cards",
								q = "590",
								r = 130L
							}
						}
					};
					LedgerMath.Compute(cnBill3);
					return cnBill3;
				}))()
			}),
			("adj", new CnBody
			{
				adj = new CnAdj
				{
					amt = 10000L,
					side = "cr",
					atype = "disc",
					date = "2026-09-12"
				}
			}),
			("bill", new CnBody
			{
				bill = ((Func<CnBill>)(() =>
				{
					CnBill cnBill3 = new CnBill
					{
						date = "2026-09-13",
						lines = 
						{
							new CnLine
							{
								n = "Flex",
								q = "12.5",
								r = 2200L
							}
						},
						paid = 
						{
							new CnPaid
							{
								m = "cash",
								a = 40000L
							}
						}
					};
					LedgerMath.Compute(cnBill3);
					return cnBill3;
				}))()
			}),
			("void", new CnBody
			{
				why = "test"
			})
		};
		for (int num4 = 0; num4 < array3.Length; num4++)
		{
			(string, CnBody) tuple = array3[num4];
			string item = tuple.Item1;
			CnBody item2 = tuple.Item2;
			num3++;
			list2.Add(new CnEvent
			{
				Seq = num3,
				Eid = "v" + num3,
				Kind = item,
				Cid = "c1",
				Ref = ((item == "void") ? "v4" : ""),
				Author = "renu",
				AtUtc = new DateTime(2026, 9, 15, 10, 0, 0, DateTimeKind.Utc).AddMinutes(num3),
				Body = item2
			});
		}
		LedgerView ledgerView = LedgerMath.Fold(list2);
		var value = new
		{
			bills = list,
			amounts = source.Select((string a) => new
			{
				s = a,
				paise = Money.Paise(a)
			}),
			quantities = source2.Select((string q) => new
			{
				s = q,
				milli = Money.QtyMilli(q)
			}),
			formats = source3.Select((long p) => new
			{
				p = p,
				rs = Money.Rs(p),
				amount = Money.Amount(p)
			}),
			fy = new string[3] { "2026-03-31", "2026-04-01", "2030-12-31" }.Select((string d) => new
			{
				d = d,
				fy = LedgerMath.Fy(d)
			}),
			ledger = new
			{
				events = list2.Select((CnEvent e) => new
				{
					seq = e.Seq,
					eid = e.Eid,
					kind = e.Kind,
					cid = e.Cid,
					@ref = e.Ref,
					author = e.Author,
					at = e.AtUtc.ToString("o"),
					body = e.Body
				}),
				balance = ledgerView.Balance,
				billed = ledgerView.Billed,
				received = ledgerView.Received,
				charged = ledgerView.Charged,
				credited = ledgerView.Credited,
				billDue = ledgerView.BillDue,
				running = ledgerView.Lines.Select((LedgerLine l) => new
				{
					Kind = l.Kind,
					Dr = l.Dr,
					Cr = l.Cr,
					Balance = l.Balance,
					voided = (l.Void != null)
				})
			}
		};
		File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		}));
		Console.WriteLine($"LEDGER VECTORS {list.Count} bills → {path}");
	}

	private static void QrImages(string dir)
	{
		Directory.CreateDirectory(dir);
		List<(string, string)> list = new List<(string, string)>
		{
			("upi_bill", LedgerMath.UpiLink(new CnShop
			{
				upi = "sunderprinting@okicici",
				name = "Sunder Printing Press"
			}, 118000L, "Bill SPP/26-27/0042")),
			("upi_due", LedgerMath.UpiLink(new CnShop
			{
				upi = "9811012345@paytm",
				name = "Sharma & Sons (Karnal)"
			}, 1234567L, "Account due")),
			("upi_short", LedgerMath.UpiLink(new CnShop
			{
				upi = "a@b"
			}, 0L, "")),
			("hindi", "स\u0941\u0902दर प\u094dर\u093f\u0902ट\u093f\u0902ग प\u094dर\u0947स — ब\u093fल ₹1,180")
		};
		int[] array = new int[11]
		{
			0, 14, 26, 42, 62, 84, 106, 122, 152, 180,
			213
		};
		for (int i = 1; i <= 10; i++)
		{
			StringBuilder stringBuilder = new StringBuilder();
			int num = 0;
			while (stringBuilder.Length < array[i])
			{
				stringBuilder.Append((char)(65 + (num * 7 + i) % 26));
				num++;
			}
			list.Add(("full_v" + i, stringBuilder.ToString()));
		}
		List<object> list2 = new List<object>();
		foreach (var item3 in list)
		{
			string item = item3.Item1;
			string item2 = item3.Item2;
			bool[,] array2 = QrCode.Encode(item2);
			if (array2 == null)
			{
				Console.WriteLine("FAIL  QR could not encode " + item);
				_fails++;
				continue;
			}
			int length = array2.GetLength(0);
			int num2 = 8;
			int num3 = (length + 8) * num2;
			byte[] array3 = new byte[num3 * num3];
			for (int j = 0; j < array3.Length; j++)
			{
				array3[j] = byte.MaxValue;
			}
			for (int k = 0; k < length; k++)
			{
				for (int l = 0; l < length; l++)
				{
					if (!array2[k, l])
					{
						continue;
					}
					for (int m = 0; m < num2; m++)
					{
						for (int n = 0; n < num2; n++)
						{
							array3[((k + 4) * num2 + m) * num3 + (l + 4) * num2 + n] = 0;
						}
					}
				}
			}
			BitmapSource source = BitmapSource.Create(num3, num3, 96.0, 96.0, PixelFormats.Gray8, null, array3, num3);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(source));
			using (FileStream stream = File.Create(Path.Combine(dir, item + ".png")))
			{
				pngBitmapEncoder.Save(stream);
			}
			list2.Add(new
			{
				file = item + ".png",
				text = item2,
				version = (length - 17) / 4
			});
		}
		Check(QrCode.Encode(new string('x', 214)) == null, "a text longer than version 10 holds is refused, not cut");
		File.WriteAllText(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(list2, new JsonSerializerOptions
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		Console.WriteLine($"QR IMAGES {list2.Count} → {dir}");
	}

	private static void Interop(string vectorJson, string streamPath)
	{
		CloudVault cloudVault = CloudVault.Offline("SunderAI-custnotes", "SUNDER-TEST-RELAY-0001");
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(vectorJson));
		string aad = jsonDocument.RootElement.GetProperty("eid").GetString();
		string b = jsonDocument.RootElement.GetProperty("sealed").GetString();
		string fid = jsonDocument.RootElement.GetProperty("fid").GetString();
		byte[] array = cloudVault.Open(b, aad);
		CnBody cnBody = ((array == null) ? null : JsonSerializer.Deserialize<CnBody>(array));
		Check(cnBody?.text == "Rate ₹650 — 500 cards, matt lam" && cnBody.by == "Sonu (phone)" && cnBody.files.Count == 1 && cnBody.files[0].size == 12345, "the PC opens an entry the phone sealed (same key from a messy serial spelling, same layout, same AAD)");
		Check(new FileInfo(streamPath).Length == CloudVault.SealedSize(1048593L), "the phone's sealed file is exactly the size the PC predicts");
		using (FileStream src = File.OpenRead(streamPath))
		{
			using MemoryStream memoryStream = new MemoryStream();
			bool flag = cloudVault.OpenStream(src, memoryStream, fid);
			byte[] array2 = memoryStream.ToArray();
			bool flag2 = array2.Length == 1048593;
			int num = 0;
			while (flag2 && num < array2.Length)
			{
				flag2 = array2[num] == (byte)((num * 31 + 7) & 0xFF);
				num += 997;
			}
			Check(flag & flag2, "the PC opens the phone's two-chunk sealed file byte-for-byte");
		}
		string text = cloudVault.Seal(Encoding.UTF8.GetBytes("{\"by\":\"Renu (PC)\",\"text\":\"Order confirmed\"}"), "csvector00000001");
		Console.WriteLine("PCVECTOR " + text);
	}

	private static bool WaitFor(Func<bool> cond, int ms)
	{
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(ms);
		while (DateTime.UtcNow < dateTime)
		{
			if (cond())
			{
				return true;
			}
			Thread.Sleep(150);
		}
		return cond();
	}

	private static JsonElement Post(string url, object body)
	{
		using HttpClient httpClient = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
		using StringContent content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
		using HttpResponseMessage httpResponseMessage = httpClient.PostAsync(url, content).GetAwaiter().GetResult();
		return JsonDocument.Parse(httpResponseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone();
	}

	private static string JStr(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private static void RelayLive(string root, string api, string serial, string fpA, string fpB)
	{
		api = api.TrimEnd('/');
		string idA = "rlA" + DateTime.UtcNow.ToString("mmssff");
		string idB = "rlB" + DateTime.UtcNow.ToString("mmssff");
		string histA = Path.Combine(root, "ha");
		LanChat A = new LanChat(serial, idA, "Owner PC", histA, Path.Combine(root, "ia"), loopbackTest: true, 47961);
		LanChat B = new LanChat(serial, idB, "Counter PC", Path.Combine(root, "hb"), Path.Combine(root, "ib"), loopbackTest: true, 47962);
		long cnSeen = 0L;
		A.CustNotesTop += (long value4) =>
		{
			Interlocked.Exchange(ref cnSeen, value4);
		};
		A.EnableRelay(api, fpA);
		A.RelayFast = true;
		B.EnableRelay(api, fpB);
		B.RelayFast = false;
		A.Start();
		B.Start();
		try
		{
			Check(WaitFor(() => A.Peers.Any((ChatPeer p) => p.Id == idB && p.RemoteOnline) && B.Peers.Any((ChatPeer p) => p.Id == idA && p.RemoteOnline), 40000), "relay: the two LAN-blind PCs see each other online through the portal");
			Thread.Sleep(3000);
			DateTime t0 = DateTime.UtcNow;
			B.Send(idA, "fast lane to the window " + t0.Ticks);
			bool flag = WaitFor(() => A.History(idB).Any((ChatMessage m) => m.Text.Contains(t0.Ticks.ToString()) && !m.Mine), 20000);
			double totalSeconds = (DateTime.UtcNow - t0).TotalSeconds;
			Check(flag && totalSeconds < 5.5, $"a line reaches the PC with the chat open in {totalSeconds:0.0} s (peek every 2 s; was up to 5 s)");
			DateTime t1 = DateTime.UtcNow;
			A.Send(idB, "to the tray PC " + t1.Ticks);
			bool flag2 = WaitFor(() => B.History(idA).Any((ChatMessage m) => m.Text.Contains(t1.Ticks.ToString()) && !m.Mine), 30000);
			double totalSeconds2 = (DateTime.UtcNow - t1).TotalSeconds;
			Check(flag2 && totalSeconds2 < 7.5, $"a line reaches the PC in the tray in {totalSeconds2:0.0} s (peek every 4 s; was up to 15 s)");
			long before = Interlocked.Read(in cnSeen);
			string text = "rl" + Guid.NewGuid().ToString("N").Substring(0, 20);
			Dictionary<string, string> dictionary = new Dictionary<string, string>
			{
				["eid"] = text,
				["kind"] = "cust",
				["cid"] = "rl" + Guid.NewGuid().ToString("N").Substring(0, 12),
				["ref"] = "",
				["sealed"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
			};
			JsonElement jsonElement = Post(api + "/custnotes.php", new
			{
				action = "push",
				serial = serial,
				fingerprint = fpB,
				id = idB,
				events = new Dictionary<string, string>[1] { dictionary }
			});
			DateTime utcNow = DateTime.UtcNow;
			bool num = jsonElement.TryGetProperty("results", out var value) && JStr(value, text) == "ok";
			bool flag3 = WaitFor(() => Interlocked.Read(in cnSeen) > before, 12000);
			Check(num & flag3, $"a customer entry written on another PC reaches this PC's Customers hint in {(DateTime.UtcNow - utcNow).TotalSeconds:0.0} s (was: the next 3-minute pull)");
			JsonElement e = Post(api + "/pair.php", new
			{
				action = "person_add",
				serial = serial,
				fingerprint = fpA,
				name = "Relay Mobile User"
			});
			if (JStr(e, "error").StartsWith("Unknown action"))
			{
				Console.WriteLine("SKIP  mobile users: this portal does not have them yet");
				return;
			}
			string pid = JStr(e, "person_id");
			JsonElement e2 = Post(api + "/pair.php", new
			{
				action = "claim",
				serial = serial,
				code = JStr(e, "code"),
				name = "Relay phone",
				ua = "selftest"
			});
			string dev = JStr(e2, "device_id");
			string text2 = JStr(e2, "token");
			JsonElement jsonElement2 = Post(api + "/chat_relay.php", new
			{
				action = "sync",
				serial = serial,
				device_token = text2,
				id = dev,
				nm = "",
				ah = "",
				pk = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
				cursor = 0
			});
			Check(pid.StartsWith("mu") && text2.Length > 0 && jsonElement2.TryGetProperty("ok", out var value2) && value2.GetBoolean(), "the admin PC adds a mobile user, whose phone joins and syncs");
			Check(WaitFor(() => A.Peers.Any((ChatPeer p) => p.Id == pid && p.Name == "Relay Mobile User" && p.Devices == 1), 25000), "the mobile user shows on the PC as a person of their own (not as someone's phone)");
			Check(WaitFor(() =>
			{
				try
				{
					using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(histA, "roster.json")));
					return jsonDocument.RootElement.EnumerateArray().Any((JsonElement e3) => JStr(e3, "Id") == dev && JStr(e3, "OwnerId") == pid);
				}
				catch
				{
					return false;
				}
			}, 15000), "the PC remembers whose phone it is across a restart (roster.json keeps OwnerId)");
			Check(Post(api + "/pair.php", new
			{
				action = "person_remove",
				serial = serial,
				fingerprint = fpA,
				person_id = pid
			}).TryGetProperty("ok", out var value3) && value3.GetBoolean() && WaitFor(() => A.Peers.All((ChatPeer p) => p.Id != pid) && A.Device(dev) == null, 25000), "removed on the admin PC: the mobile user leaves this PC's list within one full sync");
		}
		finally
		{
			A.Dispose();
			B.Dispose();
		}
	}

	private static void PortalRead(string root, string api, string serial, string fp, string id, string cid, string name, string mob)
	{
		CustNotesStore custNotesStore = new CustNotesStore(api, serial, fp, id, "Test PC", Path.Combine(root, "portalread"));
		Check(custNotesStore.SyncBlocking(), "the PC reaches the portal");
		CnCustomer cnCustomer = custNotesStore.Find(cid);
		Check(cnCustomer != null && cnCustomer.Name == name && cnCustomer.Mobile == mob, $"the PC's customer list shows the details changed in My Account ({cnCustomer?.Name} · {cnCustomer?.Mobile})");
		CnEntry cnEntry = custNotesStore.Timeline(cid).LastOrDefault((CnEntry x) => x.Ev.Kind == "custedit");
		Check(cnEntry != null && cnEntry.Ev.Author == "my-account" && cnEntry.Ev.Body.by == "My Account" && cnEntry.Ev.Rejected.Length == 0, "…and the customer's record says My Account made the change");
	}

	private static void Live(string root, string serial, string fpA, string idA, string fpB, string idB)
	{
		string apiBase = "https://printji.in/impose/api";
		CustNotesStore custNotesStore = new CustNotesStore(apiBase, serial, fpA, idA, "Renu", Path.Combine(root, "notesA"));
		CustNotesStore B = new CustNotesStore(apiBase, serial, fpB, idB, "Sonu", Path.Combine(root, "notesB"));
		string text = Path.Combine(root, "whatsapp approval.png");
		byte[] bytes = RandomNumberGenerator.GetBytes(180000);
		File.WriteAllBytes(text, bytes);
		string cid = custNotesStore.AddCustomer("Sharma Stationers", "+91 98110 12345", "Sharma & Sons");
		custNotesStore.AddNote(cid, "500 visiting cards, 350gsm matt lam — rate 650", new string[1] { text }, new CnLink[1]
		{
			new CnLink
			{
				path = "\\\\DESIGN-PC\\Jobs\\sharma\\cards_final.cdr",
				name = "cards_final.cdr"
			}
		});
		custNotesStore.AddOrder(cid, "Visiting cards", "350gsm matt lam", "500", "Deliver Friday", "digital", null, new CnLink[1]
		{
			new CnLink
			{
				path = "\\\\DESIGN-PC\\Jobs\\sharma\\cards_print.pdf",
				name = "cards_print.pdf"
			}
		}, idB, "Sonu");
		Check(custNotesStore.Timeline(cid).All((CnEntry x) => x.Pending), "entries show at once, waiting for the server");
		Check(custNotesStore.SyncBlocking(), "A reaches the portal");
		Check(custNotesStore.Timeline(cid).All((CnEntry x) => !x.Pending && x.Ev.Seq > 0), "after the sync every entry has the server's order");
		Check(!custNotesStore.IsUploading(custNotesStore.Timeline(cid).First((CnEntry x) => x.Ev.Kind == "note").Ev.Body.files[0].fid), "the screenshot is uploaded");
		Check(B.SyncBlocking(), "B reaches the portal");
		CnCustomer cnCustomer = B.Customers().FirstOrDefault((CnCustomer c) => c.Cid == cid);
		Check(cnCustomer?.Name == "Sharma Stationers" && cnCustomer.Firm == "Sharma & Sons", "B sees the customer A added");
		Check(cnCustomer != null && cnCustomer.NewCount == 0, "a PC's first pull marks nothing as new");
		List<CnEntry> source = B.Timeline(cid);
		CnEntry cnEntry = source.First((CnEntry x) => x.Ev.Kind == "note");
		CnEntry cnEntry2 = source.First((CnEntry x) => x.Ev.Kind == "order");
		Check(cnEntry.Ev.Body.text.Contains("rate 650") && cnEntry.Ev.Author == idA && cnEntry.Ev.Body.by == "Renu", "B reads A's note with its writer");
		Check(cnEntry.Ev.Body.links.Count == 1 && cnEntry.Ev.Body.links[0].name == "cards_final.cdr", "the network link travels as a name + path");
		Check(cnEntry2.Ev.Body.print == "digital" && cnEntry2.WorkerName == "Sonu" && cnEntry2.Ev.Body.qty == "500", "B reads the order: digital, 500, handled by Sonu");
		Check(!B.Strike(cid, cnEntry.Ev.Eid), "B cannot strike A's note");
		CnFile fileB = cnEntry.Ev.Body.files[0];
		string got = null;
		B.FileReady += (string fid) =>
		{
			if (fid == fileB.fid)
			{
				got = B.LocalFile(fileB);
			}
		};
		B.RequestFile(fileB);
		Check(WaitFor(() => got != null, 60000) && File.ReadAllBytes(got).SequenceEqual(bytes), "B downloads the screenshot byte-for-byte");
		B.Assign(cid, cnEntry2.Ev.Eid, idA, "Renu");
		Check(B.SyncBlocking(), "B's assign goes up");
		Check(custNotesStore.Strike(cid, custNotesStore.Timeline(cid).First((CnEntry x) => x.Ev.Kind == "note").Ev.Eid), "A strikes A's own note");
		Check(custNotesStore.SyncBlocking(), "A's strike goes up and A pulls B's assign");
		List<CnEntry> source2 = custNotesStore.Timeline(cid);
		Check(source2.First((CnEntry x) => x.Ev.Kind == "order").WorkerName == "Renu", "A sees the order now handled by Renu");
		Check(source2.First((CnEntry x) => x.Ev.Kind == "note").Strike != null, "A's note is struck through (and still there)");
		custNotesStore.AddNote(cid, "Customer called again — wants 1000 now");
		custNotesStore.SyncBlocking();
		B.SyncBlocking();
		CnCustomer? cnCustomer2 = B.Find(cid);
		Check(cnCustomer2 != null && cnCustomer2.NewCount == 1, "B shows 1 new entry on the customer");
		B.MarkSeen(cid);
		CnCustomer? cnCustomer3 = B.Find(cid);
		Check(cnCustomer3 != null && cnCustomer3.NewCount == 0 && B.NewTotal == 0, "opening the customer clears it");
		Check(B.Search("1000 now").Any(((CnCustomer Customer, string Hit) h) => h.Customer.Cid == cid), "search finds a customer by words inside a note");
		Check(B.Search("12345").Any(((CnCustomer Customer, string Hit) h) => h.Customer.Cid == cid), "search finds a customer by mobile digits");
		Check(!custNotesStore.LedgerOn && !B.LedgerOn, "the portal tells both PCs the ledger is off");
		string text2 = Path.Combine(root, "chatA");
		Directory.CreateDirectory(text2);
		string text3 = Path.Combine(root, "job sheet.pdf");
		byte[] bytes2 = RandomNumberGenerator.GetBytes(90000);
		File.WriteAllBytes(text3, bytes2);
		DateTime atUtc = DateTime.UtcNow.AddMinutes(-30.0);
		List<ChatMessage> value = new List<ChatMessage>
		{
			new ChatMessage
			{
				Conv = idB,
				FromId = idA,
				FromName = "Renu",
				Text = "Sharma ka job aaj bhejna hai",
				Mine = true,
				Id = Guid.NewGuid().ToString("N"),
				AtUtc = atUtc,
				E2E = true
			},
			new ChatMessage
			{
				Conv = idB,
				FromId = idB,
				FromName = "Sonu",
				Text = "Theek hai, 4 baje tak",
				Mine = false,
				Id = Guid.NewGuid().ToString("N"),
				AtUtc = atUtc.AddMinutes(1.0),
				E2E = true
			},
			new ChatMessage
			{
				Conv = idB,
				FromId = idA,
				FromName = "Renu",
				Text = "",
				FileName = "job sheet.pdf",
				FilePath = text3,
				Mine = true,
				Id = Guid.NewGuid().ToString("N"),
				AtUtc = atUtc.AddMinutes(2.0),
				E2E = true
			},
			new ChatMessage
			{
				Conv = idB,
				FromId = idA,
				FromName = "Renu",
				Text = "cards_print.pdf",
				LinkPath = "\\\\DESIGN-PC\\Jobs\\sharma\\cards_print.pdf",
				LinkName = "cards_print.pdf",
				Mine = true,
				Id = Guid.NewGuid().ToString("N"),
				AtUtc = atUtc.AddMinutes(3.0),
				E2E = true
			}
		};
		DataSafety.SaveJson(Path.Combine(text2, "c_" + idB + ".json"), value);
		using (LanChat chat = new LanChat(serial, idA, "Renu", text2, text2, loopbackTest: true, 47911))
		{
			ChatBackupStore chatBackupStore = new ChatBackupStore(apiBase, serial, fpA, idA, chat, text2);
			Check(chatBackupStore.RoundBlocking(restore: false), "A backs up its conversation with Sonu");
			Check(chatBackupStore.LinesBackedUp == 4, $"all 4 lines went up ({chatBackupStore.LinesBackedUp})");
			Check(chatBackupStore.FilesWaiting == 0, "the file A sent is in the cloud");
			Check(chatBackupStore.RoundBlocking(restore: false) && chatBackupStore.LinesBackedUp == 4, "a second round sends nothing again");
		}
		string text4 = Path.Combine(root, "chatA_reinstalled");
		Directory.CreateDirectory(text4);
		using (LanChat lanChat = new LanChat(serial, idA, "Renu", text4, text4, loopbackTest: true, 47912))
		{
			ChatBackupStore chatBackupStore2 = new ChatBackupStore(apiBase, serial, fpA, idA, lanChat, text4);
			Check(chatBackupStore2.RoundBlocking() && chatBackupStore2.Restored, "the reinstalled PC restores its history");
			List<ChatMessage> list = lanChat.History(idB);
			Check(list.Count == 4, $"4 lines back in the conversation with Sonu ({list.Count})");
			Check(Enumerable.Count(list, (ChatMessage chatMessage) => chatMessage.Mine) == 3 && list.All((ChatMessage chatMessage) => chatMessage.FromBackup), "who wrote what is right, and they are marked as restored");
			Check(list.Any((ChatMessage chatMessage) => chatMessage.LinkPath.EndsWith("cards_print.pdf") && chatMessage.LinkName == "cards_print.pdf"), "the network link came back");
			ChatMessage m = list.First((ChatMessage chatMessage) => chatMessage.FileName == "job sheet.pdf");
			string text5 = Path.Combine(root, "restored job sheet.pdf");
			Check(chatBackupStore2.FetchFile(m, text5) == null && File.ReadAllBytes(text5).SequenceEqual(bytes2), "the file of a restored line downloads byte-for-byte");
			Check(chatBackupStore2.RoundBlocking(restore: false) && chatBackupStore2.LinesBackedUp == 0, "restored lines are not pushed back up");
			List<ChatBackupStore.Person> list2 = chatBackupStore2.Persons(out string error);
			Check(list2 != null && list2.Any((ChatBackupStore.Person p) => p.Id == idB), "the admin PC lists the people in the backup " + error);
			List<ChatMessage> list3 = chatBackupStore2.PersonHistory(idB, out string error2);
			Check(list3 != null && list3.Count == 4 && Enumerable.Count(list3, (ChatMessage chatMessage) => chatMessage.Mine) == 1, "the admin PC can read Sonu's side (Sonu's own line = his) " + error2);
		}
		Directory.CreateDirectory(Path.Combine(root, "chatB"));
		using LanChat chat2 = new LanChat(serial, idB, "Sonu", Path.Combine(root, "chatB"), Path.Combine(root, "chatB"), loopbackTest: true, 47913);
		Check(new ChatBackupStore(apiBase, serial, fpB, idB, chat2, Path.Combine(root, "chatB")).Persons(out string _) == null, "a PC that is not the admin cannot list other people");
	}
}
