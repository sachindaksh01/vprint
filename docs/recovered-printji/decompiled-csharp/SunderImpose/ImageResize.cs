using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SunderImpose;

internal static class ImageResize
{
	public sealed class Physical
	{
		public int PxW;

		public int PxH;

		public double Dpi;

		public bool AssumedDpi;

		public double WMm => (double)PxW / Dpi * 25.4;

		public double HMm => (double)PxH / Dpi * 25.4;
	}

	public static bool IsImageFile(string f)
	{
		switch (Path.GetExtension(f).ToLowerInvariant())
		{
		case ".jpg":
		case ".jpeg":
		case ".png":
		case ".tif":
		case ".tiff":
			return true;
		default:
			return false;
		}
	}

	public static void Resize(string path, double wMm, double hMm, string outPath)
	{
		RunSta(() =>
		{
			//IL_00de: Unknown result type (might be due to invalid IL or missing references)
			//IL_010d: Unknown result type (might be due to invalid IL or missing references)
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.UriSource = new Uri(path);
			bitmapImage.EndInit();
			((Freezable)bitmapImage).Freeze();
			int num = Math.Max(24, (int)Math.Round(wMm / 25.4 * 300.0));
			int num2 = Math.Max(24, (int)Math.Round(hMm / 25.4 * 300.0));
			double num3 = Math.Min((double)num / (double)bitmapImage.PixelWidth, (double)num2 / (double)bitmapImage.PixelHeight);
			double num4 = (double)bitmapImage.PixelWidth * num3;
			double num5 = (double)bitmapImage.PixelHeight * num3;
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawRectangle(Brushes.White, null, new Rect(0.0, 0.0, (double)num, (double)num2));
				drawingContext.DrawImage(bitmapImage, new Rect(((double)num - num4) / 2.0, ((double)num2 - num5) / 2.0, num4, num5));
			}
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num, num2, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(drawingVisual);
			int num6 = num * 4;
			byte[] pixels = new byte[num6 * num2];
			renderTargetBitmap.CopyPixels(pixels, num6, 0);
			BitmapSource source = BitmapSource.Create(num, num2, 300.0, 300.0, PixelFormats.Pbgra32, null, pixels, num6);
			BitmapEncoder bitmapEncoder;
			switch (Path.GetExtension(outPath).ToLowerInvariant())
			{
			case ".png":
				bitmapEncoder = new PngBitmapEncoder();
				break;
			case ".tif":
			case ".tiff":
				bitmapEncoder = new TiffBitmapEncoder();
				break;
			default:
				bitmapEncoder = new JpegBitmapEncoder
				{
					QualityLevel = 92
				};
				break;
			}
			BitmapEncoder bitmapEncoder2 = bitmapEncoder;
			bitmapEncoder2.Frames.Add(BitmapFrame.Create(source));
			using FileStream stream = File.Create(outPath);
			bitmapEncoder2.Save(stream);
		});
	}

	public static string XImageSafe(string path)
	{
		string text = Path.GetExtension(path).ToLowerInvariant();
		if ((!(text == ".tif") && !(text == ".tiff")) || 1 == 0)
		{
			return path;
		}
		string tmp = TempFiles.Work("tif_", ".png");
		RunSta(() =>
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.UriSource = new Uri(path);
			bitmapImage.EndInit();
			((Freezable)bitmapImage).Freeze();
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(bitmapImage) }
			};
			using FileStream stream = File.Create(tmp);
			pngBitmapEncoder.Save(stream);
		});
		return tmp;
	}

	public static int ExifOrientation(string path)
	{
		try
		{
			using FileStream bitmapStream = File.OpenRead(path);
			if (BitmapFrame.Create(bitmapStream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Metadata is BitmapMetadata bitmapMetadata && bitmapMetadata.GetQuery("System.Photo.Orientation") is ushort num && num >= 1 && num <= 8)
			{
				return num;
			}
		}
		catch
		{
		}
		return 1;
	}

	public static (int W, int H) PixelSize(string path)
	{
		using FileStream bitmapStream = File.OpenRead(path);
		BitmapFrame bitmapFrame = BitmapFrame.Create(bitmapStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
		return (W: bitmapFrame.PixelWidth, H: bitmapFrame.PixelHeight);
	}

	public static Physical Measure(string path)
	{
		using FileStream bitmapStream = File.OpenRead(path);
		BitmapFrame bitmapFrame = BitmapFrame.Create(bitmapStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
		int num = bitmapFrame.PixelWidth;
		int num2 = bitmapFrame.PixelHeight;
		int num3 = 1;
		try
		{
			if (bitmapFrame.Metadata is BitmapMetadata bitmapMetadata)
			{
				string[] array = new string[2] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" };
				foreach (string query in array)
				{
					if (bitmapMetadata.ContainsQuery(query))
					{
						object query2 = bitmapMetadata.GetQuery(query);
						if (query2 != null)
						{
							num3 = Convert.ToInt32(query2);
							break;
						}
					}
				}
			}
		}
		catch
		{
		}
		if (num3 >= 5 && num3 <= 8)
		{
			int num4 = num2;
			num2 = num;
			num = num4;
		}
		double num5 = ((bitmapFrame.DpiX > 0.0) ? bitmapFrame.DpiX : 0.0);
		bool flag = num5 < 50.0 || num5 > 2400.0 || Math.Abs(num5 - 72.0) < 0.5 || Math.Abs(num5 - 96.0) < 0.5;
		return new Physical
		{
			PxW = num,
			PxH = num2,
			Dpi = (flag ? 300.0 : num5),
			AssumedDpi = flag
		};
	}

	private static void RunSta(Action work)
	{
		Exception err = null;
		Thread thread = new Thread(() =>
		{
			try
			{
				work();
			}
			catch (Exception ex)
			{
				err = ex;
			}
		});
		thread.SetApartmentState(ApartmentState.STA);
		thread.IsBackground = true;
		thread.Start();
		thread.Join();
		if (err != null)
		{
			throw err;
		}
	}
}
