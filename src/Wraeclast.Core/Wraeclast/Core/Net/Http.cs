using System;
using System.Net;
using System.Net.Http;

namespace Wraeclast.Core.Net;

public static class Http
{
	public const string Version = "0.2.0";

	// Format required by Grinding Gear Games API guidelines.
	// Once an official OAuth client_id is issued, switch to: $"OAuth {clientId}/{Version} (contact: {contact})"
	public const string UserAgent = "WraeclastDesk/0.2.0 (https://github.com/SaynoMore22/wraeclast-desk)";

	public static string FormatOAuthUserAgent(string clientId, string contactEmail)
		=> $"OAuth {clientId}/{Version} (contact: {contactEmail})";

	public static HttpClient Create(HttpMessageHandler? handler = null)
	{
		if (handler == null)
		{
			handler = new SocketsHttpHandler
			{
				AutomaticDecompression = DecompressionMethods.All,
				PooledConnectionLifetime = TimeSpan.FromMinutes(5.0)
			};
		}
		HttpClient httpClient = new HttpClient(handler);
		httpClient.Timeout = TimeSpan.FromSeconds(15.0);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
		return httpClient;
	}
}
