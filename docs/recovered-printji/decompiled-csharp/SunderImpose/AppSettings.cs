using System.Collections.Generic;

namespace SunderImpose;

public sealed class AppSettings
{
	public string FilePrefix { get; set; } = "";

	public string FileSuffix { get; set; } = "_SunderImposed";

	public List<string> RecentFiles { get; set; } = new List<string>();

	public bool ShowPageNumbers { get; set; } = true;

	public double PageNumberScale { get; set; } = 1.4;

	public string LastRunVersion { get; set; } = "";

	public string RuntimeBadReported { get; set; } = "";

	public double ToastX { get; set; } = double.MinValue;

	public double ToastY { get; set; } = double.MinValue;

	public bool ChatEnabled { get; set; }

	public string ChatName { get; set; } = "";

	public bool KeepInTray { get; set; } = true;

	public bool ChatAskWhereToSave { get; set; } = true;

	public string ChatPinHash { get; set; } = "";

	public string ChatLockKind { get; set; } = "";

	public bool ChatPinned { get; set; }

	public bool ChatFilesPanel { get; set; } = true;

	public string HelpLang { get; set; } = "en";

	public bool StartWithWindows { get; set; } = true;

	public bool ChatCompact { get; set; } = true;

	public List<SheetMark>? MarksDefault { get; set; }

	public bool DieMarks { get; set; }

	public ExportCheckSettings ExportChecks { get; set; } = new ExportCheckSettings();

	public List<HotFolder> HotFolders { get; set; } = new List<HotFolder>();

	public List<SavedSheet> SavedSheets { get; set; } = new List<SavedSheet>();

	public BatchPrefs Batch { get; set; } = new BatchPrefs();
}
