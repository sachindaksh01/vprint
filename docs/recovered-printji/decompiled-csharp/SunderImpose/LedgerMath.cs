using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SunderImpose;

public static class LedgerMath
{
	public const string WalkIn = "walkin-sales";

	public const string ShopCid = "shop-settings";

	public static readonly (string Key, string Name)[] Modes = new (string, string)[5]
	{
		("cash", "Cash"),
		("upi", "UPI"),
		("card", "Card"),
		("bank", "Bank"),
		("cheque", "Cheque")
	};

	public static readonly (string Key, string Name, string Side)[] AdjTypes = new (string, string, string)[6]
	{
		("open", "Opening balance", ""),
		("disc", "Discount given", "cr"),
		("charge", "Extra charge", "dr"),
		("refund", "Refund paid", "dr"),
		("return", "Goods returned", "cr"),
		("other", "Adjustment", "")
	};

	public static readonly int[] GstRates = new int[4] { 0, 500, 1800, 4000 };

	public static string ModeName(string m)
	{
		string text = Modes.FirstOrDefault(((string Key, string Name) x) => x.Key == m).Name;
		if (text == null)
		{
			if (m.Length <= 0)
			{
				return "Cash";
			}
			text = m;
		}
		return text;
	}

	public static string AdjName(string t)
	{
		return AdjTypes.FirstOrDefault(((string Key, string Name, string Side) x) => x.Key == t).Name ?? "Adjustment";
	}

	private static long RoundDiv(Int128 num, Int128 den)
	{
		return (long)((2 * num + den) / (2 * den));
	}

	public static long LineAmount(string q, long rate)
	{
		long num = Money.QtyMilli(q);
		if (num >= 0 && rate >= 0)
		{
			return RoundDiv((Int128)num * (Int128)rate, 1000);
		}
		return 0L;
	}

	public static void Compute(CnBill b, bool round = true)
	{
		CnBill cnBill = b;
		if (cnBill.lines == null)
		{
			List<CnLine> list = (cnBill.lines = new List<CnLine>());
		}
		cnBill = b;
		if (cnBill.paid == null)
		{
			List<CnPaid> list3 = (cnBill.paid = new List<CnPaid>());
		}
		cnBill = b;
		if (cnBill.taxes == null)
		{
			List<CnTax> list5 = (cnBill.taxes = new List<CnTax>());
		}
		int count = b.lines.Count;
		foreach (CnLine line in b.lines)
		{
			line.n = (line.n ?? "").Trim();
			line.tx = Math.Clamp(line.tx, 0, 10000);
			line.r = Math.Max(0L, line.r);
			line.a = LineAmount(line.q, line.r);
		}
		b.sub = b.lines.Sum((CnLine l) => l.a);
		b.disc = Math.Clamp(b.disc, 0L, b.sub);
		long[] array = b.lines.Select((CnLine l) => l.a).ToArray();
		if (b.disc > 0 && b.sub > 0)
		{
			int num = Array.FindLastIndex(array, (long v) => v > 0);
			long num2 = 0L;
			for (int num3 = 0; num3 < count; num3++)
			{
				if (num3 != num)
				{
					long num4 = (long)((Int128)b.disc * (Int128)b.lines[num3].a / b.sub);
					array[num3] -= num4;
					num2 += num4;
				}
			}
			array[num] -= b.disc - num2;
		}
		b.taxes.Clear();
		b.tax = 0L;
		string taxm = b.taxm;
		if ((taxm == "excl" || taxm == "incl") ? true : false)
		{
			foreach (int item in from x in b.lines.Select((CnLine l) => l.tx).Distinct()
				orderby x
				select x)
			{
				long num5 = 0L;
				for (int num6 = 0; num6 < count; num6++)
				{
					if (b.lines[num6].tx == item)
					{
						num5 += array[num6];
					}
				}
				CnTax cnTax = new CnTax
				{
					tx = item
				};
				if (b.taxm == "excl")
				{
					cnTax.taxable = num5;
					if (b.igst)
					{
						cnTax.igst = RoundDiv((Int128)num5 * (Int128)item, 10000);
					}
					else
					{
						long cgst = (cnTax.sgst = RoundDiv((Int128)num5 * (Int128)item, 20000));
						cnTax.cgst = cgst;
					}
				}
				else
				{
					long num8 = RoundDiv((Int128)num5 * (Int128)10000, 10000 + item);
					if (b.igst)
					{
						cnTax.taxable = num8;
						cnTax.igst = num5 - num8;
					}
					else
					{
						long cgst = (cnTax.sgst = RoundDiv((Int128)num8 * (Int128)item, 20000));
						cnTax.cgst = cgst;
						cnTax.taxable = num5 - cnTax.cgst - cnTax.sgst;
					}
				}
				b.taxes.Add(cnTax);
				b.tax += cnTax.cgst + cnTax.sgst + cnTax.igst;
			}
		}
		else
		{
			b.taxm = "";
			b.igst = false;
		}
		long num10 = b.sub - b.disc + ((b.taxm == "excl") ? b.tax : 0);
		b.total = (round ? (RoundDiv(num10, 100) * 100) : num10);
		b.rnd = b.total - num10;
		b.paid = (from p in b.paid
			where p.a > 0
			select new CnPaid
			{
				m = (Modes.Any(((string Key, string Name) x) => x.Key == p.m) ? p.m : "cash"),
				a = p.a,
				@ref = (p.@ref ?? "").Trim()
			}).ToList();
	}

