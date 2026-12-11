//! Small PDF helpers shared by every engine: object lookup, matrices, page boxes, functions
//! and colour spaces (with a plain conversion to RGB for previews and SVG).

use lopdf::{Dictionary, Document, Object, ObjectId, Stream};

pub type M = [f64; 6];
pub const ID: M = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];

/// `a` then `b` (PDF's `a × b`).
pub fn mul(a: &M, b: &M) -> M {
    [
        a[0] * b[0] + a[1] * b[2],
        a[0] * b[1] + a[1] * b[3],
        a[2] * b[0] + a[3] * b[2],
        a[2] * b[1] + a[3] * b[3],
        a[4] * b[0] + a[5] * b[2] + b[4],
        a[4] * b[1] + a[5] * b[3] + b[5],
    ]
}
pub fn apply(m: &M, x: f64, y: f64) -> (f64, f64) {
    (x * m[0] + y * m[2] + m[4], x * m[1] + y * m[3] + m[5])
}
pub fn invert(m: &M) -> Option<M> {
    let det = m[0] * m[3] - m[1] * m[2];
    if det.abs() < 1e-12 {
        return None;
    }
    let (a, b, c, d) = (m[3] / det, -m[1] / det, -m[2] / det, m[0] / det);
    Some([a, b, c, d, -(m[4] * a + m[5] * c), -(m[4] * b + m[5] * d)])
}
/// Mean scale of a matrix (square root of the area factor).
pub fn scale_of(m: &M) -> f64 {
    (m[0] * m[3] - m[1] * m[2]).abs().sqrt()
}

pub fn deref<'a>(doc: &'a Document, o: &'a Object) -> &'a Object {
    match o {
        Object::Reference(id) => doc.get_object(*id).map(|x| deref(doc, x)).unwrap_or(o),
        _ => o,
    }
}
pub fn dict<'a>(doc: &'a Document, o: &'a Object) -> Option<&'a Dictionary> {
    match deref(doc, o) {
        Object::Dictionary(d) => Some(d),
        Object::Stream(s) => Some(&s.dict),
        _ => None,
    }
}
pub fn stream<'a>(doc: &'a Document, o: &'a Object) -> Option<&'a Stream> {
    match deref(doc, o) {
        Object::Stream(s) => Some(s),
        _ => None,
    }
}
pub fn get<'a>(doc: &'a Document, d: &'a Dictionary, k: &[u8]) -> Option<&'a Object> {
    d.get(k).ok().map(|o| deref(doc, o))
}
pub fn sub<'a>(doc: &'a Document, d: &'a Dictionary, k: &[u8]) -> Option<&'a Dictionary> {
    d.get(k).ok().and_then(|o| dict(doc, o))
}
pub fn name(o: &Object) -> Option<String> {
    o.as_name()
        .ok()
        .map(|n| String::from_utf8_lossy(n).to_string())
}
pub fn get_name(doc: &Document, d: &Dictionary, k: &[u8]) -> Option<String> {
    get(doc, d, k).and_then(name)
}
pub fn f(o: &Object) -> Option<f64> {
    match o {
        Object::Integer(i) => Some(*i as f64),
        Object::Real(r) => Some(*r as f64),
        _ => None,
    }
}
pub fn get_f(doc: &Document, d: &Dictionary, k: &[u8]) -> Option<f64> {
    get(doc, d, k).and_then(f)
}
pub fn nums(doc: &Document, o: &Object) -> Vec<f64> {
    match deref(doc, o) {
        Object::Array(a) => a.iter().map(|x| f(deref(doc, x)).unwrap_or(0.0)).collect(),
        _ => vec![],
    }
}
pub fn get_nums(doc: &Document, d: &Dictionary, k: &[u8]) -> Vec<f64> {
    d.get(k).map(|o| nums(doc, o)).unwrap_or_default()
}
pub fn text(o: &Object) -> String {
    match o {
        Object::String(b, _) => decode_text(b),
        Object::Name(n) => String::from_utf8_lossy(n).to_string(),
        _ => String::new(),
    }
}
/// PDF text string: UTF-16BE with BOM, else PDFDocEncoding (≈ Latin-1).
pub fn decode_text(b: &[u8]) -> String {
    if b.len() >= 2 && b[0] == 0xfe && b[1] == 0xff {
        let u: Vec<u16> = b[2..]
            .chunks(2)
            .map(|p| u16::from_be_bytes([p[0], *p.get(1).unwrap_or(&0)]))
            .collect();
        String::from_utf16_lossy(&u)
    } else if b.starts_with(&[0xef, 0xbb, 0xbf]) {
        String::from_utf8_lossy(&b[3..]).to_string()
    } else {
        b.iter().map(|&c| c as char).collect()
    }
}

