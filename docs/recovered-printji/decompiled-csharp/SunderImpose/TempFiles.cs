using System;
using System.IO;
using System.Threading.Tasks;

namespace SunderImpose;

public static class TempFiles
{
	public static string Dir
	{
		get
		{
			string text = Path.Combine(Path.GetTempPath(), "SunderAI");
			try
			{
				Directory.CreateDirectory(text);
			}
			catch
			{
			}
			return text;
		}
	}

	public static string In(string name)
	{
		return Path.Combine(Dir, name);
	}

	public static string Work(string prefix, string ext)
	{
		return In($"{prefix}{Environment.ProcessId}_{Guid.NewGuid().ToString("N").Substring(0, 8)}{ext}");
	}

	public static void PurgeWorkFiles()
	{
		PurgeWorkFiles(Environment.ProcessId);
	}

	public static void PurgeWorkFiles(int pid)
	{
		try
		{
			if (!Directory.Exists(Dir))
			{
				return;
			}
			string value = "_" + pid + "_";
			string[] files = Directory.GetFiles(Dir);
			foreach (string path in files)
			{
				string fileName = Path.GetFileName(path);
				if ((fileName.StartsWith("fix_", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("plan_", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("tif_", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("cancel_", StringComparison.OrdinalIgnoreCase)) && fileName.Contains(value, StringComparison.Ordinal))
				{
					try
					{
						File.Delete(path);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	public static void Sweep()
	{
		Task.Run(() =>
		{
			try
			{
				DateTime now = DateTime.UtcNow;
				string[] files;
				if (Directory.Exists(Dir))
				{
					files = Directory.GetFiles(Dir);
					foreach (string path in files)
					{
						string fileName = Path.GetFileName(path);
						TimeSpan maxAge = (fileName.EndsWith(".spool", StringComparison.OrdinalIgnoreCase) ? TimeSpan.FromMinutes(10L) : ((fileName.StartsWith("fix_", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("plan_", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("tif_", StringComparison.OrdinalIgnoreCase)) ? TimeSpan.FromMinutes(30L) : TimeSpan.FromHours(24)));
						Kill(path, maxAge);
					}
				}
				string path2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sunder Impose", "chat_in");
				if (Directory.Exists(path2))
				{
					files = Directory.GetFiles(path2, "*", SearchOption.AllDirectories);
					for (int i = 0; i < files.Length; i++)
					{
						Kill(files[i], TimeSpan.FromDays(7));
					}
				}
				string tempPath = Path.GetTempPath();
				files = new string[11]
				{
					"sunder_vdp_*.png", "sunder_vdp_*.json", "sunder_vdp_*.pdf", "sunder_aifix_*.png", "sunder_pe_img_*.png", "sunder_shot_*.pdf", "sunder_shot_*.csv", "sunder_uishot_sample.pdf", "sunderai_ctx_*.spool", "sunder_face.zip",
					"sunder_sr.zip"
				};
				foreach (string searchPattern in files)
				{
					string[] files2 = Directory.GetFiles(tempPath, searchPattern);
					for (int j = 0; j < files2.Length; j++)
					{
						Kill(files2[j], TimeSpan.FromHours(1));
					}
				}
				void Kill(string path3, TimeSpan timeSpan)
				{
					try
					{
						if (now - File.GetLastWriteTimeUtc(path3) > timeSpan)
						{
							File.Delete(path3);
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
		});
	}
}
