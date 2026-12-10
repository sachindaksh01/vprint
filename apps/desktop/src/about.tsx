import { useEffect, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import licenseText from './legal/LICENSE.txt?raw'
import noticeText from './legal/NOTICE.txt?raw'
import thirdPartyText from './legal/THIRD_PARTY_NOTICES.txt?raw'

export const REPO = 'sachindaksh01/unikit'
const REPO_URL = `https://github.com/${REPO}`
const FALLBACK_VERSION = '0.1.0'

export async function appVersion(): Promise<string> {
  try {
    const { getVersion } = await import('@tauri-apps/api/app')
    return await getVersion()
  } catch {
    return FALLBACK_VERSION
  }
}

const openUrl = (url: string, tell: (t: string) => void) => invoke('open_url', { url }).catch((e) => tell(String(e)))

/* ───────── update check ───────── */

export type UpdateResult =
  | { state: 'new'; current: string; latest: string; notes: string; url: string; date: string }
  | { state: 'current'; current: string; latest: string; url: string; date: string }
  | { state: 'none'; current: string }
  | { state: 'error'; current: string; message: string }

const nums = (v: string) => v.replace(/^[^\d]*/, '').split(/[.+-]/).slice(0, 3).map((x) => parseInt(x, 10) || 0)
export const isNewer = (latest: string, current: string) => {
  const a = nums(latest)
  const b = nums(current)
  for (let i = 0; i < 3; i++) if ((a[i] ?? 0) !== (b[i] ?? 0)) return (a[i] ?? 0) > (b[i] ?? 0)
  return false
}

/** Asks GitHub for the newest published release. Nothing about the user or the files is sent. */
export async function checkForUpdate(): Promise<UpdateResult> {
  const current = await appVersion()
  try {
    const r = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, { headers: { Accept: 'application/vnd.github+json' } })
    if (r.status === 404) return { state: 'none', current }
    if (!r.ok) return { state: 'error', current, message: r.status === 403 ? 'GitHub is limiting requests right now — try again in a few minutes.' : `GitHub answered ${r.status}.` }
    const j = (await r.json()) as { tag_name?: string; body?: string; html_url?: string; published_at?: string }
    const latest = (j.tag_name ?? '').replace(/^v/i, '')
    const date = j.published_at ? new Date(j.published_at).toLocaleDateString() : ''
    const url = j.html_url ?? `${REPO_URL}/releases`
    if (latest && isNewer(latest, current)) return { state: 'new', current, latest, notes: (j.body ?? '').trim(), url, date }
    return { state: 'current', current, latest: latest || current, url, date }
  } catch {
    return { state: 'error', current, message: 'Could not reach GitHub. Check the internet connection and try again.' }
  }
}

const AUTO = 'unikit.updateAuto'
const LAST = 'unikit.updateLast'
export const autoCheckOn = () => localStorage.getItem(AUTO) === '1'
export const setAutoCheck = (v: boolean) => localStorage.setItem(AUTO, v ? '1' : '0')
export const lastChecked = () => localStorage.getItem(LAST)
export const markChecked = () => localStorage.setItem(LAST, new Date().toISOString())

/* ───────── dialogs ───────── */

function Shell(props: { title: string; onClose: () => void; width?: number; children: React.ReactNode; foot?: React.ReactNode }) {
  useEffect(() => {
    const k = (e: KeyboardEvent) => { if (e.key === 'Escape') props.onClose() }
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])
  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="kz-dlg ab-dlg" style={{ width: props.width ?? 520, height: 'auto', maxHeight: 'calc(100vh - 40px)' }} role="dialog" aria-label={props.title}>
        <div className="kz-head"><b>{props.title}</b><button className="kz-x" onClick={props.onClose} aria-label="Close">✕</button></div>
        <div className="ab-body">{props.children}</div>
        <div className="kz-end">{props.foot ?? <button className="kz-btn primary" onClick={props.onClose}>OK</button>}</div>
      </div>
    </>
  )
}

