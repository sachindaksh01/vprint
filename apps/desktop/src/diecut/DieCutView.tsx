// Die Cut Studio: template library → parametric editor (2D dieline / 3D fold) → 1:1 exports,
// projects, My templates and the gang sheet. All geometry comes from the Rust engine
// (crates/unikit-diecut); this file only asks for it and draws it.

import { useCallback, useEffect, useMemo, useState } from 'react'
import { useCommands } from '../keys'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { Card, Check, Num, Seg } from '../ui'
import { DielineCanvas } from './DielineCanvas'
import { Fold3DView } from './Fold3DView'
import './diecut.css'
import {
  IN, KIND_STYLE, SHEETS, defaults, digits, entryValues, fitCount, fromUnit, polyLength, show, stepOf, toUnit,
  type Dieline, type Entry, type Generated, type Kind, type Mine, type Spec, type TemplateInfo, type Unit, type Values,
} from './types'

const LS_MINE = 'unikit.diecut.mine'
const LS_GANG = 'unikit.diecut.gang'
const KINDS: Kind[] = ['bleed', 'glue', 'crease', 'perf', 'cut', 'guide']

interface GangItem { key: string; id: string; name: string; values: Values; copies: number }
interface GangOut { plan: { sheets: { item: number }[][]; placed: number; tooBig: number[]; problems: string[] }; sheets: Dieline[] }

const readJson = <T,>(k: string, d: T): T => {
  try {
    const s = localStorage.getItem(k)
    return s ? (JSON.parse(s) as T) : d
  } catch {
    return d
  }
}

const baseName = (p: string) => p.split(/[\\/]/).pop() ?? p

/* ───────── thumbnails ───────── */

function Thumb(props: { d?: Dieline }) {
  const d = props.d
  if (!d) return <div className="dc-thumb empty"><span>Planned</span></div>
  const lines = d.lines.filter((l) => l.kind === 'cut' || l.kind === 'crease')
  const p = (pts: [number, number][], c: boolean) => pts.map((q, i) => `${i ? 'L' : 'M'}${q[0].toFixed(1)} ${q[1].toFixed(1)}`).join(' ') + (c ? 'Z' : '')
  const sw = Math.max(d.width, d.height) / 90
  return (
    <div className="dc-thumb">
      <svg viewBox={`${-sw * 2} ${-sw * 2} ${d.width + sw * 4} ${d.height + sw * 4}`} preserveAspectRatio="xMidYMid meet">
        {d.panels.map((pn, i) => <path key={`p${i}`} d={p(pn.poly, true)} fill="#fff" />)}
        {lines.map((l, i) => (
          <path key={i} d={p(l.pts, l.closed)} fill="none" stroke={KIND_STYLE[l.kind].colour} strokeWidth={sw} strokeDasharray={l.kind === 'crease' ? `${sw * 3} ${sw * 2}` : undefined} />
        ))}
      </svg>
    </div>
  )
}

/* ───────── parameter field ───────── */

