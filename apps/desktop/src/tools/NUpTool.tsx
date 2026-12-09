import { useEffect, useMemo, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'

type ContentMode = 'sequential' | 'repeatEachPage'

interface FormState {
  sheetWidthMm: number
  sheetHeightMm: number
  landscape: boolean
  rows: number
  columns: number
  spaceAcrossMm: number
  spaceDownMm: number
  edgeMarginMm: number
  scaleToFit: boolean
  copies: number
  contentMode: ContentMode
}

interface SourceInfo {
  pageCount: number
  pageWidthMm: number
  pageHeightMm: number
}

interface NUpResult {
  sourcePages: number
  sheetsWritten: number
  cellWidthMm: number
  cellHeightMm: number
}

interface NUpPreview {
  sheetWidthMm: number
  sheetHeightMm: number
  cellWidthMm: number
  cellHeightMm: number
  sheets: (number | null)[][]
}

interface BestFit {
  rows: number
  columns: number
  rotated: boolean
}

const SHEET_PRESETS: Record<string, { w: number; h: number }> = {
  A4: { w: 210, h: 297 },
  Letter: { w: 215.9, h: 279.4 },
  A3: { w: 297, h: 420 },
  'A3 (12 x 18 in)': { w: 304.8, h: 457.2 },
}

const defaultForm: FormState = {
  sheetWidthMm: SHEET_PRESETS.A4.w,
  sheetHeightMm: SHEET_PRESETS.A4.h,
  landscape: false,
  rows: 1,
  columns: 2,
  spaceAcrossMm: 0,
  spaceDownMm: 0,
  edgeMarginMm: 0,
  scaleToFit: true,
  copies: 1,
  contentMode: 'sequential',
}

function Stepper({
  label,
  value,
  min = 0,
  step = 1,
  onChange,
}: {
  label: string
  value: number
  min?: number
  step?: number
  onChange: (v: number) => void
}) {
  return (
    <label className="block text-sm">
      <span className="text-slate-600 dark:text-slate-400">{label}</span>
      <div className="mt-1 flex items-center rounded border border-slate-300 dark:border-slate-600">
        <button
          type="button"
          onClick={() => onChange(Math.max(min, Number((value - step).toFixed(2))))}
          className="w-8 py-1 text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-700"
        >
          −
        </button>
        <input
          type="number"
          value={value}
          min={min}
          step={step}
          onChange={(e) => onChange(Math.max(min, Number(e.target.value)))}
          className="w-full border-x border-slate-300 bg-transparent px-1 py-1 text-center dark:border-slate-600"
        />
        <button
          type="button"
          onClick={() => onChange(Number((value + step).toFixed(2)))}
          className="w-8 py-1 text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-700"
        >
          +
        </button>
      </div>
    </label>
  )
}

function Segmented<T extends string>({
  options,
  value,
  onChange,
}: {
  options: { value: T; label: string }[]
  value: T
  onChange: (v: T) => void
}) {
  return (
    <div className="inline-flex rounded border border-slate-300 dark:border-slate-600">
      {options.map((o, i) => (
        <button
          key={o.value}
          type="button"
          onClick={() => onChange(o.value)}
          className={`px-3 py-1 text-sm ${i > 0 ? 'border-l border-slate-300 dark:border-slate-600' : ''} ${
            value === o.value
              ? 'bg-blue-600 text-white'
              : 'hover:bg-slate-100 dark:hover:bg-slate-700'
          }`}
        >
          {o.label}
        </button>
      ))}
    </div>
  )
}

export default function NUpTool() {
  const [form, setForm] = useState<FormState>(defaultForm)
  const [preset, setPreset] = useState('A4')
  const [printingSides, setPrintingSides] = useState<'one' | 'both'>('one')
  const [inputPath, setInputPath] = useState<string | null>(null)
  const [source, setSource] = useState<SourceInfo | null>(null)
  const [preview, setPreview] = useState<NUpPreview | null>(null)
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<NUpResult | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [visibleSheet, setVisibleSheet] = useState(0)

  function set<K extends keyof FormState>(key: K, value: FormState[K]) {
    setForm((f) => ({ ...f, [key]: value }))
  }

  function applyPreset(name: string) {
    setPreset(name)
    const p = SHEET_PRESETS[name]
    if (p) {
      set('sheetWidthMm', p.w)
      set('sheetHeightMm', p.h)
    }
  }

  async function pickInput() {
    const picked = await open({
      multiple: false,
      filters: [{ name: 'PDF', extensions: ['pdf'] }],
    })
    if (typeof picked !== 'string') return
    setInputPath(picked)
    setResult(null)
    setError(null)
    try {
      const info = await invoke<SourceInfo>('inspect_pdf', { path: picked })
      setSource(info)
    } catch (e) {
      setError(String(e))
      setSource(null)
    }
  }

  // Live preview: recompute whenever the file or any layout setting changes.
  useEffect(() => {
    if (!inputPath) {
      setPreview(null)
      return
    }
    let cancelled = false
    invoke<NUpPreview>('nup_preview', { inputPath, args: form })
      .then((p) => {
        if (!cancelled) {
          setPreview(p)
          setVisibleSheet(0)
        }
      })
      .catch(() => {
        if (!cancelled) setPreview(null)
      })
    return () => {
      cancelled = true
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [inputPath, JSON.stringify(form)])

  async function fillSheetBestFit() {
    if (!source) return
    try {
      const fit = await invoke<BestFit | null>('nup_best_fit', {
        args: form,
        allowRotate: false,
        pageWidthMm: source.pageWidthMm,
        pageHeightMm: source.pageHeightMm,
      })
      if (fit) {
        setForm((f) => ({ ...f, rows: fit.rows, columns: fit.columns }))
      }
    } catch (e) {
      setError(String(e))
    }
  }

  async function run() {
    if (!inputPath) return
    const outputPath = await save({
      defaultPath: inputPath.replace(/\.pdf$/i, '-nup.pdf'),
      filters: [{ name: 'PDF', extensions: ['pdf'] }],
    })
    if (!outputPath) return

    setBusy(true)
    setError(null)
    setResult(null)
    try {
      const r = await invoke<NUpResult>('impose_nup', {
        inputPath,
        outputPath,
        args: form,
      })
      setResult(r)
    } catch (e) {
      setError(String(e))
    } finally {
      setBusy(false)
    }
  }

  const cellsPerSheet = form.rows * form.columns
  const usedPct = useMemo(() => {
    if (!preview) return null
    const filled = preview.sheets.reduce(
      (sum, sheet) => sum + sheet.filter((c) => c !== null).length,
      0,
    )
    const total = preview.sheets.length * cellsPerSheet
    if (total === 0) return null
    const sheetArea = preview.sheetWidthMm * preview.sheetHeightMm
    const cellArea = preview.cellWidthMm * preview.cellHeightMm
    if (sheetArea === 0) return null
    return Math.round((((filled / preview.sheets.length) * cellArea) / sheetArea) * 100)
  }, [preview, cellsPerSheet])

  return (
    <div className="flex h-full gap-6">
      {/* Left: settings panel */}
      <div className="w-80 shrink-0 space-y-5 overflow-y-auto pr-2">
        <section>
          <h3 className="mb-1 text-sm font-semibold text-slate-700 dark:text-slate-300">
            Source PDF
          </h3>
          <div className="flex items-center gap-2">
            <button
              onClick={pickInput}
              className="rounded bg-slate-200 px-3 py-1.5 text-sm hover:bg-slate-300 dark:bg-slate-700 dark:hover:bg-slate-600"
            >
              Choose file…
            </button>
            <span className="truncate text-xs text-slate-500">
              {inputPath ? inputPath.split(/[\\/]/).pop() : 'No file chosen'}
            </span>
          </div>
          {source && (
            <p className="mt-1 text-xs text-slate-500">
              {source.pageCount} page(s) · {source.pageWidthMm.toFixed(0)} ×{' '}
              {source.pageHeightMm.toFixed(0)} mm each
            </p>
          )}
        </section>

        <section className="space-y-2 border-t border-slate-200 pt-4 dark:border-slate-700">
          <h3 className="text-sm font-semibold text-slate-700 dark:text-slate-300">Sheet</h3>
          <select
            className="w-full rounded border border-slate-300 bg-transparent px-2 py-1 text-sm dark:border-slate-600"
            value={preset}
            onChange={(e) => applyPreset(e.target.value)}
          >
            {Object.keys(SHEET_PRESETS).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
          <Segmented
            value={form.landscape ? 'landscape' : 'portrait'}
            onChange={(v) => set('landscape', v === 'landscape')}
            options={[
              { value: 'portrait', label: 'Portrait' },
              { value: 'landscape', label: 'Landscape' },
            ]}
          />
        </section>

        <section className="space-y-3 border-t border-slate-200 pt-4 dark:border-slate-700">
          <h3 className="text-sm font-semibold text-slate-700 dark:text-slate-300">Layout</h3>
          <button
            onClick={fillSheetBestFit}
            disabled={!source}
            className="w-full rounded bg-orange-600 px-3 py-2 text-sm font-medium text-white disabled:opacity-50"
          >
            Fill sheet — best fit
          </button>
          <p className="text-xs text-slate-500">
            Works out how many fit and sets rows × columns for you.
          </p>

          <label className="flex items-center gap-2 text-sm text-slate-400">
            <input type="checkbox" disabled />
            Turn pieces 90° <span className="text-xs opacity-60">(soon)</span>
          </label>

          <div className="grid grid-cols-2 gap-3">
            <Stepper label="Rows" value={form.rows} min={1} onChange={(v) => set('rows', v)} />
            <Stepper
              label="Columns"
              value={form.columns}
              min={1}
              onChange={(v) => set('columns', v)}
            />
            <Stepper
              label="Space across (mm)"
              value={form.spaceAcrossMm}
              step={0.5}
              onChange={(v) => set('spaceAcrossMm', v)}
            />
            <Stepper
              label="Space down (mm)"
              value={form.spaceDownMm}
              step={0.5}
              onChange={(v) => set('spaceDownMm', v)}
            />
            <Stepper
              label="Edge margin (mm)"
              value={form.edgeMarginMm}
              step={0.5}
              onChange={(v) => set('edgeMarginMm', v)}
            />
            <Stepper label="Copies" value={form.copies} min={1} onChange={(v) => set('copies', v)} />
          </div>

          <label className="flex items-center gap-2 text-sm">
            <input
              type="checkbox"
              checked={form.scaleToFit}
              onChange={(e) => set('scaleToFit', e.target.checked)}
            />
            Scale each page to fill its cell
          </label>

          <div>
            <span className="text-sm text-slate-600 dark:text-slate-400">What goes in each cell</span>
            <div className="mt-1">
              <Segmented
                value={form.contentMode}
                onChange={(v) => set('contentMode', v)}
                options={[
                  { value: 'sequential', label: 'Next page each time' },
                  { value: 'repeatEachPage', label: 'Repeat one page' },
                ]}
              />
            </div>
          </div>
        </section>

        <section className="space-y-2 border-t border-slate-200 pt-4 dark:border-slate-700">
          <h3 className="text-sm font-semibold text-slate-700 dark:text-slate-300">
            Printing sides
          </h3>
          <Segmented
            value={printingSides}
            onChange={setPrintingSides}
            options={[
              { value: 'one', label: 'One side' },
              { value: 'both', label: 'Both sides' },
            ]}
          />
          <p className="text-xs text-slate-500">
            One side = simplex · Both sides = duplex (front and back)
          </p>
        </section>
      </div>

      {/* Right: preview + run */}
      <div className="flex min-w-0 flex-1 flex-col">
        <div className="flex-1 overflow-auto rounded border border-slate-200 bg-slate-50 p-4 dark:border-slate-700 dark:bg-slate-900/40">
          {!preview && (
            <p className="text-sm text-slate-500">
              Choose a PDF to see a live preview of the imposed sheets here.
            </p>
          )}
          {preview && preview.sheets.length === 0 && (
            <p className="text-sm text-slate-500">No pages to lay out.</p>
          )}
          {preview && preview.sheets.length > 0 && (
            <SheetPreview
              sheetWidthMm={preview.sheetWidthMm}
              sheetHeightMm={preview.sheetHeightMm}
              cells={preview.sheets[Math.min(visibleSheet, preview.sheets.length - 1)]}
              rows={form.rows}
              columns={form.columns}
            />
          )}
        </div>

        {preview && preview.sheets.length > 1 && (
          <div className="mt-2 flex items-center justify-center gap-2 text-sm">
            <button
              onClick={() => setVisibleSheet((s) => Math.max(0, s - 1))}
              disabled={visibleSheet === 0}
              className="rounded px-2 py-1 hover:bg-slate-100 disabled:opacity-40 dark:hover:bg-slate-700"
            >
              ‹
            </button>
            <span className="text-slate-500">
              Sheet {visibleSheet + 1} of {preview.sheets.length}
            </span>
            <button
              onClick={() => setVisibleSheet((s) => Math.min(preview.sheets.length - 1, s + 1))}
              disabled={visibleSheet === preview.sheets.length - 1}
              className="rounded px-2 py-1 hover:bg-slate-100 disabled:opacity-40 dark:hover:bg-slate-700"
            >
              ›
            </button>
          </div>
        )}

        <div className="mt-3 flex items-center justify-between text-xs text-slate-500">
          <span>
            {form.rows}×{form.columns}-up
            {preview ? ` · ${preview.sheets.length} sheet(s)` : ''}
            {usedPct !== null ? ` · ${usedPct}% of the sheet used` : ''}
          </span>
        </div>

        <button
          onClick={run}
          disabled={!inputPath || busy}
          className="mt-3 rounded bg-blue-600 px-4 py-2 text-sm font-medium text-white disabled:opacity-50"
        >
          {busy ? 'Imposing…' : 'Impose'}
        </button>

        {result && (
          <p className="mt-3 rounded bg-green-50 p-3 text-sm text-green-800 dark:bg-green-900/30 dark:text-green-200">
            {result.sourcePages} source page(s) → {result.sheetsWritten} sheet(s), cell{' '}
            {result.cellWidthMm.toFixed(1)} × {result.cellHeightMm.toFixed(1)} mm.
          </p>
        )}
        {error && (
          <p className="mt-3 rounded bg-red-50 p-3 text-sm text-red-800 dark:bg-red-900/30 dark:text-red-200">
            {error}
          </p>
        )}
      </div>
    </div>
  )
}

/**
 * A single sheet drawn to scale, with each cell showing its assigned page
 * number (or blank if empty) — not the page's real content, just enough to
 * see the layout and ordering at a glance before exporting.
 */
function SheetPreview({
  sheetWidthMm,
  sheetHeightMm,
  cells,
  rows,
  columns,
}: {
  sheetWidthMm: number
  sheetHeightMm: number
  cells: (number | null)[]
  rows: number
  columns: number
}) {
  const maxPx = 420
  const scale = maxPx / Math.max(sheetWidthMm, sheetHeightMm)
  const widthPx = sheetWidthMm * scale
  const heightPx = sheetHeightMm * scale

  return (
    <div
      className="relative mx-auto border border-pink-400 bg-white shadow-sm"
      style={{ width: widthPx, height: heightPx }}
    >
      <div
        className="absolute inset-2 grid gap-1"
        style={{
          gridTemplateRows: `repeat(${rows}, 1fr)`,
          gridTemplateColumns: `repeat(${columns}, 1fr)`,
        }}
      >
        {cells.map((page, i) => (
          <div
            key={i}
            className={`flex items-center justify-center rounded text-xs font-medium ${
              page !== null
                ? 'bg-blue-100 text-blue-900 dark:bg-blue-900/40 dark:text-blue-100'
                : 'border border-dashed border-slate-300 text-slate-300 dark:border-slate-700'
            }`}
          >
            {page ?? ''}
          </div>
        ))}
      </div>
    </div>
  )
}
