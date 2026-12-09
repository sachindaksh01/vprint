using System;

namespace SunderImpose;

public sealed class TaskEntry
{
	public string Id { get; set; } = "";

	public DateTime AtUtc { get; set; }

	public string ById { get; set; } = "";

	public string ByName { get; set; } = "";

	public string Text { get; set; } = "";

	public string FileName { get; set; } = "";

	public long Size { get; set; }

	public string FileKey { get; set; } = "";

	public bool Stored { get; set; }
}