export function AboutDialog(props: { onClose: () => void; onUpdates: () => void; onLicense: () => void; tell: (t: string) => void }) {
  const [ver, setVer] = useState(FALLBACK_VERSION)
  const [engine, setEngine] = useState<string>('checking…')
  useEffect(() => {
    void appVersion().then(setVer)
    invoke<{ available: boolean }>('editor_status').then((s) => setEngine(s.available ? 'PdfCraft — installed' : 'PdfCraft — not installed')).catch(() => setEngine('unknown'))
  }, [])
  const info = `Vprint ${ver}\n${navigator.userAgent}\nEditor engine: ${engine}\nScreen: ${window.screen.width}×${window.screen.height} @ ${window.devicePixelRatio}x`
  return (
    <Shell title="About Vprint" onClose={props.onClose} width={500}
      foot={<><button className="kz-btn" onClick={props.onLicense}>License information</button><button className="kz-btn" onClick={props.onUpdates}>Check for updates</button><span style={{ flex: 1 }} /><button className="kz-btn primary" onClick={props.onClose}>OK</button></>}>
      <div className="ab-hero">
        <svg viewBox="0 0 24 24" width={56} height={56}><circle cx="12" cy="12" r="11" fill="#f26b1d" /><path d="M7 15c1-5 4-8 9-8-1 5-4 8-9 8z" fill="#fff" /></svg>
        <div>
          <div className="ab-name">Vprint</div>
          <div className="ab-ver">Version {ver}</div>
          <div className="ab-tag">Imposition and prepress tools for print shops</div>
        </div>
      </div>
      <dl className="ab-dl">
        <dt>PDF core</dt><dd>unikit-pdf (Rust) — impose, steps, VDP, marks</dd>
        <dt>Editor engine</dt><dd>{engine}</dd>
        <dt>Licence</dt><dd>Apache License 2.0 — free to use, no activation or serial number</dd>
        <dt>Source code</dt><dd><button className="ab-link" onClick={() => void openUrl(REPO_URL, props.tell)}>github.com/{REPO}</button></dd>
        <dt>Platform</dt><dd>{navigator.platform} · {window.screen.width}×{window.screen.height}</dd>
      </dl>
      <p className="ab-small">Vprint is a re-creation of Printji, which was released under the Apache License 2.0. Printji and Vprint names and logos belong to their owners; see License information for notices of everything Vprint is built on.</p>
      <button className="kz-btn" onClick={() => { void navigator.clipboard?.writeText(info).then(() => props.tell('System information copied.')) }}>Copy system information</button>
    </Shell>
  )
}

export function UpdateDialog(props: { onClose: () => void; tell: (t: string) => void }) {
  const [res, setRes] = useState<UpdateResult | null>(null)
  const [auto, setAuto] = useState(autoCheckOn())
  const [busy, setBusy] = useState(false)
  const run = async () => {
    setBusy(true)
    setRes(null)
    const r = await checkForUpdate()
    if (r.state !== 'error') markChecked()
    setRes(r)
    setBusy(false)
  }
  useEffect(() => { void run() }, [])
  const last = lastChecked()
  return (
    <Shell title="Check for updates" onClose={props.onClose} width={520}
      foot={<><button className="kz-btn" disabled={busy} onClick={() => void run()}>Check again</button><span style={{ flex: 1 }} />{res?.state === 'new' && <button className="kz-btn primary" onClick={() => void openUrl(res.url, props.tell)}>Download v{res.latest}</button>}<button className="kz-btn" onClick={props.onClose}>Close</button></>}>
      {busy && <div className="ab-status">Checking for the newest version…</div>}
      {res?.state === 'new' && (
        <>
          <div className="ab-status good">A new version is available</div>
          <p>You have <b>{res.current}</b> — the newest is <b>{res.latest}</b>{res.date ? ` (${res.date})` : ''}.</p>
          {res.notes && <pre className="ab-notes">{res.notes}</pre>}
          <p className="ab-small">“Download” opens the release page. Install the new setup file over the old one; your presets and shortcuts stay.</p>
        </>
      )}
      {res?.state === 'current' && (
        <>
          <div className="ab-status good">You are up to date</div>
          <p>Vprint <b>{res.current}</b> is the newest version{res.date ? ` (published ${res.date})` : ''}.</p>
        </>
      )}
      {res?.state === 'none' && (
        <>
          <div className="ab-status good">You are up to date</div>
          <p>Vprint <b>{res.current}</b> — no newer release has been published yet.</p>
        </>
      )}
      {res?.state === 'error' && (
        <>
          <div className="ab-status bad">Could not check</div>
          <p>{res.message}</p>
        </>
      )}
      <hr className="ab-hr" />
      <label className="kz-chk"><input type="checkbox" checked={auto} onChange={(e) => { setAuto(e.target.checked); setAutoCheck(e.target.checked) }} />Check for updates when Vprint starts</label>
      <p className="ab-small">The check only asks GitHub for the newest release number. No files, names or settings are sent.{last ? ` Last checked: ${new Date(last).toLocaleString()}.` : ''}</p>
    </Shell>
  )
}

