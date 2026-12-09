using System;
using System.Threading;

namespace SunderImpose;

public static class ShellHandshake
{
	public static void SignalReady()
	{
		try
		{
			string[] commandLineArgs = Environment.GetCommandLineArgs();
			for (int i = 0; i < commandLineArgs.Length - 1; i++)
			{
				if (string.Equals(commandLineArgs[i], "--health", StringComparison.OrdinalIgnoreCase))
				{
					if (EventWaitHandle.TryOpenExisting(commandLineArgs[i + 1], out EventWaitHandle result))
					{
						result.Set();
						result.Dispose();
					}
					break;
				}
			}
		}
		catch
		{
		}
	}
}
