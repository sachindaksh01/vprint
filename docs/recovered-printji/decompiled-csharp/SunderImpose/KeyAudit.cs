using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace SunderImpose;

internal static class KeyAudit
{
	private sealed record Stop(UIElement El, Rect Doc, Rect Win, string What);

	private static readonly PropertyInfo? StoreProp = typeof(UIElement).GetProperty("EventHandlersStore", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly HashSet<string> Modeless = new HashSet<string>(StringComparer.Ordinal) { "MainWindow", "ChatWindow", "ChatPopup", "GuideWindow", "HelpWindow", "IntroWindow", "BackupViewerWindow", "Box3DWindow", "PrintDeskWindow" };

	private static readonly HashSet<string> EscIsNotClose = new HashSet<string>(StringComparer.Ordinal) { "MainWindow", "ChatWindow", "ChatPopup", "IntroWindow", "GuideWindow" };

	private static string WalkEnd = "";

	public static int Run(string dir, IEnumerable<WindowAudit.Case> cases, string? filter)
	{
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f0: Expected Obj, but got Unknown
		Directory.CreateDirectory(dir);
		string log = Path.Combine(dir, "keys.txt");
		string text = WindowAudit.DesktopName();
		if (!text.StartsWith("SunderAudit", StringComparison.Ordinal))
		{
			File.WriteAllText(log, "REFUSED: --audit-keys shows real windows and only runs on a private desktop (this is \"" + text + "\").");
			return 99;
		}
		StringBuilder sb = new StringBuilder();
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(33, 1, stringBuilder);
		handler.AppendLiteral("PrintJi keyboard + click check — ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm");
		stringBuilder2.AppendLine(ref handler);
		sb.AppendLine();
		int num = 0;
		int num2 = 0;
		SortedDictionary<string, int> sortedDictionary = new SortedDictionary<string, int>();
		HashSet<string> seen = new HashSet<string>();
		string current = "";
		bool finished = false;
		Application current2 = Application.Current;
		if (current2 != null)
		{
			current2.ShutdownMode = ShutdownMode.OnExplicitShutdown;
			current2.DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs e) =>
			{
				StringBuilder stringBuilder4 = sb;
				StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(43, 3, stringBuilder4);
				handler2.AppendLiteral("      ! unhandled error while checking ");
				handler2.AppendFormatted(current);
				handler2.AppendLiteral(": ");
				handler2.AppendFormatted(e.Exception.GetType().Name);
				handler2.AppendLiteral(": ");
				handler2.AppendFormatted(e.Exception.Message.Split('\n')[0]);
				stringBuilder4.AppendLine(ref handler2);
				foreach (string item3 in (from l in (e.Exception.StackTrace ?? "").Split('\n')
					where l.Contains("SunderImpose")
					select l).Take(3))
				{
					sb.AppendLine("          " + item3.Trim());
				}
				e.Handled = true;
			};
			current2.Exit += (object _, ExitEventArgs _) =>
			{
				if (finished)
				{
					return;
				}
				StringBuilder stringBuilder4 = sb;
				StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(67, 2, stringBuilder4);
				handler2.AppendLiteral("\nTHE APP ENDED ITSELF while checking \"");
				handler2.AppendFormatted(current);
				handler2.AppendLiteral("\" — the check is incomplete.\n");
				handler2.AppendFormatted(Environment.StackTrace);
				stringBuilder4.AppendLine(ref handler2);
				try
				{
					File.WriteAllText(log, sb.ToString());
				}
				catch
				{
				}
			};
		}
		AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) =>
		{
			if (finished)
			{
				return;
			}
			try
			{
				File.AppendAllText(log, "\nPROCESS EXIT while checking \"" + current + "\".\n");
			}
			catch
			{
			}
		};
		foreach (WindowAudit.Case @case in cases)
		{
			if (filter != null && !@case.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (@case.Name.StartsWith("ctx-", StringComparison.Ordinal) || @case.Name == "run-preset")
			{
				sb.AppendLine("skip  " + @case.Name + "  (a job card: showing it would run the job)");
				continue;
			}
			if (@case.Name.StartsWith("global-settings", StringComparison.Ordinal) || @case.Name.StartsWith("marks-panel", StringComparison.Ordinal))
			{
				sb.AppendLine("skip  " + @case.Name + "  (a popover of the main window, not a window)");
				continue;
			}
			num2++;
			current = @case.Name;
			List<(string Kind, string Text)> found = new List<(string, string)>();
			List<string> notes = new List<string>();
			Window window = null;
			try
			{
				window = @case.Make();
				window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
				window.ShowActivated = true;
				if (Modeless.Contains(((object)window).GetType().Name) || @case.Prepare != null)
				{
					window.Show();
					try
					{
						window.Activate();
					}
					catch
					{
					}
					WindowAudit.Pump(500);
					if (@case.Prepare != null)
					{
						@case.Prepare(window, () =>
						{
							WindowAudit.Pump(60);
						});
						WindowAudit.Pump(400);
					}
					AuditOne(window, found, notes);
				}
				else
				{
					Window dlg = window;
					dlg.ContentRendered += (object? _, EventArgs _) =>
					{
						((DispatcherObject)dlg).Dispatcher.BeginInvoke((DispatcherPriority)4, (Delegate)(Action)(() =>
						{
							try
							{
								try
								{
									dlg.Activate();
								}
								catch
								{
								}
								WindowAudit.Pump(450);
								AuditOne(dlg, found, notes);
							}
							catch (Exception ex2)
							{
								found.Add(("crash", "the check could not run: " + ex2.GetType().Name + ": " + ex2.Message.Split('\n')[0]));
							}
							finally
							{
								try
								{
									if (dlg.IsVisible)
									{
										dlg.Close();
									}
								}
								catch
								{
								}
							}
						}));
					};
					dlg.ShowDialog();
				}
			}
			catch (Exception ex)
			{
				string text2 = (from l in (ex.StackTrace ?? "").Split('\n')
					select l.Trim()).FirstOrDefault((string l) => l.Length > 0) ?? "";
				found.Add(("crash", "the check could not run: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0] + ((text2.Length > 0) ? (" — " + text2) : "")));
			}
			finally
			{
				try
				{
					window?.Close();
				}
				catch
				{
				}
				WindowAudit.Pump(80);
			}
			string cls = ((object)window)?.GetType().Name ?? "?";
			List<(string, string)> list = found.Where(((string Kind, string Text) f) => seen.Add(cls + "|" + f.Kind + "|" + f.Text)).ToList();
			sb.AppendLine(((list.Count == 0) ? "ok    " : "FAIL  ") + @case.Name + "  (" + cls + ")" + ((found.Count > list.Count) ? $"   [{found.Count - list.Count} already listed above]" : ""));
			foreach (var item4 in list)
			{
				string item = item4.Item1;
				string item2 = item4.Item2;
				num++;
				sortedDictionary[item] = sortedDictionary.GetValueOrDefault(item) + 1;
				stringBuilder = sb;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(11, 2, stringBuilder);
				handler.AppendLiteral("      ✗ [");
				handler.AppendFormatted(item);
				handler.AppendLiteral("] ");
				handler.AppendFormatted(item2);
				stringBuilder3.AppendLine(ref handler);
			}
			foreach (string item5 in notes)
			{
				sb.AppendLine("        " + item5);
			}
			File.WriteAllText(log, sb.ToString());
		}
		sb.AppendLine();
		sb.AppendLine($"{num2} window(s), {num} problem(s): " + string.Join(", ", sortedDictionary.Select((KeyValuePair<string, int> k) => $"{k.Key} {k.Value}")));
		sb.AppendLine((num == 0) ? "KEYS CLEAN" : "KEYS FAILED");
		finished = true;
		File.WriteAllText(log, sb.ToString());
		return num;
	}

	private static void AuditOne(Window win, List<(string Kind, string Text)> found, List<string> notes)
	{
		//IL_024b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0250: Unknown result type (might be due to invalid IL or missing references)
		//IL_0260: Unknown result type (might be due to invalid IL or missing references)
		//IL_0265: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_04bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0303: Unknown result type (might be due to invalid IL or missing references)
		//IL_04d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_04dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0313: Unknown result type (might be due to invalid IL or missing references)
		//IL_0318: Unknown result type (might be due to invalid IL or missing references)
		//IL_0323: Unknown result type (might be due to invalid IL or missing references)
		//IL_0328: Unknown result type (might be due to invalid IL or missing references)
		//IL_0344: Unknown result type (might be due to invalid IL or missing references)
		//IL_0349: Unknown result type (might be due to invalid IL or missing references)
		//IL_0354: Unknown result type (might be due to invalid IL or missing references)
		//IL_0359: Unknown result type (might be due to invalid IL or missing references)
		//IL_0373: Unknown result type (might be due to invalid IL or missing references)
		//IL_0378: Unknown result type (might be due to invalid IL or missing references)
		//IL_0383: Unknown result type (might be due to invalid IL or missing references)
		//IL_0388: Unknown result type (might be due to invalid IL or missing references)
		//IL_0398: Unknown result type (might be due to invalid IL or missing references)
		//IL_039d: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_03cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_03dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_042a: Unknown result type (might be due to invalid IL or missing references)
		//IL_042f: Unknown result type (might be due to invalid IL or missing references)
		//IL_043a: Unknown result type (might be due to invalid IL or missing references)
		//IL_043f: Unknown result type (might be due to invalid IL or missing references)
		bool flag = win is MainWindow;
		List<Stop> list = Interactive(win).ToList();
		IInputElement focusedElement = Keyboard.FocusedElement;
		DependencyObject val = (DependencyObject)((focusedElement is DependencyObject) ? focusedElement : null);
		bool flag2 = val != null && (object)val != win && IsInside(val, (DependencyObject)(object)win);
		Stop stop = list.FirstOrDefault((Stop s) =>
		{
			UIElement el2 = s.El;
			if (el2 is TextBoxBase textBoxBase2)
			{
				if (!textBoxBase2.IsReadOnly)
				{
					goto IL_0023;
				}
			}
			else if (el2 is PasswordBox)
			{
				goto IL_0023;
			}
			bool flag8 = false;
			goto IL_0029;
			IL_0023:
			flag8 = true;
			goto IL_0029;
			IL_0029:
			if (flag8)
			{
				return OnScreen(s, win);
			}
			return false;
		});
		notes.Add("opens with the focus on: " + (flag2 ? Describe(val) : "nothing"));
		bool flag3 = win is ChatPopup;
		if (!flag && !flag3 && !flag2 && (object)stop != null)
		{
			found.Add(("start", "opens with nothing focused — typing goes nowhere until " + stop.What + " is clicked"));
		}
		foreach (Stop item in list)
		{
			if (item.El is Button b && !Wired(b))
			{
				found.Add(("dead", "a button nothing listens to: " + item.What));
			}
			if (OnScreen(item, win))
			{
				string text = Covered(item, win);
				if (text != null)
				{
					found.Add(("covered", item.What + " lies under " + text + " — a click there goes to the thing on top"));
				}
			}
		}
		List<Stop> list2 = TabWalk(win, list);
		notes.Add($"Tab stops ({list2.Count}): " + string.Join("  →  ", list2.Select((Stop s) => s.What)));
		if (WalkEnd.Length > 0)
		{
			notes.Add("(" + WalkEnd + ")");
		}
		Rect val2;
		for (int num = 1; num < list2.Count; num++)
		{
			Stop stop2 = list2[num - 1];
			Stop stop3 = list2[num];
			val2 = stop2.Doc;
			if (val2.IsEmpty)
			{
				continue;
			}
			val2 = stop3.Doc;
			if (val2.IsEmpty)
			{
				continue;
			}
			ScrollViewer scrollViewer = OuterScrollerNotHolding(stop2.El, stop3.El);
			if (scrollViewer != null)
			{
				stop2 = MakeStop(scrollViewer, win) with
				{
					What = stop2.What
				};
			}
			ScrollViewer scrollViewer2 = OuterScrollerNotHolding(stop3.El, stop2.El);
			if (scrollViewer2 != null)
			{
				stop3 = MakeStop(scrollViewer2, win) with
				{
					What = stop3.What
				};
			}
			val2 = stop2.Doc;
			if (val2.IsEmpty)
			{
				continue;
			}
			val2 = stop3.Doc;
			if (val2.IsEmpty)
			{
				continue;
			}
			val2 = stop3.Doc;
			double left = val2.Left;
			val2 = stop2.Doc;
			bool flag4 = left >= val2.Right - 4.0;
			val2 = stop3.Doc;
			double bottom = val2.Bottom;
			val2 = stop2.Doc;
			bool flag5 = bottom <= val2.Top + 2.0;
			val2 = stop2.Doc;
			double bottom2 = val2.Bottom;
			val2 = stop3.Doc;
			double num2 = Math.Min(bottom2, val2.Bottom);
			val2 = stop2.Doc;
			double top = val2.Top;
			val2 = stop3.Doc;
			double num3 = num2 - Math.Max(top, val2.Top);
			val2 = stop2.Doc;
			double height = val2.Height;
			val2 = stop3.Doc;
			bool flag6 = num3 > 0.5 * Math.Min(height, val2.Height);
			if (flag5 && !flag4)
			{
				found.Add(("order", "Tab goes UP: from " + stop2.What + " to " + stop3.What));
			}
			else if (flag6)
			{
				val2 = stop3.Doc;
				double right = val2.Right;
				val2 = stop2.Doc;
				if (right <= val2.Left + 2.0)
				{
					found.Add(("order", "Tab goes BACK along the row: from " + stop2.What + " to " + stop3.What));
				}
			}
		}
		foreach (Stop item2 in list2)
		{
			val2 = item2.Win;
			if (!val2.IsEmpty)
			{
				val2 = item2.Win;
				if (!(val2.Width < 1.0))
				{
					val2 = item2.Win;
					if (!(val2.Height < 1.0))
					{
						continue;
					}
				}
			}
			found.Add(("order", "Tab stops on something that cannot be seen: " + item2.What));
		}
		HashSet<UIElement> reached = new HashSet<UIElement>(list2.Select((Stop s) => s.El));
		HashSet<object> hashSet = new HashSet<object>(list2.Select((Stop s) => s.El).OfType<RadioButton>().Select(RadioKey));
		foreach (Stop item3 in list)
		{
			if (Reached(item3.El) || (val != null && ((object)val == item3.El || IsInside(val, (DependencyObject)(object)item3.El))) || (item3.El is RadioButton rb && hashSet.Contains(RadioKey(rb))))
			{
				continue;
			}
			UIElement el = item3.El;
			if (el is TextBoxBase textBoxBase)
			{
				if (!textBoxBase.IsReadOnly)
				{
					goto IL_067d;
				}
			}
			else if (el is PasswordBox || el is ComboBox || el is Slider || el is CheckBox || el is RadioButton || el is NumericBox || el is Selector)
			{
				goto IL_067d;
			}
			bool flag7 = false;
			goto IL_0685;
			IL_067d:
			flag7 = true;
			goto IL_0685;
			IL_0685:
			if (flag7 && !flag3)
			{
				found.Add(("reach", "cannot be reached with Tab: " + item3.What));
			}
			else if (item3.El is ButtonBase)
			{
				notes.Add("(button outside the Tab order: " + item3.What + ")");
			}
		}
		if (EscIsNotClose.Contains(((object)win).GetType().Name))
		{
			return;
		}
		Button button = list.Select((Stop s) => s.El).OfType<Button>().FirstOrDefault((Button button2) => button2.IsDefault && button2.IsEnabled);
		notes.Add("default button (Enter): " + ((button == null) ? "none" : Describe((DependencyObject)(object)button)));
		bool closed = false;
		win.Closed += (object? _, EventArgs _) =>
		{
			closed = true;
		};
		try
		{
			Keyboard.ClearFocus();
			win.Focus();
			PresentationSource presentationSource = PresentationSource.FromVisual(win);
			if (presentationSource != null)
			{
				InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, presentationSource, Environment.TickCount, (Key)13)
				{
					RoutedEvent = Keyboard.PreviewKeyDownEvent
				});
				WindowAudit.Pump(250);
			}
		}
		catch (Exception ex)
		{
			notes.Add("(Esc could not be pressed: " + ex.Message + ")");
		}
		if (!closed && win.IsVisible)
		{
			found.Add(("esc", "Esc does not close this window"));
		}
		bool Reached(UIElement uIElement)
		{
			if (!reached.Contains(uIElement))
			{
				return reached.Any((UIElement r) => IsInside((DependencyObject)(object)r, (DependencyObject)(object)uIElement) || IsInside((DependencyObject)(object)uIElement, (DependencyObject)(object)r));
			}
			return true;
		}
	}

