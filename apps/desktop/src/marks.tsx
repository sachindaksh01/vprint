import { useEffect, useState, type ReactNode } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open } from '@tauri-apps/plugin-dialog'
import { Num, Seg, Switch } from './ui'

/** One entry of the job's marks list (the original's SheetMark). */
export interface Mark {
  kind: string
  name: string
  on: boolean
  printOn: number
  ink: number
  where: number
  lengthMm: number
  distanceMm: number
  lineWidthPt: number
  skipEmpty: boolean
  outsideOnly: boolean
  dashed: boolean
  mirrorBacks: boolean
  style: number
  spots: number
  sizeMm: number
  barInks: number
  tints: number
  patchWMm: number
  patchHMm: number
  edge: number
  along: number
  tiled: boolean
  text: string
  fontPt: number
  bold: boolean
  pos: number
  turn: number
  offXMm: number
  offYMm: number
  fromBlock: boolean
  /** perf / fold: positions from each piece's top (dir 0) or left (dir 1) edge, in mm: "20, 40" */
  at: string
  dir: number
  /** code: qr, code128, code39, ean13, ean8, upca, itf */
  code: string
  codeHMm: number
  /** pic: picture or PDF file and its height / width */
  file: string
  aspect: number
}

type Unit = 'mm' | 'cm' | 'in' | 'pt'
const MM_PER: Record<Unit, number> = { mm: 1, cm: 10, in: 25.4, pt: 1 / 2.834645669291339 }

export const INK_NAMES = ['Reg', 'K', 'C', 'M', 'Y']

interface KindInfo { id: string; title: string; group: string; color: string; built: boolean }
export const KINDS: KindInfo[] = [
  { id: 'crop', title: 'Crop marks', group: 'Cutting', color: '#2b2b2e', built: true },
  { id: 'gap', title: 'Gap crop marks', group: 'Cutting', color: '#3f3f46', built: true },
  { id: 'trim', title: 'Trim line', group: 'Cutting', color: '#0a8f8f', built: true },
  { id: 'perf', title: 'Perforation marks', group: 'Cutting', color: '#6b4fd8', built: true },
  { id: 'fold', title: 'Folding marks', group: 'Cutting', color: '#9a5b00', built: true },
  { id: 'target', title: 'Registration targets', group: 'Press', color: '#d6006f', built: true },
  { id: 'angle', title: 'Angle mark', group: 'Press', color: '#c2410c', built: true },
  { id: 'bar', title: 'Colour bar', group: 'Press', color: '#0a8fb8', built: true },
  { id: 'text', title: 'Text', group: 'Job information', color: '#0a6cff', built: true },
  { id: 'code', title: 'QR / barcode', group: 'Job information', color: '#2b2b2e', built: true },
  { id: 'pic', title: 'Picture or PDF', group: 'Job information', color: '#1f9d55', built: true },
]
const kindOf = (id: string) => KINDS.find((k) => k.id === id) ?? KINDS[0]

const BASE: Mark = {
  kind: 'crop', name: '', on: true, printOn: 0, ink: 1, where: 2, lengthMm: 4, distanceMm: 2, lineWidthPt: 0.25,
  skipEmpty: true, outsideOnly: true, dashed: false, mirrorBacks: true, style: 0, spots: 0, sizeMm: 8, barInks: 0,
  tints: 1, patchWMm: 6, patchHMm: 4, edge: 0, along: 1, tiled: false, text: '', fontPt: 8, bold: false, pos: 7,
  turn: 0, offXMm: 0, offYMm: 0, fromBlock: false, at: '', dir: 0, code: 'qr', codeHMm: 10, file: '', aspect: 1,
}

