using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Wraeclast.App.Ancients;

internal sealed class RegionCalibrator : Form
{
	private static RegionCalibrator? _active;

	private readonly string _instruction;
	private Point _start;
	private Point _current;
	private bool _dragging;
	private Rectangle _selected;

	public Rectangle? ResultRect { get; private set; }

	private float ScaleFactor => Math.Max(1f, DeviceDpi / 96f);

	private int S(float px) => (int)Math.Round(px * ScaleFactor);

	private RegionCalibrator(string instruction, Rectangle? existing)
	{
		_instruction = instruction;
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		Bounds = SystemInformation.VirtualScreen;
		TopMost = true;
		ShowInTaskbar = false;
		DoubleBuffered = true;
		BackColor = Color.FromArgb(10, 11, 15);
		Opacity = 0.58;
		Cursor = Cursors.Cross;
		KeyPreview = true;
		if (existing.HasValue && existing.Value.Width > 10 && existing.Value.Height > 10)
		{
			Rectangle vs = SystemInformation.VirtualScreen;
			_selected = new Rectangle(existing.Value.X - vs.X, existing.Value.Y - vs.Y, existing.Value.Width, existing.Value.Height);
		}
	}

	public static new Rectangle? Capture(string instruction, Rectangle? existing = null)
	{
		// Pressing F4/F6 again while calibrator is open cancels it instead of stacking infinite windows
		if (_active != null && !_active.IsDisposed)
		{
			try
			{
				_active.ResultRect = null;
				_active.Close();
			}
			catch
			{
			}
			return null;
		}

		using RegionCalibrator dlg = new RegionCalibrator(instruction, existing);
		_active = dlg;
		try
		{
			dlg.ShowDialog();
			return dlg.ResultRect;
		}
		finally
		{
			if (ReferenceEquals(_active, dlg))
			{
				_active = null;
			}
		}
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button == MouseButtons.Left)
		{
			_dragging = true;
			_start = e.Location;
			_current = e.Location;
			_selected = Rectangle.Empty;
			Invalidate();
		}
		else if (e.Button == MouseButtons.Right)
		{
			ResultRect = null;
			Close();
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (_dragging)
		{
			_current = e.Location;
			_selected = Normalize(_start, _current);
			Invalidate();
		}
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		if (_dragging && e.Button == MouseButtons.Left)
		{
			_dragging = false;
			_selected = Normalize(_start, e.Location);
			Invalidate();
		}
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		if (e.KeyCode == Keys.Escape)
		{
			ResultRect = null;
			Close();
		}
		else if (e.KeyCode == Keys.Enter && _selected.Width > 12 && _selected.Height > 12)
		{
			Rectangle vs = SystemInformation.VirtualScreen;
			ResultRect = new Rectangle(_selected.X + vs.X, _selected.Y + vs.Y, _selected.Width, _selected.Height);
			Close();
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

		Rectangle primary = Screen.PrimaryScreen?.Bounds ?? Bounds;
		Rectangle vs = SystemInformation.VirtualScreen;
		int bw = Math.Min(primary.Width - S(40), S(680));
		int bh = S(68);
		int bx = primary.X - vs.X + (primary.Width - bw) / 2;
		int by = primary.Y - vs.Y + S(32);
		Rectangle banner = new Rectangle(bx, by, bw, bh);
		using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 16, 17, 24)))
		using (Pen border = new Pen(Color.FromArgb(217, 174, 98), 1.5f))
		{
			g.FillRectangle(bg, banner);
			g.DrawRectangle(border, banner);
		}
		using (Font titleFont = new Font("Segoe UI", 14.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel))
		using (Font subFont = new Font("Segoe UI", 12.5f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel))
		using (SolidBrush gold = new SolidBrush(Color.FromArgb(244, 214, 153)))
		using (SolidBrush muted = new SolidBrush(Color.FromArgb(200, 200, 210)))
		using (StringFormat sfLine = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
		{
			g.DrawString(_instruction, titleFont, gold, new RectangleF(bx + S(16), by + S(10), bw - S(32), S(24)), sfLine);
			g.DrawString("Drag to select region • ENTER to save • ESC, Right-Click, or F4/F6 to cancel", subFont, muted, new RectangleF(bx + S(16), by + S(38), bw - S(32), S(22)), sfLine);
		}

		if (_selected.Width > 4 && _selected.Height > 4)
		{
			using SolidBrush fill = new SolidBrush(Color.FromArgb(55, 217, 174, 98));
			using Pen pen = new Pen(Color.FromArgb(244, 214, 153), 2f);
			g.FillRectangle(fill, _selected);
			g.DrawRectangle(pen, _selected);
			string dim = $"{_selected.Width} × {_selected.Height} px  (Enter to confirm)";
			using Font dimFont = new Font("Consolas", 12.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
			using SolidBrush pillBg = new SolidBrush(Color.FromArgb(238, 14, 15, 21));
			using SolidBrush gold = new SolidBrush(Color.FromArgb(244, 214, 153));
			SizeF sz = g.MeasureString(dim, dimFont);
			int pw = (int)Math.Ceiling(sz.Width) + S(14);
			int ph = (int)Math.Ceiling(sz.Height) + S(8);
			Rectangle pill = new Rectangle(_selected.X, Math.Max(4, _selected.Y - ph - S(6)), pw, ph);
			g.FillRectangle(pillBg, pill);
			g.DrawString(dim, dimFont, gold, pill.X + S(7), pill.Y + S(4));
		}
	}

	private static Rectangle Normalize(Point a, Point b)
	{
		return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
	}
}
