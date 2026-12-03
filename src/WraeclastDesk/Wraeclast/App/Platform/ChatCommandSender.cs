using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wraeclast.App.Native;

namespace Wraeclast.App.Platform;

internal static class ChatCommandSender
{
	private const ushort VkReturn = 0x0D;
	private const ushort VkShift = 0x10;
	private const ushort VkControl = 0x11;
	private const ushort VkMenu = 0x12;
	private const ushort VkA = 0x41;
	private const ushort VkV = 0x56;

	public static async Task<bool> SendAsync(GameWindow game, string command, bool focusIfNeeded)
	{
		if (!Win32.IsWindow(game.Handle)) return false;

		if (Win32.GetForegroundWindow() != game.Handle)
		{
			if (!focusIfNeeded) return false;
			Win32.SetForegroundWindow(game.Handle);
			long deadline = Environment.TickCount64 + 350;
			while (Win32.GetForegroundWindow() != game.Handle && Environment.TickCount64 < deadline)
			{
				await Task.Delay(15).ConfigureAwait(continueOnCapturedContext: true);
			}
			if (Win32.GetForegroundWindow() != game.Handle) return false;
			await Task.Delay(40).ConfigureAwait(continueOnCapturedContext: true);
		}

		// Save user's existing clipboard text
		string? previousText = null;
		bool hadText = false;
		try
		{
			if (Clipboard.ContainsText())
			{
				previousText = Clipboard.GetText(TextDataFormat.UnicodeText);
				hadText = true;
			}
			Clipboard.SetText(command, TextDataFormat.UnicodeText);
		}
		catch (ExternalException)
		{
			return false;
		}

		try
		{
			// Release any held Alt/Ctrl/Shift so Enter never triggers Alt+Enter (fullscreen toggle)
			ReleaseModifiers();
			await Task.Delay(25).ConfigureAwait(continueOnCapturedContext: true);

			// Open chat
			TapKey(VkReturn);
			await Task.Delay(55).ConfigureAwait(continueOnCapturedContext: true);

			// Clear any partial input and paste command
			SendCombo(VkControl, VkA);
			await Task.Delay(20).ConfigureAwait(continueOnCapturedContext: true);
			SendCombo(VkControl, VkV);
			await Task.Delay(40).ConfigureAwait(continueOnCapturedContext: true);

			// Submit command
			TapKey(VkReturn);
			await Task.Delay(80).ConfigureAwait(continueOnCapturedContext: true);
			return true;
		}
		finally
		{
			if (hadText && previousText != null)
			{
				try
				{
					Clipboard.SetText(previousText, TextDataFormat.UnicodeText);
				}
				catch (ExternalException)
				{
				}
			}
		}
	}

	private static unsafe void ReleaseModifiers()
	{
		Input* ptr = stackalloc Input[3];
		int n = 0;
		if (Win32.GetAsyncKeyState(VkMenu) < 0) ptr[n++] = Key(VkMenu, up: true);
		if (Win32.GetAsyncKeyState(VkControl) < 0) ptr[n++] = Key(VkControl, up: true);
		if (Win32.GetAsyncKeyState(VkShift) < 0) ptr[n++] = Key(VkShift, up: true);
		if (n > 0)
		{
			Win32.SendInput((uint)n, ptr, sizeof(Input));
		}
	}

	private static unsafe void TapKey(ushort vk)
	{
		Input* ptr = stackalloc Input[2];
		ptr[0] = Key(vk, up: false);
		ptr[1] = Key(vk, up: true);
		Win32.SendInput(2u, ptr, sizeof(Input));
	}

	private static unsafe void SendCombo(ushort modVk, ushort keyVk)
	{
		Input* ptr = stackalloc Input[4];
		ptr[0] = Key(modVk, up: false);
		ptr[1] = Key(keyVk, up: false);
		ptr[2] = Key(keyVk, up: true);
		ptr[3] = Key(modVk, up: true);
		Win32.SendInput(4u, ptr, sizeof(Input));
	}

	private static Input Key(ushort vk, bool up)
	{
		return new Input
		{
			Type = 1u,
			Keyboard = new KeyboardInput
			{
				Vk = vk,
				Flags = up ? 2u : 0u
			}
		};
	}
}
