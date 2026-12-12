//! VDP — variable data printing: numbering, random codes or a data file (CSV / Excel) with text,
//! photos, QR codes and barcodes laid on a template page — one record per page (front, and back
//! when duplex), or several records to a sheet (labels, cards, tickets).
//!
//! The original ran an external Python engine; this is a native, vector implementation of the
//! same job shape (`VdpJob` / `VdpField` / `VdpReport`) with the same rules for where the ink
//! goes: text keeps the size asked for and shrinks only when too wide, `middle` centres the
//! capital band, black is K-only, Hindi is shaped, photos are upright and resampled.

mod font;
pub(crate) mod pic;

use std::collections::{BTreeMap, HashMap, HashSet};
use std::sync::{Arc, Mutex};

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::{Deserialize, Serialize};

use super::render::{RenderError, Source, page_to_form};
use super::mm_to_pt;
use font::{Embedder, Face};

pub use font::families as font_families;

const MAX_RECORDS: usize = 200_000;
const SAMPLES: usize = 60;

fn msg(e: impl ToString) -> RenderError {
    RenderError::Message(e.to_string())
}

// ───────────────────────── the job ─────────────────────────

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct DataSpec {
    /// "number", "csv" (also Excel — the file's type decides) or "random"
    pub kind: String,
    pub start: i64,
    pub step: i64,
    pub count: usize,
    /// last number (inclusive); when set it replaces `count`
    pub end: Option<i64>,
    pub pad: usize,
    pub repeat: usize,
    pub prefix: String,
    pub suffix: String,
    pub path: String,
    /// Excel sheet name ("" = the first)
    pub sheet: String,
    /// give a data file's rows {seq} / {n} / {num} running numbers
    pub add_seq: bool,
    pub seq_pad: usize,
    /// random codes: length, character set (safe / digits / letters / hex / alnum), group size, seed
    pub code_len: usize,
    pub charset: String,
    pub group: usize,
    pub seed: u64,
}

impl Default for DataSpec {
    fn default() -> Self {
        Self {
            kind: "number".into(),
            start: 1,
            step: 1,
            count: 100,
            end: None,
            pad: 4,
            repeat: 1,
            prefix: String::new(),
            suffix: String::new(),
            path: String::new(),
            sheet: String::new(),
            add_seq: true,
            seq_pad: 0,
            code_len: 8,
            charset: "safe".into(),
            group: 4,
            seed: 1,
        }
    }
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Field {
    /// "text", "number", "qr", "barcode" or "image"
    pub kind: String,
    pub name: String,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    /// Content; `{column}` is replaced per record. For an image: the photo's name or path.
    pub text: String,
    /// Helvetica / Times / Courier, any installed family, or the path of a .ttf file
    pub font: String,
    pub bold: bool,
    pub italic: bool,
    pub underline: bool,
    pub size: f64,
    pub align: String,
    pub valign: String,
    /// text: "shrink" | "wrap" | "none" ("" = decide from the box); image: "contain" | "cover" | "stretch"
    pub fit: String,
    pub min_size: f64,
    pub lineheight: f64,
    pub rotate: i32,
    /// "#rrggbb" or "c,m,y,k" (0-100)
    pub color: String,
    pub level: String,
    pub text_below: bool,
    /// barcode: code128 code39 code93 code11 i2of5 ean13 ean8 upca isbn codabar
    pub symbology: String,
    /// image: rect | round | circle
    pub shape: String,
    pub keep_proportion: bool,
    pub locked: bool,
    pub manual_size: bool,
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
            lineheight: 1.2,
            rotate: 0,
            color: "#000000".into(),
            level: "M".into(),
            text_below: true,
            symbology: "code128".into(),
            shape: "rect".into(),
            keep_proportion: true,
            locked: false,
            manual_size: false,
        }
    }
}

/// Several records to a sheet.
#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct SheetSpec {
    pub on: bool,
    pub w_mm: f64,
    pub h_mm: f64,
    /// 0 = as many as fit
    pub cols: usize,
    pub rows: usize,
    pub margin_mm: f64,
    pub gap_x_mm: f64,
    pub gap_y_mm: f64,
    pub marks: bool,
}

impl Default for SheetSpec {
    fn default() -> Self {
        Self { on: false, w_mm: 210.0, h_mm: 297.0, cols: 0, rows: 0, margin_mm: 8.0, gap_x_mm: 0.0, gap_y_mm: 0.0, marks: true }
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
    /// "1-50, 75, 90-100" — when set it replaces from / to
    pub pick: String,
    /// where `{photo}` names are looked up
    pub image_dir: String,
    pub image_dpi: u32,
    pub sheet: SheetSpec,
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
            pick: String::new(),
            image_dir: String::new(),
            image_dpi: 300,
            sheet: SheetSpec::default(),
        }
    }
}

// ───────────────────────── the report ─────────────────────────

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ReportRow {
    pub record: usize,
    pub field: String,
    pub text: String,
    pub from: f64,
    pub to: f64,
    pub src: String,
    pub value: String,
    pub why: String,
}

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Dupes {
    pub values: usize,
    pub samples: Vec<String>,
}

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Report {
    pub shrunk: usize,
    pub overflow: usize,
    pub missing_images: usize,
    pub bad_codes: usize,
    pub shrunk_samples: Vec<ReportRow>,
    pub overflow_samples: Vec<ReportRow>,
    pub missing_samples: Vec<ReportRow>,
    pub bad_code_samples: Vec<ReportRow>,
    /// field label -> records where it came out empty
    pub empty: BTreeMap<String, usize>,
    /// field label -> repeated values (codes / numbers that should be unique)
    pub duplicates: BTreeMap<String, Dupes>,
}

fn label(f: &Field) -> String {
    let t = if !f.name.is_empty() { &f.name } else if !f.text.is_empty() { &f.text } else { &f.kind };
    if t.chars().count() > 40 { t.chars().take(39).collect::<String>() + "…" } else { t.clone() }
}

fn cut(s: &str, n: usize) -> String {
    s.chars().take(n).collect()
}

impl Report {
    pub fn clean(&self) -> bool {
        self.shrunk == 0 && self.overflow == 0 && self.bad_codes == 0 && self.missing_images == 0 && self.empty.is_empty() && self.duplicates.is_empty()
    }
    fn shrunk(&mut self, f: &Field, rec: usize, from: f64, to: f64, text: &str) {
        self.shrunk += 1;
        if self.shrunk_samples.len() < SAMPLES {
            self.shrunk_samples.push(ReportRow { record: rec, field: label(f), from, to, text: cut(text, 60), ..Default::default() });
        }
    }
    fn overflow(&mut self, f: &Field, rec: usize, text: &str) {
        self.overflow += 1;
        if self.overflow_samples.len() < SAMPLES {
            self.overflow_samples.push(ReportRow { record: rec, field: label(f), text: cut(text, 60), ..Default::default() });
        }
    }
    fn missing(&mut self, f: &Field, rec: usize, src: &str) {
        self.missing_images += 1;
        if self.missing_samples.len() < SAMPLES {
            self.missing_samples.push(ReportRow { record: rec, field: label(f), src: cut(src, 120), ..Default::default() });
        }
    }
    fn bad_code(&mut self, f: &Field, rec: usize, value: &str, why: &str) {
        self.bad_codes += 1;
        if self.bad_code_samples.len() < SAMPLES {
            self.bad_code_samples.push(ReportRow { record: rec, field: label(f), value: cut(value, 60), why: cut(why, 90), ..Default::default() });
        }
    }
    fn empty(&mut self, f: &Field) {
        *self.empty.entry(label(f)).or_insert(0) += 1;
    }
}

