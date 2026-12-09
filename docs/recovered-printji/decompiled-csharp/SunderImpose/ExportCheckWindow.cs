using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class ExportCheckWindow : Window
{
	private static readonly Brush Ink = Frozen(29, 29, 31);

	private static readonly Brush Body = Frozen(69, 69, 63);

	private static Brush Frozen(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
		((Freezable)solidColorBrush).Freeze();
		return solidColorBrush;
	}

	private ExportCheckWindow(string file, IReadOnlyList<CheckFinding> found)
	{
		Title = "Before you export";
		Width = 520.0;
		SizeToContent = SizeToContent.Height;
		WindowStyle = WindowStyle.None;
		ResizeMode = ResizeMode.NoResize;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ShowInTaskbar = false;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		WindowFit.Apply(this);
		int num = Enumerable.Count(found, (CheckFinding f) => f.Problem);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0, 22.0, 24.0, 14.0)
		};
		WrapPanel element = new WrapPanel
		{
			Children = 
			{
				(UIElement)Chip((num <= 0) ? "All good" : ((num == 1) ? "1 to look at" : (num + " to look at")), num > 0),
				(UIElement)new System.Windows.Controls.TextBlock
				{
					Text = "Before you export",
					FontSize = 15.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = Ink,
					Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				}
			}
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = file,
			FontSize = 12.0,
			Foreground = Body,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(24.0, 0.0, 24.0, 18.0)
		};
		foreach (CheckFinding item in found.OrderByDescending((CheckFinding f) => f.Problem))
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(52.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			Border border = Chip(item.Problem ? "Look" : "OK", item.Problem);
			border.VerticalAlignment = VerticalAlignment.Top;
			border.HorizontalAlignment = HorizontalAlignment.Left;
			border.Margin = new Thickness(0.0, 1.0, 0.0, 0.0);
			grid.Children.Add(border);
			System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
			{
				Text = item.Text,
				FontSize = 13.0,
				Foreground = (item.Problem ? Ink : Body),
				TextWrapping = TextWrapping.Wrap,
				LineHeight = 19.0
			};
			Grid.SetColumn(element2, 1);
			grid.Children.Add(element2);
			stackPanel2.Children.Add(grid);
		}
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Global settings › Check before every export switches each check on or off.",
			FontSize = 11.5,
			Foreground = (((Brush)Application.Current.TryFindResource("TextTertiary")) ?? Body),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		ScrollViewer element3 = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = new StackPanel
			{
				Children = 
				{
					(UIElement)stackPanel,
					(UIElement)stackPanel2
				}
			}
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Back to the layout",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		Wpf.Ui.Controls.Button go = new Wpf.Ui.Controls.Button
		{
			Content = "Export anyway",
			Style = (Style)Application.Current.FindResource("DlgPrimary"),
			MinWidth = 120.0
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = false;
			Close();
		};
		go.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = true;
			Close();
		};
		Border element4 = new Border
		{
			Style = (Style)Application.Current.FindResource("DlgBar"),
			Child = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				HorizontalAlignment = HorizontalAlignment.Right,
				Children = 
				{
					(UIElement)button,
					(UIElement)go
				}
			}
		};
		Grid grid2 = new Grid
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
			},
			Children = { (UIElement)element3 }
		};
		Grid.SetRow(element4, 1);
		grid2.Children.Add(element4);
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Child = grid2
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			//IL_0024: Unknown result type (might be due to invalid IL or missing references)
			//IL_002b: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				DialogResult = true;
				Close();
				e.Handled = true;
			}
			else if ((int)e.Key == 13)
			{
				DialogResult = false;
				Close();
				e.Handled = true;
			}
		};
		ContentRendered += (object? _, EventArgs _) =>
		{
			go.Focus();
		};
	}

	private static Border Chip(string text, bool look)
	{
		return new Border
		{
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
			VerticalAlignment = VerticalAlignment.Center,
			Background = (look ? Frozen(byte.MaxValue, 243, 220) : Frozen(227, 245, 234)),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = (look ? Frozen(138, 90, 0) : Frozen(22, 121, 74))
			}
		};
	}

	public static bool Ask(Window owner, string file, IReadOnlyList<CheckFinding> found)
	{
		if (!found.Any((CheckFinding f) => f.Problem))
		{
			return true;
		}
		if (PromptWindow.Headless)
		{
			return true;
		}
		bool valueOrDefault = new ExportCheckWindow(file, found).OwnedBy(owner).ShowDialog() == true;
		Telemetry.Log("module", "exportcheck", (valueOrDefault ? "export" : "back") + " · " + string.Join("+", from f in found
			where f.Problem
			select f.Key));
		return valueOrDefault;
	}

	internal static ExportCheckWindow ForRender()
	{
		return new ExportCheckWindow("Sharma Traders cards.pdf", new List<CheckFinding>
		{
			new CheckFinding("sizes", Problem: true, "Pages are 2 sizes: 4 × 90 × 54 mm, 1 × 210 × 297 mm (page 1)."),
			new CheckFinding("slot", Problem: true, "Page 3 is 94 × 58 mm in a 90 × 54 mm slot: it reaches 2 mm into its neighbours."),
			new CheckFinding("off", Problem: false, "Everything sits on the sheet."),
			new CheckFinding("pictures", Problem: false, "The picture marks were found."),
			new CheckFinding("forms", Problem: false, "No comments or form fields.")
		});
	}
}
