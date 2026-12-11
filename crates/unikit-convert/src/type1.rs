//! Type 1 fonts (`FontFile`): eexec decryption, the private dictionary's Subrs and
//! CharStrings, and a charstring interpreter that turns a glyph into a path.

use std::collections::HashMap;

/// One path segment in glyph space (before the FontMatrix).
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Seg {
    M(f64, f64),
    L(f64, f64),
    C(f64, f64, f64, f64, f64, f64),
    Z,
}

#[derive(Debug, Default)]
pub struct Type1 {
    pub matrix: [f64; 6],
    /// Built-in encoding: code → glyph name.
    pub encoding: HashMap<u8, String>,
    pub standard_encoding: bool,
    subrs: Vec<Vec<u8>>,
    pub charstrings: HashMap<String, Vec<u8>>,
}

fn decrypt(data: &[u8], key: u16, skip: usize) -> Vec<u8> {
    let mut r = key;
    let mut out = Vec::with_capacity(data.len());
    for &c in data {
        out.push(c ^ (r >> 8) as u8);
        r = (c as u16).wrapping_add(r).wrapping_mul(52845).wrapping_add(22719);
    }
    out.drain(..skip.min(out.len()));
    out
}

fn is_hex(b: &[u8]) -> bool {
    b.iter().take(4).all(|c| c.is_ascii_hexdigit())
}

fn unhex(b: &[u8]) -> Vec<u8> {
    let digits: Vec<u8> = b.iter().filter(|c| c.is_ascii_hexdigit()).copied().collect();
    digits
        .chunks(2)
        .map(|p| {
            let v = |c: u8| (c as char).to_digit(16).unwrap_or(0) as u8;
            (v(p[0]) << 4) | p.get(1).map(|c| v(*c)).unwrap_or(0)
        })
        .collect()
}

fn find(h: &[u8], n: &[u8], from: usize) -> Option<usize> {
    if from >= h.len() {
        return None;
    }
    h[from..].windows(n.len()).position(|w| w == n).map(|p| p + from)
}

/// Reads tokens: skips white space, returns the token and the position after it.
fn token(b: &[u8], mut i: usize) -> Option<(&[u8], usize)> {
    while i < b.len() && (b[i] as char).is_ascii_whitespace() {
        i += 1;
    }
    if i >= b.len() {
        return None;
    }
    let s = i;
    if b[i] == b'/' {
        i += 1;
    }
    while i < b.len() && !(b[i] as char).is_ascii_whitespace() && !(b"/[]{}()<>".contains(&b[i]) && i > s) {
        i += 1;
    }
    Some((&b[s..i], i))
}

fn int(t: &[u8]) -> Option<usize> {
    std::str::from_utf8(t).ok()?.parse().ok()
}

impl Type1 {
    /// Parses a `FontFile` stream (cleartext part, then the eexec part).
    pub fn parse(data: &[u8], length1: usize) -> Option<Type1> {
        let mut t = Type1 { matrix: [0.001, 0.0, 0.0, 0.001, 0.0, 0.0], ..Default::default() };
        let l1 = if length1 > 0 && length1 < data.len() { length1 } else { find(data, b"eexec", 0)? + 5 };
        let clear = &data[..l1];
        // FontMatrix
        if let Some(p) = find(clear, b"/FontMatrix", 0) {
            let s = find(clear, b"[", p).unwrap_or(p);
            let e = find(clear, b"]", s).unwrap_or(s);
            let v: Vec<f64> = String::from_utf8_lossy(&clear[s + 1..e]).split_whitespace().filter_map(|x| x.parse().ok()).collect();
            if v.len() == 6 {
                t.matrix = [v[0], v[1], v[2], v[3], v[4], v[5]];
            }
        }
        // Encoding
        if let Some(p) = find(clear, b"/Encoding", 0) {
            let rest = &clear[p + 9..];
            if String::from_utf8_lossy(&rest[..rest.len().min(40)]).contains("StandardEncoding") {
                t.standard_encoding = true;
            } else {
                let mut i = p;
                while let Some(d) = find(clear, b"dup ", i) {
                    let (code, j) = token(clear, d + 4)?;
                    let (name, k) = token(clear, j)?;
                    if let (Some(c), true) = (int(code), name.first() == Some(&b'/')) {
                        if c < 256 {
                            t.encoding.insert(c as u8, String::from_utf8_lossy(&name[1..]).to_string());
                        }
                    }
                    i = k;
                }
            }
        }
        // private part
        let mut enc = &data[l1..];
        while enc.first().is_some_and(|c| (*c as char).is_ascii_whitespace()) {
            enc = &enc[1..];
        }
        let raw = if is_hex(enc) { unhex(enc) } else { enc.to_vec() };
        let p = decrypt(&raw, 55665, 4);
        let len_iv = find(&p, b"/lenIV", 0).and_then(|i| token(&p, i + 6)).and_then(|(t, _)| std::str::from_utf8(t).ok()?.parse::<i64>().ok()).unwrap_or(4);
        let cs = |b: &[u8]| if len_iv < 0 { b.to_vec() } else { decrypt(b, 4330, len_iv as usize) };
        // Subrs: dup <i> <n> RD <bytes> NP
        if let Some(sp) = find(&p, b"/Subrs", 0) {
            let (count, mut i) = token(&p, sp + 6)?;
            let count = int(count).unwrap_or(0);
            t.subrs = vec![Vec::new(); count.min(65536)];
            let end = find(&p, b"/CharStrings", sp).unwrap_or(p.len());
            while let Some(d) = find(&p, b"dup", i) {
                if d >= end {
                    break;
                }
                let Some((idx, j)) = token(&p, d + 3) else { break };
                let Some((n, k)) = token(&p, j) else { break };
                let Some((_rd, m)) = token(&p, k) else { break };
                let (Some(idx), Some(n)) = (int(idx), int(n)) else {
                    i = d + 3;
                    continue;
                };
                let s = m + 1;
                if s + n > p.len() {
                    break;
                }
                if idx < t.subrs.len() {
                    t.subrs[idx] = cs(&p[s..s + n]);
                }
                i = s + n;
            }
        }
        // CharStrings: /name <n> RD <bytes> ND
        let cp = find(&p, b"/CharStrings", 0)?;
        let (_, mut i) = token(&p, cp + 12)?;
        loop {
            let Some((tk, j)) = token(&p, i) else { break };
            if tk == b"end" {
                break;
            }
            if tk.first() != Some(&b'/') {
                i = j;
                continue;
            }
            let Some((n, k)) = token(&p, j) else { break };
            let Some(n) = int(n) else {
                i = j;
                continue;
            };
            let Some((_rd, m)) = token(&p, k) else { break };
            let s = m + 1;
            if s + n > p.len() {
                break;
            }
            t.charstrings.insert(String::from_utf8_lossy(&tk[1..]).to_string(), cs(&p[s..s + n]));
            i = s + n;
        }
        Some(t)
    }