/// Decoded stream bytes (no DCT/JPX decoding — those come back as they are).
pub fn content_bytes(s: &Stream) -> Vec<u8> {
    s.decompressed_content()
        .unwrap_or_else(|_| s.content.clone())
}

/// Page attribute, looked up the `/Parent` chain.
pub fn inherited<'a>(doc: &'a Document, page: ObjectId, key: &[u8]) -> Option<&'a Object> {
    let mut id = page;
    for _ in 0..32 {
        let d = doc.get_dictionary(id).ok()?;
        if let Ok(o) = d.get(key) {
            return Some(deref(doc, o));
        }
        id = d.get(b"Parent").ok()?.as_reference().ok()?;
    }
    None
}
pub fn page_box(doc: &Document, page: ObjectId, key: &[u8]) -> Option<[f64; 4]> {
    let v = nums(doc, inherited(doc, page, key)?);
    (v.len() == 4).then(|| {
        [
            v[0].min(v[2]),
            v[1].min(v[3]),
            v[0].max(v[2]),
            v[1].max(v[3]),
        ]
    })
}
pub fn media_box(doc: &Document, page: ObjectId) -> [f64; 4] {
    page_box(doc, page, b"MediaBox").unwrap_or([0.0, 0.0, 612.0, 792.0])
}
/// CropBox clipped to MediaBox: what viewers show.
pub fn crop_box(doc: &Document, page: ObjectId) -> [f64; 4] {
    let m = media_box(doc, page);
    match page_box(doc, page, b"CropBox") {
        Some(c) => [
            c[0].max(m[0]),
            c[1].max(m[1]),
            c[2].min(m[2]),
            c[3].min(m[3]),
        ],
        None => m,
    }
}
pub fn rotation(doc: &Document, page: ObjectId) -> i64 {
    inherited(doc, page, b"Rotate")
        .and_then(|o| o.as_i64().ok())
        .unwrap_or(0)
        .rem_euclid(360)
}
pub fn resources(doc: &Document, page: ObjectId) -> Dictionary {
    inherited(doc, page, b"Resources")
        .and_then(|o| dict(doc, o))
        .cloned()
        .unwrap_or_default()
}
/// All content streams of a page joined with a newline.
pub fn page_content(doc: &Document, page: ObjectId) -> Vec<u8> {
    let Ok(d) = doc.get_dictionary(page) else {
        return vec![];
    };
    let mut out = Vec::new();
    let list: Vec<&Object> = match d.get(b"Contents").map(|o| deref(doc, o)) {
        Ok(Object::Array(a)) => a.iter().collect(),
        Ok(o) => vec![o],
        Err(_) => vec![],
    };
    for o in list {
        if let Some(s) = stream(doc, o) {
            out.extend(content_bytes(s));
            out.push(b'\n');
        }
    }
    out
}

/* ───────── functions (types 0, 2, 3, 4) ───────── */

#[derive(Debug, Clone)]
pub enum Func {
    Sampled {
        domain: Vec<f64>,
        range: Vec<f64>,
        size: Vec<usize>,
        bps: u32,
        encode: Vec<f64>,
        decode: Vec<f64>,
        samples: Vec<u8>,
    },
    Exp {
        domain: Vec<f64>,
        c0: Vec<f64>,
        c1: Vec<f64>,
        n: f64,
    },
    Stitch {
        domain: Vec<f64>,
        fns: Vec<Func>,
        bounds: Vec<f64>,
        encode: Vec<f64>,
    },
    Calc {
        domain: Vec<f64>,
        range: Vec<f64>,
        prog: Vec<PsTok>,
    },
    Many(Vec<Func>),
}

#[derive(Debug, Clone)]
pub enum PsTok {
    Num(f64),
    Op(String),
    Block(Vec<PsTok>, Option<Vec<PsTok>>),
}

