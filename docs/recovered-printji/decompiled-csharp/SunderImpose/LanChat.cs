using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

public sealed class LanChat : IDisposable
{
	public sealed class ShopSettings
	{
		public string Admin { get; set; } = "";

		public string AdminName { get; set; } = "";

		public string Room { get; set; } = "open";

		public int Ver { get; set; }
	}

	private sealed class Wire
	{
		public int v { get; set; } = 3;

		public string k { get; set; } = "";

		public string id { get; set; } = "";

		public string nm { get; set; } = "";

		public string g { get; set; } = "";

		public string tx { get; set; } = "";

		public string fn { get; set; } = "";

		public string ah { get; set; } = "";

		public bool rm { get; set; }

		public string mid { get; set; } = "";

		public long sz { get; set; }

		public int tp { get; set; }

		public string pk { get; set; } = "";

		public string to { get; set; } = "";

		public string e { get; set; } = "";

		public string sh { get; set; } = "";

		public string rr { get; set; } = "";

		public string am { get; set; } = "";

		public string dn { get; set; } = "";
	}

	private sealed class Inner
	{
		public string tx { get; set; } = "";

		public string fn { get; set; } = "";

		public long sz { get; set; }

		public string ck { get; set; } = "";

		public bool rm { get; set; }

		public string tid { get; set; } = "";

		public string tk { get; set; } = "";

		public string tb { get; set; } = "";

		public string rt { get; set; } = "";

		public string rq { get; set; } = "";

		public string rn { get; set; } = "";

		public string fo { get; set; } = "";

		public string cv { get; set; } = "";

		public string hs { get; set; } = "";

		public string lp { get; set; } = "";

		public string ln { get; set; } = "";
	}

	private sealed class RosterEntry
	{
		public string Id { get; set; } = "";

		public string Name { get; set; } = "";

		public string AvatarHash { get; set; } = "";

		public string PubKey { get; set; } = "";

		public DateTime SeenAnyUtc { get; set; }

		public bool KeyChanged { get; set; }

		public string OwnerId { get; set; } = "";
	}

	private sealed class Past
	{
		public string id { get; set; } = "";

		public string cv { get; set; } = "";

		public string fi { get; set; } = "";

		public string fn { get; set; } = "";

		public string tx { get; set; } = "";

		public DateTime at { get; set; }

		public bool me { get; set; }

		public string fl { get; set; } = "";

		public string rt { get; set; } = "";

		public string rq { get; set; } = "";

		public string rn { get; set; } = "";

		public string fo { get; set; } = "";

		public string lp { get; set; } = "";

		public string ln { get; set; } = "";
	}

	private sealed class Queued
	{
		public string Text { get; set; } = "";

		public DateTime AtUtc { get; set; }

		public bool Room { get; set; }

		public string Kind { get; set; } = "m";

		public string TaskId { get; set; } = "";

		public string TaskJson { get; set; } = "";

		public string ReplyTo { get; set; } = "";

		public string ReplyText { get; set; } = "";

		public string ReplyName { get; set; } = "";

		public string ForwardFrom { get; set; } = "";

		public string LinkPath { get; set; } = "";

		public string LinkName { get; set; } = "";

		public string Conv { get; set; } = "";
	}

	public static LanChat? Main;

	private const int MaxFrame = 67108864;

	private const int FileChunk = 262144;

	internal const string E2ELabel = "SunderAI-e2e-v1|";

	private readonly byte[] _key;

	private readonly string _groupTag;

	private readonly string _selfId;

	private readonly string _historyDir;

	private readonly bool _loopback;

	private readonly int _discoveryPort;

	private readonly List<IPEndPoint> _helloTargets = new List<IPEndPoint>();

	private readonly Dictionary<string, ChatPeer> _peers = new Dictionary<string, ChatPeer>();

	private readonly object _lock = new object();

	private bool _rosterDirty;

	private readonly ECDiffieHellman _identity;

	private readonly string _pubKey;

	private readonly Dictionary<string, byte[]> _pairKeys = new Dictionary<string, byte[]>();

	private UdpClient? _udp;

	private TcpListener? _tcp;

	private Timer? _helloTimer;

	private Timer? _pruneTimer;

	private volatile bool _running;

	private string _lastOnlineSet = "";

	private readonly string _serial;

	private string? _relayUrl;

	private string? _relayFp;

	private Timer? _relayTimer;

	private int _relayBusy;

	private DateTime _relayLast = DateTime.MinValue;

	private DateTime _peekLast = DateTime.MinValue;

	private long _relayCursor;

	private long _cnTop;

	private bool _noPeek;

