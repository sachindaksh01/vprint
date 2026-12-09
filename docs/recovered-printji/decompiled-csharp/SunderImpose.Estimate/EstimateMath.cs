using System;
using System.Collections.Generic;
using System.Linq;

namespace SunderImpose.Estimate;

public static class EstimateMath
{
	public sealed class BookletPlan
	{
		public SheetSizeIn Sheet;

		public int UpsPerSide;

		public int PagesPerSheet;

		public int Forms;

		public int JobSheets;

		public bool Fits;
	}

	public static readonly (SheetSizeIn Sheet, string Parent, int Cut)[] MachineSheets = new (SheetSizeIn, string, int)[4]
	{
		(new SheetSizeIn(18.0, 23.0), "23x36", 2),
		(new SheetSizeIn(18.0, 25.0), "25x36", 2),
		(new SheetSizeIn(15.0, 20.0), "20x30", 2),
		(new SheetSizeIn(20.0, 30.0), "20x30", 1)
	};

	public static readonly double[] GsmOptions = new double[16]
	{
		70.0, 75.0, 80.0, 90.0, 95.0, 100.0, 115.0, 120.0, 130.0, 170.0,
		220.0, 250.0, 280.0, 300.0, 350.0, 400.0
	};

	public static (double W, double H) ParseSize(string s)
	{
		string[] array = (s ?? "").ToLowerInvariant().Split('x');
		if (array.Length != 2 || !double.TryParse(array[0], out var result) || !double.TryParse(array[1], out var result2))
		{
			return (W: 23.0, H: 36.0);
		}
		return (W: result, H: result2);
	}

	public static int UpsOnSheet(double aMm, double bMm, SheetSizeIn sheet)
	{
		double w = sheet.W * 25.4;
		double h = sheet.H * 25.4;
		return Math.Max(Fit(w, h, aMm, bMm), Fit(w, h, bMm, aMm));
		static int Fit(double W, double H, double a, double b)
		{
			if (!(a <= 0.0) && !(b <= 0.0))
			{
				return (int)(Math.Floor(W / a) * Math.Floor(H / b));
			}
			return 0;
		}
	}

	public static int BilledThousands(int jobSheets)
	{
		return Math.Max(1, (int)Math.Ceiling((double)jobSheets / 1000.0));
	}

	public static double MachineSheetRate(PaperRow p, SheetSizeIn machine)
	{
		(SheetSizeIn, string, int) tuple = MachineSheets.FirstOrDefault(((SheetSizeIn Sheet, string Parent, int Cut) x) => x.Sheet.Equals(machine));
		int num = ((tuple.Item2 == p.Parent) ? tuple.Item3 : 0);
		if (num <= 0)
		{
			(double W, double H) parentIn = p.ParentIn;
			double item = parentIn.W;
			double item2 = parentIn.H;
			double d = item * item2 / (machine.W * machine.H);
			num = Math.Max(1, (int)Math.Floor(d));
		}
		return Math.Round(p.PerParentSheetGst / (double)num, 2);
	}

	public static PaperRow? PickPaper(IEnumerable<PaperRow> papers, string brand, double gsm, SheetSizeIn machine)
	{
		(SheetSizeIn Sheet, string Parent, int Cut) m = MachineSheets.FirstOrDefault(((SheetSizeIn Sheet, string Parent, int Cut) x) => x.Sheet.Equals(machine));
		List<PaperRow> source = papers.Where((PaperRow p) => p.Brand.Equals(brand, StringComparison.OrdinalIgnoreCase)).ToList();
		return source.FirstOrDefault((PaperRow p) => p.Parent == m.Parent && Math.Abs(p.Gsm - gsm) < 0.1) ?? (from p in source
			where p.Parent == m.Parent
			orderby Math.Abs(p.Gsm - gsm)
			select p).FirstOrDefault() ?? source.OrderBy((PaperRow p) => Math.Abs(p.Gsm - gsm)).FirstOrDefault();
	}

	public static BookletPlan PlanBooklet(double pageWmm, double pageHmm, int pages, int qty, SheetSizeIn sheet)
	{
		int num = UpsOnSheet(pageWmm, pageHmm, sheet);
		int num2 = num * 2;
		int num3 = ((num2 > 0) ? ((int)Math.Ceiling((double)pages / (double)num2)) : 0);
		return new BookletPlan
		{
			Sheet = sheet,
			UpsPerSide = num,
			PagesPerSheet = num2,
			Forms = num3,
			JobSheets = num3 * qty,
			Fits = (num >= 1)
		};
	}

	public static (int Ups, int JobSheets, bool Fits) PlanBox(double blankWmm, double blankHmm, int qty, SheetSizeIn sheet)
	{
		int num = UpsOnSheet(blankWmm, blankHmm, sheet);
		return (Ups: num, JobSheets: (num > 0) ? ((int)Math.Ceiling((double)qty / (double)num)) : 0, Fits: num >= 1);
	}
}
