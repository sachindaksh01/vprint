using System;
using System.Collections.Generic;
using System.Linq;

namespace SunderImpose;

public static class GangRun
{
	private readonly record struct FRect(double X, double Y, double W, double H);

	public sealed class SheetResult
	{
		public List<GangPlacement> Placements { get; } = new List<GangPlacement>();

		public Dictionary<int, int> Placed { get; } = new Dictionary<int, int>();

		public Dictionary<int, int> Overflow { get; } = new Dictionary<int, int>();

		public int RunLength { get; set; } = 1;

		public Dictionary<int, int> SheetCounts { get; } = new Dictionary<int, int>();
	}

	public static SheetResult PackOneSheet(IReadOnlyList<GangInput> items, double sheetWpt, double sheetHpt, double gapPt, double marginPt, bool allowRotate, double cornerPt = 0.0)
	{
		if (cornerPt > marginPt + 1E-06)
		{
			List<FRect> start = new List<FRect>
			{
				new FRect(marginPt, cornerPt, sheetWpt - 2.0 * marginPt, sheetHpt - 2.0 * cornerPt),
				new FRect(cornerPt, marginPt, sheetWpt - 2.0 * cornerPt, cornerPt - marginPt - gapPt),
				new FRect(cornerPt, sheetHpt - cornerPt + gapPt, sheetWpt - 2.0 * cornerPt, cornerPt - marginPt - gapPt)
			};
			List<FRect> start2 = new List<FRect>
			{
				new FRect(cornerPt, marginPt, sheetWpt - 2.0 * cornerPt, sheetHpt - 2.0 * marginPt),
				new FRect(marginPt, cornerPt, cornerPt - marginPt - gapPt, sheetHpt - 2.0 * cornerPt),
				new FRect(sheetWpt - cornerPt + gapPt, cornerPt, cornerPt - marginPt - gapPt, sheetHpt - 2.0 * cornerPt)
			};
			SheetResult sheetResult = PackInto(items, start, gapPt, allowRotate);
			SheetResult sheetResult2 = PackInto(items, start2, gapPt, allowRotate);
			if (sheetResult2.Placements.Count <= sheetResult.Placements.Count)
			{
				return sheetResult;
			}
			return sheetResult2;
		}
		double w = Math.Max(0.0, sheetWpt - 2.0 * marginPt);
		double h = Math.Max(0.0, sheetHpt - 2.0 * marginPt);
		return PackInto(items, new List<FRect>
		{
			new FRect(marginPt, marginPt, w, h)
		}, gapPt, allowRotate);
	}

	private static SheetResult PackInto(IReadOnlyList<GangInput> items, List<FRect> start, double gapPt, bool allowRotate)
	{
		SheetResult sheetResult = new SheetResult();
		foreach (GangInput item in items)
		{
			sheetResult.Placed[item.Id] = 0;
			sheetResult.Overflow[item.Id] = Math.Max(0, item.Qty);
		}
		List<(int, double, double, bool)> list = new List<(int, double, double, bool)>();
		foreach (GangInput item2 in items)
		{
			for (int i = 0; i < Math.Max(0, item2.Qty); i++)
			{
				list.Add((item2.Id, item2.Wpt, item2.Hpt, item2.CanRotate));
			}
		}
		list.Sort(((int Id, double W, double H, bool Rot) a, (int Id, double W, double H, bool Rot) b) => (b.W * b.H).CompareTo(a.W * a.H));
		List<FRect> free = start.Where((FRect f) => f.W > 1E-06 && f.H > 1E-06).ToList();
		foreach (var item3 in list)
		{
			if (TryPlace(sheetResult.Placements, free, item3.Item1, item3.Item2, item3.Item3, gapPt, allowRotate && item3.Item4))
			{
				sheetResult.Placed[item3.Item1]++;
				sheetResult.Overflow[item3.Item1]--;
			}
		}
		foreach (GangInput item4 in items)
		{
			sheetResult.SheetCounts[item4.Id] = sheetResult.Placed[item4.Id];
		}
		sheetResult.RunLength = 1;
		return sheetResult;
	}

