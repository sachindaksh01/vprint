using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SunderImpose;

public sealed class CnBody
{
	public string by { get; set; } = "";

	public string name { get; set; } = "";

	public string mob { get; set; } = "";

	public string firm { get; set; } = "";

	public string text { get; set; } = "";

	public List<CnFile> files { get; set; } = new List<CnFile>();

	public List<CnLink> links { get; set; } = new List<CnLink>();

	public string oname { get; set; } = "";

	public string item { get; set; } = "";

	public string qty { get; set; } = "";

	public string det { get; set; } = "";

	public string print { get; set; } = "";

	public string wid { get; set; } = "";

	public string wname { get; set; } = "";

	public string gstin { get; set; } = "";

	public string addr { get; set; } = "";

	public string why { get; set; } = "";

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CnBill? bill { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CnPay? pay { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CnAdj? adj { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CnItem? itm { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CnShop? shop { get; set; }
}
