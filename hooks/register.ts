import type { Register } from 'claude-code'

import { SKIN_IDS, SKIN_NAMES, cellsFor, skinOfModel, svgFor } from './art.js'
import type { Mood, Skin } from './art.js'
import { SpriteKit } from './sprite.js'
import { SPRITES } from './sprites.js'
import { BridgeLink, bridgeFiles, parseBridgeFile } from './bridge.js'
import type { BridgeEvent } from './bridge.js'
import { contextOfCall, lineFor } from './talk.js'
import type { TalkContext } from './talk.js'

const PANE = 'desk-buddy'
// Drawn sprites, when tools/import_sprites.py has imported some; she is drawn
// in code otherwise, and for any mood the sprites have no frames for.
const kit = new SpriteKit(SPRITES)
// What happens here, sent to the desk-buddy app on this computer when one runs.
const link = new BridgeLink()
const HEX = /^#[0-9a-fA-F]{6}$/
// Pixels on the terminal (Raster, cut to the rows the band has) and on the
// remote surfaces (Svg, CSS pixels).
const SIZES: Record<string, { cells: number; svg: number }> = {
  s: { cells: 16, svg: 88 },
  m: { cells: 24, svg: 120 },
  l: { cells: 32, svg: 160 },
}

// The app's own backgrounds, one per theme, that the band melts into.
const THEMES = { dark: '#151515', light: '#faf9f5' } as const

// The settings row's words; what she says is in talk.ts.
const LABELS = {
  ru: { theme: 'Фон:', dark: 'Тёмный', light: 'Светлый', off: 'Без фона' },
  en: { theme: 'Background:', dark: 'Dark', light: 'Light', off: 'None' },
} as const

// The mascot's state. Plain variables: they only matter while the module lives,
// and the preferences are saved in $.store.
let mood: Mood = 'idle'
let variant = 0
let skinAuto: Skin = 'opus'
let skinPin: Skin | null = null
let size = 'm'
let isHidden = false
// What the band is painted with, to melt into the app's own background (the
// dark theme's); null leaves the card the app draws behind her as it is.
let backdrop: string | null = '#151515'
let lang: 'ru' | 'en' = 'ru'
// The little settings row under her caption, opened by the gear.
let isSettingsOpen = false
let ticks = 0
// Sprite frames on the terminal step faster than the mood clock: one per
// 150 ms tick while a terminal draws her.
let frameTick = 0
let isTerminalSeen = false
let hold = 0
let then: Mood = 'idle'
// Life between turns: ticks since anything happened, when the next fidget
// comes, whether it is night where the person sits.
let idleTicks = 0
let nextFidget = 25
let isNight = false
let isTurnRunning = false
let turnHadError = false
// The desktop's next-step card with a question hides the band while it shows,
// so she moves under the last reply meanwhile. The card is the app's own
// `wrap_up` tool asked with a question; the next turn, or the band drawn again
// (the card dismissed), ends it.
let isCardUp = false
let lastDrawnMood: Mood = 'idle'
// What she says (talk.ts): picked when her mood changes, and now and then
// while idle. `isChatty` false keeps to one plain line per mood.
let isChatty = true
let say = ''
let callContext: Pick<TalkContext, 'file' | 'cmd' | 'site'> = {}
// Energy: percent left of the tighter rate-limit window, and of the context
// window filled (session.measure). Below `tiredAt` percent she rests; 0 never.
let energyLeft: number | undefined
let contextFill: number | undefined
let tiredAt = 20
let isTiredPreview = false
// While the desk-buddy app runs, she lives on the desktop and leaves the chat;
// `/buddy chat on` keeps her in both.
let isInChatAlongside = false
let turnEndTick = 0
const seenReplies = new Set<string>()
let lastReplyId: string | null = null

