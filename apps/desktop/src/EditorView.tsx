import { useCallback, useEffect, useRef, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { Card, Expander, Num, Seg } from './ui'

/** PDF Editor — Vprint's screen on PdfCraft's engine (MIT OR Apache-2.0, github.com/storytold/pdfcraft). */

type Rect = [number, number, number, number]
type Tool = 'select' | 'text' | 'image' | 'box' | 'whiteout'
interface Obj { key: string; kind: 'added' | 'image' | 'text'; index: number; rect: Rect; text: string | null; type: string }
interface DocState { doc: number; name: string; pages: number; dirty: boolean; undo: string | null; redo: string | null; path: string }
interface Reply { data: Record<string, unknown>; image: string | null }

const call = (tool: string, args: Record<string, unknown> = {}) => invoke<Reply>('editor_call', { tool, args })
const FONTS = ['helvetica', 'times', 'courier'] as const
const rectOf = (v: unknown): Rect | null => (Array.isArray(v) && v.length >= 4 ? [Number(v[0]), Number(v[1]), Number(v[2]), Number(v[3])] : null)


export function EditorView(props: { flash: (t: string) => void }) {
  const { flash } = props
  const [engine, setEngine] = useState<boolean | null>(null)
  const [ds, setDs] = useState<DocState | null>(null)
  const [page, setPage] = useState(1)
  const [zoom, setZoom] = useState(1.25)
  const [img, setImg] = useState<{ url: string; w: number; h: number } | null>(null)
  const [objs, setObjs] = useState<Obj[]>([])
  const [sel, setSel] = useState<string | null>(null)
  const [tool, setTool] = useState<Tool>('select')
  const [busy, setBusy] = useState(false)
  const [hits, setHits] = useState<Rect[]>([])
  const [drag, setDrag] = useState<{ mode: 'draw' | 'move' | 'size'; x0: number; y0: number; x1: number; y1: number; key?: string } | null>(null)
  const stage = useRef<HTMLDivElement>(null)
  const wrap = useRef<HTMLDivElement>(null)

  // tool options
  const [txt, setTxt] = useState('Type here')
  const [size, setSize] = useState(14)
  const [font, setFont] = useState<(typeof FONTS)[number]>('helvetica')
  const [color, setColor] = useState('#000000')
  const [bold, setBold] = useState(false)
  const [italic, setItalic] = useState(false)
  const [imgPath, setImgPath] = useState('')
  const [boxFill, setBoxFill] = useState('#fde68a')
  const [boxLine, setBoxLine] = useState('#c2410c')
  const [draft, setDraft] = useState('')
  // marks & find
  const [hf, setHf] = useState({ header_left: '', header_center: '', header_right: '', footer_left: '', footer_center: '<<1 of n>>', footer_right: '', font_size: 10 })
  const [wm, setWm] = useState({ text: 'DRAFT', font_size: 72, opacity: 0.2, rotation: 45, behind: false })
  const [bg, setBg] = useState('#fffbe6')
  const [q, setQ] = useState('')
  const [rep, setRep] = useState('')
  const [pw, setPw] = useState('')
  const [fields, setFields] = useState<{ name: string; kind: string; value: unknown }[]>([])
  const [fv, setFv] = useState<Record<string, string | boolean>>({})

  useEffect(() => { invoke<{ available: boolean }>('editor_status').then((s) => setEngine(s.available)).catch(() => setEngine(false)) }, [])

  const readState = (d: Record<string, unknown>, fallback?: DocState | null): DocState | null => {
    const m = (d.document as Record<string, unknown>) ?? d
    if (typeof m.doc !== 'number') return fallback ?? null
    return { doc: m.doc as number, name: String(m.name ?? ''), pages: Number(m.pages ?? 1), dirty: !!m.dirty, undo: (m.undo as string) ?? null, redo: (m.redo as string) ?? null, path: String(m.path ?? '') }
  }

  const draw = useCallback(async (d: DocState, p: number, z: number) => {
    const r = await call('page_render', { doc: d.doc, page: p, dpi: Math.round(72 * z) })
    if (!r.image) return
    const url = `data:image/png;base64,${r.image}`
    const probe = new Image()
    await new Promise<void>((ok) => { probe.onload = () => ok(); probe.src = url })
    setImg({ url, w: probe.naturalWidth, h: probe.naturalHeight })
    const list: Obj[] = []
    try {
      const o = await call('object_list', { doc: d.doc, page: p })
      for (const x of (o.data.objects as Record<string, unknown>[]) ?? []) {
        const rc = rectOf(x.rect)
        if (rc) list.push({ key: `${x.kind}:${x.index}`, kind: x.kind as Obj['kind'], index: Number(x.index), rect: rc, text: (x.text as string) ?? null, type: String(x.type) })
      }
    } catch { /* overlay is optional */ }
    try {
      const t = await call('text_paragraphs', { doc: d.doc, page: p })
      for (const x of (t.data.paragraphs as Record<string, unknown>[]) ?? []) {
        const o = list.find((y) => y.kind === 'text' && y.index === Number(x.paragraph))
        if (o) o.text = String(x.editor_text ?? x.text ?? '')
      }
    } catch { /* not every page has editable text */ }
    setObjs(list)
  }, [])

  const refresh = useCallback(async (d: DocState | null = ds, p = page, z = zoom) => {
    if (!d) return
    setBusy(true)
    try {
      const l = await call('doc_list')
      const cur = ((l.data.documents as Record<string, unknown>[]) ?? []).find((x) => x.doc === d.doc)
      const nd = cur ? readState(cur, d) : d
      if (nd) setDs(nd)
      const pg = Math.min(Math.max(1, p), nd?.pages ?? 1)
      if (pg !== page) setPage(pg)
      await draw(nd ?? d, pg, z)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }, [ds, page, zoom, draw, flash])

  const run = async (tool: string, args: Record<string, unknown>, ok?: string) => {
    if (!ds) return false
    setBusy(true)
    try {
      await call(tool, { doc: ds.doc, ...args })
      if (ok) flash(ok)
      await refresh()
      return true
    } catch (e) {
      flash(String(e))
      setBusy(false)
      return false
    }
  }

  const openFile = async () => {
    try {
      const p = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
      if (typeof p !== 'string') return
      setBusy(true)
      if (ds) await call('doc_close', { doc: ds.doc, discard_changes: true }).catch(() => undefined)
      const r = await call('doc_open', { path: p })
      const d = readState(r.data)
      if (!d) throw new Error('The engine did not open the file.')
      setDs(d); setPage(1); setSel(null); setHits([])
      await refresh(d, 1, zoom)
      try {
        const f = await call('form_fields', { doc: d.doc })
        const list = ((f.data.fields as Record<string, unknown>[]) ?? []).map((x) => ({ name: String(x.name), kind: String(x.type ?? x.kind), value: x.value }))
        setFields(list)
        setFv({})
      } catch { setFields([]) }
    } catch (e) {
      flash(String(e))
      setBusy(false)
    }
  }

  const saveAs = async (inPlace: boolean) => {
    if (!ds) return
    let path: string | undefined
    if (!inPlace) {
      const o = await save({ defaultPath: ds.name.replace(/\.pdf$/i, '') + '_edited.pdf', filters: [{ name: 'PDF', extensions: ['pdf'] }] })
      if (!o) return
      path = o
    }
    await run('doc_save', path ? { path } : {}, path ? `Saved → ${path}` : 'Saved.')
  }

  // keep the picture in step with page / zoom
  useEffect(() => { if (ds) void draw(ds, page, zoom) }, [page, zoom]) // eslint-disable-line react-hooks/exhaustive-deps

  const fit = () => {
    if (!img || !wrap.current) return
    const w = wrap.current.clientWidth - 48
    setZoom(Math.max(0.3, Math.min(4, +(((w / (img.w / zoom)) * 1)).toFixed(2))))
  }

  const selObj = objs.find((o) => o.key === sel) ?? null
  useEffect(() => { setDraft(selObj?.text ?? '') }, [sel]) // eslint-disable-line react-hooks/exhaustive-deps

  // pointer: points on the page (top-left origin)
  const pt = (e: { clientX: number; clientY: number }): [number, number] => {
    const r = stage.current!.getBoundingClientRect()
    return [(e.clientX - r.left) / zoom, (e.clientY - r.top) / zoom]
  }
  const onDown = (e: React.MouseEvent) => {
    if (!ds || e.button !== 0) return
    const [x, y] = pt(e)
    if (tool === 'select') { setSel(null); return }
    setDrag({ mode: 'draw', x0: x, y0: y, x1: x, y1: y })
  }
  const startMove = (e: React.MouseEvent, o: Obj, mode: 'move' | 'size') => {
    e.stopPropagation()
    setSel(o.key)
    if (o.kind === 'text') return
    const [x, y] = pt(e)
    setDrag({ mode, x0: x, y0: y, x1: x, y1: y, key: o.key })
  }
  const onMove = (e: React.MouseEvent) => { if (drag) { const [x, y] = pt(e); setDrag({ ...drag, x1: x, y1: y }) } }
  const onUp = async () => {
    const d = drag
    setDrag(null)
    if (!d || !ds) return
    const dx = d.x1 - d.x0
    const dy = d.y1 - d.y0
    if (d.mode === 'draw') {
      const r: Rect = [Math.min(d.x0, d.x1), Math.min(d.y0, d.y1), Math.max(d.x0, d.x1), Math.max(d.y0, d.y1)]
      const tiny = r[2] - r[0] < 6 && r[3] - r[1] < 6
      if (tool === 'text') {
        await run('page_add_text', { page, text: txt, size, font, bold, italic, color, ...(tiny ? { at: [d.x0, d.y0] } : { rect: r }) })
      } else if (tool === 'image') {
        if (!imgPath) { flash('Choose the picture first (left panel).'); return }
        await run('page_add_image', { page, path: imgPath, ...(tiny ? {} : { rect: r }) })
      } else if (tool === 'box' && !tiny) {
        await run('comment_add', { page, type: 'rectangle', rect: r, color: boxLine, fill: boxFill, width: 1 })
      } else if (tool === 'whiteout' && !tiny) {
        if (await run('redact_mark', { page, rect: r, fill: '#FFFFFF' })) await run('redact_apply', { pages: [page] })
      }
      return
    }
    const o = objs.find((x) => x.key === d.key)
    if (!o || (Math.abs(dx) < 1 && Math.abs(dy) < 1)) return
    const [a, b, c, f] = o.rect
    const nr: Rect = d.mode === 'move' ? [a + dx, b + dy, c + dx, f + dy] : [a, b, Math.max(a + 8, c + dx), Math.max(b + 8, f + dy)]
    if (o.kind === 'added') await run('content_update', { page, index: o.index, rect: nr })
    else await run('image_edit', { page, image: o.index, action: 'move', rect: nr })
  }

  const del = useCallback(async () => {
    if (!selObj) return
    if (selObj.kind === 'added') await run('content_delete', { page, index: selObj.index })
    else if (selObj.kind === 'image') await run('image_edit', { page, image: selObj.index, action: 'delete' })
    setSel(null)
  }, [selObj, page]) // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    const k = (e: KeyboardEvent) => {
      const t = e.target as HTMLElement
      if (/INPUT|TEXTAREA|SELECT/.test(t.tagName)) return
      if (e.key === 'Delete') void del()
      else if (e.ctrlKey && e.key.toLowerCase() === 'z' && ds?.undo) { e.preventDefault(); void run('edit_undo', {}) }
      else if (e.ctrlKey && e.key.toLowerCase() === 'y' && ds?.redo) { e.preventDefault(); void run('edit_redo', {}) }
    }
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }) // eslint-disable-line react-hooks/exhaustive-deps

  const find = async () => {
    if (!ds || !q.trim()) return
    try {
      const r = await call('text_find', { doc: ds.doc, query: q, start_page: page, limit: 200 })
      const ms = (r.data.matches as Record<string, unknown>[]) ?? []
      setHits(ms.filter((m) => Number(m.page) === page).flatMap((m) => ((m.rects as unknown[]) ?? []).map(rectOf)).filter((x): x is Rect => !!x))
      flash(ms.length ? `${ms.length} match(es) from page ${page}` : 'Nothing found.')
    } catch (e) { flash(String(e)) }
  }

  const accent = '#c2410c'
  const btn = (label: string, on: () => void, opts: { disabled?: boolean; primary?: boolean; title?: string } = {}) => (
    <button className={`btn${opts.primary ? ' primary' : ''}`} disabled={opts.disabled || busy} title={opts.title} onClick={on}>{label}</button>
  )
  const row = (children: React.ReactNode) => <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 6 }}>{children}</div>
  const input = (v: string, on: (s: string) => void, ph = '') => <input className="field" value={v} placeholder={ph} onChange={(e) => on(e.target.value)} />

  if (engine === false) {
    return (
      <div className="main"><div className="right"><div className="canvas empty-bg" style={{ display: 'grid', placeItems: 'center' }}>
        <div className="welcome">
          <div className="wt1">The PDF engine is not installed</div>
          <div className="wt2">The Editor runs on PdfCraft. Build it once with <b>scripts/build-pdfcraft.ps1</b> (about 30 minutes), then restart Vprint.</div>
        </div>
      </div></div></div>
    )
  }

  const toolDefs: [Tool, string, string][] = [['select', 'Select', '⌖'], ['text', 'Add text', 'T'], ['image', 'Add image', '▣'], ['box', 'Box', '▭'], ['whiteout', 'Whiteout', '▯']]
  const cursor = tool === 'select' ? 'default' : 'crosshair'

  return (
    <div className="main editor">
      <div className="left">
        <Card title="File" help="Open a PDF, undo, save. Changes are kept until you save.">
          <button className="btn tall wide" onClick={openFile}>{ds ? 'Open another PDF…' : 'Open PDF…'}</button>
          {ds && (
            <>
              <div className="hint" style={{ marginTop: 6 }}>{ds.name} · {ds.pages} page(s){ds.dirty ? ' · unsaved changes' : ''}</div>
              {row(<>
                {btn('↶ Undo', () => run('edit_undo', {}), { disabled: !ds.undo, title: ds.undo ?? '' })}
                {btn('↷ Redo', () => run('edit_redo', {}), { disabled: !ds.redo, title: ds.redo ?? '' })}
              </>)}
              {row(<>
                {btn('Save as…', () => saveAs(false), { primary: true })}
                {btn('Save', () => saveAs(true), { disabled: !ds.dirty, title: 'Writes into the opened file' })}
              </>)}
            </>
          )}
        </Card>

        {ds && (
          <>
            <Card title="Tools" help="Pick a tool, then click or drag on the page.">
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 6 }}>
                {toolDefs.map(([k, l, ic]) => (
                  <button key={k} className="btn" onClick={() => setTool(k)} style={{ display: 'grid', gap: 1, padding: '5px 2px', height: 'auto', fontSize: 10.5, ...(tool === k ? { background: accent, color: '#fff', borderColor: accent } : {}) }}>
                    <span style={{ fontSize: 15 }}>{ic}</span>{l}
                  </button>
                ))}
              </div>
              {tool === 'select' && <div className="hint" style={{ marginTop: 8 }}>Click text, a picture or something you added. Drag to move; the corner grip resizes. Delete removes it.</div>}
              {tool === 'text' && (
                <>
                  <div className="hint" style={{ margin: '8px 0 4px' }}>Click where the text starts, or drag a box for it.</div>
                  <textarea className="field" rows={3} value={txt} onChange={(e) => setTxt(e.target.value)} />
                  {row(<>
                    <select className="combo" style={{ flex: 1 }} value={font} onChange={(e) => setFont(e.target.value as typeof font)}>{FONTS.map((f) => <option key={f}>{f}</option>)}</select>
                    <div style={{ width: 70 }}><Num int value={size} min={4} max={300} onChange={setSize} /></div>
                    <input type="color" value={color} onChange={(e) => setColor(e.target.value)} style={{ width: 34, height: 30 }} />
                  </>)}
                  {row(<>
                    <button className="btn" style={bold ? { background: accent, color: '#fff' } : undefined} onClick={() => setBold(!bold)}><b>B</b></button>
                    <button className="btn" style={italic ? { background: accent, color: '#fff' } : undefined} onClick={() => setItalic(!italic)}><i>I</i></button>
                  </>)}
                </>
              )}
              {tool === 'image' && (
                <>
                  <div className="hint" style={{ margin: '8px 0 4px' }}>Choose a picture, then click the page (natural size) or drag its box.</div>
                  {btn(imgPath ? imgPath.split(/[\\/]/).pop() ?? 'Picture' : 'Choose picture…', async () => {
                    const p = await open({ multiple: false, filters: [{ name: 'Image', extensions: ['png', 'jpg', 'jpeg', 'tif', 'tiff', 'gif', 'bmp'] }] })
                    if (typeof p === 'string') setImgPath(p)
                  })}
                </>
              )}
              {tool === 'box' && (
                <>
                  <div className="hint" style={{ margin: '8px 0 4px' }}>Drag a rectangle on the page.</div>
                  {row(<><label className="hint">Fill <input type="color" value={boxFill} onChange={(e) => setBoxFill(e.target.value)} /></label><label className="hint">Line <input type="color" value={boxLine} onChange={(e) => setBoxLine(e.target.value)} /></label></>)}
                </>
              )}
              {tool === 'whiteout' && <div className="hint" style={{ marginTop: 8 }}>Drag over what must go. The text and pictures under it are removed for good and the area is painted white.</div>}
            </Card>

            {selObj && (
              <Card title={selObj.kind === 'text' ? 'Selected text' : selObj.kind === 'added' ? `Selected ${selObj.type}` : 'Selected picture'}>
                {(selObj.kind === 'added' && selObj.type === 'text') && (
                  <>
                    <textarea className="field" rows={3} value={draft} onChange={(e) => setDraft(e.target.value)} />
                    {row(<>
                      {btn('Apply text', () => run('content_update', { page, index: selObj.index, text: draft }), { primary: true })}
                      <div style={{ width: 70 }}><Num int value={size} min={4} max={300} onChange={(v) => { setSize(v); void run('content_update', { page, index: selObj.index, size: v }) }} /></div>
                      <input type="color" value={color} onChange={(e) => { setColor(e.target.value); void run('content_update', { page, index: selObj.index, color: e.target.value }) }} style={{ width: 34, height: 30 }} />
                    </>)}
                  </>
                )}
                {selObj.kind === 'text' && (
                  <>
                    <div className="hint" style={{ marginBottom: 4 }}>Edit the paragraph — it keeps its font, size and place.</div>
                    <textarea className="field" rows={4} value={draft} onChange={(e) => setDraft(e.target.value)} />
                    {row(btn('Apply text', () => run('text_edit', { page, paragraph: selObj.index, text: draft }), { primary: true }))}
                  </>
                )}
                {(selObj.type !== 'text' && selObj.kind !== 'text') && row(<>
                  {btn('⟲ 90°', () => (selObj.kind === 'added' ? run('content_update', { page, index: selObj.index, rotate: 270 }) : run('image_edit', { page, image: selObj.index, action: 'rotate_by', quarters: -1 })))}
                  {btn('⟳ 90°', () => (selObj.kind === 'added' ? run('content_update', { page, index: selObj.index, rotate: 90 }) : run('image_edit', { page, image: selObj.index, action: 'rotate_by', quarters: 1 })))}
                  {btn('⇋ Flip', () => (selObj.kind === 'added' ? run('content_update', { page, index: selObj.index, flip_h: true }) : run('image_edit', { page, image: selObj.index, action: 'flip_horizontal' })))}
                </>)}
                {selObj.kind !== 'text' && row(btn('Delete', del, { title: 'Delete key' }))}
              </Card>
            )}

            <Card title="Pages" help="What the buttons do to the page you are looking at, or to all pages.">
              {row(<>
                {btn('⟲ Rotate', () => run('page_rotate', { degrees: -90, pages: [page] }))}
                {btn('⟳ Rotate', () => run('page_rotate', { degrees: 90, pages: [page] }))}
                {btn('All ⟳', () => run('page_rotate', { degrees: 90 }))}
              </>)}
              {row(<>
                {btn('Duplicate', () => run('page_duplicate', { pages: [page] }))}
                {btn('+ Blank after', () => run('page_insert_blank', { at: page + 1 }))}
                {btn('Delete page', () => run('page_delete', { pages: [page] }), { disabled: ds.pages < 2 })}
              </>)}
              {row(<>
                {btn('◀ Move earlier', () => run('page_move', { pages: [page], to: page - 1 }), { disabled: page < 2 })}
                {btn('Move later ▶', () => run('page_move', { pages: [page], to: page + 2 }), { disabled: page >= ds.pages })}
              </>)}
              {row(btn('Extract this page…', async () => {
                const o = await save({ defaultPath: `page_${page}.pdf`, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
                if (o) await run('page_extract', { pages: [page], out: o, open: false }, `Saved page ${page} → ${o}`)
              }))}
            </Card>

            <Card title="Find & replace" help="Search the text of the document.">
              {input(q, setQ, 'Find')}
              {input(rep, setRep, 'Replace with')}
              {row(<>
                {btn('Find', find)}
                {btn('Replace all', () => run('text_replace', { find: q, replace: rep }, 'Replaced.'), { disabled: !q.trim() })}
                {btn('Redact', async () => { if (await run('redact_mark', { find: q, fill: '#000000' })) await run('redact_apply', {}, 'Redacted.') }, { disabled: !q.trim(), title: 'Remove every match for good, with a black box' })}
              </>)}
            </Card>

            <Expander title="Header, footer & page numbers">
              <div className="hint" style={{ margin: '4px 0' }}>Tokens: &lt;&lt;1&gt;&gt; page, &lt;&lt;n&gt;&gt; count, &lt;&lt;1 of n&gt;&gt;, &lt;&lt;m/d/yyyy&gt;&gt; date.</div>
              {(['header_left', 'header_center', 'header_right', 'footer_left', 'footer_center', 'footer_right'] as const).map((k) => (
                <div key={k} style={{ marginBottom: 4 }}>{input(hf[k], (s) => setHf({ ...hf, [k]: s }), k.replace('_', ' '))}</div>
              ))}
              {row(<>
                <div style={{ width: 80 }}><Num int value={hf.font_size} min={4} max={72} onChange={(v) => setHf({ ...hf, font_size: v })} /></div>
                {btn('Apply to all pages', () => run('doc_header_footer', { ...Object.fromEntries(Object.entries(hf).filter(([, v]) => v !== '')), replace: true }, 'Header / footer added.'), { primary: true })}
                {btn('Remove', () => run('doc_remove_marks', { kind: 'header_footer' }))}
              </>)}
            </Expander>

            <Expander title="Watermark & background">
              {input(wm.text, (s) => setWm({ ...wm, text: s }), 'Watermark text')}
              {row(<>
                <div style={{ width: 70 }}><Num int value={wm.font_size} min={6} max={400} onChange={(v) => setWm({ ...wm, font_size: v })} /></div>
                <div style={{ width: 70 }}><Num int value={Math.round(wm.opacity * 100)} min={1} max={100} onChange={(v) => setWm({ ...wm, opacity: v / 100 })} /></div>
                <div style={{ width: 70 }}><Num int value={wm.rotation} min={-180} max={180} onChange={(v) => setWm({ ...wm, rotation: v })} /></div>
              </>)}
              <div className="hint">size · opacity % · angle</div>
              {row(<>
                {btn('Add watermark', () => run('doc_watermark', { ...wm, replace: true }, 'Watermark added.'), { primary: true })}
                {btn('Remove', () => run('doc_remove_marks', { kind: 'watermark' }))}
              </>)}
              {row(<>
                <input type="color" value={bg} onChange={(e) => setBg(e.target.value)} style={{ width: 34, height: 30 }} />
                {btn('Page background', () => run('doc_background', { color: bg, replace: true }, 'Background set.'))}
                {btn('Remove', () => run('doc_remove_marks', { kind: 'background' }))}
              </>)}
            </Expander>

            {fields.length > 0 && (
              <Expander title={`Form fields (${fields.length})`}>
                {fields.map((f) => (
                  <div key={f.name} style={{ marginBottom: 4 }}>
                    <div className="hint">{f.name} · {f.kind}</div>
                    {f.kind.toLowerCase().includes('check')
                      ? <input type="checkbox" checked={!!fv[f.name]} onChange={(e) => setFv({ ...fv, [f.name]: e.target.checked })} />
                      : input(String(fv[f.name] ?? (typeof f.value === 'string' ? f.value : '')), (s) => setFv({ ...fv, [f.name]: s }))}
                  </div>
                ))}
                {row(btn('Fill the form', () => run('form_fill', { values: fv }, 'Form filled.'), { primary: true, disabled: Object.keys(fv).length === 0 }))}
              </Expander>
            )}

            <Expander title="Output, size & security">
              {row(<>
                {btn('Reduce file size…', async () => {
                  const o = await save({ defaultPath: ds.name.replace(/\.pdf$/i, '') + '_small.pdf', filters: [{ name: 'PDF', extensions: ['pdf'] }] })
                  if (o) await run('doc_reduce', { path: o }, `Smaller copy → ${o}`)
                })}
                {btn('Flatten', () => run('doc_flatten', {}, 'Comments and fields are now part of the page.'))}
              </>)}
              <div style={{ marginTop: 8 }}>{input(pw, setPw, 'Open password')}</div>
              {row(<>
                {btn('Protect', () => run('doc_protect', { open_password: pw, permissions_password: pw }, 'Protected — Save to apply.'), { disabled: !pw })}
                {btn('Remove protection', () => run('doc_unprotect', {}))}
              </>)}
              {row(btn('Pages as images…', async () => {
                const f = await open({ directory: true })
                if (typeof f === 'string') await run('doc_export_images', { folder: f, format: 'png', dpi: 150 }, `Pictures saved in ${f}`)
              }))}
            </Expander>
          </>
        )}
        <div className="hint" style={{ margin: '10px 4px' }}>PDF engine: PdfCraft · MIT OR Apache-2.0</div>
      </div>

      <div className="right">
        <div className="canvas empty-bg" ref={wrap} style={{ overflow: 'auto', display: 'block', position: 'relative' }}>
          {!ds ? (
            <div style={{ minHeight: '100%', display: 'grid', placeItems: 'center', padding: 24, boxSizing: 'border-box' }}>
              <div className="welcome">
                <div className="whead">
                  <div className="wtile"><svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#fff" strokeWidth="1.7"><path d="M4 20h4L19 9l-4-4L4 16z" /><path d="M13 7l4 4" /></svg></div>
                  <div>
                    <div className="wt1">PDF Editor</div>
                    <div className="wt2">Change text, add text and pictures, whiteout, boxes, watermark, header & footer, forms, redact — on the real page.</div>
                  </div>
                </div>
                <div className="wdrop" onClick={openFile}>
                  <div className="dt">Open the PDF to edit</div>
                  <button className="wopen" onClick={(e) => { e.stopPropagation(); void openFile() }}>Open PDF</button>
                </div>
                <div className="wsteps">
                  {['Open a PDF', 'Pick a tool and click or drag on the page', 'Save as… — your original stays untouched'].map((t, i) => <div key={t} className="wstep"><span>{i + 1}</span>{t}</div>)}
                </div>
              </div>
            </div>
          ) : (
            <div style={{ padding: 24, display: 'flex', justifyContent: 'center', minWidth: 'min-content' }}>
              {img && (
                <div
                  ref={stage}
                  onMouseDown={onDown}
                  onMouseMove={onMove}
                  onMouseUp={onUp}
                  onMouseLeave={() => setDrag(null)}
                  style={{ position: 'relative', width: img.w, height: img.h, boxShadow: '0 4px 18px rgba(0,0,0,.25)', background: '#fff', cursor, userSelect: 'none', opacity: busy ? 0.75 : 1 }}
                >
                  <img src={img.url} width={img.w} height={img.h} alt="" draggable={false} style={{ display: 'block' }} />
                  {objs.map((o) => {
                    const on = sel === o.key
                    const dx = drag && drag.key === o.key && drag.mode === 'move' ? (drag.x1 - drag.x0) : 0
                    const dy = drag && drag.key === o.key && drag.mode === 'move' ? (drag.y1 - drag.y0) : 0
                    const dw = drag && drag.key === o.key && drag.mode === 'size' ? (drag.x1 - drag.x0) : 0
                    const dh = drag && drag.key === o.key && drag.mode === 'size' ? (drag.y1 - drag.y0) : 0
                    return (
                      <div
                        key={o.key}
                        onMouseDown={(e) => { if (tool === 'select') startMove(e, o, 'move') }}
                        title={o.text ?? o.type}
                        style={{ position: 'absolute', left: (o.rect[0] + dx) * zoom, top: (o.rect[1] + dy) * zoom, width: (o.rect[2] - o.rect[0] + dw) * zoom, height: (o.rect[3] - o.rect[1] + dh) * zoom, outline: on ? `2px solid ${accent}` : tool === 'select' ? '1px dashed rgba(35,97,126,.0)' : 'none', background: on ? 'rgba(194,65,12,.08)' : 'transparent', pointerEvents: tool === 'select' ? 'auto' : 'none', cursor: tool === 'select' ? (o.kind === 'text' ? 'text' : 'move') : cursor }}
                        onMouseEnter={(e) => { if (!on && tool === 'select') e.currentTarget.style.outline = '1px dashed #23617E' }}
                        onMouseLeave={(e) => { if (!on) e.currentTarget.style.outline = 'none' }}
                      >
                        {on && o.kind !== 'text' && (
                          <div onMouseDown={(e) => startMove(e, o, 'size')} style={{ position: 'absolute', right: -5, bottom: -5, width: 10, height: 10, background: accent, border: '1px solid #fff', cursor: 'nwse-resize' }} />
                        )}
                      </div>
                    )
                  })}
                  {hits.map((h, i) => <div key={i} style={{ position: 'absolute', left: h[0] * zoom, top: h[1] * zoom, width: (h[2] - h[0]) * zoom, height: (h[3] - h[1]) * zoom, background: 'rgba(250,204,21,.45)', pointerEvents: 'none' }} />)}
                  {drag && drag.mode === 'draw' && (
                    <div style={{ position: 'absolute', left: Math.min(drag.x0, drag.x1) * zoom, top: Math.min(drag.y0, drag.y1) * zoom, width: Math.abs(drag.x1 - drag.x0) * zoom, height: Math.abs(drag.y1 - drag.y0) * zoom, border: `1.5px dashed ${accent}`, background: tool === 'whiteout' ? 'rgba(255,255,255,.85)' : 'rgba(194,65,12,.08)', pointerEvents: 'none' }} />
                  )}
                </div>
              )}
            </div>
          )}
        </div>
        {ds && (
          <div className="status" style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
            <button className="btn" disabled={page < 2} onClick={() => { setPage(page - 1); setSel(null); setHits([]) }}>◀</button>
            <span style={{ fontSize: 12 }}>Page</span>
            <div style={{ width: 64 }}><Num int value={page} min={1} max={ds.pages} onChange={(v) => { setPage(v); setSel(null); setHits([]) }} /></div>
            <span style={{ fontSize: 12 }}>of {ds.pages}</span>
            <button className="btn" disabled={page >= ds.pages} onClick={() => { setPage(page + 1); setSel(null); setHits([]) }}>▶</button>
            <span style={{ flex: 1 }} />
            <Seg value={0} options={[[0, '−'], [1, '+'], [2, 'Fit']]} onChange={(v) => (v === 0 ? setZoom(Math.max(0.3, +(zoom - 0.25).toFixed(2))) : v === 1 ? setZoom(Math.min(4, +(zoom + 0.25).toFixed(2))) : fit())} />
            <span style={{ fontSize: 12, width: 44 }}>{Math.round(zoom * 100)}%</span>
            <span className="hint">{busy ? 'Working…' : ds.undo ? `Last: ${ds.undo}` : ''}</span>
          </div>
        )}
      </div>
    </div>
  )
}


