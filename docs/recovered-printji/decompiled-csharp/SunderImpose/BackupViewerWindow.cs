using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SunderImpose;

public sealed class BackupViewerWindow : Window
{
	private static readonly SolidColorBrush Ink = new SolidColorBrush(Color.FromRgb(31, 42, 60));

	private static readonly SolidColorBrush Muted = new SolidColorBrush(Color.FromRgb(107, 120, 144));

	private readonly ChatBackupStore _backup;

	private readonly ListBox _people = new ListBox
	{
		BorderThickness = new Thickness(0.0),
		Background = Brushes.Transparent,
		HorizontalContentAlignment = HorizontalAlignment.Stretch
	};

	private readonly ComboBox _convs = new ComboBox
	{
		FontSize = 12.5,
		Height = 30.0,
		Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
	};

	private readonly StackPanel _lines = new StackPanel();

	private readonly ScrollViewer _scroll = new ScrollViewer
	{
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		Padding = new Thickness(12.0, 4.0, 12.0, 8.0)
	};

	private readonly TextBlock _status = new TextBlock
	{
		FontSize = 11.5,
		Foreground = Muted,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
	};

	private readonly Dictionary<string, string> _names = new Dictionary<string, string>();

	private List<ChatMessage> _history = new List<ChatMessage>();

	private string _person = "";

	private bool _loading = true;

	public static void Open(Window owner)
	{
		if (ChatBackup.Main != null)
		{
			BackupViewerWindow backupViewerWindow = new BackupViewerWindow(ChatBackup.Main);
			backupViewerWindow.Owner = owner;
			backupViewerWindow.Show();
		}
	}

	internal static Window ForRender(ChatBackupStore backup, List<ChatBackupStore.Person> people, string person, List<ChatMessage> history)
	{
		BackupViewerWindow backupViewerWindow = new BackupViewerWindow(backup, load: false);
		backupViewerWindow.FillPeople(people, "");
		backupViewerWindow._person = person;
		backupViewerWindow._history = history;
		foreach (IGrouping<string, ChatMessage> item in from m in history
			group m by m.Conv)
		{
			backupViewerWindow._convs.Items.Add(new ComboBoxItem
			{
				Content = ((item.Key == "*") ? "Everyone" : ("with " + backupViewerWindow.NameOf(item.Key))) + $"  ·  {item.Count():N0} lines",
				Tag = item.Key
			});
		}
		backupViewerWindow._status.Text = $"{backupViewerWindow.NameOf(person)} — {history.Count:N0} lines. Read-only: this is the backup, nothing here is sent.";
		foreach (ListBoxItem item2 in (IEnumerable)backupViewerWindow._people.Items)
		{
			if (item2.Tag as string == person)
			{
				backupViewerWindow._people.SelectedItem = item2;
				break;
			}
		}
		if (backupViewerWindow._convs.Items.Count > 0)
		{
			backupViewerWindow._convs.SelectedIndex = 0;
		}
		return backupViewerWindow;
	}

