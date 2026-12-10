import { Check, Num, Seg } from './ui'

export interface PlateDesign {
  front: string
  back: string
  name: string
  trimWMm: number
  trimHMm: number
  bleedMm: number
  fileHasBleed: boolean
  mirrorEdges: boolean
  qty: number
  /** 0 turn if it fits more, 1 upright, 2 turned 90° */
  turn: number
}

export interface PlateState {
  pressIdx: number
  paperIdx: number
  customW: number
  customH: number
  gripLong: boolean
  gripperMm: number
  gapMm: number
  marginMm: number
  /** 0 single, 1 sheetwise, 2 work & turn, 3 work & tumble */
  scheme: number
  backRot: boolean
  allowRotate: boolean
  showBack: boolean
  auto: boolean
  designs: PlateDesign[]
  marks: { registration: boolean; colourBar: boolean; centre: boolean; cutTicks: boolean; slug: boolean; sideLay: boolean }
  jobName: string
}

export interface PlateCatalog {
  presses: [string, number, number, number][]
  papers: [string, number, number][]
}

export const PLATE_DEFAULT: PlateState = {
  pressIdx: 3,
  paperIdx: 0,
  customW: 500,
  customH: 700,
  gripLong: true,
  gripperMm: 10,
  gapMm: 3,
  marginMm: 3,
  scheme: 1,
  backRot: false,
  allowRotate: true,
  showBack: false,
  auto: false,
  designs: [],
  marks: { registration: true, colourBar: true, centre: true, cutTicks: true, slug: true, sideLay: true },
  jobName: '',
}

export function newPlateDesign(front: string, name: string, wMm: number, hMm: number): PlateDesign {
  return { front, back: '', name, trimWMm: Math.round(wMm * 100) / 100, trimHMm: Math.round(hMm * 100) / 100, bleedMm: 0, fileHasBleed: false, mirrorEdges: false, qty: 1, turn: 0 }
}

/** The sheet the press takes this time (`PlateSheet`): long edge or short edge to the gripper. */
export function plateSheet(st: PlateState, cat: PlateCatalog | null): [number, number] {
  const press = cat?.presses[st.pressIdx]
  let w: number
  let h: number
  const custom = st.paperIdx === 10
  if (custom || (st.paperIdx === 0 && (!press || press[1] <= 0))) {
    w = st.customW
    h = st.customH
  } else if (st.paperIdx === 0 && press) {
    w = press[1]
    h = press[2]
  } else {
    const p = cat?.papers[st.paperIdx - 1]
    w = p?.[1] ?? 500
    h = p?.[2] ?? 700
  }
  const long = Math.max(w, h)
  const short = Math.min(w, h)
  return st.gripLong ? [long, short] : [short, long]
}

export function plateJob(st: PlateState, cat: PlateCatalog | null) {
  const [w, h] = plateSheet(st, cat)
  const press = cat?.presses[st.pressIdx]
  return {
    designs: st.designs.map((d) => ({
      front: d.front, back: d.back || null, trimWMm: d.trimWMm, trimHMm: d.trimHMm, bleedMm: d.bleedMm,
      fileHasBleed: d.fileHasBleed, mirrorEdges: d.mirrorEdges, qty: d.qty, turn: d.turn,
    })),
    sheetWMm: w,
    sheetHMm: h,
    gripperMm: st.gripperMm,
    marginMm: st.marginMm,
    gapMm: st.gapMm,
    scheme: st.scheme,
    autoFill: st.auto,
    allowRotate: st.allowRotate,
    backRotated: st.backRot,
    marks: st.marks,
    jobName: st.jobName,
    pressName: press && press[1] > 0 ? press[0] : '',
    showBack: st.showBack && st.scheme === 1,
  }
}

const SCHEME_HINT = [
  'One side only — every piece once, no backs.',
  'Two plates: a front plate and a back plate. The sheet turns side to side for the second pass, the gripper edge stays.',
  'One plate, both sides on it. The sheet turns side to side (the side lot-pit): gripper stays, side lay changes. Fronts on one half, backs mirrored on the other.',
  'One plate, both sides on it. The sheet turns end over end (the gripper lot-pit): the gripper edge changes. Fronts by the gripper, backs mirrored above.',
]

