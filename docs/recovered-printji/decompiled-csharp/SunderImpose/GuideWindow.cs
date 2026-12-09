using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class GuideWindow : FluentWindow
{
	public const string Root = "https://printji.in/impose/guide/";

	private readonly WebView2 _web = new WebView2();

	private readonly System.Windows.Controls.TextBlock _offline = new System.Windows.Controls.TextBlock
	{
		Visibility = Visibility.Collapsed,
		TextWrapping = TextWrapping.Wrap,
		TextAlignment = TextAlignment.Center,
		Margin = new Thickness(40.0),
		FontSize = 14.5,
		VerticalAlignment = VerticalAlignment.Center
	};

	private static bool RuntimePresent
	{
		get
		{
			try
			{
				return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
			}
			catch
			{
				return false;
			}
		}
	}

	public static string UrlFor(string? slug)
	{
		string text = (string.IsNullOrWhiteSpace(slug) ? "index" : slug.Trim());
		return "https://printji.in/impose/guide/" + text + ".html?lang=" + (HelpText.Hi ? "hi" : "en");
	}

	public static void Open(Window? owner, string? slug = null)
	{
		string url = UrlFor(slug);
		if (!RuntimePresent)
		{
			App.OpenUrl(url);
			return;
		}
		try
		{
			GuideWindow guideWindow = new GuideWindow(url);
			if (owner != null && owner.IsLoaded && owner != guideWindow)
			{
				guideWindow.Owner = owner;
			}
			guideWindow.Show();
		}
		catch
		{
			App.OpenUrl(url);
		}
	}

	private GuideWindow(string url)
	{
		GuideWindow guideWindow = this;
		Title = "PrintJi — guides";
		Width = 1060.0;
		Height = 840.0;
		MinWidth = 520.0;
		MinHeight = 420.0;
		ExtendsContentIntoTitleBar = true;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		WindowFit.Apply(this);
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
					Height = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		TitleBar element = new TitleBar
		{
			Title = "Guides",
			Height = 44.0,
			ShowMaximize = true
		};
		Grid.SetRow(element, 0);
		grid.Children.Add(element);
		Grid element2 = new Grid
		{
			Children = 
			{
				(UIElement)_web,
				(UIElement)_offline
			}
		};
		Grid.SetRow(element2, 1);
		grid.Children.Add(element2);
		Content = grid;
		KeyDown += (object _, KeyEventArgs k) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)k.Key == 13)
			{
				guideWindow.Close();
			}
		};
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			await guideWindow.StartAsync(url);
		};
		Closed += (object? _, EventArgs _) =>
		{
			try
			{
				guideWindow._web.Dispose();
			}
			catch
			{
			}
		};
	}

	private async Task StartAsync(string url)
	{
		try
		{
			string text = Path.Combine(Path.GetTempPath(), "SunderAI", "webview");
			Directory.CreateDirectory(text);
			CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, text);
			await _web.EnsureCoreWebView2Async(environment);
			CoreWebView2 coreWebView = _web.CoreWebView2;
			coreWebView.Settings.AreDevToolsEnabled = false;
			coreWebView.Settings.AreDefaultContextMenusEnabled = false;
			coreWebView.Settings.IsStatusBarEnabled = false;
			coreWebView.Settings.AreBrowserAcceleratorKeysEnabled = false;
			coreWebView.NewWindowRequested += (object? _, CoreWebView2NewWindowRequestedEventArgs e) =>
			{
				e.Handled = true;
				App.OpenUrl(e.Uri);
			};
			coreWebView.NavigationStarting += (object? _, CoreWebView2NavigationStartingEventArgs e) =>
			{
				if (!e.Uri.StartsWith("https://printji.in/impose/guide/", StringComparison.OrdinalIgnoreCase))
				{
					e.Cancel = true;
					App.OpenUrl(e.Uri);
				}
			};
			coreWebView.NavigationCompleted += (object? _, CoreWebView2NavigationCompletedEventArgs e) =>
			{
				if (!e.IsSuccess)
				{
					ShowOffline(url);
				}
			};
			_web.Source = new Uri(url);
		}
		catch
		{
			App.OpenUrl(url);
			Close();
		}
	}

	private void ShowOffline(string url)
	{
		_web.Visibility = Visibility.Collapsed;
		_offline.Visibility = Visibility.Visible;
		_offline.Text = (HelpText.Hi ? "ग\u093eइड इ\u0902टरन\u0947ट स\u0947 आत\u0940 ह\u0948, और अभ\u0940 व\u094b नह\u0940\u0902 म\u093fल रह\u0940।\n\nइ\u0902टरन\u0947ट ज\u093e\u0901चकर द\u094bब\u093eर\u093e क\u094bश\u093fश क\u0940ज\u093fए।" : "The guides come from the internet, and it cannot be reached right now.\n\nCheck the connection and try again.");
		Telemetry.Log("error", "guide", "offline: " + url);
	}
}
