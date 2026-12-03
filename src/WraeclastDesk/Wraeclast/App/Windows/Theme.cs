using System;
using System.Drawing;
using System.IO;

namespace Wraeclast.App.Windows;

internal static class Theme
{
	public static readonly Color Background = Color.FromArgb(14, 10, 7);

	public static readonly Color Border = Color.FromArgb(88, 64, 34);

	public static readonly Color CaptionText = Color.FromArgb(228, 200, 144);

	private static readonly Lazy<Icon> LazyIcon = new Lazy<Icon>(delegate
	{
		using Stream stream = typeof(Theme).Assembly.GetManifestResourceStream("app.ico");
		return new Icon(stream);
	});

	public static int CaptionColor => (Background.B << 16) | (Background.G << 8) | Background.R;

	public static int BorderColor => (Border.B << 16) | (Border.G << 8) | Border.R;

	public static int CaptionTextColor => (CaptionText.B << 16) | (CaptionText.G << 8) | CaptionText.R;

	public static Icon AppIcon => LazyIcon.Value;
}
