import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { getCurrentWindow } from '@tauri-apps/api/window'
import { Card, Check, Expander, Num, Seg, Switch, clamp, fmt } from '../ui'
import { MarksDialog, MarkIcon, loadDefaultMarks, markName, markSummary, type Mark } from '../marks'
import { PresetsDialog } from '../presets'
import { CustomizeDialog, keyLabel, useCommands, useKeyVersion } from '../keys'
import { AboutDialog, LicenseDialog, UpdateDialog, autoCheckOn, checkForUpdate, dueForCheck, markChecked, openReport } from '../about'
import { HelpCenter } from '../help'
import { VdpPanel, VDP_DEFAULT, vdpFindings, type VdpJob, type VdpReport } from '../VdpPanel'
import { PdfToolsView } from '../PdfToolsView'
import { PressCheckView } from '../PressCheckView'
import { DieCutView } from '../diecut/DieCutView'
import { CurvesView } from '../curves/CurvesView'
import { EditorView } from '../EditorView'
import { PlatePanel, PLATE_DEFAULT, newPlateDesign, plateJob, type PlateCatalog, type PlateDesign, type PlateState } from '../PlatePanel'
import { GlobalDialog, exportName, loadGlobal, saveGlobal, type GlobalCfg } from '../global'
import * as pdfjs from 'pdfjs-dist'
import { PDFJS_OPTIONS } from '../pdfjsOptions'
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
  vdp: boolean
  pdf: boolean
  editor: boolean
  check: boolean
  diecut: boolean
  curves: boolean
  plate: boolean
  dutch: boolean
  gangBackRotate: boolean
  sidebind: boolean
  sbDuplex: boolean
  sbEdge: string
  sbStripMm: number
  sbFill: string
  sbColor: string
  sbPinMarks: boolean
  sbPins: number
  sbPinInsetMm: number
  gang: boolean
  gangQty: number[]
  gangAuto: boolean
  booklet: boolean
  bookletUp: number
  perfectBound: boolean
  sheetsPerSignature: number
  evenSignatures: boolean
  collatingMarks: boolean
  bookletPrintAs: number
  rightToLeft: boolean
  blanksInMiddle: boolean
  creepMode: number
  creepMm: number
  creepTotalMm: number
  bookPageMode: number
  bookPageWMm: number
  bookPageHMm: number
  bookKeepRatio: boolean
  cutFlow: string
  cutRightToLeft: boolean
  cutBottomToTop: boolean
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
  marks: Mark[]
  jobName: string
  jobDate: string
  jobTime: string
  resizeMm: [number, number] | null
  dieMarks: boolean
}

const DEFAULTS: Args = {
  cutStack: false,
  vdp: false,
  pdf: false,
  editor: false,
  check: false,
  diecut: false,
  curves: false,
  plate: false,
  dutch: false,
  gangBackRotate: false,
  sidebind: false,
  sbDuplex: false,
  sbEdge: 'left',
  sbStripMm: 10,
  sbFill: 'match',
  sbColor: '',
  sbPinMarks: false,
  sbPins: 2,
  sbPinInsetMm: 5,
  gang: false,
  gangQty: [],
  gangAuto: false,
  booklet: false,
  bookletUp: 2,
  perfectBound: false,
  sheetsPerSignature: 1,
  evenSignatures: true,
  collatingMarks: true,
  bookletPrintAs: 0,
  rightToLeft: false,
  blanksInMiddle: false,
  creepMode: 0,
  creepMm: 0,
  creepTotalMm: 0,
  bookPageMode: 0,
  bookPageWMm: 0,
  bookPageHMm: 0,
  bookKeepRatio: true,
  cutFlow: 'DRW',
  cutRightToLeft: false,
  cutBottomToTop: false,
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
  marks: loadDefaultMarks(),
  jobName: '',
  jobDate: new Date().toLocaleDateString('en-CA'),
  jobTime: new Date().toTimeString().slice(0, 5),
  resizeMm: null,
  dieMarks: false,
}

interface Summary {
  sheetCount: number
  perSheet: number
  percentUsed: number | null
  sheetWidthPt: number
  sheetHeightPt: number
  error: string | null
  booklet: { padded: number; blanks: number; physical: number; signatures: number; sigSheets: number; perSheet: number; folds: string; plates: number } | null
  bookletWarning: string | null
  bookFitMm: [number, number] | null
  bookFitTurnedMm: [number, number] | null
  dutchCapacity: number | null
  gang: { placed: number; wanted: number; counts: [number, number][]; runLength: number; percentUsed: number } | null
}
interface Step {
  kind: string
  on: boolean
  pages: string
  invert: boolean
  cutFrom: number
  bleedFrom: number
  bleedMm: number
  scaleBy: number
  percent: number
  widthMm: number
  heightMm: number
  which: number
  degrees: number
  pattern: string
  commonPage: number
  asFront: boolean
  groupSize: number
  groupOrder: string
  rows: number
  columns: number
}
const STEP_BASE: Step = { kind: 'keep', on: true, pages: '1-end', invert: false, cutFrom: 0, bleedFrom: 0, bleedMm: 2, scaleBy: 0, percent: 100, widthMm: 90, heightMm: 54, which: 2, degrees: 90, pattern: '2 1', commonPage: 0, asFront: false, groupSize: 2, groupOrder: '2 1', rows: 2, columns: 2 }
const STEP_IDS: Record<string, string> = { 'Pages to use': 'keep', 'Cut size and bleed': 'size', Scale: 'scale', 'Same size for every page': 'same', 'Turn pages': 'turn', 'Copies by pattern': 'clone', 'Common back or front': 'cback', 'Reorder in groups': 'groups', 'Cut sheets back into pages': 'slice' }
const N2 = (v: number) => String(Math.round(v * 100) / 100)
function stepSummary(s: Step): string {
  switch (s.kind) {
    case 'keep': return (s.invert ? 'Leave out ' : 'Use ') + (s.pages.trim() || '—')
    case 'size': return `${s.cutFrom === 0 ? 'Trim box' : 'Whole page'} · ${s.bleedFrom === 2 ? 'no bleed' : `${N2(s.bleedMm)} mm bleed`}`
    case 'scale': return s.scaleBy === 0 ? `${N2(s.percent)} %` : `Fit in ${N2(s.widthMm)} × ${N2(s.heightMm)} mm`
    case 'same': return `${N2(s.widthMm)} × ${N2(s.heightMm)} mm, centred`
    case 'turn': return `${['All pages', 'Landscape pages', 'Portrait pages', 'Odd pages', 'Even pages'][s.which]} by ${s.degrees}°`
    case 'clone': return `Copies ${s.pattern.trim() || '—'}`
    case 'cback': return `${s.commonPage === 1 ? 'First page' : 'Last page'} as the ${s.asFront ? 'front' : 'back'} of every page`
    case 'groups': return `Groups of ${Math.max(1, s.groupSize)}, order ${s.groupOrder.trim() || '—'}`
    default: return `${Math.max(1, s.rows)} × ${Math.max(1, s.columns)} pieces from every page`
  }
}
const STEP_TITLE: Record<string, string> = Object.fromEntries(Object.entries(STEP_IDS).map(([t, k]) => [k, t]))

interface Placed { page: number; x: number; y: number; w: number; h: number; rot: number; fine: number }
type Cmyk = [number, number, number, number]
type MarkOp =
  | { t: 'line'; x1: number; y1: number; x2: number; y2: number; w: number; dashed: boolean; col: Cmyk }
  | { t: 'circle'; cx: number; cy: number; r: number; w: number; fill: boolean; col: Cmyk }
  | { t: 'poly'; pts: [number, number][]; col: Cmyk }
  | { t: 'patch'; x: number; y: number; w: number; h: number; cmyk: Cmyk }
  | { t: 'text'; ax: number; ay: number; turn: number; dx: number; base: number; size: number; bold: boolean; text: string; col: Cmyk }
  | { t: 'rects'; ax: number; ay: number; turn: number; rects: [number, number, number, number][]; col: Cmyk }
  | { t: 'image'; ax: number; ay: number; turn: number; dx: number; dy: number; w: number; h: number; file: string }
interface SheetData { sheetWidthPt: number; sheetHeightPt: number; pages: Placed[]; marks: MarkOp[]; shift: [number, number, number] }
const cmykCss = ([c, m, y, k]: number[]) => `rgb(${Math.round(255 * (1 - c) * (1 - k))},${Math.round(255 * (1 - m) * (1 - k))},${Math.round(255 * (1 - y) * (1 - k))})`
// registration ink (all four at 100 %) shows as black on screen
const ink = (c: Cmyk) => (c[0] === 1 && c[1] === 1 && c[2] === 1 && c[3] === 1 ? '#000' : cmykCss(c))
/** pictures of "pic" marks for the preview: image files as they are, a PDF's first page rendered once */
const picUrls = new Map<string, Promise<string>>()
function picUrl(file: string): Promise<string> {
  let p = picUrls.get(file)
  if (!p) {
    p = invoke<ArrayBuffer>('read_pdf_bytes', { path: file }).then(async (b) => {
      if (!/\.pdf$/i.test(file)) return URL.createObjectURL(new Blob([b]))
      const doc = await pdfjs.getDocument({ data: new Uint8Array(b), ...PDFJS_OPTIONS }).promise
      const page = await doc.getPage(1)
      const vp = page.getViewport({ scale: 400 / Math.max(page.view[2], page.view[3]) })
      const cv = document.createElement('canvas')
      cv.width = Math.ceil(vp.width)
      cv.height = Math.ceil(vp.height)
      await page.render({ canvas: cv, canvasContext: cv.getContext('2d')!, viewport: vp }).promise
      return cv.toDataURL('image/png')
    })
    picUrls.set(file, p)
    p.catch(() => picUrls.delete(file))
  }
  return p
}
function PicMark({ m, k }: { m: Extract<MarkOp, { t: 'image' }>; k: number }) {
  const [url, setUrl] = useState('')
  useEffect(() => { let live = true; picUrl(m.file).then((u) => { if (live) setUrl(u) }).catch(() => {}); return () => { live = false } }, [m.file])
  return (
    <g transform={`translate(${m.ax * k} ${m.ay * k}) rotate(${m.turn * 90})`}>
      {url
        ? <image href={url} x={m.dx * k} y={m.dy * k} width={m.w * k} height={m.h * k} preserveAspectRatio="none" />
        : <rect x={m.dx * k} y={m.dy * k} width={m.w * k} height={m.h * k} fill="#f2f2f4" stroke="#999" strokeDasharray="3 2" />}
    </g>
  )
}
function MarkShape({ m, k }: { m: MarkOp; k: number }) {
  switch (m.t) {
    case 'rects': return (
      <g transform={`translate(${m.ax * k} ${m.ay * k}) rotate(${m.turn * 90})`} fill={ink(m.col)}>
        {m.rects.map(([x, y, w, h], i) => <rect key={i} x={x * k} y={y * k} width={w * k + 0.15} height={h * k + 0.15} />)}
      </g>
    )
    case 'image': return <PicMark m={m} k={k} />
    case 'line': return <line x1={m.x1 * k} y1={m.y1 * k} x2={m.x2 * k} y2={m.y2 * k} stroke={ink(m.col)} strokeWidth={Math.max(0.6, m.w * k)} strokeDasharray={m.dashed ? `${3 * k} ${2 * k}` : undefined} />
    case 'circle': return <circle cx={m.cx * k} cy={m.cy * k} r={m.r * k} fill={m.fill ? ink(m.col) : 'none'} stroke={ink(m.col)} strokeWidth={Math.max(0.6, m.w * k)} />
    case 'poly': return <polygon points={m.pts.map((p) => `${p[0] * k},${p[1] * k}`).join(' ')} fill={ink(m.col)} />
    case 'patch': return <rect x={m.x * k} y={m.y * k} width={m.w * k} height={m.h * k} fill={cmykCss(m.cmyk)} stroke="#000" strokeWidth={0.5} />
    case 'text':
      return (
        <text transform={`translate(${m.ax * k} ${m.ay * k}) rotate(${m.turn * 90})`} x={m.dx * k} y={m.base * k} fontSize={m.size * k} fontWeight={m.bold ? 700 : 400} fontFamily="Arial, Helvetica, sans-serif" fill={ink(m.col)}>{m.text}</text>
      )
  }
}

