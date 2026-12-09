namespace SunderImpose;

public sealed class CnEntry
{
	public CnEvent Ev { get; init; }

	public CnEvent? Strike { get; set; }

	public CnEvent? Void { get; set; }

	public string WorkerId { get; set; } = "";

	public string WorkerName { get; set; } = "";

	public long Due { get; set; } = -1L;

	public bool Pending
	{
		get
		{
			if (Ev.Seq == 0L)
			{
				return Ev.Rejected.Length == 0;
			}
			return false;
		}
	}
}
