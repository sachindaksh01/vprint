// Shapes returned by the Curves commands (unikit-convert, camelCase).

export type Status = 'Detected' | 'NotDetected' | 'Unsupported' | 'Unknown' | 'Warning'
export interface Item { group: string; label: string; status: Status; detail: string; pages: number[] }
export interface FontInfo {
  name: string; baseFont: string; subtype: string; cidSubtype: string; embedded: boolean; program: string; subset: boolean
  encoding: string; toUnicode: boolean; standard14: boolean; embeddingRights: string; restricted: boolean
}
export interface FontUse { info: FontInfo; pages: number[]; runs: number; glyphs: number; invisibleGlyphs: number; sample: string; scripts: string[]; sizes: [number, number]; issues: string[] }
export interface TextRun { page: number; font: string; size: number; x: number; y: number; angle: number; charSpacing: number; wordSpacing: number; scaling: number; renderMode: number; fill: string; stroke: string; text: string }
export interface PageInfo {
  n: number; widthPt: number; heightPt: number; orientation: string; rotate: number
  mediaBox: number[]; cropBox: number[] | null; trimBox: number[] | null; bleedBox: number[] | null; artBox: number[] | null
  textRuns: number; glyphs: number; paths: number; images: number; shadings: number; transparentObjects: number; annotations: number
}
export interface ImageInfo { page: number; widthPx: number; heightPx: number; widthMm: number; heightMm: number; dpiX: number; dpiY: number; colorSpace: string; model: string; bits: number; filter: string; softMask: boolean; mask: boolean; imageMask: boolean; inline: boolean; icc: boolean }
export interface Report {
  file: string; fileSize: number; version: string; pageCount: number
  permissions: { encrypted: boolean; passwordRequired: boolean; print: boolean | null; modify: boolean | null; copy: boolean | null; annotate: boolean | null; conversionAllowed: boolean }
  metadata: [string, string][]; xmp: boolean; pages: PageInfo[]; fonts: FontUse[]
  text: { runs: number; glyphs: number; minSize: number; maxSize: number; rotatedRuns: number; scaledRuns: number; skewedRuns: number; charSpacingRuns: number; wordSpacingRuns: number; riseRuns: number; renderModes: number[]; noUnicodeGlyphs: number; samples: TextRun[] }
  vectors: { paths: number; filled: number; stroked: number; lines: number; curves: number; clipPaths: number; evenOdd: number; dashed: number; maxSegments: number; complexPaths: number; hairlines: number; forms: number }
  images: ImageInfo[]
  colors: { rgbOps: number; cmykOps: number; grayOps: number; labOps: number; spotOps: number; spots: string[]; iccProfiles: string[]; outputIntents: string[]; overprintOps: number }
  effects: { alphaOps: number; softMasks: number; blendModes: string[]; groups: number; shadings: number[]; shadingPatterns: number; tilingPatterns: number; imageSoftMasks: number }
  items: Item[]; corelRisks: string[]; unsupported: string[]
}

export type Mode = 'preserve' | 'outline' | 'corel' | 'visual'
export type Format = 'cdr' | 'pdf' | 'eps' | 'svg' | 'png'
export type Profile = 'original' | 'outlined' | 'corel' | 'printready' | 'pdfx1a' | 'pdfx4'
export interface Options { mode: Mode; allowSubstitution: boolean; dpi: number; rasterColor: 'auto' | 'cmyk' | 'rgb'; corelFlattenAlpha: boolean; fullPageRaster: boolean }
export interface Spec {
  formats: Format[]
  pdf: { profiles: Profile[]; toCmyk: boolean; embedFonts: boolean; keepSpots: boolean; icc: string; outputCondition: string; images: 'keep' | 'jpeg'; jpegQuality: number; maxDpi: number; flattenDpi: number }
  eps: { textToCurves: boolean; cmyk: boolean; boundingBox: 'page' | 'artwork'; flattenDpi: number }
  svg: { package: boolean; units: 'mm' | 'pt' | 'px' }
  png: { dpi: number; transparent: boolean }
  cdr: { version: number; source: 'pdf' | 'eps'; timeoutS: number }
  pages: string; compare: boolean; compareDpi: number; comparePages: number; zip: boolean
}

