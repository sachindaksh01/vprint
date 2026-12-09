using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class ChatPopup : Window
{
	private static ChatPopup? _one;

	private static DateTime _lastSound = DateTime.MinValue;

	private readonly StackPanel _lines = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _replyTo = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBox _input = new System.Windows.Controls.TextBox();

	private readonly Border _inputHost = new Border();

	private readonly Border _avatarHost = new Border
	{
		Width = 30.0,
		Height = 30.0,
		Margin = new Thickness(0.0, 0.0, 9.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly System.Windows.Controls.TextBlock _titleText = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _subText = new System.Windows.Controls.TextBlock();

	private string _replyPeer = "";

	private string _replyName = "";

	private static readonly SolidColorBrush InkBrush = new SolidColorBrush(Color.FromRgb(31, 42, 60));

	private static readonly SolidColorBrush MutedBrush = new SolidColorBrush(Color.FromRgb(107, 120, 144));

	private static readonly SolidColorBrush TheirsFill = new SolidColorBrush(Color.FromRgb(240, 242, 246));

	private static readonly Brush MineFill = MakeMine();

	private readonly List<string> _pending = new List<string>();

	private readonly StackPanel _pendBar = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		Margin = new Thickness(0.0, 2.0, 0.0, 4.0),
		Visibility = Visibility.Collapsed
	};

	internal bool Busy
	{
		get
		{
			if (_input.Text.Trim().Length <= 0)
			{
				return _pending.Count > 0;
			}
			return true;
		}
	}

	internal static bool TestShowing => _one != null;

	private static Brush MakeMine()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush(Color.FromRgb(204, 74, 12), Color.FromRgb(186, 67, 10), 90.0);
		((Freezable)linearGradientBrush).Freeze();
		return linearGradientBrush;
	}

	private static Border Bub(System.Windows.Controls.TextBlock line, bool mine)
	{
		line.Foreground = (mine ? Brushes.White : InkBrush);
		return new Border
		{
			CornerRadius = (mine ? new CornerRadius(14.0, 14.0, 4.0, 14.0) : new CornerRadius(14.0, 14.0, 14.0, 4.0)),
			Background = (mine ? MineFill : TheirsFill),
			Padding = new Thickness(10.0, 5.0, 11.0, 6.0),
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0),
			MaxWidth = 290.0,
			HorizontalAlignment = (mine ? HorizontalAlignment.Right : HorizontalAlignment.Left),
			Child = line
		};
	}

	private void RenderPending()
	{
		_pendBar.Children.Clear();
		_pendBar.Visibility = ((_pending.Count == 0) ? Visibility.Collapsed : Visibility.Visible);
		foreach (string item in _pending.ToList())
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.5,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				Foreground = new SolidColorBrush(Color.FromRgb(29, 29, 31)),
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxWidth = 200.0
			};
			textBlock.Inlines.Add(new Run("\ud83d\udcce " + Path.GetFileName(item)));
			string path = item;
			Hyperlink hyperlink = new Hyperlink(new Run("  ✕"))
			{
				Foreground = new SolidColorBrush(Color.FromRgb(138, 140, 148)),
				TextDecorations = null
			};
			hyperlink.Click += (object _, RoutedEventArgs _) =>
			{
				_pending.Remove(path);
				RenderPending();
			};
			textBlock.Inlines.Add(hyperlink);
			_pendBar.Children.Add(textBlock);
		}
		UpdateLayout();
		Park();
	}

	public static void Push(ChatMessage m)
	{
		if (_one == null || !_one.IsLoaded)
		{
			_one = new ChatPopup();
			_one.Show();
		}
		_one.Add(m);
		Sound();
	}

	public static void CloseNow()
	{
		try
		{
			_one?.Close();
		}
		catch
		{
		}
		_one = null;
	}

	public static void CloseIfIdle()
	{
		if (_one != null && !_one.Busy)
		{
			CloseNow();
		}
	}

	internal static void TestUse(ChatPopup? p)
	{
		_one = p;
	}

	internal void TestType(string text)
	{
		_input.Text = text;
	}

	private static void Sound()
	{
		if ((DateTime.UtcNow - _lastSound).TotalSeconds < 2.0)
		{
			return;
		}
		_lastSound = DateTime.UtcNow;
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Windows Notify Messaging.wav");
			if (File.Exists(text))
			{
				using (SoundPlayer soundPlayer = new SoundPlayer(text))
				{
					soundPlayer.Play();
					return;
				}
			}
		}
		catch
		{
		}
		try
		{
			SystemSounds.Asterisk.Play();
		}
		catch
		{
		}
	}

	internal static ChatPopup ForRender(params ChatMessage[] lines)
	{
		ChatPopup chatPopup = new ChatPopup();
		foreach (ChatMessage m in lines)
		{
			chatPopup.Add(m);
		}
		return chatPopup;
	}

	private ChatPopup()
	{
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		ShowActivated = false;
		Topmost = true;
		SizeToContent = SizeToContent.Height;
		Width = 340.0;
		WindowFit.Apply(this);
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		Grid grid = new Grid
		{
			Background = Brushes.Transparent,
			Cursor = Cursors.SizeAll,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_avatarHost.Child = ChatWindow.AvatarVisual(30.0, "PrintJi Chat", null, "*");
		_titleText.Text = "PrintJi Chat";
		_titleText.FontSize = 13.0;
		_titleText.FontWeight = FontWeights.SemiBold;
		_titleText.Foreground = InkBrush;
		_titleText.TextTrimming = TextTrimming.CharacterEllipsis;
		_subText.Text = ChatHub.Title;
		_subText.FontSize = 10.5;
		_subText.Foreground = MutedBrush;
		_subText.TextTrimming = TextTrimming.CharacterEllipsis;
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(_titleText);
		stackPanel.Children.Add(_subText);
		Wpf.Ui.Controls.Button button = SmallBtn("Open", accent: true);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			OpenChat();
		};
		_lines.Cursor = Cursors.Hand;
		_lines.Background = Brushes.Transparent;
		_lines.ToolTip = "Click to open the chat";
		_lines.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			OpenChat();
		};
		Wpf.Ui.Controls.Button button2 = SmallBtn("✕", accent: false);
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
			_one = null;
		};
		Grid.SetColumn(_avatarHost, 0);
		Grid.SetColumn(stackPanel, 1);
		Grid.SetColumn(button, 2);
		Grid.SetColumn(button2, 3);
		grid.Children.Add(_avatarHost);
		grid.Children.Add(stackPanel);
		grid.Children.Add(button);
		grid.Children.Add(button2);
		grid.MouseLeftButtonDown += (object _, MouseButtonEventArgs _) =>
		{
			try
			{
				DragMove();
			}
			catch
			{
			}
		};
		_replyTo.FontSize = 10.5;
		_replyTo.Foreground = MutedBrush;
		_replyTo.Margin = new Thickness(2.0, 8.0, 0.0, 4.0);
		_input.FontSize = 13.0;
		_input.VerticalContentAlignment = VerticalAlignment.Center;
		_input.MaxLength = 4000;
		_input.BorderThickness = new Thickness(0.0);
		_input.Background = Brushes.Transparent;
		_input.Padding = new Thickness(6.0, 2.0, 6.0, 2.0);
		_input.Foreground = InkBrush;
		_inputHost.Child = _input;
		_inputHost.Background = new SolidColorBrush(Color.FromRgb(241, 243, 247));
		_inputHost.BorderBrush = new SolidColorBrush(Color.FromRgb(227, 231, 238));
		_inputHost.BorderThickness = new Thickness(1.0);
		_inputHost.CornerRadius = new CornerRadius(17.0);
		_inputHost.Padding = new Thickness(6.0, 3.0, 6.0, 3.0);
		_inputHost.MinHeight = 34.0;
		_input.KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				Reply();
			}
		};
		DataObject.AddPastingHandler((DependencyObject)(object)_input, (object _, DataObjectPastingEventArgs e) =>
		{
			if (_replyPeer.Length != 0 && LanChat.Main != null)
			{
				string[] array = ChatHub.ClipboardFiles();
				string text = ((array.Length != 0) ? array[0] : ChatHub.PastedImage());
				if (text != null)
				{
					e.CancelCommand();
					string[] array2 = ((array.Length != 0) ? array : new string[1] { text });
					foreach (string item in array2)
					{
						if (!_pending.Contains(item))
						{
							_pending.Add(item);
						}
					}
					RenderPending();
				}
			}
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(14.0, 12.0, 14.0, 12.0)
		};
		stackPanel2.Children.Add(grid);
		stackPanel2.Children.Add(_lines);
		stackPanel2.Children.Add(_replyTo);
		stackPanel2.Children.Add(_pendBar);
		stackPanel2.Children.Add(_inputHost);
		Content = new Border
		{
			CornerRadius = new CornerRadius(18.0),
			Background = Brushes.White,
			BorderBrush = new SolidColorBrush(Color.FromArgb(38, 0, 0, 0)),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(12.0),
			SnapsToDevicePixels = true,
			Child = stackPanel2,
			Effect = new DropShadowEffect
			{
				BlurRadius = 30.0,
				ShadowDepth = 6.0,
				Direction = 270.0,
				Opacity = 0.28,
				Color = Colors.Black
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Park();
		};
		Closed += (object? _, EventArgs _) =>
		{
			KeepAsDraft();
		};
	}

	private void KeepAsDraft()
	{
		if (_replyPeer.Length == 0 || !Busy)
		{
			return;
		}
		try
		{
			string key = "chat:" + _replyPeer;
			Dictionary<string, string>? d = Drafts.Get(key);
			string text = Drafts.Field(d, "text").Trim();
			string text2 = _input.Text.Trim();
			string value;
			if (text.Length != 0)
			{
				value = ((text2.Length == 0 || text.Contains(text2, StringComparison.Ordinal)) ? text : (text + " " + text2));
			}
			else
			{
				value = text2;
			}
			List<string> list = Drafts.ReadList(Drafts.Field(d, "files"));
			foreach (string item in _pending)
			{
				if (!list.Contains(item))
				{
					list.Add(Drafts.Keep(item));
				}
			}
			Drafts.Set(key, new Dictionary<string, string>
			{
				["text"] = value,
				["files"] = Drafts.List(list)
			});
		}
		catch
		{
		}
	}

	private void OpenChat()
	{
		string replyPeer = _replyPeer;
		Close();
		_one = null;
		if (!App.ShuttingDown)
		{
			ChatHub.Open(App.EnsureMain(), (replyPeer.Length > 0) ? replyPeer : null);
		}
	}

	private static Wpf.Ui.Controls.Button SmallBtn(string text, bool accent)
	{
		return new Wpf.Ui.Controls.Button
		{
			Content = text,
			FontSize = 11.5,
			FontWeight = (accent ? FontWeights.SemiBold : FontWeights.Normal),
			Padding = (accent ? new Thickness(11.0, 3.0, 11.0, 3.0) : new Thickness(8.0, 3.0, 8.0, 3.0)),
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			Cursor = Cursors.Hand,
			CornerRadius = new CornerRadius(13.0),
			Appearance = ControlAppearance.Secondary,
			Background = new SolidColorBrush(accent ? Color.FromArgb(26, 242, 107, 29) : Color.FromArgb(20, 118, 118, 128)),
			Foreground = (accent ? new SolidColorBrush(Color.FromRgb(194, 65, 12)) : MutedBrush),
			BorderThickness = new Thickness(0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	private void Park()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		Rect workArea = SystemParameters.WorkArea;
		Left = workArea.Right - ActualWidth - 8.0;
		Top = workArea.Bottom - ActualHeight - 8.0;
	}

	private void Add(ChatMessage m)
	{
		if (!m.Mine)
		{
			_replyPeer = m.Conv;
			_replyName = ((m.Conv == "*") ? "Everyone" : m.FromName);
			_replyTo.Text = "Reply to " + _replyName + " — Enter to send";
			_titleText.Text = _replyName;
			_subText.Text = ((ChatHub.Title == "PrintJi Chat") ? "PrintJi Chat" : (ChatHub.Title + " · PrintJi Chat"));
			_avatarHost.Child = ((m.Conv == "*") ? ChatWindow.AvatarVisual(30.0, "Everyone", null, "*") : ChatWindow.AvatarVisual(30.0, m.FromName, LanChat.Main?.AvatarPathOf(m.FromId), m.FromId));
			int num;
			if (m.Conv == "*")
			{
				LanChat main = LanChat.Main;
				num = ((main != null && !main.CanPostRoom) ? 1 : 0);
			}
			else
			{
				num = 0;
			}
			bool flag = (byte)num != 0;
			if (!ChatHub.PinSet)
			{
				_inputHost.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
				_pendBar.Visibility = (flag ? Visibility.Collapsed : ((_pending.Count <= 0) ? Visibility.Collapsed : Visibility.Visible));
				if (flag)
				{
					string text = LanChat.Main?.Shop.AdminName;
					string text2 = ((text != null && text.Length > 0) ? text : "the admin");
					_replyTo.Text = "Announcements — only " + text2 + " writes in Everyone";
				}
			}
		}
		System.Windows.Controls.TextBlock line = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 18.0,
			Foreground = InkBrush
		};
		string who = (m.Mine ? "Me" : m.FromName);
		bool flag2 = m.LinkPath.Length > 0;
		string text3;
		if (flag2)
		{
			text3 = ((m.LinkName.Length > 0) ? m.LinkName : Path.GetFileName(m.LinkPath));
		}
		else
		{
			text3 = "";
		}
		string text4;
		if (flag2)
		{
			text4 = "\ud83d\udd17 " + text3;
		}
		else
		{
			text4 = ((m.FileName.Length > 0) ? ("\ud83d\udcc4 " + m.FileName) : m.Text);
		}
		if (!m.Mine && m.Conv == "*")
		{
			line.Inlines.Add(new Run(who + "  ")
			{
				FontWeight = FontWeights.SemiBold,
				FontSize = 11.5,
				Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12))
			});
		}
		if (ChatHub.PinSet)
		{
			InlineCollection inlines = line.Inlines;
			string text5;
			if (flag2)
			{
				text5 = "\ud83d\udd12 shared a file on the network — open PrintJi Chat to see it";
			}
			else
			{
				text5 = ((m.FileName.Length > 0) ? "\ud83d\udd12 sent a file — open PrintJi Chat to see it" : "\ud83d\udd12 new message — open PrintJi Chat to read");
			}
			inlines.Add(new Run(text5));
			_replyTo.Visibility = Visibility.Collapsed;
			_inputHost.Visibility = Visibility.Collapsed;
		}
		else
		{
			if (flag2)
			{
				if (ChatHub.IsDangerous(text3))
				{
					line.Inlines.Add(new Run(text4));
					line.Inlines.Add(new Run("  — program file, open PrintJi Chat")
					{
						Foreground = new SolidColorBrush(Color.FromRgb(176, 42, 42)),
						FontSize = 11.5
					});
				}
				else
				{
					string path = m.LinkPath;
					Hyperlink hyperlink = new Hyperlink(new Run(text4))
					{
						Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12)),
						TextDecorations = null,
						ToolTip = "Open it from the network — " + path
					};
					hyperlink.Click += async (object _, RoutedEventArgs _) =>
					{
						bool flag3;
						try
						{
							flag3 = await Task.Run(() => File.Exists(path));
						}
						catch
						{
							flag3 = false;
						}
						if (!flag3)
						{
							line.Inlines.Add(new Run("  — not reachable from this PC")
							{
								Foreground = new SolidColorBrush(Color.FromRgb(176, 42, 42)),
								FontSize = 11.5
							});
							return;
						}
						try
						{
							Process.Start(new ProcessStartInfo(path)
							{
								UseShellExecute = true
							});
						}
						catch
						{
						}
					};
					line.Inlines.Add(hyperlink);
				}
				_lines.Children.Add(Bub(line, m.Mine));
				while (_lines.Children.Count > 7)
				{
					_lines.Children.RemoveAt(0);
				}
				UpdateLayout();
				Park();
				return;
			}
			if (!m.Mine && m.FileName.Length > 0 && ChatHub.IsPending(m.FilePath))
			{
				Hyperlink hyperlink2 = new Hyperlink(new Run(text4 + "  — Save…"))
				{
					Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12))
				};
				hyperlink2.Click += (object _, RoutedEventArgs _) =>
				{
					string text6 = ChatHub.SaveAs(this, m);
					if (text6 != null)
					{
						line.Inlines.Clear();
						line.Inlines.Add(new Run(who + ":  \ud83d\udcc4 saved → " + text6));
					}
				};
				line.Inlines.Add(hyperlink2);
			}
			else
			{
				if (m.ForwardFrom.Length > 0)
				{
					line.Inlines.Add(new Run("↪ " + m.ForwardFrom + ":  ")
					{
						FontSize = 11.5,
						Foreground = new SolidColorBrush(Color.FromRgb(138, 140, 148))
					});
				}
				line.Inlines.Add(new Run(text4));
			}
		}
		if (!ChatHub.PinSet && m.FileName.Length > 0 && ChatWindow.IsImageName(m.FileName))
		{
			FrameworkElement frameworkElement = ChatWindow.Picture(m.FilePath, 300.0, 150.0);
			if (frameworkElement != null)
			{
				frameworkElement.Cursor = Cursors.Hand;
				frameworkElement.ToolTip = "Click to see it large";
				frameworkElement.Margin = new Thickness(0.0, 3.0, 0.0, 2.0);
				string path2 = m.FilePath;
				string fname = m.FileName;
				frameworkElement.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
				{
					e.Handled = true;
					ImageViewer.Show(this, path2, fname);
				};
				_lines.Children.Add(frameworkElement);
			}
		}
		_lines.Children.Add(Bub(line, m.Mine));
		if (m.ReplyText.Length > 0 && !ChatHub.PinSet)
		{
			_lines.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "↩ " + ((m.ReplyName.Length > 0) ? (m.ReplyName + ": ") : "") + LanChat.Short(m.ReplyText, 60),
				FontSize = 10.5,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(4.0, -1.0, 0.0, 3.0),
				Foreground = MutedBrush,
				HorizontalAlignment = (m.Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left)
			});
		}
		while (_lines.Children.Count > 6)
		{
			_lines.Children.RemoveAt(0);
		}
		UpdateLayout();
		Park();
	}

	private void Reply()
	{
		if (_replyPeer.Length == 0 || LanChat.Main == null)
		{
			return;
		}
		string text = _input.Text.Trim();
		if (_pending.Count > 0)
		{
			foreach (string item in _pending.ToList())
			{
				LanChat.Main.SendFile(_replyPeer, item);
				Add(new ChatMessage
				{
					Mine = true,
					FromName = "Me",
					FileName = Path.GetFileName(item),
					Conv = _replyPeer
				});
			}
			_pending.Clear();
			RenderPending();
		}
		if (text.Length == 0)
		{
			_input.Clear();
			return;
		}
		_input.Clear();
		LanChat.Main.Send(_replyPeer, text);
		Add(new ChatMessage
		{
			Mine = true,
			FromName = "Me",
			Text = text,
			Conv = _replyPeer
		});
	}
}