	private static ScrollViewer? OuterScrollerNotHolding(UIElement el, UIElement other)
	{
		return (from sv in Ancestors((DependencyObject)(object)el).OfType<ScrollViewer>()
			where !IsTemplateScroller(sv) && !IsInside((DependencyObject)(object)other, (DependencyObject)(object)sv)
			select sv).LastOrDefault();
	}

	private static bool IsTemplateScroller(ScrollViewer sv)
	{
		DependencyObject templatedParent = sv.TemplatedParent;
		if (templatedParent is TextBoxBase || templatedParent is PasswordBox || templatedParent is ComboBox)
		{
			return true;
		}
		return false;
	}

	private static bool InMenu(DependencyObject d)
	{
		if ((!(d is MenuItem) && !(d is Menu)) || 1 == 0)
		{
			return Ancestors(d).Any((DependencyObject a) => (a is Menu || a is MenuItem || a is ContextMenu) ? true : false);
		}
		return true;
	}

	private static List<Stop> TabWalk(Window win, List<Stop> controls)
	{
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Expected Obj, but got Unknown
		//IL_0108: Unknown result type (might be due to invalid IL or missing references)
		//IL_0112: Expected Obj, but got Unknown
		//IL_0132: Unknown result type (might be due to invalid IL or missing references)
		//IL_013c: Expected Obj, but got Unknown
		WalkEnd = "";
		List<Stop> list = new List<Stop>();
		if (!(win.Content is UIElement uIElement))
		{
			return list;
		}
		Keyboard.ClearFocus();
		uIElement.MoveFocus(new TraversalRequest((FocusNavigationDirection)2));
		UIElement uIElement2 = Keyboard.FocusedElement as UIElement;
		if (uIElement2 == null || uIElement2 is Window || InMenu((DependencyObject)(object)uIElement2) || !IsInside((DependencyObject)(object)uIElement2, (DependencyObject)(object)win))
		{
			uIElement2 = null;
			foreach (Stop control in controls)
			{
				if (!InMenu((DependencyObject)(object)control.El) && control.El.Focusable && control.El.Focus() && Keyboard.FocusedElement is UIElement uIElement3 && IsInside((DependencyObject)(object)uIElement3, (DependencyObject)(object)win) && !(uIElement3 is Window))
				{
					uIElement2 = uIElement3;
					break;
				}
			}
		}
		if (uIElement2 == null)
		{
			return list;
		}
		UIElement uIElement4 = uIElement2;
		for (int i = 0; i < 500; i++)
		{
			win.UpdateLayout();
			list.Add(MakeStop(uIElement4, win));
			bool flag = uIElement4.MoveFocus(new TraversalRequest((FocusNavigationDirection)0));
			UIElement next = Keyboard.FocusedElement as UIElement;
			for (int j = 0; (j < 6) & flag; j++)
			{
				if (next == null)
				{
					break;
				}
				if (!(next is Window) && !InMenu((DependencyObject)(object)next))
				{
					break;
				}
				flag = next.MoveFocus(new TraversalRequest((FocusNavigationDirection)0));
				next = Keyboard.FocusedElement as UIElement;
			}
			if (!flag || next == null || next is Window || InMenu((DependencyObject)(object)next) || next == uIElement2 || !IsInside((DependencyObject)(object)next, (DependencyObject)(object)win))
			{
				string walkEnd;
				if (flag)
				{
					walkEnd = ((next == uIElement2) ? "" : ("Tab left the window's content after " + Describe((DependencyObject)(object)uIElement4)));
				}
				else
				{
					walkEnd = "Tab could not move on from " + Describe((DependencyObject)(object)uIElement4);
				}
				WalkEnd = walkEnd;
				break;
			}
			if (list.Any((Stop s) => s.El == next))
			{
				WalkEnd = "after " + Describe((DependencyObject)(object)uIElement4) + " Tab goes back to " + Describe((DependencyObject)(object)next) + " — the stops before it are never visited again";
				break;
			}
			uIElement4 = next;
		}
		return list;
	}

