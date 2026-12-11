import { useEffect, useMemo, useRef, useState } from 'react'
import { useCommands } from './keys'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import * as pdfjs from 'pdfjs-dist'
import { PDFJS_OPTIONS } from './pdfjsOptions'
import { Card, Num, Seg } from './ui'

interface PFile {
  id: number
  path: string
  name: string
  pageCount: number
  range: string
}

type Op = 'merge' | 'commonBack' | 'repeatEach' | 'repeatFile' | 'reverse' | 'odd' | 'even' | 'order' | 'delete' | 'blank' | 'rotate' | 'split'
type Pick = [number, number, number, boolean]

const OPS: { v: Op; label: string; sub: string; out: string; icon: string }[] = [
  { v: 'merge', label: 'Merge', sub: 'files in order', out: 'merged', icon: '⧉' },
  { v: 'commonBack', label: 'Common back', sub: 'back behind each', out: 'with_back', icon: '⇄' },
  { v: 'repeatEach', label: 'Repeat page', sub: 'each page × N', out: 'repeat_pages', icon: '▤' },
  { v: 'repeatFile', label: 'Repeat file', sub: 'whole file × N', out: 'repeat_file', icon: '⟳' },
  { v: 'reverse', label: 'Reverse', sub: 'last page first', out: 'reversed', icon: '⇅' },
  { v: 'odd', label: 'Odd pages', sub: 'duplex pass 1', out: 'odd', icon: '①' },
  { v: 'even', label: 'Even pages', sub: 'duplex pass 2', out: 'even', icon: '②' },
  { v: 'order', label: 'Custom order', sub: '5,1-3,9-end', out: 'reordered', icon: '⇋' },
  { v: 'delete', label: 'Delete pages', sub: 'remove pages', out: 'trimmed', icon: '✂' },
  { v: 'blank', label: 'Blank pages', sub: 'insert every N', out: 'with_blanks', icon: '▯' },
  { v: 'rotate', label: 'Rotate', sub: 'all / odd / even', out: 'rotated', icon: '↻' },
  { v: 'split', label: 'Split', sub: 'parts of N pages', out: 'split', icon: '⎘' },
]

const HINT: Record<Op, string> = {
  merge: 'Files are joined in list order. Give each file its own page range if you need only part of it.',
  commonBack: 'The LAST file is the back. One page = the same back behind every front; several pages cycle.',
  repeatEach: 'Every page is printed N times in a row (1,1,2,2…).',
  repeatFile: 'The whole file is printed N times (1,2,3,1,2,3…).',
  reverse: 'The order is turned around — last page first.',
  odd: 'Pages 1, 3, 5… — print these first for a duplex job.',
  even: 'Pages 2, 4, 6… — feed the paper back for the second pass.',
  order: 'Type the order you want, like  5,1-3,9-end  or  10-1  (backwards).',
  delete: 'Type the pages to throw away, like  2,5-7. They are counted over all the files together.',
  blank: 'An empty page, the size of the page before it, goes in after every N pages — for tab sheets or duplex fill.',
  rotate: 'Turn the chosen pages. Nothing else about them changes.',
  split: 'Each part is saved beside the name you pick: name_part01.pdf, name_part02.pdf …',
}

const TONES = ['#c2410c', '#23617E', '#4d7c0f', '#7e22ce', '#b45309', '#0e7490', '#be123c', '#4338ca']

