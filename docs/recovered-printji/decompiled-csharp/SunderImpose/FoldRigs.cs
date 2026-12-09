using System;
using System.Windows.Media;

namespace SunderImpose;

public static class FoldRigs
{
	public static bool Has(string key)
	{
		switch (key)
		{
		case "c_ste":
		case "f0201":
		case "f0421":
		case "f0203":
		case "f0300":
		case "f0410":
		case "f0426":
		case "f0427":
		case "c_sleeve":
		case "tuck_lid":
		case "c_hang":
		case "hinged":
		case "c_seal":
		case "c_cake":
		case "coffee":
		case "rte":
		case "tuck_lock":
		case "c_crash":
			return true;
		default:
			return false;
		}
	}

	public static (Color Outside, Color Inside) Board(string tag)
	{
		string text = (tag ?? "").ToLowerInvariant();
		if (text.Contains("b-flute"))
		{
			return (Outside: Color.FromRgb(201, 168, 112), Inside: Color.FromRgb(179, 146, 92));
		}
		if (text.Contains("e-flute"))
		{
			return (Outside: Color.FromRgb(222, 201, 162), Inside: Color.FromRgb(200, 178, 138));
		}
		return (Outside: Color.FromRgb(247, 245, 240), Inside: Color.FromRgb(232, 226, 214));
	}

	public static FoldRig? Build(string key, double l, double w, double d)
	{
		l = Math.Max(10.0, l);
		w = Math.Max(10.0, w);
		d = Math.Max(10.0, d);
		return key switch
		{
			"c_ste" => TuckCarton(l, w, d, bottomOnFront: false, autoBottom: false, hang: false), 
			"tuck_lid" => TuckCarton(l, w, d, bottomOnFront: false, autoBottom: false, hang: false), 
			"rte" => TuckCarton(l, w, d, bottomOnFront: true, autoBottom: false, hang: false), 
			"tuck_lock" => TuckCarton(l, w, d, bottomOnFront: false, autoBottom: true, hang: false), 
			"coffee" => TuckCarton(l, w, d, bottomOnFront: false, autoBottom: true, hang: false), 
			"c_hang" => TuckCarton(l, w, d, bottomOnFront: false, autoBottom: false, hang: true), 
			"c_crash" => TuckCarton(l, w, d, bottomOnFront: false, autoBottom: true, hang: false), 
			"c_seal" => SealEnd(l, w, d), 
			"c_sleeve" => Sleeve(l, w, d), 
			"f0201" => Slotted(l, w, d, fullOverlap: false), 
			"f0203" => Slotted(l, w, d, fullOverlap: true), 
			"f0410" => Folder5(l, w, d), 
			"f0421" => Tray(l, w, d, rolls: true), 
			"f0300" => Telescope(l, w, d), 
			"f0426" => Pizza(l, w, d, Math.Max(16.0, Math.Min(45.0, 0.55 * d + 8.0))), 
			"f0427" => Mailer(l, w, d, rolls: true, dust: true, Math.Min(45.0, 0.55 * d + 8.0)), 
			"c_cake" => Mailer(l, w, d, rolls: false, dust: false, Math.Min(d - 2.0, Math.Max(20.0, 0.4 * d))), 
			"hinged" => Mailer(l, w, d, rolls: false, dust: false, 12.0), 
			_ => null, 
		};
	}