export interface Flattened { page: number; kinds: string[]; mm: number[]; areaPct: number; dpi: number; color: string }
export interface ProcessLog { mode: Mode; steps: string[]; substitutedFonts: string[]; gsWarnings: string[]; textLeft: number; fontsLeft: string[]; invisibleGlyphsDropped: number; flatten: { objects: Flattened[]; pagesChanged: number[]; notes: string[] }; fullPageRaster: boolean }
export interface PageCompare { page: number; sizeMatch: boolean; meanDiff: number; strictPct: number; tolerantPct: number; ssim: number; regions: number[][]; verdict: string; diffPng: string | null; sidePng: string | null; originalPng: string | null; resultPng: string | null }
export interface Comparison { kind: string; renderer: string; dpi: number; pages: PageCompare[]; note: string }
export interface OutFile { format: Format; path: string; label: string; bytes: number }
export interface FormatResult { files: OutFile[]; notes: string[]; problems: string[]; comparisons: Comparison[]; checks: { name: string; pass: boolean; detail: string }[] }
export interface RunOut { job: string; work: string; processed: string; log: ProcessLog; exports: { format: Format; ok: boolean; error: string; result: FormatResult | null }[]; outDir: string; files: string[]; zip: string | null; summary: string; seconds: number }
export interface Tools { ghostscript: string | null; ghostscriptPath: string | null; mupdf: string | null; corel: string | null; corelRunning: boolean; problems: string[] }

export const DEFAULT_OPTIONS: Options = { mode: 'outline', allowSubstitution: false, dpi: 300, rasterColor: 'auto', corelFlattenAlpha: false, fullPageRaster: false }
export const DEFAULT_SPEC: Spec = {
  formats: ['pdf'],
  pdf: { profiles: ['outlined'], toCmyk: false, embedFonts: true, keepSpots: true, icc: '', outputCondition: 'Custom CMYK', images: 'keep', jpegQuality: 90, maxDpi: 0, flattenDpi: 300 },
  eps: { textToCurves: true, cmyk: false, boundingBox: 'page', flattenDpi: 300 },
  svg: { package: false, units: 'mm' },
  png: { dpi: 300, transparent: false },
  cdr: { version: 0, source: 'pdf', timeoutS: 600 },
  pages: '', compare: true, compareDpi: 100, comparePages: 3, zip: false,
}

export const MODES: [Mode, string, string][] = [
  ['preserve', 'Preserve original', 'No change. The file is copied and analysed; warnings are shown.'],
  ['outline', 'Outline all text', 'Every glyph becomes a vector path at its exact place. Everything else stays as it is.'],
  ['corel', 'Corel compatibility', 'Text to curves, then only what CorelDRAW imports badly (blend modes, soft masks, mesh gradients, patterns) becomes a picture of its own area.'],
  ['visual', 'Visual master', 'Text to curves and every transparent or complex object made into a high-resolution picture of its own area, so every program shows it the same. Nothing else is touched.'],
]
export const FORMATS: [Format, string, string][] = [
  ['cdr', 'CDR', 'Saved by CorelDRAW itself (needs CorelDRAW on this PC)'],
  ['pdf', 'PDF', 'Original, outlined, Corel, print-ready, PDF/X-1a, PDF/X-4'],
  ['eps', 'EPS', 'One file per page; transparency flattened first'],
  ['svg', 'SVG', 'One file per page; text as real paths'],
  ['png', 'PNG', 'Pictures of the pages at the resolution you choose'],
]
export const PROFILES: [Profile, string][] = [
  ['original', 'Original (unchanged copy)'], ['outlined', 'Outlined (text as curves)'], ['corel', 'Corel-compatible'],
  ['printready', 'Print-ready'], ['pdfx1a', 'PDF/X-1a'], ['pdfx4', 'PDF/X-4'],
]
export const GROUPS: Record<string, string> = { a: 'Document', b: 'Fonts', c: 'Text', d: 'Vectors', e: 'Pictures', f: 'Colour', g: 'Effects' }
export const STATUS_TONE: Record<Status, string> = { Detected: '#1e6fd9', NotDetected: '#8a8f98', Unsupported: '#c93438', Unknown: '#7a5af5', Warning: '#c88600' }
export const STATUS_LABEL: Record<Status, string> = { Detected: 'Detected', NotDetected: 'Not detected', Unsupported: 'Unsupported', Unknown: 'Unknown', Warning: 'Warning' }
