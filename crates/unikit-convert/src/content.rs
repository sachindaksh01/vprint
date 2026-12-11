//! A content-stream lexer that keeps the byte span of every operator.
//!
//! lopdf's own content parser drops inline images it cannot read and cannot write them back,
//! so rewriting a page through it could lose pictures. This lexer reads every operator with
//! its operands *and* where it sits in the stream, so the flattener can splice single
//! operators out and leave every other byte exactly as it was.

use lopdf::{Dictionary, Object, StringFormat};

#[derive(Debug, Clone)]
pub struct Op {
    pub name: String,
    pub args: Vec<Object>,
    /// Byte range of the operands and the operator, `start..end`.
    pub start: usize,
    pub end: usize,
}

impl Op {
    pub fn num(&self, i: usize) -> f64 {
        self.args.get(i).map(num).unwrap_or(0.0)
    }
    pub fn nums(&self) -> Vec<f64> {
        self.args.iter().map(num).collect()
    }
    pub fn name_arg(&self, i: usize) -> Option<&[u8]> {
        match self.args.get(i) {
            Some(Object::Name(n)) => Some(n),
            _ => None,
        }
    }
}

pub fn num(o: &Object) -> f64 {
    match o {
        Object::Integer(i) => *i as f64,
        Object::Real(r) => *r as f64,
        _ => 0.0,
    }
}

fn is_white(c: u8) -> bool {
    matches!(c, b' ' | b'\t' | b'\r' | b'\n' | b'\x0c' | b'\0')
}
fn is_delim(c: u8) -> bool {
    matches!(
        c,
        b'(' | b')' | b'<' | b'>' | b'[' | b']' | b'{' | b'}' | b'/' | b'%'
    )
}

struct Lx<'a> {
    s: &'a [u8],
    i: usize,
}

enum Tok {
    Obj(Object),
    ArrOpen,
    ArrClose,
    DictOpen,
    DictClose,
    Word(String),
}

impl<'a> Lx<'a> {
    fn skip(&mut self) {
        while self.i < self.s.len() {
            let c = self.s[self.i];
            if is_white(c) {
                self.i += 1;
            } else if c == b'%' {
                while self.i < self.s.len() && self.s[self.i] != b'\n' && self.s[self.i] != b'\r' {
                    self.i += 1;
                }
            } else {
                break;
            }
        }
    }

    fn tok(&mut self) -> Option<Tok> {
        self.skip();
        let s = self.s;
        let c = *s.get(self.i)?;
        match c {
            b'[' => {
                self.i += 1;
                Some(Tok::ArrOpen)
            }
            b']' => {
                self.i += 1;
                Some(Tok::ArrClose)
            }
            b'<' if s.get(self.i + 1) == Some(&b'<') => {
                self.i += 2;
                Some(Tok::DictOpen)
            }
            b'>' if s.get(self.i + 1) == Some(&b'>') => {
                self.i += 2;
                Some(Tok::DictClose)
            }
            b'<' => {
                self.i += 1;
                let mut hex = Vec::new();
                while self.i < s.len() && s[self.i] != b'>' {
                    if s[self.i].is_ascii_hexdigit() {
                        hex.push(s[self.i]);
                    }
                    self.i += 1;
                }
                self.i += 1;
                if hex.len() % 2 == 1 {
                    hex.push(b'0');
                }
                let bytes = hex
                    .chunks(2)
                    .map(|p| {
                        u8::from_str_radix(std::str::from_utf8(p).unwrap_or("00"), 16).unwrap_or(0)
                    })
                    .collect();
                Some(Tok::Obj(Object::String(bytes, StringFormat::Hexadecimal)))
            }
            b'(' => {
                self.i += 1;
                let mut depth = 1;
                let mut out = Vec::new();
                while self.i < s.len() {
                    let c = s[self.i];
                    self.i += 1;
                    match c {
                        b'\\' => {
                            let Some(&e) = s.get(self.i) else { break };
                            self.i += 1;
                            match e {
                                b'n' => out.push(b'\n'),
                                b'r' => out.push(b'\r'),
                                b't' => out.push(b'\t'),
                                b'b' => out.push(8),
                                b'f' => out.push(12),
                                b'\r' => {
                                    if s.get(self.i) == Some(&b'\n') {
                                        self.i += 1;
                                    }
                                }
                                b'\n' => {}
                                b'0'..=b'7' => {
                                    let mut v = (e - b'0') as u32;
                                    for _ in 0..2 {
                                        match s.get(self.i) {
                                            Some(&d @ b'0'..=b'7') => {
                                                v = v * 8 + (d - b'0') as u32;
                                                self.i += 1;
                                            }
                                            _ => break,
                                        }
                                    }
                                    out.push((v & 0xff) as u8);
                                }
                                other => out.push(other),
                            }
                        }
                        b'(' => {
                            depth += 1;
                            out.push(c);
                        }
                        b')' => {
                            depth -= 1;
                            if depth == 0 {
                                break;
                            }
                            out.push(c);
                        }
                        _ => out.push(c),
                    }
                }
                Some(Tok::Obj(Object::String(out, StringFormat::Literal)))
            }
            b'/' => {
                self.i += 1;
                let st = self.i;
                while self.i < s.len() && !is_white(s[self.i]) && !is_delim(s[self.i]) {
                    self.i += 1;
                }
                let raw = &s[st..self.i];
                let mut name = Vec::with_capacity(raw.len());
                let mut k = 0;
                while k < raw.len() {
                    if raw[k] == b'#' && k + 2 < raw.len() {
                        if let Ok(v) = u8::from_str_radix(
                            std::str::from_utf8(&raw[k + 1..k + 3]).unwrap_or("zz"),
                            16,
                        ) {
                            name.push(v);
                            k += 3;
                            continue;
                        }
                    }
                    name.push(raw[k]);
                    k += 1;
                }
                Some(Tok::Obj(Object::Name(name)))
            }
            b'{' | b'}' | b')' | b'>' => {
                self.i += 1;
                Some(Tok::Word(String::from(c as char)))
            }
            _ => {
                let st = self.i;
                while self.i < s.len() && !is_white(s[self.i]) && !is_delim(s[self.i]) {
                    self.i += 1;
                }
                if st == self.i {
                    self.i += 1;
                    return Some(Tok::Word(String::from(c as char)));
                }
                let w = &s[st..self.i];
                let text = String::from_utf8_lossy(w).to_string();
                if let Ok(v) = text.parse::<i64>() {
                    return Some(Tok::Obj(Object::Integer(v)));
                }
                if (w[0].is_ascii_digit() || matches!(w[0], b'-' | b'+' | b'.'))
                    && w.iter()
                        .all(|c| c.is_ascii_digit() || matches!(c, b'-' | b'+' | b'.'))
                {
                    let t = text.replacen("--", "-", 1);
                    return Some(Tok::Obj(Object::Real(t.parse::<f32>().unwrap_or(0.0))));
                }
                match text.as_str() {
                    "true" => Some(Tok::Obj(Object::Boolean(true))),
                    "false" => Some(Tok::Obj(Object::Boolean(false))),
                    "null" => Some(Tok::Obj(Object::Null)),
                    _ => Some(Tok::Word(text)),
                }
            }
        }
    }

