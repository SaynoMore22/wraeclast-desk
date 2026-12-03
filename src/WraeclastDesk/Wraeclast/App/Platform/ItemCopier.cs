using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wraeclast.App.Native;

namespace Wraeclast.App.Platform;

internal static class ItemCopier
{
	private const int VkShift = 16;

	private const int VkControl = 17;

	private const int VkMenu = 18;

	private const int VkC = 67;

	public static async Task<string?> CopyAsync()
	{
		uint before = Win32.GetClipboardSequenceNumber();
		SendCopy();
		long deadline = Environment.TickCount64 + 800;
		while (Environment.TickCount64 < deadline)
		{
			await Task.Delay(15).ConfigureAwait(continueOnCapturedContext: true);
			if (Win32.GetClipboardSequenceNumber() != before)
			{
				return await ReadAsync().ConfigureAwait(continueOnCapturedContext: true);
			}
		}
		return null;
	}

	private unsafe static void SendCopy()
	{
		Input* ptr = stackalloc Input[8];
		int num = 0;
		bool num2 = Held(17);
		bool flag = Held(18);
		if (Held(16))
		{
			ptr[num++] = Key(16, up: true);
		}
		if (!num2)
		{
			ptr[num++] = Key(17, up: false);
		}
		if (!flag)
		{
			ptr[num++] = Key(18, up: false);
		}
		ptr[num++] = Key(67, up: false);
		ptr[num++] = Key(67, up: true);
		if (!flag)
		{
			ptr[num++] = Key(18, up: true);
		}
		if (!num2)
		{
			ptr[num++] = Key(17, up: true);
		}
		if (Win32.SendInput((uint)num, ptr, sizeof(Input)) != num)
		{
			Log.Info("SendInput was blocked (the game may run as administrator)");
		}
	}

	private static bool Held(int vk)
	{
		return Win32.GetAsyncKeyState(vk) < 0;
	}

	private static Input Key(int vk, bool up)
	{
		return new Input
		{
			Type = 1u,
			Keyboard = new KeyboardInput
			{
				Vk = (ushort)vk,
				Flags = (up ? 2u : 0u)
			}
		};
	}

	private static async Task<string?> ReadAsync()
	{
		for (int attempt = 0; attempt < 6; attempt++)
		{
			try
			{
				return Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : null;
			}
			catch (ExternalException)
			{
				await Task.Delay(20).ConfigureAwait(continueOnCapturedContext: true);
			}
		}
		return null;
	}
}
