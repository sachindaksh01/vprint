using System;
using System.Collections.Generic;

namespace SunderImpose;

public static class PlateLayout
{
	public static PlateResult Compute(IReadOnlyList<PlateDesign> designs, double sheetWmm, double sheetHmm, double gripperMm, double marginMm, double gapMm, PlateScheme scheme, bool autoFill, bool allowRotate, bool backRotated)
	{
		PlateResult plateResult = new PlateResult
		{
			SheetWpt = Units.MmToPt(sheetWmm),
			SheetHpt = Units.MmToPt(sheetHmm),
			GripperPt = Units.MmToPt(gripperMm),
			Scheme = scheme,
			BackRotated = backRotated
		};
		double num = Units.MmToPt(marginMm);
		double num2 = Units.MmToPt(gapMm);
		double num3 = num;
		double num4 = num;
		double num5 = plateResult.SheetWpt - 2.0 * num;
		double num6 = plateResult.SheetHpt - num - Math.Max(num, plateResult.GripperPt);
		double num7 = num3;
		double num8 = num4;
		double num9 = num5;
		double num10 = num6;
		if (scheme == PlateScheme.WorkAndTurn)
		{
			num9 = (num5 - num2) / 2.0;
		}
		if (scheme == PlateScheme.WorkAndTumble)
		{
			num8 = plateResult.SheetHpt / 2.0 + num2 / 2.0;
			num10 = plateResult.SheetHpt - Math.Max(num, plateResult.GripperPt) - num8;
		}
		plateResult.FrontArea = (X: num7, Y: num8, W: num9, H: num10);
		List<GangInput> list = new List<GangInput>();
		for (int i = 0; i < designs.Count; i++)
		{
			PlateDesign plateDesign = designs[i];
			double num11 = Units.MmToPt(plateDesign.PieceWmm);
			double num12 = Units.MmToPt(plateDesign.PieceHmm);
			if (plateDesign.Turn == PlateTurn.Turned)
			{
				double num13 = num12;
				num12 = num11;
				num11 = num13;
			}
			list.Add(new GangInput(i, num11, num12, Math.Max(0, plateDesign.Qty), (plateDesign.Turn == PlateTurn.Auto) & allowRotate));
		}
		GangRun.SheetResult sheetResult = (autoFill ? GangRun.OptimizeOneSheet(list, num9, num10, num2, 0.0, allowRotate) : GangRun.PackOneSheet(list, num9, num10, num2, 0.0, allowRotate));
		plateResult.RunLength = sheetResult.RunLength;
		foreach (KeyValuePair<int, int> item2 in sheetResult.Placed)
		{
			plateResult.Placed[item2.Key] = item2.Value;
		}
		foreach (KeyValuePair<int, int> item3 in sheetResult.Overflow)
		{
			plateResult.Overflow[item3.Key] = item3.Value;
		}
		foreach (GangPlacement placement in sheetResult.Placements)
		{
			int num14 = (((designs[placement.Id].Turn == PlateTurn.Turned) ? 90 : 0) + placement.Rotation) % 360;
			PlatePiece item = new PlatePiece(placement.Id, IsBack: false, num7 + placement.X, num8 + placement.Y, placement.W, placement.H, num14);
			plateResult.Front.Add(item);
			if (scheme != PlateScheme.Single)
			{
				bool flag = ((num14 == 90 || num14 == 270) ? true : false);
				bool flag2 = flag;
				int rotation = ((backRotated != flag2) ? ((num14 + 180) % 360) : num14);
				switch (scheme)
				{
				case PlateScheme.Sheetwise:
					plateResult.BackPlate.Add(new PlatePiece(placement.Id, IsBack: true, plateResult.SheetWpt - item.X - item.W, item.Y, item.W, item.H, rotation));
					break;
				case PlateScheme.WorkAndTurn:
					plateResult.Front.Add(new PlatePiece(placement.Id, IsBack: true, plateResult.SheetWpt - item.X - item.W, item.Y, item.W, item.H, rotation));
					break;
				case PlateScheme.WorkAndTumble:
					plateResult.Front.Add(new PlatePiece(placement.Id, IsBack: true, item.X, plateResult.SheetHpt - item.Y - item.H, item.W, item.H, rotation));
					break;
				}
			}
		}
		return plateResult;
	}
}
