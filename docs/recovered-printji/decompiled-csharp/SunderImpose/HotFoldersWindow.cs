using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class HotFoldersWindow : FluentWindow
{
	private readonly List<HotFolder> _list;

	private readonly List<Preset> _presets;

	private HotFolder? _sel;

	private bool _loading;

	private bool _render;

	private readonly StackPanel _rows = new StackPanel();

	private readonly Border _editCard = new Border();

	private readonly StackPanel _edit = new StackPanel();

	private readonly StackPanel _log = new StackPanel();

	private readonly System.Windows.Controls.TextBox _in = new System.Windows.Controls.TextBox();

	private readonly System.Windows.Controls.TextBox _out = new System.Windows.Controls.TextBox();

	private readonly System.Windows.Controls.TextBox _mask = new System.Windows.Controls.TextBox();

	private readonly System.Windows.Controls.TextBox _pattern = new System.Windows.Controls.TextBox();

	private readonly ComboBox _preset = new ComboBox
	{
		HorizontalAlignment = HorizontalAlignment.Stretch
	};

	private readonly Wpf.Ui.Controls.Button _keep = new Wpf.Ui.Controls.Button
	{
		Content = "Stays"
	};

	private readonly Wpf.Ui.Controls.Button _done = new Wpf.Ui.Controls.Button
	{
		Content = "Moves to Done"
	};

	private readonly Wpf.Ui.Controls.Button _del = new Wpf.Ui.Controls.Button
	{
		Content = "Is deleted"
	};

	private readonly NumericBox _wait = new NumericBox
	{
		Minimum = 1.0,
		Maximum = 600.0,
		SmallChange = 1.0,
		IsInteger = true,
		Width = 110.0
	};

	private readonly CheckBox _sideWins = new CheckBox
	{
		Content = new System.Windows.Controls.TextBlock
		{
			Text = "A preset file next to the PDF (same name, .sunderpreset) wins over the folder's preset",
			TextWrapping = TextWrapping.Wrap
		}
	};

	private readonly CheckBox _failed = new CheckBox
	{
		Content = new System.Windows.Controls.TextBlock
		{
			Text = "A file that fails goes to Failed, with a note saying why",
			TextWrapping = TextWrapping.Wrap
		}
	};

	private readonly Wpf.Ui.Controls.Button _try = new Wpf.Ui.Controls.Button
	{
		Content = "Try it: copy a sample card in",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _addBtn = new Wpf.Ui.Controls.Button
	{
		Content = "+  Add a folder",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _removeBtn = new Wpf.Ui.Controls.Button
	{
		Content = "Remove this folder",
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Appearance = ControlAppearance.Secondary
	};

	private readonly Wpf.Ui.Controls.Button _doneBtn = new Wpf.Ui.Controls.Button
	{
		Content = "Done",
		MinWidth = 100.0,
		Appearance = ControlAppearance.Primary
	};

	private List<HotLogEntry>? _renderLog;

	private Brush Res(string key)
	{
		return (Brush)(TryFindResource(key) ?? Brushes.Gray);
	}

	public HotFoldersWindow()
	{
		Title = "Hot folders";
		Width = 900.0;
		Height = 760.0;
		MinWidth = 720.0;
		MinHeight = 560.0;
		ExtendsContentIntoTitleBar = true;
		WindowBackdropType = WindowBackdropType.Mica;
		Background = Brushes.Transparent;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		_list = (AppSettingsStore.Load().HotFolders ?? new List<HotFolder>()).Select((HotFolder f) => f.Clone()).ToList();
		_presets = PresetStore.MergeFactory();
		foreach (Preset preset in _presets)
		{
			_preset.Items.Add(new ComboBoxItem
			{
				Content = preset.Name + (preset.IsBorder ? "  (Border Fit)" : ""),
				Tag = preset.Id
			});
		}
		System.Windows.Controls.TextBox[] array = new System.Windows.Controls.TextBox[4] { _in, _out, _mask, _pattern };
		foreach (System.Windows.Controls.TextBox obj in array)
		{
			obj.Style = (Style)FindResource("FieldBox");
			obj.FontFamily = new FontFamily("Cascadia Mono, Consolas");
			obj.FontSize = 12.5;
		}
		AutomationProperties.SetName((DependencyObject)(object)_in, "Watch this folder");
		AutomationProperties.SetName((DependencyObject)(object)_out, "Save the imposed files in");
		AutomationProperties.SetName((DependencyObject)(object)_mask, "Files");
		AutomationProperties.SetName((DependencyObject)(object)_pattern, "File name");
		AutomationProperties.SetName((DependencyObject)(object)_preset, "Preset");
		AutomationProperties.SetName((DependencyObject)(object)_wait, "Seconds to wait");
		_sel = _list.FirstOrDefault();
		Content = Build();
		Wire();
		RefreshAll();
		HotFolders.Changed += OnLogChanged;
		Closed += (object? _, EventArgs _) =>
		{
			HotFolders.Changed -= OnLogChanged;
		};
	}

	private void OnLogChanged()
	{
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			RefreshRows();
			RefreshLog();
		}), Array.Empty<object>());
	}

	private UIElement Build()
	{
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			},
			Children = { (UIElement)new TitleBar
			{
				Title = "Hot folders"
			} }
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(26.0, 6.0, 26.0, 16.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Hot folders",
			FontSize = 21.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Res("TextPrimary")
		});
		stackPanel2.Children.Add(new HelpDot
		{
			Topic = "hotfolders",
			Margin = new Thickness(10.0, 4.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Every PDF copied into a watched folder is imposed with that folder's preset, all by itself — also when this window is closed and PrintJi sits in the tray. A file still being copied is never touched.",
			Foreground = Res("TextSecondary"),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 12.0)
		});
		stackPanel.Children.Add(_rows);
		_editCard.CornerRadius = new CornerRadius(12.0);
		_editCard.BorderThickness = new Thickness(1.0);
		_editCard.BorderBrush = new SolidColorBrush(Color.FromRgb(246, 210, 184));
		_editCard.Background = new SolidColorBrush(Color.FromRgb(247, 250, byte.MaxValue));
		_editCard.Padding = new Thickness(14.0, 12.0, 14.0, 14.0);
		_editCard.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_editCard.Child = _edit;
		stackPanel.Children.Add(_editCard);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 18.0, 0.0, 6.0)
		};
		DockPanel.SetDock(_try, Dock.Right);
		dockPanel.Children.Add(_try);
		dockPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Today",
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		stackPanel.Children.Add(new Border
		{
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			BorderBrush = Res("HairLine"),
			Background = Brushes.White,
			Child = _log
		});
		ScrollViewer element = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false
		};
		Grid.SetRow(element, 1);
		grid.Children.Add(element);
		Border border = new Border
		{
			Style = (Style)FindResource("DlgBar"),
			Padding = new Thickness(26.0, 10.0, 26.0, 10.0)
		};
		DockPanel dockPanel2 = new DockPanel();
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel3.Children.Add(_addBtn);
		stackPanel3.Children.Add(_removeBtn);
		stackPanel3.Children.Add(_doneBtn);
		DockPanel.SetDock(stackPanel3, Dock.Right);
		dockPanel2.Children.Add(stackPanel3);
		dockPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Folders on the NAS work too, as long as this PC can open them.",
			Foreground = Res("TextTertiary"),
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		});
		border.Child = dockPanel2;
		Grid.SetRow(border, 2);
		grid.Children.Add(border);
		return grid;
	}

	private void Wire()
	{
		_in.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.Folder = _in.Text.Trim();
				RefreshRows();
			}
		};
		_out.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.OutFolder = _out.Text.Trim();
			}
		};
		_mask.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.Mask = _mask.Text.Trim();
			}
		};
		_pattern.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.NamePattern = _pattern.Text.Trim();
			}
		};
		_preset.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_loading && _sel != null && _preset.SelectedIndex >= 0 && _preset.SelectedIndex < _presets.Count)
			{
				_sel.PresetId = _presets[_preset.SelectedIndex].Id;
				RefreshRows();
			}
		};
		_keep.Click += (object _, RoutedEventArgs _) =>
		{
			SetAfter(0);
		};
		_done.Click += (object _, RoutedEventArgs _) =>
		{
			SetAfter(1);
		};
		_del.Click += (object _, RoutedEventArgs _) =>
		{
			SetAfter(2);
		};
		_wait.ValueChanged += (object? _, EventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				double? value = _wait.Value;
				if (value.HasValue)
				{
					double valueOrDefault = value.GetValueOrDefault();
					_sel.WaitSeconds = (int)Math.Round(valueOrDefault);
				}
			}
		};
		_sideWins.Checked += (object _, RoutedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.PresetFileWins = true;
			}
		};
		_sideWins.Unchecked += (object _, RoutedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.PresetFileWins = false;
			}
		};
		_failed.Checked += (object _, RoutedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.FailedFolder = true;
			}
		};
		_failed.Unchecked += (object _, RoutedEventArgs _) =>
		{
			if (!_loading && _sel != null)
			{
				_sel.FailedFolder = false;
			}
		};
		_addBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				OpenFolderDialog openFolderDialog = new OpenFolderDialog
				{
					Title = "A folder to watch"
				};
				if (openFolderDialog.ShowDialog(this) == true)
				{
					HotFolder hotFolder = new HotFolder
					{
						Folder = openFolderDialog.FolderName,
						PresetId = (_presets.FirstOrDefault((Preset p) => !p.IsBorder)?.Id ?? _presets.FirstOrDefault()?.Id ?? "")
					};
					_list.Add(hotFolder);
					_sel = hotFolder;
					RefreshAll();
				}
			}
		};
		_removeBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_sel != null && (_render || PromptWindow.Ask(this, "Remove this hot folder?", "PrintJi stops watching " + _sel.Folder + ". The folder and its files stay as they are.", "Remove", "Keep")))
			{
				_list.Remove(_sel);
				_sel = _list.FirstOrDefault();
				RefreshAll();
			}
		};
		_try.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				if (_sel != null && Directory.Exists(_sel.Folder))
				{
					Save();
					try
					{
						string text = App.MakeSamplePdf();
						string text2 = System.IO.Path.Combine(_sel.Folder, "PrintJi test card.pdf");
						int num = 2;
						while (File.Exists(text2) && num < 100)
						{
							text2 = System.IO.Path.Combine(_sel.Folder, $"PrintJi test card ({num}).pdf");
							num++;
						}
						File.Copy(text, text2);
						try
						{
							File.Delete(text);
						}
						catch
						{
						}
						_try.Content = "Copied — watch the list below";
						return;
					}
					catch (Exception ex)
					{
						PromptWindow.Info(this, "Hot folders", "The sample could not be copied:\n" + ex.Message);
						return;
					}
				}
				PromptWindow.Info(this, "Hot folders", "Choose a folder that exists first.");
			}
		};
		_doneBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		Closing += (object? _, CancelEventArgs _) =>
		{
			Save();
		};
	}

	private void SetAfter(int v)
	{
		if (_sel != null)
		{
			_sel.After = v;
			RefreshEdit();
		}
	}

	private void Save()
	{
		if (_render)
		{
			return;
		}
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.HotFolders = (from f in _list
				where !string.IsNullOrWhiteSpace(f.Folder)
				select f.Clone()).ToList();
			AppSettingsStore.Save(appSettings);
			HotFolders.ApplySoon(appSettings.HotFolders);
			Telemetry.Log("module", "hotfolders", $"{Enumerable.Count(appSettings.HotFolders, (HotFolder f) => f.On)} on");
		}
		catch
		{
		}
	}

	private void RefreshAll()
	{
		RefreshRows();
		RefreshEdit();
		RefreshLog();
	}

	private void RefreshRows()
	{
		_rows.Children.Clear();
		if (_list.Count == 0)
		{
			_rows.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No folders yet. “+ Add a folder” picks one to watch.",
				Foreground = Res("TextTertiary"),
				Margin = new Thickness(2.0, 4.0, 0.0, 4.0)
			});
			_removeBtn.IsEnabled = false;
			_try.IsEnabled = false;
			return;
		}
		_removeBtn.IsEnabled = _sel != null;
		_try.IsEnabled = _sel != null;
		foreach (HotFolder item in _list)
		{
			_rows.Children.Add(FolderRow(item));
		}
	}

	private UIElement FolderRow(HotFolder f)
	{
		HotFolder folder = f;
		bool num = !string.IsNullOrWhiteSpace(f.Folder) && (_render || QuickPath.DirExists(f.Folder));
		string text = _presets.FirstOrDefault((Preset p) => p.Id == f.PresetId)?.Name ?? "no preset";
		ToggleSwitch sw = new ToggleSwitch
		{
			IsChecked = f.On,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = "Watch this folder"
		};
		AutomationProperties.SetName((DependencyObject)(object)sw, "Watch " + f.Label());
		sw.Checked += (object _, RoutedEventArgs _) =>
		{
			folder.On = true;
			RefreshRows();
		};
		sw.Unchecked += (object _, RoutedEventArgs _) =>
		{
			folder.On = false;
			RefreshRows();
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(12.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		textBlock.Inlines.Add(new Run(f.Label())
		{
			FontWeight = FontWeights.SemiBold
		});
		textBlock.Inlines.Add(new Run("  →  " + text)
		{
			Foreground = Res("TextSecondary")
		});
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = f.Folder,
			FontFamily = new FontFamily("Cascadia Mono, Consolas"),
			FontSize = 11.5,
			Foreground = Res("TextSecondary"),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		string text2;
		if (num)
		{
			text2 = (f.On ? "Watching" : "Paused");
		}
		else
		{
			text2 = "Folder not found";
		}
		Color color;
		if (num)
		{
			color = (f.On ? Color.FromRgb(47, 191, 113) : Color.FromRgb(176, 176, 182));
		}
		else
		{
			color = Color.FromRgb(201, 52, 56);
		}
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel3.Children.Add(new Ellipse
		{
			Width = 8.0,
			Height = 8.0,
			Fill = new SolidColorBrush(color),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text2,
			FontWeight = FontWeights.SemiBold,
			FontSize = 12.0
		});
		stackPanel2.Children.Add(stackPanel3);
		int value = (_render ? 14 : HotFolders.DoneToday(f.Id));
		DateTime? dateTime = (_render ? new DateTime?(DateTime.Now.AddMinutes(-2.0)) : HotFolders.LastAt(f.Id));
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = $"{value} today" + ((!dateTime.HasValue) ? "" : (" · last " + TrayIcon.LastSeen(dateTime.GetValueOrDefault().ToUniversalTime()))),
			FontSize = 11.5,
			Foreground = Res("TextTertiary"),
			HorizontalAlignment = HorizontalAlignment.Right
		});
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(sw);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		bool flag = f == _sel;
		Border border = new Border
		{
			Child = grid,
			Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(flag ? 1.5 : 1.0),
			BorderBrush = (flag ? new SolidColorBrush(Color.FromRgb(242, 107, 29)) : Res("HairLine")),
			Background = Brushes.White,
			Opacity = (f.On ? 1.0 : 0.7),
			Cursor = Cursors.Hand,
			Focusable = true,
			ToolTip = "Show this folder's settings"
		};
		AutomationProperties.SetName((DependencyObject)(object)border, f.Label() + " settings");
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			object originalSource = e.OriginalSource;
			for (DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null); val != null; val = VisualTreeHelper.GetParent(val))
			{
				if ((object)val == sw)
				{
					return;
				}
			}
			Pick();
		};
		border.KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0009: Invalid comparison between Unknown and I4
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_000e: Invalid comparison between Unknown and I4
			Key key = e.Key;
			if (((int)key == 6 || (int)key == 18) ? true : false)
			{
				Pick();
				e.Handled = true;
			}
		};
		return border;
		void Pick()
		{
			_sel = folder;
			RefreshRows();
			RefreshEdit();
		}
	}

	private void RefreshEdit()
	{
		_edit.Children.Clear();
		_editCard.Visibility = ((_sel == null) ? Visibility.Collapsed : Visibility.Visible);
		if (_sel == null)
		{
			return;
		}
		_loading = true;
		try
		{
			HotFolder f = _sel;
			_edit.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = f.Label() + " — settings",
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(18.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			for (int i = 0; i < 3; i++)
			{
				grid.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
			}
			_in.Text = f.Folder;
			_out.Text = ((f.OutFolder.Length > 0) ? f.OutFolder : System.IO.Path.Combine(f.Folder, "Ready"));
			_mask.Text = f.Mask;
			_pattern.Text = f.NamePattern;
			int selectedIndex = _presets.FindIndex((Preset p) => p.Id == f.PresetId);
			_preset.SelectedIndex = selectedIndex;
			_wait.Value = Math.Clamp(f.WaitSeconds, 1, 600);
			_sideWins.IsChecked = f.PresetFileWins;
			_failed.IsChecked = f.FailedFolder;
			Place(grid, 0, 0, Field("Watch this folder", PathBox(_in, "A folder to watch", (string v) =>
			{
				f.Folder = v;
				RefreshRows();
			})));
			Place(grid, 0, 2, Field("Preset", _preset));
			Place(grid, 1, 0, Field("Save the imposed files in", PathBox(_out, "Save the imposed files in", (string v) =>
			{
				f.OutFolder = v;
			})));
			Grid grid2 = new Grid();
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(110.0)
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(12.0)
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid2.Children.Add(Field("Files", _mask));
			FrameworkElement element = Field("File name", _pattern);
			Grid.SetColumn(element, 2);
			grid2.Children.Add(element);
			Place(grid, 1, 2, grid2);
			(Wpf.Ui.Controls.Button, int)[] array = new (Wpf.Ui.Controls.Button, int)[3]
			{
				(_keep, 0),
				(_done, 1),
				(_del, 2)
			};
			for (int num = 0; num < array.Length; num++)
			{
				(Wpf.Ui.Controls.Button, int) tuple = array[num];
				Wpf.Ui.Controls.Button item = tuple.Item1;
				int item2 = tuple.Item2;
				item.Appearance = ((f.After != item2) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			}
			Place(grid, 2, 0, Field("After imposing, the original", Seg(_keep, _done, _del)));
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(_wait);
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "seconds unchanged",
				Foreground = Res("TextSecondary"),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			});
			Place(grid, 2, 2, Field("Start when the file has stayed", stackPanel));
			_edit.Children.Add(grid);
			_sideWins.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
			_failed.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
			Detach(_sideWins);
			Detach(_failed);
			_edit.Children.Add(_sideWins);
			_edit.Children.Add(_failed);
			_edit.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "If a file's name is taken in the output folder, a number is added — an imposed file never replaces another. Each file gets the check before export; what it finds is written in the log.",
				Foreground = Res("TextTertiary"),
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
			});
		}
		finally
		{
			_loading = false;
		}
	}

	private static void Detach(FrameworkElement e)
	{
		if (e.Parent is Panel panel)
		{
			panel.Children.Remove(e);
		}
		else if (e.Parent is Decorator decorator)
		{
			decorator.Child = null;
		}
		else if (e.Parent is ContentControl contentControl)
		{
			contentControl.Content = null;
		}
	}

	private static void Place(Grid g, int row, int col, UIElement e)
	{
		Detach((FrameworkElement)e);
		Grid.SetRow(e, row);
		Grid.SetColumn(e, col);
		g.Children.Add(e);
	}

	private FrameworkElement Field(string label, UIElement control)
	{
		if (control is FrameworkElement e)
		{
			Detach(e);
		}
		return new StackPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)new System.Windows.Controls.TextBlock
				{
					Text = label,
					Foreground = Res("TextSecondary"),
					Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
				},
				control
			}
		};
	}

	private FrameworkElement PathBox(System.Windows.Controls.TextBox box, string title, Action<string> set)
	{
		Detach(box);
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Choose…",
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			Appearance = ControlAppearance.Secondary
		};
		AutomationProperties.SetName((DependencyObject)(object)button, "Choose: " + title);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_render)
			{
				OpenFolderDialog openFolderDialog = new OpenFolderDialog
				{
					Title = title
				};
				if (openFolderDialog.ShowDialog(this) == true)
				{
					box.Text = openFolderDialog.FolderName;
					set(openFolderDialog.FolderName);
				}
			}
		};
		grid.Children.Add(box);
		Grid.SetColumn(button, 1);
		grid.Children.Add(button);
		return grid;
	}

	private Border Seg(params Wpf.Ui.Controls.Button[] bs)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		for (int i = 0; i < bs.Length; i++)
		{
			Detach(bs[i]);
			bs[i].Style = (Style)FindResource("Segment");
			bs[i].Padding = new Thickness(10.0, 4.0, 10.0, 4.0);
			bs[i].FontSize = 12.5;
			bs[i].Margin = new Thickness((i != 0) ? 1 : 0, 0.0, (i != bs.Length - 1) ? 1 : 0, 0.0);
			stackPanel.Children.Add(bs[i]);
		}
		return new Border
		{
			Style = (Style)FindResource("SegmentBox"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = stackPanel
		};
	}

	private void RefreshLog()
	{
		_log.Children.Clear();
		List<HotLogEntry> list = (_renderLog ?? HotFolders.Log(60)).Where((HotLogEntry e) => e.At.Date == DateTime.Today).Take(40).ToList();
		if (list.Count == 0)
		{
			_log.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Nothing yet today.",
				Foreground = Res("TextTertiary"),
				Margin = new Thickness(12.0, 10.0, 12.0, 10.0)
			});
			return;
		}
		foreach (HotLogEntry item4 in list)
		{
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(52.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = item4.At.ToString("HH:mm"),
				Foreground = Res("TextTertiary"),
				VerticalAlignment = VerticalAlignment.Top
			});
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = item4.File + "   ·   " + item4.Folder,
				FontFamily = new FontFamily("Cascadia Mono, Consolas"),
				FontSize = 12.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = item4.Text,
				FontSize = 11.5,
				Foreground = Res("TextSecondary"),
				TextWrapping = TextWrapping.Wrap
			});
			Grid.SetColumn(stackPanel, 1);
			grid.Children.Add(stackPanel);
			(string, Color, Color) tuple = item4.State switch
			{
				"ok" => ("✓ Done", Color.FromRgb(227, 245, 234), Color.FromRgb(22, 121, 74)), 
				"note" => ("Done, look", Color.FromRgb(byte.MaxValue, 243, 220), Color.FromRgb(138, 90, 0)), 
				"waiting" => ("Working", Color.FromRgb(byte.MaxValue, 241, 230), Color.FromRgb(194, 65, 12)), 
				_ => ("Failed", Color.FromRgb(253, 232, 234), Color.FromRgb(180, 35, 44)), 
			};
			string item = tuple.Item1;
			Color item2 = tuple.Item2;
			Color item3 = tuple.Item3;
			Border element = new Border
			{
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
				Background = new SolidColorBrush(item2),
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = item,
					FontSize = 11.5,
					FontWeight = FontWeights.SemiBold,
					Foreground = new SolidColorBrush(item3)
				}
			};
			Grid.SetColumn(element, 2);
			grid.Children.Add(element);
			_log.Children.Add(new Border
			{
				Child = grid,
				Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
				BorderBrush = Res("HairLine"),
				BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0)
			});
		}
	}

	internal static HotFoldersWindow ForRender()
	{
		HotFoldersWindow hotFoldersWindow = new HotFoldersWindow
		{
			_render = true
		};
		string presetId = hotFoldersWindow._presets.FirstOrDefault((Preset p) => !p.IsBorder)?.Id ?? "";
		hotFoldersWindow._list.Clear();
		hotFoldersWindow._list.Add(new HotFolder
		{
			Folder = "D:\\Hot\\Cards 12-up",
			PresetId = presetId,
			On = true,
			After = 1,
			WaitSeconds = 5
		});
		hotFoldersWindow._list.Add(new HotFolder
		{
			Folder = "\\\\NAS\\Jobs\\Booklets",
			PresetId = presetId,
			On = true,
			After = 0
		});
		hotFoldersWindow._list.Add(new HotFolder
		{
			Folder = "D:\\Hot\\Labels",
			PresetId = presetId,
			On = false
		});
		hotFoldersWindow._sel = hotFoldersWindow._list[0];
		DateTime dateTime = DateTime.Today.AddHours(13.0);
		hotFoldersWindow._renderLog = new List<HotLogEntry>
		{
			new HotLogEntry
			{
				At = dateTime.AddMinutes(31.0),
				Folder = "Cards 12-up",
				File = "Gupta Sweets cards.pdf",
				State = "ok",
				Text = "Ready\\Gupta Sweets cards_Cards 12-up.pdf · 1 sheet(s) ready · original moved to Done"
			},
			new HotLogEntry
			{
				At = dateTime.AddMinutes(2.0),
				Folder = "Booklets",
				File = "Diary 2027 inside.pdf",
				State = "note",
				Text = "Ready\\Diary 2027 inside_Booklet A5.pdf · 24 sheet(s) ready · Look: Pages are 2 sizes"
			},
			new HotLogEntry
			{
				At = dateTime.AddMinutes(-13.0),
				Folder = "Cards 12-up",
				File = "scan_0007.pdf",
				State = "failed",
				Text = "The PDF is locked with a password · moved to Failed with a note"
			}
		};
		hotFoldersWindow.RefreshAll();
		return hotFoldersWindow;
	}
}
