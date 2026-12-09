using System;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SunderImpose;

internal static class FreezeWatch
{
	private sealed class Seen
	{
		public string Act = "";

		public string Call = "";

		public string Msg = "";

		public JobMeter? Job;
	}

	[CompilerGenerated]
	private static class _003C_003EO
	{
		public static ThreadMessageEventHandler _003C0_003E__OnMessage;
	}

	[Serializable]
	[CompilerGenerated]
	private sealed class _003C_003Ec
	{
		public static readonly _003C_003Ec _003C_003E9 = new _003C_003Ec();

		public static DispatcherHookEventHandler _003C_003E9__10_0;

		public static DispatcherHookEventHandler _003C_003E9__10_1;

		internal void _003CStart_003Eb__10_0(object _, DispatcherHookEventArgs e)
		{
			Push(e.Operation);
		}

		internal void _003CStart_003Eb__10_1(object _, DispatcherHookEventArgs e)
		{
			Pop(e.Operation);
		}
	}

	private static Thread? _thread;

	private static int _reported;

	internal const int ThresholdMs = 2000;

	private const int MaxReports = 30;

	internal static volatile bool MainVisible;

	internal static Action<int, string>? TestSink;

	private static readonly DispatcherOperation?[] _ops = new DispatcherOperation[24];

	private static volatile int _depth;

	private static volatile int _msg;

	private static nint _uiThreadHandle;

