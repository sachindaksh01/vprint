using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal sealed class OrderDialog : CustSheet
{
	private readonly CustNotesStore _store;

	private readonly string _cid;

	private readonly System.Windows.Controls.TextBox _oname;

	private readonly System.Windows.Controls.TextBox _item;

	private readonly System.Windows.Controls.TextBox _qty;

	private readonly System.Windows.Controls.TextBox _det;

	private readonly Func<string> _print;

	private readonly Func<string> _fileMode;

	private readonly ComboBox _who = new ComboBox
	{
		FontSize = 12.5,
		Height = 32.0,
		Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
	};

	private readonly StackPanel _filePane = new StackPanel
	{
		Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
	};

	private readonly List<string> _uploads = new List<string>();

	private readonly List<CnLink> _links = new List<CnLink>();

	public static bool Add(Window owner, CustNotesStore store, string cid)
	{
		return new OrderDialog(store, cid)
		{
			Owner = owner
		}.ShowDialog() == true;
	}

	internal static Window ForRender(CustNotesStore store, string cid)
	{
		return new OrderDialog(store, cid);
	}

	private OrderDialog(CustNotesStore store, string cid)
		: base("New order", "For " + (store.Find(cid)?.Name ?? "this customer") + " — kept in their record, where everyone in the shop can see it.", 470.0)
	{
		_store = store;
		_cid = cid;
		_oname = Field("Name", "What the job is called — e.g. Wedding cards, Diwali calendar");
		_item = Field("Item", "e.g. Visiting card, 350 gsm, matt lamination");
		_qty = Field("Qty", "e.g. 1000", "", 40);
		_det = Field("Details", "Size, colours, finishing, delivery date — anything the next person needs", "", 1500, multi: true);
		_print = Segments("Printing", new (string, string)[2]
		{
			("digital", "Digital"),
			("offset", "Offset")
		}, "", out Action<string> setPrint);
		_fileMode = Segments("File", new (string, string)[3]
		{
			("", "No file"),
			("upload", "Upload a file"),
			("link", "Link from the network")
		}, "", out Action<string> setFile, (string _) =>
		{
			PaintFiles();
		});
		Body.Children.Add(_filePane);
		Body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Who is handling it",
			FontSize = 12.0,
			FontWeight = FontWeights.Medium,
			Foreground = CustSheet.Ink,
			Margin = new Thickness(1.0, 0.0, 0.0, 4.0)
		});
		_who.Items.Add(new ComboBoxItem
		{
			Content = "Not assigned yet",
			Tag = ""
		});
		foreach (var (text, text2) in ShopPeople.All())
		{
			_who.Items.Add(new ComboBoxItem
			{
				Content = ((text == store.Me) ? (text2 + "  (me)") : text2),
				Tag = text
			});
		}
		_who.SelectedIndex = 0;
		Body.Children.Add(_who);
		Primary("Add order").Click += (object _, RoutedEventArgs _) =>
		{
			Submit();
		};
		UseDraft("cn:order:" + cid, () => new Dictionary<string, string>
		{
			["oname"] = _oname.Text,
			["item"] = _item.Text,
			["qty"] = _qty.Text,
			["det"] = _det.Text,
			["print"] = _print(),
			["file"] = _fileMode(),
			["uploads"] = Drafts.List(_uploads),
			["links"] = ((_links.Count > 0) ? Drafts.Json(_links) : ""),
			["who"] = ((_who.SelectedItem as ComboBoxItem)?.Tag as string) ?? ""
		}, (Dictionary<string, string> d) =>
		{
			_oname.Text = Drafts.Field(d, "oname");
			_item.Text = Drafts.Field(d, "item");
			_qty.Text = Drafts.Field(d, "qty");
			_det.Text = Drafts.Field(d, "det");
			setPrint(Drafts.Field(d, "print"));
			_uploads.Clear();
			_uploads.AddRange(Drafts.ReadList(Drafts.Field(d, "uploads")).Where(File.Exists));
			_links.Clear();
			_links.AddRange(Drafts.ReadJson<List<CnLink>>(Drafts.Field(d, "links")) ?? new List<CnLink>());
			setFile(Drafts.Field(d, "file"));
			string who = Drafts.Field(d, "who");
			_who.SelectedIndex = Math.Max(0, _who.Items.Cast<ComboBoxItem>().ToList().FindIndex((ComboBoxItem i) => i.Tag as string == who));
		});
		Loaded += (object _, RoutedEventArgs _) =>
		{
			_oname.Focus();
		};
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0010: Invalid comparison between Unknown and I4
			if ((int)e.Key == 65 && (int)Keyboard.Modifiers == 2 && _fileMode() == "upload" && (!(Keyboard.FocusedElement is System.Windows.Controls.TextBox { IsFocused: not false }) || !Clipboard.ContainsText()))
			{
				string text3 = ChatWindow.SaveClipboardImage(TempFiles.Dir);
				if (text3 != null)
				{
					_uploads.Add(Drafts.Keep(text3));
					PaintFiles();
					SaveDraftNow();
					e.Handled = true;
				}
			}
		};
		PaintFiles();
	}

	private void PaintFiles()
	{
		_filePane.Children.Clear();
		string text = _fileMode();
		if (text.Length == 0)
		{
			return;
		}
		bool link = text == "link";
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = (link ? "Choose the file on the network…" : "Choose file…"),
			Style = CustSheet.Res("RowButton"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Pick(link);
		};
		_filePane.Children.Add(button);
		_filePane.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (link ? "Nothing is uploaded — the others open it from the shared folder. Only the file name shows." : "A copy goes to the shop's cloud and stays with this order. You can also paste a screenshot (Ctrl+V)."),
			FontSize = 11.0,
			Foreground = CustSheet.Faint,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(1.0, 0.0, 0.0, 6.0)
		});
		foreach (string item in link ? _links.Select((CnLink l) => l.name) : _uploads.Select(Path.GetFileName))
		{
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
			};
			Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
			{
				Content = "✕",
				Style = CustSheet.Res("RowButton"),
				Padding = new Thickness(7.0, 1.0, 7.0, 1.0),
				MinWidth = 0.0
			};
			string n = item ?? "";
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				if (link)
				{
					_links.RemoveAll((CnLink l) => l.name == n);
				}
				else
				{
					_uploads.RemoveAll((string u) => Path.GetFileName(u) == n);
				}
				PaintFiles();
			};
			DockPanel.SetDock(button2, Dock.Right);
			dockPanel.Children.Add(button2);
			dockPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = (link ? "\ud83d\udd17 " : "\ud83d\udcce ") + n,
				FontSize = 12.5,
				Foreground = CustSheet.Ink,
				VerticalAlignment = VerticalAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			_filePane.Children.Add(dockPanel);
		}
	}

	private void Pick(bool link)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Multiselect = true,
			Title = (link ? "Choose the file on the shop's network" : "Choose the file for this order")
		};
		if (openFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		string[] fileNames = openFileDialog.FileNames;
		foreach (string text in fileNames)
		{
			if (!link)
			{
				if (!_uploads.Contains(text))
				{
					_uploads.Add(text);
				}
				continue;
			}
			string unc = NetworkPath.ToUnc(text);
			if (unc == null)
			{
				PromptWindow.Info(this, "Not on the network", Path.GetFileName(text) + " is on this PC only — the other PCs cannot open it from there.\n\nChoose \"Upload a file\" instead, or pick it from a shared folder.");
			}
			else if (!_links.Any((CnLink l) => l.path.Equals(unc, StringComparison.OrdinalIgnoreCase)))
			{
				_links.Add(new CnLink
				{
					path = unc,
					name = Path.GetFileName(text)
				});
			}
		}
		PaintFiles();
	}

	private void Submit()
	{
		if (_oname.Text.Trim().Length == 0 && _item.Text.Trim().Length == 0)
		{
			PromptWindow.Info(this, Title, "Give the order a name or an item.");
			return;
		}
		string wid = "";
		string wname = "";
		if (_who.SelectedItem is ComboBoxItem { Tag: var tag })
		{
			string id = tag as string;
			if (id != null && id.Length > 0)
			{
				wid = id;
				wname = ShopPeople.All().FirstOrDefault(((string Id, string Name) p) => p.Id == id).Name ?? "";
			}
		}
		string text = _fileMode();
		_store.AddOrder(_cid, _oname.Text, _item.Text, _qty.Text, _det.Text, _print(), (text == "upload") ? _uploads : null, (text == "link") ? _links : null, wid, wname);
		DialogResult = true;
	}
}