fn clip(v: f64, lo: f64, hi: f64) -> f64 {
    v.max(lo).min(hi)
}
fn interp(x: f64, x0: f64, x1: f64, y0: f64, y1: f64) -> f64 {
    if (x1 - x0).abs() < 1e-12 {
        y0
    } else {
        y0 + (x - x0) * (y1 - y0) / (x1 - x0)
    }
}

impl Func {
    pub fn parse(doc: &Document, o: &Object) -> Option<Func> {
        let o = deref(doc, o);
        if let Object::Array(a) = o {
            return Some(Func::Many(
                a.iter().filter_map(|x| Func::parse(doc, x)).collect(),
            ));
        }
        let d = dict(doc, o)?;
        let domain = get_nums(doc, d, b"Domain");
        match get(doc, d, b"FunctionType").and_then(|x| x.as_i64().ok())? {
            0 => {
                let s = stream(doc, o)?;
                let size: Vec<usize> = get_nums(doc, d, b"Size")
                    .iter()
                    .map(|v| *v as usize)
                    .collect();
                let range = get_nums(doc, d, b"Range");
                let mut encode = get_nums(doc, d, b"Encode");
                if encode.is_empty() {
                    encode = size
                        .iter()
                        .flat_map(|s| [0.0, (*s as f64 - 1.0).max(0.0)])
                        .collect();
                }
                let mut decode = get_nums(doc, d, b"Decode");
                if decode.is_empty() {
                    decode = range.clone();
                }
                Some(Func::Sampled {
                    domain,
                    range,
                    size,
                    bps: get_f(doc, d, b"BitsPerSample").unwrap_or(8.0) as u32,
                    encode,
                    decode,
                    samples: content_bytes(s),
                })
            }
            2 => {
                let c0 = d
                    .get(b"C0")
                    .map(|x| nums(doc, x))
                    .unwrap_or_else(|_| vec![0.0]);
                let c1 = d
                    .get(b"C1")
                    .map(|x| nums(doc, x))
                    .unwrap_or_else(|_| vec![1.0]);
                Some(Func::Exp {
                    domain,
                    c0,
                    c1,
                    n: get_f(doc, d, b"N").unwrap_or(1.0),
                })
            }
            3 => {
                let fns = match get(doc, d, b"Functions") {
                    Some(Object::Array(a)) => {
                        a.iter().filter_map(|x| Func::parse(doc, x)).collect()
                    }
                    _ => vec![],
                };
                Some(Func::Stitch {
                    domain,
                    fns,
                    bounds: get_nums(doc, d, b"Bounds"),
                    encode: get_nums(doc, d, b"Encode"),
                })
            }
            4 => {
                let s = stream(doc, o)?;
                let src = content_bytes(s);
                let toks = ps_tokens(&src);
                let mut i = 0;
                let prog = ps_block(&toks, &mut i);
                Some(Func::Calc {
                    domain,
                    range: get_nums(doc, d, b"Range"),
                    prog,
                })
            }
            _ => None,
        }
    }

