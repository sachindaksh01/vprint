using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using SunderLicensing;

namespace SunderImpose;

public static class CloudBackup
{
	private sealed class PresetsBundle
	{
		public string Presets { get; set; } = "[]";

		public string Seen { get; set; } = "[]";
	}

	public sealed class Slot
	{
		public string Fingerprint { get; set; } = "";

		public string Kind { get; set; } = "";

		public string UpdatedAt { get; set; } = "";

		public bool ThisPc { get; set; }
	}

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(25L)
	};

	private static Timer? _debounce;

	private static int _dirty;

	private static volatile bool _hold;

	internal static readonly string[] LocalOnly = new string[6] { "RecentFiles", "ChatPinHash", "ChatLockKind", "TelemetrySalt", "SpecsHash", "SpecsSentUtc" };

	public static void Start()
	{
		PresetStore.Changed += () =>
		{
			MarkDirty(1);
		};
		AppSettingsStore.Changed += () =>
		{
			MarkDirty(2);
		};
	}

	private static void MarkDirty(int bit)
	{
		LicenseInfo license = App.License;
		if (license == null || !license.CanUse)
		{
			return;
		}
		Interlocked.Or(ref _dirty, bit);
		if (_debounce == null)
		{
			_debounce = new Timer((object? _) =>
			{
				try
				{
					PushDirty();
				}
				catch
				{
				}
			}, null, -1, -1);
		}
		_debounce.Change(TimeSpan.FromSeconds(20L), Timeout.InfiniteTimeSpan);
	}

	public static void Hold()
	{
		_hold = true;
	}

	public static void Release()
	{
		_hold = false;
		if (Volatile.Read(in _dirty) != 0)
		{
			try
			{
				_debounce?.Change(TimeSpan.FromSeconds(20L), Timeout.InfiniteTimeSpan);
			}
			catch
			{
			}
		}
	}

	private static void PushDirty()
	{
		if (!_hold)
		{
			int num = Interlocked.Exchange(ref _dirty, 0);
			if ((num & 1) != 0)
			{
				PushAsync("presets");
			}
			if ((num & 2) != 0)
			{
				PushAsync("settings");
			}
		}
	}

	public static async Task<string?> PushAsync(string kind)
	{
		try
		{
			LicenseInfo license = App.License;
			if (license == null || !license.CanUse)
			{
				return null;
			}
			string data = ((kind == "presets") ? JsonSerializer.Serialize(new PresetsBundle
			{
				Presets = SafeRead(PresetStore.FilePath, "[]"),
				Seen = SafeRead(PresetStore.SeenPath, "[]")
			}) : ForCloud(SafeRead(AppSettingsStore.FilePath, "{}")));
			JsonDocument jsonDocument = await CallAsync("backup.php", new
			{
				serial = license.Serial,
				fingerprint = MachineFingerprint.Get(),
				kind = kind,
				data = data
			});
			JsonElement value;
			return (jsonDocument != null && jsonDocument.RootElement.TryGetProperty("ok", out value) && value.GetBoolean()) ? jsonDocument.RootElement.GetProperty("at").GetString() : null;
		}
		catch
		{
			return null;
		}
	}

	public static async Task<List<Slot>> ListAsync()
	{
		List<Slot> list = new List<Slot>();
		try
		{
			LicenseInfo license = App.License;
			if (license == null || string.IsNullOrEmpty(license.Serial))
			{
				return list;
			}
			string myFp = MachineFingerprint.Get();
			JsonDocument jsonDocument = await CallAsync("restore.php", new
			{
				serial = license.Serial,
				fingerprint = myFp,
				action = "list"
			});
			if (jsonDocument == null || !jsonDocument.RootElement.TryGetProperty("ok", out var value) || !value.GetBoolean())
			{
				return list;
			}
			foreach (JsonElement item in jsonDocument.RootElement.GetProperty("slots").EnumerateArray())
			{
				list.Add(new Slot
				{
					Fingerprint = (item.GetProperty("fingerprint").GetString() ?? ""),
					Kind = (item.GetProperty("kind").GetString() ?? ""),
					UpdatedAt = (item.GetProperty("updated_at").GetString() ?? ""),
					ThisPc = string.Equals(item.GetProperty("fingerprint").GetString(), myFp, StringComparison.Ordinal)
				});
			}
		}
		catch
		{
		}
		return list;
	}

	public static async Task<bool> RestoreAsync(string fromFingerprint, string kind)
	{
		try
		{
			LicenseInfo license = App.License;
			if (license == null || string.IsNullOrEmpty(license.Serial))
			{
				return false;
			}
			JsonDocument jsonDocument = await CallAsync("restore.php", new
			{
				serial = license.Serial,
				fingerprint = MachineFingerprint.Get(),
				action = "get",
				from_fingerprint = fromFingerprint,
				kind = kind
			});
			if (jsonDocument == null || !jsonDocument.RootElement.TryGetProperty("ok", out var value) || !value.GetBoolean())
			{
				return false;
			}
			string text = jsonDocument.RootElement.GetProperty("data").GetString() ?? "";
			if (text.Length == 0)
			{
				return false;
			}
			if (kind == "presets")
			{
				PresetsBundle presetsBundle = JsonSerializer.Deserialize<PresetsBundle>(text);
				if (presetsBundle == null)
				{
					return false;
				}
				DataSafety.SaveText(PresetStore.FilePath, presetsBundle.Presets);
				DataSafety.SaveText(PresetStore.SeenPath, presetsBundle.Seen);
				try
				{
					ContextMenuService.Sync(PresetStore.MergeFactory());
				}
				catch
				{
				}
			}
			else
			{
				DataSafety.SaveText(AppSettingsStore.FilePath, MergeRestore(text, SafeRead(AppSettingsStore.FilePath, "{}")));
			}
			Telemetry.Log("module", "cloud", "restore " + kind);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static Task<JsonDocument?> CallAsync(string endpoint, object payload)
	{
		return Task.Run(async () =>
		{
			_ = 1;
			try
			{
				using StringContent content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
				return JsonDocument.Parse(await (await Http.PostAsync("https://printji.in/impose/api/" + endpoint, content)).Content.ReadAsStringAsync());
			}
			catch
			{
				return (JsonDocument)null;
			}
		});
	}

	internal static string ForCloud(string json)
	{
		try
		{
			if (!(JsonNode.Parse(json) is JsonObject jsonObject))
			{
				return "{}";
			}
			string[] localOnly = LocalOnly;
			foreach (string propertyName in localOnly)
			{
				jsonObject.Remove(propertyName);
			}
			return jsonObject.ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true
			});
		}
		catch
		{
			return "{}";
		}
	}

	internal static string MergeRestore(string backup, string current)
	{
		try
		{
			if (!(JsonNode.Parse(backup) is JsonObject jsonObject))
			{
				return current;
			}
			JsonObject jsonObject2 = JsonNode.Parse(current) as JsonObject;
			string[] localOnly = LocalOnly;
			foreach (string propertyName in localOnly)
			{
				jsonObject.Remove(propertyName);
				if (jsonObject2 != null && jsonObject2.TryGetPropertyValue(propertyName, out JsonNode jsonNode) && jsonNode != null)
				{
					jsonObject[propertyName] = jsonNode.DeepClone();
				}
			}
			return jsonObject.ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true
			});
		}
		catch
		{
			return backup;
		}
	}

	private static string SafeRead(string path, string fallback)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllText(path) : fallback;
		}
		catch
		{
			return fallback;
		}
	}
}
