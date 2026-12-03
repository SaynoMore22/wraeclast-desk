using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Wraeclast.App.Ancients;

internal sealed record OverlayPriceRow(int CenterY, string Name, string PriceText, bool HasPrice, bool HighValue);

internal sealed record RumourEntry(string Rumor, string MapType, string Mods, string Rating);

internal sealed record OverlayRumourRow(string OcrName, RumourEntry? Entry);

internal abstract class ClickThroughOverlayForm : Form
{
	private static readonly Color KeyColor = Color.FromArgb(1, 2, 3);

	protected override bool ShowWithoutActivation => true;

	protected float ScaleFactor => Math.Max(1f, DeviceDpi / 96f);

	protected int S(float px) => (int)Math.Round(px * ScaleFactor);

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams cp = base.CreateParams;
			cp.ExStyle |= 0x80 | 0x20 | 0x80000 | 0x08000000; // ToolWindow | Transparent | Layered | NoActivate
			return cp;
		}
	}

	protected ClickThroughOverlayForm()
	{
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		ShowInTaskbar = false;
		TopMost = true;
		DoubleBuffered = true;
		BackColor = KeyColor;
		TransparencyKey = KeyColor;
	}

	protected static GraphicsPath RoundedRect(Rectangle r, int radius)
	{
		int d = Math.Max(2, radius * 2);
		GraphicsPath path = new GraphicsPath();
		path.AddArc(r.X, r.Y, d, d, 180, 90);
		path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
		path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		path.CloseFigure();
		return path;
	}
}

internal sealed class PriceListOverlayForm : ClickThroughOverlayForm
{
	private IReadOnlyList<OverlayPriceRow> _rows = Array.Empty<OverlayPriceRow>();
	private Rectangle _scanRegion;
	private int _xOffset = 12;
	private bool _debug;

	public void UpdateData(Rectangle scanRegion, int xOffset, IReadOnlyList<OverlayPriceRow> rows, bool debug)
	{
		if (scanRegion.Width <= 0 || scanRegion.Height <= 0 || (rows.Count == 0 && !debug))
		{
			_scanRegion = scanRegion;
			_rows = rows;
			if (Visible) Hide();
			return;
		}
		if (Visible && _scanRegion == scanRegion && _xOffset == xOffset && _debug == debug && RowsEqual(_rows, rows))
		{
			return;
		}
		_scanRegion = scanRegion;
		_xOffset = xOffset;
		_rows = rows;
		_debug = debug;
		int extraW = S(260) + Math.Max(0, xOffset);
		Rectangle target = new Rectangle(scanRegion.X, scanRegion.Y, scanRegion.Width + extraW, scanRegion.Height);
		if (Bounds != target) Bounds = target;
		if (!Visible) Show();
		Invalidate();
	}

	private static bool RowsEqual(IReadOnlyList<OverlayPriceRow> a, IReadOnlyList<OverlayPriceRow> b)
	{
		if (a.Count != b.Count) return false;
		for (int i = 0; i < a.Count; i++)
		{
			if (a[i] != b[i]) return false;
		}
		return true;
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

		if (_debug && _scanRegion.Width > 0)
		{
			using Pen dbg = new Pen(Color.FromArgb(200, 90, 212, 137), 1.5f) { DashStyle = DashStyle.Dash };
			g.DrawRectangle(dbg, 0, 0, _scanRegion.Width - 1, _scanRegion.Height - 1);
		}

		using Font font = new Font("Consolas", 12.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
		using SolidBrush goldText = new SolidBrush(Color.FromArgb(250, 222, 158));
		using SolidBrush normalText = new SolidBrush(Color.FromArgb(238, 240, 246));
		using SolidBrush mutedText = new SolidBrush(Color.FromArgb(148, 152, 166));
		using StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

		int baseX = _scanRegion.Width + _xOffset;
		foreach (OverlayPriceRow row in _rows)
		{
			string label = row.HasPrice ? row.PriceText : "?";
			SizeF sz = g.MeasureString(label, font);
			int pillW = (int)Math.Ceiling(sz.Width) + S(20);
			int pillH = (int)Math.Ceiling(sz.Height) + S(9);
			int y = Math.Clamp(row.CenterY - pillH / 2, 2, Math.Max(2, Height - pillH - 2));
			Rectangle pill = new Rectangle(baseX, y, pillW, pillH);
			Color accent = row.HighValue ? Color.FromArgb(244, 200, 108) : (row.HasPrice ? Color.FromArgb(142, 152, 176) : Color.FromArgb(90, 94, 108));
			using GraphicsPath path = RoundedRect(pill, S(7));
			using LinearGradientBrush bg = new LinearGradientBrush(pill,
				row.HighValue ? Color.FromArgb(246, 34, 28, 20) : Color.FromArgb(242, 24, 27, 38),
				Color.FromArgb(246, 12, 14, 20), 90f);
			using LinearGradientBrush borderGrad = new LinearGradientBrush(pill,
				Color.FromArgb(row.HighValue ? 235 : 135, accent),
				Color.FromArgb(row.HighValue ? 115 : 55, accent), 90f);
			using Pen borderPen = new Pen(borderGrad, row.HighValue ? 1.35f : 1.1f);
			g.FillPath(bg, path);
			if (row.HighValue)
			{
				using SolidBrush accBar = new SolidBrush(accent);
				g.FillRectangle(accBar, pill.X + 1, pill.Y + S(5), S(3), pill.Height - S(10));
			}
			g.DrawPath(borderPen, path);
			g.DrawString(label, font, row.HighValue ? goldText : (row.HasPrice ? normalText : mutedText), pill, sfCenter);
		}
	}
}

internal sealed class RumourOverlayForm : ClickThroughOverlayForm
{
	private IReadOnlyList<OverlayRumourRow> _rows = Array.Empty<OverlayRumourRow>();
	private Rectangle _lastPanelBounds;

