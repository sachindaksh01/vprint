using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace SunderImpose;

internal static class QrCode
{
	private static readonly (int Ec, int B1, int D1, int B2, int D2)[] Blocks = new (int, int, int, int, int)[11]
	{
		default,
		(10, 1, 16, 0, 0),
		(16, 1, 28, 0, 0),
		(26, 1, 44, 0, 0),
		(18, 2, 32, 0, 0),
		(24, 2, 43, 0, 0),
		(16, 4, 27, 0, 0),
		(18, 4, 31, 0, 0),
		(22, 2, 38, 2, 39),
		(22, 3, 36, 2, 37),
		(26, 4, 43, 1, 44)
	};

	private static readonly int[][] AlignAt = new int[11][]
	{
		Array.Empty<int>(),
		Array.Empty<int>(),
		new int[2] { 6, 18 },
		new int[2] { 6, 22 },
		new int[2] { 6, 26 },
		new int[2] { 6, 30 },
		new int[2] { 6, 34 },
		new int[3] { 6, 22, 38 },
		new int[3] { 6, 24, 42 },
		new int[3] { 6, 26, 46 },
		new int[3] { 6, 28, 50 }
	};

	private static int DataCodewords(int v)
	{
		return Blocks[v].B1 * Blocks[v].D1 + Blocks[v].B2 * Blocks[v].D2;
	}

