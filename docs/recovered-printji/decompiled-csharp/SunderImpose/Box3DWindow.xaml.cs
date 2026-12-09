using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class Box3DWindow : FluentWindow, IComponentConnector
{
	private readonly Box3DScene _scene;

	private double _dist;

	private bool _drag;

	private Point _last;

	private DispatcherTimer? _anim;

	private double _animTarget = 1.0;

	private bool _suppressSlider;

	public Box3DWindow(double lengthMm, double widthMm, double heightMm)
		: this("", "", "", lengthMm, widthMm, heightMm)
	{
	}

	public Box3DWindow(string styleKey, string label, string tag, double lengthMm, double widthMm, double heightMm)
	{
		InitializeComponent();
		WindowFit.Apply(this);
		DialogKeys.Wire(this, escCloses: true, focusFirst: false);
		double num = Math.Max(5.0, lengthMm);
		double num2 = Math.Max(5.0, widthMm);
		double num3 = Math.Max(5.0, heightMm);
		_scene = Box3DScene.Build(styleKey, tag, num, num2, num3);
		BoxVisual.Content = _scene.Group;
		_dist = _scene.Dist;
		ResetBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ResetView();
		};
		UploadBtn.Click += (object _, RoutedEventArgs _) =>
		{
			UploadImage();
		};
		PlayBtn.Click += (object _, RoutedEventArgs _) =>
		{
			TogglePlay();
		};
		FoldSlider.ValueChanged += (object _, RoutedPropertyChangedEventArgs<double> _) =>
		{
			if (!_suppressSlider)
			{
				StopAnim();
				SetFold(FoldSlider.Value);
			}
		};
		if (_scene.Rigged)
		{
			TitleChip.Text = (string.IsNullOrEmpty(label) ? "3D fold preview" : label);
			Info.Text = $"{num:0.#} × {num2:0.#} × {num3:0.#} mm · drag to rotate · scroll to zoom";
			UploadBtn.Visibility = Visibility.Collapsed;
			AnimateTo(1.0);
		}
		else
		{
			TitleChip.Text = (string.IsNullOrEmpty(label) ? "3D preview" : label) + "  ·  mock-up";
			PlayBtn.Visibility = Visibility.Collapsed;
			FoldSlider.IsEnabled = false;
			Info.Text = $"{num:0.#} × {num2:0.#} × {num3:0.#} mm · fold animation for this curved style is coming soon";
		}
		ResetView();
	}

	private void SetFold(double t)
	{
		_scene.Rig?.Update(t);
		PlayBtn.Content = ((t > 0.5) ? "▶  Open the box" : "▶  Fold the box");
	}

	private void TogglePlay()
	{
		_animTarget = ((!(FoldSlider.Value > 0.5)) ? 1 : 0);
		StartAnim();
	}

	private void AnimateTo(double target)
	{
		_animTarget = target;
		StartAnim();
	}

	private void StartAnim()
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Expected Obj, but got Unknown
		if (_anim == null)
		{
			_anim = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(16L)
			};
			_anim.Tick += (object? _, EventArgs _) =>
			{
				double value = FoldSlider.Value;
				double num = 2.0 / 325.0;
				double num2 = ((_animTarget > value) ? Math.Min(_animTarget, value + num) : Math.Max(_animTarget, value - num));
				_suppressSlider = true;
				FoldSlider.Value = num2;
				_suppressSlider = false;
				SetFold(num2);
				if (Math.Abs(num2 - _animTarget) < 1E-06)
				{
					_anim.Stop();
				}
			};
		}
		_anim.Stop();
		_anim.Start();
	}

	private void StopAnim()
	{
		DispatcherTimer? anim = _anim;
		if (anim != null)
		{
			anim.Stop();
		}
	}

	private void ResetView()
	{
		_scene.Yaw.Angle = 36.0;
		_scene.Pitch.Angle = -14.0;
		PlaceCamera();
	}

	private void PlaceCamera()
	{
		Cam.Position = new Point3D(0.0, _dist * 0.72, _dist);
		Cam.LookDirection = new Vector3D(0.0, (0.0 - _dist) * 0.66, 0.0 - _dist);
	}

	private void UploadImage()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = "Images (JPG, PNG)|*.jpg;*.jpeg;*.png",
			Title = "Upload your box artwork"
		};
		if (openFileDialog.ShowDialog() != true || _scene.MockModel == null)
		{
			return;
		}
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.UriSource = new Uri(openFileDialog.FileName);
			bitmapImage.EndInit();
			ImageBrush brush = new ImageBrush(bitmapImage)
			{
				Stretch = Stretch.Fill
			};
			_scene.MockModel.Material = new DiffuseMaterial(brush);
			_scene.MockModel.BackMaterial = new DiffuseMaterial(brush);
			Info.Text = Path.GetFileName(openFileDialog.FileName) + " · drag to rotate · scroll to zoom";
		}
		catch (Exception ex)
		{
			Info.Text = "Could not load image: " + ex.Message;
		}
	}

	private void Vp_MouseDown(object sender, MouseButtonEventArgs e)
	{
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		_drag = true;
		_last = e.GetPosition(Vp);
		Vp.CaptureMouse();
	}

	private void Vp_MouseUp(object sender, MouseButtonEventArgs e)
	{
		_drag = false;
		Vp.ReleaseMouseCapture();
	}

	private void Vp_MouseMove(object sender, MouseEventArgs e)
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
		if (_drag)
		{
			Point position = e.GetPosition(Vp);
			_scene.Yaw.Angle += (position.X - _last.X) * 0.4;
			_scene.Pitch.Angle = Math.Max(-89.0, Math.Min(89.0, _scene.Pitch.Angle + (position.Y - _last.Y) * 0.4));
			_last = position;
		}
	}

	private void Vp_MouseWheel(object sender, MouseWheelEventArgs e)
	{
		_dist = Math.Max(160.0, Math.Min(4000.0, _dist * ((e.Delta > 0) ? 0.9 : 1.1)));
		PlaceCamera();
	}

	public static void RenderShot(string key, double l, double w, double d, double t, string tag, string outPng, int px = 920, int py = 660, double yaw = 36.0, double pitch = -14.0)
	{
		//IL_0127: Unknown result type (might be due to invalid IL or missing references)
		//IL_014a: Unknown result type (might be due to invalid IL or missing references)
		Box3DScene box3DScene = Box3DScene.Build(key, tag, l, w, d);
		box3DScene.Rig?.Update(t);
		box3DScene.Yaw.Angle = yaw;
		box3DScene.Pitch.Angle = pitch;
		Viewport3D viewport3D = new Viewport3D
		{
			Width = px,
			Height = py,
			ClipToBounds = true
		};
		double dist = box3DScene.Dist;
		viewport3D.Camera = new PerspectiveCamera(new Point3D(0.0, dist * 0.72, dist), new Vector3D(0.0, (0.0 - dist) * 0.66, 0.0 - dist), new Vector3D(0.0, 1.0, 0.0), 42.0);
		viewport3D.Children.Add(new ModelVisual3D
		{
			Content = box3DScene.Group
		});
		Grid grid = new Grid
		{
			Width = px,
			Height = py,
			Background = new SolidColorBrush(Color.FromRgb(38, 40, 49))
		};
		grid.Children.Add(viewport3D);
		grid.Measure(new Size((double)px, (double)py));
		grid.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
		grid.UpdateLayout();
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(grid);
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
		using FileStream stream = File.Create(outPng);
		pngBitmapEncoder.Save(stream);
	}
}
