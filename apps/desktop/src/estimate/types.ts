import lalshah from './lalshah.json'
// Estimate: the shapes the Rust engine (src-tauri/src/estimate.rs) reads and returns, the starting rate list,
// and the small helpers the screens share. No price is fixed anywhere in the program: whatever is in
// "Rates" is what a job is costed with, and a rate left at 0 is reported instead of silently used.

export interface Paper { id: string; name: string; category: 'digital' | 'offset'; finish: 'coated' | 'uncoated'; gsm: number; wMm: number; hMm: number; price: number; basis: 'sheet' | 'ream' | 'kg'; supplier: string; auto: boolean }
export interface DigitalRates { colourPerSide: number; bwPerSide: number; setup: number; minJob: number; makereadySheets: number; wastePct: number; marginMm: number; sheetsPerHour: number; setupHours: number; leadDays: number }
export interface OffsetRates { plateEach: number; makereadyCharge: number; makereadySheetsPerPlate: number; rate1cPer1000: number; rate2cPer1000: number; rate4cPer1000: number; minJob: number; wastePct: number; marginMm: number; sheetsPerHour: number; setupHours: number; leadDays: number }
export interface CutRates { method: 'sheet' | 'cut' | 'piece' | 'per100' | 'fixed'; rate: number; setup: number; minJob: number; lift: number }
export interface Op { id: string; name: string; group: string; basis: 'sheet' | 'piece' | 'per100' | 'sqft' | 'job'; rate: number; setup: number; minJob: number; minQty: number; wastePct: number; perSide: boolean }
export interface Pack { id: string; name: string; basis: 'set' | 'piece' | 'job'; rate: number }
export interface Rates { papers: Paper[]; digital: DigitalRates; offset: OffsetRates; cutting: CutRates; finishing: Op[]; packaging: Pack[]; overheadPct: number }
export interface Company { name: string; phone: string; address: string; gstNo: string; gstPct: number; validDays: number; terms: string }

export interface Pick { op: string; sides: number }
export interface Other { name: string; amount: number }
export type PriceMode = 'multiplier' | 'markup' | 'margin' | 'fixed' | 'override'
export interface Job {
  product: string; name: string; customer: string
  widthMm: number; heightMm: number; bleedMm: number; gutterMm: number
  qty: number; perSet: number; sides: number; colours: number; variable: boolean; designs: number
  gsm: number; finish: '' | 'coated' | 'uncoated'; paperDigital: string; paperOffset: string
  ups: number; rotate: boolean; method: 'auto' | 'digital' | 'offset'
  finishing: Pick[]; packaging: string[]; other: Other[]
  pricing: { mode: PriceMode; value: number; gstPct: number; shipping: number }
  pages: number; coverGsm: number; selfCover: boolean
}

export interface Layout { ups: number; cols: number; rows: number; rotated: boolean; manual: boolean; pieceW: number; pieceH: number; sheetW: number; sheetH: number; x0: number; y0: number; gutter: number; bleed: number; utilisation: number; cuts: number }
export interface Line { group: string; label: string; calc: string; amount: number }
export interface CompOut { label: string; paper: string; supplier: string; sheetW: number; sheetH: number; gsm: number; pieces: number; netSheets: number; extraSheets: number; sheets: number; layout: Layout }
export interface PriceOut { cost: number; price: number; profit: number; markupPct: number; marginPct: number; gstPct: number; gst: number; shipping: number; payable: number; perSet: number; perPiece: number }
export interface MethodOut { method: 'digital' | 'offset'; available: boolean; suitable: boolean; note: string; total: number; perPiece: number; perSet: number; hours: number; days: number; lines: Line[]; comps: CompOut[]; price: PriceOut }
export interface Outcome { pieces: number; sets: number; methods: MethodOut[]; chosen: 'digital' | 'offset'; reason: string; saving: number; warnings: string[] }

export interface Quote { id: string; at: number; number: string; job: Job; chosen: 'digital' | 'offset'; outcome: Outcome; company: Company; text: string; html: string }
export interface Template { id: string; name: string; job: Job }

/* ───────── products ───────── */

