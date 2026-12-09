using System;
using System.IO;

namespace SunderImpose;

public static class AppSettingsStore
{
	private static string? _dirOverride;

	private static string Dir => _dirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");

	internal static string FilePath => Path.Combine(Dir, "settings.json");

	public static event Action? Changed;

	internal static void UseFolder(string dir)
	{
		_dirOverride = dir;
	}

	public static AppSettings Load()
	{
		return DataSafety.LoadJson<AppSettings>(FilePath) ?? new AppSettings();
	}

	public static void Save(AppSettings s)
	{
		DataSafety.SaveJson(FilePath, s);
		try
		{
			Changed?.Invoke();
		}
		catch
		{
		}
	}
}
