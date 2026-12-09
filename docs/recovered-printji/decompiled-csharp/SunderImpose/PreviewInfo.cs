using System.Collections.Generic;

namespace SunderImpose;

public readonly record struct PreviewInfo(double CanvasWpt, double CanvasHpt, double SheetXPt, double SheetYPt, double SheetWpt, double SheetHpt, List<PlacedPage> Pages);
