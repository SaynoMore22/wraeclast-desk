using System;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Wraeclast.App.Web;

internal sealed class Bridge : IDisposable
{
	private sealed record Reply(int Id, object? Result, RpcError? Error);

	private sealed record EventMessage(string Event, object? Data);

	private readonly CoreWebView2 _core;

	private readonly Rpc _rpc;

	private bool _disposed;

	public Form Owner { get; }

	public Bridge(CoreWebView2 core, Rpc rpc, Form owner)
	{
		_core = core;
		_rpc = rpc;
		Owner = owner;
		core.WebMessageReceived += OnMessage;
	}

	public void Emit(string name, object? data)
	{
		Post(new EventMessage(name, data));
	}

	private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
	{
		if (!e.Source.StartsWith("https://app.wraeclast/", StringComparison.Ordinal))
		{
			return;
		}
		int id = 0;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(e.WebMessageAsJson);
			JsonElement rootElement = doc.RootElement;
			id = rootElement.GetProperty("id").GetInt32();
			string text = rootElement.GetProperty("method").GetString() ?? "";
			JsonElement value;
			JsonElement args = (rootElement.TryGetProperty("args", out value) ? value.Clone() : default(JsonElement));
			if (!_rpc.TryGet(text, out RpcHandler handler))
			{
				throw new RpcException("unknown", "Unknown method " + text);
			}
			Post(new Reply(id, await handler(args, this).ConfigureAwait(continueOnCapturedContext: true), null));
		}
		catch (Exception ex)
		{
			Post(new Reply(id, null, RpcError.From(ex)));
		}
	}

	private void Post(object message)
	{
		if (!_disposed)
		{
			_core.PostWebMessageAsJson(Json.Write(message));
		}
	}

	public void Dispose()
	{
		_disposed = true;
		_core.WebMessageReceived -= OnMessage;
	}
}
