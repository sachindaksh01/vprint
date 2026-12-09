using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SunderImpose;

public sealed class PatternPad : FrameworkElement
{
	private readonly List<int> _seq = new List<int>();

	private bool _drawing;

	private Point _cursor;

	private bool _locked;

	private static readonly Brush Dot;

	private static readonly Brush DotHit;

	private static readonly Brush DotCore;

	private static readonly Pen Link;

	private static readonly Brush BadCore;

	private static readonly Pen BadLink;

	private bool _bad;

	public string Sequence => string.Join("-", _seq);

	public int Count => _seq.Count;

	private double Cell => Math.Min(ActualWidth, ActualHeight) / 3.0;

	public event Action? Completed;

	static PatternPad()
	{
		Dot = new SolidColorBrush(Color.FromRgb(200, 201, 208));
		DotHit = new SolidColorBrush(Color.FromRgb(242, 107, 29));
		DotCore = new SolidColorBrush(Color.FromRgb(242, 107, 29));
		Link = new Pen(new SolidColorBrush(Color.FromArgb(230, 242, 107, 29)), 5.0)
		{
			StartLineCap = PenLineCap.Round,
			EndLineCap = PenLineCap.Round
		};
		BadCore = new SolidColorBrush(Color.FromRgb(201, 52, 56));
		BadLink = new Pen(new SolidColorBrush(Color.FromArgb(230, 201, 52, 56)), 5.0)
		{
			StartLineCap = PenLineCap.Round,
			EndLineCap = PenLineCap.Round
		};
		((Freezable)Dot).Freeze();
		((Freezable)DotHit).Freeze();
		((Freezable)DotCore).Freeze();
		((Freezable)Link).Freeze();
		((Freezable)BadCore).Freeze();
		((Freezable)BadLink).Freeze();
	}

	public PatternPad()
	{
		Width = 240.0;
		Height = 240.0;
		Focusable = true;
		Cursor = Cursors.Hand;
	}

	public void Reset(bool bad = false)
	{
		_seq.Clear();
		_drawing = false;
		_locked = false;
		_bad = bad;
		InvalidateVisual();
	}

	public void ShowReadonly(bool on)
	{
		_locked = on;
	}

	private Point Center(int i)
	{
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		return new Point(Cell * (double)(i % 3) + Cell / 2.0, Cell * (double)(i / 3) + Cell / 2.0);
	}

	private int NodeAt(Point p)
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		double num = Cell * 0.3;
		for (int i = 0; i < 9; i++)
		{
			Vector val = Center(i) - p;
			if (val.Length <= num)
			{
				return i;
			}
		}
		return -1;
	}

	protected override void OnMouseDown(MouseButtonEventArgs e)
	{
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		if (!_locked)
		{
			_seq.Clear();
			_bad = false;
			_drawing = true;
			CaptureMouse();
			_cursor = e.GetPosition(this);
			AddIfNode(_cursor);
			InvalidateVisual();
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		if (_drawing)
		{
			_cursor = e.GetPosition(this);
			AddIfNode(_cursor);
			InvalidateVisual();
		}
	}

	protected override void OnMouseUp(MouseButtonEventArgs e)
	{
		if (_drawing)
		{
			_drawing = false;
			ReleaseMouseCapture();
			InvalidateVisual();
			Completed?.Invoke();
		}
	}

	private void AddIfNode(Point p)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		int num = NodeAt(p);
		if (num >= 0)
		{
			AppendNode(_seq, num);
		}
	}

	internal static void AppendNode(List<int> seq, int n)
	{
		if (seq.Contains(n))
		{
			return;
		}
		if (seq.Count > 0)
		{
			int num = seq[seq.Count - 1];
			int num2 = num / 3 + n / 3;
			int num3 = num % 3 + n % 3;
			if (num2 % 2 == 0 && num3 % 2 == 0)
			{
				int num4 = num2 / 2 * 3 + num3 / 2;
				if (num4 != num && num4 != n && !seq.Contains(num4))
				{
					seq.Add(num4);
				}
			}
		}
		seq.Add(n);
	}

	internal static string Expand(params int[] taps)
	{
		List<int> list = new List<int>();
		foreach (int n in taps)
		{
			AppendNode(list, n);
		}
		return string.Join("-", list);
	}

	protected override void OnRender(DrawingContext dc)
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0117: Unknown result type (might be due to invalid IL or missing references)
		//IL_0145: Unknown result type (might be due to invalid IL or missing references)
		//IL_0161: Unknown result type (might be due to invalid IL or missing references)
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(0.0, 0.0, ActualWidth, ActualHeight));
		Pen pen = (_bad ? BadLink : Link);
		Brush brush = (_bad ? BadCore : DotCore);
		for (int i = 1; i < _seq.Count; i++)
		{
			dc.DrawLine(pen, Center(_seq[i - 1]), Center(_seq[i]));
		}
		if (_drawing && _seq.Count > 0)
		{
			List<int> seq = _seq;
			dc.DrawLine(pen, Center(seq[seq.Count - 1]), _cursor);
		}
		for (int j = 0; j < 9; j++)
		{
			Point center = Center(j);
			bool flag = _seq.Contains(j);
			DrawingContext drawingContext = dc;
			Brush brush2;
			if (flag)
			{
				brush2 = (_bad ? BadCore : DotHit);
			}
			else
			{
				brush2 = Dot;
			}
			drawingContext.DrawEllipse(brush2, null, center, 6.0, 6.0);
			if (flag)
			{
				dc.DrawEllipse(null, new Pen(brush, 2.0), center, 13.0, 13.0);
				dc.DrawEllipse(brush, null, center, 4.0, 4.0);
			}
		}
	}
}
