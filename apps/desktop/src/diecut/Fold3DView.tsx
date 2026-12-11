// 3D preview: the flat folded up from its own panel tree. Drag to turn, wheel to zoom,
// slider between closed and open, PNG mockup.

import { useEffect, useMemo, useRef, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { save } from '@tauri-apps/plugin-dialog'
import { foldFaces, paint, type Camera } from './fold3d'
import type { Dieline } from './types'

const PAPERS: [string, string, string][] = [
  ['#f7f4ee', '#e9e1d2', 'White card'],
  ['#c9a273', '#b88f5f', 'Kraft'],
  ['#2b2b30', '#3d3d44', 'Black'],
  ['#f2c4cf', '#ecd8dc', 'Pink'],
  ['#a9c8e8', '#d6e2ee', 'Blue'],
  ['#bcd9b0', '#dbe8d4', 'Green'],
]

export function Fold3DView(props: { d: Dieline; name: string; flash: (t: string) => void }) {
  const { d, name, flash } = props
  const cv = useRef<HTMLCanvasElement>(null)
  const box = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(0) // 0 closed … 100 open (flat)
  const [cam, setCam] = useState<Camera>({ yaw: -35, pitch: -28, zoom: 1 })
  const [paper, setPaper] = useState(0)
  const [size, setSize] = useState({ w: 800, h: 600 })
  const drag = useRef<{ x: number; y: number; c: Camera } | null>(null)

  useEffect(() => {
    const el = box.current
    if (!el) return
    const ro = new ResizeObserver(() => setSize({ w: el.clientWidth, h: el.clientHeight }))
    ro.observe(el)
    setSize({ w: el.clientWidth, h: el.clientHeight })
    return () => ro.disconnect()
  }, [])

  const faces = useMemo(() => foldFaces(d, 1 - open / 100), [d, open])

  useEffect(() => {
    const c = cv.current
    if (!c) return
    const dpr = window.devicePixelRatio || 1
    c.width = Math.max(1, Math.round(size.w * dpr))
    c.height = Math.max(1, Math.round(size.h * dpr))
    const [p, i] = PAPERS[paper]
    paint(c, faces, cam, { paper: p, inside: i, edge: paper === 2 ? '#6b6b74' : 'rgba(60,50,40,0.55)' })
  }, [faces, cam, size, paper])

  useEffect(() => {
    const el = box.current
    if (!el) return
    const onWheel = (e: WheelEvent) => {
      e.preventDefault()
      setCam((c) => ({ ...c, zoom: Math.min(4, Math.max(0.3, c.zoom * (e.deltaY < 0 ? 1.1 : 1 / 1.1))) }))
    }
    el.addEventListener('wheel', onWheel, { passive: false })
    return () => el.removeEventListener('wheel', onWheel)
  }, [])

  const savePng = async () => {
    const c = cv.current
    if (!c) return
    const out = await save({ defaultPath: `${name.replace(/[^\w-]+/g, '_')}_mockup.png`, filters: [{ name: 'PNG picture', extensions: ['png'] }] })
    if (!out) return
    const blob: Blob | null = await new Promise((r) => c.toBlob(r, 'image/png'))
    if (!blob) return flash('Could not draw the picture.')
    const data = Array.from(new Uint8Array(await blob.arrayBuffer()))
    try {
      await invoke('diecut_save_png', { path: out, data })
      flash(`Saved ${out.split(/[\\/]/).pop()}`)
    } catch (e) {
      flash(String(e))
    }
  }

  return (
    <div
      ref={box}
      style={{ position: 'absolute', inset: 0, overflow: 'hidden', cursor: 'grab', background: 'radial-gradient(circle at 50% 40%, #fbfaf7, #e9e5dd)' }}
      onPointerDown={(e) => {
        ;(e.target as Element).setPointerCapture?.(e.pointerId)
        drag.current = { x: e.clientX, y: e.clientY, c: cam }
      }}
      onPointerMove={(e) => {
        const g = drag.current
        if (g) setCam({ ...g.c, yaw: g.c.yaw + (e.clientX - g.x) * 0.4, pitch: Math.max(-89, Math.min(89, g.c.pitch - (e.clientY - g.y) * 0.4)) })
      }}
      onPointerUp={() => (drag.current = null)}
    >
      <canvas ref={cv} style={{ width: size.w, height: size.h, display: 'block' }} data-testid="fold3d" />
      <div className="dc-3dbar" onPointerDown={(e) => e.stopPropagation()}>
        <span className="hint">Closed</span>
        <input type="range" min={0} max={100} value={open} onChange={(e) => setOpen(Number(e.target.value))} disabled={!d.fold3d} aria-label="Closed to open" />
        <span className="hint">Open</span>
        <span className="dc-sw">
          {PAPERS.map(([c, , label], i) => (
            <button key={c} title={label} className={i === paper ? 'on' : ''} style={{ background: c }} onClick={() => setPaper(i)} />
          ))}
        </span>
        <button className="btn" onClick={() => setCam({ yaw: -35, pitch: -28, zoom: 1 })}>Reset view</button>
        <button className="btn" onClick={savePng}>Download PNG</button>
      </div>
      {!d.fold3d && (
        <div className="dc-note">
          {d.panels.length <= 1 ? 'A flat piece — nothing to fold.' : 'This shape folds on curves; the 3D view shows it flat. The 2D dieline is exact.'}
        </div>
      )}
    </div>
  )
}
