using System;
using System.Runtime.InteropServices;

namespace SunderImpose;

internal static class UiClock
{
	internal static Func<long, long>? TestAdjust;

	public static long UnbiasedMs
	{
		get
		{
			long realMs = RealMs;
			return TestAdjust?.Invoke(realMs) ?? realMs;
		}
	}

	internal static long RealMs
	{
		get
		{
			try
			{
				if (QueryUnbiasedInterruptTime(out var time100ns))
				{
					return (long)(time100ns / 10000);
				}
			}
			catch
			{
			}
			return Environment.TickCount64;
		}
	}

	[DllImport("kernel32.dll")]
	private static extern bool QueryUnbiasedInterruptTime(out ulong time100ns);
}
