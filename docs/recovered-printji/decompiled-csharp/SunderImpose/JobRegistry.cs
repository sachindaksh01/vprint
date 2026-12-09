using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SunderImpose;

internal static class JobRegistry
{
	public sealed class Job
	{
		public int Pid { get; set; }

		public string Title { get; set; } = "";

		public string Detail { get; set; } = "";

		public string Status { get; set; } = "running";

		public string StartedUtc { get; set; } = "";

		public string Age
		{
			get
			{
				if (!DateTime.TryParse(StartedUtc, null, DateTimeStyles.RoundtripKind, out var result))
				{
					return "";
				}
				int num = Math.Max(0, (int)(DateTime.UtcNow - result).TotalSeconds);
				if (num >= 60)
				{
					return num / 60 + "m " + num % 60 + "s";
				}
				return num + "s";
			}
		}
	}

	private static string Dir
	{
		get
		{
			string text = Path.Combine(TempFiles.Dir, "jobs");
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

	private static string MyFile => Path.Combine(Dir, Environment.ProcessId + ".json");

	public static void Start(string title, string detail)
	{
		try
		{
			Write(new Job
			{
				Pid = Environment.ProcessId,
				Title = title,
				Detail = detail,
				Status = "running",
				StartedUtc = DateTime.UtcNow.ToString("o")
			});
		}
		catch
		{
		}
	}

	public static void Update(string? status = null, string? detail = null)
	{
		try
		{
			Job job = Read(MyFile);
			if (job != null)
			{
				if (status != null)
				{
					job.Status = status;
				}
				if (detail != null)
				{
					job.Detail = detail;
				}
				Write(job);
			}
		}
		catch
		{
		}
	}

	public static void Finish()
	{
		try
		{
			if (File.Exists(MyFile))
			{
				File.Delete(MyFile);
			}
		}
		catch
		{
		}
	}

	public static List<Job> Active()
	{
		List<Job> list = new List<Job>();
		try
		{
			string[] files = Directory.GetFiles(Dir, "*.json");
			foreach (string path in files)
			{
				Job job = Read(path);
				if (job == null || !IsAlive(job.Pid))
				{
					try
					{
						File.Delete(path);
					}
					catch
					{
					}
				}
				else
				{
					list.Add(job);
				}
			}
		}
		catch
		{
		}
		return list.OrderBy((Job j) => j.StartedUtc, StringComparer.Ordinal).ToList();
	}

	public static List<Job> Others()
	{
		return (from j in Active()
			where j.Pid != Environment.ProcessId
			select j).ToList();
	}

	private static bool IsAlive(int pid)
	{
		try
		{
			using Process process = Process.GetProcessById(pid);
			return !process.HasExited && process.ProcessName.StartsWith("SunderImpose", StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static Job? Read(string path)
	{
		try
		{
			return JsonSerializer.Deserialize<Job>(File.ReadAllText(path));
		}
		catch
		{
			return null;
		}
	}

	private static void Write(Job j)
	{
		try
		{
			File.WriteAllText(Path.Combine(Dir, j.Pid + ".json"), JsonSerializer.Serialize(j));
		}
		catch
		{
		}
	}
}