    pub fn eval(&self, x: &[f64]) -> Vec<f64> {
        match self {
            Func::Many(v) => v.iter().flat_map(|f| f.eval(x)).collect(),
            Func::Exp { domain, c0, c1, n } => {
                let t = clip(
                    x.first().copied().unwrap_or(0.0),
                    *domain.first().unwrap_or(&0.0),
                    *domain.get(1).unwrap_or(&1.0),
                );
                let p = t.powf(*n);
                c0.iter().zip(c1).map(|(a, b)| a + p * (b - a)).collect()
            }
            Func::Stitch {
                domain,
                fns,
                bounds,
                encode,
            } => {
                let (d0, d1) = (
                    *domain.first().unwrap_or(&0.0),
                    *domain.get(1).unwrap_or(&1.0),
                );
                let t = clip(x.first().copied().unwrap_or(0.0), d0, d1);
                let mut k = 0;
                while k < bounds.len() && t >= bounds[k] {
                    k += 1;
                }
                let lo = if k == 0 { d0 } else { bounds[k - 1] };
                let hi = if k < bounds.len() { bounds[k] } else { d1 };
                let (e0, e1) = (
                    *encode.get(2 * k).unwrap_or(&0.0),
                    *encode.get(2 * k + 1).unwrap_or(&1.0),
                );
                fns.get(k)
                    .map(|f| f.eval(&[interp(t, lo, hi, e0, e1)]))
                    .unwrap_or_default()
            }
            Func::Sampled {
                domain,
                range,
                size,
                bps,
                encode,
                decode,
                samples,
            } => {
                let m = size.len().max(1);
                let n = range.len() / 2;
                // nearest-neighbour on each input (good enough for tints and gradients)
                let mut idx = 0usize;
                let mut stride = 1usize;
                for i in 0..m {
                    let xi = clip(
                        x.get(i).copied().unwrap_or(0.0),
                        *domain.get(2 * i).unwrap_or(&0.0),
                        *domain.get(2 * i + 1).unwrap_or(&1.0),
                    );
                    let e = interp(
                        xi,
                        *domain.get(2 * i).unwrap_or(&0.0),
                        *domain.get(2 * i + 1).unwrap_or(&1.0),
                        *encode.get(2 * i).unwrap_or(&0.0),
                        *encode.get(2 * i + 1).unwrap_or(&0.0),
                    );
                    let s = size.get(i).copied().unwrap_or(1).max(1);
                    let e = clip(e.round(), 0.0, (s - 1) as f64) as usize;
                    idx += e * stride;
                    stride *= s;
                }
                let maxv = ((1u64 << *bps) - 1) as f64;
                (0..n)
                    .map(|j| {
                        let bit = (idx * n + j) * *bps as usize;
                        let mut v: u64 = 0;
                        for b in 0..*bps as usize {
                            let p = bit + b;
                            let byte = samples.get(p / 8).copied().unwrap_or(0);
                            v = (v << 1) | ((byte >> (7 - p % 8)) & 1) as u64;
                        }
                        let dv = interp(
                            v as f64,
                            0.0,
                            maxv,
                            *decode.get(2 * j).unwrap_or(&0.0),
                            *decode.get(2 * j + 1).unwrap_or(&1.0),
                        );
                        clip(
                            dv,
                            *range.get(2 * j).unwrap_or(&0.0),
                            *range.get(2 * j + 1).unwrap_or(&1.0),
                        )
                    })
                    .collect()
            }
            Func::Calc {
                domain,
                range,
                prog,
            } => {
                let mut st: Vec<f64> = x
                    .iter()
                    .enumerate()
                    .map(|(i, v)| {
                        clip(
                            *v,
                            *domain.get(2 * i).unwrap_or(&f64::MIN),
                            *domain.get(2 * i + 1).unwrap_or(&f64::MAX),
                        )
                    })
                    .collect();
                ps_run(prog, &mut st, 0);
                let n = range.len() / 2;
                let st = if st.len() >= n {
                    st[st.len() - n..].to_vec()
                } else {
                    st
                };
                st.iter()
                    .enumerate()
                    .map(|(i, v)| {
                        clip(
                            *v,
                            *range.get(2 * i).unwrap_or(&0.0),
                            *range.get(2 * i + 1).unwrap_or(&1.0),
                        )
                    })
                    .collect()
            }
        }
    }
}

fn ps_tokens(s: &[u8]) -> Vec<String> {
    let mut out = Vec::new();
    let mut cur = String::new();
    for &c in s {
        match c {
            b'{' | b'}' => {
                if !cur.is_empty() {
                    out.push(std::mem::take(&mut cur));
                }
                out.push((c as char).to_string());
            }
            c if c.is_ascii_whitespace() => {
                if !cur.is_empty() {
                    out.push(std::mem::take(&mut cur));
                }
            }
            c => cur.push(c as char),
        }
    }
    if !cur.is_empty() {
        out.push(cur);
    }
    out
}

fn ps_block(t: &[String], i: &mut usize) -> Vec<PsTok> {
    let mut out = Vec::new();
    if t.get(*i).map(|s| s.as_str()) == Some("{") {
        *i += 1;
    }
    while *i < t.len() {
        let s = &t[*i];
        *i += 1;
        match s.as_str() {
            "}" => break,
            "{" => {
                *i -= 1;
                let a = ps_block(t, i);
                // look ahead for a second block (ifelse)
                if t.get(*i).map(|s| s.as_str()) == Some("{") {
                    let b = ps_block(t, i);
                    out.push(PsTok::Block(a, Some(b)));
                } else {
                    out.push(PsTok::Block(a, None));
                }
            }
            _ => match s.parse::<f64>() {
                Ok(v) => out.push(PsTok::Num(v)),
                Err(_) => out.push(PsTok::Op(s.clone())),
            },
        }
    }
    out
}

