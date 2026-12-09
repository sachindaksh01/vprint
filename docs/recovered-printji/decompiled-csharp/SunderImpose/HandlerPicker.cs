using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal sealed class HandlerPicker : CustSheet
{
	public string PickedId { get; private set; } = "";

	public string PickedName { get; private set; } = "";

	public static (string Id, string Name)? Pick(Window owner, string orderName, string currentId)
	{
		HandlerPicker handlerPicker = new HandlerPicker(orderName, currentId)
		{
			Owner = owner
		};
		if (handlerPicker.ShowDialog() != true)
		{
			return null;
		}
		return (handlerPicker.PickedId, handlerPicker.PickedName);
	}

	private HandlerPicker(string orderName, string currentId)
		: base("Who is handling it?", (orderName.Length > 0) ? ("\"" + orderName + "\" — the change is written in the record.") : "The change is written in the record.", 380.0)
	{
		HandlerPicker handlerPicker = this;
		Border border = new Border
		{
			Style = CustSheet.Res("GroupCard"),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		StackPanel stackPanel = new StackPanel();
		bool flag = true;
		string text = CustNotes.Main?.Me ?? "";
		foreach (var item3 in ShopPeople.All())
		{
			string item = item3.Id;
			string item2 = item3.Name;
			if (!flag)
			{
				stackPanel.Children.Add(new Border
				{
					Style = CustSheet.Res("RowLine")
				});
			}
			flag = false;
			Border row = new Border
			{
				Padding = new Thickness(14.0, 9.0, 12.0, 9.0),
				Background = Brushes.Transparent,
				Cursor = Cursors.Hand
			};
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 13.0,
				Foreground = CustSheet.Ink
			};
			textBlock.Inlines.Add(new Run(item2)
			{
				FontWeight = ((item == currentId) ? FontWeights.SemiBold : FontWeights.Normal)
			});
			if (item == text)
			{
				textBlock.Inlines.Add(new Run("  (me)")
				{
					Foreground = CustSheet.Muted
				});
			}
			if (item == currentId)
			{
				textBlock.Inlines.Add(new Run("  ✓ now")
				{
					Foreground = CustSheet.Muted,
					FontSize = 11.5
				});
			}
			row.Child = textBlock;
			string pid = item;
			string pname = item2;
			row.MouseEnter += (object _, MouseEventArgs _) =>
			{
				row.Background = new SolidColorBrush(Color.FromRgb(240, 243, 248));
			};
			row.MouseLeave += (object _, MouseEventArgs _) =>
			{
				row.Background = Brushes.Transparent;
			};
			row.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				if (pid == currentId)
				{
					handlerPicker.DialogResult = false;
				}
				else
				{
					handlerPicker.PickedId = pid;
					handlerPicker.PickedName = pname;
					handlerPicker.DialogResult = true;
				}
			};
			stackPanel.Children.Add(row);
		}
		border.Child = stackPanel;
		Body.Children.Add(border);
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Cancel",
			Style = CustSheet.Res("DlgSecondary")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			handlerPicker.DialogResult = false;
		};
		Buttons.Children.Add(button);
	}
}
