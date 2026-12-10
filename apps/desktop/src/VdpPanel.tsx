import { useState } from 'react'
import { Check, Num, Seg, Expander } from './ui'

export interface VdpField {
  kind: 'text' | 'number' | 'qr' | 'barcode'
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
  rotate: number
  color: string
  level: string
  textBelow: boolean
}

export interface VdpJob {
  pageWMm: number
  pageHMm: number
  template: string
  duplex: boolean
  data: { kind: 'number' | 'csv'; start: number; step: number; count: number; pad: number; repeat: number; prefix: string; suffix: string; path: string }
  front: VdpField[]
  back: VdpField[]
  recordFrom: number
  recordTo: number
}

export const VDP_DEFAULT: VdpJob = {
  pageWMm: 148,
  pageHMm: 105,
  template: '',
  duplex: false,
  data: { kind: 'number', start: 1, step: 1, count: 100, pad: 4, repeat: 1, prefix: '', suffix: '', path: '' },
  front: [],
  back: [],
  recordFrom: 1,
  recordTo: 0,
}

export function newField(kind: VdpField['kind'], text?: string): VdpField {
  const base: VdpField = {
    kind, name: '', x: 10, y: 10, w: 50, h: 10, text: text ?? '', font: 'Helvetica', bold: false, italic: false, underline: false,
    size: 14, align: 'left', valign: 'middle', fit: 'shrink', minSize: 6, rotate: 0, color: '#000000', level: 'M', textBelow: true,
  }
  if (kind === 'number') return { ...base, text: text ?? '{number}', name: 'Number', bold: true, size: 16 }
  if (kind === 'qr') return { ...base, text: text ?? '{number}', name: 'QR', w: 22, h: 22 }
  if (kind === 'barcode') return { ...base, text: text ?? '{number}', name: 'Barcode', w: 50, h: 14 }
  return { ...base, name: text ? text.replace(/[{}]/g, '') : 'Text', text: text ?? 'Your text' }
}

const KIND_LABEL: Record<VdpField['kind'], string> = { text: 'Text', number: 'Number', qr: 'QR', barcode: 'Barcode' }

