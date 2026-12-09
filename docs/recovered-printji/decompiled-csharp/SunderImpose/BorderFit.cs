using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace SunderImpose;

public static class BorderFit
{
	public sealed record Item(string Path, int Page, string Label)
	{
		public bool IsPdf => Path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
	}

	public sealed record PageSize(string Key, string Label, double WMm, double HMm);

	private sealed class Source
	{
		public double WMm;

		public double HMm;

		public string DrawPath = "";

		public int Rotate;

		public double VisX;

		public double VisY;

		public double VisW;

		public double VisH;
	}

	private sealed record PdfPageInfo(double WPt, double HPt, int Rotate, double CropX, double CropY, double CropW, double CropH);

	public sealed class Plan
	{
		public double PageW;

		public double PageH;

		public double SrcW;

		public double SrcH;

		public double CropX;

		public double CropY;

		public double CropW;

		public double CropH;

		public double Scale;

		public double DesignX;

		public double DesignY;

		public double DesignW;

		public double DesignH;

		public double BorderMm;

		public bool Landscape => PageW > PageH;
	}

	public sealed class EdgePalette
	{
		public string Top = "#FFFFFF";

		public string Bottom = "#FFFFFF";

		public string Left = "#FFFFFF";

		public string Right = "#FFFFFF";

		public string Dominant = "#FFFFFF";
	}

	private sealed class Lines
	{
		public float[] Top = Array.Empty<float>();

		public float[] Bottom = Array.Empty<float>();

		public float[] Left = Array.Empty<float>();

		public float[] Right = Array.Empty<float>();
	}

	public static readonly PageSize[] Sizes = new PageSize[10]
	{
		new PageSize("keep", "Keep the design size — page grows by the border", 0.0, 0.0),
		new PageSize("a4", "A4 — 210 × 297 mm", 210.0, 297.0),
		new PageSize("letter", "Letter — 8.5 × 11 in", 215.9, 279.4),
		new PageSize("a5", "A5 — 148 × 210 mm", 148.0, 210.0),
		new PageSize("a3", "A3 — 297 × 420 mm", 297.0, 420.0),
		new PageSize("legal", "Legal — 8.5 × 14 in", 215.9, 355.6),
		new PageSize("tabloid", "Tabloid — 11 × 17 in", 279.4, 431.8),
		new PageSize("12x18", "12 × 18 in", 304.8, 457.2),
		new PageSize("13x19", "13 × 19 in", 330.2, 482.6),
		new PageSize("custom", "Custom size", 0.0, 0.0)
	};

	public static Func<string, string> PdfPathFixer = (string p) => p;

	private static readonly Dictionary<string, (DateTime Stamp, long Size, string Upright, double WMm, double HMm)> _imgCache = new Dictionary<string, (DateTime, long, string, double, double)>();

	private static readonly Dictionary<string, (DateTime Stamp, long Size, PdfPageInfo[] Pages)> _pdfInfo = new Dictionary<string, (DateTime, long, PdfPageInfo[])>();

	private static readonly object _cacheGate = new object();

	private static byte[]? _pdfBytes;

	private static string? _pdfBytesPath;

	private static DateTime _pdfBytesStamp;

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

