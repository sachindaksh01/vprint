using System.IO;

namespace SunderImpose;

internal sealed class PdLocal
{
	public string BwPrinter { get; set; } = "";

	public string ColPrinter { get; set; } = "";

	public string Paper { get; set; } = "A4";

	public bool Listen { get; set; }

	public bool Sound { get; set; } = true;

	public int LastSeenJob { get; set; }

	private static string PathOf => Path.Combine(Path.GetDirectoryName(AppSettingsStore.FilePath) ?? ".", "printdesk.json");

	public static PdLocal Load()
	{
		try
		{
			return DataSafety.LoadJson<PdLocal>(PathOf) ?? new PdLocal();
		}
		catch
		{
			return new PdLocal();
		}
	}

	public void Save()
	{
		try
		{
			DataSafety.SaveJson(PathOf, this);
		}
		catch
		{
		}
	}
}
