using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class PrivacyWindow : Window, IComponentConnector
{
	internal static readonly string[] SentText = new string[5] { "Which part of the app is used, and whether a job worked.", "The TYPE of each file you work on — pages, size, page size, PDF version, the program that made it. Never its name or what is inside.", "How hard this PC worked — time taken, memory, processor, a window that stopped answering.", "This PC's hardware — processor, memory, graphics, disk type, free space, Windows version, screen.", "The licence check-in — serial, this PC's ID, app version and internet address." };

	internal static readonly string[] NeverText = new string[5] { "File names, folders, and what is inside your files.", "The PC's name and the Windows user name.", "Your customers' names, phone numbers and e-mail addresses.", "Bill amounts, and text from your documents.", "Any file you did not attach to a problem report yourself." };

	internal static readonly string[] KeptText = new string[3] { "Customer Notes, Ledger & POS, Tasks and the chat backup — a locked (encrypted) copy, so your other PCs and phones stay in step.", "PrintJi Chat between PCs on different networks passes through our server locked end to end. Your chat name travels with it — it is the Windows user name until you type your own name in the chat window.", "Presets and settings backup — without your recent files or chat lock. Problem reports — your words, and a file only when you attach it and tick the box; deleted after 30 days." };

	private List<string> _sent = new List<string>();

	private List<string> _waiting = new List<string>();

	private bool _exact;

	private static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>
	{
		["open"] = "App opened",
		["update"] = "Updated",
		["module"] = "Module opened",
		["export"] = "Job finished",
		["error"] = "Error",
		["crash"] = "Crash",
		["feedback"] = "Problem report",
		["dieline"] = "Dieline built",
		["record"] = "Customer Notes / Ledger / Tasks entry",
		["specs"] = "This PC's hardware",
		["job"] = "How hard a job was",
		["freeze"] = "The window stopped answering"
	};

	public PrivacyWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		string[] sentText = SentText;
		foreach (string text in sentText)
		{
			SentRules.Children.Add(Rule("\ue73e", "#1E7F3B", text));
		}
		sentText = NeverText;
		foreach (string text2 in sentText)
		{
			NeverRules.Children.Add(Rule("\ue711", "#D70015", text2));
		}
		sentText = KeptText;
		foreach (string text3 in sentText)
		{
			KeptRules.Children.Add(Rule("\ue72e", "#E2560F", text3));
		}
		ViewPlain.Click += (object _, RoutedEventArgs _) =>
		{
			_exact = false;
			Fill();
		};
		ViewExact.Click += (object _, RoutedEventArgs _) =>
		{
			_exact = true;
			Fill();
		};
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		DialogKeys.Wire(this);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (_sent.Count == 0 && _waiting.Count == 0)
			{
				Load();
			}
		};
	}

	private void Load()
	{
		(_sent, _waiting) = Telemetry.ReadForPrivacy();
		Fill();
	}

	private FrameworkElement Rule(string glyph, string color, string text)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 7.0),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition()
			},
			Children = { (UIElement)new System.Windows.Controls.TextBlock
			{
				Text = glyph,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 11.0,
				Margin = new Thickness(0.0, 3.0, 8.0, 0.0),
				Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
				VerticalAlignment = VerticalAlignment.Top
			} }
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			LineHeight = 17.0,
			Foreground = (Brush)FindResource("TextSecondary")
		};
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		return grid;
	}

	private void Fill()
	{
		ViewPlain.Appearance = (_exact ? ControlAppearance.Secondary : ControlAppearance.Primary);
		ViewExact.Appearance = ((!_exact) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		LogList.Children.Clear();
		List<(string, bool)> list = (from l in _waiting.AsEnumerable().Reverse()
			select (Line: l, Waiting: true)).Concat(from l in _sent.AsEnumerable().Reverse()
			select (Line: l, Waiting: false)).ToList();
		LogEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		LogEmpty.Text = "Nothing has been sent from this PC yet.\nWhen something is, every line shows here.";
		bool flag = true;
		foreach (var (line, waiting) in list)
		{
			if (!flag)
			{
				LogList.Children.Add(new Border
				{
					Style = (Style)FindResource("RowLine")
				});
			}
			flag = false;
			LogList.Children.Add(_exact ? ExactRow(line, waiting) : PlainRow(line, waiting));
		}
		CountText.Text = $"{_sent.Count} line(s) sent, kept here for you to read" + ((_waiting.Count > 0) ? $" · {_waiting.Count} waiting to be sent" : "");
	}

	private FrameworkElement ExactRow(string line, bool waiting)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = (waiting ? "[waiting] " : "") + line,
			FontFamily = new FontFamily("Cascadia Mono, Consolas"),
			FontSize = 11.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(14.0, 7.0, 14.0, 7.0),
			Foreground = (Brush)FindResource("TextSecondary")
		};
	}

	private FrameworkElement PlainRow(string line, bool waiting)
	{
		(string When, string What, string Detail) tuple = Describe(line);
		string item = tuple.When;
		string item2 = tuple.What;
		string item3 = tuple.Detail;
		Grid grid = new Grid
		{
			Margin = new Thickness(14.0, 7.0, 14.0, 7.0),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(128.0)
				},
				new ColumnDefinition()
			},
			Children = { (UIElement)new System.Windows.Controls.TextBlock
			{
				Text = (waiting ? "waiting" : item),
				FontSize = 11.5,
				Foreground = (waiting ? new SolidColorBrush(Color.FromRgb(178, 94, 0)) : ((Brush)FindResource("TextTertiary"))),
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, 1.0, 8.0, 0.0)
			} }
		};
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			LineHeight = 17.0
		};
		textBlock.Inlines.Add(new Run(item2)
		{
			FontWeight = FontWeights.SemiBold,
			Foreground = (Brush)FindResource("TextPrimary")
		});
		if (item3.Length > 0)
		{
			textBlock.Inlines.Add(new Run("  " + item3)
			{
				Foreground = (Brush)FindResource("TextSecondary")
			});
		}
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		return grid;
	}

	private static string ModuleName(string id)
	{
		string text;
		if (id.Length != 0)
		{
			text = FeedbackWindow.Parts.FirstOrDefault(((string Id, string Name) p) => p.Id == id).Name;
			if (text == null)
			{
				return id;
			}
		}
		else
		{
			text = "";
		}
		return text;
	}

	internal static (string When, string What, string Detail) Describe(string line)
	{
		try
		{
			JsonElement x = JsonSerializer.Deserialize<JsonElement>(line);
			string text = S(x, "kind");
			string text2 = S(x, "module");
			string text3 = S(x, "info");
			string item = (DateTime.TryParse(S(x, "t"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result) ? result.ToLocalTime().ToString("d MMM, h:mm tt", CultureInfo.InvariantCulture) : "");
			string item2 = (Kinds.TryGetValue(text, out string value) ? value : text);
			string text4 = ((text == "dieline") ? text2 : ModuleName(text2));
			List<string> list = new List<string>();
			if (text4.Length > 0)
			{
				list.Add(text4);
			}
			if (x.TryGetProperty("data", out var value2) && value2.ValueKind == JsonValueKind.Object)
			{
				switch (text)
				{
				case "specs":
				{
					list.Add(S(value2, "cpu"));
					if (int.TryParse(S(value2, "ram_mb"), out var result4))
					{
						list.Add($"{Math.Round((double)result4 / 1024.0)} GB memory");
					}
					if (S(value2, "gpu").Length > 0)
					{
						list.Add(S(value2, "gpu"));
					}
					list.Add(S(value2, "disk").ToUpperInvariant());
					list.Add(S(value2, "os"));
					list.Add(S(value2, "screen"));
					break;
				}
				case "job":
				{
					list.Add(S(value2, "op"));
					List<string> list2 = new List<string>();
					if (S(value2, "file_kind").Length > 0)
					{
						list2.Add(S(value2, "file_kind").ToUpperInvariant());
					}
					string text5 = S(value2, "pages");
					if (text5 != null && text5.Length > 0 && text5 != "0")
					{
						list2.Add(text5 + " pages");
					}
					string text6 = S(value2, "size_mb");
					if (text6 != null && text6.Length > 0 && text6 != "0")
					{
						list2.Add(text6 + " MB");
					}
					if (S(value2, "producer").Length > 0)
					{
						list2.Add("made in " + S(value2, "producer"));
					}
					if (list2.Count > 0)
					{
						list.Add(string.Join(", ", list2));
					}
					if (double.TryParse(S(value2, "ms"), NumberStyles.Any, CultureInfo.InvariantCulture, out var result3))
					{
						list.Add($"{result3 / 1000.0:0.#} s");
					}
					string text7 = S(value2, "peak_ram_mb");
					if (text7 != null && text7.Length > 0 && text7 != "0")
					{
						list.Add(text7 + " MB memory");
					}
					string item3;
					if (!(S(value2, "ok") == "true") && !(S(value2, "ok") == "True"))
					{
						string text8 = S(value2, "err");
						item3 = "failed" + ((text8 != null && text8.Length > 0) ? (": " + text8) : "");
					}
					else
					{
						item3 = "worked";
					}
					list.Add(item3);
					break;
				}
				case "freeze":
				{
					if (double.TryParse(S(value2, "ms"), NumberStyles.Any, CultureInfo.InvariantCulture, out var result2))
					{
						list.Add($"for {result2 / 1000.0:0.#} s");
					}
					if (S(value2, "op").Length > 0)
					{
						list.Add("during " + S(value2, "op"));
					}
					break;
				}
				}
			}
			if (text3.Length > 0)
			{
				list.Add(text3);
			}
			return (When: item, What: item2, Detail: string.Join(" · ", list.Where((string p) => p.Length > 0)));
		}
		catch
		{
			return (When: "", What: "Line", Detail: (line.Length > 160) ? line.Substring(0, 160) : line);
		}
		static string S(JsonElement jsonElement, string k)
		{
			if (!jsonElement.TryGetProperty(k, out var value3))
			{
				return "";
			}
			if (value3.ValueKind != JsonValueKind.String)
			{
				return value3.ToString();
			}
			return value3.GetString() ?? "";
		}
	}

	internal static PrivacyWindow ForRender()
	{
		PrivacyWindow privacyWindow = new PrivacyWindow();
		privacyWindow._sent = new List<string>
		{
			JsonSerializer.Serialize(new
			{
				t = T(190),
				kind = "open",
				module = "",
				info = "",
				ver = "7.5.0"
			}),
			JsonSerializer.Serialize(new
			{
				t = T(189),
				kind = "specs",
				module = "",
				info = "",
				ver = "7.5.0",
				data = new
				{
					cpu = "Intel(R) Core(TM) i5-8400 CPU @ 2.80GHz",
					ram_mb = 8110,
					gpu = "Intel(R) UHD Graphics 630",
					disk = "ssd",
					os = "Windows 11 Pro 24H2 (26100)",
					screen = "1920x1080 @125%"
				}
			}),
			JsonSerializer.Serialize(new
			{
				t = T(150),
				kind = "module",
				module = "pdftool",
				info = "",
				ver = "7.5.0"
			}),
			JsonSerializer.Serialize(new
			{
				t = T(148),
				kind = "job",
				module = "nup",
				info = "",
				ver = "7.5.0",
				data = new
				{
					op = "open",
					file_kind = "pdf",
					pages = 2140,
					size_mb = 48.3,
					producer = "CorelDRAW 2024 (64-Bit)",
					ms = 5400,
					peak_ram_mb = 910,
					ok = true
				}
			}),
			JsonSerializer.Serialize(new
			{
				t = T(140),
				kind = "freeze",
				module = "nup",
				info = "",
				ver = "7.5.0",
				data = new
				{
					ms = 3100,
					op = "preview",
					pages = 2140,
					free_mb = 900
				}
			}),
			JsonSerializer.Serialize(new
			{
				t = T(120),
				kind = "export",
				module = "nup",
				info = "70 sheet(s) · die-marks",
				ver = "7.5.0"
			})
		};
		privacyWindow._waiting = new List<string> { JsonSerializer.Serialize(new
		{
			t = T(2),
			kind = "feedback",
			module = "pdftool",
			info = "Merging 3 files: the save stops at 80%",
			ver = "7.5.0"
		}) };
		privacyWindow.Fill();
		return privacyWindow;
		static string T(int minAgo)
		{
			return DateTime.UtcNow.AddMinutes(-minAgo).ToString("yyyy-MM-dd HH:mm:ss");
		}
	}
}
