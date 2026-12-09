//! "Page steps before imposing", ported from the original `PageSteps`: a list
//! of steps that run top to bottom on a copy of the file (pick pages, trim and
//! bleed, scale, same size, turn, copies by pattern, common back/front,
//! reorder in groups, cut sheets back into pages). The result is a new PDF
//! whose pages the layout then uses.

use std::path::Path;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::Deserialize;

use super::render::{RenderError, inherited, num, page_box, page_to_form};
use super::PT_PER_MM;

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct PageStep {
    pub kind: String,
    pub on: bool,
    pub pages: String,
    pub invert: bool,
    /// 0 trim box, 1 whole page
    pub cut_from: u8,
    /// 0 from the page, 1 mirrored, 2 none
    pub bleed_from: u8,
    pub bleed_mm: f64,
    /// 0 percent, 1 fit in a size
    pub scale_by: u8,
    pub percent: f64,
    pub width_mm: f64,
    pub height_mm: f64,
    /// 0 all, 1 landscape, 2 portrait, 3 odd, 4 even
    pub which: u8,
    pub degrees: i32,
    pub pattern: String,
    /// 0 last page, 1 first page
    pub common_page: u8,
    pub as_front: bool,
    pub group_size: i32,
    pub group_order: String,
    pub rows: i32,
    pub columns: i32,
}

impl Default for PageStep {
    fn default() -> Self {
        Self {
            kind: "keep".into(),
            on: true,
            pages: "1-end".into(),
            invert: false,
            cut_from: 0,
            bleed_from: 0,
            bleed_mm: 2.0,
            scale_by: 0,
            percent: 100.0,
            width_mm: 90.0,
            height_mm: 54.0,
            which: 2,
            degrees: 90,
            pattern: "2 1".into(),
            common_page: 0,
            as_front: false,
            group_size: 2,
            group_order: "2 1".into(),
            rows: 2,
            columns: 2,
        }
    }
}

pub fn any_active(steps: &[PageStep]) -> bool {
    steps.iter().any(|s| s.on)
}

type Rect = (f64, f64, f64, f64);

#[derive(Debug, Clone)]
pub struct PageBoxes {
    pub w: f64,
    pub h: f64,
    pub visible: Rect,
    pub trim: Option<Rect>,
}

#[derive(Debug, Clone)]
pub struct Item {
    pub src: usize,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub bleed: f64,
    pub rot: i32,
    pub scale: f64,
    pub fix_w: f64,
    pub fix_h: f64,
}

impl Item {
    fn content_w(&self) -> f64 {
        (if self.rot % 180 == 0 { self.w } else { self.h } + 2.0 * self.bleed) * self.scale
    }
    fn content_h(&self) -> f64 {
        (if self.rot % 180 == 0 { self.h } else { self.w } + 2.0 * self.bleed) * self.scale
    }
    pub fn out_w(&self) -> f64 {
        if self.fix_w > 0.0 { self.fix_w } else { self.content_w() }
    }
    pub fn out_h(&self) -> f64 {
        if self.fix_h > 0.0 { self.fix_h } else { self.content_h() }
    }
}

fn norm_deg(d: i32) -> i32 {
    let n = ((d / 90 * 90) % 360 + 360) % 360;
    if n == 0 { 90 } else { n }
}

/// `ParsePages`: "1-end", "3", "end-2", "5-2" (backwards)…; 0-based indices.
pub fn parse_pages(text: &str, count: usize) -> Vec<usize> {
    let text = text.trim().to_lowercase();
    if count == 0 {
        return vec![];
    }
    if text.is_empty() || text == "all" {
        return (0..count).collect();
    }
    let compact = text.replace(" - ", "-").replace(" -", "-").replace("- ", "-");
    let one = |t: &str| -> Option<i64> {
        let t = t.replace("last", "end");
        if let Some(rest) = t.strip_prefix("end") {
            let off: i64 = if rest.is_empty() { 0 } else { rest.trim_start_matches('-').parse().ok()? };
            return Some(count as i64 - off);
        }
        t.parse().ok()
    };
    let mut out = vec![];
    for tok in compact.split([',', ';', ' ', '\t']).filter(|t| !t.is_empty()) {
        // "end-2" must not be split as a range
        let (a, b) = if let Some(rest) = tok.strip_prefix("end-").or_else(|| tok.strip_prefix("last-")) {
            if rest.chars().all(|c| c.is_ascii_digit()) && !rest.is_empty() {
                (tok.to_string(), None)
            } else {
                match tok.split_once('-') {
                    Some((a, b)) => (a.to_string(), Some(b.to_string())),
                    None => (tok.to_string(), None),
                }
            }
        } else {
            match tok.split_once('-') {
                Some((a, b)) if !a.is_empty() => (a.to_string(), Some(b.to_string())),
                _ => (tok.to_string(), None),
            }
        };
        match b {
            None => {
                if let Some(v) = one(&a) {
                    if v >= 1 && v <= count as i64 {
                        out.push(v as usize - 1);
                    }
                }
            }
            Some(b) => {
                let (Some(x), Some(y)) = (one(&a), one(&b)) else { continue };
                let (x, y) = (x.clamp(1, count as i64), y.clamp(1, count as i64));
                if x <= y {
                    out.extend((x..=y).map(|v| v as usize - 1));
                } else {
                    out.extend((y..=x).rev().map(|v| v as usize - 1));
                }
            }
        }
    }
    out
}

