using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Wraeclast.App.Windows;

internal sealed record CampaignHudStep(
	string Id,
	string ActId,
	string ActName,
	string Kind,
	string Title,
	string? Zone,
	string? Npc,
	string? Reward,
	string Action,
	bool IsCurrentZone);

internal sealed record CampaignHudSnapshot(
	string GameLabel,
	string ActId,
	string ActName,
	string? LiveArea,
	int ActDone,
	int ActTotal,
	string ProgressLine,
	bool ZoneHintsActive,
	IReadOnlyList<CampaignHudStep> Steps);

internal sealed class CampaignHudForm : Form
{
	private sealed record HitButton(string StepId, Rectangle Bounds);

	private sealed record MeasuredCard(
		CampaignHudStep Step,
		bool ShowActDivider,
		int Height,
		int ActBadgeWidth,
		int TitleHeight,
		int PillWidth,
		int PillHeight,
		int MetaHeight,
		int ActionHeight);

	private CampaignHudSnapshot? _snapshot;
	private readonly List<MeasuredCard> _cards = new List<MeasuredCard>();
	private readonly List<HitButton> _checkButtons = new List<HitButton>();
	private readonly List<HitButton> _skipButtons = new List<HitButton>();
	private Rectangle _closeBounds;
	private string? _hoverCheckId;
	private string? _hoverSkipId;
	private bool _hoverClose;
	private bool _dragging;
	private Point _dragStartScreen;
	private Point _dragStartLocation;

	public event Action<string>? StepCompleted;

	public event Action<string>? StepSkipped;

	public event Action? HideRequested;

	public event Action<Point>? PositionChanged;

	public Rectangle CurrentBounds => Visible && !IsDisposed ? Bounds : Rectangle.Empty;

