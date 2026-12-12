import { useEffect, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import licenseText from './legal/LICENSE.txt?raw'
import noticeText from './legal/NOTICE.txt?raw'
import thirdPartyText from './legal/THIRD_PARTY_NOTICES.txt?raw'
import pdfiumText from '../src-tauri/binaries/PDFIUM-LICENSE.txt?raw'
import './help.css'

export const REPO = 'sachindaksh01/vprint'
const REPO_URL = `https://github.com/${REPO}`
const FALLBACK_VERSION = '0.2.2'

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

export interface Asset { name: string; url: string; size: number; sha: string | null }
export type UpdateResult =
  | { state: 'new'; current: string; latest: string; notes: string; url: string; date: string; asset: Asset | null }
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

interface GhAsset { name: string; browser_download_url: string; size: number }
/** the Windows setup of a release, with the checksum file published beside it */
const pickSetup = (assets: GhAsset[]): Asset | null => {
  const setup = assets.find((a) => /setup\.exe$/i.test(a.name) && /x64|win/i.test(a.name)) ?? assets.find((a) => /setup\.exe$/i.test(a.name)) ?? assets.find((a) => /\.msi$/i.test(a.name))
  if (!setup) return null
  const sha = assets.find((a) => a.name.toLowerCase() === `${setup.name.toLowerCase()}.sha256`)
  return { name: setup.name, url: setup.browser_download_url, size: setup.size, sha: sha?.browser_download_url ?? null }
}

/** Asks GitHub for the newest published release. Nothing about the user or the files is sent. */
export async function checkForUpdate(): Promise<UpdateResult> {
  const current = await appVersion()
  // the release pages first (no request limit), the REST API only if that fails
  try {
    const l = await invoke<{ tag: string; date: string; notes: string; url: string; asset: Asset | null } | null>('update_latest')
    if (!l) return { state: 'none', current }
    const latest = l.tag.replace(/^v/i, '')
    const date = l.date ? new Date(l.date).toLocaleDateString() : ''
    if (isNewer(latest, current)) return { state: 'new', current, latest, notes: l.notes, url: l.url, date, asset: l.asset }
    return { state: 'current', current, latest, url: l.url, date }
  } catch { /* fall through to the API */ }
  try {
    const r = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, { headers: { Accept: 'application/vnd.github+json' } })
    if (r.status === 404) return { state: 'none', current }
    if (!r.ok) return { state: 'error', current, message: r.status === 403 ? 'GitHub is limiting requests right now — try again in a few minutes.' : `GitHub answered ${r.status}.` }
    const j = (await r.json()) as { tag_name?: string; body?: string; html_url?: string; published_at?: string; assets?: GhAsset[] }
    const latest = (j.tag_name ?? '').replace(/^v/i, '')
    const date = j.published_at ? new Date(j.published_at).toLocaleDateString() : ''
    const url = j.html_url ?? `${REPO_URL}/releases`
    if (latest && isNewer(latest, current)) return { state: 'new', current, latest, notes: (j.body ?? '').trim(), url, date, asset: pickSetup(j.assets ?? []) }
    return { state: 'current', current, latest: latest || current, url, date }
  } catch {
    return { state: 'error', current, message: 'Could not reach GitHub. Check the internet connection and try again.' }
  }
}

const AUTO = 'unikit.updateAuto'
const LAST = 'unikit.updateLast'
/** on unless the user switched it off */
export const autoCheckOn = () => localStorage.getItem(AUTO) !== '0'
export const setAutoCheck = (v: boolean) => localStorage.setItem(AUTO, v ? '1' : '0')
export const lastChecked = () => localStorage.getItem(LAST)
export const markChecked = () => localStorage.setItem(LAST, new Date().toISOString())
/** the start-up check runs at most once a day */
export const dueForCheck = () => {
  const l = lastChecked()
  return !l || Date.now() - new Date(l).getTime() > 20 * 3600 * 1000
}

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

