using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SunderImpose;

internal static class VulcanPlt
{
	private const double Unit = 40.0;

	private const double Origin = 10.0;

	private const double FrameInset = 12.5;

	private const int Swivel = 18;

	private const int LeadIn = 17;

	private const int Speed = 600;

	private static readonly (int A, int B)[] SwivelPoints = new (int, int)[7]
	{
		(18, 0),
		(17, 5),
		(15, 9),
		(13, 13),
		(9, 15),
		(5, 17),
		(0, 18)
	};

	public static (string? Plt, string Why) Build(double sheetW, double sheetH, IReadOnlyList<(double X, double Y, double W, double H)> pieces)
	{
		if (pieces.Count == 0)
		{
			return (Plt: null, Why: "nothing on the sheet");
		}
		if (sheetW > sheetH + 0.01)
		{
			return (Plt: null, Why: "the Vulcan cut file is made for a portrait sheet — turn the sheet to Portrait");
		}
		List<double> xs = Edges(pieces.SelectMany(((double X, double Y, double W, double H) p) => new double[2]
		{
			p.X,
			p.X + p.W
		}));
		List<double> ys = Edges(pieces.SelectMany(((double X, double Y, double W, double H) p) => new double[2]
		{
			p.Y,
			p.Y + p.H
		}));
		foreach (var piece in pieces)
		{
			int num = Index(xs, piece.X);
			int num2 = Index(xs, piece.X + piece.W);
			int num3 = Index(ys, piece.Y);
			int num4 = Index(ys, piece.Y + piece.H);
			if (num < 0 || num2 != num + 1 || num3 < 0 || num4 != num3 + 1)
			{
				return (Plt: null, Why: "the pieces do not sit edge to edge in one straight grid (set Space across / down to 0)");
			}
		}
		int i;
		for (i = 0; i + 1 < xs.Count; i++)
		{
			if (!pieces.Any(((double X, double Y, double W, double H) p) => Index(xs, p.X) == i))
			{
				return (Plt: null, Why: "there is a gap between the pieces (set Space across / down to 0)");
			}
		}
		int i2;
		for (i2 = 0; i2 + 1 < ys.Count; i2++)
		{
			if (!pieces.Any(((double X, double Y, double W, double H) p) => Index(ys, p.Y) == i2))
			{
				return (Plt: null, Why: "there is a gap between the pieces (set Space across / down to 0)");
			}
		}
		int num5 = (int)Math.Round((sheetH - 25.0) * 40.0) - 1;
		int value = (int)Math.Round((sheetW - 25.0) * 40.0) - 1;
		List<int> list = (from v in ys.Select(X)
			orderby v descending
			select v).ToList();
		List<int> list2 = (from v in xs.Select(Y)
			orderby v descending
			select v).ToList();
		int num6 = list[list.Count - 1];
		int num7 = list[0];
		int num8 = list2[list2.Count - 1];
		int num9 = list2[0];
		StringBuilder sb = new StringBuilder();
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		IFormatProvider invariantCulture = CultureInfo.InvariantCulture;
		IFormatProvider provider = invariantCulture;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(36, 6, stringBuilder, invariantCulture);
		handler.AppendLiteral("$IN;CMD:318,");
		handler.AppendFormatted(num5);
		handler.AppendLiteral(",");
		handler.AppendFormatted(value);
		handler.AppendLiteral(",");
		handler.AppendFormatted(600);
		handler.AppendLiteral(",");
		handler.AppendFormatted(600);
		handler.AppendLiteral(",0;CMD:307,100,100,");
		handler.AppendFormatted(num5);
		handler.AppendLiteral(",");
		handler.AppendFormatted(value);
		handler.AppendLiteral(";");
		stringBuilder2.Append(provider, ref handler);
		PU(list[0], num8);
		PD(list[0], num8 + 17);
		int num10 = 1;
		for (int num11 = 0; num11 < list.Count; num11++)
		{
			int num12 = list[num11];
			int num13 = ((num10 > 0) ? num9 : num8);
			if (num11 == list.Count - 1)
			{
				PD(num12, num13 + Step(18, num10));
				break;
			}
			int cx = list[num11 + 1];
			Turn(num12, num13, (X: 0, Y: num10), (X: -1, Y: 0));
			Turn(cx, num13, (X: -1, Y: 0), (X: 0, Y: -num10));
			num10 = -num10;
		}
		PU(num7, list2[0] - 18);
		Turn(num7, list2[0], (X: 0, Y: -1), (X: -1, Y: 0), fromPenUp: true);
		int num14 = -1;
		for (int num15 = 0; num15 < list2.Count; num15++)
		{
			int num16 = list2[num15];
			int num17 = ((num14 > 0) ? num7 : num6);
			if (num15 == list2.Count - 1)
			{
				PD(num17 + Step(18, num14), num16);
				break;
			}
			int cy = list2[num15 + 1];
			Turn(num17, num16, (X: num14, Y: 0), (X: 0, Y: -1));
			Turn(num17, cy, (X: 0, Y: -1), (X: -num14, Y: 0));
			num14 = -num14;
		}
		PU(num5 + 281, 0);
		stringBuilder = sb;
		StringBuilder stringBuilder3 = stringBuilder;
		invariantCulture = CultureInfo.InvariantCulture;
		IFormatProvider provider2 = invariantCulture;
		handler = new StringBuilder.AppendInterpolatedStringHandler(25, 2, stringBuilder, invariantCulture);
		handler.AppendLiteral("!PG;PU;CMD:319,");
		handler.AppendFormatted(num5);
		handler.AppendLiteral(",");
		handler.AppendFormatted(value);
		handler.AppendLiteral(",0;!PG;;#");
		stringBuilder3.Append(provider2, ref handler);
		return (Plt: sb.ToString(), Why: "");
		void PD(int x, int y)
		{
			StringBuilder stringBuilder4 = sb;
			IFormatProvider invariantCulture2 = CultureInfo.InvariantCulture;
			StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(4, 2, stringBuilder4, invariantCulture2);
			handler2.AppendLiteral("PD");
			handler2.AppendFormatted(x);
			handler2.AppendLiteral(",");
			handler2.AppendFormatted(y);
			handler2.AppendLiteral(";");
			stringBuilder4.Append(invariantCulture2, ref handler2);
		}
		void PU(int x, int y)
		{
			StringBuilder stringBuilder4 = sb;
			IFormatProvider invariantCulture2 = CultureInfo.InvariantCulture;
			StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(4, 2, stringBuilder4, invariantCulture2);
			handler2.AppendLiteral("PU");
			handler2.AppendFormatted(x);
			handler2.AppendLiteral(",");
			handler2.AppendFormatted(y);
			handler2.AppendLiteral(";");
			stringBuilder4.Append(invariantCulture2, ref handler2);
		}
		static int Step(int v, int dir)
		{
			return dir * ((dir > 0 && v > 0) ? (v - 1) : v);
		}
		void Turn(int num18, int num19, (int X, int Y) din, (int X, int Y) dout, bool fromPenUp = false)
		{
			foreach (var (v, v2) in SwivelPoints.Skip(fromPenUp ? 1 : 0))
			{
				PD(num18 + Step(v, din.X) + Step(v2, dout.X), num19 + Step(v, din.Y) + Step(v2, dout.Y));
			}
		}
		int X(double yMm)
		{
			return (int)Math.Round((sheetH - 10.0 - yMm) * 40.0);
		}
		static int Y(double xMm)
		{
			return (int)Math.Round((xMm - 10.0) * 40.0);
		}
	}

	private static List<double> Edges(IEnumerable<double> values)
	{
		List<double> list = new List<double>();
		foreach (double item in values.OrderBy((double v) => v))
		{
			if (list.Count != 0)
			{
				if (!(item - list[list.Count - 1] > 0.05))
				{
					continue;
				}
			}
			list.Add(item);
		}
		return list;
	}

	private static int Index(List<double> edges, double v)
	{
		for (int i = 0; i < edges.Count; i++)
		{
			if (Math.Abs(edges[i] - v) <= 0.05)
			{
				return i;
			}
		}
		return -1;
	}
}
