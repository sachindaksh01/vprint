using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace SunderImpose;

public sealed class CustNotesStore
{
	private sealed class State
	{
		public long Cursor { get; set; }

		public List<string> Gone { get; set; } = new List<string>();

		public Dictionary<string, long> Seen { get; set; } = new Dictionary<string, long>();

		public int FileDays { get; set; }

		public long StorageMb { get; set; } = 10240L;

		public long UsedBytes { get; set; }

		public bool Ledger { get; set; }

		public bool Admin { get; set; }
	}

	private sealed class Upload
	{
		public string Fid { get; set; } = "";

		public string Cid { get; set; } = "";

		public string Eid { get; set; } = "";

		public string Path { get; set; } = "";
	}

	public const string KeyLabel = "SunderAI-custnotes";

	private readonly CloudVault _vault;

	private readonly string _dir;

	private readonly object _lock = new object();

	private readonly string _me;

	private string _myName;

	private Timer? _timer;

	private int _busy;

	private DateTime _nextPull = DateTime.MinValue;

	private State _state = new State();

	private List<CnCustomer> _index = new List<CnCustomer>();

	private List<CnEvent> _outbox = new List<CnEvent>();

	private List<Upload> _uploads = new List<Upload>();

	private readonly Dictionary<string, string> _uploadErrors = new Dictionary<string, string>();

	private readonly HashSet<string> _downloading = new HashSet<string>();

