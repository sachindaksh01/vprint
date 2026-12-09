namespace SunderImpose;

internal sealed class PdFile
{
	public int Id;

	public string Name = "";

	public string Kind = "pdf";

	public long Bytes;

	public int Pages = 1;

	public bool Here = true;

	public PdOpts Opts = new PdOpts();

	public string Printer = "";

	public bool IsPdf => Kind == "pdf";
}
