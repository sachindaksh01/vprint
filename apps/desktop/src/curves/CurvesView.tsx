import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useCommands } from '../keys'
import { invoke } from '@tauri-apps/api/core'
import { listen } from '@tauri-apps/api/event'
import { open } from '@tauri-apps/plugin-dialog'
import * as pdfjs from 'pdfjs-dist'
import { PDFJS_OPTIONS } from '../pdfjsOptions'
import { Card, Check, Expander, Num, Seg } from '../ui'
import './curves.css'
import {
  DEFAULT_OPTIONS, DEFAULT_SPEC, FORMATS, GROUPS, MODES, PROFILES, STATUS_LABEL, STATUS_TONE,
  type Comparison, type Format, type Mode, type Options, type PageCompare, type Profile, type Report, type RunOut, type Spec, type Tools,
} from './types'

/* ───────── pdf.js pages ───────── */

const docs = new Map<string, Promise<pdfjs.PDFDocumentProxy>>()
function loadDoc(path: string) {
  let p = docs.get(path)
  if (!p) {
    p = invoke<ArrayBuffer>('read_pdf_bytes', { path }).then((b) => pdfjs.getDocument({ data: new Uint8Array(b), ...PDFJS_OPTIONS }).promise)
    p.catch(() => docs.delete(path))
    docs.set(path, p)
  }
  return p
}
function forget(path: string) {
  const p = docs.get(path)
  docs.delete(path)
  p?.then((d) => d.loadingTask.destroy()).catch(() => {})
}

/** One page drawn by pdf.js; `scale` = CSS pixels per PDF point. */
function PageCanvas(props: { path: string; page: number; scale: number; label?: string }) {
  const ref = useRef<HTMLCanvasElement>(null)
  const [err, setErr] = useState('')
  useEffect(() => {
    let dead = false
    let task: pdfjs.RenderTask | null = null
    loadDoc(props.path)
      .then(async (d) => {
        if (dead) return
        const pg = await d.getPage(Math.min(props.page, d.numPages))
        const dpr = window.devicePixelRatio || 1
        const vp = pg.getViewport({ scale: props.scale * dpr })
        const c = ref.current
        if (!c || dead) return
        c.width = Math.max(1, Math.floor(vp.width))
        c.height = Math.max(1, Math.floor(vp.height))
        c.style.width = `${vp.width / dpr}px`
        c.style.height = `${vp.height / dpr}px`
        task = pg.render({ canvas: c, canvasContext: c.getContext('2d')!, viewport: vp })
        await task.promise
        setErr('')
      })
      .catch((e) => { if (!dead && !String(e).includes('cancel')) setErr(String(e)) })
    return () => { dead = true; task?.cancel() }
  }, [props.path, props.page, props.scale])
  return (
    <div className="cv-page">
      {props.label && <div className="cv-plabel">{props.label}</div>}
      {err ? <div className="cv-err">{err}</div> : <canvas ref={ref} />}
    </div>
  )
}

function Thumb(props: { path: string; page: number; on: boolean; onClick: () => void }) {
  return (
    <button className={`cv-thumb${props.on ? ' on' : ''}`} onClick={props.onClick}>
      <PageCanvas path={props.path} page={props.page} scale={0.16} />
      <span>{props.page}</span>
    </button>
  )
}

/* ───────── helpers ───────── */

const base = (p: string) => p.split(/[\\/]/).pop() ?? p
const dir = (p: string) => p.replace(/[\\/][^\\/]*$/, '')
const stem = (p: string) => base(p).replace(/\.pdf$/i, '')
const kb = (n: number) => (n > 1048576 ? `${(n / 1048576).toFixed(1)} MB` : `${Math.max(1, Math.round(n / 1024))} KB`)
const mm = (pt: number) => (pt / 72 * 25.4).toFixed(1)
const yes = (b: boolean | null, enc: boolean) => (b === null ? (enc ? '—' : 'allowed') : b ? 'allowed' : 'denied')
let seq = 0

interface Job { id: string; path: string; status: 'waiting' | 'running' | 'done' | 'error' | 'cancelled'; error?: string; out?: RunOut; report?: Report; reportErr?: string }

type View = 'original' | 'processed' | 'side' | 'diff'
type Tab = 'analysis' | 'font' | 'text' | 'object' | 'image' | 'color' | 'processing' | 'export'
const TABS: [Tab, string][] = [['analysis', 'Analysis'], ['font', 'Font'], ['text', 'Text'], ['object', 'Object'], ['image', 'Image'], ['color', 'Color'], ['processing', 'Processing'], ['export', 'Export']]

function useStored<T>(key: string, init: T): [T, (v: T) => void] {
  const [v, setV] = useState<T>(() => {
    try {
      const s = localStorage.getItem(key)
      const v = s ? { ...init, ...JSON.parse(s) } : init
      // formats this version no longer has (SVG) are dropped from saved settings
      if (Array.isArray(v.formats)) v.formats = v.formats.filter((f: string) => ['cdr', 'pdf', 'eps', 'png'].includes(f))
      return v
    } catch { return init }
  })
  const set = useCallback((x: T) => { setV(x); try { localStorage.setItem(key, JSON.stringify(x)) } catch { /* full */ } }, [key])
  return [v, set]
}

/* ───────── view ───────── */

