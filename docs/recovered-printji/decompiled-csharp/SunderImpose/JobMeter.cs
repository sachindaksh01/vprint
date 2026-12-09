using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace SunderImpose;

internal sealed class JobMeter
{
	private static readonly object Gate = new object();

	private static readonly List<JobMeter> Active = new List<JobMeter>();

	private static Timer? _sampler;

	public readonly string Module;

	public readonly string Op;

	private FileProps? _file;

	private readonly int _pages;

	private readonly bool _quietUnlessSlow;

	private readonly Stopwatch _sw = Stopwatch.StartNew();

	private TimeSpan _cpuLast;

	private long _wallLast;

	private double _cpuSum;

	private int _cpuN;

	private double _cpuPeak;

	private long _peakMb;

	private int _minFreeMb = int.MaxValue;

	private int _freezeMs;

	private bool _done;

	public int Pages
	{
		get
		{
			FileProps? file = _file;
			if ((object)file == null || file.Pages <= 0)
			{
				return _pages;
			}
			return _file.Pages;
		}
	}

	public TimeSpan Elapsed => _sw.Elapsed;

	public Action? Cancel { get; set; }

	public static JobMeter? Current
	{
		get
		{
			lock (Gate)
			{
				object result;
				if (Active.Count <= 0)
				{
					result = null;
				}
				else
				{
					List<JobMeter> active = Active;
					result = active[active.Count - 1];
				}
				return (JobMeter?)result;
			}
		}
	}

	public static JobMeter[] Running
	{
		get
		{
			lock (Gate)
			{
				return Active.ToArray();
			}
		}
	}

	private JobMeter(string module, string op, FileProps? file, int pages, bool quietUnlessSlow)
	{
		Module = module;
		Op = op;
		_file = file;
		_pages = pages;
		_quietUnlessSlow = quietUnlessSlow;
		try
		{
			using Process process = Process.GetCurrentProcess();
			_cpuLast = process.TotalProcessorTime;
			_peakMb = process.PrivateMemorySize64 >> 20;
		}
		catch
		{
		}
		_wallLast = Stopwatch.GetTimestamp();
		_minFreeMb = Machine.FreeRamMb;
	}

	public static JobMeter Start(string module, string op, FileProps? file = null, int pages = 0, bool quietUnlessSlow = false)
	{
		JobMeter jobMeter = new JobMeter(module, op, file, pages, quietUnlessSlow);
		lock (Gate)
		{
			Active.Add(jobMeter);
			if (_sampler == null)
			{
				_sampler = new Timer((object? _) =>
				{
					SampleAll();
				}, null, 500, 500);
			}
		}
		return jobMeter;
	}

	public static int CancelAll()
	{
		int num = 0;
		JobMeter[] running = Running;
		for (int i = 0; i < running.Length; i++)
		{
			Action cancel = running[i].Cancel;
			if (cancel != null)
			{
				try
				{
					cancel();
					num++;
				}
				catch
				{
				}
			}
		}
		return num;
	}

	private static void SampleAll()
	{
		List<JobMeter> list;
		lock (Gate)
		{
			if (Active.Count == 0)
			{
				_sampler?.Dispose();
				_sampler = null;
				return;
			}
			list = Active.ToList();
		}
		TimeSpan totalProcessorTime;
		long mb;
		try
		{
			using Process process = Process.GetCurrentProcess();
			totalProcessorTime = process.TotalProcessorTime;
			mb = process.PrivateMemorySize64 >> 20;
		}
		catch
		{
			return;
		}
		long timestamp = Stopwatch.GetTimestamp();
		int freeRamMb = Machine.FreeRamMb;
		foreach (JobMeter item in list)
		{
			item.Sample(totalProcessorTime, timestamp, mb, freeRamMb);
		}
	}

	private void Sample(TimeSpan cpu, long wall, long mb, int free)
	{
		lock (this)
		{
			double num = (double)(wall - _wallLast) * 1000.0 / (double)Stopwatch.Frequency;
			if (num > 50.0)
			{
				double value = (cpu - _cpuLast).TotalMilliseconds / (num * (double)Math.Max(1, Environment.ProcessorCount)) * 100.0;
				value = Math.Clamp(value, 0.0, 100.0);
				_cpuSum += value;
				_cpuN++;
				_cpuPeak = Math.Max(_cpuPeak, value);
				_cpuLast = cpu;
				_wallLast = wall;
			}
			_peakMb = Math.Max(_peakMb, mb);
			_minFreeMb = Math.Min(_minFreeMb, free);
		}
	}

	public void Describe(FileProps? file)
	{
		if ((object)file != null)
		{
			_file = file;
		}
	}

	internal void AddFreeze(int ms)
	{
		lock (this)
		{
			_freezeMs = Math.Max(_freezeMs, ms);
		}
	}

	public void Finish(bool ok, string err = "", int outPages = 0, double outMb = 0.0, string detail = "")
	{
		lock (Gate)
		{
			Active.Remove(this);
		}
		if (_done)
		{
			return;
		}
		_done = true;
		long elapsedMilliseconds = _sw.ElapsedMilliseconds;
		try
		{
			TimeSpan totalProcessorTime;
			long mb;
			using (Process process = Process.GetCurrentProcess())
			{
				totalProcessorTime = process.TotalProcessorTime;
				mb = process.PrivateMemorySize64 >> 20;
			}
			Sample(totalProcessorTime, Stopwatch.GetTimestamp(), mb, Machine.FreeRamMb);
		}
		catch
		{
		}
		if (!(_quietUnlessSlow & ok) || elapsedMilliseconds >= 1500 || _freezeMs != 0)
		{
			double a;
			double cpuPeak;
			long peakMb;
			int min_free_mb;
			int freezeMs;
			lock (this)
			{
				a = ((_cpuN > 0) ? (_cpuSum / (double)_cpuN) : 0.0);
				cpuPeak = _cpuPeak;
				peakMb = _peakMb;
				min_free_mb = ((_minFreeMb != int.MaxValue) ? _minFreeMb : 0);
				freezeMs = _freezeMs;
			}
			FileProps file = _file;
			Telemetry.Data("job", Module, new
			{
				op = Op,
				file_id = (file?.Id ?? ""),
				file_kind = (file?.Kind ?? ""),
				pages = Pages,
				size_mb = (file?.SizeMb ?? 0.0),
				page_w_mm = (file?.PageWmm ?? 0),
				page_h_mm = (file?.PageHmm ?? 0),
				mixed_sizes = (file?.Mixed ?? false),
				pdf_ver = (file?.PdfVer ?? ""),
				producer = (file?.Producer ?? ""),
				encrypted = (file?.Encrypted ?? false),
				ms = elapsedMilliseconds,
				peak_ram_mb = peakMb,
				cpu_avg = (int)Math.Round(a),
				cpu_peak = (int)Math.Round(cpuPeak),
				min_free_mb = min_free_mb,
				freeze_ms = freezeMs,
				ok = ok,
				err = PrivacyGuard.Clean(err, 190),
				out_pages = outPages,
				out_mb = Math.Round(outMb, 1),
				detail = PrivacyGuard.Clean(detail, 120)
			});
		}
	}
}