	public static bool Accepts(string f)
	{
		if (!IsImageFile(f))
		{
			return f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static List<Item> Expand(IEnumerable<string> paths, Action<string, Exception>? onError = null)
	{
		List<Item> list = new List<Item>();
		foreach (string path in paths)
		{
			string fileName = Path.GetFileName(path);
			if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
			{
				int num;
				try
				{
					num = Math.Max(1, PdfPages(path).Length);
				}
				catch (Exception arg)
				{
					onError?.Invoke(path, arg);
					continue;
				}
				for (int i = 0; i < num; i++)
				{
					list.Add(new Item(path, i, (num == 1) ? fileName : $"{fileName}  ·  page {i + 1}"));
				}
			}
			else if (IsImageFile(path))
			{
				list.Add(new Item(path, 0, fileName));
			}
		}
		return list;
	}

	private static PdfPageInfo[] PdfPages(string path)
	{
		FileInfo fileInfo = new FileInfo(path);
		lock (_cacheGate)
		{
			if (_pdfInfo.TryGetValue(path, out (DateTime, long, PdfPageInfo[]) value) && value.Item1 == fileInfo.LastWriteTimeUtc && value.Item2 == fileInfo.Length)
			{
				return value.Item3;
			}
		}
		using PdfDocument pdfDocument = PdfReader.Open(PdfPathFixer(path), PdfDocumentOpenMode.Import);
		PdfPageInfo[] array = new PdfPageInfo[pdfDocument.PageCount];
		for (int i = 0; i < array.Length; i++)
		{
			PdfPage pdfPage = pdfDocument.Pages[i];
			PdfRectangle mediaBox = pdfPage.MediaBox;
			int num = (pdfPage.Rotate % 360 + 360) % 360;
			num = num / 90 * 90;
			double num2 = Math.Abs(mediaBox.Width);
			double num3 = Math.Abs(mediaBox.Height);
			double cropX = 0.0;
			double cropY = 0.0;
			double cropW = num2;
			double cropH = num3;
			try
			{
				PdfRectangle cropBox = pdfPage.CropBox;
				if (cropBox.Width > 1.0 && cropBox.Height > 1.0 && (Math.Abs(cropBox.Width - mediaBox.Width) > 0.5 || Math.Abs(cropBox.Height - mediaBox.Height) > 0.5 || Math.Abs(cropBox.X1 - mediaBox.X1) > 0.5 || Math.Abs(cropBox.Y1 - mediaBox.Y1) > 0.5))
				{
					double num4 = Math.Max(Math.Min(cropBox.X1, cropBox.X2), Math.Min(mediaBox.X1, mediaBox.X2));
					double num5 = Math.Min(Math.Max(cropBox.X1, cropBox.X2), Math.Max(mediaBox.X1, mediaBox.X2));
					double num6 = Math.Max(Math.Min(cropBox.Y1, cropBox.Y2), Math.Min(mediaBox.Y1, mediaBox.Y2));
					double num7 = Math.Min(Math.Max(cropBox.Y1, cropBox.Y2), Math.Max(mediaBox.Y1, mediaBox.Y2));
					if (num5 - num4 > 1.0 && num7 - num6 > 1.0)
					{
						cropX = num4 - Math.Min(mediaBox.X1, mediaBox.X2);
						cropY = Math.Max(mediaBox.Y1, mediaBox.Y2) - num7;
						cropW = num5 - num4;
						cropH = num7 - num6;
					}
				}
			}
			catch
			{
			}
			array[i] = new PdfPageInfo(num2, num3, num, cropX, cropY, cropW, cropH);
		}
		lock (_cacheGate)
		{
			_pdfInfo[path] = (fileInfo.LastWriteTimeUtc, fileInfo.Length, array);
		}
		return array;
	}

	private static Source Open(Item it)
	{
		if (it.IsPdf)
		{
			PdfPageInfo[] array = PdfPages(it.Path);
			PdfPageInfo pdfPageInfo = array[Math.Clamp(it.Page, 0, array.Length - 1)];
			double num = 0.35277777777777775;
			int rotate = pdfPageInfo.Rotate;
			bool flag = ((rotate == 90 || rotate == 270) ? true : false);
			bool flag2 = flag;
			Source source = new Source
			{
				WMm = (flag2 ? pdfPageInfo.HPt : pdfPageInfo.WPt) * num,
				HMm = (flag2 ? pdfPageInfo.WPt : pdfPageInfo.HPt) * num,
				DrawPath = it.Path,
				Rotate = pdfPageInfo.Rotate
			};
			(double, double, double, double) tuple = pdfPageInfo.Rotate switch
			{
				90 => (pdfPageInfo.HPt - pdfPageInfo.CropY - pdfPageInfo.CropH, pdfPageInfo.CropX, pdfPageInfo.CropH, pdfPageInfo.CropW), 
				180 => (pdfPageInfo.WPt - pdfPageInfo.CropX - pdfPageInfo.CropW, pdfPageInfo.HPt - pdfPageInfo.CropY - pdfPageInfo.CropH, pdfPageInfo.CropW, pdfPageInfo.CropH), 
				270 => (pdfPageInfo.CropY, pdfPageInfo.WPt - pdfPageInfo.CropX - pdfPageInfo.CropW, pdfPageInfo.CropH, pdfPageInfo.CropW), 
				_ => (pdfPageInfo.CropX, pdfPageInfo.CropY, pdfPageInfo.CropW, pdfPageInfo.CropH), 
			};
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			double item3 = tuple.Item3;
			double item4 = tuple.Item4;
			source.VisX = item * num;
			source.VisY = item2 * num;
			source.VisW = item3 * num;
			source.VisH = item4 * num;
			return source;
		}
		FileInfo fileInfo = new FileInfo(it.Path);
		lock (_cacheGate)
		{
			if (_imgCache.TryGetValue(it.Path, out (DateTime, long, string, double, double) value) && value.Item1 == fileInfo.LastWriteTimeUtc && value.Item2 == fileInfo.Length && File.Exists(value.Item3))
			{
				return new Source
				{
					WMm = value.Item4,
					HMm = value.Item5,
					DrawPath = value.Item3,
					VisW = value.Item4,
					VisH = value.Item5
				};
			}
		}
		ImageResize.Physical physical = ImageResize.Measure(it.Path);
		string text = UprightCopy(it.Path);
		lock (_cacheGate)
		{
			_imgCache[it.Path] = (fileInfo.LastWriteTimeUtc, fileInfo.Length, text, physical.WMm, physical.HMm);
		}
		return new Source
		{
			WMm = physical.WMm,
			HMm = physical.HMm,
			DrawPath = text,
			VisW = physical.WMm,
			VisH = physical.HMm
		};
	}

	private static string UprightCopy(string path)
	{
		string text = Path.GetExtension(path).ToLowerInvariant();
		bool flag = ((text == ".tif" || text == ".tiff") ? true : false);
		string text2 = (flag ? ImageResize.XImageSafe(path) : path);
		SKEncodedOrigin sKEncodedOrigin = SKEncodedOrigin.TopLeft;
		try
		{
			using SKCodec sKCodec = SKCodec.Create(text2);
			if (sKCodec != null)
			{
				sKEncodedOrigin = sKCodec.EncodedOrigin;
			}
		}
		catch
		{
		}
		if (sKEncodedOrigin == SKEncodedOrigin.TopLeft)
		{
			return text2;
		}
		using SKBitmap sKBitmap = SKBitmap.Decode(text2);
		if (sKBitmap == null)
		{
			return text2;
		}
		using SKBitmap bitmap = ApplyOrigin(sKBitmap, sKEncodedOrigin);
		string text3 = TempFiles.Work("bf_upright_", ".png");
		using (SKImage sKImage = SKImage.FromBitmap(bitmap))
		{
			using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 100);
			using FileStream target = File.Create(text3);
			sKData.SaveTo(target);
		}
		return text3;
	}

	private static SKBitmap ApplyOrigin(SKBitmap bmp, SKEncodedOrigin origin)
	{
		bool flag = (uint)(origin - 5) <= 3u;
		bool flag2 = flag;
		SKBitmap sKBitmap = new SKBitmap(flag2 ? bmp.Height : bmp.Width, flag2 ? bmp.Width : bmp.Height, bmp.ColorType, bmp.AlphaType);
		using SKCanvas sKCanvas = new SKCanvas(sKBitmap);
		sKCanvas.Clear(SKColors.White);
		sKCanvas.Translate((float)sKBitmap.Width / 2f, (float)sKBitmap.Height / 2f);
		switch (origin)
		{
		case SKEncodedOrigin.TopRight:
			sKCanvas.Scale(-1f, 1f);
			break;
		case SKEncodedOrigin.BottomRight:
			sKCanvas.RotateDegrees(180f);
			break;
		case SKEncodedOrigin.BottomLeft:
			sKCanvas.Scale(1f, -1f);
			break;
		case SKEncodedOrigin.LeftTop:
			sKCanvas.RotateDegrees(90f);
			sKCanvas.Scale(1f, -1f);
			break;
		case SKEncodedOrigin.RightTop:
			sKCanvas.RotateDegrees(90f);
			break;
		case SKEncodedOrigin.RightBottom:
			sKCanvas.RotateDegrees(-90f);
			sKCanvas.Scale(1f, -1f);
			break;
		case SKEncodedOrigin.LeftBottom:
			sKCanvas.RotateDegrees(-90f);
			break;
		}
		sKCanvas.DrawBitmap(bmp, (float)(-bmp.Width) / 2f, (float)(-bmp.Height) / 2f);
		return sKBitmap;
	}

	private static SKBitmap RenderSource(Item it, Source src, double dpi)
	{
		if (it.IsPdf)
		{
			FileInfo fileInfo = new FileInfo(it.Path);
			byte[] pdfBytes;
			lock (_cacheGate)
			{
				if (_pdfBytes == null || _pdfBytesPath != it.Path || _pdfBytesStamp != fileInfo.LastWriteTimeUtc)
				{
					_pdfBytes = File.ReadAllBytes(it.Path);
					_pdfBytesPath = it.Path;
					_pdfBytesStamp = fileInfo.LastWriteTimeUtc;
				}
				pdfBytes = _pdfBytes;
			}
			return Conversion.ToImage(pdfBytes, it.Page, null, new RenderOptions((int)Math.Round(dpi)));
		}
		SKBitmap sKBitmap = SKBitmap.Decode(src.DrawPath) ?? throw new InvalidOperationException("Could not read " + Path.GetFileName(it.Path));
		int num = Math.Max(1, (int)Math.Round(src.WMm / 25.4 * dpi));
		int num2 = Math.Max(1, (int)Math.Round(src.HMm / 25.4 * dpi));
		if (num >= sKBitmap.Width || num2 >= sKBitmap.Height)
		{
			return sKBitmap;
		}
		if (num == sKBitmap.Width && num2 == sKBitmap.Height)
		{
			return sKBitmap;
		}
		SKBitmap sKBitmap2 = sKBitmap.Resize(new SKImageInfo(num, num2, sKBitmap.ColorType, sKBitmap.AlphaType), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
		sKBitmap.Dispose();
		if (sKBitmap2 == null)
		{
			throw new InvalidOperationException("Could not scale " + Path.GetFileName(it.Path));
		}
		return sKBitmap2;
	}

	public static Plan MakePlan(Item it, BorderFitSettings s, BorderFillSettings f)
	{
		return MakePlan(Open(it), s, f);
	}

	private static Plan MakePlan(Source src, BorderFitSettings s, BorderFillSettings f)
	{
		Plan plan = new Plan
		{
			SrcW = src.WMm,
			SrcH = src.HMm,
			BorderMm = Math.Max(0.0, s.BorderMm)
		};
		double num = ((src.VisW > 0.0) ? src.VisW : src.WMm);
		double num2 = ((src.VisH > 0.0) ? src.VisH : src.HMm);
		double num3 = Math.Clamp(f.TrimLeftMm, 0.0, num * 0.4);
		double num4 = Math.Clamp(f.TrimRightMm, 0.0, num * 0.4);
		double num5 = Math.Clamp(f.TrimTopMm, 0.0, num2 * 0.4);
		double num6 = Math.Clamp(f.TrimBottomMm, 0.0, num2 * 0.4);
		plan.CropX = src.VisX + num3;
		plan.CropY = src.VisY + num5;
		plan.CropW = Math.Max(1.0, num - num3 - num4);
		plan.CropH = Math.Max(1.0, num2 - num5 - num6);
		double borderMm = plan.BorderMm;
		if (s.Size == "keep" || (s.Size == "custom" && (s.CustomWMm <= 0.0 || s.CustomHMm <= 0.0)))
		{
			plan.Scale = 1.0;
			plan.PageW = plan.CropW + 2.0 * borderMm;
			plan.PageH = plan.CropH + 2.0 * borderMm;
		}
		else
		{
			PageSize pageSize = Sizes.FirstOrDefault((PageSize z) => z.Key == s.Size);
			double value = ((s.Size == "custom" || (object)pageSize == null || pageSize.WMm <= 0.0) ? s.CustomWMm : pageSize.WMm);
			double value2 = ((s.Size == "custom" || (object)pageSize == null || pageSize.HMm <= 0.0) ? s.CustomHMm : pageSize.HMm);
			value = Math.Clamp(value, 20.0, 5000.0);
			value2 = Math.Clamp(value2, 20.0, 5000.0);
			string orientation = s.Orientation;
			bool flag = orientation == "landscape" || (!(orientation == "portrait") && plan.CropW > plan.CropH);
			bool flag2 = flag;
			plan.PageW = (flag2 ? Math.Max(value, value2) : Math.Min(value, value2));
			plan.PageH = (flag2 ? Math.Min(value, value2) : Math.Max(value, value2));
			double num7 = Math.Max(1.0, plan.PageW - 2.0 * borderMm);
			double num8 = Math.Max(1.0, plan.PageH - 2.0 * borderMm);
			plan.Scale = Math.Min(num7 / plan.CropW, num8 / plan.CropH);
		}
		plan.DesignW = plan.CropW * plan.Scale;
		plan.DesignH = plan.CropH * plan.Scale;
		plan.DesignX = (plan.PageW - plan.DesignW) / 2.0;
		plan.DesignY = (plan.PageH - plan.DesignH) / 2.0;
		return plan;
	}

	public static EdgePalette Sample(Item it, BorderFillSettings f)
	{
		Source src = Open(it);
		Plan p = MakePlan(src, new BorderFitSettings
		{
			Size = "keep",
			BorderMm = 0.0
		}, f);
		using SKBitmap bmp = RenderSource(it, src, 40.0);
		using SKBitmap bmp2 = Crop(bmp, p, src);
		Lines lines = EdgeLines(bmp2);
		return new EdgePalette
		{
			Top = Hex(Mean(lines.Top)),
			Bottom = Hex(Mean(lines.Bottom)),
			Left = Hex(Mean(lines.Left)),
			Right = Hex(Mean(lines.Right)),
			Dominant = Hex(Dominant(lines))
		};
	}

	private static SKBitmap Crop(SKBitmap bmp, Plan p, Source src)
	{
		double num = ((src.VisW > 0.0) ? src.VisW : src.WMm);
		double num2 = ((src.VisH > 0.0) ? src.VisH : src.HMm);
		double num3 = (double)bmp.Width / num;
		double num4 = (double)bmp.Height / num2;
		int value = (int)Math.Round((p.CropX - src.VisX) * num3);
		int value2 = (int)Math.Round((p.CropY - src.VisY) * num4);
		int val = Math.Max(1, (int)Math.Round(p.CropW * num3));
		int val2 = Math.Max(1, (int)Math.Round(p.CropH * num4));
		value = Math.Clamp(value, 0, bmp.Width - 1);
		value2 = Math.Clamp(value2, 0, bmp.Height - 1);
		val = Math.Min(val, bmp.Width - value);
		val2 = Math.Min(val2, bmp.Height - value2);
		SKBitmap sKBitmap = new SKBitmap(val, val2, SKColorType.Bgra8888, SKAlphaType.Premul);
		using SKCanvas sKCanvas = new SKCanvas(sKBitmap);
		sKCanvas.Clear(SKColors.White);
		sKCanvas.DrawBitmap(bmp, new SKRect(value, value2, value + val, value2 + val2), new SKRect(0f, 0f, val, val2));
		return sKBitmap;
	}

	private static Lines EdgeLines(SKBitmap bmp)
	{
		int width = bmp.Width;
		int height = bmp.Height;
		int val = Math.Max(2, (int)Math.Round((double)Math.Min(width, height) * 0.012));
		val = Math.Min(val, Math.Max(1, Math.Min(width, height) / 2));
		bool flag = bmp.ColorType != SKColorType.Bgra8888;
		SKBitmap sKBitmap = (flag ? (bmp.Copy(SKColorType.Bgra8888) ?? throw new InvalidOperationException("pixel copy failed")) : bmp);
		try
		{
			Span<byte> pixelSpan = sKBitmap.GetPixelSpan();
			int rowBytes = sKBitmap.RowBytes;
			Lines lines = new Lines
			{
				Top = new float[width * 3],
				Bottom = new float[width * 3],
				Left = new float[height * 3],
				Right = new float[height * 3]
			};
			for (int i = 0; i < width; i++)
			{
				float num = 0f;
				float num2 = 0f;
				float num3 = 0f;
				float num4 = 0f;
				float num5 = 0f;
				float num6 = 0f;
				for (int j = 0; j < val; j++)
				{
					int num7 = j * rowBytes + i * 4;
					int num8 = (height - 1 - j) * rowBytes + i * 4;
					num3 += (float)(int)pixelSpan[num7];
					num2 += (float)(int)pixelSpan[num7 + 1];
					num += (float)(int)pixelSpan[num7 + 2];
					num6 += (float)(int)pixelSpan[num8];
					num5 += (float)(int)pixelSpan[num8 + 1];
					num4 += (float)(int)pixelSpan[num8 + 2];
				}
				lines.Top[i * 3] = num / (float)val;
				lines.Top[i * 3 + 1] = num2 / (float)val;
				lines.Top[i * 3 + 2] = num3 / (float)val;
				lines.Bottom[i * 3] = num4 / (float)val;
				lines.Bottom[i * 3 + 1] = num5 / (float)val;
				lines.Bottom[i * 3 + 2] = num6 / (float)val;
			}
			for (int k = 0; k < height; k++)
			{
				float num9 = 0f;
				float num10 = 0f;
				float num11 = 0f;
				float num12 = 0f;
				float num13 = 0f;
				float num14 = 0f;
				for (int l = 0; l < val; l++)
				{
					int num15 = k * rowBytes + l * 4;
					int num16 = k * rowBytes + (width - 1 - l) * 4;
					num11 += (float)(int)pixelSpan[num15];
					num10 += (float)(int)pixelSpan[num15 + 1];
					num9 += (float)(int)pixelSpan[num15 + 2];
					num14 += (float)(int)pixelSpan[num16];
					num13 += (float)(int)pixelSpan[num16 + 1];
					num12 += (float)(int)pixelSpan[num16 + 2];
				}
				lines.Left[k * 3] = num9 / (float)val;
				lines.Left[k * 3 + 1] = num10 / (float)val;
				lines.Left[k * 3 + 2] = num11 / (float)val;
				lines.Right[k * 3] = num12 / (float)val;
				lines.Right[k * 3 + 1] = num13 / (float)val;
				lines.Right[k * 3 + 2] = num14 / (float)val;
			}
			return lines;
		}
		finally
		{
			if (flag)
			{
				sKBitmap.Dispose();
			}
		}
	}

	private static (float R, float G, float B) Mean(float[] line)
	{
		int num = line.Length / 3;
		if (num == 0)
		{
			return (R: 255f, G: 255f, B: 255f);
		}
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num; i++)
		{
			num2 += (double)line[i * 3];
			num3 += (double)line[i * 3 + 1];
			num4 += (double)line[i * 3 + 2];
		}
		return (R: (float)(num2 / (double)num), G: (float)(num3 / (double)num), B: (float)(num4 / (double)num));
	}

	private static (float R, float G, float B) Dominant(Lines L)
	{
		Dictionary<int, (double, double, double, int)> dictionary = new Dictionary<int, (double, double, double, int)>();
		float[][] array = new float[4][] { L.Top, L.Bottom, L.Left, L.Right };
		foreach (float[] array2 in array)
		{
			for (int j = 0; j < array2.Length / 3; j++)
			{
				float num = array2[j * 3];
				float num2 = array2[j * 3 + 1];
				float num3 = array2[j * 3 + 2];
				int key = ((int)(num / 8f) << 10) | ((int)(num2 / 8f) << 5) | (int)(num3 / 8f);
				dictionary.TryGetValue(key, out var value);
				dictionary[key] = (value.Item1 + (double)num, value.Item2 + (double)num2, value.Item3 + (double)num3, value.Item4 + 1);
			}
		}
		if (dictionary.Count == 0)
		{
			return (R: 255f, G: 255f, B: 255f);
		}
		(double, double, double, int) tuple = dictionary.Values.OrderByDescending(((double R, double G, double B, int N) v) => v.N).First();
		return (R: (float)(tuple.Item1 / (double)tuple.Item4), G: (float)(tuple.Item2 / (double)tuple.Item4), B: (float)(tuple.Item3 / (double)tuple.Item4));
	}

	public static string Hex((float R, float G, float B) c)
	{
		return $"#{Clamp255(c.R):X2}{Clamp255(c.G):X2}{Clamp255(c.B):X2}";
	}

	private static int Clamp255(float v)
	{
		return (int)Math.Clamp(Math.Round(v), 0.0, 255.0);
	}

	public static bool TryParseHex(string? hex, out (float R, float G, float B) c)
	{
		c = (R: 255f, G: 255f, B: 255f);
		if (string.IsNullOrWhiteSpace(hex))
		{
			return false;
		}
		string text = hex.Trim().TrimStart('#');
		if (text.Length == 3)
		{
			text = $"{text[0]}{text[0]}{text[1]}{text[1]}{text[2]}{text[2]}";
		}
		if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return false;
		}
		c = (R: (result >> 16) & 0xFF, G: (result >> 8) & 0xFF, B: result & 0xFF);
		return true;
	}

