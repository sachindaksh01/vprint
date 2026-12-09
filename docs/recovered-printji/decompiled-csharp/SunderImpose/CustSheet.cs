using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal abstract class CustSheet : Window
{
	protected static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(29, 29, 31));

	protected static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(110, 110, 115));

	protected static readonly Brush Faint = new SolidColorBrush(Color.FromRgb(142, 142, 147));

	protected static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(154, 91, 0));

	protected static readonly Brush Danger = new SolidColorBrush(Color.FromRgb(176, 42, 42));

	protected readonly StackPanel Body = new StackPanel
	{
		Margin = new Thickness(22.0, 20.0, 22.0, 14.0)
	};

	protected readonly StackPanel Buttons = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly int _introEnd;

	private string? _draftKey;

	private Func<Dictionary<string, string>>? _draftRead;

	private Action? _draftFresh;

	internal bool TestRestored => _draftFresh != null;

	protected CustSheet(string title, string sub, double width)
	{
		Title = title;
		Width = width;
		SizeToContent = SizeToContent.Height;
		WindowFit.Apply(this);
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		Body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink
		});
		if (sub.Length > 0)
		{
			Body.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = sub,
				FontSize = 12.0,
				Foreground = Muted,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 14.0)
			});
		}
		_introEnd = Body.Children.Count;
		Border element = new Border
		{
			Style = Res("DlgBar"),
			Child = Buttons
		};
		Grid grid = new Grid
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
			Content = Body,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(element2, 0);
		Grid.SetRow(element, 1);
		grid.Children.Add(element2);
		grid.Children.Add(element);
		Content = new Border
		{
			Style = Res("SheetCard"),
			Margin = new Thickness(12.0),
			Child = grid
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				DialogResult = false;
			}
		};
	}

	protected static Style? Res(string key)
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

	protected System.Windows.Controls.TextBox Field(string label, string placeholderHint, string value = "", int max = 120, bool multi = false)
	{
		Body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = label,
			FontSize = 12.0,
			FontWeight = FontWeights.Medium,
			Foreground = Ink,
			Margin = new Thickness(1.0, 0.0, 0.0, 4.0)
		});
		System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
		{
			Style = Res("FieldBox"),
			Text = value,
			MaxLength = max,
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
			AcceptsReturn = multi,
			TextWrapping = ((!multi) ? TextWrapping.NoWrap : TextWrapping.Wrap),
			MinHeight = (multi ? 58 : 0),
			VerticalContentAlignment = ((!multi) ? VerticalAlignment.Center : VerticalAlignment.Top)
		};
		Body.Children.Add(textBox);
		Body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = placeholderHint,
			FontSize = 11.0,
			Foreground = Faint,
			Margin = new Thickness(1.0, 1.0, 0.0, 11.0)
		});
		return textBox;
	}

	protected Wpf.Ui.Controls.Button Primary(string text)
	{
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = text,
			Style = Res("DlgPrimary"),
			MinWidth = 104.0
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Cancel",
			Style = Res("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = false;
		};
		Buttons.Children.Add(button2);
		Buttons.Children.Add(button);
		return button;
	}

	internal void TestKeepDraft()
	{
		SaveDraftNow();
	}

	internal void TestStartFresh()
	{
		_draftFresh?.Invoke();
	}

	internal List<string> TestTexts()
	{
		return (from t in Body.Children.OfType<System.Windows.Controls.TextBox>()
			select t.Text).ToList();
	}

	internal void TestSetTexts(params string[] values)
	{
		List<System.Windows.Controls.TextBox> list = Body.Children.OfType<System.Windows.Controls.TextBox>().ToList();
		for (int i = 0; i < values.Length && i < list.Count; i++)
		{
			list[i].Text = values[i];
		}
	}

	protected void UseDraft(string key, Func<Dictionary<string, string>> read, Action<Dictionary<string, string>> apply)
	{
		//IL_0145: Unknown result type (might be due to invalid IL or missing references)
		//IL_014a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0163: Expected Obj, but got Unknown
		_draftKey = key;
		_draftRead = read;
		Dictionary<string, string> dictionary = Drafts.Get(key);
		if (dictionary != null)
		{
			apply(dictionary);
			System.Windows.Controls.TextBlock line = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.5,
				Foreground = Warn,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(1.0, -6.0, 0.0, 12.0)
			};
			line.Inlines.Add(new Run("Restored what was typed here and not saved.  "));
			Hyperlink hyperlink = new Hyperlink(new Run("Start fresh"))
			{
				Foreground = Muted
			};
			_draftFresh = () =>
			{
				Drafts.Clear(key);
				apply(new Dictionary<string, string>());
				Body.Children.Remove(line);
			};
			hyperlink.Click += (object _, RoutedEventArgs _) =>
			{
				_draftFresh();
			};
			line.Inlines.Add(hyperlink);
			Body.Children.Insert(_introEnd, line);
		}
		DispatcherTimer tick = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.5)
		};
		tick.Tick += (object? _, EventArgs _) =>
		{
			SaveDraftNow();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			tick.Start();
		};
		Closed += (object? _, EventArgs _) =>
		{
			tick.Stop();
			if (DialogResult == true)
			{
				Drafts.Clear(key);
			}
			else
			{
				SaveDraftNow();
			}
		};
	}

	protected void SaveDraftNow()
	{
		if (_draftKey == null || _draftRead == null || DialogResult == true)
		{
			return;
		}
		try
		{
			Drafts.Set(_draftKey, _draftRead());
		}
		catch
		{
		}
	}

	protected Func<string> Segments(string label, (string Key, string Text)[] items, string selected, Action<string>? changed = null)
	{
		Action<string> set;
		return Segments(label, items, selected, out set, changed);
	}

	protected Func<string> Segments(string label, (string Key, string Text)[] items, string selected, out Action<string> set, Action<string>? changed = null)
	{
		Body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = label,
			FontSize = 12.0,
			FontWeight = FontWeights.Medium,
			Foreground = Ink,
			Margin = new Thickness(1.0, 0.0, 0.0, 5.0)
		});
		Border border = new Border
		{
			Style = Res("SegmentBox"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		string current = selected;
		List<(string Key, Wpf.Ui.Controls.Button B)> buttons = new List<(string, Wpf.Ui.Controls.Button)>();
		(string, string)[] array = items;
		for (int i = 0; i < array.Length; i++)
		{
			(string, string) tuple = array[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = item2,
				Style = Res("Segment"),
				Margin = new Thickness(1.0, 0.0, 1.0, 0.0)
			};
			string k = item;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				current = ((current == k && k.Length > 0 && items.Length == 2 && items.All(((string Key, string Text) tuple2) => tuple2.Key.Length > 0)) ? "" : k);
				Paint();
				changed?.Invoke(current);
			};
			buttons.Add((item, button));
			stackPanel.Children.Add(button);
		}
		Paint();
		border.Child = stackPanel;
		Body.Children.Add(border);
		set = (string v) =>
		{
			if (v.Length == 0 || items.Any(((string Key, string Text) tuple2) => tuple2.Key == v))
			{
				current = v;
				Paint();
				changed?.Invoke(current);
			}
		};
		return () => current;
		void Paint()
		{
			foreach (var item3 in buttons)
			{
				var (text, _) = item3;
				item3.B.Appearance = ((!(text == current)) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			}
		}
	}
}
