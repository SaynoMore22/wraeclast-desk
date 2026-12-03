using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Wraeclast.App.Windows;

internal sealed record LayoutMarker(float X, float Y, string Kind, string Label, string Tag);

internal sealed record LayoutVariant(string Label, float EntranceX, float EntranceY, IReadOnlyList<LayoutMarker> Markers);

internal sealed record VectorLayoutSeed(
	IReadOnlyList<PointF[]> Outers,
	IReadOnlyList<PointF[]> Holes,
	PointF? Entrance,
	IReadOnlyList<LayoutMarker> Pins);

internal sealed record ZoneLayoutData(
	string Name,
	string[] Aliases,
	string ActId,
	string Tip,
	IReadOnlyList<PointF> Outline,
	IReadOnlyList<LayoutVariant> Variants,
	IReadOnlyList<VectorLayoutSeed> VectorSeeds);

/// <summary>
/// Variant B — Borderless Floating Scalable Vector Mini-Map overlay.
/// Renders auto-traced real PoE 2 campaign zone polygons (walkable terrain + interior obstacle islands)
/// with true PoE isometric world-space rotation/mirroring, glowing route arrows, always-upright
/// horizontal labels, and live S/M/L vector scaling.
/// </summary>
internal sealed class LayoutCompassForm : Form
{
	private static readonly Color KeyColor = Color.FromArgb(1, 2, 3);
	private static readonly int[] SizePresets = { 276, 336, 408 };

	private static readonly PointF[] DefaultOutline =
	{
		new PointF(0.18f, 0.86f), new PointF(0.08f, 0.70f), new PointF(0.12f, 0.44f), new PointF(0.10f, 0.22f),
		new PointF(0.26f, 0.09f), new PointF(0.52f, 0.14f), new PointF(0.78f, 0.12f), new PointF(0.92f, 0.28f),
		new PointF(0.86f, 0.56f), new PointF(0.90f, 0.78f), new PointF(0.68f, 0.88f), new PointF(0.42f, 0.82f)
	};

	private ZoneLayoutData? _zone;
	private int _variantIndex;
	private int _seedIndex;
	private int _rotationSteps;
	private bool _flipH;
	private bool _flipV;
	private int _sizeIndex = 1; // 0 = S, 1 = M (default), 2 = L
	private bool _autoMatched;
	private bool _manualOverride;

	private Rectangle _headerPill;
	private Rectangle _closeRect;
	private Rectangle _rotRect;
	private Rectangle _flipHRect;
	private Rectangle _flipVRect;
	private Rectangle _varRect;
	private Rectangle _zoomRect;
	private string? _hoverBtn;
	private bool _mouseInside;
	private bool _dragging;
	private Point _dragStartScreen;
	private Point _dragStartLocation;

	public event Action? HideRequested;

	public event Action<Point>? PositionChanged;

	public Rectangle CurrentBounds => Visible && !IsDisposed ? Bounds : Rectangle.Empty;

	public bool HasManualOverride => _manualOverride;

	public VectorLayoutSeed? CurrentVectorSeed => _zone != null && _zone.VectorSeeds.Count > 0
		? _zone.VectorSeeds[_seedIndex % _zone.VectorSeeds.Count]
		: null;

