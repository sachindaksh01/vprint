using System;
using System.Collections.Generic;

namespace SunderImpose;

public sealed class TaskItem
{
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	public string Note { get; set; } = "";

	public string FromId { get; set; } = "";

	public string FromName { get; set; } = "";

	public string ToId { get; set; } = "";

	public string ToName { get; set; } = "";

	public string Status { get; set; } = "pending";

	public DateTime CreatedUtc { get; set; }

	public DateTime UpdatedUtc { get; set; }

	public DateTime? DoneUtc { get; set; }

	public List<TaskLog> Log { get; set; } = new List<TaskLog>();

	public List<TaskEntry> Entries { get; set; } = new List<TaskEntry>();

	public bool Dismissed { get; set; }
}
