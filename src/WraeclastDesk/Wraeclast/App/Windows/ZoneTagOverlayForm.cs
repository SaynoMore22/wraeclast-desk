using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Wraeclast.App.Ancients;

namespace Wraeclast.App.Windows;

internal sealed record ZoneTagBadge(string Kind, string Reward, string ShortTitle, bool Completed);

internal sealed record ZoneTagAnchor(Rectangle ScreenLabelBounds, string ActName, string ActId, IReadOnlyList<ZoneTagBadge> Badges);

internal sealed class ZoneTagOverlayForm : ClickThroughOverlayForm
{
	private IReadOnlyList<ZoneTagAnchor> _anchors = Array.Empty<ZoneTagAnchor>();
	private Rectangle _screenBounds;

	public ZoneTagOverlayForm()
	{
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
	}

	public void UpdateTags(Rectangle screenBounds, IReadOnlyList<ZoneTagAnchor> anchors)
	{
		if (anchors.Count == 0 || screenBounds.Width <= 0 || screenBounds.Height <= 0)
		{
			_anchors = anchors;
			_screenBounds = screenBounds;
			if (Visible) Hide();
			return;
		}
		if (Visible && _screenBounds == screenBounds && AnchorsEqual(_anchors, anchors))
		{
			return;
		}
		_anchors = anchors;
		_screenBounds = screenBounds;
		if (Bounds != screenBounds)
		{
			Bounds = screenBounds;
		}
		if (!Visible)
		{
			Show();
		}
		Invalidate();
	}

