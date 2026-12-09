using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SunderLicensing;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class EarlyBirdWindow : Window
{
	private readonly LicenseManager? _mgr;

	private readonly EarlyBirdClient _client;

	private readonly bool _render;

	private string _ticket = "";

	private string _masked = "";

	private static readonly SolidColorBrush InkB = Brush(27, 42, 74);

	private static readonly SolidColorBrush Body = Brush(74, 79, 92);

	private static readonly SolidColorBrush Faint = Brush(94, 99, 112);

	private static readonly SolidColorBrush Bad = Brush(163, 45, 45);

	private static readonly SolidColorBrush Kesari = Brush(194, 65, 12);

	private readonly ContentControl _step = new ContentControl();

	private readonly System.Windows.Controls.TextBlock _msg = new System.Windows.Controls.TextBlock
	{
		Foreground = Bad,
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly ProgressBar _busy = new ProgressBar
	{
		IsIndeterminate = true,
		Height = 3.0,
		Background = Brushes.Transparent,
		BorderThickness = new Thickness(0.0),
		Foreground = Kesari,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
		Visibility = Visibility.Hidden
	};

	private readonly Wpf.Ui.Controls.Button _primary = new Wpf.Ui.Controls.Button();

	private readonly Wpf.Ui.Controls.Button _secondary = new Wpf.Ui.Controls.Button();

	private readonly System.Windows.Controls.TextBox _name = Field(60);

	private readonly System.Windows.Controls.TextBox _shop = Field(80);

	private readonly System.Windows.Controls.TextBox _city = Field(50);

	private readonly System.Windows.Controls.TextBox _mobile = Field(16);

	private readonly System.Windows.Controls.TextBlock _nameErr = Err();

	private readonly System.Windows.Controls.TextBlock _shopErr = Err();

	private readonly System.Windows.Controls.TextBlock _cityErr = Err();

	private readonly System.Windows.Controls.TextBlock _mobileErr = Err();

	private readonly System.Windows.Controls.TextBox _code = Field(6);

	private readonly System.Windows.Controls.TextBlock _codeErr = Err();

	private readonly System.Windows.Controls.TextBlock _sentTo = new System.Windows.Controls.TextBlock
	{
		FontSize = 13.0,
		Foreground = Body,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
	};

	private readonly System.Windows.Controls.TextBlock _wait = new System.Windows.Controls.TextBlock
	{
		FontSize = 12.5,
		Foreground = Body,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly Wpf.Ui.Controls.Button _again = new Wpf.Ui.Controls.Button
	{
		Content = "Send it again",
		Appearance = ControlAppearance.Secondary,
		Margin = new Thickness(0.0, 10.0, 10.0, 0.0)
	};

	private readonly Wpf.Ui.Controls.Button _change = new Wpf.Ui.Controls.Button
	{
		Content = "Change the number",
		Appearance = ControlAppearance.Secondary,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private DispatcherTimer? _againTimer;

	private int _stage;

	private bool _working;

	public LicenseInfo? Result { get; private set; }

	public EarlyBirdWindow(LicenseManager mgr, EarlyBirdClient client)
		: this(mgr, client, render: false)
	{
	}

	private EarlyBirdWindow(LicenseManager? mgr, EarlyBirdClient client, bool render)
	{
		_mgr = mgr;
		_client = client;
		_render = render;
		Title = "Early-bird — PrintJi free for life";
		Width = 480.0;
		SizeToContent = SizeToContent.Height;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(28.0, 24.0, 28.0, 18.0)
		};
		Border element = new Border
		{
			Background = Brush(byte.MaxValue, 241, 230),
			BorderBrush = Brush(246, 207, 178),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(20.0),
			Padding = new Thickness(11.0, 3.0, 11.0, 4.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = new System.Windows.Controls.TextBlock
			{
				Text = "EARLY-BIRD · LIMITED TIME",
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = Brush(154, 52, 18)
			}
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(_step);
		stackPanel.Children.Add(_busy);
		stackPanel.Children.Add(_msg);
		Border border = new Border
		{
			Style = (Style)Application.Current.FindResource("DlgBar")
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		_secondary.Style = (Style)Application.Current.FindResource("DlgSecondary");
		_secondary.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		_primary.Style = (Style)Application.Current.FindResource("DlgPrimary");
		_primary.MinWidth = 120.0;
		stackPanel2.Children.Add(_secondary);
		stackPanel2.Children.Add(_primary);
		border.Child = stackPanel2;
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			},
			Children = { (UIElement)stackPanel }
		};
		Grid.SetRow(border, 1);
		grid.Children.Add(border);
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Child = grid
		};
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		_primary.Click += (object _, RoutedEventArgs _) =>
		{
			OnPrimary();
		};
		_secondary.Click += (object _, RoutedEventArgs _) =>
		{
			if (_stage == 3)
			{
				DialogResult = true;
			}
			else
			{
				DialogResult = false;
			}
		};
		_again.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				SendCode(again: true);
			}
		};
		_change.Click += (object _, RoutedEventArgs _) =>
		{
			ShowForm();
		};
		System.Windows.Controls.TextBox[] array = new System.Windows.Controls.TextBox[5] { _name, _shop, _city, _mobile, _code };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].KeyDown += (object _, KeyEventArgs e) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Invalid comparison between Unknown and I4
				if ((int)e.Key == 6)
				{
					e.Handled = true;
					OnPrimary();
				}
			};
		}
		_code.PreviewTextInput += (object _, TextCompositionEventArgs e) =>
		{
			e.Handled = e.Text.Length == 0 || !e.Text.All(char.IsDigit);
		};
		_code.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (_code.Text.Length == 6 && _stage == 2 && !_render)
			{
				VerifyCode();
			}
		};
		_mobile.PreviewTextInput += (object _, TextCompositionEventArgs e) =>
		{
			bool flag = char.IsDigit(e.Text, 0);
			if (!flag)
			{
				bool flag2;
				switch (e.Text)
				{
				case " ":
				case "+":
				case "-":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			e.Handled = !flag;
		};
		Closed += (object? _, EventArgs _) =>
		{
			DispatcherTimer? againTimer = _againTimer;
			if (againTimer != null)
			{
				againTimer.Stop();
			}
		};
		ShowForm();
	}

	internal static Window ForRender(int step)
	{
		EarlyBirdWindow earlyBirdWindow = new EarlyBirdWindow(null, new EarlyBirdClient("http://127.0.0.1:9")
		{
			Fake = (object _) => "{\"ok\":false}"
		}, render: true);
		if (step >= 2)
		{
			earlyBirdWindow._masked = "98******10";
			earlyBirdWindow._name.Text = "Renu";
			earlyBirdWindow.ShowCode(step == 4);
		}
		if (step == 3)
		{
			earlyBirdWindow.ShowDone("SUNDER-EB26-7K4Q-92XM");
		}
		return earlyBirdWindow;
	}

	private void ShowForm()
	{
		_stage = 1;
		DispatcherTimer? againTimer = _againTimer;
		if (againTimer != null)
		{
			againTimer.Stop();
		}
		_msg.Text = "";
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "PrintJi free for life",
			FontSize = 22.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = InkB,
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "All modules and every future update, for ever — for presses that join now. Tell us who you are and we send a 6-digit code to your WhatsApp. No serial to type, nothing to pay.",
			FontSize = 13.0,
			Foreground = Body,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Hamesha ke liye free — saare modules, har naya update.",
			FontSize = 12.5,
			Foreground = Kesari,
			FontWeight = FontWeights.Medium,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		});
		stackPanel.Children.Add(Labelled("Your name", _name, _nameErr));
		stackPanel.Children.Add(Labelled("Press / shop name", _shop, _shopErr));
		stackPanel.Children.Add(Labelled("City", _city, _cityErr));
		stackPanel.Children.Add(Labelled("WhatsApp mobile (10 digits, or + country code)", _mobile, _mobileErr));
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "One lifetime licence per mobile number, for this PC. We use the number only for this code and for PrintJi support.",
			FontSize = 11.5,
			Foreground = Faint,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		_step.Content = stackPanel;
		_primary.Content = "Send code on WhatsApp";
		_secondary.Content = "Not now";
		System.Windows.Controls.TextBlock[] array = new System.Windows.Controls.TextBlock[4] { _nameErr, _shopErr, _cityErr, _mobileErr };
		for (int i = 0; i < array.Length; i++)
		{
			Hide(array[i]);
		}
		if (IsLoaded)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Func<bool>)(() => _name.Focus()), (DispatcherPriority)5, Array.Empty<object>());
		}
	}

	private void ShowCode(bool maybe)
	{
		//IL_0201: Unknown result type (might be due to invalid IL or missing references)
		//IL_0206: Unknown result type (might be due to invalid IL or missing references)
		//IL_0219: Expected Obj, but got Unknown
		_stage = 2;
		_msg.Text = "";
		Hide(_codeErr);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Enter the code from WhatsApp",
			FontSize = 22.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = InkB,
			Margin = new Thickness(0.0, 10.0, 0.0, 6.0)
		});
		_sentTo.Text = "We sent a 6-digit code to WhatsApp " + _masked + ". It works for 15 minutes.";
		stackPanel.Children.Add(_sentTo);
		_code.Text = "";
		_code.FontSize = 24.0;
		_code.Height = 48.0;
		_code.FontFamily = new FontFamily("Consolas");
		_code.HorizontalContentAlignment = HorizontalAlignment.Center;
		stackPanel.Children.Add(Labelled("6-digit code", _code, _codeErr));
		_wait.Text = (maybe ? "WhatsApp is slow to confirm right now — the code may still arrive. Please wait a minute before asking for another." : "Not there yet? Give it a minute — WhatsApp can take a little while.");
		stackPanel.Children.Add(_wait);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(_again);
		stackPanel2.Children.Add(_change);
		stackPanel.Children.Add(stackPanel2);
		_step.Content = stackPanel;
		_primary.Content = "Activate";
		_secondary.Content = "Cancel";
		_again.IsEnabled = false;
		DispatcherTimer? againTimer = _againTimer;
		if (againTimer != null)
		{
			againTimer.Stop();
		}
		if (!_render)
		{
			_againTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(60L)
			};
			_againTimer.Tick += (object? _, EventArgs _) =>
			{
				_againTimer.Stop();
				_again.IsEnabled = true;
			};
			_againTimer.Start();
		}
		if (IsLoaded)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Func<bool>)(() => _code.Focus()), (DispatcherPriority)5, Array.Empty<object>());
		}
	}

	private void ShowDone(string serial)
	{
		_stage = 3;
		DispatcherTimer? againTimer = _againTimer;
		if (againTimer != null)
		{
			againTimer.Stop();
		}
		_msg.Text = "";
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "PrintJi is yours for life",
			FontSize = 22.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = InkB,
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "All modules, every future update — on this PC, for ever.",
			FontSize = 13.5,
			Foreground = Body,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		});
		Border border = new Border
		{
			Background = Brush(byte.MaxValue, 247, 236),
			BorderBrush = Brush(236, 228, 216),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(16.0, 12.0, 12.0, 12.0)
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "YOUR SERIAL",
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Brush(138, 82, 54)
		});
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = serial,
			FontSize = 17.0,
			FontFamily = new FontFamily("Consolas"),
			Foreground = InkB,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap
		});
		grid.Children.Add(stackPanel2);
		Wpf.Ui.Controls.Button copy = new Wpf.Ui.Controls.Button
		{
			Content = "Copy",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		copy.Click += (object _, RoutedEventArgs _) =>
		{
			if (_render)
			{
				return;
			}
			try
			{
				Clipboard.SetText(serial);
				copy.Content = "Copied ✓";
			}
			catch
			{
			}
		};
		Grid.SetColumn(copy, 1);
		grid.Children.Add(copy);
		border.Child = grid;
		stackPanel.Children.Add(border);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Keep it safe: after reinstalling on this PC, the same WhatsApp number brings this serial back. Moving to a new PC? Message us on WhatsApp.",
			FontSize = 12.0,
			Foreground = Faint,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		});
		_step.Content = stackPanel;
		_primary.Content = "Start using PrintJi";
		_secondary.Content = "Close";
		_secondary.Visibility = Visibility.Collapsed;
		if (IsLoaded)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Func<bool>)(() => _primary.Focus()), (DispatcherPriority)5, Array.Empty<object>());
		}
	}

	private void OnPrimary()
	{
		if (!_render)
		{
			if (_stage == 1)
			{
				SendCode(again: false);
			}
			else if (_stage == 2)
			{
				VerifyCode();
			}
			else
			{
				DialogResult = true;
			}
		}
	}

	private async Task SendCode(bool again)
	{
		if (_working)
		{
			return;
		}
		System.Windows.Controls.TextBlock[] array = new System.Windows.Controls.TextBlock[4] { _nameErr, _shopErr, _cityErr, _mobileErr };
		for (int i = 0; i < array.Length; i++)
		{
			Hide(array[i]);
		}
		_msg.Text = "";
		string name = _name.Text.Trim();
		string shop = _shop.Text.Trim();
		string city = _city.Text.Trim();
		string mobile = EarlyBirdClient.NormaliseMobile(_mobile.Text);
		bool flag = true;
		if (name.Length < 2)
		{
			Show(_nameErr, "Please write your name.");
			flag = false;
		}
		if (shop.Length < 2)
		{
			Show(_shopErr, "Please write the name of your press or shop.");
			flag = false;
		}
		if (city.Length < 2)
		{
			Show(_cityErr, "Please write your city.");
			flag = false;
		}
		if (mobile.Length == 0)
		{
			Show(_mobileErr, "A 10-digit Indian mobile number on WhatsApp - outside India, type + and the country code, e.g. +92 300 1234567.");
			flag = false;
		}
		if (!flag)
		{
			if (_stage != 1)
			{
				ShowForm();
			}
			return;
		}
		Busy(on: true);
		string fp = MachineFingerprint.Get();
		EarlyBirdClient.Result result = await Task.Run(() => _client.Start(name, shop, city, mobile, fp));
		Busy(on: false);
		if (!result.Ok)
		{
			if (result.Off)
			{
				_msg.Text = "Sorry — the early-bird offer has just ended. The free trial is still there for you.";
				_primary.IsEnabled = false;
				return;
			}
			if (_stage != 1)
			{
				ShowForm();
			}
			System.Windows.Controls.TextBlock textBlock = result.Field switch
			{
				"name" => _nameErr, 
				"shop" => _shopErr, 
				"city" => _cityErr, 
				"mobile" => _mobileErr, 
				_ => null, 
			};
			if (textBlock != null)
			{
				Show(textBlock, result.Error);
			}
			else
			{
				_msg.Text = ((result.Error.Length > 0) ? result.Error : "That did not work — please try again in a minute.");
			}
		}
		else
		{
			_ticket = result.Ticket;
			EarlyBirdWindow earlyBirdWindow = this;
			string masked;
			if (result.MaskedMobile.Length <= 0)
			{
				string text = mobile.Substring(0, 2);
				string text2 = mobile;
				masked = text + "******" + text2.Substring(text2.Length - 2);
			}
			else
			{
				masked = result.MaskedMobile;
			}
			earlyBirdWindow._masked = masked;
			ShowCode(result.Maybe);
			if (again)
			{
				_wait.Text = "A new code is on its way — the one before it no longer works.";
			}
		}
	}

	private async Task VerifyCode()
	{
		if (_working || _mgr == null)
		{
			return;
		}
		Hide(_codeErr);
		_msg.Text = "";
		string code = _code.Text.Trim();
		if (code.Length != 6)
		{
			Show(_codeErr, "The code has 6 digits.");
			return;
		}
		Busy(on: true);
		string fp = MachineFingerprint.Get();
		EarlyBirdClient.Result r = await Task.Run(() => _client.Verify(_ticket, code, fp));
		LicenseInfo licenseInfo = null;
		if (r.Ok && r.Token.Length > 0)
		{
			licenseInfo = await Task.Run(() => _mgr.ActivateWith((string _) => ServerResult.Success(r.Token)));
		}
		Busy(on: false);
		if (!r.Ok)
		{
			if (r.Field == "code")
			{
				Show(_codeErr, r.Error);
			}
			else
			{
				_msg.Text = ((r.Error.Length > 0) ? r.Error : "That did not work — please try again.");
			}
			_code.SelectAll();
			_code.Focus();
		}
		else if (licenseInfo == null || licenseInfo.State != LicenseState.Active)
		{
			System.Windows.Controls.TextBlock msg = _msg;
			string text = licenseInfo?.Message;
			msg.Text = "The code was right, but this PC could not keep the licence" + ((text != null && text.Length > 0) ? (": " + text) : ".") + " Please WhatsApp PrintJi support.";
		}
		else
		{
			Result = licenseInfo;
			Telemetry.Log("module", "earlybird", "claimed");
			ShowDone((r.Serial.Length > 0) ? r.Serial : licenseInfo.Serial);
		}
	}

	private void Busy(bool on)
	{
		_working = on;
		_busy.Visibility = ((!on) ? Visibility.Hidden : Visibility.Visible);
		_primary.IsEnabled = !on;
		System.Windows.Controls.TextBox[] array = new System.Windows.Controls.TextBox[5] { _name, _shop, _city, _mobile, _code };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].IsEnabled = !on;
		}
	}

	private static SolidColorBrush Brush(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
		((Freezable)solidColorBrush).Freeze();
		return solidColorBrush;
	}

	private static System.Windows.Controls.TextBox Field(int max)
	{
		return new System.Windows.Controls.TextBox
		{
			Style = (Style)Application.Current.FindResource("FieldBox"),
			MaxLength = max
		};
	}

	private static System.Windows.Controls.TextBlock Err()
	{
		return new System.Windows.Controls.TextBlock
		{
			Foreground = Bad,
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(1.0, 4.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
	}

	private static void Show(System.Windows.Controls.TextBlock t, string text)
	{
		t.Text = text;
		t.Visibility = Visibility.Visible;
	}

	private static void Hide(System.Windows.Controls.TextBlock t)
	{
		t.Text = "";
		t.Visibility = Visibility.Collapsed;
	}

	private static FrameworkElement Labelled(string label, Control field, System.Windows.Controls.TextBlock err)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			Children = { (UIElement)new System.Windows.Controls.TextBlock
			{
				Text = label,
				FontSize = 12.5,
				FontWeight = FontWeights.Medium,
				Foreground = InkB,
				Margin = new Thickness(1.0, 0.0, 0.0, 5.0)
			} }
		};
		AutomationProperties.SetName((DependencyObject)(object)field, label);
		stackPanel.Children.Add(field);
		stackPanel.Children.Add(err);
		return stackPanel;
	}
}
