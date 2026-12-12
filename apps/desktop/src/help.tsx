import { useEffect, useMemo, useState } from 'react'
import { CMDS, CATS, MODULES, cmdsOf, keysOf, useKeyVersion } from './keys'
import './help.css'

/* ───────── the guides: one page per tool, written for the person at the machine ───────── */

interface Guide {
  key: string
  name: string
  /** one line: what the tool is for */
  what: string
  /** when to reach for it */
  when?: string
  steps: string[]
  tips?: string[]
  /** command scope whose shortcuts are listed on the page */
  scope?: string
  /** extra commands listed on the page */
  cmds?: string[]
}

const LAYOUT_TIPS = [
  'Every setting shows its result at once in the preview on the right. Use ‹ › or Page Up / Page Down to step through the sheets.',
  'Global settings (Ctrl+,) holds the rules for every layout tool: resizing pages, page numbers, export file names and die-cutter marks.',
  'Marks (Ctrl+M) adds crop and gap crop marks, fold and perforation marks, registration targets, colour bars, job text, a QR code or barcode, and your logo (picture or PDF) to every sheet.',
  'Presets save the whole set-up — sheet, gaps, marks — so a repeat job is one click next time.',
]

export const GUIDES: Guide[] = [
  {
    key: 'nup', name: 'N-up', scope: 'nup',
    what: 'Repeats one design across the sheet, ready to print and cut.',
    when: 'Visiting cards, labels, stickers, flyers — any job where many copies of the same piece share one sheet.',
    steps: [
      'Press Open PDF (Ctrl+O) or drop the PDF onto the window.',
      'Pick the sheet size under Sheet — or type your own width and height.',
      'Set the bleed of the design and the gap between pieces.',
      'Press Fill sheet — best fit (Ctrl+Enter). Vprint tries both ways round and picks the layout with the most pieces. Or type Rows × Columns yourself.',
      'Check the preview, add marks if the cutter needs them.',
      'Press Export PDF (Ctrl+E). The original file is never changed.',
    ],
    tips: [
      'A two-page PDF is front and back: Vprint lines the backs up for duplex automatically.',
      'Page steps (Ctrl+Shift+P) run before imposing — resize, rotate, crop or add bleed to the pages first.',
      ...LAYOUT_TIPS,
    ],
  },
  {
    key: 'cut', name: 'Cut stack', scope: 'nup',
    what: 'Prints numbered or ordered jobs so that after stacking and one cut every pile is already in page order.',
    when: 'Bill books, numbered tickets, coupons, multi-page forms cut on a guillotine.',
    steps: [
      'Open the PDF (one page per piece, in the order you want them).',
      'Set Rows × Columns for the sheet, or press Fill sheet (Ctrl+Enter).',
      'Export. Print the sheets in order, stack them, cut once — each pile runs 1, 2, 3… by itself.',
    ],
    tips: ['If the page count does not fill the last sheet, the empty places are left blank so piles stay even.', ...LAYOUT_TIPS],
  },
  {
    key: 'book', name: 'Booklet', scope: 'nup',
    what: 'Arranges pages so the folded sheets make a stitched (saddle) or glued (perfect bound) book.',
    steps: [
      'Open the book PDF — any page count works; blanks are added at the end when needed.',
      'Pick how many pages sit on each side of the sheet (4, 8, 16, 32 or 64 per sheet).',
      'Choose the binding: stitched or glued, and the creep for thick books.',
      'Export. The note under the preview says exactly how to fold the sheets.',
    ],
    tips: ['Print one copy first and fold it to check the page order before the full run.', ...LAYOUT_TIPS],
  },
  {
    key: 'side', name: 'Side Binding', scope: 'nup',
    what: 'Every page grows a strip on its binding side, filled in the page’s own colours, for pins or glue.',
    steps: ['Open the book PDF.', 'Pick the binding side, the strip width and how it is filled.', 'Export — one PDF of the bound pages.'],
    tips: LAYOUT_TIPS,
  },
  {
    key: 'dutch', name: 'Dutch cut', scope: 'nup',
    what: 'Packs one design on the sheet the clever way — some pieces turned — for the most pieces per sheet.',
    steps: ['Open the PDF.', 'Type how many copies you need.', 'Export. Dashed lines show every straight cut.'],
    tips: ['Dutch cut keeps every cut straight across the sheet, so it still works on a guillotine.', ...LAYOUT_TIPS],
  },
  {
    key: 'gang', name: 'Gang up', scope: 'nup',
    what: 'Different designs share one sheet, each with its own quantity.',
    when: 'Several small jobs for different customers printed together.',
    steps: [
      'Press + Add design (Ctrl+Shift+O) and pick the PDFs.',
      'Type how many of each you need.',
      'Vprint packs and turns the pieces for you; check the preview.',
      'Export — one sheet with straight cuts.',
    ],
    tips: LAYOUT_TIPS,
  },
  {
    key: 'plate', name: 'Plate', scope: 'nup',
    what: 'Offset imposition for CTP: several jobs on the press sheet, front and back the way the sheet turns.',
    steps: [
      'Add the jobs (+ Add job or Ctrl+O) and set each trim, bleed and quantity.',
      'Pick the press, the sheet, the gripper and side lay.',
      'Choose how the sheet turns: one side, two plates, work & turn or work & tumble.',
      'Export — one plate PDF per side of the plate, with printer’s marks.',
    ],
    tips: ['Auto quantity: type the final quantity of each job and the plate fills in proportion; the run length follows.', ...LAYOUT_TIPS],
  },
  {
    key: 'vdp', name: 'VDP', scope: 'nup',
    what: 'Variable data: numbering, names, QR codes and photos from a table — one record per piece.',
    when: 'Numbered tickets, ID cards, certificates, personalised cards.',
    steps: [
      'Open the design PDF that every piece shares.',
      'Choose the data file (Excel or CSV). The first row must hold the column names.',
      'Add fields: text with {column} or {number}, QR or barcodes, photos. Drag them to their place on the preview.',
      'Set font, size and how long text fits (shrink, wrap or keep size).',
      'Step through the records in the preview to check them.',
      'Export — every record on its own piece, imposed on the sheet.',
    ],
    tips: ['For photos, pick the photo folder; a column can hold the file name of each person’s photo.', 'Switch on “Both sides” to give every record a back.'],
  },
  {
    key: 'check', name: 'Press Check', scope: 'check',
    what: 'Reads the file the way a RIP does and tells you what is not ready for plates.',
    steps: [
      'Press + Open PDF to check (Ctrl+O).',
      'Read the verdict: RGB colours, rich black text, low-resolution pictures, missing fonts, bleed, ink weight, spot colours and transparency.',
      'Tick the repairs you want (black text to the K plate, mirrored bleed).',
      'Press Save repaired copy (Ctrl+Enter). The original stays as it was.',
    ],
    tips: ['Fix what the verdict marks red before printing; yellow items are worth a look, not always a problem.'],
  },
  {
    key: 'die', name: 'Die Cut Studio', scope: 'die',
    what: 'Parametric boxes, tags, sleeves and cards: type the sizes, get a 1:1 dieline.',
    steps: [
      'Pick a template from the library (Ctrl+T shows it again).',
      'Type the sizes — length, width, depth, flaps — in the unit chosen at the top.',
      'Check the 2D dieline, or switch to the 3D fold (Ctrl+3) to see the box closed.',
      'Export PDF (Ctrl+E), SVG (Ctrl+Shift+E) or DXF (Ctrl+Shift+D) at true size, with cut and crease on their own layers.',
      'To print many on one sheet, press + Add to gang sheet (Ctrl+Shift+G), then open the Gang sheet (Ctrl+G).',
    ],
    tips: ['Save project (Ctrl+S) keeps the template and every size, to reopen later (Ctrl+O).', 'Save to My templates puts your own sizes at the top of the library.'],
  },
  {
    key: 'curves', name: 'Curves', scope: 'curves',
    what: 'Turns every font into vector curves and makes files CorelDRAW opens without surprises.',
    when: 'A customer PDF with fonts you do not have, or a Canva / online design that CorelDRAW opens wrongly.',
    steps: [
      'Press + Add PDF (Ctrl+O). The Analysis tab lists fonts, text, pictures, colours and effects.',
      'Choose a mode under Processing: Preserve (Alt+1), Outline all text (Alt+2), Corel compatibility (Alt+3) or Visual master (Alt+4).',
      'Press Process this file and preview (Ctrl+Enter).',
      'Compare: Original, Processed, Side by side (Ctrl+Shift+C) and Difference views show exactly what changed.',
      'Under Export tick the formats — CDR, PDF, EPS, PNG — and press Export (Ctrl+E).',
    ],
    tips: [
      'Outline all text keeps everything else untouched — use it first.',
      'Corel compatibility also turns blend modes, soft masks, mesh gradients and patterns into pictures of just their own area; the rest stays vector.',
      'CDR is written by CorelDRAW itself, so it needs CorelDRAW installed. Save your open CorelDRAW work first.',
      'EPS, print-ready PDF and PDF/X need Ghostscript installed; everything else works without it.',
      'A font that is neither embedded nor installed cannot be outlined — ask the customer for a PDF with fonts embedded.',
    ],
  },
  {
    key: 'est', name: 'Estimate', scope: 'est',
    what: 'Works out what a job costs, whether digital or offset is cheaper, what to charge, and writes the customer quotation.',
    when: 'A customer asks for a price: cards, flyers, letterheads, stickers, booklets, boxes — anything printed.',
    steps: [
      'Open Rates & papers first (Alt+3) and enter your paper prices, press rates, finishing and packaging. Nothing is built in; a rate left at 0 is shown as a warning.',
      'On Calculator (Alt+1) pick the product, quantity and size. The sheet layout and number of sheets are worked out for you; type pieces per sheet to override.',
      'Choose paper GSM, sides and colours, tick finishing and packaging, add other expenses.',
      'Read Digital vs Offset: the recommended press, its reason and how much it saves. Click a column to quote on the other press.',
      'Set the price: multiplier, markup, target margin, fixed price or a price per set. Profit, markup and margin are shown separately.',
      'Save quotation (Ctrl+S), Copy for WhatsApp (Ctrl+Shift+W) or Print / save PDF (Ctrl+P). The customer never sees costs or profit.',
    ],
    tips: [
      'There is no fixed quantity where offset starts: both presses are costed for your quantity and the cheaper suitable one is recommended.',
      'Variable data (every piece different) can only go on the digital press. Spot colours favour offset.',
      'A 2.5× multiplier is a 150% markup, which is a 60% profit margin — they are not the same thing.',
      'Compare quantities costs 100, 500, 1000 … in one go.',
      'Saved quotations are snapshots: changing a rate later does not change them. Open as new copies one back into the calculator.',
    ],
  },
  {
    key: 'pdf', name: 'PDF Tools', scope: 'pdf',
    what: 'The daily PDF surgery: merge, common backs, repeats, odd/even, page order, delete, blanks, rotate, split.',
    steps: [
      'Press + Add PDF files (Ctrl+O) — in job order. Drag them to change the order.',
      'Pick the operation and its options; the preview shows the result at once.',
      'Press the main button (Ctrl+Enter) to save. The originals never change.',
    ],
    tips: [
      'Page ranges: 5,1-3,9-end — or 10-1 for backwards.',
      'Common back: the last file is the back; one page goes behind every front, several pages cycle.',
      'Odd pages first, then even pages, for duplex by hand.',
    ],
  },
  {
    key: 'batch', name: 'Batch', cmds: ['file.batch'],
    what: 'Many PDF files, one preset: each file is imposed on its own with the preset’s layout, page steps and marks.',
    when: 'A folder of customer cards, a day’s worth of jobs, a hundred files that all need the same sheet.',
    steps: [
      'Open File › Batch… (Ctrl+Shift+B).',
      'Pick the preset (save one first under Presets if you have none). Batch works with the layout tools: N-up, Cut stack, Booklet and Dutch cut.',
      'Drop PDFs or a whole folder onto the window, or use Add files… / Add a folder….',
      'Choose where the files go: next to each file, or one folder.',
      'Set the file name: {name}_{preset} by default; {date}, {pages} and {sheets} are also available.',
      'Tick “Check every file first” to find mixed page sizes and pages off the sheet (switch the checks on in Global settings). Choose to skip a file with a problem, or make it and add a note.',
      'Press Run. You can close the window and keep working — the end of the batch is reported in the status line. Stop ends it after the file in hand.',
    ],
    tips: [
      'Your PDFs are only read; a name that is already taken gets a number, nothing is replaced.',
      'A batch that found problems writes “Batch notes <date>.txt” next to the sheets.',
      'Show opens a finished file in its folder.',
    ],
  },
  {
    key: 'hot', name: 'Hot folders', cmds: ['file.hot'],
    what: 'A watched folder that imposes every PDF copied into it, all by itself.',
    when: 'A shared folder on the network where the front desk or designers drop finished files.',
    steps: [
      'Open File › Hot folders… (Ctrl+Shift+H) and press + Add a folder.',
      'Pick the preset for that folder and where the made files go (empty = a Ready folder inside it).',
      'Choose what happens to the original: stays, moves to Done, or is deleted.',
      'Copy a PDF into the folder. When it has stayed unchanged for the waiting time (5 seconds by default) it is imposed — a file that is still being copied is never touched.',
      'A file that cannot be made goes to Failed together with a note that says why. Fix it and copy it in again.',
      'The log at the bottom shows every file; Show opens the result.',
    ],
    tips: [
      'Hot folders work while Vprint is open (it may be minimised). Files that arrived while it was closed are made the next time it starts.',
      'A file is made only once, even when the original stays in the folder.',
      'Folders named Ready, Done and Failed inside a watched folder are never watched.',
      'The Mask (default *.pdf) can be changed, for example job_*.pdf.',
    ],
  },
  {
    key: 'edit', name: 'Editor', scope: 'edit',
    what: 'Change a finished PDF: edit text, add text and pictures, links, header and footer, watermark, organise pages.',
    steps: [
      'Open the PDF (Ctrl+O).',
      'Pick tool (V) selects objects; Edit text (T) changes the words in place.',
      'Add text (Shift+T) or a picture (Shift+I), then drag it into place.',
      'Use Organize pages to move, turn, delete or extract pages.',
      'Save as (Ctrl+S) writes a new PDF.',
    ],
    tips: ['Undo with Ctrl+Z and redo with Ctrl+Y.', 'Ungroup (Ctrl+U) splits artwork so its text and pictures can be picked one by one.', 'Snap to objects is on Alt+Z.'],
  },
]