// ───────────────────────── records ─────────────────────────

/// One row of the data: loosely-keyed values ("S. No" → "sno") and its running number.
#[derive(Debug, Clone, Default)]
pub struct Row {
    map: BTreeMap<String, String>,
    seq: usize,
}

/// A row as one printed record (a copy of it, of `total`).
#[derive(Debug, Clone, Default)]
pub struct Rec {
    row: Row,
    copy: usize,
    total: usize,
}

impl Rec {
    fn get(&self, key: &str) -> Option<String> {
        let k = pic::loose(key);
        if k.is_empty() {
            return None;
        }
        self.row.map.get(&k).cloned().or_else(|| if k == "seq" { Some(self.row.seq.to_string()) } else { None })
    }
}

#[derive(Default)]
struct Loaded {
    rows: Vec<Row>,
    cols: Vec<String>,
    sheets: Vec<String>,
}

enum Src {
    Numbers { start: i64, step: i64, count: usize, pad: usize, prefix: String, suffix: String },
    Rows(Arc<Loaded>),
}

pub struct Dataset {
    src: Src,
    repeat: usize,
}

static CACHE: Mutex<Option<(String, Arc<Loaded>)>> = Mutex::new(None);

fn cached(key: String, make: impl FnOnce() -> Result<Loaded, RenderError>) -> Result<Arc<Loaded>, RenderError> {
    if let Ok(g) = CACHE.lock()
        && let Some((k, v)) = g.as_ref()
        && *k == key
    {
        return Ok(v.clone());
    }
    let v = Arc::new(make()?);
    if let Ok(mut g) = CACHE.lock() {
        *g = Some((key, v.clone()));
    }
    Ok(v)
}

fn file_stamp(path: &str) -> String {
    std::fs::metadata(path)
        .map(|m| format!("{}|{}", m.len(), m.modified().ok().and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok()).map_or(0, |d| d.as_millis())))
        .unwrap_or_default()
}

fn decode_text(b: &[u8]) -> String {
    use encoding_rs::{UTF_16BE, UTF_16LE, WINDOWS_1252};
    if b.starts_with(&[0xFF, 0xFE]) {
        return UTF_16LE.decode(&b[2..]).0.into_owned();
    }
    if b.starts_with(&[0xFE, 0xFF]) {
        return UTF_16BE.decode(&b[2..]).0.into_owned();
    }
    let b = b.strip_prefix(&[0xEF, 0xBB, 0xBF]).unwrap_or(b);
    match std::str::from_utf8(b) {
        Ok(s) => s.to_string(),
        Err(_) => WINDOWS_1252.decode(b).0.into_owned(),
    }
}

fn sniff(text: &str) -> u8 {
    let line = text.lines().find(|l| !l.trim().is_empty()).unwrap_or("");
    let mut inq = false;
    let mut n = [0usize; 4];
    for c in line.chars() {
        match c {
            '"' => inq = !inq,
            ',' if !inq => n[0] += 1,
            ';' if !inq => n[1] += 1,
            '\t' if !inq => n[2] += 1,
            '|' if !inq => n[3] += 1,
            _ => {}
        }
    }
    let best = (0..4).max_by_key(|&i| (n[i], usize::from(i == 0))).unwrap_or(0);
    if n[best] == 0 { b',' } else { [b',', b';', b'\t', b'|'][best] }
}

fn tidy_cells(cells: Vec<Vec<String>>, add_seq: bool, seq_pad: usize) -> Loaded {
    let mut it = cells.into_iter().filter(|r| r.iter().any(|c| !c.trim().is_empty()));
    let Some(head) = it.next() else { return Loaded::default() };
    let cols: Vec<String> = head.iter().enumerate().map(|(i, h)| if h.trim().is_empty() { format!("col{}", i + 1) } else { h.trim().to_string() }).collect();
    let keys: Vec<String> = cols.iter().map(|c| pic::loose(c)).collect();
    let mut rows = Vec::new();
    for (n, r) in it.enumerate() {
        let seq = n + 1;
        let mut map = BTreeMap::new();
        for (i, k) in keys.iter().enumerate() {
            if k.is_empty() {
                continue;
            }
            map.entry(k.clone()).or_insert_with(|| r.get(i).map(|s| s.trim().to_string()).unwrap_or_default());
        }
        if add_seq {
            map.entry("seq".into()).or_insert_with(|| seq.to_string());
            map.entry("n".into()).or_insert_with(|| if seq_pad > 0 { format!("{seq:0>seq_pad$}") } else { seq.to_string() });
            map.entry("num".into()).or_insert_with(|| seq.to_string());
        }
        rows.push(Row { map, seq });
        if rows.len() >= MAX_RECORDS {
            break;
        }
    }
    Loaded { rows, cols, sheets: Vec::new() }
}

fn load_csv(path: &str, add_seq: bool, seq_pad: usize) -> Result<Loaded, RenderError> {
    let bytes = std::fs::read(path).map_err(msg)?;
    let text = decode_text(&bytes);
    let mut rd = csv::ReaderBuilder::new().has_headers(false).flexible(true).delimiter(sniff(&text)).from_reader(text.as_bytes());
    let mut cells = Vec::new();
    for r in rd.records() {
        let r = r.map_err(msg)?;
        cells.push(r.iter().map(str::to_string).collect::<Vec<_>>());
    }
    Ok(tidy_cells(cells, add_seq, seq_pad))
}

fn cell_text(c: &calamine::Data) -> String {
    use calamine::Data;
    match c {
        Data::Empty | Data::Error(_) => String::new(),
        Data::String(s) => s.trim().to_string(),
        Data::Int(i) => i.to_string(),
        Data::Float(f) => {
            if f.fract() == 0.0 && f.abs() < 1e15 { format!("{}", *f as i64) } else { f.to_string() }
        }
        Data::Bool(b) => if *b { "TRUE".into() } else { "FALSE".into() },
        Data::DateTime(d) => d.as_datetime().map_or_else(|| d.as_f64().to_string(), |t| t.format("%d-%m-%Y").to_string()),
        Data::DateTimeIso(s) | Data::DurationIso(s) => s.clone(),
    }
}

fn load_xlsx(path: &str, sheet: &str, add_seq: bool, seq_pad: usize) -> Result<Loaded, RenderError> {
    use calamine::{Reader, open_workbook_auto};
    let mut wb = open_workbook_auto(path).map_err(msg)?;
    let sheets = wb.sheet_names().to_vec();
    let name = if !sheet.is_empty() && sheets.iter().any(|s| s == sheet) { sheet.to_string() } else { sheets.first().cloned().ok_or_else(|| msg("The workbook has no sheets."))? };
    let range = wb.worksheet_range(&name).map_err(msg)?;
    let cells: Vec<Vec<String>> = range.rows().map(|r| r.iter().map(cell_text).collect()).collect();
    let mut l = tidy_cells(cells, add_seq, seq_pad);
    l.sheets = sheets;
    Ok(l)
}

fn is_excel(path: &str) -> bool {
    matches!(std::path::Path::new(path).extension().and_then(|e| e.to_str()).map(str::to_lowercase).as_deref(), Some("xlsx" | "xlsm" | "xls" | "xlsb" | "ods"))
}

fn load_file(d: &DataSpec) -> Result<Arc<Loaded>, RenderError> {
    if d.path.is_empty() {
        return Err(msg("Choose a data file first."));
    }
    let key = format!("f|{}|{}|{}|{}|{}", d.path, file_stamp(&d.path), d.sheet, d.add_seq, d.seq_pad);
    cached(key, || if is_excel(&d.path) { load_xlsx(&d.path, &d.sheet, d.add_seq, d.seq_pad) } else { load_csv(&d.path, d.add_seq, d.seq_pad) })
}

