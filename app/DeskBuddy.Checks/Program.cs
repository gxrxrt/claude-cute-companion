using System.Diagnostics;
using System.Text.Json.Nodes;
using Avalonia;
using DeskBuddy;
using DeskBuddy.Brain;
using DeskBuddy.Bridge;

CheckReactions();
CheckParallelChats();
CheckSkinSelection();
CheckRegistration();
CheckUsageAndDesktopEvents();
CheckDockAnchor();
CheckWorkingPoses();
if (args.Contains("--pipe"))
    await CheckPipe();
if (args.Contains("--art"))
{
    AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
    var sol = Skins.Resolve("sol", null);
    foreach (var frame in Enum.GetValues<Pose>())
    {
        using var image = sol.Load(frame);
        Check(image.PixelSize.Height == 640 && image.PixelSize.Width > 0,
            $"Sol frame {frame} is packaged and decodes.");
    }
    Console.WriteLine("All packaged Sol drawings decoded.");
    CheckTypingRender(sol);
    CheckIdleLoop(sol);
}
if (args.Contains("--usage"))
{
    var current = await CodexUsage.Read(CancellationToken.None);
    Check(current is not null, "Codex returned supported usage windows.");
    Console.WriteLine("Live Codex account usage read successfully.");
}
Console.WriteLine("Agent Buddy checks passed.");

static void CheckIdleLoop(Skin sol)
{
    const double delta = .0001;
    var period = TypingImage.IdlePeriod;
    for (var row = 0; row <= 20; row++)
    for (var column = 0; column <= 10; column++)
    {
        var x = column / 10d;
        var y = row / 20d;
        var first = TypingImage.Movement(x, y, 0, true);
        var last = TypingImage.Movement(x, y, period, true);
        var before = TypingImage.Movement(x, y, period - delta, true);
        var after = TypingImage.Movement(x, y, delta, true);
        Check(first == last, "Idle starts and ends in the same pose.");
        Check(Math.Abs((last.X - before.X) - (after.X - first.X)) < 1e-8 &&
              Math.Abs((last.Y - before.Y) - (after.Y - first.Y)) < 1e-8,
            "Idle velocity is continuous across the boundary.");
        if (y >= .65)
            Check(TypingImage.Movement(x, y, period / 2, true) == (0, 0), "Idle feet do not slide.");
    }
    using var standing = sol.Load(Pose.Stand);
    using var blink = sol.Load(Pose.Blink);
    Check(standing.PixelSize == blink.PixelSize, "Blink and idle share a pixel-aligned mesh.");
    Console.WriteLine("Idle loop verified: matching pose and velocity, feet pinned, blink textures aligned.");
}

static void CheckTypingRender(Skin sol)
{
    const int width = 391;
    const int height = 640;
    const int stride = width * 4;
    using var source = sol.Load(Pose.Work);
    Check(source.PixelSize == new PixelSize(width, height), "Typing regions match the shipped drawing.");
    var sprite = new TypingImage { Source = source };
    sprite.Measure(new Size(width, height));
    sprite.Arrange(new Rect(0, 0, width, height));
    var first = Capture(.08);
    var second = Capture(.39);
    var changed = 0;
    for (var y = 0; y < height; y++)
    for (var x = 0; x < width; x++)
    {
        var index = y * stride + x * 4;
        if (first.AsSpan(index, 4).SequenceEqual(second.AsSpan(index, 4)))
            continue;
        changed++;
        Check(y < height * .77, "Typing mesh leaves the shoes and floor anchor unchanged.");
    }
    Check(changed > 20, "Procedural finger motion changes the rendered frame.");
    Check(TypingImage.Movement(.4, .92, .3, false) == (0, 0) &&
        TypingImage.Movement(.12, .67, .3, false) == (0, 0), "Shoes and lower laptop are pinned.");
    Console.WriteLine($"Typing mesh verified: {changed} changed pixels with fixed shoes.");

    byte[] Capture(double time)
    {
        using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, height),
            new Vector(96, 96));
        sprite.SetTypingTime(time);
        image.Render(sprite);
        var buffer = new byte[stride * height];
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(buffer, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { image.CopyPixels(new PixelRect(0, 0, width, height), pin.AddrOfPinnedObject(), buffer.Length, stride); }
        finally { pin.Free(); }
        return buffer;
    }
}

