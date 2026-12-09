using System.Windows;

namespace SunderImpose;

internal static class WindowOwner
{
	public static bool Usable(Window? owner, Window? self = null)
	{
		if (owner != null && owner != self && owner.IsLoaded && owner.IsVisible)
		{
			return owner.WindowState != WindowState.Minimized;
		}
		return false;
	}

	public static T OwnedBy<T>(this T dlg, Window? owner) where T : Window
	{
		if (Usable(owner, dlg))
		{
			dlg.Owner = owner;
			return dlg;
		}
		if (dlg.WindowStartupLocation == WindowStartupLocation.CenterOwner)
		{
			dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		}
		dlg.Topmost = true;
		dlg.Loaded += (object _, RoutedEventArgs _) =>
		{
			try
			{
				dlg.Activate();
			}
			catch
			{
			}
		};
		return dlg;
	}
}
