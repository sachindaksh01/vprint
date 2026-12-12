// Rates: every price the estimate uses. Nothing here is built in; it is saved on this computer.

import { useMemo, useState } from 'react'
import { Seg } from '../ui'
import {
  DIGITAL_SIZES, GSM_BANDS, LALSHAH, OFFSET_SIZES, SUPPLIERS, newId, sizeName,
  type Company, type CutRates, type DigitalRates, type OffsetRates, type Op, type Pack, type Paper, type Rates,
} from './types'

const NumIn = (p: { v: number; on: (v: number) => void; w?: number; step?: number }) => (
  <input className="es-in" type="number" step={p.step ?? 'any'} min={0} style={p.w ? { width: p.w } : undefined} value={Number.isFinite(p.v) ? p.v : 0} onChange={(e) => p.on(Math.max(0, parseFloat(e.target.value) || 0))} />
)
const Field = (p: { label: string; hint?: string; children: React.ReactNode }) => (
  <label className="es-fld"><span>{p.label}</span>{p.children}{p.hint && <em>{p.hint}</em>}</label>
)

type Tab = 'paper' | 'print' | 'cut' | 'fin' | 'pack' | 'co'

export default function RatesPanel(props: { rates: Rates; setRates: (r: Rates) => void; company: Company; setCompany: (c: Company) => void }) {
  const { rates, setRates, company, setCompany } = props
  const [tab, setTab] = useState<Tab>('paper')
  return (
    <div className="es-rates">
      <div className="es-sub">
        <Seg value={tab} onChange={setTab} options={[['paper', 'Paper'], ['print', 'Printing'], ['cut', 'Cutting'], ['fin', 'Finishing'], ['pack', 'Packaging'], ['co', 'Company & terms']]} />
      </div>
      <div className="es-body">
        {tab === 'paper' && <PaperTab rates={rates} setRates={setRates} />}
        {tab === 'print' && <PrintTab rates={rates} setRates={setRates} />}
        {tab === 'cut' && <CutTab rates={rates} setRates={setRates} />}
        {tab === 'fin' && <FinTab rates={rates} setRates={setRates} />}
        {tab === 'pack' && <PackTab rates={rates} setRates={setRates} />}
        {tab === 'co' && <CoTab company={company} setCompany={setCompany} />}
      </div>
    </div>
  )
}

type RP = { rates: Rates; setRates: (r: Rates) => void }

