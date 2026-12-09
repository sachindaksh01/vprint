import { useEffect, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'

/** A saved job setup: everything on the canvas except the open file. */
export interface Preset {
  id: string
  name: string
  data: unknown
}

const KEY = 'unikit.presets'

export function loadPresets(): Preset[] {
  try {
    return JSON.parse(localStorage.getItem(KEY) ?? '[]') as Preset[]
  } catch {
    return []
  }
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
                <div style={{ flex: 1, fontWeight: 500 }}>{p.name}</div>
                <button className="btn" style={{ height: 30 }} onClick={() => { props.apply(p.data); setStatus(`“${p.name}” applied — the canvas is set up.`) }}>Apply</button>
                <button className="ib sq" title="Delete" onClick={() => { update(list.filter((x) => x.id !== p.id)); setStatus(`Deleted “${p.name}”.`) }}>✕</button>
              </div>
            ))
          )}
        </div>
        <div style={{ padding: '10px 26px 18px' }}>
          <div className="row" style={{ gap: 10 }}>
            <button className="btn" onClick={exportAll}>Export all…</button>
            <button className="btn" onClick={importAll}>Import…</button>
            <div className="spacer" />
            <div className="hint" style={{ margin: 0 }}>{list.length} saved</div>
          </div>
          <div style={{ fontSize: 12, color: '#3f7a45', marginTop: 8, minHeight: 16 }}>{status}</div>
        </div>
      </div>
    </>
  )
}
