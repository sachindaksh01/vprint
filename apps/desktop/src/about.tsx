import { useEffect, useState } from 'react'
import { invoke } from '@tauri-apps/api/core'
import licenseText from './legal/LICENSE.txt?raw'
import noticeText from './legal/NOTICE.txt?raw'
import thirdPartyText from './legal/THIRD_PARTY_NOTICES.txt?raw'
import pdfiumText from '../src-tauri/binaries/PDFIUM-LICENSE.txt?raw'
import './help.css'

export const REPO = 'sachindaksh01/vprint'
const REPO_URL = `https://github.com/${REPO}`
const FALLBACK_VERSION = '0.2.4'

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
/** One version's entry of changelog.json */
export interface Rel { version: string; date: string; notes: string[] }
export type UpdateResult =
  | { state: 'new'; current: string; latest: string; releases: Rel[]; url: string; asset: Asset | null }
  | { state: 'current'; current: string; latest: string; releases: Rel[]; url: string }
  | { state: 'none'; current: string }
  | { state: 'error'; current: string; message: string }

const nums = (v: string) => v.replace(/^[^\d]*/, '').split(/[.+-]/).slice(0, 3).map((x) => parseInt(x, 10) || 0)
export const isNewer = (latest: string, current: string) => {
  const a = nums(latest)
  const b = nums(current)
  for (let i = 0; i < 3; i++) if ((a[i] ?? 0) !== (b[i] ?? 0)) return (a[i] ?? 0) > (b[i] ?? 0)
  return false
}

/** The setup of a version has a fixed name; its checksum sits beside it. */
const assetOf = (version: string): Asset => {
  const name = `Vprint_${version}_x64-setup.exe`
  const url = `${REPO_URL}/releases/download/v${version}/${name}`
  return { name, url, size: 0, sha: `${url}.sha256` }
}

/** One small file (changelog.json on the main branch): the newest version and the notes of every version. */
async function fetchChangelog(): Promise<Rel[]> {
  const ctl = new AbortController()
  const timer = setTimeout(() => ctl.abort(), 8000)
  try {
    const r = await fetch(`https://raw.githubusercontent.com/${REPO}/main/changelog.json?t=${Date.now()}`, { cache: 'no-store', signal: ctl.signal })
    if (!r.ok) throw new Error(String(r.status))
    const j = (await r.json()) as { releases?: Rel[] }
    const list = (j.releases ?? []).filter((x) => x.version && Array.isArray(x.notes))
    if (!list.length) throw new Error('empty')
    return list.sort((x, y) => (isNewer(x.version, y.version) ? -1 : isNewer(y.version, x.version) ? 1 : 0))
  } finally {
    clearTimeout(timer)
  }
}