// What Claude's tools look like on her. A subagent's own calls are left out.
const TOOL_MOODS: Record<string, Mood> = {
  Read: 'reading',
  NotebookRead: 'reading',
  Grep: 'searching',
  Glob: 'searching',
  LS: 'searching',
  ToolSearch: 'searching',
  Edit: 'writing',
  MultiEdit: 'writing',
  Write: 'writing',
  NotebookEdit: 'writing',
  Bash: 'terminal',
  PowerShell: 'terminal',
  Monitor: 'terminal',
  WebSearch: 'web',
  WebFetch: 'web',
  Agent: 'agent',
  Task: 'agent',
}
// After a turn, five minutes of nothing puts her to sleep (600 ms ticks).
const SLEEP_TICKS = 500
// Moods she drifts through between turns, and how long each lasts.
const FIDGETS: [Mood, number][] = [['yawn', 4], ['stretch', 4], ['sip', 8], ['look', 6]]
// Calm moods: the nightcap stays on through these.
const CALM: Mood[] = ['idle', 'sleep', 'wake', 'yawn', 'stretch', 'sip', 'look', 'tired']
// Moods that animate at half speed.
const SLOW: Mood[] = ['sleep', 'sip', 'look', 'tired']

function toolMood(tool: string): Mood | undefined {
  if (TOOL_MOODS[tool]) return TOOL_MOODS[tool]
  if (/browser|chrome/i.test(tool)) return 'web'
  return undefined
}

function setMood(next: Mood, holdTicks = 0, after: Mood = 'idle') {
  mood = next
  variant = 0
  hold = holdTicks
  then = after
  say = lineOf(next)
}

function lineOf(m: Mood): string {
  const context: TalkContext = {
    ...callContext,
    left: energyLeft,
    ctx: contextFill,
    skin: skinPin ?? skinAuto,
    isNight,
  }
  return lineFor(lang, m, context, isChatty, Math.random())
}

function isTired(): boolean {
  if (isTiredPreview) return true
  return tiredAt > 0 && energyLeft !== undefined && energyLeft < tiredAt
}

// Anything that happened: she wakes up, and fidgets start over.
function stir() {
  idleTicks = 0
  nextFidget = 20 + Math.floor(Math.random() * 25)
}

function captionOf(skin: Skin): string {
  if (!say) say = lineOf(mood)
  return SKIN_NAMES[skin] + ' · ' + say
}

// ---------------------------------------------------------------- bridge
// Requests to the desk-buddy app (bridge.ts keeps the state). Never awaited by a
// hook that has anything better to do, and never throwing.

async function bridgeStart($: any, model: string) {
  link.model = model
  try {
    link.name(await $.session.id(), await $.session.root())
  } catch {
    // nothing to name the session by: nothing is sent
    return
  }
  await bridgeLook($)
}

// Reads bridge.json and asks the app whether it is there.
async function bridgeLook($: any) {
  if (!link.session || !link.startLook(Date.now())) return
  try {
    for (const file of bridgeFiles($.plugin.root)) {
      let text: string
      try {
        text = await $.fs.read(file)
      } catch {
        continue
      }
      const found = parseBridgeFile(text)
      if (!found) continue
      const health = await $.http.fetch(found.url + '/v1/health')
      if (!health.ok) continue
      link.connect(found)
      $.ui.invalidate('ui.render')
      link.isLooking = false
      bridgeSend($, { kind: 'hello' })
      for (const e of link.takePending()) bridgeSend($, e)
      return
    }
  } catch {
    // no app on this computer
  } finally {
    link.isLooking = false
    link.takePending()
  }
}

function bridgeSend($: any, e: BridgeEvent) {
  if (!link.url || !link.session) {
    link.hold(e)
    void bridgeLook($)
    return
  }
  void $.http
    .fetch(link.url + '/v1/event', link.request(e))
    .then((r: { ok: boolean }) => {
      if (!r.ok) bridgeDrop($)
    })
    .catch(() => bridgeDrop($))
}

// The app is gone: she comes back to the chat.
function bridgeDrop($: any) {
  link.drop()
  $.ui.invalidate('ui.render')
}

// She is drawn in the chat: not while the app shows her on the desktop.
function isInChat(): boolean {
  return !isHidden && (isInChatAlongside || !link.url)
}

function bridgeSetModel($: any, model: string) {
  if (model === link.model) return
  link.model = model
  bridgeSend($, { kind: 'model' })
}

// The last word as the session ends, within the time the engine gives.
async function bridgeBye($: any) {
  if (!link.url || !link.session) return
  try {
    await $.http.fetch(link.url + '/v1/event', link.request({ kind: 'bye' }))
  } catch {
    // the app is gone already
  }
}

function savePrefs($: any) {
  return $.store.set('prefs', { skin: skinPin, size, lang, isHidden, bg: backdrop ?? 'off', talk: isChatty, tiredAt, chat: isInChatAlongside })
}

