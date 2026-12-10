//! VDP — variable data printing: numbering or a data file (CSV), with text,
//! QR codes and Code 128 barcodes laid on a template page — one record per
//! page (front, and back when duplex). The original delegated this to an
//! external script; this is a native vector implementation of the same job
//! shape (`VdpJob` / `VdpField` / `VdpReport`).

use std::collections::BTreeMap;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::{Deserialize, Serialize};

use super::render::{RenderError, Source, page_to_form};
use super::{PT_PER_MM, mm_to_pt};

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct DataSpec {
    /// "number" or "csv"
    pub kind: String,
    pub start: i64,
    pub step: i64,
    pub count: usize,
    pub pad: usize,
    pub repeat: usize,
    pub prefix: String,
    pub suffix: String,
    pub path: String,
}

impl Default for DataSpec {
    fn default() -> Self {
        Self { kind: "number".into(), start: 1, step: 1, count: 100, pad: 4, repeat: 1, prefix: String::new(), suffix: String::new(), path: String::new() }
    }
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Field {
    /// "text", "number", "qr" or "barcode"
    pub kind: String,
    pub name: String,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    /// Content; `{column}` is replaced per record.
    pub text: String,
    pub font: String,
    pub bold: bool,
    pub italic: bool,
    pub underline: bool,
    pub size: f64,
    pub align: String,
    pub valign: String,
    /// "shrink" keeps the line inside the box by lowering the size
    pub fit: String,
    pub min_size: f64,
    pub rotate: i32,
    pub color: String,
    pub level: String,
    pub text_below: bool,
}

impl Default for Field {
    fn default() -> Self {
        Self {
            kind: "text".into(),
            name: String::new(),
            x: 10.0,
            y: 10.0,
            w: 40.0,
            h: 10.0,
            text: String::new(),
            font: "Helvetica".into(),
            bold: false,
            italic: false,
            underline: false,
            size: 12.0,
            align: "left".into(),
            valign: "middle".into(),
            fit: String::new(),
            min_size: 6.0,
            rotate: 0,
            color: "#000000".into(),
            level: "M".into(),
            text_below: true,
        }
    }
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Job {
    pub page_w_mm: f64,
    pub page_h_mm: f64,
    pub template: String,
    pub duplex: bool,
    pub data: DataSpec,
    pub front: Vec<Field>,
    pub back: Vec<Field>,
    /// 1-based; 0 = to the end
    pub record_from: usize,
    pub record_to: usize,
}

impl Default for Job {
    fn default() -> Self {
        Self {
            page_w_mm: 148.0,
            page_h_mm: 105.0,
            template: String::new(),
            duplex: false,
            data: DataSpec::default(),
            front: Vec::new(),
            back: Vec::new(),
            record_from: 1,
            record_to: 0,
        }
    }
}

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Report {
    pub shrunk: usize,
    pub overflow: usize,
    pub bad_codes: usize,
    /// field name -> records where it came out empty
    pub empty: BTreeMap<String, usize>,
    pub samples: Vec<String>,
}

impl Report {
    pub fn clean(&self) -> bool {
        self.shrunk == 0 && self.overflow == 0 && self.bad_codes == 0 && self.empty.is_empty()
    }
    fn note(&mut self, s: String) {
        if self.samples.len() < 12 {
            self.samples.push(s);
        }
    }
}

pub type Record = BTreeMap<String, String>;

/// Column names and row count of a data file (for the "place a column" chips).
pub fn csv_columns(path: &str) -> Result<(Vec<String>, usize), RenderError> {
    let mut rd = csv::ReaderBuilder::new().flexible(true).from_path(path).map_err(|e| RenderError::Message(e.to_string()))?;
    let cols: Vec<String> = rd.headers().map_err(|e| RenderError::Message(e.to_string()))?.iter().map(|s| s.trim().to_string()).collect();
    Ok((cols, rd.records().count()))
}

/// Every record the job will print (after "copies of each record").
pub fn records(d: &DataSpec) -> Result<Vec<Record>, RenderError> {
    let mut out = Vec::new();
    if d.kind == "csv" {
        let mut rd = csv::ReaderBuilder::new().flexible(true).from_path(&d.path).map_err(|e| RenderError::Message(e.to_string()))?;
        let cols: Vec<String> = rd.headers().map_err(|e| RenderError::Message(e.to_string()))?.iter().map(|s| s.trim().to_lowercase()).collect();
        for r in rd.records() {
            let r = r.map_err(|e| RenderError::Message(e.to_string()))?;
            let mut rec = Record::new();
            for (i, c) in cols.iter().enumerate() {
                rec.insert(c.clone(), r.get(i).unwrap_or("").trim().to_string());
            }
            out.push(rec);
        }
    } else {
        for i in 0..d.count.max(1) {
            let n = d.start + d.step.max(1) * i as i64;
            let digits = format!("{:0>w$}", n, w = d.pad);
            let mut rec = Record::new();
            rec.insert("number".into(), format!("{}{}{}", d.prefix, digits, d.suffix));
            rec.insert("n".into(), n.to_string());
            out.push(rec);
        }
    }
    let rep = d.repeat.max(1);
    if rep > 1 {
        out = out.into_iter().flat_map(|r| std::iter::repeat_n(r, rep)).collect();
    }
    Ok(out)
}

fn fill(text: &str, rec: &Record, index: usize, empty: &mut bool) -> String {
    let mut out = String::new();
    let mut rest = text;
    while let Some(a) = rest.find('{') {
        out.push_str(&rest[..a]);
        match rest[a..].find('}') {
            Some(b) => {
                let key = rest[a + 1..a + b].trim().to_lowercase();
                let val = match key.as_str() {
                    "#" | "record" => (index + 1).to_string(),
                    k => rec.get(k).cloned().unwrap_or_default(),
                };
                if val.is_empty() && key != "#" && key != "record" {
                    *empty = true;
                }
                out.push_str(&val);
                rest = &rest[a + b + 1..];
            }
            None => {
                out.push_str(&rest[a..]);
                rest = "";
            }
        }
    }
    out.push_str(rest);
    out
}

const HELV: [u16; 95] = [
    278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584,
    556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278,
    469, 556, 333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260,
    334, 584,
];

fn base_font(f: &Field) -> &'static str {
    match (f.font.to_lowercase().as_str(), f.bold, f.italic) {
        ("times" | "times new roman" | "serif", false, false) => "Times-Roman",
        ("times" | "times new roman" | "serif", true, false) => "Times-Bold",
        ("times" | "times new roman" | "serif", false, true) => "Times-Italic",
        ("times" | "times new roman" | "serif", true, true) => "Times-BoldItalic",
        ("courier" | "courier new" | "mono", false, false) => "Courier",
        ("courier" | "courier new" | "mono", true, false) => "Courier-Bold",
        ("courier" | "courier new" | "mono", false, true) => "Courier-Oblique",
        ("courier" | "courier new" | "mono", true, true) => "Courier-BoldOblique",
        (_, false, false) => "Helvetica",
        (_, true, false) => "Helvetica-Bold",
        (_, false, true) => "Helvetica-Oblique",
        (_, true, true) => "Helvetica-BoldOblique",
    }
}

/// Width of `text` at `size` pt (standard Helvetica metrics; Times and Courier approximated).
pub fn text_width(text: &str, size: f64, f: &Field) -> f64 {
    let font = base_font(f);
    let units: f64 = text
        .chars()
        .map(|c| {
            let u = if font.starts_with("Courier") {
                600.0
            } else {
                let base = if (' '..='~').contains(&c) { f64::from(HELV[c as usize - 32]) } else { 556.0 };
                let k = if font.starts_with("Times") { 0.9 } else { 1.0 };
                base * k * if f.bold { 1.06 } else { 1.0 }
            };
            u
        })
        .sum();
    units * size / 1000.0
}

fn rgb(c: &str) -> (f64, f64, f64) {
    let t = c.trim().trim_start_matches('#');
    u32::from_str_radix(t, 16).ok().filter(|_| t.len() == 6).map_or((0.0, 0.0, 0.0), |v| {
        (f64::from(v >> 16 & 255) / 255.0, f64::from(v >> 8 & 255) / 255.0, f64::from(v & 255) / 255.0)
    })
}

fn r(v: f64) -> Object {
    Object::Real(v as f32)
}

fn op(n: &str, a: &[f64]) -> Operation {
    Operation::new(n, a.iter().map(|&v| r(v)).collect())
}

fn latin1(s: &str) -> Vec<u8> {
    s.chars().map(|c| if (c as u32) < 256 { c as u32 as u8 } else { b'?' }).collect()
}

fn font_key(name: &str) -> String {
    format!("F{}", name.replace('-', ""))
}

/// Draws one field into `ops`; box (x,y,w,h) in mm, y down, on a page `ph` pt tall.
fn draw_field(ops: &mut Vec<Operation>, f: &Field, value: &str, ph: f64, fonts: &mut BTreeMap<String, String>, rep: &mut Report, rec_no: usize) {
    let (x, y, w, h) = (mm_to_pt(f.x), mm_to_pt(f.y), mm_to_pt(f.w), mm_to_pt(f.h));
    let (cx, cy) = (x + w / 2.0, ph - (y + h / 2.0));
    let rot = f.rotate.rem_euclid(360);
    let (cw, ch) = if rot == 90 || rot == 270 { (h, w) } else { (w, h) };
    let (s, c) = (f64::from(rot).to_radians().sin(), f64::from(rot).to_radians().cos());
    ops.push(Operation::new("q", vec![]));
    ops.push(op("cm", &[c, -s, s, c, cx, cy]));
    ops.push(op("re", &[-cw / 2.0, -ch / 2.0, cw, ch]));
    ops.push(Operation::new("W", vec![]));
    ops.push(Operation::new("n", vec![]));
    let (cr, cg, cb) = rgb(&f.color);
    ops.push(op("rg", &[cr, cg, cb]));
    ops.push(op("RG", &[cr, cg, cb]));
    match f.kind.as_str() {
        "qr" => {
            use qrcode::{Color, EcLevel, QrCode};
            let lvl = match f.level.to_uppercase().as_str() {
                "L" => EcLevel::L,
                "Q" => EcLevel::Q,
                "H" => EcLevel::H,
                _ => EcLevel::M,
            };
            match QrCode::with_error_correction_level(value.as_bytes(), lvl) {
                Ok(code) if !value.is_empty() => {
                    let n = code.width();
                    let side = cw.min(ch);
                    let m = side / n as f64;
                    let colors = code.to_colors();
                    for (i, col) in colors.iter().enumerate() {
                        if *col == Color::Dark {
                            let (gx, gy) = ((i % n) as f64, (i / n) as f64);
                            ops.push(op("re", &[-side / 2.0 + gx * m, side / 2.0 - (gy + 1.0) * m, m + 0.02, m + 0.02]));
                        }
                    }
                    ops.push(Operation::new("f", vec![]));
                }
                _ => {
                    rep.bad_codes += 1;
                    rep.note(format!("record {rec_no}: QR “{}” can't be made", f.name));
                }
            }
        }
        "barcode" => {
            use barcoders::sym::code128::Code128;
            let enc = if value.is_empty() { None } else { Code128::new(format!("\u{0181}{value}")).ok().map(|b| b.encode()) };
            match enc {
                Some(mods) => {
                    let label = if f.text_below { (ch * 0.22).min(ch.max(0.0)) } else { 0.0 };
                    let bw = cw / mods.len() as f64;
                    let top = ch / 2.0;
                    let mut i = 0;
                    while i < mods.len() {
                        if mods[i] == 1 {
                            let j = (i..mods.len()).find(|&k| mods[k] == 0).unwrap_or(mods.len());
                            ops.push(op("re", &[-cw / 2.0 + i as f64 * bw, -ch / 2.0 + label, (j - i) as f64 * bw, top * 2.0 - label]));
                            i = j;
                        } else {
                            i += 1;
                        }
                    }
                    ops.push(Operation::new("f", vec![]));
                    if f.text_below && label > 2.0 {
                        let size = (label * 0.85).min(10.0);
                        let key = font_key("Helvetica");
                        fonts.insert(key.clone(), "Helvetica".into());
                        let tw = text_width(value, size, &Field::default());
                        ops.push(Operation::new("BT", vec![]));
                        ops.push(Operation::new("Tf", vec![Object::Name(key.into_bytes()), r(size)]));
                        ops.push(op("Td", &[-tw / 2.0, -ch / 2.0 + label * 0.2]));
                        ops.push(Operation::new("Tj", vec![Object::string_literal(latin1(value))]));
                        ops.push(Operation::new("ET", vec![]));
                    }
                }
                None => {
                    rep.bad_codes += 1;
                    rep.note(format!("record {rec_no}: barcode “{}” can't be made from “{value}”", f.name));
                }
            }
        }
        _ => {
            let base = base_font(f);
            let key = font_key(base);
            fonts.insert(key.clone(), base.to_string());
            let lines: Vec<&str> = value.split('\n').collect();
            let mut size = f.size.max(1.0);
            let widest = |sz: f64| lines.iter().map(|l| text_width(l, sz, f)).fold(0.0, f64::max);
            if f.fit == "shrink" && widest(size) > cw {
                let min = f.min_size.max(1.0).min(size);
                while size > min && widest(size) > cw {
                    size = (size - 0.25).max(min);
                }
                rep.shrunk += 1;
                rep.note(format!("record {rec_no}: “{}” shrunk to {size:.1} pt", f.name));
            }
            if widest(size) > cw + 0.5 || lines.len() as f64 * size * 1.2 > ch + 0.5 {
                rep.overflow += 1;
                rep.note(format!("record {rec_no}: “{}” doesn't fit its box", f.name));
            }
            let block = lines.len() as f64 * size * 1.2;
            let top = match f.valign.as_str() {
                "top" => ch / 2.0,
                "bottom" => -ch / 2.0 + block,
                _ => block / 2.0,
            };
            for (i, line) in lines.iter().enumerate() {
                let tw = text_width(line, size, f);
                let lx = match f.align.as_str() {
                    "center" => -tw / 2.0,
                    "right" => cw / 2.0 - tw,
                    _ => -cw / 2.0,
                };
                let by = top - size * 0.95 - i as f64 * size * 1.2;
                ops.push(Operation::new("BT", vec![]));
                ops.push(Operation::new("Tf", vec![Object::Name(key.clone().into_bytes()), r(size)]));
                ops.push(op("Td", &[lx, by]));
                ops.push(Operation::new("Tj", vec![Object::string_literal(latin1(line))]));
                ops.push(Operation::new("ET", vec![]));
                if f.underline && !line.is_empty() {
                    ops.push(op("w", &[(size * 0.06).max(0.3)]));
                    ops.push(op("m", &[lx, by - size * 0.12]));
                    ops.push(op("l", &[lx + tw, by - size * 0.12]));
                    ops.push(Operation::new("S", vec![]));
                }
            }
        }
    }
    ops.push(Operation::new("Q", vec![]));
}

/// Builds the PDF. `only` = Some(i) makes just record `i` (0-based) — the live preview.
pub fn build(job: &Job, only: Option<usize>) -> Result<(Document, usize, Report), RenderError> {
    let recs = records(&job.data)?;
    if recs.is_empty() {
        return Err(RenderError::Message("The data file has no rows.".into()));
    }
    let (from, to) = (job.record_from.max(1) - 1, if job.record_to == 0 { recs.len() } else { job.record_to.min(recs.len()) });
    let idx: Vec<usize> = match only {
        Some(i) => vec![i.min(recs.len() - 1)],
        None => (from..to.max(from)).collect(),
    };

    let (mut doc, tpl_forms, (pw, ph)) = if job.template.is_empty() {
        let d = Document::with_version("1.5");
        (d, Vec::new(), (mm_to_pt(job.page_w_mm), mm_to_pt(job.page_h_mm)))
    } else {
        let src = Source::load(std::path::Path::new(&job.template))?;
        let mut d = src.doc.clone();
        let forms: Vec<ObjectId> = src.page_ids.iter().take(2).map(|&id| page_to_form(&mut d, id)).collect::<Result<_, _>>()?;
        (d, forms, src.sizes[0])
    };
    let root = match doc.catalog().ok().and_then(|c| c.get(b"Pages").ok().cloned()).and_then(|o| o.as_reference().ok()) {
        Some(id) => id,
        None => {
            let pages = doc.new_object_id();
            let mut p = Dictionary::new();
            p.set("Type", Object::Name(b"Pages".to_vec()));
            doc.objects.insert(pages, Object::Dictionary(p));
            let mut cat = Dictionary::new();
            cat.set("Type", Object::Name(b"Catalog".to_vec()));
            cat.set("Pages", Object::Reference(pages));
            let cid = doc.add_object(Object::Dictionary(cat));
            doc.trailer.set("Root", Object::Reference(cid));
            pages
        }
    };
    let mut rep = Report::default();
    let mut kids = Vec::new();
    for &i in &idx {
        let sides: Vec<(&Vec<Field>, Option<ObjectId>)> = if job.duplex {
            vec![(&job.front, tpl_forms.first().copied()), (&job.back, tpl_forms.get(1).copied())]
        } else {
            vec![(&job.front, tpl_forms.first().copied())]
        };
        for (fields, tpl) in sides {
            let mut ops = Vec::new();
            let mut xo = Dictionary::new();
            if let Some(t) = tpl {
                xo.set("T0", Object::Reference(t));
                ops.push(Operation::new("q", vec![]));
                ops.push(Operation::new("Do", vec![Object::Name(b"T0".to_vec())]));
                ops.push(Operation::new("Q", vec![]));
            }
            let mut fonts = BTreeMap::new();
            for f in fields {
                let mut empty = false;
                let value = fill(&f.text, &recs[i], i, &mut empty);
                if empty || value.is_empty() {
                    *rep.empty.entry(if f.name.is_empty() { f.kind.clone() } else { f.name.clone() }).or_insert(0) += 1;
                }
                draw_field(&mut ops, f, &value, ph, &mut fonts, &mut rep, i + 1);
            }
            let content = doc.add_object(Object::Stream(Stream::new(Dictionary::new(), Content { operations: ops }.encode()?)));
            let mut res = Dictionary::new();
            res.set("XObject", Object::Dictionary(xo));
            let mut fd = Dictionary::new();
            for (k, base) in &fonts {
                let mut f = Dictionary::new();
                f.set("Type", Object::Name(b"Font".to_vec()));
                f.set("Subtype", Object::Name(b"Type1".to_vec()));
                f.set("BaseFont", Object::Name(base.clone().into_bytes()));
                f.set("Encoding", Object::Name(b"WinAnsiEncoding".to_vec()));
                fd.set(k.clone(), Object::Dictionary(f));
            }
            res.set("Font", Object::Dictionary(fd));
            let mut page = Dictionary::new();
            page.set("Type", Object::Name(b"Page".to_vec()));
            page.set("Parent", Object::Reference(root));
            page.set("MediaBox", Object::Array(vec![r(0.0), r(0.0), r(pw), r(ph)]));
            page.set("Resources", Object::Dictionary(res));
            page.set("Contents", Object::Reference(content));
            kids.push(Object::Reference(doc.add_object(Object::Dictionary(page))));
        }
    }
    let n = kids.len();
    if let Some(Object::Dictionary(d)) = doc.objects.get_mut(&root) {
        d.set("Kids", Object::Array(kids));
        d.set("Count", Object::Integer(n as i64));
        d.remove(b"Rotate");
        d.remove(b"MediaBox");
    }
    doc.prune_objects();
    Ok((doc, idx.len(), rep))
}

/// Total records the job will print (for the readout).
pub fn record_count(job: &Job) -> Result<usize, RenderError> {
    Ok(records(&job.data)?.len())
}

#[allow(dead_code)]
const _: f64 = PT_PER_MM;

#[cfg(test)]
mod tests {
    use super::*;

