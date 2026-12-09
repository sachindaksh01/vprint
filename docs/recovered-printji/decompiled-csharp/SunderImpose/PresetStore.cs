using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SunderImpose;

public static class PresetStore
{
	private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose");

	internal static string FilePath => Path.Combine(Dir, "presets.json");

	internal static string SeenPath => Path.Combine(Dir, "factory_seen.json");

	private static string FactoryPath => Path.Combine(AppContext.BaseDirectory, "factory_presets.json");

	public static event Action? Changed;

	public static List<Preset> Load()
	{
		List<Preset> list = DataSafety.LoadJson<List<Preset>>(FilePath) ?? new List<Preset>();
		foreach (Preset item in list)
		{
			item.EnsureId();
		}
		return list;
	}

	public static void Save(List<Preset> presets)
	{
		foreach (Preset preset in presets)
		{
			preset.EnsureId();
		}
		DataSafety.SaveJson(FilePath, presets);
		try
		{
			Changed?.Invoke();
		}
		catch
		{
		}
	}

	public static int RestoreFactory()
	{
		try
		{
			if (!File.Exists(FactoryPath))
			{
				return 0;
			}
			List<Preset>? obj = JsonSerializer.Deserialize<List<Preset>>(File.ReadAllText(FactoryPath)) ?? new List<Preset>();
			List<Preset> list = Load();
			HashSet<string> hashSet = DataSafety.LoadJson<HashSet<string>>(SeenPath) ?? new HashSet<string>();
			int num = 0;
			foreach (Preset f in obj)
			{
				if (!string.IsNullOrEmpty(f.Id) && !list.Any((Preset p) => p.Id == f.Id))
				{
					f.Factory = true;
					list.Add(f);
					hashSet.Add(f.Id);
					num++;
				}
			}
			if (num > 0)
			{
				DataSafety.SaveJson(SeenPath, hashSet);
				Save(list);
			}
			return num;
		}
		catch
		{
			return 0;
		}
	}

	public static List<Preset> MergeFactory()
	{
		List<Preset> list = Load();
		try
		{
			if (!File.Exists(FactoryPath))
			{
				return list;
			}
			HashSet<string> hashSet = DataSafety.LoadJson<HashSet<string>>(SeenPath) ?? new HashSet<string>();
			List<Preset>? obj = JsonSerializer.Deserialize<List<Preset>>(File.ReadAllText(FactoryPath)) ?? new List<Preset>();
			bool flag = false;
			foreach (Preset f in obj)
			{
				if (!string.IsNullOrEmpty(f.Id) && !hashSet.Contains(f.Id) && !list.Any((Preset p) => p.Id == f.Id))
				{
					f.Factory = true;
					list.Add(f);
					hashSet.Add(f.Id);
					flag = true;
				}
			}
			if (flag)
			{
				DataSafety.SaveJson(SeenPath, hashSet);
				Save(list);
			}
		}
		catch
		{
		}
		return list;
	}
}