/** MarkKinds.New */
export function newMark(kind: string): Mark {
  const m: Mark = { ...BASE, kind, name: kindOf(kind).title }
  switch (kind) {
    case 'crop': Object.assign(m, { where: 2, lengthMm: 4, distanceMm: 2, lineWidthPt: 0.25, ink: 0 }); break
    case 'trim': Object.assign(m, { lineWidthPt: 0.1, ink: 1, outsideOnly: false, skipEmpty: true }); break
    case 'target': Object.assign(m, { style: 0, spots: 0, sizeMm: 8, distanceMm: 6, lineWidthPt: 0.4, ink: 0 }); break
    case 'angle': Object.assign(m, { spots: 2, sizeMm: 12, distanceMm: 8, ink: 1 }); break
    case 'bar': Object.assign(m, { barInks: 0, tints: 1, patchWMm: 6, patchHMm: 4, distanceMm: 2 }); break
    case 'text': Object.assign(m, { text: '{filename} · Sheet {sheet} of {sheets} · {side} · {date}', fontPt: 8, pos: 6, ink: 1, name: 'Job slug' }); break
    case 'gap': Object.assign(m, { lengthMm: 3, distanceMm: 0.5, lineWidthPt: 0.25, ink: 0 }); break
    case 'perf': Object.assign(m, { at: '20', dir: 0, lengthMm: 5, distanceMm: 2, lineWidthPt: 0.3, ink: 1, outsideOnly: false }); break
    case 'fold': Object.assign(m, { at: '', dir: 1, lengthMm: 5, distanceMm: 2, lineWidthPt: 0.3, ink: 1, outsideOnly: true }); break
    case 'code': Object.assign(m, { code: 'qr', text: '{filename} · {sheet}/{sheets} · {side}', sizeMm: 12, codeHMm: 8, pos: 8, ink: 1, name: 'Job QR code' }); break
    case 'pic': Object.assign(m, { sizeMm: 25, pos: 2, ink: 1, file: '', aspect: 1, name: 'Logo' }); break
  }
  return m
}

/** MarkSet.Default — four marks, all on (as in the original). */
export function defaultMarks(): Mark[] {
  const c = newMark('crop'); c.where = 0
  const t = newMark('target')
  const b = newMark('bar')
  const x = newMark('text')
  return [c, t, b, x]
}

export function loadDefaultMarks(): Mark[] {
  try {
    const raw = localStorage.getItem('unikit.marksDefault')
    if (raw) return JSON.parse(raw) as Mark[]
  } catch { /* fall through */ }
  return defaultMarks()
}

/** MarkSet.Starter */
function starter(which: number): Mark[] {
  if (which === 0) {
    const bar = newMark('bar'); bar.barInks = 2
    const text = newMark('text'); text.fromBlock = true; text.pos = 0
    return [newMark('crop'), newMark('target'), bar, text, newMark('angle')]
  }
  if (which === 1) {
    const crop = newMark('crop'); crop.ink = 1; crop.where = 2
    const text = newMark('text'); text.text = '{filename} · {sheet}/{sheets} · {date}'; text.fontPt = 6
    return [crop, text]
  }
  if (which === 2) {
    const crop = newMark('crop'); crop.where = 0
    const text = newMark('text'); text.text = '{filename} · Sheet {sheet} of {sheets} · {side}'
    return [crop, newMark('fold'), text]
  }
  return []
}

const n2 = (v: number) => String(Math.round(v * 100) / 100)
const fileName = (f: string) => f.split(/[\\/]/).pop() ?? f
const CODES: [string, string][] = [['qr', 'QR code'], ['code128', 'Code 128'], ['code39', 'Code 39'], ['ean13', 'EAN-13'], ['ean8', 'EAN-8'], ['upca', 'UPC-A'], ['itf', 'ITF (2 of 5)']]
const VARS = '{filename} {sheet} {sheets} {side} {date} {time} {pages} {pagesize} {sheetsize} {copies} {rows} {columns} {layout}'
const EDGES = ['bottom', 'top', 'left', 'right']
const CORNERS = ['Top left', 'Top right', 'Bottom left', 'Bottom right']