fn ps_run(prog: &[PsTok], st: &mut Vec<f64>, depth: usize) {
    if depth > 32 {
        return;
    }
    let mut pending: Option<(&Vec<PsTok>, Option<&Vec<PsTok>>)> = None;
    for t in prog {
        match t {
            PsTok::Num(v) => st.push(*v),
            PsTok::Block(a, b) => pending = Some((a, b.as_ref())),
            PsTok::Op(op) => {
                let pop = |st: &mut Vec<f64>| st.pop().unwrap_or(0.0);
                match op.as_str() {
                    "if" => {
                        let c = pop(st);
                        if let Some((a, _)) = pending.take() {
                            if c != 0.0 {
                                ps_run(a, st, depth + 1);
                            }
                        }
                    }
                    "ifelse" => {
                        let c = pop(st);
                        if let Some((a, b)) = pending.take() {
                            if c != 0.0 {
                                ps_run(a, st, depth + 1);
                            } else if let Some(b) = b {
                                ps_run(b, st, depth + 1);
                            }
                        }
                    }
                    "add" | "sub" | "mul" | "div" | "idiv" | "mod" | "exp" | "atan" | "eq"
                    | "ne" | "gt" | "ge" | "lt" | "le" | "and" | "or" | "xor" | "bitshift" => {
                        let b = pop(st);
                        let a = pop(st);
                        let r = match op.as_str() {
                            "add" => a + b,
                            "sub" => a - b,
                            "mul" => a * b,
                            "div" => {
                                if b == 0.0 {
                                    0.0
                                } else {
                                    a / b
                                }
                            }
                            "idiv" => {
                                if b == 0.0 {
                                    0.0
                                } else {
                                    (a as i64 / b as i64) as f64
                                }
                            }
                            "mod" => {
                                if b == 0.0 {
                                    0.0
                                } else {
                                    (a as i64 % b as i64) as f64
                                }
                            }
                            "exp" => a.powf(b),
                            "atan" => {
                                let d = a.atan2(b).to_degrees();
                                if d < 0.0 { d + 360.0 } else { d }
                            }
                            "eq" => (a == b) as i32 as f64,
                            "ne" => (a != b) as i32 as f64,
                            "gt" => (a > b) as i32 as f64,
                            "ge" => (a >= b) as i32 as f64,
                            "lt" => (a < b) as i32 as f64,
                            "le" => (a <= b) as i32 as f64,
                            "and" => ((a as i64) & (b as i64)) as f64,
                            "or" => ((a as i64) | (b as i64)) as f64,
                            "xor" => ((a as i64) ^ (b as i64)) as f64,
                            _ => {
                                let (a, b) = (a as i64, b as i64);
                                (if b >= 0 { a << b } else { a >> -b }) as f64
                            }
                        };
                        st.push(r);
                    }
                    "abs" | "neg" | "ceiling" | "floor" | "round" | "truncate" | "sqrt" | "sin"
                    | "cos" | "ln" | "log" | "cvi" | "cvr" | "not" => {
                        let a = pop(st);
                        st.push(match op.as_str() {
                            "abs" => a.abs(),
                            "neg" => -a,
                            "ceiling" => a.ceil(),
                            "floor" => a.floor(),
                            "round" => a.round(),
                            "truncate" | "cvi" => a.trunc(),
                            "sqrt" => a.max(0.0).sqrt(),
                            "sin" => a.to_radians().sin(),
                            "cos" => a.to_radians().cos(),
                            "ln" => a.ln(),
                            "log" => a.log10(),
                            "not" => {
                                if a == 0.0 {
                                    1.0
                                } else {
                                    0.0
                                }
                            }
                            _ => a,
                        });
                    }
                    "true" => st.push(1.0),
                    "false" => st.push(0.0),
                    "pop" => {
                        st.pop();
                    }
                    "dup" => {
                        let a = st.last().copied().unwrap_or(0.0);
                        st.push(a);
                    }
                    "exch" => {
                        let n = st.len();
                        if n >= 2 {
                            st.swap(n - 1, n - 2);
                        }
                    }
                    "copy" => {
                        let n = pop(st).max(0.0) as usize;
                        let l = st.len();
                        if n <= l {
                            let v: Vec<f64> = st[l - n..].to_vec();
                            st.extend(v);
                        }
                    }
                    "index" => {
                        let n = pop(st).max(0.0) as usize;
                        let l = st.len();
                        let v = if n < l { st[l - 1 - n] } else { 0.0 };
                        st.push(v);
                    }
                    "roll" => {
                        let j = pop(st) as i64;
                        let n = pop(st).max(0.0) as usize;
                        let l = st.len();
                        if n > 0 && n <= l {
                            let s = &mut st[l - n..];
                            let j = j.rem_euclid(n as i64) as usize;
                            s.rotate_right(j);
                        }
                    }
                    _ => {}
                }
            }
        }
    }
}

