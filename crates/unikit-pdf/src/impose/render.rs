//! Reads a source PDF and writes the imposed PDF (lopdf, pure Rust).
//!
//! Each source page becomes a reusable Form XObject whose `Matrix` bakes in the
//! page's `/Rotate` and MediaBox origin, so it is always an upright box at
//! (0,0). Sheet pages then place those forms exactly where
//! [`super::place_sheet`] says, using the same rotation rule as the original's
//! `DrawPageImage` (rotate the image about the centre of its box).

use std::collections::HashMap;
use std::path::Path;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use thiserror::Error;

use super::marks::MarkOp;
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
    #[error("{0}")]
    Message(String),
}

pub(super) fn num(doc: &Document, o: &Object) -> f64 {
    let o = doc.dereference(o).map(|(_, o)| o).unwrap_or(o);
    o.as_float()
        .map(f64::from)
        .or_else(|_| o.as_i64().map(|v| v as f64))
        .unwrap_or(0.0)
}

/// Looks a page attribute up the `/Parent` chain (MediaBox, Resources and
/// Rotate are all inheritable).
pub(super) fn inherited(doc: &Document, page_id: ObjectId, key: &[u8]) -> Option<Object> {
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
pub(super) struct PageBox {
    pub(super) x0: f64,
    pub(super) y0: f64,
    pub(super) w: f64,
    pub(super) h: f64,
    pub(super) rotate: i32,
}

pub(super) fn page_box(doc: &Document, page_id: ObjectId) -> PageBox {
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
    pub(super) doc: Document,
    pub(super) page_ids: Vec<ObjectId>,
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
pub(super) type Mat = [f64; 6];

pub(super) fn mul(m: Mat, n: Mat) -> Mat {
    [
        m[0] * n[0] + m[1] * n[2],
        m[0] * n[1] + m[1] * n[3],
        m[2] * n[0] + m[3] * n[2],
        m[2] * n[1] + m[3] * n[3],
        m[4] * n[0] + m[5] * n[2] + n[4],
        m[4] * n[1] + m[5] * n[3] + n[5],
    ]
}

pub(super) fn translate(x: f64, y: f64) -> Mat {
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

pub(super) fn page_to_form(doc: &mut Document, page_id: ObjectId) -> Result<ObjectId, RenderError> {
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
fn placement_matrix(sheet_h: f64, form: (f64, f64), x: f64, y: f64, w: f64, h: f64, rot: i32, fine: f64, keep: bool) -> Mat {
    let (fw, fh) = form;
    let (dw, dh) = if rot == 90 || rot == 270 { (h, w) } else { (w, h) };
    let (cx, cy) = (x + w / 2.0, sheet_h - (y + h / 2.0));
    let to_origin = translate(-fw / 2.0, -fh / 2.0);
    let sized = if keep {
        let k = (dw / fw).min(dh / fh);
        scale(k, k)
    } else {
        scale(dw / fw, dh / fh)
    };
    mul(mul(mul(to_origin, sized), rotate_cw(f64::from(rot) + fine)), translate(cx, cy))
}

pub(super) fn real(v: f64) -> Object {
    Object::Real(v as f32)
}

fn latin1(text: &str) -> Vec<u8> {
    text.chars().map(|c| if (c as u32) < 256 { c as u32 as u8 } else { b'?' }).collect()
}

/// Draws the marks (y-down points) into PDF operations, as one group moved by
/// the press-alignment shift `(dx, dy, clockwise degrees)`.
/// XObject name and the scale that makes it 1 x 1, per picture file of a "pic" mark.
pub(super) type MarkPics = HashMap<String, (String, f64, f64)>;

pub(super) fn mark_operations(marks: &[MarkOp], sw: f64, sh: f64, shift: (f64, f64, f64), pics: &MarkPics) -> Vec<Operation> {
    if marks.is_empty() {
        return vec![];
    }
    let y = |v: f64| sh - v;
    let colour = |op: &str, c: &[f64; 4]| Operation::new(op, c.iter().map(|&v| real(v)).collect());
    let mut ops = vec![Operation::new("q", vec![])];
    if shift != (0.0, 0.0, 0.0) {
        let (cx, cy) = (sw / 2.0, sh / 2.0);
        let m = mul(mul(translate(-cx, -cy), rotate_cw(shift.2)), translate(cx + shift.0, cy - shift.1));
        ops.push(Operation::new("cm", m.iter().map(|&v| real(v)).collect()));
    }
    let circle = |ops: &mut Vec<Operation>, cx: f64, cy: f64, r: f64, paint: &str| {
        let k = 0.552_284_75 * r;
        ops.push(Operation::new("m", vec![real(cx + r), real(cy)]));
        for (x1, y1, x2, y2, x3, y3) in [
            (cx + r, cy + k, cx + k, cy + r, cx, cy + r),
            (cx - k, cy + r, cx - r, cy + k, cx - r, cy),
            (cx - r, cy - k, cx - k, cy - r, cx, cy - r),
            (cx + k, cy - r, cx + r, cy - k, cx + r, cy),
        ] {
            ops.push(Operation::new("c", vec![real(x1), real(y1), real(x2), real(y2), real(x3), real(y3)]));
        }
        ops.push(Operation::new(paint, vec![]));
    };
    for m in marks {
        match m {
            MarkOp::Line { x1, y1, x2, y2, w, dashed, col } => {
                ops.push(colour("K", col));
                ops.push(Operation::new("w", vec![real(*w)]));
                if *dashed {
                    ops.push(Operation::new("d", vec![Object::Array(vec![real(3.0), real(2.0)]), 0.into()]));
                }
                ops.push(Operation::new("m", vec![real(*x1), real(y(*y1))]));
                ops.push(Operation::new("l", vec![real(*x2), real(y(*y2))]));
                ops.push(Operation::new("S", vec![]));
                if *dashed {
                    ops.push(Operation::new("d", vec![Object::Array(vec![]), 0.into()]));
                }
            }
            MarkOp::Circle { cx, cy, r, w, fill, col } => {
                if *fill {
                    ops.push(colour("k", col));
                } else {
                    ops.push(colour("K", col));
                    ops.push(Operation::new("w", vec![real(*w)]));
                }
                circle(&mut ops, *cx, y(*cy), *r, if *fill { "f" } else { "S" });
            }
            MarkOp::Poly { pts, col } => {
                ops.push(colour("k", col));
                for (i, (px, py)) in pts.iter().enumerate() {
                    ops.push(Operation::new(if i == 0 { "m" } else { "l" }, vec![real(*px), real(y(*py))]));
                }
                ops.push(Operation::new("f", vec![]));
            }
            MarkOp::Patch { x, y: top, w, h, cmyk } => {
                ops.push(colour("k", cmyk));
                ops.push(Operation::new("re", vec![real(*x), real(y(top + h)), real(*w), real(*h)]));
                ops.push(Operation::new("f", vec![]));
                ops.push(colour("K", &[0.0, 0.0, 0.0, 1.0]));
                ops.push(Operation::new("w", vec![real(0.2)]));
                ops.push(Operation::new("re", vec![real(*x), real(y(top + h)), real(*w), real(*h)]));
                ops.push(Operation::new("S", vec![]));
            }
            MarkOp::Text { ax, ay, turn, dx, base, size, bold, text, col } => {
                ops.push(Operation::new("q", vec![]));
                let m = mul(rotate_cw(f64::from(*turn) * 90.0), translate(*ax, y(*ay)));
                ops.push(Operation::new("cm", m.iter().map(|&v| real(v)).collect()));
                ops.push(colour("k", col));
                ops.push(Operation::new("BT", vec![]));
                ops.push(Operation::new("Tf", vec![Object::Name(if *bold { b"MB".to_vec() } else { b"MF".to_vec() }), real(*size)]));
                ops.push(Operation::new("Td", vec![real(*dx), real(-base)]));
                ops.push(Operation::new("Tj", vec![Object::String(latin1(text), lopdf::StringFormat::Literal)]));
                ops.push(Operation::new("ET", vec![]));
                ops.push(Operation::new("Q", vec![]));
            }
            MarkOp::Rects { ax, ay, turn, rects, col } => {
                ops.push(Operation::new("q", vec![]));
                let m = mul(rotate_cw(f64::from(*turn) * 90.0), translate(*ax, y(*ay)));
                ops.push(Operation::new("cm", m.iter().map(|&v| real(v)).collect()));
                ops.push(colour("k", col));
                for (rx, ry, rw, rh) in rects {
                    ops.push(Operation::new("re", vec![real(*rx), real(-(ry + rh)), real(*rw), real(*rh)]));
                }
                ops.push(Operation::new("f", vec![]));
                ops.push(Operation::new("Q", vec![]));
            }
            MarkOp::Image { ax, ay, turn, dx, dy, w, h, file } => {
                let Some((name, sx, sy)) = pics.get(file) else { continue };
                ops.push(Operation::new("q", vec![]));
                let m = mul(rotate_cw(f64::from(*turn) * 90.0), translate(*ax, y(*ay)));
                ops.push(Operation::new("cm", m.iter().map(|&v| real(v)).collect()));
                ops.push(Operation::new("cm", vec![real(w * sx), real(0.0), real(0.0), real(h * sy), real(*dx), real(-(dy + h))]));
                ops.push(Operation::new("Do", vec![Object::Name(name.as_bytes().to_vec())]));
                ops.push(Operation::new("Q", vec![]));
            }
        }
    }
    ops.push(Operation::new("Q", vec![]));
    ops
}

/// Height / width of a picture or of a PDF's first page, for a "pic" mark.
pub fn mark_pic_aspect(path: &Path) -> Option<f64> {
    if path.extension().is_some_and(|e| e.eq_ignore_ascii_case("pdf")) {
        let d = Document::load(path).ok()?;
        let first = *d.get_pages().values().next()?;
        let b = page_box(&d, first);
        let (w, h) = if b.rotate == 90 || b.rotate == 270 { (b.h, b.w) } else { (b.w, b.h) };
        return (w > 0.0).then(|| h / w);
    }
    let (w, h) = image::ImageReader::open(path).ok()?.with_guessed_format().ok()?.into_dimensions().ok()?;
    (w > 0).then(|| f64::from(h) / f64::from(w))
}

/// Adds the picture or PDF of a "pic" mark to `doc`: an image XObject (scale 1) or
/// the first PDF page as a form (scale 1 / its size). None when it cannot be read.
pub(super) fn load_mark_pic(doc: &mut Document, file: &str, w_pt: f64, h_pt: f64) -> Option<(ObjectId, f64, f64)> {
    let path = Path::new(file);
    let is_pdf = path.extension().is_some_and(|e| e.eq_ignore_ascii_case("pdf"));
    if is_pdf {
        let mut d = Document::load(path).ok()?;
        d.renumber_objects_with(doc.max_id + 1);
        let first = *d.get_pages().values().next()?;
        for key in [&b"MediaBox"[..], b"CropBox", b"Resources", b"Rotate"] {
            if let Some(v) = inherited(&d, first, key) {
                if let Ok(Object::Dictionary(pd)) = d.get_object_mut(first) {
                    pd.set(key.to_vec(), v);
                }
            }
        }
        doc.max_id = doc.max_id.max(d.max_id);
        doc.objects.extend(d.objects);
        let b = page_box(doc, first);
        let (fw, fh) = if b.rotate == 90 || b.rotate == 270 { (b.h, b.w) } else { (b.w, b.h) };
        let id = page_to_form(doc, first).ok()?;
        return (fw > 0.0 && fh > 0.0).then(|| (id, 1.0 / fw, 1.0 / fh));
    }
    let p = super::vdp::pic::prepare(path, w_pt, h_pt, "fit", 300).ok()?;
    let mut d = Dictionary::new();
    d.set("Type", Object::Name(b"XObject".to_vec()));
    d.set("Subtype", Object::Name(b"Image".to_vec()));
    d.set("Width", Object::Integer(i64::from(p.w)));
    d.set("Height", Object::Integer(i64::from(p.h)));
    d.set("BitsPerComponent", Object::Integer(8));
    d.set("ColorSpace", Object::Name(if p.gray { b"DeviceGray".to_vec() } else { b"DeviceRGB".to_vec() }));
    let stream = if let Some(j) = p.jpeg {
        d.set("Filter", Object::Name(b"DCTDecode".to_vec()));
        Stream::new(d, j)
    } else {
        if let Some(a) = p.alpha {
            let mut m = Dictionary::new();
            m.set("Type", Object::Name(b"XObject".to_vec()));
            m.set("Subtype", Object::Name(b"Image".to_vec()));
            m.set("Width", Object::Integer(i64::from(p.w)));
            m.set("Height", Object::Integer(i64::from(p.h)));
            m.set("BitsPerComponent", Object::Integer(8));
            m.set("ColorSpace", Object::Name(b"DeviceGray".to_vec()));
            let mut ms = Stream::new(m, a);
            let _ = ms.compress();
            d.set("SMask", Object::Reference(doc.add_object(Object::Stream(ms))));
        }
        let mut st = Stream::new(d, p.raw);
        let _ = st.compress();
        st
    };
    Some((doc.add_object(Object::Stream(stream)), 1.0, 1.0))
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
    // pictures of "pic" marks, loaded once and shared by every sheet
    let mut pic_ids: HashMap<String, Option<(ObjectId, f64, f64)>> = HashMap::new();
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
                super::book_keep_ratio(s),
            );
            ops.push(Operation::new("q", vec![]));
            ops.push(Operation::new("cm", m.iter().map(|&v| Object::Real(v as f32)).collect()));
            ops.push(Operation::new("Do", vec![Object::Name(name)]));
            ops.push(Operation::new("Q", vec![]));
        }
        let has_text = layout.marks.iter().any(|m| matches!(m, MarkOp::Text { .. }));
        let mut pics = MarkPics::new();
        for m in &layout.marks {
            if let MarkOp::Image { file, w, h, .. } = m {
                let hit = *pic_ids.entry(file.clone()).or_insert_with(|| load_mark_pic(&mut doc, file, *w, *h));
                if let Some((id, sx, sy)) = hit {
                    let name = format!("MI{}", pics.len());
                    xobjects.set(name.clone().into_bytes(), Object::Reference(id));
                    pics.entry(file.clone()).or_insert((name, sx, sy));
                }
            }
        }
        ops.extend(mark_operations(&layout.marks, layout.sheet_w, layout.sheet_h, layout.shift, &pics));
        let content_id = doc.add_object(Object::Stream(Stream::new(
            Dictionary::new(),
            Content { operations: ops }.encode()?,
        )));
        let mut resources = Dictionary::new();
        resources.set("XObject", Object::Dictionary(xobjects));
        if has_text {
            let mut font = Dictionary::new();
            font.set("Type", Object::Name(b"Font".to_vec()));
            font.set("Subtype", Object::Name(b"Type1".to_vec()));
            font.set("BaseFont", Object::Name(b"Helvetica".to_vec()));
            font.set("Encoding", Object::Name(b"WinAnsiEncoding".to_vec()));
            let mut bold = font.clone();
            bold.set("BaseFont", Object::Name(b"Helvetica-Bold".to_vec()));
            let mut fonts = Dictionary::new();
            fonts.set("MF", Object::Dictionary(font));
            fonts.set("MB", Object::Dictionary(bold));
            resources.set("Font", Object::Dictionary(fonts));
        }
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
pub(crate) mod tests {
    use super::*;
    use crate::impose::marks::MarkSpec;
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
    fn new_marks_reach_the_exported_pdf() {
        let dir = std::env::temp_dir().join("vprint_marks_test");
        std::fs::create_dir_all(&dir).unwrap();
        // a picture and a one-page PDF to use as logos
        let png = dir.join("logo.png");
        image::RgbImage::from_fn(40, 20, |x, _| image::Rgb([x as u8 * 6, 80, 160])).save(&png).unwrap();
        let pdf = dir.join("logo.pdf");
        source(1, 50.0, 20.0).doc.clone().save(&pdf).unwrap();
        let mk = |kind: &str| MarkSpec { kind: kind.into(), ..MarkSpec::default() };
        let mut s = Settings { sheet_width_mm: 450.0, sheet_height_mm: 320.0, rows: 2, columns: 2, gap_mm: 6.0, ..Settings::default() };
        s.marks = vec![
            mk("crop"),
            mk("gap"),
            MarkSpec { at: "30".into(), ..mk("perf") },
            MarkSpec { at: "45".into(), dir: 1, ..mk("fold") },
            MarkSpec { code: "qr".into(), text: "{filename} {sheet}".into(), size_mm: 12.0, pos: 8, ..mk("code") },
            MarkSpec { code: "code128".into(), text: "JOB-{sheet}".into(), size_mm: 40.0, pos: 6, ..mk("code") },
            MarkSpec { file: png.to_string_lossy().into(), size_mm: 20.0, aspect: 0.5, pos: 2, ..mk("pic") },
            MarkSpec { file: pdf.to_string_lossy().into(), size_mm: 25.0, aspect: 0.4, pos: 0, ..mk("pic") },
        ];
        s.job_name = "test".into();
        let out = dir.join("marks.pdf");
        impose_to_file(&source(4, 90.0, 120.0), &s, &out).unwrap();
        let doc = Document::load(&out).unwrap();
        let page = *doc.get_pages().values().next().unwrap();
        let res = inherited(&doc, page, b"Resources").unwrap();
        let res = match res { Object::Dictionary(d) => d, Object::Reference(r) => doc.get_dictionary(r).unwrap().clone(), _ => panic!() };
        let xo = match res.get(b"XObject").unwrap() { Object::Dictionary(d) => d.clone(), Object::Reference(r) => doc.get_dictionary(*r).unwrap().clone(), _ => panic!() };
        assert!(xo.has(b"MI0") && xo.has(b"MI1"), "both logos embedded: {xo:?}");
        let content = String::from_utf8_lossy(&doc.get_page_content(page).unwrap()).to_string();
        assert!(content.contains("/MI0 Do") && content.contains("/MI1 Do"));
        assert!(content.matches(" re").count() > 30, "QR modules and bars drawn");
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
    fn booklet_export_writes_front_and_back_sheets() {
        let s = Settings {
            layout_mode: crate::impose::LayoutMode::SaddleStitch,
            sheet_width_mm: 297.0,
            sheet_height_mm: 210.0,
            landscape: true,
            ..Settings::default()
        };
        let out = std::env::temp_dir().join("unikit_booklet_demo.pdf");
        let sum = impose_to_file(&source(8, 148.0, 210.0), &s, &out).unwrap();
        assert_eq!(sum.sheets_written, 4);
        assert_eq!(Source::load(&out).unwrap().page_count(), 4);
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
        let m = placement_matrix(200.0, (100.0, 50.0), 10.0, 20.0, 100.0, 50.0, 0, 0.0, false);
        assert!((m[0] - 1.0).abs() < 1e-9 && (m[3] - 1.0).abs() < 1e-9);
        assert!(m[1].abs() < 1e-9 && m[2].abs() < 1e-9);
        assert!((m[4] - 10.0).abs() < 1e-9);
        assert!((m[5] - (200.0 - 20.0 - 50.0)).abs() < 1e-9);
    }

    #[test]
    fn rotated_90_maps_the_forms_top_left_to_the_boxes_top_right() {
        // A 100x50 form turned 90deg clockwise fills a 50x100 box.
        let m = placement_matrix(300.0, (100.0, 50.0), 0.0, 0.0, 50.0, 100.0, 90, 0.0, false);
        let apply = |x: f64, y: f64| (x * m[0] + y * m[2] + m[4], x * m[1] + y * m[3] + m[5]);
        // form top-left (0,50) ends up at the box's top-right: (50, 300) in PDF space
        let (x, y) = apply(0.0, 50.0);
        assert!((x - 50.0).abs() < 1e-6, "x={x}");
        assert!((y - 300.0).abs() < 1e-6, "y={y}");
        // form bottom-left (0,0) ends up at the box's top-left: (0, 300)
        let (x, y) = apply(0.0, 0.0);
        assert!(x.abs() < 1e-6 && (y - 300.0).abs() < 1e-6, "({x},{y})");
    }

    #[test]
    fn steps_then_impose_with_all_marks_writes_a_readable_pdf() {
        use crate::impose::steps::{PageStep, apply_file};
        let dir = std::env::temp_dir();
        let src_path = dir.join("unikit_steps_src.pdf");
        let stepped = dir.join("unikit_steps_mid.pdf");
        let out = dir.join("unikit_steps_out.pdf");
        let mut d = source(3, 90.0, 55.0).doc;
        d.save(&src_path).unwrap();
        // 3 cards in; keep 1-2, repeat each twice
        let steps = [
            PageStep { kind: "keep".into(), pages: "1-2".into(), ..PageStep::default() },
            PageStep { kind: "clone".into(), pattern: "2".into(), ..PageStep::default() },
        ];
        assert_eq!(apply_file(&src_path, &steps, &stepped).unwrap(), 4);
        let s = Settings {
            rows: 2,
            columns: 2,
            marks: vec![
                MarkSpec { kind: "crop".into(), where_: 0, ink: 0, ..MarkSpec::default() },
                MarkSpec { kind: "target".into(), size_mm: 8.0, distance_mm: 6.0, line_width_pt: 0.4, ink: 0, ..MarkSpec::default() },
                MarkSpec { kind: "bar".into(), distance_mm: 2.0, ..MarkSpec::default() },
                MarkSpec { kind: "text".into(), text: "{filename} · Sheet {sheet} of {sheets}".into(), pos: 6, ..MarkSpec::default() },
            ],
            job_name: "demo".into(),
            sheet_width_mm: 210.0,
            sheet_height_mm: 297.0,
            ..Settings::default()
        };
        let sum = impose_to_file(&Source::load(&stepped).unwrap(), &s, &out).unwrap();
        assert_eq!(sum.sheets_written, 1);
        assert_eq!(Source::load(&out).unwrap().page_count(), 1);
        for p in [src_path, stepped] {
            let _ = std::fs::remove_file(p);
        }
        println!("OUT={}", out.display());
    }
}