// The biggest of 16, 24 that fits the room the band has, up to `want`.
function fit(want: number, columns: number, rows: number): number {
  let n = want
  if (columns < n) n = columns
  if ((rows - 1) * 2 < n) n = (rows - 1) * 2
  return Math.max(16, Math.floor(n / 8) * 8)
}

// She at the left, her caption beside her. `rows` and `columns` are the room
// the band has.
function draw($: any, e: any, rows: number, columns: number) {
  const { Box, Text, Button } = $.ui.resolve(e)
  // Raster exists on the terminal only, Svg everywhere else.
  const { Raster, Svg } = $.ui.resolve(e) as Record<string, any>
  const skin = skinPin ?? skinAuto
  const caption = captionOf(skin)
  const want = SIZES[size]!
  const night = isNight && CALM.includes(mood)

  let picture
  if (e.surface === 'terminal' && Raster) {
    isTerminalSeen = true
    const px = fit(want.cells, columns, rows)
    const cells = kit.cells(skin, mood, frameTick, px) ?? cellsFor(skin, mood, variant, px, night)
    picture = Raster({ key: 'buddy', columns: px, rows: px / 2, cells })
  } else if (Svg) {
    // A sprite animates itself (CSS), and the pointer on her pets her.
    const sprite = kit.svg(skin, mood, want.svg, 'pet')
    picture = sprite
      ? Svg({ source: sprite, alt: caption, width: want.svg, height: want.svg, isInteractive: e.surface === 'desktop' })
      : Svg({ source: svgFor(skin, mood, variant, want.svg, night), alt: caption, width: want.svg, height: want.svg })
  } else {
    picture = Text({ children: ['(' + caption + ')'] })
  }

  // A gear beside the caption opens a row to pick the backdrop: one per theme
  // of the app, or none.
  const words = LABELS[lang]
  const setBackdrop = (bg: string | null) => {
    backdrop = bg
    void savePrefs($)
    $.ui.invalidate('ui.render')
  }
  const choice = (key: string, label: string, bg: string | null) =>
    Button({
      key: 'bg-' + key,
      label: (backdrop === bg ? '• ' : '') + label,
      plain: true,
      dimColor: backdrop !== bg,
      onPress: () => setBackdrop(bg),
    })
  const gear = Button({
    key: 'settings',
    label: '⚙',
    plain: true,
    dimColor: !isSettingsOpen,
    onPress: () => {
      isSettingsOpen = !isSettingsOpen
      $.ui.invalidate('ui.render')
    },
  })
  // A heart pets her: a short purr, then back to what she was doing.
  const heart = Button({
    key: 'pet',
    label: '♥',
    plain: true,
    dimColor: mood !== 'pet',
    onPress: () => {
      if (mood !== 'pet') setMood('pet', 5, isTurnRunning ? 'typing' : 'idle')
      else hold = 5
      stir()
      $.ui.invalidate('ui.render')
    },
  })
  const lines = [
    Box({
      flexDirection: 'row',
      alignItems: 'center',
      gap: 1,
      children: [Text({ dimColor: true, children: [' ' + caption] }), heart, gear],
    }),
  ]
  if (isSettingsOpen) {
    lines.push(
      Box({
        flexDirection: 'row',
        alignItems: 'center',
        gap: 1,
        children: [
          Text({ dimColor: true, children: [' ' + words.theme] }),
          choice('dark', words.dark, THEMES.dark),
          choice('light', words.light, THEMES.light),
          choice('off', words.off, null),
        ],
      }),
    )
  }
  const content = [picture, Box({ flexDirection: 'column', children: lines })]
  if (!backdrop || e.surface === 'terminal') {
    return Box({ flexDirection: 'row', justifyContent: 'flex-start', alignItems: 'center', children: content })
  }

  // The app draws the band inside a card with a padding of its own, the rim it
  // shows around the backdrop. At the sides a negative margin stretches the
  // backdrop over it (the padding puts her back where she stood); above and
  // below, where the desktop takes no such margin, a strip on each edge covers
  // it, outside her own box so it never paints over her.
  const strip = (edge: 'top' | 'bottom') =>
    Box({ position: 'absolute', [edge]: -1, left: 0, right: 0, height: 1, backgroundColor: backdrop })
  return Box({
    flexDirection: 'row',
    justifyContent: 'flex-start',
    alignItems: 'center',
    backgroundColor: backdrop,
    marginX: -1,
    paddingX: 1,
    children: [strip('top'), strip('bottom'), ...content],
  })
}

