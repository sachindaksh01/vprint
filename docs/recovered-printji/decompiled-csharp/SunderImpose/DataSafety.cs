using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

internal static class DataSafety
{
	public static T? LoadJson<T>(string path) where T : class
	{
		try
		{
			if (File.Exists(path))
			{
				string text = null;
				for (int i = 0; i < 8; i++)
				{
					if (text != null)
					{
						break;
					}
					try
					{
						text = File.ReadAllText(path);
					}
					catch (IOException)
					{
						Thread.Sleep(120);
					}
					catch (UnauthorizedAccessException)
					{
						Thread.Sleep(120);
					}
				}
				if (text == null)
				{
					try
					{
						string path2 = path + ".bak";
						if (File.Exists(path2))
						{
							return JsonSerializer.Deserialize<T>(File.ReadAllText(path2));
						}
					}
					catch
					{
					}
					return null;
				}
				try
				{
					T val = JsonSerializer.Deserialize<T>(text);
					if (val != null)
					{
						return val;
					}
					Quarantine(path);
				}
				catch (JsonException)
				{
					Quarantine(path);
				}
			}
			string text2 = path + ".bak";
			if (File.Exists(text2))
			{
				try
				{
					T val2 = JsonSerializer.Deserialize<T>(File.ReadAllText(text2));
					if (val2 != null)
					{
						try
						{
							File.Copy(text2, path, overwrite: true);
						}
						catch
						{
						}
						return val2;
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static void SaveJson<T>(string path, T value)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(value, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			if (File.Exists(path))
			{
				try
				{
					File.Copy(path, path + ".bak", overwrite: true);
				}
				catch
				{
				}
			}
			File.Move(text, path, overwrite: true);
		}
		catch
		{
		}
	}

	public static void SaveText(string path, string text)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text2 = path + ".tmp";
			File.WriteAllText(text2, text);
			if (File.Exists(path))
			{
				try
				{
					File.Copy(path, path + ".bak", overwrite: true);
				}
				catch
				{
				}
			}
			File.Move(text2, path, overwrite: true);
		}
		catch
		{
		}
	}

	private static void Quarantine(string path)
	{
		try
		{
			File.Copy(path, path + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"), overwrite: false);
			string? directoryName = Path.GetDirectoryName(path);
			_ = Path.GetFileName(path) + ".bad-";
			foreach (string item in (from f in Directory.GetFiles(directoryName, Path.GetFileName(path) + ".bad-*")
				orderby f descending
				select f).Skip(3))
			{
				try
				{
					File.Delete(item);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}
}
