using System.Runtime.InteropServices;

namespace Wraeclast.App.Native;

[StructLayout(LayoutKind.Explicit, Size = 40)]
internal struct Input
{
	[FieldOffset(0)]
	public uint Type;

	[FieldOffset(8)]
	public KeyboardInput Keyboard;
}