export function PdfToolsView(props: { flash: (t: string) => void }) {
  const { flash } = props
  const [files, setFiles] = useState<PFile[]>([])
  const [op, setOp] = useState<Op>('merge')
  const [n, setN] = useState(2)
  const [backFirst, setBackFirst] = useState(false)
  const [order, setOrder] = useState('1-end')
  const [rotate, setRotate] = useState(180)
  const [which, setWhich] = useState('all')
  const [plan, setPlan] = useState<{ pages: number; parts: number; picks: Pick[] } | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [thumbs, setThumbs] = useState<Record<string, string>>({})
  const [dragOver, setDragOver] = useState<number | null>(null)
  const docs = useRef(new Map<string, Promise<pdfjs.PDFDocumentProxy>>())
  const queued = useRef(new Set<string>())
  const nextId = useRef(1)
  const dragId = useRef<number | null>(null)

  const job = useMemo(
    () => ({ files: files.map((f) => ({ path: f.path, range: f.range })), op, n, backFirst, order, rotate, rotateWhich: which }),
    [files, op, n, backFirst, order, rotate, which],
  )

  // the result, worked out by the engine
  useEffect(() => {
    if (files.length === 0) { setPlan(null); setError(''); return }
    let dead = false
    const t = setTimeout(async () => {
      try {
        const r = await invoke<{ pages: number; parts: number; picks: Pick[] }>('pdftools_plan', { job })
        if (!dead) { setPlan(r); setError('') }
      } catch (e) {
        if (!dead) { setPlan(null); setError(String(e)) }
      }
    }, 180)
    return () => { dead = true; clearTimeout(t) }
  }, [files.length, job])

  const loadDoc = (path: string) => {
    let p = docs.current.get(path)
    if (!p) {
      p = invoke<ArrayBuffer>('read_pdf_bytes', { path }).then((b) => pdfjs.getDocument({ data: new Uint8Array(b), ...PDFJS_OPTIONS }).promise)
      docs.current.set(path, p)
    }
    return p
  }

  const thumb = async (path: string, page: number) => {
    const key = `${path}|${page}`
    if (queued.current.has(key)) return
    queued.current.add(key)
    try {
      const doc = await loadDoc(path)
      const pg = await doc.getPage(page + 1)
      const base = pg.getViewport({ scale: 1 })
      const vp = pg.getViewport({ scale: 150 / Math.max(base.width, base.height) })
      const c = document.createElement('canvas')
      c.width = Math.ceil(vp.width)
      c.height = Math.ceil(vp.height)
      await pg.render({ canvasContext: c.getContext('2d')!, viewport: vp, canvas: c }).promise
      setThumbs((t) => ({ ...t, [key]: c.toDataURL('image/jpeg', 0.8) }))
    } catch {
      queued.current.delete(key)
    }
  }

  // thumbnails for the files and for the result, one after the other
  useEffect(() => {
    const want: [string, number][] = files.map((f) => [f.path, 0])
    for (const [fi, pi, , blank] of plan?.picks ?? []) if (!blank && files[fi]) want.push([files[fi].path, pi])
    let dead = false
    ;(async () => {
      for (const [p, i] of want) {
        if (dead) return
        await thumb(p, i)
      }
    })()
    return () => { dead = true }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [plan, files])

  const addPaths = async (list: string[]) => {
    const added: PFile[] = []
    for (const path of list) {
      try {
        const pageCount = await invoke<number>('pdftools_count', { path })
        added.push({ id: nextId.current++, path, name: path.split(/[\\/]/).pop() ?? path, pageCount, range: '' })
      } catch (e) {
        flash(`${path.split(/[\\/]/).pop()}: ${String(e)}`)
      }
    }
    if (added.length) setFiles((f) => [...f, ...added])
  }
  const add = async () => {
    try {
      const p = await open({ multiple: true, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
      await addPaths(Array.isArray(p) ? p : typeof p === 'string' ? [p] : [])
    } catch (e) {
      flash(`Could not open the file dialog: ${String(e)}`)
    }
  }
  const move = (i: number, d: number) => setFiles((f) => {
    const j = i + d
    if (j < 0 || j >= f.length) return f
    const c = [...f]
    ;[c[i], c[j]] = [c[j], c[i]]
    return c
  })
  const dropOn = (to: number) => {
    const from = files.findIndex((f) => f.id === dragId.current)
    dragId.current = null
    setDragOver(null)
    if (from < 0 || from === to) return
    setFiles((f) => {
      const c = [...f]
      const [m] = c.splice(from, 1)
      c.splice(to, 0, m)
      return c
    })
  }

  const run = async () => {
    if (files.length === 0) return flash('Add the PDFs first.')
    const o = OPS.find((x) => x.v === op)!
    const base = files[0].name.replace(/\.pdf$/i, '')
    const out = await save({ defaultPath: `${base}_${o.out}.pdf`, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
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

  const readout = error
    ? error
    : !plan
      ? 'Add files to see the result here.'
      : op === 'split'
        ? `${plan.pages} page(s) → ${plan.parts} file(s) of ${n}`
        : `${plan.pages} page(s) in the result`
  const total = files.reduce((a, f) => a + f.pageCount, 0)

  useCommands({
    'pdf.add': () => { void add() },
    'pdf.run': () => { if (!busy && files.length && !error && plan) void run() },
    'pdf.clear': () => { if (!busy) setFiles([]) },
  }, 1)

  return (
    <div className="main pdftools">
      <div className="left">
        <Card title="Files" help="The PDFs this job works on, in job order.">
          <button className="btn tall wide" onClick={add}>+ Add PDF files</button>
          <div className="hint" style={{ marginTop: 6 }}>{files.length ? `${files.length} file(s) · ${total} page(s) in all` : 'Nothing added yet.'}</div>
        </Card>

        <Card title="Operation" help="What to do with the pages.">
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 6 }}>
            {OPS.map((o) => (
              <button
                key={o.v}
                className={`btn pt-op${op === o.v ? ' on' : ''}`}
                onClick={() => setOp(o.v)}
                title={o.sub}
                style={{ display: 'flex', alignItems: 'center', gap: 7, textAlign: 'left', padding: '5px 7px', height: 38, minWidth: 0, overflow: 'hidden', ...(op === o.v ? { background: '#c2410c', color: '#fff', borderColor: '#c2410c' } : {}) }}
              >
                <span style={{ fontSize: 14, width: 18, flex: 'none', textAlign: 'center', opacity: 0.9 }}>{o.icon}</span>
                <span style={{ display: 'grid', lineHeight: 1.2, minWidth: 0 }}>
                  <b style={{ fontSize: 11, fontWeight: 600, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>{o.label}</b>
                  <span style={{ fontSize: 9.5, opacity: 0.75, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>{o.sub}</span>
                </span>
              </button>
            ))}
          </div>
          <div className="hint" style={{ marginTop: 8 }}>{HINT[op]}</div>
        </Card>

        {(op === 'commonBack' || op === 'repeatEach' || op === 'repeatFile' || op === 'split' || op === 'blank' || op === 'order' || op === 'delete' || op === 'rotate') && (
          <Card title="Options">
            {op === 'commonBack' && (
              <Seg value={backFirst ? 'b' : 'a'} options={[['a', 'Back AFTER front'], ['b', 'Back BEFORE front']]} onChange={(v) => setBackFirst(v === 'b')} />
            )}
            {(op === 'repeatEach' || op === 'repeatFile' || op === 'split' || op === 'blank') && (
              <>
                <div className="lbl">{op === 'split' ? 'Pages per part' : op === 'blank' ? 'Blank page after every … pages' : 'Times (N)'}</div>
                <Num int value={n} min={1} max={10000} onChange={setN} />
              </>
            )}
            {(op === 'order' || op === 'delete') && (
              <>
                <div className="lbl">{op === 'order' ? 'Page order' : 'Pages to delete'}</div>
                <input className="field" value={order} placeholder={op === 'order' ? '5,1-3,9-end' : '2,5-7'} onChange={(e) => setOrder(e.target.value)} />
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
          </Card>
        )}

        <div className="note" style={{ margin: '4px 0 8px', color: error ? '#b42318' : undefined }}>{readout}</div>
        <button className="btn primary tall wide" disabled={busy || files.length === 0 || !!error || !plan} onClick={run}>{busy ? 'Working…' : op === 'split' ? 'Save parts…' : 'Save PDF…'}</button>
      </div>

      <div className="right">
        <div className="canvas empty-bg" style={{ overflow: 'auto', display: 'block', position: 'relative' }}>
          {files.length === 0 ? (
            <div style={{ minHeight: '100%', display: 'grid', placeItems: 'center', padding: 24, boxSizing: 'border-box' }}>
            <div className="welcome" style={{ margin: 0 }}>
              <div className="whead">
                <div className="wtile"><svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#fff" strokeWidth="1.7"><path d="M6 3h8l5 5v13H6z" /><path d="M14 3v5h5" /></svg></div>
                <div>
                  <div className="wt1">PDF Tools — the daily PDF surgery</div>
                  <div className="wt2">Merge, common backs, repeats, odd/even, order, delete, blanks, rotate, split — with a live look at the result.</div>
                </div>
              </div>
              <div className="wdrop" onClick={add}>
                <svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#c2410c" strokeWidth="1.5" strokeLinejoin="round"><path d="M6 3h8l5 5v13H6z" /><path d="M14 3v5h5" /></svg>
                <div className="dt">Add the PDFs for this job</div>
                <button className="wopen" onClick={(e) => { e.stopPropagation(); add() }}>+ Add PDF files</button>
              </div>
              <div className="wsteps">
                {['Add the PDFs — in job order', 'Pick the operation and its options', 'Check the preview, then Save — the originals never change'].map((t, i) => <div key={t} className="wstep"><span>{i + 1}</span>{t}</div>)}
              </div>
            </div>
            </div>
          ) : (
            <div style={{ width: '100%', padding: 16, boxSizing: 'border-box' }}>
              <div className="lbl" style={{ marginBottom: 6 }}>Files — drag to reorder</div>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 10 }}>
                {files.map((f, i) => {
                  const tone = TONES[i % TONES.length]
                  const img = thumbs[`${f.path}|0`]
                  return (
                    <div
                      key={f.id}
                      draggable
                      onDragStart={() => { dragId.current = f.id }}
                      onDragOver={(e) => { e.preventDefault(); setDragOver(i) }}
                      onDragLeave={() => setDragOver(null)}
                      onDrop={() => dropOn(i)}
                      style={{ width: 236, display: 'flex', gap: 10, padding: 8, fontSize: 11, background: '#fff', border: `1px solid ${dragOver === i ? tone : '#e7d9cf'}`, borderLeft: `4px solid ${tone}`, borderRadius: 8, boxShadow: dragOver === i ? `0 0 0 2px ${tone}33` : 'none', cursor: 'grab' }}
                    >
                      <div style={{ width: 64, height: 84, background: '#f4efe9', borderRadius: 4, display: 'grid', placeItems: 'center', overflow: 'hidden', flex: 'none' }}>
                        {img ? <img src={img} alt="" style={{ maxWidth: '100%', maxHeight: '100%' }} /> : <span className="hint">…</span>}
                      </div>
                      <div style={{ flex: 1, minWidth: 0, display: 'grid', gap: 4, alignContent: 'start' }}>
                        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                          <b style={{ color: tone }}>{i + 1}</b>
                          <span style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', fontWeight: 600, fontSize: 11.5 }} title={f.path}>{f.name}</span>
                        </div>
                        <div className="hint">{f.pageCount} page(s){op === 'commonBack' && i === files.length - 1 && files.length > 1 ? ' · BACK file' : ''}</div>
                        <input className="field" placeholder="pages: 1-end" value={f.range} title="Pages to take, e.g. 5,1-3,9-end or 10-1 (backwards)" onChange={(e) => setFiles((l) => l.map((x) => (x.id === f.id ? { ...x, range: e.target.value } : x)))} />
                        <div style={{ display: 'flex', gap: 4 }}>
                          <button className="btn" title="Earlier" onClick={() => move(i, -1)}>◀</button>
                          <button className="btn" title="Later" onClick={() => move(i, 1)}>▶</button>
                          <button className="btn" title="Remove" onClick={() => setFiles((l) => l.filter((x) => x.id !== f.id))}>✕</button>
                        </div>
                      </div>
                    </div>
                  )
                })}
                <button className="btn" style={{ width: 120, minHeight: 100 }} onClick={add}>+ Add</button>
              </div>

              <div className="lbl" style={{ margin: '16px 0 6px' }}>
                Result — {plan ? `${plan.pages} page(s)${op === 'split' ? ` in ${plan.parts} file(s)` : ''}` : error ? 'cannot be built' : '…'}
                {plan && plan.pages > plan.picks.length ? ` · showing the first ${plan.picks.length}` : ''}
              </div>
              {error && <div className="note" style={{ color: '#b42318' }}>{error}</div>}
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                {(plan?.picks ?? []).map(([fi, pi, rot, blank], k) => {
                  const f = files[fi]
                  if (!f) return null
                  const tone = TONES[fi % TONES.length]
                  const img = thumbs[`${f.path}|${pi}`]
                  const part = op === 'split' ? Math.floor(k / Math.max(1, n)) : 0
                  const cut = op === 'split' && k > 0 && k % Math.max(1, n) === 0
                  return (
                    <div key={k} style={{ width: 88, marginLeft: cut ? 14 : 0, textAlign: 'center' }}>
                      <div style={{ height: 120, background: blank ? '#fff' : '#f4efe9', border: `1px solid ${blank ? '#d6c7ba' : '#e7d9cf'}`, borderBottom: `3px solid ${tone}`, borderRadius: 4, display: 'grid', placeItems: 'center', overflow: 'hidden', position: 'relative' }}>
                        {blank ? <span className="hint">blank</span> : img ? <img src={img} alt="" style={{ maxWidth: rot % 180 ? 110 : '100%', maxHeight: rot % 180 ? 84 : '100%', transform: `rotate(${rot}deg)` }} /> : <span className="hint">…</span>}
                        {op === 'split' && <span style={{ position: 'absolute', top: 2, right: 3, fontSize: 9, color: '#fff', background: '#23617E', borderRadius: 3, padding: '0 3px' }}>part {part + 1}</span>}
                      </div>
                      <div className="hint" style={{ fontSize: 9.5, marginTop: 2 }}>{k + 1} · <span style={{ color: tone }}>{f.name.slice(0, 8)}</span> p{pi + 1}</div>
                    </div>
                  )
                })}
              </div>
            </div>
          )}
        </div>
        <div className="status"><div className="txt">{files.length} file(s)  ·  {readout}</div></div>
      </div>
    </div>
  )
}
