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
- **Security**: the app listens on 127.0.0.1 only and checks a token from
  `%APPDATA%\desk-buddy\token`, which the mod reads with `$.fs`; any other local process
  cannot make her say things.

### Bridge protocol (v1)

`POST /v1/event`, JSON, header `Authorization: Bearer <token>`:

```json
{
  "session": "local_…", "project": "claude-cute-companion", "title": "…",
  "model": "claude-opus-5-5",
  "kind": "turn.start | tool | tool.done | attention | turn.done | compact | measure | bye",
  "tool": "Read", "file": "main.ts", "cmd": "git status", "site": "github.com",
  "reason": "answer | aborted | error",
  "limits": { "five_hour": 42.5, "seven_day": 30 }, "context": 61
}
```

`GET /v1/health` answers `{ "version": 1 }`; the mod checks it at session start and
stays quiet when no app is running.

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

1. **M1, she is on the desktop.** WPF app: transparent window, the girl (first art from
   the brief), breathing and blinking, drag to move (position remembered), tray icon
   with Quit. No bridge yet.
2. **M2, she knows what Claude does.** HTTP bridge, token, mod rewritten as the bridge
   (keeps `/buddy` for the in-chat mascot), moods and speech bubble with lines
   (`hooks/talk.ts` ported), several sessions with a "waiting for you" badge.
3. **M3, she is alive.** Idle life (yawn, stretch, tea, look around, sleep after a
   while), petting on click, energy from limits, context fill, sounds (off by default).
4. **M4, polish.** Settings window (skin, size, lines on/off, tired threshold, sounds,
   autostart), skins per model, a toast when a session waits too long, installer.

## Rules for the art

Our own character, drawn for this project: the same genre as the pets people like
(a cute half-anime girl, clean line art, soft cel shading), but no copying anyone's
characters, outfits, names or logos, and nothing suggestive. The brief for drawing her
is `art/BRIEF.md`.
