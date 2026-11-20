import { expect, mock, test } from 'claude-code/testing'

const PANE = {
  plugin: 'desk-buddy',
  component: 'AbovePrompt',
  props: {
    hasSurvey: false,
    isCollapsed: false,
    isWorking: false,
    maxRows: 12,
    bodyColumns: 80,
    scroll: { offset: 0, bodyRows: 11 },
    view: {},
  },
} as const

// Nothing sits beneath the plugin: these hooks stand for the engine.
// Saved prefs keep her to one plain line per mood, so captions can be matched;
// the talk test turns the chatter on.
function engine(on: any, model: string | (() => string), prefs: unknown = { talk: false }, isBuddyTaken = false) {
  on('command.register', () => {
    if (isBuddyTaken) throw new Error('"/buddy" refused: the plugin desk-buddy registered it already')
    return { value: { command: 'buddy' } }
  })
  on('ui.close', () => ({ value: undefined }))
  on('session.model', () => ({ value: typeof model === 'function' ? model() : model }))
  on('store.get', () => ({ value: prefs }))
  on('session.measure', (_: unknown, e: any) => ({ changed: e.changed }))
  on('store.set', () => ({ value: undefined }))
  on('session.start', (_: unknown, e: any) => ({ cwd: e.cwd }))
  on('turn.start', (_: unknown, e: any) => ({ turnId: e.turnId }))
  on('turn.complete', () => ({ text: '' }))
}

test('the mascot takes the skin of the model and cheers when a turn ends', async ($, on) => {
  engine(on, 'claude-sonnet-5-5')
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })

  await $.turn.start({ text: 'hi', turnId: 't1' })
  let ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect(await ui.find({ type: 'Text', text: /Sonnet · печатаю/ })).toBeDefined()
  await ui.unmount()

  await $.turn.complete({ answer: 'ok', durationMs: 10, isAborted: false, turnId: 't1', reason: 'answer' })
  ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  // Sonnet dances when nothing failed
  expect(await ui.find({ type: 'Text', text: /Sonnet · с первого раза/ })).toBeDefined()
  await ui.unmount()
})

test('each tool shows on her, and she goes back to typing after it', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  const seen: string[] = []
  // The tool itself: look at her while it runs.
  on('tool.call', async () => {
    const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
    if (await ui.find({ type: 'Text', text: /читаю/ })) seen.push('reading')
    if (await ui.find({ type: 'Text', text: /терминал/ })) seen.push('terminal')
    await ui.unmount()
    return { result: 'ok', text: 'ok' }
  })
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  await $.turn.start({ text: 'hi', turnId: 't1' })

  await $.tool.call({ tool: 'Read', input: { file_path: '/a' } } as any)
  await $.tool.call({ tool: 'Bash', input: { command: 'ls' } } as any)
  expect(seen).toEqual(['reading', 'terminal'])

  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Opus · печатаю/ })).toBeDefined()
  await ui.unmount()
})

test('a long turn leaves Opus smug, a short one just happy', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  await $.turn.start({ text: 'hi', turnId: 't1' })
  await $.turn.complete({ answer: 'ok', durationMs: 120_000, isAborted: false, turnId: 't1', reason: 'answer' })
  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Opus · хе, изи/ })).toBeDefined()
  await ui.unmount()

  await $.turn.start({ text: 'hi', turnId: 't2' })
  await $.turn.complete({ answer: 'ok', durationMs: 5_000, isAborted: false, turnId: 't2', reason: 'answer' })
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Opus · готово/ })).toBeDefined()
  await ui.unmount()
})

test('five quiet minutes put her to sleep, a new turn wakes her', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  const clock = mock.clock(on)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  await clock.advance(600 * 510)
  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /z z z/ })).toBeDefined()
  await ui.unmount()

  await $.turn.start({ text: 'hi', turnId: 't1' })
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /не сплю/ })).toBeDefined()
  await ui.unmount()
})