	private static readonly HashSet<string> Filler = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"m", "s", "ms", "mr", "mrs", "mss", "shri", "sri", "the", "and",
		"co", "company", "pvt", "private", "ltd", "limited", "llp", "inc", "firm", "enterprise",
		"enterprises"
	};

	public bool Fast { get; set; }

	public string Me => _me;

	public string MyName
	{
		get
		{
			return _myName;
		}
		set
		{
			_myName = value ?? "";
		}
	}

	public string Status { get; private set; } = "";

	public bool NotInPlan { get; private set; }

	public bool Online { get; private set; }

	public int FileDays => _state.FileDays;

	public long StorageMb => _state.StorageMb;

	public long UsedBytes => _state.UsedBytes;

	public bool LedgerOn
	{
		get
		{
			return _state.Ledger;
		}
		set
		{
			if (_state.Ledger != value)
			{
				_state.Ledger = value;
				lock (_lock)
				{
					SaveState();
				}
				RaiseChanged(null);
			}
		}
	}

	public bool IsAdmin => _state.Admin;

	private string StatePath => Path.Combine(_dir, "state.json");

	private string IndexPath => Path.Combine(_dir, "index.json");

	private string OutboxPath => Path.Combine(_dir, "outbox.json");

	private string UploadsPath => Path.Combine(_dir, "uploads.json");

	private string FilesDir => Path.Combine(_dir, "files");

	private static int IdlePullSeconds
	{
		get
		{
			LanChat? main = LanChat.Main;
			if (main == null || !main.RelayEnabled)
			{
				return 60;
			}
			return 180;
		}
	}

	public int NewTotal
	{
		get
		{
			lock (_lock)
			{
				return _index.Sum((CnCustomer c) => c.NewCount);
			}
		}
	}

	public long TotalDue
	{
		get
		{
			lock (_lock)
			{
				return _index.Where((CnCustomer c) => c.Due > 0).Sum((CnCustomer c) => c.Due);
			}
		}
	}

	public event Action<string?>? Changed;

	public event Action<string>? FileReady;

	public CustNotesStore(string apiBase, string serial, string fingerprint, string person, string personName, string dir)
	{
		_vault = new CloudVault(apiBase, "custnotes.php", "SunderAI-custnotes", serial, fingerprint, person);
		_dir = dir;
		_me = person;
		_myName = personName;
		Directory.CreateDirectory(_dir);
		Directory.CreateDirectory(FilesDir);
		_state = DataSafety.LoadJson<State>(StatePath) ?? new State();
		_index = DataSafety.LoadJson<List<CnCustomer>>(IndexPath) ?? new List<CnCustomer>();
		_outbox = DataSafety.LoadJson<List<CnEvent>>(OutboxPath) ?? new List<CnEvent>();
		_uploads = DataSafety.LoadJson<List<Upload>>(UploadsPath) ?? new List<Upload>();
	}

	private string EventsPath(string cid)
	{
		return Path.Combine(_dir, "c_" + Safe(cid) + ".json");
	}

	private static string Safe(string s)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string text = new string(s.Select((char ch) => (Array.IndexOf(bad, ch) < 0 && ch >= ' ') ? ch : '_').ToArray()).Trim().TrimStart('.');
		if (text.Length != 0)
		{
			if (text.Length <= 90)
			{
				return text;
			}
			return text.Substring(0, 90);
		}
		return "file";
	}

	private static string NewId()
	{
		return Guid.NewGuid().ToString("N");
	}

	public void Start()
	{
		_nextPull = DateTime.UtcNow;
		if (_timer == null)
		{
			_timer = new Timer((object? _) =>
			{
				Tick();
			}, null, 1500, 4000);
		}
	}

	public void Stop()
	{
		try
		{
			_timer?.Dispose();
		}
		catch
		{
		}
		_timer = null;
	}

	public void Kick(bool pull = false)
	{
		if (pull)
		{
			_nextPull = DateTime.MinValue;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			Tick();
		});
	}

	public void Hint(long top)
	{
		long cursor;
		lock (_lock)
		{
			cursor = _state.Cursor;
		}
		if (top > cursor)
		{
			Kick(pull: true);
		}
	}

	internal bool SyncBlocking()
	{
		while (Interlocked.Exchange(ref _busy, 1) == 1)
		{
			Thread.Sleep(50);
		}
		try
		{
			PushOutbox();
			bool flag = PullAll();
			RunUploads();
			if (_outbox.Count > 0)
			{
				PushOutbox();
				flag &= PullAll();
			}
			return flag;
		}
		finally
		{
			Interlocked.Exchange(ref _busy, 0);
		}
	}

	private void Tick()
	{
		if (Interlocked.Exchange(ref _busy, 1) == 1)
		{
			return;
		}
		try
		{
			if (PushOutbox() || DateTime.UtcNow >= _nextPull)
			{
				bool flag = PullAll();
				_nextPull = DateTime.UtcNow.AddSeconds((!flag) ? 30 : (Fast ? 15 : IdlePullSeconds));
			}
			RunUploads();
		}
		catch
		{
		}
		finally
		{
			Interlocked.Exchange(ref _busy, 0);
		}
	}

	private void SetStatus(string s)
	{
		Status = s;
	}

	public List<CnCustomer> Customers()
	{
		lock (_lock)
		{
			return _index.OrderByDescending((CnCustomer c) => c.LastUtc).ThenBy((CnCustomer c) => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
		}
	}

	public CnCustomer? Find(string cid)
	{
		lock (_lock)
		{
			return _index.FirstOrDefault((CnCustomer c) => c.Cid == cid);
		}
	}

	public static string MobileKey(string m)
	{
		string text = new string((m ?? "").Where(char.IsDigit).ToArray());
		if (text.Length <= 10)
		{
			return text;
		}
		return text.Substring(text.Length - 10);
	}

	public CnCustomer? FindByMobile(string mobile)
	{
		string k = MobileKey(mobile);
		if (k.Length < 6)
		{
			return null;
		}
		lock (_lock)
		{
			return _index.FirstOrDefault((CnCustomer c) => MobileKey(c.Mobile) == k);
		}
	}

	public static string NameKey(string s)
	{
		return string.Join(" ", from w in Regex.Split((s ?? "").ToLowerInvariant(), "[^\\p{L}\\p{N}]+")
			where w.Length > 0 && !Filler.Contains(w)
			select w);
	}

	private static int Distance(string a, string b)
	{
		int[] array = new int[b.Length + 1];
		for (int i = 0; i <= b.Length; i++)
		{
			array[i] = i;
		}
		for (int j = 1; j <= a.Length; j++)
		{
			int num = array[0];
			array[0] = j;
			for (int k = 1; k <= b.Length; k++)
			{
				int num2 = array[k];
				array[k] = Math.Min(Math.Min(array[k] + 1, array[k - 1] + 1), num + ((a[j - 1] != b[k - 1]) ? 1 : 0));
				num = num2;
			}
		}
		return array[b.Length];
	}

	internal static double Likeness(string a, string b)
	{
		if (a.Length == 0 || b.Length == 0)
		{
			return 0.0;
		}
		if (a == b)
		{
			return 1.0;
		}
		return 1.0 - (double)Distance(a, b) / (double)Math.Max(a.Length, b.Length);
	}

	public List<(CnCustomer Customer, string Why, int Strength)> FindSimilar(string name, string company, string mobile, string? exceptCid = null)
	{
		string nk = NameKey(name);
		string text = NameKey(company);
		string text2 = MobileKey(mobile);
		List<(CnCustomer, string, int)> list = new List<(CnCustomer, string, int)>();
		foreach (CnCustomer item in Customers())
		{
			if (item.Cid == exceptCid)
			{
				continue;
			}
			string text3 = NameKey(item.Name);
			string text4 = NameKey(item.Firm);
			string text5 = MobileKey(item.Mobile);
			if (text2.Length >= 10 && text2 == text5)
			{
				list.Add((item, "Same mobile number", 3));
				continue;
			}
			if (nk.Length >= 3 && (nk == text3 || nk == text4))
			{
				list.Add((item, (nk == text3) ? "Same name" : "Same as their company", 2));
				continue;
			}
			if (text.Length >= 3 && (text == text4 || text == text3))
			{
				list.Add((item, "Same company", 2));
				continue;
			}
			string[] na = nk.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			string[] cna = text3.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			bool flag = nk.Length >= 5 && text3.Length >= 5 && Likeness(nk, text3) >= 0.82;
			bool flag2 = na.Length >= 2 && cna.Length >= 2 && (na.All((string w) => cna.Contains(w)) || cna.All((string w) => na.Contains(w)));
			bool flag3 = text.Length >= 5 && text4.Length >= 5 && Likeness(text, text4) >= 0.85;
			if (flag | flag2 | flag3)
			{
				list.Add((item, (flag3 && !flag && !flag2) ? "Similar company" : "Similar name", 1));
			}
		}
		return (from x in list
			orderby x.Item3 descending, Likeness(nk, NameKey(x.Item1.Name)) descending
			select x).Take(6).ToList();
	}

	public List<CnEvent> Events(string cid)
	{
		lock (_lock)
		{
			return LoadEvents(cid);
		}
	}

	private List<CnEvent> LoadEvents(string cid)
	{
		return DataSafety.LoadJson<List<CnEvent>>(EventsPath(cid)) ?? new List<CnEvent>();
	}

	public List<CnEntry> Timeline(string cid)
	{
		return BuildTimeline(Events(cid));
	}

	internal static List<CnEntry> BuildTimeline(List<CnEvent> events)
	{
		List<CnEntry> list = new List<CnEntry>();
		Dictionary<string, CnEntry> dictionary = new Dictionary<string, CnEntry>();
		CnEntry value2 = default;
		foreach (CnEvent @event in events)
		{
			if (@event.Kind == "strike")
			{
				if (dictionary.TryGetValue(@event.Ref, out var value) && value.Strike == null && @event.Author == value.Ev.Author && @event.Rejected.Length == 0)
				{
					value.Strike = @event;
				}
				continue;
			}
			bool flag;
			if (@event.Kind == "void")
			{
				flag = @event.Rejected.Length == 0 && dictionary.TryGetValue(@event.Ref, out value2) && value2.Void == null;
				if (flag)
				{
					bool flag2;
					switch (value2.Ev.Kind)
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
				if (flag)
				{
					value2.Void = @event;
				}
				continue;
			}
			switch (@event.Kind)
			{
			case "bill":
			case "cust":
			case "note":
			case "adj":
			case "pay":
			case "custedit":
			case "order":
			case "assign":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				CnEntry cnEntry = new CnEntry
				{
					Ev = @event
				};
				if (@event.Kind == "order")
				{
					cnEntry.WorkerId = @event.Body.wid;
					cnEntry.WorkerName = @event.Body.wname;
				}
				if (@event.Kind == "assign" && @event.Rejected.Length == 0 && dictionary.TryGetValue(@event.Ref, out var value3) && value3.Ev.Kind == "order")
				{
					value3.WorkerId = @event.Body.wid;
					value3.WorkerName = @event.Body.wname;
				}
				dictionary[@event.Eid] = cnEntry;
				list.Add(cnEntry);
			}
		}
		if (list.Any((CnEntry x) => x.Ev.Kind == "bill"))
		{
			LedgerView ledgerView = LedgerMath.Fold(events);
			foreach (CnEntry item in list)
			{
				if (item.Ev.Kind == "bill" && item.Void == null && ledgerView.BillDue.TryGetValue(item.Ev.Eid, out var value4))
				{
					item.Due = value4;
				}
			}
		}
		return list;
	}

	private static void SortEvents(List<CnEvent> list)
	{
		List<CnEvent> collection = (from e in list
			orderby (e.Seq == 0) ? 1 : 0, e.Seq, e.AtUtc
			select e).ToList();
		list.Clear();
		list.AddRange(collection);
	}

	private CnEvent Make(string kind, string cid, string refId, CnBody body)
	{
		bool flag;
		switch (kind)
		{
		case "bill":
		case "pay":
		case "adj":
		case "void":
		case "item":
		case "shop":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		Telemetry.Log("record", flag ? "ledger" : "custnotes", kind);
		body.by = _myName;
		return new CnEvent
		{
			Eid = NewId(),
			Kind = kind,
			Cid = cid,
			Ref = refId,
			Author = _me,
			AtUtc = DateTime.UtcNow,
			Body = body
		};
	}

	private void Queue(CnEvent e)
	{
		lock (_lock)
		{
			List<CnEvent> list = LoadEvents(e.Cid);
			list.Add(e);
			SortEvents(list);
			SaveEvents(e.Cid, list);
			_outbox.Add(e);
			DataSafety.SaveJson(OutboxPath, _outbox);
			UpdateIndex(e.Cid, list);
		}
		RaiseChanged(e.Cid);
		Kick();
	}

	private void SaveEvents(string cid, List<CnEvent> list)
	{
		DataSafety.SaveJson(EventsPath(cid), list);
	}

	public string AddCustomer(string name, string mobile, string firm)
	{
		string text = NewId();
		Queue(Make("cust", text, "", new CnBody
		{
			name = name.Trim(),
			mob = mobile.Trim(),
			firm = firm.Trim()
		}));
		return text;
	}

	public void AddNote(string cid, string text, IEnumerable<string>? uploads = null, IEnumerable<CnLink>? links = null)
	{
		CnBody body = new CnBody
		{
			text = text.Trim()
		};
		CnEvent e = Make("note", cid, "", body);
		Attach(e, uploads, links);
		Queue(e);
	}

	public void AddOrder(string cid, string oname, string item, string qty, string det, string print, IEnumerable<string>? uploads, IEnumerable<CnLink>? links, string wid, string wname)
	{
		CnBody cnBody = new CnBody();
		cnBody.oname = oname.Trim();
		cnBody.item = item.Trim();
		cnBody.qty = qty.Trim();
		cnBody.det = det.Trim();
		CnBody cnBody2 = cnBody;
		bool flag = ((print == "digital" || print == "offset") ? true : false);
		cnBody2.print = (flag ? print : "");
		cnBody.wid = wid;
		cnBody.wname = wname;
		CnBody body = cnBody;
		CnEvent e = Make("order", cid, "", body);
		Attach(e, uploads, links);
		Queue(e);
	}

	public void Assign(string cid, string orderEid, string wid, string wname)
	{
		Queue(Make("assign", cid, orderEid, new CnBody
		{
			wid = wid,
			wname = wname
		}));
	}

	public bool Strike(string cid, string eid)
	{
		CnEntry cnEntry = Timeline(cid).FirstOrDefault((CnEntry x) => x.Ev.Eid == eid);
		bool flag = cnEntry == null || cnEntry.Ev.Author != _me || cnEntry.Strike != null;
		if (!flag)
		{
			string kind = cnEntry.Ev.Kind;
			bool flag2 = ((kind == "note" || kind == "order") ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return false;
		}
		Queue(Make("strike", cid, eid, new CnBody()));
		return true;
	}

	public CnShop Shop()
	{
		return LedgerMath.Shop(Events("shop-settings"));
	}

	public List<CnItem> Items()
	{
		return LedgerMath.Items(Events("shop-settings"));
	}

	public LedgerView Ledger(string cid)
	{
		return LedgerMath.Fold(Events(cid));
	}

	public CnEvent? Entry(string cid, string eid)
	{
		return Events(cid).FirstOrDefault((CnEvent e) => e.Eid == eid);
	}

	public string AddBill(string cid, CnBill bill)
	{
		CnShop cnShop = Shop();
		if (bill.date.Length != 10)
		{
			bill.date = LedgerMath.Today();
		}
		bill.pfx = LedgerMath.CleanPrefix(cnShop.pfx);
		LedgerMath.Compute(bill, !cnShop.noround);
		CnEvent cnEvent = Make("bill", cid, "", new CnBody
		{
			bill = bill
		});
		Queue(cnEvent);
		return cnEvent.Eid;
	}

	public string AddPayment(string cid, CnPay pay)
	{
		if (pay.date.Length != 10)
		{
			pay.date = LedgerMath.Today();
		}
		pay.pfx = LedgerMath.CleanPrefix(Shop().pfx);
		if (LedgerMath.Modes.All(((string Key, string Name) m) => m.Key != pay.mode))
		{
			pay.mode = "cash";
		}
		CnEvent cnEvent = Make("pay", cid, "", new CnBody
		{
			pay = pay
		});
		Queue(cnEvent);
		return cnEvent.Eid;
	}

	public string AddAdjustment(string cid, CnAdj adj)
	{
		if (adj.date.Length != 10)
		{
			adj.date = LedgerMath.Today();
		}
		(string Key, string Name, string Side) tuple = LedgerMath.AdjTypes.FirstOrDefault(((string Key, string Name, string Side) t) => t.Key == adj.atype);
		if (tuple.Key == null)
		{
			adj.atype = "other";
		}
		string item = tuple.Side;
		if (item != null && item.Length > 0)
		{
			adj.side = item;
		}
		string side = adj.side;
		if ((!(side == "dr") && !(side == "cr")) || 1 == 0)
		{
			adj.side = "dr";
		}
		CnEvent cnEvent = Make("adj", cid, "", new CnBody
		{
			adj = adj
		});
		Queue(cnEvent);
		return cnEvent.Eid;
	}

	public bool CanVoid(CnEvent target)
	{
		bool flag;
		switch (target.Kind)
		{
		case "bill":
		case "pay":
		case "adj":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag && target.Rejected.Length == 0)
		{
			if (!(target.Author == _me))
			{
				return IsAdmin;
			}
			return true;
		}
		return false;
	}

	public bool Void(string cid, string eid, string why)
	{
		CnEntry cnEntry = Timeline(cid).FirstOrDefault((CnEntry x) => x.Ev.Eid == eid);
		if (cnEntry == null || cnEntry.Void != null || !CanVoid(cnEntry.Ev) || why.Trim().Length == 0)
		{
			return false;
		}
		Queue(Make("void", cid, eid, new CnBody
		{
			why = why.Trim()
		}));
		return true;
	}

	public void SaveItem(CnItem item)
	{
		if (item.iid.Length == 0)
		{
			item.iid = NewId();
		}
		item.n = item.n.Trim();
		Queue(Make("item", "shop-settings", "", new CnBody
		{
			itm = item
		}));
	}

	public void RemoveItem(CnItem item)
	{
		Queue(Make("item", "shop-settings", "", new CnBody
		{
			itm = new CnItem
			{
				iid = item.iid,
				n = item.n,
				h = item.h,
				u = item.u,
				r = item.r,
				tx = item.tx,
				off = true
			}
		}));
	}

	public void SaveShop(CnShop shop)
	{
		shop.pfx = LedgerMath.CleanPrefix(shop.pfx);
		bool flag;
		switch (shop.paper)
		{
		case "80":
		case "58":
		case "a5":
		case "a4":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			shop.paper = "80";
		}
		string taxm = shop.taxm;
		if (((taxm == null || taxm.Length != 0) && !(taxm == "excl") && !(taxm == "incl")) || 1 == 0)
		{
			shop.taxm = "";
		}
		Queue(Make("shop", "shop-settings", "", new CnBody
		{
			shop = shop
		}));
	}

	public DayBook Day(string date)
	{
		List<(string, List<CnEvent>)> list = new List<(string, List<CnEvent>)> { ("Walk-in", Events("walkin-sales")) };
		foreach (CnCustomer item in from c in Customers()
			where c.HasLedger
			select c)
		{
			list.Add((item.Name, Events(item.Cid)));
		}
		return LedgerMath.Day(date, list);
	}

	public bool WaitForNumber(string cid, string eid, int timeoutMs, out string refused)
	{
		refused = "";
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(timeoutMs);
		while (true)
		{
			CnEvent cnEvent = Entry(cid, eid);
			if (cnEvent == null)
			{
				return false;
			}
			if (cnEvent.Rejected.Length > 0)
			{
				refused = cnEvent.Rejected;
				return false;
			}
			bool flag = cnEvent.No > 0;
			string kind;
			if (!flag)
			{
				bool flag2 = cnEvent.Seq > 0;
				if (flag2)
				{
					kind = cnEvent.Kind;
					bool flag3 = ((kind == "bill" || kind == "pay") ? true : false);
					flag2 = !flag3;
				}
				flag = flag2;
			}
			if (flag)
			{
				return true;
			}
			if (DateTime.UtcNow >= dateTime)
			{
				return false;
			}
			if (Interlocked.Exchange(ref _busy, 1) == 1)
			{
				Thread.Sleep(120);
				continue;
			}
			CnEvent cnEvent2;
			try
			{
				PushOutbox();
				cnEvent2 = Entry(cid, eid);
				if (cnEvent2 != null && cnEvent2.No == 0L)
				{
					kind = cnEvent2.Rejected;
					if (kind != null && kind.Length == 0)
					{
						PullAll();
					}
				}
			}
			catch
			{
			}
			finally
			{
				Interlocked.Exchange(ref _busy, 0);
			}
			cnEvent2 = Entry(cid, eid);
			if (cnEvent2 == null || cnEvent2.No != 0L)
			{
				continue;
			}
			kind = cnEvent2.Rejected;
			if (kind != null && kind.Length == 0)
			{
				if (!Online)
				{
					break;
				}
				Thread.Sleep(300);
			}
		}
		return false;
	}

	private void Attach(CnEvent e, IEnumerable<string>? uploads, IEnumerable<CnLink>? links)
	{
		foreach (string item in uploads ?? Enumerable.Empty<string>())
		{
			try
			{
				FileInfo fileInfo = new FileInfo(item);
				if (fileInfo.Exists && fileInfo.Length != 0L)
				{
					string fid = NewId();
					string name = fileInfo.Name;
					string text = CachePath(fid, name);
					Directory.CreateDirectory(Path.GetDirectoryName(text));
					File.Copy(item, text, overwrite: true);
					e.Body.files.Add(new CnFile
					{
						fid = fid,
						name = name,
						size = fileInfo.Length
					});
					lock (_lock)
					{
						_uploads.Add(new Upload
						{
							Fid = fid,
							Cid = e.Cid,
							Eid = e.Eid,
							Path = text
						});
						DataSafety.SaveJson(UploadsPath, _uploads);
					}
				}
			}
			catch
			{
			}
		}
		foreach (CnLink item2 in links ?? Enumerable.Empty<CnLink>())
		{
			if (!string.IsNullOrWhiteSpace(item2.path))
			{
				e.Body.links.Add(new CnLink
				{
					path = item2.path,
					name = (string.IsNullOrWhiteSpace(item2.name) ? Path.GetFileName(item2.path) : item2.name)
				});
			}
		}
	}

	private string CachePath(string fid, string name)
	{
		return Path.Combine(FilesDir, Safe(fid), Safe(name));
	}

	public string? LocalFile(CnFile f)
	{
		string text = CachePath(f.fid, f.name);
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	public bool IsGone(string fid)
	{
		lock (_lock)
		{
			return _state.Gone.Contains(fid);
		}
	}

	public bool IsUploading(string fid)
	{
		lock (_lock)
		{
			return _uploads.Any((Upload u) => u.Fid == fid);
		}
	}

	public string? UploadError(string fid)
	{
		lock (_lock)
		{
			string value;
			return _uploadErrors.TryGetValue(fid, out value) ? value : null;
		}
	}

	public bool IsDownloading(string fid)
	{
		lock (_lock)
		{
			return _downloading.Contains(fid);
		}
	}

	public void RequestFile(CnFile f)
	{
		if (LocalFile(f) != null)
		{
			RaiseFile(f.fid);
			return;
		}
		lock (_lock)
		{
			if (_state.Gone.Contains(f.fid) || !_downloading.Add(f.fid))
			{
				return;
			}
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				if (_vault.Download(f.fid, CachePath(f.fid, f.name), out var _) == CloudVault.DownResult.Gone)
				{
					lock (_lock)
					{
						if (!_state.Gone.Contains(f.fid))
						{
							_state.Gone.Add(f.fid);
						}
						SaveState();
						return;
					}
				}
			}
			finally
			{
				lock (_lock)
				{
					_downloading.Remove(f.fid);
				}
				RaiseFile(f.fid);
			}
		});
	}

	private void RunUploads()
	{
		List<Upload> list;
		lock (_lock)
		{
			list = _uploads.ToList();
		}
		foreach (Upload u in list)
		{
			CloudVault.UpResult upResult = _vault.Upload(u.Fid, u.Eid, u.Path, out string error);
			if (upResult == CloudVault.UpResult.Offline)
			{
				break;
			}
			lock (_lock)
			{
				_uploads.RemoveAll((Upload x) => x.Fid == u.Fid);
				DataSafety.SaveJson(UploadsPath, _uploads);
				if (upResult != CloudVault.UpResult.Done)
				{
					_uploadErrors[u.Fid] = ((error.Length > 0) ? error : "Could not be uploaded.");
				}
			}
			if (upResult != CloudVault.UpResult.Done)
			{
				SetStatus(error);
			}
			RaiseChanged(u.Cid);
		}
	}

	private bool PushOutbox()
	{
		List<CnEvent> list;
		lock (_lock)
		{
			list = _outbox.Take(100).ToList();
		}
		if (list.Count == 0)
		{
			return false;
		}
		var events = list.Select((CnEvent cnEvent) =>
		{
			string eid = cnEvent.Eid;
			string kind = cnEvent.Kind;
			string cid = cnEvent.Cid;
			string text2 = cnEvent.Ref;
			string text3 = _vault.Seal(JsonSerializer.SerializeToUtf8Bytes(cnEvent.Body), cnEvent.Eid);
			string kind2 = cnEvent.Kind;
			string fy = ((kind2 == "bill") ? LedgerMath.Fy(cnEvent.Body.bill?.date ?? "") : ((!(kind2 == "pay")) ? "" : LedgerMath.Fy(cnEvent.Body.pay?.date ?? "")));
			return new
			{
				eid = eid,
				kind = kind,
				cid = cid,
				@ref = text2,
				@sealed = text3,
				fy = fy
			};
		}).ToList();
		bool result;
		using (JsonDocument jsonDocument = _vault.Call(new
		{
			action = "push",
			events = events
		}))
		{
			if (jsonDocument == null)
			{
				Online = false;
				SetStatus("Waiting for internet — saved on this PC");
				result = false;
			}
			else if (!CloudVault.Ok(jsonDocument))
			{
				if (CloudVault.Flag(jsonDocument, "not_in_plan"))
				{
					NotInPlan = true;
				}
				SetStatus(CloudVault.Str(jsonDocument.RootElement, "error"));
				result = false;
			}
			else
			{
				Online = true;
				JsonElement rootElement = jsonDocument.RootElement;
				JsonElement jsonElement = ((rootElement.TryGetProperty("results", out var value) && value.ValueKind == JsonValueKind.Object) ? value : default(JsonElement));
				JsonElement jsonElement2 = ((rootElement.TryGetProperty("docs", out var value2) && value2.ValueKind == JsonValueKind.Object) ? value2 : default(JsonElement));
				List<CnEvent> list2 = new List<CnEvent>();
				bool flag = false;
				lock (_lock)
				{
					foreach (CnEvent e in list)
					{
						string text = ((jsonElement.ValueKind == JsonValueKind.Object && jsonElement.TryGetProperty(e.Eid, out var value3)) ? (value3.GetString() ?? "") : "bad entry");
						if (text == "later")
						{
							flag = true;
							continue;
						}
						_outbox.RemoveAll((CnEvent x) => x.Eid == e.Eid);
						JsonElement value4;
						if ((!(text == "ok") && !(text == "dup")) || 1 == 0)
						{
							list2.Add(new CnEvent
							{
								Seq = e.Seq,
								Eid = e.Eid,
								Kind = e.Kind,
								Cid = e.Cid,
								Ref = e.Ref,
								Author = e.Author,
								AtUtc = e.AtUtc,
								Body = e.Body,
								Rejected = text
							});
						}
						else if (jsonElement2.ValueKind == JsonValueKind.Object && jsonElement2.TryGetProperty(e.Eid, out value4) && value4.ValueKind == JsonValueKind.Object)
						{
							list2.Add(new CnEvent
							{
								Seq = e.Seq,
								Eid = e.Eid,
								Kind = e.Kind,
								Cid = e.Cid,
								Ref = e.Ref,
								Author = e.Author,
								AtUtc = e.AtUtc,
								Body = e.Body,
								No = CloudVault.Num(value4, "no"),
								Fy = CloudVault.Str(value4, "fy")
							});
						}
					}
					DataSafety.SaveJson(OutboxPath, _outbox);
					foreach (IGrouping<string, CnEvent> item in from x in list2
						group x by x.Cid)
					{
						List<CnEvent> list3 = LoadEvents(item.Key);
						foreach (CnEvent r in item)
						{
							int num = list3.FindIndex((CnEvent x) => x.Eid == r.Eid);
							if (num >= 0)
							{
								r.Seq = list3[num].Seq;
								list3[num] = r;
							}
						}
						SaveEvents(item.Key, list3);
						UpdateIndex(item.Key, list3);
					}
				}
				foreach (IGrouping<string, CnEvent> item2 in from x in list2
					group x by x.Cid)
				{
					RaiseChanged(item2.Key);
				}
				if (flag)
				{
					SetStatus("The portal is busy — saved on this PC, sending again shortly");
				}
				result = true;
			}
		}
		return result;
	}

	private bool PullAll()
	{
		long num;
		bool flag;
		lock (_lock)
		{
			num = _state.Cursor;
			flag = num == 0;
		}
		HashSet<string> hashSet = new HashSet<string>();
		int num2 = 0;
		bool result;
		while (true)
		{
			if (num2 < 400)
			{
				using (JsonDocument jsonDocument = _vault.Call(new
				{
					action = "pull",
					cursor = num
				}))
				{
					if (jsonDocument == null)
					{
						Online = false;
						SetStatus("Waiting for internet — saved on this PC");
						result = false;
						break;
					}
					if (!CloudVault.Ok(jsonDocument))
					{
						NotInPlan = CloudVault.Flag(jsonDocument, "not_in_plan");
						SetStatus(CloudVault.Str(jsonDocument.RootElement, "error"));
						result = false;
						break;
					}
					Online = true;
					NotInPlan = false;
					JsonElement rootElement = jsonDocument.RootElement;
					List<CnEvent> list = new List<CnEvent>();
					if (rootElement.TryGetProperty("events", out var value))
					{
						foreach (JsonElement item in value.EnumerateArray())
						{
							string text = CloudVault.Str(item, "eid");
							byte[] array = _vault.Open(CloudVault.Str(item, "sealed"), text);
							if (array != null)
							{
								CnBody cnBody;
								try
								{
									cnBody = JsonSerializer.Deserialize<CnBody>(array);
								}
								catch
								{
									cnBody = null;
								}
								if (cnBody != null)
								{
									DateTime.TryParse(CloudVault.Str(item, "at"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result2);
									list.Add(new CnEvent
									{
										Seq = CloudVault.Num(item, "id"),
										Eid = text,
										Kind = CloudVault.Str(item, "kind"),
										Cid = CloudVault.Str(item, "cid"),
										Ref = CloudVault.Str(item, "ref"),
										Author = CloudVault.Str(item, "author"),
										AtUtc = ((result2 == default(DateTime)) ? DateTime.UtcNow : result2),
										Body = cnBody,
										No = CloudVault.Num(item, "no"),
										Fy = CloudVault.Str(item, "fy")
									});
								}
							}
						}
					}
					long num3 = CloudVault.Num(rootElement, "cursor");
					lock (_lock)
					{
						foreach (IGrouping<string, CnEvent> item2 in from cnEvent in list
							group cnEvent by cnEvent.Cid)
						{
							List<CnEvent> list2 = LoadEvents(item2.Key);
							foreach (CnEvent e in item2)
							{
								int num4 = list2.FindIndex((CnEvent x) => x.Eid == e.Eid);
								if (num4 >= 0)
								{
									list2[num4] = e;
								}
								else
								{
									list2.Add(e);
								}
							}
							SortEvents(list2);
							SaveEvents(item2.Key, list2);
							UpdateIndex(item2.Key, list2);
							hashSet.Add(item2.Key);
						}
						if (rootElement.TryGetProperty("gone", out var value2) && value2.ValueKind == JsonValueKind.Array)
						{
							_state.Gone = (from x in value2.EnumerateArray()
								select x.GetString() ?? "" into x
								where x.Length > 0
								select x).ToList();
						}
						if (rootElement.TryGetProperty("plan", out var value3) && value3.ValueKind == JsonValueKind.Object)
						{
							_state.FileDays = (int)CloudVault.Num(value3, "file_days");
							_state.StorageMb = CloudVault.Num(value3, "storage_mb");
							_state.UsedBytes = CloudVault.Num(value3, "used_bytes");
							bool flag2 = value3.TryGetProperty("ledger", out var value4);
							if (flag2)
							{
								JsonValueKind valueKind = value4.ValueKind;
								bool flag3 = valueKind - 5 <= JsonValueKind.Object;
								flag2 = flag3;
							}
							if (flag2)
							{
								bool flag4 = value4.ValueKind == JsonValueKind.True;
								if (flag4 != _state.Ledger)
								{
									_state.Ledger = flag4;
									hashSet.Add("");
								}
							}
						}
						_state.Admin = CloudVault.Flag(jsonDocument, "admin");
						_state.Cursor = Math.Max(_state.Cursor, num3);
						SaveState();
					}
					num = num3;
					if (!CloudVault.Flag(jsonDocument, "more"))
					{
						goto IL_0531;
					}
				}
				num2++;
				continue;
			}
			goto IL_0531;
			IL_0531:
			if (flag && hashSet.Count > 0)
			{
				lock (_lock)
				{
					foreach (CnCustomer item3 in _index)
					{
						_state.Seen[item3.Cid] = item3.LastSeq;
						item3.NewCount = 0;
					}
					SaveState();
					DataSafety.SaveJson(IndexPath, _index);
				}
			}
			SetStatus("");
			foreach (string item4 in hashSet)
			{
				RaiseChanged(item4);
			}
			if (hashSet.Count > 0)
			{
				RaiseChanged(null);
			}
			return true;
		}
		return result;
	}

	private void SaveState()
	{
		DataSafety.SaveJson(StatePath, _state);
	}

	private void UpdateIndex(string cid, List<CnEvent> list)
	{
		CnEvent cnEvent = list.FirstOrDefault((CnEvent e) => e.Kind == "cust" && e.Rejected.Length == 0);
		if (cnEvent == null)
		{
			return;
		}
		CnCustomer cnCustomer = _index.FirstOrDefault((CnCustomer c) => c.Cid == cid);
		if (cnCustomer == null)
		{
			cnCustomer = new CnCustomer
			{
				Cid = cid
			};
			_index.Add(cnCustomer);
		}
		cnCustomer.Name = cnEvent.Body.name;
		cnCustomer.Mobile = cnEvent.Body.mob;
		cnCustomer.Firm = cnEvent.Body.firm;
		cnCustomer.GstIn = cnEvent.Body.gstin;
		cnCustomer.Addr = cnEvent.Body.addr;
		cnCustomer.AddedBy = cnEvent.Body.by;
		cnCustomer.CreatedUtc = cnEvent.AtUtc;
		foreach (CnEvent item in list.Where((CnEvent e) => e.Kind == "custedit" && e.Rejected.Length == 0))
		{
			if (item.Body.name.Length > 0)
			{
				cnCustomer.Name = item.Body.name;
			}
			cnCustomer.Mobile = item.Body.mob;
			cnCustomer.Firm = item.Body.firm;
			cnCustomer.GstIn = item.Body.gstin;
			cnCustomer.Addr = item.Body.addr;
		}
		List<CnEvent> list2 = list.Where((CnEvent e) =>
		{
			bool flag;
			switch (e.Kind)
			{
			case "note":
			case "order":
			case "assign":
			case "bill":
			case "pay":
			case "adj":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag && e.Rejected.Length == 0;
		}).ToList();
		cnCustomer.Entries = Enumerable.Count(list, (CnEvent e) =>
		{
			bool flag;
			switch (e.Kind)
			{
			case "note":
			case "order":
			case "bill":
			case "pay":
			case "adj":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag && e.Rejected.Length == 0;
		});
		cnCustomer.LastUtc = ((list2.Count > 0) ? list2.Max((CnEvent e) => e.AtUtc) : cnEvent.AtUtc);
		CnEvent cnEvent2 = list.LastOrDefault((CnEvent e) =>
		{
			bool flag;
			switch (e.Kind)
			{
			case "note":
			case "order":
			case "bill":
			case "pay":
			case "adj":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag && e.Rejected.Length == 0;
		});
		CnCustomer cnCustomer2 = cnCustomer;
		string lastLine;
		if (cnEvent2 == null)
		{
			lastLine = "";
		}
		else
		{
			string text;
			switch (cnEvent2.Kind)
			{
			case "order":
				text = "Order: " + string.Join(" · ", new string[3]
				{
					cnEvent2.Body.oname,
					cnEvent2.Body.item,
					cnEvent2.Body.qty
				}.Where((string s) => s.Length > 0));
				break;
			case "bill":
			{
				CnBill bill = cnEvent2.Body.bill;
				if (bill != null)
				{
					text = "Bill " + Money.Rs(bill.total) + ((bill.lines.Count > 0) ? (" — " + LedgerMath.LinesSummary(bill, 1)) : "");
					break;
				}
				goto default;
			}
			case "pay":
			{
				CnPay pay = cnEvent2.Body.pay;
				if (pay != null)
				{
					text = "Received " + Money.Rs(pay.amt) + " · " + LedgerMath.ModeName(pay.mode);
					break;
				}
				goto default;
			}
			case "adj":
			{
				CnAdj adj = cnEvent2.Body.adj;
				if (adj != null)
				{
					text = LedgerMath.AdjName(adj.atype) + " " + Money.Rs(adj.amt);
					break;
				}
				goto default;
			}
			default:
				if (cnEvent2.Body.text.Length > 0)
				{
					text = cnEvent2.Body.text;
				}
				else if (cnEvent2.Body.files.Count > 0)
				{
					text = "\ud83d\udcce " + cnEvent2.Body.files[0].name;
				}
				else
				{
					text = ((cnEvent2.Body.links.Count > 0) ? ("\ud83d\udd17 " + cnEvent2.Body.links[0].name) : "");
				}
				break;
			}
			lastLine = text;
		}
		cnCustomer2.LastLine = lastLine;
		cnCustomer.LastSeq = ((list.Count > 0) ? list.Max((CnEvent e) => e.Seq) : 0);
		long seen = (_state.Seen.TryGetValue(cid, out var value) ? value : 0);
		cnCustomer.NewCount = Enumerable.Count(list, (CnEvent e) =>
		{
			bool flag = e.Seq > seen && e.Author != _me;
			if (flag)
			{
				bool flag2;
				switch (e.Kind)
				{
				case "note":
				case "order":
				case "assign":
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
			return flag;
		});
		cnCustomer.HasLedger = list.Any((CnEvent e) =>
		{
			bool flag;
			switch (e.Kind)
			{
			case "bill":
			case "pay":
			case "adj":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag && e.Rejected.Length == 0;
		});
		cnCustomer.Due = (cnCustomer.HasLedger ? LedgerMath.Fold(list).Balance : 0);
		DataSafety.SaveJson(IndexPath, _index);
	}

	public void MarkSeen(string cid)
	{
		bool flag = false;
		lock (_lock)
		{
			CnCustomer cnCustomer = _index.FirstOrDefault((CnCustomer c) => c.Cid == cid);
			if (cnCustomer == null)
			{
				return;
			}
			bool flag2 = _state.Seen.TryGetValue(cid, out var value);
			if (cnCustomer.NewCount != 0 || !flag2 || value < cnCustomer.LastSeq)
			{
				_state.Seen[cid] = Math.Max(value, cnCustomer.LastSeq);
				flag = cnCustomer.NewCount != 0;
				cnCustomer.NewCount = 0;
				SaveState();
				DataSafety.SaveJson(IndexPath, _index);
			}
		}
		if (flag)
		{
			RaiseChanged(null);
		}
	}

	internal void SeedForRender(IEnumerable<CnEvent> events, IEnumerable<string> seen)
	{
		lock (_lock)
		{
			foreach (IGrouping<string, CnEvent> item in from e in events
				group e by e.Cid)
			{
				List<CnEvent> list = item.ToList();
				SortEvents(list);
				SaveEvents(item.Key, list);
				UpdateIndex(item.Key, list);
			}
			foreach (string cid in seen)
			{
				CnCustomer cnCustomer = _index.FirstOrDefault((CnCustomer c) => c.Cid == cid);
				if (cnCustomer != null)
				{
					_state.Seen[cid] = cnCustomer.LastSeq;
					cnCustomer.NewCount = 0;
				}
			}
			SaveState();
			DataSafety.SaveJson(IndexPath, _index);
		}
	}

	internal void SeedAdmin(bool admin)
	{
		_state.Admin = admin;
		lock (_lock)
		{
			SaveState();
		}
	}

	internal void SeedFile(CnFile f, string sourcePath)
	{
		string text = CachePath(f.fid, f.name);
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.Copy(sourcePath, text, overwrite: true);
	}

	private void RaiseChanged(string? cid)
	{
		try
		{
			Changed?.Invoke(cid);
		}
		catch
		{
		}
	}

	private void RaiseFile(string fid)
	{
		try
		{
			FileReady?.Invoke(fid);
		}
		catch
		{
		}
	}

	public List<(CnCustomer Customer, string Hit)> Search(string query)
	{
		string q = (query ?? "").Trim();
		List<CnCustomer> source = Customers();
		if (q.Length == 0)
		{
			return source.Select((CnCustomer c) => (c: c, "")).ToList();
		}
		string digits = MobileKey(q);
		List<CnCustomer> direct = source.Where((CnCustomer c) => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Firm.Contains(q, StringComparison.OrdinalIgnoreCase) || (digits.Length >= 3 && new string(c.Mobile.Where(char.IsDigit).ToArray()).Contains(digits))).ToList();
		List<(CnCustomer, string)> list = direct.Select((CnCustomer c) => (c: c, "")).ToList();
		if (q.Length < 3)
		{
			return list;
		}
		foreach (CnCustomer item3 in source.Where((CnCustomer c) => !direct.Contains(c)))
		{
			CnEvent cnEvent = Events(item3.Cid).LastOrDefault((CnEvent e) =>
			{
				if (e.Rejected.Length == 0)
				{
					if ((!(e.Kind == "note") || !e.Body.text.Contains(q, StringComparison.OrdinalIgnoreCase)) && (!(e.Kind == "order") || !(e.Body.oname + " " + e.Body.item + " " + e.Body.det + " " + e.Body.qty).Contains(q, StringComparison.OrdinalIgnoreCase)))
					{
						if (e.Kind == "bill")
						{
							CnBill bill = e.Body.bill;
							if (bill != null)
							{
								return (string.Join(" ", bill.lines.Select((CnLine l) => l.n)) + " " + bill.note + " " + LedgerMath.BillNo(e)).Contains(q, StringComparison.OrdinalIgnoreCase);
							}
						}
						return false;
					}
					return true;
				}
				return false;
			});
			if (cnEvent != null)
			{
				List<(CnCustomer, string)> list2 = list;
				CnCustomer item = item3;
				string kind = cnEvent.Kind;
				string item2;
				if (kind == "order")
				{
					item2 = "Order: " + cnEvent.Body.oname + " " + cnEvent.Body.item;
				}
				else
				{
					item2 = ((!(kind == "bill")) ? cnEvent.Body.text : ("Bill " + LedgerMath.BillNo(cnEvent) + " — " + LedgerMath.LinesSummary(cnEvent.Body.bill)));
				}
				list2.Add((item, item2));
			}
		}
		return list;
	}
}
