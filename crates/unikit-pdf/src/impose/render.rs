//! Reads a source PDF and writes the imposed PDF (lopdf, pure Rust).
//!
//! Each source page becomes a reusable Form XObject whose `Matrix` bakes in the
//! page's `/Rotate` and MediaBox origin, so it is always an upright box at
//! (0,0). Sheet pages then place those forms exactly where
//! [`super::place_sheet`] says, using the same rotation rule as the original's
//! `DrawPageImage` (rotate the image about the centre of its box).

use std::path::Path;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use thiserror::Error;

use super::{ImposeError, Settings, count_sheets, layout_sheet, per_sheet, sheet_geometry, sheet_order};

#[derive(Debug, Error)]
pub enum RenderError {
    #[error("{0}")]
    Layout(#[from] ImposeError),
    #[error("PDF error: {0}")]
    Pdf(#[from] lopdf::Error),
    #[error("could not read or write the file: {0}")]
    Io(#[from] std::io::Error),
    #[error("source PDF has no pages")]
    NoPages,
}

fn num(doc: &Document, o: &Object) -> f64 {
    let o = doc.dereference(o).map(|(_, o)| o).unwrap_or(o);
    o.as_float()
        .map(f64::from)
        .or_else(|_| o.as_i64().map(|v| v as f64))
        .unwrap_or(0.0)
}

/// Looks a page attribute up the `/Parent` chain (MediaBox, Resources and
/// Rotate are all inheritable).
fn inherited(doc: &Document, page_id: ObjectId, key: &[u8]) -> Option<Object> {
    let mut id = page_id;
    for _ in 0..32 {
        let dict = doc.get_dictionary(id).ok()?;
        if let Ok(v) = dict.get(key) {
            return Some(v.clone());
        }
        id = dict.get(b"Parent").ok()?.as_reference().ok()?;
    }
    None
}

#[derive(Debug, Clone, Copy)]
struct PageBox {
    x0: f64,
    y0: f64,
    w: f64,
    h: f64,
    rotate: i32,
}

fn page_box(doc: &Document, page_id: ObjectId) -> PageBox {
    let mb = inherited(doc, page_id, b"MediaBox")
        .and_then(|o| doc.dereference(&o).ok().map(|(_, o)| o.clone()))
        .and_then(|o| o.as_array().ok().cloned());
    let (x0, y0, x1, y1) = match mb {
        Some(a) if a.len() >= 4 => (num(doc, &a[0]), num(doc, &a[1]), num(doc, &a[2]), num(doc, &a[3])),
        _ => (0.0, 0.0, 595.0, 842.0),
    };
    let rotate = inherited(doc, page_id, b"Rotate")
        .map(|o| num(doc, &o) as i32)
        .unwrap_or(0);
    PageBox {
        x0: x0.min(x1),
        y0: y0.min(y1),
        w: (x1 - x0).abs(),
        h: (y1 - y0).abs(),
        rotate: rotate.rem_euclid(360),
    }
}

/// A loaded source PDF plus the facts the layout engine needs.
pub struct Source {
    doc: Document,
    page_ids: Vec<ObjectId>,
    /// Each page's size in points with `/Rotate` applied (what `Src.W/H` is
    /// in the original).
    pub sizes: Vec<(f64, f64)>,
}

impl Source {
    pub fn load(path: &Path) -> Result<Self, RenderError> {
        Self::from_document(Document::load(path)?)
    }

    pub fn from_document(doc: Document) -> Result<Self, RenderError> {
        let page_ids: Vec<ObjectId> = doc.get_pages().into_values().collect();
        if page_ids.is_empty() {
            return Err(RenderError::NoPages);
        }
        let sizes = page_ids
            .iter()
            .map(|&id| {
                let b = page_box(&doc, id);
                if b.rotate == 90 || b.rotate == 270 { (b.h, b.w) } else { (b.w, b.h) }
            })
            .collect();
        Ok(Self { doc, page_ids, sizes })
    }

    pub fn page_count(&self) -> usize {
        self.page_ids.len()
    }

    pub fn raw_bytes(path: &Path) -> Result<Vec<u8>, RenderError> {
        Ok(std::fs::read(path)?)
    }
}

/// `[a b c d e f]` in PDF's row-vector convention.
type Mat = [f64; 6];

fn mul(m: Mat, n: Mat) -> Mat {
    [
        m[0] * n[0] + m[1] * n[2],
        m[0] * n[1] + m[1] * n[3],
        m[2] * n[0] + m[3] * n[2],
        m[2] * n[1] + m[3] * n[3],
        m[4] * n[0] + m[5] * n[2] + n[4],
        m[4] * n[1] + m[5] * n[3] + n[5],
    ]
}

fn translate(x: f64, y: f64) -> Mat {
    [1.0, 0.0, 0.0, 1.0, x, y]
}

fn scale(x: f64, y: f64) -> Mat {
    [x, 0.0, 0.0, y, 0.0, 0.0]
}

/// Visually clockwise rotation (PDF's y axis points up).
fn rotate_cw(deg: f64) -> Mat {
    let r = deg.to_radians();
    let (s, c) = r.sin_cos();
    [c, -s, s, c, 0.0, 0.0]
}

fn form_matrix(b: PageBox) -> Mat {
    let (x0, y0, w, h) = (b.x0, b.y0, b.w, b.h);
    match b.rotate {
        90 => [0.0, -1.0, 1.0, 0.0, -y0, x0 + w],
        180 => [-1.0, 0.0, 0.0, -1.0, x0 + w, y0 + h],
        270 => [0.0, 1.0, -1.0, 0.0, y0 + h, -x0],
        _ => [1.0, 0.0, 0.0, 1.0, -x0, -y0],
    }
}

fn page_to_form(doc: &mut Document, page_id: ObjectId) -> Result<ObjectId, RenderError> {
    let b = page_box(doc, page_id);
    let resources = inherited(doc, page_id, b"Resources").unwrap_or_else(|| Object::Dictionary(Dictionary::new()));
    let content = doc.get_page_content(page_id)?;

    let mut d = Dictionary::new();
    d.set("Type", Object::Name(b"XObject".to_vec()));
    d.set("Subtype", Object::Name(b"Form".to_vec()));
    d.set("FormType", Object::Integer(1));
    d.set(
        "BBox",
        Object::Array(vec![
            Object::Real(b.x0 as f32),
            Object::Real(b.y0 as f32),
            Object::Real((b.x0 + b.w) as f32),
            Object::Real((b.y0 + b.h) as f32),
        ]),
    );
    d.set("Matrix", Object::Array(form_matrix(b).iter().map(|&v| Object::Real(v as f32)).collect()));
    d.set("Resources", resources);
    Ok(doc.add_object(Object::Stream(Stream::new(d, content))))
}

/// The `cm` that draws an upright `form_w x form_h` form into the box
/// `x,y,w,h` (y down, top-left) turned `rot` degrees clockwise about the
/// box's centre — the original's `DrawPageImage`.
fn placement_matrix(sheet_h: f64, form: (f64, f64), x: f64, y: f64, w: f64, h: f64, rot: i32, fine: f64) -> Mat {
    let (fw, fh) = form;
    let (dw, dh) = if rot == 90 || rot == 270 { (h, w) } else { (w, h) };
    let (cx, cy) = (x + w / 2.0, sheet_h - (y + h / 2.0));
    let to_origin = translate(-fw / 2.0, -fh / 2.0);
    let sized = scale(dw / fw, dh / fh);
    mul(mul(mul(to_origin, sized), rotate_cw(f64::from(rot) + fine)), translate(cx, cy))
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ImposeSummary {
    pub source_pages: usize,
    pub sheets_written: usize,
    pub per_sheet: usize,
}

/// Impose `source` into a new document.
pub fn impose_document(source: &Source, s: &Settings) -> Result<(Document, ImposeSummary), RenderError> {
    let first = source.sizes[0];
    let g = sheet_geometry(first.0, first.1, s)?;
    let sheets = count_sheets(source.page_count(), s, g.per_sheet);

    let mut doc = source.doc.clone();
    let forms: Vec<ObjectId> = source
        .page_ids
        .iter()
        .map(|&id| page_to_form(&mut doc, id))
        .collect::<Result<_, _>>()?;

    let root = doc
        .catalog()
        .ok()
        .and_then(|c| c.get(b"Pages").ok().cloned())
        .and_then(|o| o.as_reference().ok())
        .ok_or(RenderError::NoPages)?;

    let mut kids = Vec::with_capacity(sheets);
    for sheet_index in sheet_order(s, sheets) {
        let layout = layout_sheet(&source.sizes, s, sheet_index)?;
        let mut ops = Vec::new();
        let mut xobjects = Dictionary::new();
        for (i, p) in layout.pages.iter().enumerate() {
            let form_id = forms[p.page_number as usize - 1];
            let name = format!("P{i}").into_bytes();
            xobjects.set(name.clone(), Object::Reference(form_id));
            let m = placement_matrix(
                layout.sheet_h,
                source.sizes[p.page_number as usize - 1],
                p.x,
                p.y,
                p.w,
                p.h,
                p.rot,
                p.fine,
            );
            ops.push(Operation::new("q", vec![]));
            ops.push(Operation::new("cm", m.iter().map(|&v| Object::Real(v as f32)).collect()));
            ops.push(Operation::new("Do", vec![Object::Name(name)]));
            ops.push(Operation::new("Q", vec![]));
        }
        if !layout.marks.is_empty() {
            ops.push(Operation::new("q", vec![]));
            ops.push(Operation::new("G", vec![0.into()]));
            ops.push(Operation::new("w", vec![Object::Real(0.25)]));
            for &(x1, y1, x2, y2) in &layout.marks {
                ops.push(Operation::new("m", vec![Object::Real(x1 as f32), Object::Real((layout.sheet_h - y1) as f32)]));
                ops.push(Operation::new("l", vec![Object::Real(x2 as f32), Object::Real((layout.sheet_h - y2) as f32)]));
                ops.push(Operation::new("S", vec![]));
            }
            ops.push(Operation::new("Q", vec![]));
        }
        let content_id = doc.add_object(Object::Stream(Stream::new(
            Dictionary::new(),
            Content { operations: ops }.encode()?,
        )));
        let mut resources = Dictionary::new();
        resources.set("XObject", Object::Dictionary(xobjects));
        let mut page = Dictionary::new();
        page.set("Type", Object::Name(b"Page".to_vec()));
        page.set("Parent", Object::Reference(root));
        page.set(
            "MediaBox",
            Object::Array(vec![
                Object::Real(0.0),
                Object::Real(0.0),
                Object::Real(layout.sheet_w as f32),
                Object::Real(layout.sheet_h as f32),
            ]),
        );
        page.set("Resources", Object::Dictionary(resources));
        page.set("Contents", Object::Reference(content_id));
        kids.push(Object::Reference(doc.add_object(Object::Dictionary(page))));
    }

    let written = kids.len();
    if let Some(Object::Dictionary(d)) = doc.objects.get_mut(&root) {
        d.set("Kids", Object::Array(kids));
        d.set("Count", Object::Integer(written as i64));
        d.remove(b"Rotate");
        d.remove(b"MediaBox");
    }
    doc.prune_objects();

    Ok((
        doc,
        ImposeSummary {
            source_pages: source.page_count(),
            sheets_written: written,
            per_sheet: per_sheet(&source.sizes, s),
        },
    ))
}

pub fn impose_to_file(source: &Source, s: &Settings, out: &Path) -> Result<ImposeSummary, RenderError> {
    let (mut doc, summary) = impose_document(source, s)?;
    doc.save(out)?;
    Ok(summary)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::impose::{PT_PER_MM, mm_to_pt};

    pub(crate) fn source(n: usize, w_mm: f64, h_mm: f64) -> Source {
        let (w, h) = (mm_to_pt(w_mm), mm_to_pt(h_mm));
        let mut doc = Document::with_version("1.5");
        let pages_id = doc.new_object_id();
        let mut kids = Vec::new();
        for _ in 0..n {
            let ops = vec![
                Operation::new("rg", vec![1.into(), 0.into(), 0.into()]),
                Operation::new("re", vec![5.into(), 5.into(), 20.into(), 20.into()]),
                Operation::new("f", vec![]),
            ];
            let content = doc.add_object(Stream::new(
                Dictionary::new(),
                Content { operations: ops }.encode().unwrap_or_default(),
            ));
            let mut p = Dictionary::new();
            p.set("Type", Object::Name(b"Page".to_vec()));
            p.set("Parent", Object::Reference(pages_id));
            p.set(
                "MediaBox",
                Object::Array(vec![0.into(), 0.into(), Object::Real(w as f32), Object::Real(h as f32)]),
            );
            p.set("Contents", Object::Reference(content));
            kids.push(Object::Reference(doc.add_object(Object::Dictionary(p))));
        }
        let mut pages = Dictionary::new();
        pages.set("Type", Object::Name(b"Pages".to_vec()));
        pages.set("Count", Object::Integer(n as i64));
        pages.set("Kids", Object::Array(kids));
        doc.objects.insert(pages_id, Object::Dictionary(pages));
        let mut cat = Dictionary::new();
        cat.set("Type", Object::Name(b"Catalog".to_vec()));
        cat.set("Pages", Object::Reference(pages_id));
        let cat_id = doc.add_object(Object::Dictionary(cat));
        doc.trailer.set("Root", Object::Reference(cat_id));
        Source::from_document(doc).unwrap()
    }

    fn two_up() -> Settings {
        Settings { landscape: true, rows: 1, columns: 2, ..Settings::default() }
    }

    #[test]
    fn sizes_come_from_the_mediabox() {
        let s = source(2, 210.0, 297.0);
        assert_eq!(s.page_count(), 2);
        assert!((s.sizes[0].0 - 210.0 * PT_PER_MM).abs() < 0.01);
    }

    #[test]
    fn five_pages_two_up_gives_three_sheets() {
        let (doc, sum) = impose_document(&source(5, 210.0, 297.0), &two_up()).unwrap();
        assert_eq!(sum.sheets_written, 3);
        assert_eq!(doc.get_pages().len(), 3);
    }

    #[test]
    fn duplex_four_pages_two_up_gives_two_sheets() {
        let mut s = two_up();
        s.duplex = true;
        let (doc, sum) = impose_document(&source(4, 210.0, 297.0), &s).unwrap();
        assert_eq!(sum.sheets_written, 2);
        assert_eq!(doc.get_pages().len(), 2);
    }

    #[test]
    fn output_round_trips_through_disk() {
        let dir = std::env::temp_dir().join("unikit_impose_roundtrip.pdf");
        let sum = impose_to_file(&source(3, 210.0, 297.0), &two_up(), &dir).unwrap();
        let back = Source::load(&dir).unwrap();
        assert_eq!(back.page_count(), sum.sheets_written);
        let _ = std::fs::remove_file(&dir);
    }

    #[test]
    fn upright_placement_matrix_is_a_plain_scale_and_translate() {
        // 100x50 form into a 100x50 box at (10, 20) on a 200pt tall sheet.
        let m = placement_matrix(200.0, (100.0, 50.0), 10.0, 20.0, 100.0, 50.0, 0, 0.0);
        assert!((m[0] - 1.0).abs() < 1e-9 && (m[3] - 1.0).abs() < 1e-9);
        assert!(m[1].abs() < 1e-9 && m[2].abs() < 1e-9);
        assert!((m[4] - 10.0).abs() < 1e-9);
        assert!((m[5] - (200.0 - 20.0 - 50.0)).abs() < 1e-9);
    }

    #[test]
    fn rotated_90_maps_the_forms_top_left_to_the_boxes_top_right() {
        // A 100x50 form turned 90deg clockwise fills a 50x100 box.
        let m = placement_matrix(300.0, (100.0, 50.0), 0.0, 0.0, 50.0, 100.0, 90, 0.0);
        let apply = |x: f64, y: f64| (x * m[0] + y * m[2] + m[4], x * m[1] + y * m[3] + m[5]);
        // form top-left (0,50) ends up at the box's top-right: (50, 300) in PDF space
        let (x, y) = apply(0.0, 50.0);
        assert!((x - 50.0).abs() < 1e-6, "x={x}");
        assert!((y - 300.0).abs() < 1e-6, "y={y}");
        // form bottom-left (0,0) ends up at the box's top-left: (0, 300)
        let (x, y) = apply(0.0, 0.0);
        assert!(x.abs() < 1e-6 && (y - 300.0).abs() < 1e-6, "({x},{y})");
    }
}