	private static FoldRig TuckCarton(double l, double w, double d, bool bottomOnFront, bool autoBottom, bool hang)
	{
		FoldRig foldRig = new FoldRig();
		double num = 0.0;
		double num2 = l + w;
		double num3 = 2.0 * l + w;
		double bx = 2.0 * (l + w);
		double h = Math.Max(10.0, 0.13 * w + 8.0);
		double h2 = Math.Max(12.0, Math.Min(20.0, 0.45 * w + 6.0));
		double h3 = Math.Max(10.0, 0.7 * w);
		double num4 = 1.5;
		RigPanel rigPanel = foldRig.Root(num, 0.0, l, 0.0, 0.0, 1.0, d);
		RigPanel rigPanel2 = rigPanel.Add(FoldRig.P(l, 0.0, l, d, 1.0, 0.0, w, 90.0, 0.04, 0.3));
		RigPanel rigPanel3 = rigPanel2.Add(FoldRig.P(num2, 0.0, num2, d, 1.0, 0.0, l, 90.0, 0.1, 0.38));
		RigPanel rigPanel4 = rigPanel3.Add(FoldRig.P(num3, 0.0, num3, d, 1.0, 0.0, w, 90.0, 0.16, 0.46));
		rigPanel.Add(FoldRig.P(num, 0.0, num, d, -1.0, 0.0, h, 90.0, 0.2, 0.5, inside: true));
		rigPanel2.Add(FoldRig.P(l, 0.0, num2, 0.0, 0.0, -1.0, h3, 88.0, 0.5, 0.66));
		rigPanel4.Add(FoldRig.P(num3, 0.0, bx, 0.0, 0.0, -1.0, h3, 88.0, 0.5, 0.66));
		if (hang)
		{
			rigPanel.Add(FoldRig.P(num, 0.0, l, 0.0, 0.0, -1.0, 25.0, 0.0, 0.0, 0.0)).Add(FoldRig.P(num + 1.0, -25.0, l - 1.0, -25.0, 0.0, -1.0, 25.0, 176.0, 0.4, 0.58));
			rigPanel3.Add(FoldRig.P(num2, 0.0, num3, 0.0, 0.0, -1.0, w, 90.0, 0.62, 0.85)).Add(FoldRig.P(num2 + num4, 0.0 - w, num3 - num4, 0.0 - w, 0.0, -1.0, h2, 102.0, 0.82, 1.0));
		}
		else
		{
			rigPanel.Add(FoldRig.P(num, 0.0, l, 0.0, 0.0, -1.0, w, 90.0, 0.62, 0.85)).Add(FoldRig.P(num + num4, 0.0 - w, l - num4, 0.0 - w, 0.0, -1.0, h2, 102.0, 0.82, 1.0));
		}
		if (autoBottom)
		{
			rigPanel.Add(FoldRig.P(num, d, l, d, 0.0, 1.0, 0.62 * w, 90.0, 0.52, 0.72));
			rigPanel3.Add(FoldRig.P(num2, d, num3, d, 0.0, 1.0, 0.62 * w, 89.0, 0.56, 0.76));
			rigPanel2.Add(FoldRig.P(l, d, num2, d, 0.0, 1.0, 0.45 * w, 88.0, 0.48, 0.66));
			rigPanel4.Add(FoldRig.P(num3, d, bx, d, 0.0, 1.0, 0.45 * w, 88.0, 0.48, 0.66));
			return foldRig;
		}
		rigPanel2.Add(FoldRig.P(l, d, num2, d, 0.0, 1.0, h3, 88.0, 0.5, 0.66));
		rigPanel4.Add(FoldRig.P(num3, d, bx, d, 0.0, 1.0, h3, 88.0, 0.5, 0.66));
		RigPanel rigPanel5 = (bottomOnFront ? rigPanel3 : rigPanel);
		double num5 = (bottomOnFront ? num2 : num);
		double num6 = (bottomOnFront ? num3 : l);
		rigPanel5.Add(FoldRig.P(num5, d, num6, d, 0.0, 1.0, w, 90.0, 0.62, 0.85)).Add(FoldRig.P(num5 + num4, d + w, num6 - num4, d + w, 0.0, 1.0, h2, 102.0, 0.82, 1.0));
		return foldRig;
	}

	private static FoldRig SealEnd(double l, double w, double d)
	{
		FoldRig foldRig = new FoldRig();
		double num = 0.0;
		double num2 = l + w;
		double num3 = 2.0 * l + w;
		double item = 2.0 * (l + w);
		double h = Math.Max(10.0, 0.13 * w + 8.0);
		double h2 = w / 2.0 + 5.0;
		double h3 = w / 2.0 - 1.0;
		RigPanel rigPanel = foldRig.Root(num, 0.0, l, 0.0, 0.0, 1.0, d);
		RigPanel rigPanel2 = rigPanel.Add(FoldRig.P(l, 0.0, l, d, 1.0, 0.0, w, 90.0, 0.04, 0.3));
		RigPanel rigPanel3 = rigPanel2.Add(FoldRig.P(num2, 0.0, num2, d, 1.0, 0.0, l, 90.0, 0.1, 0.38));
		RigPanel item2 = rigPanel3.Add(FoldRig.P(num3, 0.0, num3, d, 1.0, 0.0, w, 90.0, 0.16, 0.46));
		rigPanel.Add(FoldRig.P(num, 0.0, num, d, -1.0, 0.0, h, 90.0, 0.2, 0.5, inside: true));
		(RigPanel, double, double)[] array = new (RigPanel, double, double)[2]
		{
			(rigPanel2, l, num2),
			(item2, num3, item)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (rigPanel4, ax, bx) = array[i];
			rigPanel4.Add(FoldRig.P(ax, 0.0, bx, 0.0, 0.0, -1.0, h3, 88.0, 0.48, 0.64));
			rigPanel4.Add(FoldRig.P(ax, d, bx, d, 0.0, 1.0, h3, 88.0, 0.48, 0.64));
		}
		rigPanel.Add(FoldRig.P(num, 0.0, l, 0.0, 0.0, -1.0, h2, 91.0, 0.62, 0.8));
		rigPanel3.Add(FoldRig.P(num2, 0.0, num3, 0.0, 0.0, -1.0, h2, 88.0, 0.74, 0.94));
		rigPanel.Add(FoldRig.P(num, d, l, d, 0.0, 1.0, h2, 91.0, 0.62, 0.8));
		rigPanel3.Add(FoldRig.P(num2, d, num3, d, 0.0, 1.0, h2, 88.0, 0.74, 0.94));
		return foldRig;
	}

