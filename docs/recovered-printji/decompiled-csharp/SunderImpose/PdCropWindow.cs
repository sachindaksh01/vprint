using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SkiaSharp;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal sealed class PdCropWindow : Window
{
	private double[]? _result;

	private readonly Canvas _canvas = new Canvas
	{
		ClipToBounds = true
	};

	private readonly Rectangle _box = new Rectangle
	{
		Stroke = new SolidColorBrush(Color.FromRgb(242, 107, 29)),
		StrokeThickness = 2.0,
		Fill = new SolidColorBrush(Color.FromArgb(28, 242, 107, 29)),
		Cursor = Cursors.SizeAll
	};

	private readonly Thumb[] _grip = new Thumb[4];

	private double _x;

	private double _y;

	private double _w = 1.0;

	private double _h = 1.0;

	private double _pw;

	private double _ph;

	public static double[]? Ask(Window owner, string path, PdFile f, int page)
	{
		try
		{
			PdCropWindow pdCropWindow = new PdCropWindow(path, f, page)
			{
				Owner = owner
			};
			return (pdCropWindow.ShowDialog() == true) ? pdCropWindow._result : null;
		}
		catch
		{
			return null;
		}
	}

	private PdCropWindow(string path, PdFile f, int page)
	{
		Title = "Crop — " + f.Name;
		Width = 760.0;
		Height = 780.0;
		MinWidth = 520.0;
		MinHeight = 480.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Background = Brushes.White;
		ShowInTaskbar = false;
		WindowFit.Apply(this);
		DialogKeys.Wire(this);
		PdOpts pdOpts = f.Opts.Clone();
		pdOpts.Crop = null;
		using SKBitmap b = PrintDesk.Shaped(PrintDesk.RawPage(path, f.IsPdf, page, 130, 1500), pdOpts);
		BitmapSource src = PrintDesk.ToWpf(b);
		double[] crop = f.Opts.Crop;
		if (crop != null && crop.Length == 4)
		{
			_x = crop[0];
			_y = crop[1];
			_w = crop[2];
			_h = crop[3];
		}
		System.Windows.Controls.Image img = new System.Windows.Controls.Image
		{
			Source = src,
			Stretch = Stretch.Fill
		};
		_canvas.Children.Add(img);
		_canvas.Children.Add(_box);
		for (int i = 0; i < 4; i++)
		{
			int corner = i;
			Thumb thumb = new Thumb
			{
				Width = 16.0,
				Height = 16.0
			};
			Thumb thumb2 = thumb;
			bool flag = ((i == 0 || i == 3) ? true : false);
			thumb2.Cursor = (flag ? Cursors.SizeNWSE : Cursors.SizeNESW);
			thumb.Background = Brushes.White;
			thumb.BorderBrush = _box.Stroke;
			thumb.BorderThickness = new Thickness(2.0);
			Thumb thumb3 = thumb;
			thumb3.DragDelta += (object _, DragDeltaEventArgs e) =>
			{
				Resize(corner, e.HorizontalChange / _pw, e.VerticalChange / _ph);
			};
			_grip[i] = thumb3;
			_canvas.Children.Add(thumb3);
		}
		Nullable grab = null;
		double gx = 0.0;
		double gy = 0.0;
		_box.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			//IL_000d: Unknown result type (might be due to invalid IL or missing references)
			grab = e.GetPosition(_canvas);
			gx = _x;
			gy = _y;
			_box.CaptureMouse();
		};
		_box.MouseMove += (object _, MouseEventArgs e) =>
		{
			//IL_0013: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002d: Unknown result type (might be due to invalid IL or missing references)
			if (grab.HasValue)
			{
				Point valueOrDefault = grab.GetValueOrDefault();
				Point position = e.GetPosition(_canvas);
				_x = Math.Clamp(gx + (position.X - valueOrDefault.X) / _pw, 0.0, 1.0 - _w);
				_y = Math.Clamp(gy + (position.Y - valueOrDefault.Y) / _ph, 0.0, 1.0 - _h);
				Place();
			}
		};
		_box.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			grab = null;
			_box.ReleaseMouseCapture();
		};
		Border host = new Border
		{
			Background = new SolidColorBrush(Color.FromRgb(238, 240, 244)),
			Padding = new Thickness(18.0),
			Child = _canvas
		};
		host.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			double num = Math.Max(50.0, host.ActualWidth - 36.0);
			double num2 = Math.Min(val2: Math.Max(50.0, host.ActualHeight - 36.0) / (double)src.PixelHeight, val1: num / (double)src.PixelWidth);
			_pw = (double)src.PixelWidth * num2;
			_ph = (double)src.PixelHeight * num2;
			_canvas.Width = _pw;
			_canvas.Height = _ph;
			img.Width = _pw;
			img.Height = _ph;
			Place();
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "Use this part",
			Style = (Style)Application.Current.FindResource("DlgPrimary"),
			IsDefault = true,
			ToolTip = "Print only what is inside the box"
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Whole page",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			ToolTip = "Remove the crop"
		};
		Wpf.Ui.Controls.Button element = new Wpf.Ui.Controls.Button
		{
			Content = "Cancel",
			Style = (Style)Application.Current.FindResource("DlgSecondary"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			IsCancel = true
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_result = ((_w > 0.995 && _h > 0.995) ? Array.Empty<double>() : new double[4]
			{
				Math.Round(_x, 4),
				Math.Round(_y, 4),
				Math.Round(_w, 4),
				Math.Round(_h, 4)
			});
			DialogResult = true;
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			_result = Array.Empty<double>();
			DialogResult = true;
		};
		System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
		{
			Text = "Drag the corners. Only what is inside the box is printed.",
			FontSize = 12.5,
			VerticalAlignment = VerticalAlignment.Center,
			Opacity = 0.75
		};
		Grid grid = new Grid
		{
			Margin = new Thickness(16.0, 10.0, 16.0, 12.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(element2);
		StackPanel element3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)element,
				(UIElement)button2,
				(UIElement)button
			}
		};
		Grid.SetColumn(element3, 1);
		grid.Children.Add(element3);
		Grid grid2 = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition(),
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			},
			Children = { (UIElement)host }
		};
		Grid.SetRow(grid, 1);
		grid2.Children.Add(grid);
		Content = grid2;
	}

	private void Resize(int corner, double dx, double dy)
	{
		double num = _x;
		double num2 = _y;
		double num3 = _x + _w;
		double num4 = _y + _h;
		if ((corner == 0 || corner == 2) ? true : false)
		{
			num = Math.Clamp(num + dx, 0.0, num3 - 0.06);
		}
		else
		{
			num3 = Math.Clamp(num3 + dx, num + 0.06, 1.0);
		}
		if ((uint)corner <= 1u)
		{
			num2 = Math.Clamp(num2 + dy, 0.0, num4 - 0.06);
		}
		else
		{
			num4 = Math.Clamp(num4 + dy, num2 + 0.06, 1.0);
		}
		_x = num;
		_y = num2;
		_w = num3 - num;
		_h = num4 - num2;
		Place();
	}

	private void Place()
	{
		Canvas.SetLeft(_box, _x * _pw);
		Canvas.SetTop(_box, _y * _ph);
		_box.Width = Math.Max(1.0, _w * _pw);
		_box.Height = Math.Max(1.0, _h * _ph);
		(double, double)[] array = new (double, double)[4]
		{
			(_x, _y),
			(_x + _w, _y),
			(_x, _y + _h),
			(_x + _w, _y + _h)
		};
		for (int i = 0; i < 4; i++)
		{
			Canvas.SetLeft(_grip[i], array[i].Item1 * _pw - 8.0);
			Canvas.SetTop(_grip[i], array[i].Item2 * _ph - 8.0);
		}
	}
}
