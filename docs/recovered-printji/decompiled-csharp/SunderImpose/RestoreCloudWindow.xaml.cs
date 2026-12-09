using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class RestoreCloudWindow : FluentWindow, IComponentConnector
{
	private bool _busy;

	public RestoreCloudWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			await RefreshAsync();
		};
	}

	private async Task RefreshAsync()
	{
		List<CloudBackup.Slot> list = await CloudBackup.ListAsync();
		SlotPanel.Children.Clear();
		if (list.Count == 0)
		{
			StatusText.Text = "No cloud backup yet — it appears here automatically after you save a preset or a setting.";
			return;
		}
		StatusText.Text = "";
		foreach (IGrouping<string, CloudBackup.Slot> item in from s in list
			group s by s.Fingerprint)
		{
			bool flag = item.Any((CloudBackup.Slot s) => s.ThisPc);
			string text = string.Join(" + ", item.Select((CloudBackup.Slot s) => (!(s.Kind == "presets")) ? "settings" : "presets").Distinct());
			string text2 = item.Max((CloudBackup.Slot s) => s.UpdatedAt);
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = (flag ? "This PC" : ("PC  " + Shorten(item.Key))),
				FontSize = 14.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(Color.FromRgb(29, 29, 31))
			});
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text + "  ·  last backup " + text2 + " UTC",
				FontSize = 11.5,
				Foreground = new SolidColorBrush(Color.FromRgb(138, 138, 142)),
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			});
			grid.Children.Add(stackPanel);
			Wpf.Ui.Controls.Button btn = new Wpf.Ui.Controls.Button
			{
				Content = "Restore this",
				Appearance = (flag ? ControlAppearance.Secondary : ControlAppearance.Primary),
				Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid.SetColumn(btn, 1);
			string fp = item.Key;
			List<string> kindsList = item.Select((CloudBackup.Slot s) => s.Kind).Distinct().ToList();
			btn.Click += async (object _, RoutedEventArgs _) =>
			{
				await RestoreAsync(fp, kindsList, btn);
			};
			grid.Children.Add(btn);
			SlotPanel.Children.Add(new Border
			{
				CornerRadius = new CornerRadius(12.0),
				Background = Brushes.White,
				BorderBrush = new SolidColorBrush(Color.FromRgb(228, 231, 236)),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(14.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = grid
			});
		}
	}

	private static string Shorten(string fp)
	{
		if (fp.Length <= 10)
		{
			return fp;
		}
		return fp.Substring(0, 10) + "…";
	}

	private async Task RestoreAsync(string fp, List<string> kinds, Wpf.Ui.Controls.Button btn)
	{
		if (_busy || !PromptWindow.Ask(this, "Restore from cloud", "Bring that PC's presets and settings onto this machine?\n\nThe current files are saved as a backup first, so nothing is lost.", "Restore", "Cancel"))
		{
			return;
		}
		_busy = true;
		btn.IsEnabled = false;
		StatusText.Text = "Restoring…";
		bool flag = false;
		foreach (string kind in kinds)
		{
			bool flag2 = flag;
			flag = flag2 | await CloudBackup.RestoreAsync(fp, kind);
		}
		StatusText.Text = (flag ? "Restored ✓ — your presets and settings are in place." : "Could not restore — check the internet connection and try again.");
		_busy = false;
		btn.IsEnabled = true;
	}
}
