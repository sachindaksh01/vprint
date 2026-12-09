namespace SunderImpose;

public static class SheetSizes
{
	public static readonly SheetSize[] Presets = new SheetSize[9]
	{
		new SheetSize("A4 (210 × 297 mm)", 210.0, 297.0),
		new SheetSize("A3 (297 × 420 mm)", 297.0, 420.0),
		SheetSize.FromInches("12 × 18 in", 12.0, 18.0),
		SheetSize.FromInches("13 × 19 in", 13.0, 19.0),
		SheetSize.FromInches("15 × 20 in", 15.0, 20.0),
		SheetSize.FromInches("18 × 23 in", 18.0, 23.0),
		SheetSize.FromInches("18 × 25 in", 18.0, 25.0),
		SheetSize.FromInches("19 × 26 in", 19.0, 26.0),
		SheetSize.FromInches("20 × 30 in", 20.0, 30.0)
	};
}
