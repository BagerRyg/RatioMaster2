using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NatTraversal;
using NatTraversal.Interop;
using RatioMaster;
using Starksoft.Net.Proxy;

internal static class SessionSafetyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        CheckSavedFiles(check);
        CheckRoutes(check);
        CheckMappings(check);
        Task.Run(async () =>
        {
            await CheckProxyTunnel(check);
            await CheckInterruptedConnection(check);
            await CheckShutdown(check, notify: true);
            await CheckShutdown(check, notify: false);
        }).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
    }

    private static void CheckSavedFiles(Action<bool, string> check)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RatioMasterTests-");
        try
        {
            string legacy = temp.CreateSubdirectory("old").FullName;
            string data = temp.CreateSubdirectory("data").FullName;
            string peers = Directory.CreateDirectory(Path.Combine(data, "PeerLists")).FullName;
            string saved = Path.Combine(peers, "peerlist_saved.txt");
            string unrelated = Path.Combine(peers, "notes.txt");
            File.WriteAllText(saved, "saved");
            File.WriteAllText(unrelated, "unrelated");
            string source = Directory.CreateDirectory(Path.Combine(legacy, "Torrents Config")).FullName;
            File.WriteAllText(Path.Combine(source, "sample.config"),
                "<ApplicationSettings><torrentFilePath>sample.torrent</torrentFilePath><textProxyPass>secret</textProxyPass></ApplicationSettings>");
            AppPaths.MigrateLegacyUserData(legacy, data);
            string configs = Path.Combine(data, "Torrents Config");
            string config = Path.Combine(configs, "sample.config");
            check(!File.ReadAllText(config).Contains("secret"), "Migration still strips legacy credentials");
            File.SetLastWriteTimeUtc(config, DateTime.UtcNow.AddDays(-1));
            var modified = File.GetLastWriteTimeUtc(config);
            AppPaths.MigrateLegacyUserData(legacy, data);
            for (int i = 0; i < 3; i++)
            {
                var recent = new RecentTorrents(null, configs).GetRecentTorrents();
                check(recent.Count == 1 && recent[0].applicationSettings.torrentFilePath == "sample.torrent", "Refresh reads recent torrents");
                check(File.ReadAllText(saved) == "saved" && File.ReadAllText(unrelated) == "unrelated", "Peer lists and unrelated files survive");
            }
            check(File.GetLastWriteTimeUtc(config) == modified, "Clean settings are not rewritten");
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static void CheckRoutes(Action<bool, string> check)
    {
        static bool Unavailable(Action action)
        {
            try { action(); return false; }
            catch (RouteUnavailableException) { return true; }
        }

        IPAddress[] available = [IPAddress.Loopback];
        foreach (string missing in new[] { "192.0.2.5", "0.0.0.0", "::", "invalid" })
        {
            check(Unavailable(() => new NetworkRoute(default, missing, available)), "Unavailable binding cannot become default");
        }
        var settings = new ProxyInfo { proxyType = ProxyType.HttpDirect, proxyServer = "proxy.invalid", proxyPort = 8080 };
        var route = new NetworkRoute(settings, "127.0.0.1", available);
        settings.proxyPort = 0;
        check(Unavailable(() => new NetworkRoute(settings, "default", available)), "Invalid proxy cannot become direct");
        var http = new Uri("http://one.invalid/");
        var https = new Uri(http, "https://two.invalid:444/");
        check(route.ProxyFor(http) == ProxyType.HttpDirect && route.ProxyFor(https) == ProxyType.Http, "HTTPS redirect requires CONNECT");
        var boundOnly = new NetworkRoute(default, "127.0.0.1", available);
        check(Unavailable(() => boundOnly.Connect(https, CancellationToken.None,
            (_, _, _, _) => throw new SocketException((int)SocketError.AddressNotAvailable))), "Loss of the selected IP stops a direct connection");
        foreach (Uri uri in new[] { http, https })
        {
            int attempts = 0;
            bool usedProxy = false, bound = false;
            check(Unavailable(() => route.Connect(uri, CancellationToken.None, (client, host, port, _) =>
            {
                attempts++;
                usedProxy = host == "proxy.invalid" && port == 8080;
                bound = ((IPEndPoint)client.Client.LocalEndPoint).Address.Equals(IPAddress.Loopback);
                throw new SocketException((int)SocketError.ConnectionRefused);
            })), "Proxy error must stop the session");
            check(usedProxy, "Proxy endpoint retained");
            check(bound, "Local binding applied before connecting");
            check(attempts == 1, "No retries or direct fallback");
        }
        using var rejected = new MemoryStream(Encoding.ASCII.GetBytes("HTTP/1.1 407 Proxy Authentication Required\r\n\r\nDenied"));
        check(new TrackerResponse(rejected).StatusCode == 407, "Proxy rejection recognized without tracker data");
    }

    private static async Task CheckProxyTunnel(Action<bool, string> check)
    {
        using var proxy = new TcpListener(IPAddress.Loopback, 0);
        proxy.Start();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var settings = new ProxyInfo { proxyType = ProxyType.HttpDirect, proxyServer = "127.0.0.1", proxyPort = ((IPEndPoint)proxy.LocalEndpoint).Port };
        var route = new NetworkRoute(settings, "127.0.0.1", [IPAddress.Loopback]);
        var connection = new TrackerConnection(route, (_, target) => $"GET {target} HTTP/1.0\r\n\r\n", _ => { });
        var pending = connection.SendAsync(new Uri("http://one.invalid/"), deadline.Token);
        using (TcpClient first = await proxy.AcceptTcpClientAsync(deadline.Token))
        {
            using var request = new StreamReader(first.GetStream());
            check(await request.ReadLineAsync(deadline.Token) == "GET http://one.invalid/ HTTP/1.0", "HTTP uses the selected local proxy");
            await first.GetStream().WriteAsync("HTTP/1.1 302 Found\r\nLocation: https://example.invalid:444/\r\nContent-Length: 0\r\n\r\n"u8.ToArray(), deadline.Token);
        }
        using TcpClient peer = await proxy.AcceptTcpClientAsync(deadline.Token);
        using var reader = new StreamReader(peer.GetStream());
        check(await reader.ReadLineAsync(deadline.Token) == "CONNECT example.invalid:444 HTTP/1.0", "HTTPS redirect uses the same local proxy");
        await peer.GetStream().WriteAsync("HTTP/1.1 200 OK\r\n"u8.ToArray(), deadline.Token);
        await peer.GetStream().WriteAsync("X-Test: ok\r\n\r\n"u8.ToArray(), deadline.Token);
        var record = new byte[2];
        await peer.GetStream().ReadExactlyAsync(record, deadline.Token);
        check(record[0] == 22 && record[1] == 3, "TLS handshake runs inside the existing proxy tunnel");
        peer.Close();
        try { await pending; check(false, "Broken tunnel should stop the session"); }
        catch (RouteUnavailableException) { check(!proxy.Pending(), "No retry after TLS failure"); }
    }

    private static async Task CheckInterruptedConnection(Action<bool, string> check)
    {
        using var proxy = new TcpListener(IPAddress.Loopback, 0);
        proxy.Start();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var settings = new ProxyInfo { proxyType = ProxyType.Http, proxyServer = "127.0.0.1", proxyPort = ((IPEndPoint)proxy.LocalEndpoint).Port };
        var route = new NetworkRoute(settings, "default", []);
        var connection = new TrackerConnection(route, (_, _) => throw new InvalidOperationException(), _ => { });
        var session = new SessionWork();
        bool cancelled = false;
        session.Queue(async token =>
        {
            try { await connection.SendAsync(new Uri("https://example.invalid/"), token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { cancelled = true; }
        });
        using TcpClient peer = await proxy.AcceptTcpClientAsync(deadline.Token);
        using var reader = new StreamReader(peer.GetStream());
        while (!string.IsNullOrEmpty(await reader.ReadLineAsync(deadline.Token))) { }
        await session.StopAsync().WaitAsync(deadline.Token);
        check(cancelled && !session.IsBusy, "Stop interrupts a stalled proxy handshake and drains the worker");
    }

    private static async Task CheckShutdown(Action<bool, string> check, bool notify)
    {
        static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = Signal();
        var release = Signal();
        var listening = Signal();
        var listenerDone = Signal();
        var session = new SessionWork();
        bool lateRequest = false;
        int notifications = 0;
        session.StartListener(token =>
        {
            listening.SetResult();
            token.WaitHandle.WaitOne();
            listenerDone.SetResult();
        });
        session.Queue(async token =>
        {
            started.SetResult();
            await release.Task;
            lateRequest = !token.IsCancellationRequested;
        });
        await Task.WhenAll(started.Task, listening.Task);
        Task Unexpected(CancellationToken _) { lateRequest = true; return Task.CompletedTask; }
        session.Queue(Unexpected);
        Task stop = session.StopAsync(notify ? _ =>
        {
            check(listenerDone.Task.IsCompleted && release.Task.IsCompleted, "Notify only after cleanup");
            notifications++;
            return Task.CompletedTask;
        } : null);
        session.Queue(Unexpected);
        check(stop == session.StopAsync(), "Repeated Stop and Exit await the same cleanup");
        await listenerDone.Task;
        check(session.IsStopping && !stop.IsCompleted && notifications == 0, "Restart waits for pending work");
        release.SetResult();
        await stop;
        check(!lateRequest && !session.IsBusy && !session.IsListening, "Old requests and listener drained");
        check(notifications == (notify ? 1 : 0), "Notify once on Stop and skip on Exit");
        var next = new SessionWork();
        var nextStarted = Signal();
        next.StartListener(token =>
        {
            nextStarted.SetResult();
            token.WaitHandle.WaitOne();
        });
        await nextStarted.Task;
        await session.StopAsync();
        check(next.IsListening, "Old cleanup cannot close the next listener");
        await next.StopAsync();
    }

    private static void CheckMappings(Action<bool, string> check)
    {
        static IDisposable Map(Router router) => UPnPNat.TryMapTcpPort(router, IPAddress.Loopback, 1234, _ => { });
        var router = new Router();
        var lease = Map(router);
        check(lease != null && router.Adds == 1, "Confirmed mapping acquired");
        check(Map(router) == null && router.Adds == 1, "Existing mapping is never overwritten");
        lease.Dispose();
        lease.Dispose();
        check(router.Removes == 1, "Owned mapping removed once");

        using (Map(router)) { router.Entry.EditDescription("another app"); }
        check(router.Removes == 1, "Reassigned mapping preserved");
        router = new Router();
        using (Map(router)) { router.Entry.EditInternalClient("192.0.2.1"); }
        check(router.Removes == 0, "Changed destination preserved");
        router = new Router { FailAdd = true };
        check(Map(router) == null && router.Removes == 0, "Failed add never schedules removal");
        router = new Router();
        using (Map(router)) { router.FailLookup = true; }
        check(router.Removes == 0, "Unverifiable ownership preserved");
    }

    private sealed class Router : IStaticPortMappingCollection
    {
        public int Adds, Removes;
        public bool FailAdd, FailLookup;
        public IStaticPortMapping Entry;
        public int Count => Entry == null ? 0 : 1;
        public IStaticPortMapping this[int port, string protocol] => FailLookup ? throw new IOException() : Entry;
        public IEnumerator GetEnumerator() => new[] { Entry }.GetEnumerator();
        public void Remove(int port, string protocol) { Removes++; Entry = null; }
        public IStaticPortMapping Add(int port, string protocol, int localPort, string host, bool enabled, string tag)
        {
            Adds++;
            if (FailAdd) throw new IOException();
            return Entry = new Mapping(port, protocol, localPort, host, enabled, tag);
        }
    }

    private sealed class Mapping(int port, string protocol, int localPort, string host, bool enabled, string tag) : IStaticPortMapping
    {
        public string ExternalIPAddress => "192.0.2.2";
        public int ExternalPort => port;
        public string Protocol => protocol;
        public int InternalPort => localPort;
        public string InternalClient => host;
        public bool Enabled => enabled;
        public string Description => tag;
        public void EditInternalClient(string value) => host = value;
        public void EditDescription(string value) => tag = value;
        public void EditInternalPort(int value) => localPort = value;
        public void Enable(bool value) => enabled = value;
    }
}
