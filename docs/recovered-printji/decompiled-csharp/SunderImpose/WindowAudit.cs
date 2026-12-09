using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace SunderImpose;

internal static class WindowAudit
{
	internal sealed record Case(string Name, Func<Window> Make, Action<Window, Action>? Prepare = null, bool Maximized = false);

	private sealed record Finding(string Text, Rect Where);

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	internal static readonly (string Name, double W, double H)[] Screens = new (string, double, double)[4]
	{
		("1280x672", 1280.0, 672.0),
		("1366x728", 1366.0, 728.0),
		("1536x824", 1536.0, 824.0),
		("1920x1032", 1920.0, 1032.0)
	};

	public static int Run(string dir, IEnumerable<Case> cases, string? filter = null)
	{
		//IL_01c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		Directory.CreateDirectory(dir);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("PrintJi window audit — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
		stringBuilder.AppendLine("Screens (work area, DIPs): " + string.Join(", ", Screens.Select(((string Name, double W, double H) s) => s.Name)));
		stringBuilder.AppendLine();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		string path = Path.Combine(dir, "audit.txt");
		if (Environment.GetEnvironmentVariable("SUNDER_AUDIT_BROKEN") == "1")
		{
			cases = cases.Prepend(new Case("selftest-broken", MakeBroken));
		}
		StringBuilder stringBuilder3;
		StringBuilder.AppendInterpolatedStringHandler handler;
		foreach (Case @case in cases)
		{
			if (filter != null && !@case.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			StringBuilder stringBuilder2 = new StringBuilder();
			bool flag = false;
			(string, double, double)[] screens = Screens;
			for (int num4 = 0; num4 < screens.Length; num4++)
			{
				(string, double, double) tuple = screens[num4];
				string item = tuple.Item1;
				double item2 = tuple.Item2;
				double item3 = tuple.Item3;
				num2++;
				string sizeText = "?";
				Window window = null;
				List<Finding> list;
				try
				{
					WindowFit.SimulatedWorkArea = new Size(item2, item3);
					window = @case.Make();
					list = AuditOne(window, @case, item2, item3, Path.Combine(dir, item, @case.Name + ".png"), out sizeText);
				}
				catch (Exception ex)
				{
					list = new List<Finding>
					{
						new Finding("audit could not lay the window out: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0], Rect.Empty)
					};
				}
				finally
				{
					WindowFit.SimulatedWorkArea = null;
					try
					{
						window?.Close();
					}
					catch
					{
					}
				}
				if (list.Count == 0)
				{
					stringBuilder3 = stringBuilder2;
					StringBuilder stringBuilder4 = stringBuilder3;
					handler = new StringBuilder.AppendInterpolatedStringHandler(6, 2, stringBuilder3);
					handler.AppendLiteral("  ");
					handler.AppendFormatted<string>(item, -10);
					handler.AppendLiteral(" ");
					handler.AppendFormatted<string>(sizeText, -10);
					handler.AppendLiteral(" ok");
					stringBuilder4.AppendLine(ref handler);
					continue;
				}
				flag = true;
				num += list.Count;
				stringBuilder3 = stringBuilder2;
				StringBuilder stringBuilder5 = stringBuilder3;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 3, stringBuilder3);
				handler.AppendLiteral("  ");
				handler.AppendFormatted<string>(item, -10);
				handler.AppendLiteral(" ");
				handler.AppendFormatted<string>(sizeText, -10);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(list.Count);
				handler.AppendLiteral(" problem(s)");
				stringBuilder5.AppendLine(ref handler);
				foreach (Finding item4 in list.Take(40))
				{
					stringBuilder2.AppendLine("      ✗ " + item4.Text);
				}
				if (list.Count > 40)
				{
					stringBuilder3 = stringBuilder2;
					StringBuilder stringBuilder6 = stringBuilder3;
					handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder3);
					handler.AppendLiteral("      … and ");
					handler.AppendFormatted(list.Count - 40);
					handler.AppendLiteral(" more");
					stringBuilder6.AppendLine(ref handler);
				}
			}
			if (flag)
			{
				num3++;
			}
			stringBuilder.AppendLine((flag ? "FAIL  " : "ok    ") + @case.Name);
			stringBuilder.Append(stringBuilder2);
			File.WriteAllText(path, stringBuilder.ToString());
		}
		stringBuilder.AppendLine();
		stringBuilder3 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder3;
		handler = new StringBuilder.AppendInterpolatedStringHandler(55, 3, stringBuilder3);
		handler.AppendFormatted(num2);
		handler.AppendLiteral(" layouts, ");
		handler.AppendFormatted(num3);
		handler.AppendLiteral(" window(s) with problems, ");
		handler.AppendFormatted(num);
		handler.AppendLiteral(" problem(s) in all.");
		stringBuilder7.AppendLine(ref handler);
		stringBuilder.AppendLine((num == 0) ? "AUDIT CLEAN" : "AUDIT FAILED");
		File.WriteAllText(path, stringBuilder.ToString());
		return num;
	}

	private static List<Finding> AuditOne(Window win, Case c, double areaW, double areaH, string png, out string sizeText)
	{
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_0185: Unknown result type (might be due to invalid IL or missing references)
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0284: Unknown result type (might be due to invalid IL or missing references)
		//IL_029e: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0423: Unknown result type (might be due to invalid IL or missing references)
		List<Finding> list = new List<Finding>();
		bool flag = win is FluentWindow fluentWindow && fluentWindow.ExtendsContentIntoTitleBar;
		bool flag2 = (win.WindowStyle == WindowStyle.None) | flag;
		double num = ((!flag2) ? 16 : 0);
		double num2 = ((!flag2) ? 39 : 0);
		if (c.Maximized && !flag2)
		{
			num = 0.0;
			num2 = 31.0;
		}
		if (!(win.Content is FrameworkElement frameworkElement))
		{
			sizeText = "-";
			list.Add(new Finding("the window has no content", Rect.Empty));
			return list;
		}
		System.Windows.Media.Brush background;
		if (win.AllowsTransparency)
		{
			background = System.Windows.Media.Brushes.Transparent;
		}
		else
		{
			background = (flag ? new LinearGradientBrush(System.Windows.Media.Color.FromRgb(244, 244, 248), System.Windows.Media.Color.FromRgb(236, 237, 242), 90.0) : (win.Background ?? System.Windows.Media.Brushes.White));
		}
		win.Content = null;
		Grid host = new Grid
		{
			Background = background,
			UseLayoutRounding = true
		};
		host.Children.Add(frameworkElement);
		Size desiredSize;
		if (Environment.GetEnvironmentVariable("SUNDER_AUDIT_OLDWRAP") == "1" && !(frameworkElement is ScrollViewer))
		{
			double num3 = areaH - 40.0;
			frameworkElement.Measure(new Size(double.IsNaN(win.Width) ? areaW : win.Width, double.PositiveInfinity));
			desiredSize = frameworkElement.DesiredSize;
			if (desiredSize.Height > num3 + 0.5)
			{
				host.Children.Remove(frameworkElement);
				host.Children.Add(new ScrollViewer
				{
					VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
					HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
					Focusable = false,
					Content = frameworkElement
				});
			}
		}
		double num4;
		if (c.Maximized)
		{
			num4 = areaW;
		}
		else
		{
			num4 = (double.IsNaN(win.Width) ? Math.Min(win.MaxWidth, areaW) : win.Width);
		}
		double cw = Math.Max(1.0, num4 - num);
		bool flag3 = !c.Maximized;
		if (flag3)
		{
			SizeToContent sizeToContent = win.SizeToContent;
			bool flag4 = (uint)(sizeToContent - 2) <= 1u;
			flag3 = flag4;
		}
		double ch;
		if (flag3)
		{
			double num5 = (double.IsInfinity(win.MaxHeight) ? areaH : win.MaxHeight) - num2;
			host.Measure(new Size(cw, num5));
			double val = win.MinHeight - num2;
			desiredSize = host.DesiredSize;
			ch = Math.Ceiling(Math.Max(val, Math.Min(desiredSize.Height, num5)));
		}
		else
		{
			double num6;
			if (c.Maximized)
			{
				num6 = areaH;
			}
			else
			{
				num6 = (double.IsNaN(win.Height) ? (areaH - 24.0) : win.Height);
			}
			ch = Math.Max(1.0, num6 - num2);
		}
		sizeText = $"{num4:0}x{ch + num2:0}";
		Layout();
		if (c.Prepare != null)
		{
			c.Prepare(win, Layout);
			Layout();
		}
		Pump(200);
		Layout();
		if (!c.Maximized && ch + num2 > areaH + 0.5)
		{
			list.Add(new Finding($"the window is {ch + num2:0} tall on a {areaH:0} work area", new Rect(0.0, 0.0, cw, ch)));
		}
		Check(host, list, Name(win));
		Save(host, areaW, areaH, list, png);
		return list;
		void Layout()
		{
			//IL_0034: Unknown result type (might be due to invalid IL or missing references)
			//IL_0062: Unknown result type (might be due to invalid IL or missing references)
			host.Width = cw;
			host.Height = ch;
			host.Measure(new Size(cw, ch));
			host.Arrange(new Rect(0.0, 0.0, cw, ch));
			host.UpdateLayout();
		}
	}

