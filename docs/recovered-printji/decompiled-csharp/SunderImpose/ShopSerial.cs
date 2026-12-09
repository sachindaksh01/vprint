namespace SunderImpose;

public static class ShopSerial
{
	public static string Canon(string? serial)
	{
		return (serial ?? "").Trim().ToUpperInvariant();
	}
}
