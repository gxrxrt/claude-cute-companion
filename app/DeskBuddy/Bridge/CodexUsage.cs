using System.Diagnostics;
using System.Text.Json;

namespace DeskBuddy.Bridge;

public sealed record UsageWindow(double Left, DateTimeOffset? Resets);
public sealed record Usage(UsageWindow? FiveHours, UsageWindow? Week)
{
    public bool IsLow(int fiveHours, int week) =>
        (fiveHours > 0 && FiveHours?.Left < fiveHours) || (week > 0 && Week?.Left < week);
}

public static class CodexUsage
{
    public static Usage? Parse(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object ||
            !result.TryGetProperty("rateLimits", out var limits) || limits.ValueKind != JsonValueKind.Object)
            return null;
        UsageWindow? fiveHours = null, week = null;
        foreach (var key in new[] { "primary", "secondary" })
        {
            if (!limits.TryGetProperty(key, out var window) || window.ValueKind != JsonValueKind.Object ||
                !window.TryGetProperty("usedPercent", out var used) || used.ValueKind != JsonValueKind.Number ||
                !used.TryGetDouble(out var percent) ||
                !double.IsFinite(percent) || !window.TryGetProperty("windowDurationMins", out var duration) ||
                duration.ValueKind != JsonValueKind.Number ||
                !duration.TryGetInt32(out var mins))
                continue;
            DateTimeOffset? reset = null;
            if (window.TryGetProperty("resetsAt", out var timestamp) && timestamp.ValueKind == JsonValueKind.Number &&
                timestamp.TryGetInt64(out var unix) &&
                unix is > 0 and < 253402300800)
                reset = DateTimeOffset.FromUnixTimeSeconds(unix);
            var data = new UsageWindow(Math.Clamp(100 - percent, 0, 100), reset);
            if (mins == 300) fiveHours = data;
            if (mins == 10080) week = data;
        }
        return fiveHours is null && week is null ? null : new Usage(fiveHours, week);
    }

    public static async Task<Usage?> Read(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        var executable = await FindCli(token);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        start.ArgumentList.Add("app-server");
        start.ArgumentList.Add("--listen");
        start.ArgumentList.Add("stdio://");
        using var process = Process.Start(start) ?? throw new IOException("Codex CLI не запустился.");
        var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
        try
        {
            await Send("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"agent_buddy","version":"0.2.0"}}}""");
            await Receive(1);
            await Send("""{"method":"initialized"}""");
            await Send("""{"id":2,"method":"account/rateLimits/read"}""");
            return Parse(await Receive(2));
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
            }
            try { await stderr; }
            catch (OperationCanceledException) { }
        }

        async Task Send(string line)
        {
            await process.StandardInput.WriteLineAsync(line.AsMemory(), token);
            await process.StandardInput.FlushAsync(token);
        }

        async Task<JsonElement> Receive(int id)
        {
            while (await process.StandardOutput.ReadLineAsync(token) is { } line)
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("id", out var value) || value.ValueKind != JsonValueKind.Number ||
                    !value.TryGetInt32(out var responseId) || responseId != id)
                    continue;
                if (root.TryGetProperty("result", out var result))
                    return result.Clone();
                throw new IOException("Codex не вернул лимиты для этой сессии.");
            }
            throw new IOException("Codex завершил соединение.");
        }
    }

    private static async Task<string> FindCli(CancellationToken token)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), "codex.exe");
            if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate))
                return candidate;
        }

        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command",
            "(Get-AppxPackage -Name OpenAI.Codex | Sort-Object Version -Descending | Select-Object -First 1).InstallLocation" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Не удалось найти Codex.");
        try
        {
            var location = (await process.StandardOutput.ReadToEndAsync(token)).Trim();
            var executable = Path.Combine(location, "app", "resources", "codex.exe");
            if (Path.IsPathFullyQualified(executable) && File.Exists(executable))
                return executable;
            throw new IOException("Не удалось найти Codex CLI.");
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
        }
    }
}
