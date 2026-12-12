import { useEffect, useMemo, useState, useSyncExternalStore } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open } from '@tauri-apps/plugin-dialog'
import { DEFAULTS, type Args } from './args'
import { loadGlobal } from './global'
import { loadPresets, type Preset } from './presets'
import { Check, Seg, Switch } from './ui'
import './batch.css'

/* ───────── what can run: layout presets (N-up, Cut stack, Booklet, Dutch cut) ───────── */

const NOT_LAYOUT = ['vdp', 'plate', 'sidebind', 'gang', 'pdf', 'editor', 'check', 'diecut', 'curves', 'estimate'] as const

export function layoutPresets(): Preset[] {
  return loadPresets().filter((p) => !p.kind && !NOT_LAYOUT.some((k) => (p.data as Partial<Args> | undefined)?.[k]))
}

/* ───────── settings kept between runs ───────── */

export interface BatchPrefs { presetId: string; beside: boolean; folder: string; pattern: string; check: boolean; skipProblems: boolean }
const PREFS = 'vprint.batch'
export const DEFAULT_PATTERN = '{name}_{preset}'
export function loadBatchPrefs(): BatchPrefs {
  try { return { presetId: '', beside: true, folder: '', pattern: DEFAULT_PATTERN, check: true, skipProblems: false, ...JSON.parse(localStorage.getItem(PREFS) ?? '{}') } } catch { return { presetId: '', beside: true, folder: '', pattern: DEFAULT_PATTERN, check: true, skipProblems: false } }
}
const saveBatchPrefs = (p: BatchPrefs) => localStorage.setItem(PREFS, JSON.stringify(p))

export interface HotFolder {
  id: string
  on: boolean
  folder: string
  presetId: string
  outFolder: string
  mask: string
  pattern: string
  /** the original after imposing: 0 stays, 1 moves to Done, 2 is deleted */
  after: 0 | 1 | 2
  waitSeconds: number
  failedFolder: boolean
}
const HOT = 'vprint.hotfolders'
const DONE = 'vprint.hot.done'
export const loadHotFolders = (): HotFolder[] => { try { return JSON.parse(localStorage.getItem(HOT) ?? '[]') } catch { return [] } }
const saveHotFolders = (l: HotFolder[]) => { localStorage.setItem(HOT, JSON.stringify(l)); bump() }
export const newHotFolder = (folder: string): HotFolder => ({ id: Math.random().toString(36).slice(2, 10), on: true, folder, presetId: layoutPresets()[0]?.id ?? '', outFolder: '', mask: '*.pdf', pattern: DEFAULT_PATTERN, after: 1, waitSeconds: 5, failedFolder: true })
const sep = (p: string) => (p.includes('/') && !p.includes('\\') ? '/' : '\\')
const join = (a: string, b: string) => `${a.replace(/[\\/]+$/, '')}${sep(a)}${b}`
const dirOf = (p: string) => p.replace(/[\\/][^\\/]*$/, '')
const baseOf = (p: string) => p.replace(/^.*[\\/]/, '')
const same = (a: string, b: string) => a.replace(/[\\/]+$/, '').toLowerCase() === b.replace(/[\\/]+$/, '').toLowerCase()
/** where a hot folder writes: its own, or `Ready` inside the watched folder */
export const hotOut = (h: HotFolder) => (!h.outFolder.trim() || same(h.outFolder, h.folder) ? join(h.folder, 'Ready') : h.outFolder.trim())

/* ───────── the runner: one queue for batches and hot folders, independent of any screen ───────── */

export type Status = 'wait' | 'queued' | 'run' | 'ok' | 'skip' | 'fail'
export interface Job {
  id: number
  path: string
  name: string
  status: Status
  message: string
  out: string
  problems: string[]
  /** 'batch' or the id of a hot folder */
  source: string
  presetId: string
  outDir: string
  pattern: string
  check: boolean
  skipProblems: boolean
  hot?: HotFolder
  key?: string
  at: number
}
interface State { jobs: Job[]; running: boolean; hotStatus: Record<string, string>; notes: string }

