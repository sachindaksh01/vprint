using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class ImageViewer : Window
{
	private readonly System.Windows.Controls.Image _img = new System.Windows.Controls.Image
	{
		Stretch = Stretch.Uniform,
		RenderTransformOrigin = new Point(0.5, 0.5)
	};

	private readonly ScaleTransform _scale = new ScaleTransform(1.0, 1.0);

	private readonly TranslateTransform _pan = new TranslateTransform();

	private readonly System.Windows.Controls.TextBlock _zoomText = new System.Windows.Controls.TextBlock();

	private Point _dragFrom;

	private bool _dragging;

	private bool _moved;

	public static void Show(Window? owner, string path, string caption)
	{
		if (!File.Exists(path))
		{
			return;
		}
		try
		{
			ImageViewer imageViewer = new ImageViewer(path, caption);
			if (owner != null && owner.IsLoaded)
			{
				imageViewer.Owner = owner;
				imageViewer.Topmost = owner.Topmost;
			}
			imageViewer.ShowDialog();
		}
		catch
		{
		}
	}

	internal static Window ForRender(string path, string caption)
	{
		return new ImageViewer(path, caption);
	}

	private ImageViewer(string path, string caption)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		ImageViewer imageViewer = this;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(234, 12, 12, 14));
		WindowStartupLocation = WindowStartupLocation.Manual;
		FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
		Title = caption;
		Focusable = true;
		Rect workArea = WindowFit.WorkArea;
		Left = workArea.Left;
		Top = workArea.Top;
		Width = workArea.Width;
		Height = workArea.Height;
		SourceInitialized += (object? _, EventArgs _) =>
		{
			imageViewer.FitToScreen();
		};
		_img.Source = Load(path, workArea.Width);
		_img.RenderTransform = new TransformGroup
		{
			Children = 
			{
				(Transform)_scale,
				(Transform)_pan
			}
		};
		_img.Margin = new Thickness(40.0, 62.0, 40.0, 40.0);
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)_img, BitmapScalingMode.HighQuality);
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition()
			}
		};
		Grid grid2 = new Grid
		{
			Margin = new Thickness(18.0, 12.0, 18.0, 0.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = caption,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxWidth = 520.0
		});
		_zoomText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromArgb(170, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		_zoomText.FontSize = 12.0;
		_zoomText.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
		_zoomText.VerticalAlignment = VerticalAlignment.Center;
		stackPanel.Children.Add(_zoomText);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal
		};
		stackPanel2.Children.Add(Pill(HelpText.Hi ? "ख\u094bल\u0947\u0902" : "Open", () =>
		{
			Launch(path);
		}));
		stackPanel2.Children.Add(Pill(HelpText.Hi ? "फ\u093c\u094bल\u094dडर म\u0947\u0902 द\u093fख\u093eए\u0901" : "Show in folder", () =>
		{
			Reveal(path);
		}));
		stackPanel2.Children.Add(Pill("✕", Close));
		Grid.SetColumn(stackPanel2, 1);
		grid2.Children.Add(stackPanel);
		grid2.Children.Add(stackPanel2);
		grid.Children.Add(grid2);
		Grid stage = new Grid
		{
			Background = System.Windows.Media.Brushes.Transparent,
			ClipToBounds = true
		};
		stage.Children.Add(_img);
		Grid.SetRow(stage, 1);
		grid.Children.Add(stage);
		Content = grid;
		stage.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			if (!imageViewer._moved && e.OriginalSource != imageViewer._img)
			{
				imageViewer.Close();
			}
		};
		_img.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			//IL_0089: Unknown result type (might be due to invalid IL or missing references)
			//IL_008e: Unknown result type (might be due to invalid IL or missing references)
			if (e.ClickCount == 2)
			{
				imageViewer.SetZoom((imageViewer._scale.ScaleX > 1.01) ? 1.0 : 2.5);
				e.Handled = true;
			}
			else
			{
				imageViewer._dragging = true;
				imageViewer._moved = false;
				imageViewer._dragFrom = e.GetPosition(stage);
				imageViewer._img.CaptureMouse();
			}
		};
		_img.MouseMove += (object _, System.Windows.Input.MouseEventArgs e) =>
		{
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0020: Unknown result type (might be due to invalid IL or missing references)
			//IL_002c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0031: Unknown result type (might be due to invalid IL or missing references)
			//IL_0036: Unknown result type (might be due to invalid IL or missing references)
			//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
			//IL_00de: Unknown result type (might be due to invalid IL or missing references)
			if (imageViewer._dragging)
			{
				Point position = e.GetPosition(stage);
				Vector val = position - imageViewer._dragFrom;
				if (Math.Abs(val.X) + Math.Abs(val.Y) > 2.0)
				{
					imageViewer._moved = true;
				}
				if (imageViewer._scale.ScaleX > 1.01)
				{
					imageViewer._pan.X += val.X;
					imageViewer._pan.Y += val.Y;
				}
				imageViewer._dragFrom = position;
			}
		};
		_img.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			imageViewer._dragging = false;
			imageViewer._img.ReleaseMouseCapture();
		};
		MouseWheel += (object _, MouseWheelEventArgs e) =>
		{
			imageViewer.SetZoom(imageViewer._scale.ScaleX * ((e.Delta > 0) ? 1.15 : 0.8695652173913044));
			e.Handled = true;
		};
		KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0020: Invalid comparison between Unknown and I4
			//IL_0022: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Invalid comparison between Unknown and I4
			//IL_005a: Unknown result type (might be due to invalid IL or missing references)
			//IL_005f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0060: Unknown result type (might be due to invalid IL or missing references)
			//IL_0063: Invalid comparison between Unknown and I4
			//IL_0065: Unknown result type (might be due to invalid IL or missing references)
			//IL_006b: Invalid comparison between Unknown and I4
			//IL_009d: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a6: Invalid comparison between Unknown and I4
			//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ab: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				imageViewer.Close();
			}
			else
			{
				Key key = e.Key;
				if (((int)key == 85 || (int)key == 141) ? true : false)
				{
					imageViewer.SetZoom(imageViewer._scale.ScaleX * 1.15);
				}
				else
				{
					key = e.Key;
					if (((int)key == 87 || (int)key == 143) ? true : false)
					{
						imageViewer.SetZoom(imageViewer._scale.ScaleX / 1.15);
					}
					else
					{
						key = e.Key;
						if (((int)key == 34 || (int)key == 74) ? true : false)
						{
							imageViewer.SetZoom(1.0);
						}
					}
				}
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			imageViewer.Focus();
			imageViewer.SetZoom(1.0);
		};
	}

	private void SetZoom(double z)
	{
		z = Math.Clamp(z, 1.0, 8.0);
		ScaleTransform scale = _scale;
		double scaleX = (_scale.ScaleY = z);
		scale.ScaleX = scaleX;
		if (z <= 1.001)
		{
			_pan.X = 0.0;
			_pan.Y = 0.0;
		}
		System.Windows.Controls.TextBlock zoomText = _zoomText;
		string text;
		if (z <= 1.001)
		{
			text = (HelpText.Hi ? "फ\u093fट · व\u094dह\u0940ल स\u0947 ज\u093c\u0942म" : "fit · wheel to zoom");
		}
		else
		{
			text = $"{z * 100.0:0}%";
		}
		zoomText.Text = text;
		_img.Cursor = ((z > 1.001) ? System.Windows.Input.Cursors.SizeAll : System.Windows.Input.Cursors.Arrow);
	}

	private void FitToScreen()
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Screen screen = Screen.FromHandle(new WindowInteropHelper(Owner ?? this).Handle);
			PresentationSource presentationSource = PresentationSource.FromVisual(this);
			double? num;
			Matrix transformToDevice;
			if (presentationSource == null)
			{
				num = null;
			}
			else
			{
				CompositionTarget compositionTarget = presentationSource.CompositionTarget;
				if (compositionTarget == null)
				{
					num = null;
				}
				else
				{
					transformToDevice = compositionTarget.TransformToDevice;
					num = transformToDevice.M11;
				}
			}
			double num2 = num ?? 1.0;
			double? num3;
			if (presentationSource == null)
			{
				num3 = null;
			}
			else
			{
				CompositionTarget compositionTarget2 = presentationSource.CompositionTarget;
				if (compositionTarget2 == null)
				{
					num3 = null;
				}
				else
				{
					transformToDevice = compositionTarget2.TransformToDevice;
					num3 = transformToDevice.M22;
				}
			}
			double num4 = num3 ?? 1.0;
			if (num2 <= 0.0)
			{
				num2 = 1.0;
			}
			if (num4 <= 0.0)
			{
				num4 = 1.0;
			}
			Rectangle workingArea = screen.WorkingArea;
			Left = (double)workingArea.Left / num2;
			Top = (double)workingArea.Top / num4;
			Width = (double)workingArea.Width / num2;
			Height = (double)workingArea.Height / num4;
		}
		catch
		{
		}
	}

	private static BitmapSource? Load(string path, double screenW)
	{
		try
		{
			BitmapSource bitmapSource = ChatWindow.Upright(BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0]);
			double num = Math.Max(1600.0, screenW * 2.5);
			if ((double)bitmapSource.PixelWidth > num)
			{
				double num2 = num / (double)bitmapSource.PixelWidth;
				TransformedBitmap transformedBitmap = new TransformedBitmap(bitmapSource, new ScaleTransform(num2, num2));
				((Freezable)transformedBitmap).Freeze();
				bitmapSource = transformedBitmap;
			}
			if (((Freezable)bitmapSource).CanFreeze)
			{
				((Freezable)bitmapSource).Freeze();
			}
			return bitmapSource;
		}
		catch
		{
			return null;
		}
	}

	private System.Windows.Controls.Button Pill(string text, Action run)
	{
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button();
		button.Content = text;
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button.Style = (Style)System.Windows.Application.Current.FindResource("DarkGlassPill");
		button.Click += (object _, RoutedEventArgs _) =>
		{
			run();
		};
		return button;
	}

	private static void Launch(string path)
	{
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

	private static void Reveal(string path)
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
	}
}