    /// Reads one complete object after its first token.
    fn finish(&mut self, t: Tok, depth: usize) -> Option<Object> {
        if depth > 64 {
            return None;
        }
        match t {
            Tok::Obj(o) => Some(o),
            Tok::ArrOpen => {
                let mut v = Vec::new();
                loop {
                    match self.tok()? {
                        Tok::ArrClose => return Some(Object::Array(v)),
                        Tok::Word(_) => {}
                        t => v.push(self.finish(t, depth + 1)?),
                    }
                }
            }
            Tok::DictOpen => {
                let mut d = Dictionary::new();
                loop {
                    match self.tok()? {
                        Tok::DictClose => return Some(Object::Dictionary(d)),
                        Tok::Obj(Object::Name(k)) => {
                            let t = self.tok()?;
                            let v = self.finish(t, depth + 1)?;
                            d.set(k, v);
                        }
                        _ => {}
                    }
                }
            }
            _ => None,
        }
    }
}

const ABBR: &[(&[u8], &[u8])] = &[
    (b"W", b"Width"),
    (b"H", b"Height"),
    (b"BPC", b"BitsPerComponent"),
    (b"CS", b"ColorSpace"),
    (b"D", b"Decode"),
    (b"DP", b"DecodeParms"),
    (b"F", b"Filter"),
    (b"IM", b"ImageMask"),
    (b"I", b"Interpolate"),
    (b"L", b"Length"),
];
const ABBR_VALUES: &[(&[u8], &[u8])] = &[
    (b"G", b"DeviceGray"),
    (b"RGB", b"DeviceRGB"),
    (b"CMYK", b"DeviceCMYK"),
    (b"I", b"Indexed"),
    (b"AHx", b"ASCIIHexDecode"),
    (b"A85", b"ASCII85Decode"),
    (b"LZW", b"LZWDecode"),
    (b"Fl", b"FlateDecode"),
    (b"RL", b"RunLengthDecode"),
    (b"CCF", b"CCITTFaxDecode"),
    (b"DCT", b"DCTDecode"),
];

fn expand_value(o: Object) -> Object {
    match o {
        Object::Name(n) => Object::Name(
            ABBR_VALUES
                .iter()
                .find(|(a, _)| *a == n.as_slice())
                .map(|(_, f)| f.to_vec())
                .unwrap_or(n),
        ),
        Object::Array(v) => Object::Array(v.into_iter().map(expand_value).collect()),
        o => o,
    }
}

/// Inline image dictionary with the long key and value names.
pub fn expand_inline(d: &Dictionary) -> Dictionary {
    let mut out = Dictionary::new();
    for (k, v) in d.iter() {
        let key = ABBR
            .iter()
            .find(|(a, _)| *a == k.as_slice())
            .map(|(_, f)| f.to_vec())
            .unwrap_or(k.clone());
        out.set(key, expand_value(v.clone()));
    }
    out
}