test('a model switch changes her look before the next prompt', async ($, on) => {
  let model = 'claude-opus-5-5'
  engine(on, () => model)
  const clock = mock.clock(on)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Opus · / })).toBeDefined()
  await ui.unmount()

  model = 'claude-haiku-5-5'
  await clock.advance(700)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Haiku · / })).toBeDefined()
  await ui.unmount()
})

test('a terminal gets a Raster, the desktop and VS Code get an Svg', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })

  const terminal = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect(await terminal.find({ type: 'Raster' })).toBeDefined()
  await terminal.unmount()

  for (const surface of ['desktop', 'vscode'] as const) {
    const ui = await $.ui.mount({ ...PANE, surface })
    expect(await ui.find({ type: 'Svg' })).toBeDefined()
    await ui.unmount()
  }
})

test('/buddy skin pins a skin and rejects a wrong name', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })

  const wrong = await $.command.run({ command: 'buddy', args: 'skin nobody' } as any)
  expect(wrong.text).toMatch(/Skins:/)

  const ok = await $.command.run({ command: 'buddy', args: 'skin mythos' } as any)
  expect(ok.text).toBe('Skin: Mythos')
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect(await ui.find({ type: 'Text', text: /Mythos · / })).toBeDefined()
  await ui.unmount()
})

test('/buddy bg paints the band on the desktop only, and rejects a wrong color', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Box' }))?.props?.backgroundColor).toBe('#151515')
  await ui.unmount()

  ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect((await ui.find({ type: 'Box' }))?.props?.backgroundColor).toBeUndefined()
  await ui.unmount()

  expect((await $.command.run({ command: 'buddy', args: 'bg blue' } as any)).text).toMatch(/#rrggbb/)
  expect((await $.command.run({ command: 'buddy', args: 'bg #101010' } as any)).text).toBe('Background: #101010')
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Box' }))?.props?.backgroundColor).toBe('#101010')
  await ui.unmount()

  await $.command.run({ command: 'buddy', args: 'bg off' } as any)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Box' }))?.props?.backgroundColor).toBeUndefined()
  await ui.unmount()
})

test('the gear opens a row that switches the backdrop to the light theme and back', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Button', key: 'bg-light' } as any)).toBeUndefined()
  await ui.press({ key: 'settings' })
  await ui.press({ key: 'bg-light' })
  await ui.unmount()

  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Box' }))?.props?.backgroundColor).toBe('#faf9f5')
  await ui.press({ key: 'bg-dark' })
  await ui.unmount()

  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Box' }))?.props?.backgroundColor).toBe('#151515')
  await ui.unmount()
})

