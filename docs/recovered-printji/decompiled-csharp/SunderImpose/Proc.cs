using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SunderImpose;

internal static class Proc
{
	public static (int ExitCode, string StdOut, string StdErr) Run(string exe, string args, int timeoutMs)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(exe)
			{
				Arguments = args,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return (ExitCode: -1, StdOut: "", StdErr: "process did not start");
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return (ExitCode: -1, StdOut: "", StdErr: "timed out");
			}
			process.WaitForExit();
			return (ExitCode: process.ExitCode, StdOut: task.GetAwaiter().GetResult(), StdErr: task2.GetAwaiter().GetResult());
		}
		catch (Exception ex)
		{
			return (ExitCode: -1, StdOut: "", StdErr: ex.Message);
		}
	}

	public static (int ExitCode, string StdOut, string StdErr) RunWatching(string exe, string args, int timeoutMs, Action<string>? onErrLine, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			ProcessStartInfo startInfo = new ProcessStartInfo(exe)
			{
				Arguments = args,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			};
			Process p = new Process
			{
				StartInfo = startInfo
			};
			try
			{
				StringBuilder so = new StringBuilder();
				StringBuilder se = new StringBuilder();
				p.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
				{
					if (e.Data != null)
					{
						lock (so)
						{
							so.AppendLine(e.Data);
						}
					}
				};
				p.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
				{
					if (e.Data == null)
					{
						return;
					}
					try
					{
						onErrLine?.Invoke(e.Data);
					}
					catch
					{
					}
					lock (se)
					{
						if (se.Length < 16000)
						{
							se.AppendLine(e.Data);
						}
					}
				};
				p.Start();
				p.BeginOutputReadLine();
				p.BeginErrorReadLine();
				using (ct.Register(() =>
				{
					try
					{
						if (!p.HasExited)
						{
							p.Kill(entireProcessTree: true);
						}
					}
					catch
					{
					}
				}))
				{
					if (!p.WaitForExit(timeoutMs))
					{
						try
						{
							p.Kill(entireProcessTree: true);
						}
						catch
						{
						}
						return (ExitCode: -1, StdOut: "", StdErr: "timed out");
					}
					p.WaitForExit();
					if (ct.IsCancellationRequested)
					{
						return (ExitCode: -1, StdOut: "", StdErr: "cancelled");
					}
					return (ExitCode: p.ExitCode, StdOut: so.ToString(), StdErr: se.ToString());
				}
			}
			finally
			{
				if (p != null)
				{
					((IDisposable)p).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			return (ExitCode: -1, StdOut: "", StdErr: ex.Message);
		}
	}
}
