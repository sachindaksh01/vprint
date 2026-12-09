namespace SunderImpose;

public sealed class BatchPrefs
{
	public string PresetId { get; set; } = "";

	public bool OneFolder { get; set; }

	public string Folder { get; set; } = "";

	public string NamePattern { get; set; } = "{name}_{preset}";

	public bool Check { get; set; } = true;

	public bool SkipProblems { get; set; }
}
