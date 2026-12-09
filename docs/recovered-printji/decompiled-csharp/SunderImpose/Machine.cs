using System;
using System.Runtime.InteropServices;

namespace SunderImpose;

internal static class Machine
{
	private struct MEMORYSTATUSEX
	{
		public uint dwLength;

		public uint dwMemoryLoad;

		public ulong ullTotalPhys;

		public ulong ullAvailPhys;

		public ulong ullTotalPageFile;

		public ulong ullAvailPageFile;

		public ulong ullTotalVirtual;

		public ulong ullAvailVirtual;

		public ulong ullAvailExtendedVirtual;
	}

	internal static bool? ForceTight;

	public static int TotalRamMb => (int)(Mem().Total >> 20);

	public static int FreeRamMb => (int)(Mem().Avail >> 20);

	public static bool Tight
	{
		get
		{
			if (TotalRamMb > 6144)
			{
				return FreeRamMb < 1200;
			}
			return true;
		}
	}

	public static bool IsTight => ForceTight ?? Tight;

	public static int ThumbCacheMax
	{
		get
		{
			if (!IsTight)
			{
				return 240;
			}
			return 100;
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

	private static (ulong Total, ulong Avail) Mem()
	{
		MEMORYSTATUSEX m = new MEMORYSTATUSEX
		{
			dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>()
		};
		if (!GlobalMemoryStatusEx(ref m))
		{
			return (Total: 8589934592uL, Avail: 4294967296uL);
		}
		return (Total: m.ullTotalPhys, Avail: m.ullAvailPhys);
	}

	public static double PreviewDpi(double canvasWpt, double canvasHpt, double wanted = 120.0)
	{
		double num = Math.Max(1.0, canvasWpt / 72.0);
		double num2 = Math.Max(1.0, canvasHpt / 72.0);
		double num3 = (IsTight ? 6000000.0 : 14000000.0);
		double d = Math.Min(IsTight ? Math.Min(wanted, 96.0) : wanted, Math.Sqrt(num3 / (num * num2)));
		return Math.Max(36.0, Math.Floor(d));
	}

	public static string OutOfMemoryText(string what)
	{
		return $"This PC ran short of memory while {what} ({FreeRamMb:N0} MB free of {(double)TotalRamMb / 1024.0:0.#} GB). " + "Close other programs (Chrome, CorelDRAW) and try again — or split the file with PDF Tools and work on it in parts.";
	}
}
