using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace SunderImpose;

public sealed class RigPanel
{
	public Point3D Hinge;

	public Vector3D Axis;

	public Vector3D Extend;

	public double W;

	public double H;

	public double AngleClosed;

	public double T0;

	public double T1;

	public bool Inside;

	public readonly List<RigPanel> Kids = new List<RigPanel>();

	internal AxisAngleRotation3D? Rot;

	public RigPanel Add(RigPanel child)
	{
		Kids.Add(child);
		return child;
	}
}
