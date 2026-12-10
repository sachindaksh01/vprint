import { useEffect, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { newMark } from './marks'
import factory from './factory-presets.json'

/** A saved job setup: everything on the canvas except the open file. */
export interface Preset {
  id: string
  name: string
  data: unknown
  factory?: boolean
  /** a preset for another module (e.g. Border Fit) — kept, not applied here */
  kind?: string
}

const KEY = 'unikit.presets'
const SEEN = 'unikit.presets.factorySeen'
const SHEET_MM: [number, number][] = [[210, 297], [297, 420], [304.8, 457.2], [330.2, 482.6], [381, 508], [457.2, 584.2], [457.2, 635], [482.6, 660.4], [508, 762]]

/** Printji's preset record -> a UniKit one (only what N-up / Cut stack use). */
function fromPrintji(p: Record<string, any>): Preset {
  const [w, h] = SHEET_MM[p.SheetIndex] ?? SHEET_MM[3]
  const marks = [newMark('crop'), newMark('target'), newMark('bar')]
  marks[0].where = 0
  marks[0].on = !!p.CropOuter || !!p.CropInner
  if (p.CropInner) marks[0].where = p.CropOuter ? 2 : 1
  marks[1].on = !!p.RegMarks
  marks[2].on = !!p.ColorBar
  return {
    id: p.Id,
    name: p.Name,
    factory: true,
    kind: p.Kind || undefined,
    data: {
      cutStack: p.Mode === 1,
      sheetIdx: p.SheetIndex,
      sheetWidthMm: w,
      sheetHeightMm: h,
      landscape: !!p.Landscape,
      rows: p.Rows,
      columns: p.Columns,
      gapMm: p.Gap,
      marginMm: p.Margin,
      copies: p.Copies,
      duplex: !!p.Duplex,
      tumbleBack: !!p.TumbleBack,
      rotatePages: !!p.RotatePages,
      steps: [],
      marks,
    },
  }
}
const FACTORY: Preset[] = (factory as Record<string, any>[]).map(fromPrintji)

export function loadPresets(): Preset[] {
  let list: Preset[] = []
  try {
    list = JSON.parse(localStorage.getItem(KEY) ?? '[]') as Preset[]
  } catch { /* start empty */ }
  // first run: bring in the presets shipped with Printji, once each
  let seen: string[] = []
  try { seen = JSON.parse(localStorage.getItem(SEEN) ?? '[]') } catch { /* none */ }
  const fresh = FACTORY.filter((f) => !seen.includes(f.id) && !list.some((p) => p.id === f.id))
  if (fresh.length) {
    list = [...list, ...fresh]
    localStorage.setItem(KEY, JSON.stringify(list))
    localStorage.setItem(SEEN, JSON.stringify([...seen, ...fresh.map((f) => f.id)]))
  }
  return list
}

const store = (l: Preset[]) => localStorage.setItem(KEY, JSON.stringify(l))

export function PresetsDialog(props: {
  current: () => unknown
  apply: (data: unknown) => void
  onClose: () => void
}) {
  const [list, setList] = useState<Preset[]>(loadPresets())
  const [name, setName] = useState('')
  const [status, setStatus] = useState('')
  useEffect(() => {
    const k = (e: KeyboardEvent) => e.key === 'Escape' && props.onClose()
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])
  const update = (l: Preset[]) => { setList(l); store(l) }

  const [editing, setEditing] = useState<string | null>(null)
  const [draft, setDraft] = useState('')
  const restore = () => {
    const have = new Set(list.map((p) => p.id))
    const back = FACTORY.filter((f) => !have.has(f.id))
    // factory ones you changed go back to their original form too
    const reset = list.map((p) => FACTORY.find((f) => f.id === p.id) ?? p)
    update([...reset, ...back])
    setStatus(back.length ? `Restored ${back.length} preset(s); the others are back to their original form.` : 'Factory presets are back to their original form.')
  }
  const refresh = (p: Preset) => {
    update(list.map((x) => (x.id === p.id ? { ...x, data: props.current() } : x)))
    setStatus(`“${p.name}” now holds the current settings.`)
  }
  const rename = (p: Preset) => {
    const n = draft.trim()
    setEditing(null)
    if (!n) return
    update(list.map((x) => (x.id === p.id ? { ...x, name: n } : x)))
  }
  const saveCurrent = () => {
    const n = name.trim()
    if (!n) return setStatus('Type a name first — e.g.  Shaadi card 8-up 12×18.')
    const rest = list.filter((p) => p.name.toLowerCase() !== n.toLowerCase())
    update([...rest, { id: Math.random().toString(36).slice(2, 14), name: n, data: props.current() }])
    setName('')
    setStatus(`Saved “${n}”.`)
  }
  const exportAll = async () => {
    if (list.length === 0) return setStatus('Nothing to export yet.')
    const out = await save({ defaultPath: 'unikit-presets.json', filters: [{ name: 'Presets', extensions: ['json'] }] })
    if (!out) return
    await invoke('write_text_file', { path: out, text: JSON.stringify(list, null, 2) })
    setStatus(`Exported ${list.length} preset(s).`)
  }
  const importAll = async () => {
    const f = await open({ multiple: false, filters: [{ name: 'Presets', extensions: ['json'] }] })
    if (typeof f !== 'string') return
    try {
      const incoming = JSON.parse(await invoke<string>('read_text_file', { path: f })) as Preset[]
      const ok = incoming.filter((p) => p && typeof p.name === 'string' && p.data)
      const names = new Set(ok.map((p) => p.name.toLowerCase()))
      update([...list.filter((p) => !names.has(p.name.toLowerCase())), ...ok.map((p) => ({ ...p, id: p.id || Math.random().toString(36).slice(2, 14) }))])
      setStatus(`Imported ${ok.length} preset(s).`)
    } catch (e) {
      setStatus(`Import failed: ${String(e)}`)
    }
  }

  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="pdlg">
        <div style={{ padding: '22px 26px 0' }}>
          <div className="row" style={{ gap: 10 }}>
            <div style={{ fontSize: 21, fontWeight: 600 }}>Presets</div>
            <button className="help">?</button>
            <div className="spacer" />
            <button className="ib sq" onClick={props.onClose} title="Close">✕</button>
          </div>
          <div className="mh2" style={{ fontSize: 12.5, color: '#8a8a8e', marginTop: 3 }}>One-click job setups — every sheet module can use them.</div>
        </div>
        <div className="pbox">
          <input className="field" style={{ flex: 1 }} placeholder="Name this job setup — e.g.  Shaadi card 8-up 12×18" value={name} onChange={(e) => setName(e.target.value)} onKeyDown={(e) => e.key === 'Enter' && saveCurrent()} />
          <button className="btn primary" style={{ height: 34 }} onClick={saveCurrent}>Save current settings</button>
        </div>
        <div className="plist">
          {list.length === 0 ? (
            <div className="hint" style={{ textAlign: 'center', padding: 30, fontSize: 13 }}>No presets yet.<br />Set up a job on the canvas, then save it here with a name.</div>
          ) : (
            list.map((p) => (
              <div key={p.id} className="prow">
                {editing === p.id ? (
                  <input className="field" autoFocus style={{ flex: 1 }} value={draft} onChange={(e) => setDraft(e.target.value)} onBlur={() => rename(p)} onKeyDown={(e) => e.key === 'Enter' && rename(p)} />
                ) : (
                  <div style={{ flex: 1, fontWeight: 500, minWidth: 0 }}>
                    {p.name}
                    {p.factory && <span className="hint" style={{ margin: '0 0 0 8px', fontSize: 11 }}>factory</span>}
                  </div>
                )}
                <button className="ib sq" title="Rename" onClick={() => { setEditing(p.id); setDraft(p.name) }}>✎</button>
                {!p.kind && <button className="btn" style={{ height: 30 }} title="Replace this preset's settings with what is on the canvas now" onClick={() => refresh(p)}>Update</button>}
                <button
                  className="btn"
                  style={{ height: 30 }}
                  onClick={() => {
                    if (p.kind) return setStatus(`“${p.name}” belongs to ${p.kind === 'border' ? 'Border Fit' : p.kind}, which Vprint doesn't have yet.`)
                    props.apply(p.data)
                    setStatus(`“${p.name}” applied — the canvas is set up.`)
                  }}
                >
                  Apply
                </button>
                <button className="ib sq" title="Delete" onClick={() => { update(list.filter((x) => x.id !== p.id)); setStatus(`Deleted “${p.name}”.`) }}>✕</button>
              </div>
            ))
          )}
        </div>
        <div style={{ padding: '10px 26px 18px' }}>
          <div className="row" style={{ gap: 10 }}>
            <button className="btn" onClick={exportAll}>Export all…</button>
            <button className="btn" onClick={importAll}>Import…</button>
            <button className="btn" title="Bring back any shipped preset you deleted — and reset edited ones" onClick={restore}>Restore factory presets</button>
            <div className="spacer" />
            <div className="hint" style={{ margin: 0 }}>{list.length} saved</div>
          </div>
          <div style={{ fontSize: 12, color: '#3f7a45', marginTop: 8, minHeight: 16 }}>{status}</div>
        </div>
      </div>
    </>
  )
}
