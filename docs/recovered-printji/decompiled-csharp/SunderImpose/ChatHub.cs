using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using SunderLicensing;

namespace SunderImpose;

public static class ChatHub
{
	private static ChatWindow? _win;

	private static Task<bool>? _starting;

	public static string MyAvatarPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "chat", "me.jpg");

	public static string InboxDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "SunderAI Chat");

	public static string HoldingDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sunder Impose", "chat_in");

	public static string Title
	{
		get
		{
			try
			{
				string text = App.License?.Customer?.Trim() ?? "";
				return (text.Length > 0) ? text : "PrintJi Chat";
			}
			catch
			{
				return "PrintJi Chat";
			}
		}
	}

	public static bool PinSet => !string.IsNullOrEmpty(AppSettingsStore.Load().ChatPinHash);

	public static string HistoryDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "chat");

	public static bool Allowed
	{
		get
		{
			LicenseInfo license = App.License;
			if (license == null)
			{
				return false;
			}
			LicenseState state = license.State;
			if ((uint)(state - 1) <= 1u)
			{
				return license.HasFeature("chat");
			}
			return true;
		}
	}

	public static bool IsDangerous(string name)
	{
		switch (Path.GetExtension(name).ToLowerInvariant())
		{
		case ".exe":
		case ".vbe":
		case ".jse":
		case ".bat":
		case ".cmd":
		case ".com":
		case ".scr":
		case ".jar":
		case ".pif":
		case ".wsf":
		case ".inf":
		case ".msi":
		case ".msp":
		case ".vbs":
		case ".wsh":
		case ".ps1":
		case ".hta":
		case ".lnk":
		case ".reg":
		case ".cpl":
		case ".url":
		case ".js":
		case ".psm1":
			return true;
		default:
			return false;
		}
	}

	public static bool IsPending(string path)
	{
		if (path.Length > 0)
		{
			return path.StartsWith(HoldingDir, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static void ApplyInboxSetting()
	{
		if (LanChat.Main != null)
		{
			LanChat.Main.InboxDir = (AppSettingsStore.Load().ChatAskWhereToSave ? HoldingDir : InboxDir);
		}
	}

	public static string? SaveAs(Window owner, ChatMessage m)
	{
		try
		{
			if (m.FilePath.Length == 0 || !File.Exists(m.FilePath))
			{
				return null;
			}
			if (IsDangerous(m.FileName) && !PromptWindow.Ask(owner, "This file can run programs", "\"" + m.FileName + "\" is a program-type file, not a document. Only save it if you know exactly who sent it and why.\n\nSave anyway?", "Save anyway", "Cancel"))
			{
				return null;
			}
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Title = "Save the file from " + ((m.FromName.Length > 0) ? m.FromName : "PrintJi Chat"),
				FileName = ((m.FileName.Length > 0) ? m.FileName : Path.GetFileName(m.FilePath)),
				Filter = "All files (*.*)|*.*",
				OverwritePrompt = true
			};
			if (saveFileDialog.ShowDialog(owner) != true)
			{
				return null;
			}
			string fileName = saveFileDialog.FileName;
			if (string.Equals(fileName, m.FilePath, StringComparison.OrdinalIgnoreCase))
			{
				return fileName;
			}
			File.Copy(m.FilePath, fileName, overwrite: true);
			if (IsPending(m.FilePath))
			{
				try
				{
					File.Delete(m.FilePath);
				}
				catch
				{
				}
			}
			LanChat.Main?.RelocateFile(m, fileName);
			return fileName;
		}
		catch (Exception ex)
		{
			PromptWindow.Info(owner, "Save file", "Could not save there: " + ex.Message);
			return null;
		}
	}

	public static void OpenInbox()
	{
		try
		{
			Directory.CreateDirectory(InboxDir);
			Process.Start(new ProcessStartInfo("explorer.exe", "\"" + InboxDir + "\"")
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
	}

	public static string DisplayName()
	{
		AppSettings appSettings = AppSettingsStore.Load();
		if (!string.IsNullOrWhiteSpace(appSettings.ChatName))
		{
			return appSettings.ChatName;
		}
		return Environment.UserName;
	}

	public static string? PastedImage()
	{
		try
		{
			if (!HasImage())
			{
				return null;
			}
			if (Clipboard.ContainsText())
			{
				string text = Clipboard.GetText().Trim();
				if (text.Length > 0 && (!File.Exists(text) || !ChatWindow.IsImageName(text)))
				{
					return null;
				}
			}
			return ChatWindow.SaveClipboardImage(TempFiles.Dir);
		}
		catch (Exception ex)
		{
			PasteLog("check failed: " + ex.Message);
			return null;
		}
	}

	private static bool HasImage()
	{
		for (int i = 0; i < 3; i++)
		{
			try
			{
				if (Clipboard.ContainsImage())
				{
					return true;
				}
				IDataObject dataObject = Clipboard.GetDataObject();
				return dataObject != null && (dataObject.GetDataPresent("PNG") || dataObject.GetDataPresent(DataFormats.Dib) || dataObject.GetDataPresent(DataFormats.Bitmap));
			}
			catch
			{
				Thread.Sleep(60);
			}
		}
		return false;
	}

	internal static void PasteLog(string what)
	{
		try
		{
			string value = "";
			try
			{
				value = string.Join(", ", Clipboard.GetDataObject()?.GetFormats() ?? Array.Empty<string>());
			}
			catch
			{
			}
			Directory.CreateDirectory(TempFiles.Dir);
			File.AppendAllText(Path.Combine(TempFiles.Dir, "paste.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {what}  | formats: {value}\r\n");
		}
		catch
		{
		}
	}

	public static string[] ClipboardFiles()
	{
		try
		{
			if (!Clipboard.ContainsFileDropList())
			{
				return Array.Empty<string>();
			}
			return (from string p in Clipboard.GetFileDropList()
				where !string.IsNullOrEmpty(p) && File.Exists(p)
				select p).ToArray();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	public static string SelfId()
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("chat|" + MachineFingerprint.Get()))).Substring(0, 12);
	}

	public static void ApplyLicence()
	{
		using (UiActivity.Mark("licence.chat"))
		{
			try
			{
				if (!Allowed)
				{
					if (LanChat.Main != null)
					{
						ChatPopup.CloseNow();
						try
						{
							_win?.Close();
						}
						catch
						{
						}
						Shutdown();
						TrayIcon.SetUnread(0);
						Telemetry.Log("module", "chat", "off: not in plan");
					}
					return;
				}
				if (LanChat.Main == null && AppSettingsStore.Load().ChatEnabled)
				{
					LicenseInfo license = App.License;
					if (license != null && license.CanUse)
					{
						StartServiceSoon();
						return;
					}
				}
				if (LanChat.Main != null)
				{
					LicenseInfo license2 = App.License;
					if (license2 != null)
					{
						StartCloud(license2, LanChat.Main, HistoryDir, DisplayName());
					}
				}
			}
			catch
			{
			}
		}
	}

	private static bool CanStart(LicenseInfo? lic)
	{
		if (lic != null && lic.CanUse && !string.IsNullOrWhiteSpace(lic.Serial))
		{
			return lic.HasFeature("chat");
		}
		return false;
	}

	public static bool StartService()
	{
		if (LanChat.Main != null)
		{
			return true;
		}
		LicenseInfo license = App.License;
		if (!CanStart(license))
		{
			return false;
		}
		LanChat chat;
		using (UiActivity.Mark("chat.build"))
		{
			chat = Build(license, AppSettingsStore.Load());
		}
		return Finish(chat);
	}

	public static void StartServiceSoon()
	{
		if (LanChat.Main != null)
		{
			return;
		}
		Task<bool> starting = _starting;
		if (starting != null && !starting.IsCompleted)
		{
			return;
		}
		LicenseInfo lic = App.License;
		Application current = Application.Current;
		Dispatcher ui = ((current != null) ? ((DispatcherObject)current).Dispatcher : null);
		if (!CanStart(lic) || ui == null)
		{
			return;
		}
		AppSettings settings = AppSettingsStore.Load();
		TaskCompletionSource<bool> done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		_starting = done.Task;
		Task.Run(() =>
		{
			LanChat chat = null;
			try
			{
				chat = Build(lic, settings);
			}
			catch
			{
			}
			if (chat == null)
			{
				done.TrySetResult(result: false);
				return;
			}
			try
			{
				ui.BeginInvoke((Delegate)(Action)(() =>
				{
					bool result = false;
					try
					{
						using (UiActivity.Mark("chat.hookup"))
						{
							result = Finish(chat);
						}
					}
					catch
					{
					}
					finally
					{
						done.TrySetResult(result);
					}
				}), Array.Empty<object>());
			}
			catch
			{
				try
				{
					chat.Dispose();
				}
				catch
				{
				}
				done.TrySetResult(result: false);
			}
		});
	}

	private static LanChat Build(LicenseInfo lic, AppSettings s)
	{
		string selfName = (string.IsNullOrWhiteSpace(s.ChatName) ? Environment.UserName : s.ChatName);
		string historyDir = HistoryDir;
		string fingerprint = MachineFingerprint.Get();
		LanChat lanChat = new LanChat(lic.Serial, SelfId(), selfName, historyDir, s.ChatAskWhereToSave ? HoldingDir : InboxDir);
		lanChat.EnableRelay("https://printji.in/impose/api", fingerprint);
		try
		{
			if (File.Exists(MyAvatarPath))
			{
				lanChat.SetAvatar(File.ReadAllBytes(MyAvatarPath));
			}
		}
		catch
		{
		}
		lanChat.MessageArrived += OnMessage;
		lanChat.CustNotesTop += (long top) =>
		{
			CustNotes.Main?.Hint(top);
		};
		TaskStore.Init(historyDir);
		lanChat.TaskArrived += TaskStore.Apply;
		try
		{
			TaskCloud.Start("https://printji.in/impose/api", lic.Serial, fingerprint, historyDir);
		}
		catch
		{
		}
		lanChat.UnreadChanged += () =>
		{
			try
			{
				Application current = Application.Current;
				if (current != null)
				{
					((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
					{
						TrayIcon.SetUnread(LanChat.Main?.UnreadTotal ?? 0);
					}), Array.Empty<object>());
				}
			}
			catch
			{
			}
		};
		try
		{
			lanChat.Start();
			return lanChat;
		}
		catch
		{
			try
			{
				lanChat.Dispose();
			}
			catch
			{
			}
			throw;
		}
	}

	private static bool Finish(LanChat chat)
	{
		LicenseInfo license = App.License;
		if (App.ShuttingDown || LanChat.Main != null || !CanStart(license))
		{
			try
			{
				chat.Dispose();
			}
			catch
			{
			}
			return LanChat.Main != null;
		}
		LanChat.Main = chat;
		using (UiActivity.Mark("chat.cloud"))
		{
			StartCloud(license, chat, HistoryDir, chat.SelfName);
		}
		TrayIcon.Ensure();
		TrayIcon.SetUnread(chat.UnreadTotal);
		Telemetry.Log("module", "chat", "service");
		return true;
	}

	public static void Open(Window owner, string? conv = null)
	{
		Task<bool> starting = _starting;
		if (starting != null && !starting.IsCompleted)
		{
			Application current = Application.Current;
			Dispatcher ui = ((current != null) ? ((DispatcherObject)current).Dispatcher : null);
			if (ui != null)
			{
				starting.ContinueWith((Task<bool> _) =>
				{
					try
					{
						ui.BeginInvoke((Delegate)(Action)(() =>
						{
							Open(owner, conv);
						}), Array.Empty<object>());
					}
					catch
					{
					}
				}, TaskScheduler.Default);
				return;
			}
		}
		using (UiActivity.Mark("chat.open"))
		{
			if (!StartService())
			{
				bool flag = App.License?.HasFeature("chat") ?? true;
				PromptWindow.Info(owner, "PrintJi Chat", flag ? "Chat links the PCs of your shop that run PrintJi with the SAME serial.\n\nActivate your licence first, then open Chat on every PC once." : "PrintJi Chat is not included in your plan.\n\nCall Sunder AI Labs to add it — it switches on here by itself, no reinstall.");
				return;
			}
			AppSettings appSettings = AppSettingsStore.Load();
			if (!appSettings.ChatEnabled)
			{
				appSettings.ChatEnabled = true;
				AppSettingsStore.Save(appSettings);
			}
			if (PinSet && (_win == null || !_win.IsLoaded || !_win.IsVisible) && !PinWindow.Ask(owner))
			{
				return;
			}
			ChatPopup.CloseNow();
			if (_win == null || !_win.IsLoaded)
			{
				_win = new ChatWindow();
				_win.Show();
			}
			else
			{
				if (_win.Owner != null && !WindowOwner.Usable(_win.Owner, _win))
				{
					_win.Owner = null;
				}
				if (_win.WindowState == WindowState.Minimized)
				{
					_win.WindowState = WindowState.Normal;
				}
				_win.Show();
				_win.Activate();
			}
			if (conv != null)
			{
				_win.SwitchToConv(conv);
			}
		}
	}

	private static void OnMessage(ChatMessage m)
	{
		if (m.Mine || m.Sys)
		{
			return;
		}
		try
		{
			Application current = Application.Current;
			if (current == null)
			{
				return;
			}
			((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				using (UiActivity.Mark("chat.popup"))
				{
					if (_win == null || !_win.IsLoaded || !_win.IsVisible || !_win.IsActive)
					{
						ChatPopup.Push(m);
					}
				}
			}), Array.Empty<object>());
		}
		catch
		{
		}
	}

	public static void Shutdown()
	{
		try
		{
			Task.Run(() =>
			{
				try
				{
					TaskCloud.PushNow();
				}
				catch
				{
				}
			}).Wait(3000);
		}
		catch
		{
		}
		TaskCloud.Stop();
		StopCloud();
		try
		{
			LanChat.Main?.Dispose();
		}
		catch
		{
		}
		LanChat.Main = null;
	}

	private static void StartCloud(LicenseInfo lic, LanChat chat, string histDir, string name)
	{
		string apiBase = "https://printji.in/impose/api";
		string fingerprint = MachineFingerprint.Get();
		if (ChatBackup.Main == null)
		{
			try
			{
				ChatBackupStore backup = new ChatBackupStore(apiBase, lic.Serial, fingerprint, SelfId(), chat, histDir);
				backup.Start();
				chat.MessageArrived += (ChatMessage _) =>
				{
					backup.Kick();
				};
				ChatBackup.Main = backup;
			}
			catch
			{
			}
		}
		bool flag = lic.HasFeature("custnotes") || lic.HasFeature("ledger");
		if (flag && CustNotes.Main == null)
		{
			try
			{
				CustNotesStore custNotesStore = new CustNotesStore(apiBase, lic.Serial, fingerprint, SelfId(), name, Path.Combine(histDir, "custnotes"));
				custNotesStore.Start();
				CustNotes.Main = custNotesStore;
				return;
			}
			catch
			{
				return;
			}
		}
		if (!flag && CustNotes.Main != null)
		{
			try
			{
				CustNotes.Main.Stop();
			}
			catch
			{
			}
			CustNotes.Main = null;
		}
	}

	private static void StopCloud()
	{
		try
		{
			ChatBackup.Main?.Stop();
		}
		catch
		{
		}
		ChatBackup.Main = null;
		try
		{
			CustNotes.Main?.Stop();
		}
		catch
		{
		}
		CustNotes.Main = null;
	}
}
