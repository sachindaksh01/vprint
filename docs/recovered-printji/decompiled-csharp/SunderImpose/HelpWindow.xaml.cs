using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using SunderLicensing;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class HelpWindow : FluentWindow, IComponentConnector
{
	private static HelpWindow? _open;

	private string _topic = "start";

	public static void Open(Window? owner, string? topicId = null)
	{
		HelpWindow open = _open;
		if (open != null && open.IsLoaded)
		{
			_open.Show();
			_open.Activate();
		}
		else
		{
			_open = new HelpWindow();
			if (owner != null && owner.IsLoaded)
			{
				_open.Owner = owner;
			}
			_open.Show();
		}
		if (topicId != null && (object)HelpContent.Find(topicId) != null)
		{
			_open.Select(topicId);
		}
	}

	public HelpWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this, escCloses: false);
		DialogKeys.ListKeys(TopicList);
		EnBtn.Click += (object _, RoutedEventArgs _) =>
		{
			HelpText.Lang = "en";
		};
		HiBtn.Click += (object _, RoutedEventArgs _) =>
		{
			HelpText.Lang = "hi";
		};
		SearchBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			BuildList();
		};
		TopicList.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (TopicList.SelectedItem is ListBoxItem { Tag: string tag } && tag != _topic)
			{
				_topic = tag;
				Render();
			}
		};
		ReportBtn.Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				FeedbackWindow feedbackWindow = new FeedbackWindow("help");
				feedbackWindow.Owner = this;
				feedbackWindow.ShowDialog();
			}
			catch
			{
			}
		};
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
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
		HelpText.LangChanged += OnLang;
		Closed += (object? _, EventArgs _) =>
		{
			HelpText.LangChanged -= OnLang;
			if (_open == this)
			{
				_open = null;
			}
		};
		Telemetry.Log("module", "help");
		OnLang();
	}

	internal void ForceLang(string lang)
	{
		HelpText.Override(lang);
		OnLang();
	}

	private void OnLang()
	{
		bool hi = HelpText.Hi;
		EnBtn.Appearance = (hi ? ControlAppearance.Secondary : ControlAppearance.Primary);
		HiBtn.Appearance = ((!hi) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		HeadTitle.Text = (hi ? "PrintJi क\u0948स\u0947 इस\u094dत\u0947म\u093eल कर\u0947\u0902" : "How to use PrintJi");
		SubtitleText.Text = (hi ? "हर म\u0949ड\u094dय\u0942ल, कदम-दर-कदम — ज\u0948स\u0947 प\u094dर\u0947स व\u093eल\u093e समझ\u093eत\u093e ह\u0948।" : "Every module, step by step — the way a press person talks.");
		SearchBox.PlaceholderText = (hi ? "मदद म\u0947\u0902 ख\u094bज\u0947\u0902…" : "Search help…");
		FootText.Text = (hi ? "PrintJi म\u0947\u0902 कह\u0940\u0902 भ\u0940 F1 दब\u093eए\u0901 — उस\u0940 म\u0949ड\u094dय\u0942ल क\u0940 मदद ख\u0941लत\u0940 ह\u0948। हर ? बटन अपन\u093e व\u093fषय ख\u094bलत\u093e ह\u0948।" : "Press F1 anywhere in PrintJi for the help of the module you are in. Every ? button opens its own topic.");
		ReportBtn.Content = (hi ? "समस\u094dय\u093e बत\u093eए\u0901…" : "Report a problem…");
		CloseBtn.Content = (hi ? "ब\u0902द कर\u0947\u0902" : "Close");
		Title = (hi ? "मदद — PrintJi" : "Help — PrintJi");
		BuildList();
		Render();
	}

	private static FontFamily Font(bool hi)
	{
		return new FontFamily(hi ? "Nirmala UI, Segoe UI Variable Text, Segoe UI" : "Segoe UI Variable Text, Segoe UI");
	}

	public void Select(string id)
	{
		_topic = id;
		if (SearchBox.Text.Length > 0)
		{
			SearchBox.Text = "";
		}
		BuildList();
		Render();
	}

	private void BuildList()
	{
		bool hi = HelpText.Hi;
		string q = SearchBox.Text.Trim();
		TopicList.Items.Clear();
		(string, string, string)[] groups = HelpContent.Groups;
		for (int i = 0; i < groups.Length; i++)
		{
			(string Id, string En, string Hi) g = groups[i];
			List<HelpTopic> list = HelpContent.Topics.Where((HelpTopic t) => t.Group == g.Id && (q.Length == 0 || Matches(t, q))).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			TopicList.Items.Add(new ListBoxItem
			{
				IsEnabled = false,
				Content = new System.Windows.Controls.TextBlock
				{
					Text = (hi ? g.Hi : g.En).ToUpperInvariant(),
					FontSize = 10.5,
					FontWeight = FontWeights.SemiBold,
					Foreground = new SolidColorBrush(Color.FromRgb(138, 140, 148)),
					Margin = new Thickness(2.0, 8.0, 0.0, 2.0),
					FontFamily = Font(hi)
				}
			});
			foreach (HelpTopic item in list)
			{
				StackPanel stackPanel = new StackPanel
				{
					Orientation = Orientation.Horizontal
				};
				stackPanel.Children.Add(new Border
				{
					Width = 8.0,
					Height = 8.0,
					CornerRadius = new CornerRadius(2.0),
					Margin = new Thickness(0.0, 0.0, 9.0, 0.0),
					Background = Brush(item.Accent),
					VerticalAlignment = VerticalAlignment.Center
				});
				stackPanel.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = (hi ? item.TitleHi : item.TitleEn),
					FontSize = 13.0,
					TextTrimming = TextTrimming.CharacterEllipsis,
					VerticalAlignment = VerticalAlignment.Center,
					FontFamily = Font(hi)
				});
				ListBoxItem listBoxItem = new ListBoxItem
				{
					Content = stackPanel,
					Tag = item.Id
				};
				TopicList.Items.Add(listBoxItem);
				if (item.Id == _topic)
				{
					TopicList.SelectedItem = listBoxItem;
				}
			}
		}
		if (TopicList.SelectedItem == null && q.Length > 0)
		{
			ListBoxItem listBoxItem2 = TopicList.Items.OfType<ListBoxItem>().FirstOrDefault((ListBoxItem listBoxItem3) => listBoxItem3.IsEnabled);
			if (listBoxItem2 != null && listBoxItem2.Tag is string topic)
			{
				_topic = topic;
				TopicList.SelectedItem = listBoxItem2;
				Render();
			}
		}
	}

	private static bool Matches(HelpTopic t, string q)
	{
		if (!Has(t.TitleEn, q) && !Has(t.TitleHi, q) && !Has(t.WhatEn, q) && !Has(t.WhatHi, q) && !t.StepsEn.Any((string s) => Has(s, q)) && !t.StepsHi.Any((string s) => Has(s, q)) && !t.TipsEn.Any((string s) => Has(s, q)))
		{
			return t.TipsHi.Any((string s) => Has(s, q));
		}
		return true;
		static bool Has(string s, string value)
		{
			return s.Contains(value, StringComparison.OrdinalIgnoreCase);
		}
	}

	private void Render()
	{
		HelpTopic helpTopic = HelpContent.Find(_topic) ?? HelpContent.Topics[0];
		bool hi = HelpText.Hi;
		FontFamily fontFamily = Font(hi);
		ContentHost.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		stackPanel.Children.Add(new Border
		{
			Width = 14.0,
			Height = 14.0,
			CornerRadius = new CornerRadius(4.0),
			Background = Brush(helpTopic.Accent),
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (hi ? helpTopic.TitleHi : helpTopic.TitleEn),
			FontSize = 22.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Brush("#1D1D1F"),
			FontFamily = fontFamily,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		});
		ContentHost.Children.Add(stackPanel);
		ContentHost.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (hi ? helpTopic.WhatHi : helpTopic.WhatEn),
			FontSize = 14.0,
			LineHeight = (hi ? 26 : 23),
			TextWrapping = TextWrapping.Wrap,
			Foreground = Brush("#3C3C43"),
			FontFamily = fontFamily,
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
		});
		string[] array = (hi ? helpTopic.StepsHi : helpTopic.StepsEn);
		if (array.Length != 0)
		{
			ContentHost.Children.Add(Section(hi ? "क\u0948स\u0947 इस\u094dत\u0947म\u093eल कर\u0947\u0902" : "How to use", fontFamily));
			Border border = new Border
			{
				Background = Brushes.White,
				BorderBrush = Brush("#E4E4E9"),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(16.0, 12.0, 16.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
			};
			StackPanel stackPanel2 = new StackPanel();
			for (int i = 0; i < array.Length; i++)
			{
				Grid grid = new Grid
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
				};
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				grid.ColumnDefinitions.Add(new ColumnDefinition());
				Border element = new Border
				{
					Width = 24.0,
					Height = 24.0,
					CornerRadius = new CornerRadius(12.0),
					Background = Brush(helpTopic.Accent),
					Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
					VerticalAlignment = VerticalAlignment.Top,
					Child = new System.Windows.Controls.TextBlock
					{
						Text = (i + 1).ToString(),
						Foreground = Brushes.White,
						FontSize = 12.0,
						FontWeight = FontWeights.SemiBold,
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center
					}
				};
				System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
				{
					Text = array[i],
					FontSize = 13.5,
					LineHeight = (hi ? 25 : 22),
					TextWrapping = TextWrapping.Wrap,
					Foreground = Brush("#1D1D1F"),
					FontFamily = fontFamily,
					VerticalAlignment = VerticalAlignment.Center
				};
				Grid.SetColumn(element2, 1);
				grid.Children.Add(element);
				grid.Children.Add(element2);
				stackPanel2.Children.Add(grid);
			}
			border.Child = stackPanel2;
			ContentHost.Children.Add(border);
		}
		string[] array2 = (hi ? helpTopic.TipsHi : helpTopic.TipsEn);
		if (array2.Length != 0)
		{
			ContentHost.Children.Add(Section(hi ? "क\u093eम क\u0940 ब\u093eत\u0947\u0902" : "Good to know", fontFamily));
			Border border2 = new Border
			{
				Background = Brush("#F7F7FA"),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(16.0, 12.0, 16.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
			};
			StackPanel stackPanel3 = new StackPanel();
			string[] array3 = array2;
			foreach (string text in array3)
			{
				Grid grid2 = new Grid
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
				};
				grid2.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				grid2.ColumnDefinitions.Add(new ColumnDefinition());
				grid2.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "\ud83d\udca1",
					FontSize = 13.0,
					Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
					VerticalAlignment = VerticalAlignment.Top
				});
				System.Windows.Controls.TextBlock element3 = new System.Windows.Controls.TextBlock
				{
					Text = text,
					FontSize = 13.0,
					LineHeight = (hi ? 24 : 21),
					TextWrapping = TextWrapping.Wrap,
					Foreground = Brush("#3C3C43"),
					FontFamily = fontFamily
				};
				Grid.SetColumn(element3, 1);
				grid2.Children.Add(element3);
				stackPanel3.Children.Add(grid2);
			}
			border2.Child = stackPanel3;
			ContentHost.Children.Add(border2);
		}
		if (helpTopic.Id == "license")
		{
			try
			{
				LicenseInfo license = App.License;
				string text2;
				if (license.State == LicenseState.Active)
				{
					text2 = (hi ? "ल\u093eइस\u0947\u0902स: " : "Licensed to: ") + (string.IsNullOrWhiteSpace(license.Customer) ? "—" : license.Customer) + "   ·   " + Cap(license.Plan) + "   ·   " + ((!license.IsLifetime) ? (license.DaysLeft + (hi ? " द\u093fन ब\u093eक\u0940" : " days left")) : (hi ? "ल\u093eइफ\u093cट\u093eइम (अर\u094dल\u0940-बर\u094dड)" : "Lifetime (early-bird)"));
				}
				else if (license.State != LicenseState.Demo)
				{
					text2 = (hi ? "ल\u093eइस\u0947\u0902स व\u093f\u0902ड\u094b म\u0947\u0902 प\u0942र\u093e व\u093fवरण।" : "Open the License window for the details.");
				}
				else
				{
					text2 = (hi ? "ड\u0947म\u094b म\u094bड — प\u094dल\u093eन क\u0940 अवध\u093f प\u0942र\u0940 ह\u094b च\u0941क\u0940 ह\u0948" : "Demo mode — your plan has expired");
				}
				StackPanel stackPanel4 = new StackPanel();
				stackPanel4.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = text2,
					FontSize = 13.0,
					Foreground = Brush("#9A3412"),
					FontFamily = fontFamily,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
				});
				Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
				{
					Content = (hi ? "ल\u093eइस\u0947\u0902स व\u093f\u0902ड\u094b ख\u094bल\u0947\u0902" : "Open the License window"),
					Style = (Style)FindResource("DlgSecondary"),
					HorizontalAlignment = HorizontalAlignment.Left
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					LicenseWindow licenseWindow = new LicenseWindow();
					licenseWindow.Owner = this;
					licenseWindow.ShowDialog();
				};
				stackPanel4.Children.Add(button);
				ContentHost.Children.Add(new Border
				{
					Background = Brush("#FFF5ED"),
					BorderBrush = Brush("#F8D9C2"),
					BorderThickness = new Thickness(1.0),
					CornerRadius = new CornerRadius(12.0),
					Padding = new Thickness(16.0, 12.0, 16.0, 14.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 18.0),
					Child = stackPanel4
				});
			}
			catch
			{
			}
		}
		List<HelpTopic> list = (from r in helpTopic.Related.Select(HelpContent.Find)
			where (object)r != null
			select r).ToList();
		if (list.Count > 0)
		{
			ContentHost.Children.Add(Section(hi ? "इसस\u0947 ज\u0941ड\u093c\u093e" : "See also", fontFamily));
			WrapPanel wrapPanel = new WrapPanel();
			foreach (HelpTopic item in list)
			{
				Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
				{
					Content = (hi ? item.TitleHi : item.TitleEn),
					Style = (Style)FindResource("DlgSecondary"),
					Height = 30.0,
					MinWidth = 0.0,
					Padding = new Thickness(12.0, 0.0, 12.0, 0.0),
					FontSize = 12.5,
					FontFamily = fontFamily,
					Margin = new Thickness(0.0, 0.0, 8.0, 8.0)
				};
				string id = item.Id;
				button2.Click += (object _, RoutedEventArgs _) =>
				{
					Select(id);
				};
				wrapPanel.Children.Add(button2);
			}
			ContentHost.Children.Add(wrapPanel);
		}
		ContentScroll.ScrollToTop();
	}

	private static System.Windows.Controls.TextBlock Section(string text, FontFamily font)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = text.ToUpperInvariant(),
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Brush("#8A8C94"),
			FontFamily = font,
			Margin = new Thickness(1.0, 0.0, 0.0, 8.0)
		};
	}

	private static string Cap(string s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return char.ToUpper(s[0]) + s.Substring(1);
		}
		return s;
	}

	private static SolidColorBrush Brush(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}
}