	private static Window MakeBroken()
	{
		Style style = System.Windows.Application.Current?.TryFindResource("DlgBar") as Style;
		ScrollViewer scrollViewer = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new Wpf.Ui.Controls.Button
		{
			Width = 120.0,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			Appearance = ControlAppearance.Secondary,
			Content = "Export every sheet of this job as one press-ready PDF"
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Synced just now with Sunder Labs",
			Width = 30.0,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		ScrollViewer scrollViewer2 = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		StackPanel stackPanel2 = new StackPanel();
		for (int i = 0; i < 80; i++)
		{
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Row " + i,
				Height = 20.0
			});
		}
		scrollViewer2.Content = stackPanel2;
		stackPanel.Children.Add(scrollViewer2);
		stackPanel.Children.Add(new Border
		{
			Style = style,
			Child = new Wpf.Ui.Controls.Button
			{
				Content = "OK"
			}
		});
		scrollViewer.Content = stackPanel;
		return new Window
		{
			Width = 420.0,
			Height = 520.0,
			WindowStyle = WindowStyle.None,
			Content = scrollViewer
		};
	}

	private static void Check(Grid host, List<Finding> found, string windowName)
	{
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_016d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0172: Unknown result type (might be due to invalid IL or missing references)
		//IL_0175: Unknown result type (might be due to invalid IL or missing references)
		//IL_017a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00da: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fc: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0187: Unknown result type (might be due to invalid IL or missing references)
		//IL_0189: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Unknown result type (might be due to invalid IL or missing references)
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_014a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0300: Unknown result type (might be due to invalid IL or missing references)
		//IL_0305: Unknown result type (might be due to invalid IL or missing references)
		//IL_0242: Unknown result type (might be due to invalid IL or missing references)
		//IL_0244: Unknown result type (might be due to invalid IL or missing references)
		//IL_0268: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0340: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0574: Unknown result type (might be due to invalid IL or missing references)
		//IL_040d: Unknown result type (might be due to invalid IL or missing references)
		//IL_04d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_039e: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e0: Unknown result type (might be due to invalid IL or missing references)
		Style dlgBar = System.Windows.Application.Current?.TryFindResource("DlgBar") as Style;
		List<DependencyObject> list = Descendants((DependencyObject)(object)host).ToList();
		HashSet<string> seen = new HashSet<string>();
		foreach (DependencyObject item in list)
		{
			if (!(item is FrameworkElement { ActualWidth: not (<1.0), ActualHeight: not (<1.0) } frameworkElement) || !Shown((DependencyObject)(object)frameworkElement, (DependencyObject)(object)host))
			{
				continue;
			}
			if (IsChrome(frameworkElement, dlgBar, host))
			{
				ScrollViewer scrollViewer = OuterScroller((DependencyObject)(object)frameworkElement, (DependencyObject)(object)host);
				var (val, vis, _) = VisibleRect(frameworkElement, host, stopAtScroller: false);
				if (scrollViewer != null)
				{
					Add(Label((DependencyObject)(object)frameworkElement) + " scrolls with the content (inside " + Label((DependencyObject)(object)scrollViewer) + ")", val);
				}
				else if (Fraction(vis, val) < 0.98)
				{
					Add($"{Label((DependencyObject)(object)frameworkElement)} is cut off by the window edge ({Fraction(vis, val):P0} visible)", val);
				}
				continue;
			}
			if (IsControl(frameworkElement, (DependencyObject)(object)host))
			{
				var (val2, vis2, scrollViewer2) = VisibleRect(frameworkElement, host, stopAtScroller: true);
				if (scrollViewer2 == null)
				{
					if (Fraction(vis2, val2) < 0.95)
					{
						Add($"{Label((DependencyObject)(object)frameworkElement)} is cut off ({Fraction(vis2, val2):P0} visible, no scroller to reach it)", BoundsIn(frameworkElement, host));
					}
					continue;
				}
				if (Fraction(vis2, val2) < 0.9)
				{
					Add($"the scroll area {Label((DependencyObject)(object)scrollViewer2)} runs off the window ({Fraction(vis2, val2):P0} of it visible)", val2);
				}
				double num = LayoutFraction(frameworkElement, scrollViewer2);
				if (num < 0.95)
				{
					Add($"{Label((DependencyObject)(object)frameworkElement)} is squeezed out of its row ({num:P0} visible)", BoundsIn(frameworkElement, host));
				}
				continue;
			}
			if (frameworkElement is ScrollViewer scrollViewer3 && !IsTemplateScroller(scrollViewer3))
			{
				Rect val3 = BoundsIn(scrollViewer3, host);
				if (double.IsInfinity(scrollViewer3.ViewportHeight) || scrollViewer3.ViewportHeight > scrollViewer3.ActualHeight + 1.5)
				{
					Add(Label((DependencyObject)(object)scrollViewer3) + " is not bounded by its window — it grows instead of scrolling", val3);
				}
				ScrollViewer scrollViewer4 = OuterScroller((DependencyObject)(object)scrollViewer3, (DependencyObject)(object)host);
				if (scrollViewer4 != null && ScrollsVertically(scrollViewer3) && ScrollsVertically(scrollViewer4))
				{
					if (scrollViewer3.ScrollableHeight > 1.0)
					{
						Add(Label((DependencyObject)(object)scrollViewer3) + " sits inside another scroller (" + Label((DependencyObject)(object)scrollViewer4) + ") — the wheel fights over them", val3);
					}
					else if (scrollViewer3.ExtentHeight > scrollViewer4.ViewportHeight + 1.0)
					{
						Add(Label((DependencyObject)(object)scrollViewer3) + " sits inside another scroller (" + Label((DependencyObject)(object)scrollViewer4) + ") and grows to its content instead of scrolling", val3);
					}
				}
				string text = WheelProblem(scrollViewer3, host);
				if (text != null)
				{
					Add(Label((DependencyObject)(object)scrollViewer3) + ": " + text, val3);
				}
				continue;
			}
			if (frameworkElement is System.Windows.Controls.TextBlock { TextTrimming: TextTrimming.None } textBlock && !string.IsNullOrWhiteSpace(textBlock.Text) && !InsideEditor((DependencyObject)(object)textBlock, (DependencyObject)(object)host))
			{
				double num2 = LayoutFraction(textBlock, (FrameworkElement)(((object)NearestScroller((DependencyObject)(object)textBlock, (DependencyObject)(object)host)) ?? ((object)host)));
				if (num2 < 0.97)
				{
					Add($"text cut off: \"{Short(textBlock.Text, 60)}\" ({num2:P0} visible)", BoundsIn(textBlock, host));
				}
			}
			if (frameworkElement is System.Windows.Controls.TextBlock { TextTrimming: not TextTrimming.None } textBlock2 && !InsideEditor((DependencyObject)(object)textBlock2, (DependencyObject)(object)host))
			{
				double num3 = TrimmedFraction(textBlock2);
				if (num3 < 0.35)
				{
					Add($"text squeezed to a stub: \"{Short(textBlock2.Text, 60)}\" ({num3:P0} of it fits)", BoundsIn(textBlock2, host));
				}
			}
		}
		void Add(string text2, Rect where)
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			if (seen.Add(text2))
			{
				found.Add(new Finding(text2, where));
			}
		}
	}

	private static bool IsChrome(FrameworkElement fe, Style? dlgBar, FrameworkElement host)
	{
		//IL_0109: Unknown result type (might be due to invalid IL or missing references)
		//IL_010e: Unknown result type (might be due to invalid IL or missing references)
		if (fe is TitleBar)
		{
			return true;
		}
		if (fe.Tag is string text && text == "chrome")
		{
			return true;
		}
		if (fe is Border border && dlgBar != null && border.Style == dlgBar)
		{
			return true;
		}
		string text3;
		if (fe is System.Windows.Controls.Primitives.ButtonBase buttonBase && fe.TemplatedParent == null)
		{
			if (buttonBase == null)
			{
				goto IL_0090;
			}
			object content = buttonBase.Content;
			if (!(content is string text2))
			{
				if (!(content is System.Windows.Controls.TextBlock textBlock))
				{
					goto IL_0090;
				}
				text3 = textBlock.Text;
			}
			else
			{
				text3 = text2;
			}
			goto IL_0097;
		}
		goto IL_0124;
		IL_0097:
		string text4 = text3;
		string text5 = (buttonBase.ToolTip as string) ?? "";
		if (text4 == "Close" || text5.StartsWith("Close", StringComparison.OrdinalIgnoreCase) || fe.Name.Contains("Close", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if ((text4 == "✕" || text4 == "×") ? true : false)
		{
			Rect val = BoundsIn(fe, host);
			if (val.Top < 56.0)
			{
				return true;
			}
		}
		goto IL_0124;
		IL_0090:
		text3 = "";
		goto IL_0097;
		IL_0124:
		return false;
	}

	private static bool IsControl(FrameworkElement fe, DependencyObject host)
	{
		if (fe.TemplatedParent != null)
		{
			return false;
		}
		if ((!(fe is System.Windows.Controls.Primitives.ButtonBase) && !(fe is System.Windows.Controls.Primitives.TextBoxBase) && !(fe is System.Windows.Controls.ComboBox) && !(fe is Slider) && !(fe is NumericBox) && !(fe is System.Windows.Controls.PasswordBox)) || 1 == 0)
		{
			return false;
		}
		return !InsideControl((DependencyObject)(object)fe, host);
	}

	private static bool InsideControl(DependencyObject d, DependencyObject host)
	{
		DependencyObject parent = VisualTreeHelper.GetParent(d);
		while (parent != null && parent != host)
		{
			if ((parent is System.Windows.Controls.Primitives.ButtonBase || parent is System.Windows.Controls.Primitives.TextBoxBase || parent is System.Windows.Controls.ComboBox || parent is Slider || parent is NumericBox || parent is System.Windows.Controls.PasswordBox) ? true : false)
			{
				return true;
			}
			parent = VisualTreeHelper.GetParent(parent);
		}
		return false;
	}

	private static double TrimmedFraction(System.Windows.Controls.TextBlock tb)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(tb.Text) || tb.TextWrapping != TextWrapping.NoWrap || tb.ActualWidth < 1.0)
			{
				return 1.0;
			}
			double widthIncludingTrailingWhitespace = new FormattedText(tb.Text, CultureInfo.CurrentUICulture, tb.FlowDirection, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, System.Windows.Media.Brushes.Black, VisualTreeHelper.GetDpi(tb).PixelsPerDip).WidthIncludingTrailingWhitespace;
			return (widthIncludingTrailingWhitespace < 50.0) ? 1.0 : Math.Min(1.0, tb.ActualWidth / widthIncludingTrailingWhitespace);
		}
		catch
		{
			return 1.0;
		}
	}

	private static bool InsideEditor(DependencyObject d, DependencyObject host)
	{
		DependencyObject parent = VisualTreeHelper.GetParent(d);
		while (parent != null && parent != host)
		{
			if ((parent is System.Windows.Controls.Primitives.TextBoxBase || parent is System.Windows.Controls.ComboBox || parent is Slider || parent is NumericBox || parent is System.Windows.Controls.PasswordBox || parent is System.Windows.Controls.Primitives.ScrollBar) ? true : false)
			{
				return true;
			}
			parent = VisualTreeHelper.GetParent(parent);
		}
		return false;
	}

	private static bool IsTemplateScroller(ScrollViewer sv)
	{
		DependencyObject templatedParent = sv.TemplatedParent;
		if ((!(templatedParent is System.Windows.Controls.Primitives.TextBoxBase) && !(templatedParent is System.Windows.Controls.ComboBox) && !(templatedParent is System.Windows.Controls.PasswordBox)) || 1 == 0)
		{
			return sv.Name == "PART_ContentHost";
		}
		return true;
	}

	private static bool ScrollsVertically(ScrollViewer sv)
	{
		return sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;
	}

	private static ScrollViewer? OuterScroller(DependencyObject d, DependencyObject host)
	{
		DependencyObject parent = VisualTreeHelper.GetParent(d);
		while (parent != null && parent != host)
		{
			if (parent is ScrollViewer scrollViewer && !IsTemplateScroller(scrollViewer))
			{
				return scrollViewer;
			}
			parent = VisualTreeHelper.GetParent(parent);
		}
		return null;
	}

	private static ScrollViewer? NearestScroller(DependencyObject d, DependencyObject host)
	{
		return OuterScroller(d, host);
	}

	private static (Rect Box, Rect Visible, ScrollViewer? Scroller) VisibleRect(FrameworkElement el, FrameworkElement host, bool stopAtScroller)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		Rect val = BoundsIn(el, host);
		Rect val2 = val;
		ScrollViewer scrollViewer = null;
		DependencyObject parent = VisualTreeHelper.GetParent((DependencyObject)(object)el);
		while (parent != null && (object)parent != host)
		{
			if (stopAtScroller && scrollViewer == null && parent is ScrollContentPresenter { TemplatedParent: ScrollViewer templatedParent } scrollContentPresenter && !IsTemplateScroller(templatedParent))
			{
				scrollViewer = templatedParent;
				val = (val2 = BoundsIn(scrollContentPresenter, host));
			}
			else if (parent is FrameworkElement frameworkElement)
			{
				Nullable val3 = ClipOf(frameworkElement);
				if (val3.HasValue)
				{
					Rect valueOrDefault = val3.GetValueOrDefault();
					val2 = Rect.Intersect(val2, frameworkElement.TransformToAncestor(host).TransformBounds(valueOrDefault));
					if (val2.IsEmpty)
					{
						break;
					}
				}
			}
			parent = VisualTreeHelper.GetParent(parent);
		}
		if (!val2.IsEmpty)
		{
			val2 = Rect.Intersect(val2, new Rect(0.0, 0.0, host.ActualWidth, host.ActualHeight));
		}
		return (Box: val, Visible: val2, Scroller: scrollViewer);
	}

	private static double LayoutFraction(FrameworkElement el, FrameworkElement stop)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		Rect val = BoundsIn(el, stop);
		Rect val2 = val;
		DependencyObject parent = VisualTreeHelper.GetParent((DependencyObject)(object)el);
		while (parent != null && (object)parent != stop && !(parent is ScrollContentPresenter))
		{
			if (parent is FrameworkElement frameworkElement)
			{
				Geometry layoutClip = LayoutInformation.GetLayoutClip(frameworkElement);
				if (layoutClip != null && !layoutClip.IsEmpty())
				{
					val2 = Rect.Intersect(val2, frameworkElement.TransformToAncestor(stop).TransformBounds(layoutClip.Bounds));
					if (val2.IsEmpty)
					{
						return 0.0;
					}
				}
			}
			parent = VisualTreeHelper.GetParent(parent);
		}
		Geometry layoutClip2 = LayoutInformation.GetLayoutClip(el);
		if (layoutClip2 != null && !layoutClip2.IsEmpty())
		{
			val2 = Rect.Intersect(val2, el.TransformToAncestor(stop).TransformBounds(layoutClip2.Bounds));
		}
		return Fraction(val2, val);
	}

	private static Nullable ClipOf(FrameworkElement fe)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		Nullable result = null;
		Geometry layoutClip = LayoutInformation.GetLayoutClip(fe);
		if (layoutClip != null && !layoutClip.IsEmpty())
		{
			result = layoutClip.Bounds;
		}
		if (fe.ClipToBounds)
		{
			Rect value;
			if (result.HasValue)
			{
				Rect valueOrDefault = result.GetValueOrDefault();
				value = Rect.Intersect(valueOrDefault, new Rect(fe.RenderSize));
			}
			else
			{
				value = new Rect(fe.RenderSize);
			}
			result = value;
		}
		Geometry clip = fe.Clip;
		if (clip != null && !clip.IsEmpty())
		{
			Rect value2;
			if (result.HasValue)
			{
				Rect valueOrDefault2 = result.GetValueOrDefault();
				value2 = Rect.Intersect(valueOrDefault2, clip.Bounds);
			}
			else
			{
				value2 = clip.Bounds;
			}
			result = value2;
		}
		return result;
	}

	private static string? WheelProblem(ScrollViewer sv, Grid host)
	{
		if (sv.ScrollableHeight < 2.0 || !ScrollsVertically(sv))
		{
			return null;
		}
		UIElement uIElement = sv.Content as UIElement;
		if (uIElement == null)
		{
			uIElement = sv;
		}
		List<ScrollViewer> list = new List<ScrollViewer>();
		DependencyObject parent = VisualTreeHelper.GetParent((DependencyObject)(object)sv);
		while (parent != null && (object)parent != host)
		{
			if (parent is ScrollViewer item)
			{
				list.Add(item);
			}
			parent = VisualTreeHelper.GetParent(parent);
		}
		List<double> list2 = list.Select((ScrollViewer o) => o.VerticalOffset).ToList();
		double verticalOffset = sv.VerticalOffset;
		int delta = ((verticalOffset < sv.ScrollableHeight - 1.0) ? (-120) : 120);
		try
		{
			MouseWheelEventArgs e = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
			{
				RoutedEvent = UIElement.PreviewMouseWheelEvent
			};
			uIElement.RaiseEvent(e);
			if (e.Handled)
			{
				return null;
			}
			MouseWheelEventArgs e2 = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
			{
				RoutedEvent = UIElement.MouseWheelEvent
			};
			uIElement.RaiseEvent(e2);
			host.UpdateLayout();
			string result = null;
			if (Math.Abs(sv.VerticalOffset - verticalOffset) < 0.5)
			{
				result = "the wheel does not scroll it";
			}
			for (int num = 0; num < list.Count; num++)
			{
				if (Math.Abs(list[num].VerticalOffset - list2[num]) > 0.5)
				{
					result = "the wheel also scrolls " + Label((DependencyObject)(object)list[num]);
				}
			}
			return result;
		}
		finally
		{
			sv.ScrollToVerticalOffset(verticalOffset);
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				list[num2].ScrollToVerticalOffset(list2[num2]);
			}
			host.UpdateLayout();
		}
	}

	[DllImport("user32.dll")]
	private static extern nint GetThreadDesktop(uint threadId);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool GetUserObjectInformation(nint hObj, int nIndex, StringBuilder? pvInfo, int nLength, out int lpnLengthNeeded);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECT rect);

	internal static string DesktopName()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(256);
			int lpnLengthNeeded;
			return GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2, stringBuilder, stringBuilder.Capacity * 2, out lpnLengthNeeded) ? stringBuilder.ToString() : "?";
		}
		catch
		{
			return "?";
		}
	}

	internal static int RunLive(string dir)
	{
		Directory.CreateDirectory(dir);
		string path = Path.Combine(dir, "live.txt");
		string text = DesktopName();
		if (!text.StartsWith("SunderAudit", StringComparison.Ordinal))
		{
			File.WriteAllText(path, "REFUSED: --audit-live shows real windows and only runs on a private desktop (this is \"" + text + "\").");
			return 99;
		}
		StringBuilder sb = new StringBuilder();
		StringBuilder stringBuilder = sb;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(41, 2, stringBuilder);
		handler.AppendLiteral("PrintJi live window check — desktop \"");
		handler.AppendFormatted(text);
		handler.AppendLiteral("\" — ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm");
		stringBuilder.AppendLine(ref handler);
		int fails = 0;
		try
		{
			MainWindow mw = new MainWindow
			{
				WindowStartupLocation = WindowStartupLocation.CenterScreen,
				ShowActivated = false
			};
			object content = mw.Content;
			mw.Show();
			Pump(2500);
			sb.AppendLine("main window — normal");
			LiveMain(mw, content, maximized: false, Note, Fail, Path.Combine(dir, "main-normal.png"));
			mw.WindowState = WindowState.Maximized;
			Pump(1500);
			sb.AppendLine("main window — maximized");
			LiveMain(mw, content, maximized: true, Note, Fail, Path.Combine(dir, "main-max.png"));
			(string, Action)[] array = new (string, Action)[3]
			{
				("border-fit", () =>
				{
					mw.SetBorderMode(on: true);
				}),
				("pdf-tools", () =>
				{
					mw.SetPdfModeForAudit();
				}),
				("n-up", () =>
				{
					mw.SetNupForAudit();
				})
			};
			for (int num = 0; num < array.Length; num++)
			{
				(string, Action) tuple = array[num];
				var (text2, _) = tuple;
				tuple.Item2();
				Pump(900);
				sb.AppendLine("main window — maximized — " + text2);
				LiveMain(mw, content, maximized: true, Note, Fail, Path.Combine(dir, "main-max-" + text2 + ".png"));
			}
			string text3 = null;
			try
			{
				string text4 = Path.Combine(dir, "bigpdf");
				Directory.CreateDirectory(text4);
				text3 = BigPdfSelfTest.MakeMerge(text4);
			}
			catch
			{
			}
			sb.AppendLine("main window — a huge PDF opens through its working copy");
			try
			{
				if (text3 == null)
				{
					Note("no print engine on this PC — skipped");
				}
				else
				{
					long? hugeMbOverride = EnginePdf.HugeMbOverride;
					EnginePdf.HugeMbOverride = 5L;
					List<string> seen = new List<string>();
					mw.SetNupForAudit();
					mw.OpenForAudit(text3);
					Pump(90000, () =>
					{
						string text11 = mw.StatusText.Text;
						if (seen.Count != 0)
						{
							List<string> list2 = seen;
							if (!(list2[list2.Count - 1] != text11))
							{
								goto IL_004a;
							}
						}
						seen.Add(text11);
						goto IL_004a;
						IL_004a:
						if (!text11.StartsWith("Opened ", StringComparison.Ordinal))
						{
							return text11.StartsWith("Could not", StringComparison.Ordinal);
						}
						return true;
					});
					Pump(800);
					EnginePdf.HugeMbOverride = hugeMbOverride;
					bool flag = seen.Any((string t) => t.StartsWith("Preparing merge.pdf", StringComparison.Ordinal));
					bool flag2 = seen.Any((string t) => t.Contains("reading ") && t.Contains("%"));
					string text5;
					if (seen.Count <= 0)
					{
						text5 = "";
					}
					else
					{
						List<string> list = seen;
						text5 = list[list.Count - 1];
					}
					string text6 = text5;
					if (!flag)
					{
						Fail("the status line never said the file was being prepared (seen: " + string.Join(" | ", seen.Take(4)) + ")");
					}
					else if (!flag2)
					{
						Fail("no progress percentage while the file was prepared (seen: " + string.Join(" | ", seen.Take(6)) + ")");
					}
					else if (!text6.StartsWith("Opened merge.pdf — 40 pages", StringComparison.Ordinal) || !text6.Contains(" copy "))
					{
						Fail("after preparing, the status line does not say what was done: " + text6);
					}
					else if (mw.PageCountForAudit != 40 || !mw.WorkIsCopyForAudit || mw.PreviewImage.Source == null)
					{
						Fail($"the file is not open from its copy (pages {mw.PageCountForAudit}, copy {mw.WorkIsCopyForAudit})");
					}
					else
					{
						Note($"\"{seen.First((string t) => t.StartsWith("Preparing"))}\" … \"{text6}\" — 40 pages on the canvas from the copy");
					}
					SaveWindow(mw, Path.Combine(dir, "main-bigpdf.png"));
					mw.CloseFileForAudit();
				}
			}
			catch (Exception ex)
			{
				Fail("huge PDF check crashed: " + ex.GetType().Name + ": " + ex.Message);
			}
			sb.AppendLine("main window — Shrink PDF");
			try
			{
				if (text3 == null)
				{
					Note("no print engine on this PC — skipped");
				}
				else
				{
					mw.ShrinkForAudit(text3);
					Pump(120000, () => !mw.ShrinkRunningForAudit && (mw.ShrinkFirstOutputForAudit != null || mw.StatusText.Text.StartsWith("Nothing", StringComparison.Ordinal) || mw.StatusText.Text.StartsWith("Shrink error", StringComparison.Ordinal)));
					Pump(600);
					string shrinkFirstOutputForAudit = mw.ShrinkFirstOutputForAudit;
					long length = new FileInfo(text3).Length;
					if (shrinkFirstOutputForAudit == null || !File.Exists(shrinkFirstOutputForAudit))
					{
						Fail("Shrink made no file (status: " + mw.StatusText.Text + ")");
					}
					else if (new FileInfo(shrinkFirstOutputForAudit).Length * 10 > length)
					{
						Fail("the small copy is not small: " + EnginePdf.Size(new FileInfo(shrinkFirstOutputForAudit).Length) + " from " + EnginePdf.Size(length));
					}
					else if (!Path.GetFileName(shrinkFirstOutputForAudit).EndsWith("_small.pdf", StringComparison.OrdinalIgnoreCase))
					{
						Fail("the copy is not named name_small.pdf: " + shrinkFirstOutputForAudit);
					}
					else
					{
						Note($"{Path.GetFileName(text3)} {EnginePdf.Size(length)} → {Path.GetFileName(shrinkFirstOutputForAudit)} {EnginePdf.Size(new FileInfo(shrinkFirstOutputForAudit).Length)} · \"{mw.StatusText.Text}\"");
					}
					SaveWindow(mw, Path.Combine(dir, "main-shrink.png"));
					mw.ShrinkClearForAudit();
					mw.SetNupForAudit();
					Pump(400);
				}
			}
			catch (Exception ex2)
			{
				Fail("Shrink check crashed: " + ex2.GetType().Name + ": " + ex2.Message);
			}
			sb.AppendLine("main window — module keys");
			string text7 = mw.ModuleKeysProblem();
			if (text7 != null)
			{
				Fail(text7);
			}
			else
			{
				Note("Ctrl+1 opens the first module · Ctrl+Tab steps on · Ctrl+Shift+Tab wraps round · the tiles show their keys");
			}
			Pump(500);
			sb.AppendLine("main window — VDP field on the canvas");
			try
			{
				mw.Activate();
			}
			catch
			{
			}
			string text8 = mw.VdpLiveProblem();
			if (text8 != null)
			{
				Fail(text8);
			}
			else
			{
				Note(VdpEngine.IsAvailable ? "preview from the engine · 8 handles · arrow keys nudge from the canvas, not from a text box · box drawn where its millimetres say" : "no VDP engine on this PC — skipped");
			}
			mw.SetNupForAudit();
			Pump(600);
			mw.WindowState = WindowState.Normal;
			Pump(600);
			sb.AppendLine("main window — popovers");
			LivePopovers(mw, dir, Note, Fail);
			mw.Close();
		}
		catch (Exception ex3)
		{
			Fail("main window check crashed: " + ex3.GetType().Name + ": " + ex3.Message);
		}
		string sample = Environment.GetEnvironmentVariable("SUNDER_AUDIT_SHOWCASE");
		if (sample != null && sample.Length > 0 && File.Exists(sample))
		{
			try
			{
				MainWindow sw = new MainWindow
				{
					WindowStartupLocation = WindowStartupLocation.CenterScreen,
					ShowActivated = true,
					Width = 1440.0,
					Height = 900.0
				};
				sw.Show();
				try
				{
					sw.Activate();
				}
				catch
				{
				}
				Pump(1500);
				(string, Action, Func<bool>)[] array2 = new (string, Action, Func<bool>)[4]
				{
					("show-nup", () =>
					{
						sw.ShowcaseNup(sample);
					}, () => sw.PreviewImage.Source != null),
					("show-borderfit", () =>
					{
						MainWindow mainWindow = sw;
						string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_AUDIT_SHOWCASE_BF");
						mainWindow.ShowcaseBorder((environmentVariable != null && environmentVariable.Length > 0 && File.Exists(environmentVariable)) ? environmentVariable : sample);
					}, () => sw.PreviewImage.Source != null),
					("show-dieline", () =>
					{
						sw.SetDielineModeForAudit();
					}, () => false),
					("show-estimate", () =>
					{
						sw.SetEstimateModeForAudit();
					}, () => false)
				};
				for (int num = 0; num < array2.Length; num++)
				{
					var (text9, action, done) = array2[num];
					action();
					Pump(25000, done);
					Pump(1200);
					SaveWindow(sw, Path.Combine(dir, text9 + ".png"));
					sb.AppendLine("showcase " + text9);
				}
				sw.Close();
			}
			catch (Exception ex4)
			{
				Note("showcase failed: " + ex4.Message);
			}
		}
		(string, Func<Window>)[] array3 = new (string, Func<Window>)[4]
		{
			("help", () => new HelpWindow()),
			("preferences", () => new PreferencesWindow()),
			("license", () => new LicenseWindow()),
			("prompt-long", () => new PromptWindow("Restore this backup?", string.Join("\n\n", Enumerable.Repeat("This PC's presets, rate card and settings will be replaced by the copy saved from PRESS-PC. The files here now are copied to a dated folder first, so nothing is lost.", 9)), "Restore", "Cancel"))
		};
		for (int num = 0; num < array3.Length; num++)
		{
			var (text10, func) = array3[num];
			try
			{
				Window window = func();
				window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
				object content2 = window.Content;
				window.Show();
				try
				{
					window.Activate();
				}
				catch
				{
				}
				Pump(1500);
				sb.AppendLine(text10);
				LiveDialog(window, content2, Note, Fail, Path.Combine(dir, text10 + ".png"));
				window.Close();
			}
			catch (Exception ex5)
			{
				Fail(text10 + " check crashed: " + ex5.GetType().Name + ": " + ex5.Message);
			}
		}
		sb.AppendLine((fails == 0) ? "LIVE CHECK CLEAN" : $"LIVE CHECK FAILED — {fails} problem(s)");
		File.WriteAllText(path, sb.ToString());
		return fails;
		void Fail(string s)
		{
			fails++;
			sb.AppendLine("    ✗ " + s);
		}
		void Note(string s)
		{
			sb.AppendLine("    " + s);
		}
	}

	private static (Rect Work, double Scale) Monitor(Window w)
	{
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		Screen screen = Screen.FromHandle(new WindowInteropHelper(w).Handle);
		PresentationSource presentationSource = PresentationSource.FromVisual(w);
		double? num;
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
				Matrix transformToDevice = compositionTarget.TransformToDevice;
				num = transformToDevice.M11;
			}
		}
		double item = num ?? 1.0;
		Rectangle workingArea = screen.WorkingArea;
		return (Work: new Rect((double)workingArea.X, (double)workingArea.Y, (double)workingArea.Width, (double)workingArea.Height), Scale: item);
	}

	private static void LiveMain(MainWindow mw, object original, bool maximized, Action<string> note, Action<string> fail, string png)
	{
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_030d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0312: Unknown result type (might be due to invalid IL or missing references)
		//IL_0317: Unknown result type (might be due to invalid IL or missing references)
		//IL_0329: Unknown result type (might be due to invalid IL or missing references)
		//IL_032e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0333: Unknown result type (might be due to invalid IL or missing references)
		//IL_0586: Unknown result type (might be due to invalid IL or missing references)
		//IL_058b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0590: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ac: Unknown result type (might be due to invalid IL or missing references)
		if (mw.Content != original)
		{
			fail("the window's content was replaced after it loaded (wrapped in something)");
		}
		var (val, num) = Monitor(mw);
		note($"monitor work area {val.Width}x{val.Height} px at {num * 100.0:0}% · window {mw.ActualWidth:0}x{mw.ActualHeight:0} DIP · MaxWidth {mw.MaxWidth} MaxHeight {mw.MaxHeight}");
		if (!double.IsInfinity(mw.MaxWidth) || !double.IsInfinity(mw.MaxHeight))
		{
			fail($"the main window has a size ceiling ({mw.MaxWidth}x{mw.MaxHeight}) — Maximize cannot fill the screen");
		}
		if (maximized)
		{
			double num2 = val.Width / num;
			double num3 = val.Height / num;
			if (mw.ActualWidth < num2 - 2.0 || mw.ActualHeight < num3 - 2.0)
			{
				fail($"maximized, the window is {mw.ActualWidth:0}x{mw.ActualHeight:0} but the work area is {num2:0}x{num3:0}");
			}
		}
		List<FrameworkElement> source = Descendants((DependencyObject)(object)mw).OfType<FrameworkElement>().ToList();
		TitleBar titleBar = source.OfType<TitleBar>().FirstOrDefault();
		if (titleBar == null)
		{
			fail("no title bar found");
		}
		else
		{
			ScrollViewer scrollViewer = OuterScroller((DependencyObject)(object)titleBar, (DependencyObject)(object)mw);
			if (scrollViewer != null)
			{
				fail("the title bar sits inside a scroller: " + Label((DependencyObject)(object)scrollViewer));
			}
			Point val2 = titleBar.PointToScreen(new Point(0.0, 0.0));
			Point val3 = titleBar.PointToScreen(new Point(titleBar.ActualWidth, titleBar.ActualHeight));
			note($"title bar on screen {val2.X:0},{val2.Y:0} → {val3.X:0},{val3.Y:0} px");
			if (val2.Y < val.Top - 1.0 || val3.X > val.Right + 1.0 || val2.X < val.Left - 1.0)
			{
				fail($"the title bar runs off the monitor ({val2.X:0},{val2.Y:0} → {val3.X:0},{val3.Y:0} vs work area {val.Left},{val.Top} → {val.Right},{val.Bottom})");
			}
			foreach (TitleBarButton item in from b in Descendants((DependencyObject)(object)titleBar).OfType<TitleBarButton>()
				where b.Visibility == Visibility.Visible && b.ActualWidth > 0.0
				select b)
			{
				Point val4 = item.PointToScreen(new Point(0.0, 0.0));
				Point val5 = item.PointToScreen(new Point(item.ActualWidth, item.ActualHeight));
				if (val4.X < val.Left - 1.0 || val5.X > val.Right + 1.0 || val4.Y < val.Top - 1.0 || val5.Y > val.Bottom + 1.0)
				{
					fail($"the {item.ButtonType} button is off the monitor ({val4.X:0},{val4.Y:0} → {val5.X:0},{val5.Y:0})");
				}
			}
		}
		foreach (ScrollViewer item2 in from s in source.OfType<ScrollViewer>()
			where !IsTemplateScroller(s) && Shown((DependencyObject)(object)s, (DependencyObject)(object)mw) && s.ActualHeight > 0.0
			select s)
		{
			ScrollViewer scrollViewer2 = OuterScroller((DependencyObject)(object)item2, (DependencyObject)(object)mw);
			if (scrollViewer2 != null && ScrollsVertically(item2) && ScrollsVertically(scrollViewer2) && (item2.ScrollableHeight > 1.0 || item2.ExtentHeight > scrollViewer2.ViewportHeight + 1.0))
			{
				fail(Label((DependencyObject)(object)item2) + " sits inside " + Label((DependencyObject)(object)scrollViewer2));
			}
			if (double.IsInfinity(item2.ViewportHeight) || item2.ViewportHeight > item2.ActualHeight + 1.5)
			{
				fail($"{Label((DependencyObject)(object)item2)} is not bounded (viewport {item2.ViewportHeight:0} > box {item2.ActualHeight:0})");
			}
			if (item2.Name == "PreviewScroll" || item2.ScrollableHeight > 1.0)
			{
				note($"{Label((DependencyObject)(object)item2)}: box {item2.ActualWidth:0}x{item2.ActualHeight:0}, viewport {item2.ViewportWidth:0}x{item2.ViewportHeight:0}, extent {item2.ExtentWidth:0}x{item2.ExtentHeight:0}");
			}
		}
		SaveWindow(mw, png);
	}

	private static void LivePopovers(MainWindow mw, string dir, Action<string> note, Action<string> fail)
	{
		try
		{
			TitleBar titleBar = Descendants((DependencyObject)(object)mw).OfType<TitleBar>().FirstOrDefault();
			if (titleBar?.Template?.FindName("PART_CloseButton", titleBar) is TitleBarButton obj)
			{
				typeof(TitleBarButton).GetMethod("Hover", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(obj, null);
				Pump(300);
				Shot(titleBar, "pop-titlebar-hover", "title bar with the close light hovered");
				typeof(TitleBarButton).GetMethod("RemoveHover", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(obj, null);
			}
			System.Windows.Controls.Menu menu = Descendants((DependencyObject)(object)mw).OfType<System.Windows.Controls.Menu>().FirstOrDefault();
			if (menu != null && menu.Items.Count > 0 && menu.Items[0] is System.Windows.Controls.MenuItem menuItem)
			{
				try
				{
					mw.Activate();
				}
				catch
				{
				}
				menuItem.Focus();
				menuItem.IsSubmenuOpen = true;
				Pump(500);
				Popup popup = menuItem.Template?.FindName("PART_Popup", menuItem) as Popup;
				note($"File menu state: active={mw.IsActive} submenuOpen={menuItem.IsSubmenuOpen} popupOpen={popup?.IsOpen} child={(popup?.Child as FrameworkElement)?.ActualWidth:0}");
				if (menuItem.Items.Count > 0 && menuItem.Items[0] is System.Windows.Controls.MenuItem menuItem2)
				{
					menuItem2.Focus();
					Pump(250);
				}
				if ((menuItem.Template?.FindName("PART_Popup", menuItem) as Popup)?.Child is FrameworkElement { ActualWidth: >4.0 } frameworkElement)
				{
					Shot(frameworkElement, "pop-menu-file", "File menu");
				}
				else
				{
					note("File menu: cannot stay open without a mouse on this desktop — the dropdown card is checked through the right-click menu");
				}
				menuItem.IsSubmenuOpen = false;
				Pump(300);
			}
			mw.SheetCombo.IsDropDownOpen = true;
			Pump(500);
			Shot((mw.SheetCombo.Template?.FindName("PART_Popup", mw.SheetCombo) as Popup)?.Child as FrameworkElement, "pop-combo-sheet", "Sheet list");
			mw.SheetCombo.IsDropDownOpen = false;
			Pump(300);
			System.Windows.Controls.ToolTip toolTip = new System.Windows.Controls.ToolTip
			{
				Content = (mw.GlobalBtn.ToolTip ?? "Global settings"),
				PlacementTarget = mw.GlobalBtn,
				IsOpen = true
			};
			Pump(400);
			Shot(toolTip, "pop-tooltip", "tool tip");
			toolTip.IsOpen = false;
			System.Windows.Controls.ContextMenu contextMenu = new System.Windows.Controls.ContextMenu
			{
				PlacementTarget = mw.PreviewScroll,
				Items = 
				{
					(object)new System.Windows.Controls.MenuItem
					{
						Header = "Open file location"
					},
					(object)new System.Windows.Controls.MenuItem
					{
						Header = "Copy file name",
						InputGestureText = "Ctrl+C"
					},
					(object)new Separator(),
					(object)new System.Windows.Controls.MenuItem
					{
						Header = "Show grid",
						IsCheckable = true,
						IsChecked = true
					},
					(object)new System.Windows.Controls.MenuItem
					{
						Header = "Remove",
						IsEnabled = false
					}
				},
				IsOpen = true
			};
			Pump(400);
			if (contextMenu.Items[1] is System.Windows.Controls.MenuItem menuItem3)
			{
				menuItem3.Focus();
				Pump(200);
			}
			Shot(contextMenu, "pop-contextmenu", "right-click menu");
			contextMenu.IsOpen = false;
			mw.GlobalPopup.IsOpen = true;
			Pump(700);
			Shot(mw.GlobalPopup.Child as FrameworkElement, "pop-global", "Global settings popover");
			mw.GlobalPopup.IsOpen = false;
			Pump(300);
			mw.MarksPopup.IsOpen = true;
			Pump(700);
			Shot(mw.MarksPopup.Child as FrameworkElement, "pop-marks", "Marks popover");
			mw.MarksPopup.IsOpen = false;
			Pump(300);
		}
		catch (Exception ex)
		{
			fail("popover check crashed: " + ex.GetType().Name + ": " + ex.Message);
		}
		void Shot(FrameworkElement? el, string name, string what)
		{
			if (el == null || el.ActualWidth < 4.0 || el.ActualHeight < 4.0)
			{
				fail(what + " did not open (nothing to photograph)");
			}
			else
			{
				SaveVisual(el, Path.Combine(dir, name + ".png"));
				note($"{what}: {el.ActualWidth:0}x{el.ActualHeight:0}");
			}
		}
	}

	private static void SaveVisual(FrameworkElement el, string png)
	{
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			PresentationSource presentationSource = PresentationSource.FromVisual(el);
			double? num;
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
					Matrix transformToDevice = compositionTarget.TransformToDevice;
					num = transformToDevice.M11;
				}
			}
			double num2 = num ?? 1.0;
			double actualWidth = el.ActualWidth;
			double actualHeight = el.ActualHeight;
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(Math.Max(1, (int)(actualWidth * num2)), Math.Max(1, (int)(actualHeight * num2)), 96.0 * num2, 96.0 * num2, PixelFormats.Pbgra32);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(216, 219, 226)), null, new Rect(0.0, 0.0, actualWidth, actualHeight));
				drawingContext.DrawRectangle(new VisualBrush(el), null, new Rect(0.0, 0.0, actualWidth, actualHeight));
			}
			renderTargetBitmap.Render(drawingVisual);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
			using FileStream stream = File.Create(png);
			pngBitmapEncoder.Save(stream);
		}
		catch
		{
		}
	}

	private static void LiveDialog(Window w, object original, Action<string> note, Action<string> fail, string png)
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_030c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0311: Unknown result type (might be due to invalid IL or missing references)
		//IL_0316: Unknown result type (might be due to invalid IL or missing references)
		//IL_0328: Unknown result type (might be due to invalid IL or missing references)
		//IL_032d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0332: Unknown result type (might be due to invalid IL or missing references)
		if (w.Content != original)
		{
			fail("the window's content was replaced after it loaded");
		}
		Rect item = Monitor(w).Work;
		GetWindowRect(new WindowInteropHelper(w).Handle, out var rect);
		note($"window {rect.Right - rect.Left}x{rect.Bottom - rect.Top} px at {rect.Left},{rect.Top} · work area {item.Width}x{item.Height} at {item.Left},{item.Top}");
		if ((double)(rect.Bottom - rect.Top) > item.Height + 2.0)
		{
			fail($"the window is taller ({rect.Bottom - rect.Top} px) than the work area ({item.Height} px)");
		}
		Style style = System.Windows.Application.Current?.TryFindResource("DlgBar") as Style;
		foreach (FrameworkElement item2 in Descendants((DependencyObject)(object)w).OfType<FrameworkElement>())
		{
			if (item2.ActualWidth < 1.0 || !Shown((DependencyObject)(object)item2, (DependencyObject)(object)w))
			{
				continue;
			}
			if (item2 is System.Windows.Controls.TextBlock { TextTrimming: not TextTrimming.None } textBlock && !InsideEditor((DependencyObject)(object)textBlock, (DependencyObject)(object)w))
			{
				double num = TrimmedFraction(textBlock);
				if (num < 0.35)
				{
					fail($"text squeezed to a stub: \"{Short(textBlock.Text, 60)}\" ({num:P0} of it fits)");
				}
			}
			if (item2 is TitleBar || (item2 is Border border && style != null && border.Style == style))
			{
				ScrollViewer scrollViewer = OuterScroller((DependencyObject)(object)item2, (DependencyObject)(object)w);
				if (scrollViewer != null)
				{
					fail(Label((DependencyObject)(object)item2) + " scrolls with the content (" + Label((DependencyObject)(object)scrollViewer) + ")");
				}
				Point val = item2.PointToScreen(new Point(0.0, 0.0));
				Point val2 = item2.PointToScreen(new Point(item2.ActualWidth, item2.ActualHeight));
				if (val2.Y > item.Bottom + 1.0 || val.Y < item.Top - 1.0)
				{
					fail($"{Label((DependencyObject)(object)item2)} is off the monitor ({val.Y:0} → {val2.Y:0} px, work area {item.Top} → {item.Bottom})");
				}
			}
		}
		SaveWindow(w, png);
	}

	private static void SaveWindow(Window w, string png)
	{
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0121: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (!(w.Content is FrameworkElement frameworkElement))
			{
				return;
			}
			PresentationSource presentationSource = PresentationSource.FromVisual(w);
			double? num;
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
					Matrix transformToDevice = compositionTarget.TransformToDevice;
					num = transformToDevice.M11;
				}
			}
			double num2 = num ?? 1.0;
			int pixelWidth = Math.Max(1, (int)(frameworkElement.ActualWidth * num2));
			int pixelHeight = Math.Max(1, (int)(frameworkElement.ActualHeight * num2));
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96.0 * num2, 96.0 * num2, PixelFormats.Pbgra32);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 239, 243)), null, new Rect(0.0, 0.0, frameworkElement.ActualWidth, frameworkElement.ActualHeight));
				drawingContext.DrawRectangle(new VisualBrush(frameworkElement), null, new Rect(0.0, 0.0, frameworkElement.ActualWidth, frameworkElement.ActualHeight));
			}
			renderTargetBitmap.Render(drawingVisual);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
			using FileStream stream = File.Create(png);
			pngBitmapEncoder.Save(stream);
		}
		catch
		{
		}
	}

	internal static void Pump(int ms, Func<bool>? done = null)
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Expected Obj, but got Unknown
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(ms);
		do
		{
			DispatcherFrame frame = new DispatcherFrame();
			Dispatcher.CurrentDispatcher.BeginInvoke((DispatcherPriority)4, (Delegate)(Action)(() =>
			{
				frame.Continue = false;
			}));
			Dispatcher.PushFrame(frame);
			if (done != null && done())
			{
				break;
			}
			Thread.Sleep(25);
		}
		while (DateTime.UtcNow < dateTime);
	}

	private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
	{
		Stack<DependencyObject> stack = new Stack<DependencyObject>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			DependencyObject d = stack.Pop();
			bool flag = ((d is Visual || d is Visual3D) ? true : false);
			int num = (flag ? VisualTreeHelper.GetChildrenCount(d) : 0);
			for (int i = num - 1; i >= 0; i--)
			{
				DependencyObject child = VisualTreeHelper.GetChild(d, i);
				yield return child;
				stack.Push(child);
			}
		}
	}

	private static bool Shown(DependencyObject d, DependencyObject host)
	{
		DependencyObject val = d;
		while (val != null && val != host)
		{
			if (val is UIElement uIElement && (uIElement.Visibility != Visibility.Visible || uIElement.Opacity < 0.02))
			{
				return false;
			}
			val = VisualTreeHelper.GetParent(val);
		}
		return true;
	}

	private static Rect BoundsIn(FrameworkElement el, Visual host)
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			return el.TransformToAncestor(host).TransformBounds(new Rect(0.0, 0.0, el.ActualWidth, el.ActualHeight));
		}
		catch
		{
			return Rect.Empty;
		}
	}

	private static double Fraction(Rect vis, Rect box)
	{
		if (box.IsEmpty || box.Width * box.Height < 0.5)
		{
			return 1.0;
		}
		if (vis.IsEmpty)
		{
			return 0.0;
		}
		return Math.Clamp(vis.Width * vis.Height / (box.Width * box.Height), 0.0, 1.0);
	}

	private static string Name(Window w)
	{
		return ((object)w).GetType().Name;
	}

	private static string Short(string s, int n)
	{
		s = s.Replace('\n', ' ').Replace('\r', ' ').Trim();
		if (s.Length > n)
		{
			return s.Substring(0, n - 1) + "…";
		}
		return s;
	}

	private static string Label(DependencyObject d)
	{
		string name = ((object)d).GetType().Name;
		if (!(d is FrameworkElement frameworkElement))
		{
			return name;
		}
		string text2;
		if (d is ContentControl { Content: var content })
		{
			if (!(content is string text))
			{
				if (!(content is System.Windows.Controls.TextBlock textBlock))
				{
					goto IL_00b0;
				}
				text2 = textBlock.Text;
			}
			else
			{
				text2 = text;
			}
		}
		else if (d is HeaderedItemsControl headeredItemsControl)
		{
			if (!(headeredItemsControl.Header is string text3))
			{
				goto IL_00b0;
			}
			text2 = text3;
		}
		else if (!(d is System.Windows.Controls.TextBlock textBlock2))
		{
			if (!(d is System.Windows.Controls.TextBox textBox))
			{
				goto IL_00b0;
			}
			text2 = textBox.Text;
		}
		else
		{
			text2 = textBlock2.Text;
		}
		goto IL_00c1;
		IL_00c1:
		string text4 = text2;
		string text5 = (frameworkElement.ToolTip as string) ?? "";
		StringBuilder stringBuilder = new StringBuilder(name);
		if (frameworkElement.Name.Length > 0)
		{
			stringBuilder.Append(' ').Append(frameworkElement.Name);
		}
		if (text4.Trim().Length > 0)
		{
			stringBuilder.Append(" \"").Append(Short(text4, 34)).Append('"');
		}
		else if (text5.Length > 0)
		{
			stringBuilder.Append(" (").Append(Short(text5, 34)).Append(')');
		}
		return stringBuilder.ToString();
		IL_00b0:
		text2 = FirstText(d) ?? "";
		goto IL_00c1;
	}

	private static string? FirstText(DependencyObject d)
	{
		foreach (DependencyObject item in Descendants(d))
		{
			if (item is System.Windows.Controls.TextBlock textBlock && !string.IsNullOrWhiteSpace(textBlock.Text))
			{
				return textBlock.Text;
			}
		}
		return null;
	}

	private static void Save(Grid host, double areaW, double areaH, List<Finding> found, string png)
	{
		//IL_0108: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0167: Unknown result type (might be due to invalid IL or missing references)
		//IL_016c: Unknown result type (might be due to invalid IL or missing references)
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0183: Unknown result type (might be due to invalid IL or missing references)
		//IL_0191: Unknown result type (might be due to invalid IL or missing references)
		//IL_0196: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01de: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(png));
			int num = Math.Max(1, (int)Math.Ceiling(host.ActualWidth));
			int num2 = Math.Max(1, (int)Math.Ceiling(host.ActualHeight));
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num, num2, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(host);
			int num3 = Math.Max((int)areaW, num);
			int num4 = Math.Max((int)areaH, num2);
			double num5 = Math.Max(0.0, (areaW - (double)num) / 2.0);
			double num6 = Math.Max(0.0, (areaH - (double)num2) / 2.0);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawRectangle(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(154, 167, 184), System.Windows.Media.Color.FromRgb(201, 184, 166), 35.0), null, new Rect(0.0, 0.0, (double)num3, (double)num4));
				drawingContext.DrawImage(renderTargetBitmap, new Rect(num5, num6, (double)num, (double)num2));
				System.Windows.Media.Pen pen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(230, byte.MaxValue, 30, 30)), 2.0);
				foreach (Finding item in found)
				{
					Rect val = item.Where;
					if (!val.IsEmpty)
					{
						val = item.Where;
						double num7 = val.X + num5;
						val = item.Where;
						double num8 = val.Y + num6;
						val = item.Where;
						double num9 = Math.Max(4.0, val.Width);
						val = item.Where;
						drawingContext.DrawRectangle(null, pen, new Rect(num7, num8, num9, Math.Max(4.0, val.Height)));
					}
				}
			}
			RenderTargetBitmap renderTargetBitmap2 = new RenderTargetBitmap(num3, num4, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap2.Render(drawingVisual);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap2));
			using FileStream stream = File.Create(png);
			pngBitmapEncoder.Save(stream);
		}
		catch
		{
		}
	}
}
