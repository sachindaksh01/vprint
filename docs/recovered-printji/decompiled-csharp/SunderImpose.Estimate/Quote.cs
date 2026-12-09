using System;
using System.Collections.Generic;

namespace SunderImpose.Estimate;

public sealed class Quote
{
	public int SchemaVersion { get; set; } = 2;

	public string Id { get; set; } = "";

	public DateTime CreatedUtc { get; set; }

	public string Product { get; set; } = "book";

	public string Customer { get; set; } = "";

	public string Notes { get; set; } = "";

	public int Books { get; set; } = 1;

	public Dictionary<string, string> Inputs { get; set; } = new Dictionary<string, string>();

	public List<QuoteLine> Lines { get; set; } = new List<QuoteLine>();

	public double Total { get; set; }

	public double PerBook { get; set; }
}