	public void UpdateData(Rectangle panelBounds, IReadOnlyList<OverlayRumourRow> rows)
	{
		if (rows.Count == 0 || panelBounds.IsEmpty)
		{
			_rows = rows;
			_lastPanelBounds = Rectangle.Empty;
			if (Visible) Hide();
			return;
		}
		if (Visible && _lastPanelBounds == panelBounds && RumoursEqual(_rows, rows))
		{
			return;
		}
		_rows = rows;
		_lastPanelBounds = panelBounds;
		int w = S(340);
		int h = S(40) + rows.Count * S(52) + S(10);
		Rectangle screen = Screen.FromRectangle(panelBounds).WorkingArea;
		int gap = S(14);
		int x = (panelBounds.Right + gap + w <= screen.Right) ? (panelBounds.Right + gap) : Math.Max(screen.Left + 8, panelBounds.Left - w - gap);
		int y = Math.Clamp(panelBounds.Top, screen.Top + 8, Math.Max(screen.Top + 8, screen.Bottom - h - 8));
		Rectangle target = new Rectangle(x, y, w, h);
		if (Bounds != target) Bounds = target;
		if (!Visible) Show();
		Invalidate();
	}

	private static bool RumoursEqual(IReadOnlyList<OverlayRumourRow> a, IReadOnlyList<OverlayRumourRow> b)
	{
		if (a.Count != b.Count) return false;
		for (int i = 0; i < a.Count; i++)
		{
			if (a[i] != b[i]) return false;
		}
		return true;
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (_rows.Count == 0) return;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

		Rectangle card = new Rectangle(1, 1, Width - 3, Height - 3);
		using GraphicsPath cardPath = RoundedRect(card, S(10));
		using SolidBrush cardBg = new SolidBrush(Color.FromArgb(242, 14, 15, 21));
		using Pen cardBorder = new Pen(Color.FromArgb(190, 217, 174, 98), 1.2f);
		g.FillPath(cardBg, cardPath);
		g.DrawPath(cardBorder, cardPath);

		using Font headFont = new Font("Segoe UI", 13f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
		using Font nameFont = new Font("Segoe UI", 12.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
		using Font subFont = new Font("Segoe UI", 11.5f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
		using Font badgeFont = new Font("Consolas", 12f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
		using SolidBrush gold = new SolidBrush(Color.FromArgb(244, 214, 153));
		using SolidBrush text = new SolidBrush(Color.FromArgb(240, 238, 232));
		using SolidBrush muted = new SolidBrush(Color.FromArgb(160, 158, 170));
		using Pen sep = new Pen(Color.FromArgb(40, 255, 255, 255), 1f);
		using StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
		using StringFormat sfLine = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

		int pad = S(12);
		int headerH = S(36);
		g.DrawString("Island Rumours · Atlas", headFont, gold, new RectangleF(pad, S(9), Width - pad * 2, S(22)), sfLine);
		g.DrawLine(sep, pad, headerH, Width - pad, headerH);

		int y = headerH + S(6);
		int rowH = S(52);
		int badgeW = S(42);
		int badgeH = S(26);
		int textX = pad + badgeW + S(10);
		int textW = Width - textX - pad;

		foreach (OverlayRumourRow r in _rows)
		{
			string rating = r.Entry?.Rating ?? "?";
			Color tierColor = TierColor(rating);
			Rectangle badge = new Rectangle(pad, y + S(6), badgeW, badgeH);
			using (GraphicsPath bp = RoundedRect(badge, S(6)))
			using (SolidBrush bb = new SolidBrush(Color.FromArgb(42, tierColor)))
			using (Pen bpen = new Pen(Color.FromArgb(150, tierColor), 1f))
			using (SolidBrush bt = new SolidBrush(tierColor))
			{
				g.FillPath(bb, bp);
				g.DrawPath(bpen, bp);
				string shortRating = rating.Split(' ', '(')[0];
				g.DrawString(shortRating, badgeFont, bt, badge, sfCenter);
			}
			string title = r.Entry != null
				? (string.IsNullOrEmpty(r.Entry.MapType) ? r.Entry.Rumor : $"{r.Entry.MapType} ({r.Entry.Rumor})")
				: r.OcrName;
			string mods = r.Entry?.Mods ?? "Unknown rumour";
			g.DrawString(title, nameFont, text, new RectangleF(textX, y + S(3), textW, S(21)), sfLine);
			g.DrawString(mods, subFont, muted, new RectangleF(textX, y + S(25), textW, S(20)), sfLine);
			y += rowH;
		}
	}

	private static Color TierColor(string rating)
	{
		string u = rating.Trim().ToUpperInvariant();
		if (u.StartsWith("S")) return Color.FromArgb(244, 214, 153);
		if (u.StartsWith("A")) return Color.FromArgb(90, 212, 137);
		if (u.StartsWith("B")) return Color.FromArgb(125, 180, 255);
		if (u.StartsWith("C")) return Color.FromArgb(180, 178, 190);
		return Color.FromArgb(240, 110, 110);
	}
}
