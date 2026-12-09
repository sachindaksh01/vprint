using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class ChatWindow : Window, IComponentConnector
{
	private sealed class ConvRow
	{
		public string Id = "";

		public string Name = "";

		public bool Online;

		public bool Remote;

		public DateTime SeenAny;

		public bool E2E;

		public bool KeyChanged;
	}

	private bool _custTab;

	private bool _onCust;

	private string? _cust;

	private bool _custBuilt;

	private int _custShow = 200;

	private readonly Wpf.Ui.Controls.TextBox _custSearch = new Wpf.Ui.Controls.TextBox
	{
		PlaceholderText = "Search name, company, mobile, notes…",
		FontSize = 12.0,
		ClearButtonEnabled = true
	};

	private readonly StackPanel _custList = new StackPanel
	{
		Margin = new Thickness(4.0, 2.0, 4.0, 6.0)
	};

	private readonly System.Windows.Controls.TextBlock _custNote = new System.Windows.Controls.TextBlock
	{
		FontSize = 11.0,
		Foreground = Muted,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(12.0, 0.0, 12.0, 6.0)
	};

	private readonly System.Windows.Controls.TextBlock _cName = new System.Windows.Controls.TextBlock
	{
		FontSize = 13.0,
		FontWeight = FontWeights.SemiBold,
		Foreground = Ink,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly System.Windows.Controls.TextBlock _cSub = new System.Windows.Controls.TextBlock
	{
		FontSize = 10.5,
		Foreground = Muted,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly Border _cAvatar = new Border
	{
		Width = 30.0,
		Height = 30.0,
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly StackPanel _cTimeline = new StackPanel();

	private readonly ScrollViewer _cScroll = new ScrollViewer
	{
		Padding = new Thickness(12.0, 6.0, 12.0, 8.0),
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto
	};

	private readonly System.Windows.Controls.TextBox _cInput = new System.Windows.Controls.TextBox
	{
		AcceptsReturn = false,
		MaxLength = 4000,
		BorderThickness = new Thickness(0.0),
		Background = System.Windows.Media.Brushes.Transparent,
		VerticalContentAlignment = VerticalAlignment.Center,
		Padding = new Thickness(7.0, 4.0, 7.0, 4.0),
		FontSize = 12.5,
		Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 42, 60))
	};

	private readonly StackPanel _cPend = new StackPanel
	{
		Orientation = System.Windows.Controls.Orientation.Horizontal
	};

	private readonly Border _cPendBar = new Border
	{
		Visibility = Visibility.Collapsed,
		Background = System.Windows.Media.Brushes.White,
		BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
		BorderThickness = new Thickness(1.0),
		CornerRadius = new CornerRadius(6.0),
		Padding = new Thickness(6.0),
		Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
	};

	private readonly List<string> _cUploads = new List<string>();

	private readonly List<CnLink> _cLinks = new List<CnLink>();

	private string? _cNoteFor;

	private bool _cNoteQuiet;

	private readonly HashSet<string> _draftMarks = new HashSet<string>();

	private System.Windows.Controls.Button? _cBack;

	private System.Windows.Controls.Button? _cCopy;

	private DispatcherTimer? _cRedraw;

	private static readonly SolidColorBrush OrderBg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 253));

	private static readonly SolidColorBrush OrderLine = new SolidColorBrush(System.Windows.Media.Color.FromRgb(214, 224, 238));

	private static readonly SolidColorBrush StruckInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(154, 58, 58));

	private static readonly SolidColorBrush PillBg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 241, 246));

	internal static readonly SolidColorBrush DraftInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 65, 12));

	private readonly Dictionary<string, Action<ChatMessage, bool>> _doneViews = new Dictionary<string, Action<ChatMessage, bool>>();

	private string _find = "";

	private int _filesFilter;

	private string _peopleQuery = "";

	private static readonly SolidColorBrush DoneGreen = new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 163, 74));

	private static readonly SolidColorBrush DoneTint = new SolidColorBrush(System.Windows.Media.Color.FromRgb(236, 248, 240));

	private static readonly SolidColorBrush DoneRim = new SolidColorBrush(System.Windows.Media.Color.FromRgb(159, 219, 180));

	private int _findHits;

	private readonly List<ConvRow> _rows = new List<ConvRow>();

	private string _conv = "*";

	private bool _compact = true;

	private bool _onConv;

	private bool _filesWanted = true;

	private bool _syncingList;

	private static readonly SolidColorBrush Ink = new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 42, 60));

	private static readonly SolidColorBrush Muted = new SolidColorBrush(System.Windows.Media.Color.FromRgb(107, 120, 144));

	private static readonly SolidColorBrush Accent = new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 65, 12));

	private static readonly SolidColorBrush ToolInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 84, 104));

	private static readonly System.Windows.Media.Brush MineFill = Frozen(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(204, 74, 12), System.Windows.Media.Color.FromRgb(186, 67, 10), 90.0));

	private static readonly SolidColorBrush TheirsFill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 238, 234));

	private static readonly SolidColorBrush OnBlue = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, byte.MaxValue, byte.MaxValue));

	private static readonly SolidColorBrush OnBlueDim = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, 246, 240));

	private static readonly SolidColorBrush OnBlueCard = new SolidColorBrush(System.Windows.Media.Color.FromArgb(36, 0, 0, 0));

	private static readonly SolidColorBrush OnBlueCardRim = new SolidColorBrush(System.Windows.Media.Color.FromArgb(60, byte.MaxValue, byte.MaxValue, byte.MaxValue));

	private bool _tasksTab;

	private readonly HashSet<string> _expanded = new HashSet<string>();

	private readonly Wpf.Ui.Controls.TextBox _search = new Wpf.Ui.Controls.TextBox
	{
		PlaceholderText = "Search tasks…",
		FontSize = 12.0,
		ClearButtonEnabled = true,
		Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
	};

	private readonly System.Windows.Controls.ComboBox _when = new System.Windows.Controls.ComboBox
	{
		FontSize = 11.5,
		SelectedIndex = 0
	};

	private readonly System.Windows.Controls.ComboBox _show = new System.Windows.Controls.ComboBox
	{
		FontSize = 11.5,
		SelectedIndex = 0
	};

	private readonly System.Windows.Controls.ComboBox _sort = new System.Windows.Controls.ComboBox
	{
		FontSize = 11.5,
		SelectedIndex = 0
	};

	private readonly System.Windows.Controls.TextBox _ntTitle = new System.Windows.Controls.TextBox
	{
		FontSize = 12.5,
		Padding = new Thickness(6.0, 4.0, 6.0, 4.0),
		MaxLength = 200
	};

	private readonly System.Windows.Controls.ComboBox _ntWho = new System.Windows.Controls.ComboBox
	{
		FontSize = 12.0
	};

	private readonly System.Windows.Controls.TextBox _ntNote = new System.Windows.Controls.TextBox
	{
		FontSize = 12.0,
		Padding = new Thickness(6.0, 4.0, 6.0, 4.0),
		MaxLength = 1000,
		AcceptsReturn = true,
		TextWrapping = TextWrapping.Wrap,
		MinHeight = 40.0
	};

	private Border? _ntForm;

	private static readonly System.Windows.Media.Color[] AvColors = new System.Windows.Media.Color[8]
	{
		System.Windows.Media.Color.FromRgb(59, 130, 246),
		System.Windows.Media.Color.FromRgb(249, 115, 22),
		System.Windows.Media.Color.FromRgb(139, 92, 246),
		System.Windows.Media.Color.FromRgb(20, 184, 166),
		System.Windows.Media.Color.FromRgb(34, 197, 94),
		System.Windows.Media.Color.FromRgb(236, 72, 153),
		System.Windows.Media.Color.FromRgb(245, 158, 11),
		System.Windows.Media.Color.FromRgb(239, 68, 68)
	};

	private readonly Dictionary<string, (string Text, DateTime At)> _lastByConv = new Dictionary<string, (string, DateTime)>();

	private string _prevFrom = "";

	private DateTime _prevAt;

	private DateTime _prevDay;

	private UIElement? _placeholder;

	private readonly Dictionary<string, System.Windows.Controls.TextBlock> _footByMid = new Dictionary<string, System.Windows.Controls.TextBlock>();

	private static readonly SolidColorBrush ReadTick = new SolidColorBrush(System.Windows.Media.Color.FromRgb(46, 139, 240));

	private readonly Dictionary<string, System.Windows.Controls.TextBlock> _sending = new Dictionary<string, System.Windows.Controls.TextBlock>();

	private static readonly Regex UrlRe = new Regex("(https?://|www\\.)[^\\s<>]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private readonly List<string> _pending = new List<string>();

	private bool _draftQuiet;

	private string _draftFor = "";

	private readonly HashSet<string> _chatDraftMarks = new HashSet<string>();

	private ChatMessage? _replyTo;

	private readonly Dictionary<string, System.Windows.Controls.Panel> _byMid = new Dictionary<string, System.Windows.Controls.Panel>();

	private static CustNotesStore? Notes => CustNotes.Main;

	internal string TestNoteText
	{
		get
		{
			return _cInput.Text;
		}
		set
		{
			_cInput.Text = value;
		}
	}

	internal string TestConv => _conv;

	internal bool TestOnConv => _onConv;

	internal int TestLinesShown => _byMid.Count;

	internal string TestFindCount => FindCount.Text;

	internal string? TestSelectedRow
	{
		get
		{
			if (!((PeerList.SelectedItem as ListBoxItem)?.Tag is ConvRow convRow))
			{
				return null;
			}
			return convRow.Id;
		}
	}

	internal bool TestFilesPanelOn => FilesPanel.Visibility == Visibility.Visible;

	private string ChatDraftKey => "chat:" + _conv;

	internal string TestChatText
	{
		get
		{
			return InputBox.Text;
		}
		set
		{
			InputBox.Text = value;
		}
	}

	private void InitCustomers()
	{
		TabCustBtn.Visibility = ((Notes == null) ? Visibility.Collapsed : Visibility.Visible);
		TabCustBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowCustomers();
		};
		CustNotesStore store = Notes;
		if (store == null)
		{
			return;
		}
		Action<string?> changed = (string? cid) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnCustChanged(cid);
			}), Array.Empty<object>());
		};
		Action<string> file = (string _) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(RedrawCustomerSoon), Array.Empty<object>());
		};
		store.Changed += changed;
		store.FileReady += file;
		Action<string> draft = (string key) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnDraftChanged(key);
			}), Array.Empty<object>());
		};
		Drafts.Changed += draft;
		Closed += (object? _, EventArgs _) =>
		{
			store.Changed -= changed;
			store.FileReady -= file;
			Drafts.Changed -= draft;
			store.Fast = false;
		};
		Activated += (object? _, EventArgs _) =>
		{
			store.Fast = _custTab;
			if (_custTab && _cust != null && (!_compact || _onCust))
			{
				store.MarkSeen(_cust);
			}
		};
		Deactivated += (object? _, EventArgs _) =>
		{
			store.Fast = false;
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			UpdateCustBadge();
		};
	}

	private void UpdateCustBadge()
	{
		int num = Notes?.NewTotal ?? 0;
		CustBadge.Visibility = ((num <= 0) ? Visibility.Collapsed : Visibility.Visible);
		CustBadgeText.Text = ((num > 99) ? "99+" : num.ToString());
	}

	private void OnCustChanged(string? cid)
	{
		UpdateCustBadge();
		if (_custTab)
		{
			RenderCustomerList();
			if (_cust != null && (cid == null || cid == _cust))
			{
				RedrawCustomerSoon();
			}
		}
	}

	private void RedrawCustomerSoon()
	{
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Expected Obj, but got Unknown
		if (!_custTab || _cust == null)
		{
			return;
		}
		if (_cRedraw == null)
		{
			_cRedraw = new DispatcherTimer(TimeSpan.FromMilliseconds(250L), (DispatcherPriority)4, (EventHandler)((object? _, EventArgs _) =>
			{
				_cRedraw.Stop();
				if (_custTab && _cust != null)
				{
					RenderCustomer(keepPlace: true);
				}
			}), ((DispatcherObject)this).Dispatcher);
		}
		_cRedraw.Stop();
		_cRedraw.Start();
	}

	private void ShowCustomers()
	{
		if (Notes != null)
		{
			Telemetry.Log("module", "custnotes");
			BuildCustomerUi();
			_custTab = true;
			_tasksTab = false;
			PeerList.Visibility = Visibility.Collapsed;
			TasksHost.Visibility = Visibility.Collapsed;
			CustHost.Visibility = Visibility.Visible;
			TabPeopleText.Foreground = ToolInk;
			TabPeopleText.FontWeight = FontWeights.Normal;
			TabTasksText.Foreground = ToolInk;
			TabTasksText.FontWeight = FontWeights.Normal;
			TabCustText.Foreground = Accent;
			TabCustText.FontWeight = FontWeights.SemiBold;
			Notes.Fast = true;
			Notes.Kick(pull: true);
			if (_cust == null && !_compact)
			{
				_cust = Notes.Customers().FirstOrDefault()?.Cid;
			}
			RenderCustomerList();
			if (_cust != null)
			{
				RenderCustomer(keepPlace: false);
			}
			ApplyLayout();
		}
	}

	private void LeaveCustomers()
	{
		_custTab = false;
		_onCust = false;
		CustHost.Visibility = Visibility.Collapsed;
		CustGrid.Visibility = Visibility.Collapsed;
		TabCustText.Foreground = ToolInk;
		TabCustText.FontWeight = FontWeights.Normal;
		if (Notes != null)
		{
			Notes.Fast = false;
		}
		ApplyLayout();
	}

	private void ApplyCustomerLayout()
	{
		if (!_custTab)
		{
			CustGrid.Visibility = Visibility.Collapsed;
			return;
		}
		ConvGrid.Visibility = Visibility.Collapsed;
		FilesPanel.Visibility = Visibility.Collapsed;
		bool hi = HelpText.Hi;
		if (_compact)
		{
			PeopleBorder.Visibility = (_onCust ? Visibility.Collapsed : Visibility.Visible);
			PeopleCol.Width = (_onCust ? new GridLength(0.0) : new GridLength(1.0, GridUnitType.Star));
			CustGrid.Visibility = ((!_onCust) ? Visibility.Collapsed : Visibility.Visible);
			ConvCol.Width = (_onCust ? new GridLength(1.0, GridUnitType.Star) : new GridLength(0.0));
		}
		else
		{
			PeopleBorder.Visibility = Visibility.Visible;
			CustGrid.Visibility = Visibility.Visible;
			ConvCol.Width = new GridLength(1.0, GridUnitType.Star);
		}
		if (_cBack != null)
		{
			_cBack.Visibility = ((!_compact) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (_cCopy != null)
		{
			_cCopy.Visibility = (_compact ? Visibility.Collapsed : Visibility.Visible);
		}
		int num = Notes?.Customers().Count ?? 0;
		System.Windows.Controls.TextBlock footStatus = FootStatus;
		CustNotesStore notes = Notes;
		object text;
		if (notes == null || !notes.NotInPlan)
		{
			notes = Notes;
			if (notes != null && !notes.Online && Notes.Status.Length > 0)
			{
				text = Notes.Status;
			}
			else if (hi)
			{
				text = $"{num} ग\u094dर\u093eहक";
			}
			else
			{
				text = ((num == 1) ? "1 customer" : $"{num} customers");
			}
		}
		else
		{
			text = "Customer Notes is not in this plan";
		}
		footStatus.Text = (string)text;
	}

	private void OpenCustomer(string cid)
	{
		_cust = cid;
		_custShow = 200;
		LoadNoteDraft();
		if (_compact)
		{
			_onCust = true;
		}
		RenderCustomerList();
		RenderCustomer(keepPlace: false);
		ApplyLayout();
		_cInput.Focus();
	}

	private void CustBackToList()
	{
		_onCust = false;
		ApplyLayout();
		RenderCustomerList();
	}

	private void BuildCustomerUi()
	{
		if (_custBuilt)
		{
			return;
		}
		_custBuilt = true;
		CustHost.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		CustHost.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		CustHost.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		Grid grid = new Grid
		{
			Margin = new Thickness(8.0, 8.0, 8.0, 6.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "＋ New",
			Appearance = ControlAppearance.Primary,
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			FontSize = 12.0,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			ToolTip = "Add a customer — name, company, mobile"
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			NewCustomer();
		};
		_custSearch.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			RenderCustomerList();
		};
		Grid.SetColumn(button, 1);
		grid.Children.Add(_custSearch);
		grid.Children.Add(button);
		Grid.SetRow(grid, 0);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(_custNote);
		Grid.SetRow(stackPanel, 1);
		ScrollViewer element = new ScrollViewer
		{
			Content = _custList,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(element, 2);
		CustHost.Children.Add(grid);
		CustHost.Children.Add(stackPanel);
		CustHost.Children.Add(element);
		CustGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		CustGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		CustGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		CustGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Border border = new Border
		{
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
			Padding = new Thickness(6.0, 5.0, 8.0, 5.0)
		};
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_cBack = ToolButton("\ue72b", "Back to the customer list");
		_cBack.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		_cBack.Click += (object _, RoutedEventArgs _) =>
		{
			CustBackToList();
		};
		Grid.SetColumn(_cAvatar, 1);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(_cName);
		stackPanel2.Children.Add(_cSub);
		Grid.SetColumn(stackPanel2, 2);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "＋ Order",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(9.0, 3.0, 9.0, 3.0),
			FontSize = 11.5,
			Margin = new Thickness(0.0, 0.0, 4.0, 0.0),
			ToolTip = "Add an order: name, item, qty, details, digital / offset, its file"
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			if (_cust != null && Notes != null && OrderDialog.Add(this, Notes, _cust))
			{
				ScrollCustomerEnd();
			}
		};
		stackPanel2.ToolTip = "The customer's details are changed by the shop's owner in My Account (printji.in/impose/portal).";
		System.Windows.Controls.Button button3 = (_cCopy = ToolButton("\ue8c8", "Copy the mobile number"));
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			string text = ((_cust == null) ? "" : (Notes?.Find(_cust)?.Mobile ?? ""));
			if (text.Length == 0)
			{
				return;
			}
			try
			{
				System.Windows.Clipboard.SetText(text);
				StatusToast("Mobile copied");
			}
			catch
			{
			}
		};
		stackPanel3.Children.Add(button2);
		stackPanel3.Children.Add(button3);
		Grid.SetColumn(stackPanel3, 3);
		grid2.Children.Add(_cBack);
		grid2.Children.Add(_cAvatar);
		grid2.Children.Add(stackPanel2);
		grid2.Children.Add(stackPanel3);
		border.Child = grid2;
		Grid.SetRow(border, 0);
		_cScroll.Content = _cTimeline;
		Grid.SetRow(_cScroll, 2);
		Border border2 = new Border
		{
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Padding = new Thickness(8.0, 7.0, 8.0, 7.0)
		};
		StackPanel stackPanel4 = new StackPanel();
		_cPendBar.Child = new ScrollViewer
		{
			Content = _cPend,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		stackPanel4.Children.Add(_cPendBar);
		Grid grid3 = new Grid();
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition());
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		System.Windows.Controls.Button button4 = ToolButton("\ue723", "Attach a screenshot, PDF or any file — or link a file on the shop's network");
		button4.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			CustAttach();
		};
		Border element2 = new Border
		{
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 206, 221)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(6.0),
			Child = _cInput
		};
		System.Windows.Controls.Button button5 = ToolButton("\ue724", "Save the note (Enter)");
		((System.Windows.Controls.TextBlock)button5.Content).Foreground = Accent;
		button5.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		button5.Click += (object _, RoutedEventArgs _) =>
		{
			CustSend();
		};
		_cInput.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				CustSend();
				e.Handled = true;
			}
		};
		_cInput.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			SaveNoteDraft();
		};
		_cInput.PreviewKeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0010: Invalid comparison between Unknown and I4
			if ((int)e.Key == 65 && (int)Keyboard.Modifiers == 2 && !System.Windows.Clipboard.ContainsText())
			{
				string text = SaveClipboardImage(TempFiles.Dir);
				if (text != null)
				{
					_cUploads.Add(Drafts.Keep(text));
					PaintCustPending();
					SaveNoteDraft();
					e.Handled = true;
				}
			}
		};
		Grid.SetColumn(element2, 1);
		Grid.SetColumn(button5, 2);
		grid3.Children.Add(button4);
		grid3.Children.Add(element2);
		grid3.Children.Add(button5);
		stackPanel4.Children.Add(grid3);
		border2.Child = stackPanel4;
		Grid.SetRow(border2, 3);
		CustGrid.AllowDrop = true;
		CustGrid.Drop += (object _, System.Windows.DragEventArgs e) =>
		{
			if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files)
			{
				AddCustFiles(files);
				e.Handled = true;
			}
		};
		CustGrid.Children.Add(border);
		CustGrid.Children.Add(_cScroll);
		CustGrid.Children.Add(border2);
	}

	private static System.Windows.Controls.Button ToolButton(string glyph, string tip)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button();
		button.ToolTip = tip;
		button.SetResourceReference(FrameworkElement.StyleProperty, "ToolBtn");
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = glyph
		};
		textBlock.SetResourceReference(FrameworkElement.StyleProperty, "ToolGlyph");
		button.Content = textBlock;
		return button;
	}

	private void NewCustomer()
	{
		if (Notes != null)
		{
			string text = CustomerDialog.AddNew(this, Notes, _custSearch.Text.Trim().Any(char.IsDigit) ? "" : _custSearch.Text.Trim());
			if (text != null)
			{
				_custSearch.Text = "";
				OpenCustomer(text);
			}
		}
	}

	private void RenderCustomerList()
	{
		CustNotesStore notes = Notes;
		if (notes == null || !_custBuilt)
		{
			return;
		}
		_custList.Children.Clear();
		List<(CnCustomer, string)> list = notes.Search(_custSearch.Text);
		System.Windows.Controls.TextBlock custNote = _custNote;
		string text;
		if (notes.NotInPlan)
		{
			text = "Customer Notes is not part of this plan any more — what was written is kept.";
		}
		else if (list.Count == 0 && _custSearch.Text.Trim().Length > 0)
		{
			text = "No customer matches. ＋ New adds one.";
		}
		else
		{
			text = ((notes.Customers().Count == 0) ? "No customers yet. Add the first with ＋ New — every note, order and screenshot about them stays here for good." : "");
		}
		custNote.Text = text;
		_custNote.Visibility = ((_custNote.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		foreach (var (c, hit) in list.Take(400))
		{
			_custList.Children.Add(CustomerRow(c, hit));
		}
	}

	private UIElement CustomerRow(CnCustomer c, string hit)
	{
		bool flag = c.Cid == _cust && (!_compact || _onCust);
		Border row = new Border
		{
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			Cursor = System.Windows.Input.Cursors.Hand,
			Background = (flag ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 227, 210)) : System.Windows.Media.Brushes.Transparent)
		};
		if (!flag)
		{
			row.MouseEnter += (object _, System.Windows.Input.MouseEventArgs _) =>
			{
				row.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, 244, 236));
			};
			row.MouseLeave += (object _, System.Windows.Input.MouseEventArgs _) =>
			{
				row.Background = System.Windows.Media.Brushes.Transparent;
			};
		}
		string cid = c.Cid;
		row.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			OpenCustomer(cid);
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		FrameworkElement frameworkElement = AvatarVisual(30.0, c.Name, null, c.Cid);
		frameworkElement.Margin = new Thickness(0.0, 1.0, 9.0, 0.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Top;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = c.Name,
			FontSize = 12.5,
			FontWeight = ((c.NewCount > 0) ? FontWeights.Bold : FontWeights.SemiBold),
			Foreground = Ink,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		string text = string.Join(" · ", new string[2] { c.Firm, c.Mobile }.Where((string s) => s.Length > 0));
		if (text.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 10.5,
				Foreground = Muted,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
		}
		string text2 = DraftLine(c.Cid);
		if (text2.Length > 0)
		{
			_draftMarks.Add(c.Cid);
		}
		else
		{
			_draftMarks.Remove(c.Cid);
		}
		string text3 = ((hit.Length > 0) ? ("“" + hit + "”") : c.LastLine);
		if (hit.Length == 0 && text2.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			textBlock.Inlines.Add(new Run("Draft: ")
			{
				Foreground = DraftInk,
				FontWeight = FontWeights.SemiBold
			});
			textBlock.Inlines.Add(new Run(text2.Replace('\n', ' '))
			{
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 84, 104))
			});
			stackPanel.Children.Add(textBlock);
		}
		else if (text3.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text3.Replace('\n', ' '),
				FontSize = 11.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				Foreground = ((hit.Length > 0) ? Accent : new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 84, 104)))
			});
		}
		Grid.SetColumn(frameworkElement, 0);
		Grid.SetColumn(stackPanel, 1);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(6.0, 1.0, 0.0, 0.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = ShortWhen(c.LastUtc),
			FontSize = 10.0,
			Foreground = Muted,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right
		});
		if (c.NewCount > 0)
		{
			stackPanel2.Children.Add(new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(232, 80, 30)),
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(5.0, 0.0, 5.0, 0.0),
				MinWidth = 16.0,
				Height = 16.0,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
				Child = new System.Windows.Controls.TextBlock
				{
					Text = ((c.NewCount > 99) ? "99+" : c.NewCount.ToString()),
					FontSize = 10.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = System.Windows.Media.Brushes.White,
					HorizontalAlignment = System.Windows.HorizontalAlignment.Center
				}
			});
		}
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(frameworkElement);
		grid.Children.Add(stackPanel);
		grid.Children.Add(stackPanel2);
		row.Child = grid;
		return row;
	}

	private static string ShortWhen(DateTime utc)
	{
		if (utc == default(DateTime))
		{
			return "";
		}
		DateTime dateTime = utc.ToLocalTime();
		if (dateTime.Date == DateTime.Now.Date)
		{
			return dateTime.ToString("HH:mm");
		}
		if (dateTime.Date == DateTime.Now.Date.AddDays(-1.0))
		{
			if (!HelpText.Hi)
			{
				return "Yesterday";
			}
			return "कल";
		}
		if (dateTime.Year != DateTime.Now.Year)
		{
			return dateTime.ToString("d MMM yy");
		}
		return dateTime.ToString("d MMM");
	}

	private void ScrollCustomerEnd()
	{
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			_cScroll.ScrollToEnd();
		}), (DispatcherPriority)6, Array.Empty<object>());
	}

	private void RenderCustomer(bool keepPlace)
	{
		CustNotesStore notes = Notes;
		if (notes == null || _cust == null || !_custBuilt)
		{
			return;
		}
		if (_cNoteFor != _cust)
		{
			LoadNoteDraft();
		}
		CnCustomer cnCustomer = notes.Find(_cust);
		if (cnCustomer == null)
		{
			_cName.Text = "…";
			_cSub.Text = "";
			_cTimeline.Children.Clear();
			return;
		}
		_cName.Text = cnCustomer.Name;
		System.Windows.Controls.TextBlock cSub = _cSub;
		string text = string.Join(" · ", new string[2] { cnCustomer.Firm, cnCustomer.Mobile }.Where((string s) => s.Length > 0));
		cSub.Text = ((text != null && text.Length > 0) ? text : "No company or mobile yet");
		_cAvatar.Child = AvatarVisual(30.0, cnCustomer.Name, null, cnCustomer.Cid);
		_cScroll.Content = _cTimeline;
		bool flag = _cScroll.ScrollableHeight <= 0.0 || _cScroll.VerticalOffset >= _cScroll.ScrollableHeight - 24.0;
		double offsetFromEnd = _cScroll.ScrollableHeight - _cScroll.VerticalOffset;
		List<CnEntry> list = notes.Timeline(_cust);
		_cTimeline.Children.Clear();
		int num = Math.Max(0, list.Count - _custShow);
		if (num > 0)
		{
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = $"Show earlier ({num})",
				Appearance = ControlAppearance.Secondary,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
				FontSize = 11.5,
				Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_custShow += 200;
				RenderCustomer(keepPlace: true);
			};
			_cTimeline.Children.Add(button);
		}
		Dictionary<string, CnEntry> byEid = list.ToDictionary((CnEntry x) => x.Ev.Eid);
		DateTime dateTime = default;
		foreach (CnEntry item in list.Skip(num))
		{
			DateTime date = item.Ev.AtUtc.ToLocalTime().Date;
			if (date != dateTime)
			{
				_cTimeline.Children.Add(DayDivider(date));
				dateTime = date;
			}
			UIElementCollection children = _cTimeline.Children;
			children.Add(item.Ev.Kind switch
			{
				"note" => CnNote(notes, item), 
				"order" => CnOrder(notes, item), 
				"assign" => CnPill($"{Who(item.Ev)}: {((item.Ev.Body.wname.Length > 0) ? item.Ev.Body.wname : "someone")} is handling “{OrderTitle(byEid, item.Ev.Ref)}”"), 
				"cust" => CnPill("Customer added by " + Who(item.Ev)), 
				"custedit" => (item.Ev.Rejected.Length <= 0) ? CnPill(Who(item.Ev) + " updated the details: " + string.Join(" · ", new string[3]
				{
					item.Ev.Body.name,
					item.Ev.Body.firm,
					item.Ev.Body.mob
				}.Where((string x) => x.Length > 0))) : new Border(), 
				_ => new Border(), 
			});
		}
		if (list.Count <= 1)
		{
			_cTimeline.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Write what was said, the rate you gave, what they want — or add an order. Screenshots paste straight in (Ctrl+V).",
				FontSize = 11.5,
				Foreground = Muted,
				TextWrapping = TextWrapping.Wrap,
				TextAlignment = TextAlignment.Center,
				Margin = new Thickness(24.0, 18.0, 24.0, 8.0)
			});
		}
		if (!keepPlace | flag)
		{
			ScrollCustomerEnd();
		}
		else
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				_cScroll.ScrollToVerticalOffset(Math.Max(0.0, _cScroll.ScrollableHeight - offsetFromEnd));
			}), (DispatcherPriority)6, Array.Empty<object>());
		}
		if (IsActive || !IsLoaded)
		{
			notes.MarkSeen(_cust);
		}
	}

	private static string Who(CnEvent e)
	{
		if (e.Body.by.Length <= 0)
		{
			return "Someone";
		}
		return e.Body.by;
	}

	private static string OrderTitle(Dictionary<string, CnEntry> byEid, string eid)
	{
		if (!byEid.TryGetValue(eid, out CnEntry value))
		{
			return "an order";
		}
		if (value.Ev.Body.oname.Length <= 0)
		{
			return value.Ev.Body.item;
		}
		return value.Ev.Body.oname;
	}

	private static UIElement CnPill(string text)
	{
		return new Border
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(20.0, 6.0, 20.0, 4.0),
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(10.0, 2.0, 10.0, 3.0),
			Background = PillBg,
			Child = new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 10.5,
				Foreground = Muted,
				TextWrapping = TextWrapping.Wrap,
				TextAlignment = TextAlignment.Center
			}
		};
	}

	private UIElement CnHead(CnEntry en, params (string Text, SolidColorBrush Bg, SolidColorBrush Ink)[] chips)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 1.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = Who(en.Ev),
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = NameBrush(en.Ev.Author),
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(element);
		if (chips.Length != 0)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			for (int i = 0; i < chips.Length; i++)
			{
				var (text, background, foreground) = chips[i];
				wrapPanel.Children.Add(new Border
				{
					Background = background,
					CornerRadius = new CornerRadius(4.0),
					Padding = new Thickness(5.0, 0.0, 5.0, 1.0),
					Margin = new Thickness(6.0, 1.0, 0.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center,
					Child = new System.Windows.Controls.TextBlock
					{
						Text = text,
						FontSize = 9.5,
						FontWeight = FontWeights.Bold,
						Foreground = foreground
					}
				});
			}
			Grid.SetColumn(wrapPanel, 1);
			grid.Children.Add(wrapPanel);
		}
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 9.5,
			Foreground = Muted,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.Inlines.Add(new Run(en.Ev.AtUtc.ToLocalTime().ToString("HH:mm")));
		if (en.Pending)
		{
			textBlock.Inlines.Add(new Run("  · saving…")
			{
				Foreground = Muted
			});
		}
		Grid.SetColumn(textBlock, 2);
		grid.Children.Add(textBlock);
		return grid;
	}

	private UIElement CnStruck(CnEntry en)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = $"Deleted by {Who(en.Strike)} · {en.Strike.AtUtc.ToLocalTime():d MMM, HH:mm} — kept in the record",
			FontSize = 10.5,
			FontStyle = FontStyles.Italic,
			Foreground = StruckInk,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap
		};
	}

	private UIElement CnRejected(CnEntry en)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = "Not saved — " + en.Ev.Rejected,
			FontSize = 10.5,
			Foreground = StruckInk,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap
		};
	}

	private UIElement CnNote(CustNotesStore store, CnEntry en)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(2.0, 8.0, 2.0, 0.0),
			Background = System.Windows.Media.Brushes.Transparent
		};
		stackPanel.Children.Add(CnHead(en));
		bool flag = en.Strike != null;
		if (en.Ev.Body.text.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 12.5,
				LineHeight = 18.0,
				TextWrapping = TextWrapping.Wrap,
				Foreground = Ink,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			AddLinkedText(textBlock, en.Ev.Body.text, mine: false);
			if (flag)
			{
				textBlock.TextDecorations = TextDecorations.Strikethrough;
				textBlock.Foreground = Muted;
			}
			stackPanel.Children.Add(textBlock);
		}
		CnAttachments(store, en.Ev, stackPanel);
		if (flag)
		{
			stackPanel.Opacity = 0.8;
			stackPanel.Children.Add(CnStruck(en));
		}
		if (en.Ev.Rejected.Length > 0)
		{
			stackPanel.Children.Add(CnRejected(en));
		}
		stackPanel.ContextMenu = CnMenu(store, en);
		return stackPanel;
	}

	private UIElement CnOrder(CustNotesStore store, CnEntry en)
	{
		CnBody body = en.Ev.Body;
		bool struck = en.Strike != null;
		StackPanel stackPanel = new StackPanel();
		List<(string, SolidColorBrush, SolidColorBrush)> list = new List<(string, SolidColorBrush, SolidColorBrush)> { ("ORDER", new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 238, 227)), Accent) };
		if (body.print == "digital")
		{
			list.Add(("DIGITAL", new SolidColorBrush(System.Windows.Media.Color.FromRgb(228, 244, 234)), new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 122, 69))));
		}
		if (body.print == "offset")
		{
			list.Add(("OFFSET", new SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 231, 250)), new SolidColorBrush(System.Windows.Media.Color.FromRgb(107, 63, 160))));
		}
		stackPanel.Children.Add(CnHead(en, list.ToArray()));
		System.Windows.Controls.TextBlock title = new System.Windows.Controls.TextBlock
		{
			Text = ((body.oname.Length > 0) ? body.oname : body.item),
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
		};
		if (struck)
		{
			title.TextDecorations = TextDecorations.Strikethrough;
		}
		stackPanel.Children.Add(title);
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		int r = 0;
		if (body.oname.Length > 0)
		{
			Row("Item", body.item);
		}
		Row("Qty", body.qty);
		Row("Details", body.det);
		stackPanel.Children.Add(grid);
		CnAttachments(store, en.Ev, stackPanel);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 7.0, 0.0, 0.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 11.5,
			Foreground = Muted,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.Inlines.Add(new Run("Handled by  "));
		textBlock.Inlines.Add(new Run((en.WorkerName.Length > 0) ? en.WorkerName : "not assigned yet")
		{
			Foreground = ((en.WorkerName.Length > 0) ? Ink : Muted),
			FontWeight = ((en.WorkerName.Length > 0) ? FontWeights.SemiBold : FontWeights.Normal)
		});
		grid2.Children.Add(textBlock);
		if (!struck && en.Ev.Rejected.Length == 0)
		{
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			if (en.WorkerId != store.Me)
			{
				Wpf.Ui.Controls.Button button = Small("I'll take it");
				button.Click += (object _, RoutedEventArgs _) =>
				{
					store.Assign(en.Ev.Cid, en.Ev.Eid, store.Me, store.MyName);
				};
				stackPanel2.Children.Add(button);
			}
			Wpf.Ui.Controls.Button button2 = Small((en.WorkerName.Length > 0) ? "Change…" : "Assign…");
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				(string, string)? tuple = HandlerPicker.Pick(this, title.Text, en.WorkerId);
				if (tuple.HasValue)
				{
					(string, string) valueOrDefault = tuple.GetValueOrDefault();
					store.Assign(en.Ev.Cid, en.Ev.Eid, valueOrDefault.Item1, valueOrDefault.Item2);
				}
			};
			stackPanel2.Children.Add(button2);
			Grid.SetColumn(stackPanel2, 1);
			grid2.Children.Add(stackPanel2);
		}
		stackPanel.Children.Add(grid2);
		if (struck)
		{
			stackPanel.Children.Add(CnStruck(en));
		}
		if (en.Ev.Rejected.Length > 0)
		{
			stackPanel.Children.Add(CnRejected(en));
		}
		Border border = new Border
		{
			Background = OrderBg,
			BorderBrush = OrderLine,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(11.0, 8.0, 11.0, 9.0),
			Margin = new Thickness(2.0, 9.0, 2.0, 1.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
			MaxWidth = 520.0,
			Child = stackPanel,
			Opacity = (struck ? 0.8 : 1.0)
		};
		border.ContextMenu = CnMenu(store, en);
		return new Border
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			Child = border,
			Background = System.Windows.Media.Brushes.Transparent
		};
		void Row(string label, string value)
		{
			if (value.Length != 0)
			{
				grid.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
				System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
				{
					Text = label,
					FontSize = 11.0,
					Foreground = Muted,
					Margin = new Thickness(0.0, 1.0, 12.0, 1.0)
				};
				System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
				{
					Text = value,
					FontSize = 12.0,
					Foreground = Ink,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
				};
				if (struck)
				{
					textBlock2.TextDecorations = TextDecorations.Strikethrough;
				}
				Grid.SetRow(element, r);
				Grid.SetRow(textBlock2, r);
				Grid.SetColumn(textBlock2, 1);
				grid.Children.Add(element);
				grid.Children.Add(textBlock2);
				r++;
			}
		}
		static Wpf.Ui.Controls.Button Small(string t)
		{
			return new Wpf.Ui.Controls.Button
			{
				Content = t,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
				FontSize = 11.0,
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
			};
		}
	}

	private void CnAttachments(CustNotesStore store, CnEvent ev, System.Windows.Controls.Panel into)
	{
		bool hi = HelpText.Hi;
		foreach (CnFile f in ev.Body.files)
		{
			string text = store.LocalFile(f);
			bool flag = store.IsGone(f.fid);
			bool flag2 = IsImageName(f.name);
			if (flag2 && text != null)
			{
				FrameworkElement frameworkElement = Picture(text, 260.0, 180.0);
				if (frameworkElement != null)
				{
					frameworkElement.Cursor = System.Windows.Input.Cursors.Hand;
					frameworkElement.Margin = new Thickness(0.0, 4.0, 0.0, 2.0);
					frameworkElement.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
					frameworkElement.ToolTip = (hi ? "बड\u093c\u093e द\u0947खन\u0947 क\u0947 ल\u093fए क\u094dल\u093fक कर\u0947\u0902" : "Click to see it large");
					string p = text;
					string n = f.name;
					frameworkElement.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
					{
						e.Handled = true;
						ImageViewer.Show(this, p, n);
					};
					into.Children.Add(frameworkElement);
				}
			}
			if (flag2 && text == null && !flag)
			{
				store.RequestFile(f);
			}
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
				Foreground = Ink
			};
			if (!flag2 || text == null)
			{
				textBlock.Inlines.Add(new Run((flag2 ? "\ud83d\uddbc " : "\ud83d\udcc4 ") + f.name)
				{
					FontWeight = FontWeights.SemiBold
				});
				textBlock.Inlines.Add(new Run("  " + Size(f.size))
				{
					Foreground = Muted,
					FontSize = 11.0
				});
			}
			string text2 = store.UploadError(f.fid);
			if (text != null)
			{
				string path = text;
				if (!flag2)
				{
					textBlock.Inlines.Add(new Run("   "));
					textBlock.Inlines.Add(Act(hi ? "ख\u094bल\u0947\u0902" : "Open", () =>
					{
						OpenLocal(path);
					}));
				}
				textBlock.Inlines.Add(new Run(flag2 ? "" : "   "));
				textBlock.Inlines.Add(Act(hi ? "स\u0947व कर\u0947\u0902…" : "Save as…", () =>
				{
					SaveCopy(path, f.name);
				}));
				textBlock.Inlines.Add(new Run("   "));
				textBlock.Inlines.Add(Act(hi ? "फ\u093c\u094bल\u094dडर" : "Show in folder", () =>
				{
					try
					{
						Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
						{
							UseShellExecute = true
						});
					}
					catch
					{
					}
				}));
			}
			else if (flag)
			{
				textBlock.Inlines.Add(new Run((store.FileDays > 0) ? $"   removed from the cloud after {store.FileDays} days (the plan's rule)" : "   removed from the cloud")
				{
					Foreground = Muted,
					FontStyle = FontStyles.Italic,
					FontSize = 11.0
				});
			}
			else if (store.IsDownloading(f.fid))
			{
				textBlock.Inlines.Add(new Run(hi ? "   ल\u093e रह\u0947 ह\u0948\u0902…" : "   getting it…")
				{
					Foreground = Muted,
					FontSize = 11.0
				});
			}
			else if (!flag2)
			{
				textBlock.Inlines.Add(new Run("   "));
				textBlock.Inlines.Add(Act(hi ? "ल\u093eए\u0901" : "Get", () =>
				{
					store.RequestFile(f);
				}));
			}
			if (store.IsUploading(f.fid))
			{
				textBlock.Inlines.Add(new Run(hi ? "   · अपल\u094bड ह\u094b रह\u093e ह\u0948…" : "   · uploading…")
				{
					Foreground = Muted,
					FontSize = 11.0
				});
			}
			if (text2 != null)
			{
				textBlock.Inlines.Add(new Run("   · " + text2)
				{
					Foreground = StruckInk,
					FontSize = 11.0
				});
			}
			into.Children.Add(textBlock);
		}
		foreach (CnLink link in ev.Body.links)
		{
			UIElement uIElement = NetLinkView.Build(this, link.path, link.name, StatusToast, compact: true);
			if (uIElement is FrameworkElement frameworkElement2)
			{
				frameworkElement2.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
			}
			into.Children.Add(uIElement);
		}
		static Hyperlink Act(string text3, Action run)
		{
			Hyperlink hyperlink = new Hyperlink(new Run(text3));
			hyperlink.Foreground = Accent;
			hyperlink.TextDecorations = null;
			hyperlink.Click += (object _, RoutedEventArgs _) =>
			{
				run();
			};
			return hyperlink;
		}
	}

	private static string Size(long b)
	{
		if (b < 1048576)
		{
			if (b < 1024)
			{
				if (b <= 0)
				{
					return "";
				}
				return $"{b} B";
			}
			return $"{(double)b / 1024.0:0} KB";
		}
		return $"{(double)b / 1048576.0:0.#} MB";
	}

	private void OpenLocal(string path)
	{
		if (ChatHub.IsDangerous(System.IO.Path.GetFileName(path)))
		{
			PromptWindow.Info(this, "Program-type file", "PrintJi will not open a program-type file. Use Save as… and run it yourself only if you trust it.");
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(path)
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
	}

	private void SaveCopy(string path, string name)
	{
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			FileName = name,
			Title = "Save a copy"
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		try
		{
			File.Copy(path, saveFileDialog.FileName, overwrite: true);
			StatusToast("Saved");
		}
		catch (Exception ex)
		{
			PromptWindow.Info(this, "Save as", ex.Message);
		}
	}

	private System.Windows.Controls.ContextMenu CnMenu(CustNotesStore store, CnEntry en)
	{
		System.Windows.Controls.ContextMenu contextMenu = new System.Windows.Controls.ContextMenu();
		string text = ((en.Ev.Kind == "order") ? string.Join("\n", new string[4]
		{
			en.Ev.Body.oname,
			en.Ev.Body.item,
			(en.Ev.Body.qty.Length > 0) ? ("Qty: " + en.Ev.Body.qty) : "",
			en.Ev.Body.det
		}.Where((string s) => s.Length > 0)) : en.Ev.Body.text);
		if (text.Length > 0)
		{
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = "Copy text"
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				try
				{
					System.Windows.Clipboard.SetText(text);
				}
				catch
				{
				}
			};
			contextMenu.Items.Add(menuItem);
		}
		if (en.Ev.Author == store.Me && en.Strike == null && en.Ev.Rejected.Length == 0)
		{
			System.Windows.Controls.MenuItem menuItem2 = new System.Windows.Controls.MenuItem
			{
				Header = ((en.Ev.Kind == "order") ? "Delete this order (it stays, struck through)" : "Delete this note (it stays, struck through)")
			};
			menuItem2.Click += (object _, RoutedEventArgs _) =>
			{
				if (PromptWindow.Ask(this, (en.Ev.Kind == "order") ? "Delete this order?" : "Delete this note?", "It stays in the record, struck through, so the customer's history is never lost.\nOnly you can do this — you wrote it.", "Delete", "Cancel"))
				{
					store.Strike(en.Ev.Cid, en.Ev.Eid);
				}
			};
			contextMenu.Items.Add(menuItem2);
		}
		else if (en.Strike == null && en.Ev.Rejected.Length == 0)
		{
			contextMenu.Items.Add(new System.Windows.Controls.MenuItem
			{
				Header = "Only " + Who(en.Ev) + " can delete this",
				IsEnabled = false
			});
		}
		return contextMenu;
	}

	private void CustSend()
	{
		CustNotesStore notes = Notes;
		if (notes != null && _cust != null)
		{
			string text = _cInput.Text.Trim();
			if (text.Length != 0 || _cUploads.Count != 0 || _cLinks.Count != 0)
			{
				notes.AddNote(_cust, text, _cUploads.ToList(), _cLinks.ToList());
				_cNoteQuiet = true;
				_cInput.Clear();
				_cUploads.Clear();
				_cLinks.Clear();
				_cNoteQuiet = false;
				Drafts.Clear(NoteDraftKey(_cust));
				PaintCustPending();
				ScrollCustomerEnd();
			}
		}
	}

	private void CustAttach()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Multiselect = true,
			Title = "Attach to this customer's record"
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			AddCustFiles(openFileDialog.FileNames);
		}
	}

	private void AddCustFiles(IEnumerable<string> files)
	{
		foreach (string item in files.Where(File.Exists))
		{
			string unc = NetworkPath.ToUnc(item);
			if (unc != null && !PromptWindow.Ask(this, "Upload it, or link to it?", System.IO.Path.GetFileName(item) + " is on the shop's network.\n\nUpload a copy — it stays in this customer's record in the cloud, even if the file is moved or deleted.\nJust link it — nothing is uploaded; the others open it from the shared folder.", "Upload a copy", "Just link it"))
			{
				if (!_cLinks.Any((CnLink l) => l.path.Equals(unc, StringComparison.OrdinalIgnoreCase)))
				{
					_cLinks.Add(new CnLink
					{
						path = unc,
						name = System.IO.Path.GetFileName(item)
					});
				}
			}
			else if (!_cUploads.Contains(item))
			{
				_cUploads.Add(Drafts.Keep(item));
			}
		}
		PaintCustPending();
		SaveNoteDraft();
		_cInput.Focus();
	}

	private static string NoteDraftKey(string cid)
	{
		return "cn:note:" + cid;
	}

	internal void TestOpenCustomer(string cid)
	{
		OpenCustomer(cid);
	}

	internal List<string> TestCustomerRows()
	{
		return _custList.Children.OfType<DependencyObject>().Select(TestTextOf).ToList();
	}

	private void SaveNoteDraft()
	{
		if (!_cNoteQuiet && _cNoteFor != null)
		{
			Drafts.Set(NoteDraftKey(_cNoteFor), new Dictionary<string, string>
			{
				["text"] = _cInput.Text,
				["uploads"] = Drafts.List(_cUploads),
				["links"] = ((_cLinks.Count > 0) ? Drafts.Json(_cLinks) : "")
			});
		}
	}

	private void LoadNoteDraft()
	{
		_cNoteQuiet = true;
		try
		{
			_cNoteFor = _cust;
			Dictionary<string, string> d = ((_cust == null) ? null : Drafts.Get(NoteDraftKey(_cust)));
			_cInput.Text = Drafts.Field(d, "text");
			_cInput.CaretIndex = _cInput.Text.Length;
			_cUploads.Clear();
			_cUploads.AddRange(Drafts.ReadList(Drafts.Field(d, "uploads")).Where(File.Exists));
			_cLinks.Clear();
			_cLinks.AddRange(Drafts.ReadJson<List<CnLink>>(Drafts.Field(d, "links")) ?? new List<CnLink>());
			PaintCustPending();
		}
		finally
		{
			_cNoteQuiet = false;
		}
	}

	private static string DraftLine(string cid)
	{
		Dictionary<string, string> dictionary = Drafts.Get(NoteDraftKey(cid));
		if (dictionary != null)
		{
			string text = Drafts.Field(dictionary, "text").Trim();
			if (text.Length <= 0)
			{
				return "a file waiting to be saved";
			}
			return text;
		}
		if (Drafts.Has("cn:order:" + cid))
		{
			return "an order not saved yet";
		}
		return "";
	}

	private void OnDraftChanged(string key)
	{
		if (_custTab && _custBuilt && key.StartsWith("cn:", StringComparison.Ordinal))
		{
			string text = key.Substring(key.LastIndexOf(':') + 1);
			if (DraftLine(text).Length > 0 != _draftMarks.Contains(text))
			{
				RenderCustomerList();
			}
		}
	}

	private void PaintCustPending()
	{
		_cPend.Children.Clear();
		foreach (string u in _cUploads.ToList())
		{
			Chip("\ud83d\udcce " + System.IO.Path.GetFileName(u), () =>
			{
				_cUploads.Remove(u);
			});
		}
		foreach (CnLink l in _cLinks.ToList())
		{
			Chip("\ud83d\udd17 " + l.name, () =>
			{
				_cLinks.Remove(l);
			});
		}
		_cPendBar.Visibility = ((_cPend.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		void Chip(string label, Action remove)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			};
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = label,
				FontSize = 11.5,
				Foreground = Ink,
				VerticalAlignment = VerticalAlignment.Center,
				MaxWidth = 220.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			Hyperlink hyperlink = new Hyperlink(new Run("  ✕"))
			{
				Foreground = Muted,
				TextDecorations = null
			};
			hyperlink.Click += (object _, RoutedEventArgs _) =>
			{
				remove();
				PaintCustPending();
				SaveNoteDraft();
			};
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.Inlines.Add(hyperlink);
			stackPanel.Children.Add(textBlock);
			_cPend.Children.Add(new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 243, 248)),
				CornerRadius = new CornerRadius(5.0),
				Padding = new Thickness(7.0, 3.0, 5.0, 3.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				Child = stackPanel
			});
		}
	}

	internal void RenderPrepCustomers(bool compact, bool onCustomer, string? cid)
	{
		RenderPrep(compact, onConv: false);
		ShowCustomers();
		if (cid != null)
		{
			if (onCustomer)
			{
				OpenCustomer(cid);
			}
			else
			{
				_cust = cid;
				RenderCustomerList();
			}
		}
		if (compact && !onCustomer)
		{
			_onCust = false;
			ApplyLayout();
		}
	}

	private void InitNextGen()
	{
		LanChat chat = LanChat.Main;
		if (chat != null)
		{
			Action<string, string> done = (string c, string mid) =>
			{
				((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
				{
					OnDoneChanged(c, mid);
				}), Array.Empty<object>());
			};
			chat.DoneChanged += done;
			Closed += (object? _, EventArgs _) =>
			{
				chat.DoneChanged -= done;
			};
		}
		PeopleSearch.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			string text = PeopleSearch.Text.Trim();
			if (!(text == _peopleQuery))
			{
				_peopleQuery = text;
				RefreshPeers();
			}
		};
		PeopleSearch.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_0040: Unknown result type (might be due to invalid IL or missing references)
			//IL_0045: Unknown result type (might be due to invalid IL or missing references)
			//IL_0046: Unknown result type (might be due to invalid IL or missing references)
			//IL_0048: Invalid comparison between Unknown and I4
			//IL_004a: Unknown result type (might be due to invalid IL or missing references)
			//IL_004d: Invalid comparison between Unknown and I4
			//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b4: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13 && PeopleSearch.Text.Length > 0)
			{
				PeopleSearch.Text = "";
				e.Handled = true;
			}
			else
			{
				Key key = e.Key;
				if (((int)key == 6 || (int)key == 26) ? true : false)
				{
					ListBoxItem listBoxItem = PeerList.Items.OfType<ListBoxItem>().FirstOrDefault((ListBoxItem i) => i.Tag is ConvRow);
					if (listBoxItem?.Tag is ConvRow convRow && (int)e.Key == 6)
					{
						if (convRow.Id != _conv)
						{
							SwitchTo(convRow.Id);
						}
						if (_compact)
						{
							ShowConversation();
						}
						else
						{
							_syncingList = true;
							try
							{
								PeerList.SelectedItem = listBoxItem;
							}
							finally
							{
								_syncingList = false;
							}
							InputBox.Focus();
						}
					}
					else
					{
						PeerList.Focus();
					}
					e.Handled = true;
				}
			}
		};
		FindBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (FindBar.Visibility == Visibility.Visible)
			{
				CloseFind();
			}
			else
			{
				OpenFind();
			}
		};
		FindClose.Click += (object _, RoutedEventArgs _) =>
		{
			CloseFind();
		};
		FindBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			string text = FindBox.Text.Trim();
			if (!(text == _find))
			{
				_find = text;
				SwitchTo(_conv);
			}
		};
		FindBox.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				CloseFind();
				e.Handled = true;
			}
		};
		PreviewKeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0012: Invalid comparison between Unknown and I4
			//IL_003a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0041: Invalid comparison between Unknown and I4
			if ((Keyboard.Modifiers & 2) != 0)
			{
				if ((int)e.Key == 49 && ConvGrid.Visibility == Visibility.Visible)
				{
					OpenFind();
					e.Handled = true;
				}
				else if ((int)e.Key == 54)
				{
					if (_custTab || _tasksTab)
					{
						ShowTab(tasks: false);
					}
					if (_compact && _onConv)
					{
						ShowPeople();
					}
					PeopleSearch.Focus();
					PeopleSearch.SelectAll();
					e.Handled = true;
				}
			}
		};
	}

	private void OpenFind()
	{
		FindBar.Visibility = Visibility.Visible;
		FindBox.Focus();
		FindBox.SelectAll();
		UpdateFindCount();
	}

	private void CloseFind()
	{
		bool flag = _find.Length > 0;
		FindBar.Visibility = Visibility.Collapsed;
		_find = "";
		if (FindBox.Text.Length > 0)
		{
			FindBox.Text = "";
		}
		if (flag)
		{
			SwitchTo(_conv);
		}
		InputBox.Focus();
	}

	private bool FindMatches(ChatMessage m)
	{
		if (_find.Length == 0)
		{
			return true;
		}
		if (m.Sys)
		{
			return false;
		}
		string[] array = new string[7] { m.Text, m.FileName, m.LinkName, m.LinkPath, m.ForwardFrom, m.ReplyText, m.FromName };
		foreach (string text in array)
		{
			if (text.Length > 0 && text.Contains(_find, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private void UpdateFindCount()
	{
		bool hi = HelpText.Hi;
		System.Windows.Controls.TextBlock findCount = FindCount;
		string text;
		if (_find.Length != 0)
		{
			if (_findHits != 0)
			{
				if (hi)
				{
					text = $"{_findHits} ल\u093eइन";
				}
				else
				{
					text = ((_findHits == 1) ? "1 line" : $"{_findHits} lines");
				}
			}
			else
			{
				text = (hi ? "क\u0941छ नह\u0940\u0902 म\u093fल\u093e" : "nothing found");
			}
		}
		else
		{
			text = "";
		}
		findCount.Text = text;
	}

	private UIElement FindNothingNote()
	{
		return new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 11.0),
			Margin = new Thickness(10.0, 24.0, 10.0, 0.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
			BorderThickness = new Thickness(1.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Child = new System.Windows.Controls.TextBlock
			{
				Text = (HelpText.Hi ? ("इस च\u0948ट म\u0947\u0902 “" + _find + "” कह\u0940\u0902 नह\u0940\u0902 ह\u0948।") : ("No line of this chat has “" + _find + "”.")),
				FontSize = 12.0,
				Foreground = Muted,
				TextWrapping = TextWrapping.Wrap,
				TextAlignment = TextAlignment.Center
			}
		};
	}

	private static bool Markable(ChatMessage m)
	{
		if (!m.Sys && m.Id.Length > 0)
		{
			if (m.FileName.Length <= 0)
			{
				return m.LinkPath.Length > 0;
			}
			return true;
		}
		return false;
	}

	private static bool IsDone(ChatMessage m)
	{
		return (LanChat.Main?.History(m.Conv).LastOrDefault((ChatMessage x) => x.Id == m.Id) ?? m).DoneAtUtc.HasValue;
	}

	private void ToggleDone(ChatMessage m)
	{
		bool done = !IsDone(m);
		LanChat.Main?.MarkDone(m.Conv, m.Id, done);
	}

	private static string DoneLine(ChatMessage m, bool hi)
	{
		DateTime? doneAtUtc = m.DoneAtUtc;
		if (!doneAtUtc.HasValue)
		{
			return "";
		}
		DateTime dateTime = doneAtUtc.GetValueOrDefault().ToLocalTime();
		string text = ((dateTime.Date == DateTime.Today) ? dateTime.ToString("HH:mm") : dateTime.ToString("dd MMM, HH:mm"));
		string text2;
		if (m.DoneBy.Length > 0)
		{
			text2 = m.DoneBy;
		}
		else
		{
			text2 = (hi ? "क\u093fस\u0940 न\u0947" : "someone");
		}
		if (!hi)
		{
			return "✓ Done · " + text2 + " · " + text;
		}
		return "✓ ह\u094b गय\u093e · " + text2 + " · " + text;
	}

	private Border DoneTick(ChatMessage m)
	{
		//IL_015e: Unknown result type (might be due to invalid IL or missing references)
		return new Border
		{
			Width = 32.0,
			Height = 32.0,
			CornerRadius = new CornerRadius(16.0),
			Background = Frozen(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(61, 214, 110), System.Windows.Media.Color.FromRgb(31, 163, 74), 90.0)),
			BorderBrush = System.Windows.Media.Brushes.White,
			BorderThickness = new Thickness(2.0),
			Margin = (m.Mine ? new Thickness(0.0, 0.0, 9.0, 0.0) : new Thickness(9.0, 0.0, 0.0, 0.0)),
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = System.Windows.Input.Cursors.Hand,
			Effect = new DropShadowEffect
			{
				Color = System.Windows.Media.Color.FromRgb(31, 163, 74),
				BlurRadius = 10.0,
				ShadowDepth = 1.5,
				Opacity = 0.35
			},
			RenderTransformOrigin = new Point(0.5, 0.5),
			RenderTransform = new ScaleTransform(1.0, 1.0),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = "\ue73e",
				FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				Foreground = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			},
			ContextMenu = MsgMenu(m)
		};
	}

	private void RegisterDoneView(ChatMessage m, Border tick, System.Windows.Controls.TextBlock note)
	{
		Show(m, animate: false);
		_doneViews[m.Id] = Show;
		void Show(ChatMessage x, bool animate)
		{
			bool hasValue = x.DoneAtUtc.HasValue;
			bool hi = HelpText.Hi;
			tick.Visibility = ((!hasValue) ? Visibility.Collapsed : Visibility.Visible);
			tick.ToolTip = (hasValue ? (DoneLine(x, hi).TrimStart(new char[2] { '✓', ' ' }) + (hi ? " — हट\u093eन\u0947 क\u0947 ल\u093fए र\u093eइट-क\u094dल\u093fक" : " — right-click to take it back")) : null);
			note.Text = DoneLine(x, hi);
			note.Visibility = ((!hasValue) ? Visibility.Collapsed : Visibility.Visible);
			if ((hasValue & animate) && tick.RenderTransform is ScaleTransform scaleTransform)
			{
				DoubleAnimation animation = new DoubleAnimation(0.2, 1.0, TimeSpan.FromMilliseconds(420L))
				{
					EasingFunction = new ElasticEase
					{
						Oscillations = 1,
						Springiness = 4.0
					}
				};
				scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
				scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
			}
		}
	}

	private static System.Windows.Controls.TextBlock DoneNote(ChatMessage m)
	{
		return new System.Windows.Controls.TextBlock
		{
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap,
			Foreground = (m.Mine ? System.Windows.Media.Brushes.White : DoneGreen),
			Visibility = Visibility.Collapsed
		};
	}

	private void OnDoneChanged(string conv, string mid)
	{
		if (conv != _conv)
		{
			return;
		}
		ChatMessage chatMessage = LanChat.Main?.History(conv).LastOrDefault((ChatMessage x) => x.Id == mid);
		if (chatMessage != null)
		{
			if (_doneViews.TryGetValue(mid, out Action<ChatMessage, bool> value))
			{
				value(chatMessage, arg2: true);
			}
			RefreshFiles();
		}
	}

	internal void TestFind(string q)
	{
		OpenFind();
		FindBox.Text = q;
	}

	internal void TestCloseFind()
	{
		CloseFind();
	}

	internal void TestPeople(string q)
	{
		PeopleSearch.Text = q;
	}

	internal List<string> TestRowIds()
	{
		return (from i in PeerList.Items.OfType<ListBoxItem>()
			select (!(i.Tag is ConvRow convRow)) ? "" : convRow.Id into s
			where s.Length > 0
			select s).ToList();
	}

	internal void TestToggleDone(string mid)
	{
		ChatMessage m = LanChat.Main?.History(_conv).LastOrDefault((ChatMessage x) => x.Id == mid) ?? throw new InvalidOperationException("no line " + mid);
		ToggleDone(m);
	}

	internal bool? TestTickShown(string mid)
	{
		if (!_byMid.TryGetValue(mid, out System.Windows.Controls.Panel value))
		{
			return null;
		}
		foreach (Border item in Descendants((DependencyObject)(object)value).OfType<Border>())
		{
			if (item.Width == 32.0 && item.Child is System.Windows.Controls.TextBlock { Text: "\ue73e" })
			{
				return item.Visibility == Visibility.Visible;
			}
		}
		return null;
	}

	internal string TestFilesText()
	{
		return string.Join(" | ", FilesList.Children.OfType<DependencyObject>().Select(TestTextOf));
	}

	internal void TestFilesFilter(int which)
	{
		_filesFilter = which;
		RefreshFiles();
	}

	internal string TestMenuHeaders(string mid)
	{
		if (_byMid.TryGetValue(mid, out System.Windows.Controls.Panel value) && value != null)
		{
			System.Windows.Controls.ContextMenu contextMenu = value.ContextMenu;
			if (contextMenu != null)
			{
				contextMenu.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent, contextMenu));
				return string.Join(" / ", from i in contextMenu.Items.OfType<System.Windows.Controls.MenuItem>()
					select i.Header?.ToString() ?? "");
			}
		}
		return "";
	}

	internal void TestClickRow(string id)
	{
		ListBoxItem listBoxItem = PeerList.Items.OfType<ListBoxItem>().FirstOrDefault((ListBoxItem i) => i.Tag is ConvRow convRow && convRow.Id == id) ?? throw new InvalidOperationException("no row " + id);
		((UIElement)(((object)Descendants((DependencyObject)(object)listBoxItem).OfType<System.Windows.Controls.TextBlock>().FirstOrDefault()) ?? ((object)listBoxItem))).RaiseEvent((RoutedEventArgs)new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
		{
			RoutedEvent = UIElement.PreviewMouseUpEvent
		});
	}

	private static IEnumerable<DependencyObject> Descendants(DependencyObject d)
	{
		int n = VisualTreeHelper.GetChildrenCount(d);
		for (int i = 0; i < n; i++)
		{
			DependencyObject c = VisualTreeHelper.GetChild(d, i);
			yield return c;
			foreach (DependencyObject item in Descendants(c))
			{
				yield return item;
			}
		}
	}

	private UIElement FilesFilterChips(int all, int todo, int done)
	{
		bool hi = HelpText.Hi;
		WrapPanel row = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 9.0)
		};
		Chip(0, hi ? "सब" : "All", all);
		Chip(1, hi ? "ब\u093eक\u0940" : "To do", todo);
		Chip(2, hi ? "ह\u094b गय\u093e" : "Done", done);
		return row;
		void Chip(int which, string label, int n)
		{
			bool flag = _filesFilter == which;
			Border border = new Border
			{
				CornerRadius = new CornerRadius(11.0),
				Padding = new Thickness(9.0, 3.0, 9.0, 4.0),
				Margin = new Thickness(0.0, 0.0, 5.0, 4.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				Background = ((!flag) ? System.Windows.Media.Brushes.White : ((which == 2) ? DoneGreen : Accent)),
				BorderBrush = (flag ? System.Windows.Media.Brushes.Transparent : new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238))),
				BorderThickness = new Thickness(1.0),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = $"{label} · {n}",
					FontSize = 11.0,
					FontWeight = (flag ? FontWeights.SemiBold : FontWeights.Normal),
					Foreground = (flag ? System.Windows.Media.Brushes.White : ToolInk)
				}
			};
			Border border2 = border;
			border2.ToolTip = which switch
			{
				1 => (object)(hi ? "ज\u094b फ\u093c\u093eइल\u0947\u0902 अभ\u0940 ब\u093eक\u0940 ह\u0948\u0902" : "Files not marked done yet"), 
				2 => hi ? "ज\u094b फ\u093c\u093eइल\u0947\u0902 ह\u094b च\u0941क\u0940 ह\u0948\u0902" : "Files marked done", 
				_ => hi ? "सब फ\u093c\u093eइल\u0947\u0902" : "Every file in this chat", 
			};
			Border border3 = border;
			border3.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				_filesFilter = which;
				RefreshFiles();
			};
			row.Children.Add(border3);
		}
	}

	public ChatWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		if (System.Windows.Application.Current.MainWindow is MainWindow owner && WindowOwner.Usable(owner, this))
		{
			Owner = owner;
		}
		_compact = AppSettingsStore.Load().ChatCompact;
		Title = ChatHub.Title;
		TitleText.Text = ChatHub.Title;
		MinBtn.Click += (object _, RoutedEventArgs _) =>
		{
			WindowState = WindowState.Minimized;
		};
		CloseXBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		TitleBar.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
		SourceInitialized += (object? _, EventArgs _) =>
		{
			RoundCorners();
		};
		TabPeopleBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowTab(tasks: false);
		};
		TabTasksBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowTab(tasks: true);
		};
		PhoneBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PhonesWindow.Open(this);
		};
		ShopBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShopSettingsWindow.Open(this);
		};
		TaskBtn.Click += (object _, RoutedEventArgs _) =>
		{
			AssignTo(_conv);
		};
		BuildNewTaskForm();
		InitCustomers();
		InitNextGen();
		TaskStore.Changed += OnTasksChanged;
		TaskCloud.StatusChanged += OnTasksChanged;
		Closed += (object? _, EventArgs _) =>
		{
			TaskStore.Changed -= OnTasksChanged;
			TaskCloud.StatusChanged -= OnTasksChanged;
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			RefreshTasks();
		};
		Activated += (object? _, EventArgs _) =>
		{
			RefreshTasks();
		};
		BackBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowPeople();
		};
		ModeBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetCompact(!_compact, resize: true);
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			ApplyLayout();
			HelpText.ApplyTips((DependencyObject)(object)this, "chat");
		};
		HelpText.LangChanged += OnLangChanged;
		Closed += (object? _, EventArgs _) =>
		{
			HelpText.LangChanged -= OnLangChanged;
		};
		LanChat chat = LanChat.Main;
		NameBox.Text = chat.SelfName;
		NameBox.LostFocus += (object _, RoutedEventArgs _) =>
		{
			SaveName();
		};
		NameBox.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				SaveName();
				Keyboard.ClearFocus();
			}
		};
		Action peers = () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				using (UiActivity.Mark("chatwin.peers"))
				{
					RefreshPeers();
				}
			}), Array.Empty<object>());
		};
		Action<ChatMessage> arrived = (ChatMessage m) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				using (UiActivity.Mark("chatwin.message"))
				{
					OnMessage(m);
				}
			}), Array.Empty<object>());
		};
		Action unread = () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				using (UiActivity.Mark("chatwin.unread"))
				{
					RefreshPeers();
				}
			}), Array.Empty<object>());
		};
		Action shop = () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(OnShopChanged), Array.Empty<object>());
		};
		Action<string> acked = (string c) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnAckChanged(c);
			}), Array.Empty<object>());
		};
		Action<List<string>> restored = (List<string> convs) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				RefreshPeers();
				if (convs.Contains(_conv))
				{
					SwitchTo(_conv);
				}
			}), Array.Empty<object>());
		};
		chat.PeersChanged += peers;
		chat.MessageArrived += arrived;
		chat.UnreadChanged += unread;
		chat.ShopChanged += shop;
		chat.AckChanged += acked;
		chat.HistoryImported += restored;
		Closed += (object? _, EventArgs _) =>
		{
			chat.PeersChanged -= peers;
			chat.MessageArrived -= arrived;
			chat.UnreadChanged -= unread;
			chat.ShopChanged -= shop;
			chat.AckChanged -= acked;
			chat.HistoryImported -= restored;
		};
		Activated += (object? _, EventArgs _) =>
		{
			if (!_compact || _onConv)
			{
				chat.MarkRead(_conv);
			}
		};
		Activated += (object? _, EventArgs _) =>
		{
			ChatPopup.CloseIfIdle();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			ChatPopup.CloseIfIdle();
		};
		chat.FileProgress += (string mid, double done) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (_sending.TryGetValue(mid, out System.Windows.Controls.TextBlock value))
				{
					value.Text = ((done >= 1.0) ? "sent" : ("sending " + (int)(done * 100.0) + "%"));
					if (done >= 1.0)
					{
						_sending.Remove(mid);
					}
				}
			}), Array.Empty<object>());
		};
		DialogKeys.ListKeys(PeerList);
		ContentRendered += (object? _, EventArgs _) =>
		{
			IInputElement focusedElement = Keyboard.FocusedElement;
			DependencyObject val = (DependencyObject)((focusedElement is DependencyObject) ? focusedElement : null);
			if (val == null || (object)val == this || !(val is Visual visual) || !visual.IsDescendantOf((DependencyObject)(object)this))
			{
				if (_custSearch.IsVisible)
				{
					_custSearch.Focus();
				}
				else if (PeerList.IsVisible)
				{
					PeerList.Focus();
				}
				else if (_show.IsVisible)
				{
					_show.Focus();
				}
			}
		};
		PeerList.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_syncingList && PeerList.SelectedItem is ListBoxItem { Tag: ConvRow tag })
			{
				if (tag.Id != _conv)
				{
					SwitchTo(tag.Id);
				}
				if (_compact)
				{
					ShowConversation();
				}
			}
		};
		PeerList.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			if (!_compact || !_onConv)
			{
				System.Windows.Controls.ListBox peerList = PeerList;
				object originalSource = e.OriginalSource;
				if (ItemsControl.ContainerFromElement(peerList, (DependencyObject)((originalSource is DependencyObject) ? originalSource : null)) is ListBoxItem { Tag: ConvRow tag } listBoxItem)
				{
					if (tag.Id != _conv)
					{
						SwitchTo(tag.Id);
					}
					if (_compact)
					{
						ShowConversation();
					}
					else
					{
						_syncingList = true;
						try
						{
							PeerList.SelectedItem = listBoxItem;
						}
						finally
						{
							_syncingList = false;
						}
						LanChat.Main?.MarkRead(tag.Id);
						InputBox.Focus();
					}
				}
			}
		};
		SendBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SendNow();
		};
		InputBox.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				SendNow();
				e.Handled = true;
			}
		};
		InputBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			SaveChatDraft();
		};
		Action<string> chatDraft = (string key) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnChatDraftChanged(key);
			}), Array.Empty<object>());
		};
		Drafts.Changed += chatDraft;
		Closed += (object? _, EventArgs _) =>
		{
			Drafts.Changed -= chatDraft;
		};
		Activated += (object? _, EventArgs _) =>
		{
			if (InputBox.Text.Length == 0 && _pending.Count == 0)
			{
				LoadChatDraft();
			}
		};
		ReplyCancel.Click += (object _, RoutedEventArgs _) =>
		{
			ClearReply();
		};
		InputBox.PreviewKeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				if (_pending.Count > 0)
				{
					ClearPending();
					SaveChatDraft();
					e.Handled = true;
				}
				else if (_replyTo != null)
				{
					ClearReply();
					e.Handled = true;
				}
			}
		};
		System.Windows.DataObject.AddPastingHandler((DependencyObject)(object)InputBox, (object _, DataObjectPastingEventArgs e) =>
		{
			string[] array = ChatHub.ClipboardFiles();
			if (array.Length != 0)
			{
				e.CancelCommand();
				OfferFiles(array);
			}
			else
			{
				string text = ChatHub.PastedImage();
				if (text != null)
				{
					e.CancelCommand();
					AttachPending(text);
				}
			}
		});
		PreviewKeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			if ((int)e.Key == 65 && (Keyboard.Modifiers & 2) != 0 && !(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase))
			{
				string[] array = ChatHub.ClipboardFiles();
				if (array.Length != 0)
				{
					OfferFiles(array);
					e.Handled = true;
				}
				else
				{
					string text = ChatHub.PastedImage();
					if (text != null)
					{
						AttachPending(text);
						e.Handled = true;
					}
				}
			}
		};
		AttachBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SendFileNow();
		};
		InboxBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ChatHub.OpenInbox();
		};
		MyAvatarHost.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			PickAvatar();
		};
		SecBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SecurityWindow.Show(this, _conv);
		};
		E2EBar.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			SecurityWindow.Show(this, _conv);
		};
		AppSettings appSettings = AppSettingsStore.Load();
		Topmost = appSettings.ChatPinned;
		_filesWanted = appSettings.ChatFilesPanel;
		UpdatePin();
		PinBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Topmost = !Topmost;
			UpdatePin();
			AppSettings appSettings2 = AppSettingsStore.Load();
			appSettings2.ChatPinned = Topmost;
			AppSettingsStore.Save(appSettings2);
		};
		FilesBtn.Click += (object _, RoutedEventArgs _) =>
		{
			_filesWanted = !_filesWanted;
			AppSettings appSettings2 = AppSettingsStore.Load();
			appSettings2.ChatFilesPanel = _filesWanted;
			AppSettingsStore.Save(appSettings2);
			ApplyLayout();
			if (_filesWanted)
			{
				RefreshFiles();
			}
		};
		AllowDrop = true;
		DragOver += (object _, System.Windows.DragEventArgs e) =>
		{
			e.Effects = (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None);
			e.Handled = true;
		};
		Drop += (object _, System.Windows.DragEventArgs e) =>
		{
			if (LanChat.Main != null && e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] source)
			{
				OfferFiles(source.Where(File.Exists).ToArray());
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			RefreshMyAvatar();
			RefreshPeers();
			SwitchTo("*");
			if (_compact)
			{
				ShowPeople();
			}
			else
			{
				InputBox.Focus();
			}
			chat.RelayFast = true;
		};
		Closed += (object? _, EventArgs _) =>
		{
			if (LanChat.Main != null)
			{
				LanChat.Main.RelayFast = false;
			}
		};
		KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				if (FindBar.Visibility == Visibility.Visible)
				{
					CloseFind();
				}
				else if (_custTab && _compact && _onCust)
				{
					CustBackToList();
				}
				else if (_compact && _onConv)
				{
					ShowPeople();
				}
				else
				{
					Close();
				}
			}
		};
		Telemetry.Log("module", "chat");
	}

	private static System.Windows.Media.Brush Frozen(System.Windows.Media.Brush b)
	{
		((Freezable)b).Freeze();
		return b;
	}

	private void UpdatePin()
	{
		PinGlyph.Foreground = (Topmost ? Accent : ToolInk);
		PinGlyph.Text = (Topmost ? "\ue840" : "\ue718");
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

	private void RoundCorners()
	{
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			int value = 2;
			DwmSetWindowAttribute(handle, 33, ref value, 4);
		}
		catch
		{
		}
	}

	internal void RenderPrep(bool compact, bool onConv, bool tasks = false, string? conv = null)
	{
		_compact = compact;
		_onConv = onConv;
		if (compact)
		{
			Width = 320.0;
			Height = 540.0;
		}
		else
		{
			Width = 860.0;
			Height = 560.0;
		}
		RefreshMyAvatar();
		RefreshPeers();
		SwitchTo(conv ?? ((!onConv) ? "*" : (LanChat.Main?.Peers.FirstOrDefault()?.Id ?? "*")));
		_onConv = onConv;
		_syncingList = true;
		try
		{
			foreach (ListBoxItem item in (IEnumerable)PeerList.Items)
			{
				if (item.Tag is ConvRow convRow && convRow.Id == _conv)
				{
					PeerList.SelectedItem = item;
					break;
				}
			}
		}
		finally
		{
			_syncingList = false;
		}
		ApplyLayout();
		RefreshTasks();
		if (tasks)
		{
			ShowTab(tasks: true);
		}
		if (compact && !onConv)
		{
			ShowPeople();
		}
	}

	private void OnTasksChanged()
	{
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(RefreshTasks), Array.Empty<object>());
	}

	private void ShowTab(bool tasks)
	{
		if (_custTab)
		{
			LeaveCustomers();
		}
		if (tasks && !_tasksTab)
		{
			Telemetry.Log("module", "tasks");
		}
		_tasksTab = tasks;
		PeerList.Visibility = (tasks ? Visibility.Collapsed : Visibility.Visible);
		TasksHost.Visibility = ((!tasks) ? Visibility.Collapsed : Visibility.Visible);
		TabPeopleText.Foreground = (tasks ? ToolInk : Accent);
		TabPeopleText.FontWeight = (tasks ? FontWeights.Normal : FontWeights.SemiBold);
		TabTasksText.Foreground = (tasks ? Accent : ToolInk);
		TabTasksText.FontWeight = (tasks ? FontWeights.SemiBold : FontWeights.Normal);
		if (tasks)
		{
			RefreshTasks();
		}
	}

	private void AssignTo(string conv)
	{
		if (_compact)
		{
			ShowPeople();
		}
		ShowTab(tasks: true);
		if (_ntForm != null)
		{
			_ntForm.Visibility = Visibility.Visible;
		}
		FillWho();
		if (conv != "*")
		{
			foreach (ComboBoxItem item in _ntWho.Items.OfType<ComboBoxItem>())
			{
				if (item.Tag is string text && text == conv)
				{
					_ntWho.SelectedItem = item;
					break;
				}
			}
		}
		_ntTitle.Focus();
	}

	private void FillWho()
	{
		string text = ((_ntWho.SelectedItem as ComboBoxItem)?.Tag as string) ?? "";
		_ntWho.Items.Clear();
		_ntWho.Items.Add(new ComboBoxItem
		{
			Content = "Myself",
			Tag = (LanChat.Main?.SelfId ?? "")
		});
		foreach (ChatPeer item in LanChat.Main?.Peers ?? new List<ChatPeer>())
		{
			_ntWho.Items.Add(new ComboBoxItem
			{
				Content = ((item.Name.Length > 0) ? item.Name : ("PC " + item.Id.Substring(0, Math.Min(6, item.Id.Length)))) + (item.Online ? "" : "  (off — gets it when back)"),
				Tag = item.Id
			});
		}
		_ntWho.SelectedIndex = 0;
		foreach (ComboBoxItem item2 in _ntWho.Items.OfType<ComboBoxItem>())
		{
			if (item2.Tag is string text2 && text2 == text)
			{
				_ntWho.SelectedItem = item2;
				break;
			}
		}
	}

	private void BuildNewTaskForm()
	{
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "+  New task",
			Appearance = ControlAppearance.Secondary,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
			FontSize = 12.5,
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Cap("WHAT IS TO BE DONE"));
		stackPanel.Children.Add(_ntTitle);
		stackPanel.Children.Add(Cap("ASSIGN TO"));
		stackPanel.Children.Add(_ntWho);
		stackPanel.Children.Add(Cap("NOTE (OPTIONAL)"));
		stackPanel.Children.Add(_ntNote);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Cancel",
			Style = (Style)FindResource("DlgSecondary"),
			Height = 28.0,
			MinWidth = 70.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Wpf.Ui.Controls.Button button3 = new Wpf.Ui.Controls.Button
		{
			Content = "Assign",
			Style = (Style)FindResource("DlgPrimary"),
			Height = 28.0,
			MinWidth = 80.0
		};
		stackPanel2.Children.Add(button2);
		stackPanel2.Children.Add(button3);
		stackPanel.Children.Add(stackPanel2);
		_ntForm = new Border
		{
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 6.0, 10.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Visibility = Visibility.Collapsed,
			Child = stackPanel
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			bool flag = _ntForm.Visibility != Visibility.Visible;
			_ntForm.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				FillWho();
				_ntTitle.Focus();
			}
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			_ntForm.Visibility = Visibility.Collapsed;
			_ntTitle.Clear();
			_ntNote.Clear();
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			Submit();
		};
		_ntTitle.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				Submit();
				e.Handled = true;
			}
		};
		NewTaskBar.Children.Add(button);
		NewTaskBar.Children.Add(_ntForm);
		string[] array = new string[6] { "All time", "Today", "Yesterday", "Last 3 days", "Last 7 days", "Last 30 days" };
		foreach (string newItem in array)
		{
			_when.Items.Add(newItem);
		}
		array = new string[6] { "Open", "All", "Pending", "Under process", "Complete", "History" };
		foreach (string newItem2 in array)
		{
			_show.Items.Add(newItem2);
		}
		array = new string[4] { "Newest", "Oldest", "By person", "By status" };
		foreach (string newItem3 in array)
		{
			_sort.Items.Add(newItem3);
		}
		_when.SelectedIndex = 0;
		_show.SelectedIndex = 0;
		_sort.SelectedIndex = 0;
		_when.ToolTip = "Show tasks that moved in this period";
		_show.ToolTip = "Open = pending + under process. History = dismissed tasks.";
		_sort.ToolTip = "Order of the list";
		_search.ToolTip = "Search in titles, notes, names and the diary";
		_search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			RenderTasks();
		};
		_when.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			RenderTasks();
		};
		_show.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			RenderTasks();
		};
		_sort.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			RenderTasks();
		};
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		_when.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		_show.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		Grid.SetColumn(_when, 0);
		Grid.SetColumn(_show, 1);
		Grid.SetColumn(_sort, 2);
		grid.Children.Add(_when);
		grid.Children.Add(_show);
		grid.Children.Add(_sort);
		NewTaskBar.Children.Add(_search);
		NewTaskBar.Children.Add(grid);
		static System.Windows.Controls.TextBlock Cap(string t)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = t,
				FontSize = 10.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = Muted,
				Margin = new Thickness(1.0, 6.0, 0.0, 3.0)
			};
		}
		void Submit()
		{
			string text = _ntTitle.Text.Trim();
			if (text.Length == 0)
			{
				_ntTitle.Focus();
			}
			else if (_ntWho.SelectedItem is ComboBoxItem { Tag: string tag })
			{
				string toName = ((!(tag == LanChat.Main?.SelfId)) ? (LanChat.Main?.Peer(tag)?.Name ?? "PC") : (LanChat.Main?.SelfName ?? "me"));
				TaskStore.Create(text, _ntNote.Text, tag, toName);
				_ntTitle.Clear();
				_ntNote.Clear();
				_ntForm.Visibility = Visibility.Collapsed;
			}
		}
	}

	private bool InWhen(TaskItem t)
	{
		DateTime dateTime = t.UpdatedUtc.ToLocalTime();
		return _when.SelectedIndex switch
		{
			1 => dateTime.Date == DateTime.Today, 
			2 => dateTime.Date == DateTime.Today.AddDays(-1.0), 
			3 => dateTime >= DateTime.Now.AddDays(-3.0), 
			4 => dateTime >= DateTime.Now.AddDays(-7.0), 
			5 => dateTime >= DateTime.Now.AddDays(-30.0), 
			_ => true, 
		};
	}

	private bool InShow(TaskItem t)
	{
		return _show.SelectedIndex switch
		{
			0 => t.Status != "done", 
			2 => t.Status == "pending", 
			3 => t.Status == "inprogress", 
			4 => t.Status == "done", 
			_ => true, 
		};
	}

	private bool InSearch(TaskItem t)
	{
		string q = _search.Text.Trim();
		if (q.Length == 0)
		{
			return true;
		}
		if (!Has(t.Title, q) && !Has(t.Note, q) && !Has(t.FromName, q) && !Has(t.ToName, q))
		{
			return t.Entries?.Any((TaskEntry e) => Has(e.Text, q) || Has(e.FileName, q)) ?? false;
		}
		return true;
		static bool Has(string s, string value)
		{
			return s.Contains(value, StringComparison.OrdinalIgnoreCase);
		}
	}

	private IEnumerable<TaskItem> Sorted(IEnumerable<TaskItem> s, string me)
	{
		return _sort.SelectedIndex switch
		{
			1 => (IEnumerable<TaskItem>)s.OrderBy((TaskItem t) => t.UpdatedUtc), 
			2 => s.OrderBy((TaskItem t) => (!(t.FromId == me)) ? t.FromName : t.ToName, StringComparer.OrdinalIgnoreCase).ThenByDescending((TaskItem t) => t.UpdatedUtc), 
			3 => s.OrderBy(Rank).ThenByDescending((TaskItem t) => t.UpdatedUtc), 
			_ => s.OrderByDescending((TaskItem t) => t.UpdatedUtc), 
		};
		static int Rank(TaskItem t)
		{
			if (!(t.Status == "done"))
			{
				return (!(t.Status == "inprogress")) ? 1 : 0;
			}
			return 2;
		}
	}

	private void RefreshTasks()
	{
		int num = TaskStore.OpenForMe();
		TaskBadge.Visibility = ((num <= 0) ? Visibility.Collapsed : Visibility.Visible);
		TaskBadgeText.Text = ((num > 99) ? "99+" : num.ToString());
		if (_tasksTab)
		{
			RenderTasks();
		}
	}

	private void RenderTasks()
	{
		TaskSections.Children.Clear();
		string me = LanChat.Main?.SelfId ?? "";
		bool hi = HelpText.Hi;
		List<TaskItem> source = TaskStore.All();
		bool historyMode = _show.SelectedIndex == 5;
		bool flag = _search.Text.Trim().Length > 0 || _when.SelectedIndex > 0 || _show.SelectedIndex != 0;
		List<TaskItem> list = source.Where((TaskItem t) => t.Dismissed == historyMode && InWhen(t) && InShow(t) && InSearch(t)).ToList();
		List<TaskItem> items = list.Where((TaskItem t) => t.ToId == me && t.FromId != me).ToList();
		List<TaskItem> items2 = list.Where((TaskItem t) => t.FromId == me && t.ToId != me).ToList();
		List<TaskItem> items3 = list.Where((TaskItem t) => t.FromId == me && t.ToId == me).ToList();
		int num = Enumerable.Count(source, (TaskItem t) => t.Dismissed);
		Section(hi ? "म\u0947र\u0947 ल\u093fए" : "FOR ME", items, "forme");
		Section(hi ? "म\u0948\u0902न\u0947 द\u093fए" : "I ASSIGNED", items2, "gave");
		Section(hi ? "म\u0947र\u0947 अपन\u0947" : "MY OWN", items3, "own");
		if (list.Count == 0)
		{
			TaskSections.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = ((!flag) ? (hi ? "अभ\u0940 क\u094bई ट\u093eस\u094dक नह\u0940\u0902। “+ New task” दब\u093eए\u0901, य\u093e क\u093fस\u0940 क\u0940 च\u0948ट ख\u094bलकर ऊपर च\u0947कल\u093fस\u094dट बटन स\u0947 उस\u0947 क\u093eम द\u0947\u0902।" : "No tasks yet. Press “+ New task”, or open someone's chat and use the checklist button to hand them a job.") : (hi ? "इस ख\u094bज / फ\u093c\u093fल\u094dटर म\u0947\u0902 क\u0941छ नह\u0940\u0902। ऊपर “All time” और “All” च\u0941नकर सब द\u0947ख\u0947\u0902।" : "Nothing matches this search or filter. Pick “All time” and “All” above to see everything.")),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Foreground = Muted,
				Margin = new Thickness(2.0, 6.0, 2.0, 6.0)
			});
		}
		else if (!historyMode && num > 0)
		{
			TaskSections.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = (hi ? "प\u0941र\u093eन\u0947 (dismiss क\u093fए) ट\u093eस\u094dक: " : "Dismissed tasks: ") + num + (hi ? " — ऊपर “History” च\u0941न\u0947\u0902" : " — choose “History” above to see them"),
				FontSize = 10.5,
				Foreground = Muted,
				Margin = new Thickness(2.0, 8.0, 2.0, 0.0),
				TextWrapping = TextWrapping.Wrap
			});
		}
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 10.5,
			Foreground = Muted,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(2.0, 12.0, 2.0, 4.0)
		};
		string text;
		if (TaskCloud.Enabled)
		{
			text = ((TaskCloud.Status.Length > 0) ? TaskCloud.Status : "Backing up to your PrintJi cloud…");
		}
		else
		{
			text = "Cloud backup of tasks runs on an active licence.";
		}
		textBlock.Inlines.Add(new Run("☁ " + text + "  "));
		if (TaskCloud.Enabled)
		{
			Hyperlink hyperlink = new Hyperlink(new Run(hi ? "क\u094dल\u093eउड स\u0947 व\u093eपस ल\u093eए\u0901" : "Restore from cloud"))
			{
				Foreground = Accent,
				TextDecorations = null
			};
			hyperlink.ToolTip = "Pull the shop's tasks from the cloud — after a reinstall, or if something looks missing";
			hyperlink.Click += (object _, RoutedEventArgs _) =>
			{
				TaskCloud.PullNow();
			};
			textBlock.Inlines.Add(hyperlink);
		}
		TaskSections.Children.Add(textBlock);
		void Section(string title, List<TaskItem> list2, string kind)
		{
			if (list2.Count == 0)
			{
				return;
			}
			TaskSections.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = title + " · " + list2.Count,
				FontSize = 10.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = Muted,
				Margin = new Thickness(1.0, 6.0, 0.0, 5.0)
			});
			foreach (TaskItem item in Sorted(list2, me).Take(300))
			{
				TaskSections.Children.Add(TaskCard(item, kind, historyMode));
			}
		}
	}

	private static string Ago(DateTime utc)
	{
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

	private UIElement TaskCard(TaskItem t, string kind, bool readOnly)
	{
		bool flag = t.Status == "done";
		StackPanel stackPanel = new StackPanel();
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = t.Title,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			Foreground = (readOnly ? Muted : Ink)
		};
		if (flag)
		{
			textBlock.TextDecorations = TextDecorations.Strikethrough;
		}
		stackPanel.Children.Add(textBlock);
		string text;
		if (kind == "forme")
		{
			text = "from " + ((t.FromName.Length > 0) ? t.FromName : "PC");
		}
		else
		{
			text = ((!(kind == "gave")) ? "my own" : ("to " + ((t.ToName.Length > 0) ? t.ToName : "PC")));
		}
		string text2 = text;
		UIElementCollection children = stackPanel.Children;
		System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock();
		string text3 = Ago(t.CreatedUtc);
		string text4;
		if (flag)
		{
			DateTime? doneUtc = t.DoneUtc;
			if (doneUtc.HasValue)
			{
				DateTime valueOrDefault = doneUtc.GetValueOrDefault();
				text4 = " · ✓ " + Ago(valueOrDefault);
				goto IL_0155;
			}
		}
		text4 = "";
		goto IL_0155;
		IL_0155:
		textBlock2.Text = text2 + " · " + text3 + text4;
		textBlock2.FontSize = 10.5;
		textBlock2.Foreground = Muted;
		textBlock2.Margin = new Thickness(0.0, 1.0, 0.0, 0.0);
		children.Add(textBlock2);
		if (t.Note.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = t.Note,
				FontSize = 11.5,
				Foreground = ToolInk,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
		}
		if (!readOnly)
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 7.0, 0.0, 0.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal
			};
			(string, string)[] array = new (string, string)[3]
			{
				("pending", "Pending"),
				("inprogress", "Under process"),
				("done", "Complete")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string st = tuple.Item1;
				string item = tuple.Item2;
				bool flag2 = t.Status == st;
				Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
				{
					Content = item,
					FontSize = 10.5,
					Padding = new Thickness(8.0, 1.0, 8.0, 1.0),
					Margin = new Thickness(0.0, 0.0, 4.0, 0.0),
					Appearance = ((!flag2) ? ControlAppearance.Secondary : ControlAppearance.Primary),
					ToolTip = (flag2 ? "Current status" : ("Mark as " + item.ToLowerInvariant())),
					Focusable = !flag2
				};
				string id = t.Id;
				if (!flag2)
				{
					button.Click += (object _, RoutedEventArgs _) =>
					{
						TaskStore.SetStatus(id, st);
					};
				}
				stackPanel2.Children.Add(button);
			}
			grid.Children.Add(stackPanel2);
			if (flag)
			{
				System.Windows.Controls.TextBlock textBlock3 = new System.Windows.Controls.TextBlock
				{
					FontSize = 11.0,
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
				};
				Hyperlink hyperlink = new Hyperlink(new Run("Dismiss"))
				{
					Foreground = Accent,
					TextDecorations = null
				};
				string id2 = t.Id;
				hyperlink.Click += (object _, RoutedEventArgs _) =>
				{
					TaskStore.Dismiss(id2);
				};
				textBlock3.Inlines.Add(hyperlink);
				Grid.SetColumn(textBlock3, 1);
				grid.Children.Add(textBlock3);
			}
			stackPanel.Children.Add(grid);
		}
		else
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = TaskStore.Label(t.Status),
				FontSize = 10.5,
				Foreground = Muted,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
		}
		int num = t.Entries?.Count ?? 0;
		bool flag3 = _expanded.Contains(t.Id);
		System.Windows.Controls.TextBlock textBlock4 = new System.Windows.Controls.TextBlock
		{
			FontSize = 11.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		Hyperlink hyperlink2 = new Hyperlink(new Run((flag3 ? "▾ " : "▸ ") + ((num == 0) ? "Notes & files" : $"Notes & files ({num})")))
		{
			Foreground = Accent,
			TextDecorations = null
		};
		string tid = t.Id;
		hyperlink2.Click += (object _, RoutedEventArgs _) =>
		{
			if (!_expanded.Add(tid))
			{
				_expanded.Remove(tid);
			}
			RenderTasks();
		};
		textBlock4.Inlines.Add(hyperlink2);
		stackPanel.Children.Add(textBlock4);
		if (flag3)
		{
			stackPanel.Children.Add(Diary(t, readOnly));
		}
		string text5 = string.Join("\n", t.Log.Select((TaskLog l) => $"{l.AtUtc.ToLocalTime():d MMM HH:mm}  {((l.ByName.Length > 0) ? l.ByName : "PC")}: {((l.Status == "created") ? "assigned" : TaskStore.Label(l.Status).ToLowerInvariant())}"));
		return new Border
		{
			Background = (readOnly ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)) : System.Windows.Media.Brushes.White),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			ToolTip = ((text5.Length > 0) ? text5 : null),
			Child = stackPanel
		};
	}

	private UIElement Diary(TaskItem t, bool readOnly)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		foreach (TaskEntry e in (t.Entries ?? new List<TaskEntry>()).OrderBy((TaskEntry x) => x.AtUtc))
		{
			StackPanel stackPanel2 = new StackPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = ((e.ByName.Length > 0) ? e.ByName : "PC") + " · " + e.AtUtc.ToLocalTime().ToString("d MMM HH:mm"),
				FontSize = 10.0,
				Foreground = Muted
			});
			if (e.FileName.Length > 0)
			{
				StackPanel stackPanel3 = new StackPanel
				{
					Orientation = System.Windows.Controls.Orientation.Horizontal
				};
				System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
				{
					FontSize = 12.0,
					Foreground = Ink,
					VerticalAlignment = VerticalAlignment.Center,
					TextTrimming = TextTrimming.CharacterEllipsis,
					MaxWidth = 200.0
				};
				textBlock.Inlines.Add(new Run("\ud83d\udcce " + e.FileName)
				{
					FontWeight = FontWeights.SemiBold
				});
				textBlock.Inlines.Add(new Run("  " + Human(e.Size))
				{
					FontSize = 10.5,
					Foreground = Muted
				});
				stackPanel3.Children.Add(textBlock);
				bool flag = File.Exists(TaskStore.LocalPath(t.Id, e));
				string text;
				if (flag)
				{
					text = "";
				}
				else if (TaskCloud.IsUploading(e.Id))
				{
					text = "uploading…";
				}
				else
				{
					text = (e.Stored ? "in the cloud" : "on its way");
				}
				if (text.Length > 0)
				{
					stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
					{
						Text = "  " + text,
						FontSize = 10.5,
						Foreground = Muted,
						VerticalAlignment = VerticalAlignment.Center
					});
				}
				stackPanel2.Children.Add(stackPanel3);
				StackPanel stackPanel4 = new StackPanel
				{
					Orientation = System.Windows.Controls.Orientation.Horizontal,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
				};
				Wpf.Ui.Controls.Button button = Small(flag ? "Open" : "Download & open");
				button.Click += (object _, RoutedEventArgs _) =>
				{
					OpenEntry(t, e, reveal: false);
				};
				Wpf.Ui.Controls.Button button2 = Small("Show in folder");
				button2.Click += (object _, RoutedEventArgs _) =>
				{
					OpenEntry(t, e, reveal: true);
				};
				if (flag || e.Stored)
				{
					if (!ChatHub.IsDangerous(e.FileName))
					{
						stackPanel4.Children.Add(button);
					}
					stackPanel4.Children.Add(button2);
				}
				stackPanel2.Children.Add(stackPanel4);
				if (e.Text.Length > 0)
				{
					stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
					{
						Text = e.Text,
						FontSize = 12.0,
						Foreground = Ink,
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
					});
				}
			}
			else
			{
				stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = e.Text,
					FontSize = 12.0,
					Foreground = Ink,
					TextWrapping = TextWrapping.Wrap
				});
			}
			stackPanel.Children.Add(stackPanel2);
		}
		List<TaskEntry> entries = t.Entries;
		if (entries == null || entries.Count == 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Nothing here yet — a note, a file or a screenshot keeps the story with the job.",
				FontSize = 11.0,
				Foreground = Muted,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			});
		}
		if (!readOnly)
		{
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			Wpf.Ui.Controls.TextBox note = new Wpf.Ui.Controls.TextBox
			{
				PlaceholderText = "Add a note… Enter",
				FontSize = 12.0,
				MaxLength = 2000
			};
			string tid = t.Id;
			note.KeyDown += (object _, System.Windows.Input.KeyEventArgs ev) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Invalid comparison between Unknown and I4
				if ((int)ev.Key == 6 && note.Text.Trim().Length > 0)
				{
					TaskStore.AddNote(tid, note.Text);
					note.Text = "";
					ev.Handled = true;
				}
			};
			System.Windows.Controls.Button button3 = new System.Windows.Controls.Button
			{
				Style = (Style)FindResource("ToolBtn"),
				ToolTip = "Attach a file — PDF, photo, CorelDRAW, anything",
				Content = new System.Windows.Controls.TextBlock
				{
					Style = (Style)FindResource("ToolGlyph"),
					Text = "\ue723"
				}
			};
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
				{
					Title = "Attach to the task",
					Filter = "All files (*.*)|*.*",
					Multiselect = true
				};
				if (openFileDialog.ShowDialog(this) == true)
				{
					string[] fileNames = openFileDialog.FileNames;
					foreach (string text2 in fileNames)
					{
						if (TaskStore.AddAttachment(tid, text2) == null)
						{
							PromptWindow.Info(this, "Attachment", "\"" + System.IO.Path.GetFileName(text2) + "\" could not be attached (100 MB per file).");
						}
					}
				}
			};
			System.Windows.Controls.Button button4 = new System.Windows.Controls.Button
			{
				Style = (Style)FindResource("ToolBtn"),
				ToolTip = "Paste the screenshot on the clipboard (Win+Shift+S, then this button)",
				Content = new System.Windows.Controls.TextBlock
				{
					Style = (Style)FindResource("ToolGlyph"),
					Text = "\ue722"
				}
			};
			button4.Click += (object _, RoutedEventArgs _) =>
			{
				string text2 = SaveClipboardImage(TaskStore.FilesDir(tid));
				if (text2 == null)
				{
					PromptWindow.Info(this, "Screenshot", "No picture on the clipboard. Take one with Win+Shift+S, then press this button.");
					return;
				}
				TaskStore.AddAttachment(tid, text2);
				try
				{
					File.Delete(text2);
				}
				catch
				{
				}
			};
			Grid.SetColumn(button3, 1);
			Grid.SetColumn(button4, 2);
			grid.Children.Add(note);
			grid.Children.Add(button3);
			grid.Children.Add(button4);
			stackPanel.Children.Add(grid);
		}
		return stackPanel;
		static Wpf.Ui.Controls.Button Small(string content)
		{
			return new Wpf.Ui.Controls.Button
			{
				Content = content,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(8.0, 1.0, 8.0, 1.0),
				FontSize = 11.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			};
		}
	}

	private static string Human(long b)
	{
		if (b >= 1024)
		{
			if (b < 1048576)
			{
				return $"{(double)b / 1024.0:0.#} KB";
			}
			return $"{(double)b / 1048576.0:0.#} MB";
		}
		return b + " B";
	}

	internal static string? SaveClipboardImage(string dir)
	{
		Exception ex = null;
		for (int i = 0; i < 3; i++)
		{
			try
			{
				byte[] array = null;
				System.Windows.IDataObject dataObject = System.Windows.Clipboard.GetDataObject();
				if (dataObject != null && dataObject.GetDataPresent("PNG") && dataObject.GetData("PNG") is Stream stream)
				{
					using MemoryStream memoryStream = new MemoryStream();
					stream.CopyTo(memoryStream);
					if (memoryStream.Length > 8)
					{
						array = memoryStream.ToArray();
					}
				}
				if (array == null)
				{
					BitmapSource bitmapSource = null;
					try
					{
						if (System.Windows.Clipboard.ContainsImage())
						{
							bitmapSource = System.Windows.Clipboard.GetImage();
						}
					}
					catch
					{
					}
					if (bitmapSource != null)
					{
						PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
						pngBitmapEncoder.Frames.Add(BitmapFrame.Create(bitmapSource));
						using MemoryStream memoryStream2 = new MemoryStream();
						pngBitmapEncoder.Save(memoryStream2);
						array = memoryStream2.ToArray();
					}
					else
					{
						using System.Drawing.Image image = System.Windows.Forms.Clipboard.GetImage();
						if (image != null)
						{
							using MemoryStream memoryStream3 = new MemoryStream();
							image.Save(memoryStream3, ImageFormat.Png);
							array = memoryStream3.ToArray();
						}
					}
				}
				if (array == null)
				{
					return null;
				}
				Directory.CreateDirectory(dir);
				string text = System.IO.Path.Combine(dir, "screenshot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
				File.WriteAllBytes(text, array);
				return text;
			}
			catch (Exception ex2)
			{
				ex = ex2;
				Thread.Sleep(80);
			}
		}
		ChatHub.PasteLog("save failed: " + ex);
		return null;
	}

	internal static bool IsImageName(string name)
	{
		switch (System.IO.Path.GetExtension(name).ToLowerInvariant())
		{
		case ".png":
		case ".jpg":
		case ".jpeg":
		case ".bmp":
		case ".gif":
		case ".webp":
			return true;
		default:
			return false;
		}
	}

	internal static FrameworkElement? Picture(string path, double maxW, double maxH)
	{
		try
		{
			if (!IsImageName(path) || !QuickPath.FileExists(path))
			{
				return null;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
			bitmapImage.DecodePixelWidth = (int)(maxW * 2.0);
			bitmapImage.UriSource = new Uri(path);
			bitmapImage.EndInit();
			((Freezable)bitmapImage).Freeze();
			System.Windows.Controls.Image image = new System.Windows.Controls.Image
			{
				Source = bitmapImage,
				Stretch = Stretch.Uniform,
				MaxWidth = maxW,
				MaxHeight = maxH
			};
			RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
			return new Border
			{
				CornerRadius = new CornerRadius(6.0),
				ClipToBounds = true,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(34, 0, 0, 0)),
				BorderThickness = new Thickness(1.0),
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 242, 244)),
				Child = image
			};
		}
		catch
		{
			return null;
		}
	}

	private void OpenEntry(TaskItem t, TaskEntry e, bool reveal)
	{
		string path = TaskStore.LocalPath(t.Id, e);
		if (File.Exists(path))
		{
			Launch(path, reveal);
			return;
		}
		if (!e.Stored)
		{
			PromptWindow.Info(this, "Attachment", "This file is still on its way to the cloud from the other PC. Try again in a moment.");
			return;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			string p = TaskCloud.Download(t.Id, e);
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (p == null)
				{
					PromptWindow.Info(this, "Attachment", "Could not fetch it from the cloud — check the internet and try again.");
				}
				else
				{
					Launch(p, reveal);
					if (_tasksTab)
					{
						RenderTasks();
					}
				}
			}), Array.Empty<object>());
		});
	}

	private static void Launch(string path, bool reveal)
	{
		try
		{
			if (reveal || ChatHub.IsDangerous(path))
			{
				Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
				{
					UseShellExecute = true
				});
			}
			else
			{
				Process.Start(new ProcessStartInfo(path)
				{
					UseShellExecute = true
				});
			}
		}
		catch
		{
		}
	}

	private void OnLangChanged()
	{
		HelpText.ApplyTips((DependencyObject)(object)this, "chat");
		ApplyLayout();
	}

	private void SetCompact(bool compact, bool resize)
	{
		_compact = compact;
		AppSettings appSettings = AppSettingsStore.Load();
		appSettings.ChatCompact = compact;
		AppSettingsStore.Save(appSettings);
		if (resize)
		{
			WindowState = WindowState.Normal;
			if (compact)
			{
				MinWidth = 280.0;
				MinHeight = 400.0;
				Width = 320.0;
				Height = 540.0;
			}
			else
			{
				MinWidth = 640.0;
				MinHeight = 440.0;
				Width = Math.Max(Width, 860.0);
				Height = Math.Max(Height, 560.0);
			}
		}
		if (!compact)
		{
			_onConv = true;
		}
		ApplyLayout();
	}

	private void ShowPeople()
	{
		_onConv = false;
		_syncingList = true;
		try
		{
			PeerList.SelectedItem = null;
		}
		finally
		{
			_syncingList = false;
		}
		ApplyLayout();
	}

	private void ShowConversation()
	{
		_onConv = true;
		LanChat.Main?.MarkRead(_conv);
		ApplyLayout();
		InputBox.Focus();
	}

	private void ApplyLayout()
	{
		bool hi = HelpText.Hi;
		if (_compact)
		{
			MinWidth = 280.0;
			PeopleBorder.Visibility = (_onConv ? Visibility.Collapsed : Visibility.Visible);
			PeopleCol.Width = (_onConv ? new GridLength(0.0) : new GridLength(1.0, GridUnitType.Star));
			ConvGrid.Visibility = ((!_onConv) ? Visibility.Collapsed : Visibility.Visible);
			ConvCol.Width = (_onConv ? new GridLength(1.0, GridUnitType.Star) : new GridLength(0.0));
			FilesPanel.Visibility = Visibility.Collapsed;
			BackBtn.Visibility = Visibility.Visible;
			FilesBtn.Visibility = Visibility.Collapsed;
			InboxBtn.Visibility = Visibility.Collapsed;
			SecBtnText.Visibility = Visibility.Collapsed;
			ModeGlyph.Text = "\ue70e";
			ModeBtnText.Text = (hi ? "ज\u093c\u094dय\u093eद\u093e व\u093fकल\u094dप" : "More details");
		}
		else
		{
			MinWidth = 640.0;
			PeopleBorder.Visibility = Visibility.Visible;
			PeopleCol.Width = new GridLength(232.0);
			ConvGrid.Visibility = Visibility.Visible;
			ConvCol.Width = new GridLength(1.0, GridUnitType.Star);
			FilesPanel.Visibility = ((!_filesWanted) ? Visibility.Collapsed : Visibility.Visible);
			FilesBtnText.Foreground = (_filesWanted ? Accent : ToolInk);
			BackBtn.Visibility = Visibility.Collapsed;
			FilesBtn.Visibility = Visibility.Visible;
			InboxBtn.Visibility = Visibility.Visible;
			SecBtnText.Visibility = Visibility.Visible;
			ModeGlyph.Text = "\ue70d";
			ModeBtnText.Text = (hi ? "कम व\u093fकल\u094dप" : "Fewer details");
		}
		LanChat? main = LanChat.Main;
		int value = ((main != null) ? Enumerable.Count(main.Peers, (ChatPeer p) => p.Online) : 0);
		int num = LanChat.Main?.Peers.Count ?? 0;
		System.Windows.Controls.TextBlock footStatus = FootStatus;
		string text;
		if (num != 0)
		{
			text = (hi ? $"{value} / {num} ऑनल\u093eइन" : $"{value} of {num} online");
		}
		else
		{
			text = (hi ? "अभ\u0940 स\u093fर\u094dफ\u093c यह PC" : "only this PC so far");
		}
		footStatus.Text = text;
		MyStatus.Text = (hi ? "ऑनल\u093eइन" : "online");
		UpdateHeader();
		if (FilesPanel.Visibility == Visibility.Visible)
		{
			RefreshFiles();
		}
		ApplyCustomerLayout();
	}

	private void SaveName()
	{
		string text = NameBox.Text.Trim();
		if (text.Length != 0 && LanChat.Main != null && !(text == LanChat.Main.SelfName))
		{
			LanChat.Main.SelfName = text;
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.ChatName = text;
			AppSettingsStore.Save(appSettings);
			RefreshMyAvatar();
		}
	}

	private static string Initials(string name)
	{
		string[] array = (from w in name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
			select new string(w.Where(char.IsLetterOrDigit).ToArray()) into w
			where w.Length > 0
			select w).ToArray();
		if (array.Length == 0)
		{
			return "?";
		}
		string text = char.ToUpperInvariant(array[0][0]).ToString();
		if (array.Length > 1)
		{
			text += char.ToUpperInvariant(array[^1][0]);
		}
		return text;
	}

	internal static FrameworkElement AvatarVisual(double size, string name, string? imagePath, string colorSeed, bool? online = null)
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		Border border = new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius(size / 2.0),
			Clip = new EllipseGeometry(new Point(size / 2.0, size / 2.0), size / 2.0, size / 2.0)
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)border, BitmapScalingMode.HighQuality);
		if (imagePath != null && File.Exists(imagePath))
		{
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
				bitmapImage.UriSource = new Uri(imagePath);
				bitmapImage.EndInit();
				border.Background = new ImageBrush(bitmapImage)
				{
					Stretch = Stretch.UniformToFill
				};
			}
			catch
			{
			}
		}
		if (border.Background == null)
		{
			int num = 0;
			foreach (char c in colorSeed)
			{
				num = (num + c) % AvColors.Length;
			}
			border.Background = new SolidColorBrush(AvColors[num]);
			border.Child = new System.Windows.Controls.TextBlock
			{
				Text = Initials(name),
				Foreground = System.Windows.Media.Brushes.White,
				FontSize = Math.Max(10.0, size * 0.38),
				FontWeight = FontWeights.SemiBold,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
		if (!online.HasValue)
		{
			return border;
		}
		return new Grid
		{
			Width = size,
			Height = size,
			Children = 
			{
				(UIElement)border,
				(UIElement)new Ellipse
				{
					Width = 10.0,
					Height = 10.0,
					HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
					VerticalAlignment = VerticalAlignment.Bottom,
					Fill = new SolidColorBrush(online.Value ? System.Windows.Media.Color.FromRgb(48, 209, 88) : System.Windows.Media.Color.FromRgb(176, 176, 181)),
					Stroke = System.Windows.Media.Brushes.White,
					StrokeThickness = 1.5
				}
			}
		};
	}

	private void RefreshMyAvatar()
	{
		string name = ((NameBox.Text.Trim().Length > 0) ? NameBox.Text.Trim() : "?");
		MyAvatarHost.Child = AvatarVisual(44.0, name, File.Exists(ChatHub.MyAvatarPath) ? ChatHub.MyAvatarPath : null, LanChat.Main?.SelfId ?? "me");
	}

	private void PickAvatar()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Title = "Choose your photo",
			Filter = "Pictures (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
		};
		if (openFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		try
		{
			byte[] array = MakeAvatar(openFileDialog.FileName);
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ChatHub.MyAvatarPath));
			File.WriteAllBytes(ChatHub.MyAvatarPath, array);
			LanChat.Main?.SetAvatar(array);
			RefreshMyAvatar();
		}
		catch
		{
			PromptWindow.Info(this, "Photo", "That picture could not be read — try a JPG or PNG.");
		}
	}

	private static byte[] MakeAvatar(string file)
	{
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		BitmapSource bitmapSource = Upright(BitmapFrame.Create(new Uri(file), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad));
		int num = Math.Min(bitmapSource.PixelWidth, bitmapSource.PixelHeight);
		CroppedBitmap source = new CroppedBitmap(bitmapSource, new Int32Rect((bitmapSource.PixelWidth - num) / 2, (bitmapSource.PixelHeight - num) / 2, num, num));
		double num2 = Math.Min(1.0, 160.0 / (double)num);
		TransformedBitmap source2 = new TransformedBitmap(source, new ScaleTransform(num2, num2));
		JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
		{
			QualityLevel = 82
		};
		jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(source2));
		using MemoryStream memoryStream = new MemoryStream();
		jpegBitmapEncoder.Save(memoryStream);
		return memoryStream.ToArray();
	}

	internal static BitmapSource Upright(BitmapFrame frame)
	{
		int num = 1;
		try
		{
			if (frame.Metadata is BitmapMetadata bitmapMetadata && bitmapMetadata.GetQuery("System.Photo.Orientation") is ushort num2)
			{
				num = num2;
			}
		}
		catch
		{
		}
		if ((num < 2 || num > 8) ? true : false)
		{
			return frame;
		}
		TransformGroup transformGroup = new TransformGroup();
		switch (num)
		{
		case 2:
			transformGroup.Children.Add(new ScaleTransform(-1.0, 1.0));
			break;
		case 3:
			transformGroup.Children.Add(new RotateTransform(180.0));
			break;
		case 4:
			transformGroup.Children.Add(new ScaleTransform(1.0, -1.0));
			break;
		case 5:
			transformGroup.Children.Add(new ScaleTransform(-1.0, 1.0));
			transformGroup.Children.Add(new RotateTransform(90.0));
			break;
		case 6:
			transformGroup.Children.Add(new RotateTransform(90.0));
			break;
		case 7:
			transformGroup.Children.Add(new ScaleTransform(-1.0, 1.0));
			transformGroup.Children.Add(new RotateTransform(270.0));
			break;
		case 8:
			transformGroup.Children.Add(new RotateTransform(270.0));
			break;
		}
		TransformedBitmap transformedBitmap = new TransformedBitmap(frame, transformGroup);
		((Freezable)transformedBitmap).Freeze();
		return transformedBitmap;
	}

	private void RefreshPeers()
	{
		LanChat main = LanChat.Main;
		if (main == null)
		{
			return;
		}
		List<ChatPeer> peers = main.Peers;
		foreach (ChatPeer p in peers)
		{
			ConvRow convRow = _rows.FirstOrDefault((ConvRow r) => r.Id == p.Id);
			if (convRow == null)
			{
				List<ConvRow> rows = _rows;
				ConvRow convRow2 = new ConvRow
				{
					Id = p.Id
				};
				convRow = convRow2;
				rows.Add(convRow2);
			}
			convRow.Name = ((p.Name.Length > 0) ? p.Name : ("PC " + p.Id.Substring(0, Math.Min(6, p.Id.Length))));
			convRow.Online = p.Online;
			convRow.Remote = p.Online && !p.LanOnline;
			convRow.SeenAny = p.SeenAnyUtc;
			convRow.E2E = p.E2E;
			convRow.KeyChanged = p.KeyChanged;
		}
		if (_rows.RemoveAll((ConvRow r) => r.Id != "*" && peers.All((ChatPeer chatPeer) => chatPeer.Id != r.Id)) > 0 && _conv.Length > 0 && _conv != "*" && peers.All((ChatPeer chatPeer) => chatPeer.Id != _conv))
		{
			if (_compact)
			{
				ShowPeople();
			}
			SwitchTo(main.RoomVisible ? "*" : (peers.FirstOrDefault()?.Id ?? "*"));
		}
		string conv = _conv;
		_syncingList = true;
		try
		{
			PeerList.Items.Clear();
			if (main.RoomVisible && Wanted("Everyone"))
			{
				PeerList.Items.Add(RowItem(new ConvRow
				{
					Id = "*",
					Name = "Everyone",
					Online = true
				}));
			}
			foreach (ConvRow item in (from r in _rows
				where r.Id != "*" && Wanted(r.Name)
				orderby r.Online descending, r.SeenAny descending
				select r).ThenBy((ConvRow r) => r.Name, StringComparer.OrdinalIgnoreCase))
			{
				PeerList.Items.Add(RowItem(item));
			}
			if (main.Peers.Count == 0 && _peopleQuery.Length == 0)
			{
				PeerList.Items.Add(EmptyShopNote());
			}
			else if (PeerList.Items.Count == 0)
			{
				PeerList.Items.Add(new ListBoxItem
				{
					IsEnabled = false,
					Focusable = false,
					Content = new System.Windows.Controls.TextBlock
					{
						Text = (HelpText.Hi ? ("“" + _peopleQuery + "” न\u093eम क\u093e क\u094bई नह\u0940\u0902 म\u093fल\u093e") : ("Nobody called “" + _peopleQuery + "”")),
						FontSize = 12.0,
						Foreground = Muted,
						Margin = new Thickness(6.0, 10.0, 6.0, 0.0),
						TextWrapping = TextWrapping.Wrap
					}
				});
			}
			if (!_compact || _onConv)
			{
				foreach (ListBoxItem item2 in (IEnumerable)PeerList.Items)
				{
					if (item2.Tag is ConvRow convRow3 && convRow3.Id == conv)
					{
						PeerList.SelectedItem = item2;
						break;
					}
				}
			}
		}
		finally
		{
			_syncingList = false;
		}
		UpdateHeader();
		Border ntForm = _ntForm;
		if (ntForm != null && ntForm.Visibility == Visibility.Visible)
		{
			FillWho();
		}
		if (IsLoaded)
		{
			bool hi = HelpText.Hi;
			int value = Enumerable.Count(main.Peers, (ChatPeer chatPeer) => chatPeer.Online);
			int count = main.Peers.Count;
			System.Windows.Controls.TextBlock footStatus = FootStatus;
			string text;
			if (count != 0)
			{
				text = (hi ? $"{value} / {count} ऑनल\u093eइन" : $"{value} of {count} online");
			}
			else
			{
				text = (hi ? "अभ\u0940 स\u093fर\u094dफ\u093c यह PC" : "only this PC so far");
			}
			footStatus.Text = text;
		}
		bool Wanted(string name)
		{
			if (_peopleQuery.Length != 0)
			{
				return name.Contains(_peopleQuery, StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	public void SwitchToConv(string conv)
	{
		if (conv != "*" && LanChat.Main?.Peer(conv) == null)
		{
			return;
		}
		RefreshPeers();
		SwitchTo(conv);
		foreach (ListBoxItem item in (IEnumerable)PeerList.Items)
		{
			if (item.Tag is ConvRow convRow && convRow.Id == conv)
			{
				PeerList.SelectedItem = item;
				break;
			}
		}
		if (_compact)
		{
			ShowConversation();
		}
	}

	private static int UnreadOf(string id)
	{
		return LanChat.Main?.Unread(id) ?? 0;
	}

	private ListBoxItem EmptyShopNote()
	{
		bool hi = HelpText.Hi;
		Border border = new Border
		{
			Margin = new Thickness(4.0, 10.0, 4.0, 0.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 11.0),
			CornerRadius = new CornerRadius(8.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
			BorderThickness = new Thickness(1.0)
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (hi ? "अभ\u0940 स\u093fर\u094dफ\u093c यह PC" : "Only this PC so far"),
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (hi ? "द\u0941क\u093eन क\u0947 द\u0942सर\u0947 PC पर इस\u0940 serial स\u0947 PrintJi ख\u094bल\u0947\u0902 — व\u0947 यह\u093e\u0901 अपन\u0947 आप आ ज\u093eए\u0901ग\u0947, इस\u0940 न\u0947टवर\u094dक पर य\u093e इ\u0902टरन\u0947ट स\u0947। एक ब\u093eर द\u093fख\u0947, त\u094b PC ब\u0902द ह\u094bन\u0947 पर भ\u0940 ल\u093fस\u094dट म\u0947\u0902 रहत\u0947 ह\u0948\u0902।" : "Open PrintJi on the other PCs of your shop with this same serial — they appear here by themselves, on this network or over the internet. Once seen, a PC stays on the list even when it is switched off."),
			FontSize = 11.0,
			TextWrapping = TextWrapping.Wrap,
			Foreground = Muted,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		border.Child = stackPanel;
		return new ListBoxItem
		{
			Content = border,
			IsHitTestVisible = false,
			Focusable = false
		};
	}

	private ListBoxItem RowItem(ConvRow r)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		FrameworkElement frameworkElement = AvatarVisual(36.0, r.Name, (r.Id == "*") ? null : LanChat.Main?.AvatarPathOf(r.Id), r.Id, (r.Id == "*") ? ((bool?)null) : new bool?(r.Online));
		frameworkElement.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		Grid.SetColumn(frameworkElement, 0);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Foreground = Ink
		};
		textBlock.Inlines.Add(new Run(r.Name));
		if (r.Remote)
		{
			textBlock.Inlines.Add(new Run("  · internet")
			{
				FontSize = 11.0,
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary")
			});
		}
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(textBlock);
		(string Text, DateTime At) tuple = LastLineOf(r.Id);
		string item = tuple.Text;
		DateTime item2 = tuple.At;
		string text = (((_compact && !_onConv) || r.Id != _conv) ? ChatDraftLine(r.Id) : "");
		if (text.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			textBlock2.Inlines.Add(new Run("Draft: ")
			{
				Foreground = DraftInk,
				FontWeight = FontWeights.SemiBold
			});
			textBlock2.Inlines.Add(new Run(text)
			{
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary")
			});
			stackPanel.Children.Add(textBlock2);
		}
		else if (r.Id != "*" && r.KeyChanged)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "⚠ security code changed",
				FontSize = 11.0,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 106, 0))
			});
		}
		else if (item.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = item,
				FontSize = 11.0,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis,
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary"),
				ToolTip = ((r.Id == "*") ? null : (r.Online ? "online" : ((r.SeenAny == default(DateTime)) ? "offline" : ("last seen " + TrayIcon.LastSeen(r.SeenAny)))))
			});
		}
		else if (r.Id != "*" && !r.Online)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = ((r.SeenAny == default(DateTime)) ? "offline" : ("last seen " + TrayIcon.LastSeen(r.SeenAny))),
				FontSize = 11.0,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary")
			});
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(frameworkElement);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 2.0, 0.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right
		};
		int num = UnreadOf(r.Id);
		if (item2 != default(DateTime))
		{
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = RowTime(item2),
				FontSize = 10.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
				Foreground = ((num > 0) ? Accent : ((System.Windows.Media.Brush)FindResource("TextTertiary"))),
				FontWeight = ((num > 0) ? FontWeights.SemiBold : FontWeights.Normal)
			});
		}
		if (num > 0)
		{
			stackPanel2.Children.Add(new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, 59, 48)),
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(6.0, 1.0, 6.0, 2.0),
				MinWidth = 20.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
				Margin = new Thickness(0.0, (!(item2 == default(DateTime))) ? 3 : 0, 0.0, 0.0),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = ((num > 99) ? "99+" : num.ToString()),
					TextAlignment = TextAlignment.Center,
					Foreground = System.Windows.Media.Brushes.White,
					FontSize = 11.0,
					FontWeight = FontWeights.SemiBold
				}
			});
			textBlock.FontWeight = FontWeights.SemiBold;
		}
		if (stackPanel2.Children.Count > 0)
		{
			Grid.SetColumn(stackPanel2, 2);
			grid.Children.Add(stackPanel2);
		}
		return new ListBoxItem
		{
			Content = grid,
			Tag = r
		};
	}

	private (string Text, DateTime At) LastLineOf(string conv)
	{
		if (_lastByConv.TryGetValue(conv, out (string, DateTime) value))
		{
			return value;
		}
		ChatMessage chatMessage = null;
		try
		{
			chatMessage = LanChat.Main?.History(conv).LastOrDefault((ChatMessage x) => !x.Sys);
		}
		catch
		{
		}
		value = ((chatMessage == null) ? ("", default) : (RowPreview(chatMessage), chatMessage.AtUtc));
		_lastByConv[conv] = value;
		return value;
	}

	private static string RowPreview(ChatMessage m)
	{
		string text;
		if (m.LinkPath.Length > 0)
		{
			text = "\ud83d\udd17 " + ((m.LinkName.Length > 0) ? m.LinkName : System.IO.Path.GetFileName(m.LinkPath));
		}
		else
		{
			text = ((m.FileName.Length > 0) ? ("\ud83d\udcc4 " + m.FileName) : LanChat.Short(m.Text.Replace('\n', ' '), 70));
		}
		string text2;
		if (m.Mine)
		{
			text2 = "You";
		}
		else
		{
			text2 = ((m.Conv == "*") ? (m.FromName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "") : "");
		}
		if (text2.Length <= 0)
		{
			return text;
		}
		return text2 + ": " + text;
	}

	private static string RowTime(DateTime utc)
	{
		DateTime dateTime = utc.ToLocalTime();
		if (dateTime.Date == DateTime.Today)
		{
			return dateTime.ToString("HH:mm");
		}
		if (dateTime.Date == DateTime.Today.AddDays(-1.0))
		{
			if (!HelpText.Hi)
			{
				return "Yesterday";
			}
			return "कल";
		}
		if ((DateTime.Today - dateTime.Date).TotalDays < 7.0)
		{
			return dateTime.ToString("ddd");
		}
		return dateTime.ToString("d MMM");
	}

	private void SwitchTo(string conv)
	{
		if (conv != _conv && (_find.Length > 0 || FindBar.Visibility == Visibility.Visible))
		{
			_find = "";
			FindBar.Visibility = Visibility.Collapsed;
			FindBox.Text = "";
		}
		_conv = conv;
		if (!_compact)
		{
			LanChat.Main?.MarkRead(conv);
		}
		UpdateHeader();
		ApplyRoomLock();
		MsgList.Items.Clear();
		_placeholder = null;
		_byMid.Clear();
		_footByMid.Clear();
		_doneViews.Clear();
		ClearReply();
		string draftFor = _draftFor;
		LoadChatDraft();
		if ((draftFor.Length > 0 && draftFor != conv && Drafts.Has("chat:" + draftFor)) || Drafts.Has(ChatDraftKey))
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(RefreshPeers), Array.Empty<object>());
		}
		_prevFrom = "";
		_prevAt = default;
		_prevDay = default;
		_findHits = 0;
		foreach (ChatMessage item in LanChat.Main.History(conv))
		{
			if (FindMatches(item))
			{
				AddLineWithDay(item);
				if (_find.Length > 0)
				{
					_findHits++;
				}
			}
		}
		UpdateFindCount();
		if (MsgList.Items.Count == 0)
		{
			MsgList.Items.Add(_placeholder = ((_find.Length > 0) ? FindNothingNote() : EmptyConversationNote(conv)));
		}
		ScrollDown();
		RefreshFiles();
		AttachBtn.ToolTip = ((conv == "*") ? "Send a file (any type) to every PC online right now" : "Send a file (any type) to this person");
	}

	private void ApplyRoomLock()
	{
		LanChat main = LanChat.Main;
		bool flag = _conv == "*" && main != null && !main.CanPostRoom;
		InputBox.IsEnabled = !flag;
		SendBtn.IsEnabled = !flag;
		AttachBtn.IsEnabled = !flag;
		RoomNote.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			string text = ((main.Shop.AdminName.Length > 0) ? main.Shop.AdminName : "the admin");
			System.Windows.Controls.TextBlock roomNoteText = RoomNoteText;
			string text2;
			if (main.RoomVisible)
			{
				text2 = (HelpText.Hi ? ("Announcements — Everyone म\u0947\u0902 स\u093fर\u094dफ\u093c " + text + " ल\u093fख सकत\u0947 ह\u0948\u0902।") : ("Announcements — only " + text + " writes in Everyone."));
			}
			else
			{
				text2 = (HelpText.Hi ? ("Everyone क\u094b " + text + " न\u0947 ब\u0902द कर द\u093fय\u093e ह\u0948।") : ("Everyone has been switched off by " + text + "."));
			}
			roomNoteText.Text = text2;
		}
	}

	private void OnShopChanged()
	{
		LanChat main = LanChat.Main;
		if (main != null && _conv == "*" && !main.RoomVisible)
		{
			if (_compact)
			{
				ShowPeople();
			}
			ChatPeer chatPeer = main.Peers.FirstOrDefault();
			if (chatPeer != null)
			{
				SwitchTo(chatPeer.Id);
			}
		}
		RefreshPeers();
		UpdateHeader();
		ApplyRoomLock();
	}

	private void UpdateHeader()
	{
		LanChat main = LanChat.Main;
		if (_conv == "*")
		{
			List<ChatPeer> list = main?.Peers ?? new List<ChatPeer>();
			int num = Enumerable.Count(list, (ChatPeer p) => p.Online);
			ConvTitle.Text = "Everyone";
			ConvAvatarHost.Child = AvatarVisual(32.0, "Everyone", null, "*");
			System.Windows.Controls.TextBlock convStatus = ConvStatus;
			string text;
			if (list.Count != 0)
			{
				if (num != 0)
				{
					text = (HelpText.Hi ? $"{num} / {list.Count} ऑनल\u093eइन" : $"{num} of {list.Count} online");
				}
				else
				{
					text = (HelpText.Hi ? $"{list.Count} PC · अभ\u0940 क\u094bई ऑनल\u093eइन नह\u0940\u0902" : $"{list.Count} PCs · none online now");
				}
			}
			else
			{
				text = (HelpText.Hi ? "अभ\u0940 स\u093fर\u094dफ\u093c यह PC" : "only this PC so far");
			}
			convStatus.Text = text;
			if (main?.Shop.Room == "admin")
			{
				ConvStatus.Text += (HelpText.Hi ? " · announcements" : " · announcements");
			}
			bool flag = list.Count > 0 && list.All((ChatPeer p) => p.E2E);
			ChatWindow chatWindow = this;
			bool locked = flag || list.Count == 0;
			string banner;
			if (list.Count != 0)
			{
				banner = (flag ? "\ud83d\udd12 End-to-end encrypted to each PC on the way. A sealed copy is kept in your shop's cloud backup, so nothing is lost if a PC fails. Click for details." : ("\ud83d\udd13 Not fully end-to-end yet: " + string.Join(", ", from p in list
					where !p.E2E
					select (p.Name.Length <= 0) ? "a PC" : p.Name) + " still runs an older PrintJi. It switches on by itself once that PC updates. Click for details."));
			}
			else
			{
				banner = "\ud83d\udd12 Each line travels sealed separately for every PC in the shop, and a sealed copy is kept in your shop's cloud backup — nothing is lost if a PC fails.";
			}
			chatWindow.SetLock(locked, banner);
		}
		else
		{
			ChatPeer chatPeer = main?.Peer(_conv);
			System.Windows.Controls.TextBlock convTitle = ConvTitle;
			string text2 = chatPeer?.Name;
			convTitle.Text = ((text2 != null && text2.Length > 0) ? text2 : (_rows.FirstOrDefault((ConvRow r) => r.Id == _conv)?.Name ?? "…"));
			ConvAvatarHost.Child = AvatarVisual(32.0, ConvTitle.Text, main?.AvatarPathOf(_conv), _conv, chatPeer?.Online);
			System.Windows.Controls.TextBlock convStatus2 = ConvStatus;
			string text3;
			if (chatPeer != null && chatPeer.LanOnline)
			{
				text3 = "online — same network";
			}
			else if (chatPeer != null && chatPeer.RemoteOnline)
			{
				text3 = "online — over the internet";
			}
			else
			{
				text3 = ((chatPeer != null && chatPeer.SeenAnyUtc != default(DateTime)) ? ("offline — last seen " + TrayIcon.LastSeen(chatPeer.SeenAnyUtc)) : "offline");
			}
			convStatus2.Text = text3;
			ConvStatus.ToolTip = ((chatPeer != null && chatPeer.Online) ? null : "Messages and files are delivered the moment that PC is back.");
			bool flag2 = chatPeer?.E2E ?? false;
			string text4 = ConvTitle.Text;
			ChatWindow chatWindow2 = this;
			bool locked2 = flag2;
			string banner2;
			if (chatPeer != null && chatPeer.KeyChanged)
			{
				banner2 = "⚠ " + text4 + "'s security code changed — PrintJi was reinstalled or reset on that PC. Click to compare the code.";
			}
			else
			{
				banner2 = (flag2 ? ("\ud83d\udd12 Messages and files travel end-to-end encrypted between this PC and " + text4 + "'s. A sealed copy is kept in your shop's cloud backup, so nothing is lost if a PC fails. Click for the security code.") : ("\ud83d\udd13 Not end-to-end encrypted yet — " + text4 + "'s PC runs an older PrintJi. It switches on by itself once that PC updates. Click for details."));
			}
			chatWindow2.SetLock(locked2, banner2, chatPeer?.KeyChanged ?? false);
		}
	}

	private void SetLock(bool locked, string banner, bool amber = false)
	{
		SecGlyph.Text = (locked ? "\ue72e" : "\ue785");
		SecBtnText.Text = (locked ? "Encrypted" : "Not encrypted yet");
		System.Windows.Controls.TextBlock e2EText = E2EText;
		string text;
		if (amber)
		{
			text = "⚠ Security code changed · click to compare";
		}
		else
		{
			text = (locked ? "\ud83d\udd12 End-to-end encrypted · click for the security code" : "\ud83d\udd13 Not end-to-end yet — the other PC needs to update · click for why");
		}
		e2EText.Text = text;
		E2EBar.ToolTip = banner;
		bool flag = amber || !locked;
		E2EBar.Background = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(byte.MaxValue, 246, 229) : System.Windows.Media.Color.FromRgb(234, 246, 238));
		E2EBar.BorderBrush = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(243, 223, 179) : System.Windows.Media.Color.FromRgb(207, 232, 216));
		E2EText.Foreground = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(138, 90, 0) : System.Windows.Media.Color.FromRgb(47, 107, 71));
	}

	private void OnMessage(ChatMessage m)
	{
		if (!m.Sys)
		{
			_lastByConv[m.Conv] = (RowPreview(m), m.AtUtc);
		}
		if (m.Conv == _conv && IsVisible && (!_compact || _onConv))
		{
			if (FindMatches(m))
			{
				if (_placeholder != null)
				{
					MsgList.Items.Remove(_placeholder);
					_placeholder = null;
				}
				AddLineWithDay(m);
				if (_find.Length > 0)
				{
					_findHits++;
					UpdateFindCount();
				}
				ScrollDown();
			}
			if (m.FileName.Length > 0)
			{
				RefreshFiles();
			}
			if (IsActive && !m.Mine && !m.Sys)
			{
				LanChat.Main?.MarkRead(m.Conv);
			}
			if (m.Sys)
			{
				RefreshPeers();
			}
		}
		else if (m.Sys)
		{
			RefreshPeers();
		}
		else if (m.Conv != "*" && !_rows.Any((ConvRow r) => r.Id == m.Conv))
		{
			_rows.Add(new ConvRow
			{
				Id = m.Conv,
				Name = m.FromName
			});
			RefreshPeers();
		}
	}

	private void AddLineWithDay(ChatMessage m)
	{
		DateTime date = m.AtUtc.ToLocalTime().Date;
		if (date != _prevDay)
		{
			MsgList.Items.Add(DayDivider(date));
			_prevDay = date;
			_prevFrom = "";
		}
		MsgList.Items.Add(Line(m));
	}

	internal static string DayLabel(DateTime day)
	{
		DateTime date = DateTime.Now.Date;
		if (day == date)
		{
			if (!HelpText.Hi)
			{
				return "Today";
			}
			return "आज";
		}
		if (day == date.AddDays(-1.0))
		{
			if (!HelpText.Hi)
			{
				return "Yesterday";
			}
			return "कल";
		}
		return day.ToString("d MMMM yyyy");
	}

	internal static UIElement DayDivider(DateTime day)
	{
		return new Border
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 12.0, 0.0, 4.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(11.0, 2.0, 11.0, 3.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 240, 244)),
			Child = new System.Windows.Controls.TextBlock
			{
				Text = DayLabel(day),
				FontSize = 10.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = Muted
			}
		};
	}

	private void TickInto(System.Windows.Controls.TextBlock foot, int ack)
	{
		bool flag = foot.Tag is string text && text == "mine";
		foot.Inlines.Add(new Run("  " + ((ack >= 1) ? "✓✓" : "✓"))
		{
			Foreground = ((ack < 2) ? (flag ? OnBlueDim : Muted) : (flag ? OnBlue : ReadTick)),
			FontWeight = ((ack >= 2) ? FontWeights.SemiBold : FontWeights.Normal),
			ToolTip = ((ack >= 2) ? "Read" : ((ack >= 1) ? "Delivered" : "Sent"))
		});
	}

	private void OnAckChanged(string conv)
	{
		if (conv != _conv || _footByMid.Count == 0)
		{
			return;
		}
		Dictionary<string, int> dictionary = (from x in LanChat.Main.History(conv)
			where x.Mine && x.Id.Length > 0
			group x by x.Id).ToDictionary((IGrouping<string, ChatMessage> g) => g.Key, (IGrouping<string, ChatMessage> g) => g.Last().Ack);
		foreach (var (key, textBlock2) in _footByMid)
		{
			if (dictionary.TryGetValue(key, out var value) && textBlock2.Inlines.Count != 0)
			{
				string text2 = (textBlock2.Inlines.FirstInline as Run)?.Text ?? "";
				textBlock2.Inlines.Clear();
				textBlock2.Inlines.Add(new Run(text2));
				TickInto(textBlock2, value);
			}
		}
	}

	private UIElement EmptyConversationNote(string conv)
	{
		bool hi = HelpText.Hi;
		int num = LanChat.Main?.Peers.Count ?? 0;
		string text = "";
		string text2;
		string text3;
		string text4;
		if (conv == "*" && num == 0)
		{
			text2 = "\ue716";
			text3 = (hi ? "अभ\u0940 क\u094bई और नह\u0940\u0902" : "No one else yet");
			text4 = (hi ? "द\u0941क\u093eन क\u0947 द\u0942सर\u0947 PC पर इस\u0940 serial स\u0947 PrintJi ख\u094bल\u0947\u0902 — व\u0947 यह\u093e\u0901 अपन\u0947 आप आ ज\u093eए\u0901ग\u0947, इस\u0940 न\u0947टवर\u094dक पर य\u093e इ\u0902टरन\u0947ट स\u0947।" : "Open PrintJi on the other PCs of your shop with this same serial — they appear here by themselves, on this network or over the internet.");
			text = (hi ? "अगर Chat पहल\u0940 ब\u093eर ख\u0941लन\u0947 पर Windows न\u0947 न\u0947टवर\u094dक क\u0940 अन\u0941मत\u093f म\u093e\u0901ग\u0940 थ\u0940, त\u094b Allow च\u0941न\u0947\u0902।" : "If Windows asked for network permission when Chat first opened, choose Allow.");
		}
		else if (conv == "*")
		{
			text2 = "\ue939";
			text3 = (hi ? "प\u0942र\u0940 द\u0941क\u093eन क\u094b ल\u093fख\u0947\u0902" : "Write to the whole shop");
			text4 = (hi ? "यह\u093e\u0901 ल\u093fख\u0940 हर ब\u093eत द\u0941क\u093eन क\u0947 हर PC पर पह\u0941\u0901चत\u0940 ह\u0948 — ज\u094b PC ब\u0902द ह\u0948, उस\u0947 व\u093eपस आत\u0947 ह\u0940 म\u093fल ज\u093eत\u0940 ह\u0948।" : "Everything written here reaches every PC in the shop — a PC that is switched off gets it as soon as it is back.");
		}
		else
		{
			text2 = "\ue8bd";
			string text5 = ConvTitle.Text;
			text3 = (hi ? "अभ\u0940 क\u094bई स\u0902द\u0947श नह\u0940\u0902" : "No messages yet");
			text4 = (hi ? (text5 + " क\u094b क\u0941छ ल\u093fख\u0947\u0902 य\u093e फ\u093c\u093eइल भ\u0947ज\u0947\u0902 — PC ब\u0902द ह\u094b त\u094b भ\u0940, व\u093eपस आत\u0947 ह\u0940 म\u093fल ज\u093eएग\u093e।") : ("Write to " + text5 + " or send a file — it is delivered even if that PC is off right now, the moment it is back."));
		}
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(14.0, 48.0, 14.0, 8.0),
			MaxWidth = 300.0
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text2,
			FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
			FontSize = 26.0,
			Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 196, 214)),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text3,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink,
			TextAlignment = TextAlignment.Center,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text4,
			FontSize = 11.5,
			Foreground = Muted,
			TextWrapping = TextWrapping.Wrap,
			TextAlignment = TextAlignment.Center,
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		});
		if (text.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 10.5,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 90, 0)),
				TextWrapping = TextWrapping.Wrap,
				TextAlignment = TextAlignment.Center,
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			});
		}
		return stackPanel;
	}

	private static SolidColorBrush NameBrush(string seed)
	{
		int num = 0;
		foreach (char c in seed)
		{
			num = (num + c) % AvColors.Length;
		}
		System.Windows.Media.Color color = AvColors[num];
		return new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)((double)(int)color.R * 0.78), (byte)((double)(int)color.G * 0.78), (byte)((double)(int)color.B * 0.78)));
	}

	private UIElement Line(ChatMessage m)
	{
		if (m.Sys)
		{
			return new Border
			{
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(12.0, 5.0, 12.0, 6.0),
				Margin = new Thickness(6.0, 10.0, 6.0, 2.0),
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, 246, 229)),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 223, 179)),
				BorderThickness = new Thickness(1.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				MaxWidth = 460.0,
				Child = new System.Windows.Controls.TextBlock
				{
					Text = "\ud83d\udd10 " + m.Text,
					FontSize = 11.0,
					TextWrapping = TextWrapping.Wrap,
					TextAlignment = TextAlignment.Center,
					Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 90, 0))
				}
			};
		}
		string text = (m.Mine ? "me" : m.FromId);
		bool flag = _prevFrom == text && (m.AtUtc - _prevAt).TotalMinutes < 5.0;
		_prevFrom = text;
		_prevAt = m.AtUtc;
		bool flag2 = m.Conv == "*";
		StackPanel stackPanel = new StackPanel();
		if ((!m.Mine & flag2) && !flag)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Foreground = NameBrush(m.FromId),
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
			};
			textBlock.Inlines.Add(new Run((m.FromName.Length > 0) ? m.FromName : "PC"));
			stackPanel.Children.Add(textBlock);
		}
		if (m.ForwardFrom.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = (HelpText.Hi ? "↪ आग\u0947 भ\u0947ज\u093e गय\u093e — " : "↪ forwarded from ") + m.ForwardFrom,
				FontSize = 10.5,
				FontStyle = FontStyles.Italic,
				Foreground = (m.Mine ? OnBlueDim : Muted),
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
			});
		}
		if (m.ReplyText.Length > 0 || m.ReplyTo.Length > 0)
		{
			stackPanel.Children.Add(ReplyCard(m));
		}
		if (m.LinkPath.Length > 0)
		{
			stackPanel.Children.Add(LinkCard(m));
		}
		if (m.FileName.Length > 0)
		{
			stackPanel.Children.Add(FileCard(m));
		}
		System.Windows.Controls.TextBlock textBlock2 = null;
		if (Markable(m))
		{
			stackPanel.Children.Add(textBlock2 = DoneNote(m));
		}
		if (m.Text.Length > 0 && (m.LinkPath.Length <= 0 || !(m.Text == m.LinkName)))
		{
			System.Windows.Controls.TextBlock textBlock3 = new System.Windows.Controls.TextBlock
			{
				FontSize = 13.0,
				LineHeight = 19.0,
				TextWrapping = TextWrapping.Wrap,
				Foreground = (m.Mine ? OnBlue : Ink),
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			if (m.TaskId.Length > 0)
			{
				textBlock3.Text = m.Text;
				TaskItem taskItem = TaskStore.Find(m.TaskId);
				if (taskItem != null)
				{
					textBlock3.Inlines.Add(new Run("   · " + TaskStore.Label(taskItem.Status))
					{
						FontSize = 11.0,
						Foreground = (m.Mine ? OnBlueDim : ((taskItem.Status == "done") ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 122, 62)) : Muted))
					});
				}
			}
			else
			{
				AddLinkedText(textBlock3, m.Text, m.Mine);
			}
			stackPanel.Children.Add(textBlock3);
		}
		System.Windows.Controls.TextBlock textBlock4 = new System.Windows.Controls.TextBlock
		{
			FontSize = 9.5,
			Foreground = (m.Mine ? OnBlueDim : Muted),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
			Margin = new Thickness(8.0, 2.0, 0.0, 0.0),
			Tag = (m.Mine ? "mine" : null)
		};
		if (!m.E2E)
		{
			textBlock4.Inlines.Add(new Run("  ")
			{
				FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
				ToolTip = "Not end-to-end encrypted"
			});
		}
		textBlock4.Inlines.Add(new Run(m.AtUtc.ToLocalTime().ToString("HH:mm")));
		if (m.Mine && m.Conv != "*")
		{
			TickInto(textBlock4, m.Ack);
			if (m.Id.Length > 0)
			{
				_footByMid[m.Id] = textBlock4;
			}
		}
		stackPanel.Children.Add(textBlock4);
		Border border = new Border
		{
			CornerRadius = (m.Mine ? new CornerRadius(18.0, 18.0, 5.0, 18.0) : new CornerRadius(18.0, 18.0, 18.0, 5.0)),
			Padding = new Thickness(12.0, 7.0, 12.0, 6.0),
			Background = (m.Mine ? MineFill : TheirsFill),
			MaxWidth = (_compact ? 248 : 470),
			HorizontalAlignment = (m.Mine ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left),
			Child = stackPanel
		};
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, flag ? 2 : 8, 0.0, 0.0),
			Background = System.Windows.Media.Brushes.Transparent
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		if (!m.Mine & flag2)
		{
			FrameworkElement frameworkElement = (flag ? new Border
			{
				Width = 26.0
			} : AvatarVisual(26.0, (m.FromName.Length > 0) ? m.FromName : "PC", LanChat.Main?.AvatarPathOf(m.FromId), m.FromId));
			frameworkElement.Margin = new Thickness(0.0, 0.0, 7.0, 0.0);
			frameworkElement.VerticalAlignment = VerticalAlignment.Top;
			grid.Children.Add(frameworkElement);
		}
		FrameworkElement element = border;
		if (textBlock2 != null)
		{
			Border border2 = DoneTick(m);
			DockPanel dockPanel = new DockPanel
			{
				LastChildFill = true,
				HorizontalAlignment = border.HorizontalAlignment
			};
			DockPanel.SetDock(border2, (!m.Mine) ? Dock.Right : Dock.Left);
			dockPanel.Children.Add(border2);
			dockPanel.Children.Add(border);
			RegisterDoneView(m, border2, textBlock2);
			element = dockPanel;
		}
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		if (m.TaskId.Length > 0 && m.Text.Length > 0)
		{
			grid.Cursor = System.Windows.Input.Cursors.Hand;
			grid.ToolTip = "Open the Tasks tab";
			grid.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				if (_compact)
				{
					ShowPeople();
				}
				ShowTab(tasks: true);
			};
		}
		grid.ContextMenu = MsgMenu(m);
		if (m.Id.Length > 0)
		{
			_byMid[m.Id] = grid;
		}
		return grid;
	}

	private UIElement FileCard(ChatMessage m)
	{
		StackPanel stackPanel = new StackPanel();
		if (IsImageName(m.FileName))
		{
			FrameworkElement frameworkElement = Picture(m.FilePath, 250.0, 180.0);
			if (frameworkElement != null)
			{
				frameworkElement.Cursor = System.Windows.Input.Cursors.Hand;
				frameworkElement.ToolTip = (HelpText.Hi ? "बड\u093c\u093e द\u0947खन\u0947 क\u0947 ल\u093fए क\u094dल\u093fक कर\u0947\u0902" : "Click to see it large");
				frameworkElement.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
				string path = m.FilePath;
				string fname = m.FileName;
				frameworkElement.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
				{
					e.Handled = true;
					ImageViewer.Show(this, path, fname);
				};
				stackPanel.Children.Add(frameworkElement);
			}
		}
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Foreground = (m.Mine ? OnBlue : Ink)
		};
		textBlock.Inlines.Add(new Run("\ud83d\udcc4 " + m.FileName)
		{
			FontWeight = FontWeights.SemiBold
		});
		stackPanel.Children.Add(textBlock);
		if (m.FromBackup && (m.FilePath.Length == 0 || !QuickPath.FileExists(m.FilePath)))
		{
			System.Windows.Controls.TextBlock note = new System.Windows.Controls.TextBlock
			{
				Text = "Restored from the shop's cloud backup",
				FontSize = 10.5,
				Foreground = Muted,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			Wpf.Ui.Controls.Button get = new Wpf.Ui.Controls.Button
			{
				Content = "Get from backup",
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(9.0, 2.0, 9.0, 2.0),
				FontSize = 11.5,
				Margin = new Thickness(0.0, 5.0, 0.0, 0.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Left
			};
			ChatMessage msg = m;
			get.Click += (object _, RoutedEventArgs _) =>
			{
				ChatBackupStore backup = ChatBackup.Main;
				if (backup == null)
				{
					note.Text = "The chat backup is not running on this PC.";
				}
				else
				{
					get.IsEnabled = false;
					note.Text = "Getting it…";
					ThreadPool.QueueUserWorkItem((object? obj) =>
					{
						string text = System.IO.Path.Combine(ChatHub.InboxDir, "Restored");
						string dest = "";
						string err;
						try
						{
							Directory.CreateDirectory(text);
							string text2 = string.Concat(from ch in System.IO.Path.GetFileName(msg.FileName)
								select (!System.IO.Path.GetInvalidFileNameChars().Contains(ch)) ? ch : '_');
							if (text2.Length == 0)
							{
								text2 = "file";
							}
							dest = System.IO.Path.Combine(text, text2);
							int num = 2;
							while (File.Exists(dest))
							{
								dest = System.IO.Path.Combine(text, System.IO.Path.GetFileNameWithoutExtension(text2) + " (" + num + ")" + System.IO.Path.GetExtension(text2));
								num++;
							}
							err = backup.FetchFile(msg, dest);
						}
						catch (Exception ex)
						{
							err = ex.Message;
						}
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
						{
							if (err == null)
							{
								LanChat.Main?.RelocateFile(msg, dest);
								SwitchTo(_conv);
							}
							else
							{
								note.Text = err;
								get.IsEnabled = true;
							}
						}), Array.Empty<object>());
					});
				}
			};
			stackPanel.Children.Add(get);
			stackPanel.Children.Add(note);
			return new Border
			{
				Background = (m.Mine ? OnBlueCard : System.Windows.Media.Brushes.White),
				BorderBrush = (m.Mine ? OnBlueCardRim : new SolidColorBrush(System.Windows.Media.Color.FromRgb(227, 231, 238))),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
				Margin = new Thickness(0.0, 2.0, 0.0, 4.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
				MaxWidth = 320.0,
				Child = stackPanel
			};
		}
		if (m.Mine && m.Id.Length > 0 && (DateTime.UtcNow - m.AtUtc).TotalMinutes < 60.0)
		{
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				FontSize = 10.5,
				Foreground = (m.Mine ? OnBlueDim : Muted),
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			stackPanel.Children.Add(textBlock2);
			_sending[m.Id] = textBlock2;
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		};
		if (!m.Mine && ChatHub.IsPending(m.FilePath))
		{
			bool flag = ChatHub.IsDangerous(m.FileName);
			Wpf.Ui.Controls.Button button = Small("Save…");
			button.Click += (object _, RoutedEventArgs _) =>
			{
				if (ChatHub.SaveAs(this, m) != null)
				{
					SwitchTo(_conv);
				}
			};
			stackPanel2.Children.Add(button);
			if (!flag)
			{
				Wpf.Ui.Controls.Button button2 = Small("Open");
				button2.Click += (object _, RoutedEventArgs _) =>
				{
					try
					{
						Process.Start(new ProcessStartInfo(m.FilePath)
						{
							UseShellExecute = true
						});
					}
					catch
					{
					}
				};
				stackPanel2.Children.Add(button2);
			}
			stackPanel.Children.Add(stackPanel2);
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = (flag ? "⚠ Program-type file — the chat will not open it. Save only if you trust the sender." : "Not saved yet — waits here for 7 days"),
				FontSize = 10.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				Foreground = (flag ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(176, 42, 42)) : Muted)
			});
		}
		else
		{
			Wpf.Ui.Controls.Button button3 = Small("Show in folder");
			string path2 = m.FilePath;
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				try
				{
					Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path2 + "\"")
					{
						UseShellExecute = true
					});
				}
				catch
				{
				}
			};
			stackPanel2.Children.Add(button3);
			stackPanel.Children.Add(stackPanel2);
		}
		return new Border
		{
			Background = (m.Mine ? OnBlueCard : System.Windows.Media.Brushes.White),
			BorderBrush = (m.Mine ? OnBlueCardRim : new SolidColorBrush(System.Windows.Media.Color.FromRgb(227, 231, 238))),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Margin = new Thickness(0.0, 2.0, 0.0, 4.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			MaxWidth = 320.0,
			Child = stackPanel
		};
		Wpf.Ui.Controls.Button Small(string text)
		{
			Wpf.Ui.Controls.Button button4 = new Wpf.Ui.Controls.Button
			{
				Content = text,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(9.0, 2.0, 9.0, 2.0),
				FontSize = 11.5,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				CornerRadius = new CornerRadius(9.0)
			};
			if (m.Mine)
			{
				button4.Foreground = OnBlue;
				button4.Background = OnBlueCard;
				button4.BorderBrush = OnBlueCardRim;
			}
			return button4;
		}
	}

	internal static void AddLinkedText(System.Windows.Controls.TextBlock tb, string text, bool mine)
	{
		int num = 0;
		foreach (Match item in UrlRe.Matches(text))
		{
			if (item.Index > num)
			{
				InlineCollection inlines = tb.Inlines;
				int num2 = num;
				inlines.Add(new Run(text.Substring(num2, item.Index - num2)));
			}
			num = item.Index + item.Length;
			string text2 = item.Value.TrimEnd(new char[11]
			{
				'.', ',', ';', ':', '!', '?', ')', ']', '}', '"',
				'\''
			});
			string text3 = item.Value.Substring(text2.Length);
			string nav = (text2.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? ("https://" + text2) : text2);
			if (Uri.TryCreate(nav, UriKind.Absolute, out Uri result) && (result.Scheme == Uri.UriSchemeHttp || result.Scheme == Uri.UriSchemeHttps))
			{
				Hyperlink hyperlink = new Hyperlink(new Run(text2))
				{
					Foreground = (mine ? System.Windows.Media.Brushes.White : Accent),
					TextDecorations = TextDecorations.Underline,
					ToolTip = nav
				};
				hyperlink.Click += (object _, RoutedEventArgs _) =>
				{
					try
					{
						Process.Start(new ProcessStartInfo(nav)
						{
							UseShellExecute = true
						});
					}
					catch
					{
					}
				};
				tb.Inlines.Add(hyperlink);
				if (text3.Length > 0)
				{
					tb.Inlines.Add(new Run(text3));
				}
			}
			else
			{
				tb.Inlines.Add(new Run(item.Value));
			}
		}
		if (num < text.Length)
		{
			tb.Inlines.Add(new Run(text.Substring(num)));
		}
	}

	private void ScrollDown()
	{
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			MsgScroll.ScrollToBottom();
		}), (DispatcherPriority)6, Array.Empty<object>());
	}

	private void RefreshFiles()
	{
		if (LanChat.Main == null)
		{
			return;
		}
		int num = Enumerable.Count(LanChat.Main.History(_conv), (ChatMessage chatMessage) => chatMessage.FileName.Length > 0);
		FilesBtnText.Text = ((num == 0) ? "Files" : $"Files · {num}");
		if (FilesPanel.Visibility != Visibility.Visible)
		{
			return;
		}
		List<ChatMessage> list = (from chatMessage in LanChat.Main.History(_conv)
			where chatMessage.FileName.Length > 0
			select chatMessage).Reverse().ToList();
		FilesTitle.Text = ((list.Count == 0) ? "FILES IN THIS CHAT" : $"FILES IN THIS CHAT · {list.Count}");
		FilesBtnText.Text = ((list.Count == 0) ? "Files" : $"Files · {list.Count}");
		FilesList.Children.Clear();
		if (list.Count == 0)
		{
			FilesList.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No files yet. Drop a file on the window or use the paper-clip to send one.",
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary")
			});
			return;
		}
		int num2 = Enumerable.Count(list, (ChatMessage x) => x.DoneAtUtc.HasValue);
		FilesList.Children.Add(FilesFilterChips(list.Count, list.Count - num2, num2));
		List<ChatMessage> list2 = _filesFilter switch
		{
			1 => list.Where((ChatMessage x) => !x.DoneAtUtc.HasValue).ToList(), 
			2 => list.Where((ChatMessage x) => x.DoneAtUtc.HasValue).ToList(), 
			_ => list, 
		};
		if (list2.Count == 0)
		{
			FilesList.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = ((_filesFilter != 1) ? (HelpText.Hi ? "अभ\u0940 क\u094bई फ\u093c\u093eइल ह\u094b गय\u093e म\u093eर\u094dक नह\u0940\u0902 ह\u0948 — फ\u093c\u093eइल पर र\u093eइट-क\u094dल\u093fक कर\u0947\u0902।" : "Nothing marked done yet — right-click a file to mark it.") : (HelpText.Hi ? "सब फ\u093c\u093eइल\u0947\u0902 ह\u094b च\u0941क\u0940 ह\u0948\u0902 \ud83c\udf89" : "Every file here is done \ud83c\udf89")),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary"),
				Margin = new Thickness(1.0, 2.0, 0.0, 0.0)
			});
		}
		foreach (ChatMessage m in list2)
		{
			bool hasValue = m.DoneAtUtc.HasValue;
			Border border = new Border
			{
				Background = (hasValue ? DoneTint : System.Windows.Media.Brushes.White),
				BorderBrush = (hasValue ? DoneRim : ((System.Windows.Media.Brush)FindResource("HairLine"))),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(10.0, 9.0, 10.0, 9.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
				ContextMenu = (Markable(m) ? MsgMenu(m) : null)
			};
			StackPanel stackPanel = new StackPanel();
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			bool flag = IsImageName(m.FileName);
			grid.Children.Add(new Border
			{
				Width = 28.0,
				Height = 28.0,
				CornerRadius = new CornerRadius(8.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				Background = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(232, 243, 236) : System.Windows.Media.Color.FromRgb(253, 238, 227)),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = (flag ? "\ueb9f" : "\ue8a5"),
					FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
					FontSize = 13.0,
					Foreground = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(31, 122, 62) : System.Windows.Media.Color.FromRgb(194, 65, 12)),
					HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			});
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = m.FileName,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = m.FileName,
				Foreground = Ink
			};
			Grid.SetColumn(element, 1);
			grid.Children.Add(element);
			if (hasValue)
			{
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				Border element2 = new Border
				{
					Width = 24.0,
					Height = 24.0,
					CornerRadius = new CornerRadius(12.0),
					Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center,
					Background = DoneGreen,
					ToolTip = DoneLine(m, HelpText.Hi),
					Child = new System.Windows.Controls.TextBlock
					{
						Text = "\ue73e",
						FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
						FontSize = 12.0,
						FontWeight = FontWeights.Bold,
						Foreground = System.Windows.Media.Brushes.White,
						HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center
					}
				};
				Grid.SetColumn(element2, 2);
				grid.Children.Add(element2);
			}
			stackPanel.Children.Add(grid);
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = (m.Mine ? "Sent" : ("From " + m.FromName)) + " · " + m.AtUtc.ToLocalTime().ToString("dd MMM, HH:mm"),
				FontSize = 11.0,
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary"),
				Margin = new Thickness(0.0, 2.0, 0.0, hasValue ? 1 : 6)
			});
			if (hasValue)
			{
				stackPanel.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = DoneLine(m, HelpText.Hi),
					FontSize = 11.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = DoneGreen,
					TextTrimming = TextTrimming.CharacterEllipsis,
					Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
				});
			}
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal
			};
			bool flag2 = QuickPath.FileExists(m.FilePath);
			if ((!m.Mine && ChatHub.IsPending(m.FilePath)) & flag2)
			{
				Wpf.Ui.Controls.Button button = Small("Save…");
				button.Click += (object _, RoutedEventArgs _) =>
				{
					if (ChatHub.SaveAs(this, m) != null)
					{
						SwitchTo(_conv);
					}
				};
				stackPanel2.Children.Add(button);
				if (!ChatHub.IsDangerous(m.FileName))
				{
					Wpf.Ui.Controls.Button button2 = Small("Open");
					button2.Click += (object _, RoutedEventArgs _) =>
					{
						try
						{
							Process.Start(new ProcessStartInfo(m.FilePath)
							{
								UseShellExecute = true
							});
						}
						catch
						{
						}
					};
					stackPanel2.Children.Add(button2);
				}
				else
				{
					stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
					{
						Text = "⚠ program file",
						FontSize = 11.0,
						Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(176, 42, 42)),
						VerticalAlignment = VerticalAlignment.Center
					});
				}
			}
			else if (flag2)
			{
				Wpf.Ui.Controls.Button button3 = Small("Show in folder");
				string path = m.FilePath;
				button3.Click += (object _, RoutedEventArgs _) =>
				{
					try
					{
						Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
						{
							UseShellExecute = true
						});
					}
					catch
					{
					}
				};
				stackPanel2.Children.Add(button3);
			}
			else
			{
				stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "no longer on this PC",
					FontSize = 11.0,
					Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary"),
					VerticalAlignment = VerticalAlignment.Center
				});
			}
			stackPanel.Children.Add(stackPanel2);
			border.Child = stackPanel;
			FilesList.Children.Add(border);
		}
		static Wpf.Ui.Controls.Button Small(string text)
		{
			return new Wpf.Ui.Controls.Button
			{
				Content = text,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(9.0, 2.0, 9.0, 2.0),
				FontSize = 11.5,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			};
		}
	}

	private void AttachPending(string path)
	{
		if (File.Exists(path) && !_pending.Contains(path))
		{
			_pending.Add(Drafts.Keep(path));
			RenderPending();
			SaveChatDraft();
			InputBox.Focus();
		}
	}

	internal void TestSwitch(string conv)
	{
		SwitchTo(conv);
	}

	internal List<string> TestRowTexts()
	{
		return PeerList.Items.OfType<ListBoxItem>().Select((ListBoxItem i) =>
		{
			object content = i.Content;
			return TestTextOf((DependencyObject?)((content is DependencyObject) ? content : null));
		}).ToList();
	}

	internal static string TestTextOf(DependencyObject? d)
	{
		if (d == null)
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		if (d is System.Windows.Controls.TextBlock textBlock)
		{
			stringBuilder.Append((textBlock.Inlines.Count > 0) ? string.Concat(from r in textBlock.Inlines.OfType<Run>()
				select r.Text) : textBlock.Text).Append(' ');
		}
		foreach (DependencyObject item in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
		{
			stringBuilder.Append(TestTextOf(item));
		}
		return stringBuilder.ToString();
	}

	private static string ChatDraftLine(string conv)
	{
		Dictionary<string, string> dictionary = Drafts.Get("chat:" + conv);
		if (dictionary == null)
		{
			return "";
		}
		string text = Drafts.Field(dictionary, "text").Trim();
		if (text.Length <= 0)
		{
			return "a picture waiting to be sent";
		}
		return LanChat.Short(text, 60);
	}

	private void OnChatDraftChanged(string key)
	{
		if (!key.StartsWith("chat:", StringComparison.Ordinal) || !IsLoaded)
		{
			return;
		}
		string item = key.Substring(5);
		bool flag = Drafts.Has(key);
		if (flag != _chatDraftMarks.Contains(item))
		{
			if (flag)
			{
				_chatDraftMarks.Add(item);
			}
			else
			{
				_chatDraftMarks.Remove(item);
			}
			RefreshPeers();
		}
	}

	private void SaveChatDraft()
	{
		if (!_draftQuiet)
		{
			Drafts.Set(ChatDraftKey, new Dictionary<string, string>
			{
				["text"] = InputBox.Text,
				["files"] = Drafts.List(_pending)
			});
		}
	}

	private void LoadChatDraft()
	{
		_draftQuiet = true;
		try
		{
			_draftFor = _conv;
			Dictionary<string, string> d = Drafts.Get(ChatDraftKey);
			InputBox.Text = Drafts.Field(d, "text");
			InputBox.CaretIndex = InputBox.Text.Length;
			_pending.Clear();
			_pending.AddRange(Drafts.ReadList(Drafts.Field(d, "files")).Where(File.Exists));
			RenderPending();
		}
		finally
		{
			_draftQuiet = false;
		}
	}

	private void RenderPending()
	{
		PendList.Children.Clear();
		PendBar.Visibility = ((_pending.Count == 0) ? Visibility.Collapsed : Visibility.Visible);
		foreach (string item in _pending.ToList())
		{
			Border border = new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 252)),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 227, 238)),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(5.0),
				Padding = new Thickness(5.0, 4.0, 4.0, 4.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal
			};
			System.Windows.Controls.Image image = Thumb(item);
			if (image != null)
			{
				stackPanel.Children.Add(image);
			}
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = LanChat.Short(System.IO.Path.GetFileName(item), 24),
				FontSize = 11.5,
				Foreground = Ink,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness((image == null) ? 2 : 6, 0.0, 6.0, 0.0),
				MaxWidth = 150.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = "✕",
				Appearance = ControlAppearance.Secondary,
				FontSize = 10.0,
				Padding = new Thickness(5.0, 0.0, 5.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = (HelpText.Hi ? "हट\u093eए\u0901" : "Remove")
			};
			string path = item;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_pending.Remove(path);
				RenderPending();
				SaveChatDraft();
			};
			stackPanel.Children.Add(button);
			border.Child = stackPanel;
			PendList.Children.Add(border);
		}
	}

	private static System.Windows.Controls.Image? Thumb(string path)
	{
		try
		{
			bool flag;
			switch (System.IO.Path.GetExtension(path).ToLowerInvariant())
			{
			case ".png":
			case ".jpg":
			case ".jpeg":
			case ".bmp":
			case ".gif":
			case ".webp":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return null;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.DecodePixelHeight = 34;
			bitmapImage.UriSource = new Uri(path);
			bitmapImage.EndInit();
			((Freezable)bitmapImage).Freeze();
			return new System.Windows.Controls.Image
			{
				Source = bitmapImage,
				Height = 34.0,
				Stretch = Stretch.Uniform
			};
		}
		catch
		{
			return null;
		}
	}

	private void ClearPending()
	{
		_pending.Clear();
		RenderPending();
	}

	private void SendNow()
	{
		string text = InputBox.Text.Trim();
		if (_pending.Count > 0 && LanChat.Main != null)
		{
			foreach (string item in _pending.ToList())
			{
				LanChat.Main.SendFile(_conv, item);
			}
			ClearPending();
			if (text.Length == 0)
			{
				InputBox.Clear();
				Drafts.Clear(ChatDraftKey);
				return;
			}
		}
		if (text.Length != 0 && LanChat.Main != null)
		{
			InputBox.Clear();
			Drafts.Clear(ChatDraftKey);
			MsgExtras extras = ((_replyTo == null) ? null : new MsgExtras
			{
				ReplyTo = _replyTo.Id,
				ReplyText = LanChat.Short((_replyTo.Text.Length > 0) ? _replyTo.Text : ((_replyTo.LinkPath.Length > 0) ? ("\ud83d\udd17 " + ((_replyTo.LinkName.Length > 0) ? _replyTo.LinkName : _replyTo.LinkPath)) : ("\ud83d\udcc4 " + _replyTo.FileName)), 140),
				ReplyName = ((!_replyTo.Mine) ? _replyTo.FromName : ((LanChat.Main.SelfName.Length > 0) ? LanChat.Main.SelfName : "me"))
			});
			ClearReply();
			LanChat.Main.Send(_conv, text, extras);
		}
	}

	private void StartReply(ChatMessage m)
	{
		_replyTo = m;
		ReplyWho.Text = (m.Mine ? "Replying to yourself" : ("Replying to " + ((m.FromName.Length > 0) ? m.FromName : "PC")));
		System.Windows.Controls.TextBlock replyWhat = ReplyWhat;
		string s;
		if (m.Text.Length > 0)
		{
			s = m.Text;
		}
		else
		{
			s = ((m.LinkPath.Length > 0) ? ("\ud83d\udd17 " + ((m.LinkName.Length > 0) ? m.LinkName : m.LinkPath)) : ("\ud83d\udcc4 " + m.FileName));
		}
		replyWhat.Text = LanChat.Short(s, 120);
		ReplyStrip.Visibility = Visibility.Visible;
		if (_compact && !_onConv)
		{
			ShowConversation();
		}
		InputBox.Focus();
	}

	private void ClearReply()
	{
		_replyTo = null;
		ReplyStrip.Visibility = Visibility.Collapsed;
	}

	private System.Windows.Controls.ContextMenu MsgMenu(ChatMessage m)
	{
		bool hi = HelpText.Hi;
		System.Windows.Controls.ContextMenu menu = new System.Windows.Controls.ContextMenu();
		Item(hi ? "जव\u093eब द\u0947\u0902" : "Reply", () =>
		{
			StartReply(m);
		});
		if (m.Text.Length > 0)
		{
			Item(hi ? "ट\u0947क\u094dस\u094dट क\u0949प\u0940 कर\u0947\u0902" : "Copy text", () =>
			{
				try
				{
					System.Windows.Clipboard.SetText(m.Text);
				}
				catch
				{
				}
			});
		}
		Item(hi ? "आग\u0947 भ\u0947ज\u0947\u0902…" : "Forward…", () =>
		{
			ForwardPick(m);
		});
		Item(hi ? "इसक\u093e ट\u093eस\u094dक बन\u093eए\u0901" : "Make a task from this", () =>
		{
			MakeTaskFrom(m);
		});
		if (m.FileName.Length > 0 && m.FilePath.Length > 0 && File.Exists(m.FilePath))
		{
			menu.Items.Add(new Separator());
			Item(hi ? "फ\u093c\u094bल\u094dडर म\u0947\u0902 द\u093fख\u093eए\u0901" : "Show in folder", () =>
			{
				Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + m.FilePath + "\"")
				{
					UseShellExecute = true
				});
			});
		}
		if (Markable(m))
		{
			menu.Items.Add(new Separator());
			System.Windows.Controls.MenuItem done = Item("", () =>
			{
				ToggleDone(m);
			});
			done.FontWeight = FontWeights.SemiBold;
			menu.Opened += (object _, RoutedEventArgs _) =>
			{
				bool flag = IsDone(m);
				System.Windows.Controls.MenuItem menuItem = done;
				string header = ((!flag) ? (hi ? "✓  ह\u094b गय\u093e म\u093eर\u094dक कर\u0947\u0902" : "✓  Mark as done") : (hi ? "ह\u094b गय\u093e हट\u093eए\u0901" : "Mark as not done"));
				menuItem.Header = header;
				done.Foreground = (flag ? ToolInk : DoneGreen);
			};
		}
		return menu;
		System.Windows.Controls.MenuItem Item(string header, Action run)
		{
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = header
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				try
				{
					run();
				}
				catch
				{
				}
			};
			menu.Items.Add(menuItem);
			return menuItem;
		}
	}

	private void ForwardPick(ChatMessage m)
	{
		LanChat chat = LanChat.Main;
		if (chat == null)
		{
			return;
		}
		bool hi = HelpText.Hi;
		List<ChatPeer> peers = chat.Peers;
		if (peers.Count == 0)
		{
			PromptWindow.Info(this, hi ? "आग\u0947 भ\u0947ज\u0947\u0902" : "Forward", hi ? "अभ\u0940 द\u0941क\u093eन म\u0947\u0902 क\u094bई द\u0942सर\u093e PC नह\u0940\u0902 ह\u0948।" : "No other PC of the shop is on the list yet.");
			return;
		}
		Window win = new Window
		{
			Title = (hi ? "आग\u0947 भ\u0947ज\u0947\u0902" : "Forward"),
			Owner = this,
			SizeToContent = SizeToContent.Height,
			Width = 340.0,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ResizeMode = ResizeMode.NoResize,
			Background = System.Windows.Media.Brushes.White,
			ShowInTaskbar = false
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0, 14.0, 16.0, 0.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (hi ? "क\u093fस\u0947 भ\u0947जन\u093e ह\u0948?" : "Send this to"),
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = LanChat.Short((m.Text.Length > 0) ? m.Text : ("\ud83d\udcc4 " + m.FileName), 90),
			FontSize = 11.5,
			Foreground = Muted,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 10.0)
		});
		System.Windows.Controls.ListBox list = new System.Windows.Controls.ListBox
		{
			MaxHeight = 260.0,
			BorderThickness = new Thickness(1.0),
			FontSize = 12.5
		};
		list.Items.Add(new ListBoxItem
		{
			Content = (hi ? "सब ल\u094bग (प\u0942र\u0940 द\u0941क\u093eन)" : "Everyone (the whole shop)"),
			Tag = "*"
		});
		foreach (ChatPeer item in peers)
		{
			list.Items.Add(new ListBoxItem
			{
				Content = ((item.Name.Length > 0) ? item.Name : ("PC " + item.Id.Substring(0, Math.Min(6, item.Id.Length)))) + (item.Online ? "" : (hi ? "  (ब\u0902द — च\u093eल\u0942 ह\u094bत\u0947 ह\u0940 म\u093fल\u0947ग\u093e)" : "  (off — gets it when back)")),
				Tag = item.Id
			});
		}
		list.SelectedIndex = 0;
		stackPanel.Children.Add(list);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = (hi ? "रहन\u0947 द\u0947\u0902" : "Cancel"),
			Style = (Style)FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = (hi ? "भ\u0947ज\u0947\u0902" : "Send"),
			Style = (Style)FindResource("DlgPrimary")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			win.Close();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			if (!((list.SelectedItem as ListBoxItem)?.Tag is string text))
			{
				win.Close();
			}
			else
			{
				string forwardFrom = ((m.ForwardFrom.Length > 0) ? m.ForwardFrom : ((!m.Mine) ? ((m.FromName.Length > 0) ? m.FromName : "PC") : ((chat.SelfName.Length > 0) ? chat.SelfName : "me")));
				if (m.LinkPath.Length > 0)
				{
					chat.Send(text, m.Text, new MsgExtras
					{
						ForwardFrom = forwardFrom,
						LinkPath = m.LinkPath,
						LinkName = m.LinkName
					});
				}
				else
				{
					if (m.FileName.Length > 0 && m.FilePath.Length > 0 && File.Exists(m.FilePath))
					{
						chat.SendFile(text, m.FilePath, forwardFrom);
					}
					if (m.Text.Length > 0)
					{
						chat.Send(text, m.Text, new MsgExtras
						{
							ForwardFrom = forwardFrom
						});
					}
				}
				win.Close();
				SwitchToConv(text);
			}
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(new Border
		{
			Margin = new Thickness(-16.0, 14.0, -16.0, 0.0),
			Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 245, 248)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(226, 228, 233)),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Child = stackPanel2
		});
		win.Content = stackPanel;
		win.ShowDialog();
	}

	private void MakeTaskFrom(ChatMessage m)
	{
		string s;
		if (m.Text.Length > 0)
		{
			s = m.Text;
		}
		else
		{
			s = ((m.LinkName.Length > 0) ? m.LinkName : m.FileName);
		}
		string text = LanChat.Short(s, 180);
		if (text.Length == 0)
		{
			return;
		}
		string text2;
		if (m.Mine)
		{
			text2 = ((_conv != "*") ? _conv : (LanChat.Main?.SelfId ?? ""));
		}
		else
		{
			text2 = LanChat.Main?.SelfId ?? "";
		}
		AssignTo((text2.Length > 0) ? text2 : "*");
		_ntTitle.Text = text;
		if (m.LinkPath.Length > 0)
		{
			_ntNote.Text = m.LinkPath;
		}
		else if (m.FileName.Length > 0 && m.Text.Length > 0)
		{
			_ntNote.Text = "\ud83d\udcc4 " + m.FileName;
		}
		foreach (ComboBoxItem item in _ntWho.Items.OfType<ComboBoxItem>())
		{
			if (item.Tag is string text3 && text3 == text2)
			{
				_ntWho.SelectedItem = item;
				break;
			}
		}
		_ntTitle.Focus();
		_ntTitle.CaretIndex = _ntTitle.Text.Length;
	}

	private UIElement ReplyCard(ChatMessage m)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 3.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		Border element = new Border
		{
			Width = 3.0,
			Background = (m.Mine ? OnBlue : Accent),
			CornerRadius = new CornerRadius(2.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = ((m.ReplyName.Length > 0) ? m.ReplyName : (HelpText.Hi ? "जव\u093eब" : "In reply to")),
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = (m.Mine ? OnBlue : Accent)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = m.ReplyText,
			FontSize = 11.0,
			Foreground = (m.Mine ? OnBlueDim : Muted),
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxWidth = 380.0
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(element);
		grid.Children.Add(stackPanel);
		Border border = new Border
		{
			Background = (m.Mine ? OnBlueCard : System.Windows.Media.Brushes.White),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(8.0, 5.0, 10.0, 5.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 2.0, 0.0, 4.0),
			Child = grid
		};
		if (m.ReplyTo.Length > 0)
		{
			border.Cursor = System.Windows.Input.Cursors.Hand;
			border.ToolTip = (HelpText.Hi ? "ज\u093fस ब\u093eत क\u093e जव\u093eब ह\u0948, वह\u093e\u0901 ज\u093eए\u0901" : "Go to the line this answers");
			border.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				//IL_0072: Unknown result type (might be due to invalid IL or missing references)
				//IL_0077: Unknown result type (might be due to invalid IL or missing references)
				//IL_0090: Expected Obj, but got Unknown
				e.Handled = true;
				if (_byMid.TryGetValue(m.ReplyTo, out System.Windows.Controls.Panel target))
				{
					target.BringIntoView();
					System.Windows.Media.Brush glow = target.Background;
					target.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, 246, 229));
					DispatcherTimer back = new DispatcherTimer
					{
						Interval = TimeSpan.FromSeconds(1.2)
					};
					back.Tick += (object? obj, EventArgs e2) =>
					{
						back.Stop();
						target.Background = glow;
					};
					back.Start();
				}
			};
		}
		return border;
	}

	private void SendFileNow()
	{
		if (LanChat.Main != null)
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
			{
				Title = ((_conv == "*") ? "Send file(s) to everyone online" : "Send file(s)"),
				Filter = "All files (*.*)|*.*",
				Multiselect = true
			};
			if (openFileDialog.ShowDialog(this) == true)
			{
				OfferFiles(openFileDialog.FileNames);
			}
		}
	}

	private void OfferFiles(string[] files)
	{
		LanChat main = LanChat.Main;
		if (main == null || files.Length == 0)
		{
			return;
		}
		bool hi = HelpText.Hi;
		List<(string, string)> list = files.Select((string f) => (Path: f, Unc: NetworkPath.ToUnc(f))).ToList();
		List<(string, string)> list2 = list.Where(((string Path, string Unc) x) => x.Unc != null).ToList();
		if (list2.Count > 0)
		{
			string text = ((files.Length == 1) ? System.IO.Path.GetFileName(files[0]) : (files.Length + (hi ? " फ\u093c\u093eइल\u0947\u0902" : " files")));
			string text2;
			if (list2.Count != files.Length)
			{
				text2 = (hi ? (list2.Count + " न\u0947टवर\u094dक पर ह\u0948\u0902; ब\u093eक\u093c\u0940 भ\u0947जन\u0940 ह\u0940 पड\u093c\u0947\u0902ग\u0940।") : (list2.Count + " of them are on the network; the rest have to be sent."));
			}
			else
			{
				text2 = (hi ? "य\u0947 न\u0947टवर\u094dक पर ह\u0948\u0902, इसल\u093fए ब\u093eक\u093c\u0940 PC इन\u094dह\u0947\u0902 वह\u0940\u0902 स\u0947 ख\u094bल सकत\u0947 ह\u0948\u0902।" : "These are already on the shop's network, so the other PCs can open them where they are.");
			}
			if (PromptWindow.Ask(this, hi ? "ल\u093f\u0902क भ\u0947ज\u0947\u0902 य\u093e फ\u093c\u093eइल?" : "Send the link, or the file?", text + "\n\n" + text2 + "\n\n" + (hi ? "ल\u093f\u0902क त\u0941र\u0902त ज\u093eत\u093e ह\u0948 और जगह नह\u0940\u0902 ल\u0947त\u093e — पर फ\u093c\u093eइल वह\u0940\u0902 रहन\u0940 च\u093eह\u093fए। फ\u093c\u093eइल भ\u0947जन\u0947 पर उसक\u0940 अपन\u0940 क\u0949प\u0940 स\u093eमन\u0947 व\u093eल\u0947 क\u0947 प\u093eस चल\u0940 ज\u093eत\u0940 ह\u0948।" : "A link goes instantly and takes no space — but the file has to stay where it is. Sending the file gives them their own copy."), hi ? "ल\u093f\u0902क भ\u0947ज\u0947\u0902" : "Send the link", hi ? "फ\u093c\u093eइल भ\u0947ज\u0947\u0902" : "Send the file"))
			{
				if (!FileInUse.ConfirmClosed(this, list2.Select(((string Path, string Unc) x) => x.Path), hi))
				{
					return;
				}
				{
					foreach (var (path, text3) in list)
					{
						if (text3 == null)
						{
							main.SendFile(_conv, path);
							continue;
						}
						main.Send(_conv, System.IO.Path.GetFileName(path), new MsgExtras
						{
							LinkPath = text3,
							LinkName = System.IO.Path.GetFileName(path)
						});
					}
					return;
				}
			}
		}
		foreach (string path2 in files)
		{
			main.SendFile(_conv, path2);
		}
	}

	private UIElement LinkCard(ChatMessage m)
	{
		return new Border
		{
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(246, 210, 184)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Margin = new Thickness(0.0, 2.0, 0.0, 4.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			MaxWidth = 340.0,
			Child = NetLinkView.Build(this, m.LinkPath, m.LinkName, StatusToast)
		};
	}

	private void StatusToast(string text)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected Obj, but got Unknown
		FootStatus.Text = text;
		DispatcherTimer t = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2.5)
		};
		t.Tick += (object? _, EventArgs _) =>
		{
			t.Stop();
			ApplyLayout();
		};
		t.Start();
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