struct Rng(u64);
impl Rng {
    fn next(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }
}

fn load_random(d: &DataSpec) -> Result<Arc<Loaded>, RenderError> {
    let key = format!("r|{}|{}|{}|{}|{}|{}|{}|{}", d.count, d.code_len, d.charset, d.group, d.seed, d.prefix, d.suffix, d.start);
    cached(key, || {
        let set: Vec<char> = match d.charset.as_str() {
            "digits" => "0123456789",
            "letters" => "ABCDEFGHJKLMNPQRSTUVWXYZ",
            "hex" => "0123456789ABCDEF",
            "alnum" => "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789",
            _ => "ABCDEFGHJKMNPQRSTUVWXYZ23456789",
        }
        .chars()
        .collect();
        let len = d.code_len.clamp(3, 32);
        let count = d.count.clamp(1, MAX_RECORDS);
        if (set.len() as f64).powi(len as i32) < count as f64 * 4.0 {
            return Err(msg("Those codes are too short for that many — make them longer or use a bigger character set."));
        }
        let mut rng = Rng(d.seed);
        let mut seen = HashSet::new();
        let mut rows = Vec::with_capacity(count);
        while rows.len() < count {
            let mut code: String = (0..len).map(|_| set[(rng.next() % set.len() as u64) as usize]).collect();
            if !seen.insert(code.clone()) {
                continue;
            }
            if d.group > 0 {
                code = code.chars().collect::<Vec<_>>().chunks(d.group).map(|c| c.iter().collect::<String>()).collect::<Vec<_>>().join("-");
            }
            let seq = rows.len() + 1;
            let number = format!("{}{}{}", d.prefix, code, d.suffix);
            let map: BTreeMap<String, String> = [("code", code.clone()), ("n", code), ("num", seq.to_string()), ("seq", seq.to_string()), ("number", number)].into_iter().map(|(k, v)| (k.to_string(), v)).collect();
            rows.push(Row { map, seq });
        }
        Ok(Loaded { rows, cols: vec!["code".into(), "number".into()], sheets: Vec::new() })
    })
}

fn number_count(d: &DataSpec) -> (i64, usize) {
    let mut step = if d.step == 0 { 1 } else { d.step };
    let count = match d.end {
        Some(end) => {
            if end < d.start {
                step = -step.abs();
            }
            (end.abs_diff(d.start) / step.unsigned_abs()) as usize + 1
        }
        None => d.count.max(1),
    };
    (step, count.min(MAX_RECORDS))
}

impl Dataset {
    pub fn load(d: &DataSpec) -> Result<Dataset, RenderError> {
        let repeat = d.repeat.clamp(1, 1000);
        let src = match d.kind.as_str() {
            "csv" | "data" | "xlsx" | "excel" => Src::Rows(load_file(d)?),
            "random" | "codes" => Src::Rows(load_random(d)?),
            _ => {
                let (step, count) = number_count(d);
                Src::Numbers { start: d.start, step, count, pad: d.pad, prefix: d.prefix.clone(), suffix: d.suffix.clone() }
            }
        };
        Ok(Dataset { src, repeat })
    }
    fn base(&self) -> usize {
        match &self.src {
            Src::Numbers { count, .. } => *count,
            Src::Rows(l) => l.rows.len(),
        }
    }
    pub fn len(&self) -> usize {
        (self.base() * self.repeat).min(MAX_RECORDS * 4)
    }
    pub fn is_empty(&self) -> bool {
        self.len() == 0
    }
    pub fn columns(&self) -> Vec<String> {
        match &self.src {
            Src::Numbers { .. } => vec!["number".into(), "n".into(), "num".into(), "seq".into()],
            Src::Rows(l) => l.cols.clone(),
        }
    }
    fn get(&self, i: usize) -> Rec {
        let (b, copy) = (i / self.repeat, i % self.repeat + 1);
        let total = self.len();
        let row = match &self.src {
            Src::Numbers { start, step, pad, prefix, suffix, .. } => {
                let num = start + step * b as i64;
                let digits = num.unsigned_abs().to_string();
                let core = format!("{}{:0>w$}", if num < 0 { "-" } else { "" }, digits, w = *pad);
                let seq = b + 1;
                let map: BTreeMap<String, String> = [("n", core.clone()), ("num", num.to_string()), ("seq", seq.to_string()), ("number", format!("{prefix}{core}{suffix}"))]
                    .into_iter()
                    .map(|(k, v)| (k.to_string(), v))
                    .collect();
                Row { map, seq }
            }
            Src::Rows(l) => l.rows.get(b).cloned().unwrap_or_default(),
        };
        Rec { row, copy, total }
    }
}

/// Column names, row count and Excel sheet names of a data file (for the "place a column" chips).
pub fn data_columns(path: &str, sheet: &str) -> Result<(Vec<String>, usize, Vec<String>), RenderError> {
    let d = DataSpec { kind: "csv".into(), path: path.into(), sheet: sheet.into(), ..Default::default() };
    let l = load_file(&d)?;
    let mut sheets = l.sheets.clone();
    if sheets.is_empty() && is_excel(path) {
        use calamine::{Reader, open_workbook_auto};
        sheets = open_workbook_auto(path).map_err(msg)?.sheet_names().to_vec();
    }
    Ok((l.cols.clone(), l.rows.len(), sheets))
}

/// How many pictures a photo folder holds (for its caption).
pub fn photo_count(dir: &str) -> usize {
    pic::forget_folders();
    std::fs::read_dir(dir).map_or(0, |rd| {
        rd.flatten().filter(|e| matches!(e.path().extension().and_then(|x| x.to_str()).map(str::to_lowercase).as_deref(), Some("jpg" | "jpeg" | "png" | "webp" | "bmp" | "tif" | "tiff" | "jfif" | "gif"))).count()
    })
}

// ───────────────────────── placeholders ─────────────────────────

fn title_case(s: &str) -> String {
    let mut out = String::new();
    let mut up = true;
    for c in s.chars() {
        if c.is_alphanumeric() {
            if up { out.extend(c.to_uppercase()) } else { out.extend(c.to_lowercase()) }
            up = false;
        } else {
            out.push(c);
            up = true;
        }
    }
    out
}

/// 1234567.5 → "12,34,567.5" (lakh / crore grouping).
fn indian(s: &str) -> String {
    let t = s.trim().replace(',', "");
    let (neg, t) = t.strip_prefix('-').map_or((false, t.as_str()), |r| (true, r));
    let (int, frac) = t.split_once('.').map_or((t, ""), |(a, b)| (a, b));
    if int.is_empty() || !int.chars().all(|c| c.is_ascii_digit()) || !frac.chars().all(|c| c.is_ascii_digit()) {
        return s.to_string();
    }
    let n = int.len();
    let mut out = String::new();
    for (i, c) in int.chars().enumerate() {
        let left = n - i;
        if i > 0 && (left == 3 || (left > 3 && (left - 3) % 2 == 0)) {
            out.push(',');
        }
        out.push(c);
    }
    format!("{}{}{}", if neg { "-" } else { "" }, out, if frac.is_empty() { String::new() } else { format!(".{frac}") })
}

