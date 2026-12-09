using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace SunderImpose;

public sealed class HelpDot : Wpf.Ui.Controls.Button
{
	public static readonly DependencyProperty TopicProperty = DependencyProperty.Register("Topic", typeof(string), typeof(HelpDot), new PropertyMetadata((object)""));

	public string Topic
	{
		get
		{
			return (string)((DependencyObject)this).GetValue(TopicProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(TopicProperty, (object)value);
		}
	}

	public HelpDot()
	{
		try
		{
			Style = (Style)Application.Current.FindResource("HelpDot");
		}
		catch
		{
		}
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Refresh();
			HelpText.LangChanged += Refresh;
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			HelpText.LangChanged -= Refresh;
		};
		Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				HelpWindow.Open(Window.GetWindow((DependencyObject)(object)this), Topic);
			}
			catch
			{
			}
		};
	}

	private void Refresh()
	{
		HelpTopic helpTopic = HelpContent.Find(Topic);
		string text;
		if ((object)helpTopic == null)
		{
			text = "";
		}
		else
		{
			text = (HelpText.Hi ? helpTopic.TitleHi : helpTopic.TitleEn);
		}
		ToolTip = HelpText.T("How to use", "क\u0948स\u0947 इस\u094dत\u0947म\u093eल कर\u0947\u0902") + ((text.Length > 0) ? (" — " + text) : "");
		ToolTipService.SetInitialShowDelay((DependencyObject)(object)this, 200);
	}

	static HelpDot()
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected Obj, but got Unknown
	}
}
