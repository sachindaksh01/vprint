using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class ShopSettingsWindow : Window
{
	private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(29, 29, 31));

	private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(110, 110, 115));

	private static readonly Brush Faint = new SolidColorBrush(Color.FromRgb(142, 142, 147));

	private readonly LanChat _chat;

	private readonly System.Windows.Controls.TextBlock _lockText = new System.Windows.Controls.TextBlock();

	private Wpf.Ui.Controls.Button? _lockRemove;

	private readonly System.Windows.Controls.TextBlock _adminText = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _adminSub = new System.Windows.Controls.TextBlock();

	private readonly RadioButton _open = new RadioButton();

	private readonly RadioButton _admin = new RadioButton();

	private readonly RadioButton _off = new RadioButton();

	private readonly ComboBox _handTo = new ComboBox
	{
		FontSize = 12.5,
		Height = 32.0
	};

	private readonly Wpf.Ui.Controls.Button _handBtn = new Wpf.Ui.Controls.Button();

	private readonly System.Windows.Controls.TextBlock _handNote = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _bkText = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _bkNote = new System.Windows.Controls.TextBlock();

	private readonly Wpf.Ui.Controls.Button _bkOpen = new Wpf.Ui.Controls.Button();

	private bool _filling;

	public static void Open(Window owner)
	{
		if (LanChat.Main != null)
		{
			ShopSettingsWindow shopSettingsWindow = new ShopSettingsWindow(LanChat.Main);
			shopSettingsWindow.Owner = owner;
			shopSettingsWindow.ShowDialog();
		}
	}

	internal static Window ForRender(LanChat chat)
	{
		return new ShopSettingsWindow(chat);
	}

	private ShopSettingsWindow(LanChat chat)
	{
		_chat = chat;
		Title = "Shop settings";
		Width = 470.0;
		SizeToContent = SizeToContent.Height;
		WindowFit.Apply(this);
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 20.0, 22.0, 18.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Shop settings",
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Your chat lock is only for this PC. The admin and the Everyone room are set by one admin per shop — every PC and phone on this serial follows those.",
			FontSize = 12.0,
			Foreground = Muted,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 3.0, 0.0, 16.0)
		});
		stackPanel.Children.Add(Title_("This PC"));
		Border border = Card();
		Grid grid = new Grid
		{
			Margin = new Thickness(14.0, 10.0, 12.0, 10.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_lockText.FontSize = 12.5;
		_lockText.Foreground = Muted;
		_lockText.TextWrapping = TextWrapping.Wrap;
		_lockText.VerticalAlignment = VerticalAlignment.Center;
		_lockText.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Set / change…",
			Style = Res("RowButton"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		_lockRemove = new Wpf.Ui.Controls.Button
		{
			Content = "Remove",
			Style = Res("RowButton")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			if (PinWindow.SetNew(this))
			{
				FillLock();
			}
		};
		_lockRemove.Click += (object _, RoutedEventArgs _) =>
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.ChatPinHash = "";
			appSettings.ChatLockKind = "";
			AppSettingsStore.Save(appSettings);
			FillLock();
		};
		Grid.SetColumn(button, 1);
		Grid.SetColumn(_lockRemove, 2);
		grid.Children.Add(_lockText);
		grid.Children.Add(button);
		grid.Children.Add(_lockRemove);
		border.Child = grid;
		stackPanel.Children.Add(border);
		stackPanel.Children.Add(Title_("Chat backup"));
		Border border2 = Card();
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(14.0, 10.0, 12.0, 10.0)
		};
		_bkText.FontSize = 12.5;
		_bkText.Foreground = Muted;
		_bkText.TextWrapping = TextWrapping.Wrap;
		_bkOpen.Content = "Open the backup…";
		_bkOpen.Style = Res("RowButton");
		_bkOpen.HorizontalAlignment = HorizontalAlignment.Left;
		_bkOpen.Margin = new Thickness(0.0, 9.0, 0.0, 0.0);
		_bkOpen.Click += (object _, RoutedEventArgs _) =>
		{
			BackupViewerWindow.Open(this);
		};
		_bkNote.FontSize = 11.5;
		_bkNote.Foreground = Faint;
		_bkNote.TextWrapping = TextWrapping.Wrap;
		_bkNote.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel2.Children.Add(_bkText);
		stackPanel2.Children.Add(_bkOpen);
		stackPanel2.Children.Add(_bkNote);
		border2.Child = stackPanel2;
		stackPanel.Children.Add(border2);
		stackPanel.Children.Add(Title_("Admin"));
		Border border3 = Card();
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(14.0, 11.0, 14.0, 11.0)
		};
		_adminText.FontSize = 13.5;
		_adminText.FontWeight = FontWeights.SemiBold;
		_adminText.Foreground = Ink;
		_adminSub.FontSize = 11.5;
		_adminSub.Foreground = Faint;
		_adminSub.TextWrapping = TextWrapping.Wrap;
		_adminSub.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		stackPanel3.Children.Add(_adminText);
		stackPanel3.Children.Add(_adminSub);
		border3.Child = stackPanel3;
		stackPanel.Children.Add(border3);
		stackPanel.Children.Add(Title_("Everyone"));
		Border border4 = Card();
		border4.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)Choice(_open, "Open", "Anyone in the shop writes in Everyone."),
				(UIElement)Line(),
				(UIElement)Choice(_admin, "Announcements only", "Only the admin writes; everyone reads. Staff chat one-to-one."),
				(UIElement)Line(),
				(UIElement)Choice(_off, "Off", "No Everyone room in the shop. Lines already there are kept, not shown.")
			}
		};
		stackPanel.Children.Add(border4);
		RadioButton[] array = new RadioButton[3] { _open, _admin, _off };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].Checked += (object _, RoutedEventArgs _) =>
			{
				if (!_filling)
				{
					SetRoom();
				}
			};
		}
		stackPanel.Children.Add(Title_("Hand over the admin role"));
		Border border5 = Card();
		Grid grid2 = new Grid
		{
			Margin = new Thickness(14.0, 10.0, 12.0, 10.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_handBtn.Content = "Hand over";
		_handBtn.Style = Res("RowButton");
		_handBtn.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		_handBtn.Click += (object _, RoutedEventArgs _) =>
		{
			HandOver();
		};
		Grid.SetColumn(_handBtn, 1);
		grid2.Children.Add(_handTo);
		grid2.Children.Add(_handBtn);
		StackPanel stackPanel4 = new StackPanel
		{
			Children = { (UIElement)grid2 }
		};
		_handNote.FontSize = 11.5;
		_handNote.Foreground = Faint;
		_handNote.TextWrapping = TextWrapping.Wrap;
		_handNote.Margin = new Thickness(14.0, 0.0, 14.0, 10.0);
		stackPanel4.Children.Add(_handNote);
		border5.Child = stackPanel4;
		stackPanel.Children.Add(border5);
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Done",
			Style = Res("DlgPrimary"),
			MinWidth = 92.0
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		Border element = new Border
		{
			Style = Res("DlgBar"),
			Child = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				HorizontalAlignment = HorizontalAlignment.Right,
				Children = { (UIElement)button2 }
			}
		};
		Grid grid3 = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		ScrollViewer element2 = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(element2, 0);
		Grid.SetRow(element, 1);
		grid3.Children.Add(element2);
		grid3.Children.Add(element);
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Child = grid3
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
		Action refresh = () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(Fill), Array.Empty<object>());
		};
		_chat.ShopChanged += refresh;
		_chat.PeersChanged += refresh;
		Closed += (object? _, EventArgs _) =>
		{
			_chat.ShopChanged -= refresh;
			_chat.PeersChanged -= refresh;
		};
		FillLock();
		Fill();
		FillBackup();
		ChatBackupStore backup = ChatBackup.Main;
		if (backup == null)
		{
			return;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				backup.RefreshStatus();
			}
			catch
			{
			}
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(FillBackup), Array.Empty<object>());
		});
	}

	private void FillBackup()
	{
		ChatBackupStore main = ChatBackup.Main;
		if (main == null)
		{
			_bkText.Text = "The backup runs with PrintJi Chat — it starts as soon as chat is on.";
			_bkOpen.IsEnabled = false;
			_bkNote.Text = "";
			_bkNote.Visibility = Visibility.Collapsed;
			return;
		}
		string value = ((main.LastBackupUtc == default(DateTime)) ? "not yet" : TrayIcon.LastSeen(main.LastBackupUtc));
		string value2 = ((main.FileDays > 0) ? $"files are kept {main.FileDays} days" : "files are kept for good");
		string value3 = ((main.StorageMb > 0) ? $"{(double)main.UsedBytes / 1048576.0:0.#} MB of {(double)main.StorageMb / 1024.0:0.#} GB used" : $"{(double)main.UsedBytes / 1048576.0:0.#} MB used");
		_bkText.Text = (main.NotInPlan ? "PrintJi Chat is not in this plan, so nothing new is backed up. What is already in the cloud stays." : ($"Every chat on this PC — lines, network links and files — is copied to your shop's cloud, so nothing is lost if a PC fails. Last backup: {value} · {value2} · {value3}." + ((main.Status.Length > 0) ? (Environment.NewLine + main.Status) : "")));
		_bkNote.Visibility = Visibility.Visible;
		bool flag = _chat.IsAdmin || main.IsAdmin;
		_bkOpen.IsEnabled = flag;
		_bkNote.Text = (flag ? "As the admin you can read any person's backup — the way to get back the chats of a PC that stopped working." : "Only the shop's admin PC can open other people's backup. A reinstalled PC gets its own chats back by itself.");
	}

	private void FillLock()
	{
		AppSettings appSettings = AppSettingsStore.Load();
		bool flag = !string.IsNullOrEmpty(appSettings.ChatPinHash);
		_lockText.Text = (flag ? ("Lock: on (" + ((appSettings.ChatLockKind == "pattern") ? "pattern" : "PIN") + ") — asked before the chat opens. Forgot it? Remove and set again.") : "Lock: off — anyone at this PC can open PrintJi Chat and send as you.");
		if (_lockRemove != null)
		{
			_lockRemove.IsEnabled = flag;
		}
	}

	private void Fill()
	{
		_filling = true;
		try
		{
			LanChat.ShopSettings shop = _chat.Shop;
			bool isAdmin = _chat.IsAdmin;
			string text;
			if (shop.AdminName.Length > 0)
			{
				text = shop.AdminName;
			}
			else
			{
				text = ((shop.Admin.Length > 0) ? ("PC " + shop.Admin.Substring(0, Math.Min(6, shop.Admin.Length))) : "");
			}
			System.Windows.Controls.TextBlock adminText = _adminText;
			string text2;
			if (shop.Admin.Length != 0)
			{
				text2 = (isAdmin ? (text + "  ·  this PC") : text);
			}
			else
			{
				text2 = "Not known yet";
			}
			adminText.Text = text2;
			System.Windows.Controls.TextBlock adminSub = _adminSub;
			string text3;
			if (shop.Admin.Length != 0)
			{
				text3 = (isAdmin ? "You decide the rules below for the whole shop." : ("Only " + text + " can change the rules below."));
			}
			else
			{
				text3 = "The first PC that activated this serial is the admin. It shows here once that PC has been online with PrintJi Chat.";
			}
			adminSub.Text = text3;
			RadioButton toggleButton;
			if (shop.Room == "admin")
			{
				toggleButton = _admin;
			}
			else
			{
				toggleButton = ((shop.Room == "off") ? _off : _open);
			}
			toggleButton.IsChecked = true;
			RadioButton[] array = new RadioButton[3] { _open, _admin, _off };
			for (int i = 0; i < array.Length; i++)
			{
				array[i].IsEnabled = isAdmin;
			}
			_handTo.Items.Clear();
			foreach (ChatPeer item in from p in _chat.Peers
				where !p.IsCompanion && p.Id != _chat.SelfId
				orderby p.Name
				select p)
			{
				_handTo.Items.Add(new ComboBoxItem
				{
					Content = ((item.Name.Length > 0) ? item.Name : ("PC " + item.Id.Substring(0, Math.Min(6, item.Id.Length)))),
					Tag = item.Id
				});
			}
			bool isEnabled = isAdmin && _handTo.Items.Count > 0;
			_handTo.IsEnabled = isEnabled;
			_handBtn.IsEnabled = isEnabled;
			if (_handTo.Items.Count > 0 && _handTo.SelectedIndex < 0)
			{
				_handTo.SelectedIndex = 0;
			}
			System.Windows.Controls.TextBlock handNote = _handNote;
			string text4;
			if (isAdmin)
			{
				if (_handTo.Items.Count != 0)
				{
					text4 = ((!_chat.RelayEnabled) ? "Needs the internet — the portal keeps the shop's admin." : "The chosen PC becomes the admin; this PC stops being it. A phone cannot be the admin.");
				}
				else
				{
					text4 = "No other PC of the shop has been seen yet.";
				}
			}
			else
			{
				text4 = "Only the admin can hand the role on.";
			}
			handNote.Text = text4;
		}
		finally
		{
			_filling = false;
		}
	}

	private void SetRoom()
	{
		string room;
		if (_admin.IsChecked == true)
		{
			room = "admin";
		}
		else
		{
			room = ((_off.IsChecked == true) ? "off" : "open");
		}
		if (!_chat.SetRoom(room))
		{
			PromptWindow.Info(this, "Shop settings", "Only the admin of this shop can change that.");
		}
	}

	private void HandOver()
	{
		if (!(_handTo.SelectedItem is ComboBoxItem { Tag: var tag } comboBoxItem))
		{
			return;
		}
		string peerId = tag as string;
		if (peerId == null || !(comboBoxItem.Content is string text) || !PromptWindow.Ask(this, "Hand over the admin role?", text + " becomes the admin of this shop and decides the Everyone room from then on. This PC stops being the admin.", "Hand over", "Cancel"))
		{
			return;
		}
		_handBtn.IsEnabled = false;
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			bool ok = _chat.HandOverAdmin(peerId, out string err);
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				Fill();
				if (!ok)
				{
					PromptWindow.Info(this, "Shop settings", err);
				}
			}), Array.Empty<object>());
		});
	}

	private static System.Windows.Controls.TextBlock Title_(string text)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = text,
			Style = Res("GroupTitle"),
			Margin = new Thickness(13.0, 0.0, 0.0, 6.0)
		};
	}

	private static Border Card()
	{
		return new Border
		{
			Style = Res("GroupCard"),
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
	}

	private static Border Line()
	{
		return new Border
		{
			Style = Res("RowLine")
		};
	}

	private static Grid Choice(RadioButton r, string title, string sub)
	{
		Grid grid = new Grid
		{
			Style = Res("SettingRow"),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition()
			}
		};
		r.GroupName = "room";
		r.VerticalAlignment = VerticalAlignment.Center;
		r.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		r.Padding = new Thickness(0.0);
		r.MinWidth = 0.0;
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			Style = Res("RowLabel")
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = sub,
			Style = Res("RowSub")
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(r);
		grid.Children.Add(stackPanel);
		grid.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			if (r.IsEnabled)
			{
				r.IsChecked = true;
			}
		};
		return grid;
	}

	private static Style? Res(string key)
	{
		try
		{
			return Application.Current?.TryFindResource(key) as Style;
		}
		catch
		{
			return null;
		}
	}
}
