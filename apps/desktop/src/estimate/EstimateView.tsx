// Estimate: costs a printing job on a digital and an offset press, recommends one, prices it and writes the quotation.
// The arithmetic is in src-tauri/src/estimate.rs; this screen collects the job and shows the answer.

import { useEffect, useMemo, useRef, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import { useCommands } from '../keys'
import { Card, Check, Num, Seg } from '../ui'
import RatesPanel from './RatesPanel'
import { printHtml, quoteHtml, specs, whatsapp } from './quote'
import './estimate.css'
import {
  DEFAULT_COMPANY, DEFAULT_RATES, GROUPS, LS, OTHER_EXPENSES, PRODUCTS, groupSum, inr, load, newId, newJob, pct, save,
  type CompOut, type Company, type Job, type MethodOut, type Outcome, type PriceMode, type Quote, type Rates, type Template,
} from './types'

type Tab = 'calc' | 'quotes' | 'rates'
type Unit = 'mm' | 'cm' | 'in'
const U: Record<Unit, number> = { mm: 1, cm: 10, in: 25.4 }
const d2 = (v: number) => Math.round(v * 100) / 100

export default function EstimateView(props: { flash: (m: string) => void }) {
  const { flash } = props
  const [tab, setTab] = useState<Tab>('calc')
  const [rates, setRatesS] = useState<Rates>(() => load(LS.rates, DEFAULT_RATES))
  const [company, setCompanyS] = useState<Company>(() => load(LS.company, DEFAULT_COMPANY))
  const [quotes, setQuotes] = useState<Quote[]>(() => load(LS.quotes, []))
  const [templates, setTemplates] = useState<Template[]>(() => load(LS.templates, []))
  const [job, setJob] = useState<Job>(() => ({ ...newJob(PRODUCTS[0], load(LS.company, DEFAULT_COMPANY).gstPct), ...load<Partial<Job>>(LS.job, {}) }))
  const [out, setOut] = useState<Outcome | null>(null)
  const [err, setErr] = useState('')
  const [pickedM, setPickedM] = useState<{ m: "digital" | "offset"; mode: string } | null>(null)
  const show = pickedM && pickedM.mode === job.method ? pickedM.m : ""
  const setShow = (m: "digital" | "offset") => setPickedM({ m, mode: job.method })
  const [unit, setUnit] = useState<Unit>('mm')
  const [qtys, setQtys] = useState('')
  const [multi, setMulti] = useState<{ qty: number; o: Outcome }[]>([])
  const [tplName, setTplName] = useState<string | null>(null)

  const setRates = (r: Rates) => { setRatesS(r); save(LS.rates, r) }
  const setCompany = (c: Company) => { setCompanyS(c); save(LS.company, c) }
  const set = <K extends keyof Job>(k: K, v: Job[K]) => setJob((j) => ({ ...j, [k]: v }))

  useEffect(() => { save(LS.job, job) }, [job])

  // recalculate whenever the job or a rate changes
  const seq = useRef(0)
  useEffect(() => {
    const my = ++seq.current
    const t = setTimeout(() => {
      invoke<Outcome>('estimate_calc', { job, rates })
        .then((o) => { if (my === seq.current) { setOut(o); setErr('') } })
        .catch((e) => { if (my === seq.current) { setOut(null); setErr(String(e)) } })
    }, 120)
    return () => clearTimeout(t)
  }, [job, rates])

  const method: MethodOut | undefined = out ? out.methods.find((m) => m.method === (show || out.chosen)) : undefined
  const usedMethod = method?.method ?? 'digital'

  const pickProduct = (id: string) => {
    const p = PRODUCTS.find((x) => x.id === id) ?? PRODUCTS[0]
    setJob((j) => ({ ...j, product: p.id, widthMm: p.w, heightMm: p.h, sides: p.sides, colours: p.colours, gsm: p.gsm, perSet: p.perSet, finish: p.finish as Job['finish'], ups: 0 }))
  }

  const runMulti = async () => {
    const list = qtys.split(/[,\s]+/).map((s) => parseInt(s, 10)).filter((n) => n > 0).slice(0, 8)
    const rows: { qty: number; o: Outcome }[] = []
    for (const qty of list) {
      try { rows.push({ qty, o: await invoke<Outcome>('estimate_calc', { job: { ...job, qty }, rates }) }) } catch { /* that quantity can't be made */ }
    }
    setMulti(rows)
  }

  const nextNumber = () => {
    const n = load<number>(LS.counter, 0) + 1
    save(LS.counter, n)
    return `Q-${new Date().getFullYear()}-${String(n).padStart(4, '0')}`
  }
  const texts = (m: MethodOut, number: string) => ({ text: whatsapp(job, m, rates, company, number), html: quoteHtml(job, m, rates, company, number) })
  const saveQuote = () => {
    if (!out || !method) return flash('Nothing to save yet.')
    const number = nextNumber()
    const q: Quote = { id: newId('q'), at: Date.now(), number, job, chosen: method.method, outcome: out, company, ...texts(method, number) }
    const all = [q, ...quotes]
    setQuotes(all)
    save(LS.quotes, all)
    flash(`Saved ${number}.`)
  }
  const copyText = async (text: string) => {
    try { await navigator.clipboard.writeText(text); flash('Quotation copied — paste it in WhatsApp.') } catch { flash('Could not copy.') }
  }
  const draft = () => (method ? texts(method, 'DRAFT') : null)

  useCommands({
    'est.save': () => { if (tab === 'calc') saveQuote() },
    'est.copy': () => { const t = draft(); if (t) void copyText(t.text) },
    'est.print': () => { const t = draft(); if (t) printHtml(t.html) },
    'est.new': () => { setJob(newJob(PRODUCTS[0], company.gstPct)); setTab('calc') },
    'est.tab1': () => setTab('calc'),
    'est.tab2': () => setTab('quotes'),
    'est.tab3': () => setTab('rates'),
  })

  const book = job.product === 'booklet'
  const sizeIn = (v: number) => d2(v / U[unit])

  return (
    <div className="es-root">
      <div className="es-tabs">
        <Seg value={tab} onChange={setTab} options={[['calc', 'Calculator'], ['quotes', `Quotations${quotes.length ? ` (${quotes.length})` : ''}`], ['rates', 'Rates & papers']]} />
        <span className="es-hint">Rates are saved on this computer. Nothing is sent anywhere.</span>
      </div>

      {tab === 'rates' && <RatesPanel rates={rates} setRates={setRates} company={company} setCompany={setCompany} />}

      {tab === 'quotes' && (
        <QuotesTab
          quotes={quotes}
          onDelete={(id) => { const a = quotes.filter((q) => q.id !== id); setQuotes(a); save(LS.quotes, a) }}
          onOpen={(q) => { setJob(q.job); setTab('calc'); flash(`Loaded ${q.number} as a new calculation.`) }}
          onCopy={(q) => void copyText(q.text)}
          onPrint={(q) => printHtml(q.html)}
        />
      )}

      {tab === 'calc' && (
        <div className="main es-main">
          <div className="left es-left">
            <Card title="Product" help="Picking a product fills in a usual size, paper and sides; change anything after.">
              <select className="combo" value={job.product} onChange={(e) => pickProduct(e.target.value)}>{PRODUCTS.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
              <input className="es-in wide mt" placeholder="Customer" value={job.customer} onChange={(e) => set('customer', e.target.value)} />
              <input className="es-in wide mt" placeholder="Job name (optional)" value={job.name} onChange={(e) => set('name', e.target.value)} />
              <div className="es-row mt">
                <label className="es-l">Quantity<Num int min={1} max={50_000_000} step={100} value={job.qty} onChange={(v) => set('qty', v)} /></label>
                <label className="es-l">Per set / box<Num int min={1} max={1_000_000} value={job.perSet} onChange={(v) => set('perSet', v)} /></label>
              </div>
              {templates.length > 0 && (
                <select className="combo mt" value="" onChange={(e) => { const t = templates.find((x) => x.id === e.target.value); if (t) setJob(t.job) }}>
                  <option value="">Load a template…</option>{templates.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
                </select>
              )}
            </Card>

            <Card title="Size">
              <Seg value={unit} onChange={setUnit} options={[['mm', 'mm'], ['cm', 'cm'], ['in', 'inch']]} />
              <div className="es-row mt">
                <label className="es-l">{book ? 'Page width' : 'Width'}<Num min={1} max={5000} step={unit === 'in' ? 0.25 : 1} value={sizeIn(job.widthMm)} onChange={(v) => set('widthMm', d2(v * U[unit]))} /></label>
                <label className="es-l">{book ? 'Page height' : 'Height'}<Num min={1} max={5000} step={unit === 'in' ? 0.25 : 1} value={sizeIn(job.heightMm)} onChange={(v) => set('heightMm', d2(v * U[unit]))} /></label>
              </div>
              <div className="es-row mt">
                <label className="es-l">Bleed (mm)<Num min={0} max={20} step={0.5} value={job.bleedMm} onChange={(v) => set('bleedMm', v)} /></label>
                <label className="es-l">Gap between (mm)<Num min={0} max={50} step={0.5} value={job.gutterMm} onChange={(v) => set('gutterMm', v)} /></label>
              </div>
            </Card>

            <Card title="Paper">
              <div className="es-row">
                <label className="es-l">{book ? 'Inner GSM' : 'GSM'}<Num int min={40} max={900} step={10} value={job.gsm} onChange={(v) => set('gsm', v)} /></label>
                <label className="es-l">Finish
                  <select className="combo" value={job.finish} onChange={(e) => set('finish', e.target.value as Job['finish'])}><option value="">Any</option><option value="coated">Coated</option><option value="uncoated">Uncoated</option></select>
                </label>
              </div>
              {book && (
                <>
                  <div className="es-row mt">
                    <label className="es-l">Total pages<Num int min={4} max={2000} step={4} value={job.pages} onChange={(v) => set('pages', v)} /></label>
                    <label className="es-l">Cover GSM<Num int min={40} max={900} step={10} value={job.coverGsm} onChange={(v) => set('coverGsm', v)} /></label>
                  </div>
                  <Check on={job.selfCover} onChange={(v) => set('selfCover', v)}>Self cover (same paper)</Check>
                </>
              )}
              <label className="es-l mt">Digital paper
                <select className="combo" value={job.paperDigital} onChange={(e) => set('paperDigital', e.target.value)}>
                  <option value="auto">Cheapest that fits (auto)</option>
                  {rates.papers.filter((p) => p.category === 'digital').map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
                </select>
              </label>
              <label className="es-l mt">Offset paper
                <select className="combo" value={job.paperOffset} onChange={(e) => set('paperOffset', e.target.value)}>
                  <option value="auto">Cheapest that fits (auto)</option>
                  {rates.papers.filter((p) => p.category === 'offset').map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
                </select>
              </label>
            </Card>

            <Card title="Printing">
              {!book && <Seg value={job.sides} onChange={(v) => set('sides', v)} options={[[1, 'Single side'], [2, 'Both sides']]} />}
              <div className="es-row mt">
                <label className="es-l">Colours per side
                  <select className="combo" value={job.colours} onChange={(e) => set('colours', Number(e.target.value))}>
                    <option value={1}>Black & white</option><option value={2}>2 colours</option><option value={3}>3 colours</option><option value={4}>Full colour (CMYK)</option>
                    <option value={5}>CMYK + 1 spot</option><option value={6}>CMYK + 2 spot</option>
                  </select>
                </label>
                <label className="es-l">Artworks<Num int min={1} max={10000} value={job.designs} onChange={(v) => set('designs', v)} /></label>
              </div>
              <Check on={job.variable} onChange={(v) => set('variable', v)} title="Every piece carries different data (names, numbers). Only digital can do this.">Variable data (every piece different)</Check>
              <div className="es-l mt">Press</div>
              <Seg value={job.method} onChange={(v) => set('method', v)} options={[['auto', 'Best'], ['digital', 'Digital'], ['offset', 'Offset']]} />
            </Card>

            <Card title="Sheet layout" help="How many pieces fit on one sheet. Auto keeps the machine margin clear and counts bleed and gaps. A number you type overrides it.">
              <div className="es-row">
                <label className="es-l">Pieces per sheet<Num int min={0} max={5000} value={job.ups} onChange={(v) => set('ups', v)} /></label>
                <div className="es-l"><span>&nbsp;</span><span className="es-hint">{job.ups ? 'set by hand' : '0 = work it out'}</span></div>
              </div>
              <Check on={job.rotate} onChange={(v) => set('rotate', v)}>Allow turning the piece</Check>
            </Card>

            <Card title="Finishing">
              {rates.finishing.map((o) => {
                const pk = job.finishing.find((p) => p.op === o.id)
                const toggle = (on: boolean) => set('finishing', on ? [...job.finishing, { op: o.id, sides: o.perSide ? 2 : 1 }] : job.finishing.filter((p) => p.op !== o.id))
                return (
                  <div key={o.id} className="es-fin">
                    <Check on={!!pk} onChange={toggle}>{o.name}</Check>
                    {pk && o.perSide && (
                      <select value={pk.sides} onChange={(e) => set('finishing', job.finishing.map((p) => (p.op === o.id ? { ...p, sides: Number(e.target.value) } : p)))}>
                        <option value={1}>one side</option><option value={2}>both sides</option>
                      </select>
                    )}
                  </div>
                )
              })}
              {book && <div className="es-hint">On a booklet, sheet-based finishing such as lamination is counted on the cover.</div>}
            </Card>

            <Card title="Packaging">
              {rates.packaging.map((k) => (
                <Check key={k.id} on={job.packaging.includes(k.id)} onChange={(on) => set('packaging', on ? [...job.packaging, k.id] : job.packaging.filter((x) => x !== k.id))}>{k.name}</Check>
              ))}
            </Card>

            <Card title="Other expenses" help="Anything else that goes into the cost of this job.">
              {job.other.map((o, i) => (
                <div key={i} className="es-row es-oth">
                  <input className="es-in" value={o.name} onChange={(e) => set('other', job.other.map((x, j) => (j === i ? { ...x, name: e.target.value } : x)))} />
                  <input className="es-in" type="number" min={0} value={o.amount} onChange={(e) => set('other', job.other.map((x, j) => (j === i ? { ...x, amount: Math.max(0, parseFloat(e.target.value) || 0) } : x)))} />
                  <button className="cv-x" onClick={() => set('other', job.other.filter((_, j) => j !== i))}>×</button>
                </div>
              ))}
              <select className="combo mt" value="" onChange={(e) => { if (e.target.value) set('other', [...job.other, { name: e.target.value === '+' ? '' : e.target.value, amount: 0 }]) }}>
                <option value="">+ Add expense…</option>{OTHER_EXPENSES.map((n) => <option key={n}>{n}</option>)}<option value="+">Other…</option>
              </select>
            </Card>

            <Card title="Price to the customer">
              <select className="combo" value={job.pricing.mode} onChange={(e) => set('pricing', { ...job.pricing, mode: e.target.value as PriceMode, value: e.target.value === 'multiplier' ? 2.5 : e.target.value === 'markup' ? 100 : e.target.value === 'margin' ? 50 : 0 })}>
                <option value="multiplier">Multiplier (× cost)</option>
                <option value="markup">Markup % on cost</option>
                <option value="margin">Target profit margin %</option>
                <option value="fixed">Fixed selling price (whole job)</option>
                <option value="override">Manual price per set</option>
              </select>
              <div className="es-row mt">
                <label className="es-l">{({ multiplier: 'Multiplier', markup: 'Markup %', margin: 'Margin %', fixed: 'Price ₹', override: 'Price per set ₹' } as Record<PriceMode, string>)[job.pricing.mode]}
                  <Num min={0} max={10_000_000} step={job.pricing.mode === 'multiplier' ? 0.1 : 1} value={job.pricing.value} onChange={(v) => set('pricing', { ...job.pricing, value: v })} />
                </label>
                <label className="es-l">GST %<Num min={0} max={50} step={1} value={job.pricing.gstPct} onChange={(v) => set('pricing', { ...job.pricing, gstPct: v })} /></label>
              </div>
              <label className="es-l mt">Shipping ₹<Num min={0} max={10_000_000} value={job.pricing.shipping} onChange={(v) => set('pricing', { ...job.pricing, shipping: v })} /></label>
              {job.pricing.mode === 'multiplier' && <div className="es-hint">{job.pricing.value}× cost is a {d2((job.pricing.value - 1) * 100)}% markup, which is a {d2(job.pricing.value > 0 ? (1 - 1 / job.pricing.value) * 100 : 0)}% profit margin.</div>}
            </Card>
          </div>

          <div className="right es-right">
            {err && <div className="es-err">{err}</div>}
            {out && method && (
              <>
                <Recommend out={out} forced={job.method !== 'auto'} />
                {out.warnings.map((w, i) => <div key={i} className="es-warn">{w}</div>)}
                <Compare out={out} show={usedMethod} onShow={(m) => setShow(m)} />
                <div className="es-grid">
                  <PricePanel m={method} job={job} />
                  <div className="card es-act-card">
                    <div className="sh"><span>Quotation</span></div>
                    <div className="es-quote">{specs(job, method, rates).map(([k, v]) => <div key={k}><b>{k}</b><span>{v}</span></div>)}</div>
                    <div className="es-btns">
                      <button className="btn primary" onClick={saveQuote}>Save quotation</button>
                      <button className="btn" onClick={() => { const t = draft(); if (t) void copyText(t.text) }}>Copy for WhatsApp</button>
                      <button className="btn" onClick={() => { const t = draft(); if (t) printHtml(t.html) }}>Print / save PDF</button>
                    </div>
                    <div className="es-btns">
                      {tplName === null
                        ? <button className="btn" onClick={() => setTplName(job.name || PRODUCTS.find((p) => p.id === job.product)?.name || '')}>Save as template</button>
                        : (
                          <>
                            <input className="es-in" autoFocus value={tplName} onChange={(e) => setTplName(e.target.value)} />
                            <button className="btn" onClick={() => { const a = [...templates, { id: newId('t'), name: tplName || 'Template', job }]; setTemplates(a); save(LS.templates, a); setTplName(null); flash('Template saved.') }}>Save</button>
                          </>
                        )}
                    </div>
                  </div>
                </div>
                <div className="es-grid">
                  {method.comps.map((c, i) => <Sheet key={i} c={c} />)}
                </div>
                <Card title="Compare quantities" help="Costs the same job at several quantities, e.g. 100, 500, 1000.">
                  <div className="es-row">
                    <input className="es-in wide" placeholder="100, 500, 1000, 5000" value={qtys} onChange={(e) => setQtys(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') void runMulti() }} />
                    <button className="btn" onClick={() => void runMulti()}>Calculate</button>
                  </div>
                  {multi.length > 0 && (
                    <table className="es-t mt">
                      <thead><tr><th>Quantity</th><th>Press</th><th>Cost</th><th>Price</th><th>Per piece</th><th>Per set</th><th>Payable</th></tr></thead>
                      <tbody>{multi.map(({ qty, o }) => {
                        const m = o.methods.find((x) => x.method === o.chosen)
                        return m && (
                          <tr key={qty}><td>{qty.toLocaleString('en-IN')}</td><td>{o.chosen}</td><td>{inr(m.total)}</td><td>{inr(m.price.price)}</td><td>{inr(m.price.perPiece)}</td><td>{inr(m.price.perSet)}</td><td><b>{inr(m.price.payable)}</b></td></tr>
                        )
                      })}</tbody>
                    </table>
                  )}
                </Card>
                <Card title="Detailed costing (internal)">
                  <table className="es-t"><tbody>
                    {method.lines.map((l, i) => <tr key={i}><td>{l.label}</td><td className="es-calc">{l.calc}</td><td className="es-r">{inr(l.amount)}</td></tr>)}
                    <tr className="es-tot"><td>Total cost</td><td /><td className="es-r">{inr(method.total)}</td></tr>
                  </tbody></table>
                </Card>
              </>
            )}
            {!out && !err && <div className="es-hint">Calculating…</div>}
          </div>
        </div>
      )}
    </div>
  )
}

function Recommend(props: { out: Outcome; forced: boolean }) {
  const { out } = props
  const m = out.methods.find((x) => x.method === out.chosen)
  return (
    <div className="es-rec">
      <div className="es-rec-h">
        <span className="es-pill">{props.forced ? 'Press' : 'Recommended'}</span>
        <b>{out.chosen === 'digital' ? 'Digital printing' : 'Offset printing'}</b>
        <span className="es-big">{inr(m?.total ?? 0)}</span>
        <span className="es-hint">cost · {inr(m?.perPiece ?? 0)} per piece</span>
        {out.saving > 0 && <span className="es-save">saves {inr(out.saving)}</span>}
      </div>
      <div className="es-why">{out.reason}</div>
    </div>
  )
}

function Compare(props: { out: Outcome; show: string; onShow: (m: 'digital' | 'offset') => void }) {
  const { out, show } = props
  const [d, o] = out.methods
  const rows = GROUPS.filter(([g]) => ['paper', 'printing', 'plates', 'makeready', 'wastage', 'finishing'].includes(g) || groupSum(d, g) || groupSum(o, g))
  const cell = (m: MethodOut, v: string) => (m.available ? v : '—')
  return (
    <div className="card">
      <div className="sh"><span>Digital vs Offset</span><span className="es-hint">Click a column to quote on that press.</span></div>
      <table className="es-t es-cmp">
        <thead><tr>
          <th />
          <th className={`${show === 'digital' ? 'on' : ''} ${out.chosen === 'digital' ? 'rec' : ''}`} onClick={() => d.available && props.onShow('digital')}>Digital{out.chosen === 'digital' ? ' ★' : ''}</th>
          <th className={`${show === 'offset' ? 'on' : ''} ${out.chosen === 'offset' ? 'rec' : ''}`} onClick={() => o.available && props.onShow('offset')}>Offset{out.chosen === 'offset' ? ' ★' : ''}</th>
        </tr></thead>
        <tbody>
          {rows.map(([g, l]) => <tr key={g}><td>{l}</td><td>{cell(d, inr(groupSum(d, g)))}</td><td>{cell(o, inr(groupSum(o, g)))}</td></tr>)}
          <tr className="es-tot"><td>Total cost</td><td>{cell(d, inr(d.total))}</td><td>{cell(o, inr(o.total))}</td></tr>
          <tr><td>Cost per piece</td><td>{cell(d, inr(d.perPiece))}</td><td>{cell(o, inr(o.perPiece))}</td></tr>
          <tr><td>Cost per set</td><td>{cell(d, inr(d.perSet))}</td><td>{cell(o, inr(o.perSet))}</td></tr>
          <tr><td>Delivery</td><td>{cell(d, `${d.days} day(s)`)}</td><td>{cell(o, `${o.days} day(s)`)}</td></tr>
          {(d.note || o.note) && <tr><td>Note</td><td className="es-hint">{d.note}</td><td className="es-hint">{o.note}</td></tr>}
        </tbody>
      </table>
    </div>
  )
}

function PricePanel(props: { m: MethodOut; job: Job }) {
  const p = props.m.price
  const rows: [string, string, string?][] = [
    ['Total cost', inr(p.cost)],
    ['Selling price', inr(p.price), 'big'],
    ['Gross profit', inr(p.profit), p.profit < 0 ? 'neg' : ''],
    ['Markup on cost', pct(p.markupPct)],
    ['Gross profit margin', pct(p.marginPct)],
    ...(props.job.perSet > 1 ? [['Price per set', inr(p.perSet)] as [string, string]] : []),
    ['Price per piece', inr(p.perPiece)],
    [`GST ${p.gstPct}%`, inr(p.gst)],
    ...(p.shipping ? [['Shipping', inr(p.shipping)] as [string, string]] : []),
    ['Customer pays', inr(p.payable), 'big'],
  ]
  return (
    <div className="card">
      <div className="sh"><span>Price & profit</span><span className="es-hint">internal</span></div>
      {rows.map(([a, b, cls]) => <div key={a} className={`es-pr ${cls ?? ''}`}><span>{a}</span><b>{b}</b></div>)}
    </div>
  )
}

function Sheet({ c }: { c: CompOut }) {
  const l = c.layout
  const n = Math.min(l.ups, l.cols * l.rows)
  const cells = Array.from({ length: n }, (_, i) => ({ x: l.x0 + (i % l.cols) * (l.pieceW + l.gutter), y: l.y0 + Math.floor(i / l.cols) * (l.pieceH + l.gutter) }))
  const w = Math.max(l.sheetW, l.sheetH)
  return (
    <div className="card">
      <div className="sh"><span>Sheet — {c.label}</span></div>
      <div className="es-sheet">
        <svg viewBox={`0 0 ${l.sheetW} ${l.sheetH}`} preserveAspectRatio="xMidYMid meet">
          <rect x="0" y="0" width={l.sheetW} height={l.sheetH} fill="#fff" stroke="#9a9a9a" strokeWidth={w / 300} />
          {cells.map((p, i) => <rect key={i} x={p.x} y={p.y} width={l.pieceW} height={l.pieceH} fill="#fde8dc" stroke="#cc4a0c" strokeWidth={w / 500} />)}
        </svg>
        <div className="es-sheet-i">
          <div><b>{l.ups}</b> per sheet{l.manual ? ' (set by hand)' : l.rotated ? ' (turned)' : ''}</div>
          <div>{c.paper}{c.supplier ? ` · ${c.supplier}` : ''}</div>
          <div>{Math.round(c.sheetW)} × {Math.round(c.sheetH)} mm · {c.gsm} GSM</div>
          <div>{c.pieces.toLocaleString('en-IN')} pieces ÷ {l.ups} = <b>{c.netSheets.toLocaleString('en-IN')}</b> sheets</div>
          {c.extraSheets > 0 && <div>+ {c.extraSheets.toLocaleString('en-IN')} make-ready & wastage = <b>{c.sheets.toLocaleString('en-IN')}</b> to print</div>}
          <div>Sheet used: {Math.round(l.utilisation)}%</div>
        </div>
      </div>
    </div>
  )
}

function QuotesTab(props: { quotes: Quote[]; onDelete: (id: string) => void; onOpen: (q: Quote) => void; onCopy: (q: Quote) => void; onPrint: (q: Quote) => void }) {
  const { quotes } = props
  const [find, setFind] = useState('')
  const [month] = useState(() => new Date().getMonth())
  const pick = (q: Quote) => q.outcome.methods.find((m) => m.method === q.chosen)
  const stats = useMemo(() => ({
    n: quotes.length,
    value: quotes.reduce((s, q) => s + (pick(q)?.price.payable ?? 0), 0),
    thisMonth: quotes.filter((q) => new Date(q.at).getMonth() === month).length,
    profit: quotes.reduce((s, q) => s + (pick(q)?.price.profit ?? 0), 0),
  }), [quotes, month])
  const list = quotes.filter((q) => `${q.number} ${q.job.customer} ${q.job.name}`.toLowerCase().includes(find.toLowerCase()))
  return (
    <div className="es-body">
      <div className="es-stats">
        <div><b>{stats.n}</b><span>quotations</span></div>
        <div><b>{stats.thisMonth}</b><span>this month</span></div>
        <div><b>{inr(stats.value)}</b><span>quoted in total</span></div>
        <div><b>{inr(stats.profit)}</b><span>expected profit</span></div>
      </div>
      <div className="es-filters">
        <input className="es-in wide" placeholder="Search by number, customer or job" value={find} onChange={(e) => setFind(e.target.value)} />
        <span className="es-hint">A saved quotation never changes when rates change.</span>
      </div>
      <table className="es-t">
        <thead><tr><th>No.</th><th>Date</th><th>Customer</th><th>Job</th><th>Qty</th><th>Press</th><th>Payable</th><th /></tr></thead>
        <tbody>
          {list.map((q) => (
            <tr key={q.id}>
              <td>{q.number}</td><td>{new Date(q.at).toLocaleDateString('en-IN')}</td><td>{q.job.customer || '—'}</td>
              <td>{PRODUCTS.find((p) => p.id === q.job.product)?.name}{q.job.name ? ` — ${q.job.name}` : ''}</td>
              <td>{q.job.qty.toLocaleString('en-IN')}</td><td>{q.chosen}</td><td><b>{inr(pick(q)?.price.payable ?? 0)}</b></td>
              <td className="es-act2">
                <button className="btn" onClick={() => props.onOpen(q)}>Open as new</button>
                <button className="btn" onClick={() => props.onCopy(q)}>WhatsApp</button>
                <button className="btn" onClick={() => props.onPrint(q)}>Print</button>
                <button className="cv-x" title="Delete" onClick={() => props.onDelete(q.id)}>×</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {!list.length && <div className="es-hint">{quotes.length ? 'No quotation matches.' : 'No saved quotations yet. Make one on the Calculator tab and press Save quotation.'}</div>}
    </div>
  )
}