	public static void Export(IList<Item> items, BorderFitSettings s, Func<int, BorderFillSettings> fillFor, string outPdf, IProgress<string>? progress = null, bool preview = false)
	{
		if (items.Count == 0)
		{
			throw new InvalidOperationException("Nothing to export — add a design first.");
		}
		List<string> list = new List<string>();
		List<XImage> list2 = new List<XImage>();
		List<XPdfForm> list3 = new List<XPdfForm>();
		try
		{
			using PdfDocument pdfDocument = new PdfDocument();
			pdfDocument.Info.Title = Path.GetFileNameWithoutExtension(items[0].Path);
			pdfDocument.Info.Creator = "PrintJi — Border Fit";
			for (int i = 0; i < items.Count; i++)
			{
				progress?.Report((items.Count == 1) ? "Building the page…" : $"Building page {i + 1} of {items.Count}…");
				Item item = items[i];
				BorderFillSettings f = fillFor(i) ?? s.Fill;
				Source source = Open(item);
				Plan plan = MakePlan(source, s, f);
				PdfPage pdfPage = pdfDocument.AddPage();
				pdfPage.Width = XUnit.FromMillimeter(plan.PageW);
				pdfPage.Height = XUnit.FromMillimeter(plan.PageH);
				using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
				double num = 2.834645669291339;
				DrawBackground(xGraphics, item, source, plan, s, f, preview, list, list2);
				XRect xRect = new XRect(plan.DesignX * num, plan.DesignY * num, plan.DesignW * num, plan.DesignH * num);
				xGraphics.Save();
				xGraphics.IntersectClip(xRect);
				double scale = plan.Scale;
				if (item.IsPdf)
				{
					XPdfForm xPdfForm = XPdfForm.FromFile(PdfPathFixer(item.Path));
					list3.Add(xPdfForm);
					xPdfForm.PageNumber = item.Page + 1;
					DrawForm(xGraphics, xPdfForm, source, xRect.X - plan.CropX * scale * num, xRect.Y - plan.CropY * scale * num, plan.SrcW * scale * num, plan.SrcH * scale * num);
				}
				else
				{
					XImage xImage = XImage.FromFile(source.DrawPath);
					list2.Add(xImage);
					xGraphics.DrawImage(xImage, new XRect(xRect.X - plan.CropX * scale * num, xRect.Y - plan.CropY * scale * num, plan.SrcW * scale * num, plan.SrcH * scale * num));
				}
				xGraphics.Restore();
				if (s.CutMarks && plan.BorderMm >= 1.5)
				{
					DrawCutMarks(xGraphics, xRect, plan.BorderMm * num);
				}
				double point = pdfPage.Height.Point;
				pdfPage.TrimBox = new PdfRectangle(new XRect(xRect.X, point - xRect.Y - xRect.Height, xRect.Width, xRect.Height));
				pdfPage.ArtBox = pdfPage.TrimBox;
				pdfPage.BleedBox = new PdfRectangle(new XRect(0.0, 0.0, pdfPage.Width.Point, point));
			}
			pdfDocument.Save(outPdf);
		}
		finally
		{
			foreach (XImage item2 in list2)
			{
				try
				{
					item2.Dispose();
				}
				catch
				{
				}
			}
			foreach (XPdfForm item3 in list3)
			{
				try
				{
					item3.Dispose();
				}
				catch
				{
				}
			}
			foreach (string item4 in list)
			{
				try
				{
					File.Delete(item4);
				}
				catch
				{
				}
			}
		}
	}