	public static SheetResult OptimizeOneSheet(IReadOnlyList<GangInput> demand, double sheetWpt, double sheetHpt, double gapPt, double marginPt, bool allowRotate, double cornerPt = 0.0)
	{
		Dictionary<int, (double, double)> size = demand.ToDictionary((GangInput d) => d.Id, (GangInput d) => (Wpt: d.Wpt, Hpt: d.Hpt));
		Dictionary<int, bool> canRot = demand.ToDictionary((GangInput d) => d.Id, (GangInput d) => d.CanRotate);
		Dictionary<int, int> want = demand.ToDictionary((GangInput d) => d.Id, (GangInput d) => Math.Max(1, d.Qty));
		Dictionary<int, int> counts = demand.ToDictionary((GangInput d) => d.Id, (GangInput d) => 0);
		bool flag;
		do
		{
			List<int> list = (from d in demand
				select d.Id into id
				orderby (counts[id] != 0) ? ((double)want[id] / (double)counts[id]) : double.MaxValue descending
				select id).ToList();
			flag = false;
			foreach (int item in list)
			{
				counts[item]++;
				if (AllFit(counts, size, canRot, sheetWpt, sheetHpt, gapPt, marginPt, allowRotate, cornerPt))
				{
					flag = true;
					break;
				}
				counts[item]--;
			}
		}
		while (flag);
		SheetResult sheetResult = PackOneSheet(demand.Select((GangInput d) => new GangInput(d.Id, d.Wpt, d.Hpt, counts[d.Id], d.CanRotate)).ToList(), sheetWpt, sheetHpt, gapPt, marginPt, allowRotate, cornerPt);
		int num = 1;
		foreach (GangInput item2 in demand)
		{
			if (counts[item2.Id] > 0)
			{
				num = Math.Max(num, (int)Math.Ceiling((double)want[item2.Id] / (double)counts[item2.Id]));
			}
		}
		sheetResult.RunLength = num;
		foreach (GangInput item3 in demand)
		{
			sheetResult.SheetCounts[item3.Id] = counts[item3.Id];
		}
		return sheetResult;
	}

	private static bool AllFit(Dictionary<int, int> counts, Dictionary<int, (double W, double H)> size, Dictionary<int, bool> canRot, double sheetW, double sheetH, double gap, double margin, bool allowRotate, double cornerPt)
	{
		int num = counts.Values.Sum();
		return PackOneSheet((from kv in counts
			where kv.Value > 0
			select new GangInput(kv.Key, size[kv.Key].W, size[kv.Key].H, kv.Value, canRot[kv.Key])).ToList(), sheetW, sheetH, gap, margin, allowRotate, cornerPt).Placements.Count == num;
	}

	private static bool TryPlace(List<GangPlacement> placements, List<FRect> free, int id, double w, double h, double gap, bool allowRotate)
	{
		int num = -1;
		double num2 = double.MaxValue;
		bool flag = false;
		for (int i = 0; i < free.Count; i++)
		{
			FRect fRect = free[i];
			if (w <= fRect.W + 1E-06 && h <= fRect.H + 1E-06 && fRect.W * fRect.H < num2)
			{
				num2 = fRect.W * fRect.H;
				num = i;
				flag = false;
			}
			if (allowRotate && h <= fRect.W + 1E-06 && w <= fRect.H + 1E-06 && fRect.W * fRect.H < num2)
			{
				num2 = fRect.W * fRect.H;
				num = i;
				flag = true;
			}
		}
		if (num < 0)
		{
			return false;
		}
		FRect fRect2 = free[num];
		double num3 = (flag ? h : w);
		double num4 = (flag ? w : h);
		placements.Add(new GangPlacement(id, fRect2.X, fRect2.Y, num3, num4, flag ? 90 : 0));
		free.RemoveAt(num);
		double num5 = fRect2.W - num3;
		double num6 = fRect2.H - num4;
		FRect item;
		FRect item2;
		if (num5 <= num6)
		{
			item = new FRect(fRect2.X + num3 + gap, fRect2.Y, fRect2.W - num3 - gap, num4);
			item2 = new FRect(fRect2.X, fRect2.Y + num4 + gap, fRect2.W, fRect2.H - num4 - gap);
		}
		else
		{
			item = new FRect(fRect2.X + num3 + gap, fRect2.Y, fRect2.W - num3 - gap, fRect2.H);
			item2 = new FRect(fRect2.X, fRect2.Y + num4 + gap, num3, fRect2.H - num4 - gap);
		}
		if (item.W > 1E-06 && item.H > 1E-06)
		{
			free.Add(item);
		}
		if (item2.W > 1E-06 && item2.H > 1E-06)
		{
			free.Add(item2);
		}
		return true;
	}
}