/* ───────── colour spaces ───────── */

#[derive(Debug, Clone)]
pub enum Space {
    Gray,
    Rgb,
    Cmyk,
    Lab,
    Icc {
        n: usize,
        alt: Box<Space>,
    },
    Indexed {
        base: Box<Space>,
        hival: usize,
        lookup: Vec<u8>,
    },
    Separation {
        name: String,
        alt: Box<Space>,
        tint: Option<Func>,
    },
    DeviceN {
        names: Vec<String>,
        alt: Box<Space>,
        tint: Option<Func>,
    },
    Pattern(Option<Box<Space>>),
}

impl Space {
    pub fn parse(doc: &Document, o: &Object, res: &Dictionary) -> Space {
        Self::parse_d(doc, o, res, 0)
    }
    fn parse_d(doc: &Document, o: &Object, res: &Dictionary, depth: u8) -> Space {
        if depth > 8 {
            return Space::Rgb;
        }
        let o = deref(doc, o);
        match o {
            Object::Name(n) => match n.as_slice() {
                b"DeviceGray" | b"G" | b"CalGray" => Space::Gray,
                b"DeviceRGB" | b"RGB" | b"CalRGB" => Space::Rgb,
                b"DeviceCMYK" | b"CMYK" => Space::Cmyk,
                b"Pattern" => Space::Pattern(None),
                b"Lab" => Space::Lab,
                other => match sub(doc, res, b"ColorSpace").and_then(|cs| cs.get(other).ok()) {
                    Some(x) => Self::parse_d(doc, x, res, depth + 1),
                    None => Space::Rgb,
                },
            },
            Object::Array(a) => {
                let kind = a
                    .first()
                    .map(|x| deref(doc, x))
                    .and_then(name)
                    .unwrap_or_default();
                match kind.as_str() {
                    "ICCBased" => {
                        let d = a.get(1).and_then(|x| dict(doc, x));
                        let n = d.and_then(|d| get_f(doc, d, b"N")).unwrap_or(3.0) as usize;
                        let alt = d
                            .and_then(|d| d.get(b"Alternate").ok())
                            .map(|x| Self::parse_d(doc, x, res, depth + 1))
                            .unwrap_or(match n {
                                1 => Space::Gray,
                                4 => Space::Cmyk,
                                _ => Space::Rgb,
                            });
                        Space::Icc {
                            n,
                            alt: Box::new(alt),
                        }
                    }
                    "CalGray" => Space::Gray,
                    "CalRGB" => Space::Rgb,
                    "Lab" => Space::Lab,
                    "Indexed" | "I" => {
                        let base = a
                            .get(1)
                            .map(|x| Self::parse_d(doc, x, res, depth + 1))
                            .unwrap_or(Space::Rgb);
                        let hival = a
                            .get(2)
                            .map(|x| f(deref(doc, x)).unwrap_or(0.0))
                            .unwrap_or(0.0) as usize;
                        let lookup = match a.get(3).map(|x| deref(doc, x)) {
                            Some(Object::String(b, _)) => b.clone(),
                            Some(Object::Stream(s)) => content_bytes(s),
                            _ => vec![],
                        };
                        Space::Indexed {
                            base: Box::new(base),
                            hival,
                            lookup,
                        }
                    }
                    "Separation" => Space::Separation {
                        name: a.get(1).map(|x| text(deref(doc, x))).unwrap_or_default(),
                        alt: Box::new(
                            a.get(2)
                                .map(|x| Self::parse_d(doc, x, res, depth + 1))
                                .unwrap_or(Space::Cmyk),
                        ),
                        tint: a.get(3).and_then(|x| Func::parse(doc, x)),
                    },
                    "DeviceN" => Space::DeviceN {
                        names: match a.get(1).map(|x| deref(doc, x)) {
                            Some(Object::Array(v)) => {
                                v.iter().map(|x| text(deref(doc, x))).collect()
                            }
                            _ => vec![],
                        },
                        alt: Box::new(
                            a.get(2)
                                .map(|x| Self::parse_d(doc, x, res, depth + 1))
                                .unwrap_or(Space::Cmyk),
                        ),
                        tint: a.get(3).and_then(|x| Func::parse(doc, x)),
                    },
                    "Pattern" => Space::Pattern(
                        a.get(1)
                            .map(|x| Box::new(Self::parse_d(doc, x, res, depth + 1))),
                    ),
                    _ => Space::Rgb,
                }
            }
            _ => Space::Rgb,
        }
    }

