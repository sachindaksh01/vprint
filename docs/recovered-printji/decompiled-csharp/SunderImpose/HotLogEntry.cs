using System;

namespace SunderImpose;

public sealed class HotLogEntry
{
	public DateTime At { get; set; }

	public string FolderId { get; set; } = "";

	public string Folder { get; set; } = "";

	public string File { get; set; } = "";

	public string State { get; set; } = "";

	public string Text { get; set; } = "";
}
