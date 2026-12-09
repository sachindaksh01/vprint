using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PDFtoImage;
using SkiaSharp;
using SunderLicensing;

namespace SunderImpose;

internal static class PrintDesk
{
	public sealed record Answer(bool Ok, string Error, JsonElement Root)
	{
		public bool Flag(string k)
		{
			if (Root.ValueKind == JsonValueKind.Object && Root.TryGetProperty(k, out var value))
			{
				return value.ValueKind == JsonValueKind.True;
			}
			return false;
		}
	}

	public sealed record PrintResult(bool Ok, string Error, int Sheets, string Note);

	private static readonly string Api = "https://printji.in/impose/api".TrimEnd('/') + "/pd.php";

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(25L)
	};

	private static readonly HttpClient Fetch = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(5L)
	};

	public static bool Allowed
	{
		get
		{
			LicenseInfo license = App.License;
			if (license != null && license.State == LicenseState.Active && license.Features != null)
			{
				string serial = license.Serial;
				if (serial != null && serial.Length > 0)
				{
					return license.HasFeature("printdesk");
				}
			}
			return false;
		}
	}

	internal static string CacheDir => Path.Combine(Path.GetTempPath(), "PrintJiDesk");

	private static Task<Answer> Call(object extra, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(async () =>
		{
			_ = 1;
			try
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["serial"] = App.License?.Serial ?? "",
					["fp"] = MachineFingerprint.Get(),
					["ver"] = Telemetry.Version
				};
				PropertyInfo[] properties = extra.GetType().GetProperties();
				foreach (PropertyInfo propertyInfo in properties)
				{
					dictionary[propertyInfo.Name] = propertyInfo.GetValue(extra);
				}
				using StringContent content = new StringContent(JsonSerializer.Serialize(dictionary), Encoding.UTF8, "application/json");
				using HttpResponseMessage resp = await Http.PostAsync(Api, content, ct);
				JsonElement root = JsonSerializer.Deserialize<JsonElement>(await resp.Content.ReadAsStringAsync(ct));
				bool num = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("ok", out var value) && value.ValueKind == JsonValueKind.True;
				string text = ((!num && root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var value2)) ? (value2.GetString() ?? "") : "");
				bool ok = num;
				string error = (num ? "" : ((text.Length > 0) ? text : "The portal did not answer properly — try again."));
				return new Answer(ok, error, root);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return new Answer(Ok: false, "Stopped.", default);
			}
			catch
			{
				return new Answer(Ok: false, "No internet right now — Print Desk needs it to receive files.", default);
			}
		});
	}

	private static string S(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private static int I(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
		{
			return 0;
		}
		return value2;
	}

	private static bool B(JsonElement e, string k)
	{
		if (e.TryGetProperty(k, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static DateTime? D(JsonElement e, string k)
	{
		if (!DateTime.TryParse(S(e, k), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
		{
			return null;
		}
		return result;
	}

	internal static PdShop ReadShop(JsonElement s)
	{
		return new PdShop
		{
			Code = S(s, "code"),
			Link = S(s, "link"),
			Name = S(s, "name"),
			City = S(s, "city"),
			Note = S(s, "note"),
			IsOn = B(s, "is_on"),
			KeepMin = I(s, "keep_min")
		};
	}

	internal static PdOpts ReadOpts(JsonElement o)
	{
		PdOpts pdOpts = new PdOpts();
		if (o.ValueKind != JsonValueKind.Object)
		{
			return pdOpts;
		}
		pdOpts.Copies = Math.Clamp(I(o, "copies"), 1, 99);
		PdOpts pdOpts2 = pdOpts;
		string text = S(o, "sides");
		bool flag = ((text == "2" || text == "2s") ? true : false);
		pdOpts2.Sides = (flag ? S(o, "sides") : "1");
		pdOpts.Colour = ((S(o, "colour") == "col") ? "col" : "bw");
		pdOpts.Range = S(o, "range");
		pdOpts2 = pdOpts;
		int num = I(o, "rot");
		flag = ((num == 90 || num == 180 || num == 270) ? true : false);
		pdOpts2.Rot = (flag ? I(o, "rot") : 0);
		pdOpts2 = pdOpts;
		text = S(o, "fit");
		flag = ((text == "fill" || text == "real") ? true : false);
		pdOpts2.Fit = (flag ? S(o, "fit") : "fit");
		if (o.TryGetProperty("crop", out var value) && value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 4)
		{
			double[] array = (from x in value.EnumerateArray()
				select (x.ValueKind != JsonValueKind.Number) ? 0.0 : x.GetDouble()).ToArray();
			if (array[2] >= 0.05 && array[3] >= 0.05 && array[0] >= 0.0 && array[1] >= 0.0 && array[0] + array[2] <= 1.001 && array[1] + array[3] <= 1.001)
			{
				pdOpts.Crop = array;
			}
		}
		return pdOpts;
	}

	internal static List<PdJob> ReadJobs(JsonElement root)
	{
		List<PdJob> list = new List<PdJob>();
		if (!root.TryGetProperty("jobs", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			PdJob pdJob = new PdJob
			{
				Id = I(item, "id"),
				Token = I(item, "token"),
				Name = S(item, "name"),
				Mobile = S(item, "mobile"),
				Note = S(item, "note"),
				Status = S(item, "status"),
				By = S(item, "by"),
				Why = S(item, "why"),
				SentUtc = D(item, "sent_utc"),
				DoneUtc = D(item, "done_utc")
			};
			if (item.TryGetProperty("files", out var value2) && value2.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value2.EnumerateArray())
				{
					List<PdFile> files = pdJob.Files;
					PdFile pdFile = new PdFile();
					pdFile.Id = I(item2, "id");
					pdFile.Name = S(item2, "name");
					PdFile pdFile2 = pdFile;
					string text = S(item2, "kind");
					bool flag = ((text == "jpg" || text == "png") ? true : false);
					pdFile2.Kind = (flag ? S(item2, "kind") : "pdf");
					pdFile.Bytes = I(item2, "bytes");
					pdFile.Pages = Math.Max(1, I(item2, "pages"));
					pdFile.Here = B(item2, "here");
					pdFile.Opts = (item2.TryGetProperty("opts", out var value3) ? ReadOpts(value3) : new PdOpts());
					files.Add(pdFile);
				}
			}
			list.Add(pdJob);
		}
		return list;
	}

	public static async Task<(PdShop? Shop, string Error)> ShopAsync()
	{
		Answer answer = await Call(new
		{
			action = "shop"
		});
		JsonElement value;
		return (answer.Ok && answer.Root.TryGetProperty("shop", out value)) ? (Shop: ReadShop(value), Error: "") : (Shop: null, Error: answer.Error);
	}

	public static async Task<(PdShop? Shop, string Error)> SaveShopAsync(PdShop s)
	{
		Answer answer = await Call(new
		{
			action = "save",
			name = s.Name,
			city = s.City,
			note = s.Note,
			is_on = s.IsOn,
			keep_min = s.KeepMin
		});
		JsonElement value;
		return (answer.Ok && answer.Root.TryGetProperty("shop", out value)) ? (Shop: ReadShop(value), Error: "") : (Shop: null, Error: answer.Error);
	}

	public static async Task<(PdShop? Shop, List<PdJob>? Jobs, string Error)> ListAsync(CancellationToken ct = default(CancellationToken))
	{
		Answer answer = await Call(new
		{
			action = "list"
		}, ct);
		if (!answer.Ok)
		{
			return (Shop: null, Jobs: null, Error: answer.Error);
		}
		JsonElement value;
		return (Shop: answer.Root.TryGetProperty("shop", out value) ? ReadShop(value) : null, Jobs: ReadJobs(answer.Root), Error: "");
	}

	public static async Task<string> SaveOptsAsync(PdFile f)
	{
		return (await Call(new
		{
			action = "opts",
			file_id = f.Id,
			opts = f.Opts.Wire()
		})).Error;
	}

	public static async Task<string> TakeAsync(int jobId)
	{
		return (await Call(new
		{
			action = "take",
			job_id = jobId,
			pc = Environment.MachineName
		})).Error;
	}

	public static async Task<string> ReleaseAsync(int jobId)
	{
		return (await Call(new
		{
			action = "release",
			job_id = jobId
		})).Error;
	}

	public static async Task<string> DoneAsync(int jobId)
	{
		return (await Call(new
		{
			action = "done",
			job_id = jobId
		})).Error;
	}

	public static async Task<string> RefuseAsync(int jobId, string why)
	{
		return (await Call(new
		{
			action = "refuse",
			job_id = jobId,
			why = why
		})).Error;
	}

	private static string CachePath(PdJob j, PdFile f)
	{
		return Path.Combine(CacheDir, j.Id.ToString(), f.Id + "." + f.Kind);
	}

	public static async Task<(string? Path, string Error)> LocalAsync(PdJob j, PdFile f, CancellationToken ct = default(CancellationToken))
	{
		string p = CachePath(j, f);
		try
		{
			if (File.Exists(p) && new FileInfo(p).Length > 0)
			{
				return (Path: p, Error: "");
			}
		}
		catch
		{
		}
		Answer answer = await Call(new
		{
			action = "url",
			file_id = f.Id
		}, ct);
		if (!answer.Ok)
		{
			return (Path: null, Error: answer.Error);
		}
		string url = S(answer.Root, "url");
		return await Task.Run(async () =>
		{
			_ = 2;
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(p));
				string tmp = p + ".part";
				using (HttpResponseMessage resp = await Fetch.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
				{
					if (!resp.IsSuccessStatusCode)
					{
						return ((string, string))(null, "The file could not be fetched (storage said " + (int)resp.StatusCode + ").");
					}
					await using FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 131072, useAsync: true);
					await resp.Content.CopyToAsync(fs, ct);
				}
				File.Move(tmp, p, overwrite: true);
				return (p, "");
			}
			catch (OperationCanceledException)
			{
				return ((string, string))(null, "Stopped.");
			}
			catch
			{
				return ((string, string))(null, "The file could not be fetched — check the internet and try again.");
			}
		});
	}

	public static void Forget(int jobId)
	{
		try
		{
			Directory.Delete(Path.Combine(CacheDir, jobId.ToString()), recursive: true);
		}
		catch
		{
		}
	}

	public static void ForgetAll()
	{
		try
		{
			if (Directory.Exists(CacheDir))
			{
				Directory.Delete(CacheDir, recursive: true);
			}
		}
		catch
		{
		}
	}

	public static List<int> Pages(string? range, int n)
	{
		List<int> list = new List<int>();
		HashSet<int> hashSet = new HashSet<int>();
		string[] array = (range ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = array[i].Split('-', StringSplitOptions.TrimEntries);
			int num = array2.Length;
			bool flag = ((num < 1 || num > 2) ? true : false);
			if (flag || !int.TryParse(array2[0], out var result))
			{
				continue;
			}
			int result2 = result;
			if (array2.Length == 2 && !int.TryParse(array2[1], out result2))
			{
				continue;
			}
			if (result > result2)
			{
				int num2 = result2;
				result2 = result;
				result = num2;
			}
			for (int j = Math.Max(1, result); j <= Math.Min(n, result2); j++)
			{
				if (hashSet.Add(j))
				{
					list.Add(j);
				}
			}
		}
		if (list.Count == 0)
		{
			for (int k = 1; k <= n; k++)
			{
				list.Add(k);
			}
		}
		return list;
	}

	public static (int Pages, int Sheets) Count(PdFile f)
	{
		int count = Pages(f.Opts.Range, f.Pages).Count;
		return (Pages: count * f.Opts.Copies, Sheets: ((f.Opts.Sides == "1") ? count : ((count + 1) / 2)) * f.Opts.Copies);
	}

	public static SKBitmap RawPage(string path, bool pdf, int page1, int dpi, int maxSide)
	{
		double usedDpi;
		return RawPage(path, pdf, page1, dpi, maxSide, out usedDpi);
	}

	public static SKBitmap RawPage(string path, bool pdf, int page1, int dpi, int maxSide, out double usedDpi)
	{
		usedDpi = 0.0;
		if (pdf)
		{
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			{
				SizeF pageSize = Conversion.GetPageSize(fileStream, page1 - 1, leaveOpen: true);
				double val = Math.Max(pageSize.Width, pageSize.Height);
				int num = (int)Math.Clamp(Math.Min(dpi, (double)maxSide / Math.Max(1.0, val) * 72.0), 20.0, 600.0);
				fileStream.Position = 0L;
				usedDpi = num;
				Index page2 = page1 - 1;
				SKColor? backgroundColor = SKColors.White;
				return Conversion.ToImage(fileStream, page2, leaveOpen: true, null, new PDFtoImage.RenderOptions(num, null, null, WithAnnotations: false, WithFormFill: false, WithAspectRatio: false, PdfRotation.Rotate0, PdfAntiAliasing.All, backgroundColor));
			}
		}
		using SKCodec sKCodec = SKCodec.Create(path) ?? throw new InvalidDataException("This photo cannot be read.");
		SKBitmap sKBitmap = SKBitmap.Decode(sKCodec) ?? throw new InvalidDataException("This photo cannot be read.");
		int num2 = sKCodec.EncodedOrigin switch
		{
			SKEncodedOrigin.RightTop => 90, 
			SKEncodedOrigin.BottomRight => 180, 
			SKEncodedOrigin.LeftBottom => 270, 
			_ => 0, 
		};
		SKBitmap sKBitmap2 = ((num2 == 0) ? sKBitmap : Turn(sKBitmap, num2, dispose: true));
		int num3 = Math.Max(sKBitmap2.Width, sKBitmap2.Height);
		if (num3 <= maxSide)
		{
			return sKBitmap2;
		}
		double num4 = (double)maxSide / (double)num3;
		SKBitmap result = sKBitmap2.Resize(new SKImageInfo(Math.Max(1, (int)((double)sKBitmap2.Width * num4)), Math.Max(1, (int)((double)sKBitmap2.Height * num4))), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
		sKBitmap2.Dispose();
		return result;
	}

	private static SKBitmap Turn(SKBitmap src, int rot, bool dispose)
	{
		bool flag = rot % 180 != 0;
		SKBitmap sKBitmap = new SKBitmap(flag ? src.Height : src.Width, flag ? src.Width : src.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
		using (SKCanvas sKCanvas = new SKCanvas(sKBitmap))
		{
			sKCanvas.Clear(SKColors.White);
			sKCanvas.Translate((float)sKBitmap.Width / 2f, (float)sKBitmap.Height / 2f);
			sKCanvas.RotateDegrees(rot);
			sKCanvas.DrawBitmap(src, (float)(-src.Width) / 2f, (float)(-src.Height) / 2f);
		}
		if (dispose)
		{
			src.Dispose();
		}
		return sKBitmap;
	}

	public static SKBitmap Shaped(SKBitmap raw, PdOpts o)
	{
		SKBitmap sKBitmap = ((o.Rot == 0) ? raw : Turn(raw, o.Rot, dispose: true));
		double[] crop = o.Crop;
		if (crop == null || crop.Length != 4)
		{
			return sKBitmap;
		}
		int num = Math.Clamp((int)Math.Round(crop[0] * (double)sKBitmap.Width), 0, sKBitmap.Width - 1);
		int num2 = Math.Clamp((int)Math.Round(crop[1] * (double)sKBitmap.Height), 0, sKBitmap.Height - 1);
		int num3 = Math.Clamp((int)Math.Round(crop[2] * (double)sKBitmap.Width), 1, sKBitmap.Width - num);
		int num4 = Math.Clamp((int)Math.Round(crop[3] * (double)sKBitmap.Height), 1, sKBitmap.Height - num2);
		SKBitmap sKBitmap2 = new SKBitmap(num3, num4, SKColorType.Bgra8888, SKAlphaType.Premul);
		using (SKCanvas sKCanvas = new SKCanvas(sKBitmap2))
		{
			sKCanvas.Clear(SKColors.White);
			sKCanvas.DrawBitmap(sKBitmap, new SKRect(num, num2, num + num3, num2 + num4), new SKRect(0f, 0f, num3, num4));
		}
		sKBitmap.Dispose();
		return sKBitmap2;
	}

	public static BitmapSource ToWpf(SKBitmap b)
	{
		using SKBitmap sKBitmap = ((b.ColorType == SKColorType.Bgra8888) ? null : b.Copy(SKColorType.Bgra8888));
		SKBitmap sKBitmap2 = sKBitmap ?? b;
		BitmapSource bitmapSource = BitmapSource.Create(sKBitmap2.Width, sKBitmap2.Height, 96.0, 96.0, PixelFormats.Pbgra32, null, sKBitmap2.GetPixels(), sKBitmap2.RowBytes * sKBitmap2.Height, sKBitmap2.RowBytes);
		((Freezable)bitmapSource).Freeze();
		return bitmapSource;
	}

	private static Bitmap ToGdi(SKBitmap b)
	{
		using (SKBitmap sKBitmap = ((b.ColorType == SKColorType.Bgra8888) ? null : b.Copy(SKColorType.Bgra8888)))
		{
			SKBitmap sKBitmap2 = sKBitmap ?? b;
			Bitmap bitmap = new Bitmap(sKBitmap2.Width, sKBitmap2.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
			BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, sKBitmap2.Width, sKBitmap2.Height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
			try
			{
				unsafeCopy(sKBitmap2.GetPixels(), bitmapData.Scan0, sKBitmap2.RowBytes, bitmapData.Stride, sKBitmap2.Height);
			}
			finally
			{
				bitmap.UnlockBits(bitmapData);
			}
			return bitmap;
		}
		static void unsafeCopy(nint from, nint to, int fromStride, int toStride, int rows)
		{
			int num = Math.Min(fromStride, toStride);
			byte[] array = new byte[num];
			for (int i = 0; i < rows; i++)
			{
				Marshal.Copy(from + i * fromStride, array, 0, num);
				Marshal.Copy(array, 0, to + i * toStride, num);
			}
		}
	}

	public static List<string> Printers()
	{
		List<string> list = new List<string>();
		try
		{
			foreach (string installedPrinter in PrinterSettings.InstalledPrinters)
			{
				list.Add(installedPrinter);
			}
		}
		catch
		{
		}
		return list;
	}

	public static string WindowsDefault()
	{
		try
		{
			return new PrinterSettings().PrinterName ?? "";
		}
		catch
		{
			return "";
		}
	}

	public static (bool Valid, bool Duplex, bool Colour) Can(string printer)
	{
		try
		{
			PrinterSettings printerSettings = new PrinterSettings
			{
				PrinterName = printer
			};
			return (Valid: printerSettings.IsValid, Duplex: printerSettings.CanDuplex, Colour: printerSettings.SupportsColor);
		}
		catch
		{
			return (Valid: false, Duplex: false, Colour: false);
		}
	}

	public static List<string> Papers(string printer)
	{
		List<string> list = new List<string>();
		try
		{
			foreach (PaperSize paperSize in new PrinterSettings
			{
				PrinterName = printer
			}.PaperSizes)
			{
				if (!string.IsNullOrWhiteSpace(paperSize.PaperName) && !list.Contains(paperSize.PaperName))
				{
					list.Add(paperSize.PaperName);
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static string PrinterFor(PdFile f, PdLocal local, List<string> installed)
	{
		string[] array = new string[3]
		{
			f.Printer,
			(f.Opts.Colour == "col") ? local.ColPrinter : local.BwPrinter,
			WindowsDefault()
		};
		foreach (string text in array)
		{
			if (text.Length > 0 && installed.Contains(text))
			{
				return text;
			}
		}
		return installed.FirstOrDefault() ?? "";
	}

	public static List<int> Run(List<int> pages, int loops, bool duplex)
	{
		List<int> list = new List<int>();
		for (int i = 0; i < loops; i++)
		{
			list.AddRange(pages);
			if (duplex && pages.Count % 2 == 1 && i < loops - 1)
			{
				list.Add(0);
			}
		}
		return list;
	}

	public static PrintResult Print(string path, PdFile f, string printer, string paperName, string docName, Action<int, int>? progress, CancellationToken ct, string? toFile = null)
	{
		PdOpts o = f.Opts;
		List<int> list = Pages(o.Range, f.Pages);
		double dpiUsed;
		try
		{
			using PrintDocument printDocument = new PrintDocument
			{
				PrintController = new StandardPrintController(),
				DocumentName = docName
			};
			printDocument.PrinterSettings.PrinterName = printer;
			if (!printDocument.PrinterSettings.IsValid)
			{
				return new PrintResult(Ok: false, "The printer \"" + printer + "\" is not available on this PC.", 0, "");
			}
			string note = "";
			if (toFile != null)
			{
				printDocument.PrinterSettings.PrintToFile = true;
				printDocument.PrinterSettings.PrintFileName = toFile;
			}
			bool flag = o.Sides != "1" && list.Count > 1;
			if (flag && !printDocument.PrinterSettings.CanDuplex)
			{
				flag = false;
				note = "This printer cannot print both sides by itself — it was printed on one side.";
			}
			printDocument.PrinterSettings.Duplex = ((!flag) ? Duplex.Simplex : ((o.Sides == "2s") ? Duplex.Horizontal : Duplex.Vertical));
			printDocument.DefaultPageSettings.Color = o.Colour == "col";
			foreach (PaperSize paperSize in printDocument.PrinterSettings.PaperSizes)
			{
				if (string.Equals(paperSize.PaperName, paperName, StringComparison.OrdinalIgnoreCase))
				{
					printDocument.DefaultPageSettings.PaperSize = paperSize;
					break;
				}
			}
			int num = Math.Clamp(o.Copies, 1, 99);
			int loops = 1;
			if (num > 1)
			{
				if (printDocument.PrinterSettings.MaximumCopies >= num && !flag)
				{
					printDocument.PrinterSettings.Copies = (short)num;
					printDocument.PrinterSettings.Collate = true;
				}
				else
				{
					loops = num;
				}
			}
			List<int> run = Run(list, loops, flag);
			int at = 0;
			SKBitmap next = null;
			Exception failed = null;
			dpiUsed = 0.0;
			printDocument.QueryPageSettings += (object _, QueryPageSettingsEventArgs e) =>
			{
				try
				{
					if (at < run.Count && run[at] != 0)
					{
						next?.Dispose();
						next = Load(run[at]);
						e.PageSettings.Landscape = next.Width > next.Height;
					}
				}
				catch (Exception ex2)
				{
					failed = ex2;
					e.Cancel = true;
				}
			};
			printDocument.PrintPage += (object _, PrintPageEventArgs e) =>
			{
				try
				{
					if (ct.IsCancellationRequested)
					{
						e.Cancel = true;
					}
					else
					{
						if (run[at] != 0)
						{
							Graphics graphics = e.Graphics;
							if (graphics != null)
							{
								if (next == null)
								{
									next = Load(run[at]);
								}
								using Bitmap bmp = ToGdi(next);
								Draw(graphics, bmp, o, dpiUsed);
								next.Dispose();
								next = null;
							}
						}
						at++;
						progress?.Invoke(at, run.Count);
						e.HasMorePages = at < run.Count;
					}
				}
				catch (Exception ex2)
				{
					failed = ex2;
					e.Cancel = true;
				}
			};
			printDocument.Print();
			next?.Dispose();
			if (failed != null)
			{
				return new PrintResult(Ok: false, "Could not print: " + PrivacyGuard.Clean(failed.Message, 120), 0, "");
			}
			if (ct.IsCancellationRequested)
			{
				return new PrintResult(Ok: false, "Stopped — the pages already sent to the printer will still come out.", 0, "");
			}
			int sheets = (flag ? ((list.Count + 1) / 2) : list.Count) * num;
			return new PrintResult(Ok: true, "", sheets, note);
		}
		catch (Exception ex)
		{
			return new PrintResult(Ok: false, "Could not print: " + PrivacyGuard.Clean(ex.Message, 120), 0, "");
		}
		SKBitmap Load(int page1)
		{
			return Shaped(RawPage(path, f.IsPdf, (!f.IsPdf) ? 1 : page1, 300, 5200, out dpiUsed), o);
		}
	}

	private static void Draw(Graphics g, Bitmap bmp, PdOpts o, double dpi)
	{
		RectangleF visibleClipBounds = g.VisibleClipBounds;
		double num = bmp.Width;
		double num2 = bmp.Height;
		double num3;
		double num4;
		if (o.Fit == "real" && dpi > 0.0)
		{
			num3 = num / dpi * 100.0;
			num4 = num2 / dpi * 100.0;
			double num5 = Math.Min(1.0, Math.Min((double)visibleClipBounds.Width / num3, (double)visibleClipBounds.Height / num4));
			num3 *= num5;
			num4 *= num5;
		}
		else
		{
			double val = (double)visibleClipBounds.Width / num;
			double val2 = (double)visibleClipBounds.Height / num2;
			double num6 = ((o.Fit == "fill") ? Math.Max(val, val2) : Math.Min(val, val2));
			num3 = num * num6;
			num4 = num2 * num6;
		}
		RectangleF rect = new RectangleF((float)((double)visibleClipBounds.X + ((double)visibleClipBounds.Width - num3) / 2.0), (float)((double)visibleClipBounds.Y + ((double)visibleClipBounds.Height - num4) / 2.0), (float)num3, (float)num4);
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		if (o.Colour == "col")
		{
			g.DrawImage(bmp, rect);
			return;
		}
		using ImageAttributes imageAttributes = new ImageAttributes();
		imageAttributes.SetColorMatrix(new ColorMatrix(new float[5][]
		{
			new float[5] { 0.299f, 0.299f, 0.299f, 0f, 0f },
			new float[5] { 0.587f, 0.587f, 0.587f, 0f, 0f },
			new float[5] { 0.114f, 0.114f, 0.114f, 0f, 0f },
			new float[5] { 0f, 0f, 0f, 1f, 0f },
			new float[5] { 0f, 0f, 0f, 0f, 1f }
		}));
		PointF[] destPoints = new PointF[3]
		{
			new PointF(rect.Left, rect.Top),
			new PointF(rect.Right, rect.Top),
			new PointF(rect.Left, rect.Bottom)
		};
		g.DrawImage(bmp, destPoints, new RectangleF(0f, 0f, bmp.Width, bmp.Height), GraphicsUnit.Pixel, imageAttributes);
	}

	public static PrintResult PrintPoster(PdShop shop, string printer)
	{
		try
		{
			bool[,] qr = QrCode.Encode(shop.Link);
			if (qr == null)
			{
				return new PrintResult(Ok: false, "The QR could not be made.", 0, "");
			}
			using PrintDocument printDocument = new PrintDocument
			{
				PrintController = new StandardPrintController(),
				DocumentName = "PrintJi Print Desk poster"
			};
			printDocument.PrinterSettings.PrinterName = printer;
			if (!printDocument.PrinterSettings.IsValid)
			{
				return new PrintResult(Ok: false, "The printer \"" + printer + "\" is not available on this PC.", 0, "");
			}
			foreach (PaperSize paperSize in printDocument.PrinterSettings.PaperSizes)
			{
				if (paperSize.Kind == PaperKind.A4)
				{
					printDocument.DefaultPageSettings.PaperSize = paperSize;
					break;
				}
			}
			printDocument.DefaultPageSettings.Landscape = false;
			printDocument.PrintPage += (object _, PrintPageEventArgs e) =>
			{
				Graphics graphics = e.Graphics;
				if (graphics == null)
				{
					return;
				}
				_ = e.MarginBounds;
				Rectangle pageBounds = e.PageBounds;
				float num = (float)pageBounds.Width / 2f - e.PageSettings.HardMarginX;
				float num2 = 70f - e.PageSettings.HardMarginY;
				System.Drawing.Color color = System.Drawing.Color.FromArgb(27, 42, 74);
				System.Drawing.Color color2 = System.Drawing.Color.FromArgb(204, 74, 12);
				using SolidBrush brush = new SolidBrush(color);
				using SolidBrush brush2 = new SolidBrush(color2);
				using SolidBrush brush3 = new SolidBrush(System.Drawing.Color.FromArgb(71, 80, 102));
				using Font font = new Font("Segoe UI", 44f, System.Drawing.FontStyle.Bold);
				using Font font2 = new Font("Segoe UI", 20f, System.Drawing.FontStyle.Bold);
				using Font font3 = new Font("Segoe UI", 15f);
				using Font font4 = new Font("Segoe UI", 11f);
				using Font font5 = new Font("Nirmala UI", 17f);
				StringFormat format = new StringFormat
				{
					Alignment = StringAlignment.Center
				};
				graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
				graphics.DrawString("Scan to print", font, brush2, num, num2, format);
				num2 += 78f;
				graphics.DrawString("स\u094dक\u0948न कर\u0947\u0902, प\u094dर\u093f\u0902ट प\u093eए\u0902", font5, brush, num, num2, format);
				num2 += 46f;
				graphics.DrawString(shop.Name + ((shop.City.Length > 0) ? (" · " + shop.City) : ""), font2, brush, new RectangleF(num - 340f, num2, 680f, 80f), format);
				num2 += 74f;
				int length = qr.GetLength(0);
				float num3 = 380f;
				float num4 = num3 / (float)(length + 8);
				float num5 = num - num3 / 2f;
				float num6 = num2;
				graphics.FillRectangle(System.Drawing.Brushes.White, num5, num6, num3, num3);
				for (int i = 0; i < length; i++)
				{
					for (int j = 0; j < length; j++)
					{
						if (qr[i, j])
						{
							graphics.FillRectangle(brush, num5 + (float)(j + 4) * num4, num6 + (float)(i + 4) * num4, num4 + 0.3f, num4 + 0.3f);
						}
					}
				}
				using (System.Drawing.Pen pen = new System.Drawing.Pen(color2, 4f))
				{
					graphics.DrawRectangle(pen, num5 - 6f, num6 - 6f, num3 + 12f, num3 + 12f);
				}
				num2 += num3 + 34f;
				string[] array = new string[3] { "1.  Scan this QR with your phone's camera", "2.  Choose your file or photo, pick copies", "3.  Tell your token at the counter and collect the print" };
				foreach (string s in array)
				{
					graphics.DrawString(s, font3, brush, num, num2, format);
					num2 += 34f;
				}
				num2 += 12f;
				graphics.DrawString("No app to install  ·  PDF and photos  ·  Your file is deleted after printing", font4, brush3, num, num2, format);
				num2 += 40f;
				graphics.DrawString(shop.Link.Replace("https://", ""), font2, brush2, num, num2, format);
				num2 += 50f;
				graphics.DrawString("PrintJi Print Desk", font4, brush3, num, (float)(pageBounds.Height - 70) - e.PageSettings.HardMarginY, format);
				e.HasMorePages = false;
			};
			printDocument.Print();
			return new PrintResult(Ok: true, "", 1, "");
		}
		catch (Exception ex)
		{
			return new PrintResult(Ok: false, "Could not print the poster: " + PrivacyGuard.Clean(ex.Message, 120), 0, "");
		}
	}
}
