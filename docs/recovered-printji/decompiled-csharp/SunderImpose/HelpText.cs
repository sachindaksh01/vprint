using System;
using System.Windows;
using System.Windows.Controls;

namespace SunderImpose;

public static class HelpText
{
	private static string? _lang;

	public static string Lang
	{
		get
		{
			if (_lang == null)
			{
				_lang = ((AppSettingsStore.Load().HelpLang == "hi") ? "hi" : "en");
			}
			return _lang;
		}
		set
		{
			string text = ((value == "hi") ? "hi" : "en");
			if (_lang == text)
			{
				return;
			}
			_lang = text;
			try
			{
				AppSettings appSettings = AppSettingsStore.Load();
				appSettings.HelpLang = text;
				AppSettingsStore.Save(appSettings);
			}
			catch
			{
			}
			try
			{
				LangChanged?.Invoke();
			}
			catch
			{
			}
		}
	}

	public static bool Hi => Lang == "hi";

	public static event Action? LangChanged;

	public static void Override(string lang)
	{
		_lang = ((lang == "hi") ? "hi" : "en");
		try
		{
			LangChanged?.Invoke();
		}
		catch
		{
		}
	}

	public static string T(string en, string hi)
	{
		if (!Hi)
		{
			return en;
		}
		return hi;
	}

	public static void ApplyTips(DependencyObject root, string scope)
	{
		try
		{
			Walk(root, scope);
		}
		catch
		{
		}
	}

	private static void Walk(DependencyObject node, string scope)
	{
		if (node is FrameworkElement frameworkElement && !(frameworkElement is HelpDot) && frameworkElement.Name.Length > 0 && (HelpContent.Tips.TryGetValue(scope + "." + frameworkElement.Name, out (string, string) value) || HelpContent.Tips.TryGetValue(frameworkElement.Name, out value)))
		{
			frameworkElement.ToolTip = T(value.Item1, value.Item2);
			ToolTipService.SetShowDuration((DependencyObject)(object)frameworkElement, 30000);
			ToolTipService.SetInitialShowDelay((DependencyObject)(object)frameworkElement, 350);
		}
		foreach (object child in LogicalTreeHelper.GetChildren(node))
		{
			DependencyObject val = (DependencyObject)((child is DependencyObject) ? child : null);
			if (val != null)
			{
				Walk(val, scope);
			}
		}
	}
}
