using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SunderImpose;

internal static class PcSpecs
{
	internal sealed record Specs(string Cpu, int Cores, int Threads, int RamMb, string Gpu, int GpuMb, string Disk, int DiskFreeGb, int TempFreeGb, string Os, string Screen, string Dotnet);

	private struct STORAGE_PROPERTY_QUERY
	{
		public int PropertyId;

		public int QueryType;

		public byte AdditionalParameters;
	}

	private struct DEVICE_SEEK_PENALTY_DESCRIPTOR
	{
		public uint Version;

		public uint Size;

		[MarshalAs(UnmanagedType.U1)]
		public bool IncursSeekPenalty;
	}

	public static Specs Read()
	{
		(string Name, int Mb) tuple = Gpu();
		string item = tuple.Name;
		int item2 = tuple.Mb;
		string text = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
		string root = Path.GetPathRoot(Path.GetTempPath()) ?? text;
		return new Specs(PrivacyGuard.Clean(Reg("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "ProcessorNameString") ?? "", 120), PhysicalCores(), Environment.ProcessorCount, Machine.TotalRamMb, PrivacyGuard.Clean(item, 120), item2, DiskKind(text), FreeGb(text), FreeGb(root), OsText(), ScreenText(), Environment.Version.ToString());
	}

	public static void SendIfChanged()
	{
		Task.Run(() =>
		{
			try
			{
				Specs specs = Read();
				string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{specs.Cpu}|{specs.Cores}|{specs.Threads}|{specs.RamMb}|{specs.Gpu}|{specs.GpuMb}|{specs.Disk}|{specs.Os}|{specs.Screen}|{specs.Dotnet}|{specs.DiskFreeGb / 10}")));
				if (Telemetry.Enabled)
				{
					var (text2, dateTime) = TelemetryState.Specs;
					if (!(text2 == text) || !((DateTime.UtcNow - dateTime).TotalDays < 7.0))
					{
						Telemetry.Data("specs", "", new
						{
							cpu = specs.Cpu,
							cores = specs.Cores,
							threads = specs.Threads,
							ram_mb = specs.RamMb,
							gpu = specs.Gpu,
							gpu_mb = specs.GpuMb,
							disk = specs.Disk,
							disk_free_gb = specs.DiskFreeGb,
							temp_free_gb = specs.TempFreeGb,
							os = specs.Os,
							screen = specs.Screen,
							dotnet = specs.Dotnet
						});
						TelemetryState.SpecsSent(text);
					}
				}
			}
			catch
			{
			}
		});
	}

	private static string? Reg(string key, string name)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(key);
			return registryKey?.GetValue(name)?.ToString()?.Trim();
		}
		catch
		{
			return null;
		}
	}

	private static (string Name, int Mb) Gpu()
	{
		string item = "";
		long num = -1L;
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
			if (registryKey == null)
			{
				return (Name: "", Mb: 0);
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				if (text.Length != 4 || !int.TryParse(text, out var _))
				{
					continue;
				}
				using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
				string text2 = registryKey2?.GetValue("DriverDesc")?.ToString() ?? "";
				if (text2.Length != 0)
				{
					long num2 = 0L;
					object obj = registryKey2?.GetValue("HardwareInformation.qwMemorySize");
					object obj2 = registryKey2?.GetValue("HardwareInformation.MemorySize");
					if (obj is long num3)
					{
						num2 = num3;
					}
					else if (obj is byte[] array && array.Length >= 8)
					{
						num2 = BitConverter.ToInt64(array, 0);
					}
					else if (obj2 is int num4)
					{
						num2 = (uint)num4;
					}
					else if (obj2 is byte[] array2 && array2.Length >= 4)
					{
						num2 = BitConverter.ToUInt32(array2, 0);
					}
					if (num2 > num)
					{
						item = text2;
						num = num2;
					}
				}
			}
		}
		catch
		{
		}
		return (Name: item, Mb: (int)((num > 0) ? (num >> 20) : 0));
	}

	private static int FreeGb(string root)
	{
		try
		{
			return (int)(new DriveInfo(root).AvailableFreeSpace >> 30);
		}
		catch
		{
			return 0;
		}
	}

	private static string OsText()
	{
		string text = Reg("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "CurrentBuild") ?? "";
		string value = Reg("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "DisplayVersion") ?? "";
		string value2 = Reg("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "EditionID") ?? "";
		string value3 = ((int.TryParse(text, out var result) && result >= 22000) ? "Windows 11" : "Windows 10");
		return PrivacyGuard.Clean($"{value3} {value2} {value} ({text})".Replace("  ", " "), 80);
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int n);

	[DllImport("user32.dll")]
	private static extern uint GetDpiForSystem();

	private static string ScreenText()
	{
		try
		{
			int systemMetrics = GetSystemMetrics(0);
			int systemMetrics2 = GetSystemMetrics(1);
			uint dpiForSystem = GetDpiForSystem();
			return $"{systemMetrics}x{systemMetrics2} @{Math.Round((double)dpiForSystem / 96.0 * 100.0)}%";
		}
		catch
		{
			return "";
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetLogicalProcessorInformation(nint buffer, ref uint length);

	private static int PhysicalCores()
	{
		try
		{
			uint length = 0u;
			GetLogicalProcessorInformation(IntPtr.Zero, ref length);
			if (length == 0)
			{
				return 0;
			}
			nint num = Marshal.AllocHGlobal((int)length);
			try
			{
				if (!GetLogicalProcessorInformation(num, ref length))
				{
					return 0;
				}
				int num2 = ((IntPtr.Size == 8) ? 32 : 24);
				int num3 = 0;
				for (int i = 0; i + num2 <= length; i += num2)
				{
					if (Marshal.ReadInt32(num, i + IntPtr.Size) == 0)
					{
						num3++;
					}
				}
				return num3;
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch
		{
			return 0;
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sec, uint disp, uint flags, nint template);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref STORAGE_PROPERTY_QUERY inBuf, int inSize, out DEVICE_SEEK_PENALTY_DESCRIPTOR outBuf, int outSize, out uint returned, nint overlapped);

	private static string DiskKind(string root)
	{
		try
		{
			using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\" + root.TrimEnd('\\'), 0u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (safeFileHandle.IsInvalid)
			{
				return "unknown";
			}
			STORAGE_PROPERTY_QUERY inBuf = new STORAGE_PROPERTY_QUERY
			{
				PropertyId = 7,
				QueryType = 0
			};
			if (!DeviceIoControl(safeFileHandle, 2954240u, ref inBuf, Marshal.SizeOf<STORAGE_PROPERTY_QUERY>(), out var outBuf, Marshal.SizeOf<DEVICE_SEEK_PENALTY_DESCRIPTOR>(), out var _, IntPtr.Zero))
			{
				return "unknown";
			}
			return outBuf.IncursSeekPenalty ? "hdd" : "ssd";
		}
		catch
		{
			return "unknown";
		}
	}
}