/** MarkSet.Summary */
export function markSummary(m: Mark): string {
  const ink = INK_NAMES[Math.min(4, m.ink)]
  let t = ''
  switch (m.kind) {
    case 'crop': t = `${m.where === 0 ? 'Outer' : m.where === 1 ? 'Inner' : 'Outer + inner'} · ${n2(m.lengthMm)} mm · ${ink}`; break
    case 'gap': t = `Crosses in the gaps · ${n2(m.lengthMm)} mm · ${ink}`; break
    case 'trim': t = `${n2(m.lineWidthPt)} pt · ${m.outsideOnly ? 'outer edge' : 'every page'} · ${ink}`; break
    case 'perf': t = m.at.trim() ? `${m.dir === 1 ? 'Down' : 'Across'} at ${m.at.trim()} mm · dotted` : 'Set where the perforation runs'; break
    case 'fold': t = m.at.trim() ? `${m.dir === 1 ? 'Down' : 'Across'} at ${m.at.trim()} mm · dashed` : `Spine of each spread · ${n2(m.lengthMm)} mm`; break
    case 'target': t = `${m.style === 1 ? "Bull's-eye" : m.style === 2 ? 'Star' : 'Registration'} · ${m.spots === 1 ? 'corners' : m.spots === 2 ? 'edges + corners' : 'edge middles'}`; break
    case 'angle': t = `${CORNERS[Math.min(3, m.spots)]} · ${n2(m.sizeMm)} mm`; break
    case 'bar': t = `CMYK · ${EDGES[Math.min(3, m.edge)]}`; break
    case 'text': t = m.text.trim() || 'No text yet'; break
    case 'code': t = `${CODES.find((c) => c[0] === m.code)?.[1] ?? 'QR'} · ${m.text.trim() || 'no content yet'}`; break
    case 'pic': t = m.file ? `${fileName(m.file)} · ${n2(m.sizeMm)} mm wide` : 'No file chosen yet'; break
  }
  if (m.printOn === 1) t += ' · fronts'
  else if (m.printOn === 2) t += ' · backs'
  return t
}

export const markName = (m: Mark) => m.name.trim() || kindOf(m.kind).title

export function MarkIcon({ kind, size = 22 }: { kind: string; size?: number }) {
  const info = kindOf(kind)
  const glyph: Record<string, ReactNode> = {
    crop: <path d="M5 2v9h9M2 5h9v9" />,
    gap: <path d="M8 3v10M3 8h10" />,
    trim: <rect x="3" y="3" width="10" height="10" />,
    perf: <path d="M3 6h10M3 10h10" strokeDasharray="1.5 1.5" />,
    fold: <path d="M8 2v12M3 4h10v8H3z" />,
    target: <><circle cx="8" cy="8" r="3.5" /><path d="M8 2v12M2 8h12" /></>,
    angle: <path d="M3 3h8L3 11z" />,
    bar: <path d="M3 5h10v6H3zM6.3 5v6M9.6 5v6" />,
    text: <path d="M4 12L8 3l4 9M5.5 9h5" />,
    code: <path d="M3 3h4v4H3zM9 3h4v4H9zM3 9h4v4H3zM9 9h2v2H9z" />,
    pic: <path d="M3 3h10v10H3zM3 11l3-3 3 3 2-2 2 2" />,
  }
  return (
    <span className="mico" style={{ background: info.color, width: size, height: size, display: 'inline-flex', alignItems: 'center', justifyContent: 'center' }}>
      <svg viewBox="0 0 16 16" width={size * 0.66} height={size * 0.66} fill="none" stroke="#fff" strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round">{glyph[kind]}</svg>
    </span>
  )
}

function Group(props: { title: string; children: ReactNode }) {
  return (
    <>
      <div className="mgt">{props.title}</div>
      <div className="mgb">{props.children}</div>
    </>
  )
}

