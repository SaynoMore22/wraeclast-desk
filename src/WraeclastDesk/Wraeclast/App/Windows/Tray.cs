using System;
using System.Windows.Forms;

namespace Wraeclast.App.Windows;

internal sealed class Tray : IDisposable
{
	private readonly NotifyIcon _icon;

	private readonly ContextMenuStrip _menu = new ContextMenuStrip();

	public Tray(Action open, Action exit, Func<bool> autostart, Action<bool> setAutostart)
	{
		ToolStripMenuItem start = new ToolStripMenuItem("Start with Windows")
		{
			CheckOnClick = true
		};
		start.Click += delegate
		{
			setAutostart(start.Checked);
		};
		_menu.Opening += delegate
		{
			start.Checked = autostart();
		};
		_menu.Items.Add("Open", null, delegate
		{
			open();
		});
		_menu.Items.Add(start);
		_menu.Items.Add(new ToolStripSeparator());
		_menu.Items.Add("Exit", null, delegate
		{
			exit();
		});
		_icon = new NotifyIcon
		{
			Icon = Theme.AppIcon,
			Text = "Wraeclast Desk",
			ContextMenuStrip = _menu,
			Visible = true
		};
		_icon.MouseClick += delegate(object? _, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left)
			{
				open();
			}
		};
	}

	public void Hint(string text)
	{
		_icon.ShowBalloonTip(4000, "Wraeclast Desk", text, ToolTipIcon.None);
	}

	public void Dispose()
	{
		_icon.Visible = false;
		_icon.Dispose();
		_menu.Dispose();
	}
}
