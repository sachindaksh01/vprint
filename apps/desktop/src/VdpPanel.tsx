import { useState } from 'react'
import { Check, Num, Seg, Expander } from './ui'

export type VdpKind = 'text' | 'number' | 'qr' | 'barcode' | 'image'

export interface VdpField {
  kind: VdpKind
  name: string
  x: number
  y: number
  w: number
  h: number
  text: string
  font: string
  bold: boolean
  italic: boolean
  underline: boolean
  size: number
  align: string
  valign: string
  fit: string
  minSize: number
  lineheight: number
  rotate: number
  color: string
  level: string
  textBelow: boolean
  symbology: string
  shape: string
  keepProportion: boolean
  locked: boolean
  manualSize: boolean
}

export interface VdpData {
  kind: 'number' | 'csv' | 'random'
  start: number
  step: number
  count: number
  end: number | null
  pad: number
  repeat: number
  prefix: string
  suffix: string
  path: string
  sheet: string
  addSeq: boolean
  seqPad: number
  codeLen: number
  charset: string
  group: number
  seed: number
}

export interface VdpSheet {
  on: boolean
  wMm: number
  hMm: number
  cols: number
  rows: number
  marginMm: number
  gapXMm: number
  gapYMm: number
  marks: boolean
}

export interface VdpJob {
  pageWMm: number
  pageHMm: number
  template: string
  duplex: boolean
  data: VdpData
  front: VdpField[]
  back: VdpField[]
  recordFrom: number
  recordTo: number
  pick: string
  imageDir: string
  imageDpi: number
  sheet: VdpSheet
}

export const VDP_DEFAULT: VdpJob = {
  pageWMm: 148,
  pageHMm: 105,
  template: '',
  duplex: false,
  data: { kind: 'number', start: 1, step: 1, count: 100, end: null, pad: 4, repeat: 1, prefix: '', suffix: '', path: '', sheet: '', addSeq: true, seqPad: 0, codeLen: 8, charset: 'safe', group: 4, seed: 1 },
  front: [],
  back: [],
  recordFrom: 1,
  recordTo: 0,
  pick: '',
  imageDir: '',
  imageDpi: 300,
  sheet: { on: false, wMm: 210, hMm: 297, cols: 0, rows: 0, marginMm: 8, gapXMm: 0, gapYMm: 0, marks: true },
}

export function newField(kind: VdpKind, text?: string): VdpField {
  const base: VdpField = {
    kind, name: '', x: 10, y: 10, w: 50, h: 10, text: text ?? '', font: 'Helvetica', bold: false, italic: false, underline: false,
    size: 14, align: 'left', valign: 'middle', fit: 'shrink', minSize: 6, lineheight: 1.2, rotate: 0, color: '#000000', level: 'M', textBelow: true,
    symbology: 'code128', shape: 'rect', keepProportion: true, locked: false, manualSize: false,
  }
  if (kind === 'number') return { ...base, text: text ?? '{number}', name: 'Number', bold: true, size: 16 }
  if (kind === 'qr') return { ...base, text: text ?? '{number}', name: 'QR', w: 22, h: 22 }
  if (kind === 'barcode') return { ...base, text: text ?? '{number}', name: 'Barcode', w: 50, h: 14 }
  if (kind === 'image') return { ...base, text: text ?? '{photo}', name: 'Photo', w: 25, h: 30, fit: 'cover' }
  return { ...base, name: text ? text.replace(/[{}]/g, '') : 'Text', text: text ?? 'Your text' }
}

const KIND_LABEL: Record<VdpKind, string> = { text: 'Text', number: 'Number', qr: 'QR', barcode: 'Barcode', image: 'Image' }

const SYMBOLOGY: [string, string][] = [
  ['code128', 'Code 128'], ['code39', 'Code 39'], ['code93', 'Code 93'], ['i2of5', 'ITF (2 of 5)'], ['ean13', 'EAN-13'], ['ean8', 'EAN-8'],
  ['upca', 'UPC-A'], ['isbn', 'ISBN (EAN-13)'], ['code11', 'Code 11'], ['codabar', 'Codabar'],
]

