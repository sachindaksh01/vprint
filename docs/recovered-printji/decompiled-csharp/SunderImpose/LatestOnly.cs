using System;
using System.Collections.Generic;

namespace SunderImpose;

internal sealed class LatestOnly
{
	private bool _busy;

	private Action? _next;

	public int Started { get; private set; }

	public int Dropped { get; private set; }

	public bool Busy => _busy;

	public void Ask(Action work)
	{
		if (_busy)
		{
			if (_next != null)
			{
				Dropped++;
			}
			_next = work;
			return;
		}
		_busy = true;
		Started++;
		try
		{
			work();
		}
		catch
		{
			Done();
			throw;
		}
	}

	public void Done()
	{
		_busy = false;
		Action next = _next;
		_next = null;
		if (next != null)
		{
			Ask(next);
		}
	}

	internal static (bool Ok, string Why) SelfCheck()
	{
		LatestOnly latestOnly = new LatestOnly();
		List<int> ran = new List<int>();
		latestOnly.Ask(Work(1));
		for (int i = 2; i <= 17; i++)
		{
			latestOnly.Ask(Work(i));
		}
		if (ran.Count != 1 || latestOnly.Started != 1 || latestOnly.Dropped != 15)
		{
			return (Ok: false, Why: "while busy: ran " + ran.Count + ", dropped " + latestOnly.Dropped);
		}
		latestOnly.Done();
		if (ran.Count != 2 || ran[1] != 17)
		{
			return (Ok: false, Why: "after the first: " + string.Join(",", ran));
		}
		latestOnly.Done();
		if (latestOnly.Busy)
		{
			return (Ok: false, Why: "still busy with nothing to do");
		}
		try
		{
			latestOnly.Ask(() =>
			{
				throw new InvalidOperationException("x");
			});
		}
		catch (InvalidOperationException)
		{
		}
		if (latestOnly.Busy)
		{
			return (Ok: false, Why: "a work that threw at once left it busy");
		}
		latestOnly.Ask(Work(99));
		List<int> list = ran;
		if (list[list.Count - 1] != 99)
		{
			return (Ok: false, Why: "after a throw the next work did not run");
		}
		return (Ok: true, Why: "17 asks while busy -> 2 drawings (the first and the newest); a throw does not jam it");
		Action Work(int n)
		{
			return () =>
			{
				ran.Add(n);
			};
		}
	}
}