    fn num_job() -> Job {
        Job {
            data: DataSpec { start: 98, count: 5, pad: 4, prefix: "A-".into(), ..Default::default() },
            front: vec![Field { text: "No. {number}".into(), w: 60.0, ..Default::default() }],
            ..Default::default()
        }
    }

    #[test]
    fn numbering_pads_prefixes_and_repeats() {
        let d = DataSpec { start: 98, count: 3, pad: 4, prefix: "A-".into(), repeat: 2, ..Default::default() };
        let r = records(&d).unwrap();
        let v: Vec<&str> = r.iter().map(|x| x["number"].as_str()).collect();
        assert_eq!(v, ["A-0098", "A-0098", "A-0099", "A-0099", "A-0100", "A-0100"]);
    }

    #[test]
    fn csv_columns_become_placeholders() {
        let p = std::env::temp_dir().join("vp_vdp.csv");
        std::fs::write(&p, "Name,City\nAsha,Pune\nRavi,\n").unwrap();
        let (cols, rows) = csv_columns(p.to_str().unwrap()).unwrap();
        assert_eq!((cols, rows), (vec!["Name".to_string(), "City".to_string()], 2));
        let recs = records(&DataSpec { kind: "csv".into(), path: p.to_string_lossy().into(), ..Default::default() }).unwrap();
        let mut empty = false;
        assert_eq!(fill("{Name} / {city}", &recs[0], 0, &mut empty), "Asha / Pune");
        assert!(!empty);
        fill("{city}", &recs[1], 1, &mut empty);
        assert!(empty);
    }