let state: State = { jobs: [], running: false, hotStatus: {}, notes: '' }
let nextId = 1
let stopFlag = false
let notify: ((text: string) => void) | null = null
const subs = new Set<() => void>()
function bump() { state = { ...state }; subs.forEach((f) => f()) }
const patchJob = (id: number, p: Partial<Job>) => { state = { ...state, jobs: state.jobs.map((j) => (j.id === id ? { ...j, ...p } : j)) }; subs.forEach((f) => f()) }
export const useRunner = () => useSyncExternalStore((f) => { subs.add(f); return () => { subs.delete(f) } }, () => state)
/** The main window shows the end of a run here. */
export const setBatchNotifier = (f: ((text: string) => void) | null) => { notify = f }

const stamp = () => ({ date: new Date().toLocaleDateString('en-CA'), time: new Date().toTimeString().slice(0, 5) })

/** The settings a preset gives one file. */
function argsFor(p: Preset, path: string): Args {
  const base = baseOf(path).replace(/\.pdf$/i, '')
  const { date, time } = stamp()
  return { ...DEFAULTS, ...(p.data as Partial<Args>), jobName: base, jobDate: date, jobTime: time }
}

const doneKeys = (): string[] => { try { return JSON.parse(localStorage.getItem(DONE) ?? '[]') } catch { return [] } }
const markDone = (key: string) => { const l = doneKeys(); if (!l.includes(key)) localStorage.setItem(DONE, JSON.stringify([...l, key].slice(-3000))) }

interface FileResult { ok: boolean; skipped: boolean; message: string; out: string; sheets: number; pages: number; problems: string[] }

async function runJob(j: Job) {
  patchJob(j.id, { status: 'run', message: '' })
  const preset = loadPresets().find((p) => p.id === j.presetId)
  let r: FileResult
  if (!preset) {
    r = { ok: false, skipped: false, message: 'The preset no longer exists — pick one again.', out: '', sheets: 0, pages: 0, problems: [] }
  } else {
    const args = argsFor(preset, j.path)
    // the preset's page steps that are switched on
    const steps = ((preset.data as { steps?: { on: boolean }[] }).steps ?? []).filter((x) => x.on)
    const c = loadGlobal().checks
    try {
      r = await invoke<FileResult>('batch_run_file', {
        job: { input: j.path, steps, args, checks: j.check ? { sizes: c.sizes, slot: c.slot, off: c.off } : {}, skipProblems: j.skipProblems, outDir: j.outDir, pattern: j.pattern, preset: preset.name },
      })
    } catch (e) {
      r = { ok: false, skipped: false, message: String(e), out: '', sheets: 0, pages: 0, problems: [] }
    }
  }
  let message = r.ok ? `${r.message}${r.problems.length ? ` · ${r.problems.join('  ·  ')}` : ''}` : r.message
  if (j.hot) message += await afterHot(j, r)
  patchJob(j.id, { status: r.ok ? 'ok' : r.skipped ? 'skip' : 'fail', message, out: r.out, problems: r.problems })
}

/** What a hot folder does with the original once its file is made (or could not be). */
async function afterHot(j: Job, r: FileResult): Promise<string> {
  const h = j.hot!
  if (j.key) markDone(j.key)
  try {
    if (r.ok) {
      if (h.after === 1) { await invoke('batch_move', { path: j.path, dir: join(h.folder, 'Done') }); return ' · original moved to Done' }
      if (h.after === 2) { await invoke('batch_delete', { path: j.path }); return ' · original deleted' }
      return ''
    }
    if (h.failedFolder) {
      const why = `Vprint could not impose ${baseOf(j.path)} (${new Date().toLocaleString()}).\r\n\r\n${r.message}\r\n\r\nFix the file and copy it into the folder again.\r\n`
      await invoke('batch_move', { path: j.path, dir: join(h.folder, 'Failed'), note: why })
      return ' · moved to Failed with a note'
    }
  } catch (e) {
    return ` · the original could not be moved (${String(e)})`
  }
  return ''
}

