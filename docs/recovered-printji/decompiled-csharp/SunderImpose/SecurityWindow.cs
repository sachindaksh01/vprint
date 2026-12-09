using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class SecurityWindow : Window
{
	private const string BackupNote = "Your shop keeps a cloud backup of every chat and its files, so a reinstalled or replaced PC gets its history back and nothing is lost if a PC fails. That copy is sealed with a key made from your shop's serial: it is protected from everyone outside your shop, but it is not end-to-end — a replacement PC has to be able to open it, and the licence server knows your serial too.";

	public static void Show(Window owner, string conv)
	{
		if (LanChat.Main != null)
		{
			SecurityWindow securityWindow = new SecurityWindow(conv);
			securityWindow.Owner = owner;
			securityWindow.ShowDialog();
		}
	}

	private static SolidColorBrush Rgb(byte r, byte g, byte b)
	{
		return new SolidColorBrush(Color.FromRgb(r, g, b));
	}

	internal static Window ForRender(string conv)
	{
		return new SecurityWindow(conv);
	}

	private SecurityWindow(string conv)
	{
		SecurityWindow securityWindow = this;
		LanChat chat = LanChat.Main;
		Title = "End-to-end encryption";
		Width = 480.0;
		SizeToContent = SizeToContent.Height;
		WindowFit.Apply(this);
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		ChatPeer chatPeer = ((conv == "*") ? null : chat.Peer(conv));
		string text = chatPeer?.Name;
		string text2 = ((text != null && text.Length > 0) ? text : "this PC");
		bool flag = ((!(conv == "*")) ? (chatPeer?.E2E ?? false) : (chat.Peers.Count == 0 || chat.Peers.All((ChatPeer p) => p.E2E)));
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(26.0, 22.0, 26.0, 18.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel2.Children.Add(new Border
		{
			Width = 44.0,
			Height = 44.0,
			CornerRadius = new CornerRadius(12.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			Background = (flag ? Rgb(227, 243, 232) : Rgb(byte.MaxValue, 241, 214)),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = (flag ? "\ue72e" : "\ue785"),
				FontFamily = new FontFamily("Segoe MDL2 Assets"),
				FontSize = 20.0,
				Foreground = (flag ? Rgb(31, 122, 69) : Rgb(180, 106, 0)),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		});
		StackPanel stackPanel3 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (flag ? "End-to-end encrypted" : "Not end-to-end encrypted yet"),
			FontSize = 17.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Rgb(29, 29, 31)
		});
		stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = ((conv == "*") ? "Everyone — the whole shop" : ("Chat with " + text2)),
			FontSize = 12.0,
			Foreground = Rgb(138, 140, 148)
		});
		stackPanel2.Children.Add(stackPanel3);
		stackPanel.Children.Add(stackPanel2);
		if (conv == "*")
		{
			stackPanel.Children.Add(Para("Every line and file you send to Everyone travels sealed separately for each PC in the shop, with a key that only your PC and that PC can work out. The internet relay carries sealed bytes only — nobody can read a line on its way."));
			stackPanel.Children.Add(Para("Your shop keeps a cloud backup of every chat and its files, so a reinstalled or replaced PC gets its history back and nothing is lost if a PC fails. That copy is sealed with a key made from your shop's serial: it is protected from everyone outside your shop, but it is not end-to-end — a replacement PC has to be able to open it, and the licence server knows your serial too."));
			StackPanel stackPanel4 = new StackPanel
			{
				Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
			};
			foreach (ChatPeer peer in chat.Peers)
			{
				stackPanel4.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = (peer.E2E ? "\ud83d\udd12  " : "\ud83d\udd13  ") + ((peer.Name.Length > 0) ? peer.Name : ("PC " + peer.Id.Substring(0, Math.Min(6, peer.Id.Length)))) + (peer.E2E ? "" : "  — older PrintJi, not sealed for that PC yet"),
					FontSize = 12.5,
					Margin = new Thickness(4.0, 2.0, 0.0, 2.0),
					Foreground = Rgb(60, 60, 67)
				});
			}
			if (chat.Peers.Count == 0)
			{
				stackPanel4.Children.Add(Para("No other PC has joined yet.", 12.0, Rgb(138, 140, 148)));
			}
			stackPanel.Children.Add(stackPanel4);
			stackPanel.Children.Add(Para("Open a person's chat to see the security code you share with that PC.", 11.5, Rgb(138, 140, 148)));
		}
		else if (chatPeer == null || !chatPeer.E2E)
		{
			stackPanel.Children.Add(Para(text2 + "'s PC runs an older PrintJi that has no chat key yet. Messages to it are still sealed for your shop (nobody outside your serial can read them), but not for that PC alone — so they are not end-to-end."));
			stackPanel.Children.Add(Para("This switches on by itself: PrintJi updates at launch, and the moment that PC has a key, everything to it is sealed end-to-end. Nothing to set up.", 12.5, Rgb(60, 60, 67)));
		}
		else
		{
			stackPanel.Children.Add(Para("Messages and files between this PC and " + text2 + "'s PC travel sealed with a key that exists only on these two PCs. The internet relay carries sealed bytes only — nobody can read a line on its way."));
			stackPanel.Children.Add(Para("Your shop keeps a cloud backup of every chat and its files, so a reinstalled or replaced PC gets its history back and nothing is lost if a PC fails. That copy is sealed with a key made from your shop's serial: it is protected from everyone outside your shop, but it is not end-to-end — a replacement PC has to be able to open it, and the licence server knows your serial too."));
			if (chatPeer.KeyChanged)
			{
				Border element = new Border
				{
					Background = Rgb(byte.MaxValue, 246, 229),
					BorderBrush = Rgb(243, 223, 179),
					BorderThickness = new Thickness(1.0),
					CornerRadius = new CornerRadius(9.0),
					Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
					Child = Para("⚠ " + text2 + "'s security code changed recently. That happens when PrintJi is reinstalled or reset on that PC. If nobody did that, compare the code below in person before sharing anything sensitive.", 12.0, Rgb(138, 90, 0), new Thickness(0.0))
				};
				stackPanel.Children.Add(element);
			}
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "SECURITY CODE",
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = Rgb(138, 140, 148),
				Margin = new Thickness(2.0, 4.0, 0.0, 6.0)
			});
			string text3 = chat.SecurityCode(conv);
			stackPanel.Children.Add(new Border
			{
				Background = Brushes.White,
				BorderBrush = Rgb(226, 228, 233),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = text3,
					FontFamily = new FontFamily("Consolas"),
					FontSize = 17.0,
					LineHeight = 26.0,
					Foreground = Rgb(29, 29, 31),
					TextAlignment = TextAlignment.Center
				}
			});
			stackPanel.Children.Add(Para("The same 60 digits show on " + text2 + "'s PC (open this chat there → the lock button). Compare them in person or over a call to be sure nobody sits between the two PCs. The code only changes when PrintJi is reinstalled on either side.", 11.5, Rgb(138, 140, 148), new Thickness(0.0, 10.0, 0.0, 0.0)));
		}
		Border border = new Border
		{
			Style = (Style)Application.Current.FindResource("DlgBar")
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition(),
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Grid.SetColumn(stackPanel5, 1);
		if (chatPeer != null && chatPeer.E2E)
		{
			Wpf.Ui.Controls.Button copy = new Wpf.Ui.Controls.Button
			{
				Content = "Copy code",
				Style = (Style)Application.Current.FindResource("DlgSecondary"),
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
			};
			copy.Click += (object _, RoutedEventArgs _) =>
			{
				try
				{
					Clipboard.SetText(chat.SecurityCode(conv).Replace('\n', ' '));
					copy.Content = "Copied";
				}
				catch
				{
				}
			};
			stackPanel5.Children.Add(copy);
			if (chatPeer.KeyChanged)
			{
				Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
				{
					Content = "I checked — clear warning",
					Style = (Style)Application.Current.FindResource("DlgSecondary"),
					Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					chat.ClearKeyChanged(conv);
					securityWindow.Close();
				};
				stackPanel5.Children.Add(button);
			}
		}
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Done",
			Style = (Style)Application.Current.FindResource("DlgPrimary")
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			securityWindow.Close();
		};
		stackPanel5.Children.Add(button2);
		grid.Children.Add(stackPanel5);
		border.Child = grid;
		Grid grid2 = new Grid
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
			}
		};
		Grid.SetRow(border, 1);
		grid2.Children.Add(stackPanel);
		grid2.Children.Add(border);
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Child = grid2
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0009: Invalid comparison between Unknown and I4
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_000e: Invalid comparison between Unknown and I4
			Key key = e.Key;
			if (((int)key == 6 || (int)key == 13) ? true : false)
			{
				securityWindow.Close();
			}
		};
		static System.Windows.Controls.TextBlock Para(string text4, double size = 12.5, SolidColorBrush? color = null, Thickness? margin = null)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = text4,
				FontSize = size,
				TextWrapping = TextWrapping.Wrap,
				LineHeight = size * 1.5,
				Foreground = (color ?? Rgb(60, 60, 67)),
				Margin = (margin ?? new Thickness(0.0, 0.0, 0.0, 10.0))
			};
		}
	}
}
