import { useEffect, useMemo, useState } from 'react'
import { useCommands } from './keys'
import { invoke } from '@tauri-apps/api/core'
import { open, save } from '@tauri-apps/plugin-dialog'
import { Card, Check, Expander, Num } from './ui'

interface Finding { level: 'stop' | 'check' | 'ok'; what: string; where: string; fix: string }
interface Facts {
  n: number; wMm: number; hMm: number; bleedMm: number; edgeMm: number; empty: boolean; read: boolean
  rgbOps: number; rgbBlackText: number; kText: number; richText: number; richFine: number
  rgbImages: number; rgbShadings: number; rgbGroups: number; blend: number
  spots: string[]; tacMax: number; tacOver: number; images: { dpi: number; cs: string }[]; fontsMissing: string[]
}
interface Report { pages: Facts[]; findings: Finding[]; stop: number; check: number; verdict: string; encrypted: boolean; tac: number }

const TONE = { stop: '#c93438', check: '#c88600', ok: '#1e8e3e' } as const
const MARK = { stop: '✕', check: '!', ok: '✓' } as const
const FIX_LABEL: Record<string, string> = { k: 'Black text → K only', rich: 'Black text → K only', bleed: 'Add bleed' }

export function PressCheckView(props: { flash: (t: string) => void }) {
  const { flash } = props
  const [path, setPath] = useState('')
  const [report, setReport] = useState<Report | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [tac, setTac] = useState(300)
  const [doK, setDoK] = useState(true)
  const [doBleed, setDoBleed] = useState(true)
  const [bleedMm, setBleedMm] = useState(3)

  const name = path.split(/[\\/]/).pop() ?? ''

  useEffect(() => {
    if (!path) return
    let dead = false
    setBusy(true)
    const t = setTimeout(async () => {
      try {
        const r = await invoke<Report>('press_check', { path, tac })
        if (!dead) { setReport(r); setError('') }
      } catch (e) {
        if (!dead) { setReport(null); setError(String(e)) }
      } finally {
        if (!dead) setBusy(false)
      }
    }, 200)
    return () => { dead = true; clearTimeout(t) }
  }, [path, tac])

  const pick = async () => {
    const p = await open({ multiple: false, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (typeof p === 'string') setPath(p)
  }

  const fixes = useMemo(() => {
    const f = report?.findings ?? []
    return { k: f.some((x) => x.fix === 'k' || x.fix === 'rich'), bleed: f.some((x) => x.fix === 'bleed') }
  }, [report])
  const willFix = (fixes.k && doK) || (fixes.bleed && doBleed)

  const repair = async () => {
    const base = name.replace(/\.pdf$/i, '')
    const out = await save({ defaultPath: `${base}_pressready.pdf`, filters: [{ name: 'PDF', extensions: ['pdf'] }] })
    if (!out) return
    setBusy(true)
    try {
      const r = await invoke<{ pages: number; textChanged: number; bleedPages: number }>('press_fix', {
        path,
        outputPath: out,
        opts: { blackToK: fixes.k && doK, bleedMm: fixes.bleed && doBleed ? bleedMm : 0 },
      })
      const bits = []
      if (r.textChanged) bits.push(`${r.textChanged} text place(s) on K`)
      if (r.bleedPages) bits.push(`bleed on ${r.bleedPages} page(s)`)
      flash(`Saved ${out.split(/[\\/]/).pop()} — ${bits.join(', ')}. Checking the new file…`)
      setPath(out)
    } catch (e) {
      flash(String(e))
      setBusy(false)
    }
  }

  const worstDpi = (p: Facts) => (p.images.length ? Math.min(...p.images.map((i) => i.dpi)) : 0)

  useCommands({
    'check.open': () => { void pick() },
    'check.repair': () => { if (!busy && report && willFix) void repair() },
  }, 1)

  return (
    <div className="main pdftools">
      <div className="left">
        <Card title="File" help="The PDF to check. It is only read — never changed.">
          <button className="btn tall wide" onClick={pick}>{path ? 'Open another PDF…' : '+ Open PDF to check'}</button>
          <div className="hint" style={{ marginTop: 6, wordBreak: 'break-all' }}>{path ? `${name} · ${report?.pages.length ?? '…'} page(s)` : 'Nothing opened yet.'}</div>
        </Card>

        <Card title="Ink limit" help="Total ink — C + M + Y + K — above this sets off and dries slowly. Coated sheetfed is usually 300 %, uncoated 260 %.">
          <div className="lbl">Heaviest total ink (%)</div>
          <Num int value={tac} min={150} max={400} onChange={setTac} />
        </Card>

        <Card title="Repairs" help="Written to a new file. Your original is never overwritten.">
          <Check on={fixes.k && doK} onChange={setDoK}>Black text and fine lines → K only</Check>
          <div className="hint" style={{ margin: '0 0 8px 24px' }}>{fixes.k ? 'RGB and four-ink black go to the K plate; all other colours stay.' : 'Nothing to fix here.'}</div>
          <Check on={fixes.bleed && doBleed} onChange={setDoBleed}>Add bleed</Check>
          <div style={{ margin: '4px 0 6px 24px', opacity: fixes.bleed ? 1 : 0.5 }}>
            <div className="lbl">Bleed (mm)</div>
            <Num value={bleedMm} min={1} max={10} step={0.5} onChange={setBleedMm} />
            <div className="hint" style={{ marginTop: 4 }}>The edge of every page is mirrored outward; the old page becomes the TrimBox.</div>
          </div>
          <div className="hint" style={{ marginTop: 6 }}>RGB → CMYK needs the press colour profile and is not done here — ask the designer or the RIP.</div>
        </Card>

        <button className="btn primary tall wide" disabled={busy || !report || !willFix} onClick={repair}>{busy ? 'Working…' : 'Save repaired copy…'}</button>
      </div>

      <div className="right">
        <div className="canvas empty-bg" style={{ overflow: 'auto', display: 'block', position: 'relative' }}>
          {!path ? (
            <div style={{ minHeight: '100%', display: 'grid', placeItems: 'center', padding: 24, boxSizing: 'border-box' }}>
              <div className="welcome" style={{ margin: 0 }}>
                <div className="whead">
                  <div className="wtile"><svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#fff" strokeWidth="1.7"><path d="M12 3l8 3v6c0 4.5-3.2 7.8-8 9-4.8-1.2-8-4.5-8-9V6z" /><path d="M8.5 12l2.5 2.5 4.5-5" /></svg></div>
                  <div>
                    <div className="wt1">Press Check — is the file ready for plates?</div>
                    <div className="wt2">Colours, black, pictures, fonts, bleed and ink weight — read the way a RIP reads them.</div>
                  </div>
                </div>
                <div className="wdrop" onClick={pick}>
                  <svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="#c2410c" strokeWidth="1.5" strokeLinejoin="round"><path d="M6 3h8l5 5v13H6z" /><path d="M14 3v5h5" /></svg>
                  <div className="dt">Open the PDF you are about to send to plates</div>
                  <button className="wopen" onClick={(e) => { e.stopPropagation(); void pick() }}>+ Open PDF</button>
                </div>
                <div className="wsteps">
                  {['Open the PDF', 'Read what is not press-ready', 'Fix black text and bleed, save a new copy'].map((t, i) => <div key={t} className="wstep"><span>{i + 1}</span>{t}</div>)}
                </div>
              </div>
            </div>
          ) : (
            <div style={{ width: '100%', padding: 16, boxSizing: 'border-box', maxWidth: 900 }}>
              {error && <div style={{ color: '#b42318', padding: 12 }}>{error}</div>}
              {!report && !error && <div className="hint">Reading {name}…</div>}
              {report && (
                <>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 14, padding: '14px 16px', borderRadius: 10, background: '#fff', border: `1.5px solid ${report.stop ? TONE.stop : report.check ? TONE.check : TONE.ok}`, marginBottom: 12 }}>
                    <div style={{ width: 38, height: 38, borderRadius: 19, color: '#fff', display: 'grid', placeItems: 'center', fontSize: 20, fontWeight: 700, background: report.stop ? TONE.stop : report.check ? TONE.check : TONE.ok }}>
                      {report.stop ? '✕' : report.check ? '!' : '✓'}
                    </div>
                    <div>
                      <div style={{ fontSize: 18, fontWeight: 700 }}>{report.verdict}</div>
                      <div className="hint">{name} · {report.pages.length} page(s) · ink limit {report.tac.toFixed(0)} %{busy ? ' · checking…' : ''}</div>
                    </div>
                  </div>

                  {report.findings.map((f, i) => (
                    <div key={i} style={{ display: 'flex', gap: 12, padding: '10px 12px', background: '#fff', border: '1px solid #e4e7ec', borderLeft: `4px solid ${TONE[f.level]}`, borderRadius: 8, marginBottom: 8 }}>
                      <span style={{ color: TONE[f.level], fontWeight: 700, width: 16, textAlign: 'center' }}>{MARK[f.level]}</span>
                      <div style={{ flex: 1, minWidth: 0 }}>
                        <div style={{ fontWeight: 600 }}>{f.what}</div>
                        {f.where && <div className="hint" style={{ marginTop: 2 }}>{f.where}</div>}
                      </div>
                      {f.fix && <span style={{ alignSelf: 'center', fontSize: 11, color: '#c2410c', border: '1px solid #f3c9b3', borderRadius: 10, padding: '2px 8px', whiteSpace: 'nowrap' }}>Can fix: {FIX_LABEL[f.fix]}</span>}
                    </div>
                  ))}

                  <div style={{ marginTop: 14 }}>
                    <Expander title="Page by page">
                      <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 12 }}>
                        <thead>
                          <tr style={{ textAlign: 'left', color: '#6e6e73' }}>
                            {['Page', 'Size (mm)', 'Bleed', 'Ink to edge', 'Lowest dpi', 'RGB', 'Spots', 'Max ink'].map((h) => <th key={h} style={{ padding: '4px 8px', fontWeight: 600 }}>{h}</th>)}
                          </tr>
                        </thead>
                        <tbody>
                          {report.pages.map((p) => (
                            <tr key={p.n} style={{ borderTop: '1px solid #eceef2' }}>
                              <td style={{ padding: '4px 8px' }}>{p.n}</td>
                              <td style={{ padding: '4px 8px' }}>{p.wMm} × {p.hMm}</td>
                              <td style={{ padding: '4px 8px' }}>{p.bleedMm > 0 ? `${p.bleedMm} mm` : '—'}</td>
                              <td style={{ padding: '4px 8px' }}>{p.empty ? 'blank' : `${p.edgeMm.toFixed(1)} mm`}</td>
                              <td style={{ padding: '4px 8px', color: worstDpi(p) && worstDpi(p) < 150 ? TONE.stop : undefined }}>{worstDpi(p) ? Math.round(worstDpi(p)) : '—'}</td>
                              <td style={{ padding: '4px 8px' }}>{p.rgbOps + p.rgbImages + p.rgbShadings || '—'}</td>
                              <td style={{ padding: '4px 8px' }}>{p.spots.join(', ') || '—'}</td>
                              <td style={{ padding: '4px 8px', color: p.tacOver ? TONE.check : undefined }}>{p.tacMax ? `${p.tacMax.toFixed(0)} %` : '—'}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </Expander>
                  </div>
                </>
              )}
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
