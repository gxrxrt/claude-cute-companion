// Drawn sprites: frames made outside the mod (tools/import_sprites.py writes
// them into sprites.ts). Pure functions over the pack: no `$`, no I/O.
//   svg()   -> one SVG holding every frame of a mood; CSS steps through them,
//              so the surface animates her without the mod redrawing
//   cells() -> one frame as a terminal Raster's packed cells

import { SKINS, packCells } from './art.js'
import type { Mood, Skin } from './art.js'

export type SpritePack = {
  /** Pixels per side of every frame. */
  size: number
  /** Index 1 is palette[0]; index 0 is transparent. */
  palette: string[]
  /** Per palette color: 'hair', 'hood' or '' (kept as drawn). */
  groups: string[]
  /** Per group, its most common color: what a skin's own color replaces. */
  anchors: { hair?: string; hood?: string }
  /** Frames as base64 runs of (length, index) bytes. */
  moods: Record<string, { fps: number; frames: string[] }>
}

// A mood with no frames of its own borrows the nearest one that has some.
const FALLBACK: Partial<Record<Mood | 'pet', Mood[]>> = {
  searching: ['reading'],
  web: ['reading', 'searching'],
  writing: ['typing'],
  terminal: ['typing', 'writing'],
  agent: ['attention'],
  compact: ['typing'],
  wake: ['oops', 'attention'],
  yawn: ['sleep', 'idle'],
  stretch: ['happy', 'idle'],
  sip: ['idle'],
  look: ['idle'],
  smug: ['happy'],
  dance: ['happy'],
  pet: ['happy'],
  tired: ['sleep', 'idle'],
}

const B64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
const B64_INDEX = new Map([...B64].map((ch, i) => [ch, i]))

function unbase64(s: string): Uint8Array {
  const clean = s.replace(/=+$/, '')
  const out = new Uint8Array(Math.floor((clean.length * 3) / 4))
  let bits = 0
  let acc = 0
  let o = 0
  for (const ch of clean) {
    acc = (acc << 6) | (B64_INDEX.get(ch) ?? 0)
    bits += 6
    if (bits >= 8) {
      bits -= 8
      out[o++] = (acc >> bits) & 255
    }
  }
  return out
}

// ---------------------------------------------------------------- colors

type Hsl = [number, number, number]

function rgbOf(hex: string): [number, number, number] {
  const n = parseInt(hex.slice(1), 16)
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255]
}

function hslOf(hex: string): Hsl {
  const [r, g, b] = rgbOf(hex).map(v => v / 255) as [number, number, number]
  const max = Math.max(r, g, b)
  const min = Math.min(r, g, b)
  const l = (max + min) / 2
  if (max === min) return [0, 0, l]
  const d = max - min
  const s = l > 0.5 ? d / (2 - max - min) : d / (max + min)
  let h = max === r ? (g - b) / d + (g < b ? 6 : 0) : max === g ? (b - r) / d + 2 : (r - g) / d + 4
  return [h * 60, s, l]
}

function hexOf([h, s, l]: Hsl): string {
  const k = (n: number) => (n + h / 30) % 12
  const a = s * Math.min(l, 1 - l)
  const f = (n: number) => l - a * Math.max(-1, Math.min(k(n) - 3, Math.min(9 - k(n), 1)))
  return '#' + [f(0), f(8), f(4)].map(v => Math.round(Math.max(0, Math.min(1, v)) * 255).toString(16).padStart(2, '0')).join('')
}

const clamp01 = (v: number) => Math.max(0, Math.min(1, v))

