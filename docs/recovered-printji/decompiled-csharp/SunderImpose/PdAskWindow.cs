using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal sealed class PdAskWindow : Window
{
	private string? _answer;

	public static string? Ask(Window owner, string title, string message, string[] ready)
	{
		PdAskWindow pdAskWindow = new PdAskWindow(title, message, ready)
		{
			Owner = owner
		};
		if (pdAskWindow.ShowDialog() != true)
		{
			return null;
		}
		return pdAskWindow._answer;
	}

	private PdAskWindow(string title, string message, string[] ready)
	{
		Title = title;
		Width = 460.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 18.0, 20.0, 0.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = message,
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 5.0, 0.0, 10.0),
			Opacity = 0.75
		});
		System.Windows.Controls.TextBox box = new System.Windows.Controls.TextBox
		{
			MaxLength = 120,
			MinHeight = 32.0,
			FontSize = 13.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			Text = ready[0],
			ToolTip = "The reason the customer will read"
		};
		AutomationProperties.SetName((DependencyObject)(object)box, "Reason");
		foreach (string r in ready)
		{
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Style = (Style)Application.Current.FindResource("DlgSecondary"),
				Content = r,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				HorizontalContentAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
				ToolTip = "Use this reason"
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				box.Text = r;
				box.Focus();
				box.SelectAll();
			};
			stackPanel.Children.Add(button);
		}
		stackPanel.Children.Add(box);
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Do not print",
			Style = (Style)Application.Current.FindResource("DlgPrimary"),
			IsDefault = true
		};
		Wpf.Ui.Controls.Button button3 = new Wpf.Ui.Controls.Button
		{
			Content = "Back",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			IsCancel = true
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			_answer = box.Text.Trim();
			DialogResult = true;
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = false;
		};
		StackPanel child = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Children = 
			{
				(UIElement)button3,
				(UIElement)button2
			}
		};
		StackPanel child2 = new StackPanel
		{
			Children = 
			{
				(UIElement)stackPanel,
				(UIElement)new Border
				{
					Style = (Style)Application.Current.FindResource("DlgBar"),
					Margin = new Thickness(0.0, 16.0, 0.0, 0.0),
					Child = child
				}
			}
		};
		Content = new Border
		{
			Style = (Style)Application.Current.FindResource("SheetCard"),
			Child = child2
		};
		MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed && !(e.OriginalSource is System.Windows.Controls.TextBox))
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			box.Focus();
			box.SelectAll();
		};
	}
}
