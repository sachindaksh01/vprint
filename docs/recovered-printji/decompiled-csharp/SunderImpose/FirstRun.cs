using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace SunderImpose;

internal static class FirstRun
{
	private static int _running;

	public static void FetchEngineQuietly(MainWindow main)
	{
		if (VdpEngine.IsAvailable || Interlocked.Exchange(ref _running, 1) == 1)
		{
			return;
		}
		Task.Run(async () =>
		{
			_ = 2;
			try
			{
				Progress<string> say = new Progress<string>((string t) =>
				{
					((DispatcherObject)main).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
					{
						main.SetQuietStatus(t);
					}), Array.Empty<object>());
				});
				Progress<double> pct = new Progress<double>((double f) =>
				{
					((DispatcherObject)main).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
					{
						main.SetQuietStatus($"Getting the print engine ({f * 100.0:0} %) — you can keep working");
					}), Array.Empty<object>());
				});
				await Task.Delay(4000);
				(bool Ok, string Message) r = await VdpEngine.EnsureEngineAsync(say, force: false, default, pct);
				await ((DispatcherObject)main).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
				{
					main.SetQuietStatus(r.Ok ? "The print engine is ready." : "The print engine will be fetched when a job first needs it.");
				}), Array.Empty<object>());
				Telemetry.Log("module", "packs", r.Ok ? "first-run engine" : ("first-run engine: " + r.Message));
			}
			catch
			{
			}
			finally
			{
				Interlocked.Exchange(ref _running, 0);
			}
		});
	}
}
