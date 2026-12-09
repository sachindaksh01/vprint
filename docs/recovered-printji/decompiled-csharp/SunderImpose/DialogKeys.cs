using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace SunderImpose;

internal static class DialogKeys
{
	public static void Wire(Window w, bool escCloses = true, bool focusFirst = true)
	{
		if (escCloses)
		{
			w.KeyDown += (object _, KeyEventArgs e) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0008: Invalid comparison between Unknown and I4
				if ((int)e.Key == 13 && !e.Handled)
				{
					e.Handled = true;
					w.Close();
				}
			};
		}
		if (!focusFirst)
		{
			return;
		}
		w.ContentRendered += (object? _, EventArgs _) =>
		{
			IInputElement focusedElement = Keyboard.FocusedElement;
			DependencyObject val = (DependencyObject)((focusedElement is DependencyObject) ? focusedElement : null);
			if (val == null || (object)val == w || !IsInside(val, (DependencyObject)(object)w))
			{
				FirstField((DependencyObject)(object)w)?.Focus();
			}
		};
	}

	private static UIElement? FirstField(DependencyObject root)
	{
		bool flag = ((root is Visual || root is Visual3D) ? true : false);
		int num = (flag ? VisualTreeHelper.GetChildrenCount(root) : 0);
		for (int i = 0; i < num; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (!(child is UIElement { IsVisible: false }))
			{
				if (child is TextBoxBase { IsReadOnly: false, IsEnabled: not false, Focusable: not false } textBoxBase)
				{
					return textBoxBase;
				}
				if (child is PasswordBox { IsEnabled: not false, Focusable: not false } passwordBox)
				{
					return passwordBox;
				}
				UIElement uIElement2 = FirstField(child);
				if (uIElement2 != null)
				{
					return uIElement2;
				}
			}
		}
		return null;
	}

	public static T TabGroup<T>(this T el, int index) where T : DependencyObject
	{
		KeyboardNavigation.SetTabNavigation((DependencyObject)(object)el, KeyboardNavigationMode.Local);
		KeyboardNavigation.SetTabIndex((DependencyObject)(object)el, index);
		return el;
	}

	public static void ListKeys(ListBox list)
	{
		list.Focusable = true;
		list.IsTabStop = true;
		KeyboardNavigation.SetTabNavigation((DependencyObject)(object)list, KeyboardNavigationMode.None);
		list.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0071: Unknown result type (might be due to invalid IL or missing references)
			//IL_0076: Unknown result type (might be due to invalid IL or missing references)
			//IL_0078: Unknown result type (might be due to invalid IL or missing references)
			//IL_007c: Unknown result type (might be due to invalid IL or missing references)
			//IL_009a: Expected I4, but got Unknown
			if (Keyboard.FocusedElement == list)
			{
				List<ListBoxItem> list2 = (from i in list.Items.OfType<ListBoxItem>()
					where i.IsEnabled && i.Visibility == Visibility.Visible
					select i).ToList();
				if (list2.Count != 0)
				{
					int num = ((list.SelectedItem is ListBoxItem item) ? list2.IndexOf(item) : (-1));
					Key key = e.Key;
					int num2 = (key - 21) switch
					{
						5 => Math.Min(list2.Count - 1, num + 1), 
						3 => (num >= 0) ? Math.Max(0, num - 1) : 0, 
						1 => 0, 
						0 => list2.Count - 1, 
						_ => -2, 
					};
					if (num2 != -2)
					{
						e.Handled = true;
						if (num2 != num)
						{
							list.SelectedItem = list2[num2];
							list2[num2].BringIntoView();
						}
					}
				}
			}
		};
	}

	private static bool IsInside(DependencyObject d, DependencyObject container)
	{
		DependencyObject val = d;
		while (val != null)
		{
			if (val == container)
			{
				return true;
			}
			bool flag = ((val is Visual || val is Visual3D) ? true : false);
			val = (flag ? (VisualTreeHelper.GetParent(val) ?? LogicalTreeHelper.GetParent(val)) : LogicalTreeHelper.GetParent(val));
		}
		return false;
	}
}
