using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace SunderImpose;

internal static class PrintDeskService
{
	private static CancellationTokenSource? _cts;

	private static int _lastMax;

	public static List<PdJob> Jobs { get; private set; } = new List<PdJob>();

	public static PdShop? Shop { get; private set; }

	public static string Error { get; private set; } = "";

	public static bool Running => _cts != null;

	public static int Waiting => Enumerable.Count(Jobs, (PdJob j) => j.Status == "waiting");

	public static event Action? Changed;

	public static event Action<PdJob>? Arrived;

	public static void StartIfWanted()
	{
		try
		{
			if (PrintDesk.Allowed && PdLocal.Load().Listen)
			{
				Start();
			}
		}
		catch
		{
		}
	}

	public static void Start()
	{
		if (_cts != null)
		{
			return;
		}
		CancellationTokenSource cts = (_cts = new CancellationTokenSource());
		_lastMax = -1;
		Task.Run(async () =>
		{
			while (!cts.IsCancellationRequested)
			{
				await PollOnce(cts.Token);
				try
				{
					await Task.Delay(6000, cts.Token);
				}
				catch
				{
					break;
				}
			}
		});
	}

	public static void Stop()
	{
		try
		{
			_cts?.Cancel();
		}
		catch
		{
		}
		_cts = null;
	}

	public static async Task PollOnce(CancellationToken ct = default(CancellationToken))
	{
		var (pdShop, list, error) = await PrintDesk.ListAsync(ct);
		if (ct.IsCancellationRequested)
		{
			return;
		}
		Error = error;
		if (list != null)
		{
			Dictionary<int, string> dictionary = (from f in Jobs.SelectMany((PdJob pdJob) => pdJob.Files)
				where f.Printer.Length > 0
				select f).ToDictionary((PdFile f) => f.Id, (PdFile f) => f.Printer);
			foreach (PdFile item in list.SelectMany((PdJob pdJob) => pdJob.Files))
			{
				if (dictionary.TryGetValue(item.Id, out var value))
				{
					item.Printer = value;
				}
			}
			List<PdJob> obj = ((_lastMax < 0) ? new List<PdJob>() : list.Where((PdJob pdJob) => pdJob.Status == "waiting" && pdJob.Id > _lastMax).ToList());
			_lastMax = Math.Max((_lastMax >= 0) ? _lastMax : 0, (list.Count != 0) ? list.Max((PdJob pdJob) => pdJob.Id) : 0);
			Jobs = list;
			Shop = pdShop ?? Shop;
			foreach (PdJob j in obj)
			{
				Ui(() =>
				{
					Arrived?.Invoke(j);
				});
			}
		}
		Ui(() =>
		{
			Changed?.Invoke();
		});
	}

	private static void Ui(Action a)
	{
		try
		{
			Application current = Application.Current;
			if (current != null)
			{
				((DispatcherObject)current).Dispatcher.BeginInvoke((Delegate)a, Array.Empty<object>());
			}
		}
		catch
		{
		}
	}
}