	private static bool AnchorsEqual(IReadOnlyList<ZoneTagAnchor> a, IReadOnlyList<ZoneTagAnchor> b)
	{
		if (a.Count != b.Count) return false;
		for (int i = 0; i < a.Count; i++)
		{
			if (Math.Abs(a[i].ScreenLabelBounds.X - b[i].ScreenLabelBounds.X) > 2
				|| Math.Abs(a[i].ScreenLabelBounds.Y - b[i].ScreenLabelBounds.Y) > 2
				|| a[i].Badges.Count != b[i].Badges.Count)
			{
				return false;
			}
			for (int j = 0; j < a[i].Badges.Count; j++)
			{
				if (a[i].Badges[j] != b[i].Badges[j]) return false;
			}
		}
		return true;
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (_anchors.Count == 0) return;

		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

		using Font rewardFont = new Font("Segoe UI", 12.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
		using Font subFont = new Font("Segoe UI", 11.5f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
		using Font actFont = new Font("Segoe UI", 10f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
		using StringFormat sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
		using StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

		int pillGap = S(5);
		int pillH = S(30);
		int caretH = S(6);
		int iconBox = S(20);
		int padL = S(7);
		int padR = S(11);

		foreach (ZoneTagAnchor anchor in _anchors)
		{
			int totalH = anchor.Badges.Count * pillH + Math.Max(0, anchor.Badges.Count - 1) * pillGap;
			int labelCenterX = (anchor.ScreenLabelBounds.Left + anchor.ScreenLabelBounds.Right) / 2 - _screenBounds.X;

			bool above = true;
			int startY = anchor.ScreenLabelBounds.Top - _screenBounds.Y - totalH - caretH - S(5);
			if (startY < S(8))
			{
				above = false;
				startY = anchor.ScreenLabelBounds.Bottom - _screenBounds.Y + caretH + S(5);
			}
			startY = Math.Clamp(startY, S(8), Math.Max(S(8), Height - totalH - caretH - S(8)));

			int cy = startY;
			for (int idx = 0; idx < anchor.Badges.Count; idx++)
			{
				ZoneTagBadge b = anchor.Badges[idx];
				bool isDone = b.Completed;
				Color accent = isDone ? Color.FromArgb(92, 214, 142) : KindColor(b.Kind);
				Color bgTop = isDone ? Color.FromArgb(242, 18, 26, 24) : Color.FromArgb(246, 26, 29, 42);
				Color bgBot = isDone ? Color.FromArgb(242, 11, 16, 15) : Color.FromArgb(246, 13, 15, 22);

				string mainText = b.Reward;
				string extraText = string.IsNullOrWhiteSpace(b.ShortTitle) ? "" : b.ShortTitle;

				SizeF mainSz = g.MeasureString(mainText, rewardFont);
				SizeF extraSz = extraText.Length > 0 ? g.MeasureString(extraText, subFont) : SizeF.Empty;

				int rewardChipW = (int)Math.Ceiling(mainSz.Width) + S(12);
				int sepW = extraText.Length > 0 ? S(8) : 0;
				int w = padL + iconBox + S(7) + rewardChipW + sepW + (extraText.Length > 0 ? (int)Math.Ceiling(extraSz.Width) + S(4) : 0) + padR;

				int drawX = Math.Clamp(labelCenterX - w / 2, S(8), Math.Max(S(8), Width - w - S(8)));
				Rectangle pill = new Rectangle(drawX, cy, w, pillH);

				bool drawCaret = (above && idx == anchor.Badges.Count - 1) || (!above && idx == 0);
				int caretX = Math.Clamp(labelCenterX, pill.Left + S(16), pill.Right - S(16));

				// Main dark-fantasy gradient card
				using (GraphicsPath path = RoundedRect(pill, S(8)))
				using (LinearGradientBrush bgBrush = new LinearGradientBrush(pill, bgTop, bgBot, 90f))
				{
					g.FillPath(bgBrush, path);

					// Soft horizontal accent glow wash on the left side (using Save/Restore avoids native Region leaks)
					Rectangle glowRect = new Rectangle(pill.X, pill.Y, Math.Min(pill.Width, S(130)), pill.Height);
					using (LinearGradientBrush glowBrush = new LinearGradientBrush(glowRect, Color.FromArgb(isDone ? 36 : 56, accent), Color.FromArgb(0, accent), 0f))
					{
						GraphicsState saved = g.Save();
						g.SetClip(path, CombineMode.Intersect);
						g.FillRectangle(glowBrush, glowRect);

						// Subtle top glass specular highlight
						using (LinearGradientBrush specBrush = new LinearGradientBrush(new Rectangle(pill.X, pill.Y, pill.Width, S(2)),
							Color.FromArgb(15, 255, 255, 255), Color.FromArgb(52, 255, 255, 255), 0f))
						{
							g.FillRectangle(specBrush, pill.X + S(6), pill.Y + 1, pill.Width - S(12), 1);
						}
						g.Restore(saved);
					}

					// Crisp gradient outer border (brighter at top, deeper at bottom)
					using (LinearGradientBrush borderGrad = new LinearGradientBrush(pill,
						Color.FromArgb(isDone ? 165 : 235, accent),
						Color.FromArgb(isDone ? 70 : 115, accent), 90f))
					using (Pen borderPen = new Pen(borderGrad, 1.35f))
					{
						g.DrawPath(borderPen, path);
					}
				}

				// Pointer caret anchored directly toward the zone plaque
				if (drawCaret)
				{
					Point[] tri = above
						? new[]
						{
							new Point(caretX - S(6), pill.Bottom - 1),
							new Point(caretX + S(6), pill.Bottom - 1),
							new Point(caretX, pill.Bottom + caretH)
						}
						: new[]
						{
							new Point(caretX - S(6), pill.Top + 1),
							new Point(caretX + S(6), pill.Top + 1),
							new Point(caretX, pill.Top - caretH)
						};
					using SolidBrush caretBg = new SolidBrush(above ? bgBot : bgTop);
					using Pen caretPen = new Pen(Color.FromArgb(isDone ? 120 : 195, accent), 1.25f);
					g.FillPolygon(caretBg, tri);
					g.DrawLine(caretPen, tri[0], tri[2]);
					g.DrawLine(caretPen, tri[1], tri[2]);
				}

				// Left icon emblem circle
				Rectangle iconRect = new Rectangle(pill.X + padL, pill.Y + (pillH - iconBox) / 2, iconBox, iconBox);
				DrawKindEmblem(g, iconRect, b.Kind, isDone, accent);

				// Tinted reward capsule
				int chipX = iconRect.Right + S(7);
				int chipH = S(20);
				Rectangle chipRect = new Rectangle(chipX, pill.Y + (pillH - chipH) / 2, rewardChipW, chipH);
				using (GraphicsPath chipPath = RoundedRect(chipRect, S(5)))
				using (SolidBrush chipBg = new SolidBrush(Color.FromArgb(isDone ? 30 : 42, accent)))
				using (Pen chipPen = new Pen(Color.FromArgb(isDone ? 70 : 105, accent), 1f))
				using (SolidBrush accText = new SolidBrush(isDone ? Color.FromArgb(140, 232, 178) : accent))
				{
					g.FillPath(chipBg, chipPath);
					g.DrawPath(chipPen, chipPath);
					g.DrawString(mainText, rewardFont, accText, chipRect, sfCenter);
				}

				// Boss / objective name
				if (extraText.Length > 0)
				{
					using SolidBrush subBrush = new SolidBrush(isDone ? Color.FromArgb(165, 185, 175) : Color.FromArgb(236, 238, 246));
					g.DrawString(extraText, subFont, subBrush, new RectangleF(chipRect.Right + sepW, pill.Y, extraSz.Width + S(6), pillH), sfLeft);
				}

				cy += pillH + pillGap;
			}
		}
	}

	private void DrawKindEmblem(Graphics g, Rectangle r, string kind, bool isDone, Color accent)
	{
		using (SolidBrush circleBg = new SolidBrush(Color.FromArgb(isDone ? 44 : 38, accent)))
		using (Pen circlePen = new Pen(Color.FromArgb(isDone ? 160 : 185, accent), 1.15f))
		{
			g.FillEllipse(circleBg, r);
			g.DrawEllipse(circlePen, r);
		}

		float cx = r.X + r.Width / 2f;
		float cy = r.Y + r.Height / 2f;
		float rad = r.Width * 0.28f;

		if (isDone)
		{
			using Pen checkPen = new Pen(accent, Math.Max(1.6f, 1.8f * ScaleFactor)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
			PointF[] pts =
			{
				new PointF(cx - rad * 0.9f, cy + rad * 0.05f),
				new PointF(cx - rad * 0.2f, cy + rad * 0.75f),
				new PointF(cx + rad * 0.95f, cy - rad * 0.65f)
			};
			g.DrawLines(checkPen, pts);
			return;
		}

		using SolidBrush fg = new SolidBrush(accent);
		switch (kind)
		{
			case "passive":
			{
				// 4-point passive skill star
				PointF[] star =
				{
					new PointF(cx, cy - rad * 1.15f),
					new PointF(cx + rad * 0.36f, cy - rad * 0.36f),
					new PointF(cx + rad * 1.15f, cy),
					new PointF(cx + rad * 0.36f, cy + rad * 0.36f),
					new PointF(cx, cy + rad * 1.15f),
					new PointF(cx - rad * 0.36f, cy + rad * 0.36f),
					new PointF(cx - rad * 1.15f, cy),
					new PointF(cx - rad * 0.36f, cy - rad * 0.36f)
				};
				g.FillPolygon(fg, star);
				break;
			}
			case "spirit":
			{
				// Radiant spirit diamond orb
				PointF[] diamond =
				{
					new PointF(cx, cy - rad * 1.15f),
					new PointF(cx + rad * 0.85f, cy),
					new PointF(cx, cy + rad * 1.15f),
					new PointF(cx - rad * 0.85f, cy)
				};
				g.FillPolygon(fg, diamond);
				using SolidBrush core = new SolidBrush(Color.FromArgb(220, 245, 255));
				g.FillEllipse(core, cx - rad * 0.32f, cy - rad * 0.32f, rad * 0.64f, rad * 0.64f);
				break;
			}
			case "trial":
			{
				// Ascendancy double chevron
				using Pen chev = new Pen(accent, Math.Max(1.5f, 1.6f * ScaleFactor)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
				g.DrawLines(chev, new[] { new PointF(cx - rad * 0.85f, cy + rad * 0.1f), new PointF(cx, cy - rad * 0.75f), new PointF(cx + rad * 0.85f, cy + rad * 0.1f) });
				g.DrawLines(chev, new[] { new PointF(cx - rad * 0.75f, cy + rad * 0.75f), new PointF(cx, cy), new PointF(cx + rad * 0.75f, cy + rad * 0.75f) });
				break;
			}
			default:
			{
				// Bonus crisp plus sign
				using Pen plus = new Pen(accent, Math.Max(1.6f, 1.8f * ScaleFactor)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
				g.DrawLine(plus, cx - rad * 0.85f, cy, cx + rad * 0.85f, cy);
				g.DrawLine(plus, cx, cy - rad * 0.85f, cx, cy + rad * 0.85f);
				break;
			}
		}
	}

	private static Color KindColor(string kind) => kind switch
	{
		"passive" => Color.FromArgb(246, 205, 116),
		"spirit" => Color.FromArgb(124, 218, 255),
		"bonus" => Color.FromArgb(90, 216, 142),
		"trial" => Color.FromArgb(248, 154, 92),
		_ => Color.FromArgb(182, 192, 212)
	};
}