    /// The outline of a glyph (glyph space), or None when the font has no such glyph.
    pub fn glyph(&self, name: &str) -> Option<Vec<Seg>> {
        let cs = self.charstrings.get(name)?;
        let mut st = Run::default();
        self.run(cs, &mut st, 0);
        Some(st.out)
    }

    fn run(&self, cs: &[u8], st: &mut Run, depth: u8) -> bool {
        if depth > 10 {
            return true;
        }
        let mut i = 0;
        while i < cs.len() {
            let v = cs[i] as i32;
            i += 1;
            if v >= 32 {
                let n = match v {
                    32..=246 => v - 139,
                    247..=250 => {
                        let w = *cs.get(i).unwrap_or(&0) as i32;
                        i += 1;
                        (v - 247) * 256 + w + 108
                    }
                    251..=254 => {
                        let w = *cs.get(i).unwrap_or(&0) as i32;
                        i += 1;
                        -(v - 251) * 256 - w - 108
                    }
                    _ => {
                        let b = cs.get(i..i + 4).map(|b| i32::from_be_bytes([b[0], b[1], b[2], b[3]])).unwrap_or(0);
                        i += 4;
                        b
                    }
                };
                st.stack.push(n as f64);
                continue;
            }
            let s = std::mem::take(&mut st.stack);
            let a = |k: usize| s.get(k).copied().unwrap_or(0.0);
            match v {
                13 => {
                    // hsbw
                    st.x = a(0);
                    st.y = 0.0;
                }
                1 | 3 => {}
                9 => st.close(),
                21 => st.mv(a(0), a(1)),
                22 => st.mv(a(0), 0.0),
                4 => st.mv(0.0, a(0)),
                5 => st.ln(a(0), a(1)),
                6 => st.ln(a(0), 0.0),
                7 => st.ln(0.0, a(0)),
                8 => st.cv(a(0), a(1), a(2), a(3), a(4), a(5)),
                30 => st.cv(0.0, a(0), a(1), a(2), a(3), 0.0),
                31 => st.cv(a(0), 0.0, a(1), a(2), 0.0, a(3)),
                10 => {
                    let n = a(s.len().saturating_sub(1)) as usize;
                    st.stack = s[..s.len().saturating_sub(1)].to_vec();
                    if let Some(sub) = self.subrs.get(n) {
                        if !self.run(sub, st, depth + 1) {
                            return false;
                        }
                    }
                }
                11 => {
                    st.stack = s;
                    return true;
                }
                14 => {
                    st.close();
                    return false;
                }
                12 => {
                    let e = *cs.get(i).unwrap_or(&0);
                    i += 1;
                    match e {
                        7 => {
                            // sbw
                            st.x = a(0);
                            st.y = a(1);
                        }
                        6 => {
                            // seac: asb adx ady bchar achar
                            let std = |c: f64| crate::outline::standard_name(c as u8);
                            let (adx, ady) = (a(1) - a(0), a(2));
                            if let Some(base) = std(a(3)).and_then(|n| self.charstrings.get(n)) {
                                let mut b = Run::default();
                                self.run(base, &mut b, depth + 1);
                                st.out.extend(b.out);
                            }
                            if let Some(acc) = std(a(4)).and_then(|n| self.charstrings.get(n)) {
                                let mut b = Run::default();
                                self.run(acc, &mut b, depth + 1);
                                for sg in b.out {
                                    st.out.push(match sg {
                                        Seg::M(x, y) => Seg::M(x + adx, y + ady),
                                        Seg::L(x, y) => Seg::L(x + adx, y + ady),
                                        Seg::C(a1, b1, c1, d1, e1, f1) => Seg::C(a1 + adx, b1 + ady, c1 + adx, d1 + ady, e1 + adx, f1 + ady),
                                        Seg::Z => Seg::Z,
                                    });
                                }
                            }
                            return false;
                        }
                        12 => {
                            // div
                            let mut s2 = s.clone();
                            let d = s2.pop().unwrap_or(1.0);
                            let n = s2.pop().unwrap_or(0.0);
                            s2.push(if d != 0.0 { n / d } else { 0.0 });
                            st.stack = s2;
                        }
                        16 => {
                            // callothersubr: args... n othersubr#
                            let mut s2 = s.clone();
                            let no = s2.pop().unwrap_or(0.0) as i32;
                            let n = s2.pop().unwrap_or(0.0) as usize;
                            let args: Vec<f64> = s2.split_off(s2.len().saturating_sub(n));
                            st.stack = s2;
                            match no {
                                1 => {
                                    st.flex = Some(Vec::new());
                                }
                                2 => {}
                                0 => {
                                    if let Some(pts) = st.flex.take() {
                                        // 7 points: reference, then two curves
                                        if pts.len() >= 7 {
                                            st.out.push(Seg::C(pts[1].0, pts[1].1, pts[2].0, pts[2].1, pts[3].0, pts[3].1));
                                            st.out.push(Seg::C(pts[4].0, pts[4].1, pts[5].0, pts[5].1, pts[6].0, pts[6].1));
                                            st.x = pts[6].0;
                                            st.y = pts[6].1;
                                        }
                                    }
                                    st.ps = vec![st.y, st.x];
                                }
                                3 => st.ps = vec![3.0],
                                _ => st.ps = args.into_iter().rev().collect(),
                            }
                        }
                        17 => {
                            // pop
                            let mut s2 = s.clone();
                            s2.push(st.ps.pop().unwrap_or(0.0));
                            st.stack = s2;
                        }
                        33 => {
                            st.x = a(0);
                            st.y = a(1);
                        }
                        _ => {}
                    }
                }
                _ => {}
            }
        }
        true
    }
}

