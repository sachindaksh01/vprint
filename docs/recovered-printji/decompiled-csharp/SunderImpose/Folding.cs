using System.Collections.Generic;
using System.Linq;

namespace SunderImpose;

internal static class Folding
{
	public readonly record struct Face(int Page, int Rot, int SpineDir);

	public sealed record Scheme(int Up, int Cols, int Rows, string[] Folds, Face[] Front, Face[] Back, string[] Steps)
	{
		public int PerSheet => Up * 2;

		public Face At(bool back, int c, int r)
		{
			return (back ? Back : Front)[r * Cols + c];
		}
	}

	private sealed class Cell
	{
		public int C;

		public int R;

		public int Layer;

		public double X;

		public double Y;

		public int A = 1;

		public int D = 1;
	}

	private static readonly Dictionary<int, Scheme> Cache = new Dictionary<int, Scheme>();

	public static Scheme For(int up)
	{
		int num;
		if (up >= 8)
		{
			if (up >= 32)
			{
				num = 32;
			}
			else
			{
				num = ((up < 16) ? 8 : 16);
			}
		}
		else
		{
			num = ((up < 4) ? 2 : 4);
		}
		up = num;
		lock (Cache)
		{
			if (Cache.TryGetValue(up, out Scheme value))
			{
				return value;
			}
			value = up switch
			{
				32 => Simulate(32, 8, 4, new string[5] { "L>R", "T>B", "L>R", "T>B", "L>R" }), 
				16 => Simulate(16, 4, 4, new string[4] { "T>B", "L>R", "T>B", "L>R" }), 
				8 => Simulate(8, 4, 2, new string[3] { "L>R", "T>B", "L>R" }), 
				4 => Simulate(4, 2, 2, new string[2] { "T>B", "L>R" }), 
				_ => Simulate(2, 2, 1, new string[1] { "L>R" }), 
			};
			Cache[up] = value;
			return value;
		}
	}

	private static Scheme Simulate(int up, int cols, int rows, string[] folds)
	{
		List<Cell> list = new List<Cell>();
		for (int i = 0; i < rows; i++)
		{
			for (int j = 0; j < cols; j++)
			{
				list.Add(new Cell
				{
					C = j,
					R = i,
					X = (double)j + 0.5,
					Y = (double)i + 0.5
				});
			}
		}
		foreach (string text in folds)
		{
			double num = list.Min((Cell v) => v.X) - 0.5;
			double num2 = list.Max((Cell v) => v.X) + 0.5;
			double num3 = list.Min((Cell v) => v.Y) - 0.5;
			double num4 = list.Max((Cell v) => v.Y) + 0.5;
			int num5 = list.Max((Cell v) => v.Layer);
			foreach (Cell item in list)
			{
				if (text == "L>R" && item.X < (num + num2) / 2.0)
				{
					item.X = num + num2 - item.X;
					item.A = -item.A;
					item.Layer = num5 + 1 + (num5 - item.Layer);
				}
				else if (text == "T>B" && item.Y < (num3 + num4) / 2.0)
				{
					item.Y = num3 + num4 - item.Y;
					item.D = -item.D;
					item.Layer = num5 + 1 + (num5 - item.Layer);
				}
			}
		}
		Face[] array = new Face[cols * rows];
		Face[] array2 = new Face[cols * rows];
		List<Cell> list2 = list.OrderByDescending((Cell v) => v.Layer).ToList();
		for (int num6 = 0; num6 < list2.Count; num6++)
		{
			Cell cell = list2[num6];
			int rot = ((cell.D != 1) ? 180 : 0);
			bool flag = cell.A * cell.D > 0;
			int spineDir = -cell.A;
			int a = cell.A;
			int num7 = cell.R * cols + cell.C;
			if (flag)
			{
				array[num7] = new Face(2 * num6 + 1, rot, spineDir);
				array2[num7] = new Face(2 * num6 + 2, rot, a);
			}
			else
			{
				array2[num7] = new Face(2 * num6 + 1, rot, a);
				array[num7] = new Face(2 * num6 + 2, rot, spineDir);
			}
		}
		Face[] array3 = new Face[cols * rows];
		for (int num8 = 0; num8 < rows; num8++)
		{
			for (int num9 = 0; num9 < cols; num9++)
			{
				array3[num8 * cols + num9] = array2[num8 * cols + (cols - 1 - num9)];
			}
		}
		bool flag2 = array.Any((Face f) => f.Page == 1);
		Face[] front = (flag2 ? array : array3);
		Face[] back = (flag2 ? array3 : array);
		string[] steps = new string[1] { "lay the sheet front side down" }.Concat(folds.Select((string f) => (!(f == "L>R")) ? "fold the top half down" : "fold left over right")).ToArray();
		return new Scheme(up, cols, rows, folds, front, back, steps);
	}
}
