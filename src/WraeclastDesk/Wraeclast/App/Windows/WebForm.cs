using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Wraeclast.App.Native;
using Wraeclast.App.Web;

namespace Wraeclast.App.Windows;

internal abstract class WebForm : Form
{
	private readonly WebEnvironment _web;

	private readonly Rpc _rpc;

	private readonly Events _events;

	private readonly string _page;

	private Task? _ready;

	protected WebView2 View { get; }

	public Bridge? Bridge { get; private set; }

	public Task Ready => _ready ?? (_ready = LoadAsync());

	protected WebForm(WebEnvironment web, Rpc rpc, Events events, string page)
	{
		_web = web;
		_rpc = rpc;
		_events = events;
		_page = page;
		BackColor = Theme.Background;
		base.Icon = Theme.AppIcon;
		View = new WebView2
		{
			Dock = DockStyle.Fill,
			DefaultBackgroundColor = Theme.Background
		};
		base.Controls.Add(View);
	}

	private async Task LoadAsync()
	{
		_ = base.Handle;
		_ = View.Handle;
		CoreWebView2 coreWebView = await _web.AttachAsync(View, _page).ConfigureAwait(continueOnCapturedContext: true);
		TaskCompletionSource loaded = new TaskCompletionSource();
		coreWebView.NavigationCompleted += delegate
		{
			loaded.TrySetResult();
		};
		Bridge = new Bridge(coreWebView, _rpc, this);
		_events.Add(Bridge);
		await loaded.Task.ConfigureAwait(continueOnCapturedContext: true);
	}

	protected float DpiScale(nint window)
	{
		return (float)Win32.GetDpiForWindow((window == IntPtr.Zero) ? base.Handle : window) / 96f;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && Bridge != null)
		{
			_events.Remove(Bridge);
			Bridge.Dispose();
		}
		base.Dispose(disposing);
	}
}
