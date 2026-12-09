using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal sealed class PdSetupWindow : Window
{
	public PdSetupWindow(PdShop shop, PdLocal local, List<string> printers)
	{
		PdSetupWindow pdSetupWindow = this;
		Title = "Print Desk — shop QR and settings";
		Width = 760.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Background = Brushes.White;
		ShowInTaskbar = false;
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		SolidColorBrush foreground = new SolidColorBrush(Color.FromRgb(27, 42, 74));
		SolidColorBrush sub = new SolidColorBrush(Color.FromRgb(71, 80, 102));
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(226, 230, 238));
		Grid grid = new Grid
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 4.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(250.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 22.0, 0.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "YOUR SHOP'S QR",
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = sub
		});
		System.Windows.Controls.Image image = new System.Windows.Controls.Image
		{
			Width = 210.0,
			Height = 210.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0),
			Source = QrCode.Draw(shop.Link, 210.0, Color.FromRgb(27, 42, 74)),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		RenderOptions.SetEdgeMode((DependencyObject)(object)image, EdgeMode.Aliased);
		stackPanel.Children.Add(new Border
		{
			BorderBrush = solidColorBrush,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(8.0),
			Background = Brushes.White,
			Child = image,
			HorizontalAlignment = HorizontalAlignment.Left
		});
		System.Windows.Controls.TextBox element = new System.Windows.Controls.TextBox
		{
			Text = shop.Link.Replace("https://", ""),
			IsReadOnly = true,
			BorderThickness = new Thickness(0.0),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = foreground,
			Background = Brushes.Transparent,
			ToolTip = "The same page as the QR — a customer can also type it"
		};
		AutomationProperties.SetName((DependencyObject)(object)element, "The shop's print address");
		stackPanel.Children.Add(element);
		System.Windows.Controls.TextBlock said = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.0,
			Foreground = sub,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		Wpf.Ui.Controls.Button poster = new Wpf.Ui.Controls.Button
		{
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Content = "Print the QR poster (A4)",
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			ToolTip = "An A4 sheet for the counter: Scan to print, the QR and the three steps"
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Content = "Copy the address",
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			ToolTip = "Copy the address to send on WhatsApp"
		};
		stackPanel.Children.Add(poster);
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(said);
		grid.Children.Add(stackPanel);
		StackPanel col = new StackPanel();
		CheckBox on = new CheckBox
		{
			Content = "Take files from customers",
			IsChecked = shop.IsOn,
			FontSize = 13.5,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			ToolTip = "Switch off when the shop is closed: the QR page then says the shop is not taking files"
		};
		col.Children.Add(on);
		System.Windows.Controls.TextBox name = Box("Shop name (customers see it)", shop.Name, 80, "The name at the top of the customer's page and on the poster");
		System.Windows.Controls.TextBox city = Box("City / area", shop.City, 60, "Shown under the shop's name");
		System.Windows.Controls.TextBox note = Box("A line for customers (optional)", shop.Note, 160, "For example: Colour print and lamination also available");
		ComboBox keep = Pick("Delete a customer's files", new (string, string)[5]
		{
			("0", "As soon as they are printed"),
			("15", "15 minutes after printing"),
			("60", "1 hour after printing"),
			("240", "4 hours after printing"),
			("1440", "1 day after printing")
		}, new int[5] { 0, 15, 60, 240, 1440 }.Contains(shop.KeepMin) ? shop.KeepMin.ToString() : "60", "Keeping them a while lets you print again if the paper jams. Files nobody printed are deleted after a day.");
		col.Children.Add(new Border
		{
			Height = 1.0,
			Background = solidColorBrush,
			Margin = new Thickness(0.0, 4.0, 0.0, 12.0)
		});
		col.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "THIS PC'S PRINTERS",
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = sub,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		string def = PrintDesk.WindowsDefault();
		List<(string, string)> list = new List<(string, string)> { ("", "Windows' default printer" + ((def.Length > 0) ? (" (" + def + ")") : "")) };
		list.AddRange(printers.Select((string p) => (p, p)));
		ComboBox bw = Pick("Black & white prints go to", list, local.BwPrinter, "The printer used for black & white files unless you pick another for one file");
		ComboBox colr = Pick("Colour prints go to", list, local.ColPrinter, "The printer used for colour files unless you pick another for one file");
		List<string> list2 = PrintDesk.Papers((local.BwPrinter.Length > 0) ? local.BwPrinter : def);
		if (!list2.Contains("A4"))
		{
			list2.Insert(0, "A4");
		}
		ComboBox paper = Pick("Paper", from p in list2.Take(40)
			select (p, p), local.Paper, "The paper in the tray. A printer that does not have this size uses its own setting.");
		CheckBox listen = new CheckBox
		{
			Content = "Keep taking files when the Print Desk window is closed (PrintJi must be running)",
			IsChecked = local.Listen,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 8.0),
			ToolTip = "A new file plays a sound and shows a note near the clock"
		};
		CheckBox sound = new CheckBox
		{
			Content = "Play a sound when a file arrives",
			IsChecked = local.Sound,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			ToolTip = "A short Windows sound for every new customer"
		};
		col.Children.Add(listen);
		col.Children.Add(sound);
		Grid.SetColumn(col, 1);
		grid.Children.Add(col);
		poster.Click += async (object _, RoutedEventArgs _) =>
		{
			string text = Val(bw);
			string p = ((text != null && text.Length > 0) ? text : def);
			if (p.Length == 0)
			{
				said.Text = "No printer is installed on this PC.";
			}
			else
			{
				poster.IsEnabled = false;
				said.Text = "Sending the poster to " + p + "…";
				PdShop live = new PdShop
				{
					Code = shop.Code,
					Link = shop.Link,
					Name = ((name.Text.Trim().Length > 0) ? name.Text.Trim() : shop.Name),
					City = city.Text.Trim()
				};
				PrintDesk.PrintResult printResult = await Task.Run(() => PrintDesk.PrintPoster(live, p));
				poster.IsEnabled = true;
				said.Text = (printResult.Ok ? ("The poster was sent to " + p + ".") : printResult.Error);
			}
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				Clipboard.SetText(shop.Link);
				said.Text = "Copied: " + shop.Link.Replace("https://", "");
			}
			catch
			{
				said.Text = "Could not copy — select the address and press Ctrl+C.";
			}
		};
		System.Windows.Controls.TextBlock err = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			Foreground = new SolidColorBrush(Color.FromRgb(180, 35, 24)),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		Wpf.Ui.Controls.Button save = new Wpf.Ui.Controls.Button
		{
			Content = "Save",
			Style = (Style)Application.Current.FindResource("DlgPrimary"),
			IsDefault = true
		};
		Wpf.Ui.Controls.Button element2 = new Wpf.Ui.Controls.Button
		{
			Content = "Cancel",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			IsCancel = true
		};
		save.Click += async (object _, RoutedEventArgs _) =>
		{
			save.IsEnabled = false;
			err.Text = "";
			var (pdShop, text) = await PrintDesk.SaveShopAsync(new PdShop
			{
				Code = shop.Code,
				Link = shop.Link,
				Name = name.Text.Trim(),
				City = city.Text.Trim(),
				Note = note.Text.Trim(),
				IsOn = (on.IsChecked == true),
				KeepMin = (int.TryParse(Val(keep), out var result) ? result : 60)
			});
			if (pdShop == null)
			{
				err.Text = text;
				save.IsEnabled = true;
			}
			else
			{
				local.BwPrinter = Val(bw);
				local.ColPrinter = Val(colr);
				PdLocal pdLocal = local;
				string text2 = Val(paper);
				pdLocal.Paper = ((text2 != null && text2.Length > 0) ? text2 : "A4");
				local.Listen = listen.IsChecked == true;
				local.Sound = sound.IsChecked == true;
				local.Save();
				pdSetupWindow.DialogResult = true;
			}
		};
		Grid grid2 = new Grid
		{
			Margin = new Thickness(20.0, 10.0, 20.0, 14.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.Children.Add(err);
		StackPanel element3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)element2,
				(UIElement)save
			}
		};
		Grid.SetColumn(element3, 1);
		grid2.Children.Add(element3);
		Border border = new Border
		{
			BorderBrush = solidColorBrush,
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Child = grid2
		};
		DockPanel.SetDock(border, Dock.Bottom);
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		border.TabGroup(1);
		dockPanel.Children.Add(border);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = grid,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false,
			Padding = new Thickness(0.0, 0.0, 0.0, 10.0)
		}.TabGroup(0));
		Content = dockPanel;
		System.Windows.Controls.TextBox Box(string label, string value, int max, string tip)
		{
			col.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = label,
				FontSize = 12.5,
				Foreground = sub,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
			System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
			{
				Text = value,
				MaxLength = max,
				MinHeight = 32.0,
				FontSize = 13.5,
				VerticalContentAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				ToolTip = tip
			};
			AutomationProperties.SetName((DependencyObject)(object)textBox, label);
			col.Children.Add(textBox);
			return textBox;
		}
		ComboBox Pick(string label, IEnumerable<(string Value, string Text)> items, string value, string tip)
		{
			col.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = label,
				FontSize = 12.5,
				Foreground = sub,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
			ComboBox comboBox = new ComboBox
			{
				MinHeight = 32.0,
				FontSize = 13.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				ToolTip = tip
			};
			AutomationProperties.SetName((DependencyObject)(object)comboBox, label);
			foreach (var item in items)
			{
				ItemCollection items2 = comboBox.Items;
				ComboBoxItem comboBoxItem = new ComboBoxItem
				{
					Content = item.Text
				};
				(comboBoxItem.Tag, _) = item;
				items2.Add(comboBoxItem);
			}
			comboBox.SelectedItem = comboBox.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem i) => (string)i.Tag == value) ?? comboBox.Items.Cast<ComboBoxItem>().FirstOrDefault();
			col.Children.Add(comboBox);
			return comboBox;
		}
		static string Val(ComboBox c)
		{
			if (!(c.SelectedItem is ComboBoxItem { Tag: string tag }))
			{
				return "";
			}
			return tag;
		}
	}

	internal static PdSetupWindow ForRender()
	{
		return new PdSetupWindow(new PdShop
		{
			Code = "K7M4QX",
			Link = "https://printji.in/p/K7M4QX",
			Name = "Sharma Cyber Cafe",
			City = "Karnal",
			Note = "Colour print and lamination also available"
		}, new PdLocal
		{
			BwPrinter = "HP LaserJet M1136 MFP",
			ColPrinter = "EPSON L3250 Series"
		}, new List<string> { "HP LaserJet M1136 MFP", "EPSON L3250 Series" });
	}
}
