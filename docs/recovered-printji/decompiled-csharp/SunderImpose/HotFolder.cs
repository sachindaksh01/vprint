using System;
using System.IO;

namespace SunderImpose;

public sealed class HotFolder
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 10);

	public bool On { get; set; } = true;

	public string Folder { get; set; } = "";

	public string PresetId { get; set; } = "";

	public string OutFolder { get; set; } = "";

	public string Mask { get; set; } = "*.pdf";

	public string NamePattern { get; set; } = "{name}_{preset}";

	public int After { get; set; } = 1;

	public int WaitSeconds { get; set; } = 5;

	public bool PresetFileWins { get; set; } = true;

	public bool FailedFolder { get; set; } = true;

	public HotFolder Clone()
	{
		return (HotFolder)MemberwiseClone();
	}

	public string OutDir()
	{
		string text = (OutFolder ?? "").Trim();
		if (text.Length == 0 || SamePath(text, Folder))
		{
			text = Path.Combine(Folder, "Ready");
		}
		return text;
	}

	internal static bool SamePath(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
	}

	public string Label()
	{
		try
		{
			string fileName = Path.GetFileName((Folder ?? "").TrimEnd(new char[2] { '\\', '/' }));
			return (fileName.Length > 0) ? fileName : (Folder ?? "");
		}
		catch
		{
			return Folder ?? "";
		}
	}
}
