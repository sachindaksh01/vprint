namespace SunderImpose;

public sealed record PlatePress(string Name, double SheetWmm, double SheetHmm, double GripperMm)
{
	public static readonly PlatePress[] Presets = new PlatePress[12]
	{
		new PlatePress("Heidelberg GTO 52", 360.0, 520.0, 10.0),
		new PlatePress("Heidelberg SM 52 / Printmaster 52", 370.0, 520.0, 10.0),
		new PlatePress("Heidelberg SORM / MO", 480.0, 650.0, 10.0),
		new PlatePress("Heidelberg SM 74 / CD 74", 530.0, 740.0, 10.0),
		new PlatePress("Heidelberg SM 102 / CD 102", 720.0, 1020.0, 11.0),
		new PlatePress("Komori Lithrone 26", 480.0, 660.0, 10.0),
		new PlatePress("Komori Lithrone 28 / 29", 520.0, 740.0, 10.0),
		new PlatePress("Komori Lithrone 40", 720.0, 1030.0, 11.0),
		new PlatePress("Ryobi 520 / 524", 360.0, 520.0, 9.0),
		new PlatePress("Adast Dominant 715 / 725", 485.0, 660.0, 10.0),
		new PlatePress("Mitsubishi Diamond 1000 / 3000", 720.0, 1020.0, 11.0),
		new PlatePress("Custom press", 0.0, 0.0, 10.0)
	};
}
