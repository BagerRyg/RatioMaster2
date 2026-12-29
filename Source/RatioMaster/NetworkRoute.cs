using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using Starksoft.Net.Proxy;

namespace RatioMaster;

internal sealed class RouteUnavailableException(string message, Exception inner = null) : IOException(message, inner);

// Capture the chosen route once. A redirect can change the protocol, never the proxy or binding.
internal sealed class NetworkRoute
{
	private const int TimeoutMs = 15000;
	private readonly ProxyInfo proxy;

	public IPAddress LocalAddress { get; }
	public bool UsesProxy => proxy.proxyType != ProxyType.None;
	public bool IsRestricted => UsesProxy || LocalAddress != null;

	internal static IEnumerable<IPAddress> ActiveAddresses() =>
		NetworkInterface.GetAllNetworkInterfaces()
			.Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
			.SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
			.Select(entry => entry.Address).Distinct();

	internal NetworkRoute(ProxyInfo settings, string binding, IEnumerable<IPAddress> available)
	{
		proxy = settings;
		if (UsesProxy && (!Enum.IsDefined(settings.proxyType) || string.IsNullOrWhiteSpace(settings.proxyServer)
			|| settings.proxyPort is < 1 or > 65535))
		{
			throw new RouteUnavailableException("Check the selected proxy type, host and port.");
		}
		if (!string.IsNullOrEmpty(binding) && binding != "default")
		{
			if (!IPAddress.TryParse(binding, out IPAddress address) || address.Equals(IPAddress.Any)
				|| address.Equals(IPAddress.IPv6Any) || !available.Contains(address))
			{
				throw new RouteUnavailableException("The selected local IP is unavailable. Check your network settings and start again.");
			}
			LocalAddress = address;
		}
	}

	internal ProxyType ProxyFor(Uri uri) =>
		uri.Scheme == Uri.UriSchemeHttps && proxy.proxyType == ProxyType.HttpDirect ? ProxyType.Http : proxy.proxyType;

	internal TcpClient Connect(Uri uri, CancellationToken token,
		Action<TcpClient, string, int, CancellationToken> connect = null)
	{
		token.ThrowIfCancellationRequested();
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
		timeout.CancelAfter(TimeoutMs);
		TcpClient client = LocalAddress == null ? new TcpClient() : new TcpClient(LocalAddress.AddressFamily);
		try
		{
			using var cancel = timeout.Token.Register(client.Dispose);
			client.ReceiveTimeout = TimeoutMs;
			client.SendTimeout = TimeoutMs;
			if (LocalAddress != null)
			{
				client.Client.Bind(new IPEndPoint(LocalAddress, 0));
			}

			IProxyClient tunnel = null;
			if (UsesProxy)
			{
				tunnel = new ProxyClientFactory().CreateProxyClient(ProxyFor(uri), proxy.proxyServer, proxy.proxyPort)
					?? throw new RouteUnavailableException("The selected proxy type is unavailable.");
			}
			connect ??= static (socket, host, port, ct) => socket.ConnectAsync(host, port, ct).AsTask().GetAwaiter().GetResult();
			connect(client, UsesProxy ? proxy.proxyServer : uri.IdnHost, UsesProxy ? proxy.proxyPort : uri.Port, timeout.Token);
			tunnel?.Negotiate(client, uri.IdnHost, uri.Port);
			timeout.Token.ThrowIfCancellationRequested();
			return client;
		}
		catch (Exception ex)
		{
			client.Dispose();
			token.ThrowIfCancellationRequested();
			if (IsRestricted)
			{
				throw new RouteUnavailableException("Could not connect using the selected proxy or local IP. Check your network settings and start again.", ex);
			}
			throw;
		}
	}
}
