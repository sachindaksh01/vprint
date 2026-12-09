using System;
using SkiaSharp;

namespace SunderImpose;

internal static class PageColour
{
	public const double Sliver = 0.003;

	public static bool IsColour(SKBitmap bmp)
	{
		int width = bmp.Width;
		int height = bmp.Height;
		if (width == 0 || height == 0)
		{
			return false;
		}
		int num = Math.Max(1, (int)Math.Sqrt((double)(width * height) / 60000.0));
		long num2 = 0L;
		long num3 = 0L;
		for (int i = 0; i < height; i += num)
		{
			for (int j = 0; j < width; j += num)
			{
				SKColor pixel = bmp.GetPixel(j, i);
				num2++;
				int num4 = Math.Max(pixel.Red, Math.Max(pixel.Green, pixel.Blue));
				int num5 = Math.Min(pixel.Red, Math.Min(pixel.Green, pixel.Blue));
				if (num4 - num5 > 48 && num4 > 70)
				{
					num3++;
				}
			}
		}
		if (num2 > 0)
		{
			return (double)num3 / (double)num2 > 0.003;
		}
		return false;
	}
}