	public static bool[,]? Encode(string text)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
		int num = 0;
		for (int i = 1; i <= 10; i++)
		{
			if (4 + ((i <= 9) ? 8 : 16) + 8 * bytes.Length <= DataCodewords(i) * 8)
			{
				num = i;
				break;
			}
		}
		if (num == 0)
		{
			return null;
		}
		List<bool> bits = new List<bool>();
		Put(4, 4);
		Put(bytes.Length, (num <= 9) ? 8 : 16);
		byte[] array = bytes;
		foreach (byte val in array)
		{
			Put(val, 8);
		}
		int num2 = DataCodewords(num) * 8;
		Put(0, Math.Min(4, num2 - bits.Count));
		while (bits.Count % 8 != 0)
		{
			bits.Add(item: false);
		}
		byte[] array2 = new byte[DataCodewords(num)];
		for (int k = 0; k < bits.Count; k++)
		{
			if (bits[k])
			{
				array2[k >> 3] |= (byte)(128 >> (k & 7));
			}
		}
		int num3 = bits.Count / 8;
		int num4 = 0;
		while (num3 < array2.Length)
		{
			array2[num3] = (byte)((num4 % 2 == 0) ? 236u : 17u);
			num3++;
			num4++;
		}
		(int Ec, int B1, int D1, int B2, int D2) tuple = Blocks[num];
		int item = tuple.Ec;
		int item2 = tuple.B1;
		int item3 = tuple.D1;
		int item4 = tuple.B2;
		int item5 = tuple.D2;
		byte[] divisor = RsDivisor(item);
		List<byte[]> list = new List<byte[]>();
		List<byte[]> list2 = new List<byte[]>();
		int num5 = 0;
		for (int l = 0; l < 2; l++)
		{
			for (int m = 0; m < ((l == 0) ? item2 : item4); m++)
			{
				int num6 = ((l == 0) ? item3 : item5);
				byte[] array3 = array2.AsSpan(num5, num6).ToArray();
				num5 += num6;
				list.Add(array3);
				list2.Add(RsRemainder(array3, divisor));
			}
		}
		List<byte> list3 = new List<byte>();
		for (int n = 0; n < Math.Max(item3, item5); n++)
		{
			foreach (byte[] item8 in list)
			{
				if (n < item8.Length)
				{
					list3.Add(item8[n]);
				}
			}
		}
		for (int num7 = 0; num7 < item; num7++)
		{
			foreach (byte[] item9 in list2)
			{
				list3.Add(item9[num7]);
			}
		}
		int num8 = 17 + 4 * num;
		bool[,] mod = new bool[num8, num8];
		bool[,] fn = new bool[num8, num8];
		for (int num9 = 0; num9 < num8; num9++)
		{
			Set(6, num9, num9 % 2 == 0);
			Set(num9, 6, num9 % 2 == 0);
		}
		(int, int)[] array4 = new (int, int)[3]
		{
			(3, 3),
			(num8 - 4, 3),
			(3, num8 - 4)
		};
		for (int j = 0; j < array4.Length; j++)
		{
			(int, int) tuple2 = array4[j];
			int item6 = tuple2.Item1;
			int item7 = tuple2.Item2;
			for (int num10 = -4; num10 <= 4; num10++)
			{
				for (int num11 = -4; num11 <= 4; num11++)
				{
					int num12 = Math.Max(Math.Abs(num11), Math.Abs(num10));
					int num13 = item6 + num11;
					int num14 = item7 + num10;
					if (num13 >= 0 && num13 < num8 && num14 >= 0 && num14 < num8)
					{
						Set(num13, num14, num12 != 2 && num12 != 4);
					}
				}
			}
		}
		int[] array5 = AlignAt[num];
		for (int num15 = 0; num15 < array5.Length; num15++)
		{
			for (int num16 = 0; num16 < array5.Length; num16++)
			{
				if ((num15 == 0 && num16 == 0) || (num15 == 0 && num16 == array5.Length - 1) || (num15 == array5.Length - 1 && num16 == 0))
				{
					continue;
				}
				for (int num17 = -2; num17 <= 2; num17++)
				{
					for (int num18 = -2; num18 <= 2; num18++)
					{
						Set(array5[num15] + num18, array5[num16] + num17, Math.Max(Math.Abs(num18), Math.Abs(num17)) != 1);
					}
				}
			}
		}
		DrawFormat(Set, num8, 0);
		if (num >= 7)
		{
			int num19 = num;
			for (int num20 = 0; num20 < 12; num20++)
			{
				num19 = (num19 << 1) ^ ((num19 >> 11) * 7973);
			}
			long num21 = ((long)num << 12) | (uint)num19;
			for (int num22 = 0; num22 < 18; num22++)
			{
				bool dark = ((num21 >> num22) & 1) != 0;
				int num23 = num8 - 11 + num22 % 3;
				int num24 = num22 / 3;
				Set(num23, num24, dark);
				Set(num24, num23, dark);
			}
		}
		int num25 = 0;
		int num26 = list3.Count * 8;
		for (int num27 = num8 - 1; num27 >= 1; num27 -= 2)
		{
			if (num27 == 6)
			{
				num27 = 5;
			}
			for (int num28 = 0; num28 < num8; num28++)
			{
				for (int num29 = 0; num29 < 2; num29++)
				{
					int num30 = num27 - num29;
					int num31 = ((((num27 + 1) & 2) == 0) ? (num8 - 1 - num28) : num28);
					if (!fn[num31, num30] && num25 < num26)
					{
						mod[num31, num30] = ((list3[num25 >> 3] >> 7 - (num25 & 7)) & 1) != 0;
						num25++;
					}
				}
			}
		}
		bool[,] result = null;
		int num32 = int.MaxValue;
		for (int num33 = 0; num33 < 8; num33++)
		{
			bool[,] m2 = (bool[,])mod.Clone();
			for (int num34 = 0; num34 < num8; num34++)
			{
				for (int num35 = 0; num35 < num8; num35++)
				{
					if (!fn[num34, num35] && MaskBit(num33, num35, num34))
					{
						m2[num34, num35] = !m2[num34, num35];
					}
				}
			}
			DrawFormat((int x, int y, bool d) =>
			{
				m2[y, x] = d;
			}, num8, num33);
			int num36 = Penalty(m2, num8);
			if (num36 < num32)
			{
				num32 = num36;
				result = m2;
			}
		}
		return result;
		void Put(int num38, int len)
		{
			for (int num37 = len - 1; num37 >= 0; num37--)
			{
				bits.Add(((num38 >> num37) & 1) != 0);
			}
		}
		void Set(int x, int y, bool flag)
		{
			mod[y, x] = flag;
			fn[y, x] = true;
		}
	}

	private static bool MaskBit(int mask, int x, int y)
	{
		return mask switch
		{
			0 => (x + y) % 2 == 0, 
			1 => y % 2 == 0, 
			2 => x % 3 == 0, 
			3 => (x + y) % 3 == 0, 
			4 => (x / 3 + y / 2) % 2 == 0, 
			5 => x * y % 2 + x * y % 3 == 0, 
			6 => (x * y % 2 + x * y % 3) % 2 == 0, 
			_ => ((x + y) % 2 + x * y % 3) % 2 == 0, 
		};
	}

	private static void DrawFormat(Action<int, int, bool> set, int size, int mask)
	{
		int num = 0 | mask;
		int num2 = num;
		for (int i = 0; i < 10; i++)
		{
			num2 = (num2 << 1) ^ ((num2 >> 9) * 1335);
		}
		int bits = ((num << 10) | num2) ^ 0x5412;
		for (int j = 0; j <= 5; j++)
		{
			set(8, j, Bit(j));
		}
		set(8, 7, Bit(6));
		set(8, 8, Bit(7));
		set(7, 8, Bit(8));
		for (int k = 9; k < 15; k++)
		{
			set(14 - k, 8, Bit(k));
		}
		for (int l = 0; l < 8; l++)
		{
			set(size - 1 - l, 8, Bit(l));
		}
		for (int m = 8; m < 15; m++)
		{
			set(8, size - 15 + m, Bit(m));
		}
		set(8, size - 8, arg3: true);
		bool Bit(int num3)
		{
			return ((bits >> num3) & 1) != 0;
		}
	}

	private static int Penalty(bool[,] m, int size)
	{
		int num = 0;
		int num2 = 0;
		int pass;
		for (pass = 0; pass < 2; pass++)
		{
			int a;
			for (a = 0; a < size; a++)
			{
				int num3 = 1;
				for (int i = 1; i < size; i++)
				{
					bool flag = ((pass == 0) ? m[a, i - 1] : m[i - 1, a]);
					if (((pass == 0) ? m[a, i] : m[i, a]) == flag)
					{
						num3++;
						continue;
					}
					if (num3 >= 5)
					{
						num += num3 - 2;
					}
					num3 = 1;
				}
				if (num3 >= 5)
				{
					num += num3 - 2;
				}
				int b;
				for (b = 0; b + 10 < size; b++)
				{
					bool flag2 = P(4) && !P(5) && P(6) && P(7) && P(8) && !P(9) && P(10);
					bool num4 = P(0) && !P(1) && P(2) && P(3) && P(4) && !P(5) && P(6);
					if (flag2 && !P(0) && !P(1) && !P(2) && !P(3))
					{
						num += 40;
					}
					if (num4 && !P(7) && !P(8) && !P(9) && !P(10))
					{
						num += 40;
					}
				}
				bool P(int num6)
				{
					if (pass != 0)
					{
						return m[b + num6, a];
					}
					return m[a, b + num6];
				}
			}
		}
		for (int j = 0; j < size; j++)
		{
			for (int k = 0; k < size; k++)
			{
				if (m[j, k])
				{
					num2++;
				}
				if (k + 1 < size && j + 1 < size && m[j, k] == m[j, k + 1] && m[j, k] == m[j + 1, k] && m[j, k] == m[j + 1, k + 1])
				{
					num += 3;
				}
			}
		}
		int num5 = size * size;
		int val = (Math.Abs(num2 * 20 - num5 * 10) + num5 - 1) / num5 - 1;
		return num + Math.Max(0, val) * 10;
	}

	private static byte[] RsDivisor(int degree)
	{
		byte[] array = new byte[degree];
		array[degree - 1] = 1;
		int num = 1;
		for (int i = 0; i < degree; i++)
		{
			for (int j = 0; j < array.Length; j++)
			{
				array[j] = Mul(array[j], num);
				if (j + 1 < array.Length)
				{
					array[j] ^= array[j + 1];
				}
			}
			num = Mul(num, 2);
		}
		return array;
	}

	private static byte[] RsRemainder(byte[] data, byte[] divisor)
	{
		byte[] array = new byte[divisor.Length];
		for (int i = 0; i < data.Length; i++)
		{
			int y = data[i] ^ array[0];
			Array.Copy(array, 1, array, 0, array.Length - 1);
			array[^1] = 0;
			for (int j = 0; j < array.Length; j++)
			{
				array[j] ^= Mul(divisor[j], y);
			}
		}
		return array;
	}

	private static byte Mul(int x, int y)
	{
		int num = 0;
		for (int num2 = 7; num2 >= 0; num2--)
		{
			num = (num << 1) ^ ((num >> 7) * 285);
			num ^= ((y >> num2) & 1) * x;
		}
		return (byte)num;
	}

	public static DrawingImage? Draw(string text, double size, Color? ink = null)
	{
		//IL_0139: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d6: Unknown result type (might be due to invalid IL or missing references)
		bool[,] array = Encode(text);
		if (array == null)
		{
			return null;
		}
		int length = array.GetLength(0);
		int num = length + 8;
		StreamGeometry streamGeometry = new StreamGeometry
		{
			FillRule = FillRule.Nonzero
		};
		using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
		{
			for (int i = 0; i < length; i++)
			{
				for (int j = 0; j < length; j++)
				{
					if (array[i, j])
					{
						int num2 = j;
						for (; j + 1 < length && array[i, j + 1]; j++)
						{
						}
						double num3 = num2 + 4;
						double num4 = j + 5;
						double num5 = i + 4;
						double num6 = (double)i + 5.02;
						streamGeometryContext.BeginFigure(new Point(num3, num5), isFilled: true, isClosed: true);
						streamGeometryContext.PolyLineTo(new Point[3]
						{
							new Point(num4, num5),
							new Point(num4, num6),
							new Point(num3, num6)
						}, isStroked: false, isSmoothJoin: false);
					}
				}
			}
		}
		((Freezable)streamGeometry).Freeze();
		DrawingImage drawingImage = new DrawingImage(new DrawingGroup
		{
			Children = 
			{
				(Drawing)new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0.0, 0.0, (double)num, (double)num))),
				(Drawing)new GeometryDrawing(new SolidColorBrush(ink ?? Colors.Black), null, streamGeometry)
			},
			Transform = new ScaleTransform(size / (double)num, size / (double)num)
		});
		((Freezable)drawingImage).Freeze();
		return drawingImage;
	}
}
