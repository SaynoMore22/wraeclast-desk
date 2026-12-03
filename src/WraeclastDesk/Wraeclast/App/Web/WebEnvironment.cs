using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Wraeclast.App.Web;

internal sealed class WebEnvironment
{
	public const string Origin = "https://app.wraeclast/";

	private readonly string _dataFolder;

	private readonly Dictionary<string, string> _resources;

	private Task<CoreWebView2Environment>? _environment;

	public static bool RuntimeInstalled
	{
		get
		{
			try
			{
				return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
			}
			catch (WebView2RuntimeNotFoundException)
			{
				return false;
			}
		}
	}

	public WebEnvironment(string dataFolder)
	{
		_dataFolder = dataFolder;
		_resources = (from n in typeof(WebEnvironment).Assembly.GetManifestResourceNames()
			where n.StartsWith("ui/", StringComparison.Ordinal)
			select n).ToDictionary<string, string, string>((string n) => n.Substring(3, n.Length - 3).Replace('\\', '/'), (string n) => n, StringComparer.OrdinalIgnoreCase);
	}

	public async Task<CoreWebView2> AttachAsync(WebView2 view, string page)
	{
		CoreWebView2Environment environment = await (_environment ?? (_environment = CoreWebView2Environment.CreateAsync(null, _dataFolder))).ConfigureAwait(continueOnCapturedContext: true);
		await view.EnsureCoreWebView2Async(environment).ConfigureAwait(continueOnCapturedContext: true);
		CoreWebView2 coreWebView = view.CoreWebView2;
		CoreWebView2Settings settings = coreWebView.Settings;
		settings.AreDefaultContextMenusEnabled = false;
		settings.AreDevToolsEnabled = Debugger.IsAttached;
		settings.AreBrowserAcceleratorKeysEnabled = false;
		settings.IsStatusBarEnabled = false;
		settings.IsZoomControlEnabled = false;
		settings.IsPasswordAutosaveEnabled = false;
		settings.IsGeneralAutofillEnabled = false;
		settings.IsSwipeNavigationEnabled = false;
		settings.IsNonClientRegionSupportEnabled = true;
		coreWebView.AddWebResourceRequestedFilter("https://app.wraeclast/*", CoreWebView2WebResourceContext.All);
		coreWebView.WebResourceRequested += delegate(object? _, CoreWebView2WebResourceRequestedEventArgs e)
		{
			e.Response = Serve(environment, e.Request.Uri);
		};
		coreWebView.NavigationStarting += delegate(object? _, CoreWebView2NavigationStartingEventArgs e)
		{
			if (!e.Uri.StartsWith("https://app.wraeclast/", StringComparison.Ordinal))
			{
				e.Cancel = true;
				Links.Open(e.Uri);
			}
		};
		coreWebView.NewWindowRequested += delegate(object? _, CoreWebView2NewWindowRequestedEventArgs e)
		{
			e.Handled = true;
			Links.Open(e.Uri);
		};
		coreWebView.Navigate("https://app.wraeclast/" + page);
		return coreWebView;
	}

	private CoreWebView2WebResourceResponse Serve(CoreWebView2Environment environment, string uri)
	{
		string text = Uri.UnescapeDataString(new Uri(uri).AbsolutePath.TrimStart('/'));
		string value;
		Stream stream = (_resources.TryGetValue(text, out value) ? typeof(WebEnvironment).Assembly.GetManifestResourceStream(value) : null);
		if (stream != null)
		{
			return environment.CreateWebResourceResponse(stream, 200, "OK", "Content-Type: " + Mime(text) + "\r\nCache-Control: no-cache");
		}
		return environment.CreateWebResourceResponse(null, 404, "Not Found", "");
	}

	private static string Mime(string path)
	{
		return Path.GetExtension(path).ToLowerInvariant() switch
		{
			".html" => "text/html; charset=utf-8", 
			".css" => "text/css; charset=utf-8", 
			".js" => "text/javascript; charset=utf-8", 
			".json" => "application/json; charset=utf-8", 
			".svg" => "image/svg+xml", 
			".png" => "image/png", 
			".woff2" => "font/woff2", 
			_ => "application/octet-stream", 
		};
	}
}
