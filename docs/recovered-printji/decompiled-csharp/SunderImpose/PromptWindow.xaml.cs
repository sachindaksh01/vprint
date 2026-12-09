using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;

namespace SunderImpose;

public partial class PromptWindow : Window, IComponentConnector
{
	internal static bool Headless;

	public PromptWindow(string title, string message, string primary, string? secondary)
	{
		InitializeComponent();
		WindowFit.Apply(this);
		TitleText.Text = title;
		MessageText.Text = message;
		PrimaryBtn.Content = primary;
		if (secondary == null)
		{
			SecondaryBtn.Visibility = Visibility.Collapsed;
		}
		else
		{
			SecondaryBtn.Content = secondary;
		}
		PrimaryBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = true;
			Close();
		};
		SecondaryBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DialogResult = false;
			Close();
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0023: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				DialogResult = true;
				Close();
			}
			if ((int)e.Key == 13)
			{
				DialogResult = false;
				Close();
			}
		};
	}

	public static bool Ask(Window? owner, string title, string message, string primary, string secondary)
	{
		if (Headless)
		{
			return false;
		}
		return new PromptWindow(title, message, primary, secondary).OwnedBy(owner).ShowDialog() == true;
	}

	public static void Info(Window? owner, string title, string message, string ok = "OK")
	{
		if (!Headless)
		{
			new PromptWindow(title, message, ok, null).OwnedBy(owner).ShowDialog();
		}
	}
}
