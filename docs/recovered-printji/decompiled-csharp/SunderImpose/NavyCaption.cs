using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal static class NavyCaption
{
	private const int DWMWA_CAPTION_COLOR = 35;

	private const int DWMWA_TEXT_COLOR = 36;

	private const int Cream = 15529983;

	private const int Ink = 4860443;

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

	public static void Register()
	{
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, (RoutedEventHandler)((object s, RoutedEventArgs _) =>
		{
			if (s is Window { WindowStyle: not WindowStyle.None } window && !(window is FluentWindow { ExtendsContentIntoTitleBar: not false }))
			{
				Apply(window);
			}
		}));
	}

	public static void Apply(Window w)
	{
		try
		{
			nint handle = new WindowInteropHelper(w).Handle;
			if (handle != IntPtr.Zero)
			{
				int value = 15529983;
				int value2 = 4860443;
				DwmSetWindowAttribute(handle, 35, ref value, 4);
				DwmSetWindowAttribute(handle, 36, ref value2, 4);
			}
		}
		catch
		{
		}
	}
}
