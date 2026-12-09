namespace SunderImpose;

public readonly record struct PlacedPage(int PageNumber, int LinkId, double XPt, double YPt, double WidthPt, double HeightPt, double Rotation = 0.0);