const START: [string, string[]][] = [
  ['Your first job in four steps', [
    'Pick the tool in the bar under the title — N-up, Booklet, Curves… (Alt + its letter jumps straight there).',
    'Open the PDF (Ctrl+O) or drop it onto the window.',
    'Set the options on the left; the preview on the right follows every change.',
    'Export (Ctrl+E). Vprint always writes a new file and never changes your original.',
  ]],
  ['The screen', [
    'Menu bar — File, Edit, Presets, About and Help.',
    'Unit switch (mm, cm, inch, pt) — every size in every tool follows it.',
    'Tool bar — one button per job. Hover a button to read what it does.',
    'Left side — the settings of the tool, in cards. The ? on a card explains it.',
    'Right side — the live preview. Ctrl or Alt + mouse wheel zooms; Ctrl+0 fits the page.',
  ]],
  ['Good to know', [
    'Your files stay on this computer. Vprint sends nothing anywhere; only “Check for updates” asks GitHub for the newest version number.',
    'Presets save a whole set-up for repeat jobs.',
    'Edit › Customize changes any shortcut key, the size of the screen and the light or dark theme.',
    'Press F1 for this help at any time, Shift+F1 for the guide of the tool you are in.',
  ]],
]

const FAQ: [string, string][] = [
  ['The preview shows wrong letters or empty boxes.', 'The PDF uses a font that is not embedded. The preview substitutes it; the exported file is not affected unless the tool converts text. In Curves, such a font is reported and must be embedded or installed.'],
  ['“Nothing fits — the page is larger than the sheet.”', 'Choose a bigger sheet, lower the bleed or gap, or resize the pages with a page step first.'],
  ['Export is greyed out.', 'Open a PDF first, and clear any red message in the settings — the message says what is missing.'],
  ['CorelDRAW opens the PDF wrongly.', 'Run it through Curves with Corel compatibility. Text becomes curves and only the effects CorelDRAW cannot read become pictures.'],
  ['CDR export says CorelDRAW was not found.', 'CDR files are saved by CorelDRAW itself. Install CorelDRAW, or export PDF or EPS and import that.'],
  ['EPS or PDF/X says Ghostscript is not installed.', 'Install Ghostscript (free) for those outputs, or untick them — every other output works without it.'],
  ['A big file is slow.', 'Vprint works page by page and uses every processor core. Close other heavy programs; Curves shows progress and can be cancelled (Ctrl+.).'],
  ['A shortcut does not work.', 'It may be used by another command. Open Edit › Customize › Shortcut keys, search for it and assign another key.'],
  ['How do I update?', 'About › Check for Updates. Vprint downloads the new setup and installs it over the old one; presets and shortcuts stay.'],
]

