using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Starksoft.Net.Proxy;

namespace RatioMaster;

internal sealed class TrackerConnection(NetworkRoute route, Func<Uri, string, string> buildRequest, Action<string> log)
{
	private const int MaxTrackerResponseBytes = 4 * 1024 * 1024;
	private const int MaxTrackerRedirects = 5;

	internal NetworkRoute Route => route;

	internal Task<TrackerResponse> SendAsync(Uri uri, CancellationToken token) =>
		Task.Run(() => Send(uri, token), token);

	private TrackerResponse Send(Uri reqUri, CancellationToken token)
	{
		for (int depth = 0; reqUri != null; depth++)
		{
			token.ThrowIfCancellationRequested();
			if (reqUri.Scheme != Uri.UriSchemeHttp && reqUri.Scheme != Uri.UriSchemeHttps)
			{
				throw new InvalidDataException("Unsupported tracker protocol.");
			}
			TrackerResponse response;
			try
			{
				response = RequestOnce(reqUri, token);
			}
			catch (Exception) when (token.IsCancellationRequested)
			{
				throw new OperationCanceledException(token);
			}
			catch (RouteUnavailableException)
			{
				throw;
			}
			catch (Exception ex) when (ex is IOException or SocketException or AuthenticationException)
			{
				if (route.IsRestricted)
				{
					throw new RouteUnavailableException("Connection failed using the selected proxy or local IP. Check your network settings and start again.", ex);
				}
				log("Connection failed: " + ex.Message);
				return null;
			}
			if (!response.doRedirect)
			{
				log("Tracker response status: HTTP " + response.StatusCode);
				return response;
			}
			reqUri = GetValidTrackerRedirect(reqUri, response.RedirectionURL, depth);
			response.ClearSensitiveData();
		}
		return null;
	}

	private TrackerResponse RequestOnce(Uri uri, CancellationToken token)
	{
		bool https = uri.Scheme == Uri.UriSchemeHttps;
		using TcpClient client = route.Connect(uri, token);
		using var cancel = token.Register(client.Dispose);
		using Stream stream = https ? new SslStream(client.GetStream()) : client.GetStream();
		if (stream is SslStream tls)
		{
			tls.AuthenticateAsClient(uri.IdnHost);
		}

		string target = route.ProxyFor(uri) == ProxyType.HttpDirect ? "http://" + uri.Authority + uri.PathAndQuery : uri.PathAndQuery;
		string command = buildRequest(uri, target);
		log("Sending request to " + SensitiveDataRedactor.TrackerEndpoint(uri.ToString()));
		byte[] request = (https ? Encoding.UTF8 : Encoding.Latin1).GetBytes(command);
		try
		{
			token.ThrowIfCancellationRequested();
			stream.Write(request);
		}
		finally
		{
			Array.Clear(request);
		}

		using var response = new MemoryStream();
		byte[] buffer = new byte[32768];
		int count;
		while ((count = stream.Read(buffer)) > 0)
		{
			token.ThrowIfCancellationRequested();
			if (response.Length + count > MaxTrackerResponseBytes)
			{
				throw new InvalidDataException("Tracker response exceeded the 4 MB limit.");
			}
			response.Write(buffer, 0, count);
			if (IsCompleteHttpMessage(response))
			{
				break;
			}
		}
		if (response.Length == 0)
		{
			throw new IOException("The connection closed without a tracker response.");
		}
		var result = new TrackerResponse(response);
		if (route.UsesProxy && result.StatusCode == 407)
		{
			result.ClearSensitiveData();
			throw new RouteUnavailableException("Proxy authentication failed. Check the proxy settings and start again.");
		}
		return result;
	}

	private Uri GetValidTrackerRedirect(Uri currentUri, string redirectUrl, int redirectDepth)
	{
		if (redirectDepth >= MaxTrackerRedirects)
		{
			log("Tracker redirect limit reached.");
			return null;
		}
		if (!Uri.TryCreate(currentUri, redirectUrl, out Uri redirectUri))
		{
			log("Tracker redirect URL is invalid.");
			return null;
		}
		if (redirectUri.Scheme != "http" && redirectUri.Scheme != "https")
		{
			log("Tracker redirect scheme is not allowed: " + redirectUri.Scheme);
			return null;
		}
		return redirectUri;
	}

	private static bool IsCompleteHttpMessage(MemoryStream stream)
	{
		if (!stream.TryGetBuffer(out ArraySegment<byte> segment))
		{
			return false;
		}
		byte[] data = segment.Array;
		int length = checked((int)stream.Length);
		int headerEnd = -1;
		for (int i = 0; i + 3 < length; i++)
		{
			if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
			{
				headerEnd = i + 4;
				break;
			}
		}
		if (headerEnd < 0)
		{
			return false;
		}
		string headers = Encoding.ASCII.GetString(data, 0, headerEnd);
		Match contentLengthMatch = Regex.Match(headers, @"(?im)^Content-Length:\s*(\d+)\s*$");
		if (contentLengthMatch.Success
			&& long.TryParse(contentLengthMatch.Groups[1].Value, out long contentLength))
		{
			if (contentLength < 0 || contentLength > MaxTrackerResponseBytes)
			{
				throw new InvalidDataException("Tracker Content-Length exceeded the 4 MB limit.");
			}
			return length - headerEnd >= contentLength;
		}
		if (headers.IndexOf("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			for (int i = headerEnd; i + 4 < length; i++)
			{
				if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 48 && data[i + 3] == 13 && data[i + 4] == 10)
				{
					return true;
				}
			}
		}
		return false;
	}
}
