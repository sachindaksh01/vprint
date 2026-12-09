using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SunderLicensing;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class CtxOpsWindow : Window, IComponentConnector
{
	private static readonly (double W, double H)[] Sizes = new (double, double)[6]
	{
		(210.0, 297.0),
		(297.0, 420.0),
		(148.0, 210.0),
		(330.2, 482.6),
		(304.8, 457.2),
		(0.0, 0.0)
	};

	private readonly string _op;

	private readonly List<string> _files;

	private bool _inches;

	private bool _running;

	private string _insertPath = "";

	private int _repeatPages;

	private bool _stopping;

	internal static bool RenderOnly;

	private bool _stopWired;

	private JobMeter? _job;

	private int _rotPages;

	private bool _rotQuiet;

	private readonly ToastChrome _chrome;

	private DispatcherTimer? _others;

	private LanChat? _chat;

	private DispatcherTimer? _peerTick;

	private string _targetsShown = "";

	internal static string ModuleForOp(string op)
	{
		switch (op)
		{
		case "shrink":
			return "shrink";
		case "fixphoto":
		case "cmyk":
			return "aifix";
		case "chat":
			return "chat";
		default:
			return "pdftool";
		}
	}

	public CtxOpsWindow(string op, List<string> files)
	{
		InitializeComponent();
		WindowFit.Apply(this);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			HelpText.ApplyTips((DependencyObject)(object)this, "ctx");
		};
		_op = op;
		_files = files;
		SubText.Text = files.Count + " PDF file(s)";
		CloseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_running)
			{
				Close();
			}
		};
		KeyDown += (object _, KeyEventArgs k) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)k.Key == 13 && !_running)
			{
				Close();
			}
		};
		_chrome = new ToastChrome(this);
		_chrome.MakeDraggable(HeaderGrip);
		TrayBtn.Click += (object _, RoutedEventArgs _) =>
		{
			_chrome.ToTray(TitleText.Text, _running ? "Working in the background — click here to watch." : "Waiting here — click to come back.");
		};
		Closed += (object? _, EventArgs _) =>
		{
			_chrome.Dispose();
		};
		bool flag;
		switch (op)
		{
		case "split":
		case "insert":
		case "repeat":
		case "resize":
		case "rotatepick":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			ShowActivated = true;
			Loaded += (object _, RoutedEventArgs _) =>
			{
				try
				{
					Activate();
				}
				catch
				{
				}
			};
		}
		switch (op)
		{
		case "merge":
			TitleText.Text = "Merge PDFs into one";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.Merge(_files));
			};
			break;
		case "rotate":
			TitleText.Text = "Rotate right 90°";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.Rotate(_files, "right"));
			};
			break;
		case "rotatel":
			TitleText.Text = "Rotate left 90°";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.Rotate(_files, "left"));
			};
			break;
		case "rotate180":
			TitleText.Text = "Rotate 180°";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.Rotate(_files, "180"));
			};
			break;
		case "rotateauto":
			TitleText.Text = "Auto — match page 1";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.Rotate(_files, "auto"));
			};
			break;
		case "rotatepick":
			TitleText.Text = "Rotate chosen pages";
			RotateRow.Visibility = Visibility.Visible;
			Bar.Visibility = Visibility.Collapsed;
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				RotPagesCombo.Focus();
				_rotPages = await Task.Run(() => CtxOps.PagesOf(_files[0]));
				ShowRotateHint();
			};
			RotDirCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				ShowRotateHint();
			};
			RotPagesCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				int selectedIndex = RotPagesCombo.SelectedIndex;
				if (selectedIndex >= 0 && selectedIndex < 3 && RotRangeBox.Text.Length > 0)
				{
					_rotQuiet = true;
					RotRangeBox.Text = "";
					_rotQuiet = false;
				}
				if (RotPagesCombo.SelectedIndex == 3 && IsLoaded)
				{
					RotRangeBox.Focus();
				}
				ShowRotateHint();
			};
			RotRangeBox.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				if (!_rotQuiet)
				{
					if (RotRangeBox.Text.Trim().Length > 0 && RotPagesCombo.SelectedIndex != 3)
					{
						RotPagesCombo.SelectedIndex = 3;
					}
					ShowRotateHint();
				}
			};
			RotateBtn.Click += (object _, RoutedEventArgs _) =>
			{
				string pages = RotatePages();
				if (pages.Length == 0)
				{
					SubText.Text = "Type the pages first — e.g. 1-3, 7, 10-end";
					RotRangeBox.Focus();
				}
				else
				{
					string kind = RotDirCombo.SelectedIndex switch
					{
						1 => "left", 
						2 => "180", 
						_ => "right", 
					};
					RotateRow.Visibility = Visibility.Collapsed;
					Bar.Visibility = Visibility.Visible;
					RunNow(() => CtxOps.Rotate(_files, kind, pages));
				}
			};
			RotRangeBox.KeyDown += (object _, KeyEventArgs k) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Invalid comparison between Unknown and I4
				if ((int)k.Key == 6)
				{
					RotateBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
				}
			};
			break;
		case "img2pdf":
			TitleText.Text = "Photos → one PDF";
			SubText.Text = files.Count + " photo(s), in name order";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.ImagesToPdf(_files));
			};
			break;
		case "fixphoto":
			TitleText.Text = "Fix WhatsApp photo (press-ready)";
			SubText.Text = files.Count + " photo(s) — 300 dpi · sharpen · de-noise";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.FixPhotos(_files));
			};
			break;
		case "shrink":
			TitleText.Text = "Compress PDF";
			SubText.Text = files.Count + " file(s) — repeated pictures kept once · the same pages · name_small.pdf beside each";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.ShrinkAll(_files));
			};
			break;
		case "cmyk":
			TitleText.Text = "Convert to CMYK (pure black text)";
			SubText.Text = files.Count + " file(s) — own size · black text to 100% K · photos → TIFF at 300 dpi · PDFs keep their text and vectors";
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.CmykAll(_files));
			};
			break;
		case "chat":
			TitleText.Text = "Send with PrintJi Chat";
			SubText.Text = ((files.Count == 1) ? Path.GetFileName(files[0]) : (files.Count + " files"));
			ChatRow.Visibility = Visibility.Visible;
			Bar.Visibility = Visibility.Collapsed;
			Loaded += (object _, RoutedEventArgs _) =>
			{
				if (!PinWindow.Ask(this))
				{
					Close();
				}
				else
				{
					StartChatPicker();
				}
			};
			Closed += (object? _, EventArgs _) =>
			{
				try
				{
					_chat?.Dispose();
				}
				catch
				{
				}
			};
			break;
		case "preflight":
			TitleText.Text = "Preflight — checking";
			SubText.Text = ((files.Count == 1) ? (Path.GetFileName(files[0]) + " — reading every page…") : (files.Count + " PDF files — reading every page…"));
			Loaded += (object _, RoutedEventArgs _) =>
			{
				RunNow(() => CtxOps.PreflightAll(_files));
			};
			break;
		case "repeat":
			TitleText.Text = "Common back — repeat one page";
			RepeatRow.Visibility = Visibility.Visible;
			Bar.Visibility = Visibility.Collapsed;
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				_repeatPages = await Task.Run(() => CtxOps.PagesOf(_files[0]));
				ShowRepeatHint();
			};
			WhichCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				ShowRepeatHint();
			};
			SideCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				ShowRepeatHint();
			};
			RepeatBtn.Click += (object _, RoutedEventArgs _) =>
			{
				bool useLast = WhichCombo.SelectedIndex == 1;
				bool after = SideCombo.SelectedIndex == 0;
				RepeatRow.Visibility = Visibility.Collapsed;
				Bar.Visibility = Visibility.Visible;
				RunNow(() => CtxOps.RepeatCommon(_files, useLast, after));
			};
			break;
		case "insert":
			TitleText.Text = "Insert pages from another PDF";
			InsertRow.Visibility = Visibility.Visible;
			Bar.Visibility = Visibility.Collapsed;
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				int value = await Task.Run(() => CtxOps.PagesOf(_files[0]));
				SubText.Text = ((_files.Count == 1) ? $"{Path.GetFileName(_files[0])} · {value} pages — choose the PDF to slide in and where" : $"{_files.Count} PDF files — the same pages go into each");
				PickFile();
			};
			PickBtn.Click += (object _, RoutedEventArgs _) =>
			{
				PickFile();
			};
			WhereCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				AfterBox.IsEnabled = WhereCombo.SelectedIndex == 2;
			};
			InsertBtn.Click += (object _, RoutedEventArgs _) =>
			{
				if (string.IsNullOrEmpty(_insertPath))
				{
					PickFile();
				}
				else
				{
					int where = Math.Max(0, WhereCombo.SelectedIndex);
					int after = ((!int.TryParse(AfterBox.Text, out var result)) ? 1 : result);
					InsertRow.Visibility = Visibility.Collapsed;
					Bar.Visibility = Visibility.Visible;
					RunNow(() => CtxOps.Insert(_files, _insertPath, where, after));
				}
			};
			break;
		case "split":
			TitleText.Text = "Split — pull out pages";
			SplitRow.Visibility = Visibility.Visible;
			Bar.Visibility = Visibility.Collapsed;
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				RangeBox.Focus();
				Keyboard.Focus(RangeBox);
				int value = await Task.Run(() => CtxOps.PagesOf(_files[0]));
				SubText.Text = ((_files.Count == 1) ? $"{value} pages — which ones do you want?  e.g. 1-4, 9, 12-end" : $"{_files.Count} PDF files (first has {value} pages) — the same pages come out of each");
				if (!RangeBox.IsKeyboardFocused)
				{
					RangeBox.Focus();
				}
			};
			SplitBtn.Click += (object _, RoutedEventArgs _) =>
			{
				string range = (RangeBox.Text ?? "").Trim();
				if (range.Length == 0)
				{
					SubText.Text = "Type the pages first — e.g. 1-4, 9, 12-end";
				}
				else
				{
					SplitRow.Visibility = Visibility.Collapsed;
					Bar.Visibility = Visibility.Visible;
					RunNow(() => CtxOps.Split(_files, range));
				}
			};
			RangeBox.KeyDown += (object _, KeyEventArgs k) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Invalid comparison between Unknown and I4
				if ((int)k.Key == 6)
				{
					SplitBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
				}
			};
			break;
		default:
		{
			bool photos = _files.TrueForAll(ImageResize.IsImageFile);
			TitleText.Text = (photos ? "Resize photos" : "Resize PDFs");
			SizeRow.Visibility = Visibility.Visible;
			Bar.Visibility = Visibility.Collapsed;
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				WBox.Focus();
				WBox.SelectAll();
				if (photos)
				{
					ImageResize.Physical physical = await Task.Run(() => ImageResize.Measure(_files[0]));
					if (physical.PxW > 0)
					{
						SubText.Text = $"{_files.Count} photo(s) · current {physical.PxW} × {physical.PxH} px  =  {physical.WMm:0.#} × {physical.HMm:0.#} mm" + (physical.AssumedDpi ? " at press quality (300 dpi)" : $" at its stored {physical.Dpi:0} dpi");
						WBox.Text = Unit(physical.WMm);
						HBox.Text = Unit(physical.HMm);
					}
				}
				else
				{
					var (num, num2) = await Task.Run(() => CtxOps.FirstPageSizeMm(_files));
					if (num > 0.0)
					{
						SubText.Text = $"{_files.Count} PDF file(s) · current size {num:0.#} × {num2:0.#} mm  ({num / 25.4:0.##} × {num2 / 25.4:0.##} in)";
						WBox.Text = Unit(num);
						HBox.Text = Unit(num2);
					}
				}
			};
			MmBtn.Click += (object _, RoutedEventArgs _) =>
			{
				SetUnits(inches: false);
			};
			InBtn.Click += (object _, RoutedEventArgs _) =>
			{
				SetUnits(inches: true);
			};
			SizeCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				int selectedIndex = SizeCombo.SelectedIndex;
				if (selectedIndex >= 0 && selectedIndex < Sizes.Length - 1 && Sizes[selectedIndex].W != 0.0)
				{
					WBox.Text = Unit(Sizes[selectedIndex].W);
					HBox.Text = Unit(Sizes[selectedIndex].H);
				}
			};
			GoBtn.Click += (object _, RoutedEventArgs _) =>
			{
				double f = (_inches ? 25.4 : 1.0);
				if (!double.TryParse(WBox.Text, out var w) || !double.TryParse(HBox.Text, out var h) || w * f < 20.0 || h * f < 20.0 || w * f > 2000.0 || h * f > 2000.0)
				{
					SubText.Text = (_inches ? "Enter a size in inches (0.8–78)." : "Enter a size in millimetres (20–2000).");
				}
				else
				{
					SizeRow.Visibility = Visibility.Collapsed;
					Bar.Visibility = Visibility.Visible;
					RunNow(() => CtxOps.Resize(_files, w * f, h * f));
				}
			};
			break;
		}
		}
		if (RenderOnly && op == "merge")
		{
			_running = true;
			CloseBtn.Visibility = Visibility.Collapsed;
			WireStop();
		}
	}

	private string RotatePages()
	{
		return RotPagesCombo.SelectedIndex switch
		{
			1 => "odd", 
			2 => "even", 
			3 => (RotRangeBox.Text ?? "").Trim(), 
			_ => "all", 
		};
	}

	private void ShowRotateHint()
	{
		if (_rotPages <= 0)
		{
			SubText.Text = _files.Count + " PDF file(s)";
			return;
		}
		string text = ((_files.Count == 1) ? $"{_rotPages} pages" : $"{_files.Count} PDF files (the first has {_rotPages} pages)");
		string text2 = RotatePages();
		if (text2.Length == 0)
		{
			SubText.Text = text + " — type the pages, e.g. 1-3, 7, 10-end";
			return;
		}
		List<int> list = (from i in CtxOps.RotatePick(text2, _rotPages)
			orderby i
			select i).ToList();
		if (list.Count == 0)
		{
			SubText.Text = text + " — no page matches “" + text2 + "”";
			return;
		}
		string value = RotDirCombo.SelectedIndex switch
		{
			1 => "left 90°", 
			2 => "upside down", 
			_ => "right 90°", 
		};
		string text3;
		if (list.Count > 6)
		{
			text3 = string.Join(", ", from i in list.Take(4)
				select i + 1) + " … " + (list[list.Count - 1] + 1);
		}
		else
		{
			text3 = string.Join(", ", list.Select((int i) => i + 1));
		}
		string value2 = text3;
		SubText.Text = $"{text} · {((list.Count == 1) ? "page" : "pages")} {value2} ({list.Count}) turn {value}" + ((_files.Count > 1) ? " — the same pages in each file" : "");
	}

	private void ShowRepeatHint()
	{
		if (_repeatPages < 2)
		{
			SubText.Text = _files.Count + " PDF file(s)";
			return;
		}
		bool flag = WhichCombo.SelectedIndex == 1;
		bool flag2 = SideCombo.SelectedIndex == 0;
		int value = ((!flag) ? 1 : _repeatPages);
		int num = _repeatPages - 1;
		string value2;
		if (flag2)
		{
			value2 = (flag ? ("1, " + value) : "2, 1");
		}
		else
		{
			value2 = (flag ? (value + ", 1") : "1, 2");
		}
		SubText.Text = $"{_repeatPages} pages · page {value} goes {(flag2 ? "on the back of" : "in front of")} the other {num} → {num * 2} pages  ({value2}, …)" + ((_files.Count > 1) ? $"  · {_files.Count} files" : "");
	}

	private void PickFile()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Title = "Choose the PDF whose pages you want to insert",
			InitialDirectory = (Path.GetDirectoryName(_files[0]) ?? "")
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			_insertPath = openFileDialog.FileName;
			int num = CtxOps.PagesOf(_insertPath);
			PickText.Text = Path.GetFileName(_insertPath) + ((num > 0) ? $"  ·  {num} page(s)" : "");
		}
	}

	private string Unit(double mm)
	{
		if (!_inches)
		{
			return mm.ToString("0.#");
		}
		return (mm / 25.4).ToString("0.##");
	}

	private void SetUnits(bool inches)
	{
		if (_inches != inches)
		{
			double.TryParse(WBox.Text, out var result);
			double.TryParse(HBox.Text, out var result2);
			double mm = (_inches ? (result * 25.4) : result);
			double mm2 = (_inches ? (result2 * 25.4) : result2);
			_inches = inches;
			if (result > 0.0)
			{
				WBox.Text = Unit(mm);
			}
			if (result2 > 0.0)
			{
				HBox.Text = Unit(mm2);
			}
			MmBtn.Appearance = (inches ? ControlAppearance.Secondary : ControlAppearance.Primary);
			InBtn.Appearance = ((!inches) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		}
	}

	private void StartChatPicker()
	{
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Expected Obj, but got Unknown
		try
		{
			_chat = new LanChat(App.License.Serial, ChatHub.SelfId(), ChatHub.DisplayName(), ChatHub.HistoryDir, ChatHub.InboxDir);
			_chat.EnableRelay("https://printji.in/impose/api", MachineFingerprint.Get());
			_chat.RelayFast = true;
			_chat.Start();
		}
		catch (Exception ex)
		{
			ChatHint.Text = "Chat could not start here: " + ex.Message;
			return;
		}
		_peerTick = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(500L)
		};
		_peerTick.Tick += (object? _, EventArgs _) =>
		{
			RefreshChatTargets();
		};
		_peerTick.Start();
	}

	private void RefreshChatTargets()
	{
		if (_chat == null || _running)
		{
			return;
		}
		List<ChatPeer> list = _chat.Peers.Where((ChatPeer p) => p.Online).ToList();
		string text = string.Join("|", list.Select((ChatPeer p) => p.Id + ":" + p.Name));
		if (text == _targetsShown)
		{
			return;
		}
		_targetsShown = text;
		ChatTargets.Children.Clear();
		Add((list.Count == 0) ? "Everyone" : $"Everyone ({list.Count} online)", "*", list.Count > 0);
		foreach (ChatPeer item in list)
		{
			Add(item.Name, item.Id, enabled: true);
		}
		ChatHint.Text = ((list.Count == 0) ? "No other PC found yet — PrintJi must be open there (same serial, same network). If Windows asked for network permission, choose Allow." : "Files land in Documents \\ SunderAI Chat on the other PC.");
		void Add(string label, string peerId, bool enabled)
		{
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = label,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
				IsEnabled = enabled
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				SendChat(peerId, label);
			};
			ChatTargets.Children.Add(button);
		}
	}

	private void SendChat(string peerId, string label)
	{
		DispatcherTimer? peerTick = _peerTick;
		if (peerTick != null)
		{
			peerTick.Stop();
		}
		List<(string Path, string Unc)> unc = _files.Select((string f) => (Path: f, Unc: NetworkPath.ToUnc(f))).ToList();
		int num = Enumerable.Count(unc, ((string Path, string Unc) u) => u.Unc != null);
		if (num > 0)
		{
			string text = ((_files.Count == 1) ? Path.GetFileName(_files[0]) : (_files.Count + " files"));
			if (PromptWindow.Ask(this, "Send the link, or the file?", text + "\n\n" + ((num == _files.Count) ? ("These are already on the shop's network, so " + label + " can open them where they are.") : (num + " of them are on the network; the rest have to be sent.")) + "\n\nA link goes instantly and takes no space — but the file has to stay where it is. Sending the file gives them their own copy.", "Send the link", "Send the file"))
			{
				if (!FileInUse.ConfirmClosed(this, from u in unc
					where u.Unc != null
					select u.Path))
				{
					DispatcherTimer? peerTick2 = _peerTick;
					if (peerTick2 != null)
					{
						peerTick2.Start();
					}
					return;
				}
				ChatTargets.IsEnabled = false;
				Bar.Visibility = Visibility.Visible;
				RunNow(() =>
				{
					int num2 = 0;
					foreach (var (path, text2) in unc)
					{
						if (_chat == null)
						{
							break;
						}
						if ((text2 == null) ? _chat.SendFileSync(peerId, path) : _chat.SendSync(peerId, Path.GetFileName(path), new MsgExtras
						{
							LinkPath = text2,
							LinkName = Path.GetFileName(path)
						}))
						{
							num2++;
						}
					}
					if (num2 == _files.Count)
					{
						return (Ok: true, Message: ((num2 == 1) ? "Link" : (num2 + " links")) + " sent to " + label, OutPath: "");
					}
					return (num2 > 0) ? (Ok: true, Message: num2 + " of " + _files.Count + " sent to " + label, OutPath: "") : (Ok: false, Message: "Could not reach " + label + " — is PrintJi still open there?", OutPath: "");
				});
				return;
			}
		}
		ChatTargets.IsEnabled = false;
		Bar.Visibility = Visibility.Visible;
		RunNow(() =>
		{
			int num2 = 0;
			foreach (string file in _files)
			{
				if (_chat != null && _chat.SendFileSync(peerId, file))
				{
					num2++;
				}
			}
			if (num2 == _files.Count)
			{
				return (Ok: true, Message: ((num2 == 1) ? "1 file" : (num2 + " files")) + " sent to " + label, OutPath: "");
			}
			return (num2 > 0) ? (Ok: true, Message: num2 + " of " + _files.Count + " files sent to " + label, OutPath: "") : (Ok: false, Message: "Could not reach " + label + " — is PrintJi still open there?", OutPath: "");
		});
	}

	private async void RunNow(Func<(bool Ok, string Message, string OutPath)> work)
	{
		_running = true;
		CloseBtn.Visibility = Visibility.Collapsed;
		CtxCancel.Begin();
		WireStop();
		if (RenderOnly)
		{
			return;
		}
		JobRegistry.Start(TitleText.Text, (_files.Count == 1) ? Path.GetFileName(_files[0]) : (_files.Count + " files"));
		ShowOthers();
		_others = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2L)
		};
		_others.Tick += (object? _, EventArgs _) =>
		{
			ShowOthers();
		};
		_others.Start();
		JobMeter job = JobMeter.Start(ModuleForOp(_op), "ctx-" + _op);
		_job = job;
		(bool, string, string) tuple = await Task.Run(() =>
		{
			job.Describe(FileProps.Of(_files.FirstOrDefault()));
			return ((bool Ok, string Message, string OutPath))work();
		});
		if (_stopping)
		{
			return;
		}
		StopBtn.Visibility = Visibility.Collapsed;
		Bar.Margin = new Thickness(54.0, 12.0, 0.0, 0.0);
		string text = (tuple.Item1 ? "" : tuple.Item2);
		foreach (string file in _files)
		{
			string fileName = Path.GetFileName(file);
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(file);
			if (fileName.Length > 0)
			{
				text = text.Replace(fileName, "[file]", StringComparison.OrdinalIgnoreCase);
			}
			if (fileNameWithoutExtension.Length > 2)
			{
				text = text.Replace(fileNameWithoutExtension, "[file]", StringComparison.OrdinalIgnoreCase);
			}
		}
		Telemetry.Log(tuple.Item1 ? "export" : "error", ModuleForOp(_op), "ctx-" + _op + ":" + _files.Count + (tuple.Item1 ? "" : (" " + text)));
		job.Finish(tuple.Item1, text, 0, 0.0, _files.Count + " file(s)");
		if (tuple.Item1)
		{
			TitleText.Text += "  ✓";
			SubText.Text = tuple.Item2 + ((_op == "chat") ? "" : " — saved beside your files.");
			Bar.IsIndeterminate = false;
			Bar.Value = 100.0;
			JobRegistry.Update("done", tuple.Item2);
			_chrome.TrayDone(TitleText.Text + " — " + tuple.Item2);
			await Task.Delay(1800);
		}
		else
		{
			TitleText.Text = "Could not finish";
			SubText.Text = tuple.Item2;
			Bar.IsIndeterminate = false;
			Bar.Value = 0.0;
			JobRegistry.Update("failed", tuple.Item2);
			_chrome.TrayDone("Could not finish — " + tuple.Item2);
			Bar.Foreground = new SolidColorBrush(Color.FromRgb(201, 52, 56));
			await Task.Delay(6000);
		}
		DispatcherTimer? others = _others;
		if (others != null)
		{
			others.Stop();
		}
		JobRegistry.Finish();
		TempFiles.PurgeWorkFiles();
		Telemetry.FlushNow(2500);
		Close();
		Environment.Exit(0);
	}

	private void WireStop()
	{
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Expected Obj, but got Unknown
		if (_op == "chat" || _stopWired)
		{
			return;
		}
		_stopWired = true;
		StopBtn.Visibility = Visibility.Visible;
		Bar.Margin = new Thickness(54.0, 12.0, 96.0, 0.0);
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
			//IL_0172: Unknown result type (might be due to invalid IL or missing references)
			//IL_0177: Unknown result type (might be due to invalid IL or missing references)
			//IL_018d: Expected Obj, but got Unknown
			if (!_stopping)
			{
				if (!armed.IsEnabled)
				{
					sub = SubText.Text;
					StopBtn.Content = "Stop now?";
					StopBtn.Appearance = ControlAppearance.Danger;
					SubText.Text = "Click again to stop. What it has made so far is removed — your own files stay as they are.";
					armed.Start();
				}
				else
				{
					armed.Stop();
					_stopping = true;
					StopBtn.IsEnabled = false;
					TitleText.Text = "Stopping…";
					SubText.Text = "Removing the half-made file — your own files are not touched.";
					Bar.Foreground = new SolidColorBrush(Color.FromRgb(201, 52, 56));
					try
					{
						_job?.Finish(ok: false, "cancelled", 0, 0.0, _files.Count + " file(s)");
					}
					catch
					{
					}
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
					go.Tick += (object? obj4, EventArgs e) =>
					{
						go.Stop();
						if (!RenderOnly && !PromptWindow.Headless)
						{
							CtxCancel.StopNow(_files);
						}
					};
					go.Start();
				}
			}
		};
	}

	private void ShowOthers()
	{
		try
		{
			List<JobRegistry.Job> list = JobRegistry.Others();
			if (list.Count == 0)
			{
				OthersText.Visibility = Visibility.Collapsed;
				return;
			}
			OthersText.Text = ((list.Count == 1) ? ("1 other job running:  " + list[0].Title) : (list.Count + " other jobs running"));
			OthersText.Visibility = Visibility.Visible;
		}
		catch
		{
		}
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
