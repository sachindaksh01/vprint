using System;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;

namespace SunderImpose;

internal static class WindowFit
{
	internal static Nullable SimulatedWorkArea;

	public const double Margin = 24.0;

	internal static Rect WorkArea
	{
		get
		{
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			//IL_003f: Unknown result type (might be due to invalid IL or missing references)
			Nullable simulatedWorkArea = SimulatedWorkArea;
			if (simulatedWorkArea.HasValue)
			{
				Size valueOrDefault = simulatedWorkArea.GetValueOrDefault();
				return new Rect(0.0, 0.0, valueOrDefault.Width, valueOrDefault.Height);
			}
			return SystemParameters.WorkArea;
		}
	}

	public static void Apply(Window w, double margin = 24.0)
	{
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		Nullable simulatedWorkArea = SimulatedWorkArea;
		if (simulatedWorkArea.HasValue)
		{
			Size valueOrDefault = simulatedWorkArea.GetValueOrDefault();
			Fit(w, margin, valueOrDefault.Width, valueOrDefault.Height);
			return;
		}
		Window w2 = w;
		double margin2 = margin;
		Rect workArea = SystemParameters.WorkArea;
		double width = workArea.Width;
		workArea = SystemParameters.WorkArea;
		Fit(w2, margin2, width, workArea.Height);
		w.SourceInitialized += (object? _, EventArgs _) =>
		{
			var (areaW, areaH) = ScreenArea(w);
			Fit(w, margin, areaW, areaH);
		};
	}

	internal static bool IsUserSized(Window w)
	{
		bool flag = w.SizeToContent == SizeToContent.Manual;
		if (flag)
		{
			ResizeMode resizeMode = w.ResizeMode;
			bool flag2 = (uint)(resizeMode - 2) <= 1u;
			flag = flag2;
		}
		return flag;
	}

	internal static void Fit(Window w, double margin, double areaW, double areaH)
	{
		try
		{
			double num = Math.Max(400.0, areaW - margin);
			double num2 = Math.Max(300.0, areaH - margin);
			if (w.MinWidth > num)
			{
				w.MinWidth = num;
			}
			if (w.MinHeight > num2)
			{
				w.MinHeight = num2;
			}
			if (!double.IsNaN(w.Width) && w.Width > num)
			{
				w.Width = num;
			}
			if (!double.IsNaN(w.Height) && w.Height > num2)
			{
				w.Height = num2;
			}
			if (!IsUserSized(w))
			{
				if (w.MaxWidth > num)
				{
					w.MaxWidth = num;
				}
				if (w.MaxHeight > num2)
				{
					w.MaxHeight = num2;
				}
			}
		}
		catch
		{
		}
	}

	private static (double W, double H) ScreenArea(Window w)
	{
		//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_010d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		Rect workArea;
		try
		{
			nint handle = new WindowInteropHelper(w).Handle;
			Screen screen = ((handle != IntPtr.Zero) ? Screen.FromHandle(handle) : Screen.PrimaryScreen);
			if (screen == null)
			{
				workArea = SystemParameters.WorkArea;
				double width = workArea.Width;
				workArea = SystemParameters.WorkArea;
				return (W: width, H: workArea.Height);
			}
			double num = 1.0;
			double num2 = 1.0;
			PresentationSource presentationSource = PresentationSource.FromVisual(w);
			if (presentationSource?.CompositionTarget != null)
			{
				Matrix transformToDevice = presentationSource.CompositionTarget.TransformToDevice;
				num = transformToDevice.M11;
				transformToDevice = presentationSource.CompositionTarget.TransformToDevice;
				num2 = transformToDevice.M22;
			}
			if (num <= 0.0)
			{
				num = 1.0;
			}
			if (num2 <= 0.0)
			{
				num2 = 1.0;
			}
			return (W: (double)screen.WorkingArea.Width / num, H: (double)screen.WorkingArea.Height / num2);
		}
		catch
		{
			workArea = SystemParameters.WorkArea;
			double width2 = workArea.Width;
			workArea = SystemParameters.WorkArea;
			return (W: width2, H: workArea.Height);
		}
	}
}
