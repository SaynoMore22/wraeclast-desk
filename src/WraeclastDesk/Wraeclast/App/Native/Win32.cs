using System;
using System.Runtime.InteropServices;

namespace Wraeclast.App.Native;

internal static partial class Win32
{
	public const int WmHotkey = 786;

	public const uint EventSystemForeground = 3u;

	public const uint EventSystemSwitchEnd = 21u;

	public const uint EventSystemMinimizeEnd = 23u;

	public const uint GaRootOwner = 3u;

	public const int SwShowNoActivate = 4;

	public const uint ModAlt = 1u;

	public const uint ModControl = 2u;

	public const uint ModShift = 4u;

	public const uint ModWin = 8u;

	public const uint ModNoRepeat = 16384u;

	public const uint InputKeyboard = 1u;

	public const uint KeyUp = 2u;

	public const int WsExToolWindow = 128;

	public const int CsDropShadow = 131072;

	[LibraryImport("user32.dll")]
	public unsafe static partial nint SetWinEventHook(uint eventMin, uint eventMax, nint module, delegate* unmanaged<nint, uint, nint, int, int, uint, uint, void> callback, uint processId, uint threadId, uint flags);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool UnhookWinEvent(nint hook);

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool UnregisterHotKey(nint hwnd, int id);

	[LibraryImport("user32.dll")]
	public static partial nint GetForegroundWindow();

	[LibraryImport("user32.dll")]
	public static partial nint GetAncestor(nint hwnd, uint flags);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetForegroundWindow(nint hwnd);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool ShowWindow(nint hwnd, int cmdShow);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool IsWindow(nint hwnd);

	[LibraryImport("user32.dll")]
	public static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

	[LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
	public unsafe static partial int GetClassName(nint hwnd, char* buffer, int max);

	[LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
	public unsafe static partial int GetWindowText(nint hwnd, char* buffer, int max);

	[LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
	public static partial nint FindWindow(string? className, string? title);

	[LibraryImport("user32.dll")]
	public unsafe static partial uint SendInput(uint count, Input* inputs, int size);

	[LibraryImport("user32.dll")]
	public static partial short GetAsyncKeyState(int vk);

	[LibraryImport("user32.dll")]
	public static partial uint GetDpiForWindow(nint hwnd);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool ReleaseCapture();

	[LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
	public static partial nint SendMessage(nint hwnd, uint message, nint wParam, nint lParam);

	public static void BeginDrag(nint hwnd)
	{
		ReleaseCapture();
		SendMessage(hwnd, 161u, 2, IntPtr.Zero);
	}

	[LibraryImport("user32.dll")]
	public static partial uint GetClipboardSequenceNumber();

	[LibraryImport("kernel32.dll")]
	public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

	[LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public unsafe static partial bool QueryFullProcessImageName(nint process, uint flags, char* buffer, ref int size);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CloseHandle(nint handle);

	[LibraryImport("dwmapi.dll")]
	public unsafe static partial int DwmSetWindowAttribute(nint hwnd, int attribute, int* value, int size);

	public unsafe static string ClassName(nint hwnd)
	{
		char* ptr = stackalloc char[256];
		return new string(ptr, 0, GetClassName(hwnd, ptr, 256));
	}

	public unsafe static string WindowText(nint hwnd)
	{
		char* ptr = stackalloc char[256];
		return new string(ptr, 0, GetWindowText(hwnd, ptr, 256));
	}

	public unsafe static string? ProcessPath(uint processId)
	{
		nint num = OpenProcess(4096u, inherit: false, processId);
		if (num == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			char* ptr = stackalloc char[1024];
			int size = 1024;
			return QueryFullProcessImageName(num, 0u, ptr, ref size) ? new string(ptr, 0, size) : null;
		}
		finally
		{
			CloseHandle(num);
		}
	}

	public unsafe static void StyleWindow(nint hwnd, bool rounded, int? caption = null, int? border = null, int? captionText = null)
	{
		int num = 1;
		int num2 = 2;
		DwmSetWindowAttribute(hwnd, 20, &num, 4);
		if (rounded)
		{
			DwmSetWindowAttribute(hwnd, 33, &num2, 4);
		}
		if (caption.HasValue)
		{
			int c = caption.Value;
			DwmSetWindowAttribute(hwnd, 35, &c, 4);
			int b = border ?? c;
			DwmSetWindowAttribute(hwnd, 34, &b, 4);
		}
		if (captionText.HasValue)
		{
			int t = captionText.Value;
			DwmSetWindowAttribute(hwnd, 36, &t, 4);
		}
	}
}