	private static void DrawForm(XGraphics gfx, XPdfForm form, Source src, double x, double y, double w, double h)
	{
		int rotate = src.Rotate;
		bool flag = ((rotate == 90 || rotate == 270) ? true : false);
		bool flag2 = flag;
		double num = ((form.PointHeight > 0.0) ? (form.PointWidth / form.PointHeight) : 1.0);
		bool flag3 = flag2 && h > 0.0 && w > 0.0 && Math.Abs(num - h / w) < Math.Abs(num - w / h);
		if (!flag2 || !flag3)
		{
			gfx.DrawImage(form, new XRect(x, y, w, h));
		}
		else
		{
			gfx.DrawImage(form, new XRect(x, y + (h - w), h, w));
		}
	}

	private static void DrawCutMarks(XGraphics gfx, XRect d, double borderPt)
	{
		double num = Math.Min(2.834645669291339, borderPt * 0.3);
		double num2 = Math.Min(14.173228346456694, borderPt - num);
		if (num2 < 1.0)
		{
			return;
		}
		XPen pen = new XPen(XColors.Black, 0.25);
		double x = d.X;
		double num3 = d.X + d.Width;
		double y = d.Y;
		double num4 = d.Y + d.Height;
		(double, double)[] array = new (double, double)[2]
		{
			(x, -1.0),
			(num3, 1.0)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(double, double) tuple = array[i];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			double[] array2 = new double[2] { y, num4 };
			foreach (double num5 in array2)
			{
				gfx.DrawLine(pen, item + item2 * num, num5, item + item2 * (num + num2), num5);
			}
		}
		array = new (double, double)[2]
		{
			(y, -1.0),
			(num4, 1.0)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(double, double) tuple2 = array[i];
			double item3 = tuple2.Item1;
			double item4 = tuple2.Item2;
			double[] array2 = new double[2] { x, num3 };
			foreach (double num6 in array2)
			{
				gfx.DrawLine(pen, num6, item3 + item4 * num, num6, item3 + item4 * (num + num2));
			}
		}
	}

