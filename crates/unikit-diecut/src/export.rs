//! Exports at exact 1:1. Every format keeps the line kinds apart:
//!
//! * **SVG** — size in mm, viewBox in mm, one `<g>` layer per kind (Inkscape layer attributes).
//! * **PDF** — page = sheet + margin, one optional-content layer per kind; cut lines are stroked
//!   in a `CutContour` spot colour and creases in `Crease`, the names RIPs and cutting software
//!   look for.
//! * **DXF** — AutoCAD R12 ASCII, millimetres, one layer per kind, polylines (y up).

use std::fmt::Write as _;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, Stream};
use serde::Deserialize;

use crate::Error;
use crate::model::{Dieline, Kind, Line};

const PT: f64 = 72.0 / 25.4;

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct ExportOpts {
    /// kinds to include; empty = all except guides
    pub layers: Vec<Kind>,
    /// space around the sheet on PDF / SVG pages (mm)
    pub margin: f64,
    /// draw the dimension labels (PDF / SVG only)
    pub dims: bool,
}

impl Default for ExportOpts {
    fn default() -> Self {
        Self { layers: vec![], margin: 5.0, dims: false }
    }
}

impl ExportOpts {
    fn wants(&self, k: Kind) -> bool {
        if self.layers.is_empty() { k != Kind::Guide } else { self.layers.contains(&k) }
    }
}

pub fn colour(k: Kind) -> &'static str {
    match k {
        Kind::Cut => "#1f3fbf",
        Kind::Crease => "#d92d2d",
        Kind::Perf => "#8a3fbf",
        Kind::Glue => "#9a9aa2",
        Kind::Bleed => "#1f9d55",
        Kind::Guide => "#00a3c4",
    }
}

fn dash_mm(k: Kind) -> Option<(f64, f64)> {
    match k {
        Kind::Crease => Some((3.0, 1.5)),
        Kind::Perf => Some((1.0, 1.0)),
        Kind::Guide => Some((1.0, 2.0)),
        _ => None,
    }
}

/* ───────── SVG ───────── */

fn path_d(l: &Line, m: f64) -> String {
    let mut s = String::new();
    for (i, p) in l.pts.iter().enumerate() {
        let _ = write!(s, "{}{:.3} {:.3}", if i == 0 { "M" } else { " L" }, p[0] + m, p[1] + m);
    }
    if l.closed {
        s.push_str(" Z");
    }
    s
}