const SHEET_SIZES: [string, number, number][] = [
  ['A4', 210, 297], ['A3', 297, 420], ['SRA3', 320, 450], ['12 × 18 in', 304.8, 457.2], ['13 × 19 in', 330.2, 482.6], ['A5', 148, 210],
]

const HELPERS = ['{number}', '{n}', '{seq}', '{date}', '{total}', '{copy}', '{book:50}', '{leaf:50}']

/** What the pre-flight found, as plain sentences. */
export interface VdpRow { record: number; field: string; text: string; from: number; to: number; src: string; value: string; why: string }
export interface VdpReport {
  shrunk: number
  overflow: number
  missingImages: number
  badCodes: number
  shrunkSamples: VdpRow[]
  overflowSamples: VdpRow[]
  missingSamples: VdpRow[]
  badCodeSamples: VdpRow[]
  empty: Record<string, number>
  duplicates: Record<string, { values: number; samples: string[] }>
}

export function vdpFindings(rp: VdpReport): string[] {
  const out: string[] = []
  const more = (n: number, shown: number) => (n > shown ? ` …and ${n - shown} more` : '')
  if (rp.shrunk) {
    out.push(`${rp.shrunk} text(s) were made smaller to fit their box.`)
    rp.shrunkSamples.slice(0, 4).forEach((r) => out.push(`   record ${r.record}, “${r.field}”: ${r.from} → ${r.to.toFixed(1)} pt — ${r.text}`))
    if (rp.shrunk > 4) out.push(`   ${more(rp.shrunk, 4)}`)
  }
  if (rp.overflow) {
    out.push(`${rp.overflow} text(s) don't fit even at the smallest size.`)
    rp.overflowSamples.slice(0, 4).forEach((r) => out.push(`   record ${r.record}, “${r.field}”: ${r.text}`))
    if (rp.overflow > 4) out.push(`   ${more(rp.overflow, 4)}`)
  }
  if (rp.missingImages) {
    out.push(`${rp.missingImages} photo(s) were not found.`)
    rp.missingSamples.slice(0, 4).forEach((r) => out.push(`   record ${r.record}, “${r.field}”: ${r.src}`))
    if (rp.missingImages > 4) out.push(`   ${more(rp.missingImages, 4)}`)
  }
  if (rp.badCodes) {
    out.push(`${rp.badCodes} QR / barcode(s) could not be made.`)
    rp.badCodeSamples.slice(0, 4).forEach((r) => out.push(`   record ${r.record}, “${r.field}”: “${r.value}” — ${r.why}`))
    if (rp.badCodes > 4) out.push(`   ${more(rp.badCodes, 4)}`)
  }
  for (const [k, v] of Object.entries(rp.duplicates)) out.push(`“${k}” repeats: ${v.values} value(s) appear on more than one record — ${v.samples.slice(0, 5).join(', ')}`)
  for (const [k, v] of Object.entries(rp.empty)) out.push(`“${k}” is empty in ${v} record(s).`)
  return out
}