fn numbers(t: &str) -> Vec<i64> {
    t.split([' ', ',', ';']).filter(|s| !s.is_empty()).filter_map(|s| s.parse::<i64>().ok()).filter(|v| *v >= 0).collect()
}

pub fn read_boxes(doc: &Document, page_ids: &[ObjectId]) -> Vec<PageBoxes> {
    page_ids
        .iter()
        .map(|&id| {
            let b = page_box(doc, id);
            let rot = b.rotate / 90 * 90;
            let (mw, mh) = (b.w, b.h);
            let my1 = b.y0 + b.h;
            let swapped = rot == 90 || rot == 270;
            let (w, h) = if swapped { (mh, mw) } else { (mw, mh) };
            let read = |key: &[u8]| -> Option<Rect> {
                let o = inherited(doc, id, key)?;
                let arr = doc.dereference(&o).ok()?.1.as_array().ok()?.clone();
                if arr.len() < 4 {
                    return None;
                }
                let v: Vec<f64> = arr.iter().take(4).map(|x| num(doc, x)).collect();
                let x0 = v[0].min(v[2]).max(b.x0);
                let x1 = v[0].max(v[2]).min(b.x0 + mw);
                let y0 = v[1].min(v[3]).max(my1 - mh);
                let y1 = v[1].max(v[3]).min(my1);
                if x1 - x0 < 1.0 || y1 - y0 < 1.0 {
                    return None;
                }
                let (n8, n9, n10, n11) = (x0 - b.x0, my1 - y1, x1 - x0, y1 - y0);
                Some(match rot {
                    90 => (mh - n9 - n11, n8, n11, n10),
                    180 => (mw - n8 - n10, mh - n9 - n11, n10, n11),
                    270 => (n9, mw - n8 - n10, n11, n10),
                    _ => (n8, n9, n10, n11),
                })
            };
            let visible = read(b"CropBox").unwrap_or((0.0, 0.0, w, h));
            let mut trim = read(b"TrimBox");
            if let Some(t) = trim {
                if t.2 >= w - 0.5 && t.3 >= h - 0.5 {
                    trim = None;
                }
            }
            PageBoxes { w, h, visible, trim }
        })
        .collect()
}

pub fn plan(boxes: &[PageBoxes], steps: &[PageStep]) -> Vec<Item> {
    let mut items: Vec<Item> = boxes
        .iter()
        .enumerate()
        .map(|(i, b)| Item { src: i, x: 0.0, y: 0.0, w: b.w, h: b.h, bleed: 0.0, rot: 0, scale: 1.0, fix_w: 0.0, fix_h: 0.0 })
        .collect();
    for s in steps.iter().filter(|s| s.on) {
        items = step(s, items, boxes);
    }
    items
}