	private static FoldRig Sleeve(double l, double w, double len)
	{
		FoldRig foldRig = new FoldRig();
		double num = 0.0;
		double num2 = l + w;
		double num3 = 2.0 * l + w;
		double h = Math.Max(10.0, 0.13 * w + 8.0);
		RigPanel rigPanel = foldRig.Root(num, 0.0, l, 0.0, 0.0, 1.0, len);
		rigPanel.Add(FoldRig.P(l, 0.0, l, len, 1.0, 0.0, w, 90.0, 0.1, 0.45)).Add(FoldRig.P(num2, 0.0, num2, len, 1.0, 0.0, l, 90.0, 0.25, 0.65)).Add(FoldRig.P(num3, 0.0, num3, len, 1.0, 0.0, w, 90.0, 0.45, 0.85));
		rigPanel.Add(FoldRig.P(num, 0.0, num, len, -1.0, 0.0, h, 90.0, 0.6, 0.95, inside: true));
		return foldRig;
	}

	private static FoldRig Slotted(double l, double w, double d, bool fullOverlap)
	{
		FoldRig foldRig = new FoldRig();
		double num = 0.0;
		double num2 = l + w;
		double num3 = 2.0 * l + w;
		double item = 2.0 * (l + w);
		double h = 32.0;
		double h2 = w / 2.0;
		double h3 = (fullOverlap ? (w - 2.0) : (w / 2.0));
		RigPanel rigPanel = foldRig.Root(num, 0.0, l, 0.0, 0.0, 1.0, d);
		RigPanel rigPanel2 = rigPanel.Add(FoldRig.P(l, 0.0, l, d, 1.0, 0.0, w, 90.0, 0.05, 0.32));
		RigPanel rigPanel3 = rigPanel2.Add(FoldRig.P(num2, 0.0, num2, d, 1.0, 0.0, l, 90.0, 0.12, 0.4));
		RigPanel item2 = rigPanel3.Add(FoldRig.P(num3, 0.0, num3, d, 1.0, 0.0, w, 90.0, 0.2, 0.48));
		rigPanel.Add(FoldRig.P(num, 0.0, num, d, -1.0, 0.0, h, 90.0, 0.25, 0.52, inside: true));
		(RigPanel, double, double)[] array = new (RigPanel, double, double)[2]
		{
			(rigPanel2, l, num2),
			(item2, num3, item)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (rigPanel4, ax, bx) = array[i];
			rigPanel4.Add(FoldRig.P(ax, 0.0, bx, 0.0, 0.0, -1.0, h2, 90.0, 0.55, 0.74));
			rigPanel4.Add(FoldRig.P(ax, d, bx, d, 0.0, 1.0, h2, 90.0, 0.55, 0.74));
		}
		array = new (RigPanel, double, double)[2]
		{
			(rigPanel, num, l),
			(rigPanel3, num2, num3)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (rigPanel5, ax2, bx2) = array[i];
			rigPanel5.Add(FoldRig.P(ax2, 0.0, bx2, 0.0, 0.0, -1.0, h3, 89.2, 0.74, 0.95));
			rigPanel5.Add(FoldRig.P(ax2, d, bx2, d, 0.0, 1.0, h3, 89.2, 0.74, 0.95));
		}
		return foldRig;
	}

	private static FoldRig Folder5(double l, double w, double d)
	{
		FoldRig foldRig = new FoldRig();
		double h = Math.Min(w, d) / 2.0 + 6.0;
		double[] array = new double[5] { d, w, d, w, d };
		double num = 0.0;
		RigPanel rigPanel = null;
		for (int i = 0; i < 5; i++)
		{
			RigPanel rigPanel2 = ((rigPanel == null) ? foldRig.Root(0.0, num, l, num, 0.0, 1.0, array[i]) : rigPanel.Add(FoldRig.P(0.0, num, l, num, 0.0, 1.0, array[i], 90.0, 0.28 + (double)i * 0.13, 0.46 + (double)i * 0.13)));
			rigPanel2.Add(FoldRig.P(0.0, num, 0.0, num + array[i], -1.0, 0.0, h, 88.0, 0.04, 0.22));
			rigPanel2.Add(FoldRig.P(l, num, l, num + array[i], 1.0, 0.0, h, 88.0, 0.04, 0.22));
			num += array[i];
			rigPanel = rigPanel2;
		}
		return foldRig;
	}

