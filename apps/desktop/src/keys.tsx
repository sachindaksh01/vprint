import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react'
import './keys.css'

/* ───────── commands every module can offer; each has default shortcuts the user can change ───────── */

/** `scope` = the tool the command belongs to; commands of different tools may share a key. */
export interface Cmd { id: string; label: string; cat: string; def: string[]; tip?: string; scope?: string }

/** tool key, name, default "go to" shortcut */
export const MODULES: [string, string, string][] = [
  ['nup', 'N-up', 'Alt+N'], ['cut', 'Cut stack', 'Alt+K'], ['book', 'Booklet', 'Alt+B'], ['side', 'Side Binding', 'Alt+I'], ['dutch', 'Dutch cut', 'Alt+D'],
  ['gang', 'Gang up', 'Alt+G'], ['plate', 'Plate', 'Alt+L'], ['check', 'Press Check', 'Alt+P'], ['vdp', 'VDP', 'Alt+V'], ['die', 'Die Cut Studio', 'Alt+X'],
  ['curves', 'Curves', 'Alt+C'], ['est', 'Estimate', 'Alt+M'], ['pdf', 'PDF Tools', 'Alt+T'], ['edit', 'Editor', 'Alt+E'],
]

const T = (scope: string, cat: string, list: [string, string, string[], string?][]): Cmd[] =>
  list.map(([id, label, def, tip]) => ({ id, label, cat, def, tip, scope }))