export interface Product { id: string; name: string; w: number; h: number; sides: number; colours: number; gsm: number; perSet: number; finish: string; note?: string }
export const PRODUCTS: Product[] = [
  { id: 'card', name: 'Business card', w: 88, h: 55, sides: 2, colours: 4, gsm: 350, perSet: 100, finish: '' },
  { id: 'invitation', name: 'Invitation card', w: 127, h: 178, sides: 2, colours: 4, gsm: 300, perSet: 100, finish: '' },
  { id: 'letterhead', name: 'Letterhead', w: 210, h: 297, sides: 1, colours: 4, gsm: 100, perSet: 100, finish: '' },
  { id: 'envelope', name: 'Envelope', w: 229, h: 114, sides: 1, colours: 1, gsm: 100, perSet: 100, finish: '' },
  { id: 'sticker', name: 'Sticker / label', w: 50, h: 50, sides: 1, colours: 4, gsm: 120, perSet: 100, finish: '' },
  { id: 'flyer', name: 'Flyer / leaflet', w: 148, h: 210, sides: 2, colours: 4, gsm: 130, perSet: 1000, finish: 'coated' },
  { id: 'brochure', name: 'Brochure', w: 210, h: 297, sides: 2, colours: 4, gsm: 170, perSet: 100, finish: 'coated' },
  { id: 'booklet', name: 'Booklet', w: 148, h: 210, sides: 2, colours: 4, gsm: 130, perSet: 1, finish: 'coated' },
  { id: 'poster', name: 'Poster', w: 297, h: 420, sides: 1, colours: 4, gsm: 170, perSet: 1, finish: 'coated' },
  { id: 'certificate', name: 'Certificate', w: 210, h: 297, sides: 1, colours: 4, gsm: 300, perSet: 1, finish: '' },
  { id: 'box', name: 'Packaging box (flat)', w: 300, h: 200, sides: 1, colours: 4, gsm: 300, perSet: 1, finish: '' },
  { id: 'custom', name: 'Custom product', w: 100, h: 100, sides: 1, colours: 4, gsm: 150, perSet: 1, finish: '' },
]

/* ───────── paper list structure (Digital / Offset · size · finish · GSM band · supplier) ───────── */

/** The paper list read from lalshah.com (listing pages, rates for loose sheets, packs and kg stock). */
export const LALSHAH = lalshah as unknown as { source: string; date: string; papers: Paper[] }

export const DIGITAL_SIZES: [string, number, number][] = [['12 × 18 in', 304.8, 457.2], ['13 × 19 in', 330.2, 482.6], ['A3', 297, 420]]
export const OFFSET_SIZES: [string, number, number][] = [
  ['18 × 23 in', 457.2, 584.2], ['20 × 30 in', 508, 762], ['23 × 36 in', 584.2, 914.4], ['25 × 36 in', 635, 914.4], ['25 × 38 in', 635, 965.2], ['30 × 40 in', 762, 1016],
]
export const GSM_BANDS: [string, number, number][] = [['80–150', 80, 150], ['151–250', 151, 250], ['251–350', 251, 350], ['351–400+', 351, 9999]]
export const SUPPLIERS = ['Lalshah', 'Other suppliers', 'Manual']

export const sizeName = (w: number, h: number): string => {
  const near = (a: number, b: number) => Math.abs(a - b) < 1.5
  for (const [n, sw, sh] of [...DIGITAL_SIZES, ...OFFSET_SIZES]) if ((near(w, sw) && near(h, sh)) || (near(w, sh) && near(h, sw))) return n
  return `${Math.round(w)} × ${Math.round(h)} mm`
}

let seq = 0
export const newId = (p: string) => `${p}${Date.now().toString(36)}${(seq++).toString(36)}`

const paper = (id: string, cat: 'digital' | 'offset', size: [string, number, number], finish: 'coated' | 'uncoated', gsm: number, price = 0): Paper => ({
  id, name: `${size[0]} ${finish === 'coated' ? 'Art' : 'Uncoated'} ${gsm} GSM`, category: cat, finish, gsm, wMm: size[1], hMm: size[2], price, basis: 'sheet', supplier: 'Manual', auto: true,
})

