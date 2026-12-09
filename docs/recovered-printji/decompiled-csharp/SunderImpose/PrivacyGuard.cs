using System.Text.RegularExpressions;

namespace SunderImpose;

internal static class PrivacyGuard
{
	private const string Exts = "pdf|cdr|ai|eps|psd|jpe?g|png|tiff?|bmp|gif|webp|svg|dxf|xlsx?|csv|docx?|pptx?|txt|zip|rar|7z|indd|svdp|json|xml|exe|dll|lnk";

	private static readonly Regex WinPath = new Regex("(?:[A-Za-z]:\\\\|\\\\\\\\)[^\\s\"'<>|:*?]*(?:\\\\[^\\s\"'<>|:*?]*)*", RegexOptions.Compiled);

	private static readonly Regex QuotedPath1 = new Regex("'(?:[A-Za-z]:\\\\|\\\\\\\\)[^'\\r\\n]*'", RegexOptions.Compiled);

	private static readonly Regex QuotedPath2 = new Regex("\"(?:[A-Za-z]:\\\\|\\\\\\\\)[^\"\\r\\n]*\"", RegexOptions.Compiled);

	private static readonly Regex PathTail = new Regex("\\[path\\](?:[ \\t]+[^\\s\\\\]+){0,6}?[ \\t]+\\S*\\\\\\S*", RegexOptions.Compiled);

	private static readonly Regex BackslashBit = new Regex("[^\\s'\"]*[^\\s\\\\'\"]\\\\[^\\s\\\\'\"][^\\s'\"]*", RegexOptions.Compiled);

	private static readonly Regex PathRun = new Regex("\\[path\\](?:\\s*\\[path\\])+", RegexOptions.Compiled);

	private static readonly Regex UnixPath = new Regex("(?:/[\\w.\\- ]+){2,}", RegexOptions.Compiled);

	private static readonly Regex FileName = new Regex("[^\\s\"'<>|/\\\\:*?]+\\.(?:pdf|cdr|ai|eps|psd|jpe?g|png|tiff?|bmp|gif|webp|svg|dxf|xlsx?|csv|docx?|pptx?|txt|zip|rar|7z|indd|svdp|json|xml|exe|dll|lnk)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex Email = new Regex("[\\w.+-]+@[\\w-]+\\.[\\w.-]+", RegexOptions.Compiled);

	private static readonly Regex Phone = new Regex("(?<!\\d)(?:\\+?91[\\s-]?|0)?[6-9]\\d{4}[\\s-]?\\d{5}(?!\\d)", RegexOptions.Compiled);

	public static string Scrub(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		s = QuotedPath1.Replace(s, "'[path]'");
		s = QuotedPath2.Replace(s, "\"[path]\"");
		s = WinPath.Replace(s, "[path]");
		string text = "";
		while (text != s)
		{
			text = s;
			s = PathTail.Replace(s, "[path]");
		}
		s = BackslashBit.Replace(s, "[path]");
		s = PathRun.Replace(s, "[path]");
		s = UnixPath.Replace(s, "[path]");
		s = FileName.Replace(s, "[file]");
		s = Email.Replace(s, "[email]");
		s = Phone.Replace(s, "[phone]");
		return s.Trim();
	}

	public static string Clean(string? s, int n)
	{
		s = Scrub(Regex.Replace(s ?? "", "\\s+", " "));
		if (s.Length <= n)
		{
			return s;
		}
		return s.Substring(0, n);
	}
}