pub fn svg(d: &Dieline, o: &ExportOpts) -> String {
    let m = o.margin;
    let (w, h) = (d.width + 2.0 * m, d.height + 2.0 * m);
    let mut s = String::new();
    let _ = writeln!(s, r#"<?xml version="1.0" encoding="UTF-8"?>"#);
    let _ = writeln!(
        s,
        r#"<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="{w:.3}mm" height="{h:.3}mm" viewBox="0 0 {w:.3} {h:.3}">"#
    );
    let _ = writeln!(s, "<title>Vprint dieline — 1:1, units mm</title>");
    for k in Kind::ALL {
        if !o.wants(k) {
            continue;
        }
        let lines: Vec<&Line> = d.lines_of(k).collect();
        if lines.is_empty() {
            continue;
        }
        let dash = dash_mm(k).map(|(a, b)| format!(r#" stroke-dasharray="{a} {b}""#)).unwrap_or_default();
        let fill = if k == Kind::Glue { r##"fill="#9a9aa2" fill-opacity="0.25""## } else { r#"fill="none""# };
        let _ = writeln!(s, r#"<g id="{}" inkscape:groupmode="layer" inkscape:label="{}" stroke="{}" stroke-width="0.25" {fill}{dash}>"#, k.name().to_lowercase(), k.name(), colour(k));
        for l in lines {
            let _ = writeln!(s, r#"<path d="{}"/>"#, path_d(l, m));
        }
        let _ = writeln!(s, "</g>");
    }
    if o.dims && !d.dims.is_empty() {
        let _ = writeln!(s, r##"<g id="dimensions" inkscape:groupmode="layer" inkscape:label="Dimensions" fill="#555" font-family="sans-serif" font-size="3">"##);
        for dm in &d.dims {
            let (a, b) = (dm.a, dm.b);
            let len = crate::geom::dist(a, b);
            let _ = writeln!(
                s,
                r##"<line x1="{:.3}" y1="{:.3}" x2="{:.3}" y2="{:.3}" stroke="#555" stroke-width="0.15"/><text x="{:.3}" y="{:.3}" text-anchor="middle">{} {:.1} mm</text>"##,
                a[0] + m, a[1] + m, b[0] + m, b[1] + m, (a[0] + b[0]) / 2.0 + m, (a[1] + b[1]) / 2.0 + m - 1.0, dm.label, len
            );
        }
        let _ = writeln!(s, "</g>");
    }
    s.push_str("</svg>\n");
    s
}

/* ───────── PDF ───────── */

fn real(v: f64) -> Object {
    Object::Real(v as f32)
}

pub fn pdf(d: &Dieline, o: &ExportOpts) -> Result<Vec<u8>, Error> {
    pdf_pages(std::slice::from_ref(d), o)
}

/// One page per dieline (a gang sheet with several sheets becomes one PDF).
pub fn pdf_pages(sheets: &[Dieline], o: &ExportOpts) -> Result<Vec<u8>, Error> {
    let m = o.margin;
    let mut doc = Document::with_version("1.6");
    let pages_id = doc.new_object_id();

    // spot colours: tint → CMYK alternate
    let mut colour_spaces = Dictionary::new();
    let sep = |doc: &mut Document, name: &str, cmyk: [f64; 4]| {
        let mut f = Dictionary::new();
        f.set("FunctionType", 2);
        f.set("Domain", vec![real(0.0), real(1.0)]);
        f.set("C0", vec![real(0.0), real(0.0), real(0.0), real(0.0)]);
        f.set("C1", cmyk.iter().map(|&v| real(v)).collect::<Vec<_>>());
        f.set("N", 1);
        let fid = doc.add_object(f);
        Object::Array(vec![Object::Name(b"Separation".to_vec()), Object::Name(name.as_bytes().to_vec()), Object::Name(b"DeviceCMYK".to_vec()), Object::Reference(fid)])
    };
    colour_spaces.set("CsCut", sep(&mut doc, "CutContour", [0.0, 1.0, 0.0, 0.0]));
    colour_spaces.set("CsCrease", sep(&mut doc, "Crease", [1.0, 0.0, 0.0, 0.0]));
    colour_spaces.set("CsPerf", sep(&mut doc, "Perforation", [0.5, 1.0, 0.0, 0.0]));

    // one optional-content layer per kind that appears anywhere, shared by every page
    let mut ocgs = Vec::new();
    let mut props = Dictionary::new();
    for (i, k) in Kind::ALL.iter().copied().enumerate() {
        if !o.wants(k) || !sheets.iter().any(|d| d.lines_of(k).next().is_some()) {
            continue;
        }
        let mut g = Dictionary::new();
        g.set("Type", Object::Name(b"OCG".to_vec()));
        g.set("Name", Object::string_literal(k.name()));
        let gid = doc.add_object(g);
        ocgs.push(Object::Reference(gid));
        props.set(format!("oc{i}").into_bytes(), Object::Reference(gid));
    }

    let mut kids = Vec::new();
    for d in sheets {
        let (w, h) = ((d.width + 2.0 * m) * PT, (d.height + 2.0 * m) * PT);
        let mut ops: Vec<Operation> = Vec::new();
        // PDF y goes up: flip the drawing
        ops.push(Operation::new("cm", vec![real(PT), real(0.0), real(0.0), real(-PT), real(m * PT), real(h - m * PT)]));
        for (i, k) in Kind::ALL.iter().copied().enumerate() {
            if !o.wants(k) {
                continue;
            }
            let lines: Vec<&Line> = d.lines_of(k).collect();
            if lines.is_empty() {
                continue;
            }
            ops.push(Operation::new("BDC", vec![Object::Name(b"OC".to_vec()), Object::Name(format!("oc{i}").into_bytes())]));
            ops.push(Operation::new("q", vec![]));
            ops.push(Operation::new("w", vec![real(0.25)]));
            ops.push(Operation::new("J", vec![1.into()]));
            ops.push(Operation::new("j", vec![1.into()]));
            match k {
                Kind::Cut | Kind::Crease | Kind::Perf => {
                    let cs = match k {
                        Kind::Cut => "CsCut",
                        Kind::Crease => "CsCrease",
                        _ => "CsPerf",
                    };
                    ops.push(Operation::new("CS", vec![Object::Name(cs.as_bytes().to_vec())]));
                    ops.push(Operation::new("SCN", vec![real(1.0)]));
                }
                Kind::Bleed => ops.push(Operation::new("K", vec![real(0.7), real(0.0), real(0.9), real(0.0)])),
                Kind::Glue => {
                    ops.push(Operation::new("K", vec![real(0.0), real(0.0), real(0.0), real(0.45)]));
                    ops.push(Operation::new("k", vec![real(0.0), real(0.0), real(0.0), real(0.12)]));
                }
                Kind::Guide => ops.push(Operation::new("K", vec![real(0.8), real(0.0), real(0.1), real(0.0)])),
            }
            if let Some((a, b)) = dash_mm(k) {
                ops.push(Operation::new("d", vec![Object::Array(vec![real(a), real(b)]), 0.into()]));
            }
            for l in lines {
                for (j, p) in l.pts.iter().enumerate() {
                    ops.push(Operation::new(if j == 0 { "m" } else { "l" }, vec![real(p[0]), real(p[1])]));
                }
                if l.closed {
                    ops.push(Operation::new("h", vec![]));
                }
                ops.push(Operation::new(if k == Kind::Glue { "B" } else { "S" }, vec![]));
            }
            ops.push(Operation::new("Q", vec![]));
            ops.push(Operation::new("EMC", vec![]));
        }
        let bytes = Content { operations: ops }.encode().map_err(|e| Error::Export(e.to_string()))?;
        let cid = doc.add_object(Stream::new(Dictionary::new(), bytes));
        let mut res = Dictionary::new();
        res.set("ColorSpace", colour_spaces.clone());
        res.set("Properties", props.clone());
        let mut page = Dictionary::new();
        page.set("Type", Object::Name(b"Page".to_vec()));
        page.set("Parent", Object::Reference(pages_id));
        page.set("MediaBox", vec![real(0.0), real(0.0), real(w), real(h)]);
        let tb = [m * PT, m * PT, w - m * PT, h - m * PT];
        page.set("TrimBox", tb.iter().map(|&v| real(v)).collect::<Vec<_>>());
        page.set("Resources", res);
        page.set("Contents", Object::Reference(cid));
        kids.push(Object::Reference(doc.add_object(page)));
    }
    let mut pages = Dictionary::new();
    pages.set("Type", Object::Name(b"Pages".to_vec()));
    pages.set("Count", kids.len() as i64);
    pages.set("Kids", kids);
    doc.objects.insert(pages_id, Object::Dictionary(pages));
    let mut ocp = Dictionary::new();
    ocp.set("OCGs", ocgs.clone());
    let mut dflt = Dictionary::new();
    dflt.set("Order", ocgs);
    ocp.set("D", dflt);
    let mut cat = Dictionary::new();
    cat.set("Type", Object::Name(b"Catalog".to_vec()));
    cat.set("Pages", Object::Reference(pages_id));
    cat.set("OCProperties", ocp);
    let cat_id = doc.add_object(cat);
    doc.trailer.set("Root", Object::Reference(cat_id));
    let mut info = Dictionary::new();
    info.set("Title", Object::string_literal("Vprint dieline (1:1)"));
    info.set("Creator", Object::string_literal("Vprint Die Cut Studio"));
    let iid = doc.add_object(info);
    doc.trailer.set("Info", Object::Reference(iid));
    doc.compress();
    let mut out = Vec::new();
    doc.save_to(&mut out).map_err(|e| Error::Export(e.to_string()))?;
    Ok(out)
}

/// Writes a dieline (or every sheet of a gang) in the chosen format. SVG and DXF hold one sheet
/// each, so sheets after the first go to `name-2.svg`, `name-3.svg`, …; returns the files written.
pub fn write(sheets: &[Dieline], format: &str, path: &std::path::Path, o: &ExportOpts) -> Result<Vec<String>, Error> {
    if sheets.is_empty() {
        return Err(Error::Export("Nothing to export.".into()));
    }
    if format == "pdf" {
        std::fs::write(path, pdf_pages(sheets, o)?)?;
        return Ok(vec![path.display().to_string()]);
    }
    let mut out = Vec::new();
    for (i, d) in sheets.iter().enumerate() {
        let p = if i == 0 {
            path.to_path_buf()
        } else {
            let stem = path.file_stem().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();
            let ext = path.extension().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();
            path.with_file_name(format!("{stem}-{}.{ext}", i + 1))
        };
        let text = match format {
            "svg" => svg(d, o),
            "dxf" => dxf(d, o),
            other => return Err(Error::Export(format!("Unknown export format “{other}”."))),
        };
        std::fs::write(&p, text)?;
        out.push(p.display().to_string());
    }
    Ok(out)
}

/* ───────── DXF (R12) ───────── */

fn dxf_layer(k: Kind) -> (&'static str, i32, &'static str) {
    match k {
        Kind::Cut => ("CUT", 5, "CONTINUOUS"),
        Kind::Crease => ("CREASE", 1, "DASHED"),
        Kind::Perf => ("PERF", 6, "DOTTED"),
        Kind::Glue => ("GLUE", 8, "CONTINUOUS"),
        Kind::Bleed => ("BLEED", 3, "CONTINUOUS"),
        Kind::Guide => ("GUIDE", 4, "DOTTED"),
    }
}

pub fn dxf(d: &Dieline, o: &ExportOpts) -> String {
    let mut s = String::new();
    let mut put = |code: i32, v: &str| {
        let _ = writeln!(s, "{code}\n{v}");
    };
    let f = |v: f64| format!("{v:.4}");
    put(0, "SECTION");
    put(2, "HEADER");
    put(9, "$ACADVER");
    put(1, "AC1009");
    put(9, "$INSUNITS");
    put(70, "4");
    put(9, "$MEASUREMENT");
    put(70, "1");
    put(9, "$EXTMIN");
    put(10, "0.0");
    put(20, "0.0");
    put(9, "$EXTMAX");
    put(10, &f(d.width));
    put(20, &f(d.height));
    put(0, "ENDSEC");
    put(0, "SECTION");
    put(2, "TABLES");
    put(0, "TABLE");
    put(2, "LTYPE");
    put(70, "3");
    for (name, desc, pat) in [("CONTINUOUS", "Solid line", vec![]), ("DASHED", "Dashed __ __", vec![3.0, -1.5]), ("DOTTED", "Dotted . .", vec![1.0, -1.0])] {
        put(0, "LTYPE");
        put(2, name);
        put(70, "0");
        put(3, desc);
        put(72, "65");
        put(73, &pat.len().to_string());
        put(40, &f(pat.iter().map(|x: &f64| x.abs()).sum()));
        for x in pat {
            put(49, &f(x));
        }
    }
    put(0, "ENDTAB");
    put(0, "TABLE");
    put(2, "LAYER");
    put(70, "6");
    for k in Kind::ALL {
        let (n, c, lt) = dxf_layer(k);
        put(0, "LAYER");
        put(2, n);
        put(70, "0");
        put(62, &c.to_string());
        put(6, lt);
    }
    put(0, "ENDTAB");
    put(0, "ENDSEC");
    put(0, "SECTION");
    put(2, "ENTITIES");
    for k in Kind::ALL {
        if !o.wants(k) {
            continue;
        }
        let (layer, _, _) = dxf_layer(k);
        for l in d.lines_of(k) {
            if l.pts.len() == 2 && !l.closed {
                put(0, "LINE");
                put(8, layer);
                put(10, &f(l.pts[0][0]));
                put(20, &f(d.height - l.pts[0][1]));
                put(11, &f(l.pts[1][0]));
                put(21, &f(d.height - l.pts[1][1]));
                continue;
            }
            put(0, "POLYLINE");
            put(8, layer);
            put(66, "1");
            put(70, if l.closed { "1" } else { "0" });
            for p in &l.pts {
                put(0, "VERTEX");
                put(8, layer);
                put(10, &f(p[0]));
                put(20, &f(d.height - p[1]));
            }
            put(0, "SEQEND");
            put(8, layer);
        }
    }
    put(0, "ENDSEC");
    put(0, "EOF");
    s
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::params::{IN, Values};

    fn tuck() -> Dieline {
        let mut v = Values::new();
        for (k, x) in [("L", 3.0), ("W", 0.6), ("H", 5.0)] {
            v.insert(k.into(), serde_json::json!(x * IN));
        }
        crate::generate("tuck-end", &v).unwrap().dieline
    }

    #[test]
    fn svg_is_1_to_1_in_mm_with_layers() {
        let d = tuck();
        let s = svg(&d, &ExportOpts { margin: 0.0, ..Default::default() });
        assert!(s.contains(&format!(r#"width="{:.3}mm""#, d.width)));
        assert!(s.contains(&format!(r#"viewBox="0 0 {:.3} {:.3}""#, d.width, d.height)));
        for id in ["cut", "crease", "glue", "bleed"] {
            assert!(s.contains(&format!(r#"<g id="{id}""#)), "layer {id}");
        }
        assert!(!s.contains(r#"<g id="guides""#));
    }

    #[test]
    fn pdf_page_is_the_sheet_at_1_to_1_with_spot_cut() {
        let d = tuck();
        let bytes = pdf(&d, &ExportOpts { margin: 5.0, ..Default::default() }).unwrap();
        let doc = Document::load_mem(&bytes).unwrap();
        let (_, pid) = doc.get_pages().into_iter().next().unwrap();
        let page = doc.get_dictionary(pid).unwrap();
        let mb = page.get(b"MediaBox").unwrap().as_array().unwrap();
        let wpt = mb[2].as_float().unwrap() as f64;
        assert!((wpt / PT - (d.width + 10.0)).abs() < 0.01, "{} mm", wpt / PT);
        let content = doc.get_page_content(pid).unwrap();
        let text = String::from_utf8_lossy(&content);
        assert!(text.contains("/CsCut CS"));
        assert!(text.contains("/OC /oc"));
        let raw = String::from_utf8_lossy(&bytes);
        let _ = raw;
        let cat = doc.catalog().unwrap();
        assert!(cat.get(b"OCProperties").is_ok());
    }

    #[test]
    fn gang_pdf_has_a_page_per_sheet() {
        let d = tuck();
        let bytes = pdf_pages(&[d.clone(), d], &ExportOpts::default()).unwrap();
        assert_eq!(Document::load_mem(&bytes).unwrap().get_pages().len(), 2);
    }

    #[test]
    fn dxf_has_layers_and_y_up_coordinates() {
        let d = tuck();
        let s = dxf(&d, &ExportOpts::default());
        assert!(s.starts_with("0\nSECTION"));
        assert!(s.trim_end().ends_with("EOF"));
        for l in ["CUT", "CREASE", "GLUE", "BLEED"] {
            assert!(s.contains(&format!("2\n{l}\n")), "layer {l}");
        }
        // every coordinate inside the sheet
        let mut it = s.lines();
        while let Some(code) = it.next() {
            let v = it.next().unwrap_or("");
            if code == "10" || code == "20" {
                let x: f64 = v.parse().unwrap();
                assert!(x >= -0.01 && x <= d.width.max(d.height) + 0.01, "{code} {x}");
            }
        }
    }
}
