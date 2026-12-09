using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class OrganizeWindow : FluentWindow, IComponentConnector
{
	private sealed class PageItem
	{
		public string File = "";

		public int PageIndex;

		public int ExtraRotate;

		public Border Cell;

		public System.Windows.Controls.Image Thumb;
	}

	private readonly List<string> _files;

	private readonly List<PageItem> _items = new List<PageItem>();

	private bool _busy;

	private bool _loading = true;

	public OrganizeWindow(List<string> files)
	{
		InitializeComponent();
		WindowFit.Apply(this);
		_files = files;
		SaveBtn.Click += async (object _, RoutedEventArgs _) =>
		{
			await SaveAsync();
		};
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			await LoadPagesAsync();
		};
		KeyDown += (object _, KeyEventArgs k) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)k.Key == 13 && !_busy)
			{
				Close();
			}
		};
	}

	private static bool IsImage(string f)
	{
		return ImageResize.IsImageFile(f);
	}

	private async Task LoadPagesAsync()
	{
		int total = 0;
		foreach (string f in _files)
		{
			if (IsImage(f))
			{
				BitmapImage thumb = await Task.Run(() =>
				{
					BitmapImage bitmapImage = new BitmapImage();
					bitmapImage.BeginInit();
					bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
					bitmapImage.DecodePixelWidth = 300;
					bitmapImage.UriSource = new Uri(f);
					bitmapImage.EndInit();
					((Freezable)bitmapImage).Freeze();
					return bitmapImage;
				});
				AddCell(f, -1, thumb, _files.Count > 1);
				total++;
				StatusText.Text = $"Loading pages… {total}";
				continue;
			}
			if (EnginePdf.IsHuge(f))
			{
				StatusText.Text = Path.GetFileName(f) + " is too large to lay out page by page. Use Split, Common back or Insert on it instead — those handle any size.";
				HintText.Text = "Very large files skip the thumbnail view.";
				continue;
			}
			byte[] bytes;
			int count;
			try
			{
				bytes = await Task.Run(() => File.ReadAllBytes(f));
				count = Conversion.GetPageCount(bytes);
			}
			catch (Exception ex)
			{
				StatusText.Text = Path.GetFileName(f) + ": " + ex.Message;
				continue;
			}
			for (int p = 0; p < count; p++)
			{
				int page = p;
				BitmapImage thumb2 = await Task.Run(() =>
				{
					using SKBitmap bmp = Conversion.ToImage(bytes, page, null, new PDFtoImage.RenderOptions(36));
					BitmapImage bitmapImage = MainWindow.ToBitmapImage(bmp);
					((Freezable)bitmapImage).Freeze();
					return bitmapImage;
				});
				AddCell(f, page, thumb2, page == 0 && _files.Count > 1);
				total++;
				StatusText.Text = $"Loading pages… {total}";
			}
		}
		_loading = false;
		SaveBtn.IsEnabled = _items.Count > 0;
		RenumberAndStatus();
	}

	private void AddCell(string file, int pageIndex, ImageSource thumb, bool firstOfFile)
	{
		PageItem item = new PageItem
		{
			File = file,
			PageIndex = pageIndex
		};
		System.Windows.Controls.Image img = new System.Windows.Controls.Image
		{
			Source = thumb,
			Height = 150.0,
			Stretch = Stretch.Uniform
		};
		System.Windows.Media.RenderOptions.SetBitmapScalingMode((DependencyObject)(object)img, BitmapScalingMode.HighQuality);
		item.Thumb = img;
		Grid grid = new Grid
		{
			Height = 158.0
		};
		grid.Children.Add(img);
		if (firstOfFile)
		{
			Border element = new Border
			{
				Background = new SolidColorBrush(Color.FromArgb(230, 242, 107, 29)),
				CornerRadius = new CornerRadius(5.0),
				Padding = new Thickness(6.0, 1.0, 6.0, 2.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(2.0),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = Path.GetFileNameWithoutExtension(file),
					Foreground = Brushes.White,
					FontSize = 10.0,
					MaxWidth = 110.0,
					TextTrimming = TextTrimming.CharacterEllipsis
				}
			};
			grid.Children.Add(element);
		}
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			FontSize = 11.5,
			FontWeight = FontWeights.Medium,
			Foreground = new SolidColorBrush(Color.FromRgb(85, 85, 94)),
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.Button button = Mini("◀", "Move earlier");
		System.Windows.Controls.Button button2 = Mini("↻", "Turn 90°");
		System.Windows.Controls.Button button3 = Mini("✕", "Remove this page");
		System.Windows.Controls.Button button4 = Mini("▶", "Move later");
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(button2);
		stackPanel.Children.Add(button3);
		stackPanel.Children.Add(button4);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(grid);
		stackPanel2.Children.Add(stackPanel);
		Border cell = new Border
		{
			Width = 148.0,
			Margin = new Thickness(6.0),
			Padding = new Thickness(7.0, 8.0, 7.0, 6.0),
			CornerRadius = new CornerRadius(10.0),
			Background = Brushes.White,
			BorderBrush = new SolidColorBrush(Color.FromRgb(228, 231, 236)),
			BorderThickness = new Thickness(1.0),
			Child = stackPanel2,
			Tag = textBlock
		};
		item.Cell = cell;
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Move(item, -1);
		};
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			Move(item, 1);
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			item.ExtraRotate = (item.ExtraRotate + 90) % 360;
			img.LayoutTransform = ((item.ExtraRotate == 0) ? Transform.Identity : new RotateTransform(item.ExtraRotate));
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			_items.Remove(item);
			PagePanel.Children.Remove(cell);
			SaveBtn.IsEnabled = !_loading && _items.Count > 0;
			RenumberAndStatus();
		};
		_items.Add(item);
		PagePanel.Children.Add(cell);
		static System.Windows.Controls.Button Mini(string glyph, string tip)
		{
			return new System.Windows.Controls.Button
			{
				Content = glyph,
				FontSize = 11.0,
				Padding = new Thickness(5.0, 0.0, 5.0, 1.0),
				Margin = new Thickness(2.0, 0.0, 0.0, 0.0),
				Background = Brushes.Transparent,
				BorderBrush = new SolidColorBrush(Color.FromRgb(217, 220, 225)),
				ToolTip = tip
			};
		}
	}

	private void Move(PageItem item, int dir)
	{
		int num = _items.IndexOf(item);
		int num2 = num + dir;
		if (num >= 0 && num2 >= 0 && num2 < _items.Count)
		{
			List<PageItem> items = _items;
			int index = num;
			List<PageItem> items2 = _items;
			int index2 = num2;
			PageItem value = _items[num2];
			PageItem value2 = _items[num];
			items[index] = value;
			items2[index2] = value2;
			PagePanel.Children.Remove(item.Cell);
			PagePanel.Children.Insert(num2, item.Cell);
			RenumberAndStatus();
		}
	}

	private void RenumberAndStatus()
	{
		for (int i = 0; i < _items.Count; i++)
		{
			if (_items[i].Cell.Tag is System.Windows.Controls.TextBlock textBlock)
			{
				textBlock.Text = (i + 1).ToString();
			}
		}
		StatusText.Text = ((_items.Count == 0) ? "Every page was removed — nothing left to save." : $"{_items.Count} page(s) in the new PDF · use ◀ ▶ to reorder, ↻ to turn, ✕ to remove");
	}

	private async Task SaveAsync()
	{
		if (!_busy && _items.Count != 0)
		{
			_busy = true;
			SaveBtn.IsEnabled = false;
			StatusText.Text = "Saving…";
			List<(string File, int PageIndex, int ExtraRotate)> order = _items.Select((PageItem it) => (File: it.File, PageIndex: it.PageIndex, ExtraRotate: it.ExtraRotate)).ToList();
			var (flag, text, _) = await Task.Run(() => Build(order));
			Telemetry.Log(flag ? "export" : "error", "pdftool", "ctx-organize:" + order.Count + (flag ? "" : (" " + text)));
			Telemetry.FlushNow(2500);
			if (flag)
			{
				StatusText.Text = text + " — saved beside your files.";
				await Task.Delay(1200);
				Close();
			}
			else
			{
				StatusText.Text = "Could not save: " + text;
				SaveBtn.IsEnabled = true;
				_busy = false;
			}
		}
	}

	private (bool Ok, string Message, string OutPath) Build(List<(string File, int PageIndex, int ExtraRotate)> order)
	{
		Dictionary<string, PdfDocument> dictionary = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
		try
		{
			PdfDocument pdfDocument = new PdfDocument();
			foreach (var (text, num, num2) in order)
			{
				if (num < 0)
				{
					using XImage xImage = XImage.FromFile(ImageResize.XImageSafe(text));
					double num3 = Math.Max(60.0, (double)xImage.PixelWidth / 300.0 * 72.0);
					double num4 = Math.Max(60.0, (double)xImage.PixelHeight / 300.0 * 72.0);
					double num5 = ((num2 % 180 == 0) ? num3 : num4);
					double num6 = ((num2 % 180 == 0) ? num4 : num3);
					PdfPage pdfPage = pdfDocument.AddPage();
					pdfPage.Width = XUnit.FromPoint(num5);
					pdfPage.Height = XUnit.FromPoint(num6);
					using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
					if (num2 != 0)
					{
						xGraphics.RotateAtTransform(num2, new XPoint(num5 / 2.0, num6 / 2.0));
					}
					xGraphics.DrawImage(xImage, (num5 - num3) / 2.0, (num6 - num4) / 2.0, num3, num4);
				}
				else
				{
					if (!dictionary.TryGetValue(text, out var value))
					{
						value = (dictionary[text] = PdfReader.Open(text, PdfDocumentOpenMode.Import));
					}
					PdfPage pdfPage2 = pdfDocument.AddPage(value.Pages[num]);
					if (num2 != 0)
					{
						pdfPage2.Rotate = (pdfPage2.Rotate + num2) % 360;
					}
				}
			}
			(string Pre, string Suf) tuple2 = CtxOps.Fixes();
			string item = tuple2.Pre;
			string item2 = tuple2.Suf;
			string text2 = Path.Combine(Path.GetDirectoryName(_files[0]), item + Path.GetFileNameWithoutExtension(_files[0]) + "_organized" + item2 + ".pdf");
			int num7 = 2;
			while (File.Exists(text2) && num7 < 100)
			{
				text2 = Path.Combine(Path.GetDirectoryName(_files[0]), item + Path.GetFileNameWithoutExtension(_files[0]) + $"_organized({num7})" + item2 + ".pdf");
				num7++;
			}
			int pageCount = pdfDocument.PageCount;
			pdfDocument.Save(text2);
			Watermark.ApplyPdfIfDemo(text2);
			return (Ok: true, Message: $"{pageCount} page(s) saved as {Path.GetFileName(text2)}", OutPath: text2);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
		finally
		{
			foreach (PdfDocument value2 in dictionary.Values)
			{
				try
				{
					value2.Dispose();
				}
				catch
				{
				}
			}
		}
	}
}
