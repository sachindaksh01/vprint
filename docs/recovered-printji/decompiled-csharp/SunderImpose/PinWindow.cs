using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class PinWindow : Window
{
	private readonly bool _set;

	private string _kind;

	private readonly System.Windows.Controls.TextBlock _title = new System.Windows.Controls.TextBlock
	{
		FontSize = 16.0,
		FontWeight = FontWeights.SemiBold,
		Foreground = Ink(29, 29, 31)
	};

	private readonly System.Windows.Controls.TextBlock _sub = new System.Windows.Controls.TextBlock
	{
		FontSize = 12.0,
		Foreground = Ink(110, 110, 115),
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 4.0, 0.0, 12.0)
	};

	private readonly System.Windows.Controls.TextBlock _msg = new System.Windows.Controls.TextBlock
	{
		Foreground = Ink(176, 42, 42),
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly StackPanel _pane = new StackPanel();

	private readonly Wpf.Ui.Controls.Button _ok = new Wpf.Ui.Controls.Button();

	private readonly System.Windows.Controls.PasswordBox _pin = new System.Windows.Controls.PasswordBox
	{
		MaxLength = 8,
		FontSize = 22.0,
		HorizontalContentAlignment = HorizontalAlignment.Center
	};

	private readonly System.Windows.Controls.PasswordBox _again = new System.Windows.Controls.PasswordBox
	{
		MaxLength = 8,
		FontSize = 22.0,
		HorizontalContentAlignment = HorizontalAlignment.Center
	};

	private readonly PatternPad _pad = new PatternPad();

	private string _firstPattern = "";

	private static SolidColorBrush Ink(byte r, byte g, byte b)
	{
		return new SolidColorBrush(Color.FromRgb(r, g, b));
	}

	public static string Hash(string kind, string secret)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sunder-chat-" + kind + "|" + secret.Trim())));
	}

	public static string Hash(string pin)
	{
		return Hash("pin", pin);
	}

	private static string StoredKind()
	{
		AppSettings appSettings = AppSettingsStore.Load();
		if (string.IsNullOrEmpty(appSettings.ChatPinHash))
		{
			return "";
		}
		if (!(appSettings.ChatLockKind == "pattern"))
		{
			return "pin";
		}
		return "pattern";
	}

	public static bool Ask(Window? owner)
	{
		string text = StoredKind();
		if (text.Length == 0)
		{
			return true;
		}
		return new PinWindow(set: false, text).OwnedBy(owner).ShowDialog() == true;
	}

	public static bool SetNew(Window? owner)
	{
		return new PinWindow(set: true, "pin").OwnedBy(owner).ShowDialog() == true;
	}

	internal static Window ForRender(bool set)
	{
		return new PinWindow(set, "pin");
	}

	internal static Window ForRender(bool set, string kind)
	{
		return new PinWindow(set, kind);
	}

	private PinWindow(bool set, string kind)
	{
		_set = set;
		_kind = ((kind == "pattern") ? "pattern" : "pin");
		Title = (set ? "Set chat lock" : "PrintJi Chat");
		Width = 340.0;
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
			Margin = new Thickness(22.0, 18.0, 22.0, 18.0)
		};
		stackPanel.Children.Add(_title);
		stackPanel.Children.Add(_sub);
		Wpf.Ui.Controls.Button bPin;
		Wpf.Ui.Controls.Button bPat;
		if (set)
		{
			Border border = new Border
			{
				Style = (Style)Application.Current.FindResource("SegmentBox"),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
			};
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			bPin = new Wpf.Ui.Controls.Button
			{
				Content = "PIN",
				Style = (Style)Application.Current.FindResource("Segment"),
				Margin = new Thickness(0.0, 0.0, 1.0, 0.0)
			};
			bPat = new Wpf.Ui.Controls.Button
			{
				Content = "Pattern",
				Style = (Style)Application.Current.FindResource("Segment"),
				Margin = new Thickness(1.0, 0.0, 0.0, 0.0)
			};
			bPin.Click += (object _, RoutedEventArgs _) =>
			{
				_kind = "pin";
				_firstPattern = "";
				Paint();
				BuildPane();
			};
			bPat.Click += (object _, RoutedEventArgs _) =>
			{
				_kind = "pattern";
				_firstPattern = "";
				Paint();
				BuildPane();
			};
			Paint();
			stackPanel2.Children.Add(bPin);
			stackPanel2.Children.Add(bPat);
			border.Child = stackPanel2;
			stackPanel.Children.Add(border);
		}
		stackPanel.Children.Add(_pane);
		stackPanel.Children.Add(_msg);
		if (!set)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Forgot it? Open PrintJi → Edit → Preferences → PrintJi Chat → Remove lock. No questions asked.",
				FontSize = 11.0,
				Foreground = Ink(138, 138, 142),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			});
		}
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Cancel",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		_ok.Style = (Style)Application.Current.FindResource("DlgPrimary");
		button.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = false;
		};
		_ok.Click += (object _, RoutedEventArgs _) =>
		{
			SubmitPin();
		};
		stackPanel3.Children.Add(button);
		stackPanel3.Children.Add(_ok);
		stackPanel.Children.Add(stackPanel3);
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Margin = new Thickness(12.0),
			Child = stackPanel
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				DialogResult = false;
			}
			else if ((int)e.Key == 6 && _kind == "pin")
			{
				SubmitPin();
			}
		};
		_pad.Completed += OnPatternDrawn;
		BuildPane();
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (_kind == "pin")
			{
				_pin.Focus();
			}
		};
		void Paint()
		{
			bPin.Appearance = ((!(_kind == "pin")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			bPat.Appearance = ((!(_kind == "pattern")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		}
	}

	private void BuildPane()
	{
		_pane.Children.Clear();
		_msg.Text = "";
		if (_kind == "pin")
		{
			_title.Text = (_set ? "Choose a chat PIN" : "Enter your chat PIN");
			_sub.Text = (_set ? "4 to 8 digits. It only keeps other people at this PC out of the chat window — your chats are not encrypted by it." : "This PC asks for it before the chat opens.");
			_ok.Content = (_set ? "Save PIN" : "Open");
			_ok.Visibility = Visibility.Visible;
			_pin.Clear();
			_again.Clear();
			_pane.Children.Add(_pin);
			if (_set)
			{
				_pane.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "Type it again",
					FontSize = 11.5,
					Foreground = Ink(138, 138, 142),
					Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
				});
				_pane.Children.Add(_again);
			}
		}
		else
		{
			_title.Text = (_set ? "Draw a chat pattern" : "Draw your chat pattern");
			_sub.Text = (_set ? "Join at least 4 dots. It only keeps other people at this PC out of the chat window — your chats are not encrypted by it." : "This PC asks for it before the chat opens.");
			_ok.Visibility = Visibility.Collapsed;
			_firstPattern = "";
			_pad.Reset();
			_pad.HorizontalAlignment = HorizontalAlignment.Center;
			_pad.Margin = new Thickness(0.0, 4.0, 0.0, 4.0);
			_pane.Children.Add(_pad);
		}
	}

	private void SubmitPin()
	{
		if (_kind != "pin")
		{
			return;
		}
		string text = _pin.Password.Trim();
		if (text.Length < 4 || text.Length > 8 || !text.All(char.IsDigit))
		{
			_msg.Text = "The PIN is 4 to 8 digits.";
		}
		else if (_set)
		{
			if (_again.Password.Trim() != text)
			{
				_msg.Text = "The two entries do not match.";
				_again.Clear();
			}
			else
			{
				SaveLock("pin", text);
				DialogResult = true;
			}
		}
		else if (Hash("pin", text) == AppSettingsStore.Load().ChatPinHash)
		{
			DialogResult = true;
		}
		else
		{
			_msg.Text = "That is not the PIN.";
			_pin.Clear();
			_pin.Focus();
		}
	}

	private void OnPatternDrawn()
	{
		string sequence = _pad.Sequence;
		if (_pad.Count < 4)
		{
			_msg.Text = "Join at least 4 dots.";
			_pad.Reset(bad: true);
		}
		else if (_set)
		{
			if (_firstPattern.Length == 0)
			{
				_firstPattern = sequence;
				_msg.Foreground = Ink(110, 110, 115);
				_msg.Text = "Good — now draw the same pattern again to confirm.";
				_pad.Reset();
				return;
			}
			_msg.Foreground = Ink(176, 42, 42);
			if (sequence != _firstPattern)
			{
				_msg.Text = "The two patterns are different — start again.";
				_firstPattern = "";
				_pad.Reset(bad: true);
			}
			else
			{
				SaveLock("pattern", sequence);
				DialogResult = true;
			}
		}
		else if (Hash("pattern", sequence) == AppSettingsStore.Load().ChatPinHash)
		{
			DialogResult = true;
		}
		else
		{
			_msg.Foreground = Ink(176, 42, 42);
			_msg.Text = "That is not the pattern.";
			_pad.Reset(bad: true);
		}
	}

	private static void SaveLock(string kind, string secret)
	{
		AppSettings appSettings = AppSettingsStore.Load();
		appSettings.ChatPinHash = Hash(kind, secret);
		appSettings.ChatLockKind = kind;
		AppSettingsStore.Save(appSettings);
	}
}
