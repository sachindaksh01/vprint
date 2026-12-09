namespace SunderImpose;

public sealed class SheetSize
{
	public string Name { get; }

	public double WidthMm { get; }

	public double HeightMm { get; }

	public bool IsCustom { get; }

	public SheetSize(string name, double widthMm, double heightMm, bool isCustom = false)
	{
		Name = name;
		WidthMm = widthMm;
		HeightMm = heightMm;
		IsCustom = isCustom;
	}

	public static SheetSize FromInches(string name, double widthIn, double heightIn)
	{
		return new SheetSize(name, widthIn * 25.4, heightIn * 25.4);
	}

	public override string ToString()
	{
		return Name;
	}
}
