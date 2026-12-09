using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SunderImpose;

internal static class PackDownload
{
	public static async Task FetchAsync(string url, string destFile, string label, IProgress<string>? text, IProgress<double>? pct, CancellationToken ct)
	{
		using HttpClient http = new HttpClient
		{
			Timeout = Timeout.InfiniteTimeSpan
		};
		using CancellationTokenSource stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
		stall.CancelAfter(TimeSpan.FromSeconds(90L));
		using HttpResponseMessage resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
		resp.EnsureSuccessStatusCode();
		long total = resp.Content.Headers.ContentLength.GetValueOrDefault();
		await using Stream src = await resp.Content.ReadAsStreamAsync(stall.Token);
		await using FileStream dst = new FileStream(destFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
		byte[] buf = new byte[65536];
		long done = 0L;
		long lastShown = -1L;
		while (true)
		{
			int num;
			int n = (num = await src.ReadAsync(buf, stall.Token));
			if (num <= 0)
			{
				break;
			}
			stall.CancelAfter(TimeSpan.FromSeconds(120L));
			await dst.WriteAsync(buf.AsMemory(0, n), stall.Token);
			done += n;
			if (done - lastShown >= 1500000 || done == total)
			{
				lastShown = done;
				if (total > 0)
				{
					double value = (double)done * 100.0 / (double)total;
					text?.Report($"{label} — {done / 1048576} / {total / 1048576} MB ({value:0}%)");
					pct?.Report(value);
				}
				else
				{
					text?.Report($"{label} — {done / 1048576} MB…");
				}
			}
		}
		if (total > 0 && done < total)
		{
			throw new IOException("The download ended early — please try again.");
		}
	}
}
