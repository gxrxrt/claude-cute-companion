using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DeskBuddy.Bridge;

/// <summary>
/// The app's end of the bridge: a tiny HTTP server on 127.0.0.1 that the desk-buddy
/// mod posts session events to. Where it listens, and the token a request must
/// carry, are in ~/.claude/desk-buddy/bridge.json, which the mod reads.
/// </summary>
/// <remarks>
/// A plain TcpListener with just enough HTTP/1.1 for the mod's requests: no
/// http.sys URL reservation, no admin rights, nothing reachable off this machine.
/// </remarks>
public sealed class BridgeServer : IDisposable
{
    public const int Version = 1;
    private const int FirstPort = 47821;
    private const int LastPort = 47840;
    private const int MaxHeader = 16 * 1024;
    private const int MaxBody = 256 * 1024;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly byte[] token;

    public int Port { get; }

    /// <summary>Raised on a pool thread for each event a request carried.</summary>
    public event Action<BuddyEvent>? Received;

    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "desk-buddy");

    private static string FilePath => Path.Combine(Folder, "bridge.json");

    private BridgeServer(TcpListener listener, int port)
    {
        this.listener = listener;
        Port = port;
        token = RandomNumberGenerator.GetBytes(24);
    }

    /// <summary>Listens on the first free port of 47821-47840 and writes bridge.json.</summary>
    public static BridgeServer Start()
    {
        for (var port = FirstPort; port <= LastPort; port++)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
            }
            catch (SocketException)
            {
                continue;
            }

            var server = new BridgeServer(listener, port);
            server.WriteDiscovery();
            _ = server.AcceptLoop();
            return server;
        }

        throw new InvalidOperationException($"no free port in {FirstPort}-{LastPort}");
    }

    private string TokenText => Convert.ToHexString(token).ToLowerInvariant();

    private void WriteDiscovery()
    {
        Directory.CreateDirectory(Folder);
        var body = JsonSerializer.Serialize(new
        {
            version = Version,
            port = Port,
            token = TokenText,
            pid = Environment.ProcessId,
        });
        File.WriteAllText(FilePath, body);
    }

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            _ = Serve(client);
        }
    }

    private async Task Serve(TcpClient client)
    {
        using var _ = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var stream = client.GetStream();
        try
        {
            var (status, body) = await Answer(stream, timeout.Token);
            var bytes = Encoding.UTF8.GetBytes(body);
            var head = $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), timeout.Token);
            await stream.WriteAsync(bytes, timeout.Token);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException)
        {
            // the mod went away mid-request; nothing to tell it
        }
    }

    private async Task<(string Status, string Body)> Answer(NetworkStream stream, CancellationToken ct)
    {
        // Head: up to the blank line.
        var buffer = new byte[MaxHeader + MaxBody];
        var read = 0;
        var headEnd = -1;
        while (headEnd < 0)
        {
            if (read >= MaxHeader)
                return ("431 Request Header Fields Too Large", "{}");
            var n = await stream.ReadAsync(buffer.AsMemory(read, MaxHeader - read), ct);
            if (n == 0)
                return ("400 Bad Request", "{}");
            read += n;
            headEnd = IndexOf(buffer, read, "\r\n\r\n"u8);
        }

        var head = Encoding.ASCII.GetString(buffer, 0, headEnd).Split("\r\n");
        var line = head[0].Split(' ');
        if (line.Length < 2)
            return ("400 Bad Request", "{}");
        var (method, path) = (line[0], line[1]);
        var headers = head.Skip(1)
            .Select(h => h.Split(':', 2))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);

        if (method == "GET" && path == "/v1/health")
            return ("200 OK", $$"""{"version":{{Version}},"app":"desk-buddy"}""");

        if (method != "POST" || path != "/v1/event")
            return ("404 Not Found", "{}");

        if (!headers.TryGetValue("Authorization", out var auth) || !IsToken(auth))
            return ("401 Unauthorized", "{}");

        // Body: what Content-Length says.
        if (!headers.TryGetValue("Content-Length", out var lengthText) || !int.TryParse(lengthText, out var length) ||
            length < 0 || length > MaxBody)
            return ("411 Length Required", "{}");
        var bodyStart = headEnd + 4;
        while (read - bodyStart < length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, bodyStart + length - read), ct);
            if (n == 0)
                return ("400 Bad Request", "{}");
            read += n;
        }

        BuddyEvent? e;
        try
        {
            e = JsonSerializer.Deserialize<BuddyEvent>(buffer.AsSpan(bodyStart, length), Json);
        }
        catch (JsonException)
        {
            return ("400 Bad Request", "{}");
        }

        if (e is null || string.IsNullOrEmpty(e.Session) || string.IsNullOrEmpty(e.Kind))
            return ("400 Bad Request", "{}");

        Received?.Invoke(e);
        return ("200 OK", "{}");
    }

    private bool IsToken(string header)
    {
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        var given = Encoding.ASCII.GetBytes(header[prefix.Length..].Trim());
        return CryptographicOperations.FixedTimeEquals(given, Encoding.ASCII.GetBytes(TokenText));
    }

    private static int IndexOf(byte[] data, int length, ReadOnlySpan<byte> pattern) =>
        data.AsSpan(0, length).IndexOf(pattern);

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
        try
        {
            // Only our own file: another copy of the app may have taken over.
            if (File.Exists(FilePath) && File.ReadAllText(FilePath).Contains(TokenText, StringComparison.Ordinal))
                File.Delete(FilePath);
        }
        catch (IOException)
        {
        }
    }
}
