using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;

namespace SunderImpose;

public static class TrayIcon
{
	private static NotifyIcon? _icon;

	private static ContextMenuStrip? _menu;

	private static bool _explained;

	public static void Ensure()
	{
		if (_icon != null)
		{
			return;
		}
		try
		{
			_menu = new ContextMenuStrip();
			_menu.Opening += (object? _, CancelEventArgs _) =>
			{
				BuildMenu();
			};
			BuildMenu();
			_icon = new NotifyIcon
			{
				Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath),
				Visible = true,
				Text = (ChatHub.Allowed ? "PrintJi — click for PrintJi Chat" : "PrintJi"),
				ContextMenuStrip = _menu
			};
			_icon.MouseUp += (object? _, MouseEventArgs e) =>
			{
				if (e.Button == MouseButtons.Left && e.Clicks <= 1)
				{
					Ui(ChatHub.Allowed ? new Action(OpenChat) : new Action(RestoreMain));
				}
			};
			_icon.DoubleClick += (object? _, EventArgs _) =>
			{
				Ui(ChatHub.Allowed ? new Action(OpenChat) : new Action(RestoreMain));
			};
			System.Windows.Application.Current.Exit += (object _, ExitEventArgs _) =>
			{
				Dispose();
			};
		}
		catch
		{
		}
	}

	private static void BuildMenu()
	{
		if (_menu == null)
		{
			return;
		}
		try
		{
			_menu.Items.Clear();
			if (!ChatHub.Allowed)
			{
				_menu.Items.Add("Open PrintJi", null, (object? _, EventArgs _) =>
				{
					Ui(OpenMain);
				});
				_menu.Items.Add("Exit PrintJi", null, (object? _, EventArgs _) =>
				{
					Ui(App.ExitNow);
				});
				return;
			}
			ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("Open " + ChatHub.Title + " chat", null, (object? _, EventArgs _) =>
			{
				Ui(OpenChat);
			});
			toolStripMenuItem.Font = new Font(toolStripMenuItem.Font, System.Drawing.FontStyle.Bold);
			_menu.Items.Add(toolStripMenuItem);
			List<ChatPeer> list = LanChat.Main?.Peers;
			if (list != null && list.Count > 0)
			{
				_menu.Items.Add(new ToolStripSeparator());
				foreach (ChatPeer item in list.Take(12))
				{
					string id = item.Id;
					string text = (item.Online ? "●  " : "○  ") + ((item.Name.Length > 0) ? item.Name : ("PC " + item.Id.Substring(0, Math.Min(6, item.Id.Length))));
					if (!item.Online)
					{
						text = text + "   " + LastSeen(item.SeenAnyUtc);
					}
					int num = LanChat.Main?.Unread(id) ?? 0;
					if (num > 0)
					{
						text += ((num == 1) ? "   · 1 new" : $"   · {num} new");
					}
					ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem(text, null, (object? _, EventArgs _) =>
					{
						Ui(() =>
						{
							OpenChat(id);
						});
					});
					toolStripMenuItem2.ForeColor = (item.Online ? Color.FromArgb(29, 29, 31) : Color.FromArgb(138, 138, 142));
					_menu.Items.Add(toolStripMenuItem2);
				}
				int num2 = LanChat.Main?.Unread("*") ?? 0;
				LanChat? main = LanChat.Main;
				if (main == null || main.RoomVisible)
				{
					_menu.Items.Add(new ToolStripMenuItem("●  Everyone" + ((num2 > 0) ? $"   · {num2} new" : ""), null, (object? _, EventArgs _) =>
					{
						Ui(() =>
						{
							OpenChat("*");
						});
					}));
				}
			}
			else if (LanChat.Main != null)
			{
				_menu.Items.Add(new ToolStripSeparator());
				_menu.Items.Add(new ToolStripMenuItem("Looking for other PCs on your serial…")
				{
					Enabled = false
				});
			}
			_menu.Items.Add(new ToolStripSeparator());
			_menu.Items.Add("Open PrintJi", null, (object? _, EventArgs _) =>
			{
				Ui(OpenMain);
			});
			_menu.Items.Add("Exit PrintJi", null, (object? _, EventArgs _) =>
			{
				Ui(App.ExitNow);
			});
		}
		catch
		{
		}
	}

	public static string LastSeen(DateTime utc)
	{
		if (utc == default(DateTime))
		{
			return "";
		}
		TimeSpan timeSpan = DateTime.UtcNow - utc;
		if (timeSpan.TotalMinutes < 2.0)
		{
			return "just now";
		}
		if (timeSpan.TotalHours < 1.0)
		{
			return $"{(int)timeSpan.TotalMinutes} min ago";
		}
		if (timeSpan.TotalHours < 24.0)
		{
			return $"{(int)timeSpan.TotalHours} h ago";
		}
		if (timeSpan.TotalDays < 2.0)
		{
			return "yesterday";
		}
		return utc.ToLocalTime().ToString("d MMM");
	}

	private static void OpenChat()
	{
		OpenChat(null);
	}

	private static void OpenChat(string? conv)
	{
		if (!App.ShuttingDown)
		{
			ChatHub.Open(App.EnsureMain(), conv);
		}
	}

	private static void Ui(Action a)
	{
		try
		{
			System.Windows.Application current = System.Windows.Application.Current;
			if (current == null)
			{
				return;
			}
			((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (App.ShuttingDown)
				{
					return;
				}
				using (UiActivity.Mark("tray.click"))
				{
					a();
				}
			}), Array.Empty<object>());
		}
		catch
		{
		}
	}

	public static void OpenMain()
	{
		if (!UpdateService.ApplyOnOpen())
		{
			RestoreMain();
		}
	}

	public static void RestoreMain()
	{
		if (!App.ShuttingDown)
		{
			App.EnsureMain().RestoreFromTray();
		}
	}

	public static void SetUnread(int n)
	{
		if (_icon == null)
		{
			return;
		}
		try
		{
			if (!ChatHub.Allowed)
			{
				_icon.Text = "PrintJi";
				return;
			}
			NotifyIcon? icon = _icon;
			string text;
			if (n <= 0)
			{
				text = "PrintJi — click for PrintJi Chat";
			}
			else
			{
				text = ((n == 1) ? "PrintJi — 1 unread · click for PrintJi Chat" : $"PrintJi — {n} unread · click for PrintJi Chat");
			}
			icon.Text = text;
		}
		catch
		{
		}
	}

	public static void Balloon(string title, string text, int ms = 4000)
	{
		try
		{
			_icon?.ShowBalloonTip(ms, title, text, ToolTipIcon.None);
		}
		catch
		{
		}
	}

	public static void ExplainOnce()
	{
		if (!_explained)
		{
			_explained = true;
			Balloon("PrintJi is still running here", "Click this icon for the chat. Right-click → Open PrintJi for the studio, or Exit to close it for real.", 6000);
		}
	}

	public static void Dispose()
	{
		try
		{
			if (_icon != null)
			{
				_icon.Visible = false;
				_icon.Dispose();
				_icon = null;
			}
		}
		catch
		{
		}
	}
}