export const CMDS: Cmd[] = [
  { id: 'file.open', label: 'Open PDF…', cat: 'File', def: ['Ctrl+O'] },
  { id: 'file.close', label: 'Close file', cat: 'File', def: ['Ctrl+W'] },
  { id: 'file.export', label: 'Export PDF…', cat: 'File', def: ['Ctrl+E'] },
  { id: 'file.presets', label: 'Presets…', cat: 'File', def: [] },
  { id: 'file.batch', label: 'Batch…', cat: 'File', def: ['Ctrl+Shift+B'], tip: 'Many PDF files, one preset.' },
  { id: 'file.hot', label: 'Hot folders…', cat: 'File', def: ['Ctrl+Shift+H'], tip: 'A folder that imposes every PDF copied into it.' },
  { id: 'file.customize', label: 'Customize…', cat: 'File', def: [] },
  { id: 'file.exit', label: 'Exit', cat: 'File', def: [] },

  { id: 'view.zoomIn', label: 'Zoom in', cat: 'View', def: ['Ctrl+=', '+'] },
  { id: 'view.zoomOut', label: 'Zoom out', cat: 'View', def: ['Ctrl+-', '-'] },
  { id: 'view.fit', label: 'Zoom to fit', cat: 'View', def: ['Ctrl+0', 'F4'] },
  { id: 'view.zoom100', label: 'Zoom to 100%', cat: 'View', def: ['Ctrl+1'] },
  { id: 'view.nextPage', label: 'Next page / sheet', cat: 'View', def: ['PageDown'] },
  { id: 'view.prevPage', label: 'Previous page / sheet', cat: 'View', def: ['PageUp'] },

  { id: 'tool.pick', label: 'Pick tool', cat: 'Editor tools', scope: 'edit', def: ['V'] },
  { id: 'tool.edit', label: 'Edit text tool', cat: 'Editor tools', scope: 'edit', def: ['T'] },
  { id: 'tool.lasso', label: 'Freehand Pick tool', cat: 'Editor tools', scope: 'edit', def: ['L'] },
  { id: 'tool.free', label: 'Free Transform tool', cat: 'Editor tools', scope: 'edit', def: ['F'] },
  { id: 'tool.hand', label: 'Hand tool', cat: 'Editor tools', scope: 'edit', def: ['H'] },
  { id: 'tool.zoom', label: 'Zoom tool', cat: 'Editor tools', scope: 'edit', def: ['Z'], tip: 'Click the page to zoom in, Shift+click to zoom out.' },
  { id: 'tool.addText', label: 'Add text', cat: 'Editor tools', scope: 'edit', def: ['Shift+T'] },
  { id: 'tool.addImage', label: 'Add image…', cat: 'Editor tools', scope: 'edit', def: ['Shift+I'] },
  { id: 'tool.link', label: 'Add link', cat: 'Editor tools', scope: 'edit', def: [] },

  { id: 'editor.save', label: 'Save as…', cat: 'Editor', scope: 'edit', def: ['Ctrl+S'] },
  { id: 'editor.undo', label: 'Undo', cat: 'Editor', scope: 'edit', def: ['Ctrl+Z'] },
  { id: 'editor.redo', label: 'Redo', cat: 'Editor', scope: 'edit', def: ['Ctrl+Y', 'Ctrl+Shift+Z'] },
  { id: 'editor.selectAll', label: 'Select all', cat: 'Editor', scope: 'edit', def: ['Ctrl+A'] },
  { id: 'editor.deselect', label: 'Deselect', cat: 'Editor', scope: 'edit', def: [] },
  { id: 'editor.duplicate', label: 'Duplicate', cat: 'Editor', scope: 'edit', def: ['Ctrl+D'] },
  { id: 'editor.copy', label: 'Copy', cat: 'Editor', scope: 'edit', def: ['Ctrl+C'] },
  { id: 'editor.paste', label: 'Paste', cat: 'Editor', scope: 'edit', def: ['Ctrl+V'] },
  { id: 'editor.delete', label: 'Delete', cat: 'Editor', scope: 'edit', def: ['Delete', 'Backspace'] },
  { id: 'editor.flipH', label: 'Flip left–right', cat: 'Editor', scope: 'edit', def: [] },
  { id: 'editor.flipV', label: 'Flip top–bottom', cat: 'Editor', scope: 'edit', def: [] },
  { id: 'editor.rotate90', label: 'Rotate 90° clockwise', cat: 'Editor', scope: 'edit', def: ['Ctrl+R'] },
  { id: 'editor.ungroup', label: 'Ungroup artwork', cat: 'Editor', scope: 'edit', def: ['Ctrl+U'] },
  { id: 'editor.organize', label: 'Organize pages', cat: 'Editor', scope: 'edit', def: [] },
  { id: 'editor.snap', label: 'Snap to objects on/off', cat: 'Editor', scope: 'edit', def: ['Alt+Z'] },
  { id: 'editor.grid', label: 'Snap to grid on/off', cat: 'Editor', scope: 'edit', def: [] },
  { id: 'editor.mirrorH', label: 'Mirror copy to the right', cat: 'Editor', scope: 'edit', def: [] },
  { id: 'editor.mirrorV', label: 'Mirror copy below', cat: 'Editor', scope: 'edit', def: [] },

  ...T('nup', 'N-up & layouts', [
    ['nup.fill', 'Fill sheet — best fit', ['Ctrl+Enter'], 'Fits as many copies on the sheet as possible (N-up, Cut stack, Side Binding, VDP).'],
    ['nup.viewAll', 'Show all sheets / one sheet', ['Ctrl+Shift+A']],
    ['nup.addStep', 'Add a page step…', ['Ctrl+Shift+P']],
    ['nup.addDesign', 'Add design (Gang up)…', ['Ctrl+Shift+O']],
    ['nup.marks', 'Edit marks…', ['Ctrl+M']],
    ['nup.global', 'Global settings', ['Ctrl+,']],
  ]),
  ...T('pdf', 'PDF Tools', [
    ['pdf.add', 'Add PDF files…', ['Ctrl+O']],
    ['pdf.run', 'Make the PDF', ['Ctrl+Enter', 'Ctrl+E']],
    ['pdf.clear', 'Remove all files', ['Ctrl+Shift+Delete']],
  ]),
  ...T('check', 'Press Check', [
    ['check.open', 'Open PDF to check…', ['Ctrl+O']],
    ['check.repair', 'Save repaired copy…', ['Ctrl+Enter', 'Ctrl+S']],
  ]),
  ...T('die', 'Die Cut Studio', [
    ['die.templates', 'Templates', ['Ctrl+T']],
    ['die.gangSheet', 'Gang sheet', ['Ctrl+G']],
    ['die.exportPdf', 'Export PDF (1:1)', ['Ctrl+E', 'Ctrl+Enter']],
    ['die.exportSvg', 'Export SVG', ['Ctrl+Shift+E']],
    ['die.exportDxf', 'Export DXF', ['Ctrl+Shift+D']],
    ['die.addGang', 'Add to gang sheet', ['Ctrl+Shift+G']],
    ['die.view3d', '2D dieline / 3D fold', ['Ctrl+3']],
    ['die.save', 'Save project…', ['Ctrl+S']],
    ['die.open', 'Open project…', ['Ctrl+O']],
    ['die.reset', 'Reset sizes', ['Ctrl+Shift+R']],
  ]),
  ...T('est', 'Estimate', [
    ['est.save', 'Save the quotation', ['Ctrl+S']],
    ['est.copy', 'Copy the quotation for WhatsApp', ['Ctrl+Shift+W']],
    ['est.print', 'Print / save the quotation as PDF', ['Ctrl+P']],
    ['est.new', 'New calculation', ['Ctrl+N']],
    ['est.tab1', 'Calculator', ['Alt+1']],
    ['est.tab2', 'Quotations', ['Alt+2']],
    ['est.tab3', 'Rates & papers', ['Alt+3']],
  ]),
  ...T('curves', 'Curves', [
    ['curves.add', 'Add PDF…', ['Ctrl+O']],
    ['curves.process', 'Process this file and preview', ['Ctrl+Enter']],
    ['curves.export', 'Export the chosen formats', ['Ctrl+E']],
    ['curves.cancel', 'Cancel the running job', ['Ctrl+.']],
    ['curves.mode1', 'Mode: Preserve original', ['Alt+1']],
    ['curves.mode2', 'Mode: Outline all text', ['Alt+2']],
    ['curves.mode3', 'Mode: Corel compatibility', ['Alt+3']],
    ['curves.mode4', 'Mode: Visual master', ['Alt+4']],
    ['curves.compare', 'Original / result side by side', ['Ctrl+Shift+C']],
  ]),

  ...MODULES.map(([k, n, key]): Cmd => ({ id: `module.${k}`, label: `Go to ${n}`, cat: 'Go to tool', def: key ? [key] : [] })),

  { id: 'help.how', label: 'How to use Vprint', cat: 'Help', def: ['F1'] },
  { id: 'help.guide', label: 'Step-by-step guide for this tool', cat: 'Help', def: ['Shift+F1'] },
  { id: 'help.keys', label: 'Keyboard shortcuts', cat: 'Help', def: ['Ctrl+/'] },
  { id: 'help.about', label: 'About Vprint', cat: 'Help', def: [] },
  { id: 'help.updates', label: 'Check for updates', cat: 'Help', def: [] },
]
/** commands of one tool, for the help pages */
export const cmdsOf = (scope: string) => CMDS.filter((c) => c.scope === scope)
export const CATS = [...new Set(CMDS.map((c) => c.cat))]
const byId = new Map(CMDS.map((c) => [c.id, c]))