	private BackupViewerWindow(ChatBackupStore backup, bool load = true)
	{
		_backup = backup;
		Title = "Chat backup";
		Width = 900.0;
		Height = 620.0;
		MinWidth = 640.0;
		MinHeight = 420.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		WindowFit.Apply(this);
		Background = Brushes.White;
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(250.0)
				},
				new ColumnDefinition()
			}
		};
		DockPanel dockPanel = new DockPanel
		{
			Background = new SolidColorBrush(Color.FromRgb(247, 249, 252))
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(14.0, 14.0, 14.0, 8.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = "Chat backup",
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ink
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "Everyone whose chats are in your shop's cloud. Pick a person to read their conversations — also of a PC that no longer works.",
			FontSize = 11.5,
			Foreground = Muted,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
		});
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		dockPanel.Children.Add(_people);
		_people.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (_loading && _people.SelectedItem is ListBoxItem { Tag: string tag })
			{
				LoadPerson(tag);
			}
		};
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(14.0, 12.0, 14.0, 12.0)
		};
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)_status,
				(UIElement)_convs
			}
		};
		DockPanel.SetDock(element, Dock.Top);
		dockPanel2.Children.Add(element);
		_scroll.Content = _lines;
		dockPanel2.Children.Add(_scroll);
		_convs.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			ShowConv();
		};
		Border element2 = new Border
		{
			Width = 1.0,
			Background = new SolidColorBrush(Color.FromRgb(220, 227, 238)),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Grid.SetColumn(dockPanel, 0);
		Grid.SetColumn(element2, 0);
		Grid.SetColumn(dockPanel2, 1);
		grid.Children.Add(dockPanel);
		grid.Children.Add(element2);
		grid.Children.Add(dockPanel2);
		Content = grid;
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				Close();
			}
		};
		LanChat main = LanChat.Main;
		if (main != null)
		{
			_names[main.SelfId] = main.SelfName;
			foreach (ChatPeer peer in main.Peers)
			{
				if (peer.Name.Length > 0)
				{
					_names[peer.Id] = peer.Name;
				}
			}
		}
		_loading = load;
		if (!load)
		{
			return;
		}
		_status.Text = "Asking the cloud who is in the backup…";
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			List<ChatBackupStore.Person> people = _backup.Persons(out string err);
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				FillPeople(people, err);
			}), Array.Empty<object>());
		});
	}

	private string NameOf(string id)
	{
		if (!(id == "*"))
		{
			if (!_names.TryGetValue(id, out string value) || value.Length <= 0)
			{
				return "PC " + id.Substring(0, Math.Min(6, id.Length));
			}
			return value;
		}
		return "Everyone";
	}

	private void FillPeople(List<ChatBackupStore.Person>? people, string err)
	{
		_people.Items.Clear();
		if (people == null)
		{
			_status.Text = ((err.Length > 0) ? err : "The backup could not be reached.");
			return;
		}
		foreach (ChatBackupStore.Person person in people)
		{
			if (person.Name.Length > 0 && !_names.ContainsKey(person.Id))
			{
				_names[person.Id] = person.Name;
			}
		}
		foreach (ChatBackupStore.Person person2 in people)
		{
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(6.0, 5.0, 6.0, 5.0)
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = NameOf(person2.Id),
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = Ink,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = $"{person2.Lines:N0} lines · last {((person2.LastUtc == default(DateTime)) ? "—" : person2.LastUtc.ToLocalTime().ToString("d MMM yyyy"))}",
				FontSize = 10.5,
				Foreground = Muted
			});
			_people.Items.Add(new ListBoxItem
			{
				Content = stackPanel,
				Tag = person2.Id
			});
		}
		_status.Text = ((people.Count == 0) ? "Nothing is in the backup yet — it fills as the shop chats." : "Pick a person on the left.");
	}

	private void LoadPerson(string id)
	{
		_person = id;
		_status.Text = "Bringing " + NameOf(id) + "'s chats from the cloud…";
		_convs.Items.Clear();
		_lines.Children.Clear();
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			List<ChatMessage> lines = _backup.PersonHistory(id, out string err);
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (!(_person != id))
				{
					if (lines == null)
					{
						_status.Text = ((err.Length > 0) ? err : "The backup could not be reached.");
					}
					else
					{
						_history = lines;
						List<(string, int, DateTime)> list = (from m in lines
							group m by m.Conv into g
							select (Conv: g.Key, Count: g.Count(), Last: g.Max((ChatMessage m) => m.AtUtc)) into g
							orderby g.Last descending
							select g).ToList();
						foreach (var item in list)
						{
							ItemCollection items = _convs.Items;
							ComboBoxItem comboBoxItem = new ComboBoxItem
							{
								Content = ((item.Item1 == "*") ? "Everyone" : ("with " + NameOf(item.Item1))) + $"  ·  {item.Item2:N0} lines"
							};
							(comboBoxItem.Tag, _, _) = item;
							items.Add(comboBoxItem);
						}
						_status.Text = $"{NameOf(id)} — {lines.Count:N0} lines in {list.Count} conversation(s). Read-only: this is the backup, nothing here is sent.";
						if (_convs.Items.Count > 0)
						{
							_convs.SelectedIndex = 0;
						}
					}
				}
			}), Array.Empty<object>());
		});
	}

	private void ShowConv()
	{
		_lines.Children.Clear();
		if (!(_convs.SelectedItem is ComboBoxItem { Tag: var tag }))
		{
			return;
		}
		string conv = tag as string;
		if (conv == null)
		{
			return;
		}
		DateTime dateTime = default;
		foreach (ChatMessage item in _history.Where((ChatMessage x) => x.Conv == conv))
		{
			DateTime date = item.AtUtc.ToLocalTime().Date;
			if (date != dateTime)
			{
				_lines.Children.Add(ChatWindow.DayDivider(date));
				dateTime = date;
			}
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(2.0, 7.0, 2.0, 0.0)
			};
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			string text = ((item.FromName.Length > 0) ? item.FromName : NameOf(item.FromId));
			grid.Children.Add(new TextBlock
			{
				Text = text,
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = (item.Mine ? new SolidColorBrush(Color.FromRgb(194, 65, 12)) : Ink)
			});
			TextBlock element = new TextBlock
			{
				Text = item.AtUtc.ToLocalTime().ToString("HH:mm"),
				FontSize = 10.0,
				Foreground = Muted
			};
			Grid.SetColumn(element, 1);
			grid.Children.Add(element);
			stackPanel.Children.Add(grid);
			if (item.ForwardFrom.Length > 0)
			{
				stackPanel.Children.Add(new TextBlock
				{
					Text = "↪ forwarded from " + item.ForwardFrom,
					FontSize = 10.5,
					FontStyle = FontStyles.Italic,
					Foreground = Muted
				});
			}
			if (item.ReplyText.Length > 0)
			{
				stackPanel.Children.Add(new TextBlock
				{
					Text = "↩ " + ((item.ReplyName.Length > 0) ? (item.ReplyName + ": ") : "") + item.ReplyText,
					FontSize = 11.0,
					Foreground = Muted,
					TextTrimming = TextTrimming.CharacterEllipsis
				});
			}
			if (item.LinkPath.Length > 0)
			{
				stackPanel.Children.Add(NetLinkView.Build(this, item.LinkPath, item.LinkName, null, compact: true));
			}
			if (item.FileName.Length > 0)
			{
				TextBlock file = new TextBlock
				{
					FontSize = 12.0,
					Foreground = Ink,
					Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
				};
				file.Inlines.Add(new Run("\ud83d\udcc4 " + item.FileName + "   ")
				{
					FontWeight = FontWeights.SemiBold
				});
				Hyperlink hyperlink = new Hyperlink(new Run("Save from backup…"))
				{
					Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12)),
					TextDecorations = null
				};
				ChatMessage msg = item;
				hyperlink.Click += (object _, RoutedEventArgs _) =>
				{
					SaveFile(msg, file);
				};
				file.Inlines.Add(hyperlink);
				stackPanel.Children.Add(file);
			}
			if (item.Text.Length > 0 && (item.LinkPath.Length <= 0 || !(item.Text == item.LinkName)))
			{
				TextBlock textBlock = new TextBlock
				{
					FontSize = 12.5,
					TextWrapping = TextWrapping.Wrap,
					Foreground = Ink,
					Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
				};
				ChatWindow.AddLinkedText(textBlock, item.Text, mine: false);
				stackPanel.Children.Add(textBlock);
			}
			_lines.Children.Add(stackPanel);
		}
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			_scroll.ScrollToEnd();
		}), (DispatcherPriority)6, Array.Empty<object>());
	}

	private void SaveFile(ChatMessage m, TextBlock line)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			FileName = Path.GetFileName(m.FileName),
			Title = "Save from the chat backup"
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		string dest = saveFileDialog.FileName;
		Run note = new Run("   getting it…")
		{
			Foreground = Muted
		};
		line.Inlines.Add(note);
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			string err = _backup.FetchFile(m, dest);
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Func<string>)(() => note.Text = ((err == null) ? "   saved ✓" : ("   " + err))), Array.Empty<object>());
		});
	}
}