	private static IEnumerable<Stop> Interactive(Window win)
	{
		foreach (DependencyObject item in Descendants((DependencyObject)(object)win))
		{
			if (item is UIElement { IsVisible: not false, IsEnabled: not false } uIElement)
			{
				bool flag = ((uIElement is ButtonBase || uIElement is TextBoxBase || uIElement is PasswordBox || uIElement is ComboBox || uIElement is Slider || uIElement is NumericBox || uIElement is ListBox || uIElement is DataGrid || uIElement is TreeView) ? true : false);
				flag = !flag;
				if (!flag)
				{
					bool flag2 = ((uIElement is RepeatButton || uIElement is Thumb) ? true : false);
					flag = flag2;
				}
				if (!flag && !IsTemplatePartOfControl(uIElement) && (uIElement is NumericBox || !Ancestors((DependencyObject)(object)uIElement).Any((DependencyObject a) => a is NumericBox)) && !(uIElement is ListBoxItem))
				{
					yield return MakeStop(uIElement, win);
				}
			}
		}
	}

	private static bool IsTemplatePartOfControl(UIElement el)
	{
		if (!(el is FrameworkElement { TemplatedParent: Control templatedParent }))
		{
			return false;
		}
		bool flag = ((templatedParent is ComboBox || templatedParent is ScrollBar || templatedParent is TextBoxBase || templatedParent is PasswordBox || templatedParent is Slider || templatedParent is Expander || templatedParent is TabControl || templatedParent is DatePicker || templatedParent is DataGridColumnHeader) ? true : false);
		bool flag2 = flag;
		if (!flag2)
		{
			bool flag3;
			switch (((object)templatedParent).GetType().Name)
			{
			case "TitleBar":
			case "AutoSuggestBox":
			case "DropDownButton":
			case "SplitButton":
			case "CalendarDatePicker":
				flag3 = true;
				break;
			default:
				flag3 = false;
				break;
			}
			flag2 = flag3;
		}
		return flag2;
	}