fn date_text(pattern: &str) -> String {
    let now = chrono::Local::now();
    let mut p = if pattern.is_empty() { "dd-MM-yyyy".to_string() } else { pattern.to_string() };
    for (tok, f) in [("yyyy", "%Y"), ("MMMM", "%B"), ("MMM", "%b"), ("yy", "%y"), ("dd", "%d"), ("MM", "%m"), ("HH", "%H"), ("mm", "%M")] {
        p = p.replace(tok, f);
    }
    use std::fmt::Write;
    let mut out = String::new();
    if write!(out, "{}", now.format(&p)).is_err() {
        return now.format("%d-%m-%Y").to_string();
    }
    out
}

/// Fills `{placeholders}`: columns (loose spelling), `{n} {num} {seq} {number}`, `{date}`,
/// `{book:50} {leaf:50}`, `{total} {copy}`, `{Name|upper|lower|title|trim|money|inr|-}`; `{{ }}` = literal braces.
pub fn fill(tpl: &str, rec: &Rec) -> String {
    if !tpl.contains(['{', '}']) {
        return tpl.to_string();
    }
    let mut out = String::new();
    let mut i = 0;
    while i < tpl.len() {
        let rest = &tpl[i..];
        if rest.starts_with("{{") {
            out.push('{');
            i += 2;
        } else if rest.starts_with("}}") {
            out.push('}');
            i += 2;
        } else if rest.starts_with('{')
            && let Some(k) = rest[1..].find(['{', '}'])
            && rest[1..].as_bytes()[k] == b'}'
        {
            out.push_str(&one(&rest[1..=k], rec));
            i += k + 2;
        } else {
            let c = rest.chars().next().unwrap_or(' ');
            out.push(c);
            i += c.len_utf8();
        }
    }
    out
}

fn one(body: &str, rec: &Rec) -> String {
    let mut parts = body.split('|').map(str::trim);
    let head = parts.next().unwrap_or("");
    let mut mods: Vec<String> = Vec::new();
    let mut fallback: Option<String> = None;
    for m in parts {
        match m.to_lowercase().as_str() {
            "upper" | "lower" | "title" | "trim" | "money" | "inr" => mods.push(m.to_lowercase()),
            _ => fallback = Some(m.to_string()),
        }
    }
    let (name, arg) = head.split_once(':').map_or((head, None), |(a, b)| (a.trim(), Some(b.trim())));
    let seq = rec.row.seq;
    let per = |a: Option<&str>| a.and_then(|v| v.parse::<f64>().ok()).map_or(1, |v| (v as usize).max(1));
    let val: Option<String> = match name.to_lowercase().as_str() {
        "date" | "today" => Some(date_text(arg.unwrap_or(""))),
        "book" if arg.is_some() => Some(((seq.max(1) - 1) / per(arg) + 1).to_string()),
        "leaf" if arg.is_some() => Some(((seq.max(1) - 1) % per(arg) + 1).to_string()),
        "total" => Some(rec.total.to_string()),
        "copy" => Some(rec.copy.to_string()),
        _ => rec.get(name).or_else(|| if arg.is_some() { rec.get(head) } else { None }),
    };
    let Some(mut s) = val.filter(|v| !v.is_empty()) else { return fallback.unwrap_or_default() };
    for m in &mods {
        s = match m.as_str() {
            "upper" => s.to_uppercase(),
            "lower" => s.to_lowercase(),
            "title" => title_case(&s),
            "trim" => s.trim().to_string(),
            "money" => indian(&s),
            "inr" => format!("₹ {}", indian(&s)),
            _ => s,
        };
    }
    s
}

// ───────────────────────── colour ─────────────────────────

#[derive(Clone, Copy)]
enum Col {
    Gray(f64),
    Rgb(f64, f64, f64),
    Cmyk(f64, f64, f64, f64),
}

/// Neutral colours (black, greys) are DeviceGray — black is K only; "c,m,y,k" is real CMYK.
fn parse_color(s: &str) -> Col {
    let s = s.trim();
    if s.matches(',').count() == 3 {
        let v: Vec<f64> = s.split(',').filter_map(|p| p.trim().parse::<f64>().ok()).collect();
        if v.len() == 4 {
            let c = |x: f64| x.clamp(0.0, 100.0) / 100.0;
            return Col::Cmyk(c(v[0]), c(v[1]), c(v[2]), c(v[3]));
        }
    }
    let mut t = s.trim_start_matches('#').to_string();
    if t.len() == 3 {
        t = t.chars().flat_map(|c| [c, c]).collect();
    }
    let Some(v) = u32::from_str_radix(&t, 16).ok().filter(|_| t.len() == 6) else { return Col::Gray(0.0) };
    let (r, g, b) = (f64::from(v >> 16 & 255) / 255.0, f64::from(v >> 8 & 255) / 255.0, f64::from(v & 255) / 255.0);
    if (r - g).abs() < 0.004 && (g - b).abs() < 0.004 {
        // "almost black" is black — as a grey it would print as a 90 % screen
        return Col::Gray(if r <= 0.125 { 0.0 } else { (r * 10_000.0).round() / 10_000.0 });
    }
    Col::Rgb(r, g, b)
}

fn real(v: f64) -> Object {
    Object::Real(v as f32)
}

fn op(n: &str, a: &[f64]) -> Operation {
    Operation::new(n, a.iter().map(|&v| real(v)).collect())
}

fn set_color(ops: &mut Vec<Operation>, c: Col) {
    match c {
        Col::Gray(g) => {
            ops.push(op("g", &[g]));
            ops.push(op("G", &[g]));
        }
        Col::Rgb(r, g, b) => {
            ops.push(op("rg", &[r, g, b]));
            ops.push(op("RG", &[r, g, b]));
        }
        Col::Cmyk(c, m, y, k) => {
            ops.push(op("k", &[c, m, y, k]));
            ops.push(op("K", &[c, m, y, k]));
        }
    }
}

// ───────────────────────── text layout ─────────────────────────

fn wrap_lines(text: &str, face: &Face, size: f64, along: f64, wrap: bool) -> Vec<String> {
    let mut out = Vec::new();
    for para in text.split('\n') {
        if !wrap {
            out.push(para.to_string());
            continue;
        }
        let mut line = String::new();
        for w in para.split(' ') {
            let trial = if line.is_empty() { w.to_string() } else { format!("{line} {w}") };
            if !line.is_empty() && face.width(&trial, size) > along {
                out.push(std::mem::take(&mut line));
                line = w.to_string();
            } else {
                line = trial;
            }
        }
        out.push(line);
    }
    out
}

struct Laid {
    size: f64,
    lines: Vec<String>,
    widths: Vec<f64>,
    fits: bool,
}

#[allow(clippy::too_many_arguments)]
fn layout_text(val: &str, face: &Face, size0: f64, min_size: f64, along: f64, across: f64, fit: &str, lead: f64) -> Laid {
    let m = face.metrics();
    let (cap, desc) = (m.cap, m.desc);
    let wrap = fit == "wrap";
    let mut size = size0;
    let mut lines = wrap_lines(val, face, size, along, wrap);
    let mut widths: Vec<f64> = lines.iter().map(|l| face.width(l, size)).collect();
    let block_h = |sz: f64, n: usize| cap * sz + (n as f64 - 1.0) * lead * sz - desc * sz;
    let ok = |sz: f64, ws: &[f64], n: usize| ws.iter().copied().fold(0.0, f64::max) <= along + 0.01 && (n == 1 || block_h(sz, n) <= across + 0.01);
    let mut fits = ok(size, &widths, lines.len());
    if !fits && fit != "none" {
        if !wrap && !lines.is_empty() {
            let widest = widths.iter().copied().fold(0.0, f64::max);
            if widest > along && widest > 0.0 {
                size = min_size.max(size0 * along / widest * 0.999);
            }
            if lines.len() > 1 && block_h(size, lines.len()) > across {
                size = min_size.max(size.min(across / (cap + (lines.len() as f64 - 1.0) * lead - desc)));
            }
        } else {
            while size > min_size {
                size = min_size.max(size * 0.95);
                lines = wrap_lines(val, face, size, along, true);
                let ws: Vec<f64> = lines.iter().map(|l| face.width(l, size)).collect();
                if ok(size, &ws, lines.len()) {
                    break;
                }
            }
        }
        widths = lines.iter().map(|l| face.width(l, size)).collect();
        fits = ok(size, &widths, lines.len());
    }
    Laid { size, lines, widths, fits }
}

