// Where pdf.js finds the 14 standard fonts and the CMaps (copied to public/pdfjs by
// scripts/copy-pdfjs-assets.mjs).
export const PDFJS_OPTIONS = {
  standardFontDataUrl: '/pdfjs/standard_fonts/',
  cMapUrl: '/pdfjs/cmaps/',
  cMapPacked: true,
}