	private static Stop MakeStop(UIElement el, Window win)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		Rect val = Rect.Empty;
		Rect doc = Rect.Empty;
		try
		{
			if (el is FrameworkElement { ActualWidth: >0.0, ActualHeight: >0.0 } frameworkElement && PresentationSource.FromVisual(el) != null)
			{
				val = el.TransformToAncestor(win).TransformBounds(new Rect(0.0, 0.0, frameworkElement.ActualWidth, frameworkElement.ActualHeight));
				doc = val;
				foreach (ScrollViewer item in Ancestors((DependencyObject)(object)el).OfType<ScrollViewer>())
				{
					doc.Offset(item.HorizontalOffset, item.VerticalOffset);
				}
			}
		}
		catch
		{
		}
		return new Stop(el, doc, val, Describe((DependencyObject)(object)el));
	}

	private static bool OnScreen(Stop s, Window win)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		Rect win2 = s.Win;
		if (win2.IsEmpty)
		{
			return false;
		}
		Rect val = new Rect(0.0, 0.0, win.ActualWidth, win.ActualHeight);
		if (!val.Contains(Centre(s.Win)))
		{
			return false;
		}
		if (!(s.El is FrameworkElement frameworkElement))
		{
			return false;
		}
		foreach (FrameworkElement item in Ancestors((DependencyObject)(object)frameworkElement).OfType<FrameworkElement>())
		{
			if (!(item is ScrollViewer) && !item.ClipToBounds)
			{
				continue;
			}
			try
			{
				Point val2 = frameworkElement.TransformToAncestor(item).Transform(new Point(frameworkElement.ActualWidth / 2.0, frameworkElement.ActualHeight / 2.0));
				if (val2.X < 1.0 || val2.Y < 1.0 || val2.X > item.ActualWidth - 1.0 || val2.Y > item.ActualHeight - 1.0)
				{
					return false;
				}
			}
			catch
			{
				return false;
			}
		}
		return true;
	}

	private static Point Centre(Rect r)
	{
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		return new Point(r.Left + r.Width / 2.0, r.Top + r.Height / 2.0);
	}

	private static string? Covered(Stop s, Window win)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0106: Unknown result type (might be due to invalid IL or missing references)
		//IL_010b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0110: Unknown result type (might be due to invalid IL or missing references)
		//IL_0115: Unknown result type (might be due to invalid IL or missing references)
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0164: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Unknown result type (might be due to invalid IL or missing references)
		//IL_016e: Unknown result type (might be due to invalid IL or missing references)
		IInputElement inputElement = win.InputHitTest(Centre(s.Win));
		DependencyObject val = (DependencyObject)((inputElement is DependencyObject) ? inputElement : null);
		if (val == null)
		{
			return null;
		}
		if ((object)val == s.El || IsInside(val, (DependencyObject)(object)s.El) || IsInside((DependencyObject)(object)s.El, val))
		{
			return null;
		}
		if (val is FrameworkElement frameworkElement && (object)frameworkElement.TemplatedParent == s.El)
		{
			return null;
		}
		List<string> list = new List<string>();
		DependencyObject parent = VisualTreeHelper.GetParent(val);
		while (parent != null && list.Count < 7)
		{
			list.Add(((object)parent).GetType().Name + ((!(parent is FrameworkElement { Name: { Length: >0 } } frameworkElement2)) ? "" : ("#" + frameworkElement2.Name)));
			parent = VisualTreeHelper.GetParent(parent);
		}
		string text = "";
		try
		{
			Point val2 = Centre(s.Win);
			string value = ((val is FrameworkElement frameworkElement3) ? ((object)frameworkElement3.TransformToAncestor(win).TransformBounds(new Rect(frameworkElement3.RenderSize))/*cast due to constrained. prefix*/).ToString() : "");
			string text2;
			if (s.El is FrameworkElement d)
			{
				ScrollViewer scrollViewer = Ancestors((DependencyObject)(object)d).OfType<ScrollViewer>().FirstOrDefault();
				if (scrollViewer != null)
				{
					text2 = ((object)scrollViewer.TransformToAncestor(win).TransformBounds(new Rect(scrollViewer.RenderSize))/*cast due to constrained. prefix*/).ToString();
					goto IL_017d;
				}
			}
			text2 = "-";
			goto IL_017d;
			IL_017d:
			string value2 = text2;
			text = $" [click at {val2.X:0},{val2.Y:0}; on top: {value}; scroller {value2}; window {win.ActualWidth:0}×{win.ActualHeight:0}]";
		}
		catch
		{
		}
		return Describe(val) + ((list.Count > 0) ? (" (in " + string.Join(" › ", list) + ")") : "") + text;
	}

	private static bool Wired(Button b)
	{
		if (b.Command != null || b.IsCancel || b.IsDefault)
		{
			return true;
		}
		if (!b.Focusable || !b.IsHitTestVisible)
		{
			return true;
		}
		bool flag;
		switch (((object)b).GetType().Name)
		{
		case "DropDownButton":
		case "SplitButton":
		case "HyperlinkButton":
		case "TitleBarButton":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return true;
		}
		if (b != null && b.TemplatedParent != null)
		{
			return true;
		}
		RoutedEvent[] array = new RoutedEvent[6]
		{
			ButtonBase.ClickEvent,
			UIElement.PreviewMouseLeftButtonDownEvent,
			UIElement.MouseLeftButtonDownEvent,
			UIElement.PreviewMouseLeftButtonUpEvent,
			UIElement.MouseLeftButtonUpEvent,
			UIElement.PreviewMouseDownEvent
		};
		foreach (RoutedEvent ev in array)
		{
			if (HasHandler(b, ev))
			{
				return true;
			}
		}
		if (b.ContextMenu != null)
		{
			return true;
		}
		return Ancestors((DependencyObject)(object)b).OfType<UIElement>().Any((UIElement a) => HasHandler(a, ButtonBase.ClickEvent));
	}

	private static bool HasHandler(UIElement el, RoutedEvent ev)
	{
		try
		{
			object obj = StoreProp?.GetValue(el);
			if (obj == null)
			{
				return false;
			}
			return obj.GetType().GetMethod("GetRoutedEventHandlers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(obj, new object[1] { ev }) is RoutedEventHandlerInfo[] array && array.Length > 0;
		}
		catch
		{
			return true;
		}
	}

	private static object RadioKey(RadioButton rb)
	{
		if (!string.IsNullOrEmpty(rb.GroupName))
		{
			return rb.GroupName;
		}
		return ((object)VisualTreeHelper.GetParent((DependencyObject)(object)rb)) ?? ((object)rb);
	}

	private static string Describe(DependencyObject d)
	{
		string name = ((object)d).GetType().Name;
		string text = ((d is FrameworkElement { Name: { Length: >0 } } frameworkElement) ? frameworkElement.Name : "");
		string text3;
		if (d is ContentControl contentControl)
		{
			if (contentControl.Content is string text2)
			{
				text3 = text2;
			}
			else
			{
				string text4 = TextIn((DependencyObject)(object)contentControl);
				if (text4 == null || text4.Length <= 0)
				{
					goto IL_009a;
				}
				text3 = text4;
			}
		}
		else
		{
			if (!(d is TextBlock textBlock))
			{
				goto IL_009a;
			}
			text3 = textBlock.Text;
		}
		goto IL_00a1;
		IL_00a1:
		string text5 = text3;
		if (text5.Length == 0 && d is FrameworkElement { ToolTip: string toolTip })
		{
			text5 = toolTip;
		}
		if (text5.Length == 0 && d is FrameworkElement fe)
		{
			string text6 = LabelBefore(fe);
			if (text6 != null && text6.Length > 0)
			{
				text5 = "after “" + text6 + "”";
			}
		}
		text5 = text5.Replace('\n', ' ').Trim();
		if (text5.Length > 36)
		{
			text5 = text5.Substring(0, 35) + "…";
		}
		return name + ((text.Length > 0) ? (" " + text) : "") + ((text5.Length > 0) ? (" “" + text5 + "”") : "");
		IL_009a:
		text3 = "";
		goto IL_00a1;
	}

	private static string TextIn(DependencyObject d)
	{
		return string.Join(" ", (from t in Descendants(d).OfType<TextBlock>()
			where t.IsVisible
			select t.Text into t
			where !string.IsNullOrWhiteSpace(t)
			select t).Take(2));
	}

	private static string LabelBefore(FrameworkElement fe)
	{
		DependencyObject val = (DependencyObject)(object)fe;
		for (int i = 0; i < 3; i++)
		{
			if (!(VisualTreeHelper.GetParent(val) is Panel panel))
			{
				val = VisualTreeHelper.GetParent(val) ?? val;
				continue;
			}
			for (int num = panel.Children.IndexOf((UIElement)(object)val) - 1; num >= 0; num--)
			{
				if (panel.Children[num] is TextBlock { Text: { Length: >0 } } textBlock)
				{
					return textBlock.Text;
				}
			}
			val = (DependencyObject)(object)panel;
		}
		return "";
	}

	private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
	{
		Stack<DependencyObject> stack = new Stack<DependencyObject>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			DependencyObject d = stack.Pop();
			if (d != root)
			{
				yield return d;
			}
			bool flag = ((d is Visual || d is Visual3D) ? true : false);
			for (int num = (flag ? VisualTreeHelper.GetChildrenCount(d) : 0) - 1; num >= 0; num--)
			{
				stack.Push(VisualTreeHelper.GetChild(d, num));
			}
		}
	}

	private static IEnumerable<DependencyObject> Ancestors(DependencyObject d)
	{
		for (DependencyObject p = Parent(d); p != null; p = Parent(p))
		{
			yield return p;
		}
	}

	private static DependencyObject? Parent(DependencyObject d)
	{
		if ((!(d is Visual) && !(d is Visual3D)) || 1 == 0)
		{
			return LogicalTreeHelper.GetParent(d);
		}
		return VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
	}

	private static bool IsInside(DependencyObject d, DependencyObject container)
	{
		for (DependencyObject val = d; val != null; val = Parent(val))
		{
			if (val == container)
			{
				return true;
			}
		}
		return false;
	}
}
