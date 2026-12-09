using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using SunderLicensing;

namespace SunderImpose.Estimate;

public static class EstimateStore
{
	public const int MaxQuotes = 500;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	private static DateTime _lastPush = DateTime.MinValue;

	private static bool _pushQueued;

	public static string Dir
	{
		get
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "estimate");
			Directory.CreateDirectory(text);
			return text;
		}
	}

	private static string RatesPath => Path.Combine(Dir, "rates.json");

	private static string QuotesPath => Path.Combine(Dir, "quotes.json");

	public static RateCard LoadRates()
	{
		RateCard rateCard = RateCard.Default();
		try
		{
			if (File.Exists(RatesPath))
			{
				rateCard = JsonSerializer.Deserialize<RateCard>(File.ReadAllText(RatesPath)) ?? RateCard.Default();
			}
		}
		catch
		{
		}
		RateCard rateCard2 = RateCard.Default();
		if (rateCard.Papers == null || rateCard.Papers.Count == 0)
		{
			rateCard.Papers = rateCard2.Papers;
		}
		if (rateCard.UvPerSheet == null || rateCard.UvPerSheet.Count == 0)
		{
			rateCard.UvPerSheet = rateCard2.UvPerSheet;
		}
		if (rateCard.LamPerSheet == null || rateCard.LamPerSheet.Count == 0)
		{
			rateCard.LamPerSheet = rateCard2.LamPerSheet;
		}
		if (rateCard.GumPerSheet == null || rateCard.GumPerSheet.Count == 0)
		{
			rateCard.GumPerSheet = rateCard2.GumPerSheet;
		}
		rateCard.SchemaVersion = 2;
		return rateCard;
	}

	public static void SaveRates(RateCard r)
	{
		try
		{
			File.WriteAllText(RatesPath, JsonSerializer.Serialize(r, Json));
		}
		catch
		{
		}
		CloudPushAsync();
	}

	public static List<Quote> LoadQuotes()
	{
		try
		{
			if (File.Exists(QuotesPath))
			{
				return JsonSerializer.Deserialize<List<Quote>>(File.ReadAllText(QuotesPath)) ?? new List<Quote>();
			}
		}
		catch
		{
		}
		return new List<Quote>();
	}

	public static void SaveQuote(Quote q)
	{
		List<Quote> list = LoadQuotes();
		list.RemoveAll((Quote x) => x.Id == q.Id);
		list.Insert(0, q);
		while (list.Count > 500)
		{
			list.RemoveAt(list.Count - 1);
		}
		try
		{
			File.WriteAllText(QuotesPath, JsonSerializer.Serialize(list, Json));
		}
		catch
		{
		}
		CloudPushAsync();
	}

	public static void DeleteQuote(string id)
	{
		List<Quote> list = LoadQuotes();
		list.RemoveAll((Quote x) => x.Id == id);
		try
		{
			File.WriteAllText(QuotesPath, JsonSerializer.Serialize(list, Json));
		}
		catch
		{
		}
		CloudPushAsync();
	}

	public static string NewQuoteId()
	{
		List<Quote> list = LoadQuotes();
		int num = ((list.Count != 0) ? list.Max((Quote q) =>
		{
			int num2 = q.Id.LastIndexOf('-');
			int result;
			return (num2 > 0 && int.TryParse(q.Id.Substring(num2 + 1), out result)) ? result : 0;
		}) : 0);
		return $"Q-{DateTime.Now:yyMMdd}-{num + 1}";
	}

	public static async Task CloudPushAsync()
	{
		_ = 1;
		try
		{
			if (_pushQueued)
			{
				return;
			}
			_pushQueued = true;
			await Task.Delay(TimeSpan.FromSeconds(8L));
			_pushQueued = false;
			_lastPush = DateTime.UtcNow;
			var (text, fingerprint) = LicenseIdentity();
			if (!string.IsNullOrEmpty(text))
			{
				string rates = (File.Exists(RatesPath) ? File.ReadAllText(RatesPath) : "{}");
				string quotes = (File.Exists(QuotesPath) ? File.ReadAllText(QuotesPath) : "[]");
				string content = JsonSerializer.Serialize(new
				{
					serial = text,
					fingerprint = fingerprint,
					rates = rates,
					quotes = quotes
				});
				using HttpClient http = new HttpClient
				{
					Timeout = TimeSpan.FromSeconds(30L)
				};
				await http.PostAsync("https://printji.in/impose/api".TrimEnd('/') + "/est_backup.php", new StringContent(content, Encoding.UTF8, "application/json"));
			}
		}
		catch
		{
		}
	}

	public static async Task<(bool Ok, string Message)> CloudRestoreAsync()
	{
		_ = 1;
		try
		{
			var (text, fingerprint) = LicenseIdentity();
			if (string.IsNullOrEmpty(text))
			{
				return (Ok: false, Message: "Activate the app first.");
			}
			string content = JsonSerializer.Serialize(new
			{
				serial = text,
				fingerprint = fingerprint
			});
			using HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(30L)
			};
			using JsonDocument jsonDocument = JsonDocument.Parse(await (await http.PostAsync("https://printji.in/impose/api".TrimEnd('/') + "/est_restore.php", new StringContent(content, Encoding.UTF8, "application/json"))).Content.ReadAsStringAsync());
			JsonElement rootElement = jsonDocument.RootElement;
			JsonElement value2;
			if (!rootElement.TryGetProperty("ok", out var value) || !value.GetBoolean())
			{
				return (Ok: false, Message: rootElement.TryGetProperty("error", out value2) ? (value2.GetString() ?? "No backup found.") : "No backup found.");
			}
			int value3 = 0;
			if (rootElement.TryGetProperty("rates", out var value4) && value4.ValueKind == JsonValueKind.String)
			{
				string text2 = value4.GetString();
				if (text2 != null && text2.Length > 2)
				{
					File.WriteAllText(RatesPath, text2);
				}
			}
			if (rootElement.TryGetProperty("quotes", out var value5) && value5.ValueKind == JsonValueKind.String)
			{
				string text3 = value5.GetString();
				if (text3 != null && text3.Length > 1)
				{
					File.WriteAllText(QuotesPath, text3);
					try
					{
						value3 = (JsonSerializer.Deserialize<List<Quote>>(text3) ?? new List<Quote>()).Count;
					}
					catch
					{
					}
				}
			}
			return (Ok: true, Message: $"Restored {value3} quotes + rate card from the cloud.");
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: "Restore failed: " + ex.Message);
		}
	}

	private static (string Serial, string Fingerprint) LicenseIdentity()
	{
		try
		{
			return (Serial: App.License?.Serial ?? "", Fingerprint: MachineFingerprint.Get());
		}
		catch
		{
			return (Serial: "", Fingerprint: "");
		}
	}
}