// Prices are left at 0 on purpose (they are yours to enter). The one price filled in is ₹26 for a 350 GSM 13 × 19 sheet, from your own example.
export const DEFAULT_RATES: Rates = {
  papers: [
    paper('d1', 'digital', DIGITAL_SIZES[1], 'coated', 130), paper('d2', 'digital', DIGITAL_SIZES[1], 'coated', 170), paper('d3', 'digital', DIGITAL_SIZES[1], 'coated', 300),
    paper('d4', 'digital', DIGITAL_SIZES[1], 'coated', 350, 26), paper('d5', 'digital', DIGITAL_SIZES[1], 'uncoated', 100), paper('d6', 'digital', DIGITAL_SIZES[1], 'uncoated', 300),
    ...LALSHAH.papers,
  ],
  digital: { colourPerSide: 0, bwPerSide: 0, setup: 0, minJob: 0, makereadySheets: 5, wastePct: 1, marginMm: 5, sheetsPerHour: 1500, setupHours: 0.5, leadDays: 1 },
  offset: { plateEach: 0, makereadyCharge: 0, makereadySheetsPerPlate: 25, rate1cPer1000: 0, rate2cPer1000: 0, rate4cPer1000: 0, minJob: 0, wastePct: 3, marginMm: 10, sheetsPerHour: 4000, setupHours: 2, leadDays: 3 },
  cutting: { method: 'sheet', rate: 1, setup: 0, minJob: 0, lift: 100 },
  finishing: [
    { id: 'lam-matte', name: 'Matte lamination', group: 'Lamination', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: true },
    { id: 'lam-gloss', name: 'Gloss lamination', group: 'Lamination', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: true },
    { id: 'lam-velvet', name: 'Velvet lamination', group: 'Lamination', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: true },
    { id: 'uv', name: 'UV coating', group: 'Coating', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: true },
    { id: 'spot-uv', name: 'Spot UV', group: 'Coating', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: true },
    { id: 'foil-gold', name: 'Gold foil', group: 'Foil', basis: 'piece', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'foil-silver', name: 'Silver foil', group: 'Foil', basis: 'piece', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'round', name: 'Round corner cutting', group: 'Cutting', basis: 'per100', rate: 20, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'straight', name: 'Straight cutting', group: 'Cutting', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'die', name: 'Die cutting', group: 'Cutting', basis: 'piece', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'kiss', name: 'Kiss cutting', group: 'Cutting', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'crease', name: 'Creasing', group: 'Folding', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'fold', name: 'Folding', group: 'Folding', basis: 'piece', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'bind', name: 'Binding', group: 'Binding', basis: 'piece', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
    { id: 'perf', name: 'Perforation', group: 'Cutting', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false },
  ],
  packaging: [
    { id: 'box', name: 'Individual box', basis: 'set', rate: 25 },
    { id: 'bulk', name: 'Bulk packaging', basis: 'job', rate: 0 },
    { id: 'plastic', name: 'Plastic packaging', basis: 'set', rate: 0 },
    { id: 'shrink', name: 'Shrink wrapping', basis: 'set', rate: 0 },
  ],
  overheadPct: 0,
}

export const DEFAULT_COMPANY: Company = {
  name: 'Your printing press', phone: '', address: '', gstNo: '', gstPct: 18, validDays: 15,
  terms: '50% advance, balance before delivery.\nPrices are for the artwork and quantity above; changes in either need a new quotation.\nColours may vary slightly from the screen proof.\nDelivery time starts when the artwork is approved and the advance is received.',
}

export const newJob = (p: Product = PRODUCTS[0], gstPct = 18): Job => ({
  product: p.id, name: '', customer: '', widthMm: p.w, heightMm: p.h, bleedMm: 3, gutterMm: 6,
  qty: 1000, perSet: p.perSet, sides: p.sides, colours: p.colours, variable: false, designs: 1,
  gsm: p.gsm, finish: p.finish as Job['finish'], paperDigital: 'auto', paperOffset: 'auto',
  ups: 0, rotate: true, method: 'auto', finishing: [], packaging: [], other: [],
  pricing: { mode: 'multiplier', value: 2.5, gstPct, shipping: 0 },
  pages: 24, coverGsm: 300, selfCover: false,
})

export const OTHER_EXPENSES = ['Labour', 'Electricity', 'Machine running', 'Transportation', 'Outsourcing', 'Quality control', 'Miscellaneous']

/* ───────── helpers ───────── */

export const inr = (v: number): string => {
  const neg = v < 0
  const p = Math.round(Math.abs(v) * 100)
  const whole = Math.floor(p / 100)
  const frac = p % 100
  const s = String(whole)
  const head = s.length > 3 ? s.slice(0, -3).replace(/\B(?=(\d{2})+(?!\d))/g, ',') + ',' + s.slice(-3) : s
  return `${neg && p ? '-' : ''}₹${head}${frac ? '.' + String(frac).padStart(2, '0') : ''}`
}
export const pct = (v: number) => `${Math.round(v * 10) / 10}%`

export const GROUPS: [string, string][] = [
  ['paper', 'Paper'], ['printing', 'Printing'], ['plates', 'Plate making'], ['makeready', 'Make-ready'], ['wastage', 'Wastage'],
  ['cutting', 'Cutting'], ['finishing', 'Finishing'], ['packaging', 'Packaging'], ['other', 'Other expenses'], ['overhead', 'Overhead'],
]
export const groupSum = (m: MethodOut, g: string) => m.lines.filter((l) => l.group === g).reduce((s, l) => s + Math.round(l.amount * 100), 0) / 100

export function load<T>(key: string, init: T): T {
  try {
    const s = localStorage.getItem(key)
    if (!s) return init
    const v = JSON.parse(s) as T
    return Array.isArray(init) || typeof init !== 'object' ? v : { ...init, ...v }
  } catch {
    return init
  }
}
export function save<T>(key: string, v: T) {
  try { localStorage.setItem(key, JSON.stringify(v)) } catch { /* storage full */ }
}
export const LS = { rates: 'vprint.est.rates', company: 'vprint.est.company', quotes: 'vprint.est.quotes', job: 'vprint.est.job', templates: 'vprint.est.templates', counter: 'vprint.est.counter' }
