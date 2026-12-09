using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SkiaSharp;

namespace SunderImpose;

public static class PlateInk
{
	public sealed class Separations
	{
		public int Width;

		public int Height;

		public byte[][] Ink = new byte[4][];

		public double[] Coverage = new double[4];

		public bool Exact;
	}

	public const double Dpi = 50.8;

	public static readonly string[] Names = new string[4] { "Cyan", "Magenta", "Yellow", "Black" };

	public static Separations Analyse(string pdfPath, int page)
	{
		PressEngine.Ink ink = PressEngine.Seps(pdfPath, page, 50.8);
		if (ink != null)
		{
			return ink.Seps;
		}
		return Estimate(pdfPath, page);
	}

	public static Separations Estimate(string pdfPath, int page)
	{
		using SKBitmap sKBitmap = PdfRaster.Bytes(File.ReadAllBytes(pdfPath), page, 50.8);
		Separations separations = new Separations
		{
			Width = sKBitmap.Width,
			Height = sKBitmap.Height
		};
		int num = separations.Width * separations.Height;
		for (int i = 0; i < 4; i++)
		{
			separations.Ink[i] = new byte[num];
		}
		double[] array = new double[4];
		using SKBitmap sKBitmap2 = sKBitmap.Copy(SKColorType.Rgba8888);
		Span<byte> pixelSpan = sKBitmap2.GetPixelSpan();
		for (int j = 0; j < num; j++)
		{
			double num2 = (double)(int)pixelSpan[j * 4] / 255.0;
			double num3 = (double)(int)pixelSpan[j * 4 + 1] / 255.0;
			double num4 = (double)(int)pixelSpan[j * 4 + 2] / 255.0;
			double num5 = 1.0 - Math.Max(num2, Math.Max(num3, num4));
			double num6 = 0.0;
			double num7 = 0.0;
			double num8 = 0.0;
			if (num5 < 0.999)
			{
				num6 = (1.0 - num2 - num5) / (1.0 - num5);
				num7 = (1.0 - num3 - num5) / (1.0 - num5);
				num8 = (1.0 - num4 - num5) / (1.0 - num5);
			}
			separations.Ink[0][j] = (byte)Math.Round(Math.Clamp(num6, 0.0, 1.0) * 255.0);
			separations.Ink[1][j] = (byte)Math.Round(Math.Clamp(num7, 0.0, 1.0) * 255.0);
			separations.Ink[2][j] = (byte)Math.Round(Math.Clamp(num8, 0.0, 1.0) * 255.0);
			separations.Ink[3][j] = (byte)Math.Round(Math.Clamp(num5, 0.0, 1.0) * 255.0);
			array[0] += num6;
			array[1] += num7;
			array[2] += num8;
			array[3] += num5;
		}
		for (int k = 0; k < 4; k++)
		{
			separations.Coverage[k] = ((num == 0) ? 0.0 : (array[k] / (double)num));
		}
		return separations;
	}

	public static void WritePpf(string path, string job, double sheetWpt, double sheetHpt, Separations front, Separations? back, bool inverted)
	{
		FileStream fs = File.Create(path);
		try
		{
			DateTime now = DateTime.Now;
			TimeSpan utcOffset = TimeZoneInfo.Local.GetUtcOffset(now);
			string text = ((utcOffset < TimeSpan.Zero) ? "-" : "+") + Math.Abs(utcOffset.Hours).ToString("00") + "'" + Math.Abs(utcOffset.Minutes).ToString("00") + "'";
			W("%!PS-Adobe-3.0");
			W("%%CIP3-File Version 2.1");
			W("%%Title: " + job);
			W("%%Creator: PrintJi");
			W("CIP3BeginSheet");
			W("/CIP3AdmJobName " + Ps(job) + " def");
			W("/CIP3AdmSoftware (PrintJi) def");
			W("/CIP3AdmCreationTime (D:" + now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + text + ") def");
			W("/CIP3AdmArtist (Sunder AI Labs) def");
			W("/CIP3AdmSheetName (Sheet 1) def");
			W("/CIP3AdmSheetLay /Left def");
			W("/CIP3AdmPSExtent [ " + F(sheetWpt) + " " + F(sheetHpt) + " ] def");
			W("/CIP3TransferFilmCurveData [ 0 0 1 1 ] def");
			W("/CIP3TransferPlateCurveData [ 0 0 1 1 ] def");
			WriteSide("Front", front);
			if (back != null)
			{
				WriteSide("Back", back);
			}
			W("CIP3EndSheet");
			W("%%CIP3EndOfFile");
		}
		finally
		{
			if (fs != null)
			{
				((IDisposable)fs).Dispose();
			}
		}
		static string F(double v)
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}
		static string Ps(string s)
		{
			return "(" + s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)") + ")";
		}
		void W(string line)
		{
			byte[] bytes = Encoding.ASCII.GetBytes(line + "\n");
			fs.Write(bytes, 0, bytes.Length);
		}
		void WriteSide(string side, Separations s)
		{
			W("CIP3Begin" + side);
			W("/CIP3AdmSeparationNames [ " + string.Join(" ", Names.Select(Ps)) + " ] def");
			W("/CIP3AdmInkColors [ [ 55 -37 -50 ] [ 48 74 -3 ] [ 89 -5 93 ] [ 16 0 0 ] ] def");
			W("CIP3BeginPreviewImage");
			for (int i = 0; i < 4; i++)
			{
				W("CIP3BeginSeparation");
				W("/CIP3PreviewImageWidth " + s.Width + " def");
				W("/CIP3PreviewImageHeight " + s.Height + " def");
				W("/CIP3PreviewImageBitsPerComp 8 def");
				W("/CIP3PreviewImageComponents 1 def");
				W("/CIP3PreviewImageMatrix [ " + s.Width + " 0 0 -" + s.Height + " 0 " + s.Height + " ] def");
				W("/CIP3PreviewImageResolution [ " + F(50.8) + " " + F(50.8) + " ] def");
				W("/CIP3PreviewImageEncoding /Binary def");
				W("/CIP3PreviewImageCompression /None def");
				W("/CIP3PreviewImageByteAlign 1 def");
				W("/CIP3PreviewImageDataSize " + s.Ink[i].Length + " def");
				W("CIP3PreviewImage");
				byte[] array = s.Ink[i];
				byte[] array2 = new byte[array.Length];
				for (int j = 0; j < array.Length; j++)
				{
					array2[j] = (inverted ? array[j] : ((byte)(255 - array[j])));
				}
				fs.Write(array2, 0, array2.Length);
				W("");
				W("CIP3EndSeparation");
			}
			W("CIP3EndPreviewImage");
			W("CIP3End" + side);
		}
	}

	public static string CoverageText(Separations s)
	{
		return $"C {s.Coverage[0] * 100.0:0} % · M {s.Coverage[1] * 100.0:0} % · Y {s.Coverage[2] * 100.0:0} % · K {s.Coverage[3] * 100.0:0} %";
	}
}
