using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class StudioWindow : FluentWindow
{
	private const string Host = "studio.printji.invalid";

	private readonly WebView2 _web = new WebView2();

	private readonly double _thickness;

	private string? _shot;

	private string? _shotArt;

	private Action<bool>? _shotDone;

	private double _shotFold = -1.0;

	public static string Folder => Path.Combine(AppContext.BaseDirectory, "Studio");

	public static bool Available
	{
		get
		{
			try
			{
				return File.Exists(Path.Combine(Folder, "index.html")) && !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
			}
			catch
			{
				return false;
			}
		}
	}

	public static bool Offers(string key)
	{
		return !string.IsNullOrEmpty(key);
	}

	public static string Url(string key, string label, double l, double w, double h, string[] labels)
	{
		string text = $"box={Uri.EscapeDataString(key)}&label={Uri.EscapeDataString(label)}&l={N(l)}&w={N(w)}&h={N(h)}";
		for (int i = 0; i < labels.Length && i < 3; i++)
		{
			text += $"&l{i + 1}={Uri.EscapeDataString(labels[i])}";
		}
		return "https://studio.printji.invalid/index.html?" + text;
		static string N(double v)
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}
	}

	public StudioWindow(string key, string label, double l, double w, double h, string[] labels, double thickness = 0.0)
	{
		_thickness = thickness;
		Title = "PrintJi — Mockup Studio";
		Width = 1280.0;
		Height = 840.0;
		MinWidth = 900.0;
		MinHeight = 560.0;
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
			Title = "Mockup Studio",
			Height = 44.0,
			ShowMaximize = true
		};
		Grid.SetRow(element, 0);
		grid.Children.Add(element);
		Grid.SetRow(_web, 1);
		grid.Children.Add(_web);
		Content = grid;
		string url = Url(key, label, l, w, h, labels);
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			await StartAsync(url);
		};
		Closed += (object? _, EventArgs _) =>
		{
			try
			{
				_web.Dispose();
			}
			catch
			{
			}
		};
	}

	private async Task StartAsync(string url)
	{
		_ = 1;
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
			coreWebView.SetVirtualHostNameToFolderMapping("studio.printji.invalid", Folder, CoreWebView2HostResourceAccessKind.Deny);
			coreWebView.NewWindowRequested += (object? _, CoreWebView2NewWindowRequestedEventArgs e) =>
			{
				e.Handled = true;
			};
			coreWebView.NavigationStarting += (object? _, CoreWebView2NavigationStartingEventArgs e) =>
			{
				if (!e.Uri.StartsWith("https://studio.printji.invalid/", StringComparison.OrdinalIgnoreCase))
				{
					e.Cancel = true;
				}
			};
			coreWebView.WebMessageReceived += (object? _, CoreWebView2WebMessageReceivedEventArgs e) =>
			{
				try
				{
					OnMessage(e.TryGetWebMessageAsString());
				}
				catch
				{
				}
			};
			if (_shot != null)
			{
				coreWebView.NavigationCompleted += async (object? _, CoreWebView2NavigationCompletedEventArgs e) =>
				{
					await TakeShot(e.IsSuccess);
				};
			}
			_web.Source = new Uri(url);
			if (_shot == null)
			{
				Telemetry.Log("module", "dieline", "studio");
			}
		}
		catch (Exception ex) when (_shot != null)
		{
			Console.Error.WriteLine("studio: " + ex.Message);
			_shotDone?.Invoke(obj: false);
		}
		catch (Exception ex2)
		{
			System.Windows.MessageBox.Show(this, "The Mockup Studio could not start on this PC.\n\n" + ex2.Message, "PrintJi", System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
			Close();
		}
	}

	public void ShotWhenReady(string outPng, string? artwork, Action<bool> done, double fold = -1.0)
	{
		_shot = outPng;
		_shotArt = artwork;
		_shotDone = done;
		_shotFold = fold;
	}

	private async Task TakeShot(bool loaded)
	{
		bool ok = false;
		try
		{
			if (!loaded)
			{
				throw new InvalidOperationException("the studio page did not load");
			}
			CoreWebView2 core = _web.CoreWebView2;
			bool flag = false;
			for (int i = 0; i < 150; i++)
			{
				if (flag)
				{
					break;
				}
				await Task.Delay(200);
				flag = await core.ExecuteScriptAsync("!!(window.studio && window.studio.ready)") == "true";
			}
			if (!flag)
			{
				throw new InvalidOperationException("the studio did not get its die");
			}
			if (_shotFold >= 0.0)
			{
				await core.ExecuteScriptAsync("window.studio.fold(" + _shotFold.ToString(CultureInfo.InvariantCulture) + ")");
			}
			if (!string.IsNullOrEmpty(_shotArt) && File.Exists(_shotArt))
			{
				string text = (_shotArt.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
				string value = "data:" + text + ";base64," + Convert.ToBase64String(File.ReadAllBytes(_shotArt));
				await core.ExecuteScriptAsync("window.studio.addImageUrl(" + JsonSerializer.Serialize(value) + ")");
			}
			await Task.Delay(1800);
			Console.WriteLine("studio state: " + await core.ExecuteScriptAsync("JSON.stringify(window.studio.state())"));
			using (FileStream fs = File.Create(_shot))
			{
				await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
			}
			ok = new FileInfo(_shot).Length > 20000;
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("studio shot: " + ex.Message);
		}
		_shotDone?.Invoke(ok);
	}

	private void OnMessage(string? json)
	{
		if (string.IsNullOrEmpty(json))
		{
			return;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		JsonElement rootElement = jsonDocument.RootElement;
		if (!rootElement.TryGetProperty("type", out var value))
		{
			return;
		}
		if (value.GetString() == "die")
		{
			SendDie(rootElement.GetProperty("box").GetString() ?? "", rootElement.GetProperty("l").GetDouble(), rootElement.GetProperty("w").GetDouble(), rootElement.GetProperty("h").GetDouble());
		}
		else
		{
			if (value.GetString() != "save")
			{
				return;
			}
			string text = (rootElement.TryGetProperty("name", out var value2) ? (value2.GetString() ?? "mockup.png") : "mockup.png");
			string text2 = (rootElement.TryGetProperty("png", out var value3) ? (value3.GetString() ?? "") : "");
			if (!text2.StartsWith("data:image/png;base64,", StringComparison.Ordinal))
			{
				Answer(ok: false, "", "The picture did not arrive.");
				return;
			}
			char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
			foreach (char oldChar in invalidFileNameChars)
			{
				text = text.Replace(oldChar, '_');
			}
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Filter = "PNG picture (*.png)|*.png",
				Title = "Save the mockup",
				FileName = text
			};
			if (saveFileDialog.ShowDialog(this) == true)
			{
				try
				{
					File.WriteAllBytes(saveFileDialog.FileName, Convert.FromBase64String(text2.Substring("data:image/png;base64,".Length)));
					Answer(ok: true, Path.GetFileName(saveFileDialog.FileName), "");
					Telemetry.Log("export", "dieline", "studio png");
					return;
				}
				catch (Exception ex)
				{
					Answer(ok: false, "", "Could not save: " + ex.Message);
					return;
				}
			}
			Answer(ok: false, "", "Not saved.");
		}
	}

	private async Task SendDie(string key, double l, double w, double h)
	{
		string text = Path.Combine(Path.GetTempPath(), "SunderAI", "studio");
		string stem = Path.Combine(text, "die_" + Guid.NewGuid().ToString("N"));
		string svg = "";
		string why = "";
		try
		{
			Directory.CreateDirectory(text);
			DielineResult dielineResult = await Task.Run(() => DielineEngine.Generate(key, l, w, h, stem + ".pdf", stem + ".svg", null, _thickness));
			if (dielineResult.Ok && File.Exists(stem + ".svg"))
			{
				svg = File.ReadAllText(stem + ".svg");
			}
			else
			{
				why = dielineResult.Error ?? "The die could not be drawn.";
			}
		}
		catch (Exception ex)
		{
			why = ex.Message;
		}
		finally
		{
			string[] array = new string[2] { ".pdf", ".svg" };
			foreach (string text2 in array)
			{
				try
				{
					File.Delete(stem + text2);
				}
				catch
				{
				}
			}
		}
		try
		{
			_web.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
			{
				type = "die",
				ok = (svg.Length > 0),
				svg = svg,
				why = why
			}));
		}
		catch
		{
		}
	}

	private void Answer(bool ok, string name, string why)
	{
		try
		{
			_web.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
			{
				type = "saved",
				ok = ok,
				name = name,
				why = why
			}));
		}
		catch
		{
		}
	}
}
