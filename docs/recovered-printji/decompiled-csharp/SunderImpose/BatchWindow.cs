using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class BatchWindow : FluentWindow
{
	private sealed class Row
	{
		public string Path = "";

		public int Pages = -1;

		public string State = "wait";

		public string Text = "";

		public string Out = "";
	}

	private static BatchWindow? _running;

	private readonly List<Row> _rows = new List<Row>();

	private readonly ComboBox _preset = new ComboBox
	{
		MinWidth = 260.0
	};

	private readonly List<Preset> _presets;

	private readonly Wpf.Ui.Controls.Button _beside = new Wpf.Ui.Controls.Button
	{
		Content = "Next to each file"
	};

	private readonly Wpf.Ui.Controls.Button _one = new Wpf.Ui.Controls.Button
	{
		Content = "One folder"
	};

	private readonly System.Windows.Controls.TextBox _folder = new System.Windows.Controls.TextBox();

	private readonly Wpf.Ui.Controls.Button _pick = new Wpf.Ui.Controls.Button
	{
		Content = "Choose…",
		Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
		Appearance = ControlAppearance.Secondary
	};

	private readonly System.Windows.Controls.TextBox _name = new System.Windows.Controls.TextBox();

	private readonly System.Windows.Controls.TextBlock _example = new System.Windows.Controls.TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(1.0, 5.0, 0.0, 0.0)
	};

	private readonly CheckBox _check = new CheckBox
	{
		Content = "Check every file first (sizes, pages off the sheet, missing pictures)"
	};

	private readonly Wpf.Ui.Controls.Button _makeNote = new Wpf.Ui.Controls.Button
	{
		Content = "Make it, add a note"
	};

	private readonly Wpf.Ui.Controls.Button _skip = new Wpf.Ui.Controls.Button
	{
		Content = "Skip it"
	};

	private readonly StackPanel _list = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _summary = new System.Windows.Controls.TextBlock
	{
		FontWeight = FontWeights.SemiBold,
		VerticalAlignment = VerticalAlignment.Center,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly Wpf.Ui.Controls.Button _add = new Wpf.Ui.Controls.Button
	{
		Content = "Add files…",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _addDir = new Wpf.Ui.Controls.Button
	{
		Content = "Add a folder…",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _open = new Wpf.Ui.Controls.Button
	{
		Content = "Open the folder",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		IsEnabled = false,
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _stop = new Wpf.Ui.Controls.Button
	{
		Content = "Stop",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		IsEnabled = false,
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _run = new Wpf.Ui.Controls.Button
	{
		Content = "Run",
		MinWidth = 120.0
	};

	private bool _oneFolder;

	private bool _skipProblems;

	private bool _busy;

	private bool _render;

	private CancellationTokenSource? _cts;

	private Preset? Chosen
	{
		get
		{
			if (_preset.SelectedIndex < 0 || _preset.SelectedIndex >= _presets.Count)
			{
				return null;
			}
			return _presets[_preset.SelectedIndex];
		}
	}

	private Brush Res(string key)
	{
		return (Brush)(TryFindResource(key) ?? Brushes.Gray);
	}

	public BatchWindow(IEnumerable<string>? files = null, string? presetId = null)
	{
		Title = "Batch";
		Width = 980.0;
		Height = 680.0;
		MinWidth = 760.0;
		MinHeight = 520.0;
		ExtendsContentIntoTitleBar = true;
		WindowBackdropType = WindowBackdropType.Mica;
		Background = Brushes.Transparent;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		WindowFit.Apply(this);
		DialogKeys.Wire(this, escCloses: true, focusFirst: false);
		AllowDrop = true;
		_presets = PresetStore.MergeFactory();
		BatchPrefs batchPrefs = AppSettingsStore.Load().Batch ?? new BatchPrefs();
		foreach (Preset preset in _presets)
		{
			_preset.Items.Add(new ComboBoxItem
			{
				Content = preset.Name + (preset.IsBorder ? "  (Border Fit)" : ""),
				Tag = preset.Id
			});
		}
		string want = presetId ?? batchPrefs.PresetId;
		int val = _presets.FindIndex((Preset p) => p.Id == want);
		_preset.SelectedIndex = ((_presets.Count == 0) ? (-1) : Math.Max(0, val));
		_oneFolder = batchPrefs.OneFolder;
		_folder.Text = ((batchPrefs.Folder.Length > 0) ? batchPrefs.Folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "PrintJi Ready"));
		_name.Text = (string.IsNullOrWhiteSpace(batchPrefs.NamePattern) ? "{name}_{preset}" : batchPrefs.NamePattern);
		_check.IsChecked = batchPrefs.Check;
		_skipProblems = batchPrefs.SkipProblems;
		System.Windows.Controls.TextBox[] array = new System.Windows.Controls.TextBox[2] { _folder, _name };
		foreach (System.Windows.Controls.TextBox obj in array)
		{
			obj.Style = (Style)FindResource("FieldBox");
			obj.FontFamily = new FontFamily("Cascadia Mono, Consolas");
			obj.FontSize = 12.5;
		}
		AutomationProperties.SetName((DependencyObject)(object)_preset, "Preset");
		AutomationProperties.SetName((DependencyObject)(object)_folder, "Output folder");
		AutomationProperties.SetName((DependencyObject)(object)_name, "File name");
		Content = Build();
		Wire();
		if (files != null)
		{
			AddPaths(files);
		}
		Refresh();
		ContentRendered += (object? _, EventArgs _) =>
		{
			_preset.Focus();
		};
	}

	public static void Open(Window owner, IEnumerable<string>? files = null)
	{
		if (_running != null)
		{
			_running.Show();
			_running.Activate();
			if (files != null)
			{
				_running.AddPaths(files);
			}
		}
		else
		{
			BatchWindow batchWindow = new BatchWindow(files);
			batchWindow.Owner = owner;
			batchWindow.Show();
		}
	}

	private UIElement Build()
	{
		Grid grid = new Grid();
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.Children.Add(new TitleBar
		{
			Title = "Batch"
		});
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(26.0, 6.0, 26.0, 0.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Batch — many files, one preset",
			FontSize = 21.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Res("TextPrimary")
		});
		stackPanel2.Children.Add(new HelpDot
		{
			Topic = "batch",
			Margin = new Thickness(10.0, 4.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Drop PDFs or a whole folder here. Each file is imposed on its own with the preset — its page steps and marks included. Your PDFs are only read.",
			Foreground = Res("TextSecondary"),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		Grid.SetRow(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(26.0, 14.0, 26.0, 0.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.1, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(18.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.3, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(18.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.2, GridUnitType.Star)
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(Lab("Preset"));
		stackPanel3.Children.Add(_preset);
		StackPanel stackPanel4 = new StackPanel();
		stackPanel4.Children.Add(Lab("Save to"));
		stackPanel4.Children.Add(Seg(_beside, _one));
		Grid grid3 = new Grid
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid3.Children.Add(_folder);
		Grid.SetColumn(_pick, 1);
		grid3.Children.Add(_pick);
		stackPanel4.Children.Add(grid3);
		StackPanel stackPanel5 = new StackPanel();
		stackPanel5.Children.Add(Lab("File name"));
		stackPanel5.Children.Add(_name);
		stackPanel5.Children.Add(_example);
		stackPanel5.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "{name}  {preset}  {date}  {pages}  {sheets}",
			FontSize = 11.0,
			Foreground = Res("TextTertiary"),
			Margin = new Thickness(1.0, 3.0, 0.0, 0.0)
		});
		grid2.Children.Add(stackPanel3);
		Grid.SetColumn(stackPanel4, 2);
		grid2.Children.Add(stackPanel4);
		Grid.SetColumn(stackPanel5, 4);
		grid2.Children.Add(stackPanel5);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		_check.Margin = new Thickness(0.0, 4.0, 24.0, 4.0);
		wrapPanel.Children.Add(_check);
		StackPanel stackPanel6 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel6.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "A file with a problem:",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Foreground = Res("TextSecondary")
		});
		stackPanel6.Children.Add(Seg(_makeNote, _skip));
		wrapPanel.Children.Add(stackPanel6);
		Grid.SetRow(wrapPanel, 1);
		Grid.SetColumnSpan(wrapPanel, 5);
		grid2.Children.Add(wrapPanel);
		Grid.SetRow(grid2, 2);
		grid.Children.Add(grid2);
		Border border = new Border
		{
			Margin = new Thickness(26.0, 14.0, 26.0, 10.0),
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			BorderBrush = Res("HairLine"),
			Background = Brushes.White
		};
		Grid grid4 = new Grid();
		grid4.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid4.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		Grid grid5 = RowGrid();
		AddCells(grid5, Head("File"), Head("Pages"), Head("Result"), Head(""));
		Border element = new Border
		{
			Child = grid5,
			Padding = new Thickness(12.0, 7.0, 10.0, 7.0),
			BorderBrush = Res("HairLine"),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0)
		};
		grid4.Children.Add(element);
		ScrollViewer element2 = new ScrollViewer
		{
			Content = _list,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false
		};
		Grid.SetRow(element2, 1);
		grid4.Children.Add(element2);
		border.Child = grid4;
		Grid.SetRow(border, 3);
		grid.Children.Add(border);
		Border border2 = new Border
		{
			Style = (Style)FindResource("DlgBar"),
			Padding = new Thickness(26.0, 10.0, 26.0, 10.0)
		};
		DockPanel dockPanel = new DockPanel();
		StackPanel stackPanel7 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel7.Children.Add(_add);
		stackPanel7.Children.Add(_addDir);
		DockPanel.SetDock(stackPanel7, Dock.Left);
		dockPanel.Children.Add(stackPanel7);
		StackPanel stackPanel8 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel8.Children.Add(_open);
		stackPanel8.Children.Add(_stop);
		stackPanel8.Children.Add(_run);
		DockPanel.SetDock(stackPanel8, Dock.Right);
		dockPanel.Children.Add(stackPanel8);
		_summary.Margin = new Thickness(8.0, 0.0, 12.0, 0.0);
		dockPanel.Children.Add(_summary);
		border2.Child = dockPanel;
		_run.Appearance = ControlAppearance.Primary;
		Grid.SetRow(border2, 4);
		grid.Children.Add(border2);
		return grid;
	}

	private System.Windows.Controls.TextBlock Lab(string s)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = s,
			Foreground = Res("TextSecondary"),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
	}

	private System.Windows.Controls.TextBlock Head(string s)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = s,
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Res("TextTertiary")
		};
	}

	private static Grid RowGrid()
	{
		return new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(2.2, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(64.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(3.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(34.0)
				}
			}
		};
	}

	private static void AddCells(Grid g, params UIElement[] cells)
	{
		for (int i = 0; i < cells.Length; i++)
		{
			Grid.SetColumn(cells[i], i);
			g.Children.Add(cells[i]);
		}
	}

	private Border Seg(Wpf.Ui.Controls.Button a, Wpf.Ui.Controls.Button b)
	{
		Wpf.Ui.Controls.Button[] array = new Wpf.Ui.Controls.Button[2] { a, b };
		foreach (Wpf.Ui.Controls.Button obj in array)
		{
			obj.Style = (Style)FindResource("Segment");
			obj.Padding = new Thickness(10.0, 4.0, 10.0, 4.0);
			obj.FontSize = 12.5;
		}
		a.Margin = new Thickness(0.0, 0.0, 1.0, 0.0);
		b.Margin = new Thickness(1.0, 0.0, 0.0, 0.0);
		return new Border
		{
			Style = (Style)FindResource("SegmentBox"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Children = 
				{
					(UIElement)a,
					(UIElement)b
				}
			}
		};
	}

	private void Wire()
	{
		_beside.Click += (object _, RoutedEventArgs _) =>
		{
			_oneFolder = false;
			Refresh();
		};
		_one.Click += (object _, RoutedEventArgs _) =>
		{
			_oneFolder = true;
			Refresh();
		};
		_makeNote.Click += (object _, RoutedEventArgs _) =>
		{
			_skipProblems = false;
			Refresh();
		};
		_skip.Click += (object _, RoutedEventArgs _) =>
		{
			_skipProblems = true;
			Refresh();
		};
		_folder.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Refresh();
		};
		_name.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Refresh();
		};
		_preset.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Refresh();
		};
		_check.Checked += (object _, RoutedEventArgs _) =>
		{
			Refresh();
		};
		_check.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Refresh();
		};
		_pick.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				OpenFolderDialog openFolderDialog = new OpenFolderDialog
				{
					Title = "Save the imposed files in",
					InitialDirectory = (Directory.Exists(_folder.Text) ? _folder.Text : "")
				};
				if (openFolderDialog.ShowDialog(this) == true)
				{
					_folder.Text = openFolderDialog.FolderName;
					_oneFolder = true;
					Refresh();
				}
			}
		};
		_add.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				OpenFileDialog openFileDialog = new OpenFileDialog
				{
					Title = "PDFs for the batch",
					Filter = "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*",
					Multiselect = true
				};
				if (openFileDialog.ShowDialog(this) == true)
				{
					AddPaths(openFileDialog.FileNames);
				}
			}
		};
		_addDir.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				OpenFolderDialog openFolderDialog = new OpenFolderDialog
				{
					Title = "A folder of PDFs"
				};
				if (openFolderDialog.ShowDialog(this) == true)
				{
					AddPaths(new string[1] { openFolderDialog.FolderName });
				}
			}
		};
		_run.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				RunAll();
			}
		};
		_stop.Click += (object _, RoutedEventArgs _) =>
		{
			_cts?.Cancel();
			_stop.IsEnabled = false;
			_summary.Text = "Stopping after the file in hand…";
		};
		_open.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				object obj;
				if (!_oneFolder)
				{
					string text = _rows.Select((Row r) => r.Out).FirstOrDefault((string o) => o.Length > 0);
					obj = ((text != null) ? Path.GetDirectoryName(text) : null);
				}
				else
				{
					obj = _folder.Text;
				}
				string text2 = (string)obj;
				if (text2 != null && Directory.Exists(text2))
				{
					try
					{
						Process.Start(new ProcessStartInfo(text2)
						{
							UseShellExecute = true
						});
					}
					catch
					{
					}
				}
			}
		};
		DragOver += (object _, DragEventArgs e) =>
		{
			e.Effects = ((e.Data.GetDataPresent(DataFormats.FileDrop) && !_busy) ? DragDropEffects.Copy : DragDropEffects.None);
			e.Handled = true;
		};
		Drop += (object _, DragEventArgs e) =>
		{
			if (!_busy && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
			{
				AddPaths(paths);
			}
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			SavePrefs();
			if (_busy && !_render)
			{
				e.Cancel = true;
				Hide();
				TrayIcon.Balloon("Batch", "Still working — File › Batch shows how far it got.");
			}
		};
	}

	internal void AddPaths(IEnumerable<string> paths)
	{
		foreach (string path in paths)
		{
			try
			{
				if (Directory.Exists(path))
				{
					foreach (string item in Directory.EnumerateFiles(path, "*.pdf", SearchOption.TopDirectoryOnly).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
					{
						Add(item);
					}
				}
				else if (File.Exists(path))
				{
					Add(path);
				}
			}
			catch
			{
			}
		}
		Refresh();
		void Add(string f)
		{
			if (!_rows.Any((Row r) => string.Equals(r.Path, f, StringComparison.OrdinalIgnoreCase)))
			{
				Row row = new Row
				{
					Path = f
				};
				_rows.Add(row);
				if (!_render)
				{
					Task.Run(() => CtxOps.PagesOf(f)).ContinueWith((Task<int> t) => ((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
					{
						row.Pages = t.Result;
						Refresh();
					}), Array.Empty<object>()), TaskScheduler.Default);
				}
			}
		}
	}

	private void Refresh()
	{
		_beside.Appearance = (_oneFolder ? ControlAppearance.Secondary : ControlAppearance.Primary);
		_one.Appearance = ((!_oneFolder) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		_makeNote.Appearance = (_skipProblems ? ControlAppearance.Secondary : ControlAppearance.Primary);
		_skip.Appearance = ((!_skipProblems) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		Wpf.Ui.Controls.Button makeNote = _makeNote;
		bool isEnabled = (_skip.IsEnabled = _check.IsChecked == true && !_busy);
		makeNote.IsEnabled = isEnabled;
		System.Windows.Controls.TextBox folder = _folder;
		isEnabled = (_pick.IsEnabled = _oneFolder && !_busy);
		folder.IsEnabled = isEnabled;
		UIElement[] array = new UIElement[7] { _preset, _beside, _one, _name, _check, _add, _addDir };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].IsEnabled = !_busy;
		}
		Preset chosen = Chosen;
		string path = ((_rows.Count > 0) ? _rows[0].Path : Path.Combine("C:\\Jobs", "Sharma Traders cards.pdf"));
		string text = PresetRunner.ExpandName(string.IsNullOrWhiteSpace(_name.Text) ? "{name}_{preset}" : _name.Text, Path.GetFileNameWithoutExtension(path), chosen?.Name ?? "preset", (_rows.Count > 0 && _rows[0].Pages > 0) ? _rows[0].Pages : 4, 1);
		_example.Text = (_oneFolder ? (_folder.Text.TrimEnd('\\') + "\\") : "next to the file: ") + text + ".pdf";
		_example.Foreground = Res("TextTertiary");
		_list.Children.Clear();
		if (_rows.Count == 0)
		{
			_list.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No files yet — drop PDFs or a folder here, or use Add files.",
				Foreground = Res("TextTertiary"),
				Margin = new Thickness(14.0, 14.0, 14.0, 14.0)
			});
		}
		foreach (Row row in _rows)
		{
			_list.Children.Add(RowView(row));
		}
		int num = Enumerable.Count(_rows, (Row r) =>
		{
			string state = r.State;
			return (state == "ok" || state == "note") ? true : false;
		});
		int num2 = Enumerable.Count(_rows, (Row r) => r.State == "note");
		int num3 = Enumerable.Count(_rows, (Row r) => r.State == "failed");
		int num4 = Enumerable.Count(_rows, (Row r) => r.State == "skipped");
		if (_busy)
		{
			_summary.Text = $"Working — {num + num3 + num4} of {_rows.Count} done. You can keep using the app.";
		}
		else if (_rows.Any((Row r) => r.State != "wait"))
		{
			_summary.Text = $"{num} done" + ((num2 > 0) ? $" ({num2} with a note)" : "") + ((num4 > 0) ? $" · {num4} skipped" : "") + ((num3 > 0) ? $" · {num3} failed" : "") + ".";
		}
		else
		{
			_summary.Text = ((_rows.Count == 0) ? "" : $"{_rows.Count} file{((_rows.Count == 1) ? "" : "s")} ready.");
		}
		Wpf.Ui.Controls.Button run = _run;
		object content;
		if (_busy)
		{
			content = "Working…";
		}
		else
		{
			content = (_rows.Any((Row r) => r.State != "wait") ? "Run again" : $"Run {_rows.Count} file{((_rows.Count == 1) ? "" : "s")}");
		}
		run.Content = content;
		_run.IsEnabled = !_busy && _rows.Count > 0 && chosen != null;
		Wpf.Ui.Controls.Button stop = _stop;
		int isEnabled2;
		if (_busy)
		{
			CancellationTokenSource cts = _cts;
			isEnabled2 = ((cts != null && !cts.IsCancellationRequested) ? 1 : 0);
		}
		else
		{
			isEnabled2 = 0;
		}
		stop.IsEnabled = (byte)isEnabled2 != 0;
	}

	private UIElement RowView(Row r)
	{
		Grid grid = RowGrid();
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = Path.GetFileName(r.Path),
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = r.Path
		};
		System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
		{
			Text = ((r.Pages > 0) ? r.Pages.ToString() : ((r.Pages == 0) ? "?" : "…")),
			Foreground = Res("TextSecondary"),
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Chip(r.State));
		if (r.Text.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = r.Text,
				FontSize = 12.0,
				Foreground = Res("TextSecondary"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = r.Text
			});
		}
		if (r.State == "work")
		{
			stackPanel.Children.Add(new ProgressBar
			{
				IsIndeterminate = true,
				Width = 80.0,
				Height = 4.0,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
		}
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = new System.Windows.Controls.TextBlock
			{
				Text = "\ue711",
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 10.0
			},
			Appearance = ControlAppearance.Transparent,
			Padding = new Thickness(6.0, 3.0, 6.0, 3.0),
			ToolTip = "Take this file off the list",
			IsEnabled = !_busy
		};
		AutomationProperties.SetName((DependencyObject)(object)button, "Take " + Path.GetFileName(r.Path) + " off the list");
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_rows.Remove(r);
			Refresh();
		};
		AddCells(grid, textBlock, textBlock2, stackPanel, button);
		return new Border
		{
			Child = grid,
			Padding = new Thickness(12.0, 6.0, 10.0, 6.0),
			BorderBrush = Res("HairLine"),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0)
		};
	}

	private static Border Chip(string state)
	{
		var (text, color, color2) = state switch
		{
			"work" => ("Working", Color.FromRgb(byte.MaxValue, 241, 230), Color.FromRgb(194, 65, 12)), 
			"ok" => ("✓ Done", Color.FromRgb(227, 245, 234), Color.FromRgb(22, 121, 74)), 
			"note" => ("Done, with a note", Color.FromRgb(byte.MaxValue, 243, 220), Color.FromRgb(138, 90, 0)), 
			"failed" => ("Failed", Color.FromRgb(253, 232, 234), Color.FromRgb(180, 35, 44)), 
			"skipped" => ("Skipped", Color.FromRgb(239, 239, 243), Color.FromRgb(85, 85, 91)), 
			_ => ("Waiting", Color.FromRgb(239, 239, 243), Color.FromRgb(85, 85, 91)), 
		};
		return new Border
		{
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
			Background = new SolidColorBrush(color),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(color2)
			}
		};
	}

	private void SavePrefs()
	{
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.Batch = new BatchPrefs
			{
				PresetId = (Chosen?.Id ?? ""),
				OneFolder = _oneFolder,
				Folder = _folder.Text.Trim(),
				NamePattern = _name.Text.Trim(),
				Check = (_check.IsChecked == true),
				SkipProblems = _skipProblems
			};
			AppSettingsStore.Save(appSettings);
		}
		catch
		{
		}
	}

	private async Task RunAll()
	{
		Preset p = Chosen;
		if (p == null || _rows.Count == 0 || _busy)
		{
			return;
		}
		if (!PresetRunner.LicenceAllows(App.License, PresetRunner.ModuleIdFor(p)))
		{
			PromptWindow.Info(this, "Batch", "Your licence does not include the " + PresetRunner.ModuleIdFor(p) + " module this preset uses.\nCall Sunder AI Labs to add it.");
			return;
		}
		if (_oneFolder)
		{
			try
			{
				Directory.CreateDirectory(_folder.Text.Trim());
			}
			catch (Exception ex)
			{
				PromptWindow.Info(this, "Batch", "That folder cannot be used:\n" + ex.Message);
				return;
			}
		}
		SavePrefs();
		foreach (Row row in _rows)
		{
			row.State = "wait";
			row.Text = "";
			row.Out = "";
		}
		_busy = true;
		_running = this;
		_cts = new CancellationTokenSource();
		PresetRunner.RunOptions opts = new PresetRunner.RunOptions
		{
			OutDir = (_oneFolder ? _folder.Text.Trim() : null),
			NamePattern = (string.IsNullOrWhiteSpace(_name.Text) ? "{name}_{preset}" : _name.Text.Trim()),
			Source = "batch",
			Check = (_check.IsChecked == true),
			SkipProblems = _skipProblems,
			Cancel = _cts.Token
		};
		Refresh();
		foreach (Row r in _rows.ToList())
		{
			if (!_cts.IsCancellationRequested)
			{
				r.State = "work";
				Refresh();
				PresetRunner.RunResult runResult = await Task.Run(() => PresetRunner.RunWith(p, r.Path, opts));
				if (runResult.Skipped)
				{
					r.State = "skipped";
					r.Text = runResult.Note;
				}
				else if (runResult.Ok)
				{
					r.State = ((runResult.Note.Length > 0) ? "note" : "ok");
					r.Out = runResult.OutPath;
					r.Text = Path.GetFileName(runResult.OutPath) + " · " + runResult.Message + ((runResult.Note.Length > 0) ? (" · " + runResult.Note) : "");
				}
				else if (_cts.IsCancellationRequested && runResult.Message == "Stopped.")
				{
					r.State = "wait";
					r.Text = "Stopped";
				}
				else
				{
					r.State = "failed";
					r.Text = runResult.Message;
				}
				Refresh();
				continue;
			}
			break;
		}
		_busy = false;
		bool isCancellationRequested = _cts.IsCancellationRequested;
		_cts = null;
		WriteNotes();
		Refresh();
		_open.IsEnabled = _rows.Any((Row row) => row.Out.Length > 0);
		int num = Enumerable.Count(_rows, (Row row) =>
		{
			string state = row.State;
			return (state == "ok" || state == "note") ? true : false;
		});
		int num2 = Enumerable.Count(_rows, (Row row) => row.State == "failed");
		if (!IsVisible)
		{
			TrayIcon.Balloon("Batch done", $"{num} file{((num == 1) ? "" : "s")} ready" + ((num2 > 0) ? $", {num2} failed" : "") + (isCancellationRequested ? " (stopped)" : "") + ".");
		}
		_running = null;
		Telemetry.FlushNow(1500);
	}

	private void WriteNotes()
	{
		List<Row> list = _rows.Where((Row r) =>
		{
			string state = r.State;
			return (state == "failed" || state == "skipped") ? true : false;
		}).ToList();
		if (list.Count == 0)
		{
			return;
		}
		try
		{
			string text = (_oneFolder ? _folder.Text.Trim() : (Path.GetDirectoryName(list[0].Path) ?? ""));
			if (Directory.Exists(text))
			{
				File.WriteAllLines(Path.Combine(text, $"Batch notes {DateTime.Now:yyyy-MM-dd HHmm}.txt"), new string[2]
				{
					$"PrintJi batch, {DateTime.Now:d MMM yyyy h:mm tt} — preset “{Chosen?.Name}”.",
					""
				}.Concat(list.Select((Row r) => $"{((r.State == "skipped") ? "Skipped" : "Failed")}: {Path.GetFileName(r.Path)} — {r.Text}")));
			}
		}
		catch
		{
		}
	}

	internal static BatchWindow ForRender()
	{
		BatchWindow batchWindow = new BatchWindow
		{
			_render = true
		};
		batchWindow._oneFolder = true;
		batchWindow._folder.Text = "D:\\Ready";
		batchWindow.AddPaths(Array.Empty<string>());
		string[] array = new string[6] { "Sharma Traders cards.pdf", "Gupta Sweets cards.pdf", "Verma Clinic cards.pdf", "Khanna Jewellers cards.pdf", "old scan.pdf", "Bansal Hardware cards.pdf" };
		int[] array2 = new int[6] { 5, 3, 4, 2, 1, 3 };
		string[] array3 = new string[6] { "ok", "ok", "note", "work", "wait", "wait" };
		string[] array4 = new string[6] { "Sharma Traders cards_Cards 12-up.pdf · 1 sheet(s) ready", "Gupta Sweets cards_Cards 12-up.pdf · 1 sheet(s) ready", "Verma Clinic cards_Cards 12-up.pdf · 1 sheet(s) ready · Page 3 is 94 × 58 mm in a 90 × 54 mm slot", "", "", "" };
		for (int i = 0; i < array.Length; i++)
		{
			batchWindow._rows.Add(new Row
			{
				Path = Path.Combine("C:\\Jobs", array[i]),
				Pages = array2[i],
				State = array3[i],
				Text = array4[i]
			});
		}
		batchWindow.Refresh();
		return batchWindow;
	}
}