async function writeNotes(jobs: Job[]) {
  const bad = jobs.filter((j) => j.problems.length || j.status === 'fail' || j.status === 'skip')
  if (!bad.length) return ''
  const first = jobs.find((j) => j.out || j.path)
  const dir = jobs[0].outDir || (first ? dirOf(first.out || first.path) : '')
  if (!dir) return ''
  const { date, time } = stamp()
  const preset = loadPresets().find((p) => p.id === jobs[0].presetId)?.name ?? ''
  const text = [`Vprint batch, ${new Date().toLocaleString()} — preset “${preset}”.`, '', ...bad.map((j) => `${baseOf(j.path)}\r\n    ${j.status === 'ok' ? 'made, with:' : j.status === 'skip' ? 'skipped:' : 'not made:'} ${j.problems.length ? j.problems.join('  ·  ') : j.message}`), ''].join('\r\n')
  const file = join(dir, `Batch notes ${date} ${time.replace(':', '')}.txt`)
  try { await invoke('write_text_file', { path: file, text }); return file } catch { return '' }
}

let pumping = false
async function pump() {
  if (pumping) return
  pumping = true
  state = { ...state, running: true }
  bump()
  const ran: Job[] = []
  try {
    for (;;) {
      if (stopFlag) break
      const j = state.jobs.find((x) => x.status === 'queued')
      if (!j) break
      await runJob(j)
      ran.push(state.jobs.find((x) => x.id === j.id)!)
    }
    if (stopFlag) state = { ...state, jobs: state.jobs.map((j) => (j.status === 'queued' ? { ...j, status: 'wait' as Status, message: 'Stopped' } : j)) }
    const batch = ran.filter((j) => j.source === 'batch')
    if (batch.length) {
      const note = loadBatchPrefs().skipProblems ? '' : await writeNotes(batch)
      const n = (s: Status) => batch.filter((j) => j.status === s).length
      state = { ...state, notes: note }
      notify?.(`Batch ${stopFlag ? 'stopped' : 'finished'}: ${n('ok')} ready${n('skip') ? `, ${n('skip')} skipped` : ''}${n('fail') ? `, ${n('fail')} failed` : ''}${note ? ' — a note was saved with the files' : ''}.`)
    }
    const hot = ran.filter((j) => j.source !== 'batch')
    if (hot.length) {
      const bad = hot.filter((j) => j.status !== 'ok').length
      notify?.(`Hot folders: ${hot.length - bad} file(s) ready${bad ? `, ${bad} could not be made` : ''}.`)
    }
  } finally {
    // keep the last 100 hot-folder entries
    const hotJobs = state.jobs.filter((j) => j.source !== 'batch' && j.status !== 'queued')
    const drop = new Set(hotJobs.slice(0, Math.max(0, hotJobs.length - 100)).map((j) => j.id))
    state = { ...state, running: false, jobs: state.jobs.filter((j) => !drop.has(j.id)) }
    stopFlag = false
    pumping = false
    bump()
  }
}

/* ───────── batch actions ───────── */

export async function addToBatch(paths: string[]) {
  const files = await invoke<string[]>('batch_list_pdfs', { paths })
  const have = new Set(state.jobs.filter((j) => j.source === 'batch').map((j) => j.path.toLowerCase()))
  const fresh: Job[] = files.filter((f) => !have.has(f.toLowerCase())).map((path) => ({ id: nextId++, path, name: baseOf(path), status: 'wait', message: '', out: '', problems: [], source: 'batch', presetId: '', outDir: '', pattern: '', check: false, skipProblems: false, at: Date.now() }))
  state = { ...state, jobs: [...state.jobs, ...fresh] }
  bump()
  return fresh.length
}
export function removeFromBatch(id: number) { state = { ...state, jobs: state.jobs.filter((j) => j.id !== id || j.status === 'run') }; bump() }
export function clearBatch() { state = { ...state, jobs: state.jobs.filter((j) => j.source !== 'batch' || j.status === 'run' || j.status === 'queued'), notes: '' }; bump() }
export function runBatch(p: BatchPrefs) {
  saveBatchPrefs(p)
  const todo = state.jobs.filter((j) => j.source === 'batch' && j.status !== 'queued' && j.status !== 'run')
  const ids = new Set(todo.map((j) => j.id))
  state = { ...state, notes: '', jobs: state.jobs.map((j) => (ids.has(j.id) ? { ...j, status: 'queued' as Status, message: '', out: '', problems: [], presetId: p.presetId, outDir: p.beside ? '' : p.folder, pattern: p.pattern, check: p.check, skipProblems: p.skipProblems } : j)) }
  bump()
  void pump()
}
export function stopRunner() { stopFlag = true; bump() }

