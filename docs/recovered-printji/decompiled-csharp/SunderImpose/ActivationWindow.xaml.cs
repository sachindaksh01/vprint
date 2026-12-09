using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using SunderLicensing;

namespace SunderImpose;

public partial class ActivationWindow : Window, IComponentConnector
{
	private readonly LicenseManager _mgr;

	private readonly ILicenseServer _server;

	private bool _render;

	public LicenseInfo? Result { get; private set; }

	private static string AppVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";

	public ActivationWindow(LicenseManager mgr, ILicenseServer server, string? message = null)
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		_mgr = mgr;
		_server = server;
		string text = MachineFingerprint.Get();
		DeviceText.Text = "Device ID: " + ((text.Length >= 10) ? text.Substring(0, 10) : text);
		if (!string.IsNullOrEmpty(message))
		{
			StatusText.Text = message;
		}
		ActivateBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DoActivate();
		};
		TryDemoBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DoDemo();
		};
		EarlyBirdBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ClaimEarlyBird();
		};
		QuitBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = false;
		};
		SerialBox.KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				DoActivate();
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			SerialBox.Focus();
			ApplyInstallChoice();
			ShowOfferIfOn();
		};
	}

	internal static ActivationWindow ForRender(LicenseManager mgr, ILicenseServer server, bool offer)
	{
		ActivationWindow activationWindow = new ActivationWindow(mgr, server)
		{
			_render = true
		};
		if (offer)
		{
			activationWindow.EarlyBirdCard.Visibility = Visibility.Visible;
		}
		return activationWindow;
	}

	private async Task ShowOfferIfOn()
	{
		if (!_render && TryDemoBtn.Visibility == Visibility.Visible && await Task.Run((Func<bool>)new EarlyBirdClient("https://printji.in/impose/api", AppVersion).IsOn) && IsLoaded)
		{
			EarlyBirdCard.Visibility = Visibility.Visible;
		}
	}

	private void ClaimEarlyBird()
	{
		if (!_render)
		{
			EarlyBirdWindow earlyBirdWindow = new EarlyBirdWindow(_mgr, new EarlyBirdClient("https://printji.in/impose/api", AppVersion)).OwnedBy(this);
			if (earlyBirdWindow.ShowDialog() == true && earlyBirdWindow.Result != null)
			{
				Result = earlyBirdWindow.Result;
				DialogResult = true;
			}
		}
	}

	private void ApplyInstallChoice()
	{
		try
		{
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "install_choice.json");
			if (!File.Exists(path))
			{
				return;
			}
			string json = File.ReadAllText(path);
			File.Delete(path);
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			string text = (jsonDocument.RootElement.TryGetProperty("mode", out var value) ? (value.GetString() ?? "") : "");
			JsonElement value2;
			if (text == "demo")
			{
				DoDemo();
			}
			else if (text == "serial" && jsonDocument.RootElement.TryGetProperty("serial", out value2))
			{
				SerialBox.Text = ShopSerial.Canon(value2.GetString());
				if (SerialBox.Text.Length >= 20)
				{
					DoActivate();
				}
			}
		}
		catch
		{
		}
	}

	private async void DoDemo()
	{
		if (!_render)
		{
			SetBusy(busy: true);
			StatusText.Foreground = Brushes.Gray;
			StatusText.Text = "Starting your free trial…";
			ILicenseServer server = _server;
			HttpLicenseServer http = server as HttpLicenseServer;
			LicenseInfo licenseInfo = ((http == null) ? new LicenseInfo
			{
				State = LicenseState.NotActivated,
				Message = "Demo needs the online licensing server."
			} : (await Task.Run(() => _mgr.ActivateWith(http.Demo))));
			LicenseInfo licenseInfo2 = licenseInfo;
			SetBusy(busy: false);
			if (licenseInfo2.State == LicenseState.Active || licenseInfo2.State == LicenseState.Demo)
			{
				Result = licenseInfo2;
				DialogResult = true;
			}
			else
			{
				StatusText.Foreground = Brushes.Crimson;
				StatusText.Text = (string.IsNullOrEmpty(licenseInfo2.Message) ? "Could not start the trial." : licenseInfo2.Message);
			}
		}
	}

	private async void DoActivate()
	{
		if (_render)
		{
			return;
		}
		string serial = ShopSerial.Canon(SerialBox.Text);
		if (serial.Length < 20)
		{
			StatusText.Foreground = Brushes.Crimson;
			StatusText.Text = "Please enter your full serial key.";
			return;
		}
		SetBusy(busy: true);
		LicenseInfo licenseInfo = await Task.Run(() => _mgr.Activate(_server, serial));
		SetBusy(busy: false);
		if (licenseInfo.State == LicenseState.Active || licenseInfo.State == LicenseState.Demo)
		{
			Result = licenseInfo;
			DialogResult = true;
		}
		else
		{
			StatusText.Foreground = Brushes.Crimson;
			StatusText.Text = (string.IsNullOrEmpty(licenseInfo.Message) ? "Activation failed." : licenseInfo.Message);
		}
	}

	private void SetBusy(bool busy)
	{
		Busy.Visibility = ((!busy) ? Visibility.Hidden : Visibility.Visible);
		ActivateBtn.IsEnabled = !busy;
		TryDemoBtn.IsEnabled = !busy;
		EarlyBirdBtn.IsEnabled = !busy;
		QuitBtn.IsEnabled = !busy;
		SerialBox.IsEnabled = !busy;
		if (busy)
		{
			StatusText.Foreground = Brushes.Gray;
			StatusText.Text = "Activating…";
		}
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
