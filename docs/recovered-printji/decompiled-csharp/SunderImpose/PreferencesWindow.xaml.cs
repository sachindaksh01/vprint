using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class PreferencesWindow : FluentWindow, IComponentConnector
{
	private readonly AppSettings _settings;

	public PreferencesWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		_settings = AppSettingsStore.Load();
		PrefixBox.Text = _settings.FilePrefix;
		SuffixBox.Text = _settings.FileSuffix;
		UpdatePreview();
		PrefixBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			UpdatePreview();
		};
		SuffixBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			UpdatePreview();
		};
		SaveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Save();
		};
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		ChatInboxText.Text = ChatHub.InboxDir;
		ChatInboxBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ChatHub.OpenInbox();
		};
		KeepTrayCheck.IsChecked = _settings.KeepInTray;
		AskSaveCheck.IsChecked = _settings.ChatAskWhereToSave;
		StartupCheck.IsChecked = _settings.StartWithWindows;
		Loaded += (object _, RoutedEventArgs _) =>
		{
			HelpText.ApplyTips((DependencyObject)(object)this, "prefs");
		};
		PinText();
		PinSetBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (PinWindow.SetNew(this))
			{
				PinText();
			}
		};
		PinRemoveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.ChatPinHash = "";
			appSettings.ChatLockKind = "";
			AppSettingsStore.Save(appSettings);
			_settings.ChatPinHash = "";
			_settings.ChatLockKind = "";
			PinText();
		};
		BackupNowBtn.Click += async (object _, RoutedEventArgs _) =>
		{
			BackupNowBtn.IsEnabled = false;
			CloudStatusText.Text = "Backing up…";
			string a = await CloudBackup.PushAsync("presets");
			string text = await CloudBackup.PushAsync("settings");
			CloudStatusText.Text = (((a ?? text) != null) ? ("Backed up ✓  (" + (a ?? text) + " UTC)") : (App.License.CanUse ? "Could not reach the cloud — will retry on the next save." : "Cloud backup runs on an active licence (not in demo)."));
			BackupNowBtn.IsEnabled = true;
		};
		RestoreBtn.Click += (object _, RoutedEventArgs _) =>
		{
			RestoreCloudWindow restoreCloudWindow = new RestoreCloudWindow();
			restoreCloudWindow.Owner = this;
			restoreCloudWindow.ShowDialog();
		};
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			if (!App.License.CanUse)
			{
				CloudStatusText.Text = "Cloud backup runs on an active licence (not in demo).";
			}
			else
			{
				List<CloudBackup.Slot> list = (await CloudBackup.ListAsync()).Where((CloudBackup.Slot s) => s.ThisPc).ToList();
				CloudStatusText.Text = ((list.Count > 0) ? ("Last backup  " + list.Max((CloudBackup.Slot s) => s.UpdatedAt) + " UTC") : "No backup yet — it happens automatically when you save a preset or setting.");
			}
		};
		void PinText()
		{
			AppSettings appSettings = AppSettingsStore.Load();
			if (string.IsNullOrEmpty(appSettings.ChatPinHash))
			{
				PinStatus.Text = "Chat lock: off — anyone at this PC can open PrintJi Chat.";
			}
			else
			{
				string text = ((appSettings.ChatLockKind == "pattern") ? "pattern" : "PIN");
				PinStatus.Text = "Chat lock: on (" + text + ") — this PC asks for it before the chat opens. Forgot it? Remove and set again.";
			}
		}
	}

	private void UpdatePreview()
	{
		PreviewText.Text = PrefixBox.Text + "document" + SuffixBox.Text + ".pdf";
	}

	private void Save()
	{
		_settings.FilePrefix = PrefixBox.Text ?? "";
		_settings.FileSuffix = SuffixBox.Text ?? "";
		_settings.KeepInTray = KeepTrayCheck.IsChecked == true;
		_settings.ChatAskWhereToSave = AskSaveCheck.IsChecked == true;
		_settings.StartWithWindows = StartupCheck.IsChecked == true;
		AppSettings appSettings = AppSettingsStore.Load();
		_settings.ChatPinHash = appSettings.ChatPinHash;
		_settings.ChatLockKind = appSettings.ChatLockKind;
		AppSettingsStore.Save(_settings);
		AutoStart.Apply(_settings.StartWithWindows);
		ChatHub.ApplyInboxSetting();
		Close();
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