fn step(s: &PageStep, items: Vec<Item>, boxes: &[PageBoxes]) -> Vec<Item> {
    match s.kind.as_str() {
        "keep" => {
            let idx = parse_pages(&s.pages, items.len());
            if s.invert {
                items.into_iter().enumerate().filter(|(i, _)| !idx.contains(i)).map(|(_, it)| it).collect()
            } else {
                idx.into_iter().map(|i| items[i].clone()).collect()
            }
        }
        "size" => {
            let b = if s.bleed_from == 2 { 0.0 } else { s.bleed_mm.clamp(0.0, 50.0) * PT_PER_MM };
            items
                .into_iter()
                .map(|mut it| {
                    let pb = &boxes[it.src];
                    let r = if s.cut_from != 0 { pb.visible } else { pb.trim.unwrap_or(pb.visible) };
                    it.x = r.0;
                    it.y = r.1;
                    it.w = r.2;
                    it.h = r.3;
                    it.bleed = b;
                    it
                })
                .collect()
        }
        "scale" => items
            .into_iter()
            .map(|mut it| {
                let f = if s.scale_by == 0 {
                    s.percent.clamp(1.0, 1000.0) / 100.0
                } else {
                    let (w, h) = (s.width_mm.max(1.0) * PT_PER_MM, s.height_mm.max(1.0) * PT_PER_MM);
                    (w / it.out_w().max(1e-6)).min(h / it.out_h().max(1e-6))
                };
                it.scale *= f;
                it.fix_w *= f;
                it.fix_h *= f;
                it
            })
            .collect(),
        "same" => items
            .into_iter()
            .map(|mut it| {
                it.fix_w = s.width_mm.max(1.0) * PT_PER_MM;
                it.fix_h = s.height_mm.max(1.0) * PT_PER_MM;
                it
            })
            .collect(),
        "turn" => {
            let deg = norm_deg(s.degrees);
            items
                .into_iter()
                .enumerate()
                .map(|(i, mut it)| {
                    let land = it.out_w() > it.out_h() + 0.5;
                    let port = it.out_h() > it.out_w() + 0.5;
                    let hit = match s.which {
                        1 => land,
                        2 => port,
                        3 => i % 2 == 0,
                        4 => i % 2 == 1,
                        _ => true,
                    };
                    if hit {
                        it.rot = (it.rot + deg) % 360;
                        if deg != 180 && it.fix_w > 0.0 {
                            std::mem::swap(&mut it.fix_w, &mut it.fix_h);
                        }
                    }
                    it
                })
                .collect()
        }
        "clone" => {
            let p = numbers(&s.pattern);
            if p.is_empty() {
                return items;
            }
            let mut out = vec![];
            for (i, it) in items.iter().enumerate() {
                for _ in 0..p[i % p.len()] {
                    out.push(it.clone());
                }
            }
            out
        }
        "cback" => {
            if items.len() < 2 {
                return items;
            }
            let common = if s.common_page != 1 { items.len() - 1 } else { 0 };
            let c = items[common].clone();
            let mut out = vec![];
            for (i, it) in items.iter().enumerate() {
                if i == common {
                    continue;
                }
                if s.as_front {
                    out.push(c.clone());
                    out.push(it.clone());
                } else {
                    out.push(it.clone());
                    out.push(c.clone());
                }
            }
            out
        }
        "groups" => {
            let n = s.group_size.clamp(1, 256) as usize;
            let order: Vec<usize> = numbers(&s.group_order).into_iter().filter(|v| *v >= 1 && *v as usize <= n).map(|v| v as usize).collect();
            if order.is_empty() {
                return items;
            }
            let mut out = vec![];
            let mut i = 0;
            while i < items.len() {
                for o in &order {
                    if i + o - 1 < items.len() {
                        out.push(items[i + o - 1].clone());
                    }
                }
                i += n;
            }
            out
        }
        "slice" => {
            let (rows, cols) = (s.rows.clamp(1, 50) as usize, s.columns.clamp(1, 50) as usize);
            let back = |rot: i32, u: f64, v: f64| match rot {
                90 => (v, 1.0 - u),
                180 => (1.0 - u, 1.0 - v),
                270 => (1.0 - v, u),
                _ => (u, v),
            };
            let mut out = vec![];
            for it in &items {
                for i in 0..rows {
                    for j in 0..cols {
                        let (u, u2) = (j as f64 / cols as f64, (j + 1) as f64 / cols as f64);
                        let (v, v2) = (i as f64 / rows as f64, (i + 1) as f64 / rows as f64);
                        let (a, b) = back(it.rot, u, v);
                        let (c, d) = back(it.rot, u2, v2);
                        let (x0, x1, y0, y1) = (a.min(c), a.max(c), b.min(d), b.max(d));
                        let mut n = it.clone();
                        n.x = it.x + x0 * it.w;
                        n.y = it.y + y0 * it.h;
                        n.w = (x1 - x0) * it.w;
                        n.h = (y1 - y0) * it.h;
                        n.bleed = 0.0;
                        n.fix_w = 0.0;
                        n.fix_h = 0.0;
                        out.push(n);
                    }
                }
            }
            out
        }
        _ => items,
    }
}

