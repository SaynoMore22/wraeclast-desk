using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Wraeclast.App.Platform;
using Wraeclast.App.Web;

namespace Wraeclast.App;

internal static class Program
{
	[STAThread]
	private static void Main(string[] args)
	{
		using SingleInstance singleInstance = new SingleInstance("WraeclastDesk");
		if (!singleInstance.IsFirst)
		{
			singleInstance.SignalFirst();
			return;
		}
		ApplicationConfiguration.Initialize();
		SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WraeclastDesk");
		Directory.CreateDirectory(text);
		Log.Init(text);
		Application.ThreadException += delegate(object _, ThreadExceptionEventArgs e)
		{
			Log.Error("ui thread", e.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += delegate(object _, UnhandledExceptionEventArgs e)
		{
			Log.Error("unhandled", (Exception)e.ExceptionObject);
		};
		if (!WebEnvironment.RuntimeInstalled)
		{
			MessageBox.Show("Microsoft Edge WebView2 Runtime is required.\nDownload: https://go.microsoft.com/fwlink/p/?LinkId=2124703", "Wraeclast Desk", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}
		using AppHost context = new AppHost(text, singleInstance, args.Contains("--tray"));
		Application.Run(context);
	}
}
