using System;
using System.Collections.Generic;

namespace SunderImpose;

public sealed class LaunchArgs
{
	public string? HealthEvent { get; private set; }

	public bool Tray { get; private set; }

	public int AfterStopPid { get; private set; }

	public string AfterStopModule { get; private set; } = "home";

	public string[] Payload { get; private set; } = Array.Empty<string>();

	public bool IsPlain => Payload.Length == 0;

	public static LaunchArgs Parse(string[] args)
	{
		LaunchArgs launchArgs = new LaunchArgs();
		List<string> list = new List<string>();
		for (int i = 0; i < args.Length; i++)
		{
			string text = args[i];
			int result;
			if (text.Equals("--health", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
			{
				launchArgs.HealthEvent = args[++i];
			}
			else if (text.Equals("--after-stop", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out result) && result > 0)
			{
				launchArgs.AfterStopPid = result;
				i++;
				if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
				{
					launchArgs.AfterStopModule = args[++i];
				}
			}
			else if (text.Equals("--tray", StringComparison.OrdinalIgnoreCase))
			{
				launchArgs.Tray = true;
			}
			else
			{
				list.Add(text);
			}
		}
		launchArgs.Payload = list.ToArray();
		return launchArgs;
	}
}
