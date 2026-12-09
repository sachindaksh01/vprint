using System.Collections.Generic;

namespace SunderImpose.Estimate;

public sealed class RateCard
{
	public int SchemaVersion { get; set; } = 2;

	public string FirmName { get; set; } = "";

	public string FirmContact { get; set; } = "";

	public List<PaperRow> Papers { get; set; } = new List<PaperRow>();

	public double Print4CPer1000 { get; set; } = 600.0;

	public double Print2CPer1000 { get; set; } = 350.0;

	public double Print1CPer1000 { get; set; } = 250.0;

	public double PrintMinimum { get; set; } = 500.0;

	public double PlateEach { get; set; } = 237.5;

	public Dictionary<string, double> UvPerSheet { get; set; } = new Dictionary<string, double>();

	public Dictionary<string, double> LamPerSheet { get; set; } = new Dictionary<string, double>();

	public Dictionary<string, double> GumPerSheet { get; set; } = new Dictionary<string, double>();

	public double Bopp { get; set; } = 225.0;

	public double Matt { get; set; } = 150.0;

	public double Thermal { get; set; } = 100.0;

	public double DripOff { get; set; } = 100.0;

	public double Aquash { get; set; } = 400.0;

	public double SpotUv { get; set; } = 2.0;

	public double FullUv { get; set; } = 300.0;

	public double DieRate { get; set; } = 500.0;

	public double CentrePinPerBook { get; set; } = 3.0;

	public double PerfectPerBook { get; set; } = 10.0;

	public double EmbossPer1000 { get; set; } = 800.0;

	public double LeafPer1000 { get; set; } = 1500.0;

	public double DieCutPer1000 { get; set; } = 500.0;

	public double PastePer1000 { get; set; } = 700.0;

	public int DefaultWastageSheets { get; set; } = 100;

	public double PrintRate(int colours)
	{
		if (colours < 4)
		{
			if (colours < 2)
			{
				return Print1CPer1000;
			}
			return Print2CPer1000;
		}
		return Print4CPer1000;
	}

	public static RateCard Default()
	{
		RateCard r = new RateCard();
		double[][] array = new double[11][]
		{
			new double[2] { 90.0, 90.0 },
			new double[2] { 80.0, 85.0 },
			new double[2] { 100.0, 80.0 },
			new double[2] { 115.0, 82.0 },
			new double[2] { 120.0, 85.0 },
			new double[2] { 130.0, 80.0 },
			new double[2] { 170.0, 85.0 },
			new double[2] { 250.0, 85.0 },
			new double[2] { 300.0, 85.0 },
			new double[2] { 350.0, 110.0 },
			new double[2] { 400.0, 110.0 }
		};
		foreach (double[] array2 in array)
		{
			P("Art Paper", "23x36", array2[0], array2[1]);
		}
		array = new double[10][]
		{
			new double[2] { 90.0, 94.0 },
			new double[2] { 100.0, 116.0 },
			new double[2] { 115.0, 108.0 },
			new double[2] { 120.0, 108.0 },
			new double[2] { 130.0, 95.0 },
			new double[2] { 170.0, 95.0 },
			new double[2] { 250.0, 95.0 },
			new double[2] { 300.0, 95.0 },
			new double[2] { 350.0, 120.0 },
			new double[2] { 400.0, 108.0 }
		};
		foreach (double[] array3 in array)
		{
			P("Art Paper", "25x36", array3[0], array3[1]);
		}
		array = new double[10][]
		{
			new double[2] { 90.0, 86.0 },
			new double[2] { 100.0, 98.0 },
			new double[2] { 115.0, 86.0 },
			new double[2] { 120.0, 116.0 },
			new double[2] { 130.0, 92.0 },
			new double[2] { 170.0, 116.0 },
			new double[2] { 250.0, 95.0 },
			new double[2] { 300.0, 81.0 },
			new double[2] { 350.0, 116.0 },
			new double[2] { 400.0, 116.0 }
		};
		foreach (double[] array4 in array)
		{
			P("Art Paper", "20x30", array4[0], array4[1]);
		}
		array = new double[5][]
		{
			new double[2] { 70.0, 98.0 },
			new double[2] { 80.0, 98.0 },
			new double[2] { 90.0, 98.0 },
			new double[2] { 95.0, 82.0 },
			new double[2] { 120.0, 95.0 }
		};
		foreach (double[] array5 in array)
		{
			P("Sunshine", "23x36", array5[0], array5[1]);
		}
		array = new double[5][]
		{
			new double[2] { 70.0, 98.0 },
			new double[2] { 80.0, 98.0 },
			new double[2] { 90.0, 85.0 },
			new double[2] { 95.0, 85.0 },
			new double[2] { 120.0, 85.0 }
		};
		foreach (double[] array6 in array)
		{
			P("Sunshine", "25x36", array6[0], array6[1]);
		}
		array = new double[5][]
		{
			new double[2] { 70.0, 66.0 },
			new double[2] { 80.0, 95.0 },
			new double[2] { 90.0, 90.0 },
			new double[2] { 95.0, 74.0 },
			new double[2] { 120.0, 102.0 }
		};
		foreach (double[] array7 in array)
		{
			P("Sunshine", "20x30", array7[0], array7[1]);
		}
		P("Art Card", "20x30", 220.0, 3600.0 / new PaperRow
		{
			Parent = "20x30",
			Gsm = 220.0
		}.RimKg / 1.18);
		r.UvPerSheet = new Dictionary<string, double>
		{
			["15x20"] = 0.89,
			["18x23"] = 1.22,
			["18x25"] = 1.33,
			["20x30"] = 1.78
		};
		r.LamPerSheet = new Dictionary<string, double>
		{
			["15x20"] = 1.09,
			["18x23"] = 1.5,
			["18x25"] = 1.64,
			["20x30"] = 2.18
		};
		r.GumPerSheet = new Dictionary<string, double>
		{
			["15x20"] = 5.31,
			["18x23"] = 7.5,
			["18x25"] = 8.0,
			["20x30"] = 10.62
		};
		return r;
		void P(string brand, string parent, double gsm, double rate)
		{
			r.Papers.Add(new PaperRow
			{
				Brand = brand,
				Parent = parent,
				Gsm = gsm,
				RateKg = rate
			});
		}
	}
}
