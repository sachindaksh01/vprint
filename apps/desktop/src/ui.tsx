import { useEffect, useState, type ReactNode } from 'react'

export const fmt = (v: number) => (Math.round(v * 100) / 100).toString()
export const clamp = (v: number, a: number, b: number) => Math.min(b, Math.max(a, v))

/* ───────── small controls ───────── */

export function Num(props: {
  value: number
  onChange: (v: number) => void
  min?: number
  max?: number
  step?: number
  int?: boolean
}) {
  const { value, onChange, min = 0, max = 100000, step = 1, int } = props
  const show = (v: number) => (int ? String(Math.round(v)) : fmt(v))
  const [text, setText] = useState(show(value))
  const [focus, setFocus] = useState(false)
  useEffect(() => {
    if (!focus) setText(show(value))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value, focus])
  const commit = (v: number) => {
    if (Number.isNaN(v)) return setText(show(value))
    const c = clamp(int ? Math.round(v) : v, min, max)
    onChange(c)
    setText(show(c))
  }
  return (
    <div className="num">
      <input
        value={text}
        onFocus={() => setFocus(true)}
        onBlur={() => {
          setFocus(false)
          commit(parseFloat(text))
        }}
        onKeyDown={(e) => {
          if (e.key === 'Enter') commit(parseFloat(text))
          if (e.key === 'ArrowUp') commit(value + step)
          if (e.key === 'ArrowDown') commit(value - step)
        }}
        onChange={(e) => setText(e.target.value)}
      />
      <button className="st" tabIndex={-1} onClick={() => commit(value - step)}>−</button>
      <span className="dv" />
      <button className="st" tabIndex={-1} onClick={() => commit(value + step)}>+</button>
    </div>
  )
}

export function Check(props: { on: boolean; onChange: (v: boolean) => void; children: ReactNode; title?: string }) {
  return (
    <div className={`chk${props.on ? ' on' : ''}`} title={props.title} onClick={() => props.onChange(!props.on)}>
      <i />
      <span>{props.children}</span>
    </div>
  )
}

export function Seg<T extends string | number>(props: { value: T; options: [T, string][]; onChange: (v: T) => void }) {
  return (
    <div className="seg">
      {props.options.map(([v, l]) => (
        <button key={String(v)} className={v === props.value ? 'on' : ''} onClick={() => props.onChange(v)}>{l}</button>
      ))}
    </div>
  )
}

export function Card(props: { title: string; help?: string; children: ReactNode }) {
  return (
    <div className="card">
      <div className="sh">
        <span>{props.title}</span>
        {props.help && <button className="help" title={props.help}>?</button>}
      </div>
      {props.children}
    </div>
  )
}

export function Expander(props: { title: string; children: ReactNode; defaultOpen?: boolean }) {
  const [openState, setOpen] = useState(!!props.defaultOpen)
  return (
    <div className={`exp${openState ? ' open' : ''}`}>
      <div className="eh" onClick={() => setOpen(!openState)}>
        <svg viewBox="0 0 10 10"><path d="M3 1 L7 5 L3 9" fill="none" stroke="#5e5e64" strokeWidth="1.6" /></svg>
        {props.title}
      </div>
      {openState && <div>{props.children}</div>}
    </div>
  )
}

export function MarkRow(props: { color: string; title: string; sub: string; on: boolean; onChange: (v: boolean) => void }) {
  return (
    <div className="mrow">
      <span className="mico" style={{ background: props.color }} />
      <div style={{ flex: 1, minWidth: 0 }}>
        <div className="mt">{props.title}</div>
        <div className="ms">{props.sub}</div>
      </div>
      <button className={`switch${props.on ? ' on' : ''}`} onClick={() => props.onChange(!props.on)}><i /></button>
    </div>
  )
}


export function Switch(props: { on: boolean; onChange: (v: boolean) => void; label?: string }) {
  return (
    <button className={`switch${props.on ? ' on' : ''}`} aria-label={props.label} onClick={(e) => { e.stopPropagation(); props.onChange(!props.on) }}><i /></button>
  )
}
