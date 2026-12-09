using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class EnginePacksWindow : FluentWindow, IComponentConnector
{
	private CancellationTokenSource? _cts;

	public EnginePacksWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		EngBtn.Click += async (object _, RoutedEventArgs _) =>
		{
			await RunAction("engine");
		};
		SrBtn.Click += async (object _, RoutedEventArgs _) =>
		{
			await RunAction("sr");
		};
		FaceBtn.Click += async (object _, RoutedEventArgs _) =>
		{
			await RunAction("face");
		};
		EngRemoveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Remove("engine");
		};
		SrRemoveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Remove("sr");
		};
		FaceRemoveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Remove("face");
		};
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			await RefreshAsync();
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (_cts != null)
			{
				if (PromptWindow.Ask(this, "Download running", "A download is in progress.\nCancel it and close?", "Cancel download", "Keep downloading"))
				{
					_cts.Cancel();
				}
				else
				{
					e.Cancel = true;
				}
			}
		};
	}

	private static long DirSize(string dir)
	{
		try
		{
			return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum((string f) => new FileInfo(f).Length) : 0;
		}
		catch
		{
			return 0L;
		}
	}

	private static string Mb(long bytes)
	{
		return Math.Max(1L, (long)Math.Round((double)bytes / 1048576.0)) + " MB";
	}

	private async Task RefreshAsync()
	{
		string inst = VdpEngine.InstallDir;
		bool flag = File.Exists(Path.Combine(inst, "python.exe")) && File.Exists(Path.Combine(inst, "vdp_engine.py"));
		bool flag2 = Directory.Exists(inst) && !flag && Directory.EnumerateFileSystemEntries(inst).Any((string e) => !e.EndsWith("sr", StringComparison.OrdinalIgnoreCase) && !e.EndsWith("face", StringComparison.OrdinalIgnoreCase));
		bool flag3 = File.Exists(Path.Combine(AppContext.BaseDirectory, "engine", "python.exe"));
		int localVer = 0;
		try
		{
			localVer = int.Parse(File.ReadAllText(Path.Combine(inst, "engine.ver")).Trim());
		}
		catch
		{
		}
		if (flag3)
		{
			EngStatus.Text = "Bundled with the app — nothing to manage.";
			Button engBtn = EngBtn;
			Visibility visibility = (EngRemoveBtn.Visibility = Visibility.Collapsed);
			engBtn.Visibility = visibility;
		}
		else if (flag)
		{
			long bytes = DirSize(inst) - DirSize(Path.Combine(inst, "sr")) - DirSize(Path.Combine(inst, "face"));
			EngStatus.Text = $"Installed (v{localVer}) · {Mb(bytes)}";
			EngBtn.Content = "Re-download";
			EngBtn.Appearance = ControlAppearance.Secondary;
			EngRemoveBtn.Visibility = Visibility.Visible;
			int num = await ServerEngineVersionAsync();
			if (num > localVer && num > 0)
			{
				EngStatus.Text = $"Installed v{localVer} — v{num} available";
				EngBtn.Content = "Update";
				EngBtn.Appearance = ControlAppearance.Primary;
			}
		}
		else if (flag2)
		{
			EngStatus.Text = "⚠ Incomplete download — repair needed";
			EngBtn.Content = "Repair";
			EngBtn.Appearance = ControlAppearance.Primary;
			EngRemoveBtn.Visibility = Visibility.Visible;
		}
		else
		{
			EngStatus.Text = "Not installed — needed for VDP, Dieline and AI Fix";
			EngBtn.Content = "Download (~33 MB)";
			EngBtn.Appearance = ControlAppearance.Primary;
			EngRemoveBtn.Visibility = Visibility.Collapsed;
		}
		if (AiFixEngine.SrAvailable)
		{
			SrStatus.Text = "Installed · " + Mb(DirSize(Path.Combine(inst, "sr")));
			SrBtn.Content = "Re-download";
			SrBtn.Appearance = ControlAppearance.Secondary;
			SrRemoveBtn.Visibility = Visibility.Visible;
			string text = AiFixEngine.SrDir();
			if (text != null && !text.StartsWith(inst, StringComparison.OrdinalIgnoreCase))
			{
				SrStatus.Text = "Bundled with the app.";
				Button srBtn = SrBtn;
				Visibility visibility = (SrRemoveBtn.Visibility = Visibility.Collapsed);
				srBtn.Visibility = visibility;
			}
		}
		else
		{
			SrStatus.Text = "Not installed — AI Fix uses plain resampling without it";
			SrBtn.Content = "Download (~44 MB)";
			SrBtn.Appearance = ControlAppearance.Primary;
			SrRemoveBtn.Visibility = Visibility.Collapsed;
		}
		if (AiFixEngine.FaceAvailable)
		{
			FaceStatus.Text = "Installed · " + Mb(DirSize(Path.Combine(inst, "face")));
			FaceBtn.Content = "Re-download";
			FaceBtn.Appearance = ControlAppearance.Secondary;
			FaceRemoveBtn.Visibility = Visibility.Visible;
		}
		else
		{
			FaceStatus.Text = "Not installed — “Fix faces” in AI Fix downloads it when first used";
			FaceBtn.Content = "Download (~390 MB)";
			FaceBtn.Appearance = ControlAppearance.Primary;
			FaceRemoveBtn.Visibility = Visibility.Collapsed;
		}
	}

	private static Task<int> ServerEngineVersionAsync()
	{
		return Task.Run(async () =>
		{
			try
			{
				using HttpClient http = new HttpClient
				{
					Timeout = TimeSpan.FromSeconds(8L)
				};
				using JsonDocument jsonDocument = JsonDocument.Parse(await http.GetStringAsync("https://printji.in/impose/releases/engine/engine.json"));
				return jsonDocument.RootElement.GetProperty("version").GetInt32();
			}
			catch
			{
				return 0;
			}
		});
	}

	private void SetBusy(bool on, string text = "")
	{
		BusyText.Text = text;
		Button[] array = new Button[6] { EngBtn, SrBtn, FaceBtn, EngRemoveBtn, SrRemoveBtn, FaceRemoveBtn };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].IsEnabled = !on;
		}
	}

	private async Task RunAction(string pack)
	{
		_cts = new CancellationTokenSource();
		SetBusy(on: true, "Connecting…");
		BusyBar.Visibility = Visibility.Visible;
		BusyBar.IsIndeterminate = true;
		Progress<string> progress = new Progress<string>((string s) =>
		{
			BusyText.Text = s;
		});
		Progress<double> pct = new Progress<double>((double v) =>
		{
			BusyBar.IsIndeterminate = false;
			BusyBar.Value = v;
		});
		(bool, string) tuple;
		try
		{
			if (pack == "engine")
			{
				tuple = await VdpEngine.EnsureEngineAsync(progress, force: true, _cts.Token, pct);
			}
			else
			{
				tuple = ((!(pack == "sr")) ? (await AiFixEngine.EnsureFaceAsync(progress, force: true, _cts.Token, pct)) : (await AiFixEngine.EnsureSrAsync(progress, force: true, _cts.Token, pct)));
			}
		}
		catch (Exception ex)
		{
			tuple = (false, ex.Message);
		}
		_cts.Dispose();
		_cts = null;
		BusyBar.Visibility = Visibility.Collapsed;
		EnginePacksWindow enginePacksWindow = this;
		string text;
		if (tuple.Item1)
		{
			text = "Done ✓";
		}
		else
		{
			text = ((tuple.Item2 == "cancelled") ? "Download cancelled." : ("Failed: " + tuple.Item2));
		}
		enginePacksWindow.SetBusy(on: false, text);
		Telemetry.Log(tuple.Item1 ? "module" : "error", "packs", pack + (tuple.Item1 ? " ok" : (" fail " + tuple.Item2)));
		await RefreshAsync();
	}

	private void Remove(string pack)
	{
		string text;
		if (pack == "engine")
		{
			text = "the print engine (VDP, Dieline and AI Fix stop working until re-downloaded)";
		}
		else
		{
			text = ((pack == "sr") ? "the AI upscaler" : "the face-restore pack");
		}
		if (PromptWindow.Ask(this, "Remove pack", "Remove " + text + "?\n\nYou can download it again any time.", "Remove", "Cancel"))
		{
			VdpEngine.RemovePackOnDisk(pack);
			SetBusy(on: false, "Removed.");
			RefreshAsync();
		}
	}
}
