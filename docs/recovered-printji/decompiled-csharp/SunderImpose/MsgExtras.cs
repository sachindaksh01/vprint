namespace SunderImpose;

public sealed class MsgExtras
{
	public string ReplyTo { get; set; } = "";

	public string ReplyText { get; set; } = "";

	public string ReplyName { get; set; } = "";

	public string ForwardFrom { get; set; } = "";

	public string LinkPath { get; set; } = "";

	public string LinkName { get; set; } = "";

	public bool Any
	{
		get
		{
			if (ReplyTo.Length <= 0 && ReplyText.Length <= 0 && ForwardFrom.Length <= 0)
			{
				return LinkPath.Length > 0;
			}
			return true;
		}
	}
}
