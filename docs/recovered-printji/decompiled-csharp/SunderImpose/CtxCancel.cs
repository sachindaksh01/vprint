using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

internal static class CtxCancel
{
	public sealed class CleanupJob
	{
		public int Pid { get; set; }

		public DateTime SinceUtc { get; set; }

		public List<string> Outputs { get; set; } = new List<string>();

		public List<string> Inputs { get; set; } = new List<string>();
	}

	private static readonly object Gate = new object();

	private static readonly List<string> _made = new List<string>();

	private static DateTime _sinceUtc = DateTime.UtcNow;

	public static List<string> Made
	{
		get
		{
			lock (Gate)
			{
				return _made.ToList();
			}
		}
	}

	public static void Begin()
	{
		lock (Gate)
		{
			_made.Clear();
			_sinceUtc = DateTime.UtcNow;
		}
	}

	public static void Note(string path)
	{
		try
		{
			if (string.IsNullOrEmpty(path) || File.Exists(path))
			{
				return;
			}
			lock (Gate)
			{
				if (!_made.Contains(path, StringComparer.OrdinalIgnoreCase))
				{
					_made.Add(path);
				}
			}
		}
		catch
		{
		}
	}

	public static void StopNow(IReadOnlyCollection<string> inputs)
	{
		int processId = Environment.ProcessId;
		try
		{
			KillChildren(processId);
		}
		catch
		{
		}
		try
		{
			string text = TempFiles.Work("cancel_", ".json");
			File.WriteAllText(text, JsonSerializer.Serialize(new CleanupJob
			{
				Pid = processId,
				SinceUtc = _sinceUtc,
				Outputs = Made,
				Inputs = inputs.ToList()
			}));
			Process.Start(new ProcessStartInfo(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SunderImpose.exe"), "--ctx-cleanup \"" + text + "\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			});
		}
		catch
		{
		}
		Environment.Exit(0);
	}

	public static int KillChildren(int rootPid)
	{
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process"))
		{
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				try
				{
					dictionary[Convert.ToInt32(item["ProcessId"])] = Convert.ToInt32(item["ParentProcessId"]);
				}
				catch
				{
				}
			}
		}
		int num = 0;
		foreach (KeyValuePair<int, int> item2 in dictionary.Where((KeyValuePair<int, int> kv) => kv.Value == rootPid && kv.Key != rootPid))
		{
			try
			{
				using Process process = Process.GetProcessById(item2.Key);
				if (!(process.StartTime < Process.GetCurrentProcess().StartTime) || rootPid != Environment.ProcessId)
				{
					process.Kill(entireProcessTree: true);
					num++;
				}
			}
			catch
			{
			}
		}
		return num;
	}

	public static int RunCleanup(string listFile)
	{
		CleanupJob cleanupJob = null;
		try
		{
			cleanupJob = JsonSerializer.Deserialize<CleanupJob>(File.ReadAllText(listFile));
		}
		catch
		{
		}
		if (cleanupJob == null)
		{
			return 1;
		}
		int result = Clean(cleanupJob, 90000);
		TempFiles.PurgeWorkFiles(cleanupJob.Pid);
		try
		{
			File.Delete(listFile);
		}
		catch
		{
		}
		return result;
	}

	internal static int Clean(CleanupJob job, int maxWaitMs)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			using Process process = Process.GetProcessById(job.Pid);
			process.WaitForExit(Math.Max(1000, maxWaitMs / 2));
		}
		catch
		{
		}
		HashSet<string> inputs = new HashSet<string>(job.Inputs.Select(Full), StringComparer.OrdinalIgnoreCase);
		DateTime notBefore = job.SinceUtc.AddMinutes(-15.0);
		List<string> list = job.Outputs.Where((string o) => !string.IsNullOrWhiteSpace(o) && !inputs.Contains(Full(o))).ToList();
		while (true)
		{
			list = list.Where((string o) =>
			{
				try
				{
					if (!File.Exists(o))
					{
						return false;
					}
					if (File.GetCreationTimeUtc(o) < notBefore)
					{
						return false;
					}
					File.Delete(o);
					return File.Exists(o);
				}
				catch
				{
					return true;
				}
			}).ToList();
			if (list.Count == 0 || stopwatch.ElapsedMilliseconds > maxWaitMs)
			{
				break;
			}
			Thread.Sleep(500);
		}
		return list.Count;
	}

	private static string Full(string p)
	{
		try
		{
			return Path.GetFullPath(p);
		}
		catch
		{
			return p;
		}
	}
}
