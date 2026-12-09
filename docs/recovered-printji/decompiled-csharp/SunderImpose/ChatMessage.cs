using System;

namespace SunderImpose;

public sealed class ChatMessage
{
	public string Conv { get; set; } = "";

	public string FromId { get; set; } = "";

	public string FromName { get; set; } = "";

	public string Text { get; set; } = "";

	public string FileName { get; set; } = "";

	public string FilePath { get; set; } = "";

	public DateTime AtUtc { get; set; }

	public bool Mine { get; set; }

	public string Id { get; set; } = "";

	public bool E2E { get; set; }

	public bool Sys { get; set; }

	public string TaskId { get; set; } = "";

	public string ReplyTo { get; set; } = "";

	public string ReplyText { get; set; } = "";

	public string ReplyName { get; set; } = "";

	public string ForwardFrom { get; set; } = "";

	public string LinkPath { get; set; } = "";

	public string LinkName { get; set; } = "";

	public int Ack { get; set; }

	public bool FromBackup { get; set; }

	public DateTime? DoneAtUtc { get; set; }

	public string DoneBy { get; set; } = "";
}
