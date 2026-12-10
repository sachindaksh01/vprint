import { useEffect, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { Num, Seg } from './ui'

interface PFile {
  path: string
  name: string
  pageCount: number
  range: string
}

type Op = 'merge' | 'commonBack' | 'repeatEach' | 'repeatFile' | 'reverse' | 'odd' | 'even' | 'order' | 'rotate' | 'split'

const OPS: [Op, string, string][] = [
  ['merge', 'Merge — files in order', 'merged'],
  ['commonBack', 'Common back behind every page', 'with_back'],
  ['repeatEach', 'Repeat each page × N', 'repeat_pages'],
  ['repeatFile', 'Repeat the whole file × N', 'repeat_file'],
  ['reverse', 'Reverse the order', 'reversed'],
  ['odd', 'Odd pages only (duplex pass 1)', 'odd'],
  ['even', 'Even pages only (duplex pass 2)', 'even'],
  ['order', 'Custom page order…', 'reordered'],
  ['rotate', 'Rotate pages…', 'rotated'],
  ['split', 'Split into parts of N pages', 'split'],
]

const HINT: Record<Op, string> = {
  merge: 'The files are joined in the order of the list. Each file can take a page range.',
  commonBack: 'The LAST file in the list is the back. One page = the same back behind all; many pages = they cycle.',
  repeatEach: 'Every page is printed N times in a row (1,1,2,2…).',
  repeatFile: 'The whole file is printed N times (1,2,3,1,2,3…).',
  reverse: 'Last page first.',
  odd: 'Pages 1, 3, 5… — print these first for a duplex pass.',
  even: 'Pages 2, 4, 6… — feed the paper back for the second pass.',
  order: 'Type the order you want. Examples:  5,1-3,9-end   ·   10-1 (backwards)',
  rotate: 'Turn the chosen pages. Nothing else about them changes.',
  split: 'Each part is saved beside the name you pick: name_part01.pdf, name_part02.pdf …',
}

export function PdfToolsView(props: { flash: (t: string) => void }) {
  const { flash } = props
  const [files, setFiles] = useState<PFile[]>([])
  const [op, setOp] = useState<Op>('merge')
  const [n, setN] = useState(2)
  const [backFirst, setBackFirst] = useState(false)
  const [order, setOrder] = useState('1-end')
  const [rotate, setRotate] = useState(180)
  const [which, setWhich] = useState('all')
  const [readout, setReadout] = useState('Add files to see the result here.')
  const [bad, setBad] = useState(false)
  const [busy, setBusy] = useState(false)

  const job = { files: files.map((f) => ({ path: f.path, range: f.range })), op, n, backFirst, order, rotate, rotateWhich: which }
  const key = JSON.stringify(job)

  useEffect(() => {
    if (files.length === 0) { setReadout('Add files to see the result here.'); setBad(false); return }
    let dead = false
    const t = setTimeout(async () => {
      try {
        const r = await invoke<{ pages: number; parts: number }>('pdftools_plan', { job })
        if (dead) return
        setBad(false)
        setReadout(op === 'split' ? `${r.pages} page(s) → ${r.parts} file(s) of ${n}` : `${r.pages} page(s) in the result`)
      } catch (e) {
        if (!dead) { setBad(true); setReadout(String(e)) }
      }
    }, 200)
    return () => { dead = true; clearTimeout(t) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const add = async () => {
    const p = await open({ multiple: true, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    const list = Array.isArray(p) ? p : typeof p === 'string' ? [p] : []
    const added: PFile[] = []
    for (const path of list) {
      try {
        const pageCount = await invoke<number>('pdftools_count', { path })
        added.push({ path, name: path.split(/[\\/]/).pop() ?? path, pageCount, range: '' })
      } catch (e) {
        flash(`${path.split(/[\\/]/).pop()}: ${String(e)}`)
      }
    }
    if (added.length) setFiles((f) => [...f, ...added])
  }
  const move = (i: number, d: number) => setFiles((f) => {
    const j = i + d
    if (j < 0 || j >= f.length) return f
    const c = [...f]
    ;[c[i], c[j]] = [c[j], c[i]]
    return c
  })
  const run = async () => {
    if (files.length === 0) return flash('Add the PDFs first.')
    const label = OPS.find((o) => o[0] === op)?.[2] ?? 'out'
    const base = files[0].name.replace(/\.pdf$/i, '')
    const out = await save({ defaultPath: `${base}_${label}.pdf`, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (!out) return
    setBusy(true)
    try {
      const r = await invoke<{ pages: number; files: string[] }>('pdftools_run', { job, outputPath: out })
      flash(r.files.length > 1 ? `Saved ${r.files.length} parts (${r.pages} pages) beside ${out}` : `Saved ${r.pages} page(s) → ${out}`)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="main pdftools" style={{ overflow: 'auto', padding: 24, display: 'block' }}>
      <div style={{ maxWidth: 760, margin: '0 auto' }}>
        <div className="note">
          <b>PDF Tools</b>
          <div>Merge, common backs, repeats, odd/even passes, custom order, rotate, split — the daily PDF surgery, press style. Pages are copied as they are: nothing is re-drawn.</div>
        </div>

        <div className="lbl">Files — in job order</div>
        <button className="btn tall" style={{ margin: '6px 0' }} onClick={add}>+ Add PDF files</button>
        {files.length === 0 && <div className="hint">No files yet — add the PDFs this job needs.</div>}
        {files.map((f, i) => (
          <div key={f.path + i} className="vdpfield" style={{ padding: '6px 8px', display: 'flex', alignItems: 'center', gap: 8 }}>
            <b style={{ width: 20, color: '#23617E' }}>{i + 1}</b>
            <span className="vt" style={{ flex: 1 }} title={f.path}>{f.name} <span className="hint">· {f.pageCount} page(s){op === 'commonBack' && i === files.length - 1 && files.length > 1 ? ' · BACK' : ''}</span></span>
            <input className="field" style={{ width: 120 }} placeholder="pages: 1-end" value={f.range} title="Pages to take, e.g. 5,1-3,9-end or 10-1 (backwards)" onChange={(e) => setFiles((l) => l.map((x, k) => (k === i ? { ...x, range: e.target.value } : x)))} />
            <button className="btn" title="Move up" onClick={() => move(i, -1)}>▲</button>
            <button className="btn" title="Move down" onClick={() => move(i, 1)}>▼</button>
            <button className="btn" title="Remove" onClick={() => setFiles((l) => l.filter((_, k) => k !== i))}>✕</button>
          </div>
        ))}

        <div className="lbl" style={{ marginTop: 12 }}>Operation</div>
        <select className="combo" value={op} onChange={(e) => setOp(e.target.value as Op)}>
          {OPS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
        </select>
        <div className="hint">{HINT[op]}</div>

        {op === 'commonBack' && (
          <Seg value={backFirst ? 'b' : 'a'} options={[['a', 'Back AFTER each front (F, B, F, B…)'], ['b', 'Back BEFORE each front (B, F, B, F…)']]} onChange={(v) => setBackFirst(v === 'b')} />
        )}
        {(op === 'repeatEach' || op === 'repeatFile' || op === 'split') && (
          <div style={{ maxWidth: 160 }}>
            <div className="lbl">N =</div>
            <Num int value={n} min={1} max={10000} onChange={setN} />
          </div>
        )}
        {op === 'order' && (
          <>
            <div className="lbl">Page order</div>
            <input className="field" value={order} onChange={(e) => setOrder(e.target.value)} />
          </>
        )}
        {op === 'rotate' && (
          <>
            <div className="lbl">Which pages</div>
            <Seg value={which} options={[['all', 'All'], ['odd', 'Odd'], ['even', 'Even']]} onChange={setWhich} />
            <div className="lbl">Turn by</div>
            <Seg value={rotate} options={[[90, '90°'], [180, '180°'], [270, '270°']]} onChange={setRotate} />
          </>
        )}

        <div className="note" style={{ marginTop: 12, color: bad ? '#b42318' : undefined }}>{readout}</div>
        <button className="btn primary tall wide" style={{ marginTop: 8 }} disabled={busy || files.length === 0 || bad} onClick={run}>{busy ? 'Working…' : 'Save PDF…'}</button>
      </div>
    </div>
  )
}