	private static XColor ToX((float R, float G, float B) c)
	{
		return XColor.FromArgb(Clamp255(c.R), Clamp255(c.G), Clamp255(c.B));
	}

	private static void DrawBackground(XGraphics gfx, Item it, Source src, Plan plan, BorderFitSettings s, BorderFillSettings f, bool preview, List<string> temps, List<XImage> images)
	{
		double num = 2.834645669291339;
		XRect rect = new XRect(0.0, 0.0, plan.PageW * num, plan.PageH * num);
		string text = (f.Fill ?? "match").ToLowerInvariant();
		if (text == "solid" || text == "gradient")
		{
			bool flag = TryParseHex(f.Color1, out (float, float, float) c);
			bool flag2 = TryParseHex(f.Color2, out (float, float, float) c2);
			bool flag3 = !flag;
			bool flag4 = text == "gradient" && !flag2;
			if (flag3 | flag4)
			{
				EdgePalette edgePalette = Sample(it, f);
				if (flag3)
				{
					string hex;
					if (text == "solid")
					{
						hex = edgePalette.Dominant;
					}
					else
					{
						hex = ((f.GradientDir == 1) ? edgePalette.Left : edgePalette.Top);
					}
					TryParseHex(hex, out c);
				}
				if (flag4)
				{
					TryParseHex((f.GradientDir == 1) ? edgePalette.Right : edgePalette.Bottom, out c2);
				}
			}
			if (text == "solid")
			{
				gfx.DrawRectangle(new XSolidBrush(ToX(c)), rect);
				return;
			}
			var (point, point2) = f.GradientDir switch
			{
				1 => (new XPoint(0.0, 0.0), new XPoint(rect.Width, 0.0)), 
				2 => (new XPoint(0.0, 0.0), new XPoint(rect.Width, rect.Height)), 
				_ => (new XPoint(0.0, 0.0), new XPoint(0.0, rect.Height)), 
			};
			gfx.DrawRectangle(new XLinearGradientBrush(point, point2, ToX(c), ToX(c2)), rect);
			return;
		}
		int num2 = (preview ? Math.Min(s.RasterDpi, 110) : Math.Clamp(s.RasterDpi, 72, 400));
		double dpi = Math.Clamp((double)num2 * plan.Scale, 40.0, 300.0);
		using SKBitmap bmp = RenderSource(it, src, dpi);
		using SKBitmap crop = Crop(bmp, plan, src);
		string text2 = TempFiles.Work("bf_bg_", ".jpg");
		temps.Add(text2);
		if (text == "mirror")
		{
			MirrorBackground(crop, plan, num2, text2);
		}
		else
		{
			MatchBackground(crop, plan, num2, f.Smooth, text2);
		}
		XImage xImage = XImage.FromFile(text2);
		images.Add(xImage);
		gfx.DrawImage(xImage, rect);
	}