const FEATURES = [
  'N-up, Cut stack, Booklet, Side Binding',
  'Dutch cut and Gang up — most pieces per sheet',
  'Plate — offset imposition for CTP',
  'VDP — numbering, QR, barcodes, photos',
  'Press Check — RIP-style preflight and repair',
  'Die Cut Studio — 1:1 dielines, 3D fold',
  'Curves — fonts to curves, Corel-safe files',
  'PDF Tools and the PDF Editor',
]

export function AboutDialog(props: { onClose: () => void; onUpdates: () => void; onLicense: () => void; tell: (t: string) => void }) {
  const [ver, setVer] = useState(FALLBACK_VERSION)
  const [engine, setEngine] = useState<string>('checking…')
  const [render, setRender] = useState<string>('checking…')
  useEffect(() => {
    void appVersion().then(setVer)
    invoke<{ available: boolean }>('editor_status').then((s) => setEngine(s.available ? 'PdfCraft — ready' : 'PdfCraft — not installed')).catch(() => setEngine('unknown'))
    invoke<{ pdfium: string | null }>('curves_tools').then((t) => setRender(t.pdfium ? t.pdfium : 'PDFium — not loaded')).catch(() => setRender('unknown'))
  }, [])
  const info = `Vprint ${ver}\n${navigator.userAgent}\nRender engine: ${render}\nEditor engine: ${engine}\nScreen: ${window.screen.width}×${window.screen.height} @ ${window.devicePixelRatio}x`
  return (
    <Shell title="About Vprint" onClose={props.onClose} width={560}
      foot={<><button className="kz-btn" onClick={props.onLicense}>License information</button><button className="kz-btn" onClick={props.onUpdates}>Check for updates</button><span style={{ flex: 1 }} /><button className="kz-btn primary" onClick={props.onClose}>OK</button></>}>
      <div className="ab-hero">
        <svg viewBox="0 0 24 24" width={56} height={56}><circle cx="12" cy="12" r="11" fill="#f26b1d" /><path d="M7 15c1-5 4-8 9-8-1 5-4 8-9 8z" fill="#fff" /></svg>
        <div>
          <div className="ab-name">Vprint</div>
          <div className="ab-ver">Version {ver}</div>
          <div className="ab-tag">Prepress and imposition for print shops</div>
        </div>
      </div>
      <p>Vprint takes a customer’s PDF to a print-ready sheet: it lays pages out for cutting and binding, checks them the way a RIP does, adds variable data, draws die lines and turns fonts into curves — fast, on this computer, without sending your files anywhere.</p>
      <ul className="ab-feat">{FEATURES.map((f) => <li key={f}>{f}</li>)}</ul>
      <dl className="ab-dl">
        <dt>Made for</dt><dd>Offset and digital print shops, designers and DTP operators</dd>
        <dt>PDF core</dt><dd>unikit-pdf and unikit-convert, written in Rust</dd>
        <dt>Render engine</dt><dd>{render}</dd>
        <dt>Editor engine</dt><dd>{engine}</dd>
        <dt>Privacy</dt><dd>Files never leave this computer. The update check only asks GitHub for the newest version number.</dd>
        <dt>Licence</dt><dd>Apache License 2.0 — free, also for commercial work; no serial number or activation</dd>
        <dt>Source code</dt><dd><button className="ab-link" onClick={() => void openUrl(REPO_URL, props.tell)}>github.com/{REPO}</button></dd>
        <dt>Support</dt><dd><button className="ab-link" onClick={() => openReport(props.tell)}>Report a problem or ask for a feature</button></dd>
      </dl>
      <p className="ab-small">Vprint is a re-creation of Printji, which was released under the Apache License 2.0. Product names and logos belong to their owners; License information lists everything Vprint is built on. © 2026 the Vprint contributors.</p>
      <button className="kz-btn" onClick={() => { void navigator.clipboard?.writeText(info).then(() => props.tell('System information copied — paste it into your problem report.')) }}>Copy system information</button>
    </Shell>
  )
}

const mb = (n: number) => `${(n / 1048576).toFixed(1)} MB`

