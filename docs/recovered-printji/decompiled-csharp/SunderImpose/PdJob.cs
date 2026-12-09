using System;
using System.Collections.Generic;

namespace SunderImpose;

internal sealed class PdJob
{
	public int Id;

	public int Token;

	public string Name = "";

	public string Mobile = "";

	public string Note = "";

	public string Status = "";

	public string By = "";

	public string Why = "";

	public DateTime? SentUtc;

	public DateTime? DoneUtc;

	public List<PdFile> Files = new List<PdFile>();

	public bool Open
	{
		get
		{
			string status = Status;
			if (status == "waiting" || status == "printing")
			{
				return true;
			}
			return false;
		}
	}
}