static void CheckReactions()
{
    var clock = new ManualClock();
    var buddy = new Buddy(clock);
    const string sol = "gpt-sol";
    const string astra = "gpt-astra";
    buddy.Apply(new("UserPromptSubmit", "first", "a", sol, null));
    Check(buddy.Mood == Mood.Typing && buddy.Model == sol, "First prompt starts work.");
    buddy.Apply(new("PermissionRequest", "first", "a", sol, "Bash"));
    clock.Advance(TimeSpan.FromSeconds(1));
    buddy.Apply(new("UserPromptSubmit", "second", "b", astra, null));
    Check(buddy.Mood == Mood.Attention && buddy.Model == sol && buddy.WaitingCount == 1,
        "Permission takes priority over another chat.");
    buddy.Apply(new("Interrupt", "first", "a", sol, null));
    Check(buddy.Mood == Mood.Typing && buddy.Model == astra, "Interrupt clears the request.");
    buddy.Apply(new("PreToolUse", "first", "a", sol, "Bash"));
    Check(buddy.Model == astra, "Late tool cannot restart an interrupted turn.");
    buddy.Apply(new("Stop", "second", "b", astra, null));
    Check(buddy.Mood == Mood.Happy, "Successful stop celebrates.");
    clock.Advance(TimeSpan.FromSeconds(4));
    buddy.Tick();
    Check(buddy.Mood == Mood.Idle, "Celebration expires.");
    clock.Advance(TimeSpan.FromMinutes(5));
    buddy.ObserveDesktop(TimeSpan.FromSeconds(2), false);
    buddy.Tick();
    Check(buddy.Mood == Mood.Idle, "Codex inactivity cannot put Buddy to sleep when the PC is in use.");
    buddy.ObserveDesktop(TimeSpan.FromMinutes(5), false);
    buddy.Tick();
    Check(buddy.Mood == Mood.Sleep, "Idle companion sleeps.");
    buddy.Apply(new("UserPromptSubmit", "second", "c", astra, null));
    buddy.Apply(new("Stop", "second", "b", astra, null));
    Check(buddy.Mood == Mood.Typing, "An old Stop cannot end the new turn.");
    Check(buddy.IsDesktopAway, "Working Codex takes priority while the PC is idle.");
}

static void CheckSkinSelection()
{
    var sol = Skins.Resolve("auto", "gpt-sol-preview");
    var astra = Skins.Resolve("auto", "gpt-astra-preview");
    Check(sol.Id == "sol" && astra.Id == "astra", "Model name selects its family.");
    Check(Skins.Resolve("auto", "unknown").Id == "sol", "Sol is the default.");
    Check(Skins.Resolve("classic", "gpt-astra").Id == "classic", "Pinned skin wins.");
    Check(sol.PoseFor(Mood.Sleep) == Pose.Sleep && astra.PoseFor(Mood.Terminal) == Pose.Work
        && sol.PoseFor(Mood.Attention) == Pose.Attention && astra.PoseFor(Mood.Happy) == Pose.Happy,
        "Each main skin selects a drawing for each reaction.");
    Check(Skins.Resolve("luna", null).PoseFor(Mood.Attention) == Pose.Stand, "Base-only skin falls back.");
    Check(sol.PoseFor(Mood.Reading) == Pose.Reading && sol.PoseFor(Mood.Oops) == Pose.Oops
        && astra.PoseFor(Mood.Reading) == Pose.Work && astra.PoseFor(Mood.Oops) == Pose.Attention,
        "Sol has extra art and Astra reuses the base pose set.");
}

static void CheckParallelChats()
{
    var clock = new ManualClock();
    var buddy = new Buddy(clock);
    buddy.Apply(new("UserPromptSubmit", "one", "a", "gpt-sol", null));
    clock.Advance(TimeSpan.FromSeconds(1));
    buddy.Apply(new("UserPromptSubmit", "two", "b", "gpt-astra", null));
    buddy.Apply(new("PreToolUse", "two", "b", "gpt-astra", "Bash"));
    Check(buddy.Model == "gpt-sol" && buddy.Mood == Mood.Typing, "Background tools don't steal focus.");
    buddy.Apply(new("PermissionRequest", "two", "b", "gpt-astra", "Bash"));
    Check(buddy.Model == "gpt-sol" && buddy.OtherWaitingCount == 1, "Queued question remains visible in the counter.");
    buddy.Apply(new("Stop", "one", "a", "gpt-sol", null));
    Check(buddy.Model == "gpt-astra" && buddy.Mood == Mood.Attention && buddy.OtherWaitingCount == 0,
        "Stopping the tracked turn hands over to a waiting chat.");
}