	protected override bool ShowWithoutActivation => true;

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams cp = base.CreateParams;
			cp.ExStyle |= 0x08000088; // TopMost | ToolWindow | NoActivate
			return cp;
		}
	}

	private float ScaleFactor => Math.Max(1f, DeviceDpi / 96f);

	private int S(float px) => (int)Math.Round(px * ScaleFactor);

	private Font MakeFont(float px, FontStyle style = FontStyle.Regular)
		=> new Font("Segoe UI", px * ScaleFactor, style, GraphicsUnit.Pixel);

	public LayoutCompassForm()
	{
		FormBorderStyle = FormBorderStyle.None;
		ShowInTaskbar = false;
		TopMost = true;
		StartPosition = FormStartPosition.Manual;
		BackColor = KeyColor;
		TransparencyKey = KeyColor;
		Opacity = 0.88;
		DoubleBuffered = true;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
		SyncSize();
	}

	/// <summary>
	/// True PoE isometric world-space transform:
	/// Unprojects screen diamond -> world grid (u, v), applies 90-degree rotation & mirror
	/// in world space, and re-projects back into PoE isometric space (isoRatio = 0.80) so walls
	/// always stay locked to the exact in-game minimap angle.
	/// </summary>
	internal static PointF IsoTransform(float nx, float ny, int rotSteps, bool flipH, bool flipV, float isoRatio = 0.80f)
	{
		float x = nx - 0.5f;
		float y = (ny - 0.5f) / isoRatio;
		const float invSqrt2 = 0.70710678f;
		float u = (x + y) * invSqrt2;
		float v = (y - x) * invSqrt2;

		if (flipH) (u, v) = (v, u);
		if (flipV) (u, v) = (-v, -u);

		int steps = ((rotSteps % 4) + 4) % 4;
		for (int i = 0; i < steps; i++)
		{
			float tu = -v;
			float tv = u;
			u = tu;
			v = tv;
		}

		float sx = (u - v) * invSqrt2;
		float sy = (u + v) * invSqrt2 * isoRatio;
		return new PointF(sx + 0.5f, sy + 0.5f);
	}

	public void ApplyOpacity(int percent)
	{
		double op = Math.Clamp(percent, 35, 100) / 100.0;
		if (Math.Abs(Opacity - op) > 0.005)
		{
			Opacity = op;
		}
	}

	public void ApplyLocation(int x, int y, Rectangle? preferredScreen = null)
	{
		Rectangle area = preferredScreen ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
		bool visibleOnAny = false;
		foreach (Screen scr in Screen.AllScreens)
		{
			Rectangle wa = scr.WorkingArea;
			if (x >= wa.Left && y >= wa.Top && x + Math.Min(Width, 120) <= wa.Right && y + Math.Min(Height, 120) <= wa.Bottom)
			{
				visibleOnAny = true;
				area = wa;
				break;
			}
		}
		if (!visibleOnAny)
		{
			x = area.Right - Width - 24;
			y = area.Top + 250;
		}
		x = Math.Clamp(x, area.Left + 8, Math.Max(area.Left + 8, area.Right - Width - 8));
		y = Math.Clamp(y, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - Height - 8));
		Location = new Point(x, y);
	}

	private void SyncSize()
	{
		int baseW = SizePresets[Math.Clamp(_sizeIndex, 0, SizePresets.Length - 1)];
		int w = S(baseW);
		int h = S(baseW * 0.90f);
		if (Width != w || Height != h)
		{
			Size = new Size(w, h);
		}
	}

	public void SetZone(ZoneLayoutData? zone)
	{
		if (zone == null)
		{
			_zone = null;
			if (Visible) Hide();
			return;
		}
		if (_zone?.Name != zone.Name)
		{
			_zone = zone;
			_variantIndex = 0;
			_seedIndex = 0;
			_rotationSteps = 0;
			_flipH = false;
			_flipV = false;
			_autoMatched = false;
			_manualOverride = false;
		}
		SyncSize();
		if (!Visible) Show();
		Invalidate();
	}

	public void ApplyAutoOrientation(int variantIndex, int rotationSteps, bool flipH, bool flipV)
	{
		if (_zone == null || _manualOverride) return;
		int safeVar = _zone.Variants.Count > 0 ? Math.Clamp(variantIndex, 0, _zone.Variants.Count - 1) : 0;
		int safeRot = ((rotationSteps % 4) + 4) % 4;
		if (_variantIndex != safeVar || _rotationSteps != safeRot || _flipH != flipH || _flipV != flipV || !_autoMatched)
		{
			_variantIndex = safeVar;
			_rotationSteps = safeRot;
			_flipH = flipH;
			_flipV = flipV;
			_autoMatched = true;
			Invalidate();
		}
	}

	protected override void OnDpiChanged(DpiChangedEventArgs e)
	{
		base.OnDpiChanged(e);
		SyncSize();
		Invalidate();
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button != MouseButtons.Left) return;

		if (_closeRect.Contains(e.Location))
		{
			HideRequested?.Invoke();
			return;
		}
		if (_rotRect.Contains(e.Location))
		{
			_rotationSteps = (_rotationSteps + 1) % 4;
			_manualOverride = true;
			_autoMatched = false;
			Invalidate();
			return;
		}
		if (_flipHRect.Contains(e.Location))
		{
			_flipH = !_flipH;
			_manualOverride = true;
			_autoMatched = false;
			Invalidate();
			return;
		}
		if (_flipVRect.Contains(e.Location))
		{
			_flipV = !_flipV;
			_manualOverride = true;
			_autoMatched = false;
			Invalidate();
			return;
		}
		if (!_varRect.IsEmpty && _varRect.Contains(e.Location) && _zone != null)
		{
			if (_zone.VectorSeeds.Count > 1)
			{
				_seedIndex = (_seedIndex + 1) % _zone.VectorSeeds.Count;
				_manualOverride = true;
				Invalidate();
				return;
			}
			if (_zone.Variants.Count > 1)
			{
				_variantIndex = (_variantIndex + 1) % _zone.Variants.Count;
				_rotationSteps = 0;
				_flipH = false;
				_flipV = false;
				_manualOverride = true;
				_autoMatched = false;
				Invalidate();
				return;
			}
		}
		if (_zoomRect.Contains(e.Location))
		{
			_sizeIndex = (_sizeIndex + 1) % SizePresets.Length;
			SyncSize();
			Invalidate();
			return;
		}
		if (_headerPill.Contains(e.Location) || e.Y <= S(36))
		{
			_dragging = true;
			_dragStartScreen = Cursor.Position;
			_dragStartLocation = Location;
			Capture = true;
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (_dragging)
		{
			Point cur = Cursor.Position;
			Location = new Point(_dragStartLocation.X + (cur.X - _dragStartScreen.X), _dragStartLocation.Y + (cur.Y - _dragStartScreen.Y));
			return;
		}

		bool insideNow = true;
		string? hit = null;
		if (_closeRect.Contains(e.Location)) hit = "close";
		else if (_rotRect.Contains(e.Location)) hit = "rot";
		else if (_flipHRect.Contains(e.Location)) hit = "fh";
		else if (_flipVRect.Contains(e.Location)) hit = "fv";
		else if (!_varRect.IsEmpty && _varRect.Contains(e.Location)) hit = "var";
		else if (_zoomRect.Contains(e.Location)) hit = "zoom";

		Cursor = hit != null ? Cursors.Hand : (_headerPill.Contains(e.Location) || e.Y <= S(36) ? Cursors.SizeAll : Cursors.Default);
		if (hit != _hoverBtn || insideNow != _mouseInside)
		{
			_hoverBtn = hit;
			_mouseInside = insideNow;
			Invalidate();
		}
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		if (_dragging)
		{
			_dragging = false;
			Capture = false;
			PositionChanged?.Invoke(Location);
		}
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		base.OnMouseLeave(e);
		if (_hoverBtn != null || _mouseInside)
		{
			_hoverBtn = null;
			_mouseInside = false;
			Invalidate();
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (_zone == null) return;

		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

		Color goldCol = Color.FromArgb(244, 205, 118);

		using Font hdrFont = MakeFont(10f, FontStyle.Bold);
		using Font pinFont = MakeFont(9.5f, FontStyle.Bold);
		using Font inFont = MakeFont(8.5f, FontStyle.Bold);
		using Font btnFont = MakeFont(9f, FontStyle.Bold);
		using SolidBrush goldBrush = new SolidBrush(goldCol);
		using SolidBrush liveBrush = new SolidBrush(Color.FromArgb(90, 212, 137));
		using SolidBrush textBrush = new SolidBrush(Color.FromArgb(238, 240, 246));
		using StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

		// 1. Floating micro-header pill (draggable handle)
		string badge = _autoMatched
			? (_zone.VectorSeeds.Count > 1 ? $"AUTO {_seedIndex + 1}/{_zone.VectorSeeds.Count}" : "AUTO")
			: (_zone.VectorSeeds.Count > 1 ? $"MAP {_seedIndex + 1}/{_zone.VectorSeeds.Count}" : "MAP");
		string headerLabel = $"{_zone.Name.ToUpperInvariant()}  ·  {badge}";
		SizeF hsz = g.MeasureString(headerLabel, hdrFont);
		int pillW = Math.Min(Width - S(16), (int)Math.Ceiling(hsz.Width) + S(40));
		int pillH = S(22);
		_headerPill = new Rectangle((Width - pillW) / 2, S(4), pillW, pillH);

		using (GraphicsPath hp = RoundedRect(_headerPill, pillH / 2))
		using (SolidBrush hbg = new SolidBrush(Color.FromArgb(236, 14, 16, 24)))
		using (Pen hpen = new Pen(Color.FromArgb(175, _autoMatched ? Color.FromArgb(90, 212, 137) : goldCol), 1.15f))
		{
			g.FillPath(hbg, hp);
			g.DrawPath(hpen, hp);
		}
		int dotSz = S(6);
		g.FillEllipse(_autoMatched ? liveBrush : goldBrush, _headerPill.X + S(9), _headerPill.Y + (pillH - dotSz) / 2, dotSz, dotSz);
		g.DrawString(headerLabel, hdrFont, _autoMatched ? liveBrush : goldBrush, new RectangleF(_headerPill.X + S(16), _headerPill.Y, _headerPill.Width - S(34), pillH), sfCenter);

		int closeSz = S(16);
		_closeRect = new Rectangle(_headerPill.Right - closeSz - S(4), _headerPill.Y + (pillH - closeSz) / 2, closeSz, closeSz);
		if (_hoverBtn == "close")
		{
			using SolidBrush hb = new SolidBrush(Color.FromArgb(75, 240, 110, 110));
			g.FillEllipse(hb, _closeRect);
		}
		using (SolidBrush closeBrush = new SolidBrush(_hoverBtn == "close" ? Color.FromArgb(245, 245, 250) : Color.FromArgb(150, 158, 176)))
		{
			g.DrawString("✕", inFont, closeBrush, _closeRect, sfCenter);
		}

		Rectangle mapBox = new Rectangle(S(14), _headerPill.Bottom + S(6), Width - S(28), Height - _headerPill.Bottom - S(34));

		VectorLayoutSeed? seed = CurrentVectorSeed;
		if (seed != null && seed.Outers.Count > 0)
		{
			DrawDetailedVectorSeed(g, mapBox, seed, pinFont, inFont, textBrush, sfCenter);
		}
		else if (_zone.Variants.Count > 0)
		{
			DrawFallbackSchematic(g, mapBox, goldCol, pinFont, inFont, textBrush, sfCenter);
		}

		// Micro hover controls along the bottom
		int barY = Height - S(23);
		int btnH = S(19);
		int gap = S(4);
		bool hasMulti = _zone.VectorSeeds.Count > 1 || (_zone.VectorSeeds.Count == 0 && _zone.Variants.Count > 1);
		int btnCount = 4 + (hasMulti ? 1 : 0);
		int btnW = S(46);
		int totalBarW = btnCount * btnW + (btnCount - 1) * gap;
		int startX = (Width - totalBarW) / 2;

		int curX = startX;
		_rotRect = new Rectangle(curX, barY, btnW, btnH); curX += btnW + gap;
		_flipHRect = new Rectangle(curX, barY, btnW, btnH); curX += btnW + gap;
		_flipVRect = new Rectangle(curX, barY, btnW, btnH); curX += btnW + gap;
		if (hasMulti)
		{
			_varRect = new Rectangle(curX, barY, btnW, btnH); curX += btnW + gap;
		}
		else
		{
			_varRect = Rectangle.Empty;
		}
		_zoomRect = new Rectangle(curX, barY, btnW, btnH);

		if (_mouseInside || _manualOverride)
		{
			DrawMicroBtn(g, _rotRect, $"↻ {_rotationSteps * 90}°", _hoverBtn == "rot", _rotationSteps != 0, btnFont, sfCenter);
			DrawMicroBtn(g, _flipHRect, "⇄ H", _hoverBtn == "fh", _flipH, btnFont, sfCenter);
			DrawMicroBtn(g, _flipVRect, "⇅ V", _hoverBtn == "fv", _flipV, btnFont, sfCenter);
			if (hasMulti)
			{
				string multiLabel = _zone.VectorSeeds.Count > 1
					? $"S{_seedIndex + 1}/{_zone.VectorSeeds.Count}"
					: $"V{_variantIndex + 1}/{_zone.Variants.Count}";
				DrawMicroBtn(g, _varRect, multiLabel, _hoverBtn == "var", false, btnFont, sfCenter);
			}
			string szLabel = _sizeIndex == 0 ? "Size S" : (_sizeIndex == 1 ? "Size M" : "Size L");
			DrawMicroBtn(g, _zoomRect, szLabel, _hoverBtn == "zoom", false, btnFont, sfCenter);
		}
	}

	private void DrawDetailedVectorSeed(
		Graphics g,
		Rectangle mapBox,
		VectorLayoutSeed seed,
		Font pinFont,
		Font inFont,
		SolidBrush textBrush,
		StringFormat sfCenter)
	{
		// Transform all outer polygons + holes in true PoE isometric world space and auto-fit to mapBox
		List<PointF[]> tOuters = new List<PointF[]>(seed.Outers.Count);
		float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;

		foreach (PointF[] poly in seed.Outers)
		{
			PointF[] tp = new PointF[poly.Length];
			for (int i = 0; i < poly.Length; i++)
			{
				PointF p = IsoTransform(poly[i].X, poly[i].Y, _rotationSteps, _flipH, _flipV);
				tp[i] = p;
				if (p.X < minX) minX = p.X;
				if (p.X > maxX) maxX = p.X;
				if (p.Y < minY) minY = p.Y;
				if (p.Y > maxY) maxY = p.Y;
			}
			tOuters.Add(tp);
		}

		List<PointF[]> tHoles = new List<PointF[]>(seed.Holes.Count);
		foreach (PointF[] hole in seed.Holes)
		{
			PointF[] tp = new PointF[hole.Length];
			for (int i = 0; i < hole.Length; i++)
			{
				tp[i] = IsoTransform(hole[i].X, hole[i].Y, _rotationSteps, _flipH, _flipV);
			}
			tHoles.Add(tp);
		}

		float bw = Math.Max(0.12f, maxX - minX);
		float bh = Math.Max(0.12f, maxY - minY);
		float pad = S(10);
		float availW = Math.Max(32f, mapBox.Width - pad * 2f);
		float availH = Math.Max(32f, mapBox.Height - pad * 2f);
		float scale = Math.Min(availW / bw, availH / bh);
		float offX = mapBox.X + pad + (availW - bw * scale) / 2f;
		float offY = mapBox.Y + pad + (availH - bh * scale) / 2f;

		PointF ToScreen(PointF p) => new PointF(offX + (p.X - minX) * scale, offY + (p.Y - minY) * scale);

		// 1. Borderless glowing cyan-obsidian walkable landmass
		using (SolidBrush landFill = new SolidBrush(Color.FromArgb(186, 14, 54, 76)))
		using (Pen outerRim = new Pen(Color.FromArgb(238, 88, 210, 245), 1.75f) { LineJoin = LineJoin.Round })
		{
			foreach (PointF[] poly in tOuters)
			{
				PointF[] sp = new PointF[poly.Length];
				for (int i = 0; i < poly.Length; i++) sp[i] = ToScreen(poly[i]);
				g.FillPolygon(landFill, sp);
				g.DrawPolygon(outerRim, sp);
			}
		}

		// 2. Interior dark obstacle islands / walls
		using (SolidBrush holeFill = new SolidBrush(Color.FromArgb(228, 12, 14, 20)))
		using (Pen holeRim = new Pen(Color.FromArgb(185, 62, 138, 172), 1.1f) { LineJoin = LineJoin.Round })
		{
			foreach (PointF[] hole in tHoles)
			{
				PointF[] sp = new PointF[hole.Length];
				for (int i = 0; i < hole.Length; i++) sp[i] = ToScreen(hole[i]);
				g.FillPolygon(holeFill, sp);
				g.DrawPolygon(holeRim, sp);
			}
		}

		// 3. Route arrows from Entrance -> Pins (always resolve a valid entrance point even if source map lacked a pink door icon)
		PointF? resolvedEnt = ResolveSeedEntrance(seed, _zone != null && _zone.Variants.Count > 0 ? _zone.Variants[0] : null);
		PointF? entScreen = resolvedEnt.HasValue
			? ToScreen(IsoTransform(resolvedEnt.Value.X, resolvedEnt.Value.Y, _rotationSteps, _flipH, _flipV))
			: null;

		if (entScreen.HasValue)
		{
			PointF ep = entScreen.Value;
			foreach (LayoutMarker pin in seed.Pins)
			{
				PointF dp = ToScreen(IsoTransform(pin.X, pin.Y, _rotationSteps, _flipH, _flipV));
				Color mc = MarkerColor(pin.Kind);
				PointF dst = ShortenEnd(ep, dp, S(9));
				using Pen arrowPen = new Pen(Color.FromArgb(225, mc), 1.85f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
				using AdjustableArrowCap arrowCap = new AdjustableArrowCap(S(3.2f), S(4.2f), true);
				arrowPen.CustomEndCap = arrowCap;
				g.DrawLine(arrowPen, ep, dst);
			}

			int inR = S(9.5f);
			RectangleF inCircle = new RectangleF(ep.X - inR, ep.Y - inR, inR * 2, inR * 2);
			using SolidBrush inBg = new SolidBrush(Color.FromArgb(242, 22, 26, 40));
			using Pen inPen = new Pen(Color.FromArgb(245, 245, 110, 185), 1.6f);
			g.FillEllipse(inBg, inCircle);
			g.DrawEllipse(inPen, inCircle);
			g.DrawString("IN", inFont, textBrush, inCircle, sfCenter);
		}

		// 4. Always-upright horizontal labels for every exit/objective pin
		for (int i = 0; i < seed.Pins.Count; i++)
		{
			LayoutMarker pin = seed.Pins[i];
			PointF pt = ToScreen(IsoTransform(pin.X, pin.Y, _rotationSteps, _flipH, _flipV));
			Color mc = MarkerColor(pin.Kind);
			int pr = S(4.5f);
			using (SolidBrush dot = new SolidBrush(mc))
			using (Pen ring = new Pen(Color.FromArgb(235, 12, 14, 20), 1.5f))
			{
				g.FillEllipse(dot, pt.X - pr, pt.Y - pr, pr * 2, pr * 2);
				g.DrawEllipse(ring, pt.X - pr, pt.Y - pr, pr * 2, pr * 2);
			}

			string txt = $"{i + 1} · {pin.Label}";
			SizeF sz = g.MeasureString(txt, pinFont);
			int lw = (int)Math.Ceiling(sz.Width) + S(10);
			int lh = S(18);
			int lx = Math.Clamp((int)(pt.X - lw / 2f), S(4), Width - lw - S(4));
			int ly = (pt.Y > mapBox.Y + mapBox.Height * 0.55f) ? (int)(pt.Y - pr - lh - S(4)) : (int)(pt.Y + pr + S(4));
			ly = Math.Clamp(ly, _headerPill.Bottom + S(2), mapBox.Bottom - lh);
			Rectangle pill = new Rectangle(lx, ly, lw, lh);
			using GraphicsPath pp = RoundedRect(pill, S(5));
			using SolidBrush pbg = new SolidBrush(Color.FromArgb(238, 12, 14, 22));
			using Pen ppen = new Pen(Color.FromArgb(190, mc), 1.15f);
			using SolidBrush pfg = new SolidBrush(mc);
			g.FillPath(pbg, pp);
			g.DrawPath(ppen, pp);
			g.DrawString(txt, pinFont, pfg, pill, sfCenter);
		}
	}

	private void DrawFallbackSchematic(Graphics g, Rectangle mapBox, Color goldCol, Font pinFont, Font inFont, SolidBrush textBrush, StringFormat sfCenter)
	{
		if (_zone == null || _zone.Variants.Count == 0) return;

		IReadOnlyList<PointF> rawOutline = (_zone.Outline != null && _zone.Outline.Count >= 4) ? _zone.Outline : DefaultOutline;
		PointF[] poly = new PointF[rawOutline.Count];
		for (int i = 0; i < rawOutline.Count; i++)
		{
			PointF tp = IsoTransform(rawOutline[i].X, rawOutline[i].Y, _rotationSteps, _flipH, _flipV);
			poly[i] = new PointF(mapBox.X + tp.X * mapBox.Width, mapBox.Y + tp.Y * mapBox.Height);
		}

		using (GraphicsPath terrainPath = new GraphicsPath())
		{
			terrainPath.AddClosedCurve(poly, 0.25f);
			using SolidBrush landFill = new SolidBrush(Color.FromArgb(190, 12, 14, 21));
			using Pen innerWall = new Pen(Color.FromArgb(195, goldCol), 1.6f);
			g.FillPath(landFill, terrainPath);
			g.DrawPath(innerWall, terrainPath);
		}

		LayoutVariant variant = _zone.Variants[_variantIndex % _zone.Variants.Count];
		PointF MapPt(float nx, float ny)
		{
			PointF tp = IsoTransform(nx, ny, _rotationSteps, _flipH, _flipV);
			return new PointF(mapBox.X + tp.X * mapBox.Width, mapBox.Y + tp.Y * mapBox.Height);
		}

		PointF entPt = MapPt(variant.EntranceX, variant.EntranceY);
		PointF prevPt = entPt;

		for (int i = 0; i < variant.Markers.Count; i++)
		{
			LayoutMarker m = variant.Markers[i];
			PointF dstPt = MapPt(m.X, m.Y);
			Color mc = MarkerColor(m.Kind);
			bool isExit = m.Kind == "exit";
			using Pen core = new Pen(Color.FromArgb(235, mc), isExit ? 1.8f : 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			using AdjustableArrowCap coreCap = new AdjustableArrowCap(S(3.4f), S(4.4f), true);
			if (isExit) core.DashStyle = DashStyle.Dash;
			core.CustomEndCap = coreCap;
			g.DrawLine(core, prevPt, ShortenEnd(prevPt, dstPt, S(8)));
			prevPt = dstPt;
		}

		int inR = S(10);
		RectangleF inCircle = new RectangleF(entPt.X - inR, entPt.Y - inR, inR * 2, inR * 2);
		using (SolidBrush inBg = new SolidBrush(Color.FromArgb(240, 26, 32, 46)))
		using (Pen inPen = new Pen(Color.FromArgb(235, 240, 246, 255), 1.5f))
		{
			g.FillEllipse(inBg, inCircle);
			g.DrawEllipse(inPen, inCircle);
			g.DrawString("IN", inFont, textBrush, inCircle, sfCenter);
		}

		for (int i = 0; i < variant.Markers.Count; i++)
		{
			LayoutMarker m = variant.Markers[i];
			PointF pt = MapPt(m.X, m.Y);
			Color mc = MarkerColor(m.Kind);
			int pr = S(5);
			using (SolidBrush dot = new SolidBrush(mc))
			using (Pen ring = new Pen(Color.FromArgb(230, 14, 16, 24), 1.5f))
			{
				g.FillEllipse(dot, pt.X - pr, pt.Y - pr, pr * 2, pr * 2);
				g.DrawEllipse(ring, pt.X - pr, pt.Y - pr, pr * 2, pr * 2);
			}

			string txt = $"{i + 1} · {m.Label}";
			SizeF sz = g.MeasureString(txt, pinFont);
			int lw = (int)Math.Ceiling(sz.Width) + S(10);
			int lh = S(18);
			int lx = Math.Clamp((int)(pt.X - lw / 2f), S(4), Width - lw - S(4));
			int ly = (pt.Y > mapBox.Y + mapBox.Height * 0.52f) ? (int)(pt.Y - pr - lh - S(4)) : (int)(pt.Y + pr + S(4));
			ly = Math.Clamp(ly, _headerPill.Bottom + S(2), mapBox.Bottom - lh);
			Rectangle pill = new Rectangle(lx, ly, lw, lh);
			using GraphicsPath pp = RoundedRect(pill, S(5));
			using SolidBrush pbg = new SolidBrush(Color.FromArgb(238, 13, 15, 22));
			using Pen ppen = new Pen(Color.FromArgb(185, mc), 1.15f);
			using SolidBrush pfg = new SolidBrush(mc);
			g.FillPath(pbg, pp);
			g.DrawPath(ppen, pp);
			g.DrawString(txt, pinFont, pfg, pill, sfCenter);
		}
	}

	internal static PointF? ResolveSeedEntrance(VectorLayoutSeed seed, LayoutVariant? fallbackVariant)
	{
		if (seed.Entrance.HasValue) return seed.Entrance.Value;
		if (seed.Outers.Count == 0) return fallbackVariant != null ? new PointF(fallbackVariant.EntranceX, fallbackVariant.EntranceY) : null;

		// Pick the actual perimeter vertex on the walkable polygon farthest from the primary exit pin
		// (or nearest to the fallback variant's entrance when there are no pins)
		PointF best = seed.Outers[0][0];
		if (seed.Pins.Count > 0)
		{
			LayoutMarker exit = seed.Pins[0];
			float bestDistSq = -1f;
			foreach (PointF[] poly in seed.Outers)
			{
				foreach (PointF p in poly)
				{
					float dx = p.X - exit.X;
					float dy = p.Y - exit.Y;
					float d2 = dx * dx + dy * dy;
					if (d2 > bestDistSq) { bestDistSq = d2; best = p; }
				}
			}
			return best;
		}
		if (fallbackVariant != null)
		{
			float bestDistSq = float.MaxValue;
			foreach (PointF[] poly in seed.Outers)
			{
				foreach (PointF p in poly)
				{
					float dx = p.X - fallbackVariant.EntranceX;
					float dy = p.Y - fallbackVariant.EntranceY;
					float d2 = dx * dx + dy * dy;
					if (d2 < bestDistSq) { bestDistSq = d2; best = p; }
				}
			}
			return best;
		}
		return best;
	}

	private void DrawMicroBtn(Graphics g, Rectangle r, string text, bool hover, bool active, Font font, StringFormat sf)
	{
		Color accent = Color.FromArgb(244, 200, 108);
		using GraphicsPath p = RoundedRect(r, S(5));
		using SolidBrush bg = new SolidBrush(hover ? Color.FromArgb(240, 44, 38, 26) : Color.FromArgb(232, 16, 18, 26));
		using Pen pen = new Pen(hover || active ? Color.FromArgb(190, accent) : Color.FromArgb(85, 255, 255, 255), 1f);
		using SolidBrush fg = new SolidBrush(hover || active ? accent : Color.FromArgb(200, 206, 220));
		g.FillPath(bg, p);
		g.DrawPath(pen, p);
		g.DrawString(text, font, fg, r, sf);
	}

	private static PointF ShortenEnd(PointF a, PointF b, float shortenBy)
	{
		float dx = b.X - a.X;
		float dy = b.Y - a.Y;
		float len = MathF.Sqrt(dx * dx + dy * dy);
		if (len <= shortenBy + 2f) return b;
		float t = (len - shortenBy) / len;
		return new PointF(a.X + dx * t, a.Y + dy * t);
	}

	private static Color MarkerColor(string kind) => kind switch
	{
		"passive" => Color.FromArgb(246, 205, 116),
		"spirit" => Color.FromArgb(124, 218, 255),
		"bonus" => Color.FromArgb(90, 216, 142),
		"trial" => Color.FromArgb(248, 154, 92),
		"waypoint" => Color.FromArgb(156, 186, 255),
		_ => Color.FromArgb(248, 154, 92)
	};

	private static GraphicsPath RoundedRect(Rectangle r, int radius)
	{
		int d = Math.Max(2, radius * 2);
		GraphicsPath p = new GraphicsPath();
		p.AddArc(r.X, r.Y, d, d, 180, 90);
		p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
		p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		p.CloseFigure();
		return p;
	}
}
