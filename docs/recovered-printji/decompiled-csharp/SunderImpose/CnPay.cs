namespace SunderImpose;

public sealed class CnPay
{
	public long amt { get; set; }

	public string mode { get; set; } = "cash";

	public string pref { get; set; } = "";

	public string date { get; set; } = "";

	public string note { get; set; } = "";

	public string pfx { get; set; } = "";
}