/* ───────── dialog ───────── */

type Page = 'start' | 'keys' | 'faq' | string

export function HelpCenter(props: {
  start: Page
  onClose: () => void
  onCustomize: () => void
  onAbout: () => void
  onUpdates: () => void
  onLicense: () => void
  onReport: () => void
  onGo: (tool: string) => void
}) {
  useKeyVersion()
  const first = props.start === 'est' ? 'start' : props.start
  const [page, setPage] = useState<Page>(GUIDES.some((g) => g.key === first) || ['start', 'keys', 'faq'].includes(first) ? first : 'start')
  const [q, setQ] = useState('')
  useEffect(() => {
    const k = (e: KeyboardEvent) => { if (e.key === 'Escape') props.onClose() }
    window.addEventListener('keydown', k)
    return () => window.removeEventListener('keydown', k)
  }, [props])

  const hits = useMemo(() => {
    const s = q.trim().toLowerCase()
    if (!s) return null
    const out: { page: Page; title: string; line: string }[] = []
    for (const g of GUIDES) {
      for (const line of [g.what, g.when ?? '', ...g.steps, ...(g.tips ?? [])]) if (line.toLowerCase().includes(s)) out.push({ page: g.key, title: g.name, line })
    }
    for (const [h, lines] of START) for (const line of lines) if (line.toLowerCase().includes(s)) out.push({ page: 'start', title: h, line })
    for (const [qq, a] of FAQ) if ((qq + a).toLowerCase().includes(s)) out.push({ page: 'faq', title: qq, line: a })
    for (const c of CMDS) if (c.label.toLowerCase().includes(s)) out.push({ page: 'keys', title: 'Shortcut', line: `${c.label} — ${keysOf(c.id).join(', ') || 'no key'}` })
    return out.slice(0, 60)
  }, [q])

  const guide = GUIDES.find((g) => g.key === page)
  const go = (p: Page) => { setPage(p); setQ('') }

  return (
    <>
      <div className="scrim" onClick={props.onClose} />
      <div className="kz-dlg hp-dlg" role="dialog" aria-label="Vprint Help">
        <div className="kz-head"><b>Vprint Help</b><button className="kz-x" onClick={props.onClose} aria-label="Close">✕</button></div>
        <div className="hp-body">
          <nav className="hp-nav">
            <input className="kz-in" placeholder="Search help…" value={q} onChange={(e) => setQ(e.target.value)} autoFocus />
            <button className={page === 'start' && !hits ? 'on' : ''} onClick={() => go('start')}>Getting started</button>
            <div className="hp-grp">Step-by-step guides</div>
            {GUIDES.map((g) => <button key={g.key} className={page === g.key && !hits ? 'on' : ''} onClick={() => go(g.key)}>{g.name}</button>)}
            <div className="hp-grp">Reference</div>
            <button className={page === 'keys' && !hits ? 'on' : ''} onClick={() => go('keys')}>Keyboard shortcuts</button>
            <button className={page === 'faq' && !hits ? 'on' : ''} onClick={() => go('faq')}>Problems and answers</button>
            <div className="hp-grp">Vprint</div>
            <button onClick={props.onAbout}>About Vprint</button>
            <button onClick={props.onUpdates}>Check for updates</button>
            <button onClick={props.onLicense}>License information</button>
            <button onClick={props.onReport}>Report a problem</button>
          </nav>
          <main className="hp-main">
            {hits ? (
              <>
                <h3>Search: “{q.trim()}”</h3>
                {!hits.length && <p className="ab-small">Nothing found. Try a shorter word.</p>}
                {hits.map((h, i) => (
                  <button key={i} className="hp-hit" onClick={() => go(h.page)}><b>{h.title}</b><span>{h.line}</span></button>
                ))}
              </>
            ) : page === 'start' ? (
              <>
                <h3>Getting started</h3>
                <p className="hp-lead">Vprint prepares PDF files for printing: imposition, checks, variable data, die lines, fonts to curves and everyday PDF work — all on this computer.</p>
                {START.map(([h, lines], i) => (
                  <section key={h}>
                    <h4>{h}</h4>
                    {i === 0 ? <ol>{lines.map((l) => <li key={l}>{l}</li>)}</ol> : <ul>{lines.map((l) => <li key={l}>{l}</li>)}</ul>}
                  </section>
                ))}
                <h4>The tools</h4>
                <div className="hp-cards">
                  {GUIDES.map((g) => (
                    <button key={g.key} className="hp-card" onClick={() => go(g.key)}><b>{g.name}</b><span>{g.what}</span></button>
                  ))}
                </div>
              </>
            ) : page === 'keys' ? (
              <>
                <h3>Keyboard shortcuts</h3>
                <p className="hp-lead">Tool shortcuts work while that tool is on screen, so the same key can do the main job of each tool — Ctrl+Enter runs it, Ctrl+O opens, Ctrl+E exports.</p>
                <button className="kz-btn" onClick={props.onCustomize}>Change shortcut keys…</button>
                <div className="hp-keys">
                  {CATS.map((c) => (
                    <section key={c}>
                      <h4>{c}</h4>
                      {CMDS.filter((x) => x.cat === c).map((x) => <div className="hp-k" key={x.id}><span>{x.label}</span><Keys id={x.id} /></div>)}
                    </section>
                  ))}
                </div>
              </>
            ) : page === 'faq' ? (
              <>
                <h3>Problems and answers</h3>
                {FAQ.map(([qq, a]) => <details key={qq} className="hp-faq"><summary>{qq}</summary><p>{a}</p></details>)}
                <p className="ab-small">Still stuck? <button className="ab-link" onClick={props.onReport}>Report a problem</button> — say what you did, what you expected and attach the PDF if you can.</p>
              </>
            ) : guide ? (
              <GuidePage g={guide} onGo={() => { props.onGo(guide.key); props.onClose() }} />
            ) : null}
          </main>
        </div>
        <div className="kz-end">
          <button className="kz-btn" onClick={props.onCustomize}>Customize shortcuts…</button>
          <span style={{ flex: 1 }} />
          <button className="kz-btn primary" onClick={props.onClose}>Close</button>
        </div>
      </div>
    </>
  )
}

