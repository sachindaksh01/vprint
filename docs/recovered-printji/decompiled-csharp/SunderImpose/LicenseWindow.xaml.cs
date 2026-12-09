using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using SunderLicensing;

namespace SunderImpose;

public partial class LicenseWindow : Window, IComponentConnector
{
	private readonly LicenseManager _mgr;

	private readonly HttpLicenseServer _server;

	private static readonly Dictionary<string, string> ModuleNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		{ "nup", "N-up" },
		{ "cutstack", "Cut stack" },
		{ "booklet", "Booklet" },
		{ "dutchcut", "Dutch cut" },
		{ "gangup", "Gang up" },
		{ "vdp", "VDP" },
		{ "dieline", "Dieline" },
		{ "aifix", "AI Fix" },
		{ "borderfit", "Border Fit" },
		{ "estimate", "Estimate" },
		{ "pdftool", "PDF Tools" },
		{ "pdfedit", "PDF Editor" }
	};

	private static string AppVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";

	public LicenseWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			HelpText.ApplyTips((DependencyObject)(object)this, "license");
		};
		string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");
		string appVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
		_mgr = new LicenseManager(dataDir, "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n");
		_server = new HttpLicenseServer("https://printji.in/impose/api", appVersion);
		SyncBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DoSync();
		};
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		PortalBtn.Click += (object _, RoutedEventArgs _) =>
		{
			App.OpenUrl("https://printji.in/impose/portal/");
		};
		ChangeSerialBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ChangeSerial();
		};
		EarlyBirdBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ClaimEarlyBird();
		};
		Populate(_mgr.GetInfo());
		Loaded += (object _, RoutedEventArgs _) =>
		{
			DoSync();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			ShowOfferIfOn();
		};
	}

	internal static bool OfferFor(LicenseInfo info)
	{
		bool flag = !info.IsLifetime;
		if (flag)
		{
			LicenseState state = info.State;
			bool flag2 = ((state == LicenseState.NotActivated || state == LicenseState.Demo) ? true : false);
			flag = flag2 || info.Plan.Equals("demo", StringComparison.OrdinalIgnoreCase) || info.Plan.Equals("trial", StringComparison.OrdinalIgnoreCase);
		}
		return flag;
	}

	private async Task ShowOfferIfOn()
	{
		if (OfferFor(_mgr.GetInfo()) && await Task.Run((Func<bool>)new EarlyBirdClient("https://printji.in/impose/api", AppVersion).IsOn) && IsLoaded && OfferFor(App.License))
		{
			EarlyBirdCard.Visibility = Visibility.Visible;
		}
	}

	private void ClaimEarlyBird()
	{
		EarlyBirdWindow earlyBirdWindow = new EarlyBirdWindow(_mgr, new EarlyBirdClient("https://printji.in/impose/api", AppVersion)).OwnedBy(this);
		if (earlyBirdWindow.ShowDialog() == true && earlyBirdWindow.Result != null)
		{
			App.SetLicense(earlyBirdWindow.Result);
			Populate(earlyBirdWindow.Result);
			EarlyBirdCard.Visibility = Visibility.Collapsed;
			SyncStatus.Text = "Lifetime licence in place — thank you for joining early.";
		}
	}

	internal static LicenseWindow ForRenderOffer()
	{
		LicenseWindow licenseWindow = new LicenseWindow();
		licenseWindow.EarlyBirdCard.Visibility = Visibility.Visible;
		licenseWindow.DaysText.Text = "5 days";
		licenseWindow.PlanText.Text = "Demo";
		licenseWindow.SetPill("Trial", "#FDEEDA", "#854F0B");
		return licenseWindow;
	}

	private async void DoSync()
	{
		SyncBtn.IsEnabled = false;
		SyncStatus.Foreground = Brush("#8A8C94");
		SyncStatus.Text = "Syncing with PrintJi…";
		LicenseInfo licenseInfo = await Task.Run(() => _mgr.Sync(_server));
		App.SetLicense(licenseInfo);
		Populate(licenseInfo);
		if (_mgr.LastSyncOk)
		{
			SyncStatus.Text = "Synced just now.";
		}
		else
		{
			SyncStatus.Foreground = Brush("#B02A2A");
			SyncStatus.Text = "Could not sync: " + ((_mgr.LastSyncError.Length > 0) ? _mgr.LastSyncError : "the server did not answer.") + " This PC keeps its licence as it was.";
		}
		SyncBtn.IsEnabled = true;
	}

	private void ChangeSerial()
	{
		ActivationWindow activationWindow = new ActivationWindow(_mgr, _server)
		{
			Owner = this
		};
		activationWindow.HeadText.Text = "Use a different serial";
		activationWindow.SubText.Text = "This PC moves to the serial you enter. Your files, presets and settings stay exactly as they are.";
		activationWindow.TryDemoBtn.Visibility = Visibility.Collapsed;
		activationWindow.OrRow.Visibility = Visibility.Collapsed;
		activationWindow.QuitBtn.Content = "Cancel";
		if (activationWindow.ShowDialog() == true && activationWindow.Result != null)
		{
			App.SetLicense(activationWindow.Result);
			Populate(activationWindow.Result);
			SyncStatus.Text = "Switched to the new serial.";
		}
	}

	private void Populate(LicenseInfo info)
	{
		CustomerText.Text = (string.IsNullOrWhiteSpace(info.Customer) ? "—" : info.Customer);
		PlanText.Text = (string.IsNullOrWhiteSpace(info.Plan) ? "—" : Cap(info.Plan));
		TextBlock modulesText = ModulesText;
		string text;
		if (info.Modules.Length != 0)
		{
			text = (info.Modules.Contains("*") ? "All modules — including every future one" : string.Join(", ", info.Modules.Select((string m) => (!ModuleNames.TryGetValue(m, out string value)) ? m : value)));
		}
		else
		{
			text = "—";
		}
		modulesText.Text = text;
		TextBlock expiryText = ExpiryText;
		string text2;
		if (info.ExpiryUtc == default(DateTime))
		{
			text2 = "—";
		}
		else
		{
			text2 = (info.IsLifetime ? "Lifetime — never expires" : info.ExpiryUtc.ToLocalTime().ToString("dd MMM yyyy"));
		}
		expiryText.Text = text2;
		SerialText.Text = (string.IsNullOrWhiteSpace(info.Serial) ? "—" : info.Serial);
		string text3 = MachineFingerprint.Get();
		DeviceText.Text = ((text3.Length >= 12) ? text3.Substring(0, 12) : text3);
		switch (info.State)
		{
		case LicenseState.Active:
			DaysText.Text = (info.IsLifetime ? "Lifetime (early-bird)" : (info.DaysLeft + ((info.DaysLeft == 1) ? " day" : " days")));
			SetPill("Active", "#E7F7F0", "#0F6E56");
			break;
		case LicenseState.Demo:
			DaysText.Text = "Demo mode";
			SetPill("Demo", "#FDEEDA", "#854F0B");
			break;
		default:
			DaysText.Text = "—";
			SetPill(info.State.ToString(), "#FCEBEB", "#A32D2D");
			break;
		}
	}

	private void SetPill(string text, string bg, string fg)
	{
		StatusText.Text = text;
		StatusText.Foreground = Brush(fg);
		StatusPill.Background = Brush(bg);
	}

	private static string Cap(string s)
	{
		if (s.Length != 0)
		{
			return char.ToUpper(s[0]) + s.Substring(1);
		}
		return s;
	}

	private static SolidColorBrush Brush(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