	private static FoldRig Tray(double l, double w, double d, bool rolls, double ox = 0.0)
	{
		FoldRig foldRig = new FoldRig();
		TrayInto(foldRig, l, w, d, rolls, ox);
		return foldRig;
	}

	private static void TrayInto(FoldRig rig, double l, double w, double d, bool rolls, double ox)
	{
		double h = Math.Min(d - 1.0, 32.0);
		RigPanel rigPanel = rig.Root(ox, 0.0, ox + l, 0.0, 0.0, 1.0, w);
		RigPanel rigPanel2 = rigPanel.Add(FoldRig.P(ox, 0.0, ox + l, 0.0, 0.0, -1.0, d, 90.0, 0.06, 0.34));
		RigPanel rigPanel3 = rigPanel.Add(FoldRig.P(ox, w, ox + l, w, 0.0, 1.0, d, 90.0, 0.06, 0.34));
		RigPanel rigPanel4 = rigPanel.Add(FoldRig.P(ox, 0.0, ox, w, -1.0, 0.0, d, 90.0, 0.16, 0.46));
		RigPanel rigPanel5 = rigPanel.Add(FoldRig.P(ox + l, 0.0, ox + l, w, 1.0, 0.0, d, 90.0, 0.16, 0.46));
		rigPanel2.Add(FoldRig.P(ox, 0.0 - d, ox, 0.0, -1.0, 0.0, h, 90.0, 0.46, 0.62));
		rigPanel2.Add(FoldRig.P(ox + l, 0.0 - d, ox + l, 0.0, 1.0, 0.0, h, 90.0, 0.46, 0.62));
		rigPanel3.Add(FoldRig.P(ox, w, ox, w + d, -1.0, 0.0, h, 90.0, 0.46, 0.62));
		rigPanel3.Add(FoldRig.P(ox + l, w, ox + l, w + d, 1.0, 0.0, h, 90.0, 0.46, 0.62));
		if (rolls)
		{
			rigPanel4.Add(FoldRig.P(ox - d, 0.0, ox - d, w, -1.0, 0.0, Math.Max(8.0, d - 3.0), 178.0, 0.64, 0.9, inside: true));
			rigPanel5.Add(FoldRig.P(ox + l + d, 0.0, ox + l + d, w, 1.0, 0.0, Math.Max(8.0, d - 3.0), 178.0, 0.64, 0.9, inside: true));
		}
	}

	private static FoldRig Telescope(double l, double w, double d)
	{
		FoldRig foldRig = new FoldRig();
		TrayInto(foldRig, l, w, d, rolls: false, 0.0);
		TrayInto(foldRig, l + 6.0, w + 6.0, d, rolls: false, l + 2.0 * d + 26.0);
		return foldRig;
	}

	private static FoldRig Pizza(double l, double w, double d, double tuckDepth)
	{
		FoldRig foldRig = new FoldRig();
		double h = Math.Min(d - 2.0, 35.0);
		double num = 1.5;
		RigPanel rigPanel = foldRig.Root(0.0, 0.0, l, 0.0, 0.0, 1.0, w);
		RigPanel rigPanel2 = rigPanel.Add(FoldRig.P(0.0, 0.0, 0.0, w, -1.0, 0.0, d, 90.0, 0.06, 0.28));
		RigPanel rigPanel3 = rigPanel.Add(FoldRig.P(l, 0.0, l, w, 1.0, 0.0, d, 90.0, 0.06, 0.28));
		rigPanel2.Add(FoldRig.P(0.0 - d, w, 0.0, w, 0.0, 1.0, h, 90.5, 0.28, 0.42));
		rigPanel3.Add(FoldRig.P(l, w, l + d, w, 0.0, 1.0, h, 90.5, 0.28, 0.42));
		rigPanel2.Add(FoldRig.P(0.0 - d, 0.0, 0.0, 0.0, 0.0, -1.0, h, 90.5, 0.28, 0.42));
		rigPanel3.Add(FoldRig.P(l, 0.0, l + d, 0.0, 0.0, -1.0, h, 90.5, 0.28, 0.42));
		rigPanel.Add(FoldRig.P(0.0, w, l, w, 0.0, 1.0, d, 90.0, 0.42, 0.56)).Add(FoldRig.P(2.4, w + d, l - 2.4, w + d, 0.0, 1.0, Math.Max(8.0, d - 3.0), 176.0, 0.56, 0.72, inside: true));
		RigPanel rigPanel4 = rigPanel.Add(FoldRig.P(0.0, 0.0, l, 0.0, 0.0, -1.0, d, 90.0, 0.42, 0.56)).Add(FoldRig.P(0.0, 0.0 - d, l, 0.0 - d, 0.0, -1.0, w, 90.0, 0.72, 0.88));
		rigPanel4.Add(FoldRig.P(0.0, 0.0 - d - w, 0.0, 0.0 - d, -1.0, 0.0, Math.Max(10.0, d - 2.0), 92.0, 0.62, 0.74));
		rigPanel4.Add(FoldRig.P(l, 0.0 - d - w, l, 0.0 - d, 1.0, 0.0, Math.Max(10.0, d - 2.0), 92.0, 0.62, 0.74));
		rigPanel4.Add(FoldRig.P(0.0, 0.0 - d - w, l, 0.0 - d - w, 0.0, -1.0, d, 90.0, 0.82, 0.94)).Add(FoldRig.P(num, -2.0 * d - w, l - num, -2.0 * d - w, 0.0, -1.0, tuckDepth, 100.0, 0.9, 1.0));
		return foldRig;
	}