/** Asks GitHub for the newest version. Nothing about the user or the files is sent. */
export async function checkForUpdate(): Promise<UpdateResult> {
  const current = await appVersion()
  const url = `${REPO_URL}/releases/latest`
  try {
    const releases = await fetchChangelog()
    const latest = releases[0].version
    return isNewer(latest, current) ? { state: 'new', current, latest, releases, url, asset: assetOf(latest) } : { state: 'current', current, latest, releases, url }
  } catch { /* the release pages instead */ }
  try {
    const l = await invoke<{ tag: string; date: string; notes: string; url: string; asset: Asset | null } | null>('update_latest')
    if (!l) return { state: 'none', current }
    const latest = l.tag.replace(/^v/i, '')
    const releases = [{ version: latest, date: l.date.slice(0, 10), notes: l.notes.split('\n').map((x) => x.replace(/^•\s*/, '')).filter(Boolean) }]
    return isNewer(latest, current) ? { state: 'new', current, latest, releases, url: l.url, asset: l.asset } : { state: 'current', current, latest, releases, url: l.url }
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
  const [dl, setDl] = useState<{ done: number; total: number; path: string | null; err: string; installing: boolean } | null>(null)
  const run = async () => {
    setBusy(true)
    setDl(null)
    const r = await checkForUpdate()
    if (r.state !== 'error') markChecked()
    setRes(r)
    setBusy(false)
  }
  useEffect(() => { void run() }, [])
  /** The setup runs without any window and Vprint starts again by itself (update_install closes this app). */
  const install = async (path: string) => {
    setDl((d) => (d ? { ...d, path, err: '', installing: true } : d))
    try {
      await invoke('update_install', { path })
    } catch (e) {
      setDl((d) => (d ? { ...d, err: String(e), installing: false } : d))
    }
  }
  /** One click: download, check the checksum, install, restart. */
  const update = async (a: Asset) => {
    setDl({ done: 0, total: a.size, path: null, err: '', installing: false })
    const { listen } = await import('@tauri-apps/api/event')
    const off = await listen<{ done: number; total: number }>('update-progress', (e) => setDl((d) => (d ? { ...d, done: e.payload.done, total: e.payload.total || d.total } : d)))
    let path: string
    try {
      path = await invoke<string>('update_download', { url: a.url, shaUrl: a.sha, name: a.name })
    } catch (e) {
      off()
      setDl((d) => ({ done: d?.done ?? 0, total: d?.total ?? a.size, path: null, err: String(e), installing: false }))
      return
    }
    off()
    await install(path)
  }
  const last = lastChecked()
  const asset = res?.state === 'new' ? res.asset : null
  const working = !!dl && !dl.err
  const pct = dl && dl.total ? Math.min(100, Math.round((dl.done / dl.total) * 100)) : 0
  const releases = res && (res.state === 'new' || res.state === 'current') ? res.releases : []
  return (
    <Shell title="Updates" onClose={props.onClose} width={560}
      foot={<>
        <span className="ab-small" style={{ alignSelf: 'center' }}>{busy ? 'Checking…' : last ? `Last checked ${new Date(last).toLocaleString()}.` : ''}</span>
        <span style={{ flex: 1 }} />
        <button className="kz-btn" disabled={busy || working} onClick={() => void run()}>Check again</button>
        {res?.state === 'new' && !asset && <button className="kz-btn primary" onClick={() => void openUrl(res.url, props.tell)}>Open the release page</button>}
        {asset && !dl && <button className="kz-btn primary" onClick={() => void update(asset)}>Update now</button>}
        {dl?.err && asset && <button className="kz-btn primary" onClick={() => void (dl.path ? install(dl.path) : update(asset))}>Try again</button>}
        <button className="kz-btn" disabled={working} onClick={props.onClose}>Close</button>
      </>}>
      <div className="ab-small" style={{ marginTop: -6 }}>You are on version {res?.current ?? '…'}</div>
      {busy && !res && <div className="ab-box">Checking for the newest version…</div>}
      {res?.state === 'new' && <div className="ab-box new">Version {res.latest} is available.</div>}
      {res?.state === 'new' && !dl && asset && <div className="ab-small">“Update now” downloads it and installs it by itself — Vprint closes and opens again in a moment. Save any open work first.</div>}
      {(res?.state === 'current' || res?.state === 'none') && <div className="ab-box ok">You’re up to date (version {res.current}).</div>}
      {res?.state === 'error' && <div className="ab-box bad">Could not check — {res.message}</div>}
      {dl && !dl.installing && !dl.err && (
        <>
          <div className="ab-bar"><div style={{ width: `${pct}%` }} /></div>
          <p className="ab-small">Downloading… {mb(dl.done)}{dl.total ? ` of ${mb(dl.total)} (${pct} %)` : ''}</p>
        </>
      )}
      {dl?.installing && <div className="ab-box new">Installing version {res?.state === 'new' ? res.latest : ''} — Vprint will open again by itself in a few seconds…</div>}
      {dl?.err && <p className="ab-status bad" style={{ fontSize: 13 }}>{dl.err}</p>}
      {releases.length > 0 && (
        <>
          <h5 className="ab-wn">What’s new</h5>
          <div className="ab-rels">
            {releases.map((r, i) => (
              <div className="ab-rel" key={r.version}>
                <div className="ab-relh">
                  <b>Version {r.version}</b><span>· {r.date}</span>
                  {i === 0 && <em className="ab-chip">latest</em>}
                  {r.version === res?.current && <em className="ab-chip you">installed</em>}
                </div>
                <ul>{r.notes.map((n) => <li key={n}>{n}</li>)}</ul>
              </div>
            ))}
          </div>
        </>
      )}
      <hr className="ab-hr" />
      <label className="kz-chk"><input type="checkbox" checked={auto} onChange={(e) => { setAuto(e.target.checked); setAutoCheck(e.target.checked) }} />Check for updates when Vprint starts (once a day)</label>
      <p className="ab-small">The check only reads the list of versions from GitHub. No files, names or settings are sent.</p>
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