/// (fit, valign): a job that does not say gets what the old engine did — a box tall enough for two
/// lines wraps from the top, a one-line box keeps one line, centred.
fn text_mode(f: &Field, size: f64, across: f64, lead: f64) -> (String, String) {
    let mut fit = f.fit.to_lowercase();
    let mut auto_top = false;
    if !matches!(fit.as_str(), "shrink" | "wrap" | "none") {
        if across >= 2.2 * size * lead.max(1.0) / 1.2 {
            fit = "wrap".into();
            auto_top = true;
        } else {
            fit = "shrink".into();
        }
    }
    let mut valign = f.valign.to_lowercase();
    if !matches!(valign.as_str(), "top" | "middle" | "bottom") {
        valign = if auto_top { "top".into() } else { "middle".into() };
    }
    (fit, valign)
}

fn first_baseline(valign: &str, across: f64, size: f64, n: usize, lead: f64, m: &font::Metrics) -> f64 {
    match valign {
        "top" => m.asc * size,
        "bottom" => across + m.desc * size - (n as f64 - 1.0) * lead * size,
        _ => {
            let extent = m.cap * size + (n as f64 - 1.0) * lead * size;
            (across - extent) / 2.0 + m.cap * size
        }
    }
}

// ───────────────────────── drawing ─────────────────────────

fn latin1(s: &str) -> Vec<u8> {
    s.chars().map(|c| if (c as u32) < 256 { c as u32 as u8 } else { b'?' }).collect()
}

struct Ctx {
    doc: Document,
    emb: Embedder,
    std: BTreeMap<&'static str, ObjectId>,
    imgs: HashMap<String, (ObjectId, u32, u32)>,
    rep: Report,
}

#[derive(Default)]
struct Side {
    ops: Vec<Operation>,
    fonts: BTreeMap<String, ObjectId>,
    xobj: BTreeMap<String, ObjectId>,
}

impl Ctx {
    fn std_font(&mut self, side: &mut Side, base: &'static str) -> String {
        let id = *self.std.entry(base).or_insert_with(|| {
            let mut f = Dictionary::new();
            f.set("Type", Object::Name(b"Font".to_vec()));
            f.set("Subtype", Object::Name(b"Type1".to_vec()));
            f.set("BaseFont", Object::Name(base.as_bytes().to_vec()));
            f.set("Encoding", Object::Name(b"WinAnsiEncoding".to_vec()));
            self.doc.add_object(Object::Dictionary(f))
        });
        let key = format!("F{}", base.replace('-', ""));
        side.fonts.insert(key.clone(), id);
        key
    }
}

/// A barcode's modules (1 = bar) or why it cannot be made.
pub(crate) fn barcode_modules(sym: &str, value: &str) -> Result<Vec<u8>, String> {
    use barcoders::sym::{code11::Code11, code39::Code39, code93::Code93, code128::Code128, codabar::Codabar, ean8::EAN8, ean13::EAN13, tf::TF};
    let v = value.trim();
    let digits = v.chars().all(|c| c.is_ascii_digit());
    let err = |e: barcoders::error::Error| e.to_string();
    match sym.to_lowercase().as_str() {
        "code39" => {
            if v.chars().any(|c| !(c.is_ascii_alphanumeric() || " -.$/+%".contains(c))) {
                return Err("Code 39 takes letters, digits and - . $ / + % only".into());
            }
            Code39::new(v.to_uppercase()).map(|b| b.encode()).map_err(err)
        }
        "code93" => Code93::new(v.to_uppercase()).map(|b| b.encode()).map_err(err),
        "code11" => Code11::new(v).map(|b| b.encode()).map_err(err),
        "codabar" => Codabar::new(v).map(|b| b.encode()).map_err(err),
        "i2of5" | "itf" => {
            if !digits {
                return Err("ITF takes digits only".into());
            }
            let d = if v.len() % 2 == 1 { format!("0{v}") } else { v.to_string() };
            TF::interleaved(d).map(|b| b.encode()).map_err(err)
        }
        "ean13" | "isbn" => {
            if !(digits && matches!(v.len(), 12 | 13)) {
                return Err("EAN-13 needs 12 or 13 digits".into());
            }
            EAN13::new(v).map(|b| b.encode()).map_err(err)
        }
        "upca" => {
            if !(digits && matches!(v.len(), 11 | 12)) {
                return Err("UPC-A needs 11 or 12 digits".into());
            }
            EAN13::new(format!("0{v}")).map(|b| b.encode()).map_err(err)
        }
        "ean8" => {
            if !(digits && matches!(v.len(), 7 | 8)) {
                return Err("EAN-8 needs 7 or 8 digits".into());
            }
            EAN8::new(v).map(|b| b.encode()).map_err(err)
        }
        "msi" => Err("MSI is not supported".into()),
        _ => {
            if v.is_empty() {
                return Err("empty".into());
            }
            Code128::new(format!("\u{0181}{v}")).map(|b| b.encode()).map_err(err)
        }
    }
}

fn fit_mode(f: &Field) -> &'static str {
    match f.fit.to_lowercase().as_str() {
        "cover" => "cover",
        "stretch" => "stretch",
        "contain" => "contain",
        _ if f.keep_proportion => "contain",
        _ => "stretch",
    }
}

fn clip_shape(ops: &mut Vec<Operation>, shape: &str, x: f64, y: f64, w: f64, h: f64) {
    const K: f64 = 0.552_284_749_8;
    match shape {
        "circle" => {
            let (cx, cy, rx, ry) = (x + w / 2.0, y + h / 2.0, w / 2.0, h / 2.0);
            ops.push(op("m", &[cx + rx, cy]));
            ops.push(op("c", &[cx + rx, cy + K * ry, cx + K * rx, cy + ry, cx, cy + ry]));
            ops.push(op("c", &[cx - K * rx, cy + ry, cx - rx, cy + K * ry, cx - rx, cy]));
            ops.push(op("c", &[cx - rx, cy - K * ry, cx - K * rx, cy - ry, cx, cy - ry]));
            ops.push(op("c", &[cx + K * rx, cy - ry, cx + rx, cy - K * ry, cx + rx, cy]));
        }
        "round" | "rounded" => {
            let r = w.min(h) * 0.12;
            let k = r * K;
            ops.push(op("m", &[x + r, y]));
            ops.push(op("l", &[x + w - r, y]));
            ops.push(op("c", &[x + w - r + k, y, x + w, y + r - k, x + w, y + r]));
            ops.push(op("l", &[x + w, y + h - r]));
            ops.push(op("c", &[x + w, y + h - r + k, x + w - r + k, y + h, x + w - r, y + h]));
            ops.push(op("l", &[x + r, y + h]));
            ops.push(op("c", &[x + r - k, y + h, x, y + h - r + k, x, y + h - r]));
            ops.push(op("l", &[x, y + r]));
            ops.push(op("c", &[x, y + r - k, x + r - k, y, x + r, y]));
        }
        _ => ops.push(op("re", &[x, y, w, h])),
    }
    ops.push(Operation::new("h", vec![]));
    ops.push(Operation::new("W", vec![]));
    ops.push(Operation::new("n", vec![]));
}