export function CurvesView(props: { flash: (t: string) => void }) {
  const { flash } = props
  const [tools, setTools] = useState<Tools | null>(null)
  const [jobs, setJobs] = useState<Job[]>([])
  const [sel, setSel] = useState('')
  const [page, setPage] = useState(1)
  const [view, setView] = useState<View>('original')
  const [zoom, setZoom] = useState<number | 'fit'>('fit')
  const [tab, setTab] = useState<Tab>('analysis')
  const [options, setOptions] = useStored<Options>('vprint.curves.options', DEFAULT_OPTIONS)
  const [spec, setSpec] = useStored<Spec>('vprint.curves.spec', DEFAULT_SPEC)
  const [outDir, setOutDir] = useState('')
  const [running, setRunning] = useState<string | null>(null)
  const [progress, setProgress] = useState<{ stage: string; frac: number } | null>(null)
  const [messages, setMessages] = useState<{ tone: 'err' | 'warn' | 'ok'; text: string; path?: string }[]>([])
  const [diff, setDiff] = useState<{ key: string; c: PageCompare | null; url: string; err: string; busy: boolean } | null>(null)
  const stopAll = useRef(false)
  const canvasRef = useRef<HTMLDivElement>(null)
  const [box, setBox] = useState({ w: 800, h: 600 })

  const job = jobs.find((j) => j.id === sel) ?? null
  const report = job?.report ?? null
  const processed = job?.out?.processed ?? ''
  const pageInfo = report?.pages[page - 1]

  useEffect(() => { invoke<Tools>('curves_tools').then(setTools).catch((e) => flash(String(e))) }, [flash])
  useEffect(() => {
    const un = listen<{ job: string; stage: string; frac: number }>('curves-progress', (e) => setProgress({ stage: e.payload.stage, frac: e.payload.frac }))
    return () => { un.then((f) => f()) }
  }, [])
  useEffect(() => {
    const el = canvasRef.current
    if (!el) return
    const ro = new ResizeObserver(() => setBox({ w: el.clientWidth, h: el.clientHeight }))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  const patch = (id: string, p: Partial<Job>) => setJobs((js) => js.map((j) => (j.id === id ? { ...j, ...p } : j)))
  const say = (tone: 'err' | 'warn' | 'ok', text: string, path?: string) => setMessages((m) => [{ tone, text, path }, ...m].slice(0, 200))

  const add = async () => {
    const r = await open({ multiple: true, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    const list = Array.isArray(r) ? r : typeof r === 'string' ? [r] : []
    const fresh: Job[] = list.filter((p) => !jobs.some((j) => j.path === p)).map((p) => ({ id: `c${Date.now()}-${++seq}`, path: p, status: 'waiting' }))
    if (!fresh.length) return
    setJobs((js) => [...js, ...fresh])
    if (!sel) { setSel(fresh[0].id); setPage(1); setView('original') }
    for (const j of fresh) {
      invoke<Report>('curves_analyse', { path: j.path })
        .then((rep) => patch(j.id, { report: rep }))
        .catch((e) => { patch(j.id, { reportErr: String(e) }); say('err', `${base(j.path)}: ${e}`) })
    }
  }

  const remove = (id: string) => {
    const j = jobs.find((x) => x.id === id)
    if (!j || j.status === 'running') return
    forget(j.path)
    if (j.out) forget(j.out.processed)
    setJobs((js) => js.filter((x) => x.id !== id))
    if (sel === id) setSel(jobs.find((x) => x.id !== id)?.id ?? '')
  }

  const outFor = (p: string) => outDir || `${dir(p)}\\${stem(p)}_Curves`

  const runOne = async (j: Job, s: Spec): Promise<boolean> => {
    patch(j.id, { status: 'running', error: undefined })
    setRunning(j.id)
    setProgress({ stage: `Starting ${base(j.path)}`, frac: 0 })
    try {
      const out = await invoke<RunOut>('curves_run', { job: j.id, path: j.path, options, spec: s, outDir: outFor(j.path) })
      if (j.out) forget(j.out.processed)
      patch(j.id, { status: 'done', out })
      const bad = out.exports.filter((e) => !e.ok)
      for (const e of bad) say('err', `${base(j.path)} — ${e.format.toUpperCase()}: ${e.error}`)
      for (const e of out.exports) for (const p of e.result?.problems ?? []) say('warn', `${base(j.path)} — ${p}`)
      for (const f of out.log.substitutedFonts) say('warn', `${base(j.path)} — font substituted: ${f}`)
      if (s.formats.length) say(bad.length ? 'warn' : 'ok', `${base(j.path)}: ${out.files.length} file(s) in ${out.outDir} (${out.seconds.toFixed(1)} s)`, out.zip ?? out.files[0])
      else say('ok', `${base(j.path)}: processed (${options.mode}) in ${out.seconds.toFixed(1)} s — see Processed and Difference views`)
      return true
    } catch (e) {
      const msg = String(e)
      const cancelled = msg.includes('Cancelled')
      patch(j.id, { status: cancelled ? 'cancelled' : 'error', error: msg })
      say(cancelled ? 'warn' : 'err', `${base(j.path)}: ${msg}`)
      return !cancelled
    } finally {
      setRunning(null)
      setProgress(null)
    }
  }

  const runAll = async (exports: boolean) => {
    if (running) return
    stopAll.current = false
    const s: Spec = exports ? spec : { ...spec, formats: [], zip: false }
    const list = exports ? jobs.filter((j) => j.report) : jobs.filter((j) => j.id === sel && j.report)
    for (const j of list) {
      if (stopAll.current) break
      const ok = await runOne(j, s)
      if (!ok) break
    }
    if (!exports) setView('processed')
  }

  const cancel = () => {
    stopAll.current = true
    if (running) invoke('curves_cancel', { job: running })
  }

  // difference view: same renderer for both sides
  const diffKey = `${job?.path}|${processed}|${page}`
  useEffect(() => {
    if (view !== 'diff' || !job || !processed || diff?.key === diffKey) return
    setDiff({ key: diffKey, c: null, url: '', err: '', busy: true })
    invoke<{ comparison: Comparison }>('curves_compare', { original: job.path, processed, page, dpi: 110 })
      .then(async (r) => {
        const pc = r.comparison.pages[0]
        const bytes = pc?.diffPng ? await invoke<ArrayBuffer>('read_pdf_bytes', { path: pc.diffPng }) : null
        const url = bytes ? URL.createObjectURL(new Blob([bytes], { type: 'image/png' })) : ''
        setDiff((d) => (d && d.key === diffKey ? { key: diffKey, c: pc ?? null, url, err: '', busy: false } : d))
      })
      .catch((e) => setDiff({ key: diffKey, c: null, url: '', err: String(e), busy: false }))
  }, [view, diffKey, job, processed, page, diff?.key])

  const pageCount = report?.pageCount ?? 0
  const pw = pageInfo ? (pageInfo.rotate % 180 ? pageInfo.heightPt : pageInfo.widthPt) : 595
  const ph = pageInfo ? (pageInfo.rotate % 180 ? pageInfo.widthPt : pageInfo.heightPt) : 842
  const cols = view === 'side' ? 2 : 1
  const fit = Math.max(0.05, Math.min((box.w - 48 - (cols - 1) * 16) / cols / pw, (box.h - 70) / ph))
  const scale = zoom === 'fit' ? fit : zoom
  const pct = Math.round((scale * 72 / 96) * 100)

  const warnings = useMemo(() => (report?.items ?? []).filter((i) => i.status === 'Warning' || i.status === 'Unsupported'), [report])
  const needsCorel = spec.formats.includes('cdr')
  const needsGs = spec.formats.includes('eps') || (spec.formats.includes('pdf') && spec.pdf.profiles.some((p) => p === 'printready' || p === 'pdfx1a' || p === 'pdfx4'))
  const blocked = tools && !tools.pdfium ? 'PDFium (pdfium.dll) could not be loaded — reinstall Vprint.' : needsGs && !tools?.ghostscript ? 'EPS, print-ready PDF and PDF/X are written by Ghostscript, which is not installed. Untick them, or install Ghostscript.' : needsCorel && !tools?.corel ? 'CDR needs CorelDRAW installed on this PC.' : ''

  const setS = <K extends keyof Spec>(k: K, v: Spec[K]) => setSpec({ ...spec, [k]: v })
  const setO = <K extends keyof Options>(k: K, v: Options[K]) => setOptions({ ...options, [k]: v })
  const toggleFormat = (f: Format) => setS('formats', spec.formats.includes(f) ? spec.formats.filter((x) => x !== f) : [...spec.formats, f])
  const toggleProfile = (p: Profile) => setS('pdf', { ...spec.pdf, profiles: spec.pdf.profiles.includes(p) ? spec.pdf.profiles.filter((x) => x !== p) : [...spec.pdf.profiles, p] })

  /* ───────── panels ───────── */

  const analysisTab = report && (
    <>
      <div className="cv-facts">
        <div><b>{report.pageCount}</b> page(s) · PDF {report.version} · {kb(report.fileSize)}</div>
        {pageInfo && <div>Page {page}: {mm(pageInfo.widthPt)} × {mm(pageInfo.heightPt)} mm · {pageInfo.orientation}{pageInfo.rotate ? ` · turned ${pageInfo.rotate}°` : ''}</div>}
        <div>Permissions: modify {yes(report.permissions.modify, report.permissions.encrypted)}, print {yes(report.permissions.print, report.permissions.encrypted)}, copy {yes(report.permissions.copy, report.permissions.encrypted)}{report.permissions.encrypted ? ' · encrypted' : ''}</div>
      </div>
      {report.corelRisks.length > 0 && (
        <div className="cv-box warn"><b>CorelDRAW risks</b>{report.corelRisks.map((r) => <div key={r}>• {r}</div>)}</div>
      )}
      {Object.entries(GROUPS).map(([g, title]) => (
        <Expander key={g} title={title} defaultOpen={g === 'a' || g === 'b'}>
          {report.items.filter((i) => i.group === g).map((i, k) => (
            <div key={k} className="cv-item">
              <span className="cv-chip" style={{ color: STATUS_TONE[i.status], borderColor: STATUS_TONE[i.status] }}>{STATUS_LABEL[i.status]}</span>
              <div><div className="cv-il">{i.label}</div>{i.detail && <div className="hint">{i.detail}{i.pages.length ? ` · page ${i.pages.slice(0, 12).join(', ')}${i.pages.length > 12 ? '…' : ''}` : ''}</div>}</div>
            </div>
          ))}
        </Expander>
      ))}
      {report.unsupported.length > 0 && <div className="cv-box err"><b>Not read</b>{report.unsupported.map((u) => <div key={u}>• {u}</div>)}</div>}
    </>
  )

  const fontTab = report && (
    report.fonts.length === 0 ? <div className="hint">No fonts — the file has no live text.</div> : (
      <div className="cv-list">
        {report.fonts.map((f, i) => (
          <div key={i} className={`cv-font${!f.info.embedded ? ' bad' : ''}`}>
            <div className="cv-fn">{f.info.name}</div>
            <div className="hint">{f.info.program || f.info.subtype}{f.info.cidSubtype ? ` · ${f.info.cidSubtype}` : ''} · {f.info.embedded ? (f.info.subset ? 'embedded subset' : 'embedded') : 'NOT embedded'} · {f.info.encoding}{f.info.toUnicode ? ' · Unicode map' : ''}</div>
            <div className="hint">Rights: {f.info.embeddingRights || 'Unknown'} · {f.glyphs} glyph(s) in {f.runs} run(s) · page {f.pages.slice(0, 10).join(', ')} · {f.sizes[0].toFixed(1)}–{f.sizes[1].toFixed(1)} pt{f.scripts.length ? ` · ${f.scripts.join(', ')}` : ''}</div>
            {f.sample && <div className="cv-sample">{f.sample}</div>}
            {f.issues.map((s) => <div key={s} className="cv-issue">⚠ {s}</div>)}
          </div>
        ))}
      </div>
    )
  )

  const textTab = report && (
    <>
      <table className="cv-tbl"><tbody>
        <tr><td>Text runs</td><td>{report.text.runs}</td></tr>
        <tr><td>Glyphs</td><td>{report.text.glyphs}</td></tr>
        <tr><td>Sizes</td><td>{report.text.runs ? `${report.text.minSize.toFixed(1)} – ${report.text.maxSize.toFixed(1)} pt` : '—'}</td></tr>
        <tr><td>Rotated / scaled / skewed</td><td>{report.text.rotatedRuns} / {report.text.scaledRuns} / {report.text.skewedRuns}</td></tr>
        <tr><td>Character / word spacing</td><td>{report.text.charSpacingRuns} / {report.text.wordSpacingRuns}</td></tr>
        <tr><td>Fill / stroke / fill+stroke</td><td>{report.text.renderModes[0]} / {report.text.renderModes[1]} / {report.text.renderModes[2]}</td></tr>
        <tr><td>Invisible (OCR layer)</td><td>{report.text.renderModes[3] + report.text.renderModes[7]}</td></tr>
        <tr><td>Clipping text</td><td>{report.text.renderModes[4] + report.text.renderModes[5] + report.text.renderModes[6]}</td></tr>
        <tr><td>Glyphs without Unicode</td><td>{report.text.noUnicodeGlyphs}</td></tr>
      </tbody></table>
      <Expander title={`Text runs (first ${report.text.samples.length})`}>
        <div className="cv-list">
          {report.text.samples.filter((s) => s.page === page || report.pageCount === 1).slice(0, 120).map((s, i) => (
            <div key={i} className="cv-run"><div>{s.text || '·'}</div><div className="hint">{s.font} · {s.size.toFixed(1)} pt{s.angle ? ` · ${s.angle.toFixed(0)}°` : ''}{s.renderMode ? ` · mode ${s.renderMode}` : ''} · {s.fill}</div></div>
          ))}
        </div>
      </Expander>
    </>
  )

  const objectTab = report && (
    <table className="cv-tbl"><tbody>
      <tr><td>Paths (filled / stroked)</td><td>{report.vectors.paths} ({report.vectors.filled} / {report.vectors.stroked})</td></tr>
      <tr><td>Lines / curves</td><td>{report.vectors.lines} / {report.vectors.curves}</td></tr>
      <tr><td>Clipping paths</td><td>{report.vectors.clipPaths}</td></tr>
      <tr><td>Complex paths</td><td>{report.vectors.complexPaths} (largest {report.vectors.maxSegments} segments)</td></tr>
      <tr><td>Hairlines</td><td>{report.vectors.hairlines}</td></tr>
      <tr><td>Dashed / even-odd</td><td>{report.vectors.dashed} / {report.vectors.evenOdd}</td></tr>
      <tr><td>Form objects</td><td>{report.vectors.forms}</td></tr>
      <tr><td>Gradients axial / radial</td><td>{report.effects.shadings[2]} / {report.effects.shadings[3]}</td></tr>
      <tr><td>Mesh / function shadings</td><td>{report.effects.shadings[1] + report.effects.shadings[4] + report.effects.shadings[5] + report.effects.shadings[6] + report.effects.shadings[7]}</td></tr>
      <tr><td>Transparency (alpha)</td><td>{report.effects.alphaOps}</td></tr>
      <tr><td>Blend modes</td><td>{report.effects.blendModes.join(', ') || '—'}</td></tr>
      <tr><td>Soft masks</td><td>{report.effects.softMasks + report.effects.imageSoftMasks}</td></tr>
      <tr><td>Transparency groups</td><td>{report.effects.groups}</td></tr>
      <tr><td>Tiling patterns</td><td>{report.effects.tilingPatterns}</td></tr>
    </tbody></table>
  )

  const imageTab = report && (
    report.images.length === 0 ? <div className="hint">No pictures.</div> : (
      <div className="cv-list">
        {report.images.map((im, i) => (
          <div key={i} className={`cv-run${Math.min(im.dpiX, im.dpiY) < 150 ? ' low' : ''}`}>
            <div>Page {im.page}: {im.widthPx} × {im.heightPx} px · {im.widthMm.toFixed(1)} × {im.heightMm.toFixed(1)} mm</div>
            <div className="hint">{Math.round(Math.min(im.dpiX, im.dpiY))} dpi · {im.colorSpace} · {im.bits} bit · {im.filter || 'raw'}{im.softMask ? ' · soft mask' : ''}{im.imageMask ? ' · stencil' : ''}{im.icc ? ' · ICC' : ''}{im.inline ? ' · inline' : ''}</div>
          </div>
        ))}
      </div>
    )
  )

  const colorTab = report && (
    <table className="cv-tbl"><tbody>
      <tr><td>CMYK</td><td>{report.colors.cmykOps}</td></tr>
      <tr><td>RGB</td><td>{report.colors.rgbOps}</td></tr>
      <tr><td>Gray</td><td>{report.colors.grayOps}</td></tr>
      <tr><td>Lab</td><td>{report.colors.labOps}</td></tr>
      <tr><td>Spot colours</td><td>{report.colors.spots.join(', ') || '—'}</td></tr>
      <tr><td>ICC profiles</td><td>{report.colors.iccProfiles.join(', ') || '—'}</td></tr>
      <tr><td>Output intent</td><td>{report.colors.outputIntents.join(', ') || '—'}</td></tr>
      <tr><td>Overprint</td><td>{report.colors.overprintOps}</td></tr>
    </tbody></table>
  )

  const log = job?.out?.log
  const processingTab = (
    <>
      <div className="cv-modes">
        {MODES.map(([m, t, d]) => (
          <button key={m} className={`cv-mode${options.mode === m ? ' on' : ''}`} onClick={() => setO('mode', m)}>
            <b>{t}</b><span>{d}</span>
          </button>
        ))}
      </div>
      <Check on={options.allowSubstitution} onChange={(v) => setO('allowSubstitution', v)}>Allow substitute fonts for fonts that are not embedded (each one is reported)</Check>
      {(options.mode === 'corel' || options.mode === 'visual') && (
        <>
          <div className="lbl">Resolution of the parts made into pictures (dpi)</div>
          <Num int value={options.dpi} min={72} max={1200} step={50} onChange={(v) => setO('dpi', v)} />
          <div className="lbl">Picture colour</div>
          <Seg value={options.rasterColor} options={[['auto', 'As the page'], ['cmyk', 'CMYK'], ['rgb', 'RGB']]} onChange={(v) => setO('rasterColor', v)} />
        </>
      )}
      {options.mode === 'corel' && <Check on={options.corelFlattenAlpha} onChange={(v) => setO('corelFlattenAlpha', v)}>Also flatten plain transparency (CorelDRAW keeps it, older versions may not)</Check>}
      {options.mode === 'visual' && <Check on={options.fullPageRaster} onChange={(v) => setO('fullPageRaster', v)}>Whole pages as one picture (nothing stays editable)</Check>}
      <button className="btn wide" style={{ marginTop: 10 }} disabled={!report || !!running || !tools?.pdfium} onClick={() => runAll(false)}>Process this file and preview</button>
      {log && (
        <div style={{ marginTop: 12 }}>
          <div className="lbl">Last run ({log.mode})</div>
          {log.steps.map((s, i) => <div key={i} className="cv-step">• {s}</div>)}
          {log.flatten.objects.length > 0 && (
            <Expander title={`${log.flatten.objects.length} object(s) made into pictures`} defaultOpen>
              {log.flatten.objects.map((o, i) => (
                <div key={i} className="cv-step">Page {o.page}: {o.kinds.join(', ')} — {o.mm[2]} × {o.mm[3]} mm at ({o.mm[0]}, {o.mm[1]}) · {o.areaPct}% of page · {o.dpi} dpi {o.color}</div>
              ))}
            </Expander>
          )}
        </div>
      )}
    </>
  )

  const exportTab = (
    <>
      <div className="cv-formats">
        {FORMATS.map(([f, t, d]) => (
          <button key={f} className={`cv-fmt${spec.formats.includes(f) ? ' on' : ''}`} title={d} onClick={() => toggleFormat(f)}>{t}</button>
        ))}
      </div>
      {spec.formats.length === 0 && <div className="hint">Choose one or more formats.</div>}
      {spec.formats.includes('cdr') && (
        <Card title="CDR" help="CorelDRAW opens the processed file and saves the .cdr itself, then opens it again to check it. No renamed files.">
          {!tools?.corel ? <div className="cv-box err">CorelDRAW was not found on this PC.</div> : <div className="hint">{tools.corel}</div>}
          {tools?.corelRunning && <div className="cv-box warn">CorelDRAW is open. Vprint opens its own documents in it and closes only those — save your work in CorelDRAW first.</div>}
          <div className="lbl">Save as version</div>
          <select className="cv-sel" value={spec.cdr.version} onChange={(e) => setS('cdr', { ...spec.cdr, version: +e.target.value })}>
            {[[0, 'This CorelDRAW'], [17, 'X7'], [18, 'X8'], [19, '2017'], [20, '2018'], [21, '2019'], [22, '2020'], [23, '2021'], [24, '2022'], [25, '2023']].map(([v, l]) => <option key={v} value={v}>{l}</option>)}
          </select>
        </Card>
      )}
      {spec.formats.includes('pdf') && (
        <Card title="PDF" help="PDF/X files pass Vprint's own structural checks; that is not a certified preflight.">
          {PROFILES.map(([p, l]) => <Check key={p} on={spec.pdf.profiles.includes(p)} onChange={() => toggleProfile(p)}>{l}</Check>)}
          {(spec.pdf.profiles.includes('printready')) && (
            <>
              <Check on={spec.pdf.toCmyk} onChange={(v) => setS('pdf', { ...spec.pdf, toCmyk: v })}>Print-ready: convert colours to CMYK</Check>
              <Check on={spec.pdf.keepSpots} onChange={(v) => setS('pdf', { ...spec.pdf, keepSpots: v })}>Keep spot colours</Check>
            </>
          )}
          {(spec.pdf.profiles.includes('pdfx1a') || spec.pdf.profiles.includes('pdfx4')) && (
            <>
              <div className="lbl">CMYK profile (ICC) for PDF/X</div>
              <div style={{ display: 'flex', gap: 6 }}>
                <input className="cv-in" value={spec.pdf.icc} placeholder="Ghostscript's default CMYK" onChange={(e) => setS('pdf', { ...spec.pdf, icc: e.target.value })} />
                <button className="btn" onClick={async () => { const p = await open({ filters: [{ name: 'ICC', extensions: ['icc', 'icm'] }] }); if (typeof p === 'string') setS('pdf', { ...spec.pdf, icc: p }) }}>…</button>
              </div>
              <div className="lbl">Output condition</div>
              <input className="cv-in" value={spec.pdf.outputCondition} onChange={(e) => setS('pdf', { ...spec.pdf, outputCondition: e.target.value })} />
            </>
          )}
          <div className="lbl">Pictures</div>
          <Seg value={spec.pdf.images} options={[['keep', 'Keep (lossless)'], ['jpeg', 'JPEG']]} onChange={(v) => setS('pdf', { ...spec.pdf, images: v })} />
          {spec.pdf.images === 'jpeg' && (<><div className="lbl">JPEG quality</div><Num int value={spec.pdf.jpegQuality} min={10} max={100} step={5} onChange={(v) => setS('pdf', { ...spec.pdf, jpegQuality: v })} /></>)}
          <div className="lbl">Lower pictures above (dpi, 0 = never)</div>
          <Num int value={spec.pdf.maxDpi} min={0} max={2400} step={50} onChange={(v) => setS('pdf', { ...spec.pdf, maxDpi: v })} />
        </Card>
      )}
      {spec.formats.includes('eps') && (
        <Card title="EPS" help="EPS has no transparency: transparent objects are made into pictures of their own area first; the rest stays vector.">
          <Check on={spec.eps.textToCurves} onChange={(v) => setS('eps', { ...spec.eps, textToCurves: v })}>Text as curves</Check>
          <Check on={spec.eps.cmyk} onChange={(v) => setS('eps', { ...spec.eps, cmyk: v })}>Convert colours to CMYK</Check>
          <div className="lbl">Bounding box</div>
          <Seg value={spec.eps.boundingBox} options={[['page', 'Whole page'], ['artwork', 'Artwork only']]} onChange={(v) => setS('eps', { ...spec.eps, boundingBox: v })} />
          <div className="lbl">Flattening resolution (dpi)</div>
          <Num int value={spec.eps.flattenDpi} min={72} max={1200} step={50} onChange={(v) => setS('eps', { ...spec.eps, flattenDpi: v })} />
        </Card>
      )}
      {spec.formats.includes('png') && (
        <Card title="PNG">
          <div className="lbl">Resolution</div>
          <Seg value={[150, 300, 600].includes(spec.png.dpi) ? spec.png.dpi : 0} options={[[150, '150'], [300, '300'], [600, '600'], [0, 'Custom']]} onChange={(v) => setS('png', { ...spec.png, dpi: v || 450 })} />
          {![150, 300, 600].includes(spec.png.dpi) && <Num int value={spec.png.dpi} min={36} max={2400} step={25} onChange={(v) => setS('png', { ...spec.png, dpi: v })} />}
          <div className="lbl">Background</div>
          <Seg value={spec.png.transparent ? 't' : 'w'} options={[['w', 'White'], ['t', 'Transparent']]} onChange={(v) => setS('png', { ...spec.png, transparent: v === 't' })} />
        </Card>
      )}
      {spec.formats.length > 0 && (
        <Card title="All formats">
          {spec.formats.some((f) => f !== 'pdf' && f !== 'cdr') && (<><div className="lbl">Pages (empty = all, e.g. 1,3-5)</div><input className="cv-in" value={spec.pages} onChange={(e) => setS('pages', e.target.value)} /></>)}
          <Check on={spec.compare} onChange={(v) => setS('compare', v)}>Compare every output with the original</Check>
          {spec.compare && (<><div className="lbl">Pages to compare</div><Num int value={spec.comparePages} min={1} max={50} onChange={(v) => setS('comparePages', v)} /></>)}
          <Check on={spec.zip} onChange={(v) => setS('zip', v)}>Put everything in one ZIP too</Check>
          <div className="lbl">Save in</div>
          <div style={{ display: 'flex', gap: 6 }}>
            <input className="cv-in" value={outDir} placeholder="A folder next to each PDF" onChange={(e) => setOutDir(e.target.value)} />
            <button className="btn" onClick={async () => { const p = await open({ directory: true }); if (typeof p === 'string') setOutDir(p) }}>…</button>
          </div>
        </Card>
      )}
      {blocked && <div className="cv-box err">{blocked}</div>}
      <button className="btn primary tall wide" disabled={!jobs.some((j) => j.report) || !!running || !spec.formats.length || !!blocked} onClick={() => runAll(true)}>
        {jobs.length > 1 ? `Export all ${jobs.length} files` : 'Export'}
      </button>
      {job?.out && job.out.exports.length > 0 && <Results out={job.out} />}
    </>
  )

  const tabBody: Record<Tab, React.ReactNode> = {
    analysis: analysisTab, font: fontTab, text: textTab, object: objectTab, image: imageTab, color: colorTab, processing: processingTab, export: exportTab,
  }

  const modeKeys: Mode[] = ['preserve', 'outline', 'corel', 'visual']
  useCommands({
    'curves.add': () => { void add() },
    'curves.process': () => { if (jobs.some((j) => j.report) && !running) void runAll(false) },
    'curves.export': () => { if (jobs.some((j) => j.report) && !running && spec.formats.length && !blocked) void runAll(true) },
    'curves.cancel': () => { if (running) cancel() },
    ...Object.fromEntries(modeKeys.map((m, i) => [`curves.mode${i + 1}`, () => setO('mode', m)])),
    'curves.compare': () => setView(view === 'side' ? 'original' : 'side'),
  }, 1)

  /* ───────── layout ───────── */

  return (
    <div className="main cv">
      <div className="left">
        <Card title="Files" help="Add one PDF or many; they are processed one after another with the same settings. Originals are only read.">
          <button className="btn tall wide" onClick={add}>+ Add PDF…</button>
          <div className="cv-queue">
            {jobs.map((j) => (
              <div key={j.id} className={`cv-q${j.id === sel ? ' on' : ''}`} onClick={() => { setSel(j.id); setPage(1) }}>
                <span className={`cv-dot ${j.status}`} title={j.status} />
                <div style={{ flex: 1, minWidth: 0 }}>
                  <div className="cv-qn">{base(j.path)}</div>
                  <div className="hint" style={{ marginTop: 0 }}>{j.reportErr ? 'cannot be read' : j.report ? `${j.report.pageCount} page(s) · ${j.report.fonts.length} font(s)` : 'reading…'}{j.status === 'done' ? ' · done' : j.status === 'error' ? ' · failed' : j.status === 'cancelled' ? ' · cancelled' : ''}</div>
                </div>
                <button className="cv-x" title="Remove from the list" onClick={(e) => { e.stopPropagation(); remove(j.id) }}>×</button>
              </div>
            ))}
          </div>
        </Card>
        {tools && (
          <div className="hint" style={{ margin: '0 2px 10px' }}>
            {tools.pdfium ?? 'PDFium not loaded'} · Ghostscript {tools.ghostscript ?? 'not installed (only for EPS / PDF/X)'} · {tools.corel ?? 'CorelDRAW not found'}
          </div>
        )}
        {job && report && (
          <Card title={`Pages (${report.pageCount})`}>
            <div className="cv-thumbs">
              {Array.from({ length: Math.min(report.pageCount, 300) }, (_, i) => i + 1).map((n) => <Thumb key={n} path={job.path} page={n} on={n === page} onClick={() => setPage(n)} />)}
            </div>
          </Card>
        )}
      </div>

      <div className="right">
        <div className="cv-bar">
          <Seg value={view} options={[['original', 'Original'], ['processed', 'Processed'], ['side', 'Side by side'], ['diff', 'Difference']]} onChange={setView} />
          <div className="cv-pager">
            <button disabled={page <= 1} onClick={() => setPage(page - 1)}>‹</button>
            <span>{pageCount ? `${page} / ${pageCount}` : '—'}</span>
            <button disabled={page >= pageCount} onClick={() => setPage(page + 1)}>›</button>
          </div>
          <div className="cv-zoom">
            <button onClick={() => setZoom(Math.max(0.1, scale / 1.25))}>−</button>
            <span>{pct}%</span>
            <button onClick={() => setZoom(Math.min(8, scale * 1.25))}>+</button>
            <button className={zoom === 'fit' ? 'on' : ''} onClick={() => setZoom('fit')}>Fit</button>
            <button onClick={() => setZoom(96 / 72)}>100%</button>
          </div>
        </div>
        <div className="cv-body">
          <div className="canvas empty-bg cv-canvas" ref={canvasRef}>
            {!job ? (
              <div className="cv-center">
                <div className="welcome" style={{ margin: 0 }}>
                  <div className="whead">
                    <div className="wtile"><DockCurves /></div>
                    <div>
                      <div className="wt1">Curves — fonts to curves, Corel-safe files</div>
                      <div className="wt2">Analyse a customer PDF, outline every font, and export CDR, PDF, EPS or PNG — each compared with the original.</div>
                    </div>
                  </div>
                  <div className="wdrop" onClick={add}>
                    <div className="dt">Add the customer's PDF</div>
                    <button className="wopen" onClick={(e) => { e.stopPropagation(); void add() }}>+ Add PDF</button>
                  </div>
                  <div className="wsteps">
                    {['Add PDF(s) and read the analysis', 'Pick a processing mode', 'Choose formats and export'].map((t, i) => <div key={t} className="wstep"><span>{i + 1}</span>{t}</div>)}
                  </div>
                </div>
              </div>
            ) : job.reportErr ? (
              <div className="cv-center"><div className="cv-box err" style={{ maxWidth: 520 }}>{job.reportErr}</div></div>
            ) : (
              <div className="cv-stage">
                {(view === 'original' || view === 'side') && <PageCanvas path={job.path} page={page} scale={scale} label={view === 'side' ? 'Original' : undefined} />}
                {(view === 'processed' || view === 'side') && (processed
                  ? <PageCanvas path={processed} page={page} scale={scale} label={view === 'side' ? `Processed (${job.out?.log.mode})` : undefined} />
                  : <NoProcessed onRun={() => runAll(false)} busy={!!running} />)}
                {view === 'diff' && (!processed ? <NoProcessed onRun={() => runAll(false)} busy={!!running} /> : (
                  <div className="cv-diff">
                    {diff?.busy && <div className="hint">Rendering both and comparing…</div>}
                    {diff?.err && <div className="cv-box err">{diff.err}</div>}
                    {diff?.c && (
                      <div className="cv-metrics">
                        <b>{diff.c.verdict}</b>
                        <span>pixels changed {diff.c.strictPct.toFixed(3)}% · real changes {diff.c.tolerantPct.toFixed(4)}% · SSIM {diff.c.ssim.toFixed(4)} · {diff.c.regions.length} region(s)</span>
                        <span className="hint">Red: real change · orange: edge smoothing only · both sides rendered by PDFium at 110 dpi (PDF → PDF)</span>
                      </div>
                    )}
                    {diff?.url && <img src={diff.url} style={{ width: pw * scale, height: 'auto' }} alt="difference" />}
                  </div>
                ))}
              </div>
            )}
          </div>
          <div className="cv-side">
            <div className="cv-tabs">
              {TABS.map(([t, l]) => <button key={t} className={tab === t ? 'on' : ''} onClick={() => setTab(t)}>{l}</button>)}
            </div>
            <div className="cv-tabbody">
              {tab !== 'processing' && tab !== 'export' && !report ? <div className="hint">{job ? 'Reading the PDF…' : 'Add a PDF to see its analysis.'}</div> : tabBody[tab]}
            </div>
          </div>
        </div>
        <div className="cv-bottom">
          <div className="cv-prog">
            {progress ? (
              <>
                <div className="cv-track"><i style={{ width: `${Math.round(progress.frac * 100)}%` }} /></div>
                <span>{progress.stage} — {Math.round(progress.frac * 100)}%</span>
                <button className="btn" onClick={cancel}>Cancel</button>
              </>
            ) : (
              <span className="hint" style={{ margin: 0 }}>{jobs.length ? `${jobs.filter((j) => j.status === 'done').length} of ${jobs.length} done` : 'Ready'}{warnings.length ? ` · ${warnings.length} warning(s) in this file` : ''}</span>
            )}
          </div>
          <div className="cv-msgs">
            {warnings.slice(0, 6).map((w, i) => <div key={`w${i}`} className="cv-msg warn">⚠ {w.label}: {w.detail}</div>)}
            {messages.map((m, i) => (
              <div key={i} className={`cv-msg ${m.tone}`}>
                {m.tone === 'err' ? '✕' : m.tone === 'warn' ? '!' : '✓'} {m.text}
                {m.path && <button className="cv-link" onClick={() => invoke('curves_reveal', { path: m.path }).catch((e) => flash(String(e)))}>Show</button>}
              </div>
            ))}
          </div>
        </div>
      </div>
    </div>
  )
}

function NoProcessed(props: { onRun: () => void; busy: boolean }) {
  return (
    <div className="cv-center">
      <div className="cv-box" style={{ maxWidth: 380, textAlign: 'center' }}>
        <div style={{ marginBottom: 8 }}>Not processed yet.</div>
        <button className="btn primary" disabled={props.busy} onClick={props.onRun}>Process with the chosen mode</button>
      </div>
    </div>
  )
}

function Results(props: { out: RunOut }) {
  const { out } = props
  return (
    <div className="cv-results">
      <div className="lbl">Results — {out.outDir}</div>
      {out.exports.map((e) => (
        <div key={e.format} className="cv-res">
          <div className="cv-rh">{e.format.toUpperCase()} {e.ok ? '' : '— failed'}</div>
          {!e.ok && <div className="cv-box err">{e.error}</div>}
          {e.result?.files.map((f) => (
            <div key={f.path} className="cv-file" onClick={() => invoke('curves_reveal', { path: f.path })}>
              <span>{base(f.path)}</span><span className="hint" style={{ margin: 0 }}>{kb(f.bytes)}</span>
              <div className="hint" style={{ marginTop: 0 }}>{f.label}</div>
            </div>
          ))}
          {e.result?.checks.map((c, i) => <div key={i} className={`cv-check ${c.pass ? 'ok' : 'bad'}`}>{c.pass ? '✓' : '✕'} {c.name}{c.detail ? ` — ${c.detail}` : ''}</div>)}
          {e.result?.notes.map((n, i) => <div key={i} className="cv-step">• {n}</div>)}
          {e.result?.problems.map((n, i) => <div key={i} className="cv-step" style={{ color: '#b42318' }}>! {n}</div>)}
          {e.result?.comparisons.map((c, i) => (
            <Expander key={i} title={`Compare: ${c.kind}`}>
              <div className="hint">{c.renderer} · {c.dpi} dpi</div>
              {c.note && <div className="hint">{c.note}</div>}
              {c.pages.map((p) => (
                <div key={p.page} className="cv-step">Page {p.page}: {p.verdict} — {p.strictPct.toFixed(3)}% px, real {p.tolerantPct.toFixed(4)}%, SSIM {p.ssim.toFixed(4)}
                  {p.sidePng && <button className="cv-link" onClick={() => invoke('curves_reveal', { path: p.sidePng })}>Pictures</button>}
                </div>
              ))}
            </Expander>
          ))}
        </div>
      ))}
      <button className="btn wide" onClick={() => invoke('curves_reveal', { path: out.zip ?? out.outDir })}>Open the output folder</button>
    </div>
  )
}

export function DockCurves() {
  return (
    <svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#fff" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round">
      <path d="M5 19V8.5C5 6 6.8 5 9 5h1" /><path d="M5 12h5" /><path d="M14 19c0-6 2-12 5-14" /><circle cx="14" cy="19" r="1.3" /><circle cx="19" cy="5" r="1.3" />
    </svg>
  )
}