    pub fn n(&self) -> usize {
        match self {
            Space::Gray | Space::Indexed { .. } | Space::Separation { .. } => 1,
            Space::Rgb | Space::Lab => 3,
            Space::Cmyk => 4,
            Space::Icc { n, .. } => *n,
            Space::DeviceN { names, .. } => names.len().max(1),
            Space::Pattern(_) => 1,
        }
    }

    pub fn initial(&self) -> Vec<f64> {
        match self {
            Space::Cmyk => vec![0.0, 0.0, 0.0, 1.0],
            Space::Separation { .. } | Space::DeviceN { .. } => vec![1.0; self.n()],
            Space::Icc { n: 4, .. } => vec![0.0, 0.0, 0.0, 1.0],
            _ => vec![0.0; self.n()],
        }
    }

    /// Family for reports: Gray, RGB, CMYK, Lab, ICC Gray/RGB/CMYK, Indexed, Separation, DeviceN, Pattern.
    pub fn family(&self) -> String {
        match self {
            Space::Gray => "Gray".into(),
            Space::Rgb => "RGB".into(),
            Space::Cmyk => "CMYK".into(),
            Space::Lab => "Lab".into(),
            Space::Icc { n, .. } => format!(
                "ICC {}",
                match n {
                    1 => "Gray",
                    4 => "CMYK",
                    _ => "RGB",
                }
            ),
            Space::Indexed { base, .. } => format!("Indexed ({})", base.family()),
            Space::Separation { name, .. } => format!("Separation {name}"),
            Space::DeviceN { names, .. } => format!("DeviceN {}", names.join(", ")),
            Space::Pattern(_) => "Pattern".into(),
        }
    }

    /// The process model the colour ends up in: "gray" | "rgb" | "cmyk" | "spot" | "lab".
    pub fn model(&self) -> &'static str {
        match self {
            Space::Gray => "gray",
            Space::Rgb => "rgb",
            Space::Cmyk => "cmyk",
            Space::Lab => "lab",
            Space::Icc { n, .. } => match n {
                1 => "gray",
                4 => "cmyk",
                _ => "rgb",
            },
            Space::Indexed { base, .. } => base.model(),
            Space::Separation { name, .. } => match name.as_str() {
                "All" | "None" | "Black" | "Cyan" | "Magenta" | "Yellow" => "cmyk",
                _ => "spot",
            },
            Space::DeviceN { names, .. } => {
                if names
                    .iter()
                    .all(|n| matches!(n.as_str(), "Cyan" | "Magenta" | "Yellow" | "Black" | "None"))
                {
                    "cmyk"
                } else {
                    "spot"
                }
            }
            Space::Pattern(_) => "pattern",
        }
    }

    /// Plain conversion to sRGB 0..1 (no ICC maths — used for previews and SVG only).
    pub fn to_rgb(&self, c: &[f64]) -> [f64; 3] {
        let g = |i: usize| c.get(i).copied().unwrap_or(0.0).clamp(0.0, 1.0);
        match self {
            Space::Gray => [g(0); 3],
            Space::Rgb => [g(0), g(1), g(2)],
            Space::Cmyk => cmyk_rgb(g(0), g(1), g(2), g(3)),
            Space::Lab => {
                let (l, a, b) = (
                    c.first().copied().unwrap_or(0.0),
                    c.get(1).copied().unwrap_or(0.0),
                    c.get(2).copied().unwrap_or(0.0),
                );
                lab_rgb(l, a, b)
            }
            Space::Icc { alt, .. } => alt.to_rgb(c),
            Space::Indexed {
                base,
                hival,
                lookup,
            } => {
                let i = (c.first().copied().unwrap_or(0.0).round().max(0.0) as usize).min(*hival);
                let n = base.n();
                let v: Vec<f64> = (0..n)
                    .map(|k| lookup.get(i * n + k).copied().unwrap_or(0) as f64 / 255.0)
                    .collect();
                base.to_rgb(&v)
            }
            Space::Separation { alt, tint, .. } | Space::DeviceN { alt, tint, .. } => match tint {
                Some(t) => alt.to_rgb(&t.eval(c)),
                None => [1.0 - g(0); 3],
            },
            Space::Pattern(_) => [0.5; 3],
        }
    }
}