#[derive(Default)]
struct Run {
    stack: Vec<f64>,
    ps: Vec<f64>,
    x: f64,
    y: f64,
    open: bool,
    flex: Option<Vec<(f64, f64)>>,
    out: Vec<Seg>,
}

impl Run {
    fn mv(&mut self, dx: f64, dy: f64) {
        self.x += dx;
        self.y += dy;
        if let Some(f) = &mut self.flex {
            f.push((self.x, self.y));
            return;
        }
        if self.open {
            self.out.push(Seg::Z);
        }
        self.out.push(Seg::M(self.x, self.y));
        self.open = true;
    }
    fn ln(&mut self, dx: f64, dy: f64) {
        self.x += dx;
        self.y += dy;
        self.out.push(Seg::L(self.x, self.y));
    }
    #[allow(clippy::too_many_arguments)]
    fn cv(&mut self, a: f64, b: f64, c: f64, d: f64, e: f64, f: f64) {
        let (x1, y1) = (self.x + a, self.y + b);
        let (x2, y2) = (x1 + c, y1 + d);
        self.x = x2 + e;
        self.y = y2 + f;
        self.out.push(Seg::C(x1, y1, x2, y2, self.x, self.y));
    }
    fn close(&mut self) {
        if self.open {
            self.out.push(Seg::Z);
            self.open = false;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn eexec_round_trip() {
        // encrypt with the same scheme, then decrypt
        let plain = b"abcd/CharStrings";
        let mut r: u16 = 55665;
        let mut enc = Vec::new();
        for &p in plain {
            let c = p ^ (r >> 8) as u8;
            r = (c as u16).wrapping_add(r).wrapping_mul(52845).wrapping_add(22719);
            enc.push(c);
        }
        assert_eq!(decrypt(&enc, 55665, 4), b"/CharStrings");
    }

    #[test]
    fn simple_charstring() {
        // 0 500 hsbw, 100 100 rmoveto, 200 0 rlineto, closepath, endchar
        let t = Type1::default();
        let n = |v: i32| (v + 139) as u8;
        let cs = vec![n(0), 247, 136, 13, n(100), n(100), 21, 247, 92, n(0), 5, 9, 14];
        let mut st = Run::default();
        t.run(&cs, &mut st, 0);
        assert_eq!(st.out, vec![Seg::M(100.0, 100.0), Seg::L(300.0, 100.0), Seg::Z]);
    }
}
