using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace SunderImpose.Estimate;

public sealed class RatesWindow : FluentWindow
{
	private readonly RateCard _r;

	private readonly StackPanel _stack = new StackPanel
	{
		Margin = new Thickness(22.0, 16.0, 22.0, 18.0)
	};

	private StackPanel _paperGrid = new StackPanel();

	private static readonly SolidColorBrush Grey = new SolidColorBrush(Color.FromRgb(142, 142, 147));

	private static readonly SolidColorBrush Ink = new SolidColorBrush(Color.FromRgb(29, 29, 31));

	public RatesWindow(RateCard rates)
	{
		_r = rates;
		Title = "Rate book — PrintJi Estimate";
		Width = 620.0;
		Height = 760.0;
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ExtendsContentIntoTitleBar = true;
		WindowBackdropType = WindowBackdropType.None;
		Background = new SolidColorBrush(Color.FromRgb(247, 247, 249));
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition()
			},
			Children = { (UIElement)new TitleBar
			{
				Title = Title
			} }
		};
		ScrollViewer element = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Content = _stack
		};
		Grid.SetRow(element, 1);
		grid.Children.Add(element);
		Content = grid;
		Header("Quotation letterhead");
		TextRow("Firm name", () => _r.FirmName, (string v) =>
		{
			_r.FirmName = v;
		});
		TextRow("Contact line (phone · city · GST no)", () => _r.FirmContact, (string v) =>
		{
			_r.FirmContact = v;
		});
		Header("Paper price lists — Rim Kg and per-sheet (18% GST incl) calculate themselves");
		BuildPaperGrid();
		_stack.Children.Add(_paperGrid);
		System.Windows.Controls.TextBlock textBlock = LinkButton("+ Add paper row");
		textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			_r.Papers.Add(new PaperRow
			{
				Brand = "Art Paper",
				Parent = "23x36",
				Gsm = 130.0,
				RateKg = 90.0
			});
			BuildPaperGrid();
		};
		_stack.Children.Add(textBlock);
		Header("Per-sheet finishing (₹ / sheet by machine size)");
		_stack.Children.Add(PerSheetTable());
		Header("Printing — per 1000 impressions (one pass)");
		Row("4-colour", () => _r.Print4CPer1000, (double v) =>
		{
			_r.Print4CPer1000 = v;
		});
		Row("2-colour", () => _r.Print2CPer1000, (double v) =>
		{
			_r.Print2CPer1000 = v;
		});
		Row("1-colour", () => _r.Print1CPer1000, (double v) =>
		{
			_r.Print1CPer1000 = v;
		});
		Row("Minimum per pass (baithak)", () => _r.PrintMinimum, (double v) =>
		{
			_r.PrintMinimum = v;
		});
		Row("Plate (CTP) — per plate", () => _r.PlateEach, (double v) =>
		{
			_r.PlateEach = v;
		});
		Header("Binding — ₹ per book");
		Row("Centre pin", () => _r.CentrePinPerBook, (double v) =>
		{
			_r.CentrePinPerBook = v;
		});
		Row("Perfect", () => _r.PerfectPerBook, (double v) =>
		{
			_r.PerfectPerBook = v;
		});
		Header("Special treatments (your units — used by + Add line)");
		Row("BOPP", () => _r.Bopp, (double v) =>
		{
			_r.Bopp = v;
		});
		Row("Matt", () => _r.Matt, (double v) =>
		{
			_r.Matt = v;
		});
		Row("Thermal", () => _r.Thermal, (double v) =>
		{
			_r.Thermal = v;
		});
		Row("Drip-off", () => _r.DripOff, (double v) =>
		{
			_r.DripOff = v;
		});
		Row("Aquash", () => _r.Aquash, (double v) =>
		{
			_r.Aquash = v;
		});
		Row("Spot UV", () => _r.SpotUv, (double v) =>
		{
			_r.SpotUv = v;
		});
		Row("Full UV", () => _r.FullUv, (double v) =>
		{
			_r.FullUv = v;
		});
		Row("Die", () => _r.DieRate, (double v) =>
		{
			_r.DieRate = v;
		});
		Header("Boxes (per 1000)");
		Row("Embossing", () => _r.EmbossPer1000, (double v) =>
		{
			_r.EmbossPer1000 = v;
		});
		Row("Foil leafing", () => _r.LeafPer1000, (double v) =>
		{
			_r.LeafPer1000 = v;
		});
		Row("Die cutting", () => _r.DieCutPer1000, (double v) =>
		{
			_r.DieCutPer1000 = v;
		});
		Row("Pasting", () => _r.PastePer1000, (double v) =>
		{
			_r.PastePer1000 = v;
		});
		Header("Defaults");
		Row("Wastage sheets", () => _r.DefaultWastageSheets, (double v) =>
		{
			_r.DefaultWastageSheets = (int)v;
		});
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Save rate book",
			Style = (Style)Application.Current.FindResource("DlgPrimary"),
			Margin = new Thickness(0.0, 16.0, 0.0, 4.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			EstimateStore.SaveRates(_r);
			DialogResult = true;
			Close();
		};
		_stack.Children.Add(button);
		_stack.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Saved rates back up to the cloud with your licence automatically.",
			FontSize = 11.0,
			Foreground = Grey
		});
	}

	private void BuildPaperGrid()
	{
		_paperGrid.Children.Clear();
		Grid grid = PaperRowGrid();
		grid.Children.Add(Cap("Brand", 0));
		grid.Children.Add(Cap("Parent", 1));
		grid.Children.Add(Cap("GSM", 2));
		grid.Children.Add(Cap("₹ / kg", 3));
		grid.Children.Add(Cap("Rim Kg", 4));
		grid.Children.Add(Cap("₹ / sheet", 5));
		_paperGrid.Children.Add(grid);
		foreach (PaperRow item in _r.Papers.ToList())
		{
			PaperRow p = item;
			Grid grid2 = PaperRowGrid();
			System.Windows.Controls.TextBox brand = new System.Windows.Controls.TextBox
			{
				Text = p.Brand,
				FontSize = 12.0,
				Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
				Margin = new Thickness(0.0, 1.0, 4.0, 1.0)
			};
			ComboBox parent = new ComboBox
			{
				FontSize = 12.0,
				Margin = new Thickness(0.0, 1.0, 4.0, 1.0)
			};
			string[] array = new string[3] { "23x36", "25x36", "20x30" };
			foreach (string newItem in array)
			{
				parent.Items.Add(newItem);
			}
			parent.SelectedItem = p.Parent;
			System.Windows.Controls.TextBox gsm = new System.Windows.Controls.TextBox
			{
				Text = p.Gsm.ToString("0"),
				FontSize = 12.0,
				TextAlignment = TextAlignment.Right,
				Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
				Margin = new Thickness(0.0, 1.0, 4.0, 1.0)
			};
			System.Windows.Controls.TextBox rate = new System.Windows.Controls.TextBox
			{
				Text = p.RateKg.ToString("0.##"),
				FontSize = 12.0,
				TextAlignment = TextAlignment.Right,
				Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
				Margin = new Thickness(0.0, 1.0, 4.0, 1.0)
			};
			System.Windows.Controls.TextBlock rim = new System.Windows.Controls.TextBlock
			{
				FontSize = 12.0,
				Foreground = Grey,
				TextAlignment = TextAlignment.Right,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
			};
			System.Windows.Controls.TextBlock sheetR = new System.Windows.Controls.TextBlock
			{
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = Ink,
				TextAlignment = TextAlignment.Right,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
			};
			Refresh();
			brand.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				p.Brand = brand.Text;
			};
			parent.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				p.Parent = (parent.SelectedItem as string) ?? p.Parent;
				Refresh();
			};
			gsm.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				if (double.TryParse(gsm.Text, out var result))
				{
					p.Gsm = result;
					Refresh();
				}
			};
			rate.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				if (double.TryParse(rate.Text, out var result))
				{
					p.RateKg = result;
					Refresh();
				}
			};
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = "✕",
				FontSize = 12.0,
				Foreground = Grey,
				Cursor = Cursors.Hand,
				VerticalAlignment = VerticalAlignment.Center,
				TextAlignment = TextAlignment.Center
			};
			textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				_r.Papers.Remove(p);
				BuildPaperGrid();
			};
			Grid.SetColumn(brand, 0);
			Grid.SetColumn(parent, 1);
			Grid.SetColumn(gsm, 2);
			Grid.SetColumn(rate, 3);
			Grid.SetColumn(rim, 4);
			Grid.SetColumn(sheetR, 5);
			Grid.SetColumn(textBlock, 6);
			grid2.Children.Add(brand);
			grid2.Children.Add(parent);
			grid2.Children.Add(gsm);
			grid2.Children.Add(rate);
			grid2.Children.Add(rim);
			grid2.Children.Add(sheetR);
			grid2.Children.Add(textBlock);
			_paperGrid.Children.Add(grid2);
			void Refresh()
			{
				rim.Text = p.RimKg.ToString("0.0");
				sheetR.Text = p.PerParentSheetGst.ToString("0.00");
			}
		}
	}

	private static Grid PaperRowGrid()
	{
		return new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(120.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(84.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(62.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(70.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(66.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(74.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(22.0)
				}
			}
		};
	}

	private static System.Windows.Controls.TextBlock Cap(string t, int col)
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = t,
			FontSize = 10.0,
			Foreground = Grey,
			TextAlignment = ((col >= 2) ? TextAlignment.Right : TextAlignment.Left),
			Margin = new Thickness(0.0, 0.0, 4.0, 2.0)
		};
		Grid.SetColumn(textBlock, col);
		return textBlock;
	}

	private FrameworkElement PerSheetTable()
	{
		string[] array = new string[4] { "15x20", "18x23", "18x25", "20x30" };
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 4.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(110.0)
		});
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			_ = array2[i];
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(80.0)
			});
		}
		for (int j = 0; j < 4; j++)
		{
			grid.RowDefinitions.Add(new RowDefinition());
		}
		for (int k = 0; k < array.Length; k++)
		{
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = array[k],
				FontSize = 11.0,
				Foreground = Grey,
				TextAlignment = TextAlignment.Right,
				Margin = new Thickness(0.0, 0.0, 6.0, 2.0)
			};
			Grid.SetRow(element, 0);
			Grid.SetColumn(element, k + 1);
			grid.Children.Add(element);
		}
		AddPerSheetRow(grid, 1, "UV", _r.UvPerSheet, array);
		AddPerSheetRow(grid, 2, "Lamination", _r.LamPerSheet, array);
		AddPerSheetRow(grid, 3, "Gumming", _r.GumPerSheet, array);
		return grid;
	}

	private void AddPerSheetRow(Grid g, int row, string label, Dictionary<string, double> dict, string[] sizes)
	{
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = label,
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetRow(element, row);
		Grid.SetColumn(element, 0);
		g.Children.Add(element);
		for (int i = 0; i < sizes.Length; i++)
		{
			string key = sizes[i];
			System.Windows.Controls.TextBox box = new System.Windows.Controls.TextBox
			{
				Text = (dict.TryGetValue(key, out var value) ? value.ToString("0.##") : ""),
				FontSize = 12.0,
				TextAlignment = TextAlignment.Right,
				Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
				Margin = new Thickness(0.0, 1.0, 6.0, 1.0)
			};
			box.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				if (double.TryParse(box.Text, out var result))
				{
					dict[key] = result;
				}
			};
			Grid.SetRow(box, row);
			Grid.SetColumn(box, i + 1);
			g.Children.Add(box);
		}
	}

	private void Header(string text)
	{
		_stack.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = new SolidColorBrush(Color.FromRgb(110, 110, 115)),
			Margin = new Thickness(0.0, 16.0, 0.0, 6.0)
		});
	}

	private void Row(string label, Func<double> get, Action<double> set)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(110.0)
		});
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.5
		};
		System.Windows.Controls.TextBox box = new System.Windows.Controls.TextBox
		{
			Text = get().ToString("0.##"),
			TextAlignment = TextAlignment.Right,
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0)
		};
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (double.TryParse(box.Text, out var result))
			{
				set(result);
			}
		};
		Grid.SetColumn(element, 0);
		Grid.SetColumn(box, 1);
		grid.Children.Add(element);
		grid.Children.Add(box);
		_stack.Children.Add(grid);
	}

	private void TextRow(string label, Func<string> get, Action<string> set)
	{
		_stack.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = label,
			FontSize = 12.5,
			Margin = new Thickness(0.0, 3.0, 0.0, 2.0)
		});
		System.Windows.Controls.TextBox box = new System.Windows.Controls.TextBox
		{
			Text = get(),
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0)
		};
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			set(box.Text);
		};
		_stack.Children.Add(box);
	}

	private static System.Windows.Controls.TextBlock LinkButton(string text)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 12.0,
			Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12)),
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
	}
}
