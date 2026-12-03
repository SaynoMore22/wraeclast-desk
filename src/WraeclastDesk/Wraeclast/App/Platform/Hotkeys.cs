using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Wraeclast.App.Native;

namespace Wraeclast.App.Platform;

internal sealed class Hotkeys : NativeWindow, IDisposable
{
	private readonly Dictionary<int, Action> _actions = new Dictionary<int, Action>();

	private int _next = 1;

	public Hotkeys()
	{
		CreateHandle(new CreateParams
		{
			Parent = new IntPtr(-3)
		});
	}

	public bool Register(HotkeyChord chord, Action action)
	{
		int num = _next++;
		if (!Win32.RegisterHotKey(base.Handle, num, chord.Modifiers | 0x4000, (uint)chord.Key))
		{
			return false;
		}
		_actions[num] = action;
		return true;
	}

	public void Clear()
	{
		foreach (int key in _actions.Keys)
		{
			Win32.UnregisterHotKey(base.Handle, key);
		}
		_actions.Clear();
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 786 && _actions.TryGetValue((int)m.WParam, out Action value))
		{
			value();
		}
		else
		{
			base.WndProc(ref m);
		}
	}

	public void Dispose()
	{
		Clear();
		DestroyHandle();
	}
}
