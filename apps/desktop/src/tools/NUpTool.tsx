import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { getCurrentWindow } from '@tauri-apps/api/window'
import * as pdfjs from 'pdfjs-dist'
import workerUrl from 'pdfjs-dist/build/pdf.worker.min.mjs?url'

pdfjs.GlobalWorkerOptions.workerSrc = workerUrl

type Unit = 'mm' | 'cm' | 'in' | 'pt'
const MM_PER: Record<Unit, number> = { mm: 1, cm: 10, in: 25.4, pt: 1 / 2.834645669291339 }
const toMm = (v: number, u: Unit) => v * MM_PER[u]
const fromMm = (mm: number, u: Unit) => mm / MM_PER[u]
const PT_PER_MM = 2.834645669291339

const SHEETS: [string, number, number][] = [
  ['A4 (210 × 297 mm)', 210, 297],
  ['A3 (297 × 420 mm)', 297, 420],
  ['12 × 18 in', 304.8, 457.2],
  ['13 × 19 in', 330.2, 482.6],
  ['15 × 20 in', 381, 508],
  ['18 × 23 in', 457.2, 584.2],
  ['18 × 25 in', 457.2, 635],
  ['19 × 26 in', 482.6, 660.4],
  ['20 × 30 in', 508, 762],
]

interface Args {
  cutStack: boolean
  sheetWidthMm: number
  sheetHeightMm: number
  landscape: boolean
  rows: number
  columns: number
  gapMm: number
  gapYMm: number | null
  marginMm: number
  sideMargins: boolean
  marginTopMm: number
  marginBottomMm: number
  marginLeftMm: number
  marginRightMm: number
  rotatePages: boolean
  copies: number
  duplex: boolean
  tumbleBack: boolean
  sheetOrder: number
  placement: number
  blockTurn: number
  gapList: string
  flipRule: string
  shuffleRule: string
  layoutCopiesX: number
  layoutCopiesY: number
  pressXMm: number
  pressYMm: number
  pressRotDeg: number
  pressTarget: number
  cropMarks: boolean
}

const DEFAULTS: Args = {
  cutStack: false,
  sheetWidthMm: 330.2,
  sheetHeightMm: 482.6,
  landscape: false,
  rows: 1,
  columns: 1,
  gapMm: 0,
  gapYMm: null,
  marginMm: 0,
  sideMargins: false,
  marginTopMm: 0,
  marginBottomMm: 0,
  marginLeftMm: 0,
  marginRightMm: 0,
  rotatePages: false,
  copies: 1,
  duplex: false,
  tumbleBack: false,
  sheetOrder: 0,
  placement: 0,
  blockTurn: 0,
  gapList: '',
  flipRule: '',
  shuffleRule: '',
  layoutCopiesX: 1,
  layoutCopiesY: 1,
  pressXMm: 0,
  pressYMm: 0,
  pressRotDeg: 0,
  pressTarget: 0,
  cropMarks: false,
}

interface Summary {
  sheetCount: number
  perSheet: number
  percentUsed: number | null
  sheetWidthPt: number
  sheetHeightPt: number
  error: string | null
}
interface Placed { page: number; x: number; y: number; w: number; h: number; rot: number; fine: number }
interface SheetData { sheetWidthPt: number; sheetHeightPt: number; pages: Placed[]; marks: [number, number, number, number][] }

const fmt = (v: number) => (Math.round(v * 100) / 100).toString()
const clamp = (v: number, a: number, b: number) => Math.min(b, Math.max(a, v))

/* ───────── small controls ───────── */

function Num(props: {
  value: number
  onChange: (v: number) => void
  min?: number
  max?: number
  step?: number
  int?: boolean
}) {
  const { value, onChange, min = 0, max = 100000, step = 1, int } = props
  const show = (v: number) => (int ? String(Math.round(v)) : fmt(v))
  const [text, setText] = useState(show(value))
  const [focus, setFocus] = useState(false)
  useEffect(() => {
    if (!focus) setText(show(value))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value, focus])
  const commit = (v: number) => {
    if (Number.isNaN(v)) return setText(show(value))
    const c = clamp(int ? Math.round(v) : v, min, max)
    onChange(c)
    setText(show(c))
  }
  return (
    <div className="num">
      <input
        value={text}
        onFocus={() => setFocus(true)}
        onBlur={() => {
          setFocus(false)
          commit(parseFloat(text))
        }}
        onKeyDown={(e) => {
          if (e.key === 'Enter') commit(parseFloat(text))
          if (e.key === 'ArrowUp') commit(value + step)
          if (e.key === 'ArrowDown') commit(value - step)
        }}
        onChange={(e) => setText(e.target.value)}
      />
      <button className="st" tabIndex={-1} onClick={() => commit(value - step)}>−</button>
      <span className="dv" />
      <button className="st" tabIndex={-1} onClick={() => commit(value + step)}>+</button>
    </div>
  )
}