	private static void MatchBackground(SKBitmap crop, Plan plan, int dpi, double smooth, string outJpg)
	{
		double num = (double)dpi / 25.4;
		int num2 = Math.Max(2, (int)Math.Round(plan.PageW * num));
		int num3 = Math.Max(2, (int)Math.Round(plan.PageH * num));
		double num4 = plan.DesignX * num;
		double num5 = plan.DesignY * num;
		double num6 = plan.DesignW * num;
		double num7 = plan.DesignH * num;
		Lines lines = EdgeLines(crop);
		double num8 = Math.Clamp(smooth, 0.0, 100.0) / 100.0;
		float[] array = Resample(lines.Top, Math.Max(2, (int)Math.Round(num6)));
		float[] array2 = Resample(lines.Bottom, Math.Max(2, (int)Math.Round(num6)));
		float[] array3 = Resample(lines.Left, Math.Max(2, (int)Math.Round(num7)));
		float[] array4 = Resample(lines.Right, Math.Max(2, (int)Math.Round(num7)));
		float[][] array5 = new float[4][] { array, array2, array3, array4 };
		foreach (float[] array6 in array5)
		{
			int num9 = array6.Length / 3;
			if (num8 >= 0.995)
			{
				(float, float, float) tuple = Mean(array6);
				for (int j = 0; j < num9; j++)
				{
					array6[j * 3] = tuple.Item1;
					array6[j * 3 + 1] = tuple.Item2;
					array6[j * 3 + 2] = tuple.Item3;
				}
			}
			else
			{
				BilateralBlur(array6, num8 * num8 * 0.35 * (double)num9 + 0.5);
			}
		}
		byte[] array7 = new byte[num2 * num3 * 4];
		(float, float, float) tuple2 = At(array, 0);
		(float, float, float) tuple3 = At(array, -1);
		(float, float, float) tuple4 = At(array2, 0);
		(float, float, float) tuple5 = At(array2, -1);
		(float, float, float) tuple6 = At(array3, 0);
		(float, float, float) tuple7 = At(array3, -1);
		(float, float, float) tuple8 = At(array4, 0);
		(float, float, float) tuple9 = At(array4, -1);
		int num10 = (int)Math.Floor(num4);
		int num11 = (int)Math.Ceiling(num4 + num6);
		int num12 = (int)Math.Floor(num5);
		int num13 = (int)Math.Ceiling(num5 + num7);
		for (int k = 0; k < num3; k++)
		{
			bool flag = k >= num12 && k < num13;
			for (int l = 0; l < num2; l++)
			{
				bool flag2 = l >= num10 && l < num11;
				(float, float, float) tuple10;
				if (flag2 & flag)
				{
					int num14 = l - num10;
					int val = num11 - 1 - l;
					int num15 = k - num12;
					int num16 = num13 - 1 - k;
					int num17 = Math.Min(Math.Min(num14, val), Math.Min(num15, num16));
					if (num17 == num15)
					{
						tuple10 = At(array, num14);
					}
					else if (num17 == num16)
					{
						tuple10 = At(array2, num14);
					}
					else
					{
						tuple10 = ((num17 == num14) ? At(array3, num15) : At(array4, num15));
					}
				}
				else if (flag2)
				{
					tuple10 = ((k < num12) ? At(array, l - num10) : At(array2, l - num10));
				}
				else if (flag)
				{
					tuple10 = ((l < num10) ? At(array3, k - num12) : At(array4, k - num12));
				}
				else
				{
					double num18 = ((l < num10) ? (num10 - l) : (l - num11 + 1));
					double num19 = ((k < num12) ? (num12 - k) : (k - num13 + 1));
					double num20 = num19 / Math.Max(1E-06, num18 + num19);
					(float, float, float) tuple11;
					if (k >= num12)
					{
						tuple11 = ((l < num10) ? tuple4 : tuple5);
					}
					else
					{
						tuple11 = ((l < num10) ? tuple2 : tuple3);
					}
					(float, float, float) tuple12;
					if (l >= num10)
					{
						tuple12 = ((k < num12) ? tuple8 : tuple9);
					}
					else
					{
						tuple12 = ((k < num12) ? tuple6 : tuple7);
					}
					tuple10 = ((float)((double)tuple12.Item1 + (double)(tuple11.Item1 - tuple12.Item1) * num20), (float)((double)tuple12.Item2 + (double)(tuple11.Item2 - tuple12.Item2) * num20), (float)((double)tuple12.Item3 + (double)(tuple11.Item3 - tuple12.Item3) * num20));
				}
				int num21 = (k * num2 + l) * 4;
				array7[num21] = (byte)Clamp255(tuple10.Item3);
				array7[num21 + 1] = (byte)Clamp255(tuple10.Item2);
				array7[num21 + 2] = (byte)Clamp255(tuple10.Item1);
				array7[num21 + 3] = byte.MaxValue;
			}
		}
		SaveJpeg(array7, num2, num3, outJpg);
	}

