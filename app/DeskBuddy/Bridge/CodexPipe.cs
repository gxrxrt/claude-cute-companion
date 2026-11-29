using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace DeskBuddy.Bridge;

public static class CodexPipe
{
    private const string Name = "agent-buddy-codex-v1";
    private const int MaxMessage = 2048;

    public static async Task Listen(Action<CodexEvent> receive, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Name, PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromMilliseconds(400));
                var header = new byte[sizeof(int)];
                await pipe.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
                var length = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (length is < 1 or > MaxMessage)
                    continue;
                var body = new byte[length];
                await pipe.ReadExactlyAsync(body, timeout.Token).ConfigureAwait(false);
                if (JsonSerializer.Deserialize<CodexEvent>(body) is { IsValid: true } payload)
                    receive(payload);
            }
            catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException)
            {
                if (!stop.IsCancellationRequested && ex is IOException and not EndOfStreamException)
                    await Task.Delay(100).ConfigureAwait(false);
            }
        }
    }

    public static async Task ForwardHook()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        try
        {
            // Codex provides prompts and tool arguments in the input. Only FromHook's
            // allowlisted metadata is serialized to the desktop app.
            using var input = Console.OpenStandardInput();
            using var body = new MemoryStream();
            var buffer = new byte[8192];
            var remaining = 8 * 1024 * 1024;
            while (remaining > 0)
            {
                var count = await input.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), timeout.Token)
                    .ConfigureAwait(false);
                if (count == 0)
                    break;
                body.Write(buffer, 0, count);
                remaining -= count;
            }
            if (remaining == 0 || body.Length == 0)
                return;
            using var document = JsonDocument.Parse(body.GetBuffer().AsMemory(0, (int)body.Length));
            if (CodexEvent.FromHook(document.RootElement) is not { } payload)
                return;
            var message = JsonSerializer.SerializeToUtf8Bytes(payload);
            var frame = new byte[sizeof(int) + message.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame, message.Length);
            message.CopyTo(frame, sizeof(int));
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(120, timeout.Token).ConfigureAwait(false);
            await pipe.WriteAsync(frame, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException or TimeoutException or UnauthorizedAccessException)
        {
            // A closed companion or an unfamiliar event must never block Codex.
            if (Environment.GetEnvironmentVariable("AGENT_BUDDY_HOOK_DIAGNOSTICS") == "1")
                Console.Error.WriteLine($"Agent Buddy hook: {ex.GetType().Name}");
        }
    }
}