export function VdpPanel(props: {
  job: VdpJob
  setJob: (f: (j: VdpJob) => VdpJob) => void
  rec: number
  setRec: (n: number) => void
  total: number
  cols: string[]
  csvRows: number
  onCsv: () => void
  onTemplate: () => void
  onCheck: () => void
  unit: string
  U: (mm: number) => number
  M: (v: number) => number
  step: number
}) {
  const { job, setJob, rec, setRec, total, cols, csvRows, unit, U, M, step } = props
  const [side, setSide] = useState<'front' | 'back'>('front')
  const [open, setOpen] = useState<number | null>(null)
  const list = job[side]
  const setList = (f: (l: VdpField[]) => VdpField[]) => setJob((j) => ({ ...j, [side]: f(j[side]) }))
  const add = (f: VdpField) => {
    setList((l) => [...l, f])
    setOpen(list.length)
  }
  const patch = (i: number, p: Partial<VdpField>) => setList((l) => l.map((f, k) => (k === i ? { ...f, ...p } : f)))
  const d = job.data

  return (
    <>
      <div className="note">
        <b>VDP — Variable Data Printing</b>
        <div>Numbering or a data file (CSV), with live QR, barcode and text — one record per page.</div>
      </div>

      <div className="lbl">Data source</div>
      <Seg value={d.kind} options={[['number', 'Numbering'], ['csv', 'Data file']]} onChange={(v) => setJob((j) => ({ ...j, data: { ...j.data, kind: v } }))} />
      {d.kind === 'number' ? (
        <>
          <div className="grid2">
            <div><div className="lbl">Start</div><Num int value={d.start} min={0} max={100000000} onChange={(v) => setJob((j) => ({ ...j, data: { ...j.data, start: v } }))} /></div>
            <div><div className="lbl">Count</div><Num int value={d.count} min={1} max={200000} onChange={(v) => setJob((j) => ({ ...j, data: { ...j.data, count: v } }))} /></div>
            <div><div className="lbl">Digits (pad)</div><Num int value={d.pad} min={0} max={12} onChange={(v) => setJob((j) => ({ ...j, data: { ...j.data, pad: v } }))} /></div>
            <div><div className="lbl">Step</div><Num int value={d.step} min={1} max={100000} onChange={(v) => setJob((j) => ({ ...j, data: { ...j.data, step: v } }))} /></div>
            <div><div className="lbl">Prefix</div><input className="field" value={d.prefix} onChange={(e) => setJob((j) => ({ ...j, data: { ...j.data, prefix: e.target.value } }))} /></div>
            <div><div className="lbl">Suffix</div><input className="field" value={d.suffix} onChange={(e) => setJob((j) => ({ ...j, data: { ...j.data, suffix: e.target.value } }))} /></div>
          </div>
        </>
      ) : (
        <>
          <button className="btn tall wide" style={{ margin: '6px 0' }} onClick={props.onCsv}>Choose CSV file…</button>
          <div className="hint">{d.path ? `${d.path.split(/[\\/]/).pop()} — ${csvRows} row(s), columns: ${cols.join(', ')}` : 'No file chosen. (Excel: save it as CSV first.)'}</div>
          {cols.length > 0 && (
            <>
              <div className="lbl">Place a column on the design — one click:</div>
              <div className="chips">
                {cols.map((c) => <button key={c} className="chip" onClick={() => add(newField('text', `{${c.toLowerCase()}}`))}>{c}</button>)}
              </div>
            </>
          )}
        </>
      )}
      <div className="lbl">Copies of each record</div>
      <Num int value={d.repeat} min={1} max={100} onChange={(v) => setJob((j) => ({ ...j, data: { ...j.data, repeat: v } }))} />
      <div className="hint">Every record prints this many times in a row — bill-book style (1,1,2,2…).</div>

      <div className="lbl">Page</div>
      <div className="grid2">
        <div><div className="lbl">Width ({unit})</div><Num value={U(job.pageWMm)} min={1} max={U(5000)} step={step} onChange={(v) => setJob((j) => ({ ...j, pageWMm: M(v) }))} /></div>
        <div><div className="lbl">Height ({unit})</div><Num value={U(job.pageHMm)} min={1} max={U(5000)} step={step} onChange={(v) => setJob((j) => ({ ...j, pageHMm: M(v) }))} /></div>
      </div>
      <div style={{ display: 'flex', gap: 6, margin: '6px 0' }}>
        <button className="btn" onClick={props.onTemplate}>Template PDF…</button>
        {job.template && <button className="btn" onClick={() => setJob((j) => ({ ...j, template: '' }))}>Clear</button>}
      </div>
      <div className="hint">{job.template ? `Template: ${job.template.split(/[\\/]/).pop()} (page size follows it)` : 'No template (blank page).'}</div>
      <Check on={job.duplex} onChange={(v) => setJob((j) => ({ ...j, duplex: v }))}>Both sides (front + back)</Check>

      <div className="lbl">Fields</div>
      <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
        <Seg value={side} options={[['front', 'Front'], ['back', 'Back']]} onChange={(v) => { setSide(v); setOpen(null) }} />
        <span className="hint">{side === 'back' && !job.duplex ? 'Switch on “Both sides” to print the back.' : ''}</span>
      </div>
      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4, margin: '8px 0' }}>
        <button className="btn" onClick={() => add(newField('text'))}>+ Text</button>
        <button className="btn" onClick={() => add(newField('number'))}>+ Number</button>
        <button className="btn" onClick={() => add(newField('qr'))}>+ QR</button>
        <button className="btn" onClick={() => add(newField('barcode'))}>+ Barcode</button>
        <button className="btn" disabled title="Pictures per record are not built yet">+ Image</button>
      </div>
      {list.length === 0 && <div className="hint">No fields on the {side} yet — add a Text, Number, QR or Barcode.</div>}
      {list.map((f, i) => (
        <div key={i} className="vdpfield">
          <div className="vh" onClick={() => setOpen(open === i ? null : i)}>
            <b>{KIND_LABEL[f.kind]}</b>
            <span className="vt">{f.text || '—'}</span>
            <button className="btn" title="Remove" onClick={(e) => { e.stopPropagation(); setList((l) => l.filter((_, k) => k !== i)); setOpen(null) }}>✕</button>
          </div>
          {open === i && (
            <div className="vb">
              <div className="lbl">Content — use {'{column}'} or {'{number}'}</div>
              {f.kind === 'text' ? (
                <textarea className="field" rows={2} value={f.text} onChange={(e) => patch(i, { text: e.target.value })} />
              ) : (
                <input className="field" value={f.text} onChange={(e) => patch(i, { text: e.target.value })} />
              )}
              <div className="grid2">
                <div><div className="lbl">X ({unit})</div><Num value={U(f.x)} min={-5000} step={step} onChange={(v) => patch(i, { x: M(v) })} /></div>
                <div><div className="lbl">Y ({unit})</div><Num value={U(f.y)} min={-5000} step={step} onChange={(v) => patch(i, { y: M(v) })} /></div>
                <div><div className="lbl">Width ({unit})</div><Num value={U(f.w)} min={0.1} step={step} onChange={(v) => patch(i, { w: M(v) })} /></div>
                <div><div className="lbl">Height ({unit})</div><Num value={U(f.h)} min={0.1} step={step} onChange={(v) => patch(i, { h: M(v) })} /></div>
              </div>
              {(f.kind === 'text' || f.kind === 'number') && (
                <>
                  <div className="grid2">
                    <div><div className="lbl">Size (pt)</div><Num value={f.size} min={1} max={500} step={0.5} onChange={(v) => patch(i, { size: v })} /></div>
                    <div>
                      <div className="lbl">Font</div>
                      <select className="combo" value={f.font} onChange={(e) => patch(i, { font: e.target.value })}>
                        <option>Helvetica</option>
                        <option>Times</option>
                        <option>Courier</option>
                      </select>
                    </div>
                  </div>
                  <Seg value={f.align} options={[['left', 'Left'], ['center', 'Centre'], ['right', 'Right']]} onChange={(v) => patch(i, { align: v })} />
                  <Seg value={f.valign} options={[['top', 'Top'], ['middle', 'Middle'], ['bottom', 'Bottom']]} onChange={(v) => patch(i, { valign: v })} />
                  <Check on={f.bold} onChange={(v) => patch(i, { bold: v })}>Bold</Check>
                  <Check on={f.italic} onChange={(v) => patch(i, { italic: v })}>Italic</Check>
                  <Check on={f.underline} onChange={(v) => patch(i, { underline: v })}>Underline</Check>
                  <Check on={f.fit === 'shrink'} onChange={(v) => patch(i, { fit: v ? 'shrink' : '' })}>Shrink long text to fit</Check>
                  {f.fit === 'shrink' && (
                    <>
                      <div className="lbl">Smallest size (pt)</div>
                      <Num value={f.minSize} min={1} max={200} step={0.5} onChange={(v) => patch(i, { minSize: v })} />
                    </>
                  )}
                </>
              )}
              {f.kind === 'qr' && (
                <>
                  <div className="lbl">Error correction</div>
                  <Seg value={f.level} options={[['L', 'L'], ['M', 'M'], ['Q', 'Q'], ['H', 'H']]} onChange={(v) => patch(i, { level: v })} />
                </>
              )}
              {f.kind === 'barcode' && <Check on={f.textBelow} onChange={(v) => patch(i, { textBelow: v })}>Print the number below</Check>}
              <div className="grid2">
                <div><div className="lbl">Colour</div><input className="field" value={f.color} onChange={(e) => patch(i, { color: e.target.value })} /></div>
                <div><div className="lbl">Turn</div><Seg value={f.rotate} options={[[0, '0°'], [90, '90°'], [180, '180°'], [270, '270°']]} onChange={(v) => patch(i, { rotate: v })} /></div>
              </div>
            </div>
          )}
        </div>
      ))}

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
        <div className="hint">Reprint a damaged book without running the whole job — e.g. 101 to 150.</div>
      </Expander>
      <div className="note" style={{ marginTop: 8 }}>
        {total} record(s) · {job.duplex ? `${total * 2} pages (front + back)` : `${total} page(s)`}
      </div>
      <button className="btn tall wide" style={{ marginTop: 8 }} onClick={props.onCheck}>Check all records</button>
    </>
  )
}