/* ───────── hot folders: watched by a timer, files made once they stop changing ───────── */

const seen = new Map<string, { since: number }>()
let hotTimer: number | undefined
let ticking = false

async function hotTick() {
  if (ticking) return
  ticking = true
  try {
    const folders = loadHotFolders().filter((h) => h.on)
    const done = new Set(doneKeys())
    const alive = new Set<string>()
    const status: Record<string, string> = {}
    for (const h of folders) {
      let files: { path: string; size: number; modifiedMs: number }[]
      try {
        files = await invoke('hot_scan', { folder: h.folder, mask: h.mask })
      } catch (e) {
        status[h.id] = String(e)
        continue
      }
      let waiting = 0
      for (const f of files) {
        const key = `${f.path.toLowerCase()}|${f.size}|${f.modifiedMs}`
        alive.add(key)
        if (done.has(key) || state.jobs.some((j) => j.key === key)) continue
        const s = seen.get(key) ?? { since: Date.now() }
        seen.set(key, s)
        if (Date.now() - s.since < Math.max(1, Math.min(600, h.waitSeconds)) * 1000) { waiting++; continue }
        state = { ...state, jobs: [...state.jobs, { id: nextId++, path: f.path, name: baseOf(f.path), status: 'queued', message: '', out: '', problems: [], source: h.id, presetId: h.presetId, outDir: hotOut(h), pattern: h.pattern, check: true, skipProblems: false, hot: h, key, at: Date.now() }] }
        bump()
        void pump()
      }
      status[h.id] = waiting ? `Watching · ${waiting} file(s) still arriving` : 'Watching'
    }
    for (const k of [...seen.keys()]) if (!alive.has(k)) seen.delete(k)
    if (JSON.stringify(status) !== JSON.stringify(state.hotStatus)) { state = { ...state, hotStatus: status }; bump() }
  } finally {
    ticking = false
  }
}

/** Starts watching (once). Hot folders work while Vprint is open. */
export function startHotFolders() {
  if (hotTimer || !('__TAURI_INTERNALS__' in window)) return
  hotTimer = window.setInterval(() => void hotTick(), 2000)
  void hotTick()
}

/* ───────── dropping files on the Batch window instead of opening them in the main view ───────── */

let dropHook: ((paths: string[]) => void) | null = null
/** Returns true when the open Batch window took the dropped files. */
export const batchTookDrop = (paths: string[]) => { if (!dropHook) return false; dropHook(paths); return true }

/* ───────── Batch window ───────── */

const ICON: Record<Status, string> = { wait: '·', queued: '…', run: '▶', ok: '✓', skip: '↷', fail: '✕' }

