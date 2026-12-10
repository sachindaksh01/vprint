/** Geometry for the Pick tool. Points are PDF points, origin top-left, y down. */
export type Rect = [number, number, number, number]
/** x' = a·x + c·y + e,  y' = b·x + d·y + f  (the engine's image_edit "transform" matrix) */
export type Mat = [number, number, number, number, number, number]
export type Pt = [number, number]

const rad = (d: number) => (d * Math.PI) / 180
export const deg = (r: number) => (r * 180) / Math.PI

export const ident: Mat = [1, 0, 0, 1, 0, 0]
export const apply = (m: Mat, x: number, y: number): Pt => [m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]]

/** Fixes the point (px,py) of a linear map [a,b,c,d]. */
const about = (a: number, b: number, c: number, d: number, px: number, py: number): Mat => [a, b, c, d, px - a * px - c * py, py - b * px - d * py]

/** Clockwise on screen. */
export const rotAbout = (degrees: number, px: number, py: number): Mat => {
  const t = rad(degrees)
  return about(Math.cos(t), Math.sin(t), -Math.sin(t), Math.cos(t), px, py)
}
export const scaleAbout = (sx: number, sy: number, px: number, py: number): Mat => about(sx, 0, 0, sy, px, py)
/** Horizontal skew `h` degrees (shifts x by tan·(y−py)) and vertical skew `v` degrees. */
export const skewAbout = (h: number, v: number, px: number, py: number): Mat => about(1, Math.tan(rad(v)), Math.tan(rad(h)), 1, px, py)
/** Mirror across the line through (px,py) at `angle` degrees (0 = horizontal line → flips top/bottom). */
export const reflectAbout = (angle: number, px: number, py: number): Mat => {
  const t = rad(2 * angle)
  return about(Math.cos(t), Math.sin(t), Math.sin(t), -Math.cos(t), px, py)
}

export const center = (r: Rect): Pt => [(r[0] + r[2]) / 2, (r[1] + r[3]) / 2]
export const corners = (r: Rect): Pt[] => [[r[0], r[1]], [r[2], r[1]], [r[2], r[3]], [r[0], r[3]]]
export const union = (rs: Rect[]): Rect => [Math.min(...rs.map((r) => r[0])), Math.min(...rs.map((r) => r[1])), Math.max(...rs.map((r) => r[2])), Math.max(...rs.map((r) => r[3]))]
export const hits = (r: Rect, x: number, y: number) => x >= r[0] && x <= r[2] && y >= r[1] && y <= r[3]
export const area = (r: Rect) => Math.max(0, r[2] - r[0]) * Math.max(0, r[3] - r[1])

export function inPoly(x: number, y: number, poly: Pt[]): boolean {
  let ins = false
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
    const [xi, yi] = poly[i]
    const [xj, yj] = poly[j]
    if (yi > y !== yj > y && x < ((xj - xi) * (y - yi)) / (yj - yi) + xi) ins = !ins
  }
  return ins
}

/** New box of a Pick-tool resize drag. Corner handles keep the aspect ratio when `lock`; `centre` scales from the middle. */
export function resizeBox(bb: Rect, h: string, dx: number, dy: number, lock: boolean, centre: boolean) {
  const [a, b, c, f] = bb
  const w = Math.max(1e-6, c - a)
  const H = Math.max(1e-6, f - b)
  const e = h.includes('e'), wst = h.includes('w'), s = h.includes('s'), n = h.includes('n')
  const ax = centre ? (a + c) / 2 : e ? a : wst ? c : (a + c) / 2
  const ay = centre ? (b + f) / 2 : s ? b : n ? f : (b + f) / 2
  const k = centre ? 2 : 1
  let sx = 1, sy = 1
  if (e) sx = (w + k * dx) / w
  if (wst) sx = (w - k * dx) / w
  if (s) sy = (H + k * dy) / H
  if (n) sy = (H - k * dy) / H
  if (lock && (e || wst) && (s || n)) {
    const m = Math.max(Math.abs(sx), Math.abs(sy))
    sx = m
    sy = m
  }
  sx = Math.max(0.02, sx)
  sy = Math.max(0.02, sy)
  const box: Rect = [ax + (a - ax) * sx, ay + (b - ay) * sy, ax + (c - ax) * sx, ay + (f - ay) * sy]
  return { box, ax, ay, sx, sy }
}

/** Nearest target to any of `vals` within `th`; returns the shift to apply and the target hit. */
export function snap1(vals: number[], targets: number[], th: number): { d: number; at: number } | null {
  let best: { d: number; at: number } | null = null
  for (const v of vals) for (const t of targets) {
    const d = t - v
    if (Math.abs(d) <= th && (!best || Math.abs(d) < Math.abs(best.d))) best = { d, at: t }
  }
  return best
}
export const gridTargets = (vals: number[], step: number, th: number): number[] => {
  const out: number[] = []
  for (const v of vals) {
    const g = Math.round(v / step) * step
    if (Math.abs(g - v) <= th) out.push(g)
  }
  return out
}