pub fn cmyk_rgb(c: f64, m: f64, y: f64, k: f64) -> [f64; 3] {
    [
        (1.0 - c) * (1.0 - k),
        (1.0 - m) * (1.0 - k),
        (1.0 - y) * (1.0 - k),
    ]
}

fn lab_rgb(l: f64, a: f64, b: f64) -> [f64; 3] {
    let fy = (l + 16.0) / 116.0;
    let fx = fy + a / 500.0;
    let fz = fy - b / 200.0;
    let inv = |t: f64| {
        if t > 6.0 / 29.0 {
            t * t * t
        } else {
            3.0 * (6.0f64 / 29.0).powi(2) * (t - 4.0 / 29.0)
        }
    };
    let (x, y, z) = (0.9505 * inv(fx), inv(fy), 1.089 * inv(fz));
    let r = 3.2406 * x - 1.5372 * y - 0.4986 * z;
    let g = -0.9689 * x + 1.8758 * y + 0.0415 * z;
    let bb = 0.0557 * x - 0.2040 * y + 1.0570 * z;
    let gam = |v: f64| {
        let v = v.clamp(0.0, 1.0);
        if v <= 0.0031308 {
            12.92 * v
        } else {
            1.055 * v.powf(1.0 / 2.4) - 0.055
        }
    };
    [gam(r), gam(g), gam(bb)]
}

pub fn hex(rgb: [f64; 3]) -> String {
    format!(
        "#{:02x}{:02x}{:02x}",
        (rgb[0] * 255.0).round() as u8,
        (rgb[1] * 255.0).round() as u8,
        (rgb[2] * 255.0).round() as u8
    )
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn matrices() {
        let m = mul(
            &[2.0, 0.0, 0.0, 2.0, 0.0, 0.0],
            &[1.0, 0.0, 0.0, 1.0, 10.0, 20.0],
        );
        assert_eq!(apply(&m, 1.0, 1.0), (12.0, 22.0));
        let i = invert(&m).unwrap();
        let p = apply(&i, 12.0, 22.0);
        assert!((p.0 - 1.0).abs() < 1e-9 && (p.1 - 1.0).abs() < 1e-9);
    }

    #[test]
    fn calculator_function() {
        let toks = ps_tokens(b"{ dup 0.5 gt { 1 sub } { 2 mul } ifelse }");
        let mut i = 0;
        let prog = ps_block(&toks, &mut i);
        let f = Func::Calc {
            domain: vec![0.0, 1.0],
            range: vec![-1.0, 1.0],
            prog,
        };
        assert!((f.eval(&[0.75])[0] + 0.25).abs() < 1e-9);
        assert!((f.eval(&[0.25])[0] - 0.5).abs() < 1e-9);
    }

    #[test]
    fn exponential_and_cmyk() {
        let f = Func::Exp {
            domain: vec![0.0, 1.0],
            c0: vec![0.0, 0.0, 0.0, 0.0],
            c1: vec![0.0, 1.0, 0.81, 0.04],
            n: 1.0,
        };
        let v = f.eval(&[0.5]);
        assert!((v[1] - 0.5).abs() < 1e-9);
        let s = Space::Separation {
            name: "PANTONE 186 C".into(),
            alt: Box::new(Space::Cmyk),
            tint: Some(f),
        };
        assert_eq!(s.model(), "spot");
        let rgb = s.to_rgb(&[1.0]);
        assert!(rgb[0] > 0.9 && rgb[1] < 0.05);
    }
}
