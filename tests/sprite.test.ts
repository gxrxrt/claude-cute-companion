import { expect, test } from 'claude-code/testing'

import { SKINS } from '../hooks/art.js'
import { SpriteKit, recolor } from '../hooks/sprite.js'
import type { SpritePack } from '../hooks/sprite.js'

// 4 by 4: a hair row, a hoodie row; two frames of idle, one of happy.
// Runs are (length, index) bytes, base64.
const run = (...bytes: number[]) => btoa(String.fromCharCode(...bytes))
const PACK: SpritePack = {
  size: 4,
  palette: ['#f28c28', '#3fae49', '#ffdcc4'],
  groups: ['hair', 'hood', ''],
  anchors: { hair: '#f28c28', hood: '#3fae49' },
  moods: {
    idle: { fps: 4, frames: [run(4, 1, 4, 3, 4, 2, 4, 0), run(4, 1, 4, 3, 4, 2, 2, 0, 2, 2)] },
    happy: { fps: 8, frames: [run(16, 3)] },
  },
}

test('a skin replaces each group anchor with its own color, other colors stay', () => {
  const kit = new SpriteKit(PACK)
  const p = kit.palette('sonnet')
  expect(p[0]).toBe(SKINS.sonnet.hair.toLowerCase())
  expect(p[1]).toBe(SKINS.sonnet.hoodie.toLowerCase())
  expect(p[2]).toBe('#ffdcc4')
  // a shade lighter than the anchor stays lighter on the new skin
  const light = recolor('#ffb95e', '#f28c28', SKINS.fable.hair)
  expect(light).not.toBe(SKINS.fable.hair.toLowerCase())
})

test('the svg holds every frame and steps through them with CSS', () => {
  const kit = new SpriteKit(PACK)
  const svg = kit.svg('opus', 'idle', 120)!
  expect(svg.match(/<g class="mf/g)?.length).toBe(2)
  expect(svg).toContain('@keyframes mk')
  expect(svg).toContain('step-end infinite')
  // the pointer on her swaps to the petting loop (happy, by fallback)
  const hover = kit.svg('opus', 'idle', 120, 'pet')!
  expect(hover).toContain('svg:hover .h{display:inline}')
  expect(hover.length).toBeLessThan(131072)
})

test('moods without frames borrow a near one, and no pack draws nothing', () => {
  const kit = new SpriteKit(PACK)
  expect(kit.resolve('dance')).toBe('happy')
  expect(kit.resolve('terminal')).toBe('idle')
  expect(new SpriteKit(null).svg('opus', 'idle', 120)).toBe(null)
  expect(new SpriteKit(null).cells('opus', 'idle', 0, 16)).toBe(null)
})

test('terminal cells are a frame scaled to the asked size', () => {
  const kit = new SpriteKit(PACK)
  const a = kit.cells('opus', 'idle', 0, 8)!
  const b = kit.cells('opus', 'idle', 1, 8)!
  // 8 columns by 4 rows, 3 words of 4 bytes per cell
  expect(atob(a).length).toBe(8 * 4 * 12)
  expect(a).not.toBe(b)
  expect(kit.cells('opus', 'idle', 2, 8)).toBe(a)
})
