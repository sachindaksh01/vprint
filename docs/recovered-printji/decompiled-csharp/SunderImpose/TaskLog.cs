using System;

namespace SunderImpose;

public sealed class TaskLog
{
	public DateTime AtUtc { get; set; }

	public string ById { get; set; } = "";

	public string ByName { get; set; } = "";

	public string Status { get; set; } = "";
}
