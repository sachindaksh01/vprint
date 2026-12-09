using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace SunderImpose;

public sealed class FoldRig
{
	public readonly List<RigPanel> Roots = new List<RigPanel>();

	private readonly List<RigPanel> _all = new List<RigPanel>();

	public Rect3D FlatBounds { get; private set; } = Rect3D.Empty;

	public static RigPanel P(double ax, double az, double bx, double bz, double ex, double ez, double h, double angle, double t0, double t1, bool inside = false)
	{
		Point3D point3D = new Point3D(ax, 0.0, az);
		Point3D point3D2 = new Point3D(bx, 0.0, bz);
		Vector3D vector3D = new Vector3D(ex, 0.0, ez);
		vector3D.Normalize();
		Vector3D vector3D2 = point3D2 - point3D;
		double length = vector3D2.Length;
		vector3D2.Normalize();
		if (Vector3D.CrossProduct(vector3D2, vector3D).Y < 0.0)
		{
			vector3D2 = -vector3D2;
			point3D = point3D2;
		}
		return new RigPanel
		{
			Hinge = point3D,
			Axis = vector3D2,
			Extend = vector3D,
			W = length,
			H = h,
			AngleClosed = angle,
			T0 = t0,
			T1 = t1,
			Inside = inside
		};
	}

	public RigPanel Root(double ax, double az, double bx, double bz, double ex, double ez, double h)
	{
		RigPanel rigPanel = P(ax, az, bx, bz, ex, ez, h, 0.0, 0.0, 1.0);
		Roots.Add(rigPanel);
		return rigPanel;
	}

	public Model3DGroup Build(Color outside, Color inside)
	{
		Model3DGroup model3DGroup = new Model3DGroup();
		_all.Clear();
		FlatBounds = Rect3D.Empty;
		foreach (RigPanel root in Roots)
		{
			model3DGroup.Children.Add(Node(root, outside, inside));
		}
		return model3DGroup;
	}

	private Model3DGroup Node(RigPanel p, Color oc, Color ic)
	{
		_all.Add(p);
		Rect3D flatBounds = FlatBounds;
		Point3D[] array = Corners(p);
		foreach (Point3D point in array)
		{
			flatBounds.Union(point);
		}
		FlatBounds = flatBounds;
		Model3DGroup model3DGroup = new Model3DGroup();
		model3DGroup.Children.Add(Quad(p, oc, ic));
		foreach (RigPanel kid in p.Kids)
		{
			model3DGroup.Children.Add(Node(kid, oc, ic));
		}
		p.Rot = new AxisAngleRotation3D(p.Axis, 0.0);
		model3DGroup.Transform = new RotateTransform3D(p.Rot, p.Hinge);
		return model3DGroup;
	}

	private static Point3D[] Corners(RigPanel p)
	{
		Point3D hinge = p.Hinge;
		Point3D point3D = p.Hinge + p.Axis * p.W;
		Point3D point3D2 = point3D + p.Extend * p.H;
		Point3D point3D3 = p.Hinge + p.Extend * p.H;
		return new Point3D[4] { hinge, point3D, point3D2, point3D3 };
	}

	private static GeometryModel3D Quad(RigPanel p, Color oc, Color ic)
	{
		Point3D[] array = Corners(p);
		MeshGeometry3D meshGeometry3D = new MeshGeometry3D();
		Point3D[] array2 = array;
		foreach (Point3D value in array2)
		{
			meshGeometry3D.Positions.Add(value);
		}
		meshGeometry3D.TriangleIndices.Add(0);
		meshGeometry3D.TriangleIndices.Add(2);
		meshGeometry3D.TriangleIndices.Add(1);
		meshGeometry3D.TriangleIndices.Add(0);
		meshGeometry3D.TriangleIndices.Add(3);
		meshGeometry3D.TriangleIndices.Add(2);
		Color color = (p.Inside ? ic : oc);
		MaterialGroup materialGroup = new MaterialGroup();
		materialGroup.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
		materialGroup.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(48, byte.MaxValue, byte.MaxValue, byte.MaxValue)), 42.0));
		return new GeometryModel3D(meshGeometry3D, materialGroup)
		{
			BackMaterial = new DiffuseMaterial(new SolidColorBrush(ic))
		};
	}

	public void Update(double t)
	{
		foreach (RigPanel item in _all)
		{
			if (item.Rot != null)
			{
				double num = ((item.T1 <= item.T0) ? 1.0 : ((t - item.T0) / (item.T1 - item.T0)));
				if (num <= 0.0)
				{
					num = 0.0;
				}
				else
				{
					num = ((num >= 1.0) ? 1.0 : (num * num * (3.0 - 2.0 * num)));
				}
				item.Rot.Angle = item.AngleClosed * num;
			}
		}
	}
}