test('with the question card up she stands under the last reply, until the next turn', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  on('tool.call', () => ({ result: 'ok', text: 'ok' }))
  on('ui.render', ($: any, e: any) => $.ui.resolve(e).Text({ children: ['reply'] }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  const reply = (requestId: string) =>
    $.ui.mount({ plugin: 'desk-buddy', component: 'AssistantMessage', requestId, props: { text: 'hi', isFirstOfReply: true }, surface: 'desktop' } as any)

  await $.turn.start({ text: 'hi', turnId: 't1' })
  let old = await reply('m1')
  await old.unmount()
  await $.tool.call({ tool: 'mcp__ccd_turn__wrap_up', input: { recap: 'done', ask: 'Ship it?' } } as any)
  await $.turn.complete({ answer: 'ok', durationMs: 10, isAborted: false, turnId: 't1', reason: 'answer' })

  let ui = await reply('m2')
  expect(await ui.find({ type: 'Svg' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /reply/ })).toBeDefined()
  await ui.unmount()
  // an older reply stays as it was
  old = await reply('m1')
  expect(await old.find({ type: 'Svg' })).toBeUndefined()
  await old.unmount()

  await $.turn.start({ text: 'yes', turnId: 't2' })
  ui = await reply('m2')
  expect(await ui.find({ type: 'Svg' })).toBeUndefined()
  await ui.unmount()
})

test('a recap without a question leaves the reply alone', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  on('tool.call', () => ({ result: 'ok', text: 'ok' }))
  on('ui.render', ($: any, e: any) => $.ui.resolve(e).Text({ children: ['reply'] }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  await $.turn.start({ text: 'hi', turnId: 't1' })
  await $.tool.call({ tool: 'mcp__ccd_turn__wrap_up', input: { recap: 'done' } } as any)
  await $.turn.complete({ answer: 'ok', durationMs: 10, isAborted: false, turnId: 't1', reason: 'answer' })
  const ui = await $.ui.mount({ plugin: 'desk-buddy', component: 'AssistantMessage', requestId: 'm1', props: { text: 'hi', isFirstOfReply: true }, surface: 'desktop' } as any)
  expect(await ui.find({ type: 'Svg' })).toBeUndefined()
  await ui.unmount()
})

test('/buddy close hides her, /buddy shows her again, the desktop keeps her beside a survey', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  // What the engine draws in the band when the mod passes.
  on('ui.render', ($: any, e: any) => $.ui.resolve(e).Text({ children: ['engine'] }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  await $.command.run({ command: 'buddy', args: 'close' } as any)
  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Svg' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /engine/ })).toBeDefined()
  await ui.unmount()

  await $.command.run({ command: 'buddy', args: '' } as any)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Svg' })).toBeDefined()
  await ui.unmount()

  // the desktop keeps her beside the survey, the terminal leaves it the band
  ui = await $.ui.mount({ ...PANE, props: { ...PANE.props, hasSurvey: true }, surface: 'desktop' })
  expect(await ui.find({ type: 'Svg' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /engine/ })).toBeDefined()
  await ui.unmount()

  ui = await $.ui.mount({ ...PANE, props: { ...PANE.props, hasSurvey: true }, surface: 'terminal' })
  expect(await ui.find({ type: 'Raster' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /engine/ })).toBeDefined()
  await ui.unmount()
})

// At rest: the mock clock may well say it is night.
const IDLE = /Opus · (отдыхаю|поздно уже)/

test('chatty, she says which file Claude reads and which command it runs', async ($, on) => {
  engine(on, 'claude-opus-5-5', { talk: true })
  const said: string[] = []
  on('tool.call', async () => {
    const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
    const text = await ui.find({ type: 'Text', text: /Opus · / })
    said.push(String((text as any)?.text ?? ''))
    await ui.unmount()
    return { result: 'ok', text: 'ok' }
  })
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  await $.turn.start({ text: 'hi', turnId: 't1' })

  // the arguments ride on the event itself
  for (let i = 0; i < 12; i++) await $.tool.call({ tool: 'Read', file_path: 'C:/src/app/main.ts' } as any)
  for (let i = 0; i < 12; i++) await $.tool.call({ tool: 'Bash', command: 'git status --short' } as any)
  expect(said.some(line => line.includes('main.ts'))).toBe(true)
  expect(said.some(line => line.includes('git status'))).toBe(true)
  expect(said.every(line => !line.includes('{'))).toBe(true)
})

test('low on limits she rests, and gets up once they reset', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  const clock = mock.clock(on)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  const measure = (used: number) =>
    ($.session as any).measure({
      context: { percent: 40 },
      rateLimits: [{ kind: 'five_hour', percentUsed: used }, { kind: 'seven_day', percentUsed: 30 }],
      changed: ['rateLimits'],
    })

  await measure(90)
  await clock.advance(700)
  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Opus · устала… лимита 10%/ })).toBeDefined()
  await ui.unmount()

  await measure(5)
  await clock.advance(700)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: IDLE })).toBeDefined()
  await ui.unmount()

  expect((await $.command.run({ command: 'buddy', args: 'tired 0' } as any)).text).toBe('Never tired.')
  await measure(99)
  await clock.advance(700)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: IDLE })).toBeDefined()
  await ui.unmount()
})

test('the heart pets her for a moment', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  const clock = mock.clock(on)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'pet' })
  await ui.unmount()
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /Opus · мур/ })).toBeDefined()
  await ui.unmount()

  await clock.advance(600 * 7)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: IDLE })).toBeDefined()
  await ui.unmount()
})

