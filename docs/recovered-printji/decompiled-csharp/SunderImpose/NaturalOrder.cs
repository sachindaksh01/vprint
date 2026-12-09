using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SunderImpose;

internal sealed class NaturalOrder : IComparer<string?>
{
	public static readonly NaturalOrder Instance = new NaturalOrder();

	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int StrCmpLogicalW(string a, string b);

	public int Compare(string? a, string? b)
	{
		if ((object)a == b)
		{
			return 0;
		}
		if (a == null)
		{
			return -1;
		}
		if (b == null)
		{
			return 1;
		}
		try
		{
			return StrCmpLogicalW(a, b);
		}
		catch
		{
			return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
		}
	}
}