function Check(props: { on: boolean; onChange: (v: boolean) => void; children: ReactNode; title?: string }) {
  return (
    <div className={`chk${props.on ? ' on' : ''}`} title={props.title} onClick={() => props.onChange(!props.on)}>
      <i />
      <span>{props.children}</span>
    </div>
  )
}

function Seg<T extends string | number>(props: { value: T; options: [T, string][]; onChange: (v: T) => void }) {
  return (
    <div className="seg">
      {props.options.map(([v, l]) => (
        <button key={String(v)} className={v === props.value ? 'on' : ''} onClick={() => props.onChange(v)}>{l}</button>
      ))}
    </div>
  )
}

function Card(props: { title: string; help?: string; children: ReactNode }) {
  return (
    <div className="card">
      <div className="sh">
        <span>{props.title}</span>
        {props.help && <button className="help" title={props.help}>?</button>}
      </div>
      {props.children}
    </div>
  )
}

function Expander(props: { title: string; children: ReactNode; defaultOpen?: boolean }) {
  const [openState, setOpen] = useState(!!props.defaultOpen)
  return (
    <div className={`exp${openState ? ' open' : ''}`}>
      <div className="eh" onClick={() => setOpen(!openState)}>
        <svg viewBox="0 0 10 10"><path d="M3 1 L7 5 L3 9" fill="none" stroke="#5e5e64" strokeWidth="1.6" /></svg>
        {props.title}
      </div>
      {openState && <div>{props.children}</div>}
    </div>
  )
}

function MarkRow(props: { color: string; title: string; sub: string; on: boolean; onChange: (v: boolean) => void }) {
  return (
    <div className="mrow">
      <span className="mico" style={{ background: props.color }} />
      <div style={{ flex: 1, minWidth: 0 }}>
        <div className="mt">{props.title}</div>
        <div className="ms">{props.sub}</div>
      </div>
      <button className={`switch${props.on ? ' on' : ''}`} onClick={() => props.onChange(!props.on)}><i /></button>
    </div>
  )
}

/* ───────── menus ───────── */

const MENUS: Record<string, [string, string, string][]> = {
  File: [['Open PDF…', 'open', 'Ctrl+O'], ['Close file', 'close', 'Ctrl+W'], ['Export PDF…', 'export', 'Ctrl+E'], ['Batch…', 'batch', ''], ['Hot folders…', 'hot', ''], ['Exit', 'exit', '']],
  Edit: [['Preferences…', 'prefs', ''], ['Theme', 'theme', '']],
  Presets: [['Save as preset…', 'save', ''], ['No presets saved yet', 'none', '']],
  About: [['About PrintJi', 'about', ''], ['Check for Updates', 'upd', ''], ['License Information', 'lic', '']],
  Help: [['How to use PrintJi', 'how', 'F1'], ['Step-by-step guides', 'guides', ''], ['Report a problem…', 'report', '']],
}
const MENU_ACTIONS = new Set(['open', 'close', 'export', 'exit'])

const STEP_KINDS = ['Pages to use', 'Cut size and bleed', 'Scale', 'Same size for every page', 'Turn pages', 'Copies by pattern', 'Common back or front', 'Reorder in groups', 'Cut sheets back into pages']

/* ───────── dock ───────── */

const DOCK: [string, string, string][] = [
  ['N-up', 'nup', 'N-up — repeat one design to fill the sheet'],
  ['Cut stack', 'cut', 'Cut stack — print, stack and cut; every pile stays in page order'],
  ['Booklet', 'book', 'Booklet — pages fold into a stitched or glued book'],
  ['Side Bind', 'side', "Side Binding — a strip for the pins, in the page's own colours"],
  ['Dutch cut', 'dutch', 'Dutch cut — turn and pack one design for the most pieces per sheet'],
  ['Gang up', 'gang', 'Gang up — different designs share one sheet, each with its own quantity'],
  ['Plate', 'plate', 'Plate — offset imposition for CTP'],
  ['Press Check', 'check', 'Press Check — is the file ready for plates?'],
  ['VDP', 'vdp', 'VDP — variable data & numbering'],
  ['Dieline', 'die', 'Dieline Studio'],
  ['AI Fix', 'ai', 'AI Design Fix'],
  ['Border Fit', 'border', 'Border Fit'],
  ['Estimate', 'est', 'Estimate — job pricing'],
  ['PDF Tools', 'pdf', 'PDF Tools — merge, backs, repeats, splits'],
  ['Shrink', 'shrink', 'Shrink PDF'],
  ['Editor', 'edit', 'PDF Editor — text, whiteout, boxes, images, watermark'],
  ['Chat', 'chat', 'PrintJi Chat — message and send files between this shop\'s PCs'],
]

