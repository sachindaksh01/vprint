// 3D folding preview. Built only from the dieline's panel tree: every panel turns about its hinge
// (an axis in the flat sheet) by `angle × fold`, on top of its parent's turn. Nothing is a
// picture — change a size and the folded box changes with it.

import type { Dieline, P } from './types'

type V3 = [number, number, number]
interface Xf { r: number[]; t: V3 } // p → r·p + t  (r is 3×3 row-major)

const ID: Xf = { r: [1, 0, 0, 0, 1, 0, 0, 0, 1], t: [0, 0, 0] }

const mulR = (a: number[], b: number[]) => {
  const o = new Array(9).fill(0)
  for (let i = 0; i < 3; i++) for (let j = 0; j < 3; j++) for (let k = 0; k < 3; k++) o[i * 3 + j] += a[i * 3 + k] * b[k * 3 + j]
  return o
}
const mulV = (r: number[], v: V3): V3 => [r[0] * v[0] + r[1] * v[1] + r[2] * v[2], r[3] * v[0] + r[4] * v[1] + r[5] * v[2], r[6] * v[0] + r[7] * v[1] + r[8] * v[2]]
const add = (a: V3, b: V3): V3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]]
const sub = (a: V3, b: V3): V3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]]
const dot = (a: V3, b: V3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
const norm = (a: V3): V3 => {
  const l = Math.hypot(a[0], a[1], a[2]) || 1
  return [a[0] / l, a[1] / l, a[2] / l]
}

/** Rotation by `th` about unit axis `u` (Rodrigues). */
function axisRot(u: V3, th: number): number[] {
  const [x, y, z] = u
  const c = Math.cos(th), s = Math.sin(th), k = 1 - c
  return [c + x * x * k, x * y * k - z * s, x * z * k + y * s, y * x * k + z * s, c + y * y * k, y * z * k - x * s, z * x * k - y * s, z * y * k + x * s, c + z * z * k]
}

const compose = (a: Xf, b: Xf): Xf => ({ r: mulR(a.r, b.r), t: add(mulV(a.r, b.t), a.t) })
const apply = (x: Xf, p: V3): V3 => add(mulV(x.r, p), x.t)

export interface Face {
  pts: V3[]
  printed: V3 // normal of the printed side
  glue: boolean
  name: string
}

/**
 * Folds the panels. `fold` = 0 flat … 1 fully folded. Hinges are oriented with the panel on
 * their left in y-down sheet coordinates, so turning by −angle carries every panel away from
 * the viewer: the printed side ends up outside.
 */
export function foldFaces(d: Dieline, fold: number): Face[] {
  const xf: Xf[] = []
  const world = (i: number): Xf => {
    if (xf[i]) return xf[i]
    const p = d.panels[i]
    let w = ID
    if (p.parent != null && p.hinge) {
      const [a, b] = p.hinge
      const a3: V3 = [a[0], a[1], 0]
      const u = norm([b[0] - a[0], b[1] - a[1], 0])
      const r = axisRot(u, (-p.angle * Math.PI / 180) * (d.fold3d ? fold : 0))
      const local: Xf = { r, t: sub(a3, mulV(r, a3)) }
      w = compose(world(p.parent), local)
    }
    xf[i] = w
    return w
  }
  return d.panels.map((p, i) => {
    const w = world(i)
    return {
      pts: p.poly.map((q: P) => apply(w, [q[0], q[1], 0])),
      printed: mulV(w.r, [0, 0, -1]),
      glue: p.glue,
      name: p.name,
    }
  })
}

export interface Camera {
  yaw: number // degrees
  pitch: number
  zoom: number
}

export interface PaintOpts {
  paper: string // printed side
  inside: string
  edge: string
}

function shade(hex: string, k: number) {
  const n = parseInt(hex.slice(1), 16)
  const c = [(n >> 16) & 255, (n >> 8) & 255, n & 255].map((v) => Math.max(0, Math.min(255, Math.round(v * k))))
  return `rgb(${c[0]},${c[1]},${c[2]})`
}

/** Draws the folded faces into a 2D canvas: orbit camera, perspective, painter's order, Lambert shading. */
export function paint(cv: HTMLCanvasElement, faces: Face[], cam: Camera, o: PaintOpts) {
  const g = cv.getContext('2d')
  if (!g) return
  const W = cv.width, H = cv.height
  g.clearRect(0, 0, W, H)
  if (!faces.length) return
  // centre and size of the folded object
  const all = faces.flatMap((f) => f.pts)
  const lo: V3 = [Infinity, Infinity, Infinity], hi: V3 = [-Infinity, -Infinity, -Infinity]
  for (const p of all) for (let i = 0; i < 3; i++) { lo[i] = Math.min(lo[i], p[i]); hi[i] = Math.max(hi[i], p[i]) }
  const c: V3 = [(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2]
  const size = Math.max(hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2], 1)
  // camera: sheet y-down / z-into-screen → turn so the box stands up, then orbit
  const yaw = (cam.yaw * Math.PI) / 180, pitch = (cam.pitch * Math.PI) / 180
  const ry = axisRot([0, 1, 0], yaw), rx = axisRot([1, 0, 0], pitch)
  const view = mulR(rx, ry)
  const dist = size * 2.6
  const f = (Math.min(W, H) * 0.95 * cam.zoom * dist) / (size * 1.9)
  const toCam = (p: V3): V3 => {
    const q = mulV(view, sub(p, c))
    return [q[0], q[1], q[2] + dist]
  }
  const proj = (q: V3): [number, number] => [W / 2 + (q[0] * f) / q[2], H / 2 + (q[1] * f) / q[2]]
  const light = norm([-0.4, -0.7, -1])
  const drawn = faces.map((fc) => {
    const q = fc.pts.map(toCam)
    const depth = q.reduce((s, v) => s + v[2], 0) / q.length
    const n = mulV(view, fc.printed)
    // the camera looks along +z: a face shows its printed side when that normal points back at it
    const centre = q.reduce((s, v) => add(s, v), [0, 0, 0] as V3).map((v) => v / q.length) as V3
    const printedShows = dot(n, centre) < 0
    const lit = Math.abs(dot(n, light))
    return { q, depth, printedShows, lit, glue: fc.glue }
  })
  drawn.sort((a, b) => b.depth - a.depth)
  g.lineJoin = 'round'
  for (const d of drawn) {
    if (d.q.some((v) => v[2] <= 1)) continue
    g.beginPath()
    d.q.forEach((v, i) => {
      const [x, y] = proj(v)
      if (i) g.lineTo(x, y)
      else g.moveTo(x, y)
    })
    g.closePath()
    const base = d.glue && !d.printedShows ? '#c9c6bd' : d.printedShows ? o.paper : o.inside
    g.fillStyle = shade(base, 0.62 + 0.38 * d.lit)
    g.fill()
    g.strokeStyle = o.edge
    g.lineWidth = 1
    g.stroke()
  }
}
