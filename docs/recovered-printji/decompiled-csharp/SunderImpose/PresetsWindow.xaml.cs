using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class PresetsWindow : FluentWindow, IComponentConnector
{
	private readonly MainWindow _main;

	private List<Preset> _presets;

	private static readonly SolidColorBrush InkBrush = new SolidColorBrush(Color.FromRgb(29, 29, 31));

	private static readonly SolidColorBrush Ink2Brush = new SolidColorBrush(Color.FromRgb(138, 138, 142));

	private static readonly SolidColorBrush LineBrush = new SolidColorBrush(Color.FromRgb(228, 231, 236));

	public PresetsWindow(MainWindow main)
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			HelpText.ApplyTips((DependencyObject)(object)this, "presets");
		};
		_main = main;
		_presets = PresetStore.MergeFactory();
		BuildList();
		SaveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SaveCurrent();
		};
		NameBox.KeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				e.Handled = true;
				SaveCurrent();
			}
		};
		ExportBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ExportAll();
		};
		ImportBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ImportFile();
		};
		FactoryBtn.Click += (object _, RoutedEventArgs _) =>
		{
			int num = PresetStore.RestoreFactory();
			_presets = PresetStore.MergeFactory();
			BuildList();
			PersistMenu();
			StatusText.Text = ((num > 0) ? $"{num} Sunder preset(s) restored in original form." : "All Sunder presets are already here — delete one and this brings it back.");
		};
	}

	private static string SpecText(Preset p)
	{
		if (p.IsBorder)
		{
			BorderFitSettings b = p.Border ?? new BorderFitSettings();
			string size = b.Size;
			string text;
			if (size == "keep")
			{
				text = "design size + border";
			}
			else
			{
				text = ((!(size == "custom")) ? (BorderFit.Sizes.FirstOrDefault((BorderFit.PageSize z) => z.Key == b.Size)?.Label ?? b.Size).Split(" — ")[0] : $"{b.CustomWMm:0.#}×{b.CustomHMm:0.#} mm");
			}
			string value = text;
			string value2 = b.Fill.Fill switch
			{
				"solid" => "one colour", 
				"gradient" => "gradient", 
				"mirror" => "mirrored edges", 
				_ => "edges continued", 
			};
			double num = Math.Max(Math.Max(b.Fill.TrimTopMm, b.Fill.TrimBottomMm), Math.Max(b.Fill.TrimLeftMm, b.Fill.TrimRightMm));
			string text2 = $"Border Fit  ·  {value}  ·  {b.BorderMm:0.#} mm border  ·  {value2}";
			if (num > 0.0)
			{
				text2 += $"  ·  trim {num:0.#} mm";
			}
			if (b.CutMarks)
			{
				text2 += "  ·  cut marks";
			}
			return text2 + "  ·  PDF + photos";
		}
		string value3 = ((p.Mode == 1) ? "Cut stack" : "N-up");
		string text3;
		if (p.SheetIndex >= 0 && p.SheetIndex < SheetSizes.Presets.Length)
		{
			text3 = SheetSizes.Presets[p.SheetIndex].Name;
		}
		else
		{
			text3 = ((!string.IsNullOrWhiteSpace(p.SheetName)) ? p.SheetName : $"{p.CustomW:0.#}×{p.CustomH:0.#}");
		}
		text3 = text3.Replace(" in", "″").Replace(" (", " · ").Replace(")", "");
		string text4 = $"{value3}  ·  {text3}  ·  {p.Rows:0}×{p.Columns:0}";
		if (p.Duplex)
		{
			text4 += "  ·  duplex";
		}
		if (p.CropOuter)
		{
			text4 += "  ·  cut marks";
		}
		return text4;
	}

	private void BuildList()
	{
		ListPanel.Children.Clear();
		foreach (Preset preset2 in _presets)
		{
			Preset preset = preset2;
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = preset2.Name,
				FontSize = 14.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = InkBrush
			};
			System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
			{
				Text = SpecText(preset2),
				FontSize = 11.5,
				Foreground = Ink2Brush,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
				TextWrapping = TextWrapping.Wrap
			};
			StackPanel stackPanel = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel2.Children.Add(element);
			if (preset2.Factory)
			{
				stackPanel2.Children.Add(new Border
				{
					Background = new SolidColorBrush(Color.FromRgb(239, 230, 247)),
					CornerRadius = new CornerRadius(8.0),
					Padding = new Thickness(7.0, 1.0, 7.0, 2.0),
					Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center,
					Child = new System.Windows.Controls.TextBlock
					{
						Text = "Sunder",
						FontSize = 10.0,
						Foreground = new SolidColorBrush(Color.FromRgb(92, 46, 145))
					}
				});
			}
			stackPanel.Children.Add(stackPanel2);
			stackPanel.Children.Add(element2);
			ToggleSwitch toggleSwitch = new ToggleSwitch
			{
				IsChecked = preset2.InContextMenu,
				Content = "Right-click",
				FontSize = 11.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				ToolTip = "Show this preset when you right-click a PDF in Windows Explorer"
			};
			toggleSwitch.Checked += (object _, RoutedEventArgs _) =>
			{
				preset.InContextMenu = true;
				PersistMenu();
			};
			toggleSwitch.Unchecked += (object _, RoutedEventArgs _) =>
			{
				preset.InContextMenu = false;
				PersistMenu();
			};
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = "Apply",
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_main.ApplyPreset(preset);
				StatusText.Text = "“" + preset.Name + "” applied — the canvas is set up.";
			};
			Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
			{
				Content = "✕",
				Appearance = ControlAppearance.Transparent,
				Padding = new Thickness(8.0, 4.0, 8.0, 4.0),
				VerticalAlignment = VerticalAlignment.Center,
				Foreground = Ink2Brush,
				ToolTip = "Delete this preset"
			};
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				if (PromptWindow.Ask(this, "Delete preset", "Delete “" + preset.Name + "”?\n\nIt also disappears from the right-click menu.", "Delete", "Cancel"))
				{
					_presets.Remove(preset);
					PersistMenu();
					BuildList();
					StatusText.Text = "Deleted “" + preset.Name + "”.";
				}
			};
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			Grid.SetColumn(stackPanel, 0);
			Grid.SetColumn(toggleSwitch, 1);
			Grid.SetColumn(button, 2);
			Grid.SetColumn(button2, 3);
			grid.Children.Add(stackPanel);
			grid.Children.Add(toggleSwitch);
			grid.Children.Add(button);
			grid.Children.Add(button2);
			Border card = new Border
			{
				Background = Brushes.White,
				BorderBrush = LineBrush,
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(14.0, 11.0, 10.0, 11.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
				Child = grid
			};
			SolidColorBrush accent = new SolidColorBrush(Color.FromRgb(242, 107, 29));
			card.MouseEnter += (object _, MouseEventArgs _) =>
			{
				card.BorderBrush = accent;
			};
			card.MouseLeave += (object _, MouseEventArgs _) =>
			{
				card.BorderBrush = LineBrush;
			};
			ListPanel.Children.Add(card);
		}
		if (_presets.Count == 0)
		{
			ListPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No presets yet.\nSet up a job on the canvas, then save it here with a name.",
				FontSize = 12.5,
				Foreground = Ink2Brush,
				TextAlignment = TextAlignment.Center,
				Margin = new Thickness(0.0, 30.0, 0.0, 0.0)
			});
		}
		int value = Enumerable.Count(_presets, (Preset p) => p.InContextMenu);
		CountText.Text = $"{_presets.Count} preset(s) · {value} on the right-click menu";
	}

	private void PersistMenu()
	{
		PresetStore.Save(_presets);
		ContextMenuService.Sync(_presets);
		int num = Enumerable.Count(_presets, (Preset p) => p.InContextMenu);
		CountText.Text = $"{_presets.Count} preset(s) · {num} on the right-click menu";
		StatusText.Text = ((num == 0) ? "Right-click menu is empty now." : $"{num} preset(s) live on the Explorer right-click menu.");
	}

	private void SaveCurrent()
	{
		string name = (NameBox.Text ?? "").Trim();
		if (name.Length == 0)
		{
			StatusText.Text = "Type a name first — e.g.  Shaadi card 8-up 12×18.";
			NameBox.Focus();
			return;
		}
		Preset preset = _main.CapturePreset(name);
		preset.EnsureId();
		int num = _presets.FindIndex((Preset p) => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
		if (num >= 0)
		{
			preset.Id = _presets[num].Id;
			preset.InContextMenu = _presets[num].InContextMenu;
			_presets[num] = preset;
		}
		else
		{
			_presets.Add(preset);
		}
		PersistMenu();
		BuildList();
		NameBox.Clear();
		StatusText.Text = "Saved “" + name + "”. Flip its “Right-click” switch to use it from Windows Explorer.";
	}

	private void ExportAll()
	{
		if (_presets.Count == 0)
		{
			StatusText.Text = "Nothing to export yet.";
			return;
		}
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Filter = "PrintJi presets (*.json)|*.json",
			Title = "Export presets",
			FileName = $"SunderAI-presets-{DateTime.Now:yyyy-MM-dd}.json"
		};
		if (!OutputFile.Pick(this, saveFileDialog))
		{
			return;
		}
		try
		{
			File.WriteAllText(saveFileDialog.FileName, JsonSerializer.Serialize(_presets, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			StatusText.Text = $"Exported {_presets.Count} preset(s) — share this file, or send it to Sunder AI Labs to ship in updates.";
			try
			{
				Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + saveFileDialog.FileName + "\"")
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = OutputFile.Explain(ex, "Export failed: ");
		}
	}

	private void ImportFile()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = "PrintJi presets (*.json)|*.json",
			Title = "Import presets"
		};
		if (openFileDialog.ShowDialog() != true)
		{
			return;
		}
		try
		{
			List<Preset>? obj = JsonSerializer.Deserialize<List<Preset>>(File.ReadAllText(openFileDialog.FileName)) ?? new List<Preset>();
			int num = 0;
			foreach (Preset p in obj)
			{
				p.EnsureId();
				if (!_presets.Any((Preset x) => x.Id == p.Id))
				{
					p.Factory = false;
					_presets.Add(p);
					num++;
				}
			}
			PersistMenu();
			BuildList();
			StatusText.Text = ((num == 0) ? "Nothing new — every preset in that file is already here." : $"Imported {num} preset(s).");
		}
		catch (Exception ex)
		{
			StatusText.Text = "Import failed: " + ex.Message;
		}
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}
}