export function UpdateDialog(props: { onClose: () => void; tell: (t: string) => void }) {
  const [res, setRes] = useState<UpdateResult | null>(null)
  const [auto, setAuto] = useState(autoCheckOn())
  const [busy, setBusy] = useState(false)
  const [dl, setDl] = useState<{ done: number; total: number; path: string | null; err: string } | null>(null)
  const run = async () => {
    setBusy(true)
    setRes(null)
    setDl(null)
    const r = await checkForUpdate()
    if (r.state !== 'error') markChecked()
    setRes(r)
    setBusy(false)
  }
  useEffect(() => { void run() }, [])
  const download = async (a: Asset) => {
    setDl({ done: 0, total: a.size, path: null, err: '' })
    const { listen } = await import('@tauri-apps/api/event')
    const off = await listen<{ done: number; total: number }>('update-progress', (e) => setDl((d) => (d ? { ...d, done: e.payload.done, total: e.payload.total || d.total } : d)))
    try {
      const path = await invoke<string>('update_download', { url: a.url, shaUrl: a.sha, name: a.name })
      setDl((d) => ({ done: d?.total ?? a.size, total: d?.total ?? a.size, path, err: '' }))
    } catch (e) {
      setDl((d) => ({ done: d?.done ?? 0, total: d?.total ?? a.size, path: null, err: String(e) }))
    } finally {
      off()
    }
  }
  const install = (path: string) => invoke('update_install', { path }).catch((e) => setDl((d) => (d ? { ...d, err: String(e) } : d)))
  const last = lastChecked()
  const asset = res?.state === 'new' ? res.asset : null
  const pct = dl && dl.total ? Math.min(100, Math.round((dl.done / dl.total) * 100)) : 0
  return (
    <Shell title="Check for updates" onClose={props.onClose} width={540}
      foot={<>
        <button className="kz-btn" disabled={busy || (!!dl && !dl.path && !dl.err)} onClick={() => void run()}>Check again</button>
        <span style={{ flex: 1 }} />
        {res?.state === 'new' && !asset && <button className="kz-btn primary" onClick={() => void openUrl(res.url, props.tell)}>Open the release page</button>}
        {asset && !dl && <button className="kz-btn primary" onClick={() => void download(asset)}>Download and install</button>}
        {dl?.path && <button className="kz-btn primary" onClick={() => void install(dl.path!)}>Install now and restart</button>}
        {dl?.err && asset && <button className="kz-btn primary" onClick={() => void download(asset)}>Try again</button>}
        <button className="kz-btn" onClick={props.onClose}>{dl?.path ? 'Later' : 'Close'}</button>
      </>}>
      {busy && <div className="ab-status">Checking for the newest version…</div>}
      {res?.state === 'new' && (
        <>
          <div className="ab-status good">A new version is available</div>
          <p>You have <b>{res.current}</b> — the newest is <b>{res.latest}</b>{res.date ? ` (${res.date})` : ''}.</p>
          {res.notes && <pre className="ab-notes">{res.notes}</pre>}
          {asset && !dl && <p className="ab-small">Setup file {asset.name}, {mb(asset.size)}.{asset.sha ? ' It is checked against the published SHA-256 before it is used.' : ''}</p>}
          {dl && !dl.path && !dl.err && (
            <>
              <div className="ab-bar"><div style={{ width: `${pct}%` }} /></div>
              <p className="ab-small">Downloading… {mb(dl.done)}{dl.total ? ` of ${mb(dl.total)} (${pct} %)` : ''}</p>
            </>
          )}
          {dl?.path && <p><b>Ready to install.</b> Vprint will close and the setup will start; your presets, shortcuts and settings stay. Save open work first.</p>}
          {dl?.err && <p className="ab-status bad" style={{ fontSize: 13 }}>{dl.err}</p>}
          {!asset && <p className="ab-small">This release has no Windows setup file attached. The release page has the download.</p>}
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
      <label className="kz-chk"><input type="checkbox" checked={auto} onChange={(e) => { setAuto(e.target.checked); setAutoCheck(e.target.checked) }} />Check for updates when Vprint starts (once a day)</label>
      <p className="ab-small">The check only asks GitHub for the newest release. No files, names or settings are sent.{last ? ` Last checked: ${new Date(last).toLocaleString()}.` : ''}</p>
    </Shell>
  )
}

const PARTS: [string, string, string][] = [
  ['Vprint', 'Apache-2.0', REPO_URL],
  ['PDFium — page rendering, previews, comparisons', 'BSD-3-Clause (and the licences of its parts)', 'https://pdfium.googlesource.com/pdfium/'],
  ['pdfium-binaries — the PDFium build shipped with Vprint', 'MIT', 'https://github.com/bblanchon/pdfium-binaries'],
  ['pdfium-render — Rust binding to PDFium', 'MIT OR Apache-2.0', 'https://github.com/ajrcarey/pdfium-render'],
  ['PdfCraft — the Editor’s PDF engine', 'MIT OR Apache-2.0', 'https://github.com/storytold/pdfcraft'],
  ['PDF.js — previews in the app', 'Apache-2.0', 'https://github.com/mozilla/pdf.js'],
  ['Tauri — the application shell', 'MIT OR Apache-2.0', 'https://github.com/tauri-apps/tauri'],
  ['React', 'MIT', 'https://github.com/facebook/react'],
  ['lopdf — reading and writing PDF', 'MIT', 'https://github.com/J-F-Liu/lopdf'],
  ['ttf-parser, rustybuzz — fonts and text shaping', 'MIT OR Apache-2.0', ''],
  ['image, flate2, sha2, ureq, serde', 'MIT OR Apache-2.0', ''],
  ['qrcode, calamine, csv, chrono', 'MIT / Apache-2.0', ''],
  ['Lucide icons', 'ISC', ''],
]

export function LicenseDialog(props: { onClose: () => void; tell: (t: string) => void }) {
  const [tab, setTab] = useState<'short' | 'lic' | 'parts' | 'notices' | 'pdfium'>('short')
  return (
    <Shell title="License information" onClose={props.onClose} width={720}>
      <div className="kz-tabs">
        <button className={tab === 'short' ? 'on' : ''} onClick={() => setTab('short')}>In short</button>
        <button className={tab === 'lic' ? 'on' : ''} onClick={() => setTab('lic')}>Vprint licence</button>
        <button className={tab === 'parts' ? 'on' : ''} onClick={() => setTab('parts')}>Built on</button>
        <button className={tab === 'notices' ? 'on' : ''} onClick={() => setTab('notices')}>Notices</button>
        <button className={tab === 'pdfium' ? 'on' : ''} onClick={() => setTab('pdfium')}>PDFium licences</button>
      </div>
      {tab === 'short' && (
        <div className="ab-help">
          <p><b>Vprint is free software under the Apache License, Version 2.0.</b> There is no serial number, activation, time limit or watermark.</p>
          <h5>You may</h5>
          <ul>
            <li>use Vprint on any number of computers, at home or in a business, for paid work;</li>
            <li>copy it and give it to others;</li>
            <li>change it and share your changed version.</li>
          </ul>
          <h5>When you share it</h5>
          <ul>
            <li>keep the licence and the notices with it;</li>
            <li>say which files you changed;</li>
            <li>do not use the names or logos of the authors to promote your version.</li>
          </ul>
          <h5>No warranty</h5>
          <ul><li>Vprint is given “as is”. Always check a proof before a print run.</li></ul>
          <p className="ab-small">Your files are yours: Vprint adds nothing to them and claims nothing over them. Parts that Vprint is built on keep their own licences — see “Built on”.</p>
        </div>
      )}
      {tab === 'lic' && <pre className="ab-notes tall">{licenseText}</pre>}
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
      {tab === 'pdfium' && <pre className="ab-notes tall">{pdfiumText}</pre>}
    </Shell>
  )
}

export function openReport(tell: (t: string) => void) {
  void openUrl(`${REPO_URL}/issues/new`, tell)
}