// Her at the left of a survey, small and waving, the survey as the engine drew
// it taking the rest of the row. No backdrop: the survey's own card shows.
// Her under the last reply, waving at the question card below it.
function underReply($: any, e: any, reply: unknown) {
  const { Box, Text, Svg } = $.ui.resolve(e) as Record<string, any>
  if (!Svg) return reply
  const skin = skinPin ?? skinAuto
  const px = SIZES[size]!.svg
  return Box({
    flexDirection: 'column',
    children: [
      reply,
      Box({
        flexDirection: 'row',
        alignItems: 'center',
        children: [
          Svg({ source: kit.svg(skin, 'attention', px) ?? svgFor(skin, 'attention', ticks % 2, px), alt: SKIN_NAMES[skin], width: px, height: px }),
          Text({ dimColor: true, children: [' ' + SKIN_NAMES[skin] + ' · ' + (mood === 'attention' ? say : lineOf('attention'))] }),
        ],
      }),
    ],
  })
}

function besideSurvey($: any, e: any, survey: unknown) {
  const { Box, Svg } = $.ui.resolve(e) as Record<string, any>
  if (!Svg) return survey
  const skin = skinPin ?? skinAuto
  const px = SIZES.s!.svg
  return Box({
    flexDirection: 'row',
    alignItems: 'center',
    gap: 1,
    children: [
      Box({
        flexShrink: 0,
        children: [Svg({ source: kit.svg(skin, 'attention', px) ?? svgFor(skin, 'attention', variant, px), alt: SKIN_NAMES[skin], width: px, height: px })],
      }),
      Box({ flexGrow: 1, flexShrink: 1, children: [survey] }),
    ],
  })
}

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    await $.command.register({
      name: 'buddy',
      description: 'Show, hide or tune the mascot above the prompt',
      argumentHint: '[close | skin <name|auto> | size <s|m|l> | bg <dark|light|#rrggbb|off> | talk <on|off> | tired <0-100|preview> | chat <on|auto> | lang <ru|en>]',
      immediate: true,
    }).catch(() => {
      // another copy of the mod has /buddy already: this one still runs
    })

    const saved = await $.store.get('prefs')
    if (saved && typeof saved === 'object') {
      const prefs = saved as { skin?: string; size?: string; lang?: string; isHidden?: boolean; bg?: string; talk?: boolean; tiredAt?: number; chat?: boolean }
      if (prefs.talk === false) isChatty = false
      if (prefs.chat === true) isInChatAlongside = true
      if (typeof prefs.tiredAt === 'number' && prefs.tiredAt >= 0 && prefs.tiredAt <= 100) tiredAt = prefs.tiredAt
      if (prefs.bg === 'off') backdrop = null
      else if (prefs.bg && HEX.test(prefs.bg)) backdrop = prefs.bg
      if (prefs.skin && (SKIN_IDS as string[]).includes(prefs.skin)) skinPin = prefs.skin as Skin
      if (prefs.size && SIZES[prefs.size]) size = prefs.size
      if (prefs.lang === 'en' || prefs.lang === 'ru') lang = prefs.lang
      if (prefs.isHidden === true) isHidden = true
    }
    let model = ''
    try {
      model = await $.session.model()
      skinAuto = skinOfModel(model)
    } catch {
      // keep the default skin
    }
    void bridgeStart($, model)
    // The app learns a session is still there, and the bridge looks for an app
    // that started later.
    $.clock.every(30_000, () => bridgeSend($, { kind: 'ping' }))

    // No event says the model changed (/model, the app's picker): ask each tick,
    // so her look follows it at once rather than at the next prompt.
    let isAsking = false
    $.clock.every(600, () => {
      if (isAsking) return
      isAsking = true
      void $.session
        .model()
        .then(model => {
          bridgeSetModel($, model)
          const skin = skinOfModel(model)
          if (skin === skinAuto) return
          skinAuto = skin
          if (!skinPin) $.ui.invalidate('ui.render')
        })
        .catch(() => {
          // keep the last skin
        })
        .finally(() => {
          isAsking = false
        })
    })

    // Night is midnight to six, by the clock where she runs; asked now and
    // once a minute.
    const checkNight = () =>
      $.clock
        .now()
        .then(ms => {
          const night = new Date(ms).getHours() < 6
          if (night === isNight) return
          isNight = night
          say = lineOf(mood)
          $.ui.invalidate('ui.render')
        })
        .catch(() => {
          // keep what it was
        })
    await checkNight()
    $.clock.every(60_000, () => void checkNight())

    // Sprite frames for the terminal; the desktop animates a sprite by itself.
    if (SPRITES) {
      $.clock.every(150, () => {
        frameTick += 1
        if (isTerminalSeen && kit.frameCount(mood) > 1) $.ui.invalidate('ui.render')
      })
    }

    // One tick every 600 ms: wave, type, blink, fall back to idle, and between
    // turns fidget now and then, and doze off after a while.
    $.clock.every(600, () => {
      ticks += 1
      let changed = false
      if (hold > 0) {
        hold -= 1
        if (hold === 0) {
          mood = then
          say = lineOf(mood)
          variant = 0
          changed = true
        }
      }
      if (!isTurnRunning && CALM.includes(mood)) {
        idleTicks += 1
        if (mood !== 'sleep' && idleTicks >= SLEEP_TICKS) {
          setMood('sleep')
          changed = true
        } else if (mood === 'idle' && idleTicks >= nextFidget) {
          // late at night she mostly yawns
          const [fidget, length] = isNight && Math.random() < 0.6 ? FIDGETS[0]! : FIDGETS[Math.floor(Math.random() * FIDGETS.length)]!
          setMood(fidget, length, 'idle')
          nextFidget = idleTicks + length + 20 + Math.floor(Math.random() * 30)
          changed = true
        }
      }
      // low on limits she rests instead of idling, and gets up once they reset
      if (!isTurnRunning && mood === 'idle' && isTired()) {
        setMood('tired')
        changed = true
      } else if (mood === 'tired' && (isTurnRunning || !isTired())) {
        setMood(isTurnRunning ? 'typing' : 'idle')
        changed = true
      }
      if (mood === 'idle') {
        const blink = ticks % 7 === 0 ? 1 : 0
        if (blink !== variant) {
          variant = blink
          changed = true
        }
      } else if (!SLOW.includes(mood) || ticks % 2 === 0) {
        variant = variant ? 0 : 1
        changed = true
      }
      // under the reply she waves on every tick
      if (isCardUp && !isTurnRunning) changed = true
      // a sprite's own frames do the blinking and the waving: only a new mood
      // redraws her
      if (kit.has(mood) && mood === lastDrawnMood) changed = false
      lastDrawnMood = mood
      // a new line now and then while nothing happens
      if (isChatty && (mood === 'idle' || mood === 'tired') && ticks % 50 === 0) {
        say = lineOf(mood)
        changed = true
      }
      if (changed) $.ui.invalidate('ui.render')
    })

    // An earlier version drew a side pane; a reload may find it still open.
    try {
      await $.ui.close({ id: PANE })
    } catch {
      // no pane to close
    }
    return next(e)
  })

  on('command.run', { command: 'buddy' }, async ($, e) => {
    const [word = '', arg = ''] = e.args.trim().split(/\s+/)
    const save = () => savePrefs($)

    if (word === 'close') {
      isHidden = true
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Mascot hidden. /buddy shows her again.' }
    }
    if (word === 'skin') {
      if (arg === 'auto') {
        skinPin = null
      } else if ((SKIN_IDS as string[]).includes(arg)) {
        skinPin = arg as Skin
      } else {
        return { text: 'Skins: ' + SKIN_IDS.join(', ') + ', auto (follows the model).' }
      }
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Skin: ' + (skinPin ? SKIN_NAMES[skinPin] : 'auto') }
    }
    if (word === 'size') {
      if (!SIZES[arg]) return { text: 'Sizes: s (small), m (medium), l (large).' }
      size = arg
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Size: ' + arg }
    }
    if (word === 'bg') {
      if (arg === 'off') backdrop = null
      else if (arg === 'dark' || arg === 'light') backdrop = THEMES[arg]
      else if (HEX.test(arg)) backdrop = arg
      else return { text: 'Background: dark, light, #rrggbb to match the app, or off.' }
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Background: ' + (backdrop ?? 'off') }
    }
    if (word === 'chat') {
      if (arg !== 'on' && arg !== 'auto') return { text: 'Chat: on (in the chat too while the desktop app runs) or auto (only where the app is not).' }
      isInChatAlongside = arg === 'on'
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Chat: ' + arg + (link.url ? ' (the desktop app is running)' : '') }
    }
    if (word === 'talk') {
      if (arg !== 'on' && arg !== 'off') return { text: 'Talk: on (random lines about what is going on) or off (one plain line per mood).' }
      isChatty = arg === 'on'
      say = lineOf(mood)
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Talk: ' + arg }
    }
    if (word === 'tired') {
      if (arg === 'preview') {
        // ten seconds of her tired, the limits as they are
        isTiredPreview = true
        if (!isTurnRunning) setMood('tired')
        $.ui.invalidate('ui.render')
        $.clock.after(10_000, () => {
          isTiredPreview = false
          $.ui.invalidate('ui.render')
        })
        return { text: 'Tired for ten seconds.' }
      }
      const n = Number(arg.replace('%', ''))
      if (!arg || !Number.isFinite(n) || n < 0 || n > 100) {
        return { text: 'Tired below <0-100>% left of the 5-hour or weekly limit (0: never), or preview. Now: ' + tiredAt + '%' + (energyLeft === undefined ? '' : ', left: ' + Math.round(energyLeft) + '%') }
      }
      tiredAt = n
      await save()
      $.ui.invalidate('ui.render')
      return { text: n ? 'Tired below ' + n + '% left.' : 'Never tired.' }
    }
    if (word === 'lang') {
      if (arg !== 'ru' && arg !== 'en') return { text: 'Languages: ru, en.' }
      lang = arg
      say = lineOf(mood)
      await save()
      $.ui.invalidate('ui.render')
      return { text: 'Language: ' + arg }
    }

    isHidden = false
    await save()
    $.ui.invalidate('ui.render')
    return { text: 'Mascot shown above the prompt.' }
  })

  // A model turn begins: she starts typing, in the skin of the current model.
  on('turn.start', async ($, e, next) => {
    if (e.agentId === undefined) {
      try {
        skinAuto = skinOfModel(await $.session.model())
      } catch {
        // keep the last skin
      }
      // asleep, she startles awake first
      if (mood === 'sleep') setMood('wake', 3, 'typing')
      else setMood('typing')
      isTurnRunning = true
      turnHadError = false
      isCardUp = false
      stir()
      $.ui.invalidate('ui.render')
      bridgeSend($, { kind: 'turn.start' })
    }
    return next(e)
  })

  // The turn ends: cheer, shrug or settle down. Opus is smug after a long
  // one; Sonnet dances when nothing failed along the way.
  on('turn.complete', async ($, e, next) => {
    if (e.agentId === undefined) {
      const skin = skinPin ?? skinAuto
      if (e.reason === 'answer') {
        if (skin === 'opus' && e.durationMs >= 60_000) setMood('smug', 8, 'idle')
        else if (skin === 'sonnet' && !turnHadError) setMood('dance', 8, 'idle')
        else setMood('happy', 6, 'idle')
      } else if (e.reason === 'aborted') setMood('idle')
      else setMood('oops', 8, 'idle')
      isTurnRunning = false
      turnEndTick = ticks
      stir()
      $.ui.invalidate('ui.render')
      bridgeSend($, { kind: 'turn.done', reason: e.reason, durationMs: e.durationMs })
    }
    return next(e)
  })

  // Each tool shows on her: reading, searching, writing, the terminal, the
  // web, a helper. Claude asks you a question: she waves until it is answered.
  on('tool.call', async ($, e, next) => {
    // A tool's arguments ride on the event itself; `input` is read too, as
    // older engines and the tests hand them.
    const args = { ...((e as any).input ?? {}), ...(e as any) } as { ask?: string; actions?: unknown[] }
    if (e.agentId === undefined && /(^|__)wrap_up$/.test(e.tool)) {
      if (args.ask || args.actions?.length) {
        isCardUp = true
        bridgeSend($, { kind: 'attention', reason: 'card' })
      }
    }
    const busy = e.agentId === undefined ? toolMood(e.tool) : undefined
    if (busy) callContext = contextOfCall(args as Record<string, unknown>)
    const isQuestion = e.tool === 'AskUserQuestion'
    if (isQuestion) {
      setMood('attention')
      $.ui.invalidate('ui.render')
      bridgeSend($, { kind: 'attention', reason: 'question' })
    } else if (busy && mood !== 'attention') {
      setMood(busy)
      $.ui.invalidate('ui.render')
    }
    if (busy) bridgeSend($, { kind: 'tool', tool: e.tool, ...callContext })
    let ran
    try {
      ran = await next(e)
    } catch (error) {
      if (busy || isQuestion) bridgeSend($, { kind: 'tool.done', tool: e.tool, reason: 'error' })
      throw error
    }
    if (busy || isQuestion) {
      const failed = Boolean((ran as { isError?: boolean } | undefined)?.isError || (ran as { deny?: unknown } | undefined)?.deny)
      bridgeSend($, { kind: 'tool.done', tool: e.tool, reason: failed ? 'error' : undefined })
    }
    if (mood === 'attention' || (busy && mood === busy)) {
      setMood(isTurnRunning ? 'typing' : 'idle')
      $.ui.invalidate('ui.render')
    }
    return ran
  }).catch(($, e, next) => next(e))

  // The limits and the context fill, after each turn and as a window moves:
  // her energy.
  on('session.measure', async ($, e, next) => {
    const windows = e.rateLimits.filter(w => w.kind === 'five_hour' || w.kind === 'seven_day')
    energyLeft = windows.length ? Math.max(0, 100 - Math.max(...windows.map(w => w.percentUsed))) : undefined
    contextFill = e.context.percent ?? undefined
    if (mood === 'tired') say = lineOf(mood)
    $.ui.invalidate('ui.render')
    const limits: Record<string, number> = {}
    for (const w of windows) limits[w.kind] = w.percentUsed
    bridgeSend($, { kind: 'measure', limits, context: contextFill })
    return next(e)
  }).catch(($, e, next) => next(e))

  // The context gets compacted: she squashes the pages down.
  on('session.compact', async ($, e, next) => {
    setMood('compact')
    $.ui.invalidate('ui.render')
    bridgeSend($, { kind: 'compact', reason: 'start' })
    try {
      return await next(e)
    } finally {
      setMood(isTurnRunning ? 'typing' : 'idle')
      $.ui.invalidate('ui.render')
      bridgeSend($, { kind: 'compact', reason: 'done' })
    }
  }).catch(($, e, next) => next(e))

  // A permission prompt is about to show: she waves.
  on('tool.check', async ($, e, next) => {
    const decision = await next(e)
    if (decision.decision === 'ask') {
      setMood('attention')
      $.ui.invalidate('ui.render')
      bridgeSend($, { kind: 'attention', reason: 'ask' })
    }
    return decision
  }).catch(($, e, next) => next(e))

  // The session ends: the app lets it go at once rather than after its pings stop.
  on('session.end', async ($, e, next) => {
    await bridgeBye($)
    return next(e)
  }).catch(($, e, next) => next(e))

  // A tool failed: a short "oops", then back to work.
  on('classic.PostToolUseFailure', async ($, e, next) => {
    turnHadError = true
    setMood('oops', 3, 'typing')
    $.ui.invalidate('ui.render')
    return next(e)
  }).catch(($, e, next) => next(e))

  // The band right above the prompt, in the chat column. While a survey holds
  // it, the desktop keeps her small at its side, waving at the question; the
  // terminal, short of room, leaves the band to the survey. Should the surface
  // refuse the pair, the engine draws its survey alone.
  on('ui.render', { component: 'AbovePrompt' }, async ($, e, next) => {
    // The band drawn again a while after the turn: the card was dismissed.
    if (isCardUp && !isTurnRunning && ticks - turnEndTick > 3) {
      isCardUp = false
      $.ui.invalidate('ui.render')
    }
    if (!isInChat()) return next(e)
    if (e.props.hasSurvey) {
      const survey = await next(e)
      if (!survey || e.surface !== 'desktop') return survey
      return besideSurvey($, e, survey)
    }
    return draw($, e, e.props.maxRows, e.props.bodyColumns)
  })

  // Each block of a reply: the newest one first seen is the last reply, and
  // while the question card is up she stands under it.
  on('ui.render', { component: 'AssistantMessage' }, async ($, e, next) => {
    if (!seenReplies.has(e.requestId)) {
      seenReplies.add(e.requestId)
      lastReplyId = e.requestId
    }
    const reply = await next(e)
    if (!isInChat() || !isCardUp || isTurnRunning || e.requestId !== lastReplyId || e.surface !== 'desktop') return reply
    return underReply($, e, reply)
  })
}