	protected override bool ShowWithoutActivation => true;

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams cp = base.CreateParams;
			// WS_EX_TOPMOST (0x08) | WS_EX_TOOLWINDOW (0x80) | WS_EX_NOACTIVATE (0x08000000)
			cp.ExStyle |= 0x08000088;
			return cp;
		}
	}

	private float ScaleFactor => Math.Max(1f, DeviceDpi / 96f);

	private int S(float px) => (int)Math.Round(px * ScaleFactor);

	private Font MakeFont(float px, FontStyle style = FontStyle.Regular)
		=> new Font("Segoe UI", px * ScaleFactor, style, GraphicsUnit.Pixel);

	public CampaignHudForm()
	{
		FormBorderStyle = FormBorderStyle.None;
		ShowInTaskbar = false;
		TopMost = true;
		StartPosition = FormStartPosition.Manual;
		BackColor = Color.FromArgb(14, 15, 22);
		Opacity = 0.78;
		DoubleBuffered = true;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
		Size = new Size(S(304), S(128));
	}

	public void ApplyOpacity(int percent)
	{
		double op = Math.Clamp(percent, 35, 100) / 100.0;
		if (Math.Abs(Opacity - op) > 0.005)
		{
			Opacity = op;
		}
	}

	public void ApplyLocation(int x, int y)
	{
		Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
		bool visibleOnAny = false;
		foreach (Screen scr in Screen.AllScreens)
		{
			if (scr.WorkingArea.Contains(x + 40, y + 20))
			{
				visibleOnAny = true;
				break;
			}
		}
		if (!visibleOnAny)
		{
			x = area.Left + 24;
			y = area.Top + 90;
		}
		Location = new Point(x, y);
	}

	public void UpdateSnapshot(CampaignHudSnapshot snapshot)
	{
		_snapshot = snapshot;
		RecalcLayout();
		if (!Visible)
		{
			Show();
		}
		Invalidate();
	}

	protected override void OnDpiChanged(DpiChangedEventArgs e)
	{
		base.OnDpiChanged(e);
		RecalcLayout();
		Invalidate();
	}

	private void RecalcLayout()
	{
		_cards.Clear();
		if (_snapshot == null) return;

		int hudW = S(304);
		int pad = S(8);
		int headerH = S(28);
		int liveH = !string.IsNullOrWhiteSpace(_snapshot.LiveArea) ? S(18) : 0;
		int footerH = S(23);
		int cardGap = S(5);
		int dividerH = S(17);
		int cardPadY = S(6);
		int cardInnerW = hudW - pad * 2 - S(12);
		int buttonsW = S(19) * 2 + S(4) + S(6);

		int y = headerH + S(5) + liveH;

		using Graphics g = CreateGraphics();
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
		using Font titleFont = MakeFont(11f, FontStyle.Bold);
		using Font actTagFont = MakeFont(9f, FontStyle.Bold);
		using Font pillFont = MakeFont(9.5f, FontStyle.Bold);
		using Font metaFont = MakeFont(9.8f, FontStyle.Regular);
		using Font bodyFont = MakeFont(10.2f, FontStyle.Regular);
		using StringFormat wrapFmt = new StringFormat(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord };

		if (_snapshot.Steps.Count == 0)
		{
			y += S(34);
		}
		else
		{
			string? prevActId = _snapshot.ActId;
			for (int i = 0; i < _snapshot.Steps.Count; i++)
			{
				CampaignHudStep step = _snapshot.Steps[i];
				bool showDiv = i > 0 && step.ActId != prevActId;
				prevActId = step.ActId;
				if (showDiv)
				{
					y += dividerH;
				}

				string shortAct = ShortActTag(step.ActId, step.ActName);
				SizeF actSz = g.MeasureString(shortAct, actTagFont);
				int actBadgeW = (int)Math.Ceiling(actSz.Width) + S(7);

				int titleW = Math.Max(S(80), cardInnerW - buttonsW - actBadgeW - S(5));
				int titleLineH = (int)Math.Ceiling(titleFont.GetHeight(g));
				SizeF titleSz = g.MeasureString(step.Title, titleFont, titleW, wrapFmt);
				int titleH = Math.Min(titleLineH * 2, Math.Max(titleLineH, (int)Math.Ceiling(titleSz.Height)));

				int pillW = 0;
				int pillH = 0;
				if (!string.IsNullOrWhiteSpace(step.Reward))
				{
					SizeF rsz = g.MeasureString(step.Reward, pillFont);
					pillW = Math.Min(cardInnerW, (int)Math.Ceiling(rsz.Width) + S(10));
					pillH = Math.Max(S(16), (int)Math.Ceiling(rsz.Height) + S(3));
				}

				string meta = BuildMeta(step);
				int metaH = 0;
				if (meta.Length > 0)
				{
					int metaLineH = (int)Math.Ceiling(metaFont.GetHeight(g));
					int availMetaW = (pillW > 0 && cardInnerW - pillW - S(6) >= S(95)) ? (cardInnerW - pillW - S(6)) : cardInnerW;
					SizeF msz = g.MeasureString(meta, metaFont, availMetaW, wrapFmt);
					metaH = Math.Min(metaLineH, Math.Max(metaLineH, (int)Math.Ceiling(msz.Height)));
				}

				int row2H;
				if (pillW > 0 && metaH > 0 && cardInnerW - pillW - S(6) >= S(95))
				{
					row2H = Math.Max(pillH, metaH) + S(3);
				}
				else
				{
					row2H = (pillH > 0 ? pillH + S(3) : 0) + (metaH > 0 ? metaH + S(3) : 0);
				}

				int bodyLineH = (int)Math.Ceiling(bodyFont.GetHeight(g));
				SizeF actTextSz = g.MeasureString(step.Action, bodyFont, cardInnerW, wrapFmt);
				int actH = Math.Min(bodyLineH * 2, Math.Max(bodyLineH, (int)Math.Ceiling(actTextSz.Height)));

				int cardH = cardPadY + titleH + S(3) + row2H + actH + cardPadY;
				_cards.Add(new MeasuredCard(step, showDiv, cardH, actBadgeW, titleH, pillW, pillH, metaH, actH));
				y += cardH + cardGap;
			}
		}

		int targetH = Math.Clamp(y + footerH, S(100), S(560));
		if (Width != hudW || Height != targetH)
		{
			Size = new Size(hudW, targetH);
			UpdateRoundedRegion();
		}
	}

	private static string BuildMeta(CampaignHudStep step)
	{
		if (!string.IsNullOrWhiteSpace(step.Npc) && !string.IsNullOrWhiteSpace(step.Zone))
		{
			return $"NPC: {step.Npc} · {step.Zone}";
		}
		if (!string.IsNullOrWhiteSpace(step.Npc)) return $"NPC: {step.Npc}";
		return step.Zone ?? string.Empty;
	}

	private static string ShortActTag(string actId, string actName)
	{
		if (actName.StartsWith("Interlude", StringComparison.OrdinalIgnoreCase)) return "INT";
		return $"A{actId}";
	}

	private void UpdateRoundedRegion()
	{
		if (Width <= 0 || Height <= 0) return;
		using GraphicsPath path = RoundedRect(new Rectangle(0, 0, Width, Height), S(9));
		Region?.Dispose();
		Region = new Region(path);
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		UpdateRoundedRegion();
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button != MouseButtons.Left) return;

		if (_closeBounds.Contains(e.Location))
		{
			HideRequested?.Invoke();
			return;
		}

		foreach (HitButton btn in _checkButtons)
		{
			if (btn.Bounds.Contains(e.Location))
			{
				StepCompleted?.Invoke(btn.StepId);
				return;
			}
		}

		foreach (HitButton btn in _skipButtons)
		{
			if (btn.Bounds.Contains(e.Location))
			{
				StepSkipped?.Invoke(btn.StepId);
				return;
			}
		}

		if (e.Y <= S(34))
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

		bool closeNow = _closeBounds.Contains(e.Location);
		string? checkNow = null;
		string? skipNow = null;
		foreach (HitButton btn in _checkButtons)
		{
			if (btn.Bounds.Contains(e.Location)) { checkNow = btn.StepId; break; }
		}
		if (checkNow == null)
		{
			foreach (HitButton btn in _skipButtons)
			{
				if (btn.Bounds.Contains(e.Location)) { skipNow = btn.StepId; break; }
			}
		}

		Cursor = (closeNow || checkNow != null || skipNow != null) ? Cursors.Hand : (e.Y <= S(34) ? Cursors.SizeAll : Cursors.Default);
		if (closeNow != _hoverClose || checkNow != _hoverCheckId || skipNow != _hoverSkipId)
		{
			_hoverClose = closeNow;
			_hoverCheckId = checkNow;
			_hoverSkipId = skipNow;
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
		if (_hoverClose || _hoverCheckId != null || _hoverSkipId != null)
		{
			_hoverClose = false;
			_hoverCheckId = null;
			_hoverSkipId = null;
			Invalidate();
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		_checkButtons.Clear();
		_skipButtons.Clear();
		if (_snapshot == null) return;

		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

		int pad = S(8);
		int headerH = S(28);
		int footerH = S(23);
		int cardGap = S(5);
		int dividerH = S(17);
		int cardPadY = S(6);

		Color headerActColor = ActColor(_snapshot.ActId);

		Rectangle full = new Rectangle(0, 0, Width - 1, Height - 1);
		using (GraphicsPath bgPath = RoundedRect(full, S(9)))
		using (LinearGradientBrush bgBrush = new LinearGradientBrush(full, Color.FromArgb(24, 26, 37), Color.FromArgb(12, 13, 19), 90f))
		using (LinearGradientBrush borderGrad = new LinearGradientBrush(full, Color.FromArgb(185, headerActColor), Color.FromArgb(75, 217, 174, 98), 90f))
		using (Pen borderPen = new Pen(borderGrad, 1.15f))
		{
			g.FillPath(bgBrush, bgPath);
			using (LinearGradientBrush spec = new LinearGradientBrush(new Rectangle(0, 0, Width, 2), Color.FromArgb(14, 255, 255, 255), Color.FromArgb(46, 255, 255, 255), 0f))
			{
				g.FillRectangle(spec, S(8), 1, Width - S(16), 1);
			}
			g.DrawPath(borderPen, bgPath);
		}

		Rectangle headerRect = new Rectangle(1, 1, Width - 3, headerH - 1);
		using (SolidBrush hdrBrush = new SolidBrush(Color.FromArgb(26, headerActColor)))
		{
			g.FillRectangle(hdrBrush, headerRect);
		}
		using (Pen divPen = new Pen(Color.FromArgb(40, 255, 255, 255)))
		{
			g.DrawLine(divPen, pad, headerH, Width - pad, headerH);
		}

		using Font hdrFont = MakeFont(11.5f, FontStyle.Bold);
		using Font iconFont = MakeFont(10f, FontStyle.Bold);
		using Font actTagFont = MakeFont(9f, FontStyle.Bold);
		using Font divFont = MakeFont(9.5f, FontStyle.Bold);
		using Font titleFont = MakeFont(11f, FontStyle.Bold);
		using Font pillFont = MakeFont(9.5f, FontStyle.Bold);
		using Font metaFont = MakeFont(9.8f, FontStyle.Regular);
		using Font bodyFont = MakeFont(10.2f, FontStyle.Regular);
		using Font footerFont = MakeFont(9.5f, FontStyle.Regular);

		using SolidBrush hdrColorBrush = new SolidBrush(headerActColor);
		using SolidBrush goldBrush = new SolidBrush(Color.FromArgb(244, 214, 153));
		using SolidBrush textBrush = new SolidBrush(Color.FromArgb(238, 240, 246));
		using SolidBrush mutedBrush = new SolidBrush(Color.FromArgb(168, 175, 192));
		using SolidBrush faintBrush = new SolidBrush(Color.FromArgb(132, 140, 158));
		using SolidBrush liveBrush = new SolidBrush(Color.FromArgb(90, 212, 137));

		using StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
		using StringFormat sfLeftCenter = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
		using StringFormat sfWrap = new StringFormat(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord };

		int hdrDot = S(6);
		g.FillEllipse(hdrColorBrush, pad, (headerH - hdrDot) / 2, hdrDot, hdrDot);
		string hdrTitle = $"{_snapshot.ActName}  ·  {_snapshot.ActDone}/{_snapshot.ActTotal}";
		g.DrawString(hdrTitle, hdrFont, hdrColorBrush, new RectangleF(pad + hdrDot + S(5), 0, Width - pad * 2 - S(32), headerH), sfLeftCenter);

		int closeSz = S(18);
		_closeBounds = new Rectangle(Width - pad - closeSz, (headerH - closeSz) / 2, closeSz, closeSz);
		if (_hoverClose)
		{
			using SolidBrush hoverB = new SolidBrush(Color.FromArgb(55, 240, 110, 110));
			using GraphicsPath cp = RoundedRect(_closeBounds, S(5));
			g.FillPath(hoverB, cp);
		}
		g.DrawString("✕", iconFont, _hoverClose ? textBrush : mutedBrush, _closeBounds, sfCenter);

		int y = headerH + S(5);

		if (!string.IsNullOrWhiteSpace(_snapshot.LiveArea))
		{
			int dotSz = S(5);
			g.FillEllipse(liveBrush, pad, y + (S(15) - dotSz) / 2, dotSz, dotSz);
			g.DrawString($"Zone: {_snapshot.LiveArea}", metaFont, liveBrush, new RectangleF(pad + dotSz + S(5), y, Width - pad * 2 - dotSz - S(5), S(15)), sfLeftCenter);
			y += S(18);
		}

		if (_cards.Count == 0)
		{
			g.DrawString("All campaign checkpoints completed!", titleFont, liveBrush, new RectangleF(pad, y + S(6), Width - pad * 2, S(20)), sfLeftCenter);
		}
		else
		{
			int btnSz = S(19);
			int btnGap = S(4);
			foreach (MeasuredCard mc in _cards)
			{
				CampaignHudStep step = mc.Step;
				Color actCol = ActColor(step.ActId);

				if (mc.ShowActDivider)
				{
					int midY = y + dividerH / 2 - S(1);
					string divLabel = $"Next: {step.ActName}";
					SizeF dsz = g.MeasureString(divLabel, divFont);
					using Pen dpen = new Pen(Color.FromArgb(100, actCol), 1f);
					using SolidBrush dbrush = new SolidBrush(actCol);
					g.DrawLine(dpen, pad, midY, pad + S(10), midY);
					g.DrawString(divLabel, divFont, dbrush, pad + S(14), y);
					int lineStart = pad + S(18) + (int)Math.Ceiling(dsz.Width);
					if (lineStart < Width - pad)
					{
						g.DrawLine(dpen, lineStart, midY, Width - pad, midY);
					}
					y += dividerH;
				}

				Rectangle card = new Rectangle(pad, y, Width - pad * 2, mc.Height);
				Color accent = AccentFor(step.Kind);

				using (GraphicsPath cp = RoundedRect(card, S(7)))
				using (SolidBrush cardBg = new SolidBrush(step.IsCurrentZone ? Color.FromArgb(32, 90, 212, 137) : Color.FromArgb(24, 26, 36)))
				using (Pen cardBorder = new Pen(step.IsCurrentZone ? Color.FromArgb(140, 90, 212, 137) : Color.FromArgb(55, actCol)))
				{
					g.FillPath(cardBg, cp);
					g.DrawPath(cardBorder, cp);
				}

				using (SolidBrush accBrush = new SolidBrush(accent))
				{
					g.FillRectangle(accBrush, card.X + 1, card.Y + S(5), S(2.5f), card.Height - S(10));
				}

				Rectangle checkRect = new Rectangle(card.Right - S(6) - btnSz, card.Y + cardPadY - S(1), btnSz, btnSz);
				Rectangle skipRect = new Rectangle(checkRect.Left - btnGap - btnSz, checkRect.Top, btnSz, btnSz);
				_checkButtons.Add(new HitButton(step.Id, checkRect));
				_skipButtons.Add(new HitButton(step.Id, skipRect));

				bool chkHover = _hoverCheckId == step.Id;
				using (GraphicsPath chkPath = RoundedRect(checkRect, S(5)))
				using (SolidBrush chkBg = new SolidBrush(chkHover ? Color.FromArgb(215, 90, 212, 137) : Color.FromArgb(30, 255, 255, 255)))
				using (Pen chkPen = new Pen(chkHover ? Color.FromArgb(90, 212, 137) : Color.FromArgb(70, 255, 255, 255)))
				using (SolidBrush chkFg = new SolidBrush(chkHover ? Color.FromArgb(14, 16, 20) : Color.FromArgb(195, 205, 220)))
				{
					g.FillPath(chkBg, chkPath);
					g.DrawPath(chkPen, chkPath);
					g.DrawString("✓", iconFont, chkFg, checkRect, sfCenter);
				}

				bool skipHover = _hoverSkipId == step.Id;
				using (GraphicsPath skipPath = RoundedRect(skipRect, S(5)))
				using (SolidBrush skipBg = new SolidBrush(skipHover ? Color.FromArgb(215, 244, 180, 92) : Color.FromArgb(20, 255, 255, 255)))
				using (Pen skipPen = new Pen(skipHover ? Color.FromArgb(244, 180, 92) : Color.FromArgb(50, 255, 255, 255)))
				using (SolidBrush skipFg = new SolidBrush(skipHover ? Color.FromArgb(18, 15, 10) : Color.FromArgb(165, 172, 190)))
				{
					g.FillPath(skipBg, skipPath);
					g.DrawPath(skipPen, skipPath);
					g.DrawString("»", iconFont, skipFg, skipRect, sfCenter);
				}

				int innerX = card.X + S(8);
				int innerW = card.Width - S(12);
				int cy = card.Y + cardPadY;

				string shortAct = ShortActTag(step.ActId, step.ActName);
				Rectangle actBadge = new Rectangle(innerX, cy, mc.ActBadgeWidth, S(14));
				using (GraphicsPath abp = RoundedRect(actBadge, S(4)))
				using (SolidBrush abBg = new SolidBrush(Color.FromArgb(44, actCol)))
				using (Pen abPen = new Pen(Color.FromArgb(125, actCol), 1f))
				using (SolidBrush abFg = new SolidBrush(actCol))
				{
					g.FillPath(abBg, abp);
					g.DrawPath(abPen, abp);
					g.DrawString(shortAct, actTagFont, abFg, actBadge, sfCenter);
				}

				int titleX = actBadge.Right + S(5);
				int titleW = Math.Max(S(60), skipRect.Left - S(5) - titleX);
				g.DrawString(step.Title, titleFont, textBrush, new RectangleF(titleX, cy, titleW, mc.TitleHeight + S(2)), sfWrap);
				cy += mc.TitleHeight + S(3);

				string meta = BuildMeta(step);
				bool sideBySide = mc.PillWidth > 0 && mc.MetaHeight > 0 && innerW - mc.PillWidth - S(6) >= S(95);

				if (mc.PillWidth > 0 && !string.IsNullOrWhiteSpace(step.Reward))
				{
					Rectangle pill = new Rectangle(innerX, cy, mc.PillWidth, mc.PillHeight);
					using GraphicsPath pp = RoundedRect(pill, S(4));
					using SolidBrush pbg = new SolidBrush(Color.FromArgb(42, accent));
					using Pen ppen = new Pen(Color.FromArgb(95, accent), 1f);
					using SolidBrush pfg = new SolidBrush(accent);
					g.FillPath(pbg, pp);
					g.DrawPath(ppen, pp);
					g.DrawString(step.Reward, pillFont, pfg, pill, sfCenter);

					if (sideBySide)
					{
						int mx = pill.Right + S(6);
						int mw = innerX + innerW - mx;
						g.DrawString(meta, metaFont, step.IsCurrentZone ? liveBrush : goldBrush, new RectangleF(mx, cy + Math.Max(0, (mc.PillHeight - mc.MetaHeight) / 2), mw, mc.MetaHeight + S(2)), sfLeftCenter);
						cy += Math.Max(mc.PillHeight, mc.MetaHeight) + S(3);
					}
					else
					{
						cy += mc.PillHeight + S(3);
						if (meta.Length > 0)
						{
							g.DrawString(meta, metaFont, step.IsCurrentZone ? liveBrush : goldBrush, new RectangleF(innerX, cy, innerW, mc.MetaHeight + S(2)), sfLeftCenter);
							cy += mc.MetaHeight + S(3);
						}
					}
				}
				else if (meta.Length > 0)
				{
					g.DrawString(meta, metaFont, step.IsCurrentZone ? liveBrush : goldBrush, new RectangleF(innerX, cy, innerW, mc.MetaHeight + S(2)), sfLeftCenter);
					cy += mc.MetaHeight + S(3);
				}

				g.DrawString(step.Action, bodyFont, mutedBrush, new RectangleF(innerX, cy, innerW, mc.ActionHeight + S(2)), sfWrap);

				y += mc.Height + cardGap;
			}
		}

		int footerTop = Height - footerH;
		using (Pen fdiv = new Pen(Color.FromArgb(28, 255, 255, 255)))
		{
			g.DrawLine(fdiv, pad, footerTop, Width - pad, footerTop);
		}
		string footerText = _hoverSkipId != null
			? "» Skip step (does not count rewards)"
			: (_hoverCheckId != null ? "✓ Mark step as completed" : _snapshot.ProgressLine);
		g.DrawString(footerText, footerFont, (_hoverSkipId != null || _hoverCheckId != null) ? goldBrush : faintBrush, new RectangleF(pad, footerTop, Width - pad * 2, footerH - S(1)), sfLeftCenter);
	}

	internal static Color ActColor(string actId) => actId switch
	{
		"1" => Color.FromArgb(90, 212, 137),
		"2" => Color.FromArgb(244, 200, 108),
		"3" => Color.FromArgb(86, 212, 232),
		"4" => Color.FromArgb(182, 140, 255),
		"5" => Color.FromArgb(242, 123, 155),
		"6" => Color.FromArgb(156, 232, 107),
		"7" => Color.FromArgb(255, 149, 102),
		"8" => Color.FromArgb(120, 184, 255),
		"9" => Color.FromArgb(228, 137, 255),
		"10" => Color.FromArgb(255, 230, 148),
		_ => Color.FromArgb(217, 174, 98)
	};

	private static Color AccentFor(string kind) => kind switch
	{
		"passive" => Color.FromArgb(244, 200, 108),
		"spirit" => Color.FromArgb(132, 212, 255),
		"bonus" => Color.FromArgb(90, 212, 137),
		"trial" => Color.FromArgb(245, 146, 86),
		_ => Color.FromArgb(164, 174, 198)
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