export function PlatePanel(props: {
  st: PlateState
  set: (f: (s: PlateState) => PlateState) => void
  cat: PlateCatalog | null
  readout: string
  onAdd: () => void
  onBack: (i: number) => void
}) {
  const { st, set, cat, readout } = props
  const press = cat?.presses[st.pressIdx]
  const showCustom = st.paperIdx === 10 || (st.paperIdx === 0 && !!press && press[1] <= 0)
  const patch = (i: number, p: Partial<PlateDesign>) => set((s) => ({ ...s, designs: s.designs.map((d, k) => (k === i ? { ...d, ...p } : d)) }))
  const mk = <K extends keyof PlateState['marks']>(k: K, v: boolean) => set((s) => ({ ...s, marks: { ...s.marks, [k]: v } }))
  const [sw, sh] = plateSheet(st, cat)

  return (
    <>
      <div className="note" style={{ background: '#eef3fb', color: '#41597e' }}>
        <b style={{ color: '#2b4c7e' }}>Plate — offset imposition for CTP</b>
        <div>Several jobs on the press sheet, front and back the way the sheet turns. Gripper at the bottom, side lay on the left — the press's view.</div>
      </div>

      <div className="lbl">Press &amp; sheet</div>
      <select className="field" value={st.pressIdx} onChange={(e) => {
        const i = Number(e.target.value)
        set((s) => ({ ...s, pressIdx: i, gripperMm: cat?.presses[i]?.[3] ?? s.gripperMm }))
      }}>
        {(cat?.presses ?? []).map((p, i) => <option key={p[0]} value={i}>{p[0]}{p[1] > 0 ? `  —  ${p[1]} × ${p[2]} mm` : ''}</option>)}
      </select>
      <select className="field" style={{ marginTop: 6 }} value={st.paperIdx} onChange={(e) => set((s) => ({ ...s, paperIdx: Number(e.target.value) }))}>
        <option value={0}>The press's biggest sheet</option>
        {(cat?.papers ?? []).map((p, i) => <option key={p[0]} value={i + 1}>{p[0]}</option>)}
        <option value={10}>Custom size…</option>
      </select>
      {showCustom && (
        <div className="grid2" style={{ marginTop: 6 }}>
          <div><div className="lbl">Sheet W (mm)</div><Num value={st.customW} min={50} max={2000} onChange={(v) => set((s) => ({ ...s, customW: v }))} /></div>
          <div><div className="lbl">Sheet H (mm)</div><Num value={st.customH} min={50} max={2000} onChange={(v) => set((s) => ({ ...s, customH: v }))} /></div>
        </div>
      )}

      <div className="lbl">Gripper on</div>
      <Seg value={st.gripLong ? 1 : 0} options={[[1, 'Long edge'], [0, 'Short edge']]} onChange={(v) => set((s) => ({ ...s, gripLong: v === 1 }))} />
      <div className="grid2" style={{ marginTop: 6 }}>
        <div><div className="lbl">Gripper (mm)</div><Num value={st.gripperMm} min={0} max={40} onChange={(v) => set((s) => ({ ...s, gripperMm: v }))} /></div>
        <div><div className="lbl">Gap (mm)</div><Num value={st.gapMm} min={0} max={50} onChange={(v) => set((s) => ({ ...s, gapMm: v }))} /></div>
        <div><div className="lbl">Margin (mm)</div><Num value={st.marginMm} min={0} max={50} onChange={(v) => set((s) => ({ ...s, marginMm: v }))} /></div>
        <div><div className="lbl">Sheet</div><div className="hint" style={{ marginTop: 6 }}>{Math.round(sw)} × {Math.round(sh)} mm</div></div>
      </div>

      <div className="lbl">Both sides</div>
      <Seg value={st.scheme} options={[[0, 'Single side'], [1, 'Sheetwise']]} onChange={(v) => set((s) => ({ ...s, scheme: v, backRot: false, showBack: false }))} />
      <div style={{ height: 4 }} />
      <Seg value={st.scheme} options={[[2, 'Work & turn'], [3, 'Work & tumble']]} onChange={(v) => set((s) => ({ ...s, scheme: v, backRot: v === 3, showBack: false }))} />
      <div className="hint">{SCHEME_HINT[st.scheme]}</div>
      {st.scheme !== 0 && <Check on={st.backRot} onChange={(v) => set((s) => ({ ...s, backRot: v }))} title="So the finished piece reads the right way up when turned over like a page">Back side rotated 180°</Check>}
      <Check on={st.allowRotate} onChange={(v) => set((s) => ({ ...s, allowRotate: v }))} title="Each job can also be pinned upright or turned, below">Turn pieces 90° where it fits more</Check>
      {st.scheme === 1 && (
        <>
          <div className="lbl">Preview</div>
          <Seg value={st.showBack ? 1 : 0} options={[[0, 'Front plate'], [1, 'Back plate']]} onChange={(v) => set((s) => ({ ...s, showBack: v === 1 }))} />
        </>
      )}

      <div className="lbl">Jobs on the plate</div>
      <Seg value={st.auto ? 1 : 0} options={[[0, 'Manual'], [1, 'Auto']]} onChange={(v) => set((s) => ({ ...s, auto: v === 1 }))} />
      <div className="hint">{st.auto ? 'Auto: type the final quantity wanted of each job; the plate fills in proportion and the run length follows.' : 'Manual: how many of each job sit on the plate.'}</div>
      <button className="btn tall wide" style={{ margin: '6px 0' }} onClick={props.onAdd}>+ Add job (PDF)</button>
      {st.designs.length === 0 && <div className="hint">No jobs yet — click + Add job.</div>}
      {st.designs.map((d, i) => (
        <div key={i} className="gangrow" style={{ display: 'block' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <div className="gname" style={{ flex: 1 }} title={d.front}>{d.name}</div>
            <button className="btn" title="Take this job off the plate" onClick={() => set((s) => ({ ...s, designs: s.designs.filter((_, k) => k !== i) }))}>✕</button>
          </div>
          <div className="grid2" style={{ marginTop: 4 }}>
            <div><div className="lbl">Trim W (mm)</div><Num value={d.trimWMm} min={5} max={2000} step={0.5} onChange={(v) => patch(i, { trimWMm: v })} /></div>
            <div><div className="lbl">Trim H (mm)</div><Num value={d.trimHMm} min={5} max={2000} step={0.5} onChange={(v) => patch(i, { trimHMm: v })} /></div>
            <div><div className="lbl">Bleed (mm)</div><Num value={d.bleedMm} min={0} max={20} step={0.5} onChange={(v) => patch(i, { bleedMm: v })} /></div>
            <div><div className="lbl">{st.auto ? 'Final quantity' : 'Quantity'}</div><Num int value={d.qty} min={0} max={1000000} onChange={(v) => patch(i, { qty: v })} /></div>
          </div>
          <Check on={d.fileHasBleed} onChange={(v) => patch(i, { fileHasBleed: v })} title="The page is trim + bleed: the trim is measured inside it">The file already has this bleed</Check>
          {!d.fileHasBleed && d.bleedMm > 0 && (
            <Check on={d.mirrorEdges} onChange={(v) => patch(i, { mirrorEdges: v })} title="The file has no bleed: the picture's edges are mirrored into the bleed strips — only when you ask">Mirror the edges outward to make the bleed</Check>
          )}
          <div className="lbl">Orientation</div>
          <Seg value={d.turn} options={[[0, 'Turn if it fits more'], [1, 'Upright'], [2, 'Turned 90°']]} onChange={(v) => patch(i, { turn: v })} />
          {st.scheme !== 0 && (
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 6 }}>
              <div className="hint" style={{ flex: 1, margin: 0 }}>{d.back ? `Back: ${d.back.split(/[\\/]/).pop()}` : 'Back: blank'}</div>
              <button className="btn" onClick={() => props.onBack(i)}>{d.back ? 'Change' : '+ Back file'}</button>
              {d.back && <button className="btn" onClick={() => patch(i, { back: '' })}>✕</button>}
            </div>
          )}
        </div>
      ))}

      <div className="lbl">Marks</div>
      <Check on={st.marks.registration} onChange={(v) => mk('registration', v)}>Registration</Check>
      <Check on={st.marks.colourBar} onChange={(v) => mk('colourBar', v)}>Colour bar</Check>
      <Check on={st.marks.centre} onChange={(v) => mk('centre', v)}>Centre marks</Check>
      <Check on={st.marks.cutTicks} onChange={(v) => mk('cutTicks', v)}>Cut ticks</Check>
      <Check on={st.marks.sideLay} onChange={(v) => mk('sideLay', v)}>Side-lay mark</Check>
      <Check on={st.marks.slug} onChange={(v) => mk('slug', v)}>Job slug in the gripper</Check>
      <div className="lbl">Job name (on the slug)</div>
      <input className="field" value={st.jobName} onChange={(e) => set((s) => ({ ...s, jobName: e.target.value }))} />

      {readout && <div className="note" style={{ marginTop: 8, whiteSpace: 'pre-line' }}>{readout}</div>}
    </>
  )
}
