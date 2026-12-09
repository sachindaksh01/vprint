using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Navigation;

namespace SunderImpose;

public partial class AboutWindow : Window, IComponentConnector
{
	public AboutWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		Version version = Assembly.GetExecutingAssembly().GetName().Version;
		VersionText.Text = "Version " + (((object)version == null) ? "—" : $"{version.Major}.{version.Minor}.{version.Build}");
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		SiteLink.RequestNavigate += OpenSite;
		SiteLink.NavigateUri = new Uri("https://printji.in");
	}

	private void OpenSite(object sender, RequestNavigateEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo("https://printji.in")
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
		e.Handled = true;
	}
}
