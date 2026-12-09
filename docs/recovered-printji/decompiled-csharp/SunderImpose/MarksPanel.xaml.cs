using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class MarksPanel : UserControl, IComponentConnector
{
	public Func<string?>? PickFile;

	private List<SheetMark> _marks = new List<SheetMark>();

	private SheetMark? _sel;

	private List<SheetMark>? _undo;

	private bool _building;

	private readonly Dictionary<SheetMark, (Border Row, System.Windows.Controls.TextBlock Name, System.Windows.Controls.TextBlock Sub, ToggleSwitch Switch)> _rows = new Dictionary<SheetMark, (Border, System.Windows.Controls.TextBlock, System.Windows.Controls.TextBlock, ToggleSwitch)>();

	private static readonly Brush SelBrush = Frozen(Color.FromRgb(253, 235, 221));

	private static readonly Brush HoverBrush = Frozen(Color.FromArgb(14, 0, 0, 0));

	private static readonly Brush SubBrush = Frozen(Color.FromRgb(110, 110, 115));

	private static readonly (string Label, Color Fill)[] InkSwatches = new (string, Color)[5]
	{
		("Reg", Color.FromRgb(43, 43, 46)),
		("K", Color.FromRgb(26, 26, 26)),
		("C", Color.FromRgb(0, 163, 217)),
		("M", Color.FromRgb(228, 0, 124)),
		("Y", Color.FromRgb(242, 200, 0))
	};

	public event Action? CloseRequested;

	public event Action? Changed;

	public event Action? DefaultRequested;

	public MarksPanel()
	{
		InitializeComponent();
		DoneBtn.Click += (object _, RoutedEventArgs _) =>
		{
			CloseRequested?.Invoke();
		};
		AddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowAddMenu(AddBtn);
		};
		StartBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowStartMenu();
		};
		DefaultBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DefaultRequested?.Invoke();
			Note("Saved — new jobs start with this list.");
		};
		UndoBtn.Click += (object _, RoutedEventArgs _) =>
		{
			UndoReplace();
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
		ScrollViewer[] array = new ScrollViewer[2] { ListScroll, EditScroll };
		foreach (ScrollViewer scrollViewer in array)
		{
			ScrollViewer target = scrollViewer;
			scrollViewer.PreviewMouseWheel += (object _, MouseWheelEventArgs e) =>
			{
				if (!(target.ScrollableHeight <= 0.0))
				{
					target.ScrollToVerticalOffset(target.VerticalOffset - (double)e.Delta * 0.6);
					e.Handled = true;
				}
			};
		}
	}

	public void Load(List<SheetMark> marks, SheetMark? select = null)
	{
		_marks = marks;
		_sel = ((select != null && marks.Contains(select)) ? select : marks.FirstOrDefault());
		_undo = null;
		UndoBtn.Visibility = Visibility.Collapsed;
		BarNote.Text = "";
		RebuildList();
		BuildEditor();
	}

	public void RefreshList()
	{
		RebuildList();
	}

	public void Select(SheetMark m)
	{
		if (_marks.Contains(m))
		{
			_sel = m;
			RebuildList();
			BuildEditor();
		}
	}

	internal void PrepareToOpen(double topDip)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		Rect workArea = SystemParameters.WorkArea;
		double val = workArea.Height - Math.Max(0.0, topDip) - 24.0 - 130.0;
		Body.MaxHeight = Math.Max(300.0, Math.Min(560.0, val));
		Body.MinHeight = Math.Min(Body.MaxHeight, 380.0);
	}

	private void Raise()
	{
		if (!_building)
		{
			RefreshRowTexts();
			Changed?.Invoke();
			if (_undo != null)
			{
				_undo = null;
				UndoBtn.Visibility = Visibility.Collapsed;
			}
		}
	}

	private void Note(string s)
	{
		BarNote.Text = s;
	}

	private static Brush Frozen(Color c)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(c);
		((Freezable)solidColorBrush).Freeze();
		return solidColorBrush;
	}

	internal static Border Tile(string kind, double size = 24.0)
	{
		MarkKinds.Info info = MarkKinds.Of(kind);
		return new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius(size / 4.0),
			Background = Frozen((Color)ColorConverter.ConvertFromString(info.Colour)),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = info.Glyph,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = size * 0.5,
				Foreground = Brushes.White,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
	}

	private void RebuildList()
	{
		ListHost.Children.Clear();
		_rows.Clear();
		if (_marks.Count == 0)
		{
			ListHost.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No marks on this job. “+ Add mark” puts one on, or “Start from” loads a ready set.",
				TextWrapping = TextWrapping.Wrap,
				Foreground = SubBrush,
				FontSize = 12.0,
				Margin = new Thickness(8.0, 10.0, 8.0, 0.0)
			});
			return;
		}
		foreach (SheetMark mark2 in _marks)
		{
			SheetMark mark = mark2;
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontWeight = FontWeights.SemiBold,
				FontSize = 12.5,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.0,
				Foreground = SubBrush,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(9.0, 0.0, 8.0, 0.0)
			};
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(textBlock2);
			ToggleSwitch sw = new ToggleSwitch
			{
				IsChecked = mark.On,
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = "Print this mark (switch off to keep it in the list unused)"
			};
			sw.Checked += (object _, RoutedEventArgs _) =>
			{
				mark.On = true;
				Raise();
			};
			sw.Unchecked += (object _, RoutedEventArgs _) =>
			{
				mark.On = false;
				Raise();
			};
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
			Border element = Tile(mark.Kind);
			grid.Children.Add(element);
			Grid.SetColumn(stackPanel, 1);
			grid.Children.Add(stackPanel);
			Grid.SetColumn(sw, 2);
			grid.Children.Add(sw);
			Border row = new Border
			{
				Child = grid,
				Padding = new Thickness(8.0, 7.0, 6.0, 7.0),
				CornerRadius = new CornerRadius(8.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
				Background = ((mark == _sel) ? SelBrush : Brushes.Transparent),
				Cursor = Cursors.Hand,
				Focusable = true,
				FocusVisualStyle = null
			};
			row.MouseEnter += (object _, MouseEventArgs _) =>
			{
				if (mark != _sel)
				{
					row.Background = HoverBrush;
				}
			};
			row.MouseLeave += (object _, MouseEventArgs _) =>
			{
				if (mark != _sel)
				{
					row.Background = Brushes.Transparent;
				}
			};
			row.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				object originalSource = e.OriginalSource;
				DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null);
				if (val == null || !IsWithin(val, (DependencyObject)(object)sw))
				{
					Select(mark);
				}
			};
			row.KeyDown += (object _, KeyEventArgs e) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0006: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Unknown result type (might be due to invalid IL or missing references)
				//IL_0009: Invalid comparison between Unknown and I4
				//IL_000b: Unknown result type (might be due to invalid IL or missing references)
				//IL_000e: Invalid comparison between Unknown and I4
				//IL_0033: Unknown result type (might be due to invalid IL or missing references)
				//IL_003a: Invalid comparison between Unknown and I4
				//IL_005d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0064: Invalid comparison between Unknown and I4
				//IL_003d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0044: Invalid comparison between Unknown and I4
				Key key = e.Key;
				if (((int)key == 6 || (int)key == 18) ? true : false)
				{
					Select(mark);
					e.Handled = true;
				}
				else if ((int)e.Key == 26 || (int)e.Key == 24)
				{
					int num = _marks.IndexOf(mark) + (((int)e.Key == 26) ? 1 : (-1));
					if (num >= 0 && num < _marks.Count)
					{
						Select(_marks[num]);
						FocusRow(_marks[num]);
					}
					e.Handled = true;
				}
			};
			ListHost.Children.Add(row);
			_rows[mark] = (row, textBlock, textBlock2, sw);
			ApplyRowState(mark);
		}
	}

	private void FocusRow(SheetMark m)
	{
		if (_rows.TryGetValue(m, out var r))
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				r.Row.Focus();
			}), (DispatcherPriority)6, Array.Empty<object>());
		}
	}

	private void ApplyRowState(SheetMark m)
	{
		if (_rows.TryGetValue(m, out (Border, System.Windows.Controls.TextBlock, System.Windows.Controls.TextBlock, ToggleSwitch) value))
		{
			value.Item2.Text = (string.IsNullOrWhiteSpace(m.Name) ? MarkKinds.Of(m.Kind).Title : m.Name);
			value.Item3.Text = MarkSet.Summary(m);
			double opacity = (m.On ? 1.0 : 0.5);
			value.Item2.Opacity = opacity;
			value.Item3.Opacity = opacity;
			if (value.Item1.Child is Grid grid && grid.Children.Count > 0)
			{
				grid.Children[0].Opacity = opacity;
			}
			if (value.Item4.IsChecked != m.On)
			{
				value.Item4.IsChecked = m.On;
			}
		}
	}

	private void RefreshRowTexts()
	{
		foreach (SheetMark mark in _marks)
		{
			ApplyRowState(mark);
		}
	}

	private static bool IsWithin(DependencyObject? node, DependencyObject wanted)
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

	internal void ShowAddMenu(FrameworkElement anchor)
	{
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = anchor,
			Placement = PlacementMode.Bottom
		};
		string text = null;
		MarkKinds.Info[] all = MarkKinds.All;
		foreach (MarkKinds.Info info in all)
		{
			if (info.Group != text)
			{
				if (text != null)
				{
					contextMenu.Items.Add(new Separator());
				}
				text = info.Group;
				contextMenu.Items.Add(new System.Windows.Controls.MenuItem
				{
					Header = info.Group.ToUpperInvariant(),
					IsEnabled = false,
					FontSize = 10.5,
					FontWeight = FontWeights.SemiBold
				});
			}
			int num = Enumerable.Count(_marks, (SheetMark m) => m.Kind == info.Id);
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = info.Title,
				Icon = Tile(info.Id, 18.0),
				InputGestureText = ((num > 0) ? $"{num} on job" : "")
			};
			string kind = info.Id;
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				AddMark(kind);
			};
			contextMenu.Items.Add(menuItem);
		}
		contextMenu.IsOpen = true;
	}

	public void AddMark(string kind)
	{
		SheetMark sheetMark = MarkKinds.New(kind);
		int num = Enumerable.Count(_marks, (SheetMark x) => x.Kind == kind);
		if (num > 0)
		{
			sheetMark.Name = sheetMark.Name + " " + (num + 1);
		}
		_marks.Add(sheetMark);
		_sel = sheetMark;
		RebuildList();
		BuildEditor();
		Raise();
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			ListScroll.ScrollToBottom();
		}), (DispatcherPriority)6, Array.Empty<object>());
	}

	private void ShowStartMenu()
	{
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = StartBtn,
			Placement = PlacementMode.Top
		};
		string[] array = new string[4] { "Crop marks, registration, colour bar, slug, angle mark", "Crop marks in K and a small slug line", "Outer crop marks, folding marks, slug", "Remove every mark" };
		for (int i = 0; i < MarkSet.Starters.Length; i++)
		{
			int which = i;
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = new StackPanel
				{
					Children = 
					{
						(UIElement)new System.Windows.Controls.TextBlock
						{
							Text = MarkSet.Starters[i],
							FontWeight = FontWeights.SemiBold
						},
						(UIElement)new System.Windows.Controls.TextBlock
						{
							Text = array[i],
							FontSize = 11.0,
							Foreground = SubBrush
						}
					}
				}
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				Replace(MarkSet.Starter(which), MarkSet.Starters[which]);
			};
			contextMenu.Items.Add(menuItem);
		}
		contextMenu.IsOpen = true;
	}

	private void Replace(List<SheetMark> next, string what)
	{
		List<SheetMark> undo = MarkSet.Clone(_marks);
		_marks.Clear();
		_marks.AddRange(next);
		_sel = _marks.FirstOrDefault();
		RebuildList();
		BuildEditor();
		Raise();
		_undo = undo;
		UndoBtn.Visibility = Visibility.Visible;
		Note((what == "Empty list") ? "All marks removed." : ("Loaded “" + what + "”."));
	}

	private void UndoReplace()
	{
		if (_undo != null)
		{
			List<SheetMark> undo = _undo;
			_marks.Clear();
			_marks.AddRange(undo);
			_sel = _marks.FirstOrDefault();
			RebuildList();
			BuildEditor();
			Raise();
			Note("Back to the list you had.");
		}
	}

	private void BuildEditor()
	{
		_building = true;
		try
		{
			EditorHost.Children.Clear();
			SheetMark sel = _sel;
			if (sel == null)
			{
				EditorHost.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "Pick a mark on the left to change it, or add one.",
					Style = Res("RowLabel"),
					Foreground = SubBrush,
					Margin = new Thickness(4.0, 8.0, 4.0, 0.0)
				});
				return;
			}
			Head(sel);
			switch (sel.Kind)
			{
			case "crop":
				EdCrop(sel);
				break;
			case "gap":
				EdGap(sel);
				break;
			case "trim":
				EdTrim(sel);
				break;
			case "perf":
				EdPerf(sel);
				break;
			case "fold":
				EdFold(sel);
				break;
			case "target":
				EdTarget(sel);
				break;
			case "angle":
				EdAngle(sel);
				break;
			case "bar":
				EdBar(sel);
				break;
			case "text":
				EdText(sel);
				break;
			case "code":
				EdCode(sel);
				break;
			case "pic":
				EdPic(sel);
				break;
			}
			EditScroll.ScrollToTop();
		}
		finally
		{
			_building = false;
		}
	}

	private void Head(SheetMark m)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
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
		grid.Children.Add(Tile(m.Kind, 26.0));
		System.Windows.Controls.TextBox name = new System.Windows.Controls.TextBox
		{
			Text = m.Name,
			Style = Res("FieldBox"),
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(9.0, 0.0, 8.0, 0.0),
			ToolTip = "The mark's name in the list"
		};
		name.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			m.Name = name.Text;
			Raise();
		};
		Grid.SetColumn(name, 1);
		grid.Children.Add(name);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(SmallBtn("\ue74a", "Move up", () =>
		{
			Move(m, -1);
		}));
		stackPanel.Children.Add(SmallBtn("\ue74b", "Move down", () =>
		{
			Move(m, 1);
		}));
		stackPanel.Children.Add(SmallBtn("\ue8c8", "Duplicate", () =>
		{
			Duplicate(m);
		}));
		stackPanel.Children.Add(SmallBtn("\ue74d", "Delete", () =>
		{
			Delete(m);
		}));
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(stackPanel);
		EditorHost.Children.Add(grid);
	}

	private static Wpf.Ui.Controls.Button SmallBtn(string glyph, string tip, Action go)
	{
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Style = Res("RowButton"),
			Padding = new Thickness(8.0, 0.0, 8.0, 0.0),
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			ToolTip = tip,
			Content = new System.Windows.Controls.TextBlock
			{
				Text = glyph,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 12.0
			}
		};
		AutomationName((DependencyObject)(object)button, tip);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			go();
		};
		return button;
	}

	private static void AutomationName(DependencyObject d, string name)
	{
		AutomationProperties.SetName(d, name);
	}

	private void Move(SheetMark m, int dir)
	{
		int num = _marks.IndexOf(m);
		int num2 = num + dir;
		if (num >= 0 && num2 >= 0 && num2 < _marks.Count)
		{
			List<SheetMark> marks = _marks;
			int index = num;
			List<SheetMark> marks2 = _marks;
			int index2 = num2;
			SheetMark value = _marks[num2];
			SheetMark value2 = _marks[num];
			marks[index] = value;
			marks2[index2] = value2;
			RebuildList();
			Raise();
		}
	}

	private void Duplicate(SheetMark m)
	{
		SheetMark sheetMark = m.Clone();
		sheetMark.Name = m.Name + " copy";
		_marks.Insert(_marks.IndexOf(m) + 1, sheetMark);
		_sel = sheetMark;
		RebuildList();
		BuildEditor();
		Raise();
	}

	private void Delete(SheetMark m)
	{
		int num = _marks.IndexOf(m);
		if (num >= 0)
		{
			_marks.RemoveAt(num);
			_sel = ((_marks.Count == 0) ? null : _marks[Math.Min(num, _marks.Count - 1)]);
			RebuildList();
			BuildEditor();
			Raise();
			Note("“" + m.Name + "” removed.");
		}
	}

	private void EdCrop(SheetMark m)
	{
		StackPanel card = Group("Where");
		Row(card, "Marks at", Seg(new string[3] { "Outer", "Inner", "Both" }, m.Where, (int v) =>
		{
			m.Where = v;
		}), "Outer = the block's edge · Inner = every cut between pages");
		Row(card, "Skip empty slots", Switch(m.SkipEmpty, (bool v) =>
		{
			m.SkipEmpty = v;
		}), "A half-full last sheet gets marks only where pages are");
		Row(card, "Outside the block only", Switch(m.OutsideOnly, (bool v) =>
		{
			m.OutsideOnly = v;
		}), "Off = also at each page corner, inside the gaps");
		StackPanel card2 = Group("Size");
		Row(card2, "Length", Num(m.LengthMm, 0.5, 30.0, 0.5, (double v) =>
		{
			m.LengthMm = v;
		}, "mm"));
		Row(card2, "Distance from the cut", Num(m.DistanceMm, 0.0, 20.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"), "Keep it at least your bleed");
		Row(card2, "Line width", Num(m.LineWidthPt, 0.05, 3.0, 0.05, (double v) =>
		{
			m.LineWidthPt = v;
		}, "pt"));
		Printing(m);
	}

	private void EdGap(SheetMark m)
	{
		StackPanel card = Group("Size");
		Row(card, "Arm length", Num(m.LengthMm, 0.3, 10.0, 0.1, (double v) =>
		{
			m.LengthMm = v;
		}, "mm"));
		Row(card, "Distance at the block edge", Num(m.DistanceMm, 0.0, 20.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"));
		Row(card, "Line width", Num(m.LineWidthPt, 0.05, 3.0, 0.05, (double v) =>
		{
			m.LineWidthPt = v;
		}, "pt"));
		Printing(m);
		NoteText("Small crosses in the middle of the space between pages, and a tick where each gap meets the block's edge. Needs Space between; with 0 mm nothing is drawn.");
	}

	private void EdTrim(SheetMark m)
	{
		StackPanel card = Group("Line");
		Row(card, "Line width", Num(m.LineWidthPt, 0.05, 2.0, 0.05, (double v) =>
		{
			m.LineWidthPt = v;
		}, "pt"));
		Row(card, "Dashed", Switch(m.Dashed, (bool v) =>
		{
			m.Dashed = v;
		}));
		Row(card, "Outer edge only", Switch(m.OutsideOnly, (bool v) =>
		{
			m.OutsideOnly = v;
		}), "One line round the whole block instead of every page");
		Printing(m);
		NoteText("A thin line on the page edges. The preview always shows the cut lines; this mark prints them.");
	}

	private void EdPerf(SheetMark m)
	{
		StackPanel card = Group("Lines");
		Row(card, "Run", Seg(new string[2] { "Across", "Down" }, (!m.Across) ? 1 : 0, (int v) =>
		{
			m.Across = v == 0;
		}));
		Row(card, "At (mm from the page edge)", Text(m.Positions, (string v) =>
		{
			m.Positions = v;
		}, 140.0), "Across: from the top · Down: from the left. Several: 50 100");
		Row(card, "Style", Seg(new string[2] { "Solid", "Dashed" }, m.Dashed ? 1 : 0, (int v) =>
		{
			m.Dashed = v == 1;
		}));
		Row(card, "Outside the pages only", Switch(m.OutsideOnly, (bool v) =>
		{
			m.OutsideOnly = v;
		}), "Off = also across the gaps between pages");
		Row(card, "Mirror on backs", Switch(m.MirrorBacks, (bool v) =>
		{
			m.MirrorBacks = v;
		}), "Down lines land behind the fronts' lines");
		StackPanel card2 = Group("Size");
		Row(card2, "Length", Num(m.LengthMm, 0.5, 30.0, 0.5, (double v) =>
		{
			m.LengthMm = v;
		}, "mm"));
		Row(card2, "Distance from the block", Num(m.DistanceMm, 0.0, 20.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"));
		Row(card2, "Line width", Num(m.LineWidthPt, 0.05, 3.0, 0.05, (double v) =>
		{
			m.LineWidthPt = v;
		}, "pt"));
		Printing(m);
	}

	private void EdFold(SheetMark m)
	{
		StackPanel card = Group("Marks");
		Row(card, "Length", Num(m.LengthMm, 0.5, 30.0, 0.5, (double v) =>
		{
			m.LengthMm = v;
		}, "mm"));
		Row(card, "Distance from the block", Num(m.DistanceMm, 0.0, 20.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"));
		Row(card, "Style", Seg(new string[2] { "Solid", "Dashed" }, m.Dashed ? 1 : 0, (int v) =>
		{
			m.Dashed = v == 1;
		}));
		Row(card, "Outside the pages only", Switch(m.OutsideOnly, (bool v) =>
		{
			m.OutsideOnly = v;
		}), "Off = also between booklet rows");
		Row(card, "Line width", Num(m.LineWidthPt, 0.05, 3.0, 0.05, (double v) =>
		{
			m.LineWidthPt = v;
		}, "pt"));
		Printing(m);
		NoteText("At the spine of every booklet spread. Other layouts have no fold, so nothing is drawn there.");
	}

	private void EdTarget(SheetMark m)
	{
		StackPanel card = Group("Target");
		Row(card, "Style", Seg(new string[3] { "Registration", "Bull's-eye", "Star" }, m.Style, (int v) =>
		{
			m.Style = v;
		}));
		Row(card, "Where", Seg(new string[3] { "Edge middles", "Corners", "Both" }, m.Spots, (int v) =>
		{
			m.Spots = v;
		}));
		Row(card, "Size", Num(m.SizeMm, 2.0, 40.0, 0.5, (double v) =>
		{
			m.SizeMm = v;
		}, "mm"));
		Row(card, "Distance (centre from the edge)", Num(m.DistanceMm, 0.0, 60.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"));
		Row(card, "Line width", Num(m.LineWidthPt, 0.05, 3.0, 0.05, (double v) =>
		{
			m.LineWidthPt = v;
		}, "pt"));
		Row(card, "Measured from", Seg(new string[2] { "Sheet edge", "Pages block" }, m.FromBlock ? 1 : 0, (int v) =>
		{
			m.FromBlock = v == 1;
		}));
		Printing(m);
		NoteText("Registration ink prints on every plate, spot plates too. A target that would touch artwork is left out.");
	}

	private void EdAngle(SheetMark m)
	{
		StackPanel card = Group("Mark");
		Row(card, "Corner", Seg(new string[4] { "Top left", "Top right", "Bottom left", "Bottom right" }, m.Spots, (int v) =>
		{
			m.Spots = v;
		}), "The gripper and side-lay corner");
		Row(card, "Size", Num(m.SizeMm, 2.0, 40.0, 0.5, (double v) =>
		{
			m.SizeMm = v;
		}, "mm"));
		Row(card, "Distance from the edges", Num(m.DistanceMm, 0.0, 60.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"));
		Row(card, "Follow the flip on backs", Switch(m.MirrorBacks, (bool v) =>
		{
			m.MirrorBacks = v;
		}), "Work and turn moves it left–right, tumble top–bottom");
		Printing(m);
		NoteText("A solid triangle in the corner that feeds first. If the paper drifts on the press, its edge shows it.");
	}

	private void EdBar(SheetMark m)
	{
		StackPanel card = Group("Patches");
		Row(card, "Inks", Seg(new string[3] { "CMYK", "File's inks", "CMYK + spot" }, m.BarInks, (int v) =>
		{
			m.BarInks = v;
		}), "Spot inks are read from the open PDF");
		Row(card, "Tints", Seg(new string[3] { "100%", "100 + 50%", "+ overprints" }, m.Tints, (int v) =>
		{
			m.Tints = v;
		}));
		Row(card, "Patch width", Num(m.PatchWmm, 1.0, 30.0, 0.5, (double v) =>
		{
			m.PatchWmm = v;
		}, "mm"));
		Row(card, "Patch height", Num(m.PatchHmm, 1.0, 30.0, 0.5, (double v) =>
		{
			m.PatchHmm = v;
		}, "mm"));
		StackPanel card2 = Group("Place");
		Row(card2, "Edge", Seg(new string[4] { "Bottom", "Top", "Left", "Right" }, m.Edge, (int v) =>
		{
			m.Edge = v;
		}));
		Row(card2, "Along the edge", Seg(new string[3] { "Start", "Centre", "End" }, m.Along, (int v) =>
		{
			m.Along = v;
		}));
		Row(card2, "Repeat along the whole edge", Switch(m.Tiled, (bool v) =>
		{
			m.Tiled = v;
		}));
		Row(card2, "Distance from the edge", Num(m.DistanceMm, 0.0, 60.0, 0.5, (double v) =>
		{
			m.DistanceMm = v;
		}, "mm"));
		Row(card2, "Measured from", Seg(new string[2] { "Sheet edge", "Pages block" }, m.FromBlock ? 1 : 0, (int v) =>
		{
			m.FromBlock = v == 1;
		}));
		Row(Group("Printing"), "Print on", Seg(new string[3] { "Both sides", "Fronts", "Backs" }, m.PrintOn, (int v) =>
		{
			m.PrintOn = v;
		}));
		NoteText("Spot patches print in the real spot ink, named beside the bar. If the edge touches artwork, the bar moves to the opposite edge.");
	}

	private void EdText(SheetMark m)
	{
		StackPanel card = Group("Text");
		System.Windows.Controls.TextBox textBox = Text(m.Text, (string v) =>
		{
			m.Text = v;
		}, double.NaN, multi: true);
		Wide(card, textBox, Vars(textBox));
		StackPanel card2 = Group("Look");
		Row(card2, "Font size", Num(m.FontPt, 3.0, 72.0, 0.5, (double v) =>
		{
			m.FontPt = v;
		}, "pt"));
		Row(card2, "Bold", Switch(m.Bold, (bool v) =>
		{
			m.Bold = v;
		}));
		Row(card2, "Ink", Inks(m));
		PlaceGroup(m);
		Row(Group("Printing"), "Print on", Seg(new string[3] { "Both sides", "Fronts", "Backs" }, m.PrintOn, (int v) =>
		{
			m.PrintOn = v;
		}));
	}

	private void EdCode(SheetMark m)
	{
		StackPanel card = Group("Code");
		Row(card, "Type", Seg(new string[4] { "QR", "Data Matrix", "Code 128", "Code 39" }, m.CodeType, (int v) =>
		{
			m.CodeType = v;
		}));
		System.Windows.Controls.TextBox textBox = Text(m.Text, (string v) =>
		{
			m.Text = v;
		}, double.NaN, multi: true);
		Wide(card, textBox, Vars(textBox), "Contents");
		Row(card, "Size", Num(m.SizeMm, 5.0, 120.0, 0.5, (double v) =>
		{
			m.SizeMm = v;
		}, "mm"), "QR / Data Matrix: the square · barcodes: the width");
		PlaceGroup(m);
		Printing(m);
		NoteText("Drawn as vectors, sharp at any size. Scan it at the cutter or the binder to know the job and the sheet.");
	}

	private void EdPic(SheetMark m)
	{
		StackPanel card = Group("File");
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = (string.IsNullOrWhiteSpace(m.File) ? "No file chosen" : Path.GetFileName(m.File)),
			Style = Res("RowSub"),
			MaxWidth = 170.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			ToolTip = m.File
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Choose file…",
			Style = Res("RowButton")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			string text = PickFile?.Invoke();
			if (!string.IsNullOrEmpty(text))
			{
				m.File = text;
				if (m.Name == MarkKinds.Of("pic").Title)
				{
					m.Name = Path.GetFileNameWithoutExtension(text);
				}
				BuildEditor();
				Raise();
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(button);
		Row(card, "Picture or PDF", stackPanel, "PNG, JPG or the first page of a PDF");
		Row(card, "Width", Num(m.SizeMm, 2.0, 300.0, 1.0, (double v) =>
		{
			m.SizeMm = v;
		}, "mm"), "The height follows the picture");
		Row(card, "Under the pages", Switch(m.UnderPages, (bool v) =>
		{
			m.UnderPages = v;
		}), "Behind the artwork (a background or watermark)");
		PlaceGroup(m);
		Row(Group("Printing"), "Print on", Seg(new string[3] { "Both sides", "Fronts", "Backs" }, m.PrintOn, (int v) =>
		{
			m.PrintOn = v;
		}));
		NoteText("For an “Approved” stamp, the shop's logo or a press's own target.");
	}

	private void PlaceGroup(SheetMark m)
	{
		StackPanel card = Group("Place");
		Row(card, "Position", PosGrid(m), MarkSet.PosName(m.Pos));
		Row(card, "Turn", Seg(new string[4] { "0°", "90°", "180°", "270°" }, (m.Turn % 4 + 4) % 4, (int v) =>
		{
			m.Turn = v;
		}));
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(Num(m.OffXmm, -500.0, 500.0, 0.5, (double v) =>
		{
			m.OffXmm = v;
		}, "mm", 96.0, "Nudge right (+) or left (−)"));
		stackPanel.Children.Add(new Border
		{
			Width = 6.0
		});
		stackPanel.Children.Add(Num(m.OffYmm, -500.0, 500.0, 0.5, (double v) =>
		{
			m.OffYmm = v;
		}, "mm", 96.0, "Nudge down (+) or up (−)"));
		Row(card, "Nudge X / Y", stackPanel);
		Row(card, "Measured from", Seg(new string[2] { "Sheet edge", "Pages block" }, m.FromBlock ? 1 : 0, (int v) =>
		{
			m.FromBlock = v == 1;
		}), m.FromBlock ? "Next to the pages, wherever they sit" : "5 mm in from the paper's edge");
	}

	private void Printing(SheetMark m)
	{
		StackPanel card = Group("Printing");
		Row(card, "Ink", Inks(m));
		Row(card, "Print on", Seg(new string[3] { "Both sides", "Fronts", "Backs" }, m.PrintOn, (int v) =>
		{
			m.PrintOn = v;
		}));
	}

	private StackPanel Group(string title)
	{
		EditorHost.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			Style = Res("GroupTitle"),
			Margin = new Thickness(13.0, 14.0, 4.0, 6.0)
		});
		StackPanel stackPanel = new StackPanel();
		EditorHost.Children.Add(new Border
		{
			Style = Res("GroupCard"),
			Child = stackPanel
		});
		return stackPanel;
	}

	private void NoteText(string text)
	{
		EditorHost.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			Style = Res("GroupNote")
		});
	}

	private static void Row(StackPanel card, string label, UIElement control, string? sub = null)
	{
		if (card.Children.Count > 0)
		{
			card.Children.Add(new Border
			{
				Style = Res("RowLine")
			});
		}
		Grid grid = new Grid
		{
			Style = Res("SettingRow")
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 8.0, 12.0, 8.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = label,
			Style = Res("RowLabel")
		});
		if (sub != null)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = sub,
				Style = Res("RowSub")
			});
		}
		grid.Children.Add(stackPanel);
		if (control is FrameworkElement frameworkElement)
		{
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
			AutomationName((DependencyObject)(object)frameworkElement, label);
		}
		Grid.SetColumn(control, 1);
		grid.Children.Add(control);
		ToggleSwitch ts = control as ToggleSwitch;
		if (ts != null)
		{
			grid.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				object originalSource = e.OriginalSource;
				DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null);
				if (val == null || !IsWithin(val, (DependencyObject)(object)ts))
				{
					ts.IsChecked = ts.IsChecked != true;
				}
			};
		}
		card.Children.Add(grid);
	}

	private static void Wide(StackPanel card, UIElement control, UIElement? under = null, string? label = null)
	{
		if (card.Children.Count > 0)
		{
			card.Children.Add(new Border
			{
				Style = Res("RowLine")
			});
		}
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(14.0, 10.0, 12.0, 10.0)
		};
		if (label != null)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = label,
				Style = Res("RowLabel"),
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			});
		}
		stackPanel.Children.Add(control);
		if (under != null)
		{
			stackPanel.Children.Add(under);
		}
		card.Children.Add(stackPanel);
	}

	private NumericBox Num(double value, double min, double max, double step, Action<double> set, string unit, double width = 120.0, string? tip = null)
	{
		NumericBox nb = new NumericBox
		{
			Minimum = min,
			Maximum = max,
			SmallChange = step,
			Value = Math.Clamp(value, min, max),
			Width = width
		};
		NumericBox numericBox = nb;
		string text = tip;
		if (text == null)
		{
			string text2;
			if (unit == "mm")
			{
				text2 = "Millimetres";
			}
			else
			{
				text2 = ((!(unit == "pt")) ? null : "Points (1 pt = 0.35 mm)");
			}
			text = text2;
		}
		numericBox.ToolTip = text;
		nb.ValueChanged += (object? _, EventArgs _) =>
		{
			double? value2 = nb.Value;
			if (value2.HasValue)
			{
				double valueOrDefault = value2.GetValueOrDefault();
				set(Math.Clamp(valueOrDefault, min, max));
				Raise();
			}
		};
		return nb;
	}

	private ToggleSwitch Switch(bool value, Action<bool> set)
	{
		ToggleSwitch toggleSwitch = new ToggleSwitch();
		toggleSwitch.IsChecked = value;
		toggleSwitch.Checked += (object _, RoutedEventArgs _) =>
		{
			set(obj: true);
			Raise();
		};
		toggleSwitch.Unchecked += (object _, RoutedEventArgs _) =>
		{
			set(obj: false);
			Raise();
		};
		return toggleSwitch;
	}

	private System.Windows.Controls.TextBox Text(string value, Action<string> set, double width, bool multi = false)
	{
		System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
		{
			Text = (value ?? ""),
			Style = Res("FieldBox")
		};
		if (!double.IsNaN(width))
		{
			tb.Width = width;
		}
		if (multi)
		{
			tb.TextWrapping = TextWrapping.Wrap;
			tb.MinHeight = 52.0;
			tb.VerticalContentAlignment = VerticalAlignment.Top;
		}
		tb.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			set(tb.Text);
			Raise();
		};
		return tb;
	}

	private static WrapPanel Vars(System.Windows.Controls.TextBox target)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 7.0, 0.0, 0.0)
		};
		string[] variableNames = SheetMarks.VariableNames;
		foreach (string v in variableNames)
		{
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = v,
				Style = Res("RowButton"),
				Height = 22.0,
				Padding = new Thickness(7.0, 0.0, 7.0, 0.0),
				FontSize = 11.0,
				Margin = new Thickness(0.0, 0.0, 4.0, 4.0),
				FontFamily = new FontFamily("Cascadia Mono, Consolas"),
				Focusable = false,
				ToolTip = VarTip(v)
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				int num = Math.Clamp(target.CaretIndex, 0, target.Text.Length);
				target.Text = target.Text.Insert(num, v);
				target.CaretIndex = num + v.Length;
				target.Focus();
			};
			wrapPanel.Children.Add(button);
		}
		return wrapPanel;
	}

	private static string VarTip(string v)
	{
		return v switch
		{
			"{filename}" => "The PDF's file name", 
			"{sheet}" => "This sheet's number", 
			"{sheets}" => "How many sheets", 
			"{side}" => "Front or Back", 
			"{date}" => "Today, dd-mm-yyyy", 
			"{time}" => "Now, hh:mm", 
			"{pages}" => "Pages in the PDF", 
			"{pagelist}" => "The page numbers on this sheet", 
			"{pagesize}" => "The page size in mm", 
			"{sheetsize}" => "The sheet size in mm", 
			"{copies}" => "Copies of each page", 
			"{rows}" => "Rows", 
			"{columns}" => "Columns", 
			"{layout}" => "N-up, Cut stack, Booklet …", 
			"{inks}" => "CMYK and the file's spot inks", 
			_ => v, 
		};
	}

	private Border Seg(string[] options, int selected, Action<int> set)
	{
		Border border = new Border
		{
			Style = Res("SegmentBox")
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		List<Wpf.Ui.Controls.Button> buttons = new List<Wpf.Ui.Controls.Button>();
		for (int i = 0; i < options.Length; i++)
		{
			int idx = i;
			Wpf.Ui.Controls.Button b = new Wpf.Ui.Controls.Button
			{
				Content = options[i],
				Style = Res("Segment"),
				Padding = new Thickness(9.0, 4.0, 9.0, 4.0),
				FontSize = 12.0,
				Appearance = ((i != selected) ? ControlAppearance.Secondary : ControlAppearance.Primary),
				Margin = new Thickness((i != 0) ? 1 : 0, 0.0, (i != options.Length - 1) ? 1 : 0, 0.0)
			};
			b.Click += (object _, RoutedEventArgs _) =>
			{
				foreach (Wpf.Ui.Controls.Button item in buttons)
				{
					item.Appearance = ControlAppearance.Secondary;
				}
				b.Appearance = ControlAppearance.Primary;
				set(idx);
				Raise();
			};
			buttons.Add(b);
			stackPanel.Children.Add(b);
		}
		border.Child = stackPanel;
		return border;
	}

	private Border Inks(SheetMark m)
	{
		Border border = new Border
		{
			Style = Res("SegmentBox")
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		List<Wpf.Ui.Controls.Button> buttons = new List<Wpf.Ui.Controls.Button>();
		for (int i = 0; i < InkSwatches.Length; i++)
		{
			int idx = i;
			Border border2 = new Border
			{
				Width = 9.0,
				Height = 9.0,
				CornerRadius = new CornerRadius(4.5),
				Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
				Background = Frozen(InkSwatches[i].Fill)
			};
			if (i == 0)
			{
				border2.Background = new LinearGradientBrush(new GradientStopCollection
				{
					new GradientStop(Color.FromRgb(0, 163, 217), 0.0),
					new GradientStop(Color.FromRgb(228, 0, 124), 0.4),
					new GradientStop(Color.FromRgb(242, 200, 0), 0.7),
					new GradientStop(Color.FromRgb(26, 26, 26), 1.0)
				}, 0.0);
			}
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel2.Children.Add(border2);
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = InkSwatches[i].Label,
				VerticalAlignment = VerticalAlignment.Center
			});
			Wpf.Ui.Controls.Button b = new Wpf.Ui.Controls.Button
			{
				Content = stackPanel2,
				Style = Res("Segment"),
				Padding = new Thickness(7.0, 4.0, 8.0, 4.0),
				FontSize = 12.0,
				Appearance = ((i != m.Ink) ? ControlAppearance.Secondary : ControlAppearance.Primary),
				ToolTip = MarkSet.InkLong[i],
				Margin = new Thickness((i != 0) ? 1 : 0, 0.0, 1.0, 0.0)
			};
			AutomationName((DependencyObject)(object)b, MarkSet.InkLong[i]);
			b.Click += (object _, RoutedEventArgs _) =>
			{
				foreach (Wpf.Ui.Controls.Button item in buttons)
				{
					item.Appearance = ControlAppearance.Secondary;
				}
				b.Appearance = ControlAppearance.Primary;
				m.Ink = idx;
				Raise();
			};
			buttons.Add(b);
			stackPanel.Children.Add(b);
		}
		border.Child = stackPanel;
		return border;
	}

	private UIElement PosGrid(SheetMark m)
	{
		UniformGrid grid = new UniformGrid
		{
			Rows = 3,
			Columns = 3,
			Width = 78.0,
			Height = 54.0
		};
		List<Border> cells = new List<Border>();
		Brush on = Frozen(Color.FromRgb(242, 107, 29));
		Brush off = Frozen(Color.FromRgb(226, 226, 232));
		for (int i = 0; i < 9; i++)
		{
			int idx = i;
			Border cell = new Border
			{
				Margin = new Thickness(2.0),
				CornerRadius = new CornerRadius(3.0),
				Cursor = Cursors.Hand,
				Background = ((i == m.Pos) ? on : off),
				ToolTip = MarkSet.PosName(i),
				Focusable = true,
				FocusVisualStyle = null
			};
			cell.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				Pick();
			};
			cell.KeyDown += (object _, KeyEventArgs e) =>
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
			cells.Add(cell);
			grid.Children.Add(cell);
			void Pick()
			{
				foreach (Border item in cells)
				{
					item.Background = off;
				}
				cell.Background = on;
				m.Pos = idx;
				Raise();
				if (VisualTreeHelper.GetParent((DependencyObject)(object)grid) is Grid grid2 && grid2.Children.Count > 0 && grid2.Children[0] is StackPanel stackPanel && stackPanel.Children.Count > 1 && stackPanel.Children[1] is System.Windows.Controls.TextBlock textBlock)
				{
					textBlock.Text = MarkSet.PosName(idx);
				}
			}
		}
		return grid;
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