function PaperTab({ rates, setRates }: RP) {
  const [cat, setCat] = useState<'all' | 'digital' | 'offset'>('all')
  const [fin, setFin] = useState('all')
  const [band, setBand] = useState('all')
  const [sup, setSup] = useState('all')
  const [size, setSize] = useState('all')
  const [q, setQ] = useState('')
  const [limit, setLimit] = useState(150)
  const sizes = cat === 'digital' ? DIGITAL_SIZES : cat === 'offset' ? OFFSET_SIZES : [...DIGITAL_SIZES, ...OFFSET_SIZES]
  const shown = useMemo(() => rates.papers.filter((p) => {
    if (cat !== 'all' && p.category !== cat) return false
    if (fin !== 'all' && p.finish !== fin) return false
    if (sup !== 'all' && p.supplier !== sup) return false
    if (band !== 'all') { const b = GSM_BANDS.find((x) => x[0] === band); if (b && (p.gsm < b[1] || p.gsm > b[2])) return false }
    if (size !== 'all' && sizeName(p.wMm, p.hMm) !== size) return false
    if (q && !p.name.toLowerCase().includes(q.toLowerCase())) return false
    return true
  }), [rates.papers, cat, fin, band, sup, size, q])
  const set = (id: string, patch: Partial<Paper>) => setRates({ ...rates, papers: rates.papers.map((p) => (p.id === id ? { ...p, ...patch } : p)) })
  const add = (from?: Paper) => {
    const s = cat === 'offset' ? OFFSET_SIZES[1] : DIGITAL_SIZES[1]
    const p: Paper = from ? { ...from, id: newId('p'), name: from.name + ' (copy)' } : { id: newId('p'), name: 'New paper', category: cat === 'offset' ? 'offset' : 'digital', finish: 'coated', gsm: 300, wMm: s[1], hMm: s[2], price: 0, basis: 'sheet', supplier: 'Manual', auto: true }
    setRates({ ...rates, papers: [...rates.papers, p] })
  }
  const importLalshah = () => setRates({ ...rates, papers: [...rates.papers.filter((p) => !p.id.startsWith("ls-")), ...LALSHAH.papers] })
  const missing = rates.papers.filter((p) => p.price <= 0).length
  return (
    <>
      <div className="es-filters">
        <select value={cat} onChange={(e) => { setCat(e.target.value as typeof cat); setSize('all') }}><option value="all">Digital + Offset</option><option value="digital">Digital paper</option><option value="offset">Offset paper</option></select>
        <select value={size} onChange={(e) => setSize(e.target.value)}><option value="all">Any size</option>{sizes.map((s) => <option key={s[0]}>{s[0]}</option>)}</select>
        <select value={fin} onChange={(e) => setFin(e.target.value)}><option value="all">Coated + Uncoated</option><option value="coated">Coated</option><option value="uncoated">Uncoated</option></select>
        <select value={band} onChange={(e) => setBand(e.target.value)}><option value="all">Any GSM</option>{GSM_BANDS.map((b) => <option key={b[0]}>{b[0]}</option>)}</select>
        <select value={sup} onChange={(e) => setSup(e.target.value)}><option value="all">Any supplier</option>{SUPPLIERS.map((s) => <option key={s}>{s}</option>)}</select>
        <input className="es-in" style={{ width: 170 }} placeholder="Search name…" value={q} onChange={(e) => setQ(e.target.value)} />
        <button className="btn" onClick={() => add()}>+ Add paper</button>
        <button className="btn" title={`Replaces every Lalshah row with the list read from lalshah.com on ${LALSHAH.date}`} onClick={importLalshah}>Reload Lalshah list</button>
      </div>
      {missing > 0 && <div className="es-note">{missing} paper(s) have no price yet. A paper with no price is skipped when the estimate picks one for you.</div>}
      <div className="es-hint" style={{ marginBottom: 6 }}>{shown.length} of {rates.papers.length} papers · Lalshah rates read from lalshah.com on {LALSHAH.date} (the price shown on the site; check whether it includes GST). Edit any price by hand.</div>
      <table className="es-t">
        <thead><tr><th>Name</th><th>Press</th><th>Finish</th><th>GSM</th><th>Width mm</th><th>Height mm</th><th>Size</th><th>Price</th><th>Per</th><th>Supplier</th><th title="Let the estimate pick this paper on its own">Auto</th><th /></tr></thead>
        <tbody>
          {shown.slice(0, limit).map((p) => (
            <tr key={p.id}>
              <td><input className="es-in wide" value={p.name} onChange={(e) => set(p.id, { name: e.target.value })} /></td>
              <td><select value={p.category} onChange={(e) => set(p.id, { category: e.target.value as Paper['category'] })}><option value="digital">Digital</option><option value="offset">Offset</option></select></td>
              <td><select value={p.finish} onChange={(e) => set(p.id, { finish: e.target.value as Paper['finish'] })}><option value="coated">Coated</option><option value="uncoated">Uncoated</option></select></td>
              <td><NumIn v={p.gsm} on={(v) => set(p.id, { gsm: v })} w={62} /></td>
              <td><NumIn v={p.wMm} on={(v) => set(p.id, { wMm: v })} w={70} /></td>
              <td><NumIn v={p.hMm} on={(v) => set(p.id, { hMm: v })} w={70} /></td>
              <td>
                <select value="" onChange={(e) => { const s = [...DIGITAL_SIZES, ...OFFSET_SIZES].find((x) => x[0] === e.target.value); if (s) set(p.id, { wMm: s[1], hMm: s[2] }) }}>
                  <option value="">{sizeName(p.wMm, p.hMm)}</option>
                  {[...DIGITAL_SIZES, ...OFFSET_SIZES].map((s) => <option key={s[0]}>{s[0]}</option>)}
                </select>
              </td>
              <td><NumIn v={p.price} on={(v) => set(p.id, { price: v })} w={80} /></td>
              <td><select value={p.basis} onChange={(e) => set(p.id, { basis: e.target.value as Paper['basis'] })}><option value="sheet">sheet</option><option value="ream">ream (500)</option><option value="kg">kg</option></select></td>
              <td><select value={p.supplier} onChange={(e) => set(p.id, { supplier: e.target.value })}>{[...new Set([...SUPPLIERS, p.supplier])].map((s) => <option key={s}>{s}</option>)}</select></td>
              <td><input type="checkbox" checked={p.auto} onChange={(e) => set(p.id, { auto: e.target.checked })} /></td>
              <td className="es-act"><button title="Duplicate" onClick={() => add(p)}>⧉</button><button title="Delete" onClick={() => setRates({ ...rates, papers: rates.papers.filter((x) => x.id !== p.id) })}>×</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      {shown.length > limit && <div className="es-filters" style={{ marginTop: 8 }}><button className="btn" onClick={() => setLimit(limit + 300)}>Show more ({shown.length - limit} left)</button><span className="es-hint">Use the filters or search to narrow the list.</span></div>}
    </>
  )
}

function PrintTab({ rates, setRates }: RP) {
  const d = rates.digital
  const o = rates.offset
  const sd = (p: Partial<DigitalRates>) => setRates({ ...rates, digital: { ...d, ...p } })
  const so = (p: Partial<OffsetRates>) => setRates({ ...rates, offset: { ...o, ...p } })
  return (
    <div className="es-two">
      <div className="card"><div className="sh"><span>Digital press</span></div>
        <Field label="Colour — per side, per sheet (₹)"><NumIn v={d.colourPerSide} on={(v) => sd({ colourPerSide: v })} /></Field>
        <Field label="Black & white — per side, per sheet (₹)"><NumIn v={d.bwPerSide} on={(v) => sd({ bwPerSide: v })} /></Field>
        <Field label="Setup charge per job (₹)"><NumIn v={d.setup} on={(v) => sd({ setup: v })} /></Field>
        <Field label="Minimum job charge (₹)"><NumIn v={d.minJob} on={(v) => sd({ minJob: v })} /></Field>
        <Field label="Make-ready sheets" hint="spoiled while the press settles"><NumIn v={d.makereadySheets} on={(v) => sd({ makereadySheets: Math.round(v) })} /></Field>
        <Field label="Wastage (%)"><NumIn v={d.wastePct} on={(v) => sd({ wastePct: v })} /></Field>
        <Field label="Non-printing margin (mm)" hint="kept clear all round the sheet"><NumIn v={d.marginMm} on={(v) => sd({ marginMm: v })} /></Field>
        <Field label="Sheets per hour"><NumIn v={d.sheetsPerHour} on={(v) => sd({ sheetsPerHour: v })} /></Field>
        <Field label="Setup time (hours)"><NumIn v={d.setupHours} on={(v) => sd({ setupHours: v })} /></Field>
        <Field label="Base delivery (days)"><NumIn v={d.leadDays} on={(v) => sd({ leadDays: v })} /></Field>
      </div>
      <div className="card"><div className="sh"><span>Offset press</span></div>
        <Field label="Plate — each (₹)"><NumIn v={o.plateEach} on={(v) => so({ plateEach: v })} /></Field>
        <Field label="Make-ready charge per job (₹)"><NumIn v={o.makereadyCharge} on={(v) => so({ makereadyCharge: v })} /></Field>
        <Field label="Make-ready sheets per plate"><NumIn v={o.makereadySheetsPerPlate} on={(v) => so({ makereadySheetsPerPlate: Math.round(v) })} /></Field>
        <Field label="Running — 1 colour, per 1000 sheets (₹)"><NumIn v={o.rate1cPer1000} on={(v) => so({ rate1cPer1000: v })} /></Field>
        <Field label="Running — 2 colour, per 1000 sheets (₹)"><NumIn v={o.rate2cPer1000} on={(v) => so({ rate2cPer1000: v })} /></Field>
        <Field label="Running — 4 colour, per 1000 sheets (₹)" hint="a 5th colour adds the 1 colour rate"><NumIn v={o.rate4cPer1000} on={(v) => so({ rate4cPer1000: v })} /></Field>
        <Field label="Minimum job charge (₹)"><NumIn v={o.minJob} on={(v) => so({ minJob: v })} /></Field>
        <Field label="Wastage (%)"><NumIn v={o.wastePct} on={(v) => so({ wastePct: v })} /></Field>
        <Field label="Gripper margin (mm)"><NumIn v={o.marginMm} on={(v) => so({ marginMm: v })} /></Field>
        <Field label="Sheets per hour"><NumIn v={o.sheetsPerHour} on={(v) => so({ sheetsPerHour: v })} /></Field>
        <Field label="Setup time (hours)"><NumIn v={o.setupHours} on={(v) => so({ setupHours: v })} /></Field>
        <Field label="Base delivery (days)"><NumIn v={o.leadDays} on={(v) => so({ leadDays: v })} /></Field>
      </div>
      <div className="card"><div className="sh"><span>All jobs</span></div>
        <Field label="Overhead (% of the job cost)"><NumIn v={rates.overheadPct} on={(v) => setRates({ ...rates, overheadPct: v })} /></Field>
      </div>
    </div>
  )
}

function CutTab({ rates, setRates }: RP) {
  const c = rates.cutting
  const sc = (p: Partial<CutRates>) => setRates({ ...rates, cutting: { ...c, ...p } })
  return (
    <div className="es-two">
      <div className="card"><div className="sh"><span>Cutting the printed sheets</span></div>
        <Field label="Charged"><select className="combo" value={c.method} onChange={(e) => sc({ method: e.target.value as CutRates['method'] })}>
          <option value="sheet">per sheet</option><option value="cut">per cut (per lift)</option><option value="piece">per piece</option><option value="per100">per 100 pieces</option><option value="fixed">fixed charge</option>
        </select></Field>
        <Field label="Rate (₹)"><NumIn v={c.rate} on={(v) => sc({ rate: v })} /></Field>
        <Field label="Setup charge (₹)"><NumIn v={c.setup} on={(v) => sc({ setup: v })} /></Field>
        <Field label="Minimum cutting charge (₹)"><NumIn v={c.minJob} on={(v) => sc({ minJob: v })} /></Field>
        <Field label="Sheets cut in one stroke" hint="used when charged per cut"><NumIn v={c.lift} on={(v) => sc({ lift: v })} /></Field>
      </div>
    </div>
  )
}

const BASIS: [Op['basis'], string][] = [['sheet', 'per sheet'], ['piece', 'per piece'], ['per100', 'per 100 pieces'], ['sqft', 'per sq ft of sheet'], ['job', 'once per job']]

function FinTab({ rates, setRates }: RP) {
  const set = (id: string, patch: Partial<Op>) => setRates({ ...rates, finishing: rates.finishing.map((o) => (o.id === id ? { ...o, ...patch } : o)) })
  return (
    <>
      <div className="es-filters"><button className="btn" onClick={() => setRates({ ...rates, finishing: [...rates.finishing, { id: newId('f'), name: 'New finishing', group: 'Custom', basis: 'sheet', rate: 0, setup: 0, minJob: 0, minQty: 0, wastePct: 0, perSide: false }] })}>+ Add finishing</button>
        <span className="es-hint">Each operation has its own price. “Both sides” is picked on the job, not here.</span></div>
      <table className="es-t">
        <thead><tr><th>Operation</th><th>Charged</th><th>Rate ₹</th><th>Setup ₹</th><th>Min job ₹</th><th>Min qty</th><th>Wastage %</th><th>Per side</th><th /></tr></thead>
        <tbody>
          {rates.finishing.map((o) => (
            <tr key={o.id}>
              <td><input className="es-in wide" value={o.name} onChange={(e) => set(o.id, { name: e.target.value })} /></td>
              <td><select value={o.basis} onChange={(e) => set(o.id, { basis: e.target.value as Op['basis'] })}>{BASIS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></td>
              <td><NumIn v={o.rate} on={(v) => set(o.id, { rate: v })} w={80} /></td>
              <td><NumIn v={o.setup} on={(v) => set(o.id, { setup: v })} w={70} /></td>
              <td><NumIn v={o.minJob} on={(v) => set(o.id, { minJob: v })} w={70} /></td>
              <td><NumIn v={o.minQty} on={(v) => set(o.id, { minQty: v })} w={64} /></td>
              <td><NumIn v={o.wastePct} on={(v) => set(o.id, { wastePct: v })} w={60} /></td>
              <td><input type="checkbox" checked={o.perSide} onChange={(e) => set(o.id, { perSide: e.target.checked })} /></td>
              <td className="es-act"><button title="Delete" onClick={() => setRates({ ...rates, finishing: rates.finishing.filter((x) => x.id !== o.id) })}>×</button></td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  )
}

function PackTab({ rates, setRates }: RP) {
  const set = (id: string, patch: Partial<Pack>) => setRates({ ...rates, packaging: rates.packaging.map((o) => (o.id === id ? { ...o, ...patch } : o)) })
  return (
    <>
      <div className="es-filters"><button className="btn" onClick={() => setRates({ ...rates, packaging: [...rates.packaging, { id: newId('k'), name: 'Custom packaging', basis: 'set', rate: 0 }] })}>+ Add packaging</button></div>
      <table className="es-t">
        <thead><tr><th>Packaging</th><th>Charged</th><th>Rate ₹</th><th /></tr></thead>
        <tbody>
          {rates.packaging.map((k) => (
            <tr key={k.id}>
              <td><input className="es-in wide" value={k.name} onChange={(e) => set(k.id, { name: e.target.value })} /></td>
              <td><select value={k.basis} onChange={(e) => set(k.id, { basis: e.target.value as Pack['basis'] })}><option value="set">per set / box</option><option value="piece">per piece</option><option value="job">once per job</option></select></td>
              <td><NumIn v={k.rate} on={(v) => set(k.id, { rate: v })} w={90} /></td>
              <td className="es-act"><button title="Delete" onClick={() => setRates({ ...rates, packaging: rates.packaging.filter((x) => x.id !== k.id) })}>×</button></td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  )
}

function CoTab({ company, setCompany }: { company: Company; setCompany: (c: Company) => void }) {
  const s = (p: Partial<Company>) => setCompany({ ...company, ...p })
  return (
    <div className="es-two">
      <div className="card"><div className="sh"><span>Shown on the quotation</span></div>
        <Field label="Company name"><input className="es-in wide" value={company.name} onChange={(e) => s({ name: e.target.value })} /></Field>
        <Field label="Phone / WhatsApp"><input className="es-in wide" value={company.phone} onChange={(e) => s({ phone: e.target.value })} /></Field>
        <Field label="Address"><input className="es-in wide" value={company.address} onChange={(e) => s({ address: e.target.value })} /></Field>
        <Field label="GSTIN"><input className="es-in wide" value={company.gstNo} onChange={(e) => s({ gstNo: e.target.value })} /></Field>
        <Field label="Default GST (%)"><NumIn v={company.gstPct} on={(v) => s({ gstPct: v })} /></Field>
        <Field label="Quotation valid for (days)"><NumIn v={company.validDays} on={(v) => s({ validDays: Math.round(v) })} /></Field>
      </div>
      <div className="card"><div className="sh"><span>Terms & conditions</span></div>
        <textarea className="es-ta" rows={9} value={company.terms} onChange={(e) => s({ terms: e.target.value })} />
        <div className="es-hint">One line per term.</div>
      </div>
    </div>
  )
}