const PARTS: [string, string, string][] = [
  ['Vprint', 'Apache-2.0', REPO_URL],
  ['PdfCraft — the Editor’s PDF engine', 'MIT OR Apache-2.0', 'https://github.com/storytold/pdfcraft'],
  ['Lucide icons', 'ISC', ''],
  ['PDF.js (page previews)', 'Apache-2.0', ''],
  ['Tauri', 'MIT OR Apache-2.0', ''],
  ['React', 'MIT', ''],
  ['lopdf, image, rustybuzz, ttf-parser, qrcode, calamine, csv, chrono', 'MIT / Apache-2.0', ''],
]

export function LicenseDialog(props: { onClose: () => void; tell: (t: string) => void }) {
  const [tab, setTab] = useState<'lic' | 'parts' | 'notices'>('lic')
  return (
    <Shell title="License information" onClose={props.onClose} width={680}>
      <div className="kz-tabs">
        <button className={tab === 'lic' ? 'on' : ''} onClick={() => setTab('lic')}>Vprint licence</button>
        <button className={tab === 'parts' ? 'on' : ''} onClick={() => setTab('parts')}>Built on</button>
        <button className={tab === 'notices' ? 'on' : ''} onClick={() => setTab('notices')}>Notices</button>
      </div>
      {tab === 'lic' && (
        <>
          <p><b>Vprint is free software under the Apache License, Version 2.0.</b> You may use it, change it and share it, also commercially, as long as you keep the licence and notices. There is no serial number, activation or time limit.</p>
          <pre className="ab-notes tall">{licenseText}</pre>
        </>
      )}
      {tab === 'parts' && (
        <table className="ab-tbl">
          <tbody>
            {PARTS.map(([n, l, u]) => (
              <tr key={n}><td>{n}</td><td>{l}</td><td>{u && <button className="ab-link" onClick={() => void openUrl(u, props.tell)}>Open</button>}</td></tr>
            ))}
          </tbody>
        </table>
      )}
      {tab === 'notices' && <pre className="ab-notes tall">{`${noticeText.trim()}\n\n────────────────────────────────\n\n${thirdPartyText.trim()}`}</pre>}
    </Shell>
  )
}

export function openReport(tell: (t: string) => void) {
  void openUrl(`${REPO_URL}/issues/new`, tell)
}

const GUIDE: [string, string][] = [
  ['N-up', 'Open a PDF, pick the sheet size, and Vprint fills the sheet with copies of the design.'],
  ['Cut stack', 'Prints so that, after stacking and cutting, every pile stays in page order.'],
  ['Booklet', 'Arranges pages so the folded sheets make a stitched or glued book.'],
  ['VDP', 'Variable data: numbering, names and pictures from a table, one record per piece.'],
  ['PDF Tools', 'Merge, reverse, rotate, split, delete or add blank pages, with a live preview.'],
  ['Editor', 'Click text to change it, add text, pictures, links, header, footer and watermark.'],
]

export function HelpDialog(props: { onClose: () => void; onKeys: () => void }) {
  return (
    <Shell title="How to use Vprint" onClose={props.onClose} width={600}
      foot={<><button className="kz-btn" onClick={props.onKeys}>Keyboard shortcuts…</button><span style={{ flex: 1 }} /><button className="kz-btn primary" onClick={props.onClose}>OK</button></>}>
      <div className="ab-help">
        <h5>Start</h5>
        <ul>
          <li><b>Open PDF</b> (Ctrl+O) — or drop a PDF onto the window.</li>
          <li>Choose a module in the bar under the title: each one is a different job.</li>
          <li><b>Export PDF</b> (Ctrl+E) writes the finished sheets; your original is never changed.</li>
          <li>Ctrl or Alt + mouse wheel zooms any preview.</li>
        </ul>
        <h5>The modules</h5>
        <ul>{GUIDE.map(([n, t]) => <li key={n}><b>{n}</b> — {t}</li>)}</ul>
        <h5>Make it yours</h5>
        <ul><li><b>Edit › Customize…</b> changes every shortcut key, the size of the screen and the colour theme.</li></ul>
      </div>
    </Shell>
  )
}
