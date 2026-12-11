//! Deep analysis of a customer PDF: document, fonts, text, vectors, pictures, colour and
//! effects, each finding carrying a status. Nothing is guessed: what the reader cannot verify
//! is reported as Unknown or Unsupported.

use std::collections::{BTreeMap, BTreeSet};
use std::path::Path;

use lopdf::{Document, Object};
use serde::Serialize;

use crate::fonts::FontInfo;
use crate::interp::{
    At, FormEv, Gs, ImageEv, Interp, PathEv, Seg, Sink, TextEv, path_bbox, rect_bbox,
};
use crate::pdf::{self, Space, deref, dict, get, get_name, get_nums, name, scale_of, sub};

#[derive(Debug, Clone, Copy, Serialize, PartialEq, Eq, PartialOrd, Ord)]
pub enum Status {
    Detected,
    NotDetected,
    Unsupported,
    Unknown,
    Warning,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Item {
    /// a | b | c | d | e | f | g  (document, fonts, text, vectors, images, colour, effects)
    pub group: String,
    pub label: String,
    pub status: Status,
    pub detail: String,
    pub pages: Vec<usize>,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct Permissions {
    pub encrypted: bool,
    pub password_required: bool,
    pub print: Option<bool>,
    pub modify: Option<bool>,
    pub copy: Option<bool>,
    pub annotate: Option<bool>,
    /// Converting fonts to curves rewrites the page content: allowed only when modify is not denied.
    pub conversion_allowed: bool,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct PageInfo {
    pub n: usize,
    pub width_pt: f64,
    pub height_pt: f64,
    pub orientation: String,
    pub rotate: i64,
    pub media_box: [f64; 4],
    pub crop_box: Option<[f64; 4]>,
    pub trim_box: Option<[f64; 4]>,
    pub bleed_box: Option<[f64; 4]>,
    pub art_box: Option<[f64; 4]>,
    pub text_runs: usize,
    pub glyphs: usize,
    pub paths: usize,
    pub images: usize,
    pub shadings: usize,
    pub transparent_objects: usize,
    pub annotations: usize,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FontUse {
    pub info: FontInfo,
    pub pages: Vec<usize>,
    pub runs: usize,
    pub glyphs: usize,
    /// Glyphs drawn invisibly (render mode 3, e.g. an OCR layer).
    pub invisible_glyphs: usize,
    pub sample: String,
    pub scripts: Vec<String>,
    pub sizes: [f64; 2],
    pub issues: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct TextRun {
    pub page: usize,
    pub font: String,
    /// Effective size in points on the page.
    pub size: f64,
    pub x: f64,
    pub y: f64,
    pub angle: f64,
    pub char_spacing: f64,
    pub word_spacing: f64,
    pub scaling: f64,
    pub leading: f64,
    pub rise: f64,
    pub render_mode: i64,
    pub fill: String,
    pub stroke: String,
    pub text: String,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct TextSummary {
    pub runs: usize,
    pub glyphs: usize,
    pub min_size: f64,
    pub max_size: f64,
    pub rotated_runs: usize,
    pub scaled_runs: usize,
    pub skewed_runs: usize,
    pub char_spacing_runs: usize,
    pub word_spacing_runs: usize,
    pub rise_runs: usize,
    /// Counts by render mode 0–7.
    pub render_modes: [usize; 8],
    pub no_unicode_glyphs: usize,
    /// First 400 runs, for the Text report.
    pub samples: Vec<TextRun>,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct VectorSummary {
    pub paths: usize,
    pub filled: usize,
    pub stroked: usize,
    pub lines: usize,
    pub curves: usize,
    pub clip_paths: usize,
    pub even_odd: usize,
    pub dashed: usize,
    pub max_segments: usize,
    /// Paths with more than 5 000 segments (slow or refused in some importers).
    pub complex_paths: usize,
    pub hairlines: usize,
    pub forms: usize,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct ImageInfo {
    pub page: usize,
    pub width_px: i64,
    pub height_px: i64,
    pub width_mm: f64,
    pub height_mm: f64,
    pub dpi_x: f64,
    pub dpi_y: f64,
    pub color_space: String,
    pub model: String,
    pub bits: i64,
    pub filter: String,
    pub soft_mask: bool,
    pub mask: bool,
    pub image_mask: bool,
    pub inline: bool,
    pub icc: bool,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct ColorSummary {
    pub rgb_ops: usize,
    pub cmyk_ops: usize,
    pub gray_ops: usize,
    pub lab_ops: usize,
    pub spot_ops: usize,
    pub spots: Vec<String>,
    pub icc_profiles: Vec<String>,
    pub output_intents: Vec<String>,
    pub overprint_ops: usize,
    pub overprint_mode1: usize,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct EffectSummary {
    pub alpha_ops: usize,
    pub soft_masks: usize,
    pub blend_modes: Vec<String>,
    pub groups: usize,
    /// Shading counts by type 1–7.
    pub shadings: [usize; 8],
    pub shading_patterns: usize,
    pub tiling_patterns: usize,
    pub image_soft_masks: usize,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct Report {
    pub file: String,
    pub file_size: u64,
    pub version: String,
    pub page_count: usize,
    pub permissions: Permissions,
    pub metadata: Vec<(String, String)>,
    pub xmp: bool,
    pub pages: Vec<PageInfo>,
    pub fonts: Vec<FontUse>,
    pub text: TextSummary,
    pub vectors: VectorSummary,
    pub images: Vec<ImageInfo>,
    pub colors: ColorSummary,
    pub effects: EffectSummary,
    /// Headline findings A–G with their status.
    pub items: Vec<Item>,
    /// Things that may change on CorelDRAW import, worst first.
    pub corel_risks: Vec<String>,
    pub unsupported: Vec<String>,
}

fn scripts_of(s: &str) -> Vec<String> {
    let mut out = BTreeSet::new();
    for c in s.chars() {
        let u = c as u32;
        let sc = match u {
            0x41..=0x5a | 0x61..=0x7a | 0xc0..=0x24f => "Latin",
            0x900..=0x97f | 0xa8e0..=0xa8ff => "Devanagari (Hindi/Marathi)",
            0x980..=0x9ff => "Bengali",
            0xa00..=0xa7f => "Gurmukhi (Punjabi)",
            0xa80..=0xaff => "Gujarati",
            0xb00..=0xb7f => "Odia",
            0xb80..=0xbff => "Tamil",
            0xc00..=0xc7f => "Telugu",
            0xc80..=0xcff => "Kannada",
            0xd00..=0xd7f => "Malayalam",
            0x600..=0x6ff => "Arabic / Urdu",
            0x4e00..=0x9fff => "CJK",
            0x370..=0x3ff => "Greek",
            0x400..=0x4ff => "Cyrillic",
            _ => continue,
        };
        out.insert(sc.to_string());
    }
    out.into_iter().collect()
}

struct Scan<'a> {
    doc: &'a Document,
    page: usize,
    pi: PageInfo,
    fonts: &'a mut BTreeMap<String, FontUse>,
    text: &'a mut TextSummary,
    vec: &'a mut VectorSummary,
    images: &'a mut Vec<ImageInfo>,
    col: &'a mut ColorSummary,
    fx: &'a mut EffectSummary,
    spots: &'a mut BTreeSet<String>,
    blends: &'a mut BTreeSet<String>,
    icc: &'a mut BTreeSet<String>,
    unsupported: &'a mut BTreeSet<String>,
    transparent_pages: &'a mut BTreeSet<usize>,
}

impl Scan<'_> {
    fn count_space(&mut self, sp: &Space) {
        match sp.model() {
            "rgb" => self.col.rgb_ops += 1,
            "cmyk" => self.col.cmyk_ops += 1,
            "gray" => self.col.gray_ops += 1,
            "lab" => self.col.lab_ops += 1,
            "spot" => {
                self.col.spot_ops += 1;
                match sp {
                    Space::Separation { name, .. } => {
                        self.spots.insert(name.clone());
                    }
                    Space::DeviceN { names, .. } => {
                        for n in names.iter().filter(|n| {
                            !matches!(n.as_str(), "Cyan" | "Magenta" | "Yellow" | "Black" | "None")
                        }) {
                            self.spots.insert(n.clone());
                        }
                    }
                    Space::Indexed { base, .. } => self.count_space(base),
                    _ => {}
                }
            }
            _ => {}
        }
        if let Space::Icc { n, .. } = sp {
            self.icc.insert(format!("ICC-based, {n} components"));
        }
    }

    fn paint_state(&mut self, gs: &Gs, fill: bool, stroke: bool, pattern: bool) {
        if fill {
            let sp = gs.fill_cs.clone();
            self.count_space(&sp);
            if let Some(p) = &gs.fill_pattern {
                self.pattern(p);
            }
        }
        if stroke {
            let sp = gs.stroke_cs.clone();
            self.count_space(&sp);
            if let Some(p) = &gs.stroke_pattern {
                self.pattern(p);
            }
        }
        let _ = pattern;
        if (fill && gs.op_fill) || (stroke && gs.op_stroke) {
            self.col.overprint_ops += 1;
            if gs.opm == 1 {
                self.col.overprint_mode1 += 1;
            }
        }
        if gs.transparent(fill, stroke) {
            self.pi.transparent_objects += 1;
            self.transparent_pages.insert(self.page);
            if (fill && gs.ca < 0.999) || (stroke && gs.sa < 0.999) {
                self.fx.alpha_ops += 1;
            }
            if gs.smask.is_some() {
                self.fx.soft_masks += 1;
            }
            if !matches!(gs.blend.as_str(), "Normal" | "Compatible") {
                self.blends.insert(gs.blend.clone());
            }
        }
    }

    fn pattern(&mut self, p: &Object) {
        let Some(d) = dict(self.doc, p) else { return };
        match get(self.doc, d, b"PatternType").and_then(|o| o.as_i64().ok()) {
            Some(1) => self.fx.tiling_patterns += 1,
            Some(2) => {
                self.fx.shading_patterns += 1;
                if let Some(sh) = sub(self.doc, d, b"Shading") {
                    let t = get(self.doc, sh, b"ShadingType")
                        .and_then(|o| o.as_i64().ok())
                        .unwrap_or(0) as usize;
                    self.fx.shadings[t.min(7)] += 1;
                }
            }
            _ => {}
        }
    }
}

impl Sink for Scan<'_> {
    fn path(&mut self, ev: &PathEv) {
        if ev.clip.is_some() {
            self.vec.clip_paths += 1;
        }
        if ev.fill.is_none() && !ev.stroke {
            return;
        }
        self.pi.paths += 1;
        self.vec.paths += 1;
        if ev.fill.is_some() {
            self.vec.filled += 1;
        }
        if ev.fill == Some(true) {
            self.vec.even_odd += 1;
        }
        if ev.stroke {
            self.vec.stroked += 1;
            if !ev.gs.dash.is_empty() {
                self.vec.dashed += 1;
            }
            if ev.gs.lw * scale_of(&ev.gs.ctm) < 0.25 {
                self.vec.hairlines += 1;
            }
        }
        let mut n = 0;
        for s in ev.segs {
            match s {
                Seg::L(..) => {
                    self.vec.lines += 1;
                    n += 1;
                }
                Seg::C(..) => {
                    self.vec.curves += 1;
                    n += 1;
                }
                _ => {}
            }
        }
        self.vec.max_segments = self.vec.max_segments.max(n);
        if n > 5000 {
            self.vec.complex_paths += 1;
        }
        self.paint_state(ev.gs, ev.fill.is_some(), ev.stroke, false);
    }

    fn text(&mut self, ev: &TextEv) {
        let gs = ev.gs;
        let m = ev.trm;
        let size = (m[2] * m[2] + m[3] * m[3]).sqrt();
        let angle = m[1].atan2(m[0]).to_degrees();
        let glyphs = ev.codes.len();
        self.pi.text_runs += 1;
        self.pi.glyphs += glyphs;
        let t = &mut *self.text;
        t.runs += 1;
        t.glyphs += glyphs;
        if t.min_size == 0.0 || size < t.min_size {
            t.min_size = size;
        }
        t.max_size = t.max_size.max(size);
        if angle.abs() > 0.5 {
            t.rotated_runs += 1;
        }
        if (gs.th - 1.0).abs() > 0.005 {
            t.scaled_runs += 1;
        }
        // skew: text-space axes not perpendicular
        let dot = m[0] * m[2] + m[1] * m[3];
        if dot.abs() > 0.01 * size * size {
            t.skewed_runs += 1;
        }
        if gs.tc.abs() > 1e-6 {
            t.char_spacing_runs += 1;
        }
        if gs.tw.abs() > 1e-6 {
            t.word_spacing_runs += 1;
        }
        if gs.rise.abs() > 1e-6 {
            t.rise_runs += 1;
        }
        t.render_modes[(gs.tr.clamp(0, 7)) as usize] += glyphs;
        let uni_count = ev.unicode.chars().count();
        if uni_count == 0 {
            t.no_unicode_glyphs += glyphs;
        }
        let fill = pdf::hex(gs.fill_cs.to_rgb(&gs.fill));
        let stroke = pdf::hex(gs.stroke_cs.to_rgb(&gs.stroke));
        if t.samples.len() < 400 {
            t.samples.push(TextRun {
                page: self.page,
                font: ev.font.info.name.clone(),
                size: (size * 100.0).round() / 100.0,
                x: (m[4] * 10.0).round() / 10.0,
                y: (m[5] * 10.0).round() / 10.0,
                angle: (angle * 10.0).round() / 10.0,
                char_spacing: gs.tc,
                word_spacing: gs.tw,
                scaling: gs.th * 100.0,
                leading: gs.tl,
                rise: gs.rise,
                render_mode: gs.tr,
                fill,
                stroke,
                text: ev.unicode.chars().take(120).collect(),
            });
        }
        let key = format!("{}|{}", ev.font.info.base_font, ev.font.info.subtype);
        let fu = self.fonts.entry(key).or_insert_with(|| FontUse {
            info: ev.font.info.clone(),
            sizes: [size, size],
            ..Default::default()
        });
        if !fu.pages.contains(&self.page) {
            fu.pages.push(self.page);
        }
        fu.runs += 1;
        fu.glyphs += glyphs;
        if gs.tr == 3 || gs.tr == 7 {
            fu.invisible_glyphs += glyphs;
        }
        fu.sizes = [fu.sizes[0].min(size), fu.sizes[1].max(size)];
        if fu.sample.chars().count() < 80 {
            fu.sample.push_str(&ev.unicode);
            fu.sample.push(' ');
        }
        for s in scripts_of(&ev.unicode) {
            if !fu.scripts.contains(&s) {
                fu.scripts.push(s);
            }
        }
        if gs.tr != 3 && gs.tr != 7 {
            let fill = gs.tr == 0 || gs.tr == 2 || gs.tr == 4 || gs.tr == 6;
            let stroke = matches!(gs.tr, 1 | 2 | 5 | 6);
            self.paint_state(gs, fill, stroke, false);
        }
    }

    fn image(&mut self, ev: &ImageEv) {
        let doc = self.doc;
        let d = ev.dict;
        let w = get(doc, d, b"Width")
            .and_then(|o| o.as_i64().ok())
            .unwrap_or(0);
        let h = get(doc, d, b"Height")
            .and_then(|o| o.as_i64().ok())
            .unwrap_or(0);
        let m = ev.gs.ctm;
        let wpt = (m[0] * m[0] + m[1] * m[1]).sqrt();
        let hpt = (m[2] * m[2] + m[3] * m[3]).sqrt();
        let image_mask = matches!(get(doc, d, b"ImageMask"), Some(Object::Boolean(true)));
        let cs = if image_mask {
            Space::Gray
        } else {
            d.get(b"ColorSpace")
                .map(|o| Space::parse(doc, o, ev.res))
                .unwrap_or(
                    if get_name(doc, d, b"Filter").as_deref() == Some("JPXDecode") {
                        Space::Rgb
                    } else {
                        Space::Gray
                    },
                )
        };
        let filter = match get(doc, d, b"Filter") {
            Some(Object::Name(n)) => String::from_utf8_lossy(n).to_string(),
            Some(Object::Array(v)) => v
                .iter()
                .filter_map(|o| name(deref(doc, o)))
                .collect::<Vec<_>>()
                .join(" + "),
            _ => "none".into(),
        };
        if filter.contains("JPX") || filter.contains("JBIG2") {
            self.unsupported.insert(format!("{filter} pictures: listed, but their pixels cannot be read here (the SVG falls back to a rendered region)"));
        }
        let soft = d.has(b"SMask");
        if soft {
            self.fx.image_soft_masks += 1;
            self.pi.transparent_objects += 1;
            self.transparent_pages.insert(self.page);
        }
        if !image_mask {
            self.count_space(&cs);
        }
        if ev.gs.transparent(true, false) {
            self.pi.transparent_objects += 1;
            self.transparent_pages.insert(self.page);
        }
        self.pi.images += 1;
        self.images.push(ImageInfo {
            page: self.page,
            width_px: w,
            height_px: h,
            width_mm: (wpt / 72.0 * 25.4 * 10.0).round() / 10.0,
            height_mm: (hpt / 72.0 * 25.4 * 10.0).round() / 10.0,
            dpi_x: if wpt > 0.0 {
                (w as f64 / (wpt / 72.0)).round()
            } else {
                0.0
            },
            dpi_y: if hpt > 0.0 {
                (h as f64 / (hpt / 72.0)).round()
            } else {
                0.0
            },
            color_space: if image_mask {
                "Stencil mask".into()
            } else {
                cs.family()
            },
            model: if image_mask {
                "mask".into()
            } else {
                cs.model().into()
            },
            bits: get(doc, d, b"BitsPerComponent")
                .and_then(|o| o.as_i64().ok())
                .unwrap_or(if image_mask { 1 } else { 8 }),
            filter,
            soft_mask: soft,
            mask: d.has(b"Mask"),
            image_mask,
            inline: ev.id.is_none(),
            icc: matches!(cs, Space::Icc { .. }),
        });
    }

    fn shading(&mut self, gs: &Gs, sh: &Object, _res: &lopdf::Dictionary, _at: At) {
        let Some(d) = dict(self.doc, sh) else { return };
        let t = get(self.doc, d, b"ShadingType")
            .and_then(|o| o.as_i64().ok())
            .unwrap_or(0) as usize;
        self.fx.shadings[t.min(7)] += 1;
        self.pi.shadings += 1;
        if let Ok(cs) = d.get(b"ColorSpace") {
            let sp = Space::parse(self.doc, cs, _res);
            self.count_space(&sp);
        }
        if gs.transparent(true, false) {
            self.pi.transparent_objects += 1;
            self.transparent_pages.insert(self.page);
        }
    }

    fn form_begin(&mut self, ev: &FormEv) -> bool {
        self.vec.forms += 1;
        if ev.group {
            self.fx.groups += 1;
            if ev.gs.transparent(true, true) {
                self.pi.transparent_objects += 1;
                self.transparent_pages.insert(self.page);
            }
        }
        true
    }

    fn unsupported(&mut self, what: &str, _at: At) {
        self.unsupported.insert(what.to_string());
    }
}

/// ICC profile description ('desc' or 'mluc' tag).
pub fn icc_description(b: &[u8]) -> Option<String> {
    let n = u32::from_be_bytes(b.get(128..132)?.try_into().ok()?) as usize;
    for i in 0..n.min(100) {
        let r = 132 + i * 12;
        if b.get(r..r + 4)? == b"desc" {
            let off = u32::from_be_bytes(b.get(r + 4..r + 8)?.try_into().ok()?) as usize;
            let t = b.get(off..off + 4)?;
            if t == b"desc" {
                let len = u32::from_be_bytes(b.get(off + 8..off + 12)?.try_into().ok()?) as usize;
                let s = b.get(off + 12..off + 12 + len.min(200))?;
                return Some(
                    String::from_utf8_lossy(s)
                        .trim_end_matches('\0')
                        .to_string(),
                );
            }
            if t == b"mluc" {
                let rec_off =
                    u32::from_be_bytes(b.get(off + 24..off + 28)?.try_into().ok()?) as usize;
                let len = u32::from_be_bytes(b.get(off + 20..off + 24)?.try_into().ok()?) as usize;
                let s = b.get(off + rec_off..off + rec_off + len.min(400))?;
                let u: Vec<u16> = s
                    .chunks(2)
                    .map(|p| u16::from_be_bytes([p[0], *p.get(1).unwrap_or(&0)]))
                    .collect();
                return Some(String::from_utf16_lossy(&u));
            }
        }
    }
    None
}

fn permissions(doc: &Document) -> Permissions {
    let mut p = Permissions {
        conversion_allowed: true,
        ..Default::default()
    };
    let enc = doc.trailer.get(b"Encrypt").ok().and_then(|o| dict(doc, o));
    if let Some(e) = enc {
        p.encrypted = true;
        if let Some(v) = get(doc, e, b"P").and_then(|o| o.as_i64().ok()) {
            let v = v as i32 as u32;
            p.print = Some(v & (1 << 2) != 0);
            p.modify = Some(v & (1 << 3) != 0);
            p.copy = Some(v & (1 << 4) != 0);
            p.annotate = Some(v & (1 << 5) != 0);
            p.conversion_allowed = p.modify != Some(false);
        }
    }
    p
}

pub fn analyse(path: &Path) -> Result<Report, crate::Error> {
    let file_size = std::fs::metadata(path).map(|m| m.len()).unwrap_or(0);
    let doc = match Document::load(path) {
        Ok(d) => d,
        Err(e) => {
            let msg = e.to_string();
            if msg.to_lowercase().contains("password") || msg.to_lowercase().contains("decrypt") {
                return Err(crate::Error::Password);
            }
            return Err(crate::Error::Unreadable(msg));
        }
    };
    analyse_doc(&doc, path, file_size)
}

pub fn analyse_doc(doc: &Document, path: &Path, file_size: u64) -> Result<Report, crate::Error> {
    let mut r = Report {
        file: path.display().to_string(),
        file_size,
        version: doc.version.clone(),
        ..Default::default()
    };
    r.permissions = permissions(doc);
    // metadata
    if let Some(info) = doc.trailer.get(b"Info").ok().and_then(|o| dict(doc, o)) {
        for k in [
            "Title",
            "Author",
            "Subject",
            "Creator",
            "Producer",
            "CreationDate",
            "ModDate",
            "Trapped",
        ] {
            if let Some(v) = get(doc, info, k.as_bytes()) {
                let t = pdf::text(v);
                if !t.is_empty() {
                    r.metadata.push((k.to_string(), t));
                }
            }
        }
    }
    let catalog = doc.catalog().ok();
    r.xmp = catalog.is_some_and(|c| c.has(b"Metadata"));
    // output intents
    if let Some(Object::Array(v)) = catalog.and_then(|c| get(doc, c, b"OutputIntents")) {
        for oi in v.iter().filter_map(|o| dict(doc, o)) {
            let s = get_name(doc, oi, b"S").unwrap_or_default();
            let id = get(doc, oi, b"OutputConditionIdentifier")
                .map(pdf::text)
                .unwrap_or_default();
            let prof = oi
                .get(b"DestOutputProfile")
                .ok()
                .and_then(|o| pdf::stream(doc, o))
                .and_then(|s| icc_description(&pdf::content_bytes(s)));
            r.colors.output_intents.push(format!(
                "{s}: {id}{}",
                prof.map(|p| format!(" ({p})")).unwrap_or_default()
            ));
        }
    }
    let pages = doc.get_pages();
    r.page_count = pages.len();
    let mut fonts: BTreeMap<String, FontUse> = BTreeMap::new();
    let mut spots = BTreeSet::new();
    let mut blends = BTreeSet::new();
    let mut icc = BTreeSet::new();
    let mut unsupported = BTreeSet::new();
    let mut transparent_pages = BTreeSet::new();
    for (n, (_, &pid)) in pages.iter().enumerate() {
        let n = n + 1;
        let mb = pdf::media_box(doc, pid);
        let crop = pdf::crop_box(doc, pid);
        let rot = pdf::rotation(doc, pid);
        let (w, h) = (crop[2] - crop[0], crop[3] - crop[1]);
        let (vw, vh) = if rot % 180 == 90 { (h, w) } else { (w, h) };
        let annots = doc
            .get_dictionary(pid)
            .ok()
            .and_then(|d| get(doc, d, b"Annots"))
            .and_then(|o| o.as_array().ok())
            .map(|a| a.len())
            .unwrap_or(0);
        let pi = PageInfo {
            n,
            width_pt: vw,
            height_pt: vh,
            orientation: if (vw - vh).abs() < 0.5 {
                "Square".into()
            } else if vw > vh {
                "Landscape".into()
            } else {
                "Portrait".into()
            },
            rotate: rot,
            media_box: mb,
            crop_box: pdf::page_box(doc, pid, b"CropBox"),
            trim_box: pdf::page_box(doc, pid, b"TrimBox"),
            bleed_box: pdf::page_box(doc, pid, b"BleedBox"),
            art_box: pdf::page_box(doc, pid, b"ArtBox"),
            annotations: annots,
            ..Default::default()
        };
        // colour spaces declared on the page (ICC descriptions)
        let res = pdf::resources(doc, pid);
        if let Some(css) = sub(doc, &res, b"ColorSpace") {
            for (_, o) in css.iter() {
                if let Object::Array(a) = deref(doc, o) {
                    if a.first().and_then(name).as_deref() == Some("ICCBased") {
                        if let Some(desc) = a
                            .get(1)
                            .and_then(|x| pdf::stream(doc, x))
                            .and_then(|s| icc_description(&pdf::content_bytes(s)))
                        {
                            icc.insert(desc);
                        }
                    }
                }
            }
        }
        let mut scan = Scan {
            doc,
            page: n,
            pi,
            fonts: &mut fonts,
            text: &mut r.text,
            vec: &mut r.vectors,
            images: &mut r.images,
            col: &mut r.colors,
            fx: &mut r.effects,
            spots: &mut spots,
            blends: &mut blends,
            icc: &mut icc,
            unsupported: &mut unsupported,
            transparent_pages: &mut transparent_pages,
        };
        let mut it = Interp::new(doc, &mut scan);
        it.page(pid, pdf::ID);
        r.pages.push(scan.pi);
    }
    r.colors.spots = spots.into_iter().collect();
    r.colors.icc_profiles = icc.into_iter().collect();
    r.effects.blend_modes = blends.into_iter().collect();
    r.unsupported = unsupported.into_iter().collect();

    // fonts that are declared but never shown still count (forms not drawn, etc.)
    for (_, &pid) in &pages {
        if let Ok(fs) = doc.get_page_fonts(pid) {
            for (_, fd) in fs {
                let fi = crate::fonts::info(doc, fd);
                let key = format!("{}|{}", fi.base_font, fi.subtype);
                fonts.entry(key).or_insert_with(|| FontUse {
                    info: fi,
                    issues: vec!["Declared on a page but no text drawn with it".into()],
                    ..Default::default()
                });
            }
        }
    }
    for fu in fonts.values_mut() {
        let i = &fu.info;
        if !i.embedded {
            fu.issues.push(if i.standard14 {
                "Not embedded (standard font: readers substitute their own copy)".into()
            } else {
                "Not embedded: any converter or CorelDRAW must substitute another font".into()
            });
        }
        if i.subset {
            fu.issues.push("Subset: only the glyphs used are embedded, so the text cannot be edited with new letters".into());
        }
        if !i.to_unicode && i.subtype == "Type0" {
            fu.issues
                .push("No Unicode map: copied or imported text may turn to garbage".into());
        }
        if i.subtype == "Type3" {
            fu.issues
                .push("Type 3 font (glyphs drawn as PDF graphics)".into());
        }
        if i.restricted {
            fu.issues
                .push(format!("Embedding rights: {}", i.embedding_rights));
        }
        if fu.scripts.iter().any(|s| s != "Latin") && !fu.scripts.is_empty() {
            fu.issues
                .push(format!("Complex script text: {}", fu.scripts.join(", ")));
        }
        fu.pages.sort();
    }
    r.fonts = fonts.into_values().collect();
    r.fonts.sort_by(|a, b| b.glyphs.cmp(&a.glyphs));
    build_items(&mut r, &transparent_pages);
    Ok(r)
}

fn st(b: bool) -> Status {
    if b {
        Status::Detected
    } else {
        Status::NotDetected
    }
}

fn item(
    r: &mut Report,
    group: &str,
    label: &str,
    status: Status,
    detail: impl Into<String>,
    pages: Vec<usize>,
) {
    r.items.push(Item {
        group: group.into(),
        label: label.into(),
        status,
        detail: detail.into(),
        pages,
    });
}

fn build_items(r: &mut Report, transparent_pages: &BTreeSet<usize>) {
    let pages_with = |f: &dyn Fn(&PageInfo) -> bool, r: &Report| {
        r.pages
            .iter()
            .filter(|p| f(p))
            .map(|p| p.n)
            .collect::<Vec<_>>()
    };
    // A — document
    let sizes: BTreeSet<String> = r
        .pages
        .iter()
        .map(|p| {
            format!(
                "{:.1} × {:.1} mm",
                p.width_pt / 72.0 * 25.4,
                p.height_pt / 72.0 * 25.4
            )
        })
        .collect();
    item(
        r,
        "a",
        "PDF version",
        Status::Detected,
        format!("PDF {}", r.version),
        vec![],
    );
    item(
        r,
        "a",
        "Pages",
        Status::Detected,
        format!(
            "{} page(s): {}",
            r.page_count,
            sizes.into_iter().collect::<Vec<_>>().join(", ")
        ),
        vec![],
    );
    for (label, f) in [
        ("TrimBox", 0u8),
        ("BleedBox", 1),
        ("ArtBox", 2),
        ("CropBox", 3),
    ] {
        let p = pages_with(
            &|p: &PageInfo| match f {
                0 => p.trim_box.is_some(),
                1 => p.bleed_box.is_some(),
                2 => p.art_box.is_some(),
                _ => p.crop_box.is_some(),
            },
            r,
        );
        let s = if p.is_empty() {
            Status::NotDetected
        } else {
            Status::Detected
        };
        let detail = if p.is_empty() {
            format!("No {label}")
        } else {
            format!("{label} on {} page(s)", p.len())
        };
        item(r, "a", label, s, detail, p);
    }
    let rotated = pages_with(&|p: &PageInfo| p.rotate != 0, r);
    if !rotated.is_empty() {
        item(
            r,
            "a",
            "Page rotation",
            Status::Warning,
            "Pages carry /Rotate: kept as is, check orientation after import",
            rotated,
        );
    }
    let perm = r.permissions.clone();
    if perm.encrypted {
        let detail = format!(
            "Encrypted. Print {}, modify {}, copy {}",
            perm.print
                .map(|b| if b { "yes" } else { "no" })
                .unwrap_or("?"),
            perm.modify
                .map(|b| if b { "yes" } else { "no" })
                .unwrap_or("?"),
            perm.copy
                .map(|b| if b { "yes" } else { "no" })
                .unwrap_or("?")
        );
        item(
            r,
            "a",
            "Permissions",
            if perm.conversion_allowed {
                Status::Warning
            } else {
                Status::Warning
            },
            detail,
            vec![],
        );
    } else {
        item(
            r,
            "a",
            "Permissions",
            Status::NotDetected,
            "Not encrypted: no restrictions",
            vec![],
        );
    }
    item(
        r,
        "a",
        "Metadata",
        st(!r.metadata.is_empty() || r.xmp),
        if r.xmp {
            "Info dictionary and XMP"
        } else if r.metadata.is_empty() {
            "None"
        } else {
            "Info dictionary"
        },
        vec![],
    );
    let annots = pages_with(&|p: &PageInfo| p.annotations > 0, r);
    if !annots.is_empty() {
        item(
            r,
            "a",
            "Annotations / form fields",
            Status::Warning,
            "Annotations are kept in PDF output; EPS/SVG/PNG show only those with an appearance",
            annots,
        );
    }

    // B — fonts
    let missing: Vec<String> = r
        .fonts
        .iter()
        .filter(|f| !f.info.embedded && f.glyphs > 0)
        .map(|f| f.info.name.clone())
        .collect();
    let embedded = r.fonts.iter().filter(|f| f.info.embedded).count();
    item(
        r,
        "b",
        "Embedded fonts",
        st(embedded > 0),
        format!("{embedded} of {} font(s) embedded", r.fonts.len()),
        vec![],
    );
    item(
        r,
        "b",
        "Missing (not embedded) fonts",
        if missing.is_empty() {
            Status::NotDetected
        } else {
            Status::Warning
        },
        if missing.is_empty() {
            "Every font used is embedded".into()
        } else {
            missing.join(", ")
        },
        vec![],
    );
    let subsets = r.fonts.iter().filter(|f| f.info.subset).count();
    item(
        r,
        "b",
        "Subset fonts",
        st(subsets > 0),
        format!("{subsets} subset font(s)"),
        vec![],
    );
    for kind in [
        "TrueType",
        "OpenType (CFF)",
        "OpenType (TrueType)",
        "Type 1",
        "Type 1 (CFF)",
        "CID CFF",
        "Type 3",
    ] {
        let n = r.fonts.iter().filter(|f| f.info.program == kind).count();
        if n > 0 {
            item(
                r,
                "b",
                &format!("{kind} programs"),
                Status::Detected,
                format!("{n} font(s)"),
                vec![],
            );
        }
    }
    let restricted: Vec<String> = r
        .fonts
        .iter()
        .filter(|f| f.info.restricted)
        .map(|f| format!("{} ({})", f.info.name, f.info.embedding_rights))
        .collect();
    item(
        r,
        "b",
        "Embedding restrictions",
        if restricted.is_empty() {
            Status::NotDetected
        } else {
            Status::Warning
        },
        if restricted.is_empty() {
            "None found in embedded OS/2 tables (CFF and Type 1 programs carry no fsType: Unknown)"
                .into()
        } else {
            restricted.join("; ")
        },
        vec![],
    );
    let no_uni: Vec<String> = r
        .fonts
        .iter()
        .filter(|f| !f.info.to_unicode && f.info.subtype == "Type0")
        .map(|f| f.info.name.clone())
        .collect();
    if r.fonts.iter().any(|f| f.info.subtype == "Type0") {
        item(
            r,
            "b",
            "Unicode maps",
            if no_uni.is_empty() {
                Status::Detected
            } else {
                Status::Warning
            },
            if no_uni.is_empty() {
                "Every composite font has a ToUnicode map".into()
            } else {
                format!("No ToUnicode: {}", no_uni.join(", "))
            },
            vec![],
        );
    }
    let complex: BTreeSet<String> = r
        .fonts
        .iter()
        .flat_map(|f| f.scripts.iter().filter(|s| *s != "Latin").cloned())
        .collect();
    if !complex.is_empty() {
        item(
            r,
            "b",
            "Complex scripts",
            Status::Detected,
            complex.into_iter().collect::<Vec<_>>().join(", "),
            vec![],
        );
    }

    // C — text
    let t = r.text.clone();
    item(
        r,
        "c",
        "Text objects",
        st(t.runs > 0),
        format!(
            "{} run(s), {} glyph(s){}",
            t.runs,
            t.glyphs,
            if t.runs > 0 {
                format!(", {:.1}–{:.1} pt", t.min_size, t.max_size)
            } else {
                String::new()
            }
        ),
        vec![],
    );
    if t.rotated_runs > 0 {
        item(
            r,
            "c",
            "Rotated text",
            Status::Detected,
            format!("{} run(s)", t.rotated_runs),
            vec![],
        );
    }
    if t.scaled_runs + t.skewed_runs > 0 {
        item(
            r,
            "c",
            "Scaled / skewed text",
            Status::Detected,
            format!("{} scaled, {} skewed", t.scaled_runs, t.skewed_runs),
            vec![],
        );
    }
    if t.char_spacing_runs + t.word_spacing_runs > 0 {
        item(
            r,
            "c",
            "Character / word spacing",
            Status::Detected,
            format!(
                "{} run(s) with character spacing, {} with word spacing",
                t.char_spacing_runs, t.word_spacing_runs
            ),
            vec![],
        );
    }
    let rm = t.render_modes;
    let stroked = rm[1] + rm[2] + rm[5] + rm[6];
    if stroked > 0 {
        item(
            r,
            "c",
            "Outlined (stroked) text",
            Status::Detected,
            format!("{stroked} glyph(s) with a stroke"),
            vec![],
        );
    }
    if rm[3] + rm[7] > 0 {
        item(
            r,
            "c",
            "Invisible text",
            Status::Warning,
            format!(
                "{} glyph(s) not painted (often an OCR layer): they draw nothing, so converting to curves drops them",
                rm[3] + rm[7]
            ),
            vec![],
        );
    }
    if rm[4] + rm[5] + rm[6] + rm[7] > 0 {
        item(
            r,
            "c",
            "Text used as a clip",
            Status::Detected,
            format!("{} glyph(s)", rm[4] + rm[5] + rm[6] + rm[7]),
            vec![],
        );
    }
    if t.no_unicode_glyphs > 0 {
        item(
            r,
            "c",
            "Text without Unicode",
            Status::Warning,
            format!(
                "{} glyph(s) cannot be read back as characters",
                t.no_unicode_glyphs
            ),
            vec![],
        );
    }

    // D — vectors
    let v = r.vectors.clone();
    item(
        r,
        "d",
        "Vector paths",
        st(v.paths > 0),
        format!(
            "{} path(s): {} filled, {} stroked; {} line and {} curve segment(s)",
            v.paths, v.filled, v.stroked, v.lines, v.curves
        ),
        vec![],
    );
    item(
        r,
        "d",
        "Clipping paths",
        st(v.clip_paths > 0),
        format!("{} clip(s)", v.clip_paths),
        vec![],
    );
    if v.complex_paths > 0 {
        item(
            r,
            "d",
            "Complex paths",
            Status::Warning,
            format!(
                "{} path(s) over 5 000 segments (largest {})",
                v.complex_paths, v.max_segments
            ),
            vec![],
        );
    }
    if v.hairlines > 0 {
        item(
            r,
            "d",
            "Hairlines",
            Status::Warning,
            format!("{} stroke(s) thinner than 0.25 pt", v.hairlines),
            vec![],
        );
    }
    let grads = r.effects.shadings[2] + r.effects.shadings[3];
    item(
        r,
        "d",
        "Gradients (axial / radial)",
        st(grads > 0),
        format!("{grads}"),
        vec![],
    );
    let mesh: usize = r.effects.shadings[1] + r.effects.shadings[4..].iter().sum::<usize>();
    if mesh > 0 {
        item(
            r,
            "d",
            "Mesh / function shadings",
            Status::Warning,
            format!(
                "{mesh} shading(s) of type 1 or 4–7: CorelDRAW and SVG have no equal; Corel and Visual modes rasterize them"
            ),
            vec![],
        );
    }

    // E — images
    let imgs = r.images.clone();
    item(
        r,
        "e",
        "Raster images",
        st(!imgs.is_empty()),
        format!("{} picture(s)", imgs.len()),
        vec![],
    );
    let low: Vec<usize> = imgs
        .iter()
        .filter(|i| !i.image_mask && i.dpi_x.min(i.dpi_y) > 0.0 && i.dpi_x.min(i.dpi_y) < 200.0)
        .map(|i| i.page)
        .collect();
    if !low.is_empty() {
        item(
            r,
            "e",
            "Low resolution",
            Status::Warning,
            format!("{} picture(s) under 200 dpi", low.len()),
            low,
        );
    }
    let alpha = imgs.iter().filter(|i| i.soft_mask || i.mask).count();
    if alpha > 0 {
        item(
            r,
            "e",
            "Pictures with transparency",
            Status::Detected,
            format!("{alpha} with a soft mask or mask"),
            vec![],
        );
    }
    let rgb_img = imgs.iter().filter(|i| i.model == "rgb").count();
    if rgb_img > 0 {
        item(
            r,
            "e",
            "RGB pictures",
            Status::Warning,
            format!("{rgb_img} picture(s) in RGB"),
            vec![],
        );
    }
    let filters: BTreeSet<String> = imgs.iter().map(|i| i.filter.clone()).collect();
    if !filters.is_empty() {
        item(
            r,
            "e",
            "Compression",
            Status::Detected,
            filters.into_iter().collect::<Vec<_>>().join(", "),
            vec![],
        );
    }

    // F — colour
    let c = r.colors.clone();
    item(
        r,
        "f",
        "CMYK",
        st(c.cmyk_ops > 0),
        format!("{} use(s)", c.cmyk_ops),
        vec![],
    );
    item(
        r,
        "f",
        "RGB",
        if c.rgb_ops > 0 {
            Status::Warning
        } else {
            Status::NotDetected
        },
        format!("{} use(s)", c.rgb_ops),
        vec![],
    );
    item(
        r,
        "f",
        "Grayscale",
        st(c.gray_ops > 0),
        format!("{} use(s)", c.gray_ops),
        vec![],
    );
    item(
        r,
        "f",
        "Spot colours",
        st(!c.spots.is_empty()),
        if c.spots.is_empty() {
            "None".into()
        } else {
            c.spots.join(", ")
        },
        vec![],
    );
    item(
        r,
        "f",
        "ICC profiles",
        st(!c.icc_profiles.is_empty()),
        if c.icc_profiles.is_empty() {
            "None".into()
        } else {
            c.icc_profiles.join("; ")
        },
        vec![],
    );
    item(
        r,
        "f",
        "Output intent",
        st(!c.output_intents.is_empty()),
        if c.output_intents.is_empty() {
            "None".into()
        } else {
            c.output_intents.join("; ")
        },
        vec![],
    );
    item(
        r,
        "f",
        "Overprint",
        if c.overprint_ops > 0 {
            Status::Warning
        } else {
            Status::NotDetected
        },
        format!(
            "{} object(s) set to overprint{}",
            c.overprint_ops,
            if c.overprint_mode1 > 0 {
                format!(", {} with OPM 1", c.overprint_mode1)
            } else {
                String::new()
            }
        ),
        vec![],
    );

    // G — effects
    let fx = r.effects.clone();
    let tp: Vec<usize> = transparent_pages.iter().copied().collect();
    item(
        r,
        "g",
        "Transparency",
        if tp.is_empty() {
            Status::NotDetected
        } else {
            Status::Warning
        },
        format!(
            "{} constant-alpha object(s), {} soft mask(s), {} transparency group(s), {} picture soft mask(s)",
            fx.alpha_ops, fx.soft_masks, fx.groups, fx.image_soft_masks
        ),
        tp,
    );
    item(
        r,
        "g",
        "Blend modes",
        if fx.blend_modes.is_empty() {
            Status::NotDetected
        } else {
            Status::Warning
        },
        if fx.blend_modes.is_empty() {
            "Normal only".into()
        } else {
            fx.blend_modes.join(", ")
        },
        vec![],
    );
    item(
        r,
        "g",
        "Soft masks",
        st(fx.soft_masks + fx.image_soft_masks > 0),
        format!("{}", fx.soft_masks + fx.image_soft_masks),
        vec![],
    );
    if fx.tiling_patterns > 0 {
        item(
            r,
            "g",
            "Tiling patterns",
            Status::Warning,
            format!("{} pattern fill(s)", fx.tiling_patterns),
            vec![],
        );
    }
    item(
        r,
        "g",
        "Shadows / glows",
        Status::Unknown,
        "PDF has no shadow object: a shadow is stored as a blurred picture or a soft-masked shape, which show up above as pictures or soft masks",
        vec![],
    );
    for u in r.unsupported.clone() {
        item(r, "g", "Not read", Status::Unsupported, u, vec![]);
    }

    // CorelDRAW risks, worst first
    let mut risks = Vec::new();
    if !missing.is_empty() {
        risks.push(format!(
            "Fonts not embedded ({}): CorelDRAW replaces them with other fonts",
            missing.join(", ")
        ));
    }
    let live_text = r
        .fonts
        .iter()
        .any(|f| f.info.embedded && f.glyphs > f.invisible_glyphs);
    if live_text {
        risks.push("Live text: CorelDRAW re-sets it with installed fonts, so spacing and glyphs can change (convert to curves to lock it)".into());
    }
    if r.fonts
        .iter()
        .any(|f| f.scripts.iter().any(|s| s != "Latin"))
    {
        risks.push("Hindi / complex-script text: importers often break conjuncts and matras unless it is converted to curves".into());
    }
    if fx.soft_masks + fx.image_soft_masks > 0 {
        risks.push("Soft masks: imported as separate objects or lost".into());
    }
    if !fx.blend_modes.is_empty() {
        risks.push(format!(
            "Blend modes ({}): CorelDRAW maps only some of them",
            fx.blend_modes.join(", ")
        ));
    }
    if mesh > 0 {
        risks.push("Mesh shadings: not editable after import; may come in as pictures".into());
    }
    if c.overprint_ops > 0 {
        risks.push(
            "Overprint settings: check them in CorelDRAW's Object Properties after import".into(),
        );
    }
    if v.complex_paths > 0 {
        risks.push("Very large paths: slow import, may be split".into());
    }
    r.corel_risks = risks;
}

/// The raw document for engines that need it after the analysis.
pub fn page_ids(doc: &Document) -> Vec<lopdf::ObjectId> {
    doc.get_pages().values().copied().collect()
}

/// Effective transparency on one page, for the flattener's quick skip.
pub fn page_bbox_of(gs: &Gs, segs: &[Seg]) -> Option<[f64; 4]> {
    path_bbox(segs, &gs.ctm)
}

pub fn image_bbox(gs: &Gs) -> [f64; 4] {
    rect_bbox([0.0, 0.0, 1.0, 1.0], &gs.ctm)
}

pub fn nums_of(doc: &Document, d: &lopdf::Dictionary, k: &[u8]) -> Vec<f64> {
    get_nums(doc, d, k)
}