	private readonly HashSet<string> _seenIds = new HashSet<string>();

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(10L)
	};

	private byte[]? _avatar;

	private string _avatarHash = "";

	private readonly HashSet<string> _fetchingAv = new HashSet<string>();

	private readonly Dictionary<string, int> _unread = new Dictionary<string, int>();

	internal const int Proto = 3;

	public string InboxDir { get; set; }

	public bool RelayFast { get; set; }

	public bool RelayEnabled => _relayUrl != null;

	public string SelfName { get; set; }

	public string SelfId => _selfId;

	public int TcpPort { get; private set; }

	public string PublicKey => _pubKey;

	private string UnreadPath => Path.Combine(_historyDir, "unread.json");

	public int UnreadTotal
	{
		get
		{
			lock (_lock)
			{
				return _unread.Values.Sum();
			}
		}
	}

	public ShopSettings Shop { get; private set; } = new ShopSettings();

	public bool IsAdmin
	{
		get
		{
			if (Shop.Admin.Length > 0)
			{
				return Shop.Admin == _selfId;
			}
			return false;
		}
	}

	public bool RoomVisible => Shop.Room != "off";

	public bool CanPostRoom
	{
		get
		{
			if (!(Shop.Room == "open"))
			{
				if (Shop.Room == "admin")
				{
					return IsAdmin;
				}
				return false;
			}
			return true;
		}
	}

	private string ShopPath => Path.Combine(_historyDir, "shop.json");

	public List<ChatPeer> Peers
	{
		get
		{
			List<ChatPeer> source;
			lock (_lock)
			{
				source = _peers.Values.ToList();
			}
			List<ChatPeer> list = new List<ChatPeer>();
			foreach (IGrouping<string, ChatPeer> item in from d in source
				where d.Person != _selfId
				group d by d.Person)
			{
				ChatPeer chatPeer = item.FirstOrDefault((ChatPeer d) => !d.IsCompanion) ?? item.OrderByDescending((ChatPeer d) => d.SeenAnyUtc).First();
				list.Add(new ChatPeer
				{
					Id = item.Key,
					Name = chatPeer.Name,
					AvatarHash = chatPeer.AvatarHash,
					Address = chatPeer.Address,
					TcpPort = chatPeer.TcpPort,
					LastSeenUtc = item.Max((ChatPeer d) => d.LastSeenUtc),
					RemoteSeenUtc = item.Max((ChatPeer d) => d.RemoteSeenUtc),
					SeenAnyUtc = item.Max((ChatPeer d) => d.SeenAnyUtc),
					PubKey = chatPeer.PubKey,
					KeyChanged = item.Any((ChatPeer d) => d.KeyChanged),
					Devices = item.Count(),
					AllKeyed = item.All((ChatPeer d) => d.PubKey.Length > 0)
				});
			}
			return (from p in list
				orderby p.Online descending, p.SeenAnyUtc descending
				select p).ThenBy((ChatPeer p) => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
		}
	}

	public List<ChatPeer> Devices
	{
		get
		{
			lock (_lock)
			{
				return _peers.Values.ToList();
			}
		}
	}

	public List<ChatPeer> MyDevices
	{
		get
		{
			lock (_lock)
			{
				return _peers.Values.Where((ChatPeer p) => p.OwnerId == _selfId).ToList();
			}
		}
	}

	private string RosterPath => Path.Combine(_historyDir, "roster.json");

	private string ServedPath => Path.Combine(_historyDir, "served_devices.json");

	public event Action? PeersChanged;

	public event Action<ChatMessage>? MessageArrived;

	public event Action<string>? AckChanged;

	public event Action<long>? CustNotesTop;

	public event Action? UnreadChanged;

	public event Action? ShopChanged;

	public event Action<string, string, string>? TaskArrived;

	public event Action<string, string>? DoneChanged;

	public event Action<string, double>? FileProgress;

	public event Action<List<string>>? HistoryImported;

	public void SetAvatar(byte[]? jpeg)
	{
		_avatar = ((jpeg != null && jpeg.Length > 0 && jpeg.Length <= 204800) ? jpeg : null);
		_avatarHash = ((_avatar == null) ? "" : Convert.ToHexString(SHA256.HashData(_avatar)).Substring(0, 8));
	}

	private string AvFile(string peerId, string hash)
	{
		return Path.Combine(_historyDir, "av_" + Sanitize(peerId) + "_" + Sanitize(hash) + ".jpg");
	}

	public string? AvatarPathOf(string peerId)
	{
		string avatarHash;
		lock (_lock)
		{
			if (!_peers.TryGetValue(peerId, out ChatPeer value) || value.AvatarHash.Length == 0)
			{
				return null;
			}
			avatarHash = value.AvatarHash;
		}
		string text = AvFile(peerId, avatarHash);
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	public int Unread(string conv)
	{
		lock (_lock)
		{
			int value;
			return _unread.TryGetValue(conv, out value) ? value : 0;
		}
	}

	public void MarkRead(string conv)
	{
		bool flag;
		lock (_lock)
		{
			flag = _unread.Remove(conv);
			if (flag)
			{
				try
				{
					DataSafety.SaveJson(UnreadPath, _unread);
				}
				catch
				{
				}
			}
		}
		if (flag)
		{
			try
			{
				UnreadChanged?.Invoke();
			}
			catch
			{
			}
		}
		SendReadAck(conv);
	}

	private void CountUnread(string conv)
	{
		lock (_lock)
		{
			_unread[conv] = Unread0(conv) + 1;
			try
			{
				DataSafety.SaveJson(UnreadPath, _unread);
			}
			catch
			{
			}
		}
		try
		{
			UnreadChanged?.Invoke();
		}
		catch
		{
		}
	}

	private int Unread0(string conv)
	{
		if (!_unread.TryGetValue(conv, out var value))
		{
			return 0;
		}
		return value;
	}

	private void LoadUnread()
	{
		try
		{
			Dictionary<string, int> dictionary = DataSafety.LoadJson<Dictionary<string, int>>(UnreadPath);
			if (dictionary == null)
			{
				return;
			}
			lock (_lock)
			{
				foreach (var (key, num2) in dictionary)
				{
					if (num2 > 0)
					{
						_unread[key] = num2;
					}
				}
			}
		}
		catch
		{
		}
	}

	private void LoadShop()
	{
		try
		{
			ShopSettings shopSettings = DataSafety.LoadJson<ShopSettings>(ShopPath);
			if (shopSettings != null)
			{
				Shop = shopSettings;
			}
		}
		catch
		{
		}
	}

	private void ApplyShop(ShopSettings s, bool authoritative, string fromId = "")
	{
		bool flag;
		lock (_lock)
		{
			flag = authoritative || (s.Ver > Shop.Ver && (Shop.Admin.Length == 0 || s.Admin == Shop.Admin || fromId == Shop.Admin));
			if (flag && s.Admin == Shop.Admin && s.AdminName == Shop.AdminName && s.Room == Shop.Room && s.Ver == Shop.Ver)
			{
				flag = false;
			}
			if (flag)
			{
				Shop = s;
				try
				{
					DataSafety.SaveJson(ShopPath, Shop);
				}
				catch
				{
				}
			}
		}
		if (flag)
		{
			try
			{
				ShopChanged?.Invoke();
			}
			catch
			{
			}
		}
	}

	private string ShopHello()
	{
		ShopSettings shop = Shop;
		if (shop.Ver > 0)
		{
			return JsonSerializer.Serialize(new
			{
				a = shop.Admin,
				n = shop.AdminName,
				r = shop.Room,
				v = shop.Ver
			});
		}
		return "";
	}

	private void AdoptShopHello(Wire w)
	{
		if (string.IsNullOrEmpty(w.sh))
		{
			return;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(w.sh);
			JsonElement rootElement = jsonDocument.RootElement;
			ShopSettings shopSettings = new ShopSettings
			{
				Admin = Str(rootElement, "a"),
				AdminName = Str(rootElement, "n"),
				Room = Str(rootElement, "r"),
				Ver = ((rootElement.TryGetProperty("v", out var value) && value.ValueKind == JsonValueKind.Number) ? value.GetInt32() : 0)
			};
			bool flag;
			switch (shopSettings.Room)
			{
			case "open":
			case "admin":
			case "off":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				ApplyShop(shopSettings, authoritative: false, w.id);
			}
		}
		catch
		{
		}
	}

	private static ShopSettings ParseShop(JsonElement e)
	{
		string text = Str(e, "room");
		ShopSettings shopSettings = new ShopSettings();
		shopSettings.Admin = Str(e, "admin");
		shopSettings.AdminName = Str(e, "admin_nm");
		ShopSettings shopSettings2 = shopSettings;
		bool flag;
		switch (text)
		{
		case "open":
		case "admin":
		case "off":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		shopSettings2.Room = (flag ? text : "open");
		shopSettings.Ver = ((e.TryGetProperty("ver", out var value) && value.ValueKind == JsonValueKind.Number) ? value.GetInt32() : 0);
		return shopSettings;
	}

	public bool SetRoom(string room)
	{
		bool flag = !IsAdmin;
		if (!flag)
		{
			bool flag2;
			switch (room)
			{
			case "open":
			case "admin":
			case "off":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		if (flag)
		{
			return false;
		}
		ApplyShop(new ShopSettings
		{
			Admin = Shop.Admin,
			AdminName = Shop.AdminName,
			Room = room,
			Ver = Shop.Ver + 1
		}, authoritative: true);
		if (RelayEnabled)
		{
			ThreadPool.QueueUserWorkItem((object? _) =>
			{
				using JsonDocument jsonDocument = RelayCall(new
				{
					action = "shop_set",
					serial = _serial,
					fingerprint = _relayFp,
					id = _selfId,
					room = room
				});
				if (Ok(jsonDocument) && jsonDocument.RootElement.TryGetProperty("shop", out var value))
				{
					ApplyShop(ParseShop(value), authoritative: true);
				}
			});
		}
		return true;
	}

	public bool HandOverAdmin(string peerId, out string error)
	{
		error = "";
		if (!IsAdmin)
		{
			error = "Only the admin can hand the role on.";
			return false;
		}
		if (!RelayEnabled)
		{
			error = "This needs the internet — the portal keeps the shop's admin.";
			return false;
		}
		using JsonDocument jsonDocument = RelayCall(new
		{
			action = "shop_admin",
			serial = _serial,
			fingerprint = _relayFp,
			id = _selfId,
			to = peerId
		});
		if (!Ok(jsonDocument))
		{
			error = ((jsonDocument != null && jsonDocument.RootElement.TryGetProperty("error", out var value)) ? (value.GetString() ?? "Refused.") : "No answer from the portal.");
			return false;
		}
		if (jsonDocument.RootElement.TryGetProperty("shop", out var value2))
		{
			ApplyShop(ParseShop(value2), authoritative: true);
		}
		return true;
	}

	internal void TestSetShop(string admin, string adminName, string room, int ver)
	{
		ApplyShop(new ShopSettings
		{
			Admin = admin,
			AdminName = adminName,
			Room = room,
			Ver = ver
		}, authoritative: true);
	}

	public LanChat(string serial, string selfId, string selfName, string historyDir, string inboxDir, bool loopbackTest = false, int discoveryPort = 47820)
	{
		string text = ShopSerial.Canon(serial);
		_key = SHA256.HashData(Encoding.UTF8.GetBytes("SunderAI-chat|" + text));
		_groupTag = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("SunderAI-ring|" + text))).Substring(0, 12);
		_serial = text;
		_selfId = selfId;
		SelfName = selfName;
		_historyDir = historyDir;
		InboxDir = inboxDir;
		_loopback = loopbackTest;
		_discoveryPort = discoveryPort;
		try
		{
			Directory.CreateDirectory(historyDir);
		}
		catch
		{
		}
		_identity = LoadIdentity(historyDir, loopbackTest);
		_pubKey = Convert.ToBase64String(_identity.ExportSubjectPublicKeyInfo());
		LoadRoster();
		LoadUnread();
		LoadShop();
	}

	public void AddHelloTarget(IPEndPoint ep)
	{
		_helloTargets.Add(ep);
	}

	public void EnableRelay(string apiBase, string fingerprint)
	{
		_relayUrl = apiBase.TrimEnd('/') + "/chat_relay.php";
		_relayFp = fingerprint;
		try
		{
			_relayCursor = long.Parse(File.ReadAllText(Path.Combine(_historyDir, "relay_cursor.txt")).Trim());
		}
		catch
		{
			_relayCursor = 0L;
		}
		try
		{
			foreach (string item in DataSafety.LoadJson<List<string>>(Path.Combine(_historyDir, "seen_ids.json")) ?? new List<string>())
			{
				_seenIds.Add(item);
			}
		}
		catch
		{
		}
	}

	public ChatPeer? Peer(string id)
	{
		return Peers.FirstOrDefault((ChatPeer p) => p.Id == id) ?? Device(id);
	}

	public ChatPeer? Device(string id)
	{
		lock (_lock)
		{
			ChatPeer value;
			return _peers.TryGetValue(id, out value) ? value : null;
		}
	}

	public bool IsE2E(string peerId)
	{
		return Peer(peerId)?.E2E ?? false;
	}

	public void ClearKeyChanged(string peerId)
	{
		lock (_lock)
		{
			if (_peers.TryGetValue(peerId, out ChatPeer value) && value.KeyChanged)
			{
				value.KeyChanged = false;
				_rosterDirty = true;
			}
		}
		try
		{
			PeersChanged?.Invoke();
		}
		catch
		{
		}
	}

	public string SecurityCode(string peerId)
	{
		string text = Peer(peerId)?.PubKey ?? "";
		if (text.Length == 0)
		{
			return "";
		}
		string text2 = _pubKey;
		string text3 = text;
		if (string.CompareOrdinal(text2, text3) > 0)
		{
			string text4 = text3;
			text3 = text2;
			text2 = text4;
		}
		byte[] array = SHA512.HashData(Encoding.UTF8.GetBytes("SunderAI-e2e-v1|" + text2 + "|" + text3));
		StringBuilder stringBuilder = new StringBuilder(72);
		for (int i = 0; i < 12; i++)
		{
			ulong num = 0uL;
			for (int j = 0; j < 5; j++)
			{
				num = (num << 8) | array[i * 5 + j];
			}
			if (i > 0)
			{
				stringBuilder.Append((i % 4 == 0) ? '\n' : ' ');
			}
			stringBuilder.Append((num % 100000).ToString("D5"));
		}
		return stringBuilder.ToString();
	}

	public void Start()
	{
		_running = true;
		_tcp = new TcpListener(_loopback ? IPAddress.Loopback : IPAddress.Any, 0);
		_tcp.Start();
		TcpPort = ((IPEndPoint)_tcp.LocalEndpoint).Port;
		Thread thread = new Thread(AcceptLoop);
		thread.IsBackground = true;
		thread.Name = "chat-tcp";
		thread.Start();
		_udp = new UdpClient();
		_udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, optionValue: true);
		_udp.Client.Bind(new IPEndPoint(_loopback ? IPAddress.Loopback : IPAddress.Any, _discoveryPort));
		try
		{
			_udp.EnableBroadcast = true;
		}
		catch
		{
		}
		Thread thread2 = new Thread(UdpLoop);
		thread2.IsBackground = true;
		thread2.Name = "chat-udp";
		thread2.Start();
		_helloTimer = new Timer((object? _) =>
		{
			SayHello();
		}, null, 0, 4000);
		_pruneTimer = new Timer((object? _) =>
		{
			Prune();
		}, null, 6000, 6000);
		if (_relayUrl != null)
		{
			_relayTimer = new Timer((object? _) =>
			{
				RelayTick();
			}, null, 1500, 1000);
		}
	}

	internal static string PlainForm(string text, string replyName, string replyQuote, string forwardFrom, string linkPath = "")
	{
		StringBuilder stringBuilder = new StringBuilder();
		if (forwardFrom.Length > 0)
		{
			stringBuilder.Append("↪ forwarded from ").Append(forwardFrom).Append('\n');
		}
		if (replyQuote.Length > 0)
		{
			stringBuilder.Append("↩ ").Append((replyName.Length > 0) ? replyName : "…").Append(": ")
				.Append(Short(replyQuote, 90))
				.Append('\n');
		}
		stringBuilder.Append(text);
		if (linkPath.Length > 0)
		{
			stringBuilder.Append((text.Length > 0) ? "\n" : "").Append(linkPath);
		}
		return stringBuilder.ToString();
	}

	internal static string Short(string s, int n)
	{
		s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
		if (s.Length > n)
		{
			return s.Substring(0, n).TrimEnd() + "…";
		}
		return s;
	}

	private static ECDiffieHellman LoadIdentity(string dir, bool ephemeral)
	{
		if (!ephemeral)
		{
			try
			{
				return new ECDiffieHellmanCng(CngKey.Exists("SunderAI Shop Chat identity") ? CngKey.Open("SunderAI Shop Chat identity") : CngKey.Create(CngAlgorithm.ECDiffieHellmanP256, "SunderAI Shop Chat identity", new CngKeyCreationParameters
				{
					KeyUsage = CngKeyUsages.KeyAgreement,
					ExportPolicy = CngExportPolicies.None
				}));
			}
			catch
			{
			}
			try
			{
				string path = Path.Combine(dir, "identity.key");
				ECDiffieHellman eCDiffieHellman = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
				if (File.Exists(path))
				{
					eCDiffieHellman.ImportPkcs8PrivateKey(File.ReadAllBytes(path), out var _);
				}
				else
				{
					File.WriteAllBytes(path, eCDiffieHellman.ExportPkcs8PrivateKey());
				}
				return eCDiffieHellman;
			}
			catch
			{
			}
		}
		return ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
	}

	private byte[]? PairKey(string peerId, string pk)
	{
		if (pk.Length == 0)
		{
			return null;
		}
		string key = peerId + "|" + pk;
		lock (_lock)
		{
			if (_pairKeys.TryGetValue(key, out byte[] value))
			{
				return value;
			}
		}
		try
		{
			using ECDiffieHellman eCDiffieHellman = ECDiffieHellman.Create();
			eCDiffieHellman.ImportSubjectPublicKeyInfo(Convert.FromBase64String(pk), out var _);
			using ECDiffieHellmanPublicKey otherPartyPublicKey = eCDiffieHellman.PublicKey;
			byte[] array = _identity.DeriveKeyFromHash(otherPartyPublicKey, HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes("SunderAI-e2e-v1|"), null);
			lock (_lock)
			{
				if (_pairKeys.Count > 256)
				{
					_pairKeys.Clear();
				}
				_pairKeys[key] = array;
			}
			return array;
		}
		catch
		{
			return null;
		}
	}

	private static byte[] Aad(string mid, string from, string to)
	{
		return Encoding.UTF8.GetBytes(mid + "|" + from + "|" + to);
	}

	private string? SealInner(string peerId, string pk, string mid, Inner inner)
	{
		byte[] array = PairKey(peerId, pk);
		if (array == null)
		{
			return null;
		}
		return Convert.ToBase64String(SealWith(array, JsonSerializer.SerializeToUtf8Bytes(inner), Aad(mid, _selfId, peerId)));
	}

	private Inner? OpenInner(Wire w)
	{
		if (w.e.Length == 0 || w.to != _selfId)
		{
			return null;
		}
		byte[] array = PairKey(w.id, w.pk);
		if (array == null)
		{
			return null;
		}
		try
		{
			byte[] array2 = OpenWith(array, Convert.FromBase64String(w.e), Aad(w.mid, w.id, _selfId));
			return (array2 == null) ? null : JsonSerializer.Deserialize<Inner>(array2);
		}
		catch
		{
			return null;
		}
	}

	private void NotePeer(string id, string nm, string pk, bool touch)
	{
		if (id.Length == 0 || id == _selfId)
		{
			return;
		}
		bool flag = false;
		bool flag2 = false;
		string text;
		lock (_lock)
		{
			if (!_peers.TryGetValue(id, out ChatPeer value))
			{
				Dictionary<string, ChatPeer> peers = _peers;
				ChatPeer chatPeer = new ChatPeer
				{
					Id = id
				};
				value = chatPeer;
				peers[id] = chatPeer;
				flag = true;
			}
			if (nm.Length > 0 && value.Name != nm && !value.LanOnline)
			{
				value.Name = nm;
				flag = true;
			}
			if (pk.Length > 0 && value.PubKey != pk)
			{
				flag2 = value.PubKey.Length > 0;
				value.PubKey = pk;
				value.KeyChanged |= flag2;
				flag = true;
			}
			if (touch)
			{
				value.SeenAnyUtc = DateTime.UtcNow;
			}
			if (flag | touch)
			{
				_rosterDirty = true;
			}
			text = ((value.Name.Length > 0) ? value.Name : id);
		}
		if (flag2)
		{
			Deliver(new ChatMessage
			{
				Conv = id,
				Sys = true,
				Id = Guid.NewGuid().ToString("N"),
				AtUtc = DateTime.UtcNow,
				Text = text + "'s security code changed — PrintJi was reinstalled or reset on that PC. If you did not expect this, compare the security code in person before sharing anything sensitive."
			});
		}
		if (!flag)
		{
			return;
		}
		try
		{
			PeersChanged?.Invoke();
		}
		catch
		{
		}
	}

	private void LoadRoster()
	{
		try
		{
			foreach (RosterEntry item in DataSafety.LoadJson<List<RosterEntry>>(RosterPath) ?? new List<RosterEntry>())
			{
				if (item.Id.Length > 0 && item.Id != _selfId && !_peers.ContainsKey(item.Id))
				{
					_peers[item.Id] = new ChatPeer
					{
						Id = item.Id,
						Name = item.Name,
						AvatarHash = item.AvatarHash,
						PubKey = item.PubKey,
						SeenAnyUtc = item.SeenAnyUtc,
						KeyChanged = item.KeyChanged,
						OwnerId = (item.OwnerId ?? "")
					};
				}
			}
		}
		catch
		{
		}
	}

	private void SaveRosterIfDirty()
	{
		List<RosterEntry> value;
		lock (_lock)
		{
			if (!_rosterDirty)
			{
				return;
			}
			_rosterDirty = false;
			value = _peers.Values.Select((ChatPeer p) => new RosterEntry
			{
				Id = p.Id,
				Name = p.Name,
				AvatarHash = p.AvatarHash,
				PubKey = p.PubKey,
				SeenAnyUtc = p.SeenAnyUtc,
				KeyChanged = p.KeyChanged,
				OwnerId = p.OwnerId
			}).ToList();
		}
		try
		{
			DataSafety.SaveJson(RosterPath, value);
		}
		catch
		{
		}
	}

	private void SayHello()
	{
		try
		{
			byte[] array = JsonSerializer.SerializeToUtf8Bytes(new Wire
			{
				k = "h",
				id = _selfId,
				nm = SelfName,
				g = _groupTag,
				tp = TcpPort,
				ah = _avatarHash,
				pk = _pubKey,
				sh = ShopHello()
			});
			if (_helloTargets.Count > 0)
			{
				foreach (IPEndPoint helloTarget in _helloTargets)
				{
					_udp.Send(array, array.Length, helloTarget);
				}
				return;
			}
			_udp.Send(array, array.Length, new IPEndPoint(IPAddress.Broadcast, _discoveryPort));
		}
		catch
		{
		}
	}

	private void UdpLoop()
	{
		IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
		while (_running)
		{
			try
			{
				Wire wire = JsonSerializer.Deserialize<Wire>(_udp.Receive(ref remoteEP));
				if (wire == null || wire.k != "h" || wire.g != _groupTag || wire.id == _selfId)
				{
					continue;
				}
				bool flag;
				lock (_lock)
				{
					if (!_peers.TryGetValue(wire.id, out ChatPeer value))
					{
						Dictionary<string, ChatPeer> peers = _peers;
						string id = wire.id;
						ChatPeer chatPeer = new ChatPeer
						{
							Id = wire.id
						};
						value = chatPeer;
						peers[id] = chatPeer;
					}
					flag = value.Name != wire.nm || !value.LanOnline || value.TcpPort != wire.tp || value.AvatarHash != wire.ah;
					value.Name = wire.nm;
					value.AvatarHash = wire.ah;
					value.Address = remoteEP.Address;
					value.TcpPort = wire.tp;
					value.LastSeenUtc = DateTime.UtcNow;
					value.SeenAnyUtc = DateTime.UtcNow;
					if (flag)
					{
						_rosterDirty = true;
					}
				}
				NotePer(wire);
				AdoptShopHello(wire);
				if (flag)
				{
					try
					{
						PeersChanged?.Invoke();
					}
					catch
					{
					}
				}
				FlushQueue(wire.id);
				if (wire.ah.Length > 0 && !File.Exists(AvFile(wire.id, wire.ah)))
				{
					FetchAvatar(wire.id, wire.ah);
				}
			}
			catch
			{
				if (!_running)
				{
					break;
				}
			}
		}
	}

	private void NotePer(Wire w)
	{
		NotePeer(w.id, w.nm, w.pk, touch: false);
	}

	private void FetchAvatar(string peerId, string hash)
	{
		lock (_lock)
		{
			if (!_fetchingAv.Add(peerId))
			{
				return;
			}
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				ChatPeer chatPeer = Peer(peerId);
				if (chatPeer == null)
				{
					return;
				}
				using TcpClient tcpClient = new TcpClient();
				if (!tcpClient.ConnectAsync(chatPeer.Address, chatPeer.TcpPort).Wait(2000))
				{
					return;
				}
				using NetworkStream s = tcpClient.GetStream();
				WriteChunk(s, Seal(JsonSerializer.SerializeToUtf8Bytes(new Wire
				{
					k = "aq",
					id = _selfId,
					pk = _pubKey
				})));
				byte[] array = ReadChunk(s);
				byte[] array2 = ((array == null) ? null : Open(array));
				if (array2 != null)
				{
					Wire wire = JsonSerializer.Deserialize<Wire>(array2);
					bool flag = wire == null || wire.k != "av";
					if (!flag)
					{
						long sz = wire.sz;
						bool flag2 = ((sz <= 0 || sz > 204800) ? true : false);
						flag = flag2;
					}
					if (!flag)
					{
						byte[] array3 = ReadChunk(s);
						byte[] array4 = ((array3 == null) ? null : Open(array3));
						if (array4 != null && !(Convert.ToHexString(SHA256.HashData(array4)).Substring(0, 8) != hash))
						{
							File.WriteAllBytes(AvFile(peerId, hash), array4);
							string[] files = Directory.GetFiles(_historyDir, "av_" + Sanitize(peerId) + "_*.jpg");
							foreach (string text in files)
							{
								if (!text.EndsWith(Sanitize(hash) + ".jpg", StringComparison.OrdinalIgnoreCase))
								{
									try
									{
										File.Delete(text);
									}
									catch
									{
									}
								}
							}
							try
							{
								PeersChanged?.Invoke();
								return;
							}
							catch
							{
								return;
							}
						}
					}
				}
			}
			catch
			{
			}
			finally
			{
				lock (_lock)
				{
					_fetchingAv.Remove(peerId);
				}
			}
		});
	}

	private void Prune()
	{
		string text;
		lock (_lock)
		{
			text = string.Join(",", from p in _peers.Values
				where p.Online
				select p.Id into x
				orderby x
				select x);
		}
		if (text != _lastOnlineSet)
		{
			_lastOnlineSet = text;
			try
			{
				PeersChanged?.Invoke();
			}
			catch
			{
			}
		}
		SaveRosterIfDirty();
	}

	internal static byte[] SealWith(byte[] key, ReadOnlySpan<byte> plain, byte[]? aad = null)
	{
		byte[] bytes = RandomNumberGenerator.GetBytes(12);
		byte[] array = new byte[28 + plain.Length];
		bytes.CopyTo(array, 0);
		using AesGcm aesGcm = new AesGcm(key, 16);
		aesGcm.Encrypt(bytes, plain, array.AsSpan(28), array.AsSpan(12, 16), aad);
		return array;
	}

	internal static byte[]? OpenWith(byte[] key, byte[] frame, byte[]? aad = null)
	{
		try
		{
			if (frame.Length < 28)
			{
				return null;
			}
			byte[] array = new byte[frame.Length - 28];
			using AesGcm aesGcm = new AesGcm(key, 16);
			aesGcm.Decrypt(frame.AsSpan(0, 12), frame.AsSpan(28), frame.AsSpan(12, 16), array, aad);
			return array;
		}
		catch
		{
			return null;
		}
	}

	private byte[] Seal(byte[] plain)
	{
		return SealWith(_key, plain);
	}

	private byte[]? Open(byte[] frame)
	{
		return OpenWith(_key, frame);
	}

	private static void WriteChunk(Stream s, byte[] frame)
	{
		Span<byte> span = stackalloc byte[4];
		BitConverter.TryWriteBytes(span, frame.Length);
		s.Write(span);
		s.Write(frame);
	}

	private static byte[]? ReadChunk(Stream s)
	{
		Span<byte> span = stackalloc byte[4];
		if (!ReadExact(s, span))
		{
			return null;
		}
		int num = BitConverter.ToInt32(span);
		if (num <= 0 || num > 67108864)
		{
			return null;
		}
		byte[] array = new byte[num];
		if (!ReadExact(s, array))
		{
			return null;
		}
		return array;
	}

	private static bool ReadExact(Stream s, Span<byte> buf)
	{
		int num;
		for (int i = 0; i < buf.Length; i += num)
		{
			num = s.Read(buf.Slice(i));
			if (num <= 0)
			{
				return false;
			}
		}
		return true;
	}

	private void AcceptLoop()
	{
		while (_running)
		{
			try
			{
				TcpClient client = _tcp.AcceptTcpClient();
				ThreadPool.QueueUserWorkItem((object? _) =>
				{
					Handle(client);
				});
			}
			catch
			{
				if (!_running)
				{
					break;
				}
			}
		}
	}

	private void Handle(TcpClient client)
	{
		try
		{
			using TcpClient tcpClient = client;
			tcpClient.ReceiveTimeout = 30000;
			using NetworkStream networkStream = tcpClient.GetStream();
			byte[] array = ReadChunk(networkStream);
			if (array == null)
			{
				return;
			}
			byte[] array2 = Open(array);
			if (array2 == null)
			{
				return;
			}
			Wire wire = JsonSerializer.Deserialize<Wire>(array2);
			if (wire == null)
			{
				return;
			}
			if (wire.k == "aq")
			{
				byte[] avatar = _avatar;
				if (avatar != null)
				{
					WriteChunk(networkStream, Seal(JsonSerializer.SerializeToUtf8Bytes(new Wire
					{
						k = "av",
						id = _selfId,
						sz = avatar.Length
					})));
					WriteChunk(networkStream, Seal(avatar));
					networkStream.Flush();
				}
				return;
			}
			string k = wire.k;
			if ((k == "m" || k == "b") ? true : false)
			{
				OnTextFrame(wire, null);
			}
			else if (wire.k == "t")
			{
				OnTaskFrame(wire);
			}
			else if (wire.k == "rr")
			{
				OnAckFrame(wire);
			}
			else if (wire.k == "dn")
			{
				OnDoneFrame(wire);
			}
			else if (wire.k == "f")
			{
				NotePer(wire);
				if (UnpackFileHead(wire, out string fn, out long sz, out bool room, out byte[] ck, out string fwd))
				{
					string path = Sanitize((wire.nm.Length > 0) ? wire.nm : wire.id);
					string text = Path.Combine(InboxDir, path);
					Directory.CreateDirectory(text);
					string text2 = Unique(Path.Combine(text, Sanitize(Path.GetFileName(fn))));
					if (ReceiveBody(networkStream, text2, sz, ck ?? _key))
					{
						Deliver(new ChatMessage
						{
							Conv = (room ? "*" : wire.id),
							FromId = wire.id,
							FromName = wire.nm,
							FileName = Path.GetFileName(text2),
							FilePath = text2,
							Id = wire.mid,
							ForwardFrom = fwd,
							AtUtc = DateTime.UtcNow,
							Mine = false,
							E2E = (ck != null)
						});
					}
				}
			}
			else if (wire.e.Length > 0 || wire.tx.Length > 0)
			{
				OnTextFrame(wire, null);
			}
		}
		catch
		{
		}
	}

	private void OnTextFrame(Wire w, string? relayTarget)
	{
		NotePer(w);
		if (w.e.Length > 0)
		{
			Inner inner = OpenInner(w);
			if (inner != null && inner.hs.Length <= 0)
			{
				string text = Device(w.id)?.Person ?? w.id;
				bool flag = text == _selfId;
				Deliver(new ChatMessage
				{
					Conv = ((!flag) ? (inner.rm ? "*" : text) : ((inner.cv.Length > 0) ? inner.cv : (inner.rm ? "*" : text))),
					FromId = (flag ? _selfId : text),
					FromName = (flag ? SelfName : w.nm),
					Text = ((inner.tb.Length > 0) ? inner.tb : inner.tx),
					Id = w.mid,
					ReplyTo = inner.rt,
					ReplyText = inner.rq,
					ReplyName = inner.rn,
					ForwardFrom = inner.fo,
					LinkPath = inner.lp,
					LinkName = inner.ln,
					AtUtc = DateTime.UtcNow,
					Mine = flag,
					E2E = true
				});
			}
		}
		else
		{
			Deliver(new ChatMessage
			{
				Conv = ((w.k == "b" || relayTarget == "*") ? "*" : w.id),
				FromId = w.id,
				FromName = w.nm,
				Text = w.tx,
				Id = w.mid,
				AtUtc = DateTime.UtcNow,
				Mine = false,
				E2E = false
			});
		}
	}

	private void OnTaskFrame(Wire w)
	{
		NotePer(w);
		Inner inner = OpenInner(w);
		if (inner == null || inner.tk.Length == 0 || inner.tid.Length == 0)
		{
			return;
		}
		bool flag;
		lock (_lock)
		{
			flag = w.mid.Length == 0 || !_seenIds.Contains(w.mid);
		}
		if (flag)
		{
			try
			{
				TaskArrived?.Invoke(inner.tk, w.id, w.nm);
			}
			catch
			{
			}
			Deliver(new ChatMessage
			{
				Conv = w.id,
				FromId = w.id,
				FromName = w.nm,
				Text = inner.tx,
				Id = w.mid,
				AtUtc = DateTime.UtcNow,
				Mine = false,
				E2E = true,
				TaskId = inner.tid
			});
		}
	}

	private bool UnpackFileHead(Wire w, out string fn, out long sz, out bool room, out byte[]? ck, out string fwd)
	{
		fn = w.fn;
		sz = w.sz;
		room = w.rm;
		ck = null;
		fwd = "";
		if (w.e.Length == 0)
		{
			if (fn.Length > 0)
			{
				return sz > 0;
			}
			return false;
		}
		Inner inner = OpenInner(w);
		if (inner == null || inner.ck.Length == 0)
		{
			return false;
		}
		try
		{
			ck = Convert.FromBase64String(inner.ck);
		}
		catch
		{
			return false;
		}
		if (ck.Length != 32)
		{
			return false;
		}
		fn = ((inner.fn.Length > 0) ? inner.fn : "file");
		sz = inner.sz;
		room = inner.rm;
		fwd = inner.fo;
		return sz > 0;
	}

	private bool ReceiveBody(Stream s, string dest, long announced, byte[] key)
	{
		long num = announced;
		long num2 = announced + 4194304;
		long num3 = 0L;
		try
		{
			using FileStream fileStream = File.Create(dest);
			while (num > 0)
			{
				byte[] array = ReadChunk(s);
				byte[] array2 = ((array == null) ? null : OpenWith(key, array));
				if (array2 == null)
				{
					throw new IOException("bad chunk");
				}
				num3 += array2.Length;
				if (num3 > num2)
				{
					throw new IOException("more data than announced");
				}
				fileStream.Write(array2);
				num -= array2.Length;
			}
		}
		catch
		{
			try
			{
				File.Delete(dest);
			}
			catch
			{
			}
			return false;
		}
		try
		{
			File.WriteAllText(dest + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
		}
		catch
		{
		}
		return true;
	}

	private void Deliver(ChatMessage m)
	{
		if (m.Id.Length > 0)
		{
			lock (_lock)
			{
				if (!_seenIds.Add(m.Id))
				{
					return;
				}
				if (_seenIds.Count > 4000)
				{
					List<string> list = _seenIds.Skip(_seenIds.Count - 3000).ToList();
					_seenIds.Clear();
					foreach (string item in list)
					{
						_seenIds.Add(item);
					}
				}
				try
				{
					DataSafety.SaveJson(Path.Combine(_historyDir, "seen_ids.json"), _seenIds.ToList());
				}
				catch
				{
				}
			}
		}
		SaveHistory(m);
		if (!m.Mine && !m.Sys && (m.Conv != "*" || RoomVisible))
		{
			CountUnread(m.Conv);
		}
		try
		{
			MessageArrived?.Invoke(m);
		}
		catch
		{
		}
		SendDeliveredAck(m);
	}

	private void SendDeliveredAck(ChatMessage m)
	{
		if (!m.Mine && !m.Sys && !(m.Conv == "*") && m.Id.Length != 0 && m.FromId.Length != 0)
		{
			AckSend(m.FromId, "d", m.Id);
		}
	}

	private void SendReadAck(string conv)
	{
		if (conv.Length != 0 && !(conv == "*"))
		{
			string text = NewestIncomingId(conv);
			if (text.Length != 0)
			{
				AckSend(conv, "r", text);
			}
		}
	}

	private string NewestIncomingId(string conv)
	{
		List<ChatMessage> list = History(conv);
		for (int num = list.Count - 1; num >= 0; num--)
		{
			if (!list[num].Mine && !list[num].Sys && list[num].Id.Length > 0)
			{
				return list[num].Id;
			}
		}
		return "";
	}

	private void AckSend(string person, string type, string mid)
	{
		if (person.Length == 0 || person == _selfId || mid.Length == 0)
		{
			return;
		}
		List<ChatPeer> targets;
		lock (_lock)
		{
			targets = _peers.Values.Where((ChatPeer p) => p.Person == person).ToList();
		}
		if (targets.Count == 0)
		{
			return;
		}
		byte[] wire = JsonSerializer.SerializeToUtf8Bytes(new Wire
		{
			k = "rr",
			id = _selfId,
			nm = SelfName,
			rr = type,
			am = mid
		});
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			foreach (ChatPeer item in targets)
			{
				try
				{
					if (item.LanOnline && Push(item, wire))
					{
						continue;
					}
				}
				catch
				{
				}
				try
				{
					if (RelayEnabled)
					{
						RelayAck(item.Id, wire);
					}
				}
				catch
				{
				}
			}
		});
	}

	private bool RelayAck(string to, byte[] wirePlain)
	{
		using JsonDocument d = RelayCall(new
		{
			action = "ack",
			serial = _serial,
			fingerprint = _relayFp,
			id = _selfId,
			to = to,
			data = Convert.ToBase64String(Seal(wirePlain))
		});
		return Ok(d);
	}

	private void OnAckFrame(Wire w)
	{
		if (w.rr.Length != 0 && w.am.Length != 0)
		{
			string text = Device(w.id)?.Person ?? w.id;
			if (!(text == _selfId))
			{
				UpdateAck(text, (!(w.rr == "r")) ? 1 : 2, w.am);
			}
		}
	}

	private void UpdateAck(string conv, int level, string mid)
	{
		bool flag = false;
		lock (_lock)
		{
			List<ChatMessage> list = DataSafety.LoadJson<List<ChatMessage>>(HistPath(conv)) ?? new List<ChatMessage>();
			if (level >= 2)
			{
				DateTime dateTime = list.FirstOrDefault((ChatMessage x) => x.Id == mid)?.AtUtc ?? DateTime.MaxValue;
				foreach (ChatMessage item in list)
				{
					if (item.Mine && item.Ack < 2 && item.AtUtc <= dateTime)
					{
						item.Ack = 2;
						flag = true;
					}
				}
			}
			else
			{
				ChatMessage chatMessage = list.FirstOrDefault((ChatMessage x) => x.Id == mid && x.Mine);
				if (chatMessage != null && chatMessage.Ack < 1)
				{
					chatMessage.Ack = 1;
					flag = true;
				}
			}
			if (flag)
			{
				try
				{
					DataSafety.SaveJson(HistPath(conv), list);
				}
				catch
				{
				}
			}
		}
		if (flag)
		{
			try
			{
				AckChanged?.Invoke(conv);
			}
			catch
			{
			}
		}
	}

	public bool MarkDone(string conv, string mid, bool done)
	{
		if (conv.Length == 0 || mid.Length == 0)
		{
			return false;
		}
		if (!ApplyDone(conv, mid, done, SelfName, DateTime.UtcNow))
		{
			return false;
		}
		DoneSend(conv, mid, done);
		return true;
	}

	private void DoneSend(string conv, string mid, bool done)
	{
		bool room = conv == "*";
		List<ChatPeer> targets;
		lock (_lock)
		{
			targets = _peers.Values.Where((ChatPeer p) => (!room) ? (p.Person == conv) : (p.Id != _selfId)).ToList();
		}
		if (targets.Count == 0)
		{
			return;
		}
		byte[] wire = JsonSerializer.SerializeToUtf8Bytes(new Wire
		{
			k = "dn",
			id = _selfId,
			nm = SelfName,
			am = mid,
			dn = (done ? "1" : "0"),
			rm = room
		});
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			foreach (ChatPeer item in targets)
			{
				try
				{
					if (item.LanOnline && Push(item, wire))
					{
						continue;
					}
				}
				catch
				{
				}
				try
				{
					if (RelayEnabled)
					{
						RelayAck(item.Id, wire);
					}
				}
				catch
				{
				}
			}
		});
	}

	private void OnDoneFrame(Wire w)
	{
		if (w.am.Length != 0 && w.dn.Length != 0)
		{
			string text = Device(w.id)?.Person ?? w.id;
			if (!(text == _selfId))
			{
				ApplyDone(w.rm ? "*" : text, w.am, w.dn == "1", (w.nm.Length > 0) ? w.nm : text, DateTime.UtcNow);
			}
		}
	}

	private bool ApplyDone(string conv, string mid, bool done, string by, DateTime atUtc)
	{
		bool flag = false;
		lock (_lock)
		{
			List<ChatMessage> list = DataSafety.LoadJson<List<ChatMessage>>(HistPath(conv)) ?? new List<ChatMessage>();
			foreach (ChatMessage item in list.Where((ChatMessage x) => x.Id == mid))
			{
				if (done != item.DoneAtUtc.HasValue)
				{
					item.DoneAtUtc = (done ? new DateTime?(atUtc) : ((DateTime?)null));
					item.DoneBy = (done ? by : "");
					flag = true;
				}
			}
			if (flag)
			{
				try
				{
					DataSafety.SaveJson(HistPath(conv), list);
				}
				catch
				{
					flag = false;
				}
			}
		}
		if (flag)
		{
			try
			{
				DoneChanged?.Invoke(conv, mid);
			}
			catch
			{
			}
		}
		return flag;
	}

	private byte[] TextFrame(ChatPeer p, string text, string mid, bool room, MsgExtras? x, string conv, out bool e2e)
	{
		bool flag = x?.Any ?? false;
		string tx = (flag ? PlainForm(text, x.ReplyName, x.ReplyText, x.ForwardFrom, x.LinkPath) : text);
		string text2 = ((p.PubKey.Length > 0) ? SealInner(p.Id, p.PubKey, mid, new Inner
		{
			tx = tx,
			tb = (flag ? text : ""),
			rm = room,
			cv = conv,
			rt = (flag ? x.ReplyTo : ""),
			rq = (flag ? x.ReplyText : ""),
			rn = (flag ? x.ReplyName : ""),
			fo = (flag ? x.ForwardFrom : ""),
			lp = (flag ? x.LinkPath : ""),
			ln = (flag ? x.LinkName : "")
		}) : null);
		if (text2 != null)
		{
			e2e = true;
			return JsonSerializer.SerializeToUtf8Bytes(new Wire
			{
				k = "m",
				id = _selfId,
				nm = SelfName,
				mid = mid,
				to = p.Id,
				pk = _pubKey,
				rm = room,
				e = text2
			});
		}
		e2e = false;
		return JsonSerializer.SerializeToUtf8Bytes(new Wire
		{
			k = (room ? "b" : "m"),
			id = _selfId,
			nm = SelfName,
			tx = tx,
			mid = mid,
			pk = _pubKey
		});
	}

	private byte[] FileHead(ChatPeer? p, string name, long size, string mid, bool room, byte[]? ck, string forwardFrom = "")
	{
		string text = ((p != null && ck != null && p.PubKey.Length > 0) ? SealInner(p.Id, p.PubKey, mid, new Inner
		{
			fn = name,
			sz = size,
			ck = Convert.ToBase64String(ck),
			rm = room,
			fo = forwardFrom
		}) : null);
		if (text != null)
		{
			return JsonSerializer.SerializeToUtf8Bytes(new Wire
			{
				k = "f",
				id = _selfId,
				nm = SelfName,
				mid = mid,
				to = p.Id,
				pk = _pubKey,
				rm = room,
				e = text
			});
		}
		return JsonSerializer.SerializeToUtf8Bytes(new Wire
		{
			k = "f",
			id = _selfId,
			nm = SelfName,
			fn = name,
			sz = size,
			rm = room,
			mid = mid,
			pk = _pubKey
		});
	}

	public void Send(string conv, string text)
	{
		Send(conv, text, null);
	}

	public void Send(string conv, string text, MsgExtras? extras)
	{
		if (conv == "*" && !CanPostRoom)
		{
			return;
		}
		string mid = Guid.NewGuid().ToString("N");
		List<ChatPeer> targets = AllTargets(conv);
		MsgExtras x = extras ?? new MsgExtras();
		Deliver(new ChatMessage
		{
			Conv = conv,
			FromId = _selfId,
			FromName = SelfName,
			Text = text,
			AtUtc = DateTime.UtcNow,
			Mine = true,
			Id = mid,
			ReplyTo = x.ReplyTo,
			ReplyText = x.ReplyText,
			ReplyName = x.ReplyName,
			ForwardFrom = x.ForwardFrom,
			LinkPath = x.LinkPath,
			LinkName = x.LinkName,
			E2E = (targets.Count > 0 && targets.All((ChatPeer t) => t.E2E))
		});
		if (conv != "*" && targets.Count == 0)
		{
			Enqueue(conv, text, room: false, x, conv);
			return;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			foreach (ChatPeer item in targets)
			{
				SendTo(item, text, mid, conv == "*", x, conv);
			}
		});
	}

	private void ServeHistory(ChatPeer dev, int perConv = 300)
	{
		HashSet<string> hashSet = LoadServed();
		if (hashSet.Contains(dev.Id) || dev.PubKey.Length == 0)
		{
			return;
		}
		try
		{
			foreach (string item in Directory.GetFiles(_historyDir, "c_*.json").OrderByDescending(File.GetLastWriteTimeUtc))
			{
				string conv = Path.GetFileNameWithoutExtension(item).Substring(2);
				List<ChatMessage> list = (DataSafety.LoadJson<List<ChatMessage>>(item) ?? new List<ChatMessage>()).Where((ChatMessage m) => !m.Sys).TakeLast(perConv).ToList();
				for (int num = 0; num < list.Count; num += 40)
				{
					List<Past> value = (from m in list.Skip(num).Take(40)
						select new Past
						{
							id = m.Id,
							cv = conv,
							fi = m.FromId,
							fn = m.FromName,
							tx = m.Text,
							at = m.AtUtc,
							me = m.Mine,
							fl = m.FileName,
							rt = m.ReplyTo,
							rq = m.ReplyText,
							rn = m.ReplyName,
							fo = m.ForwardFrom,
							lp = m.LinkPath,
							ln = m.LinkName
						}).ToList();
					string mid = Guid.NewGuid().ToString("N");
					string text = SealInner(dev.Id, dev.PubKey, mid, new Inner
					{
						hs = JsonSerializer.Serialize(value),
						cv = conv
					});
					if (text == null)
					{
						return;
					}
					byte[] headPlain = JsonSerializer.SerializeToUtf8Bytes(new Wire
					{
						k = "m",
						id = _selfId,
						nm = SelfName,
						mid = mid,
						to = dev.Id,
						pk = _pubKey,
						e = text
					});
					if ((!dev.LanOnline || !Push(dev, headPlain)) && (!RelayEnabled || !RelaySend(dev.Id, headPlain)))
					{
						return;
					}
				}
			}
			hashSet.Add(dev.Id);
			SaveServed(hashSet);
		}
		catch
		{
		}
	}

	private HashSet<string> LoadServed()
	{
		try
		{
			return new HashSet<string>(DataSafety.LoadJson<List<string>>(ServedPath) ?? new List<string>());
		}
		catch
		{
			return new HashSet<string>();
		}
	}

	private void SaveServed(HashSet<string> s)
	{
		try
		{
			DataSafety.SaveJson(ServedPath, s.ToList());
		}
		catch
		{
		}
	}

	private void ServeNewOwnDevices()
	{
		List<ChatPeer> list;
		lock (_lock)
		{
			list = _peers.Values.Where((ChatPeer p) => p.OwnerId == _selfId && p.PubKey.Length > 0).ToList();
		}
		if (list.Count == 0)
		{
			return;
		}
		HashSet<string> served = LoadServed();
		foreach (ChatPeer d in list.Where((ChatPeer chatPeer) => !served.Contains(chatPeer.Id)))
		{
			ThreadPool.QueueUserWorkItem((object? _) =>
			{
				ServeHistory(d);
			});
		}
	}

	public void SendTask(string peerId, string taskId, string taskJson, string localText, string remoteText)
	{
		if (peerId == _selfId)
		{
			return;
		}
		List<ChatPeer> targets = AllTargets(peerId);
		if (targets.Count == 0)
		{
			EnqueueTask(peerId, taskId, taskJson, remoteText);
			return;
		}
		string mid = Guid.NewGuid().ToString("N");
		Deliver(new ChatMessage
		{
			Conv = peerId,
			FromId = _selfId,
			FromName = SelfName,
			Text = localText,
			AtUtc = DateTime.UtcNow,
			Mine = true,
			Id = mid,
			E2E = targets.All((ChatPeer t) => t.E2E),
			TaskId = taskId
		});
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			foreach (ChatPeer item in targets)
			{
				try
				{
					byte[] array = TaskFrame(item, taskId, taskJson, remoteText, mid);
					if (array == null || ((!item.LanOnline || !Push(item, array)) && (!RelayEnabled || !RelaySend(item.Id, array))))
					{
						EnqueueTask(item.Id, taskId, taskJson, remoteText);
					}
				}
				catch
				{
					EnqueueTask(item.Id, taskId, taskJson, remoteText);
				}
			}
		});
	}

	public bool SendSync(string conv, string text, MsgExtras? extras = null)
	{
		string text2 = Guid.NewGuid().ToString("N");
		List<ChatPeer> list = AllTargets(conv);
		MsgExtras msgExtras = extras ?? new MsgExtras();
		Deliver(new ChatMessage
		{
			Conv = conv,
			FromId = _selfId,
			FromName = SelfName,
			Text = text,
			AtUtc = DateTime.UtcNow,
			Mine = true,
			Id = text2,
			ReplyTo = msgExtras.ReplyTo,
			ReplyText = msgExtras.ReplyText,
			ReplyName = msgExtras.ReplyName,
			ForwardFrom = msgExtras.ForwardFrom,
			LinkPath = msgExtras.LinkPath,
			LinkName = msgExtras.LinkName,
			E2E = (list.Count > 0 && list.All((ChatPeer t) => t.E2E))
		});
		if (list.Count == 0)
		{
			Enqueue(conv, text, conv == "*", msgExtras, conv);
			return false;
		}
		int num = 0;
		foreach (ChatPeer item in list)
		{
			try
			{
				byte[] headPlain = TextFrame(item, text, text2, conv == "*", msgExtras, conv, out var _);
				if (item.LanOnline && Push(item, headPlain))
				{
					num++;
				}
				else if (RelayEnabled && RelaySend(item.Id, headPlain))
				{
					num++;
				}
				else
				{
					Enqueue(item.Id, text, conv == "*", msgExtras, conv);
				}
			}
			catch
			{
				Enqueue(item.Id, text, conv == "*", msgExtras, conv);
			}
		}
		return num > 0;
	}

	private byte[]? TaskFrame(ChatPeer p, string taskId, string taskJson, string text, string mid)
	{
		if (p.PubKey.Length == 0)
		{
			return null;
		}
		string text2 = SealInner(p.Id, p.PubKey, mid, new Inner
		{
			tx = text,
			tid = taskId,
			tk = taskJson
		});
		if (text2 == null)
		{
			return null;
		}
		return JsonSerializer.SerializeToUtf8Bytes(new Wire
		{
			k = "t",
			id = _selfId,
			nm = SelfName,
			mid = mid,
			to = p.Id,
			pk = _pubKey,
			e = text2
		});
	}

	private void SendTo(ChatPeer p, string text, string mid, bool room, MsgExtras? x, string conv)
	{
		try
		{
			byte[] headPlain = TextFrame(p, text, mid, room, x, conv, out var _);
			if ((!p.LanOnline || !Push(p, headPlain)) && (!RelayEnabled || !RelaySend(p.Id, headPlain)))
			{
				Enqueue(p.Id, text, room, x, conv);
			}
		}
		catch
		{
			Enqueue(p.Id, text, room, x, conv);
		}
	}

	public void SendFile(string peerId, string path, string forwardFrom = "")
	{
		string mid = Guid.NewGuid().ToString("N");
		List<ChatPeer> list = AllTargets(peerId);
		Deliver(new ChatMessage
		{
			Conv = peerId,
			FromId = _selfId,
			FromName = SelfName,
			FileName = Path.GetFileName(path),
			FilePath = path,
			ForwardFrom = forwardFrom,
			AtUtc = DateTime.UtcNow,
			Mine = true,
			Id = mid,
			E2E = (list.Count > 0 && list.All((ChatPeer t) => t.E2E))
		});
		Thread thread = new Thread(() =>
		{
			PushFile(peerId, path, mid, forwardFrom);
		});
		thread.IsBackground = true;
		thread.Start();
	}

	public bool SendFileSync(string peerId, string path)
	{
		string text = Guid.NewGuid().ToString("N");
		List<ChatPeer> list = AllTargets(peerId);
		Deliver(new ChatMessage
		{
			Conv = peerId,
			FromId = _selfId,
			FromName = SelfName,
			FileName = Path.GetFileName(path),
			FilePath = path,
			AtUtc = DateTime.UtcNow,
			Mine = true,
			Id = text,
			E2E = (list.Count > 0 && list.All((ChatPeer t) => t.E2E))
		});
		return PushFile(peerId, path, text) > 0;
	}

	private int PushFile(string peerId, string path, string mid, string forwardFrom = "")
	{
		int num = 0;
		bool flag = false;
		byte[] bytes = RandomNumberGenerator.GetBytes(32);
		HashSet<string> hashSet = new HashSet<string>();
		foreach (ChatPeer item in AllTargets(peerId))
		{
			if (!item.LanOnline)
			{
				flag |= RelayEnabled;
				continue;
			}
			try
			{
				long length = new FileInfo(path).Length;
				byte[] array = (item.E2E ? bytes : null);
				using TcpClient tcpClient = new TcpClient();
				if (!tcpClient.ConnectAsync(item.Address, item.TcpPort).Wait(3000))
				{
					flag = true;
					continue;
				}
				using NetworkStream networkStream = tcpClient.GetStream();
				WriteChunk(networkStream, Seal(FileHead(item, Path.GetFileName(path), length, mid, peerId == "*", array, forwardFrom)));
				using FileStream fileStream = File.OpenRead(path);
				byte[] array2 = new byte[262144];
				int length2;
				while ((length2 = fileStream.Read(array2, 0, array2.Length)) > 0)
				{
					WriteChunk(networkStream, SealWith(array ?? _key, array2.AsSpan(0, length2)));
				}
				networkStream.Flush();
				num++;
				hashSet.Add(item.Id);
			}
			catch
			{
				flag = true;
			}
		}
		if ((RelayEnabled & flag) && RelayFile(peerId, path, mid, bytes, hashSet, forwardFrom))
		{
			num++;
		}
		return num;
	}

	private List<ChatPeer> AllTargets(string conv)
	{
		lock (_lock)
		{
			List<ChatPeer> list = ((conv == "*") ? _peers.Values.ToList() : _peers.Values.Where((ChatPeer p) => p.Person == conv).ToList());
			foreach (ChatPeer mine in _peers.Values.Where((ChatPeer p) => p.OwnerId == _selfId))
			{
				if (!list.Any((ChatPeer x) => x.Id == mine.Id))
				{
					list.Add(mine);
				}
			}
			return list;
		}
	}

	private void RelayTick()
	{
		if (!_running || _relayUrl == null || Interlocked.Exchange(ref _relayBusy, 1) == 1)
		{
			return;
		}
		try
		{
			DateTime utcNow = DateTime.UtcNow;
			int num;
			if (_noPeek)
			{
				num = (RelayFast ? 5 : 15);
			}
			else
			{
				num = (RelayFast ? 10 : 20);
			}
			if ((utcNow - _relayLast).TotalSeconds < (double)num - 0.5)
			{
				if (_noPeek || (utcNow - _peekLast).TotalSeconds < (double)(RelayFast ? 2 : 4) - 0.25)
				{
					return;
				}
				_peekLast = utcNow;
				using JsonDocument jsonDocument = RelayCall(new
				{
					action = "peek",
					serial = _serial,
					fingerprint = _relayFp,
					id = _selfId,
					cursor = _relayCursor
				});
				if (jsonDocument == null)
				{
					return;
				}
				JsonElement rootElement = jsonDocument.RootElement;
				if (!Ok(jsonDocument))
				{
					if (Str(rootElement, "error").StartsWith("Unknown action", StringComparison.OrdinalIgnoreCase))
					{
						_noPeek = true;
					}
					return;
				}
				NoteCnTop(rootElement, "cn");
				if (!rootElement.TryGetProperty("chat", out var value) || value.ValueKind != JsonValueKind.Number || value.GetInt64() <= 0)
				{
					return;
				}
			}
			_relayLast = DateTime.UtcNow;
			_peekLast = _relayLast;
			RelaySync();
		}
		catch
		{
		}
		finally
		{
			Interlocked.Exchange(ref _relayBusy, 0);
		}
	}

	private void NoteCnTop(JsonElement root, string name)
	{
		if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return;
		}
		long @int = value.GetInt64();
		if (@int <= 0 || @int <= Interlocked.Read(in _cnTop))
		{
			return;
		}
		Interlocked.Exchange(ref _cnTop, @int);
		try
		{
			CustNotesTop?.Invoke(@int);
		}
		catch
		{
		}
	}

	private JsonDocument? RelayCall(object body)
	{
		try
		{
			using StringContent content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
			using HttpResponseMessage httpResponseMessage = Http.PostAsync(_relayUrl, content).GetAwaiter().GetResult();
			return JsonDocument.Parse(httpResponseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult());
		}
		catch
		{
			return null;
		}
	}

	private static bool Ok(JsonDocument? d)
	{
		if (d != null && d.RootElement.TryGetProperty("ok", out var value))
		{
			return value.GetBoolean();
		}
		return false;
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private void RelaySync()
	{
		using JsonDocument jsonDocument = RelayCall(new
		{
			action = "sync",
			serial = _serial,
			fingerprint = _relayFp,
			id = _selfId,
			nm = SelfName,
			ah = _avatarHash,
			pk = _pubKey,
			cursor = _relayCursor
		});
		if (!Ok(jsonDocument))
		{
			return;
		}
		JsonElement rootElement = jsonDocument.RootElement;
		bool flag = false;
		List<(string, string)> list = new List<(string, string)>();
		List<(string, string, string)> list2 = new List<(string, string, string)>();
		if (rootElement.TryGetProperty("members", out var value))
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				string text = Str(item, "id");
				if (text.Length == 0 || text == _selfId)
				{
					continue;
				}
				string text2 = Str(item, "nm");
				string text3 = Str(item, "ah");
				string text4 = Str(item, "pk");
				string text5 = Str(item, "owner");
				int val = (item.TryGetProperty("ago", out var value2) ? value2.GetInt32() : 999999);
				lock (_lock)
				{
					if (!_peers.TryGetValue(text, out ChatPeer value3))
					{
						Dictionary<string, ChatPeer> peers = _peers;
						ChatPeer chatPeer = new ChatPeer
						{
							Id = text
						};
						value3 = chatPeer;
						peers[text] = chatPeer;
						flag = true;
						_rosterDirty = true;
					}
					if (text5.Length > 0 && value3.OwnerId != text5)
					{
						value3.OwnerId = text5;
						flag = true;
						_rosterDirty = true;
					}
					DateTime dateTime = DateTime.UtcNow.AddSeconds(-Math.Max(0, val));
					bool online = value3.Online;
					value3.RemoteSeenUtc = dateTime;
					if (dateTime > value3.SeenAnyUtc)
					{
						value3.SeenAnyUtc = dateTime;
						_rosterDirty = true;
					}
					if (!value3.LanOnline && text2.Length > 0 && value3.Name != text2)
					{
						value3.Name = text2;
						flag = true;
						_rosterDirty = true;
					}
					if (!value3.LanOnline && text3.Length > 0 && value3.AvatarHash != text3)
					{
						value3.AvatarHash = text3;
						flag = true;
						_rosterDirty = true;
					}
					if (value3.Online != online)
					{
						flag = true;
					}
					if (text3.Length > 0 && !File.Exists(AvFile(text, text3)))
					{
						list.Add((text, text3));
					}
				}
				if (text4.Length > 0)
				{
					list2.Add((text, text2, text4));
				}
			}
		}
		foreach (var (id, nm, pk) in list2)
		{
			NotePeer(id, nm, pk, touch: false);
		}
		if (rootElement.TryGetProperty("gone", out var value4) && value4.ValueKind == JsonValueKind.Array)
		{
			lock (_lock)
			{
				foreach (JsonElement item2 in value4.EnumerateArray())
				{
					if (item2.ValueKind == JsonValueKind.String)
					{
						string text6 = item2.GetString();
						if (text6 != null && text6.Length > 0 && text6 != _selfId && _peers.Remove(text6))
						{
							flag = true;
							_rosterDirty = true;
						}
					}
				}
			}
		}
		NoteCnTop(rootElement, "cn_top");
		ServeNewOwnDevices();
		if (rootElement.TryGetProperty("shop", out var value5) && value5.ValueKind == JsonValueKind.Object)
		{
			ApplyShop(ParseShop(value5), authoritative: true);
		}
		if (rootElement.TryGetProperty("frames", out var value6))
		{
			foreach (JsonElement item3 in value6.EnumerateArray())
			{
				string text7 = Str(item3, "kind");
				string fromId = Str(item3, "from");
				string text8 = Str(item3, "target");
				long fid = (item3.TryGetProperty("id", out var value7) ? value7.GetInt64() : 0);
				string text9 = Str(item3, "data");
				switch (text7)
				{
				case "m":
				{
					byte[] array2;
					try
					{
						array2 = Open(Convert.FromBase64String(text9));
					}
					catch
					{
						array2 = null;
					}
					if (array2 == null)
					{
						break;
					}
					Wire wire2 = JsonSerializer.Deserialize<Wire>(array2);
					if (wire2 != null)
					{
						if (wire2.k == "t")
						{
							OnTaskFrame(wire2);
						}
						else if (wire2.k == "rr")
						{
							OnAckFrame(wire2);
						}
						else if (wire2.k == "dn")
						{
							OnDoneFrame(wire2);
						}
						else
						{
							OnTextFrame(wire2, text8);
						}
					}
					break;
				}
				case "r":
				{
					byte[] array;
					try
					{
						array = Open(Convert.FromBase64String(text9));
					}
					catch
					{
						array = null;
					}
					if (array == null)
					{
						break;
					}
					Wire wire = JsonSerializer.Deserialize<Wire>(array);
					if (wire != null)
					{
						if (wire.k == "dn")
						{
							OnDoneFrame(wire);
						}
						else
						{
							OnAckFrame(wire);
						}
					}
					break;
				}
				case "f":
					RelayDownload(fid, fromId, Str(item3, "nm"), Str(item3, "fname"), text8 == "*", text9);
					break;
				}
			}
		}
		if (rootElement.TryGetProperty("cursor", out var value8))
		{
			_relayCursor = Math.Max(_relayCursor, value8.GetInt64());
			try
			{
				File.WriteAllText(Path.Combine(_historyDir, "relay_cursor.txt"), _relayCursor.ToString());
			}
			catch
			{
			}
		}
		if (rootElement.TryGetProperty("need_avatar", out var value9) && value9.GetBoolean() && _avatar != null)
		{
			using (RelayCall(new
			{
				action = "avatar_up",
				serial = _serial,
				fingerprint = _relayFp,
				id = _selfId,
				hash = _avatarHash,
				data = Convert.ToBase64String(Seal(_avatar))
			}))
			{
			}
		}
		foreach (var (text10, text11) in list)
		{
			using JsonDocument jsonDocument2 = RelayCall(new
			{
				action = "avatar_get",
				serial = _serial,
				fingerprint = _relayFp,
				id = _selfId,
				peer_id = text10
			});
			if (!Ok(jsonDocument2))
			{
				continue;
			}
			try
			{
				byte[] array3 = Open(Convert.FromBase64String(jsonDocument2.RootElement.GetProperty("data").GetString() ?? ""));
				if (array3 != null && Convert.ToHexString(SHA256.HashData(array3)).Substring(0, 8) == text11)
				{
					File.WriteAllBytes(AvFile(text10, text11), array3);
					flag = true;
				}
			}
			catch
			{
			}
		}
		List<ChatPeer> list3;
		lock (_lock)
		{
			list3 = _peers.Values.Where((ChatPeer p) => !p.LanOnline && File.Exists(QueuePath(p.Id))).ToList();
		}
		foreach (ChatPeer item4 in list3)
		{
			FlushQueue(item4.Id);
		}
		if (!flag)
		{
			return;
		}
		try
		{
			PeersChanged?.Invoke();
		}
		catch
		{
		}
	}

	private bool RelaySend(string to, byte[] headPlain)
	{
		using JsonDocument d = RelayCall(new
		{
			action = "send",
			serial = _serial,
			fingerprint = _relayFp,
			id = _selfId,
			nm = SelfName,
			to = to,
			data = Convert.ToBase64String(Seal(headPlain))
		});
		return Ok(d);
	}

	private bool RelayFile(string to, string path, string mid, byte[] ck, HashSet<string> alreadyLan, string forwardFrom = "")
	{
		string text = null;
		try
		{
			long length = new FileInfo(path).Length;
			if (length > 209715200)
			{
				return false;
			}
			List<ChatPeer> list = (from p in AllTargets(to)
				where !alreadyLan.Contains(p.Id)
				select p).ToList();
			if (list.Count == 0)
			{
				return false;
			}
			bool flag = list.Any((ChatPeer p) => p.E2E);
			if (flag)
			{
				list = list.Where((ChatPeer p) => p.E2E).ToList();
			}
			string to2 = ((to == "*") ? "*" : to);
			text = TempFiles.Work("fix_", ".bin");
			using (FileStream fileStream = File.OpenRead(path))
			{
				using FileStream s = File.Create(text);
				if (!flag)
				{
					WriteChunk(s, Seal(FileHead(null, Path.GetFileName(path), length, mid, to == "*", null)));
				}
				byte[] array = new byte[262144];
				int length2;
				while ((length2 = fileStream.Read(array, 0, array.Length)) > 0)
				{
					WriteChunk(s, SealWith(flag ? ck : _key, array.AsSpan(0, length2)));
				}
			}
			long length3 = new FileInfo(text).Length;
			string fname = (flag ? "file" : ("file" + Path.GetExtension(path)));
			using JsonDocument jsonDocument = RelayCall(new
			{
				action = "file_begin",
				serial = _serial,
				fingerprint = _relayFp,
				id = _selfId,
				fname = fname,
				fsize = length,
				upload_bytes = length3
			});
			if (!Ok(jsonDocument))
			{
				return false;
			}
			string text2 = jsonDocument.RootElement.GetProperty("upload_id").GetString() ?? "";
			string text3 = jsonDocument.RootElement.GetProperty("put_url").GetString() ?? "";
			if (text2.Length == 0 || text3.Length == 0)
			{
				return false;
			}
			bool num = jsonDocument.RootElement.TryGetProperty("multipart", out var value) && value.ValueKind == JsonValueKind.True;
			long partSize = (jsonDocument.RootElement.TryGetProperty("part_size", out var value2) ? value2.GetInt64() : 20971520);
			if (num)
			{
				if (!UploadInParts(text2, text, length3, partSize, mid))
				{
					using (RelayCall(new
					{
						action = "mp_abort",
						serial = _serial,
						fingerprint = _relayFp,
						id = _selfId,
						upload_id = text2
					}))
					{
						return false;
					}
				}
			}
			else
			{
				using FileStream fileStream2 = File.OpenRead(text);
				using StreamContent streamContent = new StreamContent(fileStream2);
				streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
				streamContent.Headers.ContentLength = fileStream2.Length;
				using HttpResponseMessage httpResponseMessage = Http.PutAsync(text3, streamContent).GetAwaiter().GetResult();
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					return false;
				}
				Progress(mid, 1.0);
			}
			if (flag)
			{
				Dictionary<string, string> dictionary = new Dictionary<string, string>();
				foreach (ChatPeer item in list)
				{
					dictionary[item.Id] = Convert.ToBase64String(Seal(FileHead(item, Path.GetFileName(path), length, mid, to == "*", ck, forwardFrom)));
				}
				using JsonDocument d = RelayCall(new
				{
					action = "file_done",
					serial = _serial,
					fingerprint = _relayFp,
					id = _selfId,
					nm = SelfName,
					upload_id = text2,
					to = string.Join(",", dictionary.Keys),
					heads = dictionary,
					fname = fname,
					fsize = length
				});
				return Ok(d);
			}
			using JsonDocument d2 = RelayCall(new
			{
				action = "file_done",
				serial = _serial,
				fingerprint = _relayFp,
				id = _selfId,
				nm = SelfName,
				upload_id = text2,
				to = to2,
				fname = fname,
				fsize = length
			});
			return Ok(d2);
		}
		catch
		{
			return false;
		}
		finally
		{
			if (text != null)
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
		}
	}

	private void Progress(string mid, double done)
	{
		try
		{
			FileProgress?.Invoke(mid, Math.Clamp(done, 0.0, 1.0));
		}
		catch
		{
		}
	}

	private bool UploadInParts(string uid, string sealedFile, long total, long partSize, string mid)
	{
		List<string> list = new List<string>();
		try
		{
			using FileStream fileStream = File.OpenRead(sealedFile);
			byte[] array = new byte[partSize];
			int num = 0;
			long num2 = 0L;
			while (num2 < total)
			{
				int num3 = (int)Math.Min(partSize, total - num2);
				int i;
				int num4;
				for (i = 0; i < num3; i += num4)
				{
					num4 = fileStream.Read(array, i, num3 - i);
					if (num4 <= 0)
					{
						break;
					}
				}
				if (i <= 0)
				{
					break;
				}
				num++;
				string text = null;
				for (int j = 1; j <= 3; j++)
				{
					if (text != null)
					{
						break;
					}
					if (!_running)
					{
						return false;
					}
					using JsonDocument jsonDocument = RelayCall(new
					{
						action = "mp_url",
						serial = _serial,
						fingerprint = _relayFp,
						id = _selfId,
						upload_id = uid,
						part = num,
						length = i
					});
					if (!Ok(jsonDocument))
					{
						Thread.Sleep(1500 * j);
						continue;
					}
					string text2 = jsonDocument.RootElement.GetProperty("url").GetString() ?? "";
					if (text2.Length == 0)
					{
						Thread.Sleep(1500 * j);
						continue;
					}
					try
					{
						using ByteArrayContent byteArrayContent = new ByteArrayContent(array, 0, i);
						byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
						byteArrayContent.Headers.ContentLength = i;
						using HttpResponseMessage httpResponseMessage = Http.PutAsync(text2, byteArrayContent).GetAwaiter().GetResult();
						if (httpResponseMessage.IsSuccessStatusCode)
						{
							text = httpResponseMessage.Headers.ETag?.Tag;
						}
					}
					catch
					{
					}
					if (text == null)
					{
						Thread.Sleep(1500 * j);
					}
				}
				if (text == null)
				{
					return false;
				}
				list.Add(text);
				num2 += i;
				Progress(mid, (double)num2 / (double)Math.Max(1L, total));
			}
			if (list.Count == 0)
			{
				return false;
			}
			using JsonDocument d = RelayCall(new
			{
				action = "mp_done",
				serial = _serial,
				fingerprint = _relayFp,
				id = _selfId,
				upload_id = uid,
				etags = list
			});
			return Ok(d);
		}
		catch
		{
			return false;
		}
	}

	private void RelayDownload(long fid, string fromId, string fromName, string fname, bool room, string headB64)
	{
		try
		{
			Wire wire = null;
			if (headB64.Length > 0)
			{
				byte[] array;
				try
				{
					array = Open(Convert.FromBase64String(headB64));
				}
				catch
				{
					array = null;
				}
				if (array == null)
				{
					return;
				}
				wire = JsonSerializer.Deserialize<Wire>(array);
				if (wire == null || wire.k != "f")
				{
					return;
				}
				if (wire.mid.Length > 0)
				{
					lock (_lock)
					{
						if (_seenIds.Contains(wire.mid))
						{
							return;
						}
					}
				}
			}
			using JsonDocument jsonDocument = RelayCall(new
			{
				action = "file_get",
				serial = _serial,
				fingerprint = _relayFp,
				id = _selfId,
				fid = fid
			});
			if (!Ok(jsonDocument))
			{
				return;
			}
			string text = jsonDocument.RootElement.GetProperty("url").GetString() ?? "";
			if (text.Length == 0)
			{
				return;
			}
			using HttpResponseMessage httpResponseMessage = Http.GetAsync(text, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				return;
			}
			using Stream s = httpResponseMessage.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
			if (wire == null)
			{
				byte[] array2 = ReadChunk(s);
				byte[] array3 = ((array2 == null) ? null : Open(array2));
				if (array3 == null)
				{
					return;
				}
				wire = JsonSerializer.Deserialize<Wire>(array3);
				if (wire == null || wire.k != "f")
				{
					return;
				}
				if (wire.mid.Length > 0)
				{
					lock (_lock)
					{
						if (_seenIds.Contains(wire.mid))
						{
							return;
						}
					}
				}
			}
			NotePer(wire);
			if (UnpackFileHead(wire, out string fn, out long sz, out bool room2, out byte[] ck, out string fwd))
			{
				string inboxDir = InboxDir;
				string s2;
				if (wire.nm.Length > 0)
				{
					s2 = wire.nm;
				}
				else
				{
					s2 = ((fromName.Length > 0) ? fromName : fromId);
				}
				string text2 = Path.Combine(inboxDir, Sanitize(s2));
				Directory.CreateDirectory(text2);
				string text3 = Unique(Path.Combine(text2, Sanitize(Path.GetFileName((fn.Length > 0) ? fn : fname))));
				if (ReceiveBody(s, text3, sz, ck ?? _key))
				{
					Deliver(new ChatMessage
					{
						Conv = ((room | room2) ? "*" : wire.id),
						FromId = wire.id,
						FromName = wire.nm,
						Id = wire.mid,
						ForwardFrom = fwd,
						FileName = Path.GetFileName(text3),
						FilePath = text3,
						AtUtc = DateTime.UtcNow,
						Mine = false,
						E2E = (ck != null)
					});
				}
			}
		}
		catch
		{
		}
	}

	private bool Push(ChatPeer p, byte[] headPlain)
	{
		try
		{
			using TcpClient tcpClient = new TcpClient();
			if (!tcpClient.ConnectAsync(p.Address, p.TcpPort).Wait(1500))
			{
				return false;
			}
			using NetworkStream networkStream = tcpClient.GetStream();
			WriteChunk(networkStream, Seal(headPlain));
			networkStream.Flush();
			return true;
		}
		catch
		{
			return false;
		}
	}

	private string QueuePath(string peerId)
	{
		return Path.Combine(_historyDir, "q_" + Sanitize(peerId) + ".json");
	}

	private void Enqueue(string peerId, string text, bool room, MsgExtras? x, string conv)
	{
		EnqueueItem(peerId, new Queued
		{
			Text = text,
			AtUtc = DateTime.UtcNow,
			Room = room,
			Conv = conv,
			ReplyTo = (x?.ReplyTo ?? ""),
			ReplyText = (x?.ReplyText ?? ""),
			ReplyName = (x?.ReplyName ?? ""),
			ForwardFrom = (x?.ForwardFrom ?? ""),
			LinkPath = (x?.LinkPath ?? ""),
			LinkName = (x?.LinkName ?? "")
		});
	}

	private void EnqueueTask(string peerId, string taskId, string taskJson, string text)
	{
		EnqueueItem(peerId, new Queued
		{
			Kind = "t",
			Text = text,
			TaskId = taskId,
			TaskJson = taskJson,
			AtUtc = DateTime.UtcNow
		});
	}

	private void EnqueueItem(string peerId, Queued item)
	{
		lock (_lock)
		{
			List<Queued> list = DataSafety.LoadJson<List<Queued>>(QueuePath(peerId)) ?? new List<Queued>();
			list.Add(item);
			if (list.Count > 200)
			{
				list.RemoveRange(0, list.Count - 200);
			}
			DataSafety.SaveJson(QueuePath(peerId), list);
		}
	}

	private void FlushQueue(string peerId)
	{
		if (!File.Exists(QueuePath(peerId)))
		{
			return;
		}
		List<Queued> list;
		lock (_lock)
		{
			list = DataSafety.LoadJson<List<Queued>>(QueuePath(peerId));
		}
		if (list == null || list.Count == 0)
		{
			return;
		}
		ChatPeer chatPeer = Peer(peerId);
		if (chatPeer == null)
		{
			return;
		}
		bool flag = true;
		foreach (Queued item in list)
		{
			string mid = Guid.NewGuid().ToString("N");
			byte[] array = ((item.Kind == "t") ? TaskFrame(chatPeer, item.TaskId, item.TaskJson, item.Text, mid) : TextFrame(chatPeer, item.Text, mid, item.Room, new MsgExtras
			{
				ReplyTo = item.ReplyTo,
				ReplyText = item.ReplyText,
				ReplyName = item.ReplyName,
				ForwardFrom = item.ForwardFrom,
				LinkPath = item.LinkPath,
				LinkName = item.LinkName
			}, (item.Conv.Length > 0) ? item.Conv : (item.Room ? "*" : peerId), out var _));
			bool flag2 = array != null && chatPeer.LanOnline && Push(chatPeer, array);
			if (!flag2 && array != null && RelayEnabled)
			{
				flag2 = RelaySend(chatPeer.Id, array);
			}
			if (!flag2)
			{
				flag = false;
				break;
			}
		}
		if (!flag)
		{
			return;
		}
		lock (_lock)
		{
			try
			{
				File.Delete(QueuePath(peerId));
			}
			catch
			{
			}
		}
	}

	private string HistPath(string conv)
	{
		return Path.Combine(_historyDir, "c_" + Sanitize(conv) + ".json");
	}

	public List<ChatMessage> History(string conv)
	{
		lock (_lock)
		{
			return DataSafety.LoadJson<List<ChatMessage>>(HistPath(conv)) ?? new List<ChatMessage>();
		}
	}

	public void RelocateFile(ChatMessage m, string newPath)
	{
		lock (_lock)
		{
			List<ChatMessage> list = DataSafety.LoadJson<List<ChatMessage>>(HistPath(m.Conv)) ?? new List<ChatMessage>();
			bool flag = false;
			foreach (ChatMessage item in list)
			{
				if ((m.Id.Length > 0 && item.Id == m.Id) || (m.Id.Length == 0 && item.FilePath == m.FilePath))
				{
					item.FilePath = newPath;
					item.FileName = Path.GetFileName(newPath);
					flag = true;
				}
			}
			if (flag)
			{
				DataSafety.SaveJson(HistPath(m.Conv), list);
			}
		}
		m.FilePath = newPath;
		m.FileName = Path.GetFileName(newPath);
	}

	public List<(string Conv, List<ChatMessage> Lines)> AllConversations()
	{
		List<(string, List<ChatMessage>)> list = new List<(string, List<ChatMessage>)>();
		lock (_lock)
		{
			try
			{
				string[] files = Directory.GetFiles(_historyDir, "c_*.json");
				for (int i = 0; i < files.Length; i++)
				{
					List<ChatMessage> list2 = DataSafety.LoadJson<List<ChatMessage>>(files[i]) ?? new List<ChatMessage>();
					if (list2.Count != 0)
					{
						list.Add((list2[0].Conv, list2));
					}
				}
			}
			catch
			{
			}
		}
		return list;
	}

	public int ImportHistory(IEnumerable<ChatMessage> lines)
	{
		int num = 0;
		List<string> list = new List<string>();
		lock (_lock)
		{
			foreach (IGrouping<string, ChatMessage> item in from m in lines
				where m.Id.Length > 0 && m.Conv.Length > 0
				group m by m.Conv)
			{
				List<ChatMessage> list2 = DataSafety.LoadJson<List<ChatMessage>>(HistPath(item.Key)) ?? new List<ChatMessage>();
				HashSet<string> hashSet = new HashSet<string>(from x in list2
					where x.Id.Length > 0
					select x.Id);
				int num2 = num;
				foreach (ChatMessage item2 in item)
				{
					_seenIds.Add(item2.Id);
					if (hashSet.Add(item2.Id))
					{
						list2.Add(item2);
						num++;
					}
				}
				if (num != num2)
				{
					list2 = list2.OrderBy((ChatMessage x) => x.AtUtc).ToList();
					if (list2.Count > 500)
					{
						list2.RemoveRange(0, list2.Count - 500);
					}
					DataSafety.SaveJson(HistPath(item.Key), list2);
					list.Add(item.Key);
				}
			}
			try
			{
				DataSafety.SaveJson(Path.Combine(_historyDir, "seen_ids.json"), _seenIds.ToList());
			}
			catch
			{
			}
		}
		if (list.Count > 0)
		{
			try
			{
				HistoryImported?.Invoke(list);
			}
			catch
			{
			}
		}
		return num;
	}

	private void SaveHistory(ChatMessage m)
	{
		lock (_lock)
		{
			List<ChatMessage> list = DataSafety.LoadJson<List<ChatMessage>>(HistPath(m.Conv)) ?? new List<ChatMessage>();
			list.Add(m);
			if (list.Count > 500)
			{
				list.RemoveRange(0, list.Count - 500);
			}
			DataSafety.SaveJson(HistPath(m.Conv), list);
		}
	}

	private static string Sanitize(string s)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			stringBuilder.Append((Array.IndexOf(invalidFileNameChars, c) >= 0 || c < ' ') ? '_' : c);
		}
		string text = stringBuilder.ToString().Trim().TrimStart('.');
		if (text.Length == 0)
		{
			return "file";
		}
		if (text.Length > 80)
		{
			string text2 = Path.GetExtension(text);
			if (text2.Length > 12)
			{
				text2 = "";
			}
			text = text.Substring(0, 80 - text2.Length) + text2;
		}
		return text;
	}

	private static string Unique(string path)
	{
		string directoryName = Path.GetDirectoryName(path);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
		string extension = Path.GetExtension(path);
		int num = 2;
		while (File.Exists(path) && num < 1000)
		{
			path = Path.Combine(directoryName, $"{fileNameWithoutExtension} ({num}){extension}");
			num++;
		}
		return path;
	}

	public void Dispose()
	{
		_running = false;
		try
		{
			_helloTimer?.Dispose();
		}
		catch
		{
		}
		try
		{
			_pruneTimer?.Dispose();
		}
		catch
		{
		}
		try
		{
			_relayTimer?.Dispose();
		}
		catch
		{
		}
		try
		{
			_udp?.Close();
		}
		catch
		{
		}
		try
		{
			_tcp?.Stop();
		}
		catch
		{
		}
		SaveRosterIfDirty();
		try
		{
			_identity.Dispose();
		}
		catch
		{
		}
	}
}
