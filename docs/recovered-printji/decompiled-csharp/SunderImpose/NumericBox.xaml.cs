using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace SunderImpose;

public partial class NumericBox : UserControl, IComponentConnector
{
	private bool _fromText;

	public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double?), typeof(NumericBox), (PropertyMetadata)(object)new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValuePropChanged));

	public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register("Minimum", typeof(double), typeof(NumericBox), new PropertyMetadata((object)0.0));

	public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register("Maximum", typeof(double), typeof(NumericBox), new PropertyMetadata((object)1000000.0));

	public static readonly DependencyProperty SmallChangeProperty = DependencyProperty.Register("SmallChange", typeof(double), typeof(NumericBox), new PropertyMetadata((object)1.0));

	public static readonly DependencyProperty IsIntegerProperty = DependencyProperty.Register("IsInteger", typeof(bool), typeof(NumericBox), new PropertyMetadata((object)false));

	public double? Value
	{
		get
		{
			return (double?)((DependencyObject)this).GetValue(ValueProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(ValueProperty, (object)value);
		}
	}

	public double Minimum
	{
		get
		{
			return (double)((DependencyObject)this).GetValue(MinimumProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(MinimumProperty, (object)value);
		}
	}

	public double Maximum
	{
		get
		{
			return (double)((DependencyObject)this).GetValue(MaximumProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(MaximumProperty, (object)value);
		}
	}

	public double SmallChange
	{
		get
		{
			return (double)((DependencyObject)this).GetValue(SmallChangeProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(SmallChangeProperty, (object)value);
		}
	}

	public bool IsInteger
	{
		get
		{
			return (bool)((DependencyObject)this).GetValue(IsIntegerProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(IsIntegerProperty, (object)value);
		}
	}

	public event EventHandler? ValueChanged;

	public NumericBox()
	{
		InitializeComponent();
		IsTabStop = false;
		GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs e) =>
		{
			if (e.NewFocus == this)
			{
				Input.Focus();
			}
		};
		Input.TextChanged += OnTextChanged;
		Input.LostFocus += OnLostFocus;
		Input.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			Root.BorderBrush = new SolidColorBrush(Color.FromRgb(242, 107, 29));
			Ring.Opacity = 1.0;
			Input.SelectAll();
		};
		Input.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			Root.BorderBrush = new SolidColorBrush(Color.FromRgb(201, 201, 208));
			Ring.Opacity = 0.0;
		};
		Input.PreviewMouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if (!Input.IsKeyboardFocusWithin)
			{
				Input.Focus();
				e.Handled = true;
			}
		};
		Input.PreviewTextInput += OnPreviewTextInput;
		Input.PreviewKeyDown += OnKeyDown;
		UpBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Step(1);
		};
		DownBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Step(-1);
		};
		PreviewMouseWheel += OnWheel;
	}

	private static void OnValuePropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		NumericBox numericBox = (NumericBox)(object)d;
		if (!numericBox._fromText)
		{
			numericBox.UpdateText();
		}
		numericBox.ValueChanged?.Invoke(numericBox, EventArgs.Empty);
	}

	private void UpdateText()
	{
		string text = (Value.HasValue ? Format(Value.Value) : "");
		if (Input.Text != text)
		{
			Input.Text = text;
			Input.CaretIndex = Input.Text.Length;
		}
	}

	private string Format(double v)
	{
		if (!IsInteger)
		{
			return Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
		}
		return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
	}

	private double Clamp(double v)
	{
		if (IsInteger)
		{
			v = Math.Round(v);
		}
		return Math.Max(Minimum, Math.Min(Maximum, v));
	}

	private void OnTextChanged(object sender, TextChangedEventArgs e)
	{
		if (double.TryParse(Input.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var result))
		{
			_fromText = true;
			Value = result;
			_fromText = false;
		}
	}

	private void OnLostFocus(object sender, RoutedEventArgs e)
	{
		Value = Clamp(Value ?? Minimum);
		UpdateText();
	}

	private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
	{
		string text = e.Text;
		foreach (char c in text)
		{
			if (!char.IsDigit(c) && (c != '.' || IsInteger || Input.Text.Contains('.')) && (c != '-' || !(Minimum < 0.0) || Input.CaretIndex != 0 || Input.Text.Contains('-')))
			{
				e.Handled = true;
				break;
			}
		}
	}

	private void OnKeyDown(object sender, KeyEventArgs e)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Invalid comparison between Unknown and I4
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Invalid comparison between Unknown and I4
		if ((int)e.Key == 24)
		{
			Step(1);
			e.Handled = true;
		}
		else if ((int)e.Key == 26)
		{
			Step(-1);
			e.Handled = true;
		}
	}

	private void OnWheel(object sender, MouseWheelEventArgs e)
	{
		if (Input.IsKeyboardFocusWithin)
		{
			Step((e.Delta > 0) ? 1 : (-1));
			e.Handled = true;
		}
	}

	private void Step(int dir)
	{
		Value = Clamp((Value ?? Minimum) + (double)dir * SmallChange);
	}

	static NumericBox()
	{
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Expected Obj, but got Unknown
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Expected Obj, but got Unknown
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a1: Expected Obj, but got Unknown
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Expected Obj, but got Unknown
		//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Expected Obj, but got Unknown
	}
}