/// Run `steps` on `src` and write the result to `dst`; returns the page count.
pub fn apply_file(src: &Path, steps: &[PageStep], dst: &Path) -> Result<usize, RenderError> {
    let mut doc = Document::load(src)?;
    let page_ids: Vec<ObjectId> = doc.get_pages().into_values().collect();
    if page_ids.is_empty() {
        return Err(RenderError::NoPages);
    }
    let boxes = read_boxes(&doc, &page_ids);
    let items = plan(&boxes, steps);
    if items.is_empty() {
        return Err(RenderError::Message("The page steps leave no pages — look at “Pages to use”.".into()));
    }
    let forms: Vec<ObjectId> = page_ids.iter().map(|&id| page_to_form(&mut doc, id)).collect::<Result<_, _>>()?;
    let root = doc.catalog().ok().and_then(|c| c.get(b"Pages").ok().cloned()).and_then(|o| o.as_reference().ok()).ok_or(RenderError::NoPages)?;

    let mut kids = vec![];
    for it in &items {
        let (ow, oh) = (it.out_w().max(1.0), it.out_h().max(1.0));
        let pb = &boxes[it.src];
        let fh = pb.h;
        let (sin, cos) = f64::from(it.rot).to_radians().sin_cos();
        // image space (y down, relative to the item's centre) -> PDF page space
        let to_pdf = |px: f64, py: f64| -> (f64, f64) {
            let (sx, sy) = (px * it.scale, py * it.scale);
            let (x, y) = (sx * cos - sy * sin, sx * sin + sy * cos);
            (ow / 2.0 + x, oh - (oh / 2.0 + y))
        };
        let (ox, oy) = (-(it.x + it.w / 2.0), -(it.y + it.h / 2.0));
        let f = |u: f64, v: f64| to_pdf(ox + u, oy + (fh - v));
        let (p00, p10, p01) = (f(0.0, 0.0), f(1.0, 0.0), f(0.0, 1.0));
        let m = [p10.0 - p00.0, p10.1 - p00.1, p01.0 - p00.0, p01.1 - p00.1, p00.0, p00.1];

        let (hw, hh, b) = (it.w / 2.0, it.h / 2.0, it.bleed);
        let corners = [to_pdf(-hw - b, -hh - b), to_pdf(hw + b, -hh - b), to_pdf(hw + b, hh + b), to_pdf(-hw - b, hh + b)];
        let r = |v: f64| Object::Real(v as f32);
        let mut ops = vec![Operation::new("q", vec![])];
        ops.push(Operation::new("m", vec![r(corners[0].0), r(corners[0].1)]));
        for c in &corners[1..] {
            ops.push(Operation::new("l", vec![r(c.0), r(c.1)]));
        }
        ops.push(Operation::new("h", vec![]));
        ops.push(Operation::new("W", vec![]));
        ops.push(Operation::new("n", vec![]));
        ops.push(Operation::new("cm", m.iter().map(|&v| r(v)).collect()));
        ops.push(Operation::new("Do", vec![Object::Name(b"P".to_vec())]));
        ops.push(Operation::new("Q", vec![]));
        let content = doc.add_object(Object::Stream(Stream::new(Dictionary::new(), Content { operations: ops }.encode()?)));
        let mut xo = Dictionary::new();
        xo.set("P", Object::Reference(forms[it.src]));
        let mut res = Dictionary::new();
        res.set("XObject", Object::Dictionary(xo));
        let mut page = Dictionary::new();
        page.set("Type", Object::Name(b"Page".to_vec()));
        page.set("Parent", Object::Reference(root));
        page.set("MediaBox", Object::Array(vec![0.into(), 0.into(), r(ow), r(oh)]));
        page.set("Resources", Object::Dictionary(res));
        page.set("Contents", Object::Reference(content));
        if it.bleed > 0.0 && it.fix_w <= 0.0 {
            let n = it.bleed * it.scale;
            page.set("TrimBox", Object::Array(vec![r(n), r(n), r(ow - n), r(oh - n)]));
        }
        kids.push(Object::Reference(doc.add_object(Object::Dictionary(page))));
    }
    let count = kids.len();
    if let Some(Object::Dictionary(d)) = doc.objects.get_mut(&root) {
        d.set("Kids", Object::Array(kids));
        d.set("Count", Object::Integer(count as i64));
        d.remove(b"Rotate");
        d.remove(b"MediaBox");
    }
    doc.prune_objects();
    doc.save(dst)?;
    Ok(count)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn boxes(n: usize) -> Vec<PageBoxes> {
        (0..n).map(|_| PageBoxes { w: 100.0, h: 200.0, visible: (0.0, 0.0, 100.0, 200.0), trim: Some((10.0, 10.0, 80.0, 180.0)) }).collect()
    }

    fn step_of(kind: &str) -> PageStep {
        PageStep { kind: kind.into(), ..PageStep::default() }
    }

    fn srcs(items: &[Item]) -> Vec<usize> {
        items.iter().map(|i| i.src).collect()
    }

    #[test]
    fn parse_pages_handles_ranges_end_and_backwards() {
        assert_eq!(parse_pages("1-end", 4), vec![0, 1, 2, 3]);
        assert_eq!(parse_pages("2,4", 5), vec![1, 3]);
        assert_eq!(parse_pages("end", 5), vec![4]);
        assert_eq!(parse_pages("end-1", 5), vec![3]);
        assert_eq!(parse_pages("4-2", 5), vec![3, 2, 1]);
        assert_eq!(parse_pages("9", 5), Vec::<usize>::new());
        assert_eq!(parse_pages("", 3), vec![0, 1, 2]);
    }

    #[test]
    fn keep_and_leave_out() {
        let s = PageStep { pages: "2-3".into(), ..step_of("keep") };
        assert_eq!(srcs(&plan(&boxes(4), &[s.clone()])), vec![1, 2]);
        let s = PageStep { invert: true, ..s };
        assert_eq!(srcs(&plan(&boxes(4), &[s])), vec![0, 3]);
    }

    #[test]
    fn clone_pattern_repeats_each_page() {
        let s = PageStep { pattern: "2 1".into(), ..step_of("clone") };
        assert_eq!(srcs(&plan(&boxes(3), &[s])), vec![0, 0, 1, 2, 2]);
    }

    #[test]
    fn groups_reorder() {
        let s = PageStep { group_size: 2, group_order: "2 1".into(), ..step_of("groups") };
        assert_eq!(srcs(&plan(&boxes(4), &[s])), vec![1, 0, 3, 2]);
    }

    #[test]
    fn common_back_goes_after_every_other_page() {
        let s = PageStep { common_page: 0, as_front: false, ..step_of("cback") };
        assert_eq!(srcs(&plan(&boxes(3), &[s])), vec![0, 2, 1, 2]);
    }

    #[test]
    fn size_uses_the_trim_box_plus_bleed() {
        let s = PageStep { bleed_mm: 2.0, ..step_of("size") };
        let it = &plan(&boxes(1), &[s])[0];
        assert_eq!((it.w, it.h), (80.0, 180.0));
        assert!((it.out_w() - (80.0 + 4.0 * PT_PER_MM)).abs() < 1e-9);
    }

    #[test]
    fn scale_and_same_size() {
        let s = PageStep { percent: 50.0, ..step_of("scale") };
        let it = &plan(&boxes(1), &[s])[0];
        assert_eq!((it.out_w(), it.out_h()), (50.0, 100.0));
        let s = PageStep { width_mm: 90.0, height_mm: 54.0, ..step_of("same") };
        let it = &plan(&boxes(1), &[s])[0];
        assert!((it.out_w() - 90.0 * PT_PER_MM).abs() < 1e-9);
    }

    #[test]
    fn turn_portrait_pages_swaps_the_output() {
        let s = PageStep { which: 2, degrees: 90, ..step_of("turn") };
        let it = &plan(&boxes(1), &[s])[0];
        assert_eq!(it.rot, 90);
        assert_eq!((it.out_w(), it.out_h()), (200.0, 100.0));
    }

    #[test]
    fn slice_cuts_every_page_into_pieces() {
        let s = PageStep { rows: 2, columns: 2, ..step_of("slice") };
        let items = plan(&boxes(1), &[s]);
        assert_eq!(items.len(), 4);
        assert_eq!((items[1].x, items[1].y, items[1].w, items[1].h), (50.0, 0.0, 50.0, 100.0));
    }

    #[test]
    fn switched_off_steps_do_nothing() {
        let s = PageStep { on: false, pages: "1".into(), ..step_of("keep") };
        assert_eq!(plan(&boxes(3), &[s]).len(), 3);
    }
}
