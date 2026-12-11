// 2D dieline view: true-to-scale SVG with wheel zoom (about the cursor), drag to pan, Fit and 1:1.

import { useCallback, useEffect, useRef, useState } from 'react'
import { KIND_STYLE, show, type Dieline, type Kind, type Unit } from './types'

const PX_PER_MM = 96 / 25.4

interface View { s: number; x: number; y: number }

export function DielineCanvas(props: {
  d: Dieline
  layers: Record<Kind, boolean>
  dims: boolean
  unit: Unit
  fitKey: string
  /** draw the sheet itself (gang sheet) with its margin */
  sheet?: { margin: number }
  dim?: boolean
}) {
  const { d, layers, dims, unit, fitKey, sheet } = props
  const box = useRef<HTMLDivElement>(null)
  const [size, setSize] = useState({ w: 800, h: 600 })
  const [view, setView] = useState<View>({ s: 1, x: 0, y: 0 })
  const [hover, setHover] = useState(-1)
  const drag = useRef<{ x: number; y: number; vx: number; vy: number } | null>(null)

  useEffect(() => {
    const el = box.current
    if (!el) return
    const ro = new ResizeObserver(() => setSize({ w: el.clientWidth, h: el.clientHeight }))
    ro.observe(el)
    setSize({ w: el.clientWidth, h: el.clientHeight })
    return () => ro.disconnect()
  }, [])

  const pad = sheet ? 0 : 16 // room for dimension labels outside the flat
  const fit = useCallback(() => {
    const w = d.width + 2 * pad, h = d.height + 2 * pad
    const s = Math.max(0.05, Math.min((size.w - 40) / w, (size.h - 40) / h))
    setView({ s, x: (size.w - d.width * s) / 2, y: (size.h - d.height * s) / 2 })
  }, [d.width, d.height, size.w, size.h, pad])

  // refit when the template (or the canvas size) changes, not on every edit
  useEffect(() => {
    fit()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [fitKey, size.w, size.h])

  const zoomAt = useCallback((k: number, cx: number, cy: number) => {
    setView((v) => {
      const s = Math.min(200, Math.max(0.05, v.s * k))
      const r = s / v.s
      return { s, x: cx - (cx - v.x) * r, y: cy - (cy - v.y) * r }
    })
  }, [])

  useEffect(() => {
    const el = box.current
    if (!el) return
    const onWheel = (e: WheelEvent) => {
      e.preventDefault()
      const r = el.getBoundingClientRect()
      zoomAt(e.deltaY < 0 ? 1.15 : 1 / 1.15, e.clientX - r.left, e.clientY - r.top)
    }
    el.addEventListener('wheel', onWheel, { passive: false })
    return () => el.removeEventListener('wheel', onWheel)
  }, [zoomAt])

  const { s } = view
  const sw = 1.3 / s
  const order: Kind[] = ['bleed', 'glue', 'guide', 'crease', 'perf', 'cut']
  const path = (pts: [number, number][], closed: boolean) => pts.map((p, i) => `${i ? 'L' : 'M'}${p[0].toFixed(3)} ${p[1].toFixed(3)}`).join(' ') + (closed ? ' Z' : '')

  return (
    <div
      ref={box}
      style={{ position: 'absolute', inset: 0, overflow: 'hidden', cursor: drag.current ? 'grabbing' : 'grab', opacity: props.dim ? 0.45 : 1 }}
      onPointerDown={(e) => {
        ;(e.target as Element).setPointerCapture?.(e.pointerId)
        drag.current = { x: e.clientX, y: e.clientY, vx: view.x, vy: view.y }
      }}
      onPointerMove={(e) => {
        const g = drag.current
        if (g) setView((v) => ({ ...v, x: g.vx + e.clientX - g.x, y: g.vy + e.clientY - g.y }))
      }}
      onPointerUp={() => (drag.current = null)}
      onDoubleClick={fit}
    >
      <svg width={size.w} height={size.h} style={{ display: 'block' }} data-testid="dieline-svg">
        <g transform={`translate(${view.x} ${view.y}) scale(${s})`}>
          {sheet && (
            <>
              <rect x={0} y={0} width={d.width} height={d.height} fill="#fff" stroke="#b9b2a6" strokeWidth={sw} />
              <rect x={sheet.margin} y={sheet.margin} width={d.width - 2 * sheet.margin} height={d.height - 2 * sheet.margin} fill="none" stroke="#d8d2c8" strokeWidth={sw} strokeDasharray={`${4 / s} ${4 / s}`} />
            </>
          )}
          {!sheet &&
            d.panels.map((p, i) => (
              <path key={`p${i}`} d={path(p.poly, true)} fill={hover === i ? 'rgba(31,63,191,0.07)' : 'rgba(255,255,255,0.85)'} stroke="none" onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(-1)}>
                <title>{p.name}</title>
              </path>
            ))}
          {order.map((k) =>
            layers[k]
              ? d.lines
                  .filter((l) => l.kind === k)
                  .map((l, i) => {
                    const st = KIND_STYLE[k]
                    return (
                      <path
                        key={`${k}${i}`}
                        d={path(l.pts, l.closed)}
                        fill={k === 'glue' ? 'rgba(154,154,162,0.28)' : 'none'}
                        stroke={st.colour}
                        strokeWidth={k === 'cut' ? sw * 1.25 : sw}
                        strokeDasharray={st.dash ? st.dash.map((v) => v / s).join(' ') : undefined}
                        strokeLinejoin="round"
                        pointerEvents="none"
                      />
                    )
                  })
              : null,
          )}
          {dims &&
            d.dims.map((m, i) => {
              const len = Math.hypot(m.b[0] - m.a[0], m.b[1] - m.a[1])
              const vertical = Math.abs(m.b[0] - m.a[0]) < Math.abs(m.b[1] - m.a[1])
              const cx = (m.a[0] + m.b[0]) / 2, cy = (m.a[1] + m.b[1]) / 2
              const fs = 11 / s
              const t = 3 / s
              const nx = vertical ? t : 0, ny = vertical ? 0 : t
              return (
                <g key={`d${i}`} stroke="#5b5b66" strokeWidth={sw * 0.8} fill="#3b3b44" pointerEvents="none">
                  <line x1={m.a[0]} y1={m.a[1]} x2={m.b[0]} y2={m.b[1]} />
                  <line x1={m.a[0] - nx} y1={m.a[1] - ny} x2={m.a[0] + nx} y2={m.a[1] + ny} />
                  <line x1={m.b[0] - nx} y1={m.b[1] - ny} x2={m.b[0] + nx} y2={m.b[1] + ny} />
                  <text
                    x={cx}
                    y={cy}
                    fontSize={fs}
                    stroke="#fff"
                    strokeWidth={3 / s}
                    paintOrder="stroke"
                    textAnchor="middle"
                    dominantBaseline="central"
                    transform={vertical ? `rotate(-90 ${cx} ${cy})` : undefined}
                  >
                    {m.label} {show(len, unit)}
                  </text>
                </g>
              )
            })}
        </g>
      </svg>
      <div className="dc-zoom" onPointerDown={(e) => e.stopPropagation()}>
        <button title="Zoom out" onClick={() => zoomAt(1 / 1.25, size.w / 2, size.h / 2)}>−</button>
        <span>{Math.round((s / PX_PER_MM) * 100)}%</span>
        <button title="Zoom in" onClick={() => zoomAt(1.25, size.w / 2, size.h / 2)}>+</button>
        <button title="Fit to window (double-click the canvas)" onClick={fit}>Fit</button>
        <button title="True size on screen (1 mm = 1 mm at 96 dpi)" onClick={() => zoomAt(PX_PER_MM / s, size.w / 2, size.h / 2)}>1:1</button>
      </div>
      {hover >= 0 && d.panels[hover] && <div className="dc-tip">{d.panels[hover].name}</div>}
    </div>
  )
}
