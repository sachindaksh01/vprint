using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SunderLicensing;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class PhonesWindow : Window
{
	private sealed record PhoneRow(string Id, string Name, string Seen, bool Mine);

	private sealed record PersonRow(string Id, string Name, string Seen, int Phones);

	private const string AppUrl = "chat.sunderapps.in";

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(25L)
	};

	private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(31, 42, 60));

	private static readonly Brush Grey = new SolidColorBrush(Color.FromRgb(107, 120, 144));

	private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(194, 65, 12));

	private static readonly Brush Line = new SolidColorBrush(Color.FromRgb(220, 227, 238));

	private static readonly Brush Soft = new SolidColorBrush(Color.FromRgb(247, 249, 252));

	private readonly StackPanel _list = new StackPanel();

	private readonly StackPanel _people = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _peopleCount = new System.Windows.Controls.TextBlock
	{
		FontSize = 10.5,
		Foreground = Grey,
		Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
		VerticalAlignment = VerticalAlignment.Bottom
	};

	private readonly Grid _addRow = new Grid
	{
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	private readonly Wpf.Ui.Controls.TextBox _newName = new Wpf.Ui.Controls.TextBox
	{
		MaxLength = 40,
		PlaceholderText = "Name, e.g. Raju (Delivery)",
		FontSize = 13.0,
		MinHeight = 32.0
	};

	private readonly Wpf.Ui.Controls.Button _addPerson = new Wpf.Ui.Controls.Button
	{
		Content = "Add mobile user",
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
	};

	private readonly System.Windows.Controls.TextBlock _peopleNote = new System.Windows.Controls.TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Foreground = Grey,
		Margin = new Thickness(1.0, 6.0, 0.0, 0.0)
	};

	private readonly System.Windows.Controls.TextBlock _codeFor = new System.Windows.Controls.TextBlock
	{
		FontSize = 10.5,
		FontWeight = FontWeights.SemiBold,
		Foreground = Grey,
		HorizontalAlignment = HorizontalAlignment.Left
	};

	private readonly System.Windows.Controls.TextBlock _codeText = new System.Windows.Controls.TextBlock
	{
		FontSize = 36.0,
		FontWeight = FontWeights.Bold,
		Foreground = Blue,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private readonly System.Windows.Controls.TextBlock _codeNote = new System.Windows.Controls.TextBlock
	{
		FontSize = 11.5,
		Foreground = Grey,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly System.Windows.Controls.Image _qr = new System.Windows.Controls.Image
	{
		Width = 132.0,
		Height = 132.0,
		SnapsToDevicePixels = true,
		VerticalAlignment = VerticalAlignment.Top
	};

	private readonly Border _codeCard;

	private DispatcherTimer? _tick;

	private DateTime _codeDies;

	private bool _render;

	private static string Api => "https://printji.in/impose/api".TrimEnd('/') + "/pair.php";

	private static string Serial => App.License?.Serial ?? "";

	private static string Fp => MachineFingerprint.Get();

	public PhonesWindow()
	{
		Telemetry.Log("module", "phones");
		Title = "Phones on this chat";
		Width = 480.0;
		SizeToContent = SizeToContent.Height;
		WindowFit.Apply(this);
		DialogKeys.Wire(this, escCloses: false);
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ResizeMode = ResizeMode.NoResize;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		RenderOptions.SetEdgeMode((DependencyObject)(object)_qr, EdgeMode.Aliased);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 18.0, 20.0, 0.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Shop chat on phones",
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink
		});
		UIElementCollection children = stackPanel.Children;
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock();
		string text = LanChat.Main?.SelfName;
		textBlock.Text = "Your own phone joins as another of YOUR devices — the shop still sees one " + ((text != null && text.Length > 0) ? ("\"" + text + "\"") : "name") + ". Messages stay end-to-end encrypted; every phone gets its own key and none uses a PC seat.";
		textBlock.FontSize = 12.5;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 5.0, 0.0, 0.0);
		textBlock.Foreground = Grey;
		children.Add(textBlock);
		_codeCard = new Border
		{
			Background = Soft,
			BorderBrush = Line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition()
			},
			Children = { (UIElement)_qr }
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(14.0, 0.0, 0.0, 0.0)
		};
		Grid.SetColumn(stackPanel2, 1);
		stackPanel2.Children.Add(_codeFor);
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Scan the square with the phone's camera — or open chat.sunderapps.in, type this shop's serial and this code:",
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			Foreground = Ink
		});
		stackPanel2.Children.Add(_codeText);
		stackPanel2.Children.Add(_codeNote);
		grid.Children.Add(stackPanel2);
		_codeCard.Child = grid;
		stackPanel.Children.Add(_codeCard);
		stackPanel.Children.Add(Head("PHONES OF PC USERS"));
		stackPanel.Children.Add(_list);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(1.0, 20.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "MOBILE USERS",
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Grey
		});
		stackPanel3.Children.Add(_peopleCount);
		stackPanel.Children.Add(stackPanel3);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "People without a PC of their own — delivery, a partner, the owner on the road. Each is a person in everyone's chat list and works on the phone like anyone else: chats, files and Customers.",
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Foreground = Grey,
			Margin = new Thickness(1.0, 3.0, 0.0, 8.0)
		});
		stackPanel.Children.Add(_people);
		_addRow.ColumnDefinitions.Add(new ColumnDefinition());
		_addRow.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_newName.ToolTip = "The person's name as the shop should see it, e.g. Raju (Delivery)";
		_addPerson.Style = (Style)Application.Current.FindResource("DlgSecondary");
		_addPerson.Click += async (object _, RoutedEventArgs _) =>
		{
			await AddPerson();
		};
		_newName.KeyDown += async (object _, KeyEventArgs e) =>
		{
			if ((int)e.Key == 6)
			{
				e.Handled = true;
				await AddPerson();
			}
		};
		Grid.SetColumn(_addPerson, 1);
		_addRow.Children.Add(_newName);
		_addRow.Children.Add(_addPerson);
		_addRow.Visibility = Visibility.Collapsed;
		stackPanel.Children.Add(_addRow);
		stackPanel.Children.Add(_peopleNote);
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Add my phone",
			Style = (Style)Application.Current.FindResource("DlgPrimary")
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Close",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			await IssueCode();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel4.Children.Add(button2);
		stackPanel4.Children.Add(button);
		Grid grid2 = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition(),
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			},
			Children = { (UIElement)new ScrollViewer
			{
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
				Content = stackPanel
			} }
		};
		Border element = new Border
		{
			Style = (Style)Application.Current.FindResource("DlgBar"),
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0),
			Child = stackPanel4
		};
		Grid.SetRow(element, 1);
		grid2.Children.Add(element);
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Child = grid2
		};
		MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed && !(e.OriginalSource is System.Windows.Controls.TextBox))
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				Close();
			}
		};
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				await Refresh();
			}
		};
		Closed += (object? _, EventArgs _) =>
		{
			DispatcherTimer? tick = _tick;
			if (tick != null)
			{
				tick.Stop();
			}
		};
	}

	private static System.Windows.Controls.TextBlock Head(string t)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = t,
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Grey,
			Margin = new Thickness(1.0, 18.0, 0.0, 6.0)
		};
	}

	private static JsonDocument? Call(object body)
	{
		try
		{
			StringContent content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
			using HttpResponseMessage httpResponseMessage = Http.PostAsync(Api, content).GetAwaiter().GetResult();
			return JsonDocument.Parse(httpResponseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult());
		}
		catch
		{
			return null;
		}
	}

	private static Task<JsonDocument?> CallAsync(object body)
	{
		return Task.Run(() => Call(body));
	}

	private static bool Ok(JsonDocument? d)
	{
		if (d != null && d.RootElement.TryGetProperty("ok", out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static string Err(JsonDocument? d)
	{
		if (d == null || !d.RootElement.TryGetProperty("error", out var value))
		{
			return "No answer from the portal.";
		}
		return value.GetString() ?? "";
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private async Task IssueCode()
	{
		LicenseInfo license = App.License;
		if (license == null || !license.CanUse || string.IsNullOrWhiteSpace(license.Serial))
		{
			PromptWindow.Info(this, "Add my phone", "Activate this PC first — a phone joins the licence, not the machine.");
			return;
		}
		if (LanChat.Main == null)
		{
			PromptWindow.Info(this, "Add my phone", "Open PrintJi Chat once on this PC first, so it has a chat identity to lend the phone.");
			return;
		}
		JsonDocument jsonDocument = await CallAsync(new
		{
			action = "issue",
			serial = license.Serial,
			fingerprint = Fp,
			id = LanChat.Main.SelfId,
			nm = LanChat.Main.SelfName
		});
		if (!Ok(jsonDocument))
		{
			PromptWindow.Info(this, "Add my phone", Err(jsonDocument));
		}
		else
		{
			ShowCode("FOR YOUR OWN PHONE — " + LanChat.Main.SelfName.ToUpperInvariant(), jsonDocument.RootElement);
		}
	}

	private void ShowCode(string forWhom, JsonElement r)
	{
		string code = Str(r, "code");
		int secs = ((r.TryGetProperty("expires_in", out var value) && value.ValueKind == JsonValueKind.Number) ? value.GetInt32() : 300);
		ShowCode(forWhom, code, secs);
	}

	private void ShowCode(string forWhom, string code, int secs)
	{
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Expected Obj, but got Unknown
		_codeFor.Text = forWhom;
		_codeText.Text = ((code.Length == 6) ? (code.Substring(0, 3) + " " + code.Substring(3)) : code);
		_qr.Source = QrCode.Draw("https://chat.sunderapps.in/#pair=" + Uri.EscapeDataString(Serial) + "." + code, 132.0);
		_qr.Visibility = Visibility.Visible;
		_codeDies = DateTime.UtcNow.AddSeconds(secs);
		_codeCard.Visibility = Visibility.Visible;
		CountDown();
		if (!_render)
		{
			if (_tick == null)
			{
				_tick = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(1L)
				};
			}
			_tick.Tick -= OnTick;
			_tick.Tick += OnTick;
			_tick.Start();
		}
	}

	private void OnTick(object? s, EventArgs e)
	{
		CountDown();
	}

	private async void CountDown()
	{
		int num = (int)Math.Ceiling((_codeDies - DateTime.UtcNow).TotalSeconds);
		if (num <= 0)
		{
			DispatcherTimer? tick = _tick;
			if (tick != null)
			{
				tick.Stop();
			}
			_codeText.Text = "— — —";
			_qr.Visibility = Visibility.Collapsed;
			_codeNote.Text = "That code has expired. Ask for a fresh one.";
			await Refresh();
		}
		else
		{
			_codeNote.Text = "Good for " + num / 60 + ":" + (num % 60).ToString("00") + " more. It works once, for one phone.";
		}
	}

	private async Task Refresh()
	{
		if (string.IsNullOrWhiteSpace(Serial))
		{
			return;
		}
		Task<JsonDocument?> task = CallAsync(new
		{
			action = "list",
			serial = Serial,
			fingerprint = Fp
		});
		Task<JsonDocument?> peopleTask = CallAsync(new
		{
			action = "people",
			serial = Serial,
			fingerprint = Fp
		});
		JsonDocument d = await task;
		JsonDocument jsonDocument = await peopleTask;
		if (!Ok(d))
		{
			_list.Children.Clear();
			_list.Children.Add(Note(Err(d)));
		}
		else
		{
			List<PhoneRow> list = new List<PhoneRow>();
			foreach (JsonElement item in d.RootElement.GetProperty("devices").EnumerateArray())
			{
				string id = Str(item, "device_id");
				string id2 = id;
				string text = Str(item, "name");
				list.Add(new PhoneRow(id2, (text != null && text.Length > 0) ? text : "Phone", Str(item, "last_seen_utc"), LanChat.Main != null && LanChat.Main.MyDevices.Any((ChatPeer m) => m.Id == id)));
			}
			FillPhones(list);
		}
		if (!Ok(jsonDocument))
		{
			_people.Children.Clear();
			_people.Children.Add(Note(Err(jsonDocument).StartsWith("Unknown action", StringComparison.OrdinalIgnoreCase) ? "Mobile users are not available on the portal yet." : Err(jsonDocument)));
			_peopleCount.Text = "";
			_addRow.Visibility = Visibility.Collapsed;
			_peopleNote.Text = "";
			return;
		}
		JsonElement rootElement = jsonDocument.RootElement;
		List<PersonRow> list2 = new List<PersonRow>();
		foreach (JsonElement item2 in rootElement.GetProperty("people").EnumerateArray())
		{
			List<JsonElement> list3 = ((item2.TryGetProperty("phones", out var value) && value.ValueKind == JsonValueKind.Array) ? value.EnumerateArray().ToList() : new List<JsonElement>());
			string seen = (from ph in list3
				select Str(ph, "last_seen_utc") into s
				where s.Length > 0
				select s).DefaultIfEmpty("").Max() ?? "";
			list2.Add(new PersonRow(Str(item2, "person_id"), Str(item2, "name"), seen, list3.Count));
		}
		bool admin = rootElement.TryGetProperty("admin", out var value2) && value2.ValueKind == JsonValueKind.True;
		int limit = ((rootElement.TryGetProperty("limit", out var value3) && value3.ValueKind == JsonValueKind.Number) ? value3.GetInt32() : 0);
		FillPeople(list2, admin, limit);
	}

	private void FillPhones(List<PhoneRow> rows)
	{
		_list.Children.Clear();
		if (rows.Count == 0)
		{
			_list.Children.Add(Note("No phone of a PC user is connected yet."));
			return;
		}
		foreach (PhoneRow row in rows)
		{
			string id = row.Id;
			string nm = row.Name;
			_list.Children.Add(RowOf(row.Name, (row.Mine ? "your phone" : "another PC user's phone") + ((row.Seen.Length > 0) ? (" · last used " + Ago(row.Seen)) : ""), ("Remove", async () =>
			{
				if (PromptWindow.Ask(this, "Remove this phone?", "\"" + nm + "\" stops receiving the shop's chat at once. The messages already on it stay on that phone.", "Remove", "Cancel"))
				{
					JsonDocument d = await CallAsync(new
					{
						action = "revoke",
						serial = Serial,
						fingerprint = Fp,
						device_id = id
					});
					if (!Ok(d))
					{
						PromptWindow.Info(this, "Remove phone", Err(d));
					}
					await Refresh();
				}
			})));
		}
	}

	private void FillPeople(List<PersonRow> people, bool admin, int limit)
	{
		_people.Children.Clear();
		_peopleCount.Text = "· " + people.Count + ((limit < 0) ? " · no limit on this licence" : (" of " + limit + " allowed"));
		foreach (PersonRow person in people)
		{
			string pid = person.Id;
			string nm = person.Name;
			string sub;
			if (person.Phones != 0)
			{
				sub = person.Phones + ((person.Phones == 1) ? " phone" : " phones") + ((person.Seen.Length > 0) ? (" · last used " + Ago(person.Seen)) : "");
			}
			else
			{
				sub = (admin ? "not connected yet — give them a phone code" : "not connected yet");
			}
			if (!admin)
			{
				_people.Children.Add(RowOf(nm, sub));
				continue;
			}
			_people.Children.Add(RowOf(nm, sub, ("Phone code", async () =>
			{
				JsonDocument jsonDocument = await CallAsync(new
				{
					action = "person_code",
					serial = Serial,
					fingerprint = Fp,
					person_id = pid
				});
				if (!Ok(jsonDocument))
				{
					PromptWindow.Info(this, "Phone code", Err(jsonDocument));
				}
				else
				{
					ShowCode("FOR " + nm.ToUpperInvariant() + " — MOBILE USER", jsonDocument.RootElement);
				}
			}), ("Remove", async () =>
			{
				if (PromptWindow.Ask(this, "Remove " + nm + "?", nm + " leaves the shop's chat on every phone at once and disappears from everyone's list. What they wrote stays with the people they wrote to.", "Remove", "Cancel"))
				{
					JsonDocument d = await CallAsync(new
					{
						action = "person_remove",
						serial = Serial,
						fingerprint = Fp,
						person_id = pid
					});
					if (!Ok(d))
					{
						PromptWindow.Info(this, "Remove mobile user", Err(d));
					}
					await Refresh();
				}
			})));
		}
		if (people.Count == 0)
		{
			_people.Children.Add(Note(admin ? "None yet." : "None yet — the shop's admin PC adds them."));
		}
		bool flag = limit < 0 || people.Count < limit;
		_addRow.Visibility = ((!(admin & flag)) ? Visibility.Collapsed : Visibility.Visible);
		System.Windows.Controls.TextBlock peopleNote = _peopleNote;
		string text;
		if (admin)
		{
			if (limit != 0)
			{
				text = ((!flag) ? ("All " + limit + " mobile users of this licence are in use. Remove one, or ask Sunder AI Labs for more.") : "The name as the shop should see it. A code for their phone comes up at once.");
			}
			else
			{
				text = "Mobile users are not part of this licence yet. Ask Sunder AI Labs to allow them.";
			}
		}
		else
		{
			text = "Only the shop's admin PC adds or removes mobile users.";
		}
		peopleNote.Text = text;
	}

	private async Task AddPerson()
	{
		string name = _newName.Text.Trim();
		if (name.Length < 2)
		{
			PromptWindow.Info(this, "Add mobile user", "Type the person's name first.");
			_newName.Focus();
			return;
		}
		_addPerson.IsEnabled = false;
		try
		{
			JsonDocument jsonDocument = await CallAsync(new
			{
				action = "person_add",
				serial = Serial,
				fingerprint = Fp,
				name = name
			});
			if (!Ok(jsonDocument))
			{
				PromptWindow.Info(this, "Add mobile user", Err(jsonDocument));
				return;
			}
			_newName.Text = "";
			PhonesWindow phonesWindow = this;
			string text = Str(jsonDocument.RootElement, "name");
			phonesWindow.ShowCode("FOR " + ((text != null && text.Length > 0) ? text : name).ToUpperInvariant() + " — MOBILE USER", jsonDocument.RootElement);
			await Refresh();
		}
		finally
		{
			_addPerson.IsEnabled = true;
		}
	}

	private static Grid RowOf(string name, string sub, params (string Label, Func<Task> Run)[] actions)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = name,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = sub,
			FontSize = 11.0,
			Foreground = Grey,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		for (int i = 0; i < actions.Length; i++)
		{
			(string, Func<Task>) tuple = actions[i];
			string item = tuple.Item1;
			Func<Task> run = tuple.Item2;
			Wpf.Ui.Controls.Button b = new Wpf.Ui.Controls.Button
			{
				Content = item,
				Appearance = ControlAppearance.Secondary,
				FontSize = 11.5,
				Padding = new Thickness(9.0, 2.0, 9.0, 2.0),
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
			};
			b.Click += async (object _, RoutedEventArgs _) =>
			{
				b.IsEnabled = false;
				try
				{
					await run();
				}
				finally
				{
					b.IsEnabled = true;
				}
			};
			stackPanel2.Children.Add(b);
		}
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		return grid;
	}

	private static System.Windows.Controls.TextBlock Note(string t)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = t,
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Foreground = Grey
		};
	}

	internal static string Ago(string utc)
	{
		if (!DateTime.TryParseExact(utc, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
		{
			return utc;
		}
		TimeSpan timeSpan = DateTime.UtcNow - result;
		if (timeSpan.TotalSeconds < 90.0)
		{
			return "just now";
		}
		if (timeSpan.TotalMinutes < 60.0)
		{
			return (int)timeSpan.TotalMinutes + " min ago";
		}
		DateTime dateTime = result.ToLocalTime();
		if (dateTime.Date == DateTime.Today)
		{
			return "today " + dateTime.ToString("h:mm tt", CultureInfo.InvariantCulture);
		}
		if (dateTime.Date == DateTime.Today.AddDays(-1.0))
		{
			return "yesterday";
		}
		return dateTime.ToString((dateTime.Year == DateTime.Today.Year) ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
	}

	public static void Open(Window? owner)
	{
		PhonesWindow phonesWindow = new PhonesWindow();
		if (owner != null && owner.IsLoaded)
		{
			phonesWindow.Owner = owner;
		}
		phonesWindow.ShowDialog();
	}

	internal static PhonesWindow ForRender(bool withCode, bool admin = true)
	{
		PhonesWindow phonesWindow = new PhonesWindow
		{
			_render = true
		};
		phonesWindow.FillPhones(new List<PhoneRow>
		{
			new PhoneRow("A1", "Renu's Galaxy S23", t(3.0), Mine: true),
			new PhoneRow("B2", "Rahul's iPhone", t(1560.0), Mine: false)
		});
		phonesWindow.FillPeople(new List<PersonRow>
		{
			new PersonRow("mu1", "Raju (Delivery)", t(12.0), 1),
			new PersonRow("mu2", "Sharma ji — partner", "", 0)
		}, admin, 5);
		if (withCode)
		{
			phonesWindow.ShowCode("FOR RAJU (DELIVERY) — MOBILE USER", "482913", 297);
		}
		return phonesWindow;
		static string t(double minutes)
		{
			return DateTime.UtcNow.AddMinutes(0.0 - minutes).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
		}
	}
}
