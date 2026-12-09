using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace SunderImpose;

public sealed class Box3DScene
{
	public Model3DGroup Group { get; } = new Model3DGroup();

	public FoldRig? Rig { get; private set; }

	public bool Rigged => Rig != null;

	public double Dist { get; private set; } = 620.0;

	public AxisAngleRotation3D Yaw { get; } = new AxisAngleRotation3D(new Vector3D(0.0, 1.0, 0.0), 32.0);

	public AxisAngleRotation3D Pitch { get; } = new AxisAngleRotation3D(new Vector3D(1.0, 0.0, 0.0), -22.0);

	public GeometryModel3D? MockModel { get; private set; }

	public static Box3DScene Build(string key, string tag, double l, double w, double h)
	{
		Box3DScene box3DScene = new Box3DScene();
		(Color Outside, Color Inside) tuple = FoldRigs.Board(tag);
		Color item = tuple.Outside;
		Color item2 = tuple.Inside;
		box3DScene.Rig = (FoldRigs.Has(key) ? FoldRigs.Build(key, l, w, h) : null);
		Model3DGroup model3DGroup;
		double r;
		if (box3DScene.Rig != null)
		{
			model3DGroup = box3DScene.Rig.Build(item, item2);
			Rect3D flatBounds = box3DScene.Rig.FlatBounds;
			RigPanel rigPanel = box3DScene.Rig.Roots[0];
			Point3D point3D = rigPanel.Hinge + rigPanel.Axis * (rigPanel.W / 2.0) + rigPanel.Extend * (rigPanel.H / 2.0);
			double num = 0.55 * point3D.X + 0.45 * (flatBounds.X + flatBounds.SizeX / 2.0);
			double num2 = 0.55 * point3D.Z + 0.45 * (flatBounds.Z + flatBounds.SizeZ / 2.0);
			Transform3DGroup transform3DGroup = new Transform3DGroup();
			transform3DGroup.Children.Add(new TranslateTransform3D(0.0 - num, 1.2, 0.0 - num2));
			transform3DGroup.Children.Add(new RotateTransform3D(box3DScene.Pitch));
			transform3DGroup.Children.Add(new RotateTransform3D(box3DScene.Yaw));
			model3DGroup.Transform = transform3DGroup;
			box3DScene.Dist = Math.Max(340.0, 1.25 * Math.Sqrt(flatBounds.SizeX * flatBounds.SizeX + flatBounds.SizeZ * flatBounds.SizeZ));
			r = Math.Max(flatBounds.SizeX, flatBounds.SizeZ) * 0.55;
			box3DScene.Rig.Update(0.0);
		}
		else
		{
			model3DGroup = box3DScene.SolidBox(l, w, h, item);
			r = 240.0;
		}
		box3DScene.Group.Children.Add(new AmbientLight(Color.FromRgb(138, 138, 144)));
		box3DScene.Group.Children.Add(new DirectionalLight(Color.FromRgb(156, 156, 164), new Vector3D(-0.45, -1.0, -1.2)));
		box3DScene.Group.Children.Add(new DirectionalLight(Color.FromRgb(78, 78, 86), new Vector3D(1.0, -0.2, 0.7)));
		box3DScene.Group.Children.Add(new DirectionalLight(Color.FromRgb(51, 51, 58), new Vector3D(-0.8, 0.4, 0.9)));
		GeometryModel3D geometryModel3D = GroundDisk(r);
		Transform3DGroup transform3DGroup2 = new Transform3DGroup();
		transform3DGroup2.Children.Add(new RotateTransform3D(box3DScene.Pitch));
		transform3DGroup2.Children.Add(new RotateTransform3D(box3DScene.Yaw));
		geometryModel3D.Transform = transform3DGroup2;
		box3DScene.Group.Children.Add(geometryModel3D);
		box3DScene.Group.Children.Add(model3DGroup);
		return box3DScene;
	}