/* ───────── store (localStorage, survives restarts) ───────── */

const SKEY = 'unikit.shortcuts'
let over: Record<string, string[]> = {}
try { over = JSON.parse(localStorage.getItem(SKEY) ?? '{}') } catch { over = {} }
let ver = 0
const subs = new Set<() => void>()
const bump = () => { ver++; try { localStorage.setItem(SKEY, JSON.stringify(over)) } catch { /* private mode */ } subs.forEach((f) => f()) }
const sub = (f: () => void) => { subs.add(f); return () => { subs.delete(f) } }
export const useKeyVersion = () => useSyncExternalStore(sub, () => ver)

export const keysOf = (id: string): string[] => over[id] ?? byId.get(id)?.def ?? []
export const setKeys = (id: string, keys: string[]) => { over[id] = keys; bump() }
export const resetKeys = (id?: string) => { if (id) delete over[id]; else over = {}; bump() }
export const isDefault = (id: string) => !(id in over)
/** the first shortcut as shown in a menu */
export const keyLabel = (id: string) => keysOf(id)[0] ?? ''

const NAMES: Record<string, string> = { ' ': 'Space', ArrowLeft: 'Left', ArrowRight: 'Right', ArrowUp: 'Up', ArrowDown: 'Down', Escape: 'Esc' }
/** e.g. "Ctrl+Shift+O" — the same text is what gets saved and compared */
export function comboOf(e: KeyboardEvent): string | null {
  if (['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) return null
  let k = NAMES[e.key] ?? e.key
  const single = k.length === 1
  if (single) k = k.toUpperCase()
  const m: string[] = []
  if (e.ctrlKey || e.metaKey) m.push('Ctrl')
  if (e.altKey) m.push('Alt')
  // Shift is part of the character for symbols (+, ?, …), but a modifier for letters and named keys
  if (e.shiftKey && (!single || /[A-Z0-9]/.test(k))) m.push('Shift')
  return [...m, k].join('+')
}
const overlap = (a?: string, b?: string) => !a || !b || a === b
/** the command that already uses `combo` where `except` would also be active (another tool's command is no clash) */
export const owner = (combo: string, except?: string): Cmd | null => {
  const sc = except ? byId.get(except)?.scope : undefined
  for (const c of CMDS) if (c.id !== except && overlap(c.scope, sc) && keysOf(c.id).includes(combo)) return c
  return null
}
/** every command using `combo`, tool commands first so they win over the general ones */
const ownersOf = (combo: string): Cmd[] => CMDS.filter((c) => keysOf(c.id).includes(combo)).sort((a, b) => Number(!a.scope) - Number(!b.scope))

/* ───────── dispatcher: modules register handlers while they are on screen ───────── */

type Handlers = Record<string, () => void>
const regs = new Map<symbol, { pri: number; h: () => Handlers }>()
export let capturing = false
export const setCapturing = (v: boolean) => { capturing = v }

/** `h` is read fresh on every key press, so it can use current state. Higher `pri` wins when two modules offer the same command. */
export function useCommands(h: Handlers, pri = 0) {
  const ref = useRef(h)
  ref.current = h
  useEffect(() => {
    const id = Symbol('cmds')
    regs.set(id, { pri, h: () => ref.current })
    return () => { regs.delete(id) }
  }, [pri])
}

const NATIVE = new Set(['Ctrl+A', 'Ctrl+C', 'Ctrl+V', 'Ctrl+X', 'Ctrl+Z', 'Ctrl+Y', 'Ctrl+Shift+Z'])
export const runCommand = (id: string): boolean => {
  let best: { pri: number; fn: () => void } | null = null
  for (const r of regs.values()) {
    const fn = r.h()[id] as (() => void) | undefined
    if (fn && (!best || r.pri >= best.pri)) best = { pri: r.pri, fn }
  }
  best?.fn()
  return !!best
}

let installed = false
export function installKeys() {
  if (installed) return
  installed = true
  window.addEventListener('keydown', (e) => {
    if (capturing || e.defaultPrevented) return
    const combo = comboOf(e)
    if (!combo) return
    const t = e.target as HTMLElement | null
    const typing = !!t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA' || t.tagName === 'SELECT' || t.isContentEditable)
    if (typing && (NATIVE.has(combo) || !/^(Ctrl|Alt|F\d)/.test(combo))) return
    for (const c of ownersOf(combo)) {
      if (runCommand(c.id)) { e.preventDefault(); return }
    }
  })
  // Ctrl or Alt + wheel zooms whatever PDF view is under the pointer
  window.addEventListener('wheel', (e) => {
    if (!e.ctrlKey && !e.altKey) return
    const el = (e.target as HTMLElement | null)?.closest?.('[data-wheelzoom]') as (HTMLElement & { __wz?: (f: number, e: WheelEvent) => void }) | null
    if (!el?.__wz) return
    e.preventDefault()
    el.__wz(e.deltaY < 0 ? 1.1 : 1 / 1.1, e)
  }, { passive: false })
}

/** Mark an element as zoomable with Ctrl/Alt + scroll. */
export function wheelZoomProps(cb: (factor: number, e: WheelEvent) => void) {
  return {
    'data-wheelzoom': '',
    ref: (el: HTMLElement | null) => { if (el) (el as HTMLElement & { __wz?: typeof cb }).__wz = cb },
  }
}

/* ───────── look & feel settings ───────── */

export interface Look { scale: number; theme: 'light' | 'dark'; center: boolean }
const LKEY = 'unikit.appearance'
export const loadLook = (): Look => {
  try { return { scale: 100, theme: 'light', center: true, ...JSON.parse(localStorage.getItem(LKEY) ?? '{}') } } catch { return { scale: 100, theme: 'light', center: true } }
}
export function applyLook(l: Look) {
  const r = document.documentElement
  ;(r.style as CSSStyleDeclaration & { zoom: string }).zoom = String(l.scale / 100)
  r.classList.toggle('vp-dark', l.theme === 'dark')
  try { localStorage.setItem(LKEY, JSON.stringify(l)) } catch { /* ignore */ }
}

/* ───────── the Customize dialog ───────── */

export function CustomizeDialog(props: { onClose: () => void }) {
  const ver = useKeyVersion()
  const [page, setPage] = useState<'look' | 'cmds'>('cmds')
  const [look, setLook] = useState<Look>(loadLook())
  const [cat, setCat] = useState(CATS[0])
  const [q, setQ] = useState('')
  const [selId, setSelId] = useState('file.open')
  const [tab, setTab] = useState<'gen' | 'keys'>('keys')
  const [draft, setDraft] = useState('')
  const [follow, setFollow] = useState(false)
  const [viewAll, setViewAll] = useState(false)

  const list = useMemo(() => {
    const s = q.trim().toLowerCase()
    return CMDS.filter((c) => (s ? c.label.toLowerCase().includes(s) || keysOf(c.id).join(' ').toLowerCase().includes(s) : c.cat === cat))
  }, [q, cat, ver]) // eslint-disable-line react-hooks/exhaustive-deps
  const cur = byId.get(selId)!
  const clash = draft ? owner(draft, selId) : null
  const have = keysOf(selId)

  const assign = () => {
    if (!draft) return
    if (clash) {
      if (!follow) return
      setKeys(clash.id, keysOf(clash.id).filter((k) => k !== draft))
    }
    if (!have.includes(draft)) setKeys(selId, [...have, draft])
    setDraft('')
    if (clash && follow) { setSelId(clash.id); setCat(clash.cat); setQ('') }
  }
  const setL = (p: Partial<Look>) => { const n = { ...look, ...p }; setLook(n); applyLook(n) }

  useEffect(() => {
    const k = (e: KeyboardEvent) => { if (e.key === 'Escape' && !capturing) props.onClose() }
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])

  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="kz-dlg" role="dialog" aria-label="Customize">
        <div className="kz-head"><b>Options</b><button className="kz-x" onClick={props.onClose} aria-label="Close">✕</button></div>
        <div className="kz-sub">Customization</div>
        <div className="kz-body">
          <div className="kz-nav">
            <button className={page === 'look' ? 'on' : ''} onClick={() => setPage('look')}>Appearance</button>
            <button className={page === 'cmds' ? 'on' : ''} onClick={() => setPage('cmds')}>Shortcut keys</button>
          </div>
          <div className="kz-main">
            {page === 'look' && (
              <div className="kz-look">
                <label className="kz-chk"><input type="checkbox" checked={look.center} onChange={(e) => setL({ center: e.target.checked })} />Centre dialog boxes</label>
                <h5>Size</h5>
                <div className="kz-row">
                  <input type="range" min={80} max={150} step={10} value={look.scale} onChange={(e) => setL({ scale: +e.target.value })} />
                  <span className="kz-pct">{look.scale} %</span>
                  <button className="kz-btn" onClick={() => setL({ scale: 100 })}>Reset to default</button>
                </div>
                <p className="kz-note">Makes the whole of Vprint larger or smaller. 100 % is the normal size.</p>
                <h5>Colour</h5>
                <div className="kz-row">
                  <span className="kz-lab">Theme:</span>
                  <select className="kz-in" value={look.theme} onChange={(e) => setL({ theme: e.target.value as Look['theme'] })}>
                    <option value="light">Light</option><option value="dark">Dark</option>
                  </select>
                </div>
              </div>
            )}
            {page === 'cmds' && (
              <div className="kz-cmds">
                <div className="kz-left">
                  <select className="kz-in" value={q ? '' : cat} onChange={(e) => { setCat(e.target.value); setQ('') }}>
                    {q && <option value="">Search results</option>}
                    {CATS.map((c) => <option key={c}>{c}</option>)}
                  </select>
                  <input className="kz-in" placeholder="Search…" value={q} onChange={(e) => setQ(e.target.value)} />
                  <div className="kz-list">
                    {list.map((c) => (
                      <button key={c.id} className={c.id === selId ? 'on' : ''} onClick={() => { setSelId(c.id); setDraft('') }}>
                        <span>{c.label}</span><em>{keysOf(c.id)[0] ?? ''}</em>
                      </button>
                    ))}
                    {!list.length && <div className="kz-empty">Nothing found.</div>}
                  </div>
                </div>
                <div className="kz-right">
                  <div className="kz-tabs">
                    <button className={tab === 'gen' ? 'on' : ''} onClick={() => setTab('gen')}>General</button>
                    <button className={tab === 'keys' ? 'on' : ''} onClick={() => setTab('keys')}>Shortcut keys</button>
                  </div>
                  {tab === 'gen' ? (
                    <div className="kz-pane">
                      <div className="kz-f"><label>Caption:</label><div className="kz-ro">{cur.label}</div></div>
                      <div className="kz-f"><label>Group:</label><div className="kz-ro">{cur.cat}</div></div>
                      <div className="kz-f"><label>Tooltip:</label><div className="kz-ro tall">{cur.tip ?? cur.label}</div></div>
                    </div>
                  ) : (
                    <div className="kz-pane">
                      <div className="kz-t">{cur.label}</div>
                      <label>Current shortcut keys:</label>
                      <div className="kz-cur">
                        <div className="kz-keys">
                          {have.length ? have.map((k) => <span key={k} className={k === have[0] ? 'sel' : ''}>{k}</span>) : <i>none</i>}
                        </div>
                        <div className="kz-stack">
                          <button className="kz-btn" disabled={!have.length} onClick={() => setKeys(selId, have.slice(0, -1))} title="Removes the last shortcut in the list">Delete</button>
                          <button className="kz-btn" disabled={isDefault(selId)} onClick={() => resetKeys(selId)}>Restore default</button>
                        </div>
                      </div>
                      <label>New shortcut key:</label>
                      <div className="kz-cur">
                        <input
                          className="kz-in kz-cap"
                          value={draft}
                          placeholder="Click here, then press the keys"
                          readOnly
                          onFocus={() => setCapturing(true)}
                          onBlur={() => setCapturing(false)}
                          onKeyDown={(e) => {
                            e.preventDefault()
                            e.stopPropagation()
                            if (e.key === 'Backspace' && !e.ctrlKey && !e.altKey) return setDraft('')
                            const c = comboOf(e.nativeEvent)
                            if (c) setDraft(c)
                          }}
                        />
                        <button className="kz-btn" disabled={!draft || (!!clash && !follow)} onClick={assign}>Assign</button>
                      </div>
                      <label className="kz-chk"><input type="checkbox" checked={follow} onChange={(e) => setFollow(e.target.checked)} />Assign and go to conflict</label>
                      <div className="kz-assigned">Currently assigned to: <b>{clash ? clash.label : draft ? '— nothing, it is free' : ''}</b></div>
                      <div className="kz-foot">
                        <button className="kz-btn" onClick={() => { if (confirm('Put every shortcut back to its original key?')) resetKeys() }}>Reset all</button>
                        <button className="kz-btn" onClick={() => setViewAll(true)}>View all…</button>
                      </div>
                    </div>
                  )}
                </div>
              </div>
            )}
          </div>
        </div>
        <div className="kz-end"><button className="kz-btn primary" onClick={props.onClose}>OK</button></div>
        {viewAll && (
          <div className="kz-all">
            <div className="kz-head"><b>All shortcut keys</b><button className="kz-x" onClick={() => setViewAll(false)}>✕</button></div>
            <div className="kz-allbody">
              {CATS.map((c) => (
                <div key={c}>
                  <h5>{c}</h5>
                  {CMDS.filter((x) => x.cat === c).map((x) => <div className="kz-ar" key={x.id}><span>{x.label}</span><em>{keysOf(x.id).join('   ') || '—'}</em></div>)}
                </div>
              ))}
            </div>
          </div>
        )}
      </div>
    </>
  )
}
