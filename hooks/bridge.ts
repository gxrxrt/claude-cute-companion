// The mod's end of the bridge to the desk-buddy app (app/DeskBuddy): what happens
// in this session, posted to the app on this computer when one runs. With no app,
// it stays quiet and looks again now and then.
//
// The app writes ~/.claude/desk-buddy/bridge.json ({ port, token }) and listens on
// 127.0.0.1 only; docs/PLAN.md has the protocol. Pure: the requests themselves are
// made in register.ts, where `$` is.

export type BridgeEvent = {
  kind: string
  tool?: string
  file?: string
  cmd?: string
  site?: string
  reason?: string
  durationMs?: number
  limits?: Record<string, number>
  context?: number
}

export type BridgeRequest = { method: string; headers: Record<string, string>; body: string }

// How long after a failed look before the next one.
const RETRY_MS = 20_000

export class BridgeLink {
  url: string | null = null
  session = ''
  project = ''
  model = ''
  isLooking = false
  // Events that came while a look was under way, sent once it finds the app.
  pending: BridgeEvent[] = []
  private token = ''
  private lastLook = -Infinity

  /** Who this session is: its id and the project folder's name. */
  name(session: string, root: string) {
    this.session = session
    this.project = root.split(/[\\/]/).filter(Boolean).pop() ?? root
  }

  /** Whether to look for the app now; marks the look as begun. */
  startLook(now: number): boolean {
    if (this.isLooking || this.url || now - this.lastLook < RETRY_MS) return false
    this.isLooking = true
    this.lastLook = now
    return true
  }

  connect(found: { url: string; token: string }) {
    this.url = found.url
    this.token = found.token
  }

  drop() {
    this.url = null
  }

  /** Keeps an event for after the first look (or the one under way); a few at most. */
  hold(e: BridgeEvent) {
    if ((this.isLooking || !this.session) && this.pending.length < 20) this.pending.push(e)
  }

  /** The events held during the look, now it is over. */
  takePending(): BridgeEvent[] {
    const out = this.pending
    this.pending = []
    return out
  }

  /** The POST of one event, named by this session. */
  request(e: BridgeEvent): BridgeRequest {
    return {
      method: 'POST',
      headers: { Authorization: 'Bearer ' + this.token, 'Content-Type': 'application/json' },
      body: JSON.stringify({ session: this.session, project: this.project, model: this.model, ...e }),
    }
  }
}

/** bridge.json's port and token, or null for a file that is not one. */
export function parseBridgeFile(text: string): { url: string; token: string } | null {
  try {
    const found = JSON.parse(text) as { port?: unknown; token?: unknown }
    if (typeof found.port !== 'number' || typeof found.token !== 'string') return null
    return { url: 'http://127.0.0.1:' + found.port, token: found.token }
  } catch {
    return null
  }
}

/**
 * Where bridge.json may be: under the home folder, found from where this mod is
 * installed (beneath ~/.claude) or from a user folder in that path.
 */
export function bridgeFiles(pluginRoot: string): string[] {
  const homes = new Set<string>()
  const installed = /^(.*?)[\\/]\.claude[\\/]/.exec(pluginRoot)
  if (installed) homes.add(installed[1]!)
  const user = /^([A-Za-z]:[\\/](?:Users|Documents and Settings)[\\/][^\\/]+|\/home\/[^/]+|\/Users\/[^/]+)/.exec(pluginRoot)
  if (user) homes.add(user[1]!)
  return [...homes].map(home => home.replace(/\\/g, '/') + '/.claude/desk-buddy/bridge.json')
}
