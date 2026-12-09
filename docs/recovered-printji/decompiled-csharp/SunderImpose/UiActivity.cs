using System;
using System.Diagnostics;
using System.IO;

namespace SunderImpose;

internal static class UiActivity
{
	public readonly struct Scope : IDisposable
	{
		private readonly string _prev;

		private readonly string _what;

		internal Scope(string prev, string what)
		{
			_prev = prev;
			_what = what;
		}

		public void Dispose()
		{
			_last = _what;
			_now = _prev;
		}
	}

	private static volatile string _now = "";

	private static volatile string _last = "";

	public static string Now => _now;

	public static string Last => _last;

	public static void Set(string what)
	{
		if (_now.Length > 0)
		{
			_last = _now;
		}
		_now = what;
	}

	public static Scope Mark(string what)
	{
		string now = _now;
		_now = what;
		return new Scope(now, what);
	}

	public static void Step(string what, Action work)
	{
		using (Mark("start." + what))
		{
			long timestamp = Stopwatch.GetTimestamp();
			work();
			if (Environment.GetEnvironmentVariable("SUNDER_START_TIMING") == "1")
			{
				try
				{
					File.AppendAllText(Path.Combine(Path.GetTempPath(), "printji_start_timing.txt"), $"{what} {Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds:0} ms{Environment.NewLine}");
					return;
				}
				catch
				{
					return;
				}
			}
		}
	}
}
