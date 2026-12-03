using System;
using System.Buffers;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Wraeclast.App.Ancients;

internal sealed record OcrTextLine(string Text, Rectangle Bounds);

internal sealed record OcrItemRow(string NormalizedName, string RawText, int CenterY, int Multiplier, bool MultiplierExplicit);

internal sealed class OcrEngineService
{
	private static readonly Regex MultiplierPattern = new Regex("(?<![a-zа-я0-9])(\\d{1,3})\\s*[xх](?![0-9])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex LeadingQuantity = new Regex("^\\s*\\d{1,3}\\s*[xх](?![0-9])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex LeadingNoise = new Regex("^(?:\\S{1,2}\\s+|(?!\\S*\\p{L}{3})\\S*\\d\\S*\\s+)+", RegexOptions.Compiled);
	private static readonly Regex QuantityMarker = new Regex("(?<!\\w)\\d+\\s*[xх]\\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex LeadingNonAlpha = new Regex("^[^\\p{L}\\p{N}]+", RegexOptions.Compiled);
	private static readonly Regex TrailingStackCount = new Regex("\\s*[(\\[{]\\s*[\\p{L}\\p{N}]{1,3}\\s*[)\\]}]\\s*$", RegexOptions.Compiled);
	private static readonly Regex TrailingBareStackCount = new Regex("\\s+[xх][\\dlioOSB]{1,3}\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private readonly object _gate = new object();
	private OcrEngine? _engine;
	private string _language = "auto";

	public static IReadOnlyList<string> AvailableLanguages =>
		OcrEngine.AvailableRecognizerLanguages.Select((Language l) => l.LanguageTag).ToArray();

	public string ActiveLanguage
	{
		get
		{
			lock (_gate)
			{
				return EnsureEngine(_language)?.RecognizerLanguage.LanguageTag ?? "unavailable";
			}
		}
	}

	public void SetLanguage(string? language)
	{
		string next = string.IsNullOrWhiteSpace(language) ? "auto" : language.Trim().ToLowerInvariant();
		lock (_gate)
		{
			if (_language != next)
			{
				_language = next;
				_engine = null;
			}
		}
	}

	public void WarmUp()
	{
		try
		{
			lock (_gate)
			{
				EnsureEngine(_language);
			}
		}
		catch
		{
		}
	}

	/// <summary>
	/// Ultra-fast (~0.15ms) 64-bit visual fingerprint of a bitmap by sampling a 20x20 grid.
	/// Used to skip redundant WinRT OCR passes when the captured game region has not changed.
	/// </summary>
	public static unsafe ulong ComputeFastHash(Bitmap bmp)
	{
		int w = bmp.Width;
		int h = bmp.Height;
		if (w <= 0 || h <= 0) return 0UL;
		BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte* basePtr = (byte*)data.Scan0;
			int stride = data.Stride;
			int stepX = Math.Max(1, w / 20);
			int stepY = Math.Max(1, h / 20);
			ulong hash = 14695981039346656037UL;
			for (int y = stepY / 2; y < h; y += stepY)
			{
				byte* row = basePtr + y * stride;
				for (int x = stepX / 2; x < w; x += stepX)
				{
					int i = x * 4;
					// Quantize by 8 to ignore minor AA/compression flicker while catching any text/scroll change
					uint q = (uint)((row[i] >> 3) | ((row[i + 1] >> 3) << 5) | ((row[i + 2] >> 3) << 10));
					hash ^= q;
					hash *= 1099511628211UL;
				}
			}
			return hash;
		}
		finally
		{
			bmp.UnlockBits(data);
		}
	}

	public static Bitmap CaptureRegion(Rectangle rect)
	{
		int w = Math.Max(1, rect.Width);
		int h = Math.Max(1, rect.Height);
		Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bmp);
		g.CopyFromScreen(rect.X, rect.Y, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
		return bmp;
	}

	public IReadOnlyList<OcrItemRow> ScanPriceRows(Bitmap regionBitmap)
	{
		int leftCrop = Math.Max(1, (int)(regionBitmap.Width * 0.28));
		int rightCrop = (int)(regionBitmap.Width * 0.02);
		int cropW = Math.Max(1, regionBitmap.Width - leftCrop - rightCrop);
		using Bitmap cropped = CropBitmap(regionBitmap, leftCrop, 0, cropW, regionBitmap.Height);
		int scale = SafeUpscaleFactor(cropped, 2);
		using Bitmap? scaled = (scale > 1) ? Upscale(cropped, scale) : null;
		OcrResult? result = Recognize(scaled ?? cropped, invert: true);
		if (result == null) return Array.Empty<OcrItemRow>();
		return ExtractItemRows(result, regionBitmap.Height, scale);
	}

	public IReadOnlyList<OcrTextLine> RecognizeLines(Bitmap bmp, bool invert = true, int upscale = 1, int maxDimension = 0)
	{
		using Bitmap? scaled = (upscale > 1) ? Upscale(bmp, upscale) : null;
		Bitmap stage1 = scaled ?? bmp;

		int engineMax = (int)OcrEngine.MaxImageDimension;
		int cap = (maxDimension > 0 && engineMax > 0) ? Math.Min(maxDimension, engineMax)
			: (maxDimension > 0 ? maxDimension : engineMax);
		double downscale = 1.0;
		if (cap > 0 && Math.Max(stage1.Width, stage1.Height) > cap)
		{
			downscale = (double)cap / Math.Max(stage1.Width, stage1.Height);
		}
		using Bitmap? resized = (downscale < 1.0) ? Resize(stage1, downscale) : null;
		OcrResult? result = Recognize(resized ?? stage1, invert);
		if (result == null) return Array.Empty<OcrTextLine>();

		double totalScale = downscale * upscale;
		List<OcrTextLine> lines = new List<OcrTextLine>(result.Lines.Count);
		foreach (OcrLine line in result.Lines)
		{
			if (string.IsNullOrWhiteSpace(line.Text) || line.Words.Count == 0) continue;
			Rectangle bounds = UnionBounds(line, totalScale);
			if (!bounds.IsEmpty)
			{
				lines.Add(new OcrTextLine(line.Text.Trim(), bounds));
			}
		}
		return lines;
	}

	public string ReadRawText(Bitmap bmp, bool invert = true, int upscale = 3)
	{
		IReadOnlyList<OcrTextLine> lines = RecognizeLines(bmp, invert, upscale);
		return string.Join(" ", lines.Select((OcrTextLine l) => l.Text));
	}

	private OcrResult? Recognize(Bitmap bmp, bool invert)
	{
		OcrEngine? engine;
		lock (_gate)
		{
			engine = EnsureEngine(_language);
		}
		if (engine == null) return null;
		using SoftwareBitmap sw = ToSoftwareBitmap(bmp, invert);
		return engine.RecognizeAsync(sw).AsTask().GetAwaiter().GetResult();
	}

	private OcrEngine? EnsureEngine(string lang)
	{
		if (_engine != null) return _engine;
		if (lang != "auto")
		{
			try
			{
				string tag = lang == "ru" ? "ru" : lang == "en" ? "en-US" : lang;
				OcrEngine? specific = OcrEngine.TryCreateFromLanguage(new Language(tag));
				if (specific != null)
				{
					_engine = specific;
					return _engine;
				}
			}
			catch
			{
			}
		}
		_engine = OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"));
		return _engine;
	}

	private static IReadOnlyList<OcrItemRow> ExtractItemRows(OcrResult result, int bitmapHeight, int scale)
	{
		List<OcrItemRow> rows = new List<OcrItemRow>();
		foreach (OcrLine line in result.Lines)
		{
			string raw = line.Text;
			if (string.IsNullOrWhiteSpace(raw) || line.Words.Count == 0) continue;
			int centerY = GetLineCenterY(line, bitmapHeight, scale);
			string stripped = TrailingBareStackCount.Replace(TrailingStackCount.Replace(raw, "").TrimEnd(), "").TrimEnd();
			string normalized = NameMatcher.Normalize(stripped);
			(int mult, bool explicitMult) = ExtractMultiplier(normalized);
			string cleaned = StripLeadingNoise(normalized);
			if (cleaned.Length < 4 || !HasLongWord(cleaned, 3)) continue;
			rows.Add(new OcrItemRow(cleaned, raw.Trim(), centerY, mult, explicitMult));
		}
		rows.Sort((OcrItemRow a, OcrItemRow b) => a.CenterY.CompareTo(b.CenterY));
		return rows;
	}

	private static (int Multiplier, bool Explicit) ExtractMultiplier(string normalized)
	{
		Match m = MultiplierPattern.Match(normalized);
		if (m.Success && int.TryParse(m.Groups[1].Value, out int v) && v >= 1)
		{
			return (Math.Min(v, 999), true);
		}
		return (1, false);
	}

	private static string StripLeadingNoise(string normalized)
	{
		string s = LeadingQuantity.Replace(normalized, "");
		s = LeadingNoise.Replace(s, "");
		Match m = QuantityMarker.Match(s);
		if (m.Success) s = s.Substring(m.Index + m.Length);
		s = LeadingNonAlpha.Replace(s, "");
		return s.Trim();
	}

	private static bool HasLongWord(string s, int minLen)
	{
		int run = 0;
		foreach (char c in s)
		{
			if (char.IsLetter(c))
			{
				if (++run >= minLen) return true;
			}
			else
			{
				run = 0;
			}
		}
		return false;
	}

	private static int GetLineCenterY(OcrLine line, int bitmapHeight, int scale)
	{
		double minY = double.MaxValue;
		double maxY = double.MinValue;
		foreach (OcrWord w in line.Words)
		{
			Rect r = w.BoundingRect;
			minY = Math.Min(minY, r.Y);
			maxY = Math.Max(maxY, r.Y + r.Height);
		}
		if (minY > maxY) return 0;
		return Math.Clamp((int)Math.Round((minY + maxY) / 2.0 / scale), 0, bitmapHeight - 1);
	}

	private static Rectangle UnionBounds(OcrLine line, double scale)
	{
		double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
		foreach (OcrWord w in line.Words)
		{
			Rect r = w.BoundingRect;
			x1 = Math.Min(x1, r.X);
			y1 = Math.Min(y1, r.Y);
			x2 = Math.Max(x2, r.X + r.Width);
			y2 = Math.Max(y2, r.Y + r.Height);
		}
		if (x1 > x2 || y1 > y2) return Rectangle.Empty;
		return Rectangle.FromLTRB((int)Math.Floor(x1 / scale), (int)Math.Floor(y1 / scale), (int)Math.Ceiling(x2 / scale), (int)Math.Ceiling(y2 / scale));
	}

	private static int SafeUpscaleFactor(Bitmap bmp, int desired)
	{
		int maxDim = (int)OcrEngine.MaxImageDimension;
		if (maxDim <= 0) return desired;
		int fx = maxDim / Math.Max(1, bmp.Width);
		int fy = maxDim / Math.Max(1, bmp.Height);
		return Math.Max(1, Math.Min(desired, Math.Min(fx, fy)));
	}

	private static Bitmap CropBitmap(Bitmap src, int x, int y, int w, int h)
	{
		Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(dst);
		g.DrawImage(src, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
		return dst;
	}

	private static Bitmap Upscale(Bitmap src, int factor)
	{
		Bitmap dst = new Bitmap(src.Width * factor, src.Height * factor, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(dst);
		g.InterpolationMode = InterpolationMode.Bilinear;
		g.DrawImage(src, 0, 0, dst.Width, dst.Height);
		return dst;
	}

	private static Bitmap Resize(Bitmap src, double scale)
	{
		int w = Math.Max(1, (int)Math.Round(src.Width * scale));
		int h = Math.Max(1, (int)Math.Round(src.Height * scale));
		Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(dst);
		g.InterpolationMode = InterpolationMode.Bilinear;
		g.DrawImage(src, 0, 0, w, h);
		return dst;
	}

	private static unsafe SoftwareBitmap ToSoftwareBitmap(Bitmap bmp, bool invert)
	{
		int w = bmp.Width;
		int h = bmp.Height;
		int byteLen = w * h * 4;
		byte[] pixels = ArrayPool<byte>.Shared.Rent(byteLen);
		try
		{
			BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			try
			{
				byte* srcBase = (byte*)data.Scan0;
				int stride = data.Stride;
				fixed (byte* dstBase = pixels)
				{
					for (int y = 0; y < h; y++)
					{
						byte* s = srcBase + y * stride;
						byte* d = dstBase + y * w * 4;
						if (invert)
						{
							for (int x = 0; x < w; x++)
							{
								int i = x * 4;
								d[i] = (byte)(255 - s[i]);
								d[i + 1] = (byte)(255 - s[i + 1]);
								d[i + 2] = (byte)(255 - s[i + 2]);
								d[i + 3] = 255;
							}
						}
						else
						{
							for (int x = 0; x < w; x++)
							{
								int i = x * 4;
								d[i] = s[i];
								d[i + 1] = s[i + 1];
								d[i + 2] = s[i + 2];
								d[i + 3] = 255;
							}
						}
					}
				}
			}
			finally
			{
				bmp.UnlockBits(data);
			}
			return SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(0, byteLen), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(pixels);
		}
	}
}
