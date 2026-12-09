using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SunderImpose;

public partial class IntroWindow : Window, IComponentConnector
{
	private bool _done;

	private readonly Stopwatch _clock = new Stopwatch();

	private const double Total = 4.9;

	private const string Promise = "Printing ka kaam aasaan —\naapka digital karigar.";

	private readonly List<Border> _chips = new List<Border>();

	private static readonly SolidColorBrush Navy = new SolidColorBrush(Color.FromRgb(27, 42, 74));

	private string _updText = "";

	public event Action? Completed;

	public IntroWindow()
	{
		InitializeComponent();
		WindowFit.Apply(this);
		Version v = Assembly.GetExecutingAssembly().GetName().Version;
		VersionText.Text = (((object)v == null) ? "" : $"Version {v.Major}.{v.Minor}.{v.Build}");
		BuildChips();
		SetTime(4.9);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			SetTime(0.0);
			_clock.Start();
			CompositionTarget.Rendering += OnFrame;
			CheckUpdatesAsync(v);
		};
		Closed += (object? _, EventArgs _) =>
		{
			CompositionTarget.Rendering -= OnFrame;
		};
		MouseDown += (object _, MouseButtonEventArgs _) =>
		{
			Finish();
		};
	}

	private void OnFrame(object? sender, EventArgs e)
	{
		if (!_done)
		{
			double totalSeconds = _clock.Elapsed.TotalSeconds;
			SetTime(totalSeconds);
			if (totalSeconds >= 4.9)
			{
				Finish();
			}
		}
	}

	private async Task CheckUpdatesAsync(Version? cur)
	{
		try
		{
			SetUpd("Checking for updates…");
			using JsonDocument jsonDocument = JsonDocument.Parse(await Task.Run(async () =>
			{
				using HttpClient http = new HttpClient
				{
					Timeout = TimeSpan.FromSeconds(4L)
				};
				return await http.GetStringAsync("https://printji.in/impose/releases/updates.json");
			}));
			string text = jsonDocument.RootElement.GetProperty("latest").GetString() ?? "";
			if (!_done)
			{
				if ((object)cur != null && Version.TryParse(text, out Version result) && result > new Version(cur.Major, cur.Minor, cur.Build))
				{
					SetUpd("Version " + text + " found — it installs itself, nothing to do");
				}
				else
				{
					SetUpd("You're on the latest version  ✓");
				}
			}
		}
		catch
		{
			SetUpd("");
		}
	}

	private void SetUpd(string text)
	{
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			_updText = text;
			UpdLine.Text = text;
		}), Array.Empty<object>());
	}

	private void BuildChips()
	{
		//IL_0355: Unknown result type (might be due to invalid IL or missing references)
		(string, string, Color)[] array = new (string, string, Color)[8]
		{
			("Ek sheet, kai copies", "imposition", Color.FromRgb(0, 174, 239)),
			("Booklet", "", Color.FromRgb(230, 0, 126)),
			("Dieline", "", Color.FromRgb(byte.MaxValue, 194, 14)),
			("Press Check", "", Color.FromRgb(0, 174, 239)),
			("AI Fix", "", Color.FromRgb(242, 107, 29)),
			("VDP", "", Color.FromRgb(27, 42, 74)),
			("Right-click tools", "", Color.FromRgb(31, 157, 85)),
			("Compress PDF", "", Color.FromRgb(230, 0, 126))
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string, Color) tuple = array[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			Color item3 = tuple.Item3;
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new Ellipse
			{
				Width = 7.0,
				Height = 7.0,
				Fill = new SolidColorBrush(item3),
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
			TextBlock textBlock = new TextBlock
			{
				FontSize = 12.5,
				FontWeight = FontWeights.Medium,
				Foreground = Navy,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.Inlines.Add(new Run(item));
			if (item2.Length > 0)
			{
				textBlock.Inlines.Add(new Run("  " + item2)
				{
					FontWeight = FontWeights.Normal,
					FontSize = 11.5,
					Foreground = new SolidColorBrush(Color.FromRgb(110, 94, 76))
				});
			}
			stackPanel.Children.Add(textBlock);
			Border border = new Border
			{
				Child = stackPanel,
				Background = Brushes.White,
				CornerRadius = new CornerRadius(13.0),
				Padding = new Thickness(11.0, 5.0, 12.0, 6.0),
				BorderBrush = new SolidColorBrush(Color.FromRgb(239, 221, 196)),
				BorderThickness = new Thickness(1.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
				Opacity = 0.0,
				RenderTransformOrigin = new Point(0.5, 0.5),
				RenderTransform = new ScaleTransform(1.0, 1.0)
			};
			_chips.Add(border);
			Chips.Children.Add(border);
		}
	}

	private static double P(double t, double start, double dur)
	{
		return Math.Clamp((t - start) / dur, 0.0, 1.0);
	}

	private static double OutCubic(double p)
	{
		return 1.0 - Math.Pow(1.0 - p, 3.0);
	}

	private static double OutBack(double p)
	{
		return 1.0 + 2.70158 * Math.Pow(p - 1.0, 3.0) + 1.70158 * Math.Pow(p - 1.0, 2.0);
	}

	private static double L(double p, double a, double b)
	{
		return a + (b - a) * p;
	}

	private static double Pulse(double p)
	{
		return Math.Sin(p * Math.PI);
	}

	internal void SetTime(double t)
	{
		Card.Opacity = OutCubic(P(t, 0.0, 0.45));
		Blob1T.X = 10.0 * Math.Sin(t * 0.7);
		Blob1T.Y = 8.0 * Math.Cos(t * 0.5);
		Blob2T.X = -9.0 * Math.Sin(t * 0.6);
		Blob2T.Y = -7.0 * Math.Cos(t * 0.45);
		Halo.Opacity = OutCubic(P(t, 0.1, 0.7));
		ScaleTransform haloS = HaloS;
		double scaleX = (HaloS.ScaleY = L(OutCubic(P(t, 0.1, 0.9)), 0.6, 1.0) + 0.015 * Math.Sin(t * 2.4));
		haloS.ScaleX = scaleX;
		double num2 = P(t, 0.15, 0.85);
		Munshi.Opacity = P(t, 0.15, 0.3);
		MunshiT.Y = L(OutBack(num2), 150.0, 0.0);
		double num3 = ((num2 >= 1.0) ? (0.007 * Math.Sin((t - 1.0) * 2.6)) : 0.0);
		MunshiS.ScaleX = 1.0 - num3 * 0.4;
		MunshiS.ScaleY = 1.0 + num3;
		MunshiR.Angle = -2.4 * Pulse(P(t, 1.15, 0.8));
		Bubble.Opacity = P(t, 1.0, 0.2);
		ScaleTransform bubbleS = BubbleS;
		scaleX = (BubbleS.ScaleY = L(OutBack(P(t, 1.0, 0.5)), 0.3, 1.0));
		bubbleS.ScaleX = scaleX;
		Drop(DropC, t, 0.75, 0.0);
		Drop(DropM, t, 0.85, 1.3);
		Drop(DropY, t, 0.95, 2.1);
		Drop(DropK, t, 1.05, 3.4);
		double p = P(t, 0.6, 0.7);
		Wordmark.Opacity = P(t, 0.6, 0.35);
		WordmarkT.Y = L(OutCubic(p), 16.0, 0.0);
		ScaleTransform wordmarkS = WordmarkS;
		scaleX = (WordmarkS.ScaleY = L(OutBack(p), 0.94, 1.0));
		wordmarkS.ScaleX = scaleX;
		double p2 = P(t, 1.5, 0.8);
		Gloss.Opacity = Pulse(p2);
		GlossT.X = L(p2, -1.0, 1.0);
		double num6 = P(t, 1.25, 1.1);
		Tag.Opacity = P(t, 1.25, 0.15);
		int num7 = (int)Math.Round((double)"Printing ka kaam aasaan —\naapka digital karigar.".Length * num6);
		Tag.Text = ((num7 >= "Printing ka kaam aasaan —\naapka digital karigar.".Length) ? "Printing ka kaam aasaan —\naapka digital karigar." : ("Printing ka kaam aasaan —\naapka digital karigar.".Substring(0, num7) + ((t * 2.0 % 1.0 < 0.5) ? "|" : "")));
		for (int i = 0; i < _chips.Count; i++)
		{
			double p3 = P(t, 2.2 + (double)i * 0.13, 0.45);
			_chips[i].Opacity = OutCubic(P(t, 2.2 + (double)i * 0.13, 0.2));
			ScaleTransform scaleTransform = (ScaleTransform)_chips[i].RenderTransform;
			scaleX = (scaleTransform.ScaleY = L(OutBack(p3), 0.5, 1.0));
			scaleTransform.ScaleX = scaleX;
		}
		VersionText.Opacity = P(t, 3.0, 0.4);
		UpdLine.Opacity = ((_updText.Length == 0) ? 0.0 : (0.95 * P(t, 3.0, 0.4)));
		SkipHint.Opacity = 0.9 * P(t, 1.0, 0.5);
		ProgressFill.Width = 300.0 * Math.Min(1.0, t / 4.9);
	}

	private new static void Drop(Ellipse e, double t, double start, double phase)
	{
		TransformGroup transformGroup = (TransformGroup)e.RenderTransform;
		ScaleTransform scaleTransform = (ScaleTransform)transformGroup.Children[0];
		TranslateTransform translateTransform = (TranslateTransform)transformGroup.Children[1];
		e.Opacity = P(t, start, 0.15);
		double scaleX = (scaleTransform.ScaleY = L(OutBack(P(t, start, 0.5)), 0.0, 1.0));
		scaleTransform.ScaleX = scaleX;
		translateTransform.X = 3.0 * Math.Sin(t * 1.1 + phase);
		translateTransform.Y = 4.0 * Math.Cos(t * 0.9 + phase);
	}

	private void Finish()
	{
		if (!_done)
		{
			_done = true;
			CompositionTarget.Rendering -= OnFrame;
			DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(280L))
			{
				EasingFunction = new CubicEase
				{
					EasingMode = EasingMode.EaseIn
				}
			};
			doubleAnimation.Completed += (object? _, EventArgs _) =>
			{
				Completed?.Invoke();
				Close();
			};
			BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
		}
	}
}