	public static long Paid(CnBill b)
	{
		return b.paid?.Sum((CnPaid p) => p.a) ?? 0;
	}

	public static string Fy(string date)
	{
		if (!DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
		{
			result = DateTime.Now;
		}
		int num = ((result.Month >= 4) ? result.Year : (result.Year - 1));
		return $"{num % 100:00}-{(num + 1) % 100:00}";
	}

	public static string Today()
	{
		return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
	}

	public static string DateText(string date)
	{
		if (!DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
		{
			return date;
		}
		return result.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
	}

	public static string CleanPrefix(string p)
	{
		return new string((p ?? "").ToUpperInvariant().Where((char ch) =>
		{
			switch (ch)
			{
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case 'A':
			case 'B':
			case 'C':
			case 'D':
			case 'E':
			case 'F':
			case 'G':
			case 'H':
			case 'I':
			case 'J':
			case 'K':
			case 'L':
			case 'M':
			case 'N':
			case 'O':
			case 'P':
			case 'Q':
			case 'R':
			case 'S':
			case 'T':
			case 'U':
			case 'V':
			case 'W':
			case 'X':
			case 'Y':
			case 'Z':
				return true;
			default:
				return false;
			}
		}).Take(6)
			.ToArray());
	}

	public static string BillNo(CnEvent e)
	{
		if (e.No > 0)
		{
			return Pfx(e.Body.bill?.pfx) + e.Fy + "/" + e.No.ToString("0000", CultureInfo.InvariantCulture);
		}
		return "";
	}

	public static string ReceiptNo(CnEvent e)
	{
		if (e.No > 0)
		{
			return Pfx(e.Body.pay?.pfx) + "RC/" + e.Fy + "/" + e.No.ToString("0000", CultureInfo.InvariantCulture);
		}
		return "";
	}

	private static string Pfx(string? p)
	{
		string text = CleanPrefix(p ?? "");
		if (text == null || text.Length <= 0)
		{
			return "";
		}
		return text + "/";
	}

	public static string EntryDate(CnEvent e)
	{
		string text = e.Kind switch
		{
			"bill" => e.Body.bill?.date, 
			"pay" => e.Body.pay?.date, 
			"adj" => e.Body.adj?.date, 
			_ => null, 
		};
		if (text == null || text.Length != 10)
		{
			return e.AtUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		}
		return text;
	}

	public static string LinesSummary(CnBill b, int max = 2)
	{
		List<string> list = (from l in b.lines.Take(max)
			select l.n + ((l.q.Length > 0) ? (" ×" + Money.Qty(l.q)) : "")).ToList();
		if (b.lines.Count > max)
		{
			list.Add("+" + (b.lines.Count - max) + " more");
		}
		return string.Join(", ", list);
	}

	private static string PaidText(CnBill b)
	{
		return string.Join(" + ", b.paid.Select((CnPaid p) => ModeName(p.m) + ((b.paid.Count > 1) ? (" " + Money.Rs(p.a)) : "")));
	}

	private static IOrderedEnumerable<CnEvent> InOrder(IEnumerable<CnEvent> evs)
	{
		return evs.OrderBy(EntryDate, StringComparer.Ordinal).ThenBy((CnEvent e) => (e.Seq == 0) ? 1 : 0).ThenBy((CnEvent e) => e.Seq)
			.ThenBy((CnEvent e) => e.AtUtc);
	}

	public static Dictionary<string, CnEvent> VoidsOf(IEnumerable<CnEvent> events)
	{
		List<CnEvent> source = events.Where((CnEvent e) => e.Rejected.Length == 0).ToList();
		HashSet<string> hashSet = (from e in source.Where((CnEvent e) =>
			{
				switch (e.Kind)
				{
				case "bill":
				case "pay":
				case "adj":
					return true;
				default:
					return false;
				}
			})
			select e.Eid).ToHashSet();
		Dictionary<string, CnEvent> dictionary = new Dictionary<string, CnEvent>();
		foreach (CnEvent item in from e in source
			where e.Kind == "void"
			orderby (e.Seq == 0) ? 1 : 0, e.Seq, e.AtUtc
			select e)
		{
			if (hashSet.Contains(item.Ref) && !dictionary.ContainsKey(item.Ref))
			{
				dictionary[item.Ref] = item;
			}
		}
		return dictionary;
	}

	public static LedgerView Fold(IEnumerable<CnEvent> events)
	{
		List<CnEvent> list = events.Where((CnEvent e) => e.Rejected.Length == 0).ToList();
		LedgerView ledgerView = new LedgerView();
		foreach (KeyValuePair<string, CnEvent> item4 in VoidsOf(list))
		{
			ledgerView.Voids[item4.Key] = item4.Value;
		}
		List<CnEvent> list2 = InOrder(list.Where((CnEvent e) => (e.Kind == "bill" && e.Body.bill != null) || (e.Kind == "pay" && e.Body.pay != null) || (e.Kind == "adj" && e.Body.adj != null))).ToList();
		long num = 0L;
		long num2 = 0L;
		List<(string, bool, long)> list3 = new List<(string, bool, long)>();
		foreach (CnEvent item5 in list2)
		{
			ledgerView.Entries++;
			ledgerView.Voids.TryGetValue(item5.Eid, out CnEvent value);
			bool flag = value == null;
			string text = EntryDate(item5);
			if (item5.Kind == "bill")
			{
				CnBill bill = item5.Body.bill;
				long num3 = Paid(bill);
				string text2 = BillNo(item5);
				if (flag)
				{
					num += bill.total;
					ledgerView.Billed += bill.total;
					ledgerView.Bills++;
				}
				ledgerView.Lines.Add(new LedgerLine
				{
					Ev = item5,
					Date = text,
					Kind = "bill",
					Dr = bill.total,
					Balance = num,
					Void = value,
					Text = ((text2.Length > 0) ? ("Bill " + text2) : "Bill") + ((bill.lines.Count > 0) ? (" — " + LinesSummary(bill)) : "")
				});
				if (num3 > 0)
				{
					if (flag)
					{
						num -= num3;
						ledgerView.Received += num3;
					}
					ledgerView.Lines.Add(new LedgerLine
					{
						Ev = item5,
						Date = text,
						Kind = "paid",
						Cr = num3,
						Balance = num,
						Void = value,
						Text = "Paid with the bill — " + PaidText(bill)
					});
				}
				if (flag)
				{
					long num4 = Math.Min(num3, bill.total);
					list3.Add((item5.Eid, true, bill.total - num4));
					num2 += num3 - num4;
				}
				continue;
			}
			if (item5.Kind == "pay")
			{
				CnPay pay = item5.Body.pay;
				if (flag)
				{
					num -= pay.amt;
					ledgerView.Received += pay.amt;
					num2 += pay.amt;
					if (ledgerView.LastPayment == null || string.CompareOrdinal(text, EntryDate(ledgerView.LastPayment)) >= 0)
					{
						ledgerView.LastPayment = item5;
					}
				}
				string text3 = ReceiptNo(item5);
				ledgerView.Lines.Add(new LedgerLine
				{
					Ev = item5,
					Date = text,
					Kind = "pay",
					Cr = pay.amt,
					Balance = num,
					Void = value,
					Text = "Received — " + ModeName(pay.mode) + ((pay.pref.Length > 0) ? (" · " + pay.pref) : "") + ((text3.Length > 0) ? (" · " + text3) : "") + ((pay.note.Length > 0) ? (" · " + pay.note) : "")
				});
				continue;
			}
			CnAdj adj = item5.Body.adj;
			bool flag2 = adj.side == "dr";
			if (flag)
			{
				if (flag2)
				{
					num += adj.amt;
					ledgerView.Charged += adj.amt;
					list3.Add((item5.Eid, false, adj.amt));
				}
				else
				{
					num -= adj.amt;
					ledgerView.Credited += adj.amt;
					num2 += adj.amt;
				}
			}
			ledgerView.Lines.Add(new LedgerLine
			{
				Ev = item5,
				Date = text,
				Kind = "adj",
				Dr = (flag2 ? adj.amt : 0),
				Cr = (flag2 ? 0 : adj.amt),
				Balance = num,
				Void = value,
				Text = AdjName(adj.atype) + ((!(adj.atype == "open")) ? "" : (flag2 ? " (they owed)" : " (advance)")) + ((adj.note.Length > 0) ? (" — " + adj.note) : "")
			});
		}
		ledgerView.Balance = num;
		foreach (var item6 in list3)
		{
			string item = item6.Item1;
			bool item2 = item6.Item2;
			long item3 = item6.Item3;
			long num5 = Math.Min(item3, num2);
			num2 -= num5;
			if (item2)
			{
				ledgerView.BillDue[item] = item3 - num5;
			}
		}
		return ledgerView;
	}

	public static DayBook Day(string date, IEnumerable<(string Customer, List<CnEvent> Events)> records)
	{
		DayBook dayBook = new DayBook
		{
			Date = date
		};
		foreach (var record in records)
		{
			string item = record.Customer;
			List<CnEvent> item2 = record.Events;
			Dictionary<string, CnEvent> dictionary = VoidsOf(item2);
			foreach (CnEvent item4 in InOrder(item2.Where((CnEvent e) =>
			{
				bool flag = e.Rejected.Length == 0;
				if (flag)
				{
					bool flag2;
					switch (e.Kind)
					{
					case "bill":
					case "pay":
					case "adj":
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				return flag && EntryDate(e) == date;
			})))
			{
				dictionary.TryGetValue(item4.Eid, out var value);
				string text;
				if (item4.Kind == "bill")
				{
					CnBill bill = item4.Body.bill;
					if (bill != null)
					{
						string cname = bill.cname;
						if (cname != null && cname.Length > 0)
						{
							text = bill.cname;
							goto IL_00dc;
						}
					}
				}
				text = item;
				goto IL_00dc;
				IL_00dc:
				string item3 = text;
				dayBook.Entries.Add((item4, item3, value));
				if (value != null)
				{
					dayBook.Cancelled++;
					continue;
				}
				if (item4.Kind == "bill")
				{
					CnBill bill2 = item4.Body.bill;
					if (bill2 != null)
					{
						dayBook.Bills++;
						dayBook.Sales += bill2.total;
						long num = Paid(bill2);
						dayBook.Collected += num;
						dayBook.DueAdded += Math.Max(0L, bill2.total - num);
						foreach (CnPaid item5 in bill2.paid)
						{
							dayBook.ByMode[item5.m] = dayBook.ByMode.GetValueOrDefault(item5.m) + item5.a;
						}
						continue;
					}
				}
				if (item4.Kind == "pay")
				{
					CnPay pay = item4.Body.pay;
					if (pay != null)
					{
						dayBook.Collected += pay.amt;
						dayBook.ByMode[pay.mode] = dayBook.ByMode.GetValueOrDefault(pay.mode) + pay.amt;
					}
				}
			}
		}
		dayBook.Entries.Sort(((CnEvent Ev, string Customer, CnEvent? Void) x, (CnEvent Ev, string Customer, CnEvent? Void) y) => x.Ev.AtUtc.CompareTo(y.Ev.AtUtc));
		return dayBook;
	}

	public static List<CnItem> Items(IEnumerable<CnEvent> shopEvents)
	{
		Dictionary<string, CnItem> dictionary = new Dictionary<string, CnItem>();
		foreach (CnEvent item in from e in shopEvents.Where((CnEvent e) =>
			{
				if (e.Kind == "item" && e.Rejected.Length == 0)
				{
					CnItem itm = e.Body.itm;
					if (itm != null)
					{
						string iid = itm.iid;
						if (iid != null)
						{
							return iid.Length > 0;
						}
					}
					return false;
				}
				return false;
			})
			orderby (e.Seq == 0) ? 1 : 0, e.Seq, e.AtUtc
			select e)
		{
			dictionary[item.Body.itm.iid] = item.Body.itm;
		}
		return dictionary.Values.Where((CnItem i) => !i.off).OrderBy((CnItem i) => i.n, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static CnShop Shop(IEnumerable<CnEvent> shopEvents)
	{
		return (from e in shopEvents
			where e.Kind == "shop" && e.Rejected.Length == 0 && e.Body.shop != null
			orderby (e.Seq == 0) ? 1 : 0, e.Seq, e.AtUtc
			select e).LastOrDefault()?.Body.shop ?? new CnShop();
	}

	public static string BillText(CnShop shop, CnEvent e, string customer, long accountDue = long.MinValue)
	{
		CnBill bill = e.Body.bill;
		StringBuilder stringBuilder = new StringBuilder();
		if (shop.name.Length > 0)
		{
			stringBuilder.Append('*').Append(shop.name).Append("*\n");
		}
		string text = BillNo(e);
		stringBuilder.Append((text.Length > 0) ? ("Bill " + text) : "Bill").Append(" · ").Append(DateText(bill.date))
			.Append('\n');
		if (customer.Length > 0)
		{
			stringBuilder.Append(customer).Append('\n');
		}
		stringBuilder.Append('\n');
		foreach (CnLine line in bill.lines)
		{
			stringBuilder.Append(line.n).Append(" — ").Append(Money.Qty(line.q))
				.Append((line.u.Length > 0) ? (" " + line.u) : "")
				.Append(" × ₹")
				.Append(Money.Rate(line.r))
				.Append(" = ")
				.Append(Money.Rs(line.a))
				.Append('\n');
		}
		if (bill.disc > 0)
		{
			stringBuilder.Append("Discount: -").Append(Money.Rs(bill.disc)).Append('\n');
		}
		if (bill.tax > 0)
		{
			stringBuilder.Append((bill.taxm == "incl") ? "GST included: " : "GST: ").Append(Money.Rs(bill.tax)).Append('\n');
		}
		if (bill.rnd != 0L)
		{
			stringBuilder.Append("Round off: ").Append((bill.rnd > 0) ? "+" : "").Append(Money.Rs(bill.rnd))
				.Append('\n');
		}
		stringBuilder.Append("*Total: ").Append(Money.Rs(bill.total)).Append("*\n");
		long num = Paid(bill);
		if (num > 0)
		{
			stringBuilder.Append("Paid: ").Append(Money.Rs(num)).Append(" (")
				.Append(PaidText(bill))
				.Append(")\n");
		}
		if (bill.total - num > 0)
		{
			stringBuilder.Append("Balance on this bill: ").Append(Money.Rs(bill.total - num)).Append('\n');
		}
		if (accountDue != long.MinValue && accountDue > 0)
		{
			stringBuilder.Append("Total due on your account: ").Append(Money.Rs(accountDue)).Append('\n');
		}
		if (shop.upi.Length > 0 && bill.total - num > 0)
		{
			stringBuilder.Append("Pay by UPI: ").Append(shop.upi).Append('\n');
		}
		if (shop.foot.Length > 0)
		{
			stringBuilder.Append('\n').Append(shop.foot);
		}
		return stringBuilder.ToString().TrimEnd();
	}

	public static string StatementText(CnShop shop, string customer, LedgerView v, int last = 8)
	{
		StringBuilder stringBuilder = new StringBuilder();
		if (shop.name.Length > 0)
		{
			stringBuilder.Append('*').Append(shop.name).Append("*\n");
		}
		stringBuilder.Append("Account of ").Append(customer).Append(" — ")
			.Append(DateText(Today()))
			.Append("\n\n");
		List<LedgerLine> list = v.Lines.Where((LedgerLine l) => l.Void == null).ToList();
		if (list.Count > last)
		{
			stringBuilder.Append("(latest ").Append(last).Append(" of ")
				.Append(list.Count)
				.Append(" entries)\n");
		}
		foreach (LedgerLine item in list.Skip(Math.Max(0, list.Count - last)))
		{
			stringBuilder.Append(DateText(item.Date)).Append(" · ").Append(item.Text)
				.Append(" · ")
				.Append((item.Dr > 0) ? Money.Rs(item.Dr) : ("-" + Money.Rs(item.Cr)))
				.Append('\n');
		}
		stringBuilder.Append('\n').Append("Billed ").Append(Money.Rs(v.Billed))
			.Append(" · Received ")
			.Append(Money.Rs(v.Received))
			.Append('\n');
		StringBuilder stringBuilder2 = stringBuilder;
		string? value;
		if (v.Balance > 0)
		{
			value = "*Balance due: " + Money.Rs(v.Balance) + "*";
		}
		else
		{
			value = ((v.Balance < 0) ? ("*Advance with us: " + Money.Rs(-v.Balance) + "*") : "*Account settled — nothing due*");
		}
		stringBuilder2.Append(value);
		if (shop.upi.Length > 0 && v.Balance > 0)
		{
			stringBuilder.Append("\nPay by UPI: ").Append(shop.upi);
		}
		return stringBuilder.ToString();
	}

	public static string UpiLink(CnShop shop, long paise, string note)
	{
		string text = "upi://pay?pa=" + E(shop.upi.Trim()).Replace("%40", "@") + "&pn=" + E((shop.name.Length > 0) ? shop.name : "Shop") + "&cu=INR";
		if (paise > 0)
		{
			text = text + "&am=" + (paise / 100).ToString(CultureInfo.InvariantCulture) + "." + (paise % 100).ToString("00", CultureInfo.InvariantCulture);
		}
		if (note.Length > 0)
		{
			text = text + "&tn=" + E((note.Length > 40) ? note.Substring(0, 40) : note);
		}
		return text;
		static string E(string s)
		{
			return Uri.EscapeDataString(s);
		}
	}
}
