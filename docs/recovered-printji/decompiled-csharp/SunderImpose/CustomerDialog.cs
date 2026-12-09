using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal sealed class CustomerDialog : CustSheet
{
	private readonly CustNotesStore _store;

	private readonly System.Windows.Controls.TextBox _name;

	private readonly System.Windows.Controls.TextBox _firm;

	private readonly System.Windows.Controls.TextBox _mob;

	private readonly StackPanel _similar = new StackPanel
	{
		Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
	};

	private List<(CnCustomer Customer, string Why, int Strength)> _matches = new List<(CnCustomer, string, int)>();

	public string ResultCid { get; private set; } = "";

	public static string? AddNew(Window owner, CustNotesStore store, string prefillName = "")
	{
		CustomerDialog customerDialog = new CustomerDialog(store, prefillName)
		{
			Owner = owner
		};
		if (customerDialog.ShowDialog() != true)
		{
			return null;
		}
		return customerDialog.ResultCid;
	}

	internal static CustomerDialog ForTest(CustNotesStore store)
	{
		return new CustomerDialog(store, "");
	}

	internal static Window ForRender(CustNotesStore store, string name, string firm, string mob)
	{
		CustomerDialog customerDialog = new CustomerDialog(store, name);
		customerDialog._firm.Text = firm;
		customerDialog._mob.Text = mob;
		customerDialog.Refresh();
		return customerDialog;
	}

	private CustomerDialog(CustNotesStore store, string prefill)
		: base("New customer", "Only the shop sees this record. Name is enough; company and mobile help find them later.", 440.0)
	{
		_store = store;
		_name = Field("Name", "The person or the party, as you call them — e.g. Ramesh Sharma", prefill);
		_firm = Field("Company", "Firm / shop name — e.g. Sharma Stationers");
		_mob = Field("Mobile", "Any format — +91, spaces and 0 do not matter", "", 20);
		Body.Children.Add(_similar);
		Primary("Add customer").Click += (object _, RoutedEventArgs _) =>
		{
			Submit();
		};
		UseDraft("cn:newcust", () => new Dictionary<string, string>
		{
			["name"] = _name.Text,
			["firm"] = _firm.Text,
			["mob"] = _mob.Text
		}, (Dictionary<string, string> d) =>
		{
			_name.Text = Drafts.Field(d, "name");
			_firm.Text = Drafts.Field(d, "firm");
			_mob.Text = Drafts.Field(d, "mob");
		});
		System.Windows.Controls.TextBox[] array = new System.Windows.Controls.TextBox[3] { _name, _firm, _mob };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].TextChanged += (object _, TextChangedEventArgs _) =>
			{
				Refresh();
			};
		}
		Loaded += (object _, RoutedEventArgs _) =>
		{
			_name.Focus();
			_name.CaretIndex = _name.Text.Length;
		};
		KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				Submit();
			}
		};
		Refresh();
	}

	private void Refresh()
	{
		_matches = _store.FindSimilar(_name.Text, _firm.Text, _mob.Text);
		_similar.Children.Clear();
		if (_matches.Count == 0)
		{
			return;
		}
		_similar.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "ALREADY IN YOUR CUSTOMERS?",
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = CustSheet.Warn,
			Margin = new Thickness(1.0, 2.0, 0.0, 6.0)
		});
		Border border = new Border
		{
			Style = CustSheet.Res("GroupCard"),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		StackPanel stackPanel = new StackPanel();
		bool flag = true;
		foreach (var match in _matches)
		{
			CnCustomer item = match.Customer;
			string item2 = match.Why;
			int item3 = match.Strength;
			if (!flag)
			{
				stackPanel.Children.Add(new Border
				{
					Style = CustSheet.Res("RowLine")
				});
			}
			flag = false;
			Grid grid = new Grid
			{
				Margin = new Thickness(12.0, 7.0, 10.0, 7.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			StackPanel stackPanel2 = new StackPanel();
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = item.Name,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = CustSheet.Ink,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			string text = string.Join(" · ", new string[2] { item.Firm, item.Mobile }.Where((string s) => s.Length > 0));
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				FontSize = 11.0,
				Foreground = CustSheet.Muted,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock.Inlines.Add(new Run(item2)
			{
				Foreground = ((item3 >= 3) ? CustSheet.Danger : CustSheet.Warn),
				FontWeight = FontWeights.SemiBold
			});
			if (text.Length > 0)
			{
				textBlock.Inlines.Add(new Run("  ·  " + text));
			}
			stackPanel2.Children.Add(textBlock);
			grid.Children.Add(stackPanel2);
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = "Open this one",
				Style = CustSheet.Res("RowButton"),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			string pick = item.Cid;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				ResultCid = pick;
				DialogResult = true;
			};
			Grid.SetColumn(button, 1);
			grid.Children.Add(button);
			stackPanel.Children.Add(grid);
		}
		border.Child = stackPanel;
		_similar.Children.Add(border);
	}

	private void Submit()
	{
		string text = _name.Text.Trim();
		string text2 = _firm.Text.Trim();
		string mobile = _mob.Text.Trim();
		if (text.Length == 0 && text2.Length == 0)
		{
			PromptWindow.Info(this, Title, "Type a name (or at least the company).");
			return;
		}
		if (text.Length == 0)
		{
			text = text2;
		}
		(CnCustomer, string, int) tuple = _matches.FirstOrDefault(((CnCustomer Customer, string Why, int Strength) m) => m.Strength >= 2);
		if (tuple.Item1 != null)
		{
			string text3;
			if (tuple.Item3 >= 3)
			{
				text3 = "has the same mobile number";
			}
			else
			{
				text3 = ((tuple.Item2 == "Same company") ? "has the same company" : "has the same name");
			}
			if (!PromptWindow.Ask(this, "Add a second record?", tuple.Item1.Name + " " + text3 + ".\n\nOne customer, one record keeps the history in one place. Add this as a different customer anyway?", "Add anyway", "Go back"))
			{
				return;
			}
		}
		ResultCid = _store.AddCustomer(text, mobile, text2);
		DialogResult = true;
	}
}