static void CheckUsageAndDesktopEvents()
{
    var clock = new ManualClock();
    var options = new Settings { ReadUsage = true };
    var buddy = new Buddy(clock);
    buddy.Configure(options);
    using var limits = System.Text.Json.JsonDocument.Parse("""
        {"rateLimits":{"primary":{"usedPercent":90,"windowDurationMins":10080},"secondary":{"usedPercent":60,"windowDurationMins":300}}}
        """);
    var usage = CodexUsage.Parse(limits.RootElement);
    Check(usage?.FiveHours?.Left == 40 && usage.Week?.Left == 10, "Uses window duration, not order.");
    buddy.UpdateUsage(usage);
    Check(buddy.Mood == Mood.Tired, "Low weekly allowance triggers tired reaction.");
    buddy.Apply(new("UserPromptSubmit", "session", "run", "gpt-sol", null));
    Check(buddy.Mood == Mood.Typing, "Work takes priority over tiredness.");
    buddy.Apply(new("PreToolUse", "session", "run", "gpt-sol", "request_user_input"));
    Check(buddy.Mood == Mood.Attention && buddy.NeedsAnswer, "Input question is distinct from permission.");
    buddy.Apply(new("PostToolUse", "session", "run", "gpt-sol", "Bash", Failed: true));
    Check(buddy.Mood == Mood.Oops && !buddy.NeedsAnswer, "Tool failure reacts and clears waiting.");
    buddy.Apply(new("Interrupt", "session", "run", null, null));
    clock.Advance(TimeSpan.FromSeconds(5));
    buddy.ObserveDesktop(TimeSpan.FromMinutes(6), false);
    buddy.Tick();
    Check(buddy.Mood == Mood.Sleep, "Long system idle lets it sleep.");
    buddy.ObserveDesktop(TimeSpan.Zero, false);
    buddy.Tick();
    Check(buddy.Mood == Mood.Wake, "Returning to the computer wakes the mascot.");
    options.Focus = true;
    buddy.Configure(options);
    Check(buddy.Mood == Mood.Tired, "Focus suppresses playful reactions while preserving energy.");
    options.WeekThreshold = 0;
    buddy.UpdateUsage(usage);
    Check(buddy.Mood == Mood.Idle, "Zero threshold disables that allowance.");
    options.SleepWhenIdle = false;
    buddy.ObserveDesktop(TimeSpan.FromMinutes(30), false);
    buddy.Tick();
    Check(buddy.IsDesktopAway && buddy.Mood == Mood.Idle, "Standing AFK mode remains idle.");
}

static void CheckDockAnchor()
{
    var anchor = new DockAnchor();
    nint main = 15, popup = 22;
    nint At(nint focus, int ms, bool own = false, bool visible = true) =>
        anchor.Observe(focus, own, visible, TimeSpan.FromMilliseconds(ms));

    Check(At(main, 0, visible: false) == 0 && At(main, 400, visible: false) == main,
        "Dock only after a stable foreground window.");
    Check(At(popup, 500) == main && At(main, 600) == main, "A transient window never restarts travel.");
    Check(At(0, 700, own: true) == main && At(0, 1800, own: true) == main,
        "Opening Buddy's own panel retains the anchor.");
    Check(At(0, 2000) == main && At(0, 2400) == main && At(0, 2800) == 0,
        "Other foreground apps detach after a short grace period.");
    Check(At(main, 3000, visible: false) == 0 && At(main, 3400, visible: false) == main,
        "Restoring Codex can dock again.");
    Check(At(0, 3500, visible: false) == 0, "A minimized or closed anchor detaches immediately.");
    Check(SolClips.Blink.Frames.Single().Pose == Pose.Blink &&
        SolClips.BlinkPreview.Frames.Single().Pose == Pose.Blink &&
        SolClips.Stretch.Frames.Select(x => x.Pose).SequenceEqual(new[] { Pose.Stand, Pose.StretchIn,
            Pose.StretchMid, Pose.Stretch, Pose.StretchMid, Pose.StretchIn, Pose.Stand }),
        "Regular and preview blinks use the same complete drawing and stretching returns to standing.");
}

