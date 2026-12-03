using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Wraeclast.App.Native;
using Wraeclast.Core;

namespace Wraeclast.App.Platform;

internal sealed class GameWatcher : IDisposable
{
	private const string WindowClass = "POEWindowClass";

	private const int ActivePollMs = 250;

	private const int IdlePollMs = 2000;

	private const int RunningPollTicks = 12;

	private static GameWatcher? _current;

	private readonly nint _foregroundHook;

	private readonly nint _switchHook;

	private readonly Timer _timer = new Timer
	{
		Interval = IdlePollMs
	};

	private readonly Dictionary<nint, GameWindow> _known = new Dictionary<nint, GameWindow>();

	private nint _lastForeground;

	private int _tickCount;

	public GameWindow? Focused { get; private set; }

	public GameWindow? Running { get; private set; }

	public event Action? FocusChanged;

	public event Action? RunningChanged;

	public unsafe GameWatcher()
	{
		_current = this;
		_foregroundHook = Win32.SetWinEventHook(Win32.EventSystemForeground, Win32.EventSystemForeground, IntPtr.Zero, &OnEvent, 0u, 0u, 0u);
		_switchHook = Win32.SetWinEventHook(Win32.EventSystemSwitchEnd, Win32.EventSystemMinimizeEnd, IntPtr.Zero, &OnEvent, 0u, 0u, 0u);
		_timer.Tick += delegate
		{
			Poll();
		};
		_timer.Start();
		CheckRunning();
		OnForeground(Win32.GetForegroundWindow());
	}

	[UnmanagedCallersOnly]
	private static void OnEvent(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time)
	{
		try
		{
			nint fg = Win32.GetForegroundWindow();
			_current?.OnForeground((fg != IntPtr.Zero) ? fg : hwnd);
		}
		catch (Exception ex)
		{
			Log.Error("foreground hook", ex);
		}
	}

	private void SyncPollRate()
	{
		int desired = (((object?)Running != null) ? ActivePollMs : IdlePollMs);
		if (_timer.Interval != desired)
		{
			_timer.Interval = desired;
			_tickCount = 0;
		}
	}

	private void Poll()
	{
		nint fg = Win32.GetForegroundWindow();
		if (fg != _lastForeground || ((object?)Focused != null && !Win32.IsWindow(Focused.Handle)))
		{
			OnForeground(fg);
		}
		if ((object?)Running == null)
		{
			CheckRunning();
			return;
		}
		if (++_tickCount >= RunningPollTicks)
		{
			_tickCount = 0;
			CheckRunning();
		}
	}

	private void OnForeground(nint hwnd)
	{
		_lastForeground = hwnd;
		GameWindow? gameWindow = Describe(hwnd);
		if (gameWindow == Focused)
		{
			return;
		}
		Focused = gameWindow;
		if ((object?)gameWindow != null && gameWindow != Running)
		{
			Running = gameWindow;
			SyncPollRate();
			this.RunningChanged?.Invoke();
		}
		this.FocusChanged?.Invoke();
	}

	private void CheckRunning()
	{
		nint num = Win32.FindWindow(WindowClass, null);
		GameWindow? gameWindow = ((num == IntPtr.Zero) ? null : DescribeExact(num));
		if (gameWindow == Running)
		{
			SyncPollRate();
			return;
		}
		Running = gameWindow;
		SyncPollRate();
		if ((object?)Focused != null && !Win32.IsWindow(Focused.Handle))
		{
			Focused = null;
			this.FocusChanged?.Invoke();
		}
		this.RunningChanged?.Invoke();
	}

	private GameWindow? Describe(nint hwnd)
	{
		if (hwnd == IntPtr.Zero)
		{
			return null;
		}
		GameWindow? direct = DescribeExact(hwnd);
		if ((object?)direct != null)
		{
			return direct;
		}
		nint root = Win32.GetAncestor(hwnd, Win32.GaRootOwner);
		if (root != IntPtr.Zero && root != hwnd)
		{
			return DescribeExact(root);
		}
		return null;
	}

	private GameWindow? DescribeExact(nint hwnd)
	{
		if (hwnd == IntPtr.Zero)
		{
			return null;
		}
		if (_known.TryGetValue(hwnd, out GameWindow? value))
		{
			return value;
		}
		if (Win32.ClassName(hwnd) != WindowClass)
		{
			return null;
		}
		Win32.GetWindowThreadProcessId(hwnd, out var processId);
		string? text = Win32.ProcessPath(processId);
		bool flag = Win32.WindowText(hwnd).Contains("Path of Exile 2", StringComparison.OrdinalIgnoreCase) || (text?.Contains("Path of Exile 2", StringComparison.OrdinalIgnoreCase) ?? false);
		GameWindow gameWindow = new GameWindow(hwnd, (!flag) ? Game.Poe1 : Game.Poe2, text);
		nint[] array = _known.Keys.Where((nint h) => !Win32.IsWindow(h)).ToArray();
		foreach (nint key in array)
		{
			_known.Remove(key);
		}
		_known[hwnd] = gameWindow;
		return gameWindow;
	}

	public void Dispose()
	{
		_timer.Dispose();
		if (_foregroundHook != IntPtr.Zero)
		{
			Win32.UnhookWinEvent(_foregroundHook);
		}
		if (_switchHook != IntPtr.Zero)
		{
			Win32.UnhookWinEvent(_switchHook);
		}
		_current = null;
	}
}