    #[test]
    fn one_page_per_record_two_when_duplex_and_range_limits() {
        let (doc, n, rep) = build(&num_job(), None).unwrap();
        assert_eq!((doc.get_pages().len(), n), (5, 5));
        assert!(rep.clean());
        let mut j = num_job();
        j.duplex = true;
        j.record_from = 2;
        j.record_to = 3;
        let (doc, n, _) = build(&j, None).unwrap();
        assert_eq!((doc.get_pages().len(), n), (4, 2));
    }

    #[test]
    fn long_text_shrinks_then_reports_overflow() {
        let mut j = num_job();
        j.front[0] = Field { text: "A very long name that cannot fit".into(), w: 20.0, size: 14.0, fit: "shrink".into(), min_size: 6.0, ..Default::default() };
        let (_, _, rep) = build(&j, Some(0)).unwrap();
        assert!(rep.shrunk == 1 && rep.overflow == 1, "{rep:?}");
    }

    #[test]
    fn qr_and_barcode_are_drawn_and_bad_codes_counted() {
        let mut j = num_job();
        j.front = vec![
            Field { kind: "qr".into(), text: "{number}".into(), w: 20.0, h: 20.0, ..Default::default() },
            Field { kind: "barcode".into(), text: "{number}".into(), y: 40.0, w: 50.0, h: 15.0, ..Default::default() },
            Field { kind: "barcode".into(), text: "ÄÖ€".into(), y: 60.0, ..Default::default() },
        ];
        let (doc, _, rep) = build(&j, Some(0)).unwrap();
        assert_eq!(rep.bad_codes, 1, "{rep:?}");
        let out = std::env::temp_dir().join("unikit_vdp_demo.pdf");
        let mut doc = doc;
        doc.save(&out).unwrap();
        assert_eq!(Source::load(&out).unwrap().page_count(), 1);
    }

    #[test]
    fn text_width_uses_helvetica_metrics() {
        let w = text_width("Hello", 10.0, &Field::default());
        assert!((w - (722.0 + 556.0 + 222.0 + 222.0 + 556.0) * 10.0 / 1000.0).abs() < 1e-9);
    }
}
