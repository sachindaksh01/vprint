using System.Collections.Generic;

namespace SunderImpose;

internal sealed class MarkReport
{
	public int Skipped;

	public readonly List<string> Notes = new List<string>();

	public void Note(string s)
	{
		if (!Notes.Contains(s))
		{
			Notes.Add(s);
		}
	}
}