static void CheckWorkingPoses()
{
    var sol = Skins.Resolve("sol", null);
    Check(sol.PoseFor(Mood.Writing) == Pose.Work && sol.PoseFor(Mood.Note) == Pose.Writing &&
        sol.PoseFor(Mood.Terminal) == Pose.Terminal && sol.PoseFor(Mood.Agent) == Pose.Agent &&
        sol.PoseFor(Mood.Compact) == Pose.Compact, "Code, field notes and tool reactions have appropriate poses.");
    Check(Moods.PreviewMenu.Select(item => item.Mood).Order()
        .SequenceEqual(Enum.GetValues<Mood>()), "Every mood is available in the preview menu.");
    Mood[] opusClips = [Mood.Typing, Mood.Attention, Mood.Happy, Mood.Oops, Mood.Reading,
        Mood.Searching, Mood.Writing, Mood.Terminal, Mood.Web, Mood.Agent, Mood.Compact, Mood.Sleep,
        Mood.Wake, Mood.Yawn, Mood.Stretch, Mood.Tea, Mood.Look, Mood.Smug, Mood.Dance];
    Check(opusClips.All(mood => SolClips.Types(mood) || SolClips.For(mood) is { Frames.Length: >= 2 }) &&
        SolClips.Blink.Frames.Length == 1, "All twenty Opus idle and action sequences are defined.");
    Check(new[] { Mood.Typing, Mood.Writing, Mood.Web }.All(mood =>
        sol.PoseFor(mood) == Pose.Work && (SolClips.For(mood)?.Frames.All(x => x.Pose == Pose.Work) ?? true)),
        "Typing and editing hold one drawing throughout the animation.");
    var buddy = new Buddy();
    buddy.Apply(new("PreCompact", "manual", null, "gpt-sol", null));
    Check(buddy.Mood == Mood.Compact, "Manual compaction has a reaction outside an active turn.");
    buddy.Apply(new("PostCompact", "manual", null, "gpt-sol", null));
    Check(buddy.Mood == Mood.Idle, "Manual compaction clears on completion.");
    using var sample = System.Text.Json.JsonDocument.Parse("""
        {"hook_event_name":"PreToolUse","session_id":"test","tool_name":"Bash","tool_input":{"command":"rg secret ./local"}}
        """);
    Check(CodexEvent.FromHook(sample.RootElement) is { Tool: "Grep" },
        "Shell search is classified into an allowlisted reaction.");
}

static void CheckRegistration()
{
    var temp = Directory.CreateTempSubdirectory("agent-buddy-checks-");
    var path = Path.Combine(temp.FullName, "hooks.json");
    var originalHome = Environment.GetEnvironmentVariable("CODEX_HOME");
    try
    {
        Environment.SetEnvironmentVariable("CODEX_HOME", temp.FullName);
        const string existing = """
            {"description":"fixture","hooks":{"PreToolUse":[{"hooks":[{"type":"command","command":"test"}]}],"Stop":[]}}
            """;
        File.WriteAllText(path, existing);
        HookRegistration.SetInstalled(true);
        HookRegistration.SetInstalled(true);
        Check(HookRegistration.IsInstalled(), "Registration detects the current installation.");
        Check(JsonNode.Parse(File.ReadAllText(path))!["hooks"]!["PreToolUse"]!.AsArray().Count == 2,
            "Installing twice adds only one handler.");
        HookRegistration.SetInstalled(false);
        var after = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var hooks = after["hooks"]!.AsObject();
        Check(after["description"]!.GetValue<string>() == "fixture" &&
            JsonNode.DeepEquals(JsonNode.Parse(existing)!["hooks"]!["PreToolUse"], hooks["PreToolUse"]) &&
            hooks.Where(pair => pair.Key != "PreToolUse").All(pair => pair.Value is JsonArray { Count: 0 }) &&
            !HookRegistration.IsInstalled(), "Disconnect preserves the original handlers and removes Buddy's.");
    }
    finally
    {
        Environment.SetEnvironmentVariable("CODEX_HOME", originalHome);
        File.Delete(path);
        temp.Delete();
    }
}

static async Task CheckPipe()
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var received = new TaskCompletionSource<CodexEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
    var listen = CodexPipe.Listen(e => received.TrySetResult(e), timeout.Token);
    try
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(typeof(CodexEvent).Assembly.Location);
        start.ArgumentList.Add("--agent-buddy-hook");
        using var hook = Process.Start(start) ?? throw new InvalidOperationException("Hook did not start.");
        await hook.StandardInput.WriteAsync("""
            {"hook_event_name":"PermissionRequest","session_id":"test-session","turn_id":"test-turn","model":"gpt-sol","tool_name":"Bash","tool_input":{"command":"fixture"},"prompt":"fixture"}
            """);
        hook.StandardInput.Close();
        var actual = await received.Task.WaitAsync(timeout.Token);
        await hook.WaitForExitAsync(timeout.Token);
        Check(hook.ExitCode == 0 && actual == new CodexEvent("PermissionRequest", "test-session",
            "test-turn", "gpt-sol", "Bash"), "Hook process forwards only metadata.");
    }
    finally
    {
        timeout.Cancel();
        await listen;
    }
}

static void Check(bool result, string message)
{
    if (!result)
        throw new InvalidOperationException(message);
}

sealed class ManualClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan span) => now += span;
}