	private static void BilateralBlur(float[] line, double sigma)
	{
		int num = line.Length / 3;
		if (num < 3 || sigma < 0.6)
		{
			return;
		}
		int num2 = (int)Math.Min(Math.Ceiling(sigma * 2.5), num);
		double num3 = 2.0 * sigma * sigma;
		double num4 = 1568.0;
		double[] array = new double[num2 + 1];
		for (int i = 0; i <= num2; i++)
		{
			array[i] = Math.Exp((0.0 - (double)i * (double)i) / num3);
		}
		float[] array2 = new float[line.Length];
		for (int j = 0; j < num; j++)
		{
			double num5 = line[j * 3];
			double num6 = line[j * 3 + 1];
			double num7 = line[j * 3 + 2];
			double num8 = 0.0;
			double num9 = 0.0;
			double num10 = 0.0;
			double num11 = 0.0;
			int num12 = Math.Max(0, j - num2);
			int num13 = Math.Min(num - 1, j + num2);
			for (int k = num12; k <= num13; k++)
			{
				double num14 = (double)line[k * 3] - num5;
				double num15 = (double)line[k * 3 + 1] - num6;
				double num16 = (double)line[k * 3 + 2] - num7;
				double num17 = array[Math.Abs(k - j)] * Math.Exp((0.0 - (num14 * num14 + num15 * num15 + num16 * num16)) / num4);
				num8 += num17 * (double)line[k * 3];
				num9 += num17 * (double)line[k * 3 + 1];
				num10 += num17 * (double)line[k * 3 + 2];
				num11 += num17;
			}
			array2[j * 3] = (float)(num8 / num11);
			array2[j * 3 + 1] = (float)(num9 / num11);
			array2[j * 3 + 2] = (float)(num10 / num11);
		}
		Array.Copy(array2, line, line.Length);
	}