function DockIcon({ k }: { k: string }) {
  const p = { fill: 'none', stroke: 'currentColor', strokeWidth: 1.5, strokeLinecap: 'round' as const, strokeLinejoin: 'round' as const }
  switch (k) {
    case 'nup':
      return <svg viewBox="0 0 20 20" {...p}><rect x="2.5" y="2.5" width="6" height="6" /><rect x="11.5" y="2.5" width="6" height="6" /><rect x="2.5" y="11.5" width="6" height="6" /><rect x="11.5" y="11.5" width="6" height="6" /></svg>
    case 'cut':
      return <svg viewBox="0 0 20 20" {...p}><rect x="3" y="3" width="14" height="4" /><rect x="3" y="9" width="14" height="4" /><path d="M2 16h16" strokeDasharray="2 2" /></svg>
    case 'book':
      return <svg viewBox="0 0 20 20" {...p}><path d="M10 5C7 3 4 3 2.5 4v12c1.5-1 4.5-1 7.5 1 3-2 6-2 7.5-1V4C16 3 13 3 10 5z M10 5v12" /></svg>
    default:
      return <svg viewBox="0 0 20 20" {...p}><rect x="3" y="3" width="14" height="14" rx="2" /><path d="M7 8h6M7 12h4" /></svg>
  }
}

/* ───────── main ───────── */

interface Doc { path: string; name: string; sizesPt: [number, number][] }

