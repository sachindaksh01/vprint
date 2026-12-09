using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class FeedbackWindow : Window, IComponentConnector
{
	internal static readonly (string Id, string Name)[] Parts = new (string, string)[26]
	{
		("", "The whole app / not sure"),
		("nup", "N-up"),
		("cutstack", "Cut stack"),
		("booklet", "Booklet"),
		("dutchcut", "Dutch cut"),
		("gangup", "Gang up"),
		("vdp", "VDP"),
		("dieline", "Dieline"),
		("aifix", "AI Fix"),
		("borderfit", "Border Fit"),
		("estimate", "Estimate"),
		("pdftool", "PDF Tools"),
		("shrink", "Shrink PDF"),
		("sidebind", "Side Binding"),
		("pdfedit", "PDF Editor"),
		("plate", "Plate"),
		("presscheck", "Press Check"),
		("chat", "PrintJi Chat"),
		("printdesk", "Print Desk"),
		("custnotes", "Customer Notes"),
		("ledger", "Ledger"),
		("tasks", "Tasks"),
		("phones", "Phones"),
		("presets", "Presets & right-click jobs"),
		("help", "Help & guides"),
		("update", "Installing & updates")
	};

	private string? _file;

	private CancellationTokenSource? _cts;

	private bool _sending;

	private List<FeedbackClient.Report>? _reports;

	private bool _render;

	private (string Text, bool Good)? Banner;

	private static readonly Dictionary<string, (string Text, Color Fg, Color Bg)> Status = new Dictionary<string, (string, Color, Color)>
	{
		["new"] = ("Received", Color.FromRgb(94, 94, 100), Color.FromRgb(238, 238, 241)),
		["seen"] = ("Seen", Color.FromRgb(194, 65, 12), Color.FromRgb(byte.MaxValue, 241, 230)),
		["working"] = ("Working on it", Color.FromRgb(178, 94, 0), Color.FromRgb(byte.MaxValue, 241, 222)),
		["fixed"] = ("Fixed", Color.FromRgb(30, 127, 59), Color.FromRgb(227, 246, 232)),
		["closed"] = ("Closed", Color.FromRgb(94, 94, 100), Color.FromRgb(238, 238, 241))
	};

	private string ModuleId => ((ModuleCombo.SelectedItem as ComboBoxItem)?.Tag as string) ?? "";

	public FeedbackWindow(string module)
	{
		FeedbackWindow feedbackWindow = this;
		InitializeComponent();
		WindowFit.Apply(this);
		(string, string)[] parts = Parts;
		for (int i = 0; i < parts.Length; i++)
		{
			(string, string) tuple = parts[i];
			ItemCollection items = ModuleCombo.Items;
			ComboBoxItem comboBoxItem = new ComboBoxItem
			{
				Content = tuple.Item2
			};
			(comboBoxItem.Tag, _) = tuple;
			items.Add(comboBoxItem);
		}
		int val = Array.FindIndex(Parts, ((string Id, string Name) p) => p.Id == ((module == "help") ? "help" : module));
		ModuleCombo.SelectedIndex = Math.Max(0, val);
		MsgBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			feedbackWindow.Refresh();
		};
		ConsentCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			feedbackWindow.Refresh();
		};
		ConsentCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			feedbackWindow.Refresh();
		};
		ChooseFileBtn.Click += (object _, RoutedEventArgs _) =>
		{
			feedbackWindow.ChooseFile();
		};
		RemoveFileBtn.Click += (object _, RoutedEventArgs _) =>
		{
			feedbackWindow.SetFile(null);
		};
		CancelBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (feedbackWindow._sending)
			{
				feedbackWindow._cts?.Cancel();
			}
			else
			{
				feedbackWindow.Close();
			}
		};
		SendBtn.Click += async (object _, RoutedEventArgs _) =>
		{
			await feedbackWindow.Send();
		};
		TabNew.Click += (object _, RoutedEventArgs _) =>
		{
			feedbackWindow.ShowTab(mine: false);
		};
		TabMine.Click += (object _, RoutedEventArgs _) =>
		{
			feedbackWindow.ShowTab(mine: true);
		};
		WhatSentLink.Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				new PrivacyWindow().OwnedBy(feedbackWindow).ShowDialog();
			}
			catch
			{
			}
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (feedbackWindow._sending)
			{
				e.Cancel = true;
				feedbackWindow._cts?.Cancel();
			}
		};
		DialogKeys.Wire(this);
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			if (!feedbackWindow._render)
			{
				feedbackWindow.MsgBox.Focus();
				await feedbackWindow.LoadReports(show: false);
			}
		};
		Refresh();
	}

	private void Refresh()
	{
		int length = MsgBox.Text.Length;
		bool flag = _file != null && ConsentCheck.IsChecked != true;
		System.Windows.Controls.TextBlock countText = CountText;
		string text;
		if (_sending)
		{
			text = "";
		}
		else
		{
			text = (flag ? "Tick the box to share the file — or remove it" : $"{length} / 2000");
		}
		countText.Text = text;
		SendBtn.IsEnabled = !_sending && MsgBox.Text.Trim().Length >= 3 && !flag;
	}

	private void ShowTab(bool mine)
	{
		TabNew.Appearance = (mine ? ControlAppearance.Secondary : ControlAppearance.Primary);
		TabMine.Appearance = ((!mine) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		NewPanel.Visibility = (mine ? Visibility.Collapsed : Visibility.Visible);
		MinePanel.Visibility = ((!mine) ? Visibility.Collapsed : Visibility.Visible);
		SendBtn.Visibility = (mine ? Visibility.Collapsed : Visibility.Visible);
		CountText.Visibility = (mine ? Visibility.Collapsed : Visibility.Visible);
		Wpf.Ui.Controls.Button cancelBtn = CancelBtn;
		string content;
		if (mine)
		{
			content = "Close";
		}
		else
		{
			content = (_sending ? "Stop" : "Cancel");
		}
		cancelBtn.Content = content;
		if (mine && !_render)
		{
			LoadReports(show: true);
		}
	}

	private void ChooseFile()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "Choose the file that shows the problem",
			Filter = "Files that show the problem|*.pdf;*.cdr;*.ai;*.eps;*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.svg;*.dxf;*.csv;*.xlsx;*.svdp|All files|*.*"
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			SetFile(openFileDialog.FileName);
		}
	}

	private async void SetFile(string? path, FileProps? props = null)
	{
		_file = path;
		ConsentCheck.IsChecked = false;
		bool flag = path != null;
		ConsentBox.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		RemoveFileBtn.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		ChooseFileBtn.Content = (flag ? "Change…" : "Choose file…");
		FileGlyph.Text = (flag ? "\ue8a5" : "\ue723");
		if (!flag)
		{
			FileTitle.Text = "No file attached";
			FileSub.Text = "Only if you want to. A PDF, image or CorelDRAW file, up to 150 MB.";
			FileSub.Foreground = (Brush)FindResource("TextTertiary");
			Refresh();
			return;
		}
		FileTitle.Text = Path.GetFileName(path);
		FileSub.Text = "Reading…";
		Refresh();
		FileProps fileProps = props;
		if ((object)fileProps == null)
		{
			fileProps = await Task.Run(() => FileProps.Of(path));
		}
		FileProps fileProps2 = fileProps;
		if ((object)_file != path)
		{
			return;
		}
		long num = fileProps2?.Bytes ?? 0;
		if (num > 157286400)
		{
			FileSub.Text = Size(num) + " — too big to send. Files up to 150 MB. Use Shrink PDF, or send a few pages that show the problem.";
			FileSub.Foreground = new SolidColorBrush(Color.FromRgb(215, 0, 21));
			ConsentBox.Visibility = Visibility.Collapsed;
			_file = null;
			RemoveFileBtn.Visibility = Visibility.Visible;
			Refresh();
			return;
		}
		FileSub.Foreground = (Brush)FindResource("TextTertiary");
		FileSub.Text = (((object)fileProps2 == null) ? "" : string.Join(" · ", new string[4]
		{
			fileProps2.Kind.ToUpperInvariant(),
			Size(fileProps2.Bytes),
			(fileProps2.Pages > 0) ? (fileProps2.Pages + ((fileProps2.Pages == 1) ? " page" : " pages")) : "",
			(fileProps2.PageWmm > 0) ? $"{fileProps2.PageWmm} × {fileProps2.PageHmm} mm" : ""
		}.Where((string s) => s.Length > 0)));
		ConsentText.Text = "I choose to share “" + Path.GetFileName(path) + "” with Sunder AI Labs so they can find and fix this problem.";
	}

	private static string Size(long b)
	{
		if (b >= 1048576)
		{
			return $"{(double)b / 1048576.0:0.#} MB";
		}
		return $"{Math.Max(1L, b / 1024)} KB";
	}

	private async Task Send()
	{
		string text = MsgBox.Text.Trim();
		if (text.Length < 3)
		{
			MsgBox.Focus();
		}
		else if (_file == null || ConsentCheck.IsChecked == true)
		{
			_sending = true;
			_cts = new CancellationTokenSource();
			System.Windows.Controls.TextBox msgBox = MsgBox;
			ComboBox moduleCombo = ModuleCombo;
			Wpf.Ui.Controls.Button chooseFileBtn = ChooseFileBtn;
			Wpf.Ui.Controls.Button removeFileBtn = RemoveFileBtn;
			bool flag = (ConsentCheck.IsEnabled = false);
			bool flag3 = (removeFileBtn.IsEnabled = flag);
			bool flag5 = (chooseFileBtn.IsEnabled = flag3);
			bool isEnabled = (moduleCombo.IsEnabled = flag5);
			msgBox.IsEnabled = isEnabled;
			CancelBtn.Content = ((_file == null) ? "Cancel" : "Stop");
			SendingPanel.Visibility = Visibility.Visible;
			SendingText.Text = ((_file == null) ? "Sending the report…" : "Sending the report, then the file…");
			SendBar.IsIndeterminate = true;
			SendingPct.Text = "";
			Refresh();
			Progress<double> progress = new Progress<double>((double v) =>
			{
				SendBar.IsIndeterminate = false;
				SendBar.Value = v;
				SendingText.Text = "Uploading the file…";
				SendingPct.Text = $"{v * 100.0:0}%";
			});
			FeedbackClient.SendResult sendResult;
			try
			{
				sendResult = await FeedbackClient.SendAsync(ModuleId, text, _file, ConsentCheck.IsChecked == true, progress, _cts.Token);
			}
			catch (Exception ex)
			{
				sendResult = new FeedbackClient.SendResult(Ok: false, 0, "The report could not be sent — " + PrivacyGuard.Clean(ex.Message, 80));
			}
			_sending = false;
			System.Windows.Controls.TextBox msgBox2 = MsgBox;
			ComboBox moduleCombo2 = ModuleCombo;
			Wpf.Ui.Controls.Button chooseFileBtn2 = ChooseFileBtn;
			Wpf.Ui.Controls.Button removeFileBtn2 = RemoveFileBtn;
			flag = (ConsentCheck.IsEnabled = true);
			flag3 = (removeFileBtn2.IsEnabled = flag);
			flag5 = (chooseFileBtn2.IsEnabled = flag3);
			isEnabled = (moduleCombo2.IsEnabled = flag5);
			msgBox2.IsEnabled = isEnabled;
			SendingPanel.Visibility = Visibility.Collapsed;
			CancelBtn.Content = "Cancel";
			Refresh();
			if (!sendResult.Ok)
			{
				PromptWindow.Info(this, "Not sent", sendResult.Error);
				return;
			}
			if (sendResult.Queued)
			{
				PromptWindow.Info(this, "Saved", "There is no internet right now. Your report is saved on this PC and goes to Sunder AI Labs as soon as it is online.");
				Close();
				return;
			}
			MsgBox.Text = "";
			SetFile(null);
			Banner = ((sendResult.Error.Length > 0) ? (sendResult.Error, false) : ($"Sent — report #{sendResult.Id}{(sendResult.FileSent ? " with your file" : "")}. The reply will show here.", true));
			ShowTab(mine: true);
		}
	}

	private async Task LoadReports(bool show)
	{
		List<FeedbackClient.Report> list = (_reports = await FeedbackClient.ListAsync());
		int num = ((list != null) ? Enumerable.Count(list, (FeedbackClient.Report x) => x.ReplyNew) : 0);
		ReplyBadge.Visibility = ((num <= 0) ? Visibility.Collapsed : Visibility.Visible);
		ReplyBadgeText.Text = num.ToString(CultureInfo.InvariantCulture);
		if (!show)
		{
			return;
		}
		Fill(list);
		if (num <= 0)
		{
			return;
		}
		foreach (FeedbackClient.Report item in list.Where((FeedbackClient.Report x) => x.ReplyNew))
		{
			FeedbackClient.SeenAsync(item.Id);
		}
		ReplyBadge.Visibility = Visibility.Collapsed;
	}

	private void Fill(List<FeedbackClient.Report>? list)
	{
		ReportsList.Children.Clear();
		(string, bool)? banner = Banner;
		if (banner.HasValue)
		{
			(string, bool) valueOrDefault = banner.GetValueOrDefault();
			ReportsList.Children.Add(new Border
			{
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Background = new SolidColorBrush(valueOrDefault.Item2 ? Color.FromArgb(22, 52, 199, 89) : Color.FromArgb(22, byte.MaxValue, 149, 0)),
				BorderBrush = new SolidColorBrush(valueOrDefault.Item2 ? Color.FromArgb(64, 52, 199, 89) : Color.FromArgb(64, byte.MaxValue, 149, 0)),
				BorderThickness = new Thickness(1.0),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = valueOrDefault.Item1,
					TextWrapping = TextWrapping.Wrap,
					FontSize = 12.5,
					Foreground = (Brush)FindResource("TextPrimary")
				}
			});
		}
		if (list == null)
		{
			MineEmpty.Text = "Your reports cannot be loaded right now — check the internet and open this tab again.";
			MineEmpty.Visibility = Visibility.Visible;
			return;
		}
		MineEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		MineEmpty.Text = "No reports from this licence yet.\nWhen you send one, our reply shows up here.";
		foreach (FeedbackClient.Report item in list)
		{
			ReportsList.Children.Add(Card(item));
		}
	}

	private static string Day(DateTime utc)
	{
		return utc.ToLocalTime().ToString("d MMM yyyy, h:mm tt", CultureInfo.InvariantCulture);
	}

	private FrameworkElement Card(FeedbackClient.Report r)
	{
		Brush foreground = (Brush)FindResource("TextTertiary");
		Brush foreground2 = (Brush)FindResource("TextPrimary");
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			Foreground = foreground2,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.Inlines.Add(new Run($"#{r.Id}")
		{
			FontWeight = FontWeights.SemiBold
		});
		textBlock.Inlines.Add(new Run("  ·  " + ((r.ModuleName.Length > 0) ? r.ModuleName : "The whole app"))
		{
			FontWeight = FontWeights.SemiBold
		});
		textBlock.Inlines.Add(new Run("  ·  " + Day(r.CreatedUtc))
		{
			Foreground = foreground
		});
		grid.Children.Add(textBlock);
		(string, Color, Color) tuple = (Status.TryGetValue(r.Status, out (string, Color, Color) value) ? value : Status["new"]);
		Border element = new Border
		{
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			Background = new SolidColorBrush(tuple.Item3),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new System.Windows.Controls.TextBlock
			{
				Text = tuple.Item1,
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(tuple.Item2)
			}
		};
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = r.Text,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Foreground = (Brush)FindResource("TextSecondary"),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			MaxHeight = 72.0,
			TextTrimming = TextTrimming.WordEllipsis,
			LineHeight = 18.0
		});
		if (r.Reply.Length > 0)
		{
			StackPanel stackPanel2 = new StackPanel();
			UIElementCollection children = stackPanel2.Children;
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock();
			DateTime? repliedUtc = r.RepliedUtc;
			string text;
			if (repliedUtc.HasValue)
			{
				DateTime valueOrDefault = repliedUtc.GetValueOrDefault();
				text = " · " + Day(valueOrDefault);
			}
			else
			{
				text = "";
			}
			textBlock2.Text = "Sunder AI Labs replied" + text + (r.ReplyNew ? "  ·  NEW" : "");
			textBlock2.FontSize = 11.5;
			textBlock2.FontWeight = FontWeights.SemiBold;
			textBlock2.Foreground = (Brush)FindResource("AccentText");
			children.Add(textBlock2);
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = r.Reply,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5,
				Foreground = foreground2,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
				LineHeight = 18.0
			});
			stackPanel.Children.Add(new Border
			{
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(12.0, 8.0, 12.0, 9.0),
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
				Background = new SolidColorBrush(Color.FromRgb(byte.MaxValue, 244, 236)),
				BorderBrush = new SolidColorBrush(Color.FromArgb(38, 242, 107, 29)),
				BorderThickness = new Thickness(1.0),
				Child = stackPanel2
			});
		}
		if (r.FileName.Length > 0)
		{
			Grid grid2 = new Grid
			{
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			};
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition());
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "\ue8a5",
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 13.0,
				Foreground = foreground,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			});
			bool flag = r.FileKeptUntil.Length > 0 && !r.FileDeleted;
			string text2 = (DateTime.TryParse(r.FileKeptUntil, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) ? result.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : r.FileKeptUntil);
			System.Windows.Controls.TextBlock textBlock3 = new System.Windows.Controls.TextBlock
			{
				FontSize = 12.0,
				VerticalAlignment = VerticalAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock3.Inlines.Add(new Run(r.FileName)
			{
				Foreground = foreground2
			});
			textBlock3.Inlines.Add(new Run(flag ? ("  ·  deleted on its own on " + text2) : (r.FileDeleted ? "  ·  deleted" : "  ·  did not arrive"))
			{
				Foreground = foreground
			});
			Grid.SetColumn(textBlock3, 1);
			grid2.Children.Add(textBlock3);
			if (flag)
			{
				Wpf.Ui.Controls.Button del = new Wpf.Ui.Controls.Button
				{
					Content = "Delete file now",
					Style = (Style)FindResource("DlgSecondary"),
					Height = 26.0,
					MinWidth = 0.0,
					FontSize = 12.0,
					Padding = new Thickness(10.0, 0.0, 10.0, 0.0),
					Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
				};
				del.Click += async (object _, RoutedEventArgs _) =>
				{
					if (PromptWindow.Ask(this, "Delete the file you sent?", "“" + r.FileName + "” will be deleted from Sunder AI Labs' storage now. Your report and our reply stay.", "Delete file", "Keep it"))
					{
						del.IsEnabled = false;
						if (await FeedbackClient.DropAsync(r.Id))
						{
							await LoadReports(show: true);
						}
						else
						{
							del.IsEnabled = true;
							PromptWindow.Info(this, "Not deleted", "The file could not be deleted right now — check the internet and try again.");
						}
					}
				};
				Grid.SetColumn(del, 2);
				grid2.Children.Add(del);
			}
			stackPanel.Children.Add(grid2);
		}
		return new Border
		{
			Style = (Style)FindResource("GroupCard"),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Child = stackPanel
		};
	}

	internal static FeedbackWindow ForRender(bool mine, string? samplePdf = null)
	{
		FeedbackWindow feedbackWindow = new FeedbackWindow("pdftool")
		{
			_render = true
		};
		if (!mine)
		{
			feedbackWindow.MsgBox.Text = "Merging 3 files of 2000+ pages: the preview takes very long and the save stops at 80%. The same files open fine one by one.";
			if (samplePdf != null)
			{
				feedbackWindow.SetFile(samplePdf, new FileProps("pdf", 48300000L, 2140, 210, 297, Mixed: false, "1.6", "CorelDRAW 2024 (64-Bit)", Encrypted: false, "x"));
				feedbackWindow.ConsentCheck.IsChecked = true;
			}
			return feedbackWindow;
		}
		DateTime utcNow = DateTime.UtcNow;
		List<FeedbackClient.Report> list = (feedbackWindow._reports = new List<FeedbackClient.Report>
		{
			new FeedbackClient.Report(214, "pdftool", "PDF Tools", "Merging 3 files of 2000+ pages: the preview takes very long and the save stops at 80%. The same files open fine one by one.", "working", "Thank you — your file showed it: the third file has 2,140 pages of different sizes. A fix is in the next update; meanwhile merge the first two, then add the third.", utcNow.AddHours(-3.0), ReplyNew: true, "diary_2026_merged.pdf", utcNow.AddDays(29.0).ToString("yyyy-MM-dd"), FileDeleted: false, utcNow.AddDays(-1.0)),
			new FeedbackClient.Report(197, "dieline", "Dieline", "Tuck-end box: the glue flap should be 15 mm, not 12 mm, for our machine.", "fixed", "Done in 7.4.0 — the glue flap width is now a setting under Global.", utcNow.AddDays(-9.0), ReplyNew: false, "", "", FileDeleted: false, utcNow.AddDays(-12.0)),
			new FeedbackClient.Report(183, "", "", "App took 20 seconds to open on the counter PC after the update.", "new", "", null, ReplyNew: false, "counter_pc_screen.png", "", FileDeleted: true, utcNow.AddDays(-31.0))
		});
		feedbackWindow.ReplyBadge.Visibility = Visibility.Visible;
		feedbackWindow.ReplyBadgeText.Text = "1";
		feedbackWindow.ShowTab(mine: true);
		feedbackWindow.Fill(list);
		return feedbackWindow;
	}
}