function Field(props: { spec: Spec; value: Values[string] | undefined; unit: Unit; onChange: (v: number | string | boolean) => void }) {
  const { spec: s, value, unit, onChange } = props
  if (s.type === 'flag') return <Check on={value === undefined ? s.default : Boolean(value)} onChange={onChange}><span title={s.help}>{s.label}</span></Check>
  const label = <div className="lbl" title={s.help}>{s.label}{s.type === 'len' ? ` (${unit})` : ''}</div>
  if (s.type === 'choice') {
    const v = String(value ?? s.default)
    return (
      <div style={{ marginTop: 8 }}>
        {label}
        {s.options.length <= 3 ? (
          <Seg value={v} options={s.options} onChange={onChange} />
        ) : (
          <select className="combo" value={v} onChange={(e) => onChange(e.target.value)}>
            {s.options.map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </select>
        )}
        {s.help && <div className="hint" style={{ marginTop: 3 }}>{s.help}</div>}
      </div>
    )
  }
  const mm = Number(value ?? s.default)
  if (s.type === 'count') {
    return (
      <div style={{ marginTop: 8 }}>
        {label}
        <Num int value={mm} min={s.min} max={s.max} onChange={onChange} />
      </div>
    )
  }
  const step = stepOf(unit)
  return (
    <div style={{ marginTop: 8 }}>
      {label}
      <Num value={toUnit(mm, unit)} min={toUnit(s.min, unit)} max={toUnit(s.max, unit)} step={step} onChange={(v) => onChange(fromUnit(v, unit))} />
      <div className="hint" style={{ marginTop: 3 }}>
        {toUnit(s.min, unit).toFixed(digits(unit))} – {toUnit(s.max, unit).toFixed(digits(unit))} {unit}{s.help ? ` · ${s.help}` : ''}
      </div>
    </div>
  )
}

/* ───────── main view ───────── */

/** `unit` is the app-wide unit chosen in the top bar. */
export function DieCutView(props: { flash: (t: string) => void; unit: Unit }) {
  const { flash, unit } = props
  const [catalog, setCatalog] = useState<Entry[]>([])
  const [infos, setInfos] = useState<Record<string, TemplateInfo>>({})
  const [thumbs, setThumbs] = useState<Record<string, Dieline>>({})
  const [loadErr, setLoadErr] = useState('')
  const [mode, setMode] = useState<'library' | 'editor' | 'gang'>('library')
  const [cat, setCat] = useState('All')
  const [status, setStatus] = useState<'all' | 'built' | 'planned'>('all')
  const [query, setQuery] = useState('')
  const [mine, setMine] = useState<Mine[]>(() => readJson<Mine[]>(LS_MINE, []))
  const [gang, setGang] = useState<GangItem[]>(() => readJson<GangItem[]>(LS_GANG, []))
  useEffect(() => localStorage.setItem(LS_MINE, JSON.stringify(mine)), [mine])
  useEffect(() => localStorage.setItem(LS_GANG, JSON.stringify(gang)), [gang])

  // editor state
  const [cur, setCur] = useState<{ entryId: string; name: string; info: TemplateInfo; start: Values } | null>(null)
  const [values, setValues] = useState<Values>({})
  const [gen, setGen] = useState<Generated | null>(null)
  const [genErr, setGenErr] = useState('')
  const [view3d, setView3d] = useState(false)
  const [layers, setLayers] = useState<Record<Kind, boolean>>({ bleed: true, glue: true, crease: true, perf: true, cut: true, guide: true })
  const [dims, setDims] = useState(true)
  const [fitSheet, setFitSheet] = useState('letter')
  const [gutter, setGutter] = useState(0.15 * IN)
  const [exportWhat, setExportWhat] = useState<'single' | 'sheet'>('single')
  const [myName, setMyName] = useState('')
  const [busy, setBusy] = useState(false)

  /* load the library and the thumbnails of every built template */
  useEffect(() => {
    let dead = false
    ;(async () => {
      try {
        const c = await invoke<Entry[]>('diecut_catalog')
        if (dead) return
        setCatalog(c)
        const models = [...new Set(c.filter((e) => e.status === 'built').map((e) => e.model))]
        const inf: Record<string, TemplateInfo> = {}
        for (const m of models) inf[m] = await invoke<TemplateInfo>('diecut_template', { id: m })
        if (dead) return
        setInfos(inf)
        const th: Record<string, Dieline> = {}
        for (const e of c.filter((x) => x.status === 'built' && inf[x.model])) {
          try {
            th[e.id] = (await invoke<Generated>('diecut_generate', { id: e.model, values: entryValues(e, inf[e.model]) })).dieline
          } catch {
            /* a thumbnail that cannot build stays blank */
          }
        }
        if (!dead) setThumbs(th)
      } catch (e) {
        if (!dead) setLoadErr(String(e))
      }
    })()
    return () => {
      dead = true
    }
  }, [])

  /* regenerate whenever a value changes */
  useEffect(() => {
    if (!cur) return
    let dead = false
    const t = setTimeout(async () => {
      try {
        const g = await invoke<Generated>('diecut_generate', { id: cur.info.id, values })
        if (!dead) {
          setGen(g)
          setGenErr('')
        }
      } catch (e) {
        if (!dead) setGenErr(String(e))
      }
    }, 90)
    return () => {
      dead = true
      clearTimeout(t)
    }
  }, [cur, values])

  const openEditor = useCallback(async (entryId: string, name: string, model: string, start: Values | null) => {
    try {
      const info = infos[model] ?? (await invoke<TemplateInfo>('diecut_template', { id: model }))
      const e = catalog.find((x) => x.id === entryId)
      const v = start ?? (e ? entryValues(e, info) : {})
      setCur({ entryId, name, info, start: v })
      setValues(v)
      setGen(null)
      setGenErr('')
      setView3d(false)
      setMode('editor')
    } catch (err) {
      flash(String(err))
    }
  }, [infos, catalog, flash])

  /* library filtering */
  const cats = useMemo(() => {
    const m = new Map<string, number>()
    for (const e of catalog) for (const c of e.categories) m.set(c, (m.get(c) ?? 0) + 1)
    return [['All', catalog.length] as [string, number], ...[...m.entries()]]
  }, [catalog])
  const shown = useMemo(() => {
    const q = query.trim().toLowerCase()
    return catalog
      .filter((e) => cat === 'All' || e.categories.includes(cat))
      .filter((e) => status === 'all' || e.status === status)
      .filter((e) => !q || e.name.toLowerCase().includes(q) || e.tags.some((t) => t.toLowerCase().includes(q)) || e.categories.some((c) => c.toLowerCase().includes(q)))
      .sort((a, b) => (a.status === b.status ? a.name.localeCompare(b.name) : a.status === 'built' ? -1 : 1))
  }, [catalog, cat, status, query])
  const builtCount = catalog.filter((e) => e.status === 'built').length

  /* derived numbers for the editor */
  const d = gen?.dieline
  const lens = useMemo(() => {
    if (!d) return { cut: 0, crease: 0 }
    const sum = (k: Kind) => d.lines.filter((l) => l.kind === k).reduce((s, l) => s + polyLength(l.pts, l.closed), 0)
    return { cut: sum('cut'), crease: sum('crease') }
  }, [d])
  const sheetDef = SHEETS.find((s) => s[0] === fitSheet) ?? SHEETS[4]
  const fitN = d ? fitCount(d.width, d.height, sheetDef[2], sheetDef[3], gutter, 0.25 * IN) : 0
  const presentKinds = useMemo(() => new Set(d?.lines.map((l) => l.kind) ?? []), [d])

  /* exports */
  const doExport = async (format: 'pdf' | 'svg' | 'dxf') => {
    if (!cur || !d) return
    const base = cur.name.replace(/[^\w-]+/g, '_')
    const sheetMode = exportWhat === 'sheet'
    const out = await save({ defaultPath: `${base}${sheetMode ? `_${fitN}up` : ''}.${format}`, filters: [{ name: format.toUpperCase(), extensions: [format] }] })
    if (!out) return
    setBusy(true)
    try {
      let files: string[]
      if (sheetMode) {
        if (fitN < 1) throw new Error(`The design does not fit on ${sheetDef[1]}.`)
        files = await invoke<string[]>('diecut_gang_export', {
          items: [{ id: cur.info.id, values, copies: fitN }],
          opts: { width: sheetDef[2], height: sheetDef[3], gap: gutter, margin: 0.25 * IN, rotate: true, cropMarks: false },
          format,
          path: out,
        })
      } else {
        const layersOut = KINDS.filter((k) => layers[k])
        files = await invoke<string[]>('diecut_export', { id: cur.info.id, values, format, path: out, opts: { layers: layersOut, margin: 5, dims: dims && format !== 'dxf' } })
      }
      flash(`Saved ${files.map(baseName).join(', ')} — 1:1, millimetres`)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }

  const addToGang = () => {
    if (!cur) return
    setGang((g) => [...g, { key: `${Date.now()}`, id: cur.info.id, name: cur.name, values: { ...values }, copies: 1 }])
    flash(`${cur.name} added to the gang sheet`)
  }

  const saveProject = async () => {
    if (!cur) return
    const out = await save({ defaultPath: `${cur.name.replace(/[^\w-]+/g, '_')}.vdie`, filters: [{ name: 'Vprint die-cut project', extensions: ['vdie'] }] })
    if (!out) return
    try {
      await invoke('diecut_project_save', { path: out, project: { format: '', version: 0, name: cur.name, template: cur.info.id, values: gen?.values ?? values, unit } })
      flash(`Saved ${baseName(out)}`)
    } catch (e) {
      flash(String(e))
    }
  }

  const openProject = async () => {
    const p = await open({ multiple: false, filters: [{ name: 'Vprint die-cut project', extensions: ['vdie'] }] })
    if (typeof p !== 'string') return
    try {
      const pr = await invoke<{ name: string; template: string; values: Values; unit: Unit }>('diecut_project_open', { path: p })
      await openEditor(pr.template, pr.name, pr.template, pr.values)
      flash(`Opened ${baseName(p)}`)
    } catch (e) {
      flash(String(e))
    }
  }

  const saveMine = () => {
    if (!cur) return
    const name = myName.trim() || `${cur.name} ${toUnit(Number(values.L ?? 0), unit).toFixed(digits(unit))}×${toUnit(Number(values.W ?? 0), unit).toFixed(digits(unit))} ${unit}`
    setMine((m) => [...m.filter((x) => x.name !== name), { name, template: cur.info.id, values: { ...(gen?.values ?? values) }, unit, saved: new Date().toISOString() }])
    setMyName('')
    flash(`“${name}” saved to My templates`)
  }

  /* ───────── gang sheet ───────── */
  const [gSheet, setGSheet] = useState('mat12')
  const [gCustom, setGCustom] = useState<[number, number]>([12 * IN, 12 * IN])
  const [gGap, setGGap] = useState(0.15 * IN)
  const [gMargin, setGMargin] = useState(0.25 * IN)
  const [gRotate, setGRotate] = useState(true)
  const [gCrop, setGCrop] = useState(false)
  const [gOut, setGOut] = useState<GangOut | null>(null)
  const [gErr, setGErr] = useState('')
  const [gPage, setGPage] = useState(0)
  const gDef = gSheet === 'custom' ? (['custom', 'Custom', gCustom[0], gCustom[1]] as const) : SHEETS.find((s) => s[0] === gSheet) ?? SHEETS[2]
  const gOpts = useMemo(() => ({ width: gDef[2], height: gDef[3], gap: gGap, margin: gMargin, rotate: gRotate, cropMarks: gCrop }), [gDef, gGap, gMargin, gRotate, gCrop])
  const gItems = useMemo(() => gang.map((g) => ({ id: g.id, values: g.values, copies: g.copies })), [gang])

  useEffect(() => {
    if (mode !== 'gang') return
    if (!gItems.length) {
      setGOut(null)
      return
    }
    let dead = false
    const t = setTimeout(async () => {
      try {
        const r = await invoke<GangOut>('diecut_gang', { items: gItems, opts: gOpts })
        if (!dead) {
          setGOut(r)
          setGErr('')
          setGPage((p) => Math.min(p, Math.max(0, r.sheets.length - 1)))
        }
      } catch (e) {
        if (!dead) setGErr(String(e))
      }
    }, 120)
    return () => {
      dead = true
      clearTimeout(t)
    }
  }, [mode, gItems, gOpts])

  const gangExport = async (format: 'pdf' | 'svg' | 'dxf') => {
    if (!gItems.length) return
    const out = await save({ defaultPath: `gang_sheet.${format}`, filters: [{ name: format.toUpperCase(), extensions: [format] }] })
    if (!out) return
    setBusy(true)
    try {
      const files = await invoke<string[]>('diecut_gang_export', { items: gItems, opts: gOpts, format, path: out })
      flash(`Saved ${files.map(baseName).join(', ')}`)
    } catch (e) {
      flash(String(e))
    } finally {
      setBusy(false)
    }
  }

  /* ───────── render ───────── */

  const groups = useMemo(() => {
    const m = new Map<string, Spec[]>()
    for (const p of cur?.info.params ?? []) m.set(p.group, [...(m.get(p.group) ?? []), p])
    return [...m.entries()]
  }, [cur])

  const header = (
    <div className="dc-head">
      <div className="seg">
        <button className={mode === 'library' ? 'on' : ''} onClick={() => setMode('library')}>Templates</button>
        <button className={mode === 'editor' ? 'on' : ''} disabled={!cur} onClick={() => setMode('editor')}>{cur ? cur.name : 'Editor'}</button>
        <button className={mode === 'gang' ? 'on' : ''} onClick={() => setMode('gang')}>Gang sheet{gang.length ? ` (${gang.reduce((s, g) => s + g.copies, 0)})` : ''}</button>
      </div>
    </div>
  )

  const canExport = !busy && !!d && !genErr
  const exportAs = (f: 'pdf' | 'svg' | 'dxf') => {
    if (mode === 'gang') { if (!busy && gOut?.plan.placed) void gangExport(f) } else if (mode === 'editor' && canExport) void doExport(f)
  }
  useCommands({
    'die.templates': () => setMode('library'),
    'die.gangSheet': () => setMode('gang'),
    'die.exportPdf': () => exportAs('pdf'),
    'die.exportSvg': () => exportAs('svg'),
    'die.exportDxf': () => exportAs('dxf'),
    'die.addGang': () => { if (mode === 'editor' && d && !genErr) addToGang() },
    'die.view3d': () => { if (mode === 'editor') setView3d((v) => !v) },
    'die.save': () => { if (mode === 'editor' && d) void saveProject() },
    'die.open': () => { void openProject() },
    'die.reset': () => { if (mode === 'editor' && cur) setValues({ ...cur.start }) },
  }, 1)

  if (mode === 'library') {
    return (
      <div className="main pdftools dc">
        <div className="left">
          {header}
          <Card title="Find a template">
            <input className="field" placeholder="Search — box, tuck, tag, pillow…" value={query} onChange={(e) => setQuery(e.target.value)} />
            <div style={{ marginTop: 8 }}>
              <Seg value={status} options={[['all', 'All'], ['built', `Ready (${builtCount})`], ['planned', 'Planned']]} onChange={setStatus} />
            </div>
          </Card>
          <Card title="Categories">
            <div className="dc-cats">
              {cats.map(([c, n]) => (
                <button key={c} className={cat === c ? 'on' : ''} onClick={() => setCat(c)}>
                  <span>{c}</span>
                  <i>{n}</i>
                </button>
              ))}
              <button className={cat === 'My templates' ? 'on' : ''} onClick={() => setCat('My templates')}>
                <span>My templates</span>
                <i>{mine.length}</i>
              </button>
            </div>
          </Card>
          <Card title="Projects" help="A project keeps the template and every size, so it reopens exactly as saved.">
            <button className="btn wide" onClick={openProject}>Open project…</button>
          </Card>
        </div>
        <div className="right">
          <div className="canvas empty-bg" style={{ display: 'block', padding: 18, boxSizing: 'border-box' }}>
            {loadErr && <div style={{ color: '#b42318' }}>{loadErr}</div>}
            {cat === 'My templates' ? (
              mine.length ? (
                <div className="dc-grid">
                  {mine.map((m) => (
                    <div key={m.name} className="dc-card" onClick={() => void openEditor(m.template, m.name, m.template, m.values)}>
                      <Thumb d={undefined} />
                      <div className="dc-name">{m.name}</div>
                      <div className="dc-tags">{infos[m.template]?.name ?? m.template} · {new Date(m.saved).toLocaleDateString()}</div>
                      <button
                        className="dc-del"
                        title="Remove from My templates"
                        onClick={(e) => {
                          e.stopPropagation()
                          setMine((x) => x.filter((y) => y.name !== m.name))
                        }}
                      >
                        ×
                      </button>
                    </div>
                  ))}
                </div>
              ) : (
                <div className="hint">Nothing saved yet. Open a template, set its sizes and use “Save to My templates”.</div>
              )
            ) : (
              <>
                <div className="hint" style={{ marginBottom: 10 }}>
                  {shown.length} template(s){cat !== 'All' ? ` in ${cat}` : ''}. Ready ones open in the editor; planned ones are listed from the reference library and are not built yet.
                </div>
                <div className="dc-grid">
                  {shown.map((e) => {
                    const ready = e.status === 'built'
                    return (
                      <div
                        key={e.id}
                        className={`dc-card${ready ? '' : ' planned'}`}
                        title={ready ? `Open ${e.name}` : `${e.name} — planned (${e.geometry}); not built yet`}
                        onClick={ready ? () => void openEditor(e.id, e.name, e.model, null) : undefined}
                      >
                        <Thumb d={thumbs[e.id]} />
                        <div className="dc-name">{e.name}</div>
                        <div className="dc-tags">
                          {e.categories.join(' · ')}
                          {e.defaultsIn.L ? ` · ${['L', 'W', 'H'].filter((k) => e.defaultsIn[k]).map((k) => toUnit(e.defaultsIn[k] * IN, unit).toFixed(digits(unit))).join('×')} ${unit}` : ''}
                        </div>
                        {!ready && <span className="dc-badge">Planned</span>}
                      </div>
                    )
                  })}
                </div>
              </>
            )}
          </div>
        </div>
      </div>
    )
  }

  if (mode === 'gang') {
    const sheetD = gOut?.sheets[gPage]
    return (
      <div className="main pdftools dc">
        <div className="left">
          {header}
          <Card title="Sheet" help="Pieces are packed largest first, in rows, and turned when that fits more.">
            <select className="combo" value={gSheet} onChange={(e) => setGSheet(e.target.value)}>
              {SHEETS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}
              <option value="custom">Custom size…</option>
            </select>
            {gSheet === 'custom' && (
              <div style={{ display: 'flex', gap: 8, marginTop: 8 }}>
                <div style={{ flex: 1 }}><div className="lbl">Width ({unit})</div><Num value={toUnit(gCustom[0], unit)} min={toUnit(50, unit)} max={toUnit(2000, unit)} step={stepOf(unit)} onChange={(v) => setGCustom([fromUnit(v, unit), gCustom[1]])} /></div>
                <div style={{ flex: 1 }}><div className="lbl">Height ({unit})</div><Num value={toUnit(gCustom[1], unit)} min={toUnit(50, unit)} max={toUnit(2000, unit)} step={stepOf(unit)} onChange={(v) => setGCustom([gCustom[0], fromUnit(v, unit)])} /></div>
              </div>
            )}
            <div style={{ display: 'flex', gap: 8, marginTop: 8 }}>
              <div style={{ flex: 1 }}><div className="lbl">Gap ({unit})</div><Num value={toUnit(gGap, unit)} min={0} max={toUnit(25, unit)} step={stepOf(unit)} onChange={(v) => setGGap(fromUnit(v, unit))} /></div>
              <div style={{ flex: 1 }}><div className="lbl">Margin ({unit})</div><Num value={toUnit(gMargin, unit)} min={0} max={toUnit(50, unit)} step={stepOf(unit)} onChange={(v) => setGMargin(fromUnit(v, unit))} /></div>
            </div>
            <Check on={gRotate} onChange={setGRotate}>Allow turning 90°</Check>
            <Check on={gCrop} onChange={setGCrop}>Crop marks</Check>
          </Card>
          <Card title="Designs on the sheet">
            {!gang.length && <div className="hint">Empty. Open a template and press “+ Add to gang sheet”.</div>}
            {gang.map((g) => (
              <div key={g.key} className="dc-gitem">
                <div style={{ flex: 1, minWidth: 0 }}>
                  <div style={{ fontWeight: 600, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{g.name}</div>
                  <div className="hint">{show(Number(g.values.L ?? 0), unit)} × {show(Number(g.values.W ?? 0), unit)}</div>
                </div>
                <div style={{ width: 96, flex: 'none' }}><Num int value={g.copies} min={1} max={500} onChange={(v) => setGang((x) => x.map((y) => (y.key === g.key ? { ...y, copies: v } : y)))} /></div>
                <button className="dc-x" title="Take off the sheet" onClick={() => setGang((x) => x.filter((y) => y.key !== g.key))}>×</button>
              </div>
            ))}
            {gang.length > 0 && <button className="btn wide" style={{ marginTop: 8 }} onClick={() => setGang([])}>Clear the sheet</button>}
          </Card>
          <Card title="Export (exact 1:1)" help="PDF puts every sheet on its own page; SVG and DXF write one file per sheet.">
            <div style={{ display: 'flex', gap: 6 }}>
              {(['pdf', 'svg', 'dxf'] as const).map((f) => (
                <button key={f} className="btn primary" style={{ flex: 1 }} disabled={busy || !gOut?.plan.placed} onClick={() => void gangExport(f)}>{f.toUpperCase()}</button>
              ))}
            </div>
          </Card>
        </div>
        <div className="right">
          <div className="dc-bar">
            {gOut ? (
              <>
                <span>
                  <b>{gOut.plan.placed}</b> piece(s) on <b>{gOut.sheets.length}</b> sheet(s) · {gDef[1]}
                </span>
                {gOut.sheets.length > 1 && (
                  <span className="dc-pager">
                    <button disabled={gPage === 0} onClick={() => setGPage(gPage - 1)}>‹</button>
                    Sheet {gPage + 1} of {gOut.sheets.length}
                    <button disabled={gPage >= gOut.sheets.length - 1} onClick={() => setGPage(gPage + 1)}>›</button>
                  </span>
                )}
              </>
            ) : (
              <span className="hint">Add designs to fill a sheet.</span>
            )}
          </div>
          {(gErr || gOut?.plan.problems.length) ? <div className="dc-warn">{gErr || gOut?.plan.problems.join(' ')}</div> : null}
          <div className="canvas empty-bg" style={{ position: 'relative' }}>
            {sheetD && <DielineCanvas d={sheetD} layers={{ ...layers, guide: true }} dims={false} unit={unit} fitKey={`${gSheet}-${gPage}`} sheet={{ margin: gMargin }} />}
          </div>
        </div>
      </div>
    )
  }

  /* editor */
  if (!cur) return null
  return (
    <div className="main pdftools dc">
      <div className="left">
        {header}
        <div style={{ margin: '2px 2px 10px' }}>
          <div style={{ fontWeight: 700, fontSize: 15 }}>{cur.name}</div>
          <div className="hint">{cur.info.summary}</div>
        </div>
        {groups.map(([g, specs], gi) => (
          <Card key={g} title={g}>
            {specs.map((s) => (
              <Field key={s.key} spec={s} value={values[s.key]} unit={unit} onChange={(v) => setValues((x) => ({ ...x, [s.key]: v }))} />
            ))}
            {gi === 0 && (
              <div style={{ display: 'flex', gap: 6, marginTop: 10 }}>
                <button className="btn" style={{ flex: 1 }} title="Back to this template's starting sizes" onClick={() => setValues({ ...cur.start })}>Reset</button>
                <button className="btn" style={{ flex: 1 }} title="Every value back to the engine default" onClick={() => setValues(defaults(cur.info))}>Defaults</button>
              </div>
            )}
          </Card>
        ))}
        <Card title="Layers">
          {KINDS.filter((k) => presentKinds.has(k)).map((k) => (
            <Check key={k} on={layers[k]} onChange={(v) => setLayers((x) => ({ ...x, [k]: v }))}>
              <span style={{ display: 'inline-block', width: 18, borderTop: `2px ${KIND_STYLE[k].dash ? 'dashed' : 'solid'} ${KIND_STYLE[k].colour}`, marginRight: 6, verticalAlign: 'middle' }} />
              {KIND_STYLE[k].label}
            </Check>
          ))}
          <Check on={dims} onChange={setDims}>Dimensions</Check>
          <div className="hint" style={{ marginTop: 6 }}>Hidden layers are left out of PDF / SVG / DXF too.</div>
        </Card>
        <Card title="Paper fit" help="How many copies fit on a sheet, all the same way round, with the gutter between them and ¼ in margin.">
          <select className="combo" value={fitSheet} onChange={(e) => setFitSheet(e.target.value)}>
            {SHEETS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </select>
          <div className="lbl" style={{ marginTop: 8 }}>Gutter ({unit})</div>
          <Num value={toUnit(gutter, unit)} min={0} max={toUnit(25, unit)} step={stepOf(unit)} onChange={(v) => setGutter(fromUnit(v, unit))} />
          <div style={{ marginTop: 8, fontWeight: 600 }}>{d ? (fitN ? `${fitN} up on this sheet` : 'Does not fit on this sheet') : '…'}</div>
        </Card>
        <Card title="Export (exact 1:1)" help="PDF has a layer per line type and the cut in the CutContour spot colour; DXF is R12 in millimetres.">
          <Seg value={exportWhat} options={[['single', 'Single'], ['sheet', `Full sheet (${fitN})`]]} onChange={setExportWhat} />
          <div style={{ display: 'flex', gap: 6, marginTop: 8 }}>
            {(['pdf', 'svg', 'dxf'] as const).map((f) => (
              <button key={f} className="btn primary" style={{ flex: 1 }} disabled={busy || !d || !!genErr} onClick={() => void doExport(f)}>{f.toUpperCase()}</button>
            ))}
          </div>
          <button className="btn wide" style={{ marginTop: 8 }} disabled={!d || !!genErr} onClick={addToGang}>+ Add to gang sheet</button>
        </Card>
        <Card title="Save">
          <button className="btn wide" disabled={!d} onClick={saveProject}>Save project…</button>
          <button className="btn wide" style={{ marginTop: 6 }} onClick={openProject}>Open project…</button>
          <div className="lbl" style={{ marginTop: 10 }}>Name in My templates</div>
          <input className="field" placeholder={cur.name} value={myName} onChange={(e) => setMyName(e.target.value)} />
          <button className="btn wide" style={{ marginTop: 6 }} disabled={!d} onClick={saveMine}>Save to My templates</button>
        </Card>
      </div>
      <div className="right">
        <div className="dc-bar">
          <Seg value={view3d ? '3d' : '2d'} options={[['2d', '2D dieline'], ['3d', '3D fold']]} onChange={(v) => setView3d(v === '3d')} />
          {d && (
            <span className="dc-read">
              Flat <b>{show(d.cut_w, unit)} × {show(d.cut_h, unit)}</b> · with bleed {show(d.width, unit)} × {show(d.height, unit)} · cut {show(lens.cut, unit)} · crease {show(lens.crease, unit)}
            </span>
          )}
        </div>
        {(genErr || (gen && gen.problems.length > 0)) && <div className="dc-warn">{genErr || gen?.problems.join(' · ')}</div>}
        <div className="canvas empty-bg" style={{ position: 'relative' }}>
          {d && !view3d && <DielineCanvas d={d} layers={layers} dims={dims} unit={unit} fitKey={cur.entryId} dim={!!genErr} />}
          {d && view3d && <Fold3DView d={d} name={cur.name} flash={flash} />}
          {!d && !genErr && <div className="hint" style={{ padding: 20 }}>Building…</div>}
        </div>
      </div>
    </div>
  )
}

