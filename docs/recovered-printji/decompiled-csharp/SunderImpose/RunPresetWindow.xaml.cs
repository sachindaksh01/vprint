using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class RunPresetWindow : Window, IComponentConnector
{
	private readonly Preset _preset;

	private readonly string _input;

	private readonly List<string>? _many;

	private readonly PresetRunner.RunOptions? _opts;

	private readonly ToastChrome _chrome;

	private bool _stopping;

	public RunPresetWindow(Preset preset, List<string> files, PresetRunner.RunOptions opts)
		: this(preset, (files.Count > 0) ? files[0] : "", opts, files)
	{
	}

	public RunPresetWindow(Preset preset, string input)
		: this(preset, input, null, null)
	{
	}

	private RunPresetWindow(Preset preset, string input, PresetRunner.RunOptions? opts, List<string>? many)
	{
		RunPresetWindow runPresetWindow = this;
		InitializeComponent();
		WindowFit.Apply(this);
		_preset = preset;
		_input = input;
		_opts = opts;
		_many = many;
		_chrome = new ToastChrome(this);
		_chrome.MakeDraggable(HeaderGrip);
		TrayBtn.Click += (object _, RoutedEventArgs _) =>
		{
			runPresetWindow._chrome.ToTray(preset.Name, "Working in the background — click here to watch.");
		};
		Closed += (object? _, EventArgs _) =>
		{
			runPresetWindow._chrome.Dispose();
		};
		TitleText.Text = preset.Name;
		SubText.Text = Path.GetFileName(input) + " — working…";
		WireStop();
		if (_many != null)
		{
			SubText.Text = ((_many.Count == 1) ? (Path.GetFileName(_many[0]) + " — working…") : $"{_many.Count} files — working…");
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await runPresetWindow.RunMany();
			};
			return;
		}
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			JobRegistry.Start(runPresetWindow._preset.Name, Path.GetFileName(runPresetWindow._input));
			CtxCancel.Begin();
			(bool Ok, string Message, string OutPath) r = await Task.Run(() => PresetRunner.Run(runPresetWindow._preset, runPresetWindow._input));
			if (!runPresetWindow._stopping)
			{
				runPresetWindow.StopBtn.Visibility = Visibility.Collapsed;
				runPresetWindow.Bar.Margin = new Thickness(0.0);
				if (r.Ok)
				{
					runPresetWindow.TitleText.Text = runPresetWindow._preset.Name + "  ✓";
					runPresetWindow.SubText.Text = r.Message + " — opening the PDF…";
					runPresetWindow.Bar.IsIndeterminate = false;
					runPresetWindow.Bar.Value = 100.0;
					Task.Run(() =>
					{
						try
						{
							Process.Start(new ProcessStartInfo(r.OutPath)
							{
								UseShellExecute = true
							});
						}
						catch
						{
						}
					});
					await Task.Delay(1400);
				}
				else
				{
					runPresetWindow.TitleText.Text = "Could not finish this job";
					runPresetWindow.SubText.Text = r.Message;
					runPresetWindow.Bar.IsIndeterminate = false;
					runPresetWindow.Bar.Value = 0.0;
					runPresetWindow.Bar.Foreground = new SolidColorBrush(Color.FromRgb(201, 52, 56));
					await Task.Delay(6000);
				}
				JobRegistry.Update(r.Ok ? "done" : "failed", r.Message);
				runPresetWindow._chrome.TrayDone(runPresetWindow._preset.Name + " — " + r.Message);
				JobRegistry.Finish();
				TempFiles.PurgeWorkFiles();
				Telemetry.FlushNow(2500);
				runPresetWindow.Close();
				Environment.Exit(0);
			}
		};
	}

	private async Task RunMany()
	{
		List<string> list = _many;
		JobRegistry.Start(_preset.Name, (list.Count == 1) ? Path.GetFileName(list[0]) : $"{list.Count} files");
		CtxCancel.Begin();
		int ok = 0;
		int bad = 0;
		string lastError = "";
		for (int i = 0; i < list.Count; i++)
		{
			if (_stopping)
			{
				return;
			}
			SubText.Text = $"{i + 1} of {list.Count}: {Path.GetFileName(list[i])}";
			string f = list[i];
			PresetRunner.RunResult runResult = await Task.Run(() => PresetRunner.RunWith(_preset, f, _opts));
			if (runResult.Ok)
			{
				ok++;
				continue;
			}
			bad++;
			lastError = Path.GetFileName(f) + ": " + runResult.Message;
		}
		if (!_stopping)
		{
			StopBtn.Visibility = Visibility.Collapsed;
			Bar.Margin = new Thickness(0.0);
			Bar.IsIndeterminate = false;
			Bar.Value = 100.0;
			TitleText.Text = _preset.Name + ((bad == 0) ? "  ✓" : "");
			SubText.Text = $"{ok} file{((ok == 1) ? "" : "s")} made" + ((bad > 0) ? $", {bad} failed — {lastError}" : "") + ".";
			if (bad > 0)
			{
				Bar.Foreground = new SolidColorBrush(Color.FromRgb(201, 52, 56));
			}
			JobRegistry.Update((bad == 0) ? "done" : "failed", SubText.Text);
			await Task.Delay((bad == 0) ? 1600 : 5000);
			_chrome.TrayDone(_preset.Name + " — " + SubText.Text);
			JobRegistry.Finish();
			TempFiles.PurgeWorkFiles();
			Telemetry.FlushNow(2500);
			Close();
			Environment.Exit((bad != 0) ? 1 : 0);
		}
	}

	private void WireStop()
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Expected Obj, but got Unknown
		DispatcherTimer armed = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(4L)
		};
		string sub = "";
		armed.Tick += (object? _, EventArgs _) =>
		{
			armed.Stop();
			if (!_stopping)
			{
				StopBtn.Content = "Cancel";
				StopBtn.Appearance = ControlAppearance.Secondary;
				SubText.Text = sub;
			}
		};
		StopBtn.Click += (object _, RoutedEventArgs _) =>
		{
			//IL_012c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0131: Unknown result type (might be due to invalid IL or missing references)
			//IL_0147: Expected Obj, but got Unknown
			if (!_stopping)
			{
				if (!armed.IsEnabled)
				{
					sub = SubText.Text;
					StopBtn.Content = "Stop now?";
					StopBtn.Appearance = ControlAppearance.Danger;
					SubText.Text = "Click again to stop. The half-made file is removed — your PDF stays as it is.";
					armed.Start();
				}
				else
				{
					armed.Stop();
					if (!PromptWindow.Headless)
					{
						_stopping = true;
						StopBtn.IsEnabled = false;
						TitleText.Text = "Stopping…";
						SubText.Text = "Removing the half-made file — your PDF is not touched.";
						Bar.Foreground = new SolidColorBrush(Color.FromRgb(201, 52, 56));
						try
						{
							JobRegistry.Update("failed", "cancelled");
							JobRegistry.Finish();
						}
						catch
						{
						}
						try
						{
							Telemetry.FlushNow(1500);
						}
						catch
						{
						}
						DispatcherTimer go = new DispatcherTimer
						{
							Interval = TimeSpan.FromMilliseconds(700L)
						};
						go.Tick += (object? obj3, EventArgs e) =>
						{
							go.Stop();
							CtxCancel.StopNow(new string[1] { _input });
						};
						go.Start();
					}
				}
			}
		};
	}
}