/* ───────── menus ───────── */

const MENUS: Record<string, [string, string, string][]> = {
  File: [['Open PDF…', 'open', 'Ctrl+O'], ['Close file', 'close', 'Ctrl+W'], ['Export PDF…', 'export', 'Ctrl+E'], ['Batch…', 'batch', ''], ['Hot folders…', 'hot', ''], ['Exit', 'exit', '']],
  Edit: [['Customize…', 'customize', ''], ['Preferences…', 'prefs', '']],
  Presets: [['Presets…', 'presets', ''], ['Save current settings…', 'presets', '']],
  About: [['About Vprint', 'about', ''], ['Check for Updates', 'upd', ''], ['License Information', 'lic', '']],
  Help: [['How to use Vprint', 'how', 'F1'], ['Step-by-step guide for this tool', 'guides', 'Shift+F1'], ['Keyboard shortcuts', 'keys', 'Ctrl+/'], ['Report a problem…', 'report', '']],
}
const MENU_ACTIONS = new Set(['open', 'close', 'export', 'exit', 'presets', 'customize', 'about', 'upd', 'lic', 'how', 'guides', 'keys', 'report'])
const CMD_OF: Record<string, string> = { open: 'file.open', close: 'file.close', export: 'file.export', presets: 'file.presets', customize: 'file.customize', exit: 'file.exit', how: 'help.how', guides: 'help.guide', keys: 'help.keys', about: 'help.about', upd: 'help.updates' }
const FLAG: Record<string, keyof Args> = { cut: 'cutStack', book: 'booklet', gang: 'gang', side: 'sidebind', dutch: 'dutch', vdp: 'vdp', plate: 'plate', pdf: 'pdf', edit: 'editor', check: 'check', die: 'diecut', curves: 'curves' }
const MODES = Object.values(FLAG)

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
  ['Die Cut', 'die', 'Die Cut Studio — parametric boxes, tags and cards; 1:1 PDF, SVG, DXF'],
  ['Curves', 'curves', 'Curves — fonts to curves; Corel-safe CDR, PDF, EPS, PNG'],
  ['Estimate', 'est', 'Estimate — job pricing'],
  ['PDF Tools', 'pdf', 'PDF Tools — merge, backs, repeats, splits'],
  ['Editor', 'edit', 'PDF Editor — text, whiteout, boxes, images, watermark'],
]

function DockIcon({ k }: { k: string }) {
  const p = { fill: 'none', stroke: 'currentColor', strokeWidth: 1.5, strokeLinecap: 'round' as const, strokeLinejoin: 'round' as const }
  switch (k) {
    case 'nup':
      return <svg viewBox="0 0 20 20" {...p}><rect x="2.5" y="2.5" width="6" height="6" /><rect x="11.5" y="2.5" width="6" height="6" /><rect x="2.5" y="11.5" width="6" height="6" /><rect x="11.5" y="11.5" width="6" height="6" /></svg>
    case 'cut':
      return <svg viewBox="0 0 20 20" {...p}><rect x="3" y="3" width="14" height="4" /><rect x="3" y="9" width="14" height="4" /><path d="M2 16h16" strokeDasharray="2 2" /></svg>
    case 'curves':
      return <svg viewBox="0 0 20 20" {...p}><path d="M4 16V7.5C4 5.5 5.4 4.5 7.2 4.5H8" /><path d="M4 10h4" /><path d="M11.5 16c0-5 1.7-9.5 4.5-11.5" /><circle cx="11.5" cy="16" r="1.1" /><circle cx="16" cy="4.5" r="1.1" /></svg>
    case 'book':
      return <svg viewBox="0 0 20 20" {...p}><path d="M10 5C7 3 4 3 2.5 4v12c1.5-1 4.5-1 7.5 1 3-2 6-2 7.5-1V4C16 3 13 3 10 5z M10 5v12" /></svg>
    default:
      return <svg viewBox="0 0 20 20" {...p}><rect x="3" y="3" width="14" height="14" rx="2" /><path d="M7 8h6M7 12h4" /></svg>
  }
}

function StepRow(props: {
  step: Step
  index: number
  last: boolean
  unit: Unit
  onChange: (s: Step) => void
  onMove: (d: number) => void
  onRemove: () => void
}) {
  const { step: st, unit, onChange } = props
  const [openRow, setOpen] = useState(true)
  const set = <K extends keyof Step>(k: K, v: Step[K]) => onChange({ ...st, [k]: v })
  const mm = (v: number) => fromMm(v, unit)
  const stp = unit === 'mm' ? 1 : 0.1
  return (
    <div className="steprow">
      <div className="steph" onClick={() => setOpen(!openRow)}>
        <span className="stepn">{props.index + 1}</span>
        <div style={{ flex: 1, minWidth: 0 }}>
          <div className="mt">{STEP_TITLE[st.kind]}</div>
          <div className="ms">{stepSummary(st)}</div>
        </div>
        <button className="ib" title="Move up" disabled={props.index === 0} onClick={(e) => { e.stopPropagation(); props.onMove(-1) }}>↑</button>
        <button className="ib" title="Move down" disabled={props.last} onClick={(e) => { e.stopPropagation(); props.onMove(1) }}>↓</button>
        <button className="ib" title="Remove" onClick={(e) => { e.stopPropagation(); props.onRemove() }}>✕</button>
        <button className={`switch${st.on ? ' on' : ''}`} onClick={(e) => { e.stopPropagation(); set('on', !st.on) }}><i /></button>
      </div>
      {openRow && (
        <div className="stepb">
          {st.kind === 'keep' && (
            <>
              <div className="lbl">Pages</div>
              <input className="field" value={st.pages} onChange={(e) => set('pages', e.target.value)} />
              <div className="hint">e.g. 1-end, 2-5, 7, end-1</div>
              <Check on={st.invert} onChange={(v) => set('invert', v)}>Leave these pages out instead</Check>
            </>
          )}
          {st.kind === 'size' && (
            <>
              <div className="lbl">Cut at</div>
              <Seg value={st.cutFrom} options={[[0, 'Trim box'], [1, 'Whole page']]} onChange={(v) => set('cutFrom', v)} />
              <div className="lbl">Bleed</div>
              <Seg value={st.bleedFrom} options={[[0, 'Keep'], [2, 'None']]} onChange={(v) => set('bleedFrom', v)} />
              {st.bleedFrom !== 2 && (
                <>
                  <div className="lbl">Bleed ({unit})</div>
                  <Num value={mm(st.bleedMm)} max={mm(50)} step={stp} onChange={(v) => set('bleedMm', toMm(v, unit))} />
                </>
              )}
            </>
          )}
          {st.kind === 'scale' && (
            <>
              <Seg value={st.scaleBy} options={[[0, 'By percent'], [1, 'Fit in a size']]} onChange={(v) => set('scaleBy', v)} />
              {st.scaleBy === 0 ? (
                <>
                  <div className="lbl">Percent</div>
                  <Num value={st.percent} min={1} max={1000} step={5} onChange={(v) => set('percent', v)} />
                </>
              ) : (
                <div className="grid2">
                  <div><div className="lbl">Width ({unit})</div><Num value={mm(st.widthMm)} min={0.1} step={stp} onChange={(v) => set('widthMm', toMm(v, unit))} /></div>
                  <div><div className="lbl">Height ({unit})</div><Num value={mm(st.heightMm)} min={0.1} step={stp} onChange={(v) => set('heightMm', toMm(v, unit))} /></div>
                </div>
              )}
            </>
          )}
          {st.kind === 'same' && (
            <div className="grid2">
              <div><div className="lbl">Width ({unit})</div><Num value={mm(st.widthMm)} min={0.1} step={stp} onChange={(v) => set('widthMm', toMm(v, unit))} /></div>
              <div><div className="lbl">Height ({unit})</div><Num value={mm(st.heightMm)} min={0.1} step={stp} onChange={(v) => set('heightMm', toMm(v, unit))} /></div>
            </div>
          )}
          {st.kind === 'turn' && (
            <>
              <div className="lbl">Which pages</div>
              <select className="combo" value={st.which} onChange={(e) => set('which', Number(e.target.value))}>
                <option value={0}>All pages</option>
                <option value={1}>Landscape pages</option>
                <option value={2}>Portrait pages</option>
                <option value={3}>Odd pages</option>
                <option value={4}>Even pages</option>
              </select>
              <div className="lbl">Turn by</div>
              <Seg value={st.degrees} options={[[90, '90°'], [180, '180°'], [270, '270°']]} onChange={(v) => set('degrees', v)} />
            </>
          )}
          {st.kind === 'clone' && (
            <>
              <div className="lbl">Copies of each page, in turn</div>
              <input className="field" value={st.pattern} onChange={(e) => set('pattern', e.target.value)} />
              <div className="hint">2 1 = page 1 twice, page 2 once, page 3 twice…</div>
            </>
          )}
          {st.kind === 'cback' && (
            <>
              <div className="lbl">Common page</div>
              <Seg value={st.commonPage} options={[[0, 'Last page'], [1, 'First page']]} onChange={(v) => set('commonPage', v)} />
              <div className="lbl">Use it as the</div>
              <Seg value={st.asFront ? 1 : 0} options={[[0, 'Back'], [1, 'Front']]} onChange={(v) => set('asFront', v === 1)} />
            </>
          )}
          {st.kind === 'groups' && (
            <>
              <div className="lbl">Group size</div>
              <Num int value={st.groupSize} min={1} max={256} onChange={(v) => set('groupSize', v)} />
              <div className="lbl">New order inside each group</div>
              <input className="field" value={st.groupOrder} onChange={(e) => set('groupOrder', e.target.value)} />
              <div className="hint">2 1 swaps each pair</div>
            </>
          )}
          {st.kind === 'slice' && (
            <div className="grid2">
              <div><div className="lbl">Rows</div><Num int value={st.rows} min={1} max={50} onChange={(v) => set('rows', v)} /></div>
              <div><div className="lbl">Columns</div><Num int value={st.columns} min={1} max={50} onChange={(v) => set('columns', v)} /></div>
            </div>
          )}
        </div>
      )}
    </div>
  )
}

