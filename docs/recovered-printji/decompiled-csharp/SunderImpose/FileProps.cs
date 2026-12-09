using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PDFtoImage;

namespace SunderImpose;

internal sealed record FileProps(string Kind, long Bytes, int Pages, int PageWmm, int PageHmm, bool Mixed, string PdfVer, string Producer, bool Encrypted, string Id)
{
	public double SizeMb => Math.Round((double)Bytes / 1048576.0, 1);

	private static readonly Regex ProducerLit = new Regex("/Producer\\s*\\(((?:\\\\.|[^\\\\)]){1,160})\\)", RegexOptions.Compiled);

	private static readonly Regex ProducerHex = new Regex("/Producer\\s*<([0-9A-Fa-f\\s]{4,400})>", RegexOptions.Compiled);

	internal static string? TestSalt;

	public static FileProps? Of(string? path)
	{
		try
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return null;
			}
			FileInfo fileInfo = new FileInfo(path);
			string text = fileInfo.Extension.TrimStart('.').ToLowerInvariant();
			string text2;
			if (!(text == "jpeg"))
			{
				if (!(text == "tiff"))
				{
					int length = text.Length;
					text2 = ((length > 0 && length <= 8) ? text : "other");
				}
				else
				{
					text2 = "tif";
				}
			}
			else
			{
				text2 = "jpg";
			}
			string text3 = text2;
			string id = Fingerprint(fileInfo);
			if (text3 != "pdf")
			{
				return new FileProps(text3, fileInfo.Length, 0, 0, 0, Mixed: false, "", "", Encrypted: false, id);
			}
			int pages = 0;
			int pageWmm = 0;
			int pageHmm = 0;
			bool mixed = false;
			string pdfVer = "";
			string text4 = "";
			bool flag = false;
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
			byte[] array = new byte[(int)Math.Min(fileStream.Length, 1048576L)];
			fileStream.ReadExactly(array);
			byte[] array2 = Array.Empty<byte>();
			if (fileStream.Length > array.Length)
			{
				array2 = new byte[(int)Math.Min(fileStream.Length - array.Length, 1048576L)];
				fileStream.Seek(-array2.Length, SeekOrigin.End);
				fileStream.ReadExactly(array2);
			}
			string text5 = Encoding.Latin1.GetString(array);
			string text6 = Encoding.Latin1.GetString(array2);
			Match match = Regex.Match((text5.Length > 1024) ? text5.Substring(0, 1024) : text5, "%PDF-(\\d\\.\\d)");
			if (match.Success)
			{
				pdfVer = match.Groups[1].Value;
			}
			flag = text6.Contains("/Encrypt") || text5.Contains("/Encrypt");
			text4 = ReadProducer(text6) ?? ReadProducer(text5) ?? "";
			try
			{
				fileStream.Position = 0L;
				pages = Conversion.GetPageCount(fileStream, leaveOpen: true);
				fileStream.Position = 0L;
				IList<SizeF> pageSizes = Conversion.GetPageSizes(fileStream, leaveOpen: true);
				if (pageSizes.Count > 0)
				{
					pageWmm = (int)Math.Round((double)pageSizes[0].Width / 72.0 * 25.4);
					pageHmm = (int)Math.Round((double)pageSizes[0].Height / 72.0 * 25.4);
					for (int i = 1; i < pageSizes.Count && i < 2000; i++)
					{
						if (Math.Abs(pageSizes[i].Width - pageSizes[0].Width) > 2f || Math.Abs(pageSizes[i].Height - pageSizes[0].Height) > 2f)
						{
							mixed = true;
							break;
						}
					}
				}
			}
			catch
			{
			}
			return new FileProps("pdf", fileInfo.Length, pages, pageWmm, pageHmm, mixed, pdfVer, text4, flag, id);
		}
		catch
		{
			return null;
		}
	}

	private static string? ReadProducer(string s)
	{
		Match match = ProducerLit.Match(s);
		string text = null;
		if (match.Success)
		{
			text = Regex.Replace(match.Groups[1].Value, "\\\\(.)", "$1");
		}
		else
		{
			Match match2 = ProducerHex.Match(s);
			if (match2.Success)
			{
				try
				{
					string text2 = Regex.Replace(match2.Groups[1].Value, "\\s", "");
					string s2;
					if (text2.Length % 2 != 0)
					{
						string text3 = text2;
						s2 = text3.Substring(0, text3.Length - 1);
					}
					else
					{
						s2 = text2;
					}
					byte[] array = Convert.FromHexString(s2);
					text = ((array.Length >= 2 && array[0] == 254 && array[1] == byte.MaxValue) ? Encoding.BigEndianUnicode.GetString(array, 2, array.Length - 2) : Encoding.Latin1.GetString(array));
				}
				catch
				{
				}
			}
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		if (text.Length >= 2 && text[0] == 'þ' && text[1] == 'ÿ')
		{
			text = Encoding.BigEndianUnicode.GetString(Encoding.Latin1.GetBytes(text.Substring(2)));
		}
		text = PrivacyGuard.Clean(new string(text.Where((char c) => !char.IsControl(c)).ToArray()), 60);
		if (text.Length != 0)
		{
			return text;
		}
		return null;
	}

	private static string Fingerprint(FileInfo fi)
	{
		try
		{
			if (TestSalt != null)
			{
				using (HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes(TestSalt)))
				{
					return Convert.ToHexString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(fi.FullName.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks))).Substring(0, 12).ToLowerInvariant();
				}
			}
			using HMACSHA256 hMACSHA2 = new HMACSHA256(Encoding.UTF8.GetBytes(TelemetryState.Salt));
			return Convert.ToHexString(hMACSHA2.ComputeHash(Encoding.UTF8.GetBytes(fi.FullName.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks))).Substring(0, 12).ToLowerInvariant();
		}
		catch
		{
			return "";
		}
	}
}