function Line(props: { label: string; hint?: string; children: ReactNode }) {
  return (
    <div className="mline">
      <div style={{ flex: 1, minWidth: 0 }}>
        <div className="mlt">{props.label}</div>
        {props.hint && <div className="mlh">{props.hint}</div>}
      </div>
      <div className="mlc">{props.children}</div>
    </div>
  )
}

/** "20, 40" in mm, typed in the chosen unit; the text is kept while typing */
function AtInput(props: { mm: string; unit: Unit; onChange: (mm: string) => void }) {
  const show = (mm: string) => mm.split(/[,;\s]+/).filter(Boolean).map((v) => n2(Number(v) / MM_PER[props.unit])).join(', ')
  const [txt, setTxt] = useState(show(props.mm))
  useEffect(() => { setTxt(show(props.mm)) }, [props.unit]) // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <input
      className="field"
      style={{ width: 120 }}
      value={txt}
      placeholder="e.g. 20, 40"
      onChange={(e) => {
        setTxt(e.target.value)
        props.onChange(e.target.value.split(/[,;\s]+/).filter(Boolean).map((v) => Number(v)).filter((v) => v > 0).map((v) => n2(v * MM_PER[props.unit])).join(', '))
      }}
    />
  )
}

function Editor(props: { m: Mark; unit: Unit; onChange: (m: Mark) => void }) {
  const { m, unit } = props
  const set = <K extends keyof Mark>(k: K, v: Mark[K]) => props.onChange({ ...m, [k]: v })
  const U = (mm: number) => mm / MM_PER[unit]
  const step = unit === 'mm' ? 1 : 0.1
  const len = (label: string, k: 'lengthMm' | 'distanceMm' | 'sizeMm' | 'patchWMm' | 'patchHMm' | 'offXMm' | 'offYMm', hint?: string, min = 0) => (
    <Line label={`${label} (${unit})`} hint={hint}>
      <Num value={U(m[k])} min={min < 0 ? -U(500) : 0} max={U(500)} step={step} onChange={(v) => set(k, v * MM_PER[unit])} />
    </Line>
  )
  const width = (
    <Line label="Line width (pt)">
      <Num value={m.lineWidthPt} min={0.05} max={10} step={0.05} onChange={(v) => set('lineWidthPt', v)} />
    </Line>
  )
  const printing = (inkToo: boolean) => (
    <Group title="Printing">
      {inkToo && (
        <Line label="Ink">
          <Seg value={m.ink} options={INK_NAMES.map((n, i) => [i, n] as [number, string])} onChange={(v) => set('ink', v)} />
        </Line>
      )}
      <Line label="Print on">
        <Seg value={m.printOn} options={[[0, 'Both sides'], [1, 'Fronts'], [2, 'Backs']]} onChange={(v) => set('printOn', v)} />
      </Line>
    </Group>
  )
  const where = (
    <Group title="Where">
      <Line label="Position">
        <select className="combo" value={m.pos} onChange={(e) => set('pos', Number(e.target.value))}>
          {['top left', 'top centre', 'top right', 'middle left', 'centre', 'middle right', 'bottom left', 'bottom centre', 'bottom right'].map((c, i) => <option key={c} value={i}>{c[0].toUpperCase() + c.slice(1)}</option>)}
        </select>
      </Line>
      <Line label="Turn"><Seg value={m.turn} options={[[0, '0°'], [1, '90°'], [2, '180°'], [3, '270°']]} onChange={(v) => set('turn', v)} /></Line>
      <Line label="Beside the block" hint="Off = at the sheet's edge"><Switch on={m.fromBlock} onChange={(v) => set('fromBlock', v)} /></Line>
      {len('Nudge across', 'offXMm', undefined, -1)}
      {len('Nudge down', 'offYMm', undefined, -1)}
    </Group>
  )
  const atField = (hint: string) => (
    <Line label={`Positions (${unit})`} hint={hint}>
      <AtInput mm={m.at} unit={unit} onChange={(v) => set('at', v)} />
    </Line>
  )
  const chooseFile = async () => {
    const f = await open({ multiple: false, filters: [{ name: 'Picture or PDF', extensions: ['png', 'jpg', 'jpeg', 'tif', 'tiff', 'bmp', 'gif', 'webp', 'pdf'] }] })
    if (typeof f !== 'string') return
    const info = await invoke<{ aspect: number }>('mark_pic_info', { path: f }).catch(() => ({ aspect: 1 }))
    props.onChange({ ...m, file: f, aspect: info.aspect || 1, name: m.name === 'Logo' || !m.name.trim() ? fileName(f) : m.name })
  }
  switch (m.kind) {
    case 'gap':
      return (
        <>
          <Group title="Where">
            <div className="mlh" style={{ padding: '8px 12px' }}>A short tick in the middle of every gap between pieces, on each cut line — for jobs printed with gaps, where outer crop marks alone are not enough. Narrow gaps get a shorter tick.</div>
          </Group>
          <Group title="Size">
            {len('Length', 'lengthMm')}
            {len('Keep away from the art', 'distanceMm')}
            {width}
          </Group>
          {printing(true)}
        </>
      )
    case 'perf':
    case 'fold':
      return (
        <>
          <Group title="Where">
            <Line label="Lines run"><Seg value={m.dir} options={[[0, 'Across'], [1, 'Down']]} onChange={(v) => set('dir', v)} /></Line>
            {atField(m.kind === 'fold'
              ? `From each piece's ${m.dir === 1 ? 'left' : 'top'} edge. Empty = the spine of each spread`
              : `From each piece's ${m.dir === 1 ? 'left' : 'top'} edge, e.g. a ticket stub`)}
            <Line label="Also in the gaps" hint="Ticks between pieces, not only outside the block"><Switch on={!m.outsideOnly} onChange={(v) => set('outsideOnly', !v)} /></Line>
          </Group>
          <Group title="Size">
            {len('Length', 'lengthMm')}
            {len('Distance from the cut', 'distanceMm')}
            {width}
          </Group>
          {printing(true)}
          <div className="mlh" style={{ padding: '6px 12px' }}>{m.kind === 'perf' ? 'Perforation marks are dotted.' : 'Folding marks are dashed.'} They show the finisher where the line runs; nothing is printed across the art.</div>
        </>
      )
    case 'code':
      return (
        <>
          <Group title="Code">
            <Line label="Type">
              <select className="combo" value={m.code} onChange={(e) => set('code', e.target.value)}>
                {CODES.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
              </select>
            </Line>
            <div style={{ padding: '8px 12px' }}>
              <input className="field" value={m.text} onChange={(e) => set('text', e.target.value)} placeholder="What the code holds" />
              <div className="mlh" style={{ marginTop: 4 }}>Fills in {VARS}. {m.code === 'ean13' ? 'EAN-13 needs 12 or 13 digits.' : m.code === 'ean8' ? 'EAN-8 needs 7 or 8 digits.' : m.code === 'upca' ? 'UPC-A needs 11 or 12 digits.' : m.code === 'itf' ? 'ITF takes digits only.' : ''}</div>
            </div>
          </Group>
          <Group title="Size">
            {len(m.code === 'qr' ? 'Size' : 'Width', 'sizeMm')}
            {m.code !== 'qr' && (
              <Line label={`Bar height (${unit})`}>
                <Num value={m.codeHMm / MM_PER[unit]} min={0} max={500 / MM_PER[unit]} step={step} onChange={(v) => set('codeHMm', v * MM_PER[unit])} />
              </Line>
            )}
          </Group>
          {where}
          {printing(true)}
        </>
      )
    case 'pic':
      return (
        <>
          <Group title="Picture">
            <Line label={m.file ? fileName(m.file) : 'No file chosen'} hint="PNG, JPEG, TIFF … or a PDF (its first page stays vector)">
              <button className="btn" style={{ height: 28 }} onClick={() => void chooseFile()}>{m.file ? 'Change…' : 'Choose…'}</button>
            </Line>
            {len('Width', 'sizeMm', `Height follows the picture: ${n2((m.sizeMm * (m.aspect || 1)) / MM_PER[unit])} ${unit}`)}
          </Group>
          {where}
          <Group title="Printing">
            <Line label="Print on">
              <Seg value={m.printOn} options={[[0, 'Both sides'], [1, 'Fronts'], [2, 'Backs']]} onChange={(v) => set('printOn', v)} />
            </Line>
          </Group>
        </>
      )
    case 'crop':
      return (
        <>
          <Group title="Where">
            <Line label="Marks at" hint="Outer = the block's edge · Inner = every cut between pages">
              <Seg value={m.where} options={[[0, 'Outer'], [1, 'Inner'], [2, 'Both']]} onChange={(v) => set('where', v)} />
            </Line>
            <Line label="Skip empty slots" hint="A half-full last sheet gets marks only where pages are"><Switch on={m.skipEmpty} onChange={(v) => set('skipEmpty', v)} /></Line>
            <Line label="Outside the block only" hint="Off = also at each page corner, inside the gaps"><Switch on={m.outsideOnly} onChange={(v) => set('outsideOnly', v)} /></Line>
          </Group>
          <Group title="Size">
            {len('Length', 'lengthMm')}
            {len('Distance from the cut', 'distanceMm', 'Keep it at least your bleed')}
            {width}
          </Group>
          {printing(true)}
        </>
      )
    case 'trim':
      return (
        <>
          <Group title="Line">
            <Line label="Outer edge only" hint="Off = a box around every page"><Switch on={m.outsideOnly} onChange={(v) => set('outsideOnly', v)} /></Line>
            <Line label="Dashed"><Switch on={m.dashed} onChange={(v) => set('dashed', v)} /></Line>
            {width}
          </Group>
          {printing(true)}
        </>
      )
    case 'target':
      return (
        <>
          <Group title="Look">
            <Line label="Style"><Seg value={m.style} options={[[0, 'Registration'], [1, "Bull's-eye"], [2, 'Star']]} onChange={(v) => set('style', v)} /></Line>
            <Line label="Where"><Seg value={m.spots} options={[[0, 'Edge middles'], [1, 'Corners'], [2, 'Both']]} onChange={(v) => set('spots', v)} /></Line>
            <Line label="Around the block" hint="Off = at the sheet's edges"><Switch on={m.fromBlock} onChange={(v) => set('fromBlock', v)} /></Line>
          </Group>
          <Group title="Size">
            {len('Size', 'sizeMm')}
            {len('Distance from the edge', 'distanceMm')}
            {width}
          </Group>
          {printing(true)}
        </>
      )
    case 'angle':
      return (
        <>
          <Group title="Where">
            <Line label="Corner">
              <select className="combo" value={m.spots} onChange={(e) => set('spots', Number(e.target.value))}>
                {CORNERS.map((c, i) => <option key={c} value={i}>{c}</option>)}
              </select>
            </Line>
            <Line label="Mirror on the back" hint="So it lines up when the sheet is turned"><Switch on={m.mirrorBacks} onChange={(v) => set('mirrorBacks', v)} /></Line>
          </Group>
          <Group title="Size">
            {len('Size', 'sizeMm')}
            {len('Distance from the edge', 'distanceMm')}
          </Group>
          {printing(true)}
        </>
      )
    case 'bar':
      return (
        <>
          <Group title="Colours">
            <Line label="Patches"><Seg value={m.tints} options={[[0, 'Solids'], [1, '+ 50 %'], [2, '+ overprints']]} onChange={(v) => set('tints', v)} /></Line>
          </Group>
          <Group title="Where">
            <Line label="Edge">
              <select className="combo" value={m.edge} onChange={(e) => set('edge', Number(e.target.value))}>
                {EDGES.map((c, i) => <option key={c} value={i}>{c[0].toUpperCase() + c.slice(1)}</option>)}
              </select>
            </Line>
            <Line label="Along the edge"><Seg value={m.along} options={[[0, 'Start'], [1, 'Centre'], [2, 'End']]} onChange={(v) => set('along', v)} /></Line>
            <Line label="Fill the whole edge" hint="Repeat the patches along it"><Switch on={m.tiled} onChange={(v) => set('tiled', v)} /></Line>
            <Line label="Around the block" hint="Off = at the sheet's edge"><Switch on={m.fromBlock} onChange={(v) => set('fromBlock', v)} /></Line>
          </Group>
          <Group title="Size">
            {len('Patch width', 'patchWMm')}
            {len('Patch height', 'patchHMm')}
            {len('Distance from the edge', 'distanceMm')}
          </Group>
          {printing(false)}
        </>
      )
    case 'text':
      return (
        <>
          <Group title="Text">
            <div style={{ padding: '8px 12px' }}>
              <input className="field" value={m.text} onChange={(e) => set('text', e.target.value)} />
              <div className="mlh" style={{ marginTop: 4 }}>Fills in {VARS}</div>
            </div>
            <Line label="Font size (pt)"><Num value={m.fontPt} min={3} max={200} step={1} onChange={(v) => set('fontPt', v)} /></Line>
            <Line label="Bold"><Switch on={m.bold} onChange={(v) => set('bold', v)} /></Line>
          </Group>
          {where}
          {printing(true)}
        </>
      )
    default:
      return <div className="hint" style={{ padding: 12 }}>{kindOf(m.kind).title} aren't built in Vprint yet — this mark is kept in the list but nothing is drawn.</div>
  }
}

export function MarksDialog(props: {
  marks: Mark[]
  onChange: (m: Mark[]) => void
  unit: Unit
  initial?: { select?: number; add?: boolean }
  onClose: () => void
  note: (t: string) => void
}) {
  const { marks, onChange } = props
  const [sel, setSel] = useState(Math.min(props.initial?.select ?? 0, Math.max(0, marks.length - 1)))
  const [menu, setMenu] = useState<'add' | 'start' | null>(props.initial?.add ? 'add' : null)
  const [undo, setUndo] = useState<Mark[] | null>(null)
  useEffect(() => {
    const k = (e: KeyboardEvent) => e.key === 'Escape' && props.onClose()
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])
  const cur = marks[sel]
  const change = (list: Mark[], keep = true) => {
    if (keep) setUndo(marks)
    onChange(list)
  }
  const counts = (id: string) => marks.filter((m) => m.kind === id).length
  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="mdlg">
        <div className="mhead">
          <div>
            <div className="mh1">Marks</div>
            <div className="mh2">Printed on every sheet of this job, in every sheet module. Saved inside presets.</div>
          </div>
          <button className="help">?</button>
        </div>
        <div className="mbody">
          <div className="mlist">
            <div className="mlr">
              <span className="mcap">ON THIS JOB</span>
              <div style={{ position: 'relative' }}>
                <button className="btn" style={{ height: 28 }} onClick={() => setMenu(menu === 'add' ? null : 'add')}>+&nbsp; Add mark</button>
                {menu === 'add' && (
                  <>
                    <div className="scrim clear" onClick={() => setMenu(null)} />
                    <div className="drop addmenu">
                      {['Cutting', 'Press', 'Job information'].map((g) => (
                        <div key={g}>
                          <div className="mgl">{g.toUpperCase()}</div>
                          {KINDS.filter((k) => k.group === g).map((k) => (
                            <button
                              key={k.id}
                              className="di"
                              onClick={() => {
                                setMenu(null)
                                change([...marks, newMark(k.id)])
                                setSel(marks.length)
                              }}
                            >
                              <span className="row" style={{ gap: 10 }}><MarkIcon kind={k.id} size={20} />{k.title}</span>
                              <em>{counts(k.id) > 0 ? `${counts(k.id)} on job` : ''}</em>
                            </button>
                          ))}
                        </div>
                      ))}
                    </div>
                  </>
                )}
              </div>
            </div>
            <div className="mscroll">
              {marks.length === 0 && <div className="hint" style={{ padding: 10 }}>No marks on this job.</div>}
              {marks.map((m, i) => (
                <div key={i} className={`mitem${i === sel ? ' sel' : ''}`} onClick={() => setSel(i)}>
                  <MarkIcon kind={m.kind} />
                  <div style={{ flex: 1, minWidth: 0, opacity: m.on ? 1 : 0.55 }}>
                    <div className="mt">{markName(m)}</div>
                    <div className="ms">{markSummary(m)}</div>
                  </div>
                  <Switch on={m.on} onChange={(v) => change(marks.map((x, j) => (j === i ? { ...x, on: v } : x)))} label={`${markName(m)} on or off`} />
                </div>
              ))}
            </div>
          </div>
          <div className="medit">
            {cur ? (
              <>
                <div className="mname">
                  <MarkIcon kind={cur.kind} size={30} />
                  <input className="field" value={cur.name} onChange={(e) => change(marks.map((x, j) => (j === sel ? { ...x, name: e.target.value } : x)), false)} style={{ flex: 1 }} />
                  <button className="ib sq" title="Move up" disabled={sel === 0} onClick={() => { const l = [...marks]; [l[sel - 1], l[sel]] = [l[sel], l[sel - 1]]; change(l); setSel(sel - 1) }}>↑</button>
                  <button className="ib sq" title="Move down" disabled={sel === marks.length - 1} onClick={() => { const l = [...marks]; [l[sel + 1], l[sel]] = [l[sel], l[sel + 1]]; change(l); setSel(sel + 1) }}>↓</button>
                  <button className="ib sq" title="Duplicate" onClick={() => { const l = [...marks]; l.splice(sel + 1, 0, { ...cur }); change(l); setSel(sel + 1) }}>⧉</button>
                  <button className="ib sq" title="Delete" onClick={() => { change(marks.filter((_, j) => j !== sel)); setSel(Math.max(0, sel - 1)) }}>🗑</button>
                </div>
                <Editor key={sel} m={cur} unit={props.unit} onChange={(n) => change(marks.map((x, j) => (j === sel ? n : x)), false)} />
              </>
            ) : (
              <div className="hint" style={{ padding: 20 }}>Add a mark from the list on the left.</div>
            )}
          </div>
        </div>
        <div className="mfoot">
          <div style={{ position: 'relative', display: 'flex', gap: 8 }}>
            <button className="btn" style={{ height: 30 }} onClick={() => setMenu(menu === 'start' ? null : 'start')}>Start from&nbsp; ▾</button>
            {menu === 'start' && (
              <>
                <div className="scrim clear" onClick={() => setMenu(null)} />
                <div className="drop" style={{ top: -150, left: 0, width: 190 }}>
                  {['Offset sheet', 'Digital cards', 'Booklet', 'Empty list'].map((n, i) => (
                    <button key={n} className="di" onClick={() => { setMenu(null); change(starter(i)); setSel(0) }}><span>{n}</span></button>
                  ))}
                </div>
              </>
            )}
            <button
              className="btn"
              style={{ height: 30 }}
              onClick={() => { localStorage.setItem('unikit.marksDefault', JSON.stringify(marks)); props.note('This marks list is now the default for new jobs.') }}
            >
              Make default
            </button>
            {undo && <button className="btn" style={{ height: 30 }} onClick={() => { onChange(undo); setUndo(null) }}>Undo</button>}
          </div>
          <button className="btn primary" style={{ height: 30, minWidth: 84 }} onClick={props.onClose}>Done</button>
        </div>
      </div>
    </>
  )
}