	private static void MirrorBackground(SKBitmap crop, Plan plan, int dpi, string outJpg)
	{
		double num = (double)dpi / 25.4;
		int width = Math.Max(2, (int)Math.Round(plan.PageW * num));
		int height = Math.Max(2, (int)Math.Round(plan.PageH * num));
		float num2 = (float)(plan.DesignX * num);
		float num3 = (float)(plan.DesignY * num);
		float num4 = (float)(plan.DesignW * num);
		float num5 = (float)(plan.DesignH * num);
		using SKBitmap bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
		using SKCanvas sKCanvas = new SKCanvas(bitmap);
		sKCanvas.Clear(SKColors.White);
		using SKPaint paint = new SKPaint
		{
			IsAntialias = false
		};
		using SKImage image = SKImage.FromBitmap(crop);
		SKSamplingOptions sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
		for (int i = -1; i <= 1; i++)
		{
			for (int j = -1; j <= 1; j++)
			{
				sKCanvas.Save();
				float dx = num2 + (float)j * num4 + num4 / 2f;
				float dy = num3 + (float)i * num5 + num5 / 2f;
				sKCanvas.Translate(dx, dy);
				sKCanvas.Scale((j == 0) ? 1 : (-1), (i == 0) ? 1 : (-1));
				sKCanvas.DrawImage(image, new SKRect((0f - num4) / 2f, (0f - num5) / 2f, num4 / 2f, num5 / 2f), sampling, paint);
				sKCanvas.Restore();
			}
		}
		using SKImage sKImage = SKImage.FromBitmap(bitmap);
		using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Jpeg, 90);
		using FileStream target = File.Create(outJpg);
		sKData.SaveTo(target);
	}

	private static void SaveJpeg(byte[] bgra, int w, int h, string path)
	{
		using SKImage sKImage = SKImage.FromPixelCopy(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque), bgra);
		using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Jpeg, 90);
		using FileStream target = File.Create(path);
		sKData.SaveTo(target);
	}

	private static (float R, float G, float B) At(float[] line, int i)
	{
		int num = line.Length / 3;
		if (num == 0)
		{
			return (R: 255f, G: 255f, B: 255f);
		}
		if (i < 0)
		{
			i += num;
		}
		i = Math.Clamp(i, 0, num - 1);
		return (R: line[i * 3], G: line[i * 3 + 1], B: line[i * 3 + 2]);
	}

	private static (float R, float G, float B) Mix((float R, float G, float B) a, (float R, float G, float B) b)
	{
		return (R: (a.R + b.R) / 2f, G: (a.G + b.G) / 2f, B: (a.B + b.B) / 2f);
	}

	private static float[] Resample(float[] line, int n)
	{
		int num = line.Length / 3;
		float[] array = new float[n * 3];
		if (num == 0)
		{
			Array.Fill(array, 255f);
			return array;
		}
		for (int i = 0; i < n; i++)
		{
			double num2 = ((double)i + 0.5) / (double)n * (double)num - 0.5;
			int num3 = (int)Math.Floor(num2);
			int value = num3 + 1;
			double num4 = num2 - (double)num3;
			num3 = Math.Clamp(num3, 0, num - 1);
			value = Math.Clamp(value, 0, num - 1);
			for (int j = 0; j < 3; j++)
			{
				array[i * 3 + j] = (float)((double)line[num3 * 3 + j] * (1.0 - num4) + (double)line[value * 3 + j] * num4);
			}
		}
		return array;
	}

	private static void Blur1D(float[] line, double sigma)
	{
		int num = line.Length / 3;
		if (num < 3 || sigma < 0.6)
		{
			return;
		}
		int num2 = Math.Max(1, (int)Math.Round(Math.Sqrt(sigma * sigma * 12.0 / 3.0 + 1.0) / 2.0));
		float[] array = new float[line.Length];
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				double num3 = 0.0;
				for (int k = -num2; k <= num2; k++)
				{
					num3 += (double)line[Math.Clamp(k, 0, num - 1) * 3 + j];
				}
				for (int l = 0; l < num; l++)
				{
					array[l * 3 + j] = (float)(num3 / (double)(2 * num2 + 1));
					int num4 = Math.Clamp(l - num2, 0, num - 1);
					int num5 = Math.Clamp(l + num2 + 1, 0, num - 1);
					num3 += (double)(line[num5 * 3 + j] - line[num4 * 3 + j]);
				}
			}
			Array.Copy(array, line, line.Length);
		}
	}

	public static string RenderPreviewPng(Item it, BorderFitSettings s, BorderFillSettings f, int dpi, string pngPath)
	{
		string text = TempFiles.Work("bf_prev_", ".pdf");
		try
		{
			Export(new Item[1] { it }, s, (int _) => f, text, null, preview: true);
			using SKBitmap bitmap = Conversion.ToImage(File.ReadAllBytes(text), 0, null, new RenderOptions(dpi));
			using SKImage sKImage = SKImage.FromBitmap(bitmap);
			using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 100);
			using FileStream target = File.Create(pngPath);
			sKData.SaveTo(target);
			return pngPath;
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static string OutputPathFor(string input, string slug, string pre, string suf)
	{
		string path = Path.GetDirectoryName(input) ?? ".";
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(input);
		string text = Path.Combine(path, $"{pre}{fileNameWithoutExtension}_{slug}{suf}.pdf");
		int num = 2;
		while (File.Exists(text) && num < 100)
		{
			text = Path.Combine(path, $"{pre}{fileNameWithoutExtension}_{slug}{suf}({num}).pdf");
			num++;
		}
		return text;
	}
}