// `color` moved from its group's `anchor` to `target`. Shading carries over in
// proportion: a shade at half the anchor's lightness lands at half the
// target's, a highlight goes as far toward white; a little of the drawn hue
// shift is kept, so shadows that lean blue still lean a bit, on any skin.
export function recolor(color: string, anchor: string, target: string): string {
  const [ch, cs, cl] = hslOf(color)
  const [ah, as, al] = hslOf(anchor)
  const [th, ts, tl] = hslOf(target)
  let dh = ch - ah
  if (dh > 180) dh -= 360
  if (dh < -180) dh += 360
  dh = Math.max(-12, Math.min(12, dh * 0.3))
  const ratio = as > 0 ? cs / as : 1
  const l = cl <= al ? (al > 0 ? tl * (cl / al) : tl) : tl + (1 - tl) * ((cl - al) / (1 - al || 1))
  return hexOf([(th + dh + 360) % 360, clamp01(ts * ratio), clamp01(l)])
}

// ---------------------------------------------------------------- kit

export class SpriteKit {
  private readonly cellsCache = new Map<string, Uint8Array>()
  private readonly svgCache = new Map<string, string>()
  private readonly paletteCache = new Map<Skin, string[]>()

  constructor(readonly pack: SpritePack | null) {}

  /** The mood whose frames draw `mood`, or null when there are none. */
  resolve(mood: Mood | 'pet'): string | null {
    const moods = this.pack?.moods
    if (!moods) return null
    if (moods[mood]?.frames.length) return mood
    for (const other of FALLBACK[mood] ?? []) if (moods[other]?.frames.length) return other
    return moods.idle?.frames.length ? 'idle' : null
  }

  has(mood: Mood | 'pet'): boolean {
    return this.resolve(mood) !== null
  }

  frameCount(mood: Mood | 'pet'): number {
    const key = this.resolve(mood)
    return key ? this.pack!.moods[key]!.frames.length : 0
  }

  palette(skin: Skin): string[] {
    const hit = this.paletteCache.get(skin)
    if (hit) return hit
    const pack = this.pack!
    const p = SKINS[skin]
    const targets: Record<string, string> = { hair: p.hair, hood: p.hoodie }
    const out = pack.palette.map((color, i) => {
      const group = pack.groups[i] as 'hair' | 'hood' | ''
      const anchor = group ? pack.anchors[group] : undefined
      return group && anchor ? recolor(color, anchor, targets[group]!) : color
    })
    this.paletteCache.set(skin, out)
    return out
  }

  private frame(key: string, i: number): Uint8Array {
    const id = key + '|' + i
    const hit = this.cellsCache.get(id)
    if (hit) return hit
    const pack = this.pack!
    const runs = unbase64(pack.moods[key]!.frames[i]!)
    const out = new Uint8Array(pack.size * pack.size)
    let o = 0
    for (let r = 0; r + 1 < runs.length; r += 2) {
      out.fill(runs[r + 1]!, o, o + runs[r]!)
      o += runs[r]!
    }
    this.cellsCache.set(id, out)
    return out
  }

  // One frame as one path per color: a run of pixels is `M x y h w v1 h-w z`.
  private frameSvg(key: string, i: number, colors: string[]): string {
    const S = this.pack!.size
    const cells = this.frame(key, i)
    const paths = new Map<number, string>()
    for (let y = 0; y < S; y++) {
      let x = 0
      while (x < S) {
        const v = cells[y * S + x]!
        let w = 1
        while (x + w < S && cells[y * S + x + w] === v) w++
        if (v) paths.set(v, (paths.get(v) ?? '') + `M${x} ${y}h${w}v1h-${w}z`)
        x += w
      }
    }
    let out = ''
    for (const [v, d] of paths) out += `<path fill="${colors[v - 1]}" d="${d}"/>`
    return out
  }

  // Every frame of `key` in one group; frame i shows during its slice of the
  // loop. Frame 0 shows where CSS animation does not run.
  private loop(key: string, cls: string, colors: string[]): { css: string; body: string } {
    const { fps, frames } = this.pack!.moods[key]!
    const n = frames.length
    const dur = n / Math.max(1, fps)
    let body = ''
    for (let i = 0; i < n; i++) {
      const delay = n > 1 ? -(((n - i) % n) * dur) / n : 0
      const style = n > 1 ? ` style="animation-delay:${delay.toFixed(3)}s"` : ''
      body += `<g class="${cls}f${i === 0 ? ' z' : ''}"${style}>${this.frameSvg(key, i, colors)}</g>`
    }
    const slice = (100 / n).toFixed(3)
    const css =
      n > 1
        ? `@keyframes ${cls}k{0%{opacity:1}${slice}%{opacity:0}100%{opacity:0}}` +
          `.${cls}f{opacity:0;animation:${cls}k ${dur.toFixed(3)}s step-end infinite}.${cls}f.z{opacity:1}`
        : ''
    return { css, body: `<g class="${cls}">${body}</g>` }
  }

