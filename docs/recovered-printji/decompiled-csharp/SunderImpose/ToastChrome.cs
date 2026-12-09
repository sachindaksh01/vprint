using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;

namespace SunderImpose;

internal sealed class ToastChrome : IDisposable
{
	private readonly Window _win;

	private NotifyIcon? _tray;

	public ToastChrome(Window win)
	{
		_win = win;
		win.ShowActivated = false;
		win.Loaded += (object _, RoutedEventArgs _) =>
		{
			Place();
		};
		win.LocationChanged += (object? _, EventArgs _) =>
		{
			Remember();
		};
	}

	private void Place()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Rect workArea = SystemParameters.WorkArea;
			double num = ((_win.ActualWidth > 0.0) ? _win.ActualWidth : _win.Width);
			double num2 = ((_win.ActualHeight > 0.0) ? _win.ActualHeight : 200.0);
			AppSettings appSettings = AppSettingsStore.Load();
			if (appSettings.ToastX > double.MinValue && appSettings.ToastY > double.MinValue && appSettings.ToastX + num > workArea.Left && appSettings.ToastX < workArea.Right && appSettings.ToastY + num2 > workArea.Top && appSettings.ToastY < workArea.Bottom)
			{
				_win.Left = appSettings.ToastX;
				_win.Top = appSettings.ToastY;
			}
			else
			{
				_win.Left = workArea.Right - num - 12.0;
				_win.Top = workArea.Bottom - num2 - 12.0;
			}
		}
		catch
		{
		}
	}

	private void Remember()
	{
		try
		{
			if (_win.WindowState == WindowState.Normal && _win.IsLoaded)
			{
				AppSettings appSettings = AppSettingsStore.Load();
				appSettings.ToastX = _win.Left;
				appSettings.ToastY = _win.Top;
				AppSettingsStore.Save(appSettings);
			}
		}
		catch
		{
		}
	}

	public void MakeDraggable(UIElement grip)
	{
		grip.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState != MouseButtonState.Pressed)
			{
				return;
			}
			try
			{
				_win.DragMove();
			}
			catch
			{
			}
		};
	}

	public void ToTray(string title, string note)
	{
		try
		{
			_win.Hide();
			if (_tray == null)
			{
				_tray = BuildIcon();
			}
			if (_tray == null)
			{
				_win.Show();
				return;
			}
			RefreshTrayText();
			_tray.Visible = true;
			try
			{
				_tray.ShowBalloonTip(2500, "PrintJi", note, ToolTipIcon.Info);
			}
			catch
			{
			}
		}
		catch
		{
			try
			{
				_win.Show();
			}
			catch
			{
			}
		}
	}

	public void TrayDone(string message)
	{
		try
		{
			if (_tray != null && _tray.Visible)
			{
				RefreshTrayText();
				_tray.ShowBalloonTip(3000, "PrintJi", message, ToolTipIcon.Info);
			}
		}
		catch
		{
		}
	}

	private void RefreshTrayText()
	{
		try
		{
			if (_tray != null)
			{
				int count = JobRegistry.Active().Count;
				string text = ((count > 1) ? $"PrintJi — {count} jobs running" : "PrintJi — working…");
				_tray.Text = ((text.Length > 63) ? "PrintJi" : text);
			}
		}
		catch
		{
		}
	}

	private NotifyIcon? BuildIcon()
	{
		try
		{
			NotifyIcon notifyIcon = new NotifyIcon();
			try
			{
				string text = Environment.ProcessPath ?? "";
				if (text.Length > 0)
				{
					notifyIcon.Icon = Icon.ExtractAssociatedIcon(text);
				}
			}
			catch
			{
			}
			NotifyIcon notifyIcon2 = notifyIcon;
			if (notifyIcon2.Icon == null)
			{
				Icon icon = (notifyIcon2.Icon = SystemIcons.Application);
			}
			notifyIcon.Click += (object? _, EventArgs e) =>
			{
				if (e is System.Windows.Forms.MouseEventArgs { Button: MouseButtons.Left })
				{
					Restore();
				}
			};
			ContextMenuStrip menu = new ContextMenuStrip();
			menu.Opening += (object? _, CancelEventArgs _) =>
			{
				menu.Items.Clear();
				List<JobRegistry.Job> list = JobRegistry.Active();
				if (list.Count == 0)
				{
					menu.Items.Add("No jobs running").Enabled = false;
				}
				else
				{
					menu.Items.Add((list.Count == 1) ? "1 job running" : (list.Count + " jobs running")).Enabled = false;
					foreach (JobRegistry.Job item in list)
					{
						string status = item.Status;
						string text2 = ((status == "done") ? "✓ " : ((!(status == "failed")) ? "• " : "✕ "));
						string text3 = text2;
						string text4 = text3 + item.Title + ((item.Detail.Length > 0) ? ("  —  " + item.Detail) : "") + "   (" + item.Age + ")";
						ToolStripItem toolStripItem = menu.Items.Add((text4.Length > 80) ? (text4.Substring(0, 80) + "…") : text4);
						if (toolStripItem.Enabled = item.Pid == Environment.ProcessId)
						{
							toolStripItem.Click += (object? obj3, EventArgs e) =>
							{
								Restore();
							};
						}
					}
				}
				menu.Items.Add(new ToolStripSeparator());
				menu.Items.Add("Show this one", null, (object? obj3, EventArgs e) =>
				{
					Restore();
				});
			};
			notifyIcon.ContextMenuStrip = menu;
			return notifyIcon;
		}
		catch
		{
			return null;
		}
	}

	private void Restore()
	{
		try
		{
			if (_tray != null)
			{
				_tray.Visible = false;
			}
			_win.Show();
			_win.WindowState = WindowState.Normal;
			_win.Activate();
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		try
		{
			if (_tray != null)
			{
				_tray.Visible = false;
				_tray.Dispose();
				_tray = null;
			}
		}
		catch
		{
		}
	}
}