	private Model3DGroup SolidBox(double l, double w, double h, Color face)
	{
		double num = Math.Max(l, Math.Max(w, h));
		double num2 = 300.0 / num;
		double num3 = l * num2 / 2.0;
		double num4 = h * num2 / 2.0;
		double num5 = w * num2 / 2.0;
		MeshGeometry3D mesh = new MeshGeometry3D();
		Point3D[] array = new Point3D[8]
		{
			new Point3D(0.0 - num3, 0.0 - num4, num5),
			new Point3D(num3, 0.0 - num4, num5),
			new Point3D(num3, num4, num5),
			new Point3D(0.0 - num3, num4, num5),
			new Point3D(num3, 0.0 - num4, 0.0 - num5),
			new Point3D(0.0 - num3, 0.0 - num4, 0.0 - num5),
			new Point3D(0.0 - num3, num4, 0.0 - num5),
			new Point3D(num3, num4, 0.0 - num5)
		};
		Face(array[0], array[1], array[2], array[3]);
		Face(array[4], array[5], array[6], array[7]);
		Face(array[1], array[4], array[7], array[2]);
		Face(array[5], array[0], array[3], array[6]);
		Face(array[3], array[2], array[7], array[6]);
		Face(array[5], array[4], array[1], array[0]);
		SolidColorBrush brush = new SolidColorBrush(face);
		MockModel = new GeometryModel3D(mesh, new DiffuseMaterial(brush))
		{
			BackMaterial = new DiffuseMaterial(brush)
		};
		Transform3DGroup transform3DGroup = new Transform3DGroup();
		transform3DGroup.Children.Add(new TranslateTransform3D(0.0, num4 + 1.2, 0.0));
		transform3DGroup.Children.Add(new RotateTransform3D(Pitch));
		transform3DGroup.Children.Add(new RotateTransform3D(Yaw));
		return new Model3DGroup
		{
			Transform = transform3DGroup,
			Children = { (Model3D)MockModel }
		};
		void Face(Point3D a, Point3D b, Point3D c, Point3D d)
		{
			//IL_0078: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f0: Unknown result type (might be due to invalid IL or missing references)
			int count = mesh.Positions.Count;
			mesh.Positions.Add(a);
			mesh.Positions.Add(b);
			mesh.Positions.Add(c);
			mesh.Positions.Add(d);
			mesh.TextureCoordinates.Add(new Point(0.0, 1.0));
			mesh.TextureCoordinates.Add(new Point(1.0, 1.0));
			mesh.TextureCoordinates.Add(new Point(1.0, 0.0));
			mesh.TextureCoordinates.Add(new Point(0.0, 0.0));
			mesh.TriangleIndices.Add(count);
			mesh.TriangleIndices.Add(count + 1);
			mesh.TriangleIndices.Add(count + 2);
			mesh.TriangleIndices.Add(count);
			mesh.TriangleIndices.Add(count + 2);
			mesh.TriangleIndices.Add(count + 3);
		}
	}

	private static GeometryModel3D GroundDisk(double r)
	{
		MeshGeometry3D meshGeometry3D = new MeshGeometry3D();
		meshGeometry3D.Positions.Add(new Point3D(0.0, 0.0, 0.0));
		for (int i = 0; i <= 40; i++)
		{
			double num = Math.PI * 2.0 * (double)i / 40.0;
			meshGeometry3D.Positions.Add(new Point3D(r * Math.Cos(num), 0.0, r * Math.Sin(num)));
		}
		for (int j = 1; j <= 40; j++)
		{
			meshGeometry3D.TriangleIndices.Add(0);
			meshGeometry3D.TriangleIndices.Add(j + 1);
			meshGeometry3D.TriangleIndices.Add(j);
		}
		SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(46, 0, 0, 8));
		return new GeometryModel3D(meshGeometry3D, new DiffuseMaterial(brush));
	}
}
