// Copies pdf.js's standard fonts and character maps into public/pdfjs so previews draw
// non-embedded fonts (Helvetica, Times, …) and CJK text correctly. Runs before dev and build.
import { cpSync, existsSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const src = join(root, 'node_modules', 'pdfjs-dist')
for (const d of ['standard_fonts', 'cmaps']) {
  const from = join(src, d)
  if (existsSync(from)) cpSync(from, join(root, 'public', 'pdfjs', d), { recursive: true })
}