test('a question card is seen from the arguments on the event itself', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  on('tool.call', () => ({ result: 'ok', text: 'ok' }))
  on('ui.render', ($: any, e: any) => $.ui.resolve(e).Text({ children: ['reply'] }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })

  await $.turn.start({ text: 'hi', turnId: 't1' })
  await $.tool.call({ tool: 'mcp__ccd_turn__wrap_up', recap: 'done', ask: 'Ship it?' } as any)
  await $.turn.complete({ answer: 'ok', durationMs: 10, isAborted: false, turnId: 't1', reason: 'answer' })
  const ui = await $.ui.mount({ plugin: 'desk-buddy', component: 'AssistantMessage', requestId: 'm1', props: { text: 'hi', isFirstOfReply: true }, surface: 'desktop' } as any)
  expect(await ui.find({ type: 'Svg' })).toBeDefined()
  await ui.unmount()
})

// The desk-buddy app as the mod sees it: bridge.json, health, events.
function app(on: any, isRunning = true) {
  const posts: any[] = []
  on('session.id', () => ({ value: 'sess-1' }))
  on('session.root', () => ({ value: 'C:/work/my-project' }))
  on('fs.read', (_: unknown, e: any) => {
    // the engine hands the path in the platform's own spelling
    if (!isRunning || !String(e.path).replace(/\\/g, '/').endsWith('/.claude/desk-buddy/bridge.json')) throw new Error('ENOENT')
    return { value: JSON.stringify({ version: 1, port: 47821, token: 'secret' }) }
  })
  on('http.fetch', (_: unknown, e: any) => {
    if (String(e.url).endsWith('/v1/health')) return { value: { status: 200, ok: true, headers: {}, text: '{"version":1}' } }
    posts.push({ url: e.url, auth: e.init?.headers?.Authorization, ...JSON.parse(e.init?.body ?? '{}') })
    return { value: { status: 200, ok: true, headers: {}, text: '{}' } }
  })
  return posts
}

test('with the app running, the mod tells it what this session does', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  const posts = app(on)
  on('tool.call', () => ({ result: 'ok', text: 'ok' }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  await $.turn.start({ text: 'hi', turnId: 't1' })
  await $.tool.call({ tool: 'Read', file_path: 'C:/src/main.ts' } as any)
  await $.turn.complete({ answer: 'ok', durationMs: 10, isAborted: false, turnId: 't1', reason: 'answer' })

  const kinds = posts.map(p => p.kind)
  expect(kinds).toEqual(['hello', 'turn.start', 'tool', 'tool.done', 'turn.done'])
  expect(posts.every(p => p.url === 'http://127.0.0.1:47821/v1/event' && p.auth === 'Bearer secret')).toBe(true)
  expect(posts.every(p => p.session === 'sess-1' && p.project === 'my-project')).toBe(true)
  expect(posts[2]).toMatchObject({ tool: 'Read', file: 'main.ts' })
  expect(posts[4]).toMatchObject({ reason: 'answer' })
})

test('with no app, the mod sends nothing', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  const posts = app(on, false)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  await $.turn.start({ text: 'hi', turnId: 't1' })
  expect(posts).toEqual([])
})

test('while the desktop app runs she leaves the chat, unless /buddy chat on', async ($, on) => {
  engine(on, 'claude-opus-5-5')
  app(on)
  on('ui.render', ($: any, e: any) => $.ui.resolve(e).Text({ children: ['engine'] }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  await $.turn.start({ text: 'hi', turnId: 't1' })

  let ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Svg' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /engine/ })).toBeDefined()
  await ui.unmount()

  expect((await $.command.run({ command: 'buddy', args: 'chat on' } as any)).text).toMatch(/Chat: on/)
  ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Svg' })).toBeDefined()
  await ui.unmount()
})

test('a /buddy taken by another copy of the mod does not stop this one', async ($, on) => {
  engine(on, 'claude-opus-5-5', { talk: false }, true)
  const posts = app(on)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  await $.turn.start({ text: 'hi', turnId: 't1' })
  expect(posts.map(p => p.kind)).toEqual(['hello', 'turn.start'])
})
