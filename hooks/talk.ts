// What she says: a line per mood, picked at random from a pool, with what is
// going on filled in (the file Claude reads, the command it runs, the site it
// opens, how much of the limits is left). Pure: no `$`, no I/O.

import type { Mood, Skin } from './art.js'

export type Lang = 'ru' | 'en'

/** What is going on, for the `{…}` holes in a line; a line whose hole has no value is skipped. */
export type TalkContext = {
  file?: string
  cmd?: string
  site?: string
  /** Percent left of the tighter rate-limit window. */
  left?: number
  /** Percent of the context window filled. */
  ctx?: number
  skin: Skin
  isNight: boolean
}

type Pool = Partial<Record<Mood, string[]>>

// The first line of each pool is the plain one (`/buddy talk off`).
const POOLS: Record<Lang, Pool> = {
  ru: {
    idle: ['отдыхаю', 'жду тебя~', 'что дальше, шеф?', 'тишина… подозрительно', 'ты там живой?', 'болтаю ногами'],
    typing: ['печатаю…', 'думаю…', 'щас-щас…', 'колдую…', 'шуршу клавишами'],
    attention: ['эй, посмотри сюда!', 'нужно твоё слово', 'ау! тут вопрос', 'без тебя никак'],
    happy: ['готово!', 'та-дам!', 'сделано ✨', 'принимай работу'],
    oops: ['ой…', 'упс', 'так и задумано. наверное', 'это не я'],
    reading: ['читаю {file}…', 'листаю {file}', 'хм, {file}…', 'вчитываюсь в {file}', 'читаю…'],
    searching: ['ищу…', 'роюсь в коде…', 'где же оно…', 'ищейка на следе'],
    writing: ['правлю {file}…', 'пишу в {file}', 'не смотри, я стесняюсь', 'пишу код…'],
    terminal: ['колдую: {cmd}', '$ {cmd}…', 'терминал, не подведи', 'колдую в терминале…'],
    web: ['лезу на {site}', 'смотрю {site}', 'гуглю…', 'в интернетах…'],
    agent: ['позвала помощницу', 'делегирую!', 'зову подмогу'],
    compact: ['утрамбовываю контекст…', 'сжимаю память…'],
    sleep: ['z z z', 'хрр…', 'сплю, не будить'],
    wake: ['а? я не сплю!', 'я тут! я не спала!'],
    yawn: ['зеваю…', 'ааа-уф'],
    stretch: ['потягиваюсь~', 'хрусь'],
    sip: ['чаёк', 'пью чай'],
    look: ['осматриваюсь', 'что тут у нас…'],
    smug: ['хе, изи', 'даже не вспотела'],
    dance: ['с первого раза!', 'ни одной ошибки!'],
    pet: ['мур~', 'хи-хи', 'ещё!', 'щекотно!'],
    tired: ['устала… лимита {left}%', 'батарейка садится', 'сил почти нет', 'экономлю силы'],
  },
  en: {
    idle: ['chilling', 'waiting for you~', "what's next, boss?", 'quiet… too quiet', 'you still there?'],
    typing: ['typing…', 'thinking…', 'one sec…', 'casting spells…'],
    attention: ['hey, look here!', 'need your call', 'psst! a question'],
    happy: ['done!', 'ta-da!', 'all done ✨', 'here you go'],
    oops: ['oops…', 'uh-oh', 'totally on purpose', "wasn't me"],
    reading: ['reading {file}…', 'skimming {file}', 'hmm, {file}…', 'reading…'],
    searching: ['searching…', 'digging through code…', 'where is it…'],
    writing: ['editing {file}…', 'writing {file}', "don't look, I'm shy", 'writing code…'],
    terminal: ['running {cmd}', '$ {cmd}…', 'casting in the terminal…'],
    web: ['visiting {site}', 'looking at {site}', 'googling…'],
    agent: ['called a helper', 'delegating!'],
    compact: ['squashing the context…'],
    sleep: ['z z z', 'snore…'],
    wake: ["huh? I'm awake!"],
    yawn: ['yawning…'],
    stretch: ['stretching~'],
    sip: ['tea time'],
    look: ['looking around'],
    smug: ['heh, easy', "didn't even sweat"],
    dance: ['first try!', 'zero errors!'],
    pet: ['purr~', 'hehe', 'more!'],
    tired: ['tired… {left}% left', 'battery low', 'saving my strength'],
  },
}

// Said instead, now and then, when it fits.
const EXTRA: Record<Lang, { night: string; coffee: string; full: string }> = {
  ru: { night: 'поздно уже, иди спать…', coffee: 'кофеёк', full: 'голова пухнет ({ctx}%)' },
  en: { night: "it's late, go to bed…", coffee: 'coffee time', full: 'my head is full ({ctx}%)' },
}

function fill(line: string, c: TalkContext): string | null {
  let ok = true
  const out = line.replace(/\{(\w+)\}/g, (_, key: string) => {
    const v = (c as Record<string, unknown>)[key]
    if (v === undefined || v === '') ok = false
    return typeof v === 'number' ? String(Math.round(v)) : String(v ?? '')
  })
  return ok ? out : null
}

/**
 * A line for `mood`. `chatty` false gives the plain first line of the pool;
 * true picks among the lines whose holes `c` can fill, `rand` in [0, 1).
 */
export function lineFor(lang: Lang, mood: Mood, c: TalkContext, chatty: boolean, rand: number): string {
  const extra = EXTRA[lang]
  if (mood === 'idle' && c.isNight) return extra.night
  if (mood === 'sip' && c.skin === 'sonnet') return extra.coffee
  const pool = POOLS[lang][mood] ?? POOLS[lang].idle!
  if (!chatty) {
    // the plain line, or the first one that needs nothing
    for (const line of pool) {
      const out = fill(line, { ...c, file: undefined, cmd: undefined, site: undefined })
      if (out) return out
    }
    return pool[0]!
  }
  const filled = pool.map(line => ({ line, out: fill(line, c) })).filter(x => x.out !== null)
  const lines = filled.map(x => x.out!)
  // a line about what is going on, when there is one, wins half the time
  const specific = filled.filter(x => x.line.includes('{')).map(x => x.out!)
  if ((mood === 'typing' || mood === 'compact') && (c.ctx ?? 0) >= 85) specific.push(fill(extra.full, c)!)
  if (!lines.length) return pool[pool.length - 1]!
  if (specific.length && rand < 0.5) return specific[Math.floor((rand / 0.5) * specific.length)]!
  return lines[Math.floor(rand * lines.length)]!
}

/** What a tool call is about, for the holes: a file name, a command, a site. */
export function contextOfCall(e: Record<string, unknown>): Pick<TalkContext, 'file' | 'cmd' | 'site'> {
  const args = { ...((e.input as Record<string, unknown> | undefined) ?? {}), ...e }
  const str = (k: string) => (typeof args[k] === 'string' ? (args[k] as string) : undefined)
  const path = str('file_path') ?? str('notebook_path') ?? str('path')
  const file = path ? path.split(/[\\/]/).filter(Boolean).pop() : undefined
  const command = str('command')
  // the program, not its arguments: `git status` → git status, a long line cut
  const cmd = command ? command.trim().split(/\s+/).slice(0, 2).join(' ').slice(0, 24) : undefined
  let site: string | undefined
  const url = str('url')
  if (url) {
    try {
      site = new URL(url).hostname.replace(/^www\./, '')
    } catch {
      // not a URL
    }
  }
  return { file, cmd, site }
}
