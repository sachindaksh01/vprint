using System;
using System.Collections.Generic;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SkiaSharp;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class PrintDeskWindow : Window
{
	private static PrintDeskWindow? _open;

	private static bool _alerts;

	private static readonly Brush Ink = B(27, 42, 74);

	private static readonly Brush Sub = B(71, 80, 102);

	private static readonly Brush Mut = B(107, 120, 144);

	private static readonly Brush Line = B(226, 230, 238);

	private static readonly Brush Soft = B(247, 249, 252);

	private static readonly Brush Cream = B(byte.MaxValue, 247, 236);

	private static readonly Brush Accent = B(204, 74, 12);

	private static readonly Brush AccentBg = B(byte.MaxValue, 241, 230);

	private static readonly Brush Ok = B(21, 128, 61);

	private static readonly Brush OkBg = B(236, 253, 243);

	private static readonly Brush Bad = B(180, 35, 24);

	private static readonly Brush BadBg = B(254, 243, 242);

	private static readonly Brush Blue = B(11, 78, 162);

	private static readonly Brush BlueBg = B(238, 246, byte.MaxValue);

	private readonly StackPanel _jobList = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _shopName = new System.Windows.Controls.TextBlock
	{
		FontSize = 15.0,
		FontWeight = FontWeights.SemiBold,
		Foreground = Ink,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly System.Windows.Controls.TextBlock _shopState = new System.Windows.Controls.TextBlock
	{
		FontSize = 12.0,
		Foreground = Mut,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private readonly Grid _detail = new Grid();

	private readonly System.Windows.Controls.TextBlock _status = new System.Windows.Controls.TextBlock
	{
		FontSize = 12.5,
		Foreground = Sub,
		TextWrapping = TextWrapping.Wrap,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly Wpf.Ui.Controls.Button _print = new Wpf.Ui.Controls.Button
	{
		Content = "Print",
		MinWidth = 150.0
	};

	private readonly Wpf.Ui.Controls.Button _refuse = new Wpf.Ui.Controls.Button
	{
		Content = "Do not print",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly Wpf.Ui.Controls.Button _stop = new Wpf.Ui.Controls.Button
	{
		Content = "Stop",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private readonly Wpf.Ui.Controls.Button _setup = new Wpf.Ui.Controls.Button
	{
		Content = "Shop QR and settings"
	};

	private PdLocal _local = PdLocal.Load();

	private List<string> _printers = PrintDesk.Printers();

	private List<PdJob> _jobs = new List<PdJob>();

	private PdJob? _cur;

	private bool _busy;

	private bool _render;

	private CancellationTokenSource? _printCts;

	private readonly Dictionary<int, int> _pageAt = new Dictionary<int, int>();

	private static SolidColorBrush B(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
		((Freezable)solidColorBrush).Freeze();
		return solidColorBrush;
	}

	public static void Open(Window? owner)
	{
		if (!PrintDesk.Allowed)
		{
			return;
		}
		if (_open != null)
		{
			if (_open.WindowState == WindowState.Minimized)
			{
				_open.WindowState = WindowState.Normal;
			}
			_open.Activate();
		}
		else
		{
			_open = new PrintDeskWindow();
			_open.Show();
		}
	}

	public static void WireAlerts()
	{
		if (_alerts)
		{
			return;
		}
		_alerts = true;
		PrintDeskService.Arrived += (PdJob j) =>
		{
			try
			{
				if (PdLocal.Load().Sound)
				{
					SystemSounds.Asterisk.Play();
				}
				int num = j.Files.Sum((PdFile f) => PrintDesk.Count(f).Pages);
				if (_open == null || !_open.IsActive)
				{
					TrayIcon.Balloon("Print Desk — token " + j.Token, j.Name + " sent " + j.Files.Count + ((j.Files.Count == 1) ? " file" : " files") + " · " + num + ((num == 1) ? " page" : " pages"));
				}
			}
			catch
			{
			}
		};
	}

	public PrintDeskWindow()
	{
		Title = "Print Desk";
		Width = 1120.0;
		Height = 740.0;
		MinWidth = 880.0;
		MinHeight = 560.0;
		Background = Brushes.White;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		WindowFit.Apply(this);
		DialogKeys.Wire(this, escCloses: false);
		UseLayoutRounding = true;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(320.0)
				},
				new ColumnDefinition()
			}
		};
		Grid grid2 = new Grid
		{
			Background = Soft
		};
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition());
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0, 14.0, 16.0, 12.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "PRINT DESK",
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Accent
		});
		stackPanel.Children.Add(_shopName);
		stackPanel.Children.Add(_shopState);
		_setup.Style = (Style)Application.Current.FindResource("DlgSecondary");
		_setup.HorizontalAlignment = HorizontalAlignment.Stretch;
		_setup.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		_setup.ToolTip = "The QR poster for your counter, the shop's name on the customer's page, your printers";
		_setup.Click += (object _, RoutedEventArgs _) =>
		{
			OpenSetup();
		};
		stackPanel.Children.Add(_setup);
		grid2.Children.Add(new Border
		{
			BorderBrush = Line,
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
			Child = stackPanel
		});
		ScrollViewer element = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Content = _jobList,
			Padding = new Thickness(10.0, 8.0, 10.0, 10.0)
		};
		Grid.SetRow(element, 1);
		grid2.Children.Add(element);
		grid.Children.Add(new Border
		{
			BorderBrush = Line,
			BorderThickness = new Thickness(0.0, 0.0, 1.0, 0.0),
			Child = grid2
		});
		Grid grid3 = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition(),
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			},
			Children = { (UIElement)_detail }
		};
		_print.Style = (Style)Application.Current.FindResource("DlgPrimary");
		_refuse.Style = (Style)Application.Current.FindResource("DlgSecondary");
		_stop.Style = (Style)Application.Current.FindResource("DlgSecondary");
		_print.ToolTip = "Send these files to the printer and tell the customer's phone it is printing";
		_refuse.ToolTip = "Tell the customer this will not be printed (their phone shows your reason) and delete the files";
		_stop.ToolTip = "Stop sending pages to the printer";
		_print.Click += async (object _, RoutedEventArgs _) =>
		{
			await PrintCurrent();
		};
		_refuse.Click += async (object _, RoutedEventArgs _) =>
		{
			await RefuseCurrent();
		};
		_stop.Click += (object _, RoutedEventArgs _) =>
		{
			_printCts?.Cancel();
		};
		Grid grid4 = new Grid
		{
			Margin = new Thickness(18.0, 10.0, 18.0, 12.0)
		};
		grid4.ColumnDefinitions.Add(new ColumnDefinition());
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid4.Children.Add(_status);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(_stop);
		stackPanel2.Children.Add(_refuse);
		stackPanel2.Children.Add(_print);
		Grid.SetColumn(stackPanel2, 1);
		grid4.Children.Add(stackPanel2);
		Border element2 = new Border
		{
			BorderBrush = Line,
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Background = Soft,
			Child = grid4
		};
		Grid.SetRow(element2, 1);
		grid3.Children.Add(element2);
		Grid.SetColumn(grid3, 1);
		grid.Children.Add(grid3);
		Content = grid;
		KeyDown += async (object _, KeyEventArgs e) =>
		{
			if ((int)e.Key == 94)
			{
				e.Handled = true;
				await PrintDeskService.PollOnce();
			}
			else if ((int)e.Key == 13 && !_busy)
			{
				e.Handled = true;
				Close();
			}
			else if ((int)e.Key == 6 && (int)Keyboard.Modifiers == 2 && _print.IsEnabled)
			{
				e.Handled = true;
				await PrintCurrent();
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				Telemetry.Log("module", "printdesk");
				WireAlerts();
				PrintDeskService.Changed += OnChanged;
				PrintDeskService.Start();
				PrintDeskService.PollOnce();
				ShowEmpty("Loading…", "");
			}
		};
		Closed += (object? _, EventArgs _) =>
		{
			_open = null;
			if (!_render)
			{
				PrintDeskService.Changed -= OnChanged;
				_printCts?.Cancel();
				if (!PdLocal.Load().Listen)
				{
					PrintDeskService.Stop();
				}
				PrintDesk.ForgetAll();
			}
		};
		ShowBar();
	}

	private void OnChanged()
	{
		PdShop shop = PrintDeskService.Shop;
		if (shop != null)
		{
			_shopName.Text = ((shop.Name.Length > 0) ? shop.Name : "Your shop");
			System.Windows.Controls.TextBlock shopState = _shopState;
			string text;
			if (PrintDeskService.Error.Length > 0)
			{
				text = PrintDeskService.Error;
			}
			else
			{
				text = ((!shop.IsOn) ? "Switched off — customers cannot send files" : ("Taking files · " + shop.Link.Replace("https://", "")));
			}
			shopState.Text = text;
			_shopState.Foreground = ((PrintDeskService.Error.Length > 0 || !shop.IsOn) ? Bad : Ok);
		}
		else if (PrintDeskService.Error.Length > 0)
		{
			_shopName.Text = "Print Desk";
			_shopState.Text = PrintDeskService.Error;
			_shopState.Foreground = Bad;
		}
		RefreshList(PrintDeskService.Jobs);
	}

	private void RefreshList(List<PdJob> jobs)
	{
		_jobs = jobs;
		_jobList.Children.Clear();
		List<PdJob> list = (from j in jobs
			where j.Open
			orderby j.Id
			select j).ToList();
		List<PdJob> list2 = (from j in jobs
			where !j.Open
			orderby j.DoneUtc ?? DateTime.MinValue descending
			select j).ToList();
		_jobList.Children.Add(ListHead("WAITING" + ((list.Count > 0) ? ("  ·  " + list.Count) : "")));
		if (list.Count == 0)
		{
			_jobList.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Nobody is waiting. A file a customer sends shows here at once.",
				FontSize = 12.5,
				Foreground = Mut,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(6.0, 2.0, 6.0, 8.0)
			});
		}
		foreach (PdJob item in list)
		{
			_jobList.Children.Add(JobRow(item));
		}
		if (list2.Count > 0)
		{
			_jobList.Children.Add(ListHead("DONE TODAY  ·  " + list2.Count));
			foreach (PdJob item2 in list2)
			{
				_jobList.Children.Add(JobRow(item2));
			}
		}
		if (_cur != null)
		{
			PdJob pdJob = jobs.FirstOrDefault((PdJob j) => j.Id == _cur.Id);
			if (pdJob == null)
			{
				if (!_busy)
				{
					_cur = null;
					ShowEmpty((list.Count > 0) ? "Choose a customer on the left" : "No files waiting", EmptyHint());
				}
			}
			else if (pdJob.Status != _cur.Status && !_busy)
			{
				_cur.Status = pdJob.Status;
				_cur.By = pdJob.By;
				_cur.Why = pdJob.Why;
				ShowJob(_cur);
			}
		}
		if (_cur == null && !_busy)
		{
			if (list.Count > 0)
			{
				Select(list[0]);
			}
			else
			{
				ShowEmpty("No files waiting", EmptyHint());
			}
		}
		ShowBar();
	}

	private string EmptyHint()
	{
		PdShop shop = PrintDeskService.Shop;
		if (shop == null)
		{
			return "";
		}
		return "Customers scan your QR, or open  " + shop.Link.Replace("https://", "") + "  on their phone.\nPrint the QR poster from \"Shop QR and settings\" and put it on the counter.";
	}

	private static System.Windows.Controls.TextBlock ListHead(string t)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = t,
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Mut,
			Margin = new Thickness(6.0, 10.0, 0.0, 6.0)
		};
	}

	private UIElement JobRow(PdJob j)
	{
		bool flag = _cur?.Id == j.Id;
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		Border element = new Border
		{
			Width = 46.0,
			Height = 46.0,
			CornerRadius = new CornerRadius(11.0),
			Background = (j.Open ? AccentBg : Soft),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = j.Token.ToString(),
				FontSize = ((j.Token > 99) ? 16 : 20),
				FontWeight = FontWeights.Bold,
				Foreground = (j.Open ? Accent : Mut),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = j.Name,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		int num = j.Files.Sum((PdFile f) => PrintDesk.Count(f).Pages);
		string text = j.Files.Count + ((j.Files.Count == 1) ? " file" : " files") + " · " + num + ((num == 1) ? " page" : " pages");
		string text2 = j.Status switch
		{
			"printing" => "Printing…", 
			"done" => "Printed " + Clock(j.DoneUtc), 
			"refused" => "Not printed", 
			_ => Ago(j.SentUtc), 
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text + " · " + text2,
			FontSize = 12.0,
			Foreground = ((j.Status == "printing") ? Blue : ((j.Status == "refused") ? Bad : Mut)),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Border border = new Border
		{
			Padding = new Thickness(8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			CornerRadius = new CornerRadius(12.0),
			Cursor = Cursors.Hand,
			Child = grid,
			Background = (flag ? Brushes.White : Brushes.Transparent),
			BorderBrush = (flag ? Accent : Brushes.Transparent),
			BorderThickness = new Thickness(1.5),
			Focusable = true,
			FocusVisualStyle = null
		};
		AutomationProperties.SetName((DependencyObject)(object)border, "Token " + j.Token + ", " + j.Name + ", " + text + ", " + text2);
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			if (!_busy)
			{
				Select(j);
			}
		};
		border.KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0009: Invalid comparison between Unknown and I4
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_000e: Invalid comparison between Unknown and I4
			Key key = e.Key;
			bool flag2 = (((int)key == 6 || (int)key == 18) ? true : false);
			if (flag2 && !_busy)
			{
				e.Handled = true;
				Select(j);
			}
		};
		return border;
	}

	private static string Clock(DateTime? utc)
	{
		if (!utc.HasValue)
		{
			return "";
		}
		return utc.GetValueOrDefault().ToLocalTime().ToString("h:mm tt")
			.ToLowerInvariant();
	}

	private static string Ago(DateTime? utc)
	{
		if (utc.HasValue)
		{
			DateTime valueOrDefault = utc.GetValueOrDefault();
			TimeSpan timeSpan = DateTime.UtcNow - valueOrDefault;
			if (!(timeSpan.TotalMinutes < 1.0))
			{
				if (!(timeSpan.TotalMinutes < 60.0))
				{
					return Clock(utc);
				}
				return (int)timeSpan.TotalMinutes + " min ago";
			}
			return "just now";
		}
		return "";
	}

	private void Select(PdJob j)
	{
		_cur = new PdJob
		{
			Id = j.Id,
			Token = j.Token,
			Name = j.Name,
			Mobile = j.Mobile,
			Note = j.Note,
			Status = j.Status,
			By = j.By,
			Why = j.Why,
			SentUtc = j.SentUtc,
			DoneUtc = j.DoneUtc,
			Files = j.Files.Select((PdFile f) => new PdFile
			{
				Id = f.Id,
				Name = f.Name,
				Kind = f.Kind,
				Bytes = f.Bytes,
				Pages = f.Pages,
				Here = f.Here,
				Opts = f.Opts.Clone(),
				Printer = f.Printer
			}).ToList()
		};
		_pageAt.Clear();
		ShowJob(_cur);
		RefreshList(_jobs);
	}

	private void ShowEmpty(string title, string hint)
	{
		_detail.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center,
			MaxWidth = 460.0
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			FontSize = 20.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextAlignment = TextAlignment.Center
		});
		if (hint.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = hint,
				FontSize = 13.0,
				Foreground = Sub,
				TextWrapping = TextWrapping.Wrap,
				TextAlignment = TextAlignment.Center,
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
			});
		}
		_detail.Children.Add(stackPanel);
		ShowBar();
	}

	private void ShowJob(PdJob j)
	{
		_detail.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(18.0, 14.0, 18.0, 14.0)
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.Children.Add(new Border
		{
			MinWidth = 76.0,
			Height = 76.0,
			CornerRadius = new CornerRadius(16.0),
			Background = AccentBg,
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			Padding = new Thickness(10.0, 0.0, 10.0, 0.0),
			Child = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				Children = 
				{
					(UIElement)new System.Windows.Controls.TextBlock
					{
						Text = "TOKEN",
						FontSize = 9.5,
						FontWeight = FontWeights.SemiBold,
						Foreground = Accent,
						HorizontalAlignment = HorizontalAlignment.Center
					},
					(UIElement)new System.Windows.Controls.TextBlock
					{
						Text = j.Token.ToString(),
						FontSize = 34.0,
						FontWeight = FontWeights.Bold,
						Foreground = Accent,
						HorizontalAlignment = HorizontalAlignment.Center,
						Margin = new Thickness(0.0, -4.0, 0.0, 0.0)
					}
				}
			}
		});
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = j.Name,
			FontSize = 21.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Mobile " + Mobile(j.Mobile) + "   ·   sent " + Clock(j.SentUtc),
			FontSize = 13.0,
			Foreground = Sub,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		if (j.Note.Length > 0)
		{
			stackPanel.Children.Add(Banner("The customer wrote:  " + j.Note, Cream, Ink));
		}
		if (j.Status == "done")
		{
			stackPanel.Children.Add(Banner("Printed " + Clock(j.DoneUtc) + ". The files are deleted from storage a while after printing.", OkBg, Ok));
		}
		else if (j.Status == "refused")
		{
			stackPanel.Children.Add(Banner("Not printed" + ((j.Why.Length > 0) ? (":  " + j.Why) : "."), BadBg, Bad));
		}
		else if (j.Status == "printing" && !_busy)
		{
			stackPanel.Children.Add(Banner("Marked as printing" + (j.By.Contains('|') ? (" on " + j.By.Substring(j.By.IndexOf('|') + 1)) : "") + ". If that print failed, press Print here to send it again.", BlueBg, Blue));
		}
		foreach (PdFile file in j.Files)
		{
			stackPanel.Children.Add(FileCard(j, file));
		}
		_detail.Children.Add(new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Content = stackPanel
		});
		ShowBar();
	}

	private static string Mobile(string m)
	{
		if (m.Length != 10)
		{
			return m;
		}
		return m.Substring(0, 5) + " " + m.Substring(5);
	}

	private static Border Banner(string text, Brush bg, Brush fg)
	{
		return new Border
		{
			Background = bg,
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 13.0,
				Foreground = fg,
				TextWrapping = TextWrapping.Wrap
			}
		};
	}

	private UIElement FileCard(PdJob j, PdFile f)
	{
		bool open = j.Open && f.Here;
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(230.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		System.Windows.Controls.Image img = new System.Windows.Controls.Image
		{
			Stretch = Stretch.Uniform,
			MaxHeight = 280.0,
			SnapsToDevicePixels = true
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)img, BitmapScalingMode.HighQuality);
		System.Windows.Controls.TextBlock pvText = new System.Windows.Controls.TextBlock
		{
			Text = (f.Here ? "Loading…" : "Deleted"),
			FontSize = 12.0,
			Foreground = Mut,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			TextAlignment = TextAlignment.Center,
			Margin = new Thickness(8.0)
		};
		Border element = new Border
		{
			Background = Soft,
			BorderBrush = Line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Height = 292.0,
			Padding = new Thickness(6.0),
			Child = new Grid
			{
				Children = 
				{
					(UIElement)pvText,
					(UIElement)img
				}
			}
		};
		System.Windows.Controls.TextBlock pageLabel = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.0,
			Foreground = Sub,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 8.0, 0.0)
		};
		Wpf.Ui.Controls.Button button = Small("‹", "Previous page");
		Wpf.Ui.Controls.Button button2 = Small("›", "Next page");
		StackPanel element2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)button,
				(UIElement)pageLabel,
				(UIElement)button2
			},
			Visibility = ((!f.IsPdf || f.Pages <= 1) ? Visibility.Collapsed : Visibility.Visible)
		};
		StackPanel element3 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
			Children = 
			{
				(UIElement)element,
				(UIElement)element2
			}
		};
		grid.Children.Add(element3);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_pageAt[f.Id] = Math.Max(1, _pageAt.GetValueOrDefault(f.Id, 1) - 1);
			Paint();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			_pageAt[f.Id] = Math.Min(f.Pages, _pageAt.GetValueOrDefault(f.Id, 1) + 1);
			Paint();
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = f.Name,
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		System.Windows.Controls.TextBlock count = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			Foreground = Sub,
			Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
		};
		stackPanel.Children.Add(count);
		System.Windows.Controls.TextBlock note = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.0,
			Foreground = Bad,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(92.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		int rowNo = 0;
		ComboBox printer = new ComboBox
		{
			MinHeight = 30.0,
			FontSize = 13.0,
			ToolTip = "The printer this file goes to. Set the usual printers in \"Shop QR and settings\"."
		};
		System.Windows.Controls.TextBox cText = new System.Windows.Controls.TextBox
		{
			Text = f.Opts.Copies.ToString(),
			Width = 54.0,
			MinHeight = 30.0,
			TextAlignment = TextAlignment.Center,
			VerticalContentAlignment = VerticalAlignment.Center,
			MaxLength = 2,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			ToolTip = "How many copies of this file"
		};
		AutomationProperties.SetName((DependencyObject)(object)cText, "Copies");
		Wpf.Ui.Controls.Button button3 = Small("−", "One copy fewer");
		Wpf.Ui.Controls.Button button4 = Small("+", "One copy more");
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			SetCopies(f.Opts.Copies - 1);
		};
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			SetCopies(f.Opts.Copies + 1);
		};
		cText.LostFocus += (object _, RoutedEventArgs _) =>
		{
			SetCopies((!int.TryParse(cText.Text, out var result)) ? 1 : result);
		};
		cText.KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				e.Handled = true;
				SetCopies((!int.TryParse(cText.Text, out var result)) ? 1 : result);
			}
		};
		Row("Copies", new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)button3,
				(UIElement)cText,
				(UIElement)button4
			}
		});
		Row("Sides", Combo("Sides", new (string, string)[3]
		{
			("1", "One side"),
			("2", "Both sides — flip on the long edge (book)"),
			("2s", "Both sides — flip on the short edge (pad)")
		}, f.Opts.Sides, (string v) =>
		{
			f.Opts.Sides = v;
			Changed(repaint: false);
		}));
		bool filling;
		Row("Colour", Combo("Colour", new (string, string)[2]
		{
			("bw", "Black & white"),
			("col", "Colour")
		}, f.Opts.Colour, (string v) =>
		{
			f.Opts.Colour = v;
			RefreshPrinter();
			Changed(repaint: false);
		}));
		if (f.IsPdf && f.Pages > 1)
		{
			System.Windows.Controls.TextBox range = new System.Windows.Controls.TextBox
			{
				Text = f.Opts.Range,
				MinHeight = 30.0,
				VerticalContentAlignment = VerticalAlignment.Center,
				MaxLength = 60,
				FontSize = 13.0,
				ToolTip = "Leave empty for every page, or type pages like 1-3, 5"
			};
			AutomationProperties.SetName((DependencyObject)(object)range, "Pages to print");
			range.LostFocus += (object _, RoutedEventArgs _) =>
			{
				string text = new string(range.Text.Where((char c) =>
				{
					bool flag = char.IsDigit(c);
					if (!flag)
					{
						bool flag2 = ((c == ' ' || c == ',' || c == '-') ? true : false);
						flag = flag2;
					}
					return flag;
				}).ToArray()).Trim();
				range.Text = text;
				if (text != f.Opts.Range)
				{
					f.Opts.Range = text;
					_pageAt.Remove(f.Id);
					Changed(repaint: true);
				}
			};
			range.KeyDown += (object _, KeyEventArgs e) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Invalid comparison between Unknown and I4
				if ((int)e.Key == 6)
				{
					e.Handled = true;
					Keyboard.ClearFocus();
					FocusManager.SetFocusedElement((DependencyObject)(object)this, _print);
				}
			};
			Row("Pages", range);
		}
		Row("On the paper", Combo("How the page sits on the paper", new (string, string)[3]
		{
			("fit", "Fit the whole page on the paper"),
			("fill", "Fill the paper (edges may be cut)"),
			("real", "Actual size (100%)")
		}, f.Opts.Fit, (string v) =>
		{
			f.Opts.Fit = v;
			Changed(repaint: false);
		}));
		Wpf.Ui.Controls.Button button5 = Small("⟲", "Turn left");
		Wpf.Ui.Controls.Button button6 = Small("⟳", "Turn right");
		Wpf.Ui.Controls.Button crop = new Wpf.Ui.Controls.Button
		{
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Content = ((f.Opts.Crop == null) ? "Crop…" : "Crop: on"),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			MinHeight = 30.0,
			ToolTip = "Print only a part of the page — drag a box around it"
		};
		Wpf.Ui.Controls.Button whole = new Wpf.Ui.Controls.Button
		{
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Content = "Whole page",
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			MinHeight = 30.0,
			ToolTip = "Remove the crop and the turn",
			Visibility = ((f.Opts.Crop == null && f.Opts.Rot == 0) ? Visibility.Collapsed : Visibility.Visible)
		};
		button5.Click += (object _, RoutedEventArgs _) =>
		{
			TurnBy(270);
		};
		button6.Click += (object _, RoutedEventArgs _) =>
		{
			TurnBy(90);
		};
		crop.Click += async (object _, RoutedEventArgs _) =>
		{
			var (text, text2) = await PrintDesk.LocalAsync(j, f);
			if (text == null)
			{
				_status.Text = text2;
			}
			else
			{
				double[] array = PdCropWindow.Ask(this, text, f, Math.Clamp(_pageAt.GetValueOrDefault(f.Id, 1), 1, f.Pages));
				if (array != null)
				{
					f.Opts.Crop = ((array.Length == 4) ? array : null);
					crop.Content = ((f.Opts.Crop == null) ? "Crop…" : "Crop: on");
					whole.Visibility = ((f.Opts.Crop == null && f.Opts.Rot == 0) ? Visibility.Collapsed : Visibility.Visible);
					Changed(repaint: true);
				}
			}
		};
		whole.Click += (object _, RoutedEventArgs _) =>
		{
			f.Opts.Crop = null;
			f.Opts.Rot = 0;
			crop.Content = "Crop…";
			whole.Visibility = Visibility.Collapsed;
			Changed(repaint: true);
		};
		Row("Turn / crop", new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)button5,
				(UIElement)button6,
				(UIElement)crop,
				(UIElement)whole
			}
		});
		AutomationProperties.SetName((DependencyObject)(object)printer, "Printer");
		filling = false;
		RefreshPrinter();
		printer.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!filling && printer.SelectedItem is string printer2)
			{
				f.Printer = printer2;
				PdFile pdFile = PrintDeskService.Jobs.SelectMany((PdJob x) => x.Files).FirstOrDefault((PdFile x) => x.Id == f.Id);
				if (pdFile != null)
				{
					pdFile.Printer = printer2;
				}
				Summary();
			}
		};
		Row("Printer", printer);
		stackPanel.Children.Add(grid2);
		stackPanel.Children.Add(note);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Summary();
		Paint();
		return new Border
		{
			BorderBrush = Line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(14.0),
			Padding = new Thickness(14.0),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Background = Brushes.White,
			Child = grid
		};
		void Changed(bool repaint)
		{
			Summary();
			if (repaint)
			{
				Paint();
			}
			if (!_render)
			{
				PrintDesk.SaveOptsAsync(f);
			}
		}
		void Paint()
		{
			if (!f.Here || _render)
			{
				if (_render)
				{
					pvText.Text = f.Name;
				}
			}
			else
			{
				int page = Math.Clamp(_pageAt.GetValueOrDefault(f.Id, PrintDesk.Pages(f.Opts.Range, f.Pages)[0]), 1, f.Pages);
				_pageAt[f.Id] = page;
				pageLabel.Text = "Page " + page + " of " + f.Pages;
				PdOpts o = f.Opts.Clone();
				Task.Run(async () =>
				{
					var (text, err) = await PrintDesk.LocalAsync(j, f);
					if (text == null)
					{
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
						{
							pvText.Text = err;
							img.Source = null;
						}), Array.Empty<object>());
						return;
					}
					try
					{
						using SKBitmap b = PrintDesk.Shaped(PrintDesk.RawPage(text, f.IsPdf, page, 110, 1100), o);
						BitmapSource src = PrintDesk.ToWpf(b);
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
						{
							img.Source = src;
							pvText.Text = "";
						}), Array.Empty<object>());
					}
					catch
					{
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
						{
							pvText.Text = "This file cannot be shown. It may be damaged.";
							img.Source = null;
						}), Array.Empty<object>());
					}
				});
			}
		}
		void RefreshPrinter()
		{
			filling = true;
			printer.Items.Clear();
			foreach (string printer3 in _printers)
			{
				printer.Items.Add(printer3);
			}
			string text = PrintDesk.PrinterFor(f, _local, _printers);
			printer.SelectedItem = ((text.Length > 0) ? text : null);
			filling = false;
		}
		void Row(string label, FrameworkElement control)
		{
			grid2.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			System.Windows.Controls.TextBlock element4 = new System.Windows.Controls.TextBlock
			{
				Text = label,
				FontSize = 12.5,
				Foreground = Sub,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			Grid.SetRow(element4, rowNo);
			grid2.Children.Add(element4);
			control.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
			control.IsEnabled = open;
			Grid.SetRow(control, rowNo);
			Grid.SetColumn(control, 1);
			grid2.Children.Add(control);
			rowNo++;
		}
		void SetCopies(int n)
		{
			f.Opts.Copies = Math.Clamp(n, 1, 99);
			cText.Text = f.Opts.Copies.ToString();
			Changed(repaint: false);
		}
		void Summary()
		{
			var (num, num2) = PrintDesk.Count(f);
			count.Text = (f.IsPdf ? ("PDF · " + f.Pages + ((f.Pages == 1) ? " page" : " pages")) : "Photo") + "   →   prints " + num + ((num == 1) ? " page" : " pages") + " on " + num2 + ((num2 == 1) ? " sheet" : " sheets");
			string text = PrintDesk.PrinterFor(f, _local, _printers);
			string text2 = "";
			if (text.Length == 0)
			{
				text2 = "No printer is installed on this PC.";
			}
			else if (!_render)
			{
				(bool, bool, bool) tuple2 = PrintDesk.Can(text);
				if (f.Opts.Sides != "1" && !tuple2.Item2 && PrintDesk.Pages(f.Opts.Range, f.Pages).Count > 1)
				{
					text2 = "\"" + text + "\" cannot print both sides by itself — this will come out on one side.";
				}
			}
			note.Text = text2;
			note.Visibility = ((text2.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
			ShowBar();
		}
		void TurnBy(int deg)
		{
			double[] crop2 = f.Opts.Crop;
			if (crop2 != null && crop2.Length == 4)
			{
				f.Opts.Crop = ((deg != 90) ? new double[4]
				{
					crop2[1],
					1.0 - crop2[0] - crop2[2],
					crop2[3],
					crop2[2]
				} : new double[4]
				{
					1.0 - crop2[1] - crop2[3],
					crop2[0],
					crop2[3],
					crop2[2]
				});
			}
			f.Opts.Rot = (f.Opts.Rot + deg) % 360;
			whole.Visibility = Visibility.Visible;
			Changed(repaint: true);
		}
	}

	private static Wpf.Ui.Controls.Button Small(string glyph, string tip)
	{
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = glyph,
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Width = 34.0,
			MinWidth = 0.0,
			MinHeight = 30.0,
			Padding = new Thickness(0.0),
			FontSize = 15.0,
			ToolTip = tip,
			Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
		};
		AutomationProperties.SetName((DependencyObject)(object)button, tip);
		return button;
	}

	private static ComboBox Combo(string name, (string Value, string Text)[] items, string value, Action<string> set)
	{
		ComboBox c = new ComboBox
		{
			MinHeight = 30.0,
			FontSize = 13.0,
			ToolTip = name
		};
		AutomationProperties.SetName((DependencyObject)(object)c, name);
		for (int i = 0; i < items.Length; i++)
		{
			(string, string) tuple = items[i];
			ItemCollection items2 = c.Items;
			ComboBoxItem comboBoxItem = new ComboBoxItem
			{
				Content = tuple.Item2
			};
			(comboBoxItem.Tag, _) = tuple;
			items2.Add(comboBoxItem);
		}
		c.SelectedIndex = Math.Max(0, Array.FindIndex(items, ((string Value, string Text) tuple3) => tuple3.Value == value));
		c.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (c.SelectedItem is ComboBoxItem { Tag: string tag })
			{
				set(tag);
			}
		};
		return c;
	}

	private void ShowBar()
	{
		PdJob cur = _cur;
		bool flag = cur != null && cur.Open && _cur.Files.Any((PdFile f) => f.Here) && !_busy;
		_print.IsEnabled = flag && _printers.Count > 0;
		_refuse.IsEnabled = flag;
		Wpf.Ui.Controls.Button refuse = _refuse;
		cur = _cur;
		refuse.Visibility = ((cur == null || !cur.Open || _busy) ? Visibility.Collapsed : Visibility.Visible);
		Wpf.Ui.Controls.Button print = _print;
		cur = _cur;
		print.Visibility = ((cur == null || !cur.Open) ? Visibility.Collapsed : Visibility.Visible);
		_stop.Visibility = ((!_busy) ? Visibility.Collapsed : Visibility.Visible);
		if (_busy)
		{
			return;
		}
		PdJob cur2 = _cur;
		if (cur2 != null && cur2.Open)
		{
			int num = cur2.Files.Sum((PdFile f) => PrintDesk.Count(f).Pages);
			int num2 = cur2.Files.Sum((PdFile f) => PrintDesk.Count(f).Sheets);
			_print.Content = "Print " + num2 + ((num2 == 1) ? " sheet" : " sheets");
			_status.Text = ((_printers.Count == 0) ? "No printer is installed on this PC — add one in Windows first." : ("Token " + cur2.Token + " · " + num + ((num == 1) ? " page" : " pages") + " on " + num2 + ((num2 == 1) ? " sheet" : " sheets") + ". Take the payment at the counter."));
			_status.Foreground = ((_printers.Count == 0) ? Bad : Sub);
		}
		else if (_cur == null)
		{
			_status.Text = "";
		}
	}

	private async Task PrintCurrent()
	{
		PdJob j = _cur;
		if (j == null || !j.Open || _busy)
		{
			return;
		}
		_printers = PrintDesk.Printers();
		List<PdFile> files = j.Files.Where((PdFile pdFile) => pdFile.Here).ToList();
		if (files.Count == 0 || _printers.Count == 0)
		{
			ShowBar();
			return;
		}
		_busy = true;
		ShowBar();
		_printCts = new CancellationTokenSource();
		CancellationToken ct = _printCts.Token;
		_status.Foreground = Blue;
		_status.Text = "Getting ready…";
		string text = await PrintDesk.TakeAsync(j.Id);
		if (text.Length > 0)
		{
			Fail(text);
			return;
		}
		j.Status = "printing";
		List<string> notes = new List<string>();
		int sheets = 0;
		int n = 0;
		foreach (PdFile f in files)
		{
			n++;
			string head = ((files.Count > 1) ? ("File " + n + " of " + files.Count + ": ") : "");
			_status.Text = head + "fetching…";
			var (path, e1) = await PrintDesk.LocalAsync(j, f, ct);
			if (path == null)
			{
				await PrintDesk.ReleaseAsync(j.Id);
				j.Status = "waiting";
				Fail(e1);
				return;
			}
			string printer = PrintDesk.PrinterFor(f, _local, _printers);
			_status.Text = head + "sending to " + printer + "…";
			PrintDesk.PrintResult r = await Task.Run(() => PrintDesk.Print(path, f, printer, _local.Paper, "PrintJi token " + j.Token + " " + j.Name, (int at, int of) =>
			{
				((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
				{
					if (_busy)
					{
						_status.Text = head + "page " + at + " of " + of + " → " + printer;
					}
				}), Array.Empty<object>());
			}, ct));
			if (!r.Ok)
			{
				await PrintDesk.ReleaseAsync(j.Id);
				j.Status = "waiting";
				Fail(((n > 1) ? "The earlier files were sent. " : "") + r.Error);
				return;
			}
			sheets += r.Sheets;
			if (r.Note.Length > 0)
			{
				notes.Add(r.Note);
			}
		}
		text = await PrintDesk.DoneAsync(j.Id);
		PrintDesk.Forget(j.Id);
		_busy = false;
		_printCts = null;
		j.Status = "done";
		j.DoneUtc = DateTime.UtcNow;
		ShowJob(j);
		_status.Foreground = ((notes.Count > 0) ? Bad : Ok);
		_status.Text = "Token " + j.Token + " sent to the printer — " + sheets + ((sheets == 1) ? " sheet" : " sheets") + ". " + string.Join(" ", notes.Distinct()) + ((text.Length > 0) ? (" (The customer's phone was not told: " + text + ")") : "");
		string done = _status.Text;
		Brush doneBrush = _status.Foreground;
		await PrintDeskService.PollOnce();
		_cur = null;
		RefreshList(PrintDeskService.Jobs);
		_status.Text = done;
		_status.Foreground = doneBrush;
		void Fail(string why)
		{
			_busy = false;
			_printCts = null;
			if (_cur != null)
			{
				ShowJob(_cur);
			}
			_status.Foreground = Bad;
			_status.Text = why;
		}
	}

	private async Task RefuseCurrent()
	{
		PdJob j = _cur;
		if (j == null || !j.Open || _busy)
		{
			return;
		}
		string text = PdAskWindow.Ask(this, "Do not print token " + j.Token + "?", "The customer's phone shows this reason, and the files are deleted.", new string[4] { "File is not clear — please send it again", "Please come to the counter", "This cannot be printed here", "Sent by mistake" });
		if (text != null)
		{
			_busy = true;
			ShowBar();
			_status.Text = "Telling the customer…";
			string text2 = await PrintDesk.RefuseAsync(j.Id, text);
			_busy = false;
			if (text2.Length > 0)
			{
				_status.Foreground = Bad;
				_status.Text = text2;
				ShowBar();
			}
			else
			{
				PrintDesk.Forget(j.Id);
				_cur = null;
				await PrintDeskService.PollOnce();
			}
		}
	}

	private void OpenSetup()
	{
		PdShop shop = PrintDeskService.Shop;
		if (shop == null)
		{
			_status.Foreground = Bad;
			_status.Text = ((PrintDeskService.Error.Length > 0) ? PrintDeskService.Error : "Still connecting — try again in a moment.");
		}
		else if (new PdSetupWindow(shop, _local, _printers)
		{
			Owner = this
		}.ShowDialog() == true)
		{
			_local = PdLocal.Load();
			_printers = PrintDesk.Printers();
			PrintDeskService.PollOnce();
			if (_cur != null)
			{
				ShowJob(_cur);
			}
		}
	}

	internal static PrintDeskWindow ForRender(bool empty = false)
	{
		PrintDeskWindow printDeskWindow = new PrintDeskWindow
		{
			_render = true
		};
		printDeskWindow._printers = new List<string> { "HP LaserJet M1136 MFP", "EPSON L3250 Series" };
		printDeskWindow._local = new PdLocal
		{
			BwPrinter = "HP LaserJet M1136 MFP",
			ColPrinter = "EPSON L3250 Series"
		};
		printDeskWindow._shopName.Text = "Sharma Cyber Cafe";
		printDeskWindow._shopState.Text = "Taking files · printji.in/p/K7M4QX";
		printDeskWindow._shopState.Foreground = Ok;
		DateTime utcNow = DateTime.UtcNow;
		List<PdJob> jobs = (empty ? new List<PdJob>() : new List<PdJob>
		{
			new PdJob
			{
				Id = 3,
				Token = 12,
				Name = "Ramesh Kumar",
				Mobile = "9000000011",
				Note = "Aadhaar dono taraf ek page par",
				Status = "waiting",
				SentUtc = utcNow.AddMinutes(-2.0),
				Files = 
				{
					new PdFile
					{
						Id = 31,
						Name = "aadhaar.pdf",
						Pages = 2,
						Opts = new PdOpts
						{
							Copies = 2,
							Sides = "2"
						}
					},
					new PdFile
					{
						Id = 32,
						Name = "photo.jpg",
						Kind = "jpg",
						Opts = new PdOpts
						{
							Colour = "col",
							Copies = 4
						}
					}
				}
			},
			new PdJob
			{
				Id = 4,
				Token = 13,
				Name = "Sunita Devi",
				Mobile = "9000000012",
				Status = "waiting",
				SentUtc = utcNow.AddMinutes(-1.0),
				Files = 
				{
					new PdFile
					{
						Id = 41,
						Name = "form 16.pdf",
						Pages = 6
					}
				}
			},
			new PdJob
			{
				Id = 2,
				Token = 11,
				Name = "Imran",
				Mobile = "9000000013",
				Status = "done",
				SentUtc = utcNow.AddMinutes(-20.0),
				DoneUtc = utcNow.AddMinutes(-18.0),
				Files = 
				{
					new PdFile
					{
						Id = 21,
						Name = "ticket.pdf",
						Pages = 1,
						Here = false
					}
				}
			}
		});
		printDeskWindow.RefreshList(jobs);
		if (empty)
		{
			printDeskWindow.ShowEmpty("No files waiting", "Customers scan your QR, or open  printji.in/p/K7M4QX  on their phone.\nPrint the QR poster from \"Shop QR and settings\" and put it on the counter.");
		}
		return printDeskWindow;
	}
}