export function VdpPanel(props: {
  job: VdpJob
  setJob: (f: (j: VdpJob) => VdpJob) => void
  rec: number
  setRec: (n: number) => void
  total: number
  cols: string[]
  csvRows: number
  sheets: string[]
  fonts: string[]
  photoCount: number
  side: 'front' | 'back'
  setSide: (s: 'front' | 'back') => void
  sel: number | null
  setSel: (i: number | null) => void
  onCsv: () => void
  onSheet: (s: string) => void
  onTemplate: () => void
  onPhotos: () => void
  onFontFile: () => Promise<string | null>
  onCheck: () => void
  onSave: () => void
  onOpen: () => void
  unit: string
  U: (mm: number) => number
  M: (v: number) => number
  step: number
}) {
  const { job, setJob, rec, setRec, total, cols, csvRows, unit, U, M, step, side, setSide, sel, setSel } = props
  const [useEnd, setUseEnd] = useState(false)
  const list = job[side]
  const setList = (f: (l: VdpField[]) => VdpField[]) => setJob((j) => ({ ...j, [side]: f(j[side]) }))
  const add = (f: VdpField) => {
    // a new field lands a little below the last one, so it never hides behind it
    const last = list[list.length - 1]
    const at = last && last.y + last.h + 2 < job.pageHMm - 6 ? { y: Math.round((last.y + last.h + 2) * 10) / 10 } : {}
    setList((l) => [...l, { ...f, ...at }])
    setSel(list.length)
  }
  const patch = (i: number, p: Partial<VdpField>) => setList((l) => l.map((f, k) => (k === i ? { ...f, ...p } : f)))
  const d = job.data
  const setD = (p: Partial<VdpData>) => setJob((j) => ({ ...j, data: { ...j.data, ...p } }))
  const sh = job.sheet
  const setSh = (p: Partial<VdpSheet>) => setJob((j) => ({ ...j, sheet: { ...j.sheet, ...p } }))
  const nextStart = d.start + d.step * (d.end != null ? Math.floor((d.end - d.start) / (d.step || 1)) + 1 : d.count)

  const grid = (() => {
    const fit = (avail: number, cell: number, gap: number) => Math.max(1, Math.floor((avail + gap) / (cell + gap)))
    const c = sh.cols > 0 ? sh.cols : fit(sh.wMm - 2 * sh.marginMm, job.pageWMm, sh.gapXMm)
    const r = sh.rows > 0 ? sh.rows : fit(sh.hMm - 2 * sh.marginMm, job.pageHMm, sh.gapYMm)
    return { c, r, per: c * r }
  })()
  const sides = job.duplex ? 2 : 1
  const sheetCount = Math.ceil(total / grid.per) * sides

  const insert = (i: number, s: string) => patch(i, { text: list[i].text + s })

  return (
    <>
      <div className="note">
        <b>VDP — Variable Data Printing</b>
        <div>Numbering, random codes or a data file (Excel / CSV), with live QR, barcode, text and photos — one record per page, or many to a sheet.</div>
      </div>
      <div style={{ display: 'flex', gap: 6, margin: '6px 0' }}>
        <button className="btn" title="Open a saved VDP job (.svdp) — the design, the data source and every field come back as they were." onClick={props.onOpen}>Open job…</button>
        <button className="btn" title="Save this job — the next lot of the same bill book or ID cards opens ready to run." onClick={props.onSave}>Save job…</button>
      </div>

      <div className="lbl">Data source</div>
      <Seg value={d.kind} options={[['number', 'Numbering'], ['csv', 'Data file'], ['random', 'Codes']]} onChange={(v) => setD({ kind: v })} />
      {d.kind === 'number' && (
        <>
          <div className="grid2">
            <div><div className="lbl">Start</div><Num int value={d.start} min={-100000000} max={1000000000} onChange={(v) => setD({ start: v })} /></div>
            <div>
              <div className="lbl" style={{ display: 'flex', justifyContent: 'space-between' }}>
                <span>{useEnd ? 'Last number' : 'Count'}</span>
                <a style={{ cursor: 'pointer', color: '#1e6b45' }} onClick={() => { setUseEnd(!useEnd); setD({ end: useEnd ? null : d.start + d.step * (d.count - 1) }) }}>{useEnd ? 'use count' : 'use last number'}</a>
              </div>
              {useEnd
                ? <Num int value={d.end ?? d.start} min={-100000000} max={1000000000} onChange={(v) => setD({ end: v })} />
                : <Num int value={d.count} min={1} max={200000} onChange={(v) => setD({ count: v })} />}
            </div>
            <div><div className="lbl">Digits (pad)</div><Num int value={d.pad} min={0} max={12} onChange={(v) => setD({ pad: v })} /></div>
            <div><div className="lbl">Step</div><Num int value={d.step} min={-100000} max={100000} onChange={(v) => setD({ step: v || 1 })} /></div>
            <div><div className="lbl">Prefix</div><input className="field" value={d.prefix} onChange={(e) => setD({ prefix: e.target.value })} /></div>
            <div><div className="lbl">Suffix</div><input className="field" value={d.suffix} onChange={(e) => setD({ suffix: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 6 }}>
            <button className="btn" title="Carry the numbering on: the next lot starts where this one ends." onClick={() => setD({ start: nextStart, end: null })}>Next lot → start at {nextStart}</button>
          </div>
        </>
      )}
      {d.kind === 'random' && (
        <>
          <div className="grid2">
            <div><div className="lbl">How many</div><Num int value={d.count} min={1} max={200000} onChange={(v) => setD({ count: v })} /></div>
            <div><div className="lbl">Length</div><Num int value={d.codeLen} min={3} max={32} onChange={(v) => setD({ codeLen: v })} /></div>
            <div>
              <div className="lbl">Characters</div>
              <select className="combo" value={d.charset} onChange={(e) => setD({ charset: e.target.value })}>
                <option value="safe">Letters + digits (no 0 O 1 I)</option>
                <option value="alnum">Letters + digits</option>
                <option value="digits">Digits only</option>
                <option value="letters">Letters only</option>
                <option value="hex">Hex</option>
              </select>
            </div>
            <div><div className="lbl">Group of</div><Num int value={d.group} min={0} max={16} onChange={(v) => setD({ group: v })} /></div>
            <div><div className="lbl">Prefix</div><input className="field" value={d.prefix} onChange={(e) => setD({ prefix: e.target.value })} /></div>
            <div><div className="lbl">Suffix</div><input className="field" value={d.suffix} onChange={(e) => setD({ suffix: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 6 }}>
            <div style={{ flex: 1 }}><div className="lbl">Seed</div><Num int value={d.seed} min={0} max={2000000000} onChange={(v) => setD({ seed: v })} /></div>
            <button className="btn" style={{ marginTop: 18 }} onClick={() => setD({ seed: Math.floor(Math.random() * 2000000000) })}>New codes</button>
          </div>
          <div className="hint">Unique scratch-card / coupon codes: {'{code}'} or {'{number}'}. The same seed always gives the same codes, so a reprint matches.</div>
        </>
      )}
      {d.kind === 'csv' && (
        <>
          <button className="btn tall wide" style={{ margin: '6px 0' }} onClick={props.onCsv}>Choose Excel / CSV file…</button>
          <div className="hint">{d.path ? `${d.path.split(/[\\/]/).pop()} — ${csvRows} row(s), columns: ${cols.join(', ')}` : 'No file chosen. First row = column names.'}</div>
          {props.sheets.length > 1 && (
            <>
              <div className="lbl">Sheet</div>
              <select className="combo" value={d.sheet || props.sheets[0]} onChange={(e) => props.onSheet(e.target.value)}>
                {props.sheets.map((s) => <option key={s}>{s}</option>)}
              </select>
            </>
          )}
          {cols.length > 0 && (
            <>
              <div className="lbl">Place a column on the design — one click:</div>
              <div className="chips">
                {cols.map((c) => <button key={c} className="chip" onClick={() => add(newField('text', `{${c}}`))}>{c}</button>)}
              </div>
            </>
          )}
        </>
      )}
      <div className="lbl">Copies of each record</div>
      <Num int value={d.repeat} min={1} max={100} onChange={(v) => setD({ repeat: v })} />
      <div className="hint">Every record prints this many times in a row — bill-book style (1,1,2,2…). {'{copy}'} tells original from counterfoil.</div>

      <div className="lbl">Page</div>
      <div className="grid2">
        <div><div className="lbl">Width ({unit})</div><Num value={U(job.pageWMm)} min={1} max={U(5000)} step={step} onChange={(v) => setJob((j) => ({ ...j, pageWMm: M(v) }))} /></div>
        <div><div className="lbl">Height ({unit})</div><Num value={U(job.pageHMm)} min={1} max={U(5000)} step={step} onChange={(v) => setJob((j) => ({ ...j, pageHMm: M(v) }))} /></div>
      </div>
      <div style={{ display: 'flex', gap: 6, margin: '6px 0' }}>
        <button className="btn" onClick={props.onTemplate}>Template PDF…</button>
        {job.template && <button className="btn" onClick={() => setJob((j) => ({ ...j, template: '' }))}>Clear</button>}
      </div>
      <div className="hint">{job.template ? `Template: ${job.template.split(/[\\/]/).pop()} (page size follows it; page 2 = the back)` : 'No template (blank page).'}</div>
      <Check on={job.duplex} onChange={(v) => setJob((j) => ({ ...j, duplex: v }))}>Both sides (front + back)</Check>

      <div className="lbl">Fields</div>
      <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
        <Seg value={side} options={[['front', 'Front'], ['back', 'Back']]} onChange={(v) => { setSide(v); setSel(null) }} />
        <span className="hint">{side === 'back' && !job.duplex ? 'Switch on “Both sides” to print the back.' : ''}</span>
      </div>
      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4, margin: '8px 0' }}>
        <button className="btn" onClick={() => add(newField('text'))}>+ Text</button>
        <button className="btn" onClick={() => add(newField('number', d.kind === 'csv' ? '{seq}' : undefined))}>+ Number</button>
        <button className="btn" onClick={() => add(newField('qr', d.kind === 'csv' && cols[0] ? `{${cols[0]}}` : undefined))}>+ QR</button>
        <button className="btn" onClick={() => add(newField('barcode', d.kind === 'csv' && cols[0] ? `{${cols[0]}}` : undefined))}>+ Barcode</button>
        <button className="btn" onClick={() => add(newField('image', d.kind === 'csv' && cols[0] ? `{${cols[0]}}` : undefined))}>+ Image</button>
      </div>
      <div className="hint">Drag a field on the design — it snaps to the page centre and to other fields (Ctrl = place freely); drag the corner to resize. Click it and use the arrow keys: 1 mm, Shift 10 mm, Ctrl 0.1 mm.</div>
      {list.length === 0 && <div className="hint">No fields on the {side} yet — add a Text, Number, Image, QR or Barcode.</div>}
      {list.map((f, i) => (
        <div key={i} className="vdpfield" style={sel === i ? { borderColor: '#1e6b45', boxShadow: '0 0 0 1px #1e6b45' } : undefined}>
          <div className="vh" onClick={() => setSel(sel === i ? null : i)}>
            <b>{KIND_LABEL[f.kind]}</b>
            <span className="vt">{f.text || '—'}</span>
            <button className="btn" title={f.locked ? 'Unlock position' : 'Lock position (cannot be dragged)'} onClick={(e) => { e.stopPropagation(); patch(i, { locked: !f.locked }) }}>{f.locked ? '🔒' : '🔓'}</button>
            <button className="btn" title="Duplicate" onClick={(e) => { e.stopPropagation(); setList((l) => [...l.slice(0, i + 1), { ...f, x: f.x + 3, y: f.y + 3 }, ...l.slice(i + 1)]); setSel(i + 1) }}>⧉</button>
            <button className="btn" title="Remove" onClick={(e) => { e.stopPropagation(); setList((l) => l.filter((_, k) => k !== i)); setSel(null) }}>✕</button>
          </div>
          {sel === i && (
            <div className="vb">
              <div className="lbl">{f.kind === 'image' ? 'Photo name — a column, or a file name looked up in the photo folder' : 'Content — type text and {column} / {number} anywhere'}</div>
              {f.kind === 'text' ? (
                <textarea className="field" rows={2} value={f.text} onChange={(e) => patch(i, { text: e.target.value })} />
              ) : (
                <input className="field" value={f.text} onChange={(e) => patch(i, { text: e.target.value })} />
              )}
              <div className="chips">
                {(d.kind === 'csv' ? cols.map((c) => `{${c}}`) : []).concat(HELPERS).map((c) => <button key={c} className="chip" onClick={() => insert(i, c)}>{c}</button>)}
              </div>
              <div className="hint">{'{Name|upper}'} capitals · {'{Name|title}'} · {'{Amount|inr}'} ₹ 12,34,567 · {'{City|-}'} shows “-” when empty · {'{date:dd MMM yyyy}'}</div>
              <div className="grid2">
                <div><div className="lbl">X ({unit})</div><Num value={U(f.x)} min={-5000} step={step} onChange={(v) => patch(i, { x: M(v) })} /></div>
                <div><div className="lbl">Y ({unit})</div><Num value={U(f.y)} min={-5000} step={step} onChange={(v) => patch(i, { y: M(v) })} /></div>
                <div><div className="lbl">Width ({unit})</div><Num value={U(f.w)} min={0.1} step={step} onChange={(v) => patch(i, { w: M(v), manualSize: true })} /></div>
                <div><div className="lbl">Height ({unit})</div><Num value={U(f.h)} min={0.1} step={step} onChange={(v) => patch(i, { h: M(v), manualSize: true })} /></div>
              </div>
              <div style={{ display: 'flex', gap: 6, margin: '6px 0' }}>
                <button className="btn" title="Centre on the page, left to right" onClick={() => patch(i, { x: Math.round(((job.pageWMm - f.w) / 2) * 10) / 10 })}>Centre ↔</button>
                <button className="btn" title="Centre on the page, top to bottom" onClick={() => patch(i, { y: Math.round(((job.pageHMm - f.h) / 2) * 10) / 10 })}>Centre ↕</button>
              </div>
              {(f.kind === 'text' || f.kind === 'number') && (
                <>
                  <div className="grid2">
                    <div><div className="lbl">Size (pt)</div><Num value={f.size} min={1} max={500} step={0.5} onChange={(v) => patch(i, { size: v })} /></div>
                    <div>
                      <div className="lbl">Font</div>
                      <select className="combo" value={props.fonts.includes(f.font) ? f.font : '__custom__'} onChange={async (e) => {
                        if (e.target.value === '__browse__') {
                          const p = await props.onFontFile()
                          if (p) patch(i, { font: p })
                        } else if (e.target.value !== '__custom__') patch(i, { font: e.target.value })
                      }}>
                        {!props.fonts.includes(f.font) && <option value="__custom__">{f.font.split(/[\\/]/).pop()}</option>}
                        {(props.fonts.length ? props.fonts : ['Helvetica', 'Times', 'Courier']).map((n) => <option key={n}>{n}</option>)}
                        <option value="__browse__">Browse a font file…</option>
                      </select>
                    </div>
                  </div>
                  <Seg value={f.align} options={[['left', 'Left'], ['center', 'Centre'], ['right', 'Right']]} onChange={(v) => patch(i, { align: v })} />
                  <Seg value={f.valign} options={[['top', 'Top'], ['middle', 'Middle'], ['bottom', 'Bottom']]} onChange={(v) => patch(i, { valign: v })} />
                  <Check on={f.bold} onChange={(v) => patch(i, { bold: v })}>Bold</Check>
                  <Check on={f.italic} onChange={(v) => patch(i, { italic: v })}>Italic</Check>
                  <Check on={f.underline} onChange={(v) => patch(i, { underline: v })}>Underline</Check>
                  <div className="lbl">When the text is too long</div>
                  <Seg value={f.fit || 'auto'} options={[['auto', 'Auto'], ['shrink', 'Shrink'], ['wrap', 'Wrap'], ['none', 'Keep size']]} onChange={(v) => patch(i, { fit: v === 'auto' ? '' : v })} />
                  {(f.fit === 'shrink' || f.fit === 'wrap' || f.fit === '') && (
                    <div className="grid2">
                      <div><div className="lbl">Smallest size (pt)</div><Num value={f.minSize} min={1} max={200} step={0.5} onChange={(v) => patch(i, { minSize: v })} /></div>
                      <div><div className="lbl">Line height</div><Num value={f.lineheight} min={0.8} max={3} step={0.05} onChange={(v) => patch(i, { lineheight: v })} /></div>
                    </div>
                  )}
                  <div className="hint">Hindi, ₹ and accents print automatically (Nirmala UI / Segoe UI) — or pick a font.</div>
                </>
              )}
              {f.kind === 'qr' && (
                <>
                  <div className="lbl">Error correction</div>
                  <Seg value={f.level} options={[['L', 'L'], ['M', 'M'], ['Q', 'Q'], ['H', 'H']]} onChange={(v) => patch(i, { level: v })} />
                </>
              )}
              {f.kind === 'barcode' && (
                <>
                  <div className="lbl">Barcode type</div>
                  <select className="combo" value={f.symbology} onChange={(e) => patch(i, { symbology: e.target.value })}>
                    {SYMBOLOGY.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
                  </select>
                  <Check on={f.textBelow} onChange={(v) => patch(i, { textBelow: v })}>Print the number below</Check>
                </>
              )}
              {f.kind === 'image' && (
                <>
                  <div className="lbl">How the photo fills its box</div>
                  <Seg value={f.fit || 'cover'} options={[['cover', 'Fill (crop)'], ['contain', 'Fit inside'], ['stretch', 'Stretch']]} onChange={(v) => patch(i, { fit: v })} />
                  <div className="lbl">Shape</div>
                  <Seg value={f.shape} options={[['rect', 'Rectangle'], ['round', 'Rounded'], ['circle', 'Circle']]} onChange={(v) => patch(i, { shape: v })} />
                  <div className="hint">{job.imageDir ? `${props.photoCount} picture(s) in the photo folder.` : 'Choose the photo folder under “Photos” below.'}</div>
                </>
              )}
              {f.kind !== 'image' && (
                <div className="grid2">
                  <div>
                    <div className="lbl">Colour</div>
                    <div style={{ display: 'flex', gap: 4 }}>
                      <input className="field" value={f.color} onChange={(e) => patch(i, { color: e.target.value })} title="#rrggbb, or c,m,y,k (0–100) for a real CMYK colour. Black prints K only." />
                      <input type="color" value={/^#[0-9a-f]{6}$/i.test(f.color) ? f.color : '#000000'} onChange={(e) => patch(i, { color: e.target.value })} style={{ width: 34, height: 32, padding: 0, border: '1px solid #c4c4cb', borderRadius: 7, background: '#fff' }} />
                    </div>
                  </div>
                  <div><div className="lbl">Turn</div><Seg value={f.rotate} options={[[0, '0°'], [90, '90°'], [180, '180°'], [270, '270°']]} onChange={(v) => patch(i, { rotate: v })} /></div>
                </div>
              )}
            </div>
          )}
        </div>
      ))}

      <Expander title="Photos">
        <button className="btn tall wide" onClick={props.onPhotos}>Choose the photo folder…</button>
        <div className="hint">{job.imageDir ? `${job.imageDir} — ${props.photoCount} picture(s)` : 'Photos are found by name (a roll number, “Roll-101.jpg” …) in this folder, in any picture format. They are turned upright and resampled to the print size.'}</div>
        <div className="lbl">Photo quality (dpi)</div>
        <Num int value={job.imageDpi} min={72} max={1200} onChange={(v) => setJob((j) => ({ ...j, imageDpi: v }))} />
      </Expander>

      <Expander title="Several records on one sheet (labels, cards, tickets)">
        <Check on={sh.on} onChange={(v) => setSh({ on: v })}>Put many records on each sheet</Check>
        {sh.on && (
          <>
            <div className="lbl">Sheet</div>
            <select className="combo" value={SHEET_SIZES.find(([, w, h]) => w === sh.wMm && h === sh.hMm)?.[0] ?? ''} onChange={(e) => { const s = SHEET_SIZES.find(([n]) => n === e.target.value); if (s) setSh({ wMm: s[1], hMm: s[2] }) }}>
              <option value="">Custom</option>
              {SHEET_SIZES.map(([n]) => <option key={n}>{n}</option>)}
            </select>
            <div className="grid2">
              <div><div className="lbl">Sheet width ({unit})</div><Num value={U(sh.wMm)} min={10} max={U(3000)} step={step} onChange={(v) => setSh({ wMm: M(v) })} /></div>
              <div><div className="lbl">Sheet height ({unit})</div><Num value={U(sh.hMm)} min={10} max={U(3000)} step={step} onChange={(v) => setSh({ hMm: M(v) })} /></div>
              <div><div className="lbl">Columns (0 = auto)</div><Num int value={sh.cols} min={0} max={50} onChange={(v) => setSh({ cols: v })} /></div>
              <div><div className="lbl">Rows (0 = auto)</div><Num int value={sh.rows} min={0} max={50} onChange={(v) => setSh({ rows: v })} /></div>
              <div><div className="lbl">Margin ({unit})</div><Num value={U(sh.marginMm)} min={0} max={U(100)} step={step} onChange={(v) => setSh({ marginMm: M(v) })} /></div>
              <div />
              <div><div className="lbl">Gap across ({unit})</div><Num value={U(sh.gapXMm)} min={0} max={U(100)} step={step} onChange={(v) => setSh({ gapXMm: M(v) })} /></div>
              <div><div className="lbl">Gap down ({unit})</div><Num value={U(sh.gapYMm)} min={0} max={U(100)} step={step} onChange={(v) => setSh({ gapYMm: M(v) })} /></div>
            </div>
            <Check on={sh.marks} onChange={(v) => setSh({ marks: v })}>Crop marks</Check>
            <div className="hint">{grid.c} × {grid.r} = {grid.per} a sheet · {sheetCount} sheet page(s){job.duplex ? ' (the back sheet mirrors left/right)' : ''}. The page size above is the size of ONE card / label.</div>
          </>
        )}
      </Expander>

      <div className="lbl">Preview record</div>
      <div style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
        <button className="btn" onClick={() => setRec(Math.max(1, rec - 1))}>◀</button>
        <Num int value={rec} min={1} max={Math.max(1, total)} onChange={setRec} />
        <button className="btn" onClick={() => setRec(Math.min(Math.max(1, total), rec + 1))}>▶</button>
      </div>
      <Expander title="Export only records (reprints)">
        <div className="grid2">
          <div><div className="lbl">From</div><Num int value={job.recordFrom} min={1} max={1000000} onChange={(v) => setJob((j) => ({ ...j, recordFrom: v }))} /></div>
          <div><div className="lbl">To (0 = end)</div><Num int value={job.recordTo} min={0} max={1000000} onChange={(v) => setJob((j) => ({ ...j, recordTo: v }))} /></div>
        </div>
        <div className="lbl">Or pick records</div>
        <input className="field" placeholder="1-50, 75, 90-100" value={job.pick} onChange={(e) => setJob((j) => ({ ...j, pick: e.target.value }))} />
        <div className="hint">Reprint a damaged book without running the whole job — e.g. 101 to 150, or a list like 1-50, 75. A list replaces From / To.</div>
      </Expander>
      <div className="note" style={{ marginTop: 8 }}>
        {total} record(s) · {job.sheet.on ? `${sheetCount} sheet page(s)` : job.duplex ? `${total * 2} pages (front + back)` : `${total} page(s)`}
      </div>
      <button className="btn tall wide" style={{ marginTop: 8 }} title="Goes through every record without writing a PDF: names too long for their box, photos that are missing, barcodes that cannot be made, codes that repeat." onClick={props.onCheck}>Check all records</button>
    </>
  )
}
