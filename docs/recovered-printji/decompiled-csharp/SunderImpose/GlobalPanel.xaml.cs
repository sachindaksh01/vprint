using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class GlobalPanel : UserControl, IComponentConnector
{
	private bool _loadingChecks;

	private const double Chrome = 122.0;

	public event Action? CloseRequested;

	public event Action? HotFoldersRequested;

	public event Action? BatchRequested;

	public GlobalPanel()
	{
		InitializeComponent();
		DoneBtn.Click += (object _, RoutedEventArgs _) =>
		{
			CloseRequested?.Invoke();
		};
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				e.Handled = true;
				CloseRequested?.Invoke();
			}
		};
		Scroll.PreviewMouseWheel += (object _, MouseWheelEventArgs e) =>
		{
			if (!(Scroll.ScrollableHeight <= 0.0))
			{
				Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - (double)e.Delta * 0.6);
				e.Handled = true;
			}
		};
		Scroll.ScrollChanged += (object _, ScrollChangedEventArgs _) =>
		{
			SyncHint();
		};
		WireChecks();
		ToggleSwitch[] array = new ToggleSwitch[10] { ResizeCheck, OvShowCheck, DieMarksCheck, ChkSizes, ChkSlot, ChkOff, ChkPics, ChkForms, ChkRgb, ChkDpi };
		foreach (ToggleSwitch toggleSwitch in array)
		{
			if (!(toggleSwitch.Parent is Grid grid))
			{
				continue;
			}
			ToggleSwitch target = toggleSwitch;
			grid.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				object originalSource = e.OriginalSource;
				DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null);
				if (val == null || !Within(val, (DependencyObject)(object)target))
				{
					target.IsChecked = target.IsChecked != true;
				}
			};
		}
	}

	private void WireChecks()
	{
		LoadChecks();
		ToggleSwitch[] array = new ToggleSwitch[7] { ChkSizes, ChkSlot, ChkOff, ChkPics, ChkForms, ChkRgb, ChkDpi };
		foreach (ToggleSwitch obj in array)
		{
			obj.Checked += (object _, RoutedEventArgs _) =>
			{
				SaveChecks();
			};
			obj.Unchecked += (object _, RoutedEventArgs _) =>
			{
				SaveChecks();
			};
		}
		HotFoldersBtn.Click += (object _, RoutedEventArgs _) =>
		{
			HotFoldersRequested?.Invoke();
		};
		BatchBtn.Click += (object _, RoutedEventArgs _) =>
		{
			BatchRequested?.Invoke();
		};
	}

	private void LoadChecks()
	{
		_loadingChecks = true;
		try
		{
			ExportCheckSettings exportCheckSettings = ExportCheck.Current();
			ChkSizes.IsChecked = exportCheckSettings.Sizes;
			ChkSlot.IsChecked = exportCheckSettings.Slot;
			ChkOff.IsChecked = exportCheckSettings.OffSheet;
			ChkPics.IsChecked = exportCheckSettings.Pictures;
			ChkForms.IsChecked = exportCheckSettings.Forms;
			ChkRgb.IsChecked = exportCheckSettings.Rgb;
			ChkDpi.IsChecked = exportCheckSettings.LowDpi;
		}
		finally
		{
			_loadingChecks = false;
		}
	}

	private void SaveChecks()
	{
		if (_loadingChecks)
		{
			return;
		}
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			ExportCheckSettings exportCheckSettings = appSettings.ExportChecks ?? new ExportCheckSettings();
			exportCheckSettings.Sizes = ChkSizes.IsChecked == true;
			exportCheckSettings.Slot = ChkSlot.IsChecked == true;
			exportCheckSettings.OffSheet = ChkOff.IsChecked == true;
			exportCheckSettings.Pictures = ChkPics.IsChecked == true;
			exportCheckSettings.Forms = ChkForms.IsChecked == true;
			exportCheckSettings.Rgb = ChkRgb.IsChecked == true;
			exportCheckSettings.LowDpi = ChkDpi.IsChecked == true;
			appSettings.ExportChecks = exportCheckSettings;
			AppSettingsStore.Save(appSettings);
		}
		catch
		{
		}
	}

	internal void RefreshHotLine()
	{
		try
		{
			List<HotFolder> list = AppSettingsStore.Load().HotFolders ?? new List<HotFolder>();
			int num = Enumerable.Count(list, (HotFolder f) => f.On);
			int num2 = HotFolders.DoneToday();
			HotFoldersSub.Text = ((list.Count == 0) ? "No folders watched" : $"{num} folder{((num == 1) ? "" : "s")} watched · {num2} file{((num2 == 1) ? "" : "s")} today");
		}
		catch
		{
		}
	}

	private static bool Within(DependencyObject? node, DependencyObject wanted)
	{
		while (node != null)
		{
			if (node == wanted)
			{
				return true;
			}
			bool flag = ((node is Visual || node is Visual3D) ? true : false);
			node = (flag ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node));
		}
		return false;
	}

	internal void PrepareToOpen(double topDip)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		Rect workArea = SystemParameters.WorkArea;
		double val = workArea.Height - Math.Max(0.0, topDip) - 24.0 - 122.0;
		Scroll.MaxHeight = Math.Max(280.0, Math.Min(720.0, val));
		Scroll.ScrollToTop();
		LoadChecks();
		RefreshHotLine();
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(SyncHint), (DispatcherPriority)6, Array.Empty<object>());
	}

	internal void RefreshHint()
	{
		SyncHint();
	}

	internal void ScrollToEndNow()
	{
		Scroll.UpdateLayout();
		Scroll.ScrollToBottom();
		Scroll.UpdateLayout();
		SyncHint();
	}

	private void SyncHint()
	{
		ScrollHint.Visibility = ((!(Scroll.ScrollableHeight > 4.0) || !(Scroll.VerticalOffset < Scroll.ScrollableHeight - 4.0)) ? Visibility.Collapsed : Visibility.Visible);
	}

	private static Style? Res(string key)
	{
		try
		{
			return Application.Current?.TryFindResource(key) as Style;
		}
		catch
		{
			return null;
		}
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