export function expandPattern(pattern: string, base: string, preset: string, pages = 0, sheets = 0) {
  const { date, time } = stamp()
  let out = (pattern.trim() || DEFAULT_PATTERN)
  for (const [k, v] of [['{name}', base], ['{preset}', preset], ['{date}', date], ['{time}', time.replace(':', '')], ['{pages}', pages ? String(pages) : ''], ['{sheets}', sheets ? String(sheets) : '']]) out = out.replace(new RegExp(k.replace(/[{}]/g, '\\$&'), 'gi'), v)
  return out.replace(/[<>:"/\\|?*]/g, '_').trim().replace(/\.+$/, '') || base
}

export function BatchDialog(props: { onClose: () => void; note: (t: string) => void }) {
  const st = useRunner()
  const presets = useMemo(() => layoutPresets(), [])
  const [p, setP] = useState<BatchPrefs>(() => { const l = loadBatchPrefs(); return { ...l, presetId: presets.some((x) => x.id === l.presetId) ? l.presetId : presets[0]?.id ?? '' } })
  const set = <K extends keyof BatchPrefs>(k: K, v: BatchPrefs[K]) => setP((x) => { const n = { ...x, [k]: v }; saveBatchPrefs(n); return n })
  const jobs = st.jobs.filter((j) => j.source === 'batch')
  const busy = jobs.some((j) => j.status === 'queued' || j.status === 'run')
  const done = jobs.filter((j) => j.status === 'ok' || j.status === 'skip' || j.status === 'fail').length
  const preset = presets.find((x) => x.id === p.presetId)
  const gc = loadGlobal().checks
  const activeChecks = [gc.sizes && 'different page sizes', gc.slot && 'pages bigger than their slot', gc.off && 'pages off the sheet'].filter(Boolean)

  useEffect(() => {
    dropHook = (paths) => { void addToBatch(paths).then((n) => props.note(n ? `${n} file(s) added to the batch.` : 'No new PDF files in that drop.')) }
    return () => { dropHook = null }
  }, [props])
  useEffect(() => {
    const k = (e: KeyboardEvent) => e.key === 'Escape' && props.onClose()
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])

  const addFiles = async () => { const f = await open({ multiple: true, filters: [{ name: 'PDF', extensions: ['pdf'] }] }); if (Array.isArray(f)) await addToBatch(f) }
  const addFolder = async () => { const f = await open({ directory: true }); if (typeof f === 'string') { const n = await addToBatch([f]); if (!n) props.note('That folder has no new PDF files.') } }
  const pickOut = async () => { const f = await open({ directory: true }); if (typeof f === 'string') set('folder', f) }
  const waiting = jobs.filter((j) => j.status !== 'run' && j.status !== 'queued').length
  const canRun = !busy && waiting > 0 && !!preset && (p.beside || !!p.folder.trim())
  const example = jobs[0] ? `${expandPattern(p.pattern, baseOf(jobs[0].path).replace(/\.pdf$/i, ''), preset?.name ?? '', 2, 1)}.pdf` : `${expandPattern(p.pattern, 'Gupta cards', preset?.name ?? 'Cards 12-up', 2, 1)}.pdf`
  const reveal = (path: string) => { void invoke('curves_reveal', { path }).catch((e) => props.note(String(e))) }
  const lastOut = [...jobs].reverse().find((j) => j.out)?.out

  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="kz-dlg bt-dlg" role="dialog" aria-label="Batch">
        <div className="kz-head"><b>Batch — many files, one preset</b><button className="kz-x" onClick={props.onClose} aria-label="Close">✕</button></div>
        <div className="bt-body">
          <div className="bt-set">
            <label>Preset</label>
            <select className="combo" value={p.presetId} disabled={busy} onChange={(e) => set('presetId', e.target.value)}>
              {presets.length === 0 && <option value="">No layout presets yet — save one in Presets</option>}
              {presets.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}
            </select>
            <label>Save in</label>
            <div className="bt-row">
              <Seg value={p.beside ? 1 : 0} options={[[1, 'Next to each file'], [0, 'One folder']]} onChange={(v) => set('beside', v === 1)} />
              {!p.beside && (
                <>
                  <input className="field" style={{ flex: 1 }} placeholder="D:\Ready" value={p.folder} onChange={(e) => set('folder', e.target.value)} />
                  <button className="btn" onClick={() => void pickOut()}>Choose…</button>
                </>
              )}
            </div>
            <label>File name</label>
            <div>
              <input className="field" value={p.pattern} disabled={busy} onChange={(e) => set('pattern', e.target.value)} />
              <div className="bt-hint">{'{name}  {preset}  {date}  {pages}  {sheets}'} → <b>{example}</b>. A name already taken gets a number; nothing is replaced.</div>
            </div>
            <label>Check</label>
            <div>
              <Check on={p.check} onChange={(v) => set('check', v)}>Check every file first (as set in Global settings)</Check>
              {p.check && <div className="bt-hint">{activeChecks.length ? `Looks for: ${activeChecks.join(', ')}.` : 'No check is switched on in Global settings yet, so nothing would be flagged — turn them on there.'}</div>}
              {p.check && (
                <div className="bt-row" style={{ marginTop: 6 }}>
                  <span className="bt-hint" style={{ margin: 0 }}>A file with a problem:</span>
                  <Seg value={p.skipProblems ? 1 : 0} options={[[1, 'Skip it'], [0, 'Make it, add a note']]} onChange={(v) => set('skipProblems', v === 1)} />
                </div>
              )}
            </div>
          </div>
          <div className="bt-list">
            {jobs.length === 0 ? (
              <div className="bt-empty">
                <b>Drop PDFs or a whole folder here.</b>
                <span>Each file is imposed on its own with the preset — its page steps and marks included. Your PDFs are only read.</span>
              </div>
            ) : (
              jobs.map((j) => (
                <div key={j.id} className={`bt-item ${j.status}`}>
                  <span className="bt-ico">{ICON[j.status]}</span>
                  <div className="bt-name">
                    <div>{j.name}</div>
                    {j.message && <div className="bt-msg">{j.message}</div>}
                  </div>
                  {j.out && <button className="bt-link" onClick={() => reveal(j.out)}>Show</button>}
                  {(j.status === 'wait' || j.status === 'ok' || j.status === 'skip' || j.status === 'fail') && <button className="bt-x" title="Take this file off the list" onClick={() => removeFromBatch(j.id)}>✕</button>}
                </div>
              ))
            )}
          </div>
          <div className="bt-status">
            {busy ? `Working — ${done} of ${jobs.length} done. You can keep using the app.` : jobs.length ? `${jobs.filter((j) => j.status === 'ok').length} ready · ${jobs.filter((j) => j.status === 'skip').length} skipped · ${jobs.filter((j) => j.status === 'fail').length} failed` : 'No files yet — drop PDFs or a folder here, or use Add files.'}
            {st.notes && <> · <button className="bt-link" onClick={() => reveal(st.notes)}>Show the notes</button></>}
          </div>
        </div>
        <div className="kz-end">
          <button className="kz-btn" disabled={busy} onClick={() => void addFiles()}>Add files…</button>
          <button className="kz-btn" disabled={busy} onClick={() => void addFolder()}>Add a folder…</button>
          <button className="kz-btn" disabled={busy || jobs.length === 0} onClick={clearBatch}>Clear</button>
          <span style={{ flex: 1 }} />
          {lastOut && !busy && <button className="kz-btn" onClick={() => reveal(lastOut)}>Open the folder</button>}
          {busy ? <button className="kz-btn" onClick={stopRunner}>{stopFlagText()}</button> : <button className="kz-btn primary" disabled={!canRun} onClick={() => runBatch(p)}>Run {waiting} file{waiting === 1 ? '' : 's'}</button>}
          <button className="kz-btn" onClick={props.onClose}>Close</button>
        </div>
      </div>
    </>
  )
}
const stopFlagText = () => (stopFlag ? 'Stopping after the file in hand…' : 'Stop')

/* ───────── Hot folders window ───────── */

export function HotFoldersDialog(props: { onClose: () => void; note: (t: string) => void }) {
  const st = useRunner()
  const presets = useMemo(() => layoutPresets(), [])
  const [list, setList] = useState<HotFolder[]>(loadHotFolders)
  const [sel, setSel] = useState(0)
  const cur = list[sel]
  const save = (l: HotFolder[]) => { setList(l); saveHotFolders(l) }
  const patch = (p: Partial<HotFolder>) => save(list.map((h, i) => (i === sel ? { ...h, ...p } : h)))
  useEffect(() => {
    const k = (e: KeyboardEvent) => e.key === 'Escape' && props.onClose()
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])
  const add = async () => {
    const f = await open({ directory: true })
    if (typeof f !== 'string') return
    if (list.some((h) => same(h.folder, f))) return props.note('That folder is already watched.')
    save([...list, newHotFolder(f)])
    setSel(list.length)
  }
  const pickOut = async () => { const f = await open({ directory: true }); if (typeof f === 'string') patch({ outFolder: f }) }
  const log = st.jobs.filter((j) => j.source !== 'batch').slice().reverse().slice(0, 40)
  const reveal = (path: string) => { void invoke('curves_reveal', { path }).catch((e) => props.note(String(e))) }

  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="kz-dlg bt-dlg hot" role="dialog" aria-label="Hot folders">
        <div className="kz-head"><b>Hot folders — a folder that imposes by itself</b><button className="kz-x" onClick={props.onClose} aria-label="Close">✕</button></div>
        <div className="bt-body hotbody">
          <p className="bt-hint" style={{ margin: '0 0 8px' }}>Every PDF copied into a watched folder is imposed with that folder's preset, all by itself, while Vprint is open. A file that is still being copied is never touched. Folders on the network work too, as long as this PC can open them.</p>
          <div className="hot-cols">
            <div className="hot-left">
              {list.length === 0 && <div className="bt-hint">No folders yet. “+ Add a folder” picks one to watch.</div>}
              {list.map((h, i) => (
                <div key={h.id} className={`hot-item${i === sel ? ' sel' : ''}`} onClick={() => setSel(i)}>
                  <div style={{ flex: 1, minWidth: 0 }}>
                    <div className="hot-t">{baseOf(h.folder.replace(/[\\/]+$/, '')) || h.folder}</div>
                    <div className="hot-s">{h.on ? st.hotStatus[h.id] ?? 'Starting…' : 'Off'}</div>
                  </div>
                  <Switch on={h.on} onChange={(v) => save(list.map((x, j) => (j === i ? { ...x, on: v } : x)))} label="Watch this folder" />
                </div>
              ))}
              <button className="btn wide" style={{ marginTop: 6 }} onClick={() => void add()}>+ Add a folder</button>
            </div>
            <div className="hot-right">
              {cur ? (
                <div className="bt-set">
                  <label>Watching</label>
                  <div className="bt-row"><span className="hot-path">{cur.folder}</span><button className="bt-link" onClick={() => reveal(cur.folder)}>Show</button></div>
                  <label>Preset</label>
                  <select className="combo" value={cur.presetId} onChange={(e) => patch({ presetId: e.target.value })}>
                    {!presets.some((x) => x.id === cur.presetId) && <option value={cur.presetId}>— pick a preset —</option>}
                    {presets.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}
                  </select>
                  <label>Save in</label>
                  <div className="bt-row">
                    <input className="field" style={{ flex: 1 }} placeholder={join(cur.folder, 'Ready')} value={cur.outFolder} onChange={(e) => patch({ outFolder: e.target.value })} />
                    <button className="btn" onClick={() => void pickOut()}>Choose…</button>
                  </div>
                  <label>File name</label>
                  <input className="field" value={cur.pattern} onChange={(e) => patch({ pattern: e.target.value })} />
                  <label>Files</label>
                  <input className="field" style={{ width: 150 }} value={cur.mask} onChange={(e) => patch({ mask: e.target.value })} />
                  <label>After imposing, the original</label>
                  <Seg value={cur.after} options={[[0, 'Stays'], [1, 'Moves to Done'], [2, 'Is deleted']]} onChange={(v) => patch({ after: v })} />
                  <label>Start when the file has stayed</label>
                  <div className="bt-row">
                    <input className="field" style={{ width: 70 }} type="number" min={1} max={600} value={cur.waitSeconds} onChange={(e) => patch({ waitSeconds: Math.max(1, Math.min(600, Number(e.target.value) || 5)) })} />
                    <span className="bt-hint" style={{ margin: 0 }}>seconds unchanged</span>
                  </div>
                  <label>A file that fails</label>
                  <Check on={cur.failedFolder} onChange={(v) => patch({ failedFolder: v })}>Goes to Failed, with a note saying why</Check>
                  <label />
                  <button className="btn" style={{ color: '#b42318' }} onClick={() => { if (confirm(`Stop watching ${cur.folder}?`)) { save(list.filter((_, i) => i !== sel)); setSel(0) } }}>Remove this hot folder</button>
                </div>
              ) : (
                <div className="bt-empty"><b>Add a folder to begin.</b><span>Pick a preset for it and copy a PDF in — the finished sheets appear in its Ready folder.</span></div>
              )}
              <div className="bt-hint" style={{ margin: '10px 2px 4px' }}>If a name is taken in the output folder a number is added — a made file never replaces another. Each file gets the check before it is made; the log shows what it found. Folders named Ready, Done and Failed inside a watched folder are never watched.</div>
            </div>
          </div>
          <div className="bt-cap">Log</div>
          <div className="hot-log">
            {log.length === 0 && <div className="bt-hint">Nothing yet.</div>}
            {log.map((j) => (
              <div key={j.id} className={`bt-item ${j.status}`}>
                <span className="bt-ico">{ICON[j.status]}</span>
                <div className="bt-name"><div>{j.name}</div>{j.message && <div className="bt-msg">{j.message}</div>}</div>
                {j.out && <button className="bt-link" onClick={() => reveal(j.out)}>Show</button>}
              </div>
            ))}
          </div>
        </div>
        <div className="kz-end"><span style={{ flex: 1 }} /><button className="kz-btn primary" onClick={props.onClose}>Close</button></div>
      </div>
    </>
  )
}