function Keys(props: { id: string }) {
  const k = keysOf(props.id)
  return <em className="hp-kk">{k.length ? k.map((x) => <kbd key={x}>{x}</kbd>) : '—'}</em>
}

function GuidePage(props: { g: Guide; onGo: () => void }) {
  const { g } = props
  const mod = MODULES.find((m) => m[0] === g.key)
  const tool = g.scope ? cmdsOf(g.scope) : (g.cmds ?? []).map((id) => CMDS.find((c) => c.id === id)!).filter(Boolean)
  const general = ['file.open', 'file.export', 'view.fit', 'view.nextPage', 'help.guide']
  return (
    <>
      <div className="hp-title">
        <h3>{g.name}</h3>
        <button className="kz-btn primary" onClick={props.onGo}>Open {g.name}{mod?.[2] ? ` (${mod[2]})` : g.cmds?.[0] ? ` (${keysOf(g.cmds[0])[0] ?? ''})` : ''}</button>
      </div>
      <p className="hp-lead">{g.what}</p>
      {g.when && <p><b>Use it for:</b> {g.when}</p>}
      <h4>Step by step</h4>
      <ol className="hp-steps">{g.steps.map((s) => <li key={s}>{s}</li>)}</ol>
      {g.tips && g.tips.length > 0 && (
        <>
          <h4>Tips</h4>
          <ul>{g.tips.map((t) => <li key={t}>{t}</li>)}</ul>
        </>
      )}
      <h4>Shortcut keys</h4>
      <div className="hp-keys one">
        {tool.map((c) => <div className="hp-k" key={c.id}><span>{c.label}</span><Keys id={c.id} /></div>)}
        {general.filter((id) => !tool.some((c) => keysOf(c.id).some((k) => keysOf(id).includes(k)))).map((id) => {
          const c = CMDS.find((x) => x.id === id)!
          return <div className="hp-k" key={id}><span>{c.label}</span><Keys id={id} /></div>
        })}
      </div>
    </>
  )
}