/// Parses a content stream. Never fails: unreadable bytes are skipped, and an operator is
/// only produced once its operands have been read in full.
pub fn parse(s: &[u8]) -> Vec<Op> {
    let mut lx = Lx { s, i: 0 };
    let mut ops = Vec::new();
    let mut args: Vec<Object> = Vec::new();
    let mut start: Option<usize> = None;
    loop {
        lx.skip();
        let here = lx.i;
        let Some(t) = lx.tok() else { break };
        if start.is_none() {
            start = Some(here);
        }
        match t {
            Tok::Word(w) => {
                if w == "BI" {
                    // inline image: dictionary entries up to ID, then binary data up to EI
                    let mut d = Dictionary::new();
                    loop {
                        match lx.tok() {
                            Some(Tok::Word(x)) if x == "ID" => break,
                            Some(Tok::Obj(Object::Name(k))) => {
                                let Some(t) = lx.tok() else { break };
                                if let Some(v) = lx.finish(t, 1) {
                                    d.set(k, v);
                                }
                            }
                            None => break,
                            _ => {}
                        }
                    }
                    // one white-space byte after ID
                    if lx.i < s.len() && is_white(s[lx.i]) {
                        lx.i += 1;
                    }
                    let data_start = lx.i;
                    let mut end = None;
                    let mut k = data_start;
                    while k + 1 < s.len() {
                        if s[k] == b'E'
                            && s[k + 1] == b'I'
                            && (k == data_start || is_white(s[k - 1]))
                            && (k + 2 >= s.len() || is_white(s[k + 2]) || is_delim(s[k + 2]))
                        {
                            end = Some(k);
                            break;
                        }
                        k += 1;
                    }
                    let e = end.unwrap_or(s.len());
                    let mut data_end = e;
                    if data_end > data_start && is_white(s[data_end - 1]) {
                        data_end -= 1;
                    }
                    let data = s[data_start..data_end].to_vec();
                    lx.i = (e + 2).min(s.len());
                    ops.push(Op {
                        name: "BI".into(),
                        args: vec![
                            Object::Dictionary(d),
                            Object::String(data, StringFormat::Literal),
                        ],
                        start: start.take().unwrap_or(here),
                        end: lx.i,
                    });
                    args.clear();
                    continue;
                }
                if w.len() == 1 && matches!(w.as_bytes()[0], b'{' | b'}' | b')' | b'>') {
                    continue;
                }
                ops.push(Op {
                    name: w,
                    args: std::mem::take(&mut args),
                    start: start.take().unwrap_or(here),
                    end: lx.i,
                });
            }
            Tok::ArrClose | Tok::DictClose => {}
            t => {
                if let Some(o) = lx.finish(t, 0) {
                    args.push(o);
                }
            }
        }
    }
    ops
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_operators_with_spans() {
        let s = b"q 1 0 0 1 10 20 cm /F1 12 Tf [(A) -20 (B\\)c)] TJ <00410042> Tj Q";
        let ops = parse(s);
        let names: Vec<&str> = ops.iter().map(|o| o.name.as_str()).collect();
        assert_eq!(names, ["q", "cm", "Tf", "TJ", "Tj", "Q"]);
        assert_eq!(&s[ops[1].start..ops[1].end], b"1 0 0 1 10 20 cm");
        let Object::Array(a) = &ops[3].args[0] else {
            panic!()
        };
        assert_eq!(a.len(), 3);
        assert_eq!(a[2], Object::String(b"B)c".to_vec(), StringFormat::Literal));
        assert_eq!(
            ops[4].args[0],
            Object::String(vec![0, 0x41, 0, 0x42], StringFormat::Hexadecimal)
        );
    }

    #[test]
    fn inline_image_survives() {
        let s = b"q 10 0 0 10 0 0 cm BI /W 2 /H 1 /CS /RGB /BPC 8 ID \xff\x00EI\x01\x02\x03 EI Q";
        let ops = parse(s);
        let names: Vec<&str> = ops.iter().map(|o| o.name.as_str()).collect();
        assert_eq!(names, ["q", "cm", "BI", "Q"]);
        let Object::String(data, _) = &ops[2].args[1] else {
            panic!()
        };
        assert_eq!(data.len(), 7);
        let Object::Dictionary(d) = &ops[2].args[0] else {
            panic!()
        };
        let e = expand_inline(d);
        assert_eq!(
            e.get(b"ColorSpace").ok(),
            Some(&Object::Name(b"DeviceRGB".to_vec()))
        );
    }

    #[test]
    fn names_with_hex_escapes_and_comments() {
        let ops = parse(b"% comment\n/PANTONE#20186#20C cs 1 scn");
        assert_eq!(ops[0].args[0], Object::Name(b"PANTONE 186 C".to_vec()));
        assert_eq!(ops[1].name, "scn");
    }
}