	private static FoldRig Mailer(double l, double w, double d, bool rolls, bool dust, double tuckDepth)
	{
		FoldRig foldRig = new FoldRig();
		double h = Math.Min(d - 1.0, 32.0);
		double num = 1.5;
		RigPanel rigPanel = foldRig.Root(0.0, 0.0, l, 0.0, 0.0, 1.0, w);
		RigPanel rigPanel2 = rigPanel.Add(FoldRig.P(0.0, w, l, w, 0.0, 1.0, d, 90.0, 0.06, 0.32));
		rigPanel2.Add(FoldRig.P(0.0, w, 0.0, w + d, -1.0, 0.0, h, 90.0, 0.3, 0.48));
		rigPanel2.Add(FoldRig.P(l, w, l, w + d, 1.0, 0.0, h, 90.0, 0.3, 0.48));
		RigPanel rigPanel3 = rigPanel.Add(FoldRig.P(0.0, 0.0, l, 0.0, 0.0, -1.0, d, 90.0, 0.06, 0.32));
		rigPanel3.Add(FoldRig.P(0.0, 0.0 - d, 0.0, 0.0, -1.0, 0.0, h, 90.0, 0.3, 0.48));
		rigPanel3.Add(FoldRig.P(l, 0.0 - d, l, 0.0, 1.0, 0.0, h, 90.0, 0.3, 0.48));
		RigPanel rigPanel4 = rigPanel.Add(FoldRig.P(0.0, 0.0, 0.0, w, -1.0, 0.0, d, 90.0, 0.14, 0.4));
		RigPanel rigPanel5 = rigPanel.Add(FoldRig.P(l, 0.0, l, w, 1.0, 0.0, d, 90.0, 0.14, 0.4));
		if (rolls)
		{
			rigPanel4.Add(FoldRig.P(0.0 - d, 0.0, 0.0 - d, w, -1.0, 0.0, Math.Max(8.0, d - 3.0), 178.0, 0.42, 0.62, inside: true));
			rigPanel5.Add(FoldRig.P(l + d, 0.0, l + d, w, 1.0, 0.0, Math.Max(8.0, d - 3.0), 178.0, 0.42, 0.62, inside: true));
		}
		RigPanel rigPanel6 = rigPanel3.Add(FoldRig.P(0.0, 0.0 - d, l, 0.0 - d, 0.0, -1.0, w, 90.0, 0.62, 0.84));
		if (dust)
		{
			rigPanel6.Add(FoldRig.P(0.0, 0.0 - d - w, 0.0, 0.0 - d, -1.0, 0.0, Math.Max(8.0, d - 2.0), 88.0, 0.5, 0.64));
			rigPanel6.Add(FoldRig.P(l, 0.0 - d - w, l, 0.0 - d, 1.0, 0.0, Math.Max(8.0, d - 2.0), 88.0, 0.5, 0.64));
		}
		rigPanel6.Add(FoldRig.P(0.0, 0.0 - d - w, l, 0.0 - d - w, 0.0, -1.0, d, 90.0, 0.76, 0.92)).Add(FoldRig.P(num, -2.0 * d - w, l - num, -2.0 * d - w, 0.0, -1.0, tuckDepth, 100.0, 0.88, 1.0));
		return foldRig;
	}
}
