//! The dieline model. A template does not draw cut and crease lines by hand: it lays down
//! *panels* (closed polygons) and says which panel hangs off which, on which hinge edge, and how
//! far that hinge folds when the box is closed. `Draft::finish` then works the lines out:
//!
//! * every panel edge is split wherever another panel's corner touches it;
//! * an edge that lies on a hinge is a **crease**, every other edge is a **cut**;
//! * edges that only one panel owns make the outline, which is grown by the bleed.
//!
//! The same fold tree drives the 3D preview, so the flat sheet and the folded box can never
//! disagree.

use std::collections::BTreeMap;

use serde::{Deserialize, Serialize};

use crate::geom::{self, P};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize, PartialOrd, Ord)]
#[serde(rename_all = "lowercase")]
pub enum Kind {
    Cut,
    Crease,
    Perf,
    Glue,
    Bleed,
    Guide,
}

impl Kind {
    pub const ALL: [Kind; 6] = [Kind::Bleed, Kind::Glue, Kind::Guide, Kind::Crease, Kind::Perf, Kind::Cut];
    pub fn name(self) -> &'static str {
        match self {
            Kind::Cut => "Cut",
            Kind::Crease => "Crease",
            Kind::Perf => "Perforation",
            Kind::Glue => "Glue",
            Kind::Bleed => "Bleed",
            Kind::Guide => "Guides",
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Line {
    pub kind: Kind,
    pub pts: Vec<P>,
    pub closed: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Panel {
    pub name: String,
    pub poly: Vec<P>,
    pub parent: Option<usize>,
    /// hinge edge, oriented so the panel lies to the left of a→b (y-down)
    pub hinge: Option<[P; 2]>,
    /// fold angle in degrees when the piece is closed; positive folds toward the viewer
    pub angle: f64,
    pub glue: bool,
    pub piece: usize,
    /// the crease the panel hangs on when it is not straight (pillow ends); empty = straight
    #[serde(default)]
    pub hinge_path: Vec<P>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Dim {
    pub a: P,
    pub b: P,
    pub label: String,
    /// offset of the dimension line from a→b, in mm, to the left of a→b
    pub off: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Piece {
    pub name: String,
    /// bounds of the piece's cut outline (without bleed)
    pub bbox: [f64; 4],
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Dieline {
    pub lines: Vec<Line>,
    pub panels: Vec<Panel>,
    pub dims: Vec<Dim>,
    pub pieces: Vec<Piece>,
    /// sheet size including bleed (mm); the drawing starts at (0, 0)
    pub width: f64,
    pub height: f64,
    /// size of the cut shape without bleed (mm)
    pub cut_w: f64,
    pub cut_h: f64,
    pub warnings: Vec<String>,
    /// false when the folds are curved and the flat-panel fold tree cannot show it in 3D
    pub fold3d: bool,
}

impl Dieline {
    pub fn lines_of(&self, k: Kind) -> impl Iterator<Item = &Line> {
        self.lines.iter().filter(move |l| l.kind == k)
    }
    pub fn length_of(&self, k: Kind) -> f64 {
        self.lines_of(k).map(|l| geom::length(&l.pts, l.closed)).sum()
    }
    /// Moves everything by (dx, dy).
    pub fn shift(&mut self, dx: f64, dy: f64) {
        let m = geom::translate(dx, dy);
        for l in &mut self.lines {
            l.pts = geom::map(m, &l.pts);
        }
        for p in &mut self.panels {
            p.poly = geom::map(m, &p.poly);
            if let Some(h) = &mut p.hinge {
                *h = [geom::apply(m, h[0]), geom::apply(m, h[1])];
            }
            p.hinge_path = geom::map(m, &p.hinge_path);
        }
        for d in &mut self.dims {
            d.a = geom::apply(m, d.a);
            d.b = geom::apply(m, d.b);
        }
        for pc in &mut self.pieces {
            pc.bbox = [pc.bbox[0] + dx, pc.bbox[1] + dy, pc.bbox[2] + dx, pc.bbox[3] + dy];
        }
    }
}

/// What a template builds; `finish` turns it into a `Dieline`.
#[derive(Debug, Default)]
pub struct Draft {
    panels: Vec<Panel>,
    extra: Vec<Line>,
    dims: Vec<Dim>,
    piece_names: Vec<String>,
    warnings: Vec<String>,
    no_3d: bool,
    joins: Vec<[P; 2]>,
}

impl Draft {
    pub fn new() -> Self {
        Self::default()
    }

    /// Starts a new piece (a separate blank on the sheet) and returns its root panel.
    pub fn piece(&mut self, name: &str, root_name: &str, poly: Vec<P>) -> usize {
        self.piece_names.push(name.to_string());
        let piece = self.piece_names.len() - 1;
        self.panels.push(Panel { name: root_name.into(), poly: geom::dedupe(poly), parent: None, hinge: None, angle: 0.0, glue: false, piece, hinge_path: vec![] });
        self.panels.len() - 1
    }

    /// A panel hinged on `parent` along a→b, folding `angle` degrees when closed.
    pub fn child(&mut self, name: &str, poly: Vec<P>, parent: usize, a: P, b: P, angle: f64) -> usize {
        let poly = geom::dedupe(poly);
        let c = geom::centroid(&poly);
        // orient the hinge so the panel is on its left (y-down left = cross < 0)
        let (a, b) = if geom::cross(geom::sub(b, a), geom::sub(c, a)) < 0.0 { (a, b) } else { (b, a) };
        let piece = self.panels.get(parent).map(|p| p.piece).unwrap_or(0);
        self.panels.push(Panel { name: name.into(), poly, parent: Some(parent), hinge: Some([a, b]), angle, glue: false, piece, hinge_path: vec![] });
        self.panels.len() - 1
    }

    /// A panel hinged on a curved crease (the polyline `path`, which both panels share).
    pub fn child_curved(&mut self, name: &str, poly: Vec<P>, parent: usize, path: Vec<P>, angle: f64) -> usize {
        let (a, b) = (path[0], path[path.len() - 1]);
        let i = self.child(name, poly, parent, a, b, angle);
        self.panels[i].hinge_path = path;
        self.no_3d = true;
        i
    }

    /// A glue area that is not a flap of its own (an overlap on a band).
    pub fn glue_area(&mut self, poly: Vec<P>) {
        self.extra.push(Line { kind: Kind::Glue, pts: poly, closed: true });
    }

    /// The piece has no folds worth showing in 3D (flat cut items).
    pub fn flat_only(&mut self) {
        self.no_3d = true;
    }

    /// Marks the edge a–b that two panels share, but that is not a hinge of the fold tree, as a
    /// crease too (a closed loop of folds, e.g. a gable gusset).
    pub fn fold_line(&mut self, a: P, b: P) {
        self.joins.push([a, b]);
    }

    pub fn glue(&mut self, panel: usize) {
        if let Some(p) = self.panels.get_mut(panel) {
            p.glue = true;
        }
    }

    pub fn cut(&mut self, pts: Vec<P>, closed: bool) {
        self.extra.push(Line { kind: Kind::Cut, pts, closed });
    }
    pub fn perf(&mut self, pts: Vec<P>) {
        self.extra.push(Line { kind: Kind::Perf, pts, closed: false });
    }
    pub fn crease(&mut self, pts: Vec<P>) {
        self.extra.push(Line { kind: Kind::Crease, pts, closed: false });
    }
    pub fn guide(&mut self, pts: Vec<P>, closed: bool) {
        self.extra.push(Line { kind: Kind::Guide, pts, closed });
    }
    pub fn dim(&mut self, a: P, b: P, label: impl Into<String>, off: f64) {
        self.dims.push(Dim { a, b, label: label.into(), off });
    }
    pub fn warn(&mut self, w: impl Into<String>) {
        self.warnings.push(w.into());
    }

    pub fn finish(self, bleed: f64) -> Dieline {
        let Draft { panels, extra, dims, piece_names, warnings, no_3d, joins } = self;
        let q = |v: f64| (v * 1e6).round() as i64;
        let key = |p: P| (q(p[0]), q(p[1]));

        // all corners, to split edges at T-junctions
        let corners: Vec<P> = panels.iter().flat_map(|p| p.poly.iter().copied()).collect();
        // unique edges: key → (a, b, count)
        let mut edges: BTreeMap<((i64, i64), (i64, i64)), (P, P, usize, usize)> = BTreeMap::new();
        for (pi, p) in panels.iter().enumerate() {
            let n = p.poly.len();
            for i in 0..n {
                let (a, b) = (p.poly[i], p.poly[(i + 1) % n]);
                let len = geom::dist(a, b);
                if len < 1e-6 {
                    continue;
                }
                let mut ts: Vec<f64> = corners
                    .iter()
                    .filter_map(|&c| {
                        let (d, t) = geom::seg_dist(c, a, b);
                        (d < 1e-4 && t > 1e-6 && t < 1.0 - 1e-6).then_some(t)
                    })
                    .collect();
                ts.push(0.0);
                ts.push(1.0);
                ts.sort_by(f64::total_cmp);
                ts.dedup_by(|x, y| (*x - *y).abs() * len < 1e-4);
                for w in ts.windows(2) {
                    let (s, e) = (geom::lerp(a, b, w[0]), geom::lerp(a, b, w[1]));
                    let (ks, ke) = (key(s), key(e));
                    let k = if ks <= ke { (ks, ke) } else { (ke, ks) };
                    let ent = edges.entry(k).or_insert((s, e, 0, pi));
                    ent.2 += 1;
                }
            }
        }
        let mut hinges: Vec<[P; 2]> = joins;
        for p in &panels {
            if p.hinge_path.len() >= 2 {
                hinges.extend(p.hinge_path.windows(2).map(|w| [w[0], w[1]]));
            } else if let Some(h) = p.hinge {
                hinges.push(h);
            }
        }
        let on_hinge = |a: P, b: P| hinges.iter().any(|h| geom::seg_dist(a, h[0], h[1]).0 < 1e-4 && geom::seg_dist(b, h[0], h[1]).0 < 1e-4);

        let mut creases: Vec<(P, P)> = Vec::new();
        let mut inner_cuts: Vec<(P, P)> = Vec::new();
        let mut boundary: Vec<(P, P, usize)> = Vec::new();
        for (a, b, count, pi) in edges.values().copied() {
            if on_hinge(a, b) {
                creases.push((a, b));
            } else if count == 1 {
                boundary.push((a, b, panels[pi].piece));
            } else {
                inner_cuts.push((a, b));
            }
        }

        let mut lines: Vec<Line> = Vec::new();
        // outline loops
        let loops = chain(&boundary.iter().map(|e| (e.0, e.1)).collect::<Vec<_>>());
        let mut outers: Vec<Vec<P>> = Vec::new();
        for (pts, closed) in &loops {
            let simple = simplify(pts, *closed);
            if *closed {
                let contained = loops.iter().any(|(o, oc)| *oc && !std::ptr::eq(o, pts) && geom::area(o).abs() > geom::area(pts).abs() && geom::point_in_poly(pts[0], o));
                if !contained {
                    outers.push(simple.clone());
                }
            }
            lines.push(Line { kind: Kind::Cut, pts: simple, closed: *closed });
        }
        for (pts, closed) in chain(&inner_cuts) {
            lines.push(Line { kind: Kind::Cut, pts: simplify(&pts, closed), closed });
        }
        for (pts, closed) in chain(&creases) {
            lines.push(Line { kind: Kind::Crease, pts: simplify(&pts, closed), closed });
        }
        for p in panels.iter().filter(|p| p.glue) {
            lines.push(Line { kind: Kind::Glue, pts: p.poly.clone(), closed: true });
        }
        lines.extend(extra);
        if bleed > 0.0 {
            for o in &outers {
                lines.push(Line { kind: Kind::Bleed, pts: geom::offset(o, bleed), closed: true });
            }
        }

        let cut_box = geom::bbox(lines.iter().filter(|l| l.kind != Kind::Bleed).flat_map(|l| l.pts.iter().copied())).unwrap_or([0.0; 4]);
        let all_box = geom::bbox(lines.iter().flat_map(|l| l.pts.iter().copied())).unwrap_or([0.0; 4]);
        let pieces = piece_names
            .iter()
            .enumerate()
            .map(|(i, n)| Piece { name: n.clone(), bbox: geom::bbox(panels.iter().filter(|p| p.piece == i).flat_map(|p| p.poly.iter().copied())).unwrap_or([0.0; 4]) })
            .collect();
        let mut d = Dieline {
            lines,
            panels,
            dims,
            pieces,
            width: all_box[2] - all_box[0],
            height: all_box[3] - all_box[1],
            cut_w: cut_box[2] - cut_box[0],
            cut_h: cut_box[3] - cut_box[1],
            warnings,
            fold3d: !no_3d,
        };
        d.shift(-all_box[0], -all_box[1]);
        d
    }
}

/// Joins segments that meet end to end into polylines; returns (points, closed).
fn chain(segs: &[(P, P)]) -> Vec<(Vec<P>, bool)> {
    let q = |v: f64| (v * 1e6).round() as i64;
    let key = |p: P| (q(p[0]), q(p[1]));
    let mut at: BTreeMap<(i64, i64), Vec<usize>> = BTreeMap::new();
    for (i, s) in segs.iter().enumerate() {
        at.entry(key(s.0)).or_default().push(i);
        at.entry(key(s.1)).or_default().push(i);
    }
    let mut used = vec![false; segs.len()];
    let mut out = Vec::new();
    // start from dangling ends first so open chains come out whole
    let mut order: Vec<usize> = (0..segs.len()).filter(|&i| at[&key(segs[i].0)].len() != 2 || at[&key(segs[i].1)].len() != 2).collect();
    order.extend(0..segs.len());
    for start in order {
        if used[start] {
            continue;
        }
        used[start] = true;
        let (a, b) = segs[start];
        // orient so a dangling end comes first
        let (a, b) = if at[&key(a)].len() != 2 { (a, b) } else if at[&key(b)].len() != 2 { (b, a) } else { (a, b) };
        let mut pts = vec![a, b];
        let mut tip = b;
        loop {
            let next = at[&key(tip)].iter().copied().find(|&j| !used[j]);
            let Some(j) = next else { break };
            used[j] = true;
            let (s, e) = segs[j];
            tip = if key(s) == key(tip) { e } else { s };
            pts.push(tip);
        }
        let closed = pts.len() > 3 && key(pts[0]) == key(tip);
        if closed {
            pts.pop();
        }
        out.push((pts, closed));
    }
    out
}

/// Drops points that sit on a straight run.
fn simplify(pts: &[P], closed: bool) -> Vec<P> {
    let n = pts.len();
    if n < 3 {
        return pts.to_vec();
    }
    let keep = |i: usize| {
        if !closed && (i == 0 || i == n - 1) {
            return true;
        }
        let (a, b, c) = (pts[(i + n - 1) % n], pts[i], pts[(i + 1) % n]);
        geom::seg_dist(b, a, c).0 > 1e-5
    };
    (0..n).filter(|&i| keep(i)).map(|i| pts[i]).collect()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::geom::rect;

    #[test]
    fn shared_hinge_is_a_crease_and_the_rest_is_outline() {
        let mut d = Draft::new();
        let base = d.piece("tray", "base", rect(10.0, 10.0, 50.0, 30.0));
        d.child("wall", rect(10.0, 0.0, 50.0, 10.0), base, [10.0, 10.0], [60.0, 10.0], 90.0);
        let dl = d.finish(0.0);
        let crease = dl.length_of(Kind::Crease);
        assert!((crease - 50.0).abs() < 1e-6, "crease {crease}");
        let cut = dl.length_of(Kind::Cut);
        assert!((cut - (2.0 * 50.0 + 2.0 * 40.0)).abs() < 1e-6, "cut {cut}");
        assert_eq!(dl.lines_of(Kind::Cut).count(), 1, "one closed outline");
        assert!((dl.cut_w - 50.0).abs() < 1e-9 && (dl.cut_h - 40.0).abs() < 1e-9);
    }

    #[test]
    fn touching_non_hinge_edge_is_a_slit_and_t_junctions_split() {
        let mut d = Draft::new();
        let a = d.piece("p", "a", rect(0.0, 0.0, 20.0, 20.0));
        // b hinged on a's right edge, c hinged on b's top edge, touching a's top-right? no: c sits above b
        let b = d.child("b", rect(20.0, 0.0, 20.0, 20.0), a, [20.0, 0.0], [20.0, 20.0], 90.0);
        d.child("c", rect(20.0, -10.0, 10.0, 10.0), b, [20.0, 0.0], [30.0, 0.0], 90.0);
        d.child("d", rect(10.0, -10.0, 10.0, 10.0), a, [10.0, 0.0], [20.0, 0.0], 90.0);
        let dl = d.finish(3.0);
        // c and d touch along x = 20 from y=-10..0: not a hinge → inner cut (slit)
        let slit = dl.lines_of(Kind::Cut).filter(|l| !l.closed).map(|l| geom::length(&l.pts, false)).sum::<f64>();
        assert!((slit - 10.0).abs() < 1e-6, "slit {slit}");
        assert!((dl.length_of(Kind::Crease) - 40.0).abs() < 1e-6);
        assert_eq!(dl.lines_of(Kind::Bleed).count(), 1);
        assert!((dl.width - (dl.cut_w + 6.0)).abs() < 1e-6);
    }
}
