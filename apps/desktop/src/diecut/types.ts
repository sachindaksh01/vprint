// Shapes of what the Rust die-cut engine (crates/unikit-diecut) sends over IPC.

export type P = [number, number]
export type Kind = 'bleed' | 'glue' | 'guide' | 'crease' | 'perf' | 'cut'
export type Values = Record<string, number | string | boolean>

export interface Line { kind: Kind; pts: P[]; closed: boolean }
export interface Panel { name: string; poly: P[]; parent: number | null; hinge: [P, P] | null; angle: number; glue: boolean; piece: number; hinge_path: P[] }
export interface Dim { a: P; b: P; label: string; off: number }
export interface Dieline {
  lines: Line[]
  panels: Panel[]
  dims: Dim[]
  pieces: { name: string; bbox: number[] }[]
  width: number
  height: number
  cut_w: number
  cut_h: number
  warnings: string[]
  fold3d: boolean
}
export interface Generated { dieline: Dieline; values: Values; problems: string[] }

interface SpecBase { key: string; label: string; group: string; help: string }
export type Spec = SpecBase &
  (
    | { type: 'len'; default: number; min: number; max: number }
    | { type: 'count'; default: number; min: number; max: number }
    | { type: 'choice'; default: string; options: [string, string][] }
    | { type: 'flag'; default: boolean }
  )
export interface TemplateInfo { id: string; name: string; summary: string; params: Spec[] }

export interface Entry {
  id: string
  model: string
  name: string
  categories: string[]
  tags: string[]
  defaultsIn: Record<string, number>
  options: Record<string, string>
  geometry: string
  status: 'built' | 'planned'
  source: string
}

/** A design saved by the user ("My templates"), kept in localStorage. */
export interface Mine { name: string; template: string; values: Values; unit: Unit; saved: string }

/** The app-wide unit from the top bar (mm · cm · inch · pt). */
export type Unit = 'mm' | 'cm' | 'in' | 'pt'
export const IN = 25.4
const PER: Record<Unit, number> = { mm: 1, cm: 10, in: IN, pt: IN / 72 }
/** decimals shown and the arrow-key step for each unit */
export const digits = (u: Unit) => ({ mm: 1, cm: 2, in: 2, pt: 1 })[u]
export const stepOf = (u: Unit) => ({ mm: 0.5, cm: 0.05, in: 0.0625, pt: 1 })[u]

export const KIND_STYLE: Record<Kind, { colour: string; label: string; dash?: number[] }> = {
  bleed: { colour: '#1f9d55', label: 'Bleed' },
  glue: { colour: '#9a9aa2', label: 'Glue area' },
  guide: { colour: '#00a3c4', label: 'Guides', dash: [2, 4] },
  crease: { colour: '#d92d2d', label: 'Crease / fold', dash: [7, 4] },
  perf: { colour: '#8a3fbf', label: 'Perforation', dash: [2, 3] },
  cut: { colour: '#1f3fbf', label: 'Cut / trim' },
}

/** Sheet sizes for "how many fit" and the gang sheet (mm). Print-then-cut areas are the usual Cricut limits — UNVERIFIED against the reference. */
export const SHEETS: [string, string, number, number][] = [
  ['ptc-letter', 'Print Then Cut — Letter (6.75 × 9.25 in)', 6.75 * IN, 9.25 * IN],
  ['ptc-a4', 'Print Then Cut — A4 (6.75 × 9.25 in)', 6.75 * IN, 9.25 * IN],
  ['mat12', 'Cutting mat 12 × 12 in', 12 * IN, 12 * IN],
  ['mat24', 'Cutting mat 12 × 24 in', 12 * IN, 24 * IN],
  ['letter', 'Letter 8.5 × 11 in', 8.5 * IN, 11 * IN],
  ['legal', 'Legal 8.5 × 14 in', 8.5 * IN, 14 * IN],
  ['tabloid', 'Tabloid 11 × 17 in', 11 * IN, 17 * IN],
  ['12x18', '12 × 18 in', 12 * IN, 18 * IN],
  ['13x19', '13 × 19 in', 13 * IN, 19 * IN],
  ['a4', 'A4 210 × 297 mm', 210, 297],
  ['a3', 'A3 297 × 420 mm', 297, 420],
  ['a2', 'A2 420 × 594 mm', 420, 594],
  ['sra3', 'SRA3 320 × 450 mm', 320, 450],
  ['sra2', 'SRA2 450 × 640 mm', 450, 640],
]

export const toUnit = (mm: number, u: Unit) => mm / PER[u]
export const fromUnit = (v: number, u: Unit) => v * PER[u]
export const show = (mm: number, u: Unit) => `${toUnit(mm, u).toFixed(digits(u))} ${u}`

/** Values for a library entry: the reference's default L × W × H (inches) plus its option preset. */
export function entryValues(e: Entry, info: TemplateInfo): Values {
  const v: Values = {}
  for (const [k, x] of Object.entries(e.defaultsIn)) if (info.params.some((p) => p.key === k)) v[k] = x * IN
  for (const [k, x] of Object.entries(e.options)) {
    const s = info.params.find((p) => p.key === k)
    if (!s) continue
    if (s.type === 'flag') v[k] = x === 'on' || x === 'true'
    else if (s.type === 'choice') v[k] = x
    else if (!Number.isNaN(Number(x))) v[k] = Number(x) * (s.type === 'len' ? IN : 1)
  }
  return v
}

export function defaults(info: TemplateInfo): Values {
  const v: Values = {}
  for (const p of info.params) v[p.key] = p.default
  return v
}

/** How many copies of a w × h piece fit on a sheet, either way round (one orientation for all). */
export function fitCount(w: number, h: number, sw: number, sh: number, gap: number, margin: number) {
  const uw = sw - 2 * margin, uh = sh - 2 * margin
  const n = (a: number, b: number) => Math.max(0, Math.floor((uw + gap) / (a + gap))) * Math.max(0, Math.floor((uh + gap) / (b + gap)))
  return Math.max(n(w, h), n(h, w))
}

export function polyLength(pts: P[], closed: boolean) {
  let s = 0
  for (let i = 1; i < pts.length; i++) s += Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])
  if (closed && pts.length > 1) s += Math.hypot(pts[0][0] - pts[pts.length - 1][0], pts[0][1] - pts[pts.length - 1][1])
  return s
}
