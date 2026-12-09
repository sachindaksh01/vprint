using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using SunderLicensing;

namespace SunderImpose;

public partial class UpdateWindow : Window, IComponentConnector
{
	private readonly string _current;

	public UpdateWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		Version version = Assembly.GetExecutingAssembly().GetName().Version;
		_current = (((object)version == null) ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}");
		CurrentText.Text = "You are on version " + _current;
		CheckBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Check();
		};
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Check();
		};
	}

	private async void Check()
	{
		CheckBtn.IsEnabled = false;
		StatusText.Text = "Checking…";
		SetBanner("#FFF5ED", "#9A3412", "Checking for updates…");
		List<FeedVersion> list = await Task.Run(() => UpdateFeed.GetAll("https://printji.in/impose/releases"));
		if (list.Count == 0)
		{
			SetBanner("#FCEBEB", "#A32D2D", "Could not reach the update server. Check your internet connection and try again.");
			StatusText.Text = "Offline.";
			CheckBtn.IsEnabled = true;
			return;
		}
		string version = list[0].Version;
		if (UpdateFeed.IsNewer(version, _current))
		{
			SetBanner("#FFF5ED", "#9A3412", "Update available: version " + version + ".  Close and reopen PrintJi to install it automatically.");
		}
		else
		{
			SetBanner("#E7F7F0", "#0F6E56", "You're up to date  (version " + _current + ").");
		}
		ChangelogHost.Children.Clear();
		foreach (FeedVersion item in list)
		{
			ChangelogHost.Children.Add(BuildEntry(item, item.Version == version));
		}
		StatusText.Text = "Last checked just now.";
		CheckBtn.IsEnabled = true;
	}

	private Border BuildEntry(FeedVersion fv, bool latest)
	{
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = "Version " + fv.Version,
			FontSize = 14.0,
			FontWeight = FontWeights.Medium,
			Foreground = Brush("#1D1D1F")
		});
		if (!string.IsNullOrWhiteSpace(fv.Date))
		{
			stackPanel2.Children.Add(new TextBlock
			{
				Text = "  ·  " + fv.Date,
				FontSize = 12.0,
				Foreground = Brush("#8A8C94"),
				VerticalAlignment = VerticalAlignment.Center
			});
		}
		if (latest)
		{
			Border border = new Border
			{
				Background = Brush("#E7F7F0"),
				CornerRadius = new CornerRadius(20.0),
				Padding = new Thickness(9.0, 2.0, 9.0, 2.0),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			border.Child = new TextBlock
			{
				Text = "latest",
				FontSize = 11.0,
				Foreground = Brush("#0F6E56")
			};
			stackPanel2.Children.Add(border);
		}
		stackPanel.Children.Add(stackPanel2);
		string[] notes = fv.Notes;
		foreach (string text in notes)
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			TextBlock element = new TextBlock
			{
				Text = "•",
				Foreground = Brush("#F26B1D"),
				Margin = new Thickness(2.0, 0.0, 9.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top
			};
			Grid.SetColumn(element, 0);
			TextBlock element2 = new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				Foreground = Brush("#45453F"),
				FontSize = 13.0,
				LineHeight = 20.0
			};
			Grid.SetColumn(element2, 1);
			grid.Children.Add(element);
			grid.Children.Add(element2);
			stackPanel.Children.Add(grid);
		}
		return new Border
		{
			Background = Brush("#FFFFFF"),
			BorderBrush = Brush("#E4E4DE"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(16.0, 13.0, 16.0, 13.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Child = stackPanel
		};
	}

	private void SetBanner(string bg, string fg, string text)
	{
		Banner.Background = Brush(bg);
		BannerText.Foreground = Brush(fg);
		BannerText.Text = text;
	}

	private static SolidColorBrush Brush(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}
}
