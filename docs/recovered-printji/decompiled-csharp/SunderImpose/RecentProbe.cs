using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace SunderImpose;

internal static class RecentProbe
{
	public sealed record Entry(string Path, long Length, DateTime Written, DateTime WrittenUtc);

	private static readonly ConcurrentDictionary<string, Entry?> _state = new ConcurrentDictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<string, long> _asked = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<string, byte> _pending = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

	private static int _told;

	private const int AskAgainMs = 3000;

	private const int FirstWaitMs = 150;

	public static List<Entry> Known(IEnumerable<string> recent)
	{
		return (from p in recent
			select (!_state.TryGetValue(p, out Entry value)) ? null : value into e
			where (object)e != null
			select (e)).ToList();
	}

	public static void Forget(string path)
	{
		_state.TryRemove(path, out Entry _);
		_asked.TryRemove(path, out var _);
	}

	private static Entry? Look(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return fileInfo.Exists ? new Entry(path, fileInfo.Length, fileInfo.LastWriteTime, fileInfo.LastWriteTimeUtc) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Refresh(IReadOnlyList<string> recent, Dispatcher ui, Action changed)
	{
		if (PromptWindow.Headless)
		{
			foreach (string item in recent)
			{
				_state[item] = Look(item);
			}
			return;
		}
		long tickCount = Environment.TickCount64;
		bool isEmpty = _state.IsEmpty;
		List<Task> list = new List<Task>();
		foreach (string item2 in recent)
		{
			if ((_asked.TryGetValue(item2, out var value) && tickCount - value < 3000) || !_pending.TryAdd(item2, 0))
			{
				continue;
			}
			_asked[item2] = tickCount;
			string path = item2;
			list.Add(Task.Run(() =>
			{
				Entry entry = Look(path);
				bool flag = _state.TryGetValue(path, out Entry value2);
				_state[path] = entry;
				_pending.TryRemove(path, out var _);
				if ((flag ? (!object.Equals(value2, entry)) : ((object)entry != null)) && Interlocked.Exchange(ref _told, 1) == 0)
				{
					ui.BeginInvoke((Delegate)(Action)(() =>
					{
						Interlocked.Exchange(ref _told, 0);
						changed();
					}), (DispatcherPriority)4, Array.Empty<object>());
				}
			}));
		}
		if (isEmpty && list.Count > 0)
		{
			try
			{
				Task.WaitAll(list.ToArray(), 150);
			}
			catch
			{
			}
		}
	}
}