fn draw_image(ctx: &mut Ctx, side: &mut Side, job: &Job, f: &Field, rec: &Rec, cw: f64, ch: f64) {
    let src = fill(&f.text, rec);
    let no = rec.row.seq;
    if src.trim().is_empty() {
        ctx.rep.empty(f);
        return;
    }
    let Some(path) = pic::find_image(&src, &job.image_dir) else {
        ctx.rep.missing(f, no, &src);
        return;
    };
    let fit = fit_mode(f);
    let dpi = if job.image_dpi == 0 { 300 } else { job.image_dpi.clamp(72, 1200) };
    let key = format!("{}|{:.1}|{:.1}|{fit}|{dpi}", path.display(), cw, ch);
    let (id, pw, ph) = if let Some(&hit) = ctx.imgs.get(&key) {
        hit
    } else {
        let p = match pic::prepare(&path, cw, ch, fit, dpi) {
            Ok(p) => p,
            Err(e) => {
                ctx.rep.missing(f, no, &format!("{src} (unreadable: {e})"));
                return;
            }
        };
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
                d.set("SMask", Object::Reference(ctx.doc.add_object(Object::Stream(ms))));
            }
            let mut s = Stream::new(d, p.raw);
            let _ = s.compress();
            s
        };
        let id = ctx.doc.add_object(Object::Stream(stream));
        ctx.imgs.insert(key, (id, p.w, p.h));
        (id, p.w, p.h)
    };
    let (w, h) = if fit == "contain" {
        let sc = (cw / f64::from(pw)).min(ch / f64::from(ph));
        (f64::from(pw) * sc, f64::from(ph) * sc)
    } else {
        (cw, ch)
    };
    let (x, y) = (-w / 2.0, -h / 2.0);
    let name = format!("Im{}", id.0);
    side.xobj.insert(name.clone(), id);
    let ops = &mut side.ops;
    ops.push(Operation::new("q", vec![]));
    let shape = f.shape.to_lowercase();
    if matches!(shape.as_str(), "circle" | "round" | "rounded") {
        clip_shape(ops, &shape, x, y, w, h);
    }
    ops.push(op("cm", &[w, 0.0, 0.0, h, x, y]));
    ops.push(Operation::new("Do", vec![Object::Name(name.into_bytes())]));
    ops.push(Operation::new("Q", vec![]));
}

#[allow(clippy::too_many_lines)]
fn draw_text(ctx: &mut Ctx, side: &mut Side, f: &Field, value: &str, cw: f64, ch: f64, rec_no: usize) {
    if value.trim().is_empty() {
        ctx.rep.empty(f);
        return;
    }
    let size0 = f.size.max(1.0);
    let min_size = f.min_size.max(1.0);
    let lead = if f.lineheight > 0.0 { f.lineheight } else { 1.2 };
    let (fit, valign) = text_mode(f, size0, ch, lead);
    let face = font::resolve(&f.font, f.bold, f.italic, value);
    let m = face.metrics();
    let laid = layout_text(value, &face, size0, min_size, cw, ch, &fit, lead);
    if laid.size < size0 - 0.05 {
        ctx.rep.shrunk(f, rec_no, size0, laid.size, value);
    }
    if !laid.fits {
        ctx.rep.overflow(f, rec_no, value);
    }
    let size = laid.size;
    let b0 = first_baseline(&valign, ch, size, laid.lines.len(), lead, &m);
    let (res, key, ttf, fake) = match &face {
        Face::Std(base) => (ctx.std_font(side, base), String::new(), None, false),
        Face::Ttf(t, fake) => {
            let (name, id) = ctx.emb.use_face(&mut ctx.doc, t);
            side.fonts.insert(name.clone(), id);
            (name, t.key.clone(), Some(t.clone()), *fake)
        }
    };
    for (i, (line, tw)) in laid.lines.iter().zip(&laid.widths).enumerate() {
        if line.is_empty() {
            continue;
        }
        let start = match f.align.to_lowercase().as_str() {
            "center" | "centre" => (cw - tw) / 2.0,
            "right" => cw - tw,
            _ => 0.0,
        };
        let x = -cw / 2.0 + start;
        let y = ch / 2.0 - (b0 + i as f64 * lead * size);
        match &ttf {
            Some(t) => font::show_ttf(&mut side.ops, &mut ctx.emb, &res, &key, t, line, size, x, y, fake),
            None => {
                side.ops.push(Operation::new("BT", vec![]));
                side.ops.push(Operation::new("Tf", vec![Object::Name(res.clone().into_bytes()), real(size)]));
                side.ops.push(op("Td", &[x, y]));
                side.ops.push(Operation::new("Tj", vec![Object::string_literal(latin1(line))]));
                side.ops.push(Operation::new("ET", vec![]));
            }
        }
        if f.underline {
            let uy = y - (size * 0.11).max(0.6);
            side.ops.push(op("w", &[(size * 0.055).max(0.35)]));
            side.ops.push(op("m", &[x, uy]));
            side.ops.push(op("l", &[x + tw, uy]));
            side.ops.push(Operation::new("S", vec![]));
        }
    }
}

fn draw_field(ctx: &mut Ctx, side: &mut Side, job: &Job, f: &Field, rec: &Rec, ph: f64) {
    let (x, y, w, h) = (mm_to_pt(f.x), mm_to_pt(f.y), mm_to_pt(f.w).max(2.0), mm_to_pt(f.h).max(2.0));
    let (cx, cy) = (x + w / 2.0, ph - (y + h / 2.0));
    let rot = f.rotate.rem_euclid(360);
    let rot = [0, 90, 180, 270].into_iter().min_by_key(|r| (rot - r).abs()).unwrap_or(0);
    let (cw, ch) = if rot == 90 || rot == 270 { (h, w) } else { (w, h) };
    let (s, c) = (f64::from(rot).to_radians().sin(), f64::from(rot).to_radians().cos());
    let no = rec.row.seq;
    let ops = &mut side.ops;
    ops.push(Operation::new("q", vec![]));
    // 90 turns the text counter-clockwise: it reads upward, like the spine of a bill book
    ops.push(op("cm", &[c, s, -s, c, cx, cy]));
    ops.push(op("re", &[-cw / 2.0, -ch / 2.0, cw, ch]));
    ops.push(Operation::new("W", vec![]));
    ops.push(Operation::new("n", vec![]));
    set_color(ops, parse_color(&f.color));
    match f.kind.as_str() {
        "qr" => {
            use qrcode::{Color, EcLevel, QrCode};
            let value = fill(&f.text, rec);
            if value.trim().is_empty() {
                ctx.rep.empty(f);
            } else {
                let lvl = match f.level.to_uppercase().as_str() {
                    "L" => EcLevel::L,
                    "Q" => EcLevel::Q,
                    "H" => EcLevel::H,
                    _ => EcLevel::M,
                };
                match QrCode::with_error_correction_level(value.as_bytes(), lvl) {
                    Ok(code) => {
                        let n = code.width();
                        let side_len = cw.min(ch);
                        let m = side_len / n as f64;
                        let cols = code.to_colors();
                        for row in 0..n {
                            let mut col = 0;
                            while col < n {
                                if cols[row * n + col] == Color::Dark {
                                    let start = col;
                                    while col < n && cols[row * n + col] == Color::Dark {
                                        col += 1;
                                    }
                                    side.ops.push(op("re", &[-side_len / 2.0 + start as f64 * m, side_len / 2.0 - (row as f64 + 1.0) * m, (col - start) as f64 * m + 0.02, m + 0.02]));
                                } else {
                                    col += 1;
                                }
                            }
                        }
                        side.ops.push(Operation::new("f", vec![]));
                    }
                    Err(e) => ctx.rep.bad_code(f, no, &value, &e.to_string()),
                }
            }
        }
        "barcode" => {
            let value = fill(&f.text, rec);
            if value.trim().is_empty() {
                ctx.rep.empty(f);
            } else {
                match barcode_modules(&f.symbology, &value) {
                    Ok(mods) => {
                        let label = if f.text_below { (ch * 0.22).min(ch) } else { 0.0 };
                        let bw = cw / mods.len() as f64;
                        let mut i = 0;
                        while i < mods.len() {
                            if mods[i] == 1 {
                                let j = (i..mods.len()).find(|&k| mods[k] == 0).unwrap_or(mods.len());
                                side.ops.push(op("re", &[-cw / 2.0 + i as f64 * bw, -ch / 2.0 + label, (j - i) as f64 * bw, ch - label]));
                                i = j;
                            } else {
                                i += 1;
                            }
                        }
                        side.ops.push(Operation::new("f", vec![]));
                        if f.text_below && label > 2.0 {
                            let size = (label * 0.85).min(10.0);
                            let key = ctx.std_font(side, "Helvetica");
                            let tw = Face::Std("Helvetica").width(&value, size);
                            side.ops.push(Operation::new("BT", vec![]));
                            side.ops.push(Operation::new("Tf", vec![Object::Name(key.into_bytes()), real(size)]));
                            side.ops.push(op("Td", &[-tw / 2.0, -ch / 2.0 + label * 0.2]));
                            side.ops.push(Operation::new("Tj", vec![Object::string_literal(latin1(&value))]));
                            side.ops.push(Operation::new("ET", vec![]));
                        }
                    }
                    Err(why) => ctx.rep.bad_code(f, no, &value, &why),
                }
            }
        }
        "image" => draw_image(ctx, side, job, f, rec, cw, ch),
        _ => {
            let value = fill(&f.text, rec);
            draw_text(ctx, side, f, &value, cw, ch, no);
        }
    }
    side.ops.push(Operation::new("Q", vec![]));
}

