# desk-buddy app: plan

A small desktop pet that lives on the Windows desktop, outside any Claude window,
and reacts to what Claude Code is doing in every session. The mod we already have
becomes its bridge.

## Why an app, not only a mod

| | mod alone | app + mod |
| --- | --- | --- |
| Where she is | inside one session's chat, only once it has started | on the desktop, always, over any window |
| Sessions | one | all of them at once (a badge says which wait for you) |
| Input | a heart button | drag, click, double-click, right-click menu, hover |
| Art | Svg only (a PNG works in a plain Svg; an interactive one blocks it) | anything: layered PNGs, real animation, sound |
| Settings | `/buddy` commands | a settings window |

Checked on 2026-11-20 with a probe mod: the desktop draws a PNG inside a plain `Svg`,
not inside one drawn with `isInteractive`. So the in-chat mascot can keep showing the
same drawings, without hover effects inside the picture.

## Architecture

```
Claude Code session ── mod (desk-buddy) ──HTTP POST──▶ desk-buddy app (127.0.0.1)
Claude Code session ── mod (desk-buddy) ──┘                │
                                                           ├─ pet window (transparent, topmost)
CLI session without mods ── settings hook ──┘              ├─ tray icon, settings window
                                                           └─ state: sessions, moods, limits
```

- **The app** owns everything she does: moods, lines, timing, art, settings.
- **The mod** is a thin bridge: it sends what happens (`turn.start`, each tool call with
  its file/command/site, `turn.complete`, a permission prompt or question, compaction,
  `session.measure` with limits and context fill, model changes) with the session's id,
  project folder and title. `$.http.fetch` reaches `http://127.0.0.1:<port>`.
- **App → mod**, when needed later: the mod polls `GET /commands` on its clock (for
  example "focus this session" or "show the in-chat mascot").
- **Without the mod**: a Claude Code `settings.json` command hook (`curl` to the same
  endpoint) covers terminal sessions that do not load mods. Less detail, same app.
- **Discovery and security**: the app listens on 127.0.0.1 only (first free port of
  47821-47840) and writes `~/.claude/desk-buddy/bridge.json` with the port and a fresh
  random token. The mod finds that file from its own install path (mods live beneath
  `~/.claude`), as `$` has no home folder; events without the token get a 401.
- **Timing**: events that come before the mod has found the app (the first prompt
  right after start) wait in a short queue; with no app, the mod looks again every
  20 s at most, on its 30 s ping.

### Bridge protocol (v1)

`POST /v1/event`, JSON, header `Authorization: Bearer <token>`:

```json
{
  "session": "local_…", "project": "claude-cute-companion", "title": "…",
  "model": "claude-opus-5-5",
  "kind": "hello | turn.start | tool | tool.done | attention | turn.done | compact | measure | model | ping | bye",
  "tool": "Read", "file": "main.ts", "cmd": "git status", "site": "github.com",
  "reason": "answer | aborted | error",
  "limits": { "five_hour": 42.5, "seven_day": 30 }, "context": 61
}
```

`reason`: turn.done `answer | aborted | error`; attention `ask` (permission prompt),
`question` (AskUserQuestion), `card` (the desktop app's question card); tool.done
`error`; compact `start | done`. `durationMs` on turn.done.

`GET /v1/health` answers `{ "version": 1 }` without a token; the mod checks it before
its first event and stays quiet when no app is running. The app forgets a session
that sends nothing (not even its ping) for 3 minutes.

## Stack

Recommended: **WPF on .NET 8**. Windows only, which is where this runs; the toolchain
(Rider, Visual Studio) is already here; a transparent topmost window with per-pixel
hit testing (clicks fall through transparent pixels), Storyboard animation of layers,
`NotifyIcon` for the tray, `HttpListener` for the bridge, a single small exe.

Alternative: **Avalonia** (same XAML style, also macOS/Linux) if she should ever run
elsewhere. Tauri or Electron would need Rust or Node, neither installed here.

## How she animates

Not frame-by-frame AI drawings (each frame comes out a slightly different girl), but a
**puppet**: one drawing per pose, cut into layers that the app moves.

- Layers: body, head, hair back, hair front, eyes (open, half, closed, happy `^ ^`,
  surprised), mouth (smile, open, `o`, wobbly), arms where a pose moves them, extras
  (laptop, book, mug, sparkles, `!`, `z`).
- Motion in code: breathing (slight vertical scale), blinking (eye layers), head tilt,
  bob/bounce, squash on landing, waving (arm layer rotates at the shoulder), swaying.
- A handful of poses (standing, sitting with laptop, reading, waving, cheering,
  sleeping) cover every mood; expressions swap on top.

## Milestones

1. **M1, she is on the desktop.** (done) WPF app: transparent window, the girl (first art from
   the brief), breathing and blinking, drag to move (position remembered), tray icon
   with Quit. No bridge yet.
2. **M2, she knows what Claude does.** (done, but the hook for sessions without mods)
   HTTP bridge with token; the mod sends its events and keeps `/buddy` for the
   in-chat mascot; her moods move her (bob, tilt, hop, shake, droop) and a speech
   bubble (a window of its own) says lines ported from `hooks/talk.ts`; several
   sessions at once, a badge counting the ones waiting for you.
3. **M3, she is alive.** Idle life (yawn, stretch, tea, look around, sleep after a
   while), petting on click, energy from limits, context fill, sounds (off by default).
4. **M4, polish.** Settings window (skin, size, lines on/off, tired threshold, sounds,
   autostart), skins per model, a toast when a session waits too long, installer.

## Rules for the art

Our own character, drawn for this project: the same genre as the pets people like
(a cute half-anime girl, clean line art, soft cel shading), but no copying anyone's
characters, outfits, names or logos, and nothing suggestive. The brief for drawing her
is `art/BRIEF.md`.
