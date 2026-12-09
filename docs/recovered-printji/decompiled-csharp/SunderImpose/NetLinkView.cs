using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SunderImpose;

public static class NetLinkView
{
	private static readonly SolidColorBrush LinkBlue = new SolidColorBrush(Color.FromRgb(194, 65, 12));

	private static readonly SolidColorBrush Muted = new SolidColorBrush(Color.FromRgb(107, 120, 144));

	public static UIElement Build(Window owner, string path, string name, Action<string>? toast = null, bool compact = false)
	{
		bool hi = HelpText.Hi;
		if (string.IsNullOrEmpty(name))
		{
			name = Path.GetFileName(path);
		}
		bool flag = ChatHub.IsDangerous(name);
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = new TextBlock
		{
			FontSize = (compact ? 12.0 : 12.5),
			TextWrapping = TextWrapping.Wrap,
			ToolTip = path
		};
		textBlock.Inlines.Add(new Run("\ud83d\udd17 "));
		if (flag)
		{
			textBlock.Inlines.Add(new Run(name)
			{
				FontWeight = FontWeights.SemiBold
			});
		}
		else
		{
			Hyperlink link = new Hyperlink(new Run(name))
			{
				Foreground = LinkBlue,
				FontWeight = FontWeights.SemiBold,
				TextDecorations = null,
				Cursor = Cursors.Hand
			};
			link.MouseEnter += (object _, MouseEventArgs _) =>
			{
				link.TextDecorations = TextDecorations.Underline;
			};
			link.MouseLeave += (object _, MouseEventArgs _) =>
			{
				link.TextDecorations = null;
			};
			link.Click += (object _, RoutedEventArgs _) =>
			{
				Open(owner, path);
			};
			textBlock.Inlines.Add(link);
		}
		stackPanel.Children.Add(textBlock);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, compact ? 3 : 5, 0.0, 0.0)
		};
		stackPanel2.Children.Add(Act(hi ? "फ\u093c\u094bल\u094dडर म\u0947\u0902 द\u093fख\u093eए\u0901" : "Show in folder", () =>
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
		}));
		stackPanel2.Children.Add(Act(hi ? "पत\u093e क\u0949प\u0940 कर\u0947\u0902" : "Copy path", () =>
		{
			try
			{
				Clipboard.SetText(path);
				toast?.Invoke(hi ? "पत\u093e क\u0949प\u0940 ह\u094b गय\u093e" : "Path copied");
			}
			catch
			{
			}
		}));
		stackPanel.Children.Add(stackPanel2);
		if (flag)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = (hi ? "⚠ यह प\u094dर\u094bग\u094dर\u093eम-ट\u093eइप फ\u093c\u093eइल ह\u0948 — यह\u093e\u0901 स\u0947 नह\u0940\u0902 ख\u0941ल\u0947ग\u0940। भर\u094bस\u093e ह\u094b तभ\u0940 फ\u093c\u094bल\u094dडर स\u0947 चल\u093eए\u0901।" : "⚠ Program-type file — it will not open from here. Run it from the folder only if you trust it."),
				FontSize = 10.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				Foreground = new SolidColorBrush(Color.FromRgb(176, 42, 42))
			});
		}
		return stackPanel;
		static TextBlock Act(string text, Action run)
		{
			TextBlock textBlock2 = new TextBlock
			{
				FontSize = 11.0,
				Foreground = Muted,
				Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
				Cursor = Cursors.Hand
			};
			Hyperlink hyperlink = new Hyperlink(new Run(text))
			{
				Foreground = Muted,
				TextDecorations = null
			};
			hyperlink.Click += (object _, RoutedEventArgs _) =>
			{
				run();
			};
			textBlock2.Inlines.Add(hyperlink);
			return textBlock2;
		}
	}

	public static async void Open(Window owner, string path)
	{
		bool hi = HelpText.Hi;
		bool flag;
		try
		{
			flag = await Task.Run(() => File.Exists(path));
		}
		catch
		{
			flag = false;
		}
		if (!flag)
		{
			PromptWindow.Info(owner, hi ? "फ\u093c\u093eइल नह\u0940\u0902 म\u093fल\u0940" : "File not there", (hi ? "यह फ\u093c\u093eइल अब इस जगह नह\u0940\u0902 ह\u0948, य\u093e यह PC उस फ\u093c\u094bल\u094dडर तक नह\u0940\u0902 पह\u0941\u0901च सकत\u093e:\n\n" : "That file is not there any more, or this PC cannot reach that folder:\n\n") + path);
			return;
		}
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
}
