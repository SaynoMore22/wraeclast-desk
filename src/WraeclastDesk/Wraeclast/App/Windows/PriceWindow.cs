using System;
using System.Collections;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Wraeclast.App.Native;
using Wraeclast.App.Platform;
using Wraeclast.App.Services;
using Wraeclast.App.Web;

namespace Wraeclast.App.Windows;

internal sealed class PriceWindow : WebForm
{
	private GameWindow? _game;

	private readonly Timer _fade = new Timer
	{
		Interval = 15
	};

	private readonly Timer _suspend = new Timer
	{
		Interval = 15000
	};

	public GameWindow? ActiveGame => (base.Visible && !base.IsDisposed) ? _game : null;

	public event Action? StateChanged;

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.ExStyle |= 128;
			createParams.ClassStyle |= 131072;
			return createParams;
		}
	}

	public PriceWindow(WebEnvironment web, Rpc rpc, Events events)
		: base(web, rpc, events, "price.html")
	{
		Text = "Wraeclast Desk";
		base.FormBorderStyle = FormBorderStyle.None;
		base.ShowInTaskbar = false;
		base.TopMost = true;
		base.StartPosition = FormStartPosition.Manual;
		_fade.Tick += delegate
		{
			double next = Math.Min(1.0, base.Opacity + 0.16);
			base.Opacity = next;
			if (next >= 1.0)
			{
				_fade.Stop();
			}
		};
		_suspend.Tick += async delegate
		{
			_suspend.Stop();
			if (!base.Visible && !base.IsDisposed && base.View.CoreWebView2 != null)
			{
				try
				{
					await base.View.CoreWebView2.TrySuspendAsync().ConfigureAwait(continueOnCapturedContext: true);
				}
				catch
				{
				}
			}
		};
		base.Deactivate += delegate
		{
			Dismiss(returnFocus: false);
		};
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		Win32.StyleWindow(base.Handle, rounded: true);
	}

	public async Task ShowAsync(object view, GameWindow? game)
	{
		_suspend.Stop();
		await base.Ready.ConfigureAwait(continueOnCapturedContext: true);
		WatchContent(base.View);
		_game = game;
		base.Bridge?.Emit("price.item", view);
		Rectangle workingArea = (((object?)game == null) ? Screen.FromPoint(System.Windows.Forms.Cursor.Position) : Screen.FromHandle(game.Handle)).WorkingArea;
		float num = DpiScale(game?.Handle ?? IntPtr.Zero);
		int num2 = (int)(512f * num);
		int num3 = Math.Min((int)(HeightForItem((PriceView)view) * num), workingArea.Height - (int)(40f * num));
		base.Bounds = new Rectangle(workingArea.X + (workingArea.Width - num2) / 2, workingArea.Y + (workingArea.Height - num3) / 2, num2, num3);
		_fade.Stop();
		base.Opacity = 0.0;
		Show();
		Activate();
		base.View.Focus();
		_fade.Start();
		StateChanged?.Invoke();
	}

	public bool IsForeground()
	{
		if (base.IsDisposed || !base.IsHandleCreated || !base.Visible)
		{
			return false;
		}
		nint fg = Win32.GetForegroundWindow();
		return fg == base.Handle || (fg != IntPtr.Zero && Win32.GetAncestor(fg, Win32.GaRootOwner) == base.Handle);
	}

	public void Dismiss(bool returnFocus)
	{
		_fade.Stop();
		if (base.Visible)
		{
			Hide();
			base.Opacity = 1.0;
			base.Bridge?.Emit("price.hidden", null);
			if (returnFocus && (object?)_game != null && Win32.IsWindow(_game.Handle))
			{
				Win32.SetForegroundWindow(_game.Handle);
			}
			_suspend.Stop();
			_suspend.Start();
			StateChanged?.Invoke();
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_fade.Dispose();
			_suspend.Dispose();
		}
		base.Dispose(disposing);
	}

	internal static float HeightForItem(PriceView P_0)
	{
		if (P_0.Filters == null)
		{
			return 185f;
		}
		return 310 + ((P_0.Filters.Stats as ICollection)?.Count ?? 0) * 35 + ((P_0.Filters.Properties as ICollection)?.Count ?? 0) * 35 + ((P_0.Filters.ItemLevel != null) ? 1 : 0) * 35 + ((P_0.Filters.Links != null) ? 1 : 0) * 35 + ((P_0.Filters.GemLevel != null) ? 1 : 0) * 35 + ((P_0.Filters.Quality != null) ? 1 : 0) * 35 + ((P_0.Filters.Corrupted != null) ? 1 : 0) * 35 + ((P_0.Unmatched as ICollection)?.Count ?? 0) * 20;
	}

	internal void WatchContent(WebView2 P_0)
	{
		P_0.CoreWebView2.DocumentTitleChanged -= ApplyContentSize;
		P_0.CoreWebView2.DocumentTitleChanged += ApplyContentSize;
	}

	private void ApplyContentSize(object? P_0, object? P_1)
	{
		if (P_0 is not CoreWebView2 core)
		{
			return;
		}
		string documentTitle = core.DocumentTitle;
		if (documentTitle.StartsWith("card-layout/", StringComparison.Ordinal) && int.TryParse(documentTitle.Substring("card-layout/".Length), out var result) && result > 0)
		{
			Rectangle workingArea = Screen.FromControl(this).WorkingArea;
			int num = base.Width;
			if (result > workingArea.Height && num < workingArea.Width)
			{
				num = Math.Min(workingArea.Width, (int)Math.Ceiling((double)num * 1.6));
			}
			result = Math.Min(result, workingArea.Height);
			if (num != base.Width || result != base.Height)
			{
				int x = Math.Clamp(base.Left + (base.Width - num) / 2, workingArea.Left, workingArea.Right - num);
				int y = Math.Clamp(base.Top + (base.Height - result) / 2, workingArea.Top, workingArea.Bottom - result);
				SetBounds(x, y, num, result);
			}
		}
	}
}