// ───────────────────────── pre-flight ─────────────────────────

fn code_problem(value: &str, sym: &str) -> Option<String> {
    if value.trim().is_empty() {
        return Some("empty".into());
    }
    barcode_modules(sym, value).err()
}

/// Every record the job will print: those picked by "1-50, 75" or by from / to (0-based).
pub fn selected(job: &Job, total: usize) -> Vec<usize> {
    let mut out = Vec::new();
    if !job.pick.trim().is_empty() {
        for t in job.pick.split([',', ';', ' ']).map(str::trim).filter(|t| !t.is_empty()) {
            let (a, b) = t.split_once('-').map_or((t, t), |(a, b)| (a.trim(), b.trim()));
            let a = a.parse::<usize>().unwrap_or(1).max(1);
            let b = if b.is_empty() { total } else { b.parse::<usize>().unwrap_or(a) };
            out.extend((a..=b.min(total)).map(|n| n - 1));
        }
    } else {
        let from = job.record_from.max(1) - 1;
        let to = if job.record_to == 0 { total } else { job.record_to.min(total) };
        out.extend(from..to.max(from));
    }
    out
}

/// Repeated codes / numbers across the records.
fn duplicates(job: &Job, ds: &Dataset, idx: &[usize], rep: &mut Report) {
    let fields: Vec<&Field> = job.front.iter().chain(&job.back).filter(|f| matches!(f.kind.as_str(), "barcode" | "qr" | "number") && f.text.contains('{')).collect();
    if fields.is_empty() || idx.len() < 2 {
        return;
    }
    let mut seen_seq = HashSet::new();
    let recs: Vec<Rec> = idx.iter().map(|&i| ds.get(i)).filter(|r| seen_seq.insert(r.row.seq)).collect();
    for f in fields {
        let mut counts: HashMap<String, usize> = HashMap::new();
        for r in &recs {
            let v = fill(&f.text, r).trim().to_string();
            if !v.is_empty() {
                *counts.entry(v).or_insert(0) += 1;
            }
        }
        let mut dup: Vec<String> = counts.into_iter().filter(|(_, n)| *n > 1).map(|(v, _)| v).collect();
        dup.sort();
        if !dup.is_empty() {
            rep.duplicates.insert(label(f), Dupes { values: dup.len(), samples: dup.into_iter().take(12).collect() });
        }
    }
}

/// Goes through every record without writing a PDF: texts too long for their box, photos that are
/// missing, codes that cannot be made, codes that repeat.
pub fn check(job: &Job) -> Result<(usize, Report), RenderError> {
    pic::forget_folders();
    let ds = Dataset::load(&job.data)?;
    if ds.is_empty() {
        return Err(msg("The data has no rows."));
    }
    let idx = selected(job, ds.len());
    let mut rep = Report::default();
    duplicates(job, &ds, &idx, &mut rep);
    for &i in &idx {
        let rec = ds.get(i);
        for f in job.front.iter().chain(&job.back) {
            let no = rec.row.seq;
            let value = fill(&f.text, &rec);
            match f.kind.as_str() {
                "image" => {
                    if value.trim().is_empty() {
                        rep.empty(f);
                    } else if pic::find_image(&value, &job.image_dir).is_none() {
                        rep.missing(f, no, &value);
                    }
                }
                "qr" => {
                    if value.trim().is_empty() {
                        rep.empty(f);
                    }
                }
                "barcode" => match code_problem(&value, &f.symbology).as_deref() {
                    Some("empty") => rep.empty(f),
                    Some(why) => rep.bad_code(f, no, &value, why),
                    None => {}
                },
                _ => {
                    if value.trim().is_empty() {
                        rep.empty(f);
                        continue;
                    }
                    let rot = f.rotate.rem_euclid(360);
                    let (w, h) = (mm_to_pt(f.w).max(2.0), mm_to_pt(f.h).max(2.0));
                    let (along, across) = if rot == 90 || rot == 270 { (h, w) } else { (w, h) };
                    let lead = if f.lineheight > 0.0 { f.lineheight } else { 1.2 };
                    let size0 = f.size.max(1.0);
                    let (fit, _) = text_mode(f, size0, across, lead);
                    let face = font::resolve(&f.font, f.bold, f.italic, &value);
                    let l = layout_text(&value, &face, size0, f.min_size.max(1.0), along, across, &fit, lead);
                    if l.size < size0 - 0.05 {
                        rep.shrunk(f, no, size0, l.size, &value);
                    }
                    if !l.fits {
                        rep.overflow(f, no, &value);
                    }
                }
            }
        }
    }
    Ok((idx.len(), rep))
}

// ───────────────────────── build ─────────────────────────

