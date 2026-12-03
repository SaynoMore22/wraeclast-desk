using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Wraeclast.App.Native;
using Wraeclast.App.Web;
using Wraeclast.Core.Config;

namespace Wraeclast.App.Windows;

internal sealed class MainWindow : WebForm
{
	private readonly SettingsStore _settings;
	private readonly Events _events;

	private readonly Timer _fade = new Timer
	{
		Interval = 15
	};

	private bool _boundsApplied;

	private bool _openMaximized;

	private bool _suppressActivate;

	protected override bool ShowWithoutActivation => _suppressActivate;

	public MainWindow(WebEnvironment web, Rpc rpc, Events events, SettingsStore settings)
		: base(web, rpc, events, "index.html")
	{
		_settings = settings;
		_events = events;
		Text = "Atlas of the Worlds — Wraeclast Desk";
		base.StartPosition = FormStartPosition.Manual;
		_fade.Tick += delegate
		{
			double next = Math.Min(1.0, base.Opacity + 0.14);
			base.Opacity = next;
			if (next >= 1.0)
			{
				_fade.Stop();
			}
		};
		base.ResizeEnd += delegate
		{
			SaveBounds();
		};
		base.FormClosing += delegate
		{
			SaveBounds();
		};
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		Win32.StyleWindow(base.Handle, rounded: true, Theme.CaptionColor, Theme.BorderColor, Theme.CaptionTextColor);
		if (!_boundsApplied)
		{
			ApplyInitialBounds();
			_boundsApplied = true;
		}
	}

	private void ApplyInitialBounds()
	{
		float scale = (float)base.DeviceDpi / 96f;
		Size minSize = new Size((int)(960f * scale), (int)(620f * scale));
		MinimumSize = minSize;
		WindowBounds? saved = _settings.Current.MainWindow;
		if (saved != null && saved.Width >= 400 && saved.Height >= 300)
		{
			Rectangle rect = new Rectangle(saved.X, saved.Y, Math.Max(saved.Width, minSize.Width), Math.Max(saved.Height, minSize.Height));
			Screen target = Screen.FromRectangle(rect);
			Rectangle area = target.WorkingArea;
			int width = Math.Min(rect.Width, area.Width);
			int height = Math.Min(rect.Height, area.Height);
			bool visibleOnAny = Screen.AllScreens.Any((Screen s) =>
			{
				Rectangle inter = Rectangle.Intersect(s.WorkingArea, rect);
				return inter.Width >= 100 && inter.Height >= 80;
			});
			int x = visibleOnAny ? rect.X : Math.Clamp(rect.X, area.Left, Math.Max(area.Left, area.Right - width));
			int y = visibleOnAny ? rect.Y : Math.Clamp(rect.Y, area.Top, Math.Max(area.Top, area.Bottom - height));
			base.Bounds = new Rectangle(x, y, width, height);
			_openMaximized = saved.Maximized;
			return;
		}
		Rectangle workingArea = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
		int defaultW = Math.Min((int)(1240f * scale), workingArea.Width - 40);
		int defaultH = Math.Min((int)(800f * scale), workingArea.Height - 40);
		base.Bounds = new Rectangle(workingArea.X + (workingArea.Width - defaultW) / 2, workingArea.Y + (workingArea.Height - defaultH) / 2, defaultW, defaultH);
	}

	private void SaveBounds()
	{
		if (!base.IsHandleCreated || base.IsDisposed)
		{
			return;
		}
		Rectangle rect = ((base.WindowState == FormWindowState.Normal) ? base.Bounds : base.RestoreBounds);
		if (rect.Width < 300 || rect.Height < 200)
		{
			return;
		}
		bool maximized = base.WindowState == FormWindowState.Maximized;
		_settings.Update(delegate(Settings s)
		{
			s.MainWindow = new WindowBounds
			{
				X = rect.X,
				Y = rect.Y,
				Width = rect.Width,
				Height = rect.Height,
				Maximized = maximized
			};
		});
	}

	public void Bring(bool activate = true)
	{
		bool wasVisible = base.Visible;
		if (!wasVisible)
		{
			base.Opacity = 0.0;
		}
		if (base.WindowState == FormWindowState.Minimized)
		{
			base.WindowState = FormWindowState.Normal;
		}
		_suppressActivate = !activate;
		try
		{
			if (!wasVisible && _openMaximized)
			{
				base.WindowState = FormWindowState.Maximized;
				_openMaximized = false;
			}
			Show();
			if (activate)
			{
				Activate();
			}
		}
		finally
		{
			_suppressActivate = false;
		}
		if (!wasVisible)
		{
			_fade.Start();
			_events.Emit("ui.opened", null);
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_fade.Dispose();
		}
		base.Dispose(disposing);
	}
}