  /**
   * Her in `mood`, animated, `px` CSS pixels square. With `hover` (a mood),
   * the pointer over her swaps to that loop (an Svg drawn `isInteractive`).
   */
  svg(skin: Skin, mood: Mood | 'pet', px: number, hover?: Mood | 'pet'): string | null {
    const key = this.resolve(mood)
    if (!key) return null
    const hoverKey = hover ? this.resolve(hover) : null
    const id = `${skin}|${key}|${px}|${hoverKey ?? ''}`
    const hit = this.svgCache.get(id)
    if (hit) return hit

    const S = this.pack!.size
    const colors = this.palette(skin)
    const main = this.loop(key, 'm', colors)
    let css = main.css + '.m,.h{shape-rendering:crispEdges}'
    let body = main.body
    if (hoverKey && hoverKey !== key) {
      const alt = this.loop(hoverKey, 'h', colors)
      css += alt.css + '.h{display:none}svg:hover .m{display:none}svg:hover .h{display:inline}'
      body += alt.body
    }
    const shadow = `<ellipse cx="${S / 2}" cy="${S - 1.2}" rx="${(S * 0.3).toFixed(1)}" ry="${(S * 0.045).toFixed(1)}" fill="#000" opacity="0.28"/>`
    const out =
      `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${S} ${S}" width="${px}" height="${px}">` +
      `<style>${css}</style>${shadow}${body}</svg>`
    this.svgCache.set(id, out)
    return out
  }

  /**
   * Frame `tick` (wrapping) of `mood` as packed Raster cells, `n` pixels
   * square: shrunk by the color most of each block has, or grown by repeats.
   */
  cells(skin: Skin, mood: Mood | 'pet', tick: number, n: number): string | null {
    const key = this.resolve(mood)
    if (!key) return null
    const count = this.pack!.moods[key]!.frames.length
    const i = ((tick % count) + count) % count
    const id = `cells|${skin}|${key}|${i}|${n}`
    const hit = this.svgCache.get(id)
    if (hit) return hit

    const S = this.pack!.size
    const src = this.frame(key, i)
    const colors = this.palette(skin).map(rgbOf)
    const px = new Uint8Array(n * n * 4)
    for (let y = 0; y < n; y++) {
      for (let x = 0; x < n; x++) {
        const sx0 = Math.floor((x * S) / n)
        const sx1 = Math.max(sx0 + 1, Math.floor(((x + 1) * S) / n))
        const sy0 = Math.floor((y * S) / n)
        const sy1 = Math.max(sy0 + 1, Math.floor(((y + 1) * S) / n))
        const votes = new Map<number, number>()
        let solid = 0
        let total = 0
        for (let sy = sy0; sy < sy1; sy++) {
          for (let sx = sx0; sx < sx1; sx++) {
            const v = src[sy * S + sx]!
            total++
            if (!v) continue
            solid++
            votes.set(v, (votes.get(v) ?? 0) + 1)
          }
        }
        if (solid * 2 < total) continue
        let best = 0
        let bestN = 0
        for (const [v, c] of votes) if (c > bestN) { best = v; bestN = c }
        const [r, g, b] = colors[best - 1]!
        const o = (y * n + x) * 4
        px[o] = r
        px[o + 1] = g
        px[o + 2] = b
        px[o + 3] = 255
      }
    }
    const out = packCells(px, n)
    this.svgCache.set(id, out)
    return out
  }
}
