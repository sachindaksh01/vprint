import { useEffect, useState } from 'react'
import { Num, Switch } from './ui'

/** App-wide rules (Printji's AppSettings): kept between runs. */
export interface Checks { sizes: boolean; slot: boolean; off: boolean; pics: boolean; forms: boolean; rgb: boolean; dpi: boolean }
export interface GlobalCfg {
  ovShow: boolean
  ovScale: number
  prefix: string
  suffix: string
  checks: Checks
}
const KEY = 'unikit.global'
export const GLOBAL_DEFAULT: GlobalCfg = {
  ovShow: true,
  ovScale: 140,
  prefix: '',
  suffix: '',
  checks: { sizes: false, slot: false, off: false, pics: false, forms: false, rgb: false, dpi: false },
}
export function loadGlobal(): GlobalCfg {
  try {
    const g = JSON.parse(localStorage.getItem(KEY) ?? '{}') as Partial<GlobalCfg>
    return { ...GLOBAL_DEFAULT, ...g, checks: { ...GLOBAL_DEFAULT.checks, ...(g.checks ?? {}) } }
  } catch {
    return GLOBAL_DEFAULT
  }
}
export const saveGlobal = (g: GlobalCfg) => localStorage.setItem(KEY, JSON.stringify(g))

export const exportName = (g: GlobalCfg, base: string) => `${g.prefix}${base}${g.suffix || (g.prefix ? '' : '-imposed')}.pdf`

function Group(props: { title: string; note?: string; children: React.ReactNode }) {
  return (
    <>
      <div className="mgt" style={{ marginTop: 18 }}>{props.title}</div>
      <div className="mgb">{props.children}</div>
      {props.note && <div className="mlh" style={{ margin: '6px 4px 0' }}>{props.note}</div>}
    </>
  )
}
function Row(props: { label: string; sub?: string; children: React.ReactNode }) {
  return (
    <div className="mline" style={{ minHeight: 46 }}>
      <div style={{ flex: 1, minWidth: 0 }}>
        <div className="mlt">{props.label}</div>
        {props.sub && <div className="mlh">{props.sub}</div>}
      </div>
      <div className="mlc">{props.children}</div>
    </div>
  )
}

export function GlobalDialog(props: {
  cfg: GlobalCfg
  onCfg: (g: GlobalCfg) => void
  resize: [number, number] | null
  onResize: (r: [number, number] | null) => void
  dieMarks: boolean
  onDie: (v: boolean) => void
  unit: 'mm' | 'cm' | 'in' | 'pt'
  onClose: () => void
}) {
  const { cfg } = props
  const f = props.unit === 'cm' ? 10 : props.unit === 'in' ? 25.4 : props.unit === 'pt' ? 25.4 / 72 : 1
  const set = (p: Partial<GlobalCfg>) => props.onCfg({ ...cfg, ...p })
  const chk = (k: keyof Checks, label: string, sub?: string, built = true) => (
    <Row label={label} sub={built ? sub : 'UniKit can’t check this yet'}>
      <Switch on={cfg.checks[k]} onChange={(v) => set({ checks: { ...cfg.checks, [k]: v } })} label={label} />
    </Row>
  )
  useEffect(() => {
    const k = (e: KeyboardEvent) => (e.key === 'Escape' || e.key === 'Enter') && props.onClose()
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])
  const [scrolled, setScrolled] = useState(false)
  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="mdlg" style={{ width: 500 }}>
        <div className="mhead">
          <div>
            <div className="mh1">Global settings</div>
            <div className="mh2">These rules apply in every module — N-up, booklet, gang up, VDP.</div>
          </div>
          <button className="help">?</button>
        </div>
        <div style={{ overflow: 'auto', padding: '4px 18px 18px', maxHeight: 'calc(100vh - 200px)' }} onScroll={() => setScrolled(true)}>
          <Group title="Page resize">
            <Row label="Resize all pages" sub="Scale every page of the open PDF to one size before imposing">
              <Switch on={!!props.resize} onChange={(v) => props.onResize(v ? [85, 55] : null)} label="Resize all pages" />
            </Row>
            {props.resize && (
              <>
                <Row label={`Width (${props.unit})`}><Num value={props.resize[0] / f} min={1 / f} max={5000 / f} step={f === 1 ? 1 : 0.1} onChange={(v) => props.onResize([v * f, props.resize![1]])} /></Row>
                <Row label={`Height (${props.unit})`}><Num value={props.resize[1] / f} min={1 / f} max={5000 / f} step={f === 1 ? 1 : 0.1} onChange={(v) => props.onResize([props.resize![0], v * f])} /></Row>
              </>
            )}
          </Group>

          <Group title="Preview page numbers" note="The magenta numbers are preview-only — they never print or export.">
            <Row label="Show page numbers on the preview"><Switch on={cfg.ovShow} onChange={(v) => set({ ovShow: v })} label="Show page numbers" /></Row>
            <Row label="Number size (%)"><Num value={cfg.ovScale} min={50} max={300} step={10} onChange={(v) => set({ ovScale: Math.round(v) })} /></Row>
          </Group>

          <Group title="Export file name" note={`Example: ${exportName(cfg, 'brochure')}`}>
            <Row label="Prefix"><input className="field" style={{ width: 200 }} value={cfg.prefix} onChange={(e) => set({ prefix: e.target.value })} /></Row>
            <Row label="Suffix"><input className="field" style={{ width: 200 }} value={cfg.suffix} onChange={(e) => set({ suffix: e.target.value })} /></Row>
          </Group>

          <Group title="Check before every export" note="When a check finds something, Export shows it first — Export anyway, or back to the layout.">
            {chk('sizes', 'Pages of different sizes')}
            {chk('slot', 'Pages bigger than their slot', 'Their edges would reach into the neighbours')}
            {chk('off', 'Anything off the sheet')}
            {chk('pics', 'Missing mark pictures', undefined, false)}
            {chk('forms', 'Comments and form fields', 'They are never printed on the sheets', false)}
            {chk('rgb', 'RGB pictures', 'Off by default: Press Check covers it', false)}
            {chk('dpi', 'Pictures under 200 dpi', 'Off by default: Press Check covers it', false)}
          </Group>

          <Group title="Die cutter" note="Four 5 mm dots, 12.5 mm in from each corner of any sheet size; the corners stay free of artwork. Crop marks, registration targets, the colour bar and text lines are in Marks ▾ at the top.">
            <Row label="Vulcan die-cutter marks" sub="4 corner dots for the cutter's camera"><Switch on={props.dieMarks} onChange={props.onDie} label="Die-cutter marks" /></Row>
          </Group>
        </div>
        <div className="mfoot" style={{ justifyContent: 'space-between' }}>
          <span className="hint" style={{ margin: 0 }}>{scrolled ? '' : 'Scroll for more'}</span>
          <button className="btn primary" style={{ height: 30, minWidth: 84 }} onClick={props.onClose}>Done</button>
        </div>
      </div>
    </>
  )
}