fn finish_side(ctx: &mut Ctx, side: Side, pw: f64, ph: f64, parent: Option<ObjectId>) -> Result<ObjectId, RenderError> {
    let mut res = Dictionary::new();
    let mut xo = Dictionary::new();
    for (k, v) in &side.xobj {
        xo.set(k.clone(), Object::Reference(*v));
    }
    res.set("XObject", Object::Dictionary(xo));
    let mut fd = Dictionary::new();
    for (k, v) in &side.fonts {
        fd.set(k.clone(), Object::Reference(*v));
    }
    res.set("Font", Object::Dictionary(fd));
    let mut stream = Stream::new(Dictionary::new(), Content { operations: side.ops }.encode()?);
    let _ = stream.compress();
    match parent {
        Some(root) => {
            let content = ctx.doc.add_object(Object::Stream(stream));
            let mut page = Dictionary::new();
            page.set("Type", Object::Name(b"Page".to_vec()));
            page.set("Parent", Object::Reference(root));
            page.set("MediaBox", Object::Array(vec![real(0.0), real(0.0), real(pw), real(ph)]));
            page.set("Resources", Object::Dictionary(res));
            page.set("Contents", Object::Reference(content));
            Ok(ctx.doc.add_object(Object::Dictionary(page)))
        }
        None => {
            stream.dict.set("Type", Object::Name(b"XObject".to_vec()));
            stream.dict.set("Subtype", Object::Name(b"Form".to_vec()));
            stream.dict.set("BBox", Object::Array(vec![real(0.0), real(0.0), real(pw), real(ph)]));
            stream.dict.set("Resources", Object::Dictionary(res));
            Ok(ctx.doc.add_object(Object::Stream(stream)))
        }
    }
}

/// Where the cells of a sheet sit: (cols, rows, x0, y0) with y from the top.
fn grid(s: &SheetSpec, pw: f64, ph: f64) -> (usize, usize, f64, f64) {
    let (sw, sh) = (mm_to_pt(s.w_mm), mm_to_pt(s.h_mm));
    let (m, gx, gy) = (mm_to_pt(s.margin_mm), mm_to_pt(s.gap_x_mm), mm_to_pt(s.gap_y_mm));
    let fit = |avail: f64, cell: f64, gap: f64| (((avail + gap) / (cell + gap)).floor() as usize).max(1);
    let cols = if s.cols > 0 { s.cols } else { fit(sw - 2.0 * m, pw, gx) };
    let rows = if s.rows > 0 { s.rows } else { fit(sh - 2.0 * m, ph, gy) };
    let x0 = (sw - (cols as f64 * pw + (cols as f64 - 1.0) * gx)) / 2.0;
    let y0 = (sh - (rows as f64 * ph + (rows as f64 - 1.0) * gy)) / 2.0;
    (cols, rows, x0, y0)
}

/// Builds the PDF. `only` = Some(i) makes just record `i` (0-based) — the live preview (on a sheet
/// job: the whole sheet that record is on).
#[allow(clippy::too_many_lines)]
pub fn build(job: &Job, only: Option<usize>) -> Result<(Document, usize, Report), RenderError> {
    pic::forget_folders();
    let ds = Dataset::load(&job.data)?;
    let total = ds.len();
    if total == 0 {
        return Err(msg("The data has no rows."));
    }
    let (mut doc, tpl_forms, (pw, ph)) = if job.template.is_empty() {
        (Document::with_version("1.5"), Vec::new(), (mm_to_pt(job.page_w_mm), mm_to_pt(job.page_h_mm)))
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
    let sheet = job.sheet.on;
    let (cols, rows, x0, y0) = grid(&job.sheet, pw, ph);
    let per = cols * rows;
    let idx: Vec<usize> = match only {
        Some(i) if sheet => {
            let i = i.min(total - 1);
            let start = i / per * per;
            (start..(start + per).min(total)).collect()
        }
        Some(i) => vec![i.min(total - 1)],
        None => selected(job, total),
    };
    if idx.is_empty() {
        return Err(msg("No records in that range."));
    }
    let two = job.duplex && (tpl_forms.len() >= 2 || !job.back.is_empty());
    let mut ctx = Ctx { doc, emb: Embedder::default(), std: BTreeMap::new(), imgs: HashMap::new(), rep: Report::default() };
    duplicates(job, &ds, &idx, &mut ctx.rep);
    let mut kids: Vec<Object> = Vec::new();
    let mut cells: Vec<(ObjectId, Option<ObjectId>)> = Vec::new();
    for &i in &idx {
        let rec = ds.get(i);
        let mut made: Vec<ObjectId> = Vec::new();
        for (fields, tpl) in [(&job.front, tpl_forms.first().copied()), (&job.back, tpl_forms.get(1).copied())].into_iter().take(if two { 2 } else { 1 }) {
            let mut side = Side::default();
            if let Some(t) = tpl {
                side.xobj.insert("T0".into(), t);
                side.ops.extend([Operation::new("q", vec![]), Operation::new("Do", vec![Object::Name(b"T0".to_vec())]), Operation::new("Q", vec![])]);
            }
            for f in fields {
                draw_field(&mut ctx, &mut side, job, f, &rec, ph);
            }
            made.push(finish_side(&mut ctx, side, pw, ph, if sheet { None } else { Some(root) })?);
        }
        if sheet {
            cells.push((made[0], made.get(1).copied()));
        } else {
            kids.extend(made.into_iter().map(Object::Reference));
        }
    }
    if sheet {
        let s = &job.sheet;
        let (sw, sh) = (mm_to_pt(s.w_mm), mm_to_pt(s.h_mm));
        let (gx, gy) = (mm_to_pt(s.gap_x_mm), mm_to_pt(s.gap_y_mm));
        for chunk in cells.chunks(per) {
            for back in 0..(if two { 2 } else { 1 }) {
                let mut side = Side::default();
                for (n, (front, bk)) in chunk.iter().enumerate() {
                    let (c, r) = (n % cols, n / cols);
                    let c = if back == 1 { cols - 1 - c } else { c };
                    let (x, y_top) = (x0 + c as f64 * (pw + gx), y0 + r as f64 * (ph + gy));
                    let y = sh - y_top - ph;
                    let id = if back == 1 { bk.unwrap_or(*front) } else { *front };
                    let name = format!("S{}", id.0);
                    side.xobj.insert(name.clone(), id);
                    side.ops.push(Operation::new("q", vec![]));
                    side.ops.push(op("cm", &[1.0, 0.0, 0.0, 1.0, x, y]));
                    side.ops.push(Operation::new("Do", vec![Object::Name(name.into_bytes())]));
                    side.ops.push(Operation::new("Q", vec![]));
                    if s.marks {
                        let (o, l) = (mm_to_pt(1.0), mm_to_pt(3.0));
                        side.ops.push(Operation::new("q", vec![]));
                        side.ops.push(op("G", &[0.0]));
                        side.ops.push(op("w", &[0.25]));
                        for (cx, cy, dx, dy) in [(x, y, -1.0, -1.0), (x + pw, y, 1.0, -1.0), (x, y + ph, -1.0, 1.0), (x + pw, y + ph, 1.0, 1.0)] {
                            side.ops.push(op("m", &[cx + dx * o, cy]));
                            side.ops.push(op("l", &[cx + dx * (o + l), cy]));
                            side.ops.push(op("m", &[cx, cy + dy * o]));
                            side.ops.push(op("l", &[cx, cy + dy * (o + l)]));
                        }
                        side.ops.push(Operation::new("S", vec![]));
                        side.ops.push(Operation::new("Q", vec![]));
                    }
                }
                kids.push(Object::Reference(finish_side(&mut ctx, side, sw, sh, Some(root))?));
            }
        }
    }
    ctx.emb.finish(&mut ctx.doc);
    let n = kids.len();
    if let Some(Object::Dictionary(d)) = ctx.doc.objects.get_mut(&root) {
        d.set("Kids", Object::Array(kids));
        d.set("Count", Object::Integer(n as i64));
        d.remove(b"Rotate");
        d.remove(b"MediaBox");
    }
    ctx.doc.prune_objects();
    Ok((ctx.doc, idx.len(), ctx.rep))
}

/// Total records the job will print (for the readout).
pub fn record_count(job: &Job) -> Result<usize, RenderError> {
    Ok(Dataset::load(&job.data)?.len())
}

#[cfg(test)]
mod tests;