	private static readonly FieldInfo? MethodField = typeof(DispatcherOperation).GetField("_method", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo? ArgsField = typeof(DispatcherOperation).GetField("_args", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo? TickField = typeof(DispatcherTimer).GetField("Tick", BindingFlags.Instance | BindingFlags.NonPublic);

	internal static bool CanName
	{
		get
		{
			if ((object)MethodField != null && (object)ArgsField != null)
			{
				return (object)TickField != null;
			}
			return false;
		}
	}

	public static void Start(Dispatcher ui)
	{
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Expected Obj, but got Unknown
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Expected Obj, but got Unknown
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Expected Obj, but got Unknown
		if (_thread != null)
		{
			return;
		}
		try
		{
			_uiThreadHandle = OpenThread(2048u, inherit: false, GetCurrentThreadId());
		}
		catch
		{
		}
		try
		{
			DispatcherHooks hooks = ui.Hooks;
			DispatcherHookEventHandler val = _003C_003Ec._003C_003E9__10_0;
			if (val == null)
			{
				DispatcherHookEventHandler val2 = (object _, DispatcherHookEventArgs e) =>
				{
					Push(e.Operation);
				};
				_003C_003Ec._003C_003E9__10_0 = val2;
				val = val2;
			}
			hooks.OperationStarted += val;
			DispatcherHookEventHandler val3 = _003C_003Ec._003C_003E9__10_1;
			if (val3 == null)
			{
				DispatcherHookEventHandler val4 = (object _, DispatcherHookEventArgs e) =>
				{
					Pop(e.Operation);
				};
				_003C_003Ec._003C_003E9__10_1 = val4;
				val3 = val4;
			}
			hooks.OperationCompleted += val3;
		}
		catch
		{
		}
		try
		{
			ThreadMessageEventHandler val5 = _003C_003EO._003C0_003E__OnMessage;
			if (val5 == null)
			{
				ThreadMessageEventHandler val6 = OnMessage;
				_003C_003EO._003C0_003E__OnMessage = val6;
				val5 = val6;
			}
			ComponentDispatcher.ThreadFilterMessage += val5;
		}
		catch
		{
		}
		_thread = new Thread(() =>
		{
			Loop(ui);
		})
		{
			IsBackground = true,
			Name = "FreezeWatch",
			Priority = ThreadPriority.BelowNormal
		};
		_thread.Start();
	}

	private static void OnMessage(ref MSG msg, ref bool handled)
	{
		_msg = msg.message;
	}

	private static void Push(DispatcherOperation op)
	{
		int depth = _depth;
		if (depth < _ops.Length)
		{
			_ops[depth] = op;
		}
		_depth = depth + 1;
	}

	private static void Pop(DispatcherOperation op)
	{
		int depth = _depth;
		for (int num = Math.Min(depth, _ops.Length) - 1; num >= 0; num--)
		{
			if (_ops[num] == op)
			{
				for (int i = num; i < Math.Min(depth, _ops.Length); i++)
				{
					_ops[i] = null;
				}
				_depth = num;
				return;
			}
		}
		if (depth > 0 && depth > _ops.Length)
		{
			_depth = depth - 1;
		}
	}

	private static DispatcherOperation? CurrentOp()
	{
		int num = Math.Min(_depth, _ops.Length);
		if (num <= 0)
		{
			return null;
		}
		return _ops[num - 1];
	}

	private static void Loop(Dispatcher ui)
	{
		while (!ui.HasShutdownStarted)
		{
			try
			{
				ProbeOnce(ui);
			}
			catch
			{
			}
			Thread.Sleep(500);
		}
	}

	private static void ProbeOnce(Dispatcher ui)
	{
		ManualResetEventSlim answered = new ManualResetEventSlim();
		long unbiasedMs = UiClock.UnbiasedMs;
		long timestamp = Stopwatch.GetTimestamp();
		long num = UiCpuMs();
		long num2 = GcPauseMs();
		int num3 = GC.CollectionCount(2);
		ui.BeginInvoke((DispatcherPriority)10, (Delegate)(Action)(() =>
		{
			answered.Set();
		}));
		Seen seen = null;
		while (!answered.Wait(250))
		{
			long num4 = UiClock.UnbiasedMs - unbiasedMs;
			if (seen == null && num4 >= 2000)
			{
				seen = new Seen
				{
					Act = UiActivity.Now,
					Job = JobMeter.Current,
					Msg = MsgText(_msg)
				};
				if (seen.Act.Length == 0 && UiActivity.Last.Length > 0)
				{
					seen.Act = "after " + UiActivity.Last;
				}
				try
				{
					DispatcherOperation val = CurrentOp();
					if (val != null)
					{
						seen.Call = OpName(val);
					}
				}
				catch
				{
				}
			}
			if (num4 > 300000)
			{
				break;
			}
			if (ui.HasShutdownStarted)
			{
				return;
			}
		}
		if (seen == null)
		{
			return;
		}
		long num5 = UiClock.UnbiasedMs - unbiasedMs;
		long num6 = (long)((double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / (double)Stopwatch.Frequency);
		int num7 = (int)Math.Min(2147483647L, num5);
		if (num7 >= 2000)
		{
			int num8 = (int)Math.Clamp(num6 - num5, 0L, 2147483647L);
			int num9 = (int)Math.Max(0L, UiCpuMs() - num);
			int num10 = (int)Math.Max(0L, GcPauseMs() - num2);
			int num11 = GC.CollectionCount(2) - num3;
			seen.Job?.AddFreeze(num7);
			if (Interlocked.Increment(ref _reported) <= 30)
			{
				string text = Why(num7, seen.Act, seen.Call, seen.Msg, num9, num10, num11, num8, MainVisible);
				TestSink?.Invoke(num7, text);
				JobMeter job = seen.Job;
				Telemetry.Data("freeze", job?.Module ?? "", new
				{
					ms = num7,
					op = (job?.Op ?? ""),
					pages = (job?.Pages ?? 0),
					free_mb = Machine.FreeRamMb,
					act = PrivacyGuard.Clean(seen.Act, 60),
					call = PrivacyGuard.Clean(seen.Call, 90),
					msg = seen.Msg,
					cpu_ms = num9,
					gc_ms = num10,
					gc2 = num11,
					slept_ms = num8,
					vis = MainVisible,
					why = text
				});
				Telemetry.Log("freeze_why", job?.Module ?? "", text);
			}
		}
	}

	internal static string Why(int ms, string act, string call, string msg, int cpuMs, int gcMs, int gen2, int sleptMs, bool vis)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(((double)ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)).Append(" s");
		stringBuilder.Append(" · act ").Append((act.Length > 0) ? act : "-");
		if (call.Length > 0)
		{
			stringBuilder.Append(" · call ").Append(call);
		}
		if (msg.Length > 0)
		{
			stringBuilder.Append(" · msg ").Append(msg);
		}
		int value = ((ms > 0) ? ((int)Math.Round(Math.Min(100.0, (double)cpuMs * 100.0 / (double)ms))) : 0);
		stringBuilder.Append(" · cpu ").Append(value).Append('%');
		if (gcMs > 0 || gen2 > 0)
		{
			stringBuilder.Append(" · gc ").Append(gcMs).Append(" ms/")
				.Append(gen2);
		}
		if (sleptMs >= 1000)
		{
			stringBuilder.Append(" · slept ").Append(sleptMs / 1000).Append(" s");
		}
		stringBuilder.Append(vis ? " · shown" : " · hidden");
		return PrivacyGuard.Clean(stringBuilder.ToString(), 190);
	}

	internal static string MsgText(int m)
	{
		if (m != 0)
		{
			return "0x" + m.ToString("x4");
		}
		return "";
	}

	internal static string OpName(DispatcherOperation op)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		string text;
		try
		{
			text = ((object)op.Priority/*cast due to constrained. prefix*/).ToString();
		}
		catch
		{
			text = "?";
		}
		Delegate obj2 = MethodField?.GetValue(op) as Delegate;
		object args = ArgsField?.GetValue(op);
		return (((object)obj2 == null) ? "?" : Describe(obj2, args)) + "/" + text;
	}

	internal static string Describe(Delegate d, object? args = null)
	{
		if (args is Delegate obj && IsFramework(d.Method.DeclaringType))
		{
			d = obj;
		}
		object? obj2 = ((args is DispatcherTimer) ? args : null);
		if (obj2 == null)
		{
			object? target = d.Target;
			obj2 = ((target is DispatcherTimer) ? target : null);
		}
		DispatcherTimer val = (DispatcherTimer)obj2;
		if (val != null && TickField?.GetValue(val) is EventHandler eventHandler)
		{
			Delegate[] invocationList = eventHandler.GetInvocationList();
			return "DispatcherTimer > " + Describe(invocationList[0]);
		}
		object target2 = d.Target;
		if (target2 != null)
		{
			Type type = target2.GetType();
			while ((object)type != null)
			{
				if (type.IsGenericType)
				{
					Type[] genericArguments = type.GetGenericArguments();
					foreach (Type type2 in genericArguments)
					{
						if (typeof(IAsyncStateMachine).IsAssignableFrom(type2))
						{
							return Short(Owner(type2)) + "." + Inner(type2.Name) + "~async";
						}
					}
				}
				type = type.BaseType;
			}
			if (target2 is IAsyncStateMachine asyncStateMachine)
			{
				return Short(Owner(asyncStateMachine.GetType())) + "." + Inner(asyncStateMachine.GetType().Name) + "~async";
			}
		}
		MethodInfo method = d.Method;
		string text = (method.Name.StartsWith('<') ? Inner(method.Name) : method.Name);
		if (text == ".ctor")
		{
			text = "ctor";
		}
		string text2 = Short(Owner(method.DeclaringType)) + "." + text;
		if (text2.Length <= 80)
		{
			return text2;
		}
		return text2.Substring(0, 80);
	}

	private static bool IsFramework(Type? t)
	{
		string text = t?.Namespace ?? "";
		if (!text.StartsWith("System", StringComparison.Ordinal))
		{
			return text.StartsWith("MS.", StringComparison.Ordinal);
		}
		return true;
	}

	private static Type? Owner(Type? t)
	{
		while ((object)t != null && t.Name.StartsWith('<') && (object)t.DeclaringType != null)
		{
			t = t.DeclaringType;
		}
		return t;
	}

	private static string Short(Type? t)
	{
		if ((object)t == null)
		{
			return "?";
		}
		string name = t.Name;
		int num = name.IndexOf('`');
		if (num <= 0)
		{
			return name;
		}
		return name.Substring(0, num);
	}

	private static string Inner(string n)
	{
		int num = n.IndexOf('<');
		int num2 = n.IndexOf('>');
		string text;
		if (num < 0 || num2 <= num + 1)
		{
			text = n.Trim(new char[2] { '<', '>' });
		}
		else
		{
			int num3 = num + 1;
			text = n.Substring(num3, num2 - num3);
		}
		string text2 = text;
		if (!(text2 == ".ctor"))
		{
			return text2;
		}
		return "ctor";
	}

	private static long GcPauseMs()
	{
		try
		{
			return (long)GC.GetTotalPauseDuration().TotalMilliseconds;
		}
		catch
		{
			return 0L;
		}
	}

	private static long UiCpuMs()
	{
		if (_uiThreadHandle == IntPtr.Zero)
		{
			return 0L;
		}
		try
		{
			long creation;
			long exit;
			long kernel;
			long user;
			return GetThreadTimes(_uiThreadHandle, out creation, out exit, out kernel, out user) ? ((kernel + user) / 10000) : 0;
		}
		catch
		{
			return 0L;
		}
	}

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenThread(uint access, bool inherit, uint threadId);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetThreadTimes(nint thread, out long creation, out long exit, out long kernel, out long user);
}