/* ───────── main ───────── */

interface Doc { path: string; name: string; sizesPt: [number, number][] }

export default function NUpTool() {
  const [unit, setUnit] = useState<Unit>('mm')
  const [a, setA] = useState<Args>(DEFAULTS)
  const [presetIdx, setPresetIdx] = useState(3)
  const [src, setSrc] = useState<Doc | null>(null)
  const [doc, setDoc] = useState<Doc | null>(null)
  const [steps, setSteps] = useState<Step[]>([])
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
  const [dialog, setDialog] = useState<null | 'presets' | 'global' | 'customize' | 'about' | 'updates' | 'license' | { help: string } | { marks: number; add?: boolean }>(null)
  const [g, setG] = useState<GlobalCfg>(loadGlobal())
  const [findings, setFindings] = useState<string[] | null>(null)
  const [dragOver, setDragOver] = useState(false)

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
    if (!a.dutch && pageCount >= 1 && pageCount <= 2) setA((p) => ({ ...p, copies: clamp(p.rows * p.columns, 1, 1000) }))
  }, [pageCount, a.rows, a.columns, a.dutch])

  // Side Bind turns the pages into a bound book first, then shows it 1-up
  const ea: Args = a.sidebind || a.vdp || a.plate
    ? { ...a, rows: 1, columns: 1, placement: 2, marginMm: 0, gapMm: 0, gapYMm: 0, marks: [], duplex: false, cutStack: false, booklet: false, gang: false, rotatePages: false, copies: 1, layoutCopiesX: 1, layoutCopiesY: 1, shuffleRule: '', gapList: '', flipRule: '', dieMarks: false, pressXMm: 0, pressYMm: 0, pressRotDeg: 0, resizeMm: null }
    : a
  const argsKey = JSON.stringify(ea)
  useEffect(() => {
    if (!doc) return setSummary(null)
    let dead = false
    invoke<Summary>('nup_summary', { sizesPt: doc.sizesPt, args: ea }).then((s) => {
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
    Promise.all(shown.map((i) => invoke<SheetData>('nup_sheet', { sizesPt: doc.sizesPt, args: ea, sheetIndex: i }).then((d) => [i, d] as const)))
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

  const [designs, setDesigns] = useState<{ path: string; name: string }[]>([])
  const mergeDesigns = async (list: { path: string; name: string }[]) => {
    if (list.length === 0) { setDesigns([]); setSrc(null); return }
    try {
      const r = await invoke<{ path: string; pageCount: number; sizesPt: [number, number][] }>('gang_merge', { paths: list.map((d) => d.path) })
      setDesigns(list)
      setA((p) => ({ ...p, gangQty: list.map((_, i) => p.gangQty[i] ?? 1), jobName: 'Gang up', jobDate: new Date().toLocaleDateString('en-CA'), jobTime: new Date().toTimeString().slice(0, 5) }))
      setCur(0)
      setSrc({ path: r.path, name: 'Gang up', sizesPt: r.sizesPt })
    } catch (e) {
      flash(String(e))
    }
  }
  const addDesigns = async () => {
    const picked = await open({ multiple: true, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    const paths = Array.isArray(picked) ? picked : typeof picked === 'string' ? [picked] : []
    if (paths.length === 0) return
    await mergeDesigns([...designs, ...paths.map((p) => ({ path: p, name: p.split(/[\\/]/).pop() ?? p }))])
  }
  const removeDesign = async (i: number) => {
    setA((p) => ({ ...p, gangQty: p.gangQty.filter((_, k) => k !== i) }))
    await mergeDesigns(designs.filter((_, k) => k !== i))
  }

  const [vdpJob, setVdpJob] = useState<VdpJob>(VDP_DEFAULT)
  const [vdpRec, setVdpRec] = useState(1)
  const [vdpTotal, setVdpTotal] = useState(0)
  const [vdpCols, setVdpCols] = useState<string[]>([])
  const [vdpRows, setVdpRows] = useState(0)
  const [vdpSheets, setVdpSheets] = useState<string[]>([])
  const [vdpFonts, setVdpFonts] = useState<string[]>([])
  const [vdpPhotos, setVdpPhotos] = useState(0)
  const [vdpSide, setVdpSide] = useState<'front' | 'back'>('front')
  const [vdpSel, setVdpSel] = useState<number | null>(null)
  const vdpKey = JSON.stringify(vdpJob)
  useEffect(() => {
    if (!a.vdp) { if (src?.name === 'VDP') setSrc(null); return }
    let dead = false
    const t = setTimeout(async () => {
      try {
        const total = await invoke<number>('vdp_count', { job: vdpJob })
        if (dead) return
        setVdpTotal(total)
        const r = await invoke<{ path: string; pageCount: number; sizesPt: [number, number][] }>('vdp_preview', { job: vdpJob, index: Math.min(Math.max(1, vdpRec), Math.max(1, total)) - 1 })
        if (dead) return
        setSrc({ path: r.path, name: 'VDP', sizesPt: r.sizesPt })
      } catch (e) {
        if (!dead) flash(String(e))
      }
    }, 250)
    return () => { dead = true; clearTimeout(t) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [a.vdp, vdpKey, vdpRec])

  /* ───────── Plate ───────── */
  const [plateSt, setPlateSt] = useState<PlateState>(PLATE_DEFAULT)
  const [plateCat, setPlateCat] = useState<PlateCatalog | null>(null)
  const [plateRes, setPlateRes] = useState<{ placed: Record<string, number>; overflow: Record<string, number>; runLength: number; waste: number; pieces: number } | null>(null)
  useEffect(() => { invoke<PlateCatalog>('plate_catalog').then(setPlateCat).catch(() => {}) }, [])
  const plateKey = JSON.stringify(plateJob(plateSt, plateCat))
  useEffect(() => {
    if (!a.plate) { if (src?.name === 'Plate') setSrc(null); return }
    if (plateSt.designs.length === 0 || !plateCat) { if (src?.name === 'Plate') setSrc(null); setPlateRes(null); return }
    let dead = false
    const t = setTimeout(async () => {
      try {
        const r = await invoke<{ path: string; sizesPt: [number, number][]; waste: number; pieces: number; result: { placed: Record<string, number>; overflow: Record<string, number>; runLength: number } }>('plate_preview', { job: plateJob(plateSt, plateCat) })
        if (dead) return
        setPlateRes({ ...r.result, waste: r.waste, pieces: r.pieces })
        setCur(0)
        setSrc({ path: r.path, name: 'Plate', sizesPt: r.sizesPt })
      } catch (e) {
        if (!dead) flash(String(e))
      }
    }, 250)
    return () => { dead = true; clearTimeout(t) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [a.plate, plateKey])
  const plateAdd = async () => {
    const picked = await open({ multiple: true, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    const paths = Array.isArray(picked) ? picked : typeof picked === 'string' ? [picked] : []
    const added: PlateDesign[] = []
    for (const p of paths) {
      try {
        const info = await invoke<{ sizesPt: [number, number][] }>('inspect_pdf', { path: p })
        added.push(newPlateDesign(p, p.split(/[\\/]/).pop() ?? p, info.sizesPt[0][0] / PT_PER_MM, info.sizesPt[0][1] / PT_PER_MM))
      } catch (e) {
        flash(String(e))
      }
    }
    if (added.length) setPlateSt((s) => ({ ...s, designs: [...s.designs, ...added] }))
  }
  const plateBack = async (i: number) => {
    const p = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (typeof p === 'string') setPlateSt((s) => ({ ...s, designs: s.designs.map((d, k) => (k === i ? { ...d, back: p } : d)) }))
  }
  const plateReadout = (() => {
    if (!plateRes) return ''
    const per = plateSt.designs.map((d, i) => `${d.name.replace(/\.pdf$/i, '')} ×${plateRes.placed[i] ?? 0}`).join('   ')
    const how = ['single-sided', '2 plates (front + back)', '1 plate · work & turn', '1 plate · work & tumble'][plateSt.scheme]
    const over = Object.values(plateRes.overflow).reduce((x, y) => x + y, 0)
    return `On the plate:  ${per}\n${how}  ·  waste ${Math.round(plateRes.waste * 100)} %` + (plateSt.auto ? `\nPress run:  ${plateRes.runLength} sheets` : '') + (over > 0 ? `\n${over} piece(s) did not fit — a bigger sheet, fewer copies, or let them turn.` : '')
  })()
  useEffect(() => {
    if (a.vdp && vdpFonts.length === 0) invoke<string[]>('vdp_fonts').then(setVdpFonts).catch(() => {})
  }, [a.vdp, vdpFonts.length])
  const vdpLoadData = async (path: string, sheet: string) => {
    const r = await invoke<{ columns: string[]; rows: number; sheets: string[] }>('vdp_columns', { path, sheet })
    setVdpCols(r.columns)
    setVdpRows(r.rows)
    setVdpSheets(r.sheets)
    return r
  }
  const vdpPickCsv = async () => {
    const p = await open({ multiple: false, filters: [{ name: 'Excel / CSV', extensions: ['xlsx', 'xls', 'xlsm', 'ods', 'csv', 'txt', 'tsv'] }] })
    if (typeof p !== 'string') return
    try {
      const r = await vdpLoadData(p, '')
      setVdpJob((j) => ({ ...j, data: { ...j.data, kind: 'csv', path: p, sheet: r.sheets[0] ?? '' } }))
    } catch (e) {
      flash(String(e))
    }
  }
  const vdpSetSheet = async (sheet: string) => {
    try {
      await vdpLoadData(vdpJob.data.path, sheet)
      setVdpJob((j) => ({ ...j, data: { ...j.data, sheet } }))
    } catch (e) {
      flash(String(e))
    }
  }
  const vdpPickPhotos = async () => {
    const p = await open({ directory: true, multiple: false })
    if (typeof p !== 'string') return
    setVdpPhotos(await invoke<number>('vdp_photos', { dir: p }))
    setVdpJob((j) => ({ ...j, imageDir: p }))
  }
  const vdpFontFile = async () => {
    const p = await open({ multiple: false, filters: [{ name: 'Font', extensions: ['ttf', 'ttc', 'otf'] }] })
    return typeof p === 'string' ? p : null
  }
  const vdpPickTemplate = async () => {
    const p = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (typeof p !== 'string') return
    try {
      const info = await invoke<{ pageCount: number; sizesPt: [number, number][] }>('inspect_pdf', { path: p })
      setVdpJob((j) => ({ ...j, template: p, pageWMm: info.sizesPt[0][0] / PT_PER_MM, pageHMm: info.sizesPt[0][1] / PT_PER_MM }))
    } catch (e) {
      flash(String(e))
    }
  }
  const vdpCheck = async () => {
    try {
      const r = await invoke<{ records: number; report: VdpReport }>('vdp_check', { job: vdpJob })
      const found = vdpFindings(r.report)
      if (found.length === 0) flash(`All ${r.records} record(s) are fine.`)
      else setFindings(found)
    } catch (e) {
      flash(String(e))
    }
  }
  const vdpSaveJob = async () => {
    const p = await save({ defaultPath: 'job.svdp', filters: [{ name: 'VDP job', extensions: ['svdp'] }] })
    if (!p) return
    try {
      const d = vdpJob.data
      const nextStart = d.start + d.step * (d.end != null ? Math.floor((d.end - d.start) / (d.step || 1)) + 1 : d.count)
      await invoke('vdp_save_job', { path: p, json: JSON.stringify({ app: 'Vprint', version: 2, nextStart, job: vdpJob }, null, 1) })
      flash(`Saved the job → ${p}`)
    } catch (e) {
      flash(String(e))
    }
  }
  const vdpOpenJob = async () => {
    const p = await open({ multiple: false, filters: [{ name: 'VDP job', extensions: ['svdp'] }] })
    if (typeof p !== 'string') return
    try {
      const f = JSON.parse(await invoke<string>('vdp_open_job', { path: p })) as { job?: Partial<VdpJob> }
      if (!f.job) throw new Error('This is not a Vprint VDP job file.')
      const job: VdpJob = { ...VDP_DEFAULT, ...f.job, data: { ...VDP_DEFAULT.data, ...f.job.data }, sheet: { ...VDP_DEFAULT.sheet, ...f.job.sheet } }
      const miss: string[] = []
      if (job.data.kind === 'csv' && job.data.path) {
        try { await vdpLoadData(job.data.path, job.data.sheet) } catch { miss.push('the data file') }
      }
      if (job.imageDir) setVdpPhotos(await invoke<number>('vdp_photos', { dir: job.imageDir }).catch(() => 0))
      setVdpJob(job)
      setVdpSel(null)
      setVdpRec(1)
      flash(miss.length ? `Job opened — but ${miss.join(' and ')} could not be found. Choose it again.` : `Job opened ← ${p}`)
    } catch (e) {
      flash(String(e))
    }
  }

  /* VDP: drag / resize / nudge the fields on the design */
  const vdpDrag = useRef<{ mode: 'move' | 'size'; side: 'front' | 'back'; i: number; sx: number; sy: number; f0: { x: number; y: number; w: number; h: number } } | null>(null)
  const r1 = (v: number) => Math.round(v * 10) / 10
  const vdpPatch = (side: 'front' | 'back', i: number, p: Record<string, number | boolean>) =>
    setVdpJob((j) => ({ ...j, [side]: j[side].map((f, k) => (k === i ? { ...f, ...p } : f)) }))
  const vdpDown = (e: React.PointerEvent, side: 'front' | 'back', i: number, mode: 'move' | 'size') => {
    e.stopPropagation()
    e.preventDefault()
    setVdpSide(side)
    setVdpSel(i)
    const f = vdpJob[side][i]
    if (f.locked) return
    vdpDrag.current = { mode, side, i, sx: e.clientX, sy: e.clientY, f0: { x: f.x, y: f.y, w: f.w, h: f.h } }
    ;(e.currentTarget as HTMLElement).setPointerCapture(e.pointerId)
  }
  const vdpMove = (e: React.PointerEvent) => {
    const d = vdpDrag.current
    if (!d) return
    const k = scale * PT_PER_MM
    const dx = (e.clientX - d.sx) / k
    const dy = (e.clientY - d.sy) / k
    if (d.mode === 'size') return vdpPatch(d.side, d.i, { w: r1(Math.max(2, d.f0.w + dx)), h: r1(Math.max(2, d.f0.h + dy)), manualSize: true })
    let x = d.f0.x + dx
    let y = d.f0.y + dy
    if (!e.ctrlKey) {
      // snap to the page centre / edges and to the other fields (6 px reach)
      const thr = 6 / k
      const others = vdpJob[d.side].filter((_, n) => n !== d.i)
      const tx = [0, vdpJob.pageWMm / 2, vdpJob.pageWMm, ...others.flatMap((o) => [o.x, o.x + o.w / 2, o.x + o.w])]
      const ty = [0, vdpJob.pageHMm / 2, vdpJob.pageHMm, ...others.flatMap((o) => [o.y, o.y + o.h / 2, o.y + o.h])]
      const pull = (lo: number, size: number, targets: number[]) => {
        let best: number | null = null
        for (const l of [lo, lo + size / 2, lo + size]) for (const t of targets) if (Math.abs(t - l) <= thr && (best == null || Math.abs(t - l) < Math.abs(best))) best = t - l
        return best ?? 0
      }
      x += pull(x, d.f0.w, tx)
      y += pull(y, d.f0.h, ty)
    }
    vdpPatch(d.side, d.i, { x: r1(x), y: r1(y) })
  }
  const vdpUp = () => { vdpDrag.current = null }
  useEffect(() => {
    if (!a.vdp || vdpSel == null) return
    const onKey = (e: KeyboardEvent) => {
      const t = e.target as HTMLElement | null
      if (t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA' || t.tagName === 'SELECT')) return
      const s = e.ctrlKey ? 0.1 : e.shiftKey ? 10 : 1
      const v: Record<string, [number, number]> = { ArrowLeft: [-s, 0], ArrowRight: [s, 0], ArrowUp: [0, -s], ArrowDown: [0, s] }
      const m = v[e.key]
      if (!m) return
      e.preventDefault()
      setVdpJob((j) => ({ ...j, [vdpSide]: j[vdpSide].map((f, k) => (k === vdpSel && !f.locked ? { ...f, x: r1(f.x + m[0]), y: r1(f.y + m[1]) } : f)) }))
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [a.vdp, vdpSel, vdpSide])

  const flash = (text: string) => {
    setNote({ text, at: Date.now() })
    setTimeout(() => setTick((t) => t + 1), 8100)
  }

  const sbOn = a.sidebind
  const sbSettings = { duplex: a.sbDuplex, edge: a.sbEdge, stripMm: a.sbStripMm, fill: a.sbFill, color: a.sbColor, pinMarks: a.sbPinMarks, pins: a.sbPins, pinInsetMm: a.sbPinInsetMm }
  const sbKey = sbOn ? JSON.stringify(sbSettings) : ''
  const stepsKey = JSON.stringify(steps)
  useEffect(() => {
    if (!src) return setDoc(null)
    let dead = false
    ;(async () => {
      try {
        let eff: Doc = src
        if (steps.some((x) => x.on)) {
          const r = await invoke<{ path: string; pageCount: number; sizesPt: [number, number][] }>('apply_steps', { path: src.path, steps })
          eff = { path: r.path, name: src.name, sizesPt: r.sizesPt }
        }
        if (sbOn) {
          const r = await invoke<{ path: string; pageCount: number; sizesPt: [number, number][] }>('sidebind_make', { path: eff.path, settings: sbSettings })
          eff = { path: r.path, name: eff.name, sizesPt: r.sizesPt }
        }
        const bytes = await invoke<ArrayBuffer>('read_pdf_bytes', { path: eff.path })
        if (dead) return
        void pdfRef.current?.cleanup()
        pdfRef.current = await pdfjs.getDocument({ data: new Uint8Array(bytes), ...PDFJS_OPTIONS }).promise
        pending.current.clear()
        setThumbs({})
        setDoc(eff)
      } catch (e) {
        if (!dead) flash(String(e))
      }
    })()
    return () => { dead = true }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [src, stepsKey, sbKey])

  const loadPath = useCallback(async (picked: string) => {
    try {
      const info = await invoke<{ pageCount: number; sizesPt: [number, number][] }>('inspect_pdf', { path: picked })
      const name = picked.split(/[\\/]/).pop() ?? picked
      setCur(0)
      setA((p) => ({ ...p, jobName: name.replace(/\.pdf$/i, ''), jobDate: new Date().toLocaleDateString('en-CA'), jobTime: new Date().toTimeString().slice(0, 5) }))
      setSrc({ path: picked, name, sizesPt: info.sizesPt })
    } catch (e) {
      flash(String(e))
    }
  }, [])

  const openPdf = useCallback(async () => {
    if (a.gang) { await addDesigns(); return }
    if (a.plate) { await plateAdd(); return }
    const picked = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (typeof picked === 'string') loadPath(picked)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loadPath, a.gang, designs])


  // drag a PDF onto the window
  useEffect(() => {
    let off: (() => void) | undefined
    if (!('__TAURI_INTERNALS__' in window)) return
    getCurrentWindow()
      .onDragDropEvent((e) => {
        const p = e.payload
        if (p.type === 'enter' || p.type === 'over') setDragOver(true)
        else if (p.type === 'leave') setDragOver(false)
        else if (p.type === 'drop') {
          setDragOver(false)
          const f = p.paths.find((x) => /\.pdf$/i.test(x))
          if (f) loadPath(f)
          else flash('Drop a .pdf file.')
        }
      })
      .then((u) => { off = u })
    return () => off?.()
  }, [loadPath])

  const doExport = useCallback(async () => {
    if (!doc) return
    const base = a.plate ? (plateSt.jobName.trim() || 'plate') : doc.name.replace(/\.pdf$/i, '')
    const out = await save({ defaultPath: exportName(g, base), filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (!out) return
    setBusy(true)
    try {
      if (a.plate) {
        const n = await invoke<number>('plate_export', { job: plateJob(plateSt, plateCat), outputPath: out })
        flash(`Saved ${n} plate page(s) → ${out}`)
        return
      }
      if (a.vdp) {
        const r = await invoke<{ records: number; pages: number; report: VdpReport }>('vdp_export', { job: vdpJob, outputPath: out })
        const warn = vdpFindings(r.report).filter((x) => !x.startsWith('   ')).length
        flash(`Saved ${r.records} record(s) · ${r.pages} page(s) → ${out}` + (warn ? `  ·  ${warn} warning(s) — press “Check all records”` : ''))
        return
      }
      if (a.sidebind) {
        await invoke('save_copy', { from: doc.path, to: out })
        flash(`Saved ${doc.sizesPt.length} bound page(s) → ${out}`)
        return
      }
      const r = await invoke<{ sheetsWritten: number }>('impose_nup', { inputPath: doc.path, outputPath: out, args: ea })
      flash(`Saved ${r.sheetsWritten} sheet(s) → ${out}`)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }, [doc, a, ea, g, vdpJob, plateSt, plateCat])

  const exportPdf = useCallback(async () => {
    if (!doc) return
    if (a.vdp || a.plate) return doExport()
    const found: string[] = []
    const c = g.checks
    if (c.sizes) {
      const sz = new Set(doc.sizesPt.map(([w, h]) => `${Math.round(w)}x${Math.round(h)}`))
      if (sz.size > 1) found.push(`The file has ${sz.size} different page sizes.`)
    }
    if ((c.slot || c.off) && summary && !summary.error) {
      let slot = 0
      let off = 0
      for (let i = 0; i < Math.min(summary.sheetCount, 300); i++) {
        const sh = await invoke<SheetData>('nup_sheet', { sizesPt: doc.sizesPt, args: ea, sheetIndex: i })
        for (const p of sh.pages) {
          const [sw, shh] = doc.sizesPt[p.page - 1] ?? [0, 0]
          const turned = p.rot === 90 || p.rot === 270
          const [w, h] = turned ? [shh, sw] : [sw, shh]
          if (w - p.w > 0.5 || h - p.h > 0.5) slot++
          if (p.x < -0.5 || p.y < -0.5 || p.x + p.w > sh.sheetWidthPt + 0.5 || p.y + p.h > sh.sheetHeightPt + 0.5) off++
        }
      }
      if (c.slot && slot) found.push(`${slot} page(s) are bigger than their slot — their edges reach into the neighbours.`)
      if (c.off && off) found.push(`${off} page(s) run off the sheet.`)
    }
    if (found.length) return setFindings(found)
    doExport()
  }, [doc, a, g, summary, doExport])

  const fill = useCallback(async () => {
    if (!doc) return flash('Open a PDF first.')
    const r = await invoke<{ rows: number; columns: number; rotated: boolean; count: number } | null>('nup_fill', { sizesPt: doc.sizesPt, args: ea })
    if (!r) return flash('Nothing fits — the page is larger than the sheet.')
    setA((p) => ({ ...p, rows: r.rows, columns: r.columns, rotatePages: r.rotated }))
    flash(`Fill sheet: ${r.rows} × ${r.columns} = ${r.count}-up${r.rotated ? ' (pages turned 90°)' : ''}`)
  }, [doc, a])

  const own = a.sidebind || a.vdp || a.plate
  const nupish = !a.booklet && !a.gang && !a.dutch && !a.vdp && !a.plate
  const twoSided = a.gang ? false : a.booklet ? a.bookletPrintAs === 0 : a.duplex
  const statusText = (() => {
    if (note && Date.now() - note.at < 8000) return note.text
    if (a.plate && plateSt.designs.length === 0) return 'Add the jobs for this plate'
    if (!doc) return 'Open a PDF to begin.'
    if (!summary) return ''
    if (summary.error) return summary.error
    const pct = summary.percentUsed != null ? `  ·  ${summary.percentUsed}% of the sheet used` : ''
    if (a.plate) return `Plate  ·  ${plateSt.designs.length} job(s)  ·  ${plateRes?.pieces ?? 0} on the plate  ·  ${['single-sided', '2 plates (front + back)', '1 plate · work & turn', '1 plate · work & tumble'][plateSt.scheme]}`
    if (a.vdp) return `${vdpTotal} record(s)  ·  ${vdpJob.duplex ? 'front + back' : 'one side'}  ·  preview: record ${Math.min(vdpRec, Math.max(1, vdpTotal))}`
    if (a.sidebind) return `${doc.sizesPt.length} bound page(s)  ·  strip ${fmt(a.sbStripMm)} mm  ·  ${a.sbFill === 'match' ? 'edge colours' : a.sbFill}`
    if (a.gang && summary.gang) {
      const g = summary.gang
      return `${designs.length} design(s)  ·  ${g.placed} piece(s) on one sheet  ·  ${g.percentUsed}% of the sheet used${a.gangAuto && g.runLength > 1 ? `  ·  print ${g.runLength} sheets` : ''}`
    }
    if (a.booklet && summary.booklet) {
      const b = summary.booklet
      const n = doc.sizesPt.length
      const blanks = b.blanks > 0 ? ` (+${b.blanks} blank${b.blanks === 1 ? '' : 's'}${a.blanksInMiddle ? ' in the middle' : ''})` : ''
      return `${n} pages → ${b.padded}${blanks}  ·  ${a.perfectBound ? `${b.signatures} signature(s) of ${b.sigSheets} sheet(s)` : `${b.physical} nested sheet(s)`}  ·  ${a.bookletPrintAs === 0 ? `${b.physical} sheet(s), front and back` : `${b.physical} plate(s), each printed both sides and cut in two`}  ·  ${b.perSheet} pages a sheet: ${b.folds}`
    }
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
                <div className={`frame${a.dutch ? ' cut' : ''}`} style={{ left: p.x * scale, top: p.y * scale, width: bw, height: bh, transform: `rotate(${p.fine}deg)` }}>
                  {g.ovShow && <b style={{ fontSize: clamp(minPx * 0.22 * (g.ovScale / 100), 12, 110 * (g.ovScale / 140)) }}>{p.page}</b>}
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
        {a.vdp && !vdpJob.sheet.on && sh.pages[0] && sh.pages[0].rot === 0 && (() => {
          const p0 = sh.pages[0]
          const side: 'front' | 'back' = vdpJob.duplex && p0.page % 2 === 0 ? 'back' : 'front'
          return vdpJob[side].map((f, i) => (
            <div key={`${side}${i}`} className={`vdpbox${vdpSide === side && vdpSel === i ? ' sel' : ''}${f.locked ? ' locked' : ''}`}
              title={`${f.name || f.kind}${f.locked ? ' (locked)' : ''}`}
              style={{ left: (p0.x + f.x * PT_PER_MM) * scale, top: (p0.y + f.y * PT_PER_MM) * scale, width: f.w * PT_PER_MM * scale, height: f.h * PT_PER_MM * scale }}
              onPointerDown={(e) => vdpDown(e, side, i, 'move')} onPointerMove={vdpMove} onPointerUp={vdpUp}>
              {vdpSide === side && vdpSel === i && !f.locked && <span className="grip" onPointerDown={(e) => vdpDown(e, side, i, 'size')} onPointerMove={vdpMove} onPointerUp={vdpUp} />}
            </div>
          ))
        })()}
        {sh.marks.length > 0 && (
          <svg style={{ position: 'absolute', left: 0, top: 0, pointerEvents: 'none', overflow: 'visible' }} width={sh.sheetWidthPt * scale} height={sh.sheetHeightPt * scale}>
            <g transform={`translate(${sh.shift[0] * scale} ${sh.shift[1] * scale}) rotate(${sh.shift[2]} ${(sh.sheetWidthPt / 2) * scale} ${(sh.sheetHeightPt / 2) * scale})`}>
              {sh.marks.map((m, i) => <MarkShape key={i} m={m} k={scale} />)}
            </g>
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
  const setBookPage = (v: number) => {
    setA((p) => {
      const n = { ...p, bookPageMode: v }
      if (v === 2 && p.bookPageMode !== 2 && designMm) {
        n.bookPageWMm = Math.round(designMm[0] * 100) / 100
        n.bookPageHMm = Math.round(designMm[1] * 100) / 100
      }
      if (v === 1 && summary?.bookFitMm && summary.bookFitTurnedMm && summary.bookFitTurnedMm[0] > summary.bookFitMm[0] * 1.02) {
        n.landscape = !p.landscape
        flash('Book page size: the sheet was turned — the pages print bigger that way.')
      }
      return n
    })
  }
  const bookHint = (() => {
    if (!a.booklet || !designMm) return ''
    const sized = a.bookPageMode === 1 ? summary?.bookFitMm : a.bookPageMode === 2 && a.bookPageWMm > 0 && a.bookPageHMm > 0 ? [a.bookPageWMm, a.bookPageHMm] : null
    let t = ''
    if (sized && sized[0] > 0) {
      const pct = 100 * Math.min(sized[0] / designMm[0], sized[1] / designMm[1])
      t = `File pages ${fmt(designMm[0])} × ${fmt(designMm[1])} mm → printed ${fmt(sized[0])} × ${fmt(sized[1])} mm (${pct.toFixed(0)} %).`
    } else if (a.bookPageMode === 0 && summary?.bookFitMm && summary.bookFitTurnedMm && Math.max(summary.bookFitMm[0], summary.bookFitTurnedMm[0]) > designMm[0] * 1.05) {
      t = '"Fill the sheet" prints the pages bigger on this sheet.'
    }
    return t
  })()
  const step = unit === 'mm' ? 1 : 0.1
  useKeyVersion()
  useEffect(() => {
    if (!autoCheckOn() || !dueForCheck()) return
    void checkForUpdate().then((u) => {
      if (u.state !== 'error') markChecked()
      if (u.state === 'new') { flash(`Vprint ${u.latest} is available.`); setDialog('updates') }
    })
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const tool = a.pdf ? 'pdf' : a.editor ? 'edit' : a.check ? 'check' : a.diecut ? 'die' : a.curves ? 'curves' : a.plate ? 'plate' : a.vdp ? 'vdp' : a.gang ? 'gang' : a.dutch ? 'dutch' : a.sidebind ? 'side' : a.booklet ? 'book' : a.cutStack ? 'cut' : 'nup'
  const goModule = (k: string, label: string) => {
    if (k === 'nup' || FLAG[k]) setA((p) => ({ ...p, ...Object.fromEntries(MODES.map((m) => [m, k !== 'nup' && m === FLAG[k]])) }))
    else flash(`${label} isn't built in Vprint yet.`)
  }
  const zoomRef = useRef(stepZoom)
  zoomRef.current = stepZoom
  useEffect(() => {
    const el = canvasRef.current as (HTMLDivElement & { __wz?: (f: number) => void }) | null
    if (!el) return
    el.setAttribute('data-wheelzoom', '')
    el.__wz = (f) => zoomRef.current(f)
  })
  // the layout tools (N-up … Plate) live in this view; the others have their own screens and commands
  const layout = !(a.pdf || a.editor || a.check || a.diecut || a.curves)
  useCommands({
    ...(layout ? {
      'file.close': () => { if (doc) { setSrc(null); setDoc(null); setSummary(null) } },
      'file.export': () => { if (doc) void exportPdf() },
      'nup.fill': () => { if (doc && !busy) void fill() },
      'nup.viewAll': () => setViewAll((v) => !v),
      'nup.addStep': () => setStepMenu(true),
      'nup.addDesign': () => { if (a.gang) void addDesigns() },
      'nup.marks': () => setDialog({ marks: 0 }),
      'nup.global': () => setDialog('global'),
    } : {}),
    'file.open': () => { void openPdf() },
    'file.presets': () => setDialog('presets'),
    'file.customize': () => setDialog('customize'),
    'help.how': () => setDialog({ help: 'start' }),
    'help.guide': () => setDialog({ help: tool }),
    'help.keys': () => setDialog({ help: 'keys' }),
    'help.about': () => setDialog('about'),
    'help.updates': () => setDialog('updates'),
    'file.exit': () => { void getCurrentWindow().close() },
    'view.zoomIn': () => stepZoom(1.25),
    'view.zoomOut': () => stepZoom(1 / 1.25),
    'view.fit': () => setZoom(null),
    'view.zoom100': () => setZoom(1),
    'view.nextPage': () => setCur((c) => clamp(c + 1, 0, Math.max(0, physical - 1))),
    'view.prevPage': () => setCur((c) => clamp(c - 1, 0, Math.max(0, physical - 1))),
    ...Object.fromEntries(DOCK.map(([label, k]) => [`module.${k}`, () => goModule(k, label)])),
  })

  return (
    <div className="pj">
      <div className="titlebar" data-tauri-drag-region>
        <svg className="logo" viewBox="0 0 24 24"><circle cx="12" cy="12" r="11" fill="#f26b1d" /><path d="M7 15c1-5 4-8 9-8-1 5-4 8-9 8z" fill="#fff" /></svg>
        <span className="brand">Vprint</span>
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
                      else if (key === 'close') { setSrc(null); setDoc(null); setSummary(null) }
                      else if (key === 'presets') setDialog('presets')
                      else if (key === 'customize') setDialog('customize')
                      else if (key === 'about') setDialog('about')
                      else if (key === 'upd') setDialog('updates')
                      else if (key === 'lic') setDialog('license')
                      else if (key === 'how') setDialog({ help: 'start' })
                      else if (key === 'guides') setDialog({ help: tool })
                      else if (key === 'keys') setDialog({ help: 'keys' })
                      else if (key === 'report') openReport(flash)
                      else if (key === 'exit') getCurrentWindow().close()
                    }}
                  >
                    <span>{label}</span><em>{CMD_OF[key] ? keyLabel(CMD_OF[key]) : sc}</em>
                  </button>
                ))}
              </div>
            )}
          </div>
        ))}
        <div className="spacer" data-tauri-drag-region />
        <button className="help" title={`How to use this tool (${keyLabel('help.guide') || 'Shift+F1'})`} style={{ width: 22, height: 22 }} onClick={() => setDialog({ help: tool })}>?</button>
        <button className="menu" style={{ marginLeft: 10 }} onClick={() => setDialog({ marks: 0 })}>{a.marks.filter((m) => m.on).length > 0 ? `Marks · ${a.marks.filter((m) => m.on).length} on` : 'Marks'} ▾</button>
        <button className="menu" title="Rules for every module — resize pages, page numbers, export names, die-cutter marks" onClick={() => setDialog('global')}>Global settings ▾</button>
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
      {dialog === 'global' && (
        <GlobalDialog
          cfg={g}
          onCfg={(n) => { setG(n); saveGlobal(n) }}
          resize={a.resizeMm}
          onResize={(r) => set('resizeMm', r)}
          dieMarks={a.dieMarks}
          onDie={(v) => set('dieMarks', v)}
          unit={unit}
          onClose={() => setDialog(null)}
        />
      )}
      {dialog === 'customize' && <CustomizeDialog onClose={() => setDialog(null)} />}
      {dialog === 'about' && <AboutDialog onClose={() => setDialog(null)} onUpdates={() => setDialog('updates')} onLicense={() => setDialog('license')} tell={flash} />}
      {dialog === 'updates' && <UpdateDialog onClose={() => setDialog(null)} tell={flash} />}
      {dialog === 'license' && <LicenseDialog onClose={() => setDialog(null)} tell={flash} />}
      {dialog && typeof dialog === 'object' && 'help' in dialog && <HelpCenter start={dialog.help} onClose={() => setDialog(null)} onCustomize={() => setDialog('customize')} onAbout={() => setDialog('about')} onUpdates={() => setDialog('updates')} onLicense={() => setDialog('license')} onReport={() => openReport(flash)} onGo={(k: string) => { const m = DOCK.find((d) => d[1] === k); if (m) goModule(k, m[0]) }} />}
      {findings && (
        <>
          <div className="scrim" onClick={() => setFindings(null)} />
          <div className="pdlg" style={{ width: 460, top: 120 }}>
            <div style={{ padding: '20px 24px 8px', fontSize: 17, fontWeight: 600 }}>Check before export</div>
            <div style={{ padding: '0 24px', fontSize: 13 }}>
              {findings.map((f) => <div key={f} style={{ padding: '6px 0' }}>• {f}</div>)}
            </div>
            <div className="mfoot" style={{ marginTop: 14 }}>
              <button className="btn" style={{ height: 30 }} onClick={() => setFindings(null)}>Back to the layout</button>
              <button className="btn primary" style={{ height: 30 }} onClick={() => { setFindings(null); doExport() }}>Export anyway</button>
            </div>
          </div>
        </>
      )}
      {dialog === 'presets' && (
        <PresetsDialog
          current={() => ({ ...a, jobName: '', marks: a.marks, steps, sheetIdx: presetIdx })}
          apply={(d) => {
            const x = d as Partial<Args> & { steps?: Step[]; sheetIdx?: number }
            if (x.sheetIdx != null) setPresetIdx(x.sheetIdx)
            else if (x.sheetWidthMm != null) {
              const i = SHEETS.findIndex((s) => Math.abs(s[1] - x.sheetWidthMm!) < 0.5 && Math.abs(s[2] - (x.sheetHeightMm ?? 0)) < 0.5)
              setPresetIdx(i)
            }
            setA((p) => ({ ...p, ...x, jobName: p.jobName, jobDate: p.jobDate, jobTime: p.jobTime }))
            if (x.steps) setSteps(x.steps)
          }}
          onClose={() => setDialog(null)}
        />
      )}
      {dialog && typeof dialog === 'object' && 'marks' in dialog && (
        <MarksDialog
          marks={a.marks}
          onChange={(m) => set('marks', m)}
          unit={unit}
          initial={{ select: dialog.marks, add: dialog.add }}
          note={flash}
          onClose={() => setDialog(null)}
        />
      )}

      <div className="dock">
        {DOCK.map(([label, k, tip]) => {
          const on = k === 'nup' ? !MODES.some((m) => a[m]) : !!FLAG[k] && !!a[FLAG[k]]
          return (
            <button
              key={k}
              className={`tile${on ? ' on' : ''}`}
              title={tip}
              onClick={() => goModule(k, label)}
            >
              <DockIcon k={k} />
              <span>{label}</span>
            </button>
          )
        })}
      </div>

      {a.pdf && <PdfToolsView flash={flash} />}
      {a.editor && <EditorView flash={flash} />}
      {a.check && <PressCheckView flash={flash} />}
      {a.diecut && <DieCutView flash={flash} unit={unit} />}
      {a.curves && <CurvesView flash={flash} />}
      <div className="main" style={a.pdf || a.editor || a.check || a.diecut || a.curves ? { display: 'none' } : undefined}>
        <div className="left">
          {!own && <Card title="Sheet" help="The paper the pages are printed on.">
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
          </Card>}

          {!a.vdp && !a.plate && <Card title="Page steps before imposing" help="Steps run top to bottom on a copy of the file.">
            <div className="hint" style={{ marginTop: 0 }}>Run top to bottom on a copy of the file. Your PDF is never changed.</div>
            {steps.length === 0 ? (
              <div className="hint">No steps: the file goes to the layout as it is.</div>
            ) : (
              <div style={{ marginTop: 8 }}>
                {steps.map((st, i) => (
                  <StepRow
                    key={i}
                    step={st}
                    index={i}
                    last={i === steps.length - 1}
                    unit={unit}
                    onChange={(n) => setSteps((l) => l.map((x, j) => (j === i ? n : x)))}
                    onMove={(d) => setSteps((l) => { const n = [...l]; const j = i + d; if (j < 0 || j >= n.length) return l; [n[i], n[j]] = [n[j], n[i]]; return n })}
                    onRemove={() => setSteps((l) => l.filter((_, j) => j !== i))}
                  />
                ))}
              </div>
            )}
            <div style={{ position: 'relative', marginTop: 10 }}>
              <button className="btn wide" onClick={() => setStepMenu(!stepMenu)}>+&nbsp; Add a step</button>
              {stepMenu && (
                <>
                  <div style={{ position: 'fixed', inset: 0, zIndex: 15 }} onClick={() => setStepMenu(false)} />
                  <div className="drop" style={{ top: 38, left: 8, width: 230, zIndex: 16 }}>
                    {STEP_KINDS.map((k) => (
                      <button key={k} className="di" onClick={() => { setStepMenu(false); setSteps((l) => [...l, { ...STEP_BASE, kind: STEP_IDS[k] }]) }}><span>{k}</span></button>
                    ))}
                  </div>
                </>
              )}
            </div>
          </Card>}

          {a.plate && (
            <Card title="Plate" help="Offset imposition for CTP: several jobs on the press sheet.">
              <PlatePanel st={plateSt} set={(f) => setPlateSt(f)} cat={plateCat} readout={plateReadout} onAdd={plateAdd} onBack={plateBack} />
            </Card>
          )}
          {a.vdp && (
            <Card title="VDP — Variable Data Printing" help="One record per page. Numbering or a data file, with live QR, barcode and text.">
              <VdpPanel job={vdpJob} setJob={(f) => setVdpJob(f)} rec={vdpRec} setRec={setVdpRec} total={vdpTotal} cols={vdpCols} csvRows={vdpRows}
                sheets={vdpSheets} fonts={vdpFonts} photoCount={vdpPhotos} side={vdpSide} setSide={setVdpSide} sel={vdpSel} setSel={setVdpSel}
                onCsv={vdpPickCsv} onSheet={vdpSetSheet} onTemplate={vdpPickTemplate} onPhotos={vdpPickPhotos} onFontFile={vdpFontFile}
                onCheck={vdpCheck} onSave={vdpSaveJob} onOpen={vdpOpenJob} unit={unit} U={U} M={M} step={step} />
            </Card>
          )}
          {a.sidebind && (
            <Card title="Side Binding" help="A book of single leaves, pinned through the side.">
              <div className="note">
                <b>Side Binding</b>
                <div>A book of single leaves, pinned through the side. Every page grows by a strip on its binding side, filled with the page's own colours — nothing of the design goes under the pins.</div>
              </div>
              <div className="lbl">Printed on</div>
              <Seg value={a.sbDuplex ? 1 : 0} options={[[0, 'One side'], [1, 'Both sides']]} onChange={(v) => set('sbDuplex', v === 1)} />
              <div className="grid2">
                <div>
                  <div className="lbl">Binding side</div>
                  <select className="combo" value={a.sbEdge} onChange={(e) => set('sbEdge', e.target.value)}>
                    <option value="left">Left</option>
                    <option value="right">Right</option>
                    <option value="top">Top (pad)</option>
                    <option value="bottom">Bottom</option>
                  </select>
                </div>
                <div><div className="lbl">Strip ({unit})</div><Num value={U(a.sbStripMm)} max={U(100)} step={step} onChange={(v) => set('sbStripMm', M(v))} /></div>
              </div>
              {a.sbDuplex && (a.sbEdge === 'left' || a.sbEdge === 'right') && <div className="hint">Both sides: the strip swaps to the other side on every back page, so the pins line up.</div>}
              <div className="lbl">Fill the strip with</div>
              <select className="combo" value={a.sbFill} onChange={(e) => set('sbFill', e.target.value)}>
                <option value="match">Same colours as the edge</option>
                <option value="mirror">Mirror the design (photos)</option>
                <option value="white">White strip</option>
                <option value="colour">One colour</option>
              </select>
              {a.sbFill === 'colour' && (
                <>
                  <div className="lbl">Colour (#RRGGBB)</div>
                  <input className="field" value={a.sbColor} placeholder="#RRGGBB" onChange={(e) => set('sbColor', e.target.value)} />
                </>
              )}
              <Check on={a.sbPinMarks} onChange={(v) => set('sbPinMarks', v)}>Print marks where the pins go</Check>
              {a.sbPinMarks && (
                <div className="grid2">
                  <div><div className="lbl">Pins</div><Num int value={a.sbPins} min={1} max={6} onChange={(v) => set('sbPins', v)} /></div>
                  <div><div className="lbl">From edge ({unit})</div><Num value={U(a.sbPinInsetMm)} max={U(100)} step={step} onChange={(v) => set('sbPinInsetMm', M(v))} /></div>
                </div>
              )}
              <div className="note" style={{ marginTop: 8 }}>
                {doc ? `${doc.sizesPt.length} page${doc.sizesPt.length === 1 ? '' : 's'} · ${a.sbDuplex ? Math.ceil(doc.sizesPt.length / 2) : doc.sizesPt.length} leaves · strip ${fmt(a.sbStripMm)} mm on the ${a.sbDuplex && (a.sbEdge === 'left' || a.sbEdge === 'right') ? 'binding side (swaps on backs)' : a.sbEdge}` : "Each page gets a strip for the pins on its binding side, in the page's own colours."}
              </div>
            </Card>
          )}
          {!own && <Card title="Layout" help="N-up: repeat the pages in a grid of rows × columns on each sheet.">
            {a.gang && (
              <>
                <div className="note">
                  <b>Gang up — different designs, one sheet</b>
                  <div>Add each design with the quantity you need; they share one sheet with straight cuts.</div>
                </div>
                <div className="lbl">Quantity mode</div>
                <Seg value={a.gangAuto ? 1 : 0} options={[[0, 'Manual'], [1, 'Auto']]} onChange={(v) => set('gangAuto', v === 1)} />
                <div className="hint">{a.gangAuto ? 'Auto: type how many you need in all; the sheet is filled in that proportion.' : 'Manual: set how many of each design go on the sheet.'}</div>
                <button className="btn tall wide" style={{ margin: '8px 0' }} onClick={addDesigns}>+ Add design</button>
                {designs.length === 0 && <div className="hint">No designs yet — click + Add design.</div>}
                {designs.map((d, i) => (
                  <div key={d.path + i} className="gangrow">
                    <div className="gname" title={d.path}>{i + 1}. {d.name}</div>
                    <div className="gsize">{doc?.sizesPt[i] ? `${fmt(doc.sizesPt[i][0] / PT_PER_MM)} × ${fmt(doc.sizesPt[i][1] / PT_PER_MM)} mm` : ''}</div>
                    <div className="gqty">
                      <Num int value={a.gangQty[i] ?? 1} min={0} max={100000} onChange={(v) => setA((p) => { const q = [...p.gangQty]; q[i] = v; return { ...p, gangQty: q } })} />
                      <button className="btn" title="Remove" onClick={() => removeDesign(i)}>✕</button>
                    </div>
                    {summary?.gang && <div className="gsize">{a.gangAuto ? `${summary.gang.counts[i]?.[0] ?? 0} on the sheet` : `${summary.gang.counts[i]?.[0] ?? 0} of ${summary.gang.counts[i]?.[1] ?? 0} fit`}</div>}
                  </div>
                ))}
                {summary?.gang && designs.length > 0 && (
                  <div className="note" style={{ marginTop: 6 }}>
                    {summary.gang.placed} pieces on the sheet · {summary.gang.percentUsed}% used
                    {a.gangAuto && summary.gang.runLength > 1 ? ` · print ${summary.gang.runLength} sheets to get every quantity` : ''}
                    {!a.gangAuto && summary.gang.placed < summary.gang.wanted ? ` · ${summary.gang.wanted - summary.gang.placed} don't fit` : ''}
                  </div>
                )}
              </>
            )}
            {a.booklet && (
              <>
                <div className="note">
                  <b>Booklet — fold, stitch or glue</b>
                  <div>Pages fold into signatures of 4 to 64 pages; blanks make the count come out.</div>
                  {summary?.booklet && <div style={{ marginTop: 5 }}>{statusText}</div>}
                  {summary?.bookletWarning && <div style={{ marginTop: 6, color: '#b91c1c', fontWeight: 600 }}>{summary.bookletWarning}</div>}
                </div>
                <div className="lbl">Pages on each side of a sheet</div>
                <Seg value={a.bookletUp} options={[[2, '2'], [4, '4'], [8, '8'], [16, '16'], [32, '32']]} onChange={(v) => set('bookletUp', v)} />
                <div className="lbl">Binding</div>
                <Seg value={a.perfectBound ? 1 : 0} options={[[0, 'Saddle stitch'], [1, 'Perfect bound']]} onChange={(v) => set('perfectBound', v === 1)} />
                {a.perfectBound && (
                  <>
                    <div className="lbl">Sheets in each signature</div>
                    <Num int value={a.sheetsPerSignature} min={1} max={20} onChange={(v) => set('sheetsPerSignature', v)} />
                    <Check on={a.evenSignatures} onChange={(v) => set('evenSignatures', v)}>Every signature the same size</Check>
                    <Check on={a.collatingMarks} onChange={(v) => set('collatingMarks', v)}>Collating marks on the spine</Check>
                  </>
                )}
                <div className="lbl">Print as (work and turn / tumble = one plate)</div>
                <Seg value={a.bookletPrintAs} options={[[0, 'Sheetwise'], [1, 'Turn'], [2, 'Tumble']]} onChange={(v) => set('bookletPrintAs', v)} />
                <Check on={a.rightToLeft} onChange={(v) => set('rightToLeft', v)}>Right-to-left binding (Urdu, Arabic)</Check>
                <Check on={a.blanksInMiddle} onChange={(v) => set('blanksInMiddle', v)}>Blank pages in the middle, not at the end</Check>
              </>
            )}
            {a.dutch && (
              <>
                <div className="note">
                  <b>Dutch cut — most pieces per sheet</b>
                  <div>Type how many you need; pieces are turned and packed for you, with straight cut lines.</div>
                </div>
                <div className="lbl">How many pieces</div>
                <Num int value={a.copies} min={1} max={10000} onChange={(v) => set('copies', v)} />
                <div className="hint">{summary?.dutchCapacity != null ? `Up to ${summary.dutchCapacity} fit on this sheet${a.copies > summary.dutchCapacity ? ` — ${summary.dutchCapacity} will be placed` : ''}.` : 'Open a PDF to see how many fit.'}</div>
                {a.duplex && <Check on={a.gangBackRotate} onChange={(v) => set('gangBackRotate', v)}>Turn back side 180°</Check>}
              </>
            )}
            {!a.booklet && !a.gang && !a.dutch && (
              <>
                <button className="btn primary tall wide" onClick={fill}>Fill sheet — best fit</button>
                <div className="hint">Works out how many fit and sets rows × columns for you.</div>
                <Check on={a.rotatePages} onChange={(v) => set('rotatePages', v)}>Turn pieces 90°</Check>
              </>
            )}
            {!a.gang && !a.dutch && <div className="grid2" style={{ marginTop: 8 }}>
              <div><div className="lbl">Rows</div><Num int value={a.rows} min={1} max={50} onChange={(v) => set('rows', v)} /></div>
              <div><div className="lbl">Columns</div><Num int value={a.columns} min={1} max={50} onChange={(v) => set('columns', v)} /></div>
            </div>}
            <div className="grid2">
              <div><div className="lbl">Space across ({unit})</div><Num value={U(a.gapMm)} max={U(500)} step={step} onChange={(v) => set('gapMm', M(v))} /></div>
              {!a.gang && !a.dutch && <div><div className="lbl">Space down ({unit})</div><Num value={U(a.gapYMm ?? a.gapMm)} max={U(500)} step={step} onChange={(v) => set('gapYMm', M(v))} /></div>}
            </div>
            <div className="lbl">Edge margin ({unit})</div>
            <Num value={U(a.marginMm)} max={U(500)} step={step} onChange={(v) => set('marginMm', M(v))} />
            {a.cutStack && (
              <>
                <div className="lbl">Pages flow (fastest first)</div>
                <select className="combo" value={a.cutFlow} onChange={(e) => set('cutFlow', e.target.value)}>
                  <option value="DRW">Deep, right, down</option>
                  <option value="DWR">Deep, down, right</option>
                  <option value="RDW">Right, deep, down</option>
                  <option value="RWD">Right, down, deep</option>
                  <option value="WDR">Down, deep, right</option>
                  <option value="WRD">Down, right, deep</option>
                </select>
                <Check on={a.cutRightToLeft} onChange={(v) => set('cutRightToLeft', v)}>Right to left</Check>
                <Check on={a.cutBottomToTop} onChange={(v) => set('cutBottomToTop', v)}>Bottom to top</Check>
              </>
            )}
            {nupish && <div className="lbl">Copies</div>}
            {nupish && <Num int value={a.copies} min={1} max={1000} onChange={(v) => set('copies', v)} />}
            {a.booklet && (
              <>
                <div className="lbl">Book page size</div>
                <Seg value={a.bookPageMode} options={[[0, 'As in file'], [1, 'Fill the sheet'], [2, 'Custom']]} onChange={setBookPage} />
                {a.bookPageMode === 2 && (
                  <>
                    <div className="lbl">Width × height (mm)</div>
                    <div className="grid2">
                      <Num value={a.bookPageWMm} min={20} max={1000} step={0.5} onChange={(v) => set('bookPageWMm', v)} />
                      <Num value={a.bookPageHMm} min={20} max={1000} step={0.5} onChange={(v) => set('bookPageHMm', v)} />
                    </div>
                    <Check on={a.bookKeepRatio} onChange={(v) => set('bookKeepRatio', v)}>Keep the page's proportions</Check>
                  </>
                )}
                {bookHint && <div className="hint">{bookHint}</div>}
              </>
            )}
            {a.booklet && (
              <Expander title="Thick paper (creep)">
                <div className="lbl">Paper thickness (mm)</div>
                <Num value={a.creepMm} min={0} max={3} step={0.05} onChange={(v) => set('creepMm', v)} />
                <div className="lbl">Move</div>
                <Seg value={a.creepMode} options={[[0, 'Inner in'], [1, 'Outer out'], [2, 'Both']]} onChange={(v) => set('creepMode', v)} />
                <div className="lbl">Total creep (mm, 0 = from the paper)</div>
                <Num value={a.creepTotalMm} min={0} max={10} step={0.05} onChange={(v) => set('creepTotalMm', v)} />
                <div className="hint">{a.creepTotalMm > 0 ? `The innermost sheet's pages move ${a.creepTotalMm} mm; the others in steps toward the outside.` : 'Inner pages shift toward the spine so margins stay even after the fore-edge trim. Leave 0 for thin booklets.'}</div>
              </Expander>
            )}
            {nupish && <Expander title="More layout">
              <div className="lbl">Gaps one by one, across (mm)</div>
              <input className="field" value={a.gapList} onChange={(e) => set('gapList', e.target.value)} />
              <div className="hint">Empty = all the same. e.g. 4 4 8 4 4</div>
              <div className="lbl">Turn pieces 180° (0 upright, 1 turned)</div>
              <input className="field" value={a.flipRule} onChange={(e) => set('flipRule', e.target.value)} />
              <div className="hint">Repeats along each row. e.g. 0 1</div>
              {!a.cutStack && (
                <>
                  <div className="lbl">Page order on each sheet</div>
                  <input className="field" value={a.shuffleRule} onChange={(e) => set('shuffleRule', e.target.value)} />
                  <div className="hint">* turns a page, X leaves a slot blank. e.g. 4* 3* 1 2</div>
                </>
              )}
              <div className="lbl">Copies of the whole layout (across × down)</div>
              <div className="grid2">
                <Num int value={a.layoutCopiesX} min={1} max={10} onChange={(v) => set('layoutCopiesX', v)} />
                <Num int value={a.layoutCopiesY} min={1} max={10} onChange={(v) => set('layoutCopiesY', v)} />
              </div>
            </Expander>}
          </Card>}

          {(nupish || a.dutch) && <Card title="Printing sides" help="One side = simplex · Both sides = duplex (front and back)">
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
          </Card>}

          {!own && <Card title="Marks" help="Printer's marks drawn around the pages. The same list is used by every sheet module.">
            {a.marks.length === 0 && <div className="hint">No marks on this job.</div>}
            {a.marks.slice(0, 5).map((m, i) => (
              <div key={i} className="mrow" style={{ cursor: 'pointer' }} onClick={() => setDialog({ marks: i })}>
                <div style={{ opacity: m.on ? 1 : 0.55 }}><MarkIcon kind={m.kind} /></div>
                <div style={{ flex: 1, minWidth: 0, opacity: m.on ? 1 : 0.55 }}>
                  <div className="mt">{markName(m)}</div>
                  <div className="ms">{markSummary(m)}</div>
                </div>
                <Switch on={m.on} onChange={(v) => set('marks', a.marks.map((x, j) => (j === i ? { ...x, on: v } : x)))} label={`${markName(m)} on or off`} />
              </div>
            ))}
            {a.marks.length > 5 && <div className="hint">+ {a.marks.length - 5} more in the list</div>}
            <div className="grid2" style={{ marginTop: 10 }}>
              <button className="btn" onClick={() => setDialog({ marks: 0, add: true })}>+&nbsp; Add</button>
              <button className="btn primary" onClick={() => setDialog({ marks: 0 })}>Edit marks…</button>
            </div>
          </Card>}

          {!own && <Card title="Press alignment" help="Nudge the whole sheet like a plate shift.">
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
          </Card>}
        </div>

        <div className="right">
          <div className="canvas empty-bg" ref={canvasRef}>
            <div className="stage">
              {!doc ? (
                <div className="welcome">
                  <div className="greet">{(() => { const h = new Date().getHours(); return h < 12 ? 'GOOD MORNING' : h < 17 ? 'GOOD AFTERNOON' : 'GOOD EVENING' })()}</div>
                  <div className="whead">
                    <div className="wtile"><svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#fff" strokeWidth="1.7"><rect x="3.5" y="3.5" width="17" height="17" rx="2" /><path d="M9.2 3.5v17M14.8 3.5v17M3.5 9.2h17M3.5 14.8h17" /></svg></div>
                    <div>
                      <div className="wt1">{a.plate ? 'Plate — offset imposition for CTP' : a.dutch ? 'Dutch cut — maximum pieces' : a.sidebind ? 'Side Binding — pinned leaves' : a.gang ? 'Gang up — many designs, one sheet' : a.booklet ? 'Booklet — stitched or glued' : a.cutStack ? 'Cut stack' : 'N-up imposition'}</div>
                      <div className="wt2">{a.plate ? 'Several jobs on the press sheet, front and back the way the sheet turns — gripper, side lay and printers marks.' : a.dutch ? 'One design, auto-arranged (some rotated) for the best sheet yield.' : a.sidebind ? 'Every page grows a strip on its binding side, in its own colours.' : a.gang ? 'Each design keeps its own quantity; pieces are packed and turned for you.' : a.booklet ? 'Pages fold into ready signatures — 4, 8, 16, 32 or 64 pages a sheet.' : a.cutStack ? 'Print, stack, cut — every pile comes out already in page order.' : 'Repeat one design across the sheet, ready to print and cut.'}</div>
                    </div>
                  </div>
                  <div className={`wdrop${dragOver ? ' over' : ''}`} onClick={openPdf}>
                    <svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#c2410c" strokeWidth="1.5" strokeLinejoin="round"><path d="M6 3h8l5 5v13H6z" /><path d="M14 3v5h5" /></svg>
                    <div className="dt">{a.plate ? 'Add the jobs for this plate' : 'Drop a PDF here'}</div>
                    <div className="row" style={{ gap: 10, justifyContent: 'center' }}>
                      <span className="ds">or</span>
                      <button className="wopen" onClick={(e) => { e.stopPropagation(); openPdf() }}>{a.plate ? '+ Add job' : 'Open PDF'}</button>
                      <span className="ds">Ctrl+O</span>
                    </div>
                  </div>
                  <div className="wsteps">
                    {(a.plate ? ['Add the jobs (PDF) and set each trim, bleed and quantity', 'Pick the press, sheet and how the sheet turns', 'Export — one plate PDF per side of plate'] : a.dutch ? ['Open your PDF', 'Type the number of copies you need', 'Export — dashed lines show every straight cut'] : a.sidebind ? ['Open the book (PDF)', 'Pick the binding side, strip and fill', 'Export — one PDF of bound pages'] : a.gang ? ['Press “+ Add design” and pick your PDFs', 'Type how many of each you need', 'Export — one sheet, packed with straight cuts'] : a.booklet ? ['Open your PDF — any page count works', 'Pick pages on each side and the binding', 'Export — the line under the note says how to fold'] : a.cutStack ? ['Open your PDF (or drag & drop it here)', 'Set Rows × Columns for your sheet', 'Export — cut piles run 1, 2, 3… by themselves'] : ['Open your PDF (or drag & drop it here)', 'Press “Fill sheet — auto” — or set Rows × Columns', 'Export the print-ready sheet']).map((t, i) => (
                      <div key={t} className="wstep"><span>{i + 1}</span>{t}</div>
                    ))}
                  </div>
                </div>
              ) : summary?.error ? (
                <div className="err">{summary.error}</div>
              ) : viewAll ? (
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 20, justifyContent: 'center' }}>
                  {shown.map((i) => (
                    <div key={i}>{renderSheet(i)}<div className="cap">Sheet {i + 1}{twoSided ? (i % 2 === 1 ? ' · Back' : ' · Front') : ''}</div></div>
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
