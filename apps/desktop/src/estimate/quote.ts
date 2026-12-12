// The customer's quotation. It is built only from the job's specification and the selling price:
// no paper rate, machine cost, wastage or profit ever reaches it.

import { PRODUCTS, inr, type Company, type Job, type MethodOut, type Rates } from './types'

const esc = (s: string) => s.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c] ?? c)
const n = (v: number) => (Math.round(v * 100) / 100).toString()

export function specs(job: Job, m: MethodOut, rates: Rates): [string, string][] {
  const prod = PRODUCTS.find((p) => p.id === job.product)?.name ?? 'Custom product'
  const rows: [string, string][] = [['Product', job.name ? `${prod} — ${job.name}` : prod], ['Size', `${n(job.widthMm)} × ${n(job.heightMm)} mm`]]
  if (job.product === 'booklet') rows.push(['Pages', `${job.pages} pages${job.selfCover ? ' (self cover)' : ` — cover ${job.coverGsm} GSM`}`])
  const paper = m.comps[0]
  rows.push(['Paper', `${job.gsm} GSM${job.finish ? ` ${job.finish}` : ''}${paper ? ` (${paper.paper})` : ''}`])
  const col = job.colours <= 1 ? 'black & white' : job.colours === 4 ? 'full colour (CMYK)' : `${job.colours} colours`
  rows.push(['Printing', `${job.sides === 2 ? 'Both sides' : 'Single side'}, ${col}${job.variable ? ', variable data' : ''}`])
  const fin = job.finishing.map((p) => {
    const op = rates.finishing.find((o) => o.id === p.op)
    if (!op) return ''
    return op.perSide ? `${op.name} (${p.sides === 2 ? 'both sides' : 'one side'})` : op.name
  }).filter(Boolean)
  if (fin.length) rows.push(['Finishing', fin.join(', ')])
  const pack = job.packaging.map((id) => rates.packaging.find((k) => k.id === id)?.name).filter(Boolean)
  if (pack.length) rows.push(['Packaging', pack.join(', ')])
  rows.push(['Quantity', job.perSet > 1 ? `${job.qty.toLocaleString('en-IN')} pieces (${Math.ceil(job.qty / job.perSet).toLocaleString('en-IN')} sets of ${job.perSet})` : `${job.qty.toLocaleString('en-IN')} pieces`])
  return rows
}

export function whatsapp(job: Job, m: MethodOut, rates: Rates, co: Company, number: string): string {
  const p = m.price
  const L: string[] = [`*${co.name}*`, `Quotation ${number} · ${new Date().toLocaleDateString('en-IN')}`]
  if (job.customer) L.push(`For: ${job.customer}`)
  L.push('')
  for (const [k, v] of specs(job, m, rates)) L.push(`*${k}:* ${v}`)
  L.push('')
  if (job.perSet > 1) L.push(`Price per set: ${inr(p.perSet)}`)
  L.push(`Amount: ${inr(p.price)}`)
  if (p.gstPct > 0) L.push(`GST ${n(p.gstPct)}%: ${inr(p.gst)}`)
  if (p.shipping > 0) L.push(`Shipping: ${inr(p.shipping)}`)
  L.push(`*Payable: ${inr(p.payable)}*`)
  if (co.validDays > 0) L.push(`Valid for ${co.validDays} days`)
  if (co.terms.trim()) L.push('', '_Terms_', ...co.terms.trim().split('\n').map((t) => `• ${t.trim()}`))
  if (co.phone) L.push('', co.phone)
  return L.join('\n')
}

export function quoteHtml(job: Job, m: MethodOut, rates: Rates, co: Company, number: string): string {
  const p = m.price
  const row = (k: string, v: string, cls = '') => `<tr class="${cls}"><td>${esc(k)}</td><td class="r">${esc(v)}</td></tr>`
  const sp = specs(job, m, rates).map(([k, v]) => `<tr><th>${esc(k)}</th><td>${esc(v)}</td></tr>`).join('')
  const tot = [
    job.perSet > 1 ? row('Price per set', inr(p.perSet)) : '',
    row('Amount', inr(p.price)),
    p.gstPct > 0 ? row(`GST ${n(p.gstPct)}%`, inr(p.gst)) : '',
    p.shipping > 0 ? row('Shipping', inr(p.shipping)) : '',
    row('Payable', inr(p.payable), 'grand'),
  ].join('')
  const terms = co.terms.trim().split('\n').filter(Boolean).map((t) => `<li>${esc(t.trim())}</li>`).join('')
  return `<!doctype html><html><head><meta charset="utf-8"><title>Quotation ${esc(number)}</title><style>
@page{size:A4;margin:16mm}*{box-sizing:border-box}body{font:13px/1.5 'Segoe UI',Arial,sans-serif;color:#1d1d1f;margin:0}
.top{display:flex;justify-content:space-between;align-items:flex-start;border-bottom:3px solid #cc4a0c;padding-bottom:10px;margin-bottom:16px}
h1{margin:0;font-size:22px}.sub{color:#555;font-size:12px;white-space:pre-line}.q{text-align:right}.q b{font-size:18px;color:#cc4a0c}
table{width:100%;border-collapse:collapse;margin:8px 0 16px}th,td{padding:7px 9px;border-bottom:1px solid #e3ddd2;text-align:left;vertical-align:top}th{width:28%;color:#555;font-weight:600;background:#faf6ef}
.r{text-align:right}.grand td{font-weight:700;font-size:15px;border-top:2px solid #1d1d1f;border-bottom:0}.tot{width:55%;margin-left:auto}
h2{font-size:13px;margin:18px 0 4px;color:#cc4a0c;text-transform:uppercase;letter-spacing:.05em}ul{margin:4px 0 0 18px;padding:0;color:#444}.foot{margin-top:24px;color:#777;font-size:11px}
</style></head><body>
<div class="top"><div><h1>${esc(co.name)}</h1><div class="sub">${esc([co.address, co.phone, co.gstNo ? `GSTIN ${co.gstNo}` : ''].filter(Boolean).join('\n'))}</div></div>
<div class="q"><b>QUOTATION</b><div>No. ${esc(number)}</div><div>${new Date().toLocaleDateString('en-IN')}</div>${co.validDays > 0 ? `<div>Valid ${co.validDays} days</div>` : ''}${job.customer ? `<div><b style="font-size:13px;color:#1d1d1f">${esc(job.customer)}</b></div>` : ''}</div></div>
<h2>Specification</h2><table>${sp}</table>
<table class="tot">${tot}</table>
${terms ? `<h2>Terms &amp; conditions</h2><ul>${terms}</ul>` : ''}
<div class="foot">Thank you for your enquiry.</div></body></html>`
}

/** opens the system print dialog (which also saves a PDF) for a finished quotation */
export function printHtml(html: string) {
  const f = document.createElement('iframe')
  f.style.cssText = 'position:fixed;right:0;bottom:0;width:0;height:0;border:0'
  document.body.appendChild(f)
  const d = f.contentDocument
  if (!d) return
  d.open()
  d.write(html)
  d.close()
  setTimeout(() => {
    f.contentWindow?.focus()
    f.contentWindow?.print()
    setTimeout(() => f.remove(), 60000)
  }, 250)
}
