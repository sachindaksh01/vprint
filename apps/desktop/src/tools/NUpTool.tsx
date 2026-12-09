import { useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'

interface NUpArgs {
  sheetWidthMm: number
  sheetHeightMm: number
  landscape: boolean
  rows: number
  columns: number
  gapMm: number
  marginMm: number
  scaleToFit: boolean
}

interface NUpResult {
  sourcePages: number
  sheetsWritten: number
  cellWidthMm: number
  cellHeightMm: number
}

const SHEET_PRESETS: Record<string, { w: number; h: number }> = {
  A4: { w: 210, h: 297 },
  Letter: { w: 215.9, h: 279.4 },
  A3: { w: 297, h: 420 },
}

const defaultArgs: NUpArgs = {
  sheetWidthMm: SHEET_PRESETS.A4.w,
  sheetHeightMm: SHEET_PRESETS.A4.h,
  landscape: false,
  rows: 2,
  columns: 2,
  gapMm: 3,
  marginMm: 10,
  scaleToFit: true,
}

export default function NUpTool() {
  const [args, setArgs] = useState<NUpArgs>(defaultArgs)
  const [preset, setPreset] = useState('A4')
  const [inputPath, setInputPath] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<NUpResult | null>(null)
  const [error, setError] = useState<string | null>(null)

  function set<K extends keyof NUpArgs>(key: K, value: NUpArgs[K]) {
    setArgs((a) => ({ ...a, [key]: value }))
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
    if (typeof picked === 'string') {
      setInputPath(picked)
      setResult(null)
      setError(null)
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
        args,
      })
      setResult(r)
    } catch (e) {
      setError(String(e))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="max-w-xl space-y-5">
      <div>
        <h3 className="text-sm font-medium text-slate-700 dark:text-slate-300">Source PDF</h3>
        <div className="mt-1 flex items-center gap-2">
          <button
            onClick={pickInput}
            className="rounded bg-slate-200 px-3 py-1.5 text-sm hover:bg-slate-300 dark:bg-slate-700 dark:hover:bg-slate-600"
          >
            Choose file…
          </button>
          <span className="truncate text-sm text-slate-500">
            {inputPath ?? 'No file chosen'}
          </span>
        </div>
      </div>

      <div className="grid grid-cols-2 gap-4">
        <label className="block text-sm">
          Sheet size
          <select
            className="mt-1 w-full rounded border border-slate-300 bg-transparent px-2 py-1 dark:border-slate-600"
            value={preset}
            onChange={(e) => applyPreset(e.target.value)}
          >
            {Object.keys(SHEET_PRESETS).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </label>

        <label className="flex items-end gap-2 text-sm">
          <input
            type="checkbox"
            checked={args.landscape}
            onChange={(e) => set('landscape', e.target.checked)}
          />
          Landscape
        </label>

        <label className="block text-sm">
          Rows
          <input
            type="number"
            min={1}
            className="mt-1 w-full rounded border border-slate-300 bg-transparent px-2 py-1 dark:border-slate-600"
            value={args.rows}
            onChange={(e) => set('rows', Math.max(1, Number(e.target.value)))}
          />
        </label>

        <label className="block text-sm">
          Columns
          <input
            type="number"
            min={1}
            className="mt-1 w-full rounded border border-slate-300 bg-transparent px-2 py-1 dark:border-slate-600"
            value={args.columns}
            onChange={(e) => set('columns', Math.max(1, Number(e.target.value)))}
          />
        </label>

        <label className="block text-sm">
          Gap (mm)
          <input
            type="number"
            min={0}
            step={0.5}
            className="mt-1 w-full rounded border border-slate-300 bg-transparent px-2 py-1 dark:border-slate-600"
            value={args.gapMm}
            onChange={(e) => set('gapMm', Math.max(0, Number(e.target.value)))}
          />
        </label>

        <label className="block text-sm">
          Margin (mm)
          <input
            type="number"
            min={0}
            step={0.5}
            className="mt-1 w-full rounded border border-slate-300 bg-transparent px-2 py-1 dark:border-slate-600"
            value={args.marginMm}
            onChange={(e) => set('marginMm', Math.max(0, Number(e.target.value)))}
          />
        </label>

        <label className="col-span-2 flex items-center gap-2 text-sm">
          <input
            type="checkbox"
            checked={args.scaleToFit}
            onChange={(e) => set('scaleToFit', e.target.checked)}
          />
          Scale each page to fill its cell (off = keep original size)
        </label>
      </div>

      <button
        onClick={run}
        disabled={!inputPath || busy}
        className="rounded bg-blue-600 px-4 py-2 text-sm font-medium text-white disabled:opacity-50"
      >
        {busy ? 'Imposing…' : 'Impose'}
      </button>

      {result && (
        <p className="rounded bg-green-50 p-3 text-sm text-green-800 dark:bg-green-900/30 dark:text-green-200">
          {result.sourcePages} source page(s) → {result.sheetsWritten} sheet(s), cell{' '}
          {result.cellWidthMm.toFixed(1)} × {result.cellHeightMm.toFixed(1)} mm.
        </p>
      )}
      {error && (
        <p className="rounded bg-red-50 p-3 text-sm text-red-800 dark:bg-red-900/30 dark:text-red-200">
          {error}
        </p>
      )}
    </div>
  )
}