export default function NUpTool() {
  const [unit, setUnit] = useState<Unit>('mm')
  const [a, setA] = useState<Args>(DEFAULTS)
  const [presetIdx, setPresetIdx] = useState(3)
  const [doc, setDoc] = useState<Doc | null>(null)
  const [summary, setSummary] = useState<Summary | null>(null)
  const [sheets, setSheets] = useState<Record<number, SheetData>>({})
  const [viewAll, setViewAll] = useState(false)
  const [zoom, setZoom] = useState<number | null>(null)
  const [cur, setCur] = useState(0)
  const [note, setNote] = useState<{ text: string; at: number } | null>(null)
  const [, setTick] = useState(0)
  const [menu, setMenu] = useState<string | null>(null)
  const [stepMenu, setStepMenu] = useState(false)
  const [thumbs, setThumbs] = useState<Record<number, string>>({})
  const [busy, setBusy] = useState(false)

  const canvasRef = useRef<HTMLDivElement>(null)
  const [vp, setVp] = useState({ w: 800, h: 600 })
  const pdfRef = useRef<pdfjs.PDFDocumentProxy | null>(null)
  const pending = useRef<Set<number>>(new Set())

  const set = useCallback(<K extends keyof Args>(k: K, v: Args[K]) => setA((p) => ({ ...p, [k]: v })), [])
  const U = (mm: number) => fromMm(mm, unit)
  const M = (v: number) => toMm(v, unit)
  const pageCount = doc?.sizesPt.length ?? 0

  useEffect(() => {
    const el = canvasRef.current
    if (!el) return
    const ro = new ResizeObserver(() => setVp({ w: el.clientWidth, h: el.clientHeight }))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  // Recompute: one or two pages auto-fill the sheet with copies.
  useEffect(() => {
    if (pageCount >= 1 && pageCount <= 2) setA((p) => ({ ...p, copies: clamp(p.rows * p.columns, 1, 1000) }))
  }, [pageCount, a.rows, a.columns])

  const argsKey = JSON.stringify(a)
  useEffect(() => {
    if (!doc) return setSummary(null)
    let dead = false
    invoke<Summary>('nup_summary', { sizesPt: doc.sizesPt, args: a }).then((s) => {
      if (dead) return
      setSummary(s)
      setCur((c) => clamp(c, 0, Math.max(0, (a.duplex ? Math.ceil(s.sheetCount / 2) : s.sheetCount) - 1)))
    })
    return () => { dead = true }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [doc, argsKey])

  const physical = summary ? (a.duplex ? Math.ceil(summary.sheetCount / 2) : summary.sheetCount) : 0
  const shown = useMemo(() => {
    if (!summary || summary.error) return [] as number[]
    if (viewAll) return Array.from({ length: Math.min(summary.sheetCount, 60) }, (_, i) => i)
    return a.duplex ? [cur * 2, cur * 2 + 1].filter((i) => i < summary.sheetCount) : [cur]
  }, [summary, viewAll, cur, a.duplex])

  useEffect(() => {
    if (!doc || shown.length === 0) return setSheets({})
    let dead = false
    Promise.all(shown.map((i) => invoke<SheetData>('nup_sheet', { sizesPt: doc.sizesPt, args: a, sheetIndex: i }).then((d) => [i, d] as const)))
      .then((r) => { if (!dead) setSheets(Object.fromEntries(r)) })
      .catch(() => { if (!dead) setSheets({}) })
    return () => { dead = true }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [doc, shown.join(','), argsKey])

  // real page pictures via pdf.js
  const neededPages = useMemo(() => {
    const s = new Set<number>()
    Object.values(sheets).forEach((sh) => sh.pages.forEach((p) => s.add(p.page)))
    return [...s]
  }, [sheets])
  useEffect(() => {
    const pdf = pdfRef.current
    if (!pdf) return
    neededPages.forEach(async (n) => {
      if (thumbs[n] || pending.current.has(n)) return
      pending.current.add(n)
      try {
        const page = await pdf.getPage(n)
        const base = page.getViewport({ scale: 1 })
        const viewport = page.getViewport({ scale: Math.min(2, 520 / Math.max(base.width, base.height)) })
        const canvas = document.createElement('canvas')
        canvas.width = Math.ceil(viewport.width)
        canvas.height = Math.ceil(viewport.height)
        await page.render({ canvas, viewport }).promise
        setThumbs((t) => ({ ...t, [n]: canvas.toDataURL('image/jpeg', 0.82) }))
      } catch { /* leave the page as a blank white box */ }
    })
  }, [neededPages, thumbs, doc])

  const flash = (text: string) => {
    setNote({ text, at: Date.now() })
    setTimeout(() => setTick((t) => t + 1), 8100)
  }

  const openPdf = useCallback(async () => {
    const picked = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (typeof picked !== 'string') return
    try {
      const info = await invoke<{ pageCount: number; sizesPt: [number, number][] }>('inspect_pdf', { path: picked })
      const bytes = await invoke<ArrayBuffer>('read_pdf_bytes', { path: picked })
      void pdfRef.current?.cleanup()
      pdfRef.current = await pdfjs.getDocument({ data: new Uint8Array(bytes) }).promise
      pending.current.clear()
      setThumbs({})
      setCur(0)
      setDoc({ path: picked, name: picked.split(/[\\/]/).pop() ?? picked, sizesPt: info.sizesPt })
    } catch (e) {
      flash(String(e))
    }
  }, [])

  const exportPdf = useCallback(async () => {
    if (!doc) return
    const base = doc.name.replace(/\.pdf$/i, '')
    const out = await save({ defaultPath: `${base}-imposed.pdf`, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (!out) return
    setBusy(true)
    try {
      const r = await invoke<{ sheetsWritten: number }>('impose_nup', { inputPath: doc.path, outputPath: out, args: a })
      flash(`Saved ${r.sheetsWritten} sheet(s) → ${out}`)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }, [doc, a])

  const fill = useCallback(async () => {
    if (!doc) return flash('Open a PDF first.')
    const r = await invoke<{ rows: number; columns: number; rotated: boolean; count: number } | null>('nup_fill', { sizesPt: doc.sizesPt, args: a })
    if (!r) return flash('Nothing fits — the page is larger than the sheet.')
    setA((p) => ({ ...p, rows: r.rows, columns: r.columns, rotatePages: r.rotated }))
    flash(`Fill sheet: ${r.rows} × ${r.columns} = ${r.count}-up${r.rotated ? ' (pages turned 90°)' : ''}`)
  }, [doc, a])

  const statusText = (() => {
    if (note && Date.now() - note.at < 8000) return note.text
    if (!doc) return 'Open a PDF to begin.'
    if (!summary) return ''
    if (summary.error) return summary.error
    const pct = summary.percentUsed != null ? `  ·  ${summary.percentUsed}% of the sheet used` : ''
    return `${summary.perSheet}-up  ·  ${summary.sheetCount} sheet(s)${pct}`
  })()

  /* ───────── preview geometry ───────── */
  const GAP14 = 14 * PT_PER_MM
  const list = shown.map((i) => sheets[i]).filter(Boolean)
  const fitScale = (() => {
    if (list.length === 0) return 1
    if (viewAll) return 0.28
    const w = list.reduce((s, x) => s + x.sheetWidthPt, 0) + GAP14 * (list.length - 1)
    const h = Math.max(...list.map((x) => x.sheetHeightPt))
    return Math.max(0.05, Math.min((vp.w - 64) / w, (vp.h - 64) / h))
  })()
  const scale = zoom == null ? fitScale : (zoom * 96) / 72
  const zoomLabel = zoom == null ? 'Fit' : `${Math.round(zoom * 100)}%`
  const stepZoom = (f: number) => setZoom(clamp((zoom ?? (fitScale * 72) / 96) * f, 0.05, 8))

  const renderSheet = (idx: number) => {
    const sh = sheets[idx]
    if (!sh) return null
    return (
      <div key={idx} className="wt" style={{ width: sh.sheetWidthPt * scale, height: sh.sheetHeightPt * scale }}>
        {sh.pages.map((p, i) => {
          const swap = p.rot === 90 || p.rot === 270
          const bw = p.w * scale
          const bh = p.h * scale
          const iw = swap ? bh : bw
          const ih = swap ? bw : bh
          const minPx = Math.min(bw, bh)
          return (
            <div key={i}>
              <div className="pg" style={{ left: p.x * scale, top: p.y * scale, width: bw, height: bh, transform: `rotate(${p.fine}deg)` }}>
                <div className="pgi" style={{ left: (bw - iw) / 2, top: (bh - ih) / 2, width: iw, height: ih, transform: `rotate(${p.rot}deg)` }}>
                  {thumbs[p.page] ? <img src={thumbs[p.page]} draggable={false} /> : <div style={{ width: '100%', height: '100%', background: '#fff' }} />}
                </div>
              </div>
              {bw >= 4 && bh >= 4 && (
                <div className="frame" style={{ left: p.x * scale, top: p.y * scale, width: bw, height: bh, transform: `rotate(${p.fine}deg)` }}>
                  <b style={{ fontSize: clamp(minPx * 0.22 * 1.4, 12, 110) }}>{p.page}</b>
                  {minPx > 60 && (
                    <small style={{ fontSize: clamp(12 * 1.4, 10, 30) }}>
                      {fmt(U(p.w / PT_PER_MM))} × {fmt(U(p.h / PT_PER_MM))} {unit}
                    </small>
                  )}
                </div>
              )}
            </div>
          )
        })}
        {sh.marks.length > 0 && (
          <svg style={{ position: 'absolute', left: 0, top: 0, pointerEvents: 'none' }} width={sh.sheetWidthPt * scale} height={sh.sheetHeightPt * scale}>
            {sh.marks.map((m, i) => <line key={i} x1={m[0] * scale} y1={m[1] * scale} x2={m[2] * scale} y2={m[3] * scale} stroke="#000" strokeWidth={Math.max(0.5, 0.25 * scale)} />)}
          </svg>
        )}
      </div>
    )
  }

  const sheetLabel = !summary
    ? ''
    : viewAll
      ? `${summary.sheetCount} sheets`
      : a.duplex
        ? `Front + back  ·  ${cur + 1} of ${physical}`
        : `Sheet ${cur + 1} of ${physical}`

  const designMm = doc ? doc.sizesPt[0].map((v) => v / PT_PER_MM) : null
  const step = unit === 'mm' ? 1 : 0.1

  return (
    <div className="pj">
      <div className="titlebar" data-tauri-drag-region>
        <svg className="logo" viewBox="0 0 24 24"><circle cx="12" cy="12" r="11" fill="#f26b1d" /><path d="M7 15c1-5 4-8 9-8-1 5-4 8-9 8z" fill="#fff" /></svg>
        <span className="brand">PrintJi</span>
        {(Object.keys(MENUS) as string[]).map((m) => (
          <div key={m} style={{ position: 'relative' }}>
            <button className={`menu${menu === m ? ' hot' : ''}`} onClick={() => setMenu(menu === m ? null : m)} onMouseEnter={() => menu && setMenu(m)}>{m}</button>
            {menu === m && (
              <div className="drop">
                {MENUS[m].map(([label, key, sc]) => (
                  <button
                    key={label}
                    className="di"
                    disabled={!MENU_ACTIONS.has(key) || (key === 'export' && !doc) || (key === 'close' && !doc)}
                    onClick={() => {
                      setMenu(null)
                      if (key === 'open') openPdf()
                      else if (key === 'export') exportPdf()
                      else if (key === 'close') { setDoc(null); setSummary(null) }
                      else if (key === 'exit') getCurrentWindow().close()
                    }}
                  >
                    <span>{label}</span><em>{sc}</em>
                  </button>
                ))}
              </div>
            )}
          </div>
        ))}
        <div className="spacer" data-tauri-drag-region />
        <button className="help" title="How to use PrintJi" style={{ width: 22, height: 22 }}>?</button>
        <button className="menu" style={{ marginLeft: 10 }} onClick={() => flash("Marks aren't all built in UniKit yet — crop marks work from the Marks card.")}>Marks ▾</button>
        <button className="menu" title="Rules for every module — resize pages, page numbers, export names, die-cutter marks" onClick={() => flash("Global settings aren't built in UniKit yet.")}>Global settings ▾</button>
        <div className="navyseg" title="Units">
          {(['mm', 'cm', 'in', 'pt'] as Unit[]).map((u) => (
            <button key={u} className={u === unit ? 'on' : ''} onClick={() => setUnit(u)}>{u === 'in' ? 'inch' : u}</button>
          ))}
        </div>
        <button className="pill" onClick={openPdf}>Open PDF</button>
        <button className="pill primary" disabled={!doc || busy || !!summary?.error} onClick={exportPdf}>{busy ? 'Exporting…' : 'Export PDF'}</button>
        <div className="winctl">
          <button onClick={() => getCurrentWindow().minimize()}><svg viewBox="0 0 10 10"><path d="M0 5h10" stroke="currentColor" /></svg></button>
          <button onClick={() => getCurrentWindow().toggleMaximize()}><svg viewBox="0 0 10 10"><rect x="0.5" y="0.5" width="9" height="9" fill="none" stroke="currentColor" /></svg></button>
          <button className="x" onClick={() => getCurrentWindow().close()}><svg viewBox="0 0 10 10"><path d="M0 0l10 10M10 0L0 10" stroke="currentColor" /></svg></button>
        </div>
      </div>
      {menu && <div style={{ position: 'fixed', inset: 0, zIndex: 15 }} onClick={() => setMenu(null)} />}

      <div className="dock">
        {DOCK.map(([label, k, tip]) => {
          const on = (k === 'nup' && !a.cutStack) || (k === 'cut' && a.cutStack)
          return (
            <button
              key={k}
              className={`tile${on ? ' on' : ''}`}
              title={tip}
              onClick={() => {
                if (k === 'nup') set('cutStack', false)
                else if (k === 'cut') set('cutStack', true)
                else flash(`${label} isn't built in UniKit yet.`)
              }}
            >
              <DockIcon k={k} />
              <span>{label}</span>
            </button>
          )
        })}
      </div>

      <div className="main">
        <div className="left">
          <Card title="Sheet" help="The paper the pages are printed on.">
            <select
              className="combo"
              value={presetIdx}
              onChange={(e) => {
                const i = Number(e.target.value)
                setPresetIdx(i)
                if (i >= 0) setA((p) => ({ ...p, sheetWidthMm: SHEETS[i][1], sheetHeightMm: SHEETS[i][2] }))
              }}
            >
              {SHEETS.map((s, i) => <option key={s[0]} value={i}>{s[0]}</option>)}
              <option value={-1}>Custom size…</option>
            </select>
            {presetIdx === -1 && (
              <div className="grid2" style={{ marginTop: 8 }}>
                <div><div className="lbl">Width ({unit})</div><Num value={U(a.sheetWidthMm)} onChange={(v) => set('sheetWidthMm', M(v))} min={0.1} step={step} /></div>
                <div><div className="lbl">Height ({unit})</div><Num value={U(a.sheetHeightMm)} onChange={(v) => set('sheetHeightMm', M(v))} min={0.1} step={step} /></div>
              </div>
            )}
            <div style={{ marginTop: 8 }}>
              <Seg value={a.landscape ? 1 : 0} options={[[0, 'Portrait'], [1, 'Landscape']]} onChange={(v) => set('landscape', v === 1)} />
            </div>
            <Expander title="Where the pages sit">
              <div style={{ marginTop: 6 }}>
                <Seg value={a.placement} options={[[0, 'Centred'], [1, 'Top left'], [2, 'Trim to pages']]} onChange={(v) => set('placement', v)} />
              </div>
              <Check on={a.sideMargins} onChange={(v) => set('sideMargins', v)}>A different margin on each side</Check>
              {a.sideMargins && (
                <div className="grid2" style={{ marginTop: 6 }}>
                  <div><div className="lbl">Top ({unit})</div><Num value={U(a.marginTopMm)} onChange={(v) => set('marginTopMm', M(v))} step={step} /></div>
                  <div><div className="lbl">Bottom ({unit})</div><Num value={U(a.marginBottomMm)} onChange={(v) => set('marginBottomMm', M(v))} step={step} /></div>
                  <div><div className="lbl">Left ({unit})</div><Num value={U(a.marginLeftMm)} onChange={(v) => set('marginLeftMm', M(v))} step={step} /></div>
                  <div><div className="lbl">Right ({unit})</div><Num value={U(a.marginRightMm)} onChange={(v) => set('marginRightMm', M(v))} step={step} /></div>
                </div>
              )}
              <div className="lbl" style={{ marginTop: 10 }}>Turn the whole block</div>
              <Seg value={a.blockTurn} options={[[0, '0°'], [90, '90°'], [180, '180°']]} onChange={(v) => set('blockTurn', v)} />
            </Expander>
          </Card>

          <Card title="Page steps before imposing" help="Steps run top to bottom on a copy of the file.">
            <div className="hint" style={{ marginTop: 0 }}>Run top to bottom on a copy of the file. Your PDF is never changed.</div>
            <div className="hint">No steps: the file goes to the layout as it is.</div>
            <div style={{ position: 'relative', marginTop: 10 }}>
              <button className="btn wide" onClick={() => setStepMenu(!stepMenu)}>+&nbsp; Add a step</button>
              {stepMenu && (
                <>
                  <div style={{ position: 'fixed', inset: 0, zIndex: 15 }} onClick={() => setStepMenu(false)} />
                  <div className="drop" style={{ top: 38, left: 8, width: 230, zIndex: 16 }}>
                    {STEP_KINDS.map((k) => (
                      <button key={k} className="di" onClick={() => { setStepMenu(false); flash(`Step "${k}" isn't built in UniKit yet.`) }}><span>{k}</span></button>
                    ))}
                  </div>
                </>
              )}
            </div>
          </Card>

          <Card title="Layout" help="N-up: repeat the pages in a grid of rows × columns on each sheet.">
            <button className="btn primary tall wide" onClick={fill}>Fill sheet — best fit</button>
            <div className="hint">Works out how many fit and sets rows × columns for you.</div>
            <Check on={a.rotatePages} onChange={(v) => set('rotatePages', v)}>Turn pieces 90°</Check>
            <div className="grid2" style={{ marginTop: 8 }}>
              <div><div className="lbl">Rows</div><Num int value={a.rows} min={1} max={50} onChange={(v) => set('rows', v)} /></div>
              <div><div className="lbl">Columns</div><Num int value={a.columns} min={1} max={50} onChange={(v) => set('columns', v)} /></div>
            </div>
            <div className="grid2">
              <div><div className="lbl">Space across ({unit})</div><Num value={U(a.gapMm)} max={U(500)} step={step} onChange={(v) => set('gapMm', M(v))} /></div>
              <div><div className="lbl">Space down ({unit})</div><Num value={U(a.gapYMm ?? a.gapMm)} max={U(500)} step={step} onChange={(v) => set('gapYMm', M(v))} /></div>
            </div>
            <div className="lbl">Edge margin ({unit})</div>
            <Num value={U(a.marginMm)} max={U(500)} step={step} onChange={(v) => set('marginMm', M(v))} />
            <div className="lbl">Copies</div>
            <Num int value={a.copies} min={1} max={1000} onChange={(v) => set('copies', v)} />
            <Expander title="More layout">
              <div className="lbl">Gaps one by one, across (mm)</div>
              <input className="field" value={a.gapList} onChange={(e) => set('gapList', e.target.value)} />
              <div className="hint">Empty = all the same. e.g. 4 4 8 4 4</div>
              <div className="lbl">Turn pieces 180° (0 upright, 1 turned)</div>
              <input className="field" value={a.flipRule} onChange={(e) => set('flipRule', e.target.value)} />
              <div className="hint">Repeats along each row. e.g. 0 1</div>
              <div className="lbl">Page order on each sheet</div>
              <input className="field" value={a.shuffleRule} onChange={(e) => set('shuffleRule', e.target.value)} />
              <div className="hint">* turns a page, X leaves a slot blank. e.g. 4* 3* 1 2</div>
              <div className="lbl">Copies of the whole layout (across × down)</div>
              <div className="grid2">
                <Num int value={a.layoutCopiesX} min={1} max={10} onChange={(v) => set('layoutCopiesX', v)} />
                <Num int value={a.layoutCopiesY} min={1} max={10} onChange={(v) => set('layoutCopiesY', v)} />
              </div>
            </Expander>
          </Card>

          <Card title="Printing sides" help="One side = simplex · Both sides = duplex (front and back)">
            <Seg value={a.duplex ? 1 : 0} options={[[0, 'One side'], [1, 'Both sides']]} onChange={(v) => set('duplex', v === 1)} />
            <div className="hint">One side = simplex · Both sides = duplex (front and back)</div>
            {a.duplex && (
              <>
                <Check
                  on={a.tumbleBack}
                  onChange={(v) => set('tumbleBack', v)}
                  title="For presses without auto-duplex: the pile is flipped end-over-end, so the back side is arranged mirrored + upside down — and registers perfectly."
                >
                  Flip back side 180° (manual duplex)
                </Check>
                <div className="lbl">Sheet order in the PDF</div>
                <select className="combo" value={a.sheetOrder} onChange={(e) => set('sheetOrder', Number(e.target.value))}>
                  <option value={0}>Front, back, front, back</option>
                  <option value={1}>Reversed</option>
                  <option value={2}>All fronts, then all backs</option>
                  <option value={3}>All fronts, then backs reversed</option>
                </select>
              </>
            )}
          </Card>

          <Card title="Marks" help="Printer's marks drawn around the pages.">
            <MarkRow color="#7c7c82" title="Crop marks" sub="Outer · 4 mm" on={a.cropMarks} onChange={(v) => set('cropMarks', v)} />
            <MarkRow color="#e86aa8" title="Registration targets" sub="Registration · edge middles" on={false} onChange={() => flash("Registration targets aren't built in UniKit yet.")} />
            <MarkRow color="#6bc3d9" title="Colour bar" sub="CMYK · bottom" on={false} onChange={() => flash("Colour bar isn't built in UniKit yet.")} />
            <MarkRow color="#6b9cf2" title="Job slug" sub="{filename} · Sheet {sheet} of {sheets}" on={false} onChange={() => flash("Job slug isn't built in UniKit yet.")} />
            <div className="grid2" style={{ marginTop: 10 }}>
              <button className="btn" onClick={() => flash("Adding marks isn't built in UniKit yet.")}>+&nbsp; Add</button>
              <button className="btn primary" onClick={() => flash("Mark editor isn't built in UniKit yet.")}>Edit marks…</button>
            </div>
          </Card>

          <Card title="Press alignment" help="Nudge the whole sheet like a plate shift.">
            <Expander title="Nudge the whole sheet (plate shift)" defaultOpen>
              <div className="grid2">
                <div><div className="lbl">Left / right ({unit})</div><Num value={U(a.pressXMm)} min={-U(100)} max={U(100)} step={step} onChange={(v) => set('pressXMm', M(v))} /></div>
                <div><div className="lbl">Up / down ({unit})</div><Num value={U(a.pressYMm)} min={-U(100)} max={U(100)} step={step} onChange={(v) => set('pressYMm', M(v))} /></div>
                <div><div className="lbl">Fine turn (°)</div><Num value={a.pressRotDeg} min={-5} max={5} step={0.1} onChange={(v) => set('pressRotDeg', v)} /></div>
                <div>
                  <div className="lbl">Apply to</div>
                  <select className="combo" style={{ height: 34 }} value={a.pressTarget} onChange={(e) => set('pressTarget', Number(e.target.value))}>
                    <option value={0}>Both sides</option>
                    <option value={1}>Front only</option>
                    <option value={2}>Back only</option>
                  </select>
                </div>
              </div>
              <div className="hint" style={{ marginTop: 10 }}>The sheet stays put and all the ink moves, like a plate shift. On Both sides, the back mirrors left/right so front and back stay in register. Fine turn straightens a skewed machine.</div>
            </Expander>
          </Card>
        </div>

        <div className="right">
          <div className="canvas" ref={canvasRef}>
            <div className="stage">
              {!doc ? (
                <div className="empty">Open a PDF to see the sheet.</div>
              ) : summary?.error ? (
                <div className="err">{summary.error}</div>
              ) : viewAll ? (
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 20, justifyContent: 'center' }}>
                  {shown.map((i) => (
                    <div key={i}>{renderSheet(i)}<div className="cap">Sheet {i + 1}</div></div>
                  ))}
                </div>
              ) : (
                <div style={{ display: 'flex', gap: GAP14 * scale, alignItems: 'flex-start' }}>
                  {shown.map((i) => renderSheet(i))}
                </div>
              )}
            </div>
            {designMm && (
              <div className="design">
                Design: {fmt(U(designMm[0]))} × {fmt(U(designMm[1]))} {unit}
              </div>
            )}
          </div>
          <div className="status">
            <div className="txt">{statusText}</div>
            <div className="seg">
              <button className={!viewAll ? 'on' : ''} onClick={() => setViewAll(false)}>Single</button>
              <button className={viewAll ? 'on' : ''} onClick={() => setViewAll(true)}>All sheets</button>
            </div>
            <div className="seg">
              <button className={zoom == null ? 'on' : ''} onClick={() => setZoom(null)}>Fit</button>
              <button onClick={() => stepZoom(1 / 1.25)}>−</button>
              <span className="lab">{zoomLabel}</span>
              <button onClick={() => stepZoom(1.25)}>+</button>
            </div>
            <div className="seg">
              <button onClick={() => setCur(clamp(cur - 1, 0, Math.max(0, physical - 1)))}>‹</button>
              <span className="lab wide">{sheetLabel}</span>
              <button onClick={() => setCur(clamp(cur + 1, 0, Math.max(0, physical - 1)))}>›</button>
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}
