import { useCallback, useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { Icon } from './editor/icons'
import { useCommands } from './keys'
import { apply, area, center, corners, deg, gridTargets, hits, inPoly, reflectAbout, resizeBox, rotAbout, scaleAbout, skewAbout, snap1, union } from './editor/geom'
import type { Mat, Pt } from './editor/geom'
import './editor/editor.css'

/** "Edit a PDF" — laid out as PdfCraft's Edit workspace; the PDF work is done by the PdfCraft engine
 *  (MIT OR Apache-2.0, github.com/storytold/pdfcraft). */

type Rect = [number, number, number, number]
type SnapLine = { a: 'x' | 'y'; p: number }
type Drag = { mode: 'draw' | 'move' | 'size' | 'pan' | 'marquee' | 'lasso' | 'rotate' | 'skew' | 'free' | 'pivot' | 'guide'; x0: number; y0: number; x1: number; y1: number; h?: string; add?: string[]; sl?: number; st?: number; pts?: Pt[]; alt?: boolean; ctrl?: boolean; shift?: boolean; copy?: boolean; tg?: boolean; ga?: 'x' | 'y'; gi?: number }
type Tool = 'pick' | 'edit' | 'zoom' | 'lasso' | 'free' | 'hand' | 'text' | 'image' | 'link'
type Dlg = 'hf' | 'wm' | 'bg' | 'rotate' | 'insert' | 'delete' | 'extract' | 'link' | null
interface Obj { key: string; kind: 'added' | 'image' | 'text'; index: number; rect: Rect; text: string | null; type: string; size?: number; form?: boolean }
interface DocState { doc: number; name: string; pages: number; dirty: boolean; undo: string | null; redo: string | null; path: string }
interface Reply { data: Record<string, unknown>; image: string | null }
type Rec = Record<string, unknown>

const call = (tool: string, args: Rec = {}) => invoke<Reply>('editor_call', { tool, args })
const FONTS = ['helvetica', 'times', 'courier'] as const
const rectOf = (v: unknown): Rect | null => (Array.isArray(v) && v.length >= 4 ? [Number(v[0]), Number(v[1]), Number(v[2]), Number(v[3])] : null)

/** "3, 5-7" → [3,5,6,7] (1-based, inside 1..max) */
function parsePages(t: string, max: number): number[] {
  const out: number[] = []
  for (const part of t.split(',').map((s) => s.trim()).filter(Boolean)) {
    const m = part.replace(/end/gi, String(max)).match(/^(\d+)(?:\s*-\s*(\d+))?$/)
    if (!m) continue
    const a = Math.min(Math.max(1, +m[1]), max)
    const b = Math.min(Math.max(1, +(m[2] ?? m[1])), max)
    for (let p = Math.min(a, b); p <= Math.max(a, b); p++) if (!out.includes(p)) out.push(p)
  }
  return out
}

function Modal(props: { title: string; onClose: () => void; onOk?: () => void; ok?: string; busy?: boolean; children: ReactNode; wide?: boolean }) {
  return (
    <div className="pc-modal-bg" onMouseDown={(e) => { if (e.target === e.currentTarget) props.onClose() }}>
      <div className="pc-modal" style={props.wide ? { width: 560 } : undefined}>
        <div className="pc-modal-h">{props.title}</div>
        <div className="pc-modal-b">{props.children}</div>
        <div className="pc-modal-f">
          <button className="pc-btn" onClick={props.onClose}>Cancel</button>
          {props.onOk && <button className="pc-btn primary" disabled={props.busy} onClick={props.onOk}>{props.ok ?? 'OK'}</button>}
        </div>
      </div>
    </div>
  )
}
const Field = (p: { label: string; children: ReactNode }) => <div className="pc-field"><label>{p.label}</label>{p.children}</div>

export function EditorView(props: { flash: (t: string) => void }) {
  const { flash } = props
  const [engine, setEngine] = useState<boolean | null>(null)
  const [ds, setDs] = useState<DocState | null>(null)
  const [page, setPage] = useState(1)
  const [zoom, setZoom] = useState(1.25)
  const [img, setImg] = useState<{ url: string; w: number; h: number } | null>(null)
  const [objs, setObjs] = useState<Obj[]>([])
  const [sel, setSel] = useState<string[]>([])
  const [tool, setTool] = useState<Tool>('pick')
  const [busy, setBusy] = useState(false)
  const [more, setMore] = useState(false)
  const [menu, setMenu] = useState<string | null>(null)
  const [dlg, setDlg] = useState<Dlg>(null)
  const [organize, setOrganize] = useState(false)
  const [orgSel, setOrgSel] = useState<number[]>([])
  const [thumbs, setThumbs] = useState<Record<string, string>>({})
  const [gen, setGen] = useState(0)
  const [editing, setEditing] = useState<{ key: string; value: string; orig: string; para: number } | null>(null)
  const [drag, setDrag] = useState<Drag | null>(null)
  const [imgPage, setImgPage] = useState(0)
  const [cache, setCache] = useState<Record<string, { url: string }>>({})
  const [vis, setVis] = useState<number[]>([])
  const progScroll = useRef(false)
  const [pivot, setPivot] = useState<Pt | null>(null)
  const [handleMode, setHandleMode] = useState<'size' | 'rotate'>('size')
  const [freeMode, setFreeMode] = useState<'rotate' | 'reflect' | 'scale' | 'skew'>('rotate')
  const [lock, setLock] = useState(true)
  const [snapOn, setSnapOn] = useState(true)
  const [gridOn, setGridOn] = useState(false)
  const [gridMm, setGridMm] = useState(10)
  const [guides, setGuides] = useState<{ a: 'x' | 'y'; p: number }[]>([])
  const [snapLines, setSnapLines] = useState<SnapLine[]>([])
  const [rotIn, setRotIn] = useState(90)
  const objsRef = useRef<Obj[]>([])
  const [linkRect, setLinkRect] = useState<Rect | null>(null)
  const stage = useRef<HTMLDivElement>(null)
  const scroller = useRef<HTMLDivElement>(null)

  // text defaults / format
  const [fmt, setFmt] = useState({ font: 'helvetica' as (typeof FONTS)[number], size: 14, bold: false, italic: false, color: '#000000', align: 'left' as 'left' | 'center' | 'right' })
  const [imgPath, setImgPath] = useState('')

  // dialogs
  const [hf, setHf] = useState({ header_left: '', header_center: '', header_right: '', footer_left: '', footer_center: '', footer_right: '', font: 'Helvetica', font_size: 10, color: '#000000', top: 36, bottom: 36, left: 72, right: 72, shrink: false, start_number: 1, scope: 'all', update: '' })
  const [wm, setWm] = useState({ text: 'DRAFT', font_size: 72, rotation: 45, opacity: 25, behind: false, scope: 'all', update: false })
  const [bg, setBg] = useState({ color: '#fffbe6', opacity: 100, scope: 'all' })
  const [rot, setRot] = useState({ degrees: 90, scope: 'current' })
  const [ins, setIns] = useState({ kind: 'blank', where: 'after', path: '' })
  const [pgs, setPgs] = useState('')
  const [ext, setExt] = useState({ del: false, separate: false })
  const [url, setUrl] = useState('https://')

  useEffect(() => { invoke<{ available: boolean }>('editor_status').then((s) => setEngine(s.available)).catch(() => setEngine(false)) }, [])

  const readState = (d: Rec, fallback?: DocState | null): DocState | null => {
    const m = (d.document as Rec) ?? d
    if (typeof m.doc !== 'number') return fallback ?? null
    return { doc: m.doc as number, name: String(m.name ?? ''), pages: Number(m.pages ?? 1), dirty: !!m.dirty, undo: (m.undo as string) ?? null, redo: (m.redo as string) ?? null, path: String(m.path ?? '') }
  }

  const live = useRef({ ds, page, zoom })
  live.current = { ds, page, zoom }
  const seq = useRef(0)
  const chain = useRef<Promise<unknown>>(Promise.resolve())
  const [objGen, setObjGen] = useState(0)

  /** Draws the page and lists what is on it. Only the newest call may touch the screen, so a slow
   *  older picture can never put old text back. */
  const draw = useCallback(async (d: DocState, p: number, z: number) => {
    const my = ++seq.current
    const r = await call('page_render', { doc: d.doc, page: p, dpi: Math.round(72 * z) })
    if (!r.image || my !== seq.current) return
    const url = `data:image/png;base64,${r.image}`
    const probe = new Image()
    await new Promise<void>((ok) => { probe.onload = () => ok(); probe.onerror = () => ok(); probe.src = url })
    if (my !== seq.current) return
    const list: Obj[] = []
    let generation = 0
    try {
      const o = await call('object_list', { doc: d.doc, page: p })
      generation = Number(o.data.generation ?? 0)
      for (const x of (o.data.objects as Rec[]) ?? []) {
        const rc = rectOf(x.rect)
        if (rc) list.push({ key: `${x.kind}:${x.index}`, kind: x.kind as Obj['kind'], index: Number(x.index), rect: rc, text: (x.text as string) ?? null, type: String(x.type) })
      }
    } catch { /* overlay is optional */ }
    try {
      const t = await call('text_paragraphs', { doc: d.doc, page: p })
      for (const x of (t.data.paragraphs as Rec[]) ?? []) {
        const o = list.find((y) => y.kind === 'text' && y.index === Number(x.paragraph))
        if (o) { o.text = String(x.editor_text ?? x.text ?? ''); o.size = Number(x.size ?? 0) || undefined }
      }
    } catch { /* not every page has editable text */ }
    try {
      const c = await call('content_list', { doc: d.doc })
      for (const x of (c.data.items as Rec[]) ?? []) {
        const o = list.find((y) => y.kind === 'added' && y.index === Number(x.index) && Number(x.page) === p)
        if (o && typeof x.size === 'number') o.size = x.size
      }
    } catch { /* fine */ }
    if (my !== seq.current) return
    try {
      const pi = await call('page_images', { doc: d.doc, page: p })
      for (const x of (pi.data.images as Rec[]) ?? []) {
        if (x.kind !== 'form') continue
        const rc = rectOf(x.rect)
        const o = rc && list.find((y) => y.kind === 'image' && rc.every((v, i) => Math.abs(v - y.rect[i]) < 1))
        if (o) o.form = true
      }
    } catch { /* fine */ }
    objsRef.current = list
    setImg({ url, w: probe.naturalWidth, h: probe.naturalHeight })
    setImgPage(p)
    setObjs(list)
    setObjGen(generation)
    // a selection that no longer exists goes away
    setSel((s) => s.filter((k) => list.some((o) => o.key === k)))
  }, [])

  /** Reads the document state again and redraws. */
  const refresh = useCallback(async (d0?: DocState | null, p0?: number, z0?: number) => {
    const d = d0 ?? live.current.ds
    if (!d) return
    const l = await call('doc_list')
    const cur = ((l.data.documents as Rec[]) ?? []).find((x) => x.doc === d.doc)
    const nd = (cur ? readState(cur, d) : d) ?? d
    setDs(nd)
    const want = p0 ?? live.current.page
    const pg = Math.min(Math.max(1, want), nd.pages)
    if (pg !== live.current.page) setPage(pg)
    setGen((g) => g + 1)
    await draw(nd, pg, z0 ?? live.current.zoom)
  }, [draw])

  /** One edit at a time, in the order they were asked for. */
  const run = (tool: string, args: Rec, ok?: string): Promise<Reply | null> => {
    const job = chain.current.then(async () => {
      const d = live.current.ds
      if (!d) return null
      setBusy(true)
      try {
        const r = await call(tool, { doc: d.doc, ...args })
        if (ok) flash(ok)
        await refresh()
        return r
      } catch (e) {
        flash(String(e))
        try { await refresh() } catch { /* ignore */ }
        return null
      } finally {
        setBusy(false)
      }
    })
    chain.current = job.catch(() => null)
    return job
  }

  const openPath = async (p: string) => {
    setBusy(true)
    try {
      if (ds) await call('doc_close', { doc: ds.doc, discard_changes: true }).catch(() => undefined)
      const r = await call('doc_open', { path: p })
      const d = readState(r.data)
      if (!d) throw new Error('The engine did not open the file.')
      setDs(d); setPage(1); setSel([]); setOrganize(false); setEditing(null)
      await refresh(d, 1, zoom)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }
  const openFile = async () => {
    try {
      const p = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
      if (typeof p === 'string') await openPath(p)
    } catch (e) { flash(String(e)) }
  }
  const saveDoc = async () => {
    if (!ds) return
    const o = await save({ defaultPath: ds.name.replace(/\.pdf$/i, '') + '_edited.pdf', filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (o) await run('doc_save', { path: o }, `Saved → ${o}`)
  }

  useEffect(() => { if (ds && !organize) void draw(ds, page, zoom) }, [page, zoom, organize]) // eslint-disable-line react-hooks/exhaustive-deps

  const selObjs = objs.filter((o) => sel.includes(o.key))
  const selObj = selObjs.length === 1 ? selObjs[0] : null
  const isTxtObj = (o: Obj) => o.kind === 'text' || (o.kind === 'added' && o.type === 'text')
  const isText = !!selObj && isTxtObj(selObj)
  const formatting = isText || tool === 'text'
  const bbox: Rect | null = selObjs.length ? union(selObjs.map((o) => o.rect)) : null
  const picking = tool === 'pick' || tool === 'edit'
  const selectable = picking || tool === 'lasso' || tool === 'free'
  const pageW = img ? img.w / zoom : 0
  const pageH = img ? img.h / zoom : 0
  const pivotPt: Pt | null = bbox ? (pivot ?? center(bbox)) : null
  const allText = selObjs.length > 0 && selObjs.every(isTxtObj)
  const MM = 25.4 / 72

  // keep the Format-text panel in step with the selected text
  useEffect(() => { if (selObj?.size) setFmt((f) => ({ ...f, size: Math.round(selObj.size!) })) }, [sel]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { setPivot(null); setHandleMode('size') }, [sel.join('|')]) // eslint-disable-line react-hooks/exhaustive-deps

  /** The paragraph number the engine knows right now for the text at `rect` (numbers go stale after edits). */
  const freshPara = async (rect: Rect): Promise<{ n: number; text: string; size?: number } | null> => {
    const d = live.current.ds
    if (!d) return null
    const t = await call('text_paragraphs', { doc: d.doc, page: live.current.page })
    let best: { n: number; text: string; size?: number } | null = null
    let score = 0
    for (const x of (t.data.paragraphs as Rec[]) ?? []) {
      const r = rectOf(x.rect)
      if (!r) continue
      const w = Math.min(r[2], rect[2]) - Math.max(r[0], rect[0])
      const h = Math.min(r[3], rect[3]) - Math.max(r[1], rect[1])
      if (w <= 0 || h <= 0) continue
      const s = (w * h) / ((r[2] - r[0]) * (r[3] - r[1]) + (rect[2] - rect[0]) * (rect[3] - rect[1]) - w * h)
      if (s > score) { score = s; best = { n: Number(x.paragraph), text: String(x.editor_text ?? x.text ?? ''), size: Number(x.size ?? 0) || undefined } }
    }
    return best
  }

  const applyFmt = async (patch: Partial<typeof fmt>) => {
    const f = { ...fmt, ...patch }
    setFmt(f)
    if (!selObj) return
    const style = { font: f.font, size: f.size, bold: f.bold, italic: f.italic, color: f.color, align: f.align }
    if (selObj.kind === 'added') await run('content_update', { page, index: selObj.index, ...style })
    else if (selObj.kind === 'text') {
      const p = await freshPara(selObj.rect)
      if (p) await run('text_edit', { page, paragraph: p.n, ...style })
    }
  }

  const pt = (e: { clientX: number; clientY: number }): Pt => {
    const r = stage.current!.getBoundingClientRect()
    return [(e.clientX - r.left) / zoom, (e.clientY - r.top) / zoom]
  }

  const noOpen = useRef(0)
  const editRef = useRef(editing)
  editRef.current = editing
  const startEdit = async (o: Obj) => {
    const d = live.current.ds
    if (!d || busy) return
    if (o.kind === 'text') {
      const f = await freshPara(o.rect)
      if (!f) return flash('That text cannot be edited.')
      setSel([o.key])
      setEditing({ key: o.key, value: f.text, orig: f.text, para: f.n })
    } else if (o.kind === 'added' && o.type === 'text') {
      setSel([o.key])
      setEditing({ key: o.key, value: o.text ?? '', orig: o.text ?? '', para: o.index })
    }
  }

  const commitEdit = async () => {
    const e = editRef.current
    if (!e) return
    editRef.current = null
    setEditing(null)
    noOpen.current = Date.now()
    const o = objs.find((x) => x.key === e.key)
    if (!o || e.value === e.orig) {
      await refresh()
      return
    }
    if (o.kind === 'added') await run('content_update', { page, index: o.index, text: e.value })
    else await run('text_edit', { page, paragraph: e.para, text: e.value })
    setSel([])
  }
  const cancelEdit = async () => {
    editRef.current = null
    setEditing(null)
    noOpen.current = Date.now()
    await refresh()
  }

  // ---------- running several engine calls as one queued job
  type C = (t: string, a?: Rec) => Promise<Reply>
  const job = (fn: (c: C) => Promise<void>, ok?: string): Promise<boolean> => {
    const j = chain.current.then(async () => {
      const d = live.current.ds
      if (!d) return false
      setBusy(true)
      try {
        await fn((t, a = {}) => call(t, { doc: d.doc, ...a }))
        if (ok) flash(ok)
        await refresh()
        return true
      } catch (e) {
        flash(String(e))
        try { await refresh() } catch { /* ignore */ }
        return false
      } finally {
        setBusy(false)
      }
    })
    chain.current = j.catch(() => false)
    return j
  }

  /** After an edit the engine renumbers objects: select the ones now sitting where `cs` says they should be. */
  const reselect = (cs: Pt[]): Obj[] => {
    const used = new Set<string>()
    const found: Obj[] = []
    for (const c of cs) {
      let best: Obj | null = null
      let bd = 1e9
      for (const o of objsRef.current) {
        if (used.has(o.key)) continue
        const oc = center(o.rect)
        const d = Math.hypot(oc[0] - c[0], oc[1] - c[1])
        if (d < bd) { bd = d; best = o }
      }
      if (best && bd < 60) { used.add(best.key); found.push(best) }
    }
    setSel(found.map((o) => o.key))
    return found
  }

  const closest = (list: Rec[], o: Obj, pick?: (x: Rec) => boolean): Rec | null => {
    let hit: Rec | null = null
    let bd = 1e9
    for (const x of list) {
      if (pick && !pick(x)) continue
      const r = rectOf(x.rect)
      if (!r) continue
      const d = Math.abs(r[0] - o.rect[0]) + Math.abs(r[1] - o.rect[1]) + Math.abs(r[2] - o.rect[2]) + Math.abs(r[3] - o.rect[3])
      if (d < bd) { bd = d; hit = x }
    }
    return bd <= 6 ? hit : null
  }

  const moveBy = async (items: Obj[], dx: number, dy: number) => {
    if (!items.length || (Math.abs(dx) < 0.01 && Math.abs(dy) < 0.01)) return
    const cs = items.map((o) => { const c = center(o.rect); return [c[0] + dx, c[1] + dy] as Pt })
    const ok = await job(async (c) => { await c('object_move', { page, objects: items.map((o) => ({ kind: o.kind, index: o.index })), offset: [dx, dy], generation: objGen }) })
    if (ok) reselect(cs)
  }

  /** One transformation for everything selected: pictures take the matrix, text follows it (text itself stays upright). */
  const applyMatrix = async (m: Mat, ok?: string, items: Obj[] = selObjs) => {
    if (!items.length) return
    const cs = items.map((o) => { const c = center(o.rect); return apply(m, c[0], c[1]) })
    const done = await job(async (c) => {
      for (const o of items) {
        if (!isTxtObj(o)) {
          const pi = await c('page_images', { page })
          const hit = closest((pi.data.images as Rec[]) ?? [], o)
          if (!hit) throw new Error('Could not find that picture on the page.')
          await c('image_edit', { page, image: Number(hit.image), action: 'transform', matrix: m })
        } else {
          const [cx, cy] = center(o.rect)
          const [nx, ny] = apply(m, cx, cy)
          if (Math.abs(nx - cx) < 0.01 && Math.abs(ny - cy) < 0.01) continue
          const ol = await c('object_list', { page })
          const hit = closest((ol.data.objects as Rec[]) ?? [], o, (x) => x.kind === o.kind && (o.kind !== 'added' || x.type === o.type))
          if (!hit) throw new Error('Could not find that text on the page.')
          await c('object_move', { page, objects: [{ kind: hit.kind, index: hit.index }], offset: [nx - cx, ny - cy] })
        }
      }
    }, ok)
    if (done) reselect(cs)
  }

  const needPictures = (what: string) => {
    if (allText) { flash(`${what}: text in a PDF stays upright — it works on pictures and artwork.`); return false }
    return true
  }
  const rotateBy = (degrees: number) => { if (pivotPt && needPictures('Rotate') && degrees) void applyMatrix(rotAbout(degrees, pivotPt[0], pivotPt[1])) }
  const skewBy = (h: number, v: number) => { if (pivotPt && needPictures('Skew') && (h || v)) void applyMatrix(skewAbout(h, v, pivotPt[0], pivotPt[1])) }
  const flip = (axis: 'h' | 'v', items: Obj[] = selObjs) => {
    if (!items.length) return
    const bb = union(items.map((o) => o.rect))
    const [cx, cy] = items === selObjs && pivotPt ? pivotPt : center(bb)
    void applyMatrix(axis === 'h' ? reflectAbout(90, cx, cy) : reflectAbout(0, cx, cy), axis === 'h' ? 'Flipped left–right.' : 'Flipped top–bottom.', items)
  }
  const scalePct = (px: number, py: number) => {
    if (!bbox) return
    const sx = Math.max(0.02, px / 100)
    const sy = Math.max(0.02, (lock ? px : py) / 100)
    const [cx, cy] = center(bbox)
    void applyMatrix(scaleAbout(sx, sy, cx, cy))
  }

  /** Copy + paste (the engine puts the copy 18 pt down-right), then optionally shift the copy by `offset`. */
  const duplicate = async (offset: Pt = [0, 0]): Promise<Obj[]> => {
    const items = [...selObjs]
    if (!items.length) return []
    const want = items.map((o) => [o.rect[0] + 18, o.rect[1] + 18, o.rect[2] + 18, o.rect[3] + 18] as Rect)
    const cs = items.map((o) => { const c = center(o.rect); return [c[0] + 18 + offset[0], c[1] + 18 + offset[1]] as Pt })
    const ok = await job(async (c) => {
      await c('object_copy', { page, objects: items.map((o) => ({ kind: o.kind, index: o.index })) })
      await c('object_paste', { page })
      if (Math.abs(offset[0]) > 0.01 || Math.abs(offset[1]) > 0.01) {
        const ol = await c('object_list', { page })
        const refs: Rec[] = []
        for (const w of want) {
          const hit = ((ol.data.objects as Rec[]) ?? []).find((x) => { const r = rectOf(x.rect); return !!r && r.every((v, i) => Math.abs(v - w[i]) < 1.5) })
          if (hit) refs.push({ kind: hit.kind, index: hit.index })
        }
        if (refs.length) await c('object_move', { page, objects: refs, offset })
      }
    }, 'Duplicated.')
    return ok ? reselect(cs) : []
  }
  const mirrorCopy = async (axis: 'h' | 'v') => {
    if (!bbox || !needPictures('Mirror')) return
    const bb = bbox
    const copies = await duplicate([-18, -18])
    if (!copies.length) return
    void applyMatrix(axis === 'h' ? reflectAbout(90, bb[2], bb[1]) : reflectAbout(0, bb[0], bb[3]), 'Mirrored copy added.', copies)
  }

  const resizeSel = async (o: Obj, h: string, dx: number, dy: number) => {
    const [a, b, c, f] = o.rect
    const nr: Rect = [a, b, c, f]
    if (h.includes('w')) nr[0] = Math.min(a + dx, c - 8)
    if (h.includes('e')) nr[2] = Math.max(c + dx, a + 8)
    if (h.includes('n')) nr[1] = Math.min(b + dy, f - 8)
    if (h.includes('s')) nr[3] = Math.max(f + dy, b + 8)
    if (o.kind === 'text') {
      const p = await freshPara(o.rect)
      if (!p) return
      await run('text_edit', { page, paragraph: p.n, width: nr[2] - nr[0], ...(nr[0] !== a ? { dx: nr[0] - a } : {}) })
    } else if (o.kind === 'added') await run('content_update', { page, index: o.index, rect: nr })
  }

  const setBox = async (which: 'x' | 'y' | 'w' | 'h', mmVal: number) => {
    if (!bbox || !Number.isFinite(mmVal)) return
    const v = mmVal / MM
    if (which === 'x') return moveBy(selObjs, v - bbox[0], 0)
    if (which === 'y') return moveBy(selObjs, 0, v - bbox[1])
    const bw = Math.max(1e-6, bbox[2] - bbox[0])
    const bh = Math.max(1e-6, bbox[3] - bbox[1])
    if (selObj && isTxtObj(selObj)) {
      if (which === 'w') await resizeSel(selObj, 'e', Math.max(4, v) - bw, 0)
      return
    }
    const s = Math.max(0.02, which === 'w' ? v / bw : v / bh)
    void applyMatrix(scaleAbout(which === 'w' || lock ? s : 1, which === 'h' || lock ? s : 1, bbox[0], bbox[1]))
  }

  // ---------- snapping
  const snapAxis = (vals: number[], axis: 'x' | 'y', skip: string[]): { d: number; at: number } | null => {
    if (!snapOn && !gridOn) return null
    const th = 7 / zoom
    const ts: number[] = []
    if (snapOn) {
      const L = axis === 'x' ? pageW : pageH
      ts.push(0, L / 2, L)
      for (const g of guides) if (g.a === axis) ts.push(g.p)
      for (const o of objs) {
        if (skip.includes(o.key)) continue
        const i = axis === 'x' ? 0 : 1
        ts.push(o.rect[i], (o.rect[i] + o.rect[i + 2]) / 2, o.rect[i + 2])
      }
    }
    if (gridOn) ts.push(...gridTargets(vals, gridMm / MM, th))
    return snap1(vals, ts, th)
  }

  // ---------- the matrix a drag stands for (used for the live preview and for the final edit)
  const dragMat = (d: Drag): Mat | null => {
    if (!bbox || !pivotPt) return null
    const [bw, bh] = [bbox[2] - bbox[0], bbox[3] - bbox[1]]
    const [cx, cy] = center(bbox)
    const dx = d.x1 - d.x0
    const dy = d.y1 - d.y0
    if (d.mode === 'size' && d.h) {
      const r = resizeBox(bbox, d.h, dx, dy, lock, !!d.shift)
      return scaleAbout(r.sx, r.sy, r.ax, r.ay)
    }
    if (d.mode === 'rotate') {
      let g = deg(Math.atan2(d.y1 - pivotPt[1], d.x1 - pivotPt[0]) - Math.atan2(d.y0 - pivotPt[1], d.x0 - pivotPt[0]))
      if (d.ctrl) g = Math.round(g / 15) * 15
      return rotAbout(g, pivotPt[0], pivotPt[1])
    }
    if (d.mode === 'skew' && d.h) {
      if (d.h === 'n' || d.h === 's') {
        const hy = d.h === 'n' ? bbox[1] : bbox[3]
        const dist = Math.abs(hy - pivotPt[1]) < 5 ? (d.h === 'n' ? -5 : 5) : hy - pivotPt[1]
        return skewAbout(deg(Math.atan(dx / dist)), 0, pivotPt[0], pivotPt[1])
      }
      const hx = d.h === 'w' ? bbox[0] : bbox[2]
      const dist = Math.abs(hx - pivotPt[0]) < 5 ? (d.h === 'w' ? -5 : 5) : hx - pivotPt[0]
      return skewAbout(0, deg(Math.atan(dy / dist)), pivotPt[0], pivotPt[1])
    }
    if (d.mode === 'free') {
      if (freeMode === 'rotate') {
        let g = deg(Math.atan2(dy, dx))
        if (d.ctrl) g = Math.round(g / 15) * 15
        return rotAbout(g, d.x0, d.y0)
      }
      if (freeMode === 'reflect') {
        let g = deg(Math.atan2(dy, dx))
        if (d.ctrl) g = Math.round(g / 15) * 15
        return reflectAbout(g, d.x0, d.y0)
      }
      if (freeMode === 'scale') {
        let sx = Math.max(0.05, 1 + dx / Math.max(10, bw / 2))
        let sy = Math.max(0.05, 1 + dy / Math.max(10, bh / 2))
        if (d.ctrl) { sx = sy = (sx + sy) / 2 }
        return scaleAbout(sx, sy, cx, cy)
      }
      let h = deg(Math.atan(dx / Math.max(10, bh)))
      let v = deg(Math.atan(dy / Math.max(10, bw)))
      if (d.ctrl) { if (Math.abs(dx) > Math.abs(dy)) v = 0; else h = 0 }
      return skewAbout(h, v, cx, cy)
    }
    return null
  }

  // ---------- Pick tool mouse handling
  const objsAt = (x: number, y: number) => objs.filter((o) => hits(o.rect, x, y)).sort((a, b) => area(a.rect) - area(b.rect))

  const onDown = (e: React.MouseEvent) => {
    if (!ds || e.button !== 0) return
    if (tool === 'hand') { const s = scroller.current!; setDrag({ mode: 'pan', x0: e.clientX, y0: e.clientY, x1: e.clientX, y1: e.clientY, sl: s.scrollLeft, st: s.scrollTop }); return }
    if (tool === 'zoom') { setZoom((z) => clampZ(e.shiftKey ? z / 1.5 : z * 1.5)); return }
    const [x, y] = pt(e)
    if (editing) return
    if (tool === 'lasso') { setDrag({ mode: 'lasso', x0: x, y0: y, x1: x, y1: y, pts: [[x, y]], add: e.shiftKey ? sel : [] }); return }
    if (tool === 'free' && bbox) { setDrag({ mode: 'free', x0: x, y0: y, x1: x, y1: y }); return }
    if (picking || tool === 'free') {
      if (!e.shiftKey) setSel([])
      setDrag({ mode: 'marquee', x0: x, y0: y, x1: x, y1: y, add: e.shiftKey ? sel : [], alt: e.altKey })
      return
    }
    setDrag({ mode: 'draw', x0: x, y0: y, x1: x, y1: y })
  }
  const onObjDown = (e: React.MouseEvent, o: Obj) => {
    if (!selectable || e.button !== 0 || editing) return
    e.stopPropagation()
    const [x, y] = pt(e)
    if (tool === 'edit' && isTxtObj(o)) { void startEdit(o); return }
    // Alt+click: pick the object lying behind the current one
    if (e.altKey) {
      const stack = objsAt(x, y)
      const i = stack.findIndex((s) => sel.includes(s.key))
      const next = stack[(i + 1) % Math.max(1, stack.length)]
      if (next) setSel([next.key])
      return
    }
    const wasSel = sel.includes(o.key)
    let next = sel
    if (e.shiftKey) next = wasSel ? sel.filter((k) => k !== o.key) : [...sel, o.key]
    else if (!wasSel) next = [o.key]
    setSel(next)
    if (tool === 'lasso' || !next.includes(o.key)) return
    if (tool === 'free') { if (wasSel) setDrag({ mode: 'free', x0: x, y0: y, x1: x, y1: y }); return }
    setDrag({ mode: 'move', x0: x, y0: y, x1: x, y1: y, tg: wasSel && !e.shiftKey })
  }
  const onHandleDown = (e: React.MouseEvent, h: string) => {
    e.stopPropagation()
    const [x, y] = pt(e)
    if (handleMode === 'rotate') {
      if (h.length === 2) setDrag({ mode: 'rotate', x0: x, y0: y, x1: x, y1: y, h })
      else setDrag({ mode: 'skew', x0: x, y0: y, x1: x, y1: y, h })
    } else setDrag({ mode: 'size', x0: x, y0: y, x1: x, y1: y, h })
  }
  const onGuideDown = (e: React.MouseEvent, a: 'x' | 'y', gi: number) => {
    e.stopPropagation()
    const [x, y] = pt(e)
    setDrag({ mode: 'guide', x0: x, y0: y, x1: x, y1: y, ga: a, gi })
  }
  const onMove = (e: React.MouseEvent) => {
    if (!drag) return
    if (drag.mode === 'pan') { const s = scroller.current!; s.scrollLeft = (drag.sl ?? 0) - (e.clientX - drag.x0); s.scrollTop = (drag.st ?? 0) - (e.clientY - drag.y0); return }
    const [x, y] = pt(e)
    const nd: Drag = { ...drag, x1: x, y1: y, ctrl: e.ctrlKey, shift: e.shiftKey }
    let lines: SnapLine[] = []
    if (drag.mode === 'lasso') {
      const last = drag.pts![drag.pts!.length - 1]
      if (Math.hypot(x - last[0], y - last[1]) > 2 / zoom) nd.pts = [...drag.pts!, [x, y]]
    } else if (drag.mode === 'pivot') {
      setPivot([x, y])
    } else if (drag.mode === 'move' && bbox) {
      let dx = x - drag.x0
      let dy = y - drag.y0
      if (e.ctrlKey) { if (Math.abs(dx) > Math.abs(dy)) dy = 0; else dx = 0 }
      const sx = snapAxis([bbox[0] + dx, (bbox[0] + bbox[2]) / 2 + dx, bbox[2] + dx], 'x', sel)
      const sy = snapAxis([bbox[1] + dy, (bbox[1] + bbox[3]) / 2 + dy, bbox[3] + dy], 'y', sel)
      if (sx) { dx += sx.d; lines.push({ a: 'x', p: sx.at }) }
      if (sy) { dy += sy.d; lines.push({ a: 'y', p: sy.at }) }
      nd.x1 = drag.x0 + dx
      nd.y1 = drag.y0 + dy
    } else if (drag.mode === 'size' && bbox && drag.h) {
      let dx = x - drag.x0
      let dy = y - drag.y0
      const hh = drag.h
      if (hh.includes('e') || hh.includes('w')) {
        const s = snapAxis([hh.includes('e') ? bbox[2] + dx : bbox[0] + dx], 'x', sel)
        if (s) { dx += s.d; lines.push({ a: 'x', p: s.at }) }
      }
      if (hh.includes('s') || hh.includes('n')) {
        const s = snapAxis([hh.includes('s') ? bbox[3] + dy : bbox[1] + dy], 'y', sel)
        if (s) { dy += s.d; lines.push({ a: 'y', p: s.at }) }
      }
      nd.x1 = drag.x0 + dx
      nd.y1 = drag.y0 + dy
    } else if (drag.mode === 'guide') {
      const s = snapAxis([drag.ga === 'x' ? x : y], drag.ga!, [])
      if (s) { if (drag.ga === 'x') nd.x1 = x + s.d; else nd.y1 = y + s.d }
    }
    setSnapLines(lines)
    setDrag(nd)
  }

  const onUp = async () => {
    const d = drag
    setDrag(null)
    setSnapLines([])
    if (!d || !ds || d.mode === 'pan') return
    const dx = d.x1 - d.x0
    const dy = d.y1 - d.y0
    if (d.mode === 'pivot') return
    if (d.mode === 'guide') {
      const pos = d.ga === 'x' ? d.x1 : d.y1
      const lim = d.ga === 'x' ? pageW : pageH
      setGuides((g) => {
        const rest = d.gi! >= 0 ? g.filter((_, i) => i !== d.gi) : g
        return pos < 0 || pos > lim ? rest : [...rest, { a: d.ga!, p: pos }]
      })
      return
    }
    if (d.mode === 'lasso') {
      const poly = d.pts ?? []
      if (poly.length < 3) return
      const hit = objs.filter((o) => {
        const cs = corners(o.rect)
        return e_all(cs, poly)
      }).map((o) => o.key)
      setSel([...new Set([...(d.add ?? []), ...hit])])
      return
    }
    if (d.mode === 'marquee') {
      const r: Rect = [Math.min(d.x0, d.x1), Math.min(d.y0, d.y1), Math.max(d.x0, d.x1), Math.max(d.y0, d.y1)]
      if (r[2] - r[0] < 3 && r[3] - r[1] < 3) return
      const hit = objs
        .filter((o) => (d.alt ? o.rect[0] < r[2] && o.rect[2] > r[0] && o.rect[1] < r[3] && o.rect[3] > r[1] : o.rect[0] >= r[0] && o.rect[2] <= r[2] && o.rect[1] >= r[1] && o.rect[3] <= r[3]))
        .map((o) => o.key)
      setSel([...new Set([...(d.add ?? []), ...hit])])
      return
    }
    if (d.mode === 'move') {
      if (Math.abs(dx) < 1.5 && Math.abs(dy) < 1.5) {
        if (d.tg && !d.copy) { if (allText) flash('Text stays upright in a PDF — rotate and skew work on pictures.'); else setHandleMode((m) => (m === 'size' ? 'rotate' : 'size')) }
        return
      }
      if (d.copy) await duplicate([dx - 18, dy - 18])
      else await moveBy(selObjs, dx, dy)
      return
    }
    if (d.mode === 'size') {
      if (Math.abs(dx) < 0.5 && Math.abs(dy) < 0.5) return
      if (selObj && isTxtObj(selObj) && d.h) { await resizeSel(selObj, d.h, dx, dy); return }
      const m = dragMat(d)
      if (m) await applyMatrix(m)
      return
    }
    if (d.mode === 'rotate' || d.mode === 'skew' || d.mode === 'free') {
      if (allText) { flash('Text stays upright in a PDF — this works on pictures and artwork.'); return }
      if (Math.abs(dx) < 1 && Math.abs(dy) < 1) return
      const m = dragMat(d)
      if (m) await applyMatrix(m)
      return
    }
    // draw
    const r: Rect = [Math.min(d.x0, d.x1), Math.min(d.y0, d.y1), Math.max(d.x0, d.x1), Math.max(d.y0, d.y1)]
    const tiny = r[2] - r[0] < 6 && r[3] - r[1] < 6
    if (tool === 'text') {
      const res = await run('page_add_text', { page, text: 'Type here', size: fmt.size, font: fmt.font, bold: fmt.bold, italic: fmt.italic, color: fmt.color, align: fmt.align, ...(tiny ? { at: [d.x0, d.y0] } : { rect: r }) })
      const idx = Number(res?.data.index)
      if (idx) { setTool('pick'); setSel([`added:${idx}`]) }
    } else if (tool === 'image') {
      if (!imgPath) { flash('Choose a picture first.'); return }
      const res = await run('page_add_image', { page, path: imgPath, ...(tiny ? {} : { rect: r }) })
      const idx = Number(res?.data.index)
      setTool('pick')
      if (idx) setSel([`added:${idx}`])
    } else if (tool === 'link' && !tiny) {
      setLinkRect(r); setUrl('https://'); setDlg('link')
    }
  }
  const e_all = (cs: Pt[], poly: Pt[]) => cs.every(([x, y]) => inPoly(x, y, poly))

  /** Delete / Backspace: added items, pictures and the page's own text (an emptied paragraph is removed). */
  const del = useCallback(async () => {
    const items = [...selObjs].sort((a, b) => b.index - a.index)
    if (!items.length) return
    setSel([])
    for (const o of items) {
      if (o.kind === 'added') await run('content_delete', { page, index: o.index })
      else if (o.kind === 'image') await run('image_edit', { page, image: o.index, action: 'delete' })
      else {
        const p = await freshPara(o.rect)
        if (p) await run('text_edit', { page, paragraph: p.n, text: '' })
      }
    }
  }, [selObjs, page]) // eslint-disable-line react-hooks/exhaustive-deps

  const ungroup = async () => {
    const o = selObj
    if (!o) return
    await job(async (c) => {
      const pi = await c('page_images', { page })
      const hit = closest((pi.data.images as Rec[]) ?? [], o)
      if (!hit) throw new Error('Could not find that artwork on the page.')
      await c('image_edit', { page, image: Number(hit.image), action: 'ungroup' })
    }, 'Ungrouped — its text and pictures can now be picked one by one.')
    setSel([])
  }

  // arrow keys nudge (1 pt, Shift 10 pt, Ctrl 0.25 pt); a burst of presses is one move
  const nudge = useRef<{ dx: number; dy: number; t: number | null }>({ dx: 0, dy: 0, t: null })
  const nudgeSel = (dx: number, dy: number) => {
    const n = nudge.current
    n.dx += dx; n.dy += dy
    if (n.t) window.clearTimeout(n.t)
    n.t = window.setTimeout(() => { const { dx: x, dy: y } = n; n.dx = 0; n.dy = 0; n.t = null; void moveBy(selObjs, x, y) }, 350)
  }

  const tabSelect = (back: boolean) => {
    const order = [...objs].sort((a, b) => (Math.abs(a.rect[1] - b.rect[1]) > 4 ? a.rect[1] - b.rect[1] : a.rect[0] - b.rect[0]))
    if (!order.length) return
    const i = order.findIndex((o) => o.key === sel[sel.length - 1])
    const n = order[(i + (back ? -1 : 1) + order.length) % order.length]
    setSel([n.key])
  }

  useEffect(() => {
    const k = (e: KeyboardEvent) => {
      const t = e.target as HTMLElement
      if (/INPUT|TEXTAREA|SELECT/.test(t.tagName) || dlg || editing) return
      const step = e.shiftKey ? 10 : e.ctrlKey ? 0.25 : 1
      if (e.key === ' ' && drag?.mode === 'move') { e.preventDefault(); setDrag({ ...drag, copy: true }) }
      else if (e.key === 'Escape') { if (drag) setDrag(null); else { setSel([]); setTool('pick'); setMenu(null); setHandleMode('size') } }
      else if (e.key === 'Tab' && objs.length) { e.preventDefault(); tabSelect(e.shiftKey) }
      else if (e.key === 'Enter' || e.key === 'F2') { if (selObj) { e.preventDefault(); void startEdit(selObj) } }
      else if (e.key === 'ArrowLeft' && selObjs.length) { e.preventDefault(); nudgeSel(-step, 0) }
      else if (e.key === 'ArrowRight' && selObjs.length) { e.preventDefault(); nudgeSel(step, 0) }
      else if (e.key === 'ArrowUp' && selObjs.length) { e.preventDefault(); nudgeSel(0, -step) }
      else if (e.key === 'ArrowDown' && selObjs.length) { e.preventDefault(); nudgeSel(0, step) }
    }
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }) // eslint-disable-line react-hooks/exhaustive-deps

  // ---- continuous scrolling through the pages
  const calcVis = () => {
    const s = scroller.current
    if (!s || !live.current.ds) return null
    const box = s.getBoundingClientRect()
    const mid = box.top + s.clientHeight / 2
    let best = live.current.page
    let bd = 1e9
    const seen: number[] = []
    s.querySelectorAll<HTMLElement>('[data-pg]').forEach((el) => {
      const r = el.getBoundingClientRect()
      const n = Number(el.dataset.pg)
      const d = r.top <= mid && r.bottom >= mid ? 0 : Math.min(Math.abs(r.top - mid), Math.abs(r.bottom - mid))
      if (d < bd) { bd = d; best = n }
      if (r.bottom > box.top - s.clientHeight && r.top < box.bottom + s.clientHeight) seen.push(n)
    })
    return { best, seen }
  }
  const onScrollPages = () => {
    if (organize) return
    const v = calcVis()
    if (!v) return
    if (!progScroll.current && v.best !== live.current.page && !editing && !drag) { setPage(v.best); setSel([]) }
    setVis((o) => (o.join() === v.seen.join() ? o : v.seen))
  }
  useEffect(() => { const t = window.setTimeout(() => { const v = calcVis(); if (v) setVis((o) => (o.join() === v.seen.join() ? o : v.seen)) }, 80); return () => window.clearTimeout(t) }, [ds?.pages, gen, zoom, imgPage, organize]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    const s = scroller.current
    if (!s || organize) return
    const el = s.querySelector<HTMLElement>(`[data-pg="${page}"]`)
    if (!el) return
    const box = s.getBoundingClientRect()
    const r = el.getBoundingClientRect()
    const mid = box.top + s.clientHeight / 2
    if (r.top <= mid && r.bottom >= mid) return
    progScroll.current = true
    s.scrollTo({ top: s.scrollTop + (r.top - box.top) - 20 })
    window.setTimeout(() => { progScroll.current = false }, 450)
  }, [page]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!ds || organize) return
    let dead = false
    ;(async () => {
      for (const p of vis) {
        if (dead) return
        if (p === page && imgPage === page) continue
        const k = `${gen}|${zoom}|${p}`
        if (cache[k]) continue
        try {
          const r = await call('page_render', { doc: ds.doc, page: p, dpi: Math.round(72 * zoom) })
          if (r.image && !dead) setCache((c) => ({ ...Object.fromEntries(Object.entries(c).filter(([kk]) => kk.startsWith(`${gen}|${zoom}|`))), [k]: { url: `data:image/png;base64,${r.image}` } }))
        } catch { /* skip */ }
      }
    })()
    return () => { dead = true }
  }, [vis.join(), gen, zoom, page, imgPage, organize, ds?.doc]) // eslint-disable-line react-hooks/exhaustive-deps

  // ---- thumbnails for Organize pages
  useEffect(() => {
    if (!organize || !ds) return
    let dead = false
    ;(async () => {
      for (let p = 1; p <= ds.pages; p++) {
        if (dead) return
        const key = `${gen}|${p}`
        if (thumbs[key]) continue
        try {
          const r = await call('page_render', { doc: ds.doc, page: p, dpi: 36 })
          if (r.image && !dead) setThumbs((t) => ({ ...t, [key]: `data:image/png;base64,${r.image}` }))
        } catch { /* skip */ }
      }
    })()
    return () => { dead = true }
  }, [organize, gen, ds?.pages]) // eslint-disable-line react-hooks/exhaustive-deps


  // ---- dialogs' actions
  const doHf = async () => {
    const { scope, update, top, bottom, left, right, header_left, header_center, header_right, footer_left, footer_center, footer_right, ...rest } = hf
    const a: Rec = { font: rest.font, font_size: rest.font_size, color: rest.color, shrink: rest.shrink, start_number: rest.start_number, margins: [top, bottom, left, right] }
    for (const [k, v] of Object.entries({ header_left, header_center, header_right, footer_left, footer_center, footer_right })) if (v) a[k] = v
    if (scope === 'current') a.pages = [page]
    if (update) a.update = update
    else a.replace = true
    setDlg(null)
    await run('doc_header_footer', a, update ? 'Header and footer updated.' : 'Header and footer added.')
  }
  const doWm = async () => {
    const a: Rec = { text: wm.text, font_size: wm.font_size, rotation: wm.rotation, opacity: wm.opacity / 100, behind: wm.behind, replace: true }
    if (wm.scope === 'current') a.pages = [page]
    setDlg(null)
    await run('doc_watermark', a, 'Watermark added.')
  }
  const doBg = async () => {
    const a: Rec = { color: bg.color, opacity: bg.opacity / 100, replace: true }
    if (bg.scope === 'current') a.pages = [page]
    setDlg(null)
    await run('doc_background', a, 'Background added.')
  }
  const doRotate = async () => {
    if (!ds) return
    const a: Rec = { degrees: rot.degrees }
    if (rot.scope === 'current') a.pages = [page]
    else if (rot.scope === 'odd' || rot.scope === 'even') a.subset = rot.scope
    setDlg(null)
    await run('page_rotate', a)
  }
  const doInsert = async () => {
    const at = ins.where === 'before' ? page : page + 1
    setDlg(null)
    if (ins.kind === 'blank') await run('page_insert_blank', { at })
    else if (ins.path) await run('page_insert_file', { at, path: ins.path })
    else flash('Choose the PDF to insert.')
  }
  const doDelete = async () => {
    const list = parsePages(pgs, ds?.pages ?? 1)
    if (!list.length) return flash('Type the pages to delete.')
    if (ds && list.length >= ds.pages) return flash('A document needs at least one page.')
    setDlg(null)
    await run('page_delete', { pages: list })
  }
  const doExtract = async () => {
    const list = parsePages(pgs, ds?.pages ?? 1)
    if (!list.length) return flash('Type the pages to extract.')
    if (ext.separate) {
      const f = await open({ directory: true })
      if (typeof f !== 'string') return
      setDlg(null)
      await run('page_extract', { pages: list, separate: true, out_dir: f, delete: ext.del, open: false }, `Pages saved in ${f}`)
    } else {
      const o = await save({ defaultPath: 'extracted.pdf', filters: [{ name: 'PDF', extensions: ['pdf'] }] })
      if (!o) return
      setDlg(null)
      await run('page_extract', { pages: list, out: o, delete: ext.del, open: false }, `Saved → ${o}`)
    }
  }
  const doLink = async () => {
    if (!linkRect) return
    setDlg(null)
    const n = parseInt(url, 10)
    await run('link_add', { page, rect: linkRect, ...(/^\d+$/.test(url.trim()) && n > 0 ? { to_page: n } : { url: url.trim() }) }, 'Link added.')
    setTool('pick')
  }
  const openHf = async (update: boolean) => {
    if (update && ds) {
      try {
        const r = await call('doc_header_footers', { doc: ds.doc })
        const list = (r.data.header_footers ?? r.data.items ?? Object.values(r.data).find(Array.isArray)) as Rec[] | undefined
        const h = list?.[0]
        if (!h) return flash('This document has no header or footer to update.')
        const t = (h.text as Rec) ?? {}
        setHf((s) => ({ ...s, update: String(h.id), header_left: String(t.header_left ?? ''), header_center: String(t.header_center ?? ''), header_right: String(t.header_right ?? ''), footer_left: String(t.footer_left ?? ''), footer_center: String(t.footer_center ?? ''), footer_right: String(t.footer_right ?? '') }))
      } catch (e) { return flash(String(e)) }
    } else setHf((s) => ({ ...s, update: '' }))
    setDlg('hf')
  }

  const fit = () => {
    if (!img || !scroller.current) return
    const w = scroller.current.clientWidth - 160
    setZoom(Math.max(0.3, Math.min(4, +((w / (img.w / zoom))).toFixed(2))))
  }

  // ---- panel pieces
  const needDoc = () => { if (!ds) { flash('Open a PDF first.'); return false } return true }
  const chooseImage = async () => {
    if (!needDoc()) return
    const p = await open({ multiple: false, filters: [{ name: 'Image', extensions: ['png', 'jpg', 'jpeg', 'tif', 'tiff', 'gif', 'bmp'] }] })
    if (typeof p === 'string') { setImgPath(p); setOrganize(false); setTool('image'); flash('Click on the page to place the picture, or drag its box.') }
  }
  const clampZ = (z: number) => Math.max(0.3, Math.min(4, +z.toFixed(2)))
  const live2 = !!ds && !dlg && !editing
  const setToolIf = (t: Tool) => () => { if (live2) { setOrganize(false); setTool(t); if (t === 'text') setSel([]) } }
  useCommands({
    'tool.pick': setToolIf('pick'),
    'tool.edit': setToolIf('edit'),
    'tool.lasso': setToolIf('lasso'),
    'tool.free': setToolIf('free'),
    'tool.hand': setToolIf('hand'),
    'tool.zoom': setToolIf('zoom'),
    'tool.addText': () => { if (live2) { setOrganize(false); setTool(tool === 'text' ? 'pick' : 'text'); setSel([]) } },
    'tool.addImage': () => { if (live2) void chooseImage() },
    'tool.link': () => { if (live2) { setOrganize(false); setTool(tool === 'link' ? 'pick' : 'link') } },
    'editor.save': () => { if (live2) void saveDoc() },
    'editor.undo': () => { if (live2 && ds?.undo) void run('edit_undo', {}) },
    'editor.redo': () => { if (live2 && ds?.redo) void run('edit_redo', {}) },
    'editor.selectAll': () => { if (live2) setSel(objs.map((o) => o.key)) },
    'editor.deselect': () => setSel([]),
    'editor.duplicate': () => { if (live2) void duplicate() },
    'editor.copy': () => { if (live2 && selObjs.length) void job(async (c) => { await c('object_copy', { page, objects: selObjs.map((o) => ({ kind: o.kind, index: o.index })) }) }, 'Copied.') },
    'editor.paste': () => { if (live2) void job(async (c) => { await c('object_paste', { page }) }, 'Pasted.') },
    'editor.delete': () => { if (live2) void del() },
    'editor.flipH': () => { if (live2) flip('h') },
    'editor.flipV': () => { if (live2) flip('v') },
    'editor.rotate90': () => { if (live2) rotateBy(90) },
    'editor.ungroup': () => { if (live2 && selObj?.form) void ungroup() },
    'editor.organize': () => { if (ds) { setOrganize(!organize); setOrgSel([page]) } },
    'editor.snap': () => setSnapOn((v) => !v),
    'editor.grid': () => setGridOn((v) => !v),
    'editor.mirrorH': () => { if (live2) void mirrorCopy('h') },
    'editor.mirrorV': () => { if (live2) void mirrorCopy('v') },
    'view.zoomIn': () => setZoom((z) => clampZ(z + 0.25)),
    'view.zoomOut': () => setZoom((z) => clampZ(z - 0.25)),
    'view.fit': () => fit(),
    'view.zoom100': () => setZoom(1),
    'view.nextPage': () => { if (ds && page < ds.pages) { setPage(page + 1); setSel([]) } },
    'view.prevPage': () => { if (ds && page > 1) { setPage(page - 1); setSel([]) } },
  }, 10)
  // Ctrl or Alt + scroll over the pages zooms them
  useEffect(() => {
    const el = scroller.current as (HTMLDivElement & { __wz?: (f: number) => void }) | null
    if (!el) return
    el.setAttribute('data-wheelzoom', '')
    el.__wz = (f) => setZoom((z) => clampZ(z * f))
  })
  const Row = (p: { icon: string; label: string; on?: boolean; dim?: boolean; arrow?: boolean; onClick?: () => void; children?: ReactNode }) => (
    <button className={`pc-row${p.on ? ' on' : ''}${p.dim ? ' dim' : ''}`} onClick={p.onClick} title={p.dim ? 'Planned' : undefined}>
      <span className="pc-ico"><Icon name={p.icon} size={19} /></span>
      <span className="grow">{p.label}</span>
      {p.arrow && <Icon name="chevron-down" size={14} />}
      {p.children}
    </button>
  )
  const MenuRow = (p: { id: string; icon: string; label: string; add: () => void; update?: () => void; remove: () => void }) => (
    <div style={{ position: 'relative' }}>
      <Row icon={p.icon} label={p.label} arrow onClick={() => needDoc() && setMenu(menu === p.id ? null : p.id)} />
      {menu === p.id && (
        <div className="pc-menu" onMouseLeave={() => setMenu(null)}>
          <button onClick={() => { setMenu(null); p.add() }}>Add…</button>
          <button onClick={() => { setMenu(null); (p.update ?? p.add)() }}>Update…</button>
          <button onClick={() => { setMenu(null); p.remove() }}>Remove</button>
        </div>
      )}
    </div>
  )

  if (engine === false) {
    return (
      <div className="pc"><div className="pc-welcome"><h1>The PDF engine is not installed</h1><p className="pc-hint">The Editor runs on PdfCraft. Build it once with scripts/build-pdfcraft.ps1, then restart Vprint.</p></div></div>
    )
  }

  const cursor = tool === 'zoom' ? 'zoom-in' : tool === 'hand' ? 'grab' : picking ? 'default' : 'crosshair'
  const fontPx = (o: Obj) => Math.max(8, (o.size ?? fmt.size) * zoom)

  return (
    <div className="pc">
      <div className="pc-tabs">
        {ds ? (
          <div className="pc-tab"><Icon name="file-text" size={16} color="#2f6fe4" /><span>{ds.name}{ds.dirty ? ' •' : ''}</span>
            <button className="pc-x" title="Close" onClick={async () => { await call('doc_close', { doc: ds.doc, discard_changes: true }).catch(() => undefined); setDs(null); setImg(null); setObjs([]); setOrganize(false) }}><Icon name="x" size={14} /></button></div>
        ) : null}
        <button className="pc-open" onClick={openFile}><Icon name="plus" size={16} />Open</button>
        <span style={{ flex: 1 }} />
        {ds && (
          <>
            <button className="pc-iconbtn" title="Undo (Ctrl+Z)" disabled={!ds.undo || busy} onClick={() => run('edit_undo', {})}><Icon name="undo" size={17} /></button>
            <button className="pc-iconbtn" title="Redo (Ctrl+Y)" disabled={!ds.redo || busy} onClick={() => run('edit_redo', {})}><Icon name="redo" size={17} /></button>
            <button className="pc-iconbtn" title="Save as…" disabled={busy} onClick={saveDoc}><Icon name="save" size={18} /></button>
            <button className="pc-iconbtn" title="Document properties" onClick={() => flash(`${ds.name} · ${ds.pages} page(s) · ${ds.path}`)}><Icon name="info" size={18} /></button>
          </>
        )}
      </div>

      <div className="pc-body">
        <div className="pc-dock">
          <div className="pc-dock-h"><b>Edit a PDF</b></div>

          {formatting && (
            <div className="pc-sec first">
              <h4>Format text</h4>
              <div className="pc-field"><select className="pc-sel" value={fmt.font} onChange={(e) => applyFmt({ font: e.target.value as (typeof FONTS)[number] })}>{FONTS.map((f) => <option key={f} value={f}>{f[0].toUpperCase() + f.slice(1)}</option>)}</select></div>
              <div className="pc-fmt">
                <input className="pc-in" style={{ width: 64 }} type="number" min={4} max={300} value={fmt.size} onChange={(e) => setFmt({ ...fmt, size: +e.target.value || 12 })} onBlur={() => applyFmt({})} onKeyDown={(e) => { if (e.key === 'Enter') void applyFmt({}) }} />
                <button className={`pc-iconbtn${fmt.bold ? ' on' : ''}`} title="Bold" onClick={() => applyFmt({ bold: !fmt.bold })}><b>B</b></button>
                <button className={`pc-iconbtn${fmt.italic ? ' on' : ''}`} title="Italic" onClick={() => applyFmt({ italic: !fmt.italic })}><i>I</i></button>
                <input type="color" value={fmt.color} title="Colour" onChange={(e) => setFmt({ ...fmt, color: e.target.value })} onBlur={() => applyFmt({})} />
              </div>
              <div className="pc-fmt">
                {(['left', 'center', 'right'] as const).map((a) => <button key={a} className={`pc-iconbtn${fmt.align === a ? ' on' : ''}`} title={`Align ${a}`} onClick={() => applyFmt({ align: a })}><Icon name={`align-${a}`} size={16} /></button>)}
              </div>
              {tool === 'text' && !selObj && <div className="pc-hint">Click the page where the text starts, or drag a box for it.</div>}
              {selObj && <div className="pc-hint">Double-click the text on the page to type.</div>}
            </div>
          )}

          <div className={`pc-sec${formatting ? '' : ' first'}`}>
            <h4>Modify page</h4>
            <div className="pc-icons">
              <button className="pc-iconbtn" title="Rotate pages" onClick={() => needDoc() && setDlg('rotate')}><Icon name="rotate-cw" size={19} /></button>
              <button className="pc-iconbtn" title="Insert pages" onClick={() => needDoc() && setDlg('insert')}><Icon name="file-plus-2" size={19} /></button>
              <button className="pc-iconbtn" title="Delete pages" onClick={() => { if (needDoc()) { setPgs(String(page)); setDlg('delete') } }}><Icon name="trash-2" size={19} /></button>
              <button className="pc-iconbtn" title="Extract pages" onClick={() => { if (needDoc()) { setPgs(String(page)); setExt({ del: false, separate: false }); setDlg('extract') } }}><Icon name="file-output" size={19} /></button>
            </div>
            <Row icon="layout-grid" label="Organize pages" on={organize} onClick={() => { if (needDoc()) { setOrganize(!organize); setOrgSel([page]) } }} />
          </div>

          <div className="pc-sec">
            <h4>Add content</h4>
            <Row icon="type" label="Text" on={tool === 'text'} onClick={() => { if (needDoc()) { setOrganize(false); setTool(tool === 'text' ? 'pick' : 'text'); setSel([]) } }} />
            <Row icon="image-plus" label="Image" on={tool === 'image'} onClick={() => void chooseImage()} />
            <MenuRow id="hf" icon="heading" label="Header and footer" add={() => openHf(false)} update={() => openHf(true)} remove={() => run('doc_remove_marks', { kind: 'header_footer' }, 'Header and footer removed.')} />
            <MenuRow id="wm" icon="stamp" label="Watermark" add={() => setDlg('wm')} remove={() => run('doc_remove_marks', { kind: 'watermark' }, 'Watermark removed.')} />
            <Row icon="link" label="Link" on={tool === 'link'} onClick={() => { if (needDoc()) { setOrganize(false); setTool(tool === 'link' ? 'pick' : 'link'); if (tool !== 'link') flash('Drag a rectangle on the page for the link.') } }} />
            {more && (
              <>
                <Row icon="hash" label="Bates numbering" dim arrow />
                <MenuRow id="bg" icon="palette" label="Background" add={() => setDlg('bg')} remove={() => run('doc_remove_marks', { kind: 'background' }, 'Background removed.')} />
                <Row icon="paperclip" label="Attach file" onClick={async () => {
                  if (!needDoc()) return
                  const p = await open({ multiple: false })
                  if (typeof p === 'string') await run('attachment_add', { path: p }, 'File attached.')
                }} />
              </>
            )}
            <button className="pc-link" onClick={() => setMore(!more)}>{more ? 'Less' : 'More'}</button>
          </div>
        </div>

        <div className="pc-stage">
          {organize && ds ? (
            <>
              <div className="pc-org-bar">
                <span style={{ marginRight: 18, color: '#555' }}>{orgSel.length} page{orgSel.length === 1 ? '' : 's'} selected</span>
                <button className="pc-iconbtn" title="Undo" disabled={!ds.undo || busy} onClick={() => run('edit_undo', {})}><Icon name="undo" size={18} /></button>
                <button className="pc-iconbtn" title="Rotate clockwise" disabled={!orgSel.length || busy} onClick={() => run('page_rotate', { degrees: 90, pages: orgSel })}><Icon name="rotate-cw" size={18} /></button>
                <button className="pc-iconbtn" title="Delete" disabled={!orgSel.length || orgSel.length >= ds.pages || busy} onClick={async () => { await run('page_delete', { pages: orgSel }); setOrgSel([]) }}><Icon name="trash-2" size={18} /></button>
                <button className="pc-iconbtn" title="Insert blank page after" disabled={!orgSel.length || busy} onClick={() => run('page_insert_blank', { at: Math.max(...orgSel) + 1 })}><Icon name="file-plus-2" size={18} /></button>
                <button className="pc-iconbtn" title="Duplicate" disabled={!orgSel.length || busy} onClick={() => run('page_duplicate', { pages: orgSel })}><Icon name="copy" size={18} /></button>
                <button className="pc-iconbtn" title="Extract…" disabled={!orgSel.length || busy} onClick={() => { setPgs(orgSel.join(',')); setExt({ del: false, separate: false }); setDlg('extract') }}><Icon name="file-output" size={18} /></button>
                <span style={{ width: 18 }} />
                <button className="pc-iconbtn" title="Move earlier" disabled={!orgSel.length || Math.min(...orgSel) < 2 || busy} onClick={async () => { await run('page_move', { pages: orgSel, to: Math.min(...orgSel) - 1 }); setOrgSel(orgSel.map((p) => p - 1)) }}><Icon name="chevron-left" size={18} /></button>
                <button className="pc-iconbtn" title="Move later" disabled={!orgSel.length || Math.max(...orgSel) >= ds.pages || busy} onClick={async () => { await run('page_move', { pages: orgSel, to: Math.max(...orgSel) + 2 }); setOrgSel(orgSel.map((p) => p + 1)) }}><Icon name="chevron-right" size={18} /></button>
                <span className="grow" />
                <button className="pc-btn" style={{ border: 0, background: 'transparent', display: 'flex', alignItems: 'center', gap: 6 }} onClick={() => setOrganize(false)}><Icon name="x" size={16} />Close</button>
              </div>
              <div className="pc-scroll">
                <div className="pc-org-grid">
                  {Array.from({ length: ds.pages }, (_, i) => i + 1).map((p) => (
                    <div key={p} className={`pc-thumb${orgSel.includes(p) ? ' on' : ''}`} onClick={(e) => setOrgSel(e.ctrlKey || e.metaKey ? (orgSel.includes(p) ? orgSel.filter((x) => x !== p) : [...orgSel, p]) : e.shiftKey && orgSel.length ? Array.from({ length: Math.abs(p - orgSel[0]) + 1 }, (_, k) => Math.min(p, orgSel[0]) + k) : [p])} onDoubleClick={() => { setPage(p); setOrganize(false) }}>
                      <div className="im">{thumbs[`${gen}|${p}`] ? <img src={thumbs[`${gen}|${p}`]} alt="" draggable={false} /> : <span className="pc-hint">…</span>}</div>
                      <div className="lab">{p}</div>
                    </div>
                  ))}
                </div>
              </div>
            </>
          ) : (
            <div style={{ display: 'flex', flex: 1, minHeight: 0 }}>
              <div style={{ flex: 1, minWidth: 0, position: 'relative', display: 'flex', flexDirection: 'column' }}>
                {ds && selectable && (() => {
                  const num = (v: number) => +(v * MM).toFixed(2)
                  const on = !!bbox
                  const inp = (k: 'x' | 'y' | 'w' | 'h', v: number, lab: string) => (
                    <label className="pc-pb">{lab}<input key={k + gen + sel.join()} type="number" step="0.1" disabled={!on || busy} defaultValue={on ? num(v) : ''} onBlur={(e) => { if (on && +e.target.value !== num(v)) void setBox(k, +e.target.value) }} onKeyDown={(e) => { if (e.key === 'Enter') (e.target as HTMLInputElement).blur() }} /></label>
                  )
                  return (
                    <div className="pc-prop">
                      {inp('x', bbox ? bbox[0] : 0, 'X')}{inp('y', bbox ? bbox[1] : 0, 'Y')}
                      <span className="pc-sep" />
                      {inp('w', bbox ? bbox[2] - bbox[0] : 0, 'W')}{inp('h', bbox ? bbox[3] - bbox[1] : 0, 'H')}
                      <button className={`pc-iconbtn${lock ? ' on' : ''}`} title="Keep proportions" onClick={() => setLock(!lock)}><Icon name={lock ? 'lock' : 'lock-open'} size={16} /></button>
                      <label className="pc-pb">%<input key={'p' + gen + sel.join()} type="number" disabled={!on || busy} defaultValue={100} onBlur={(e) => { if (+e.target.value !== 100) void scalePct(+e.target.value, +e.target.value) }} onKeyDown={(e) => { if (e.key === 'Enter') (e.target as HTMLInputElement).blur() }} /></label>
                      <span className="pc-sep" />
                      <label className="pc-pb" title="Turn by this many degrees (clockwise)">↻<input type="number" value={rotIn} onChange={(e) => setRotIn(+e.target.value)} disabled={!on || busy} /></label>
                      <button className="pc-btn sm" disabled={!on || busy} onClick={() => rotateBy(rotIn)}>Rotate</button>
                      <label className="pc-pb" title="Skew horizontally (degrees)">⇋<input key={'sh' + gen} type="number" disabled={!on || busy} defaultValue={0} onBlur={(e) => { if (+e.target.value) skewBy(+e.target.value, 0); e.target.value = '0' }} /></label>
                      <label className="pc-pb" title="Skew vertically (degrees)">⇅<input key={'sv' + gen} type="number" disabled={!on || busy} defaultValue={0} onBlur={(e) => { if (+e.target.value) skewBy(0, +e.target.value); e.target.value = '0' }} /></label>
                      <span className="pc-sep" />
                      <button className="pc-iconbtn" title="Flip left–right" disabled={!on || busy} onClick={() => flip('h')}><Icon name="flip-horizontal-2" size={17} /></button>
                      <button className="pc-iconbtn" title="Flip top–bottom" disabled={!on || busy} onClick={() => flip('v')}><Icon name="flip-vertical-2" size={17} /></button>
                      <button className="pc-btn sm" title="Mirror copy to the right" disabled={!on || busy} onClick={() => void mirrorCopy('h')}>Mirror ⇆</button>
                      <button className="pc-btn sm" title="Mirror copy below" disabled={!on || busy} onClick={() => void mirrorCopy('v')}>Mirror ⇅</button>
                      <button className="pc-iconbtn" title="Duplicate (Ctrl+D)" disabled={!on || busy} onClick={() => void duplicate()}><Icon name="copy" size={17} /></button>
                      {selObj?.form && <button className="pc-iconbtn" title="Ungroup artwork so its parts can be picked" disabled={busy} onClick={() => void ungroup()}><Icon name="ungroup" size={17} /></button>}
                      <span className="grow" />
                      {tool === 'free' && (
                        <select className="pc-sel" style={{ width: 130 }} value={freeMode} onChange={(e) => setFreeMode(e.target.value as typeof freeMode)}>
                          <option value="rotate">Free rotation</option><option value="reflect">Free angle reflection</option><option value="scale">Free scale</option><option value="skew">Free skew</option>
                        </select>
                      )}
                      <button className={`pc-iconbtn${snapOn ? ' on' : ''}`} title="Snap to objects, page and guidelines" onClick={() => setSnapOn(!snapOn)}><Icon name="magnet" size={17} /></button>
                      <button className={`pc-iconbtn${gridOn ? ' on' : ''}`} title="Snap to grid" onClick={() => setGridOn(!gridOn)}><Icon name="grid" size={17} /></button>
                      {gridOn && <label className="pc-pb" title="Grid step (mm)"><input type="number" value={gridMm} min={1} onChange={(e) => setGridMm(Math.max(1, +e.target.value || 10))} /></label>}
                      <span className="pc-hint" style={{ margin: 0 }}>{selObjs.length ? `${selObjs.length} selected` : 'Nothing selected'}{handleMode === 'rotate' ? ' · rotate/skew handles' : ''}</span>
                    </div>
                  )
                })()}
                <div style={{ position: 'relative', height: 0, zIndex: 5 }}>
                {ds && (
                  <div className="pc-floattools" style={{ top: 12 }}>
                    <button className={`pc-iconbtn${tool === 'pick' ? ' on' : ''}`} title="Pick tool — select, move, resize; click again to rotate / skew" onClick={() => setTool('pick')}><Icon name="pointer" size={19} /></button>
                    <button className={`pc-iconbtn${tool === 'lasso' ? ' on' : ''}`} title="Freehand Pick — draw around what you want" onClick={() => setTool('lasso')}><Icon name="lasso" size={19} /></button>
                    <button className={`pc-iconbtn${tool === 'free' ? ' on' : ''}`} title="Free Transform — rotate, reflect, scale, skew with the mouse" onClick={() => setTool('free')}><Icon name="move-3d" size={19} /></button>
                    <button className={`pc-iconbtn${tool === 'edit' ? ' on' : ''}`} title="Edit text — click any text and type" onClick={() => setTool('edit')}><Icon name="text-cursor-input" size={19} /></button>
                    <button className={`pc-iconbtn${tool === 'zoom' ? ' on' : ''}`} title="Zoom tool — click to zoom in, Shift+click to zoom out" onClick={() => setTool('zoom')}><Icon name="zoom-in" size={19} /></button>
                    <button className={`pc-iconbtn${tool === 'hand' ? ' on' : ''}`} title="Hand tool" onClick={() => setTool('hand')}><Icon name="hand" size={19} /></button>
                  </div>
                )}
                </div>
                <div className="pc-scroll" ref={scroller} onScroll={onScrollPages}>
                  {!ds ? (
                    <div className="pc-welcome">
                      <h1>Edit a PDF</h1>
                      <div className="pc-hint">Change text and pictures, add text, images, links, header, footer and watermark — right on the page.</div>
                      <div className="pc-cards">
                        <button className="pc-card" onClick={openFile}><b><Icon name="folder-open" size={20} />Open file</b><div className="pc-hint">Choose the PDF to edit. Your original stays untouched until you save.</div></button>
                      </div>
                    </div>
                  ) : (
                    <div className="pc-page-wrap" style={{ flexDirection: 'column', alignItems: 'center', gap: 18 }}>
                      {Array.from({ length: ds.pages }, (_, i) => i + 1).map((pn) => (
                        <div key={pn} data-pg={pn} style={{ position: 'relative', flex: 'none' }}>
                          {pn === page && imgPage === page ? (
                        <>
                      {img && (
                        <div
                          ref={stage}
                          onMouseDown={onDown}
                          onMouseMove={onMove}
                          onMouseUp={onUp}
                          onMouseLeave={() => setDrag(null)}
                          style={{ position: 'relative', width: img.w, height: img.h, boxShadow: '0 2px 12px rgba(0,0,0,.25)', background: '#fff', cursor: drag?.mode === 'pan' ? 'grabbing' : cursor, userSelect: 'none', opacity: busy ? 0.8 : 1 }}
                        >
                          <img src={img.url} width={img.w} height={img.h} alt="" draggable={false} style={{ display: 'block' }} />
                          {selectable && objs.map((o) => {
                            const on = sel.includes(o.key)
                            const isTxt = isTxtObj(o)
                            const mv = drag && drag.mode === 'move' && on ? drag : null
                            const mx = mv ? mv.x1 - mv.x0 : 0
                            const my = mv ? mv.y1 - mv.y0 : 0
                            if (editing?.key === o.key) return null
                            return (
                              <div
                                key={o.key}
                                onMouseDown={(e) => onObjDown(e, o)}
                                onDoubleClick={(e) => { e.stopPropagation(); if (isTxt) void startEdit(o) }}
                                onMouseEnter={(e) => { if (!on && !drag) e.currentTarget.style.outline = '1px solid #2f6fe4' }}
                                onMouseLeave={(e) => { if (!on) e.currentTarget.style.outline = 'none' }}
                                style={{ position: 'absolute', left: (o.rect[0] + mx) * zoom, top: (o.rect[1] + my) * zoom, width: (o.rect[2] - o.rect[0]) * zoom, height: (o.rect[3] - o.rect[1]) * zoom, outline: on ? '1px solid #2f6fe4' : 'none', background: on ? 'rgba(47,111,228,.06)' : 'transparent', cursor: tool === 'edit' && isTxt ? 'text' : tool === 'free' || tool === 'lasso' ? 'crosshair' : 'move', opacity: drag?.copy && on ? 0.6 : 1 }}
                              />
                            )
                          })}
                          {selectable && bbox && !editing && pivotPt && (() => {
                            const m = drag && drag.mode !== 'move' && drag.mode !== 'marquee' && drag.mode !== 'lasso' && drag.mode !== 'pivot' && drag.mode !== 'guide' ? dragMat(drag) : null
                            const mx = drag && drag.mode === 'move' ? drag.x1 - drag.x0 : 0
                            const my = drag && drag.mode === 'move' ? drag.y1 - drag.y0 : 0
                            const [a, b, c, f] = [bbox[0] + mx, bbox[1] + my, bbox[2] + mx, bbox[3] + my]
                            const poly = m ? corners(bbox).map(([x, y]) => apply(m, x, y)) : null
                            const rotating = handleMode === 'rotate'
                            const hs: [string, number, number, string][] = rotating
                              ? [['nw', a, b, 'crosshair'], ['ne', c, b, 'crosshair'], ['se', c, f, 'crosshair'], ['sw', a, f, 'crosshair'], ['n', (a + c) / 2, b, 'ew-resize'], ['s', (a + c) / 2, f, 'ew-resize'], ['e', c, (b + f) / 2, 'ns-resize'], ['w', a, (b + f) / 2, 'ns-resize']]
                              : [['nw', a, b, 'nwse-resize'], ['n', (a + c) / 2, b, 'ns-resize'], ['ne', c, b, 'nesw-resize'], ['e', c, (b + f) / 2, 'ew-resize'], ['se', c, f, 'nwse-resize'], ['s', (a + c) / 2, f, 'ns-resize'], ['sw', a, f, 'nesw-resize'], ['w', a, (b + f) / 2, 'ew-resize']]
                            const textOnly = selObjs.every((o) => o.kind === 'text')
                            const showHandles = tool !== 'free' && tool !== 'lasso' && !drag
                            return (
                              <svg style={{ position: 'absolute', inset: 0, width: '100%', height: '100%', pointerEvents: 'none', overflow: 'visible' }}>
                                <rect x={a * zoom} y={b * zoom} width={(c - a) * zoom} height={(f - b) * zoom} fill="none" stroke="#2f6fe4" strokeWidth={1.5} strokeDasharray={m ? '4 3' : undefined} opacity={m ? 0.4 : 1} />
                                {poly && <polygon points={poly.map(([x, y]) => `${x * zoom},${y * zoom}`).join(' ')} fill="rgba(47,111,228,.10)" stroke="#2f6fe4" strokeWidth={1.5} />}
                                {drag && drag.mode === 'free' && freeMode === 'reflect' && <line x1={drag.x0 * zoom} y1={drag.y0 * zoom} x2={drag.x1 * zoom} y2={drag.y1 * zoom} stroke="#e4572f" strokeWidth={1.5} strokeDasharray="5 3" />}
                                {showHandles && hs.filter(([k]) => !textOnly || (!rotating && (k === 'e' || k === 'w'))).map(([k, x, y, cur]) => (
                                  rotating
                                    ? k.length === 2
                                      ? <circle key={k} cx={x * zoom} cy={y * zoom} r={6} fill="#fff" stroke="#2f6fe4" strokeWidth={1.5} style={{ cursor: cur, pointerEvents: 'auto' }} onMouseDown={(e) => onHandleDown(e, k)} />
                                      : <polygon key={k} points={`${x * zoom},${y * zoom - 6} ${x * zoom + 6},${y * zoom} ${x * zoom},${y * zoom + 6} ${x * zoom - 6},${y * zoom}`} fill="#fff" stroke="#2f6fe4" strokeWidth={1.5} style={{ cursor: cur, pointerEvents: 'auto' }} onMouseDown={(e) => onHandleDown(e, k)} />
                                    : <rect key={k} x={x * zoom - 5} y={y * zoom - 5} width={10} height={10} fill="#fff" stroke="#2f6fe4" strokeWidth={1.5} style={{ cursor: cur, pointerEvents: 'auto' }} onMouseDown={(e) => onHandleDown(e, k)} />
                                ))}
                                {showHandles && rotating && (
                                  <g style={{ cursor: 'move', pointerEvents: 'auto' }} onMouseDown={(e) => { e.stopPropagation(); setDrag({ mode: 'pivot', x0: 0, y0: 0, x1: 0, y1: 0 }) }}>
                                    <circle cx={pivotPt[0] * zoom} cy={pivotPt[1] * zoom} r={7} fill="rgba(255,255,255,.8)" stroke="#e4572f" strokeWidth={1.5} />
                                    <circle cx={pivotPt[0] * zoom} cy={pivotPt[1] * zoom} r={2} fill="#e4572f" />
                                  </g>
                                )}
                              </svg>
                            )
                          })()}
                          {drag && drag.mode === 'marquee' && (
                            <div style={{ position: 'absolute', left: Math.min(drag.x0, drag.x1) * zoom, top: Math.min(drag.y0, drag.y1) * zoom, width: Math.abs(drag.x1 - drag.x0) * zoom, height: Math.abs(drag.y1 - drag.y0) * zoom, border: '1px dashed #2f6fe4', background: 'rgba(47,111,228,.08)', pointerEvents: 'none' }} />
                          )}
                          {drag && drag.mode === 'lasso' && drag.pts && (
                            <svg style={{ position: 'absolute', inset: 0, width: '100%', height: '100%', pointerEvents: 'none', overflow: 'visible' }}>
                              <polygon points={drag.pts.map(([x, y]) => `${x * zoom},${y * zoom}`).join(' ')} fill="rgba(47,111,228,.10)" stroke="#2f6fe4" strokeWidth={1.5} strokeDasharray="4 3" />
                            </svg>
                          )}
                          {guides.map((g, i) => {
                            const live = drag && drag.mode === 'guide' && drag.gi === i
                            if (live) return null
                            return (
                              <div key={i} title="Guideline — drag to move, drag off the page or double-click to remove" onMouseDown={(e) => onGuideDown(e, g.a, i)} onDoubleClick={() => setGuides(guides.filter((_, j) => j !== i))}
                                style={g.a === 'x' ? { position: 'absolute', left: g.p * zoom - 4, top: 0, width: 9, height: '100%', cursor: 'col-resize', zIndex: 3, borderLeft: '4px solid transparent', boxSizing: 'border-box', background: 'linear-gradient(#18a0a0,#18a0a0) center/1px 100% no-repeat' } : { position: 'absolute', top: g.p * zoom - 4, left: 0, height: 9, width: '100%', cursor: 'row-resize', zIndex: 3, background: 'linear-gradient(#18a0a0,#18a0a0) center/100% 1px no-repeat' }} />
                            )
                          })}
                          {drag && drag.mode === 'guide' && (drag.ga === 'x'
                            ? <div style={{ position: 'absolute', left: drag.x1 * zoom, top: 0, width: 1, height: '100%', background: '#18a0a0', pointerEvents: 'none' }} />
                            : <div style={{ position: 'absolute', top: drag.y1 * zoom, left: 0, height: 1, width: '100%', background: '#18a0a0', pointerEvents: 'none' }} />)}
                          {snapLines.map((s, i) => (s.a === 'x'
                            ? <div key={i} style={{ position: 'absolute', left: s.p * zoom, top: 0, width: 1, height: '100%', background: '#e4572f', pointerEvents: 'none' }} />
                            : <div key={i} style={{ position: 'absolute', top: s.p * zoom, left: 0, height: 1, width: '100%', background: '#e4572f', pointerEvents: 'none' }} />))}
                          {selectable && !editing && (
                            <>
                              <div title="Drag down from here for a horizontal guideline" onMouseDown={(e) => onGuideDown(e, 'y', -1)} style={{ position: 'absolute', left: 0, top: -14, width: '100%', height: 12, cursor: 'row-resize', background: 'repeating-linear-gradient(90deg,#c9c9d0 0 1px,transparent 1px 10px)' }} />
                              <div title="Drag right from here for a vertical guideline" onMouseDown={(e) => onGuideDown(e, 'x', -1)} style={{ position: 'absolute', top: 0, left: -14, height: '100%', width: 12, cursor: 'col-resize', background: 'repeating-linear-gradient(0deg,#c9c9d0 0 1px,transparent 1px 10px)' }} />
                            </>
                          )}
                          {editing && (() => {
                            const o = objs.find((x) => x.key === editing.key)
                            if (!o) return null
                            return (
                              <textarea
                                autoFocus
                                value={editing.value}
                                onChange={(e) => setEditing({ ...editing, value: e.target.value })}
                                onBlur={commitEdit}
                                onKeyDown={(e) => { if (e.key === 'Escape') void cancelEdit(); else if (e.key === 'Enter' && (e.ctrlKey || !e.shiftKey)) { e.preventDefault(); void commitEdit() } }}
                                onMouseDown={(e) => e.stopPropagation()}
                                style={{ position: 'absolute', left: o.rect[0] * zoom - 2, top: o.rect[1] * zoom - 2, width: Math.max(80, (o.rect[2] - o.rect[0]) * zoom + 12), minHeight: (o.rect[3] - o.rect[1]) * zoom + 4, font: `${fontPx(o)}px/1.2 ${fmt.font === 'times' ? 'Times New Roman, serif' : fmt.font === 'courier' ? 'Courier New, monospace' : 'Arial, sans-serif'}`, color: '#111', background: 'rgba(255,255,255,.96)', border: '2px solid #2f6fe4', borderRadius: 2, padding: 0, resize: 'none', outline: 'none', overflow: 'hidden', zIndex: 4 }}
                              />
                            )
                          })()}
                          {drag && drag.mode === 'draw' && (
                            <div style={{ position: 'absolute', left: Math.min(drag.x0, drag.x1) * zoom, top: Math.min(drag.y0, drag.y1) * zoom, width: Math.abs(drag.x1 - drag.x0) * zoom, height: Math.abs(drag.y1 - drag.y0) * zoom, border: '1.5px dashed #2f6fe4', background: 'rgba(47,111,228,.08)', pointerEvents: 'none' }} />
                          )}
                        </div>
                      )}
                        </>
                          ) : (
                            <div style={{ position: 'relative', width: img?.w ?? 500, height: img?.h ?? 700, background: '#fff', boxShadow: '0 2px 12px rgba(0,0,0,.25)', display: 'grid', placeItems: 'center', color: '#aaa', fontSize: 12 }}>
                              {cache[`${gen}|${zoom}|${pn}`] ? <img src={cache[`${gen}|${zoom}|${pn}`].url} width={img?.w} height={img?.h} alt="" draggable={false} style={{ display: 'block' }} /> : <span>Page {pn}</span>}
                              {pn !== page && <div onMouseDown={() => { if (!drag) { setPage(pn); setSel([]) } }} style={{ position: 'absolute', inset: 0, cursor: 'pointer' }} />}
                            </div>
                          )}
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              </div>
              {ds && (
                <div className="pc-rail">
                  <input className="pc-pageno" value={page} onChange={(e) => { const v = parseInt(e.target.value, 10); if (v >= 1 && v <= ds.pages) { setPage(v); setSel([]) } }} />
                  <span>{ds.pages}</span>
                  <button className="pc-iconbtn" title="Previous page" disabled={page < 2} onClick={() => { setPage(page - 1); setSel([]) }}><Icon name="chevron-up" size={18} /></button>
                  <button className="pc-iconbtn" title="Next page" disabled={page >= ds.pages} onClick={() => { setPage(page + 1); setSel([]) }}><Icon name="chevron-down" size={18} /></button>
                  <span style={{ marginTop: 8 }}>{Math.round(zoom * 100)}%</span>
                  <button className="pc-iconbtn" title="Fit to width" onClick={fit}><Icon name="scan" size={18} /></button>
                  <button className="pc-iconbtn" title="Zoom in" onClick={() => setZoom(Math.min(4, +(zoom + 0.25).toFixed(2)))}><Icon name="zoom-in" size={18} /></button>
                  <button className="pc-iconbtn" title="Zoom out" onClick={() => setZoom(Math.max(0.3, +(zoom - 0.25).toFixed(2)))}><Icon name="zoom-out" size={18} /></button>
                </div>
              )}
            </div>
          )}
        </div>
      </div>

      {dlg === 'hf' && (
        <Modal title={`${hf.update ? 'Update' : 'Add'} Header and Footer`} wide onClose={() => setDlg(null)} onOk={doHf} ok={hf.update ? 'Update' : 'Add'} busy={busy}>
          <div className="pc-lab" style={{ marginBottom: 4 }}>Header and footer text</div>
          {(['header', 'footer'] as const).map((h) => (
            <div className="pc-grid2" key={h} style={{ marginBottom: 6 }}>
              {(['left', 'center', 'right'] as const).map((s) => {
                const k = `${h}_${s}` as 'header_left'
                return <input key={k} className="pc-in" placeholder={`${h} ${s}`} value={hf[k]} onChange={(e) => setHf({ ...hf, [k]: e.target.value })} />
              })}
            </div>
          ))}
          <div style={{ display: 'flex', gap: 8, margin: '4px 0 10px' }}>
            <button className="pc-btn" onClick={() => setHf({ ...hf, footer_center: (hf.footer_center + '<<1>>') })}>Insert Page Number</button>
            <button className="pc-btn" onClick={() => setHf({ ...hf, footer_right: (hf.footer_right + '<<m/d/yyyy>>') })}>Insert Date</button>
          </div>
          <div className="pc-grid2">
            <Field label="Font"><select className="pc-sel" value={hf.font} onChange={(e) => setHf({ ...hf, font: e.target.value })}><option>Helvetica</option><option>Times</option><option>Courier</option></select></Field>
            <Field label="Size"><input className="pc-in" type="number" value={hf.font_size} onChange={(e) => setHf({ ...hf, font_size: +e.target.value || 10 })} /></Field>
            <Field label="Colour"><input className="pc-in" type="color" style={{ padding: 2 }} value={hf.color} onChange={(e) => setHf({ ...hf, color: e.target.value })} /></Field>
            <Field label="Top margin"><input className="pc-in" type="number" value={hf.top} onChange={(e) => setHf({ ...hf, top: +e.target.value })} /></Field>
            <Field label="Bottom margin"><input className="pc-in" type="number" value={hf.bottom} onChange={(e) => setHf({ ...hf, bottom: +e.target.value })} /></Field>
            <Field label="Start page number"><input className="pc-in" type="number" value={hf.start_number} onChange={(e) => setHf({ ...hf, start_number: +e.target.value || 1 })} /></Field>
            <Field label="Left margin"><input className="pc-in" type="number" value={hf.left} onChange={(e) => setHf({ ...hf, left: +e.target.value })} /></Field>
            <Field label="Right margin"><input className="pc-in" type="number" value={hf.right} onChange={(e) => setHf({ ...hf, right: +e.target.value })} /></Field>
          </div>
          <label className="pc-radio"><input type="checkbox" checked={hf.shrink} onChange={(e) => setHf({ ...hf, shrink: e.target.checked })} />Shrink the page content to make room for the header and footer</label>
          <div className="pc-lab" style={{ marginTop: 8 }}>Page Range Options</div>
          <label className="pc-radio"><input type="radio" checked={hf.scope === 'all'} onChange={() => setHf({ ...hf, scope: 'all' })} />All pages</label>
          <label className="pc-radio"><input type="radio" checked={hf.scope === 'current'} onChange={() => setHf({ ...hf, scope: 'current' })} />Page {page} only</label>
        </Modal>
      )}
      {dlg === 'wm' && (
        <Modal title="Add Watermark" onClose={() => setDlg(null)} onOk={doWm} ok="Add" busy={busy}>
          <Field label="Text"><input className="pc-in" value={wm.text} onChange={(e) => setWm({ ...wm, text: e.target.value })} /></Field>
          <div className="pc-grid2">
            <Field label="Size"><input className="pc-in" type="number" value={wm.font_size} onChange={(e) => setWm({ ...wm, font_size: +e.target.value || 48 })} /></Field>
            <Field label="Rotation"><input className="pc-in" type="number" value={wm.rotation} onChange={(e) => setWm({ ...wm, rotation: +e.target.value })} /></Field>
            <Field label="Opacity %"><input className="pc-in" type="number" min={1} max={100} value={wm.opacity} onChange={(e) => setWm({ ...wm, opacity: +e.target.value || 25 })} /></Field>
          </div>
          <label className="pc-radio"><input type="radio" checked={!wm.behind} onChange={() => setWm({ ...wm, behind: false })} />Appear on top of page</label>
          <label className="pc-radio"><input type="radio" checked={wm.behind} onChange={() => setWm({ ...wm, behind: true })} />Appear behind page</label>
          <div className="pc-lab" style={{ marginTop: 8 }}>Page Range Options</div>
          <label className="pc-radio"><input type="radio" checked={wm.scope === 'all'} onChange={() => setWm({ ...wm, scope: 'all' })} />All pages</label>
          <label className="pc-radio"><input type="radio" checked={wm.scope === 'current'} onChange={() => setWm({ ...wm, scope: 'current' })} />Page {page} only</label>
        </Modal>
      )}
      {dlg === 'bg' && (
        <Modal title="Add Background" onClose={() => setDlg(null)} onOk={doBg} ok="Add" busy={busy}>
          <div className="pc-grid2">
            <Field label="Colour"><input className="pc-in" type="color" style={{ padding: 2 }} value={bg.color} onChange={(e) => setBg({ ...bg, color: e.target.value })} /></Field>
            <Field label="Opacity %"><input className="pc-in" type="number" min={1} max={100} value={bg.opacity} onChange={(e) => setBg({ ...bg, opacity: +e.target.value || 100 })} /></Field>
          </div>
          <div className="pc-lab" style={{ marginTop: 8 }}>Page Range Options</div>
          <label className="pc-radio"><input type="radio" checked={bg.scope === 'all'} onChange={() => setBg({ ...bg, scope: 'all' })} />All pages</label>
          <label className="pc-radio"><input type="radio" checked={bg.scope === 'current'} onChange={() => setBg({ ...bg, scope: 'current' })} />Page {page} only</label>
        </Modal>
      )}
      {dlg === 'rotate' && (
        <Modal title="Rotate Pages" onClose={() => setDlg(null)} onOk={doRotate} ok="Rotate" busy={busy}>
          <Field label="Direction">
            <select className="pc-sel" value={rot.degrees} onChange={(e) => setRot({ ...rot, degrees: +e.target.value })}>
              <option value={90}>Clockwise 90 degrees</option><option value={-90}>Counterclockwise 90 degrees</option><option value={180}>180 degrees</option>
            </select>
          </Field>
          <Field label="Pages">
            <select className="pc-sel" value={rot.scope} onChange={(e) => setRot({ ...rot, scope: e.target.value })}>
              <option value="current">Page {page}</option><option value="all">All pages</option><option value="odd">Odd pages</option><option value="even">Even pages</option>
            </select>
          </Field>
        </Modal>
      )}
      {dlg === 'insert' && (
        <Modal title="Insert Pages" onClose={() => setDlg(null)} onOk={doInsert} ok="Insert" busy={busy}>
          <label className="pc-radio"><input type="radio" checked={ins.kind === 'blank'} onChange={() => setIns({ ...ins, kind: 'blank' })} />Blank page</label>
          <label className="pc-radio"><input type="radio" checked={ins.kind === 'file'} onChange={() => setIns({ ...ins, kind: 'file' })} />Pages from a PDF file</label>
          {ins.kind === 'file' && (
            <button className="pc-btn" style={{ margin: '4px 0 8px' }} onClick={async () => { const p = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] }); if (typeof p === 'string') setIns({ ...ins, path: p }) }}>
              {ins.path ? ins.path.split(/[\\/]/).pop() : 'Choose PDF…'}
            </button>
          )}
          <Field label="Location">
            <select className="pc-sel" value={ins.where} onChange={(e) => setIns({ ...ins, where: e.target.value })}>
              <option value="after">After page {page}</option><option value="before">Before page {page}</option>
            </select>
          </Field>
        </Modal>
      )}
      {dlg === 'delete' && (
        <Modal title="Delete Pages" onClose={() => setDlg(null)} onOk={doDelete} ok="Delete" busy={busy}>
          <Field label="Pages (e.g. 2, 5-7)"><input className="pc-in" value={pgs} onChange={(e) => setPgs(e.target.value)} /></Field>
          <div className="pc-hint">You can undo this until you save.</div>
        </Modal>
      )}
      {dlg === 'extract' && (
        <Modal title="Extract Pages" onClose={() => setDlg(null)} onOk={doExtract} ok="Extract" busy={busy}>
          <Field label="Pages (e.g. 2, 5-7)"><input className="pc-in" value={pgs} onChange={(e) => setPgs(e.target.value)} /></Field>
          <label className="pc-radio"><input type="checkbox" checked={ext.separate} onChange={(e) => setExt({ ...ext, separate: e.target.checked })} />Extract pages as separate files</label>
          <label className="pc-radio"><input type="checkbox" checked={ext.del} onChange={(e) => setExt({ ...ext, del: e.target.checked })} />Delete pages after extracting</label>
        </Modal>
      )}
      {dlg === 'link' && (
        <Modal title="Add Link" onClose={() => setDlg(null)} onOk={doLink} ok="Add" busy={busy}>
          <Field label="Web address, or a page number to jump to"><input className="pc-in" autoFocus value={url} onChange={(e) => setUrl(e.target.value)} /></Field>
        </Modal>
      )}
    </div>
  )
}
