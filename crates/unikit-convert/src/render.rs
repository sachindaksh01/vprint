//! Page rendering through Ghostscript into plain rasters (RGB or CMYK), plus the mapping from
//! PDF user space to raster pixels for pages with /Rotate.

use std::path::{Path, PathBuf};
use std::sync::atomic::AtomicBool;

use crate::gs::{Ghostscript, os, out_arg};
use crate::{Error, Result};

#[derive(Debug, Clone)]
pub struct Raster {
    pub w: u32,
    pub h: u32,
    /// 3 (RGB) or 4 (CMYK)
    pub n: u32,
    pub data: Vec<u8>,
}

impl Raster {
    pub fn read(p: &Path) -> Result<Raster> {
        let b = std::fs::read(p)?;
        let mut fields: Vec<String> = Vec::new();
        let mut i = 0;
        let magic = String::from_utf8_lossy(b.get(0..2).unwrap_or(b"")).to_string();
        if magic == "P6" {
            // P6 w h max + one white space
            let mut cur = String::new();
            while fields.len() < 4 && i < b.len() {
                let c = b[i];
                i += 1;
                if c == b'#' {
                    while i < b.len() && b[i] != b'\n' {
                        i += 1;
                    }
                    continue;
                }
                if c.is_ascii_whitespace() {
                    if !cur.is_empty() {
                        fields.push(std::mem::take(&mut cur));
                    }
                } else {
                    cur.push(c as char);
                }
            }
            let w: u32 = fields.get(1).and_then(|s| s.parse().ok()).unwrap_or(0);
            let h: u32 = fields.get(2).and_then(|s| s.parse().ok()).unwrap_or(0);
            let data = b
                .get(i..i + (w * h * 3) as usize)
                .ok_or_else(|| Error::Msg("short PPM".into()))?
                .to_vec();
            return Ok(Raster { w, h, n: 3, data });
        }
        if magic == "P7" {
            let end = b
                .windows(7)
                .position(|x| x == b"ENDHDR\n")
                .ok_or_else(|| Error::Msg("bad PAM".into()))?;
            let head = String::from_utf8_lossy(&b[..end]).to_string();
            let get = |k: &str| {
                head.lines()
                    .find_map(|l| {
                        l.strip_prefix(k)
                            .map(|v| v.trim().parse::<u32>().unwrap_or(0))
                    })
                    .unwrap_or(0)
            };
            let (w, h, n) = (get("WIDTH"), get("HEIGHT"), get("DEPTH"));
            let st = end + 7;
            let data = b
                .get(st..st + (w * h * n) as usize)
                .ok_or_else(|| Error::Msg("short PAM".into()))?
                .to_vec();
            return Ok(Raster { w, h, n, data });
        }
        Err(Error::Msg(format!(
            "{} is not a PPM/PAM raster",
            p.display()
        )))
    }

    /// RGB to CMYK with plain grey-component replacement (no colour profile).
    pub fn to_cmyk(&self) -> Raster {
        if self.n != 3 {
            return self.clone();
        }
        let mut data = Vec::with_capacity(self.data.len() / 3 * 4);
        for p in self.data.chunks_exact(3) {
            let (r, g, b) = (p[0] as f64 / 255.0, p[1] as f64 / 255.0, p[2] as f64 / 255.0);
            let k = 1.0 - r.max(g).max(b);
            let f = |c: f64| if k >= 0.999 { 0 } else { ((1.0 - c - k) / (1.0 - k) * 255.0).round() as u8 };
            data.extend_from_slice(&[f(r), f(g), f(b), (k * 255.0).round() as u8]);
        }
        Raster { w: self.w, h: self.h, n: 4, data }
    }

    pub fn to_rgba(&self) -> image::RgbaImage {
        let mut img = image::RgbaImage::new(self.w, self.h);
        for (i, p) in img.pixels_mut().enumerate() {
            let k = i * self.n as usize;
            *p = if self.n == 4 {
                let c = |j: usize| self.data[k + j] as f64 / 255.0;
                let rgb = crate::pdf::cmyk_rgb(c(0), c(1), c(2), c(3));
                image::Rgba([
                    (rgb[0] * 255.0) as u8,
                    (rgb[1] * 255.0) as u8,
                    (rgb[2] * 255.0) as u8,
                    255,
                ])
            } else {
                image::Rgba([self.data[k], self.data[k + 1], self.data[k + 2], 255])
            };
        }
        img
    }

    /// Cuts `x0..x1 × y0..y1` (pixels, clamped).
    pub fn crop(&self, x0: u32, y0: u32, x1: u32, y1: u32) -> Raster {
        let (x0, y0, x1, y1) = (
            x0.min(self.w),
            y0.min(self.h),
            x1.min(self.w),
            y1.min(self.h),
        );
        let (w, h) = (x1.saturating_sub(x0), y1.saturating_sub(y0));
        let n = self.n as usize;
        let mut data = Vec::with_capacity((w * h) as usize * n);
        for y in y0..y1 {
            let st = (y as usize * self.w as usize + x0 as usize) * n;
            data.extend_from_slice(&self.data[st..st + w as usize * n]);
        }
        Raster {
            w,
            h,
            n: self.n,
            data,
        }
    }

    /// Turns the raster counter-clockwise by `deg` (90, 180, 270): undoes a page /Rotate.
    pub fn unrotate(&self, deg: i64) -> Raster {
        let n = self.n as usize;
        let (w, h) = (self.w as usize, self.h as usize);
        match deg.rem_euclid(360) {
            90 => {
                // shown = original turned clockwise; turn back
                let mut d = vec![0u8; w * h * n];
                for y in 0..h {
                    for x in 0..w {
                        let (nx, ny) = (y, w - 1 - x);
                        let (src, dst) = ((y * w + x) * n, (ny * h + nx) * n);
                        d[dst..dst + n].copy_from_slice(&self.data[src..src + n]);
                    }
                }
                Raster {
                    w: h as u32,
                    h: w as u32,
                    n: self.n,
                    data: d,
                }
            }
            180 => {
                let mut d = vec![0u8; w * h * n];
                for y in 0..h {
                    for x in 0..w {
                        let (src, dst) = ((y * w + x) * n, ((h - 1 - y) * w + (w - 1 - x)) * n);
                        d[dst..dst + n].copy_from_slice(&self.data[src..src + n]);
                    }
                }
                Raster {
                    w: self.w,
                    h: self.h,
                    n: self.n,
                    data: d,
                }
            }
            270 => {
                let mut d = vec![0u8; w * h * n];
                for y in 0..h {
                    for x in 0..w {
                        let (nx, ny) = (h - 1 - y, x);
                        let (src, dst) = ((y * w + x) * n, (ny * h + nx) * n);
                        d[dst..dst + n].copy_from_slice(&self.data[src..src + n]);
                    }
                }
                Raster {
                    w: h as u32,
                    h: w as u32,
                    n: self.n,
                    data: d,
                }
            }
            _ => self.clone(),
        }
    }
}

/// Maps PDF user space to pixels of the page as Ghostscript renders it (MediaBox, /Rotate applied).
#[derive(Debug, Clone, Copy)]
pub struct PageMap {
    pub mb: [f64; 4],
    pub rot: i64,
    pub scale: f64,
}

impl PageMap {
    pub fn px(&self, x: f64, y: f64) -> (f64, f64) {
        let (w, h) = (self.mb[2] - self.mb[0], self.mb[3] - self.mb[1]);
        let (u0, v0) = (x - self.mb[0], self.mb[3] - y);
        let (u, v) = match self.rot {
            90 => (h - v0, u0),
            180 => (w - u0, h - v0),
            270 => (v0, w - u0),
            _ => (u0, v0),
        };
        (u * self.scale, v * self.scale)
    }
    /// Pixel rectangle covering a user-space bbox.
    pub fn rect(&self, b: [f64; 4]) -> (u32, u32, u32, u32) {
        let a = self.px(b[0], b[1]);
        let c = self.px(b[2], b[3]);
        let x0 = a.0.min(c.0).floor().max(0.0) as u32;
        let y0 = a.1.min(c.1).floor().max(0.0) as u32;
        let x1 = a.0.max(c.0).ceil().max(0.0) as u32;
        let y1 = a.1.max(c.1).ceil().max(0.0) as u32;
        (x0, y0, x1, y1)
    }
    /// The user-space bbox exactly covered by a pixel rectangle (inverse of `rect`).
    pub fn user_rect(&self, r: (u32, u32, u32, u32)) -> [f64; 4] {
        let (w, h) = (self.mb[2] - self.mb[0], self.mb[3] - self.mb[1]);
        let to_user = |px: f64, py: f64| {
            let (u, v) = (px / self.scale, py / self.scale);
            let (u0, v0) = match self.rot {
                90 => (v, h - u),
                180 => (w - u, h - v),
                270 => (w - v, u),
                _ => (u, v),
            };
            (u0 + self.mb[0], self.mb[3] - v0)
        };
        let a = to_user(r.0 as f64, r.1 as f64);
        let b = to_user(r.2 as f64, r.3 as f64);
        [a.0.min(b.0), a.1.min(b.1), a.0.max(b.0), a.1.max(b.1)]
    }
}

/// Renders pages `first..=last` of a PDF (or an EPS when `eps`) to rasters at `dpi`.
pub fn render(
    gs: &Ghostscript,
    src: &Path,
    work: &Path,
    tag: &str,
    pages: Option<(usize, usize)>,
    dpi: f64,
    cmyk: bool,
    eps: bool,
    cancel: &AtomicBool,
) -> Result<Vec<Raster>> {
    let pattern = work.join(format!("{tag}-%04d.{}", if cmyk { "pam" } else { "ppm" }));
    let mut args = vec![
        os(if cmyk {
            "-sDEVICE=pamcmyk32"
        } else {
            "-sDEVICE=ppmraw"
        }),
        os(format!("-r{dpi}")),
        os("-dTextAlphaBits=4"),
        os("-dGraphicsAlphaBits=4"),
        os("-dQUIET"),
    ];
    if eps {
        args.push(os("-dEPSCrop"));
    }
    if let Some((a, b)) = pages {
        args.push(os(format!("-dFirstPage={a}")));
        args.push(os(format!("-dLastPage={b}")));
    }
    args.push(out_arg(&pattern));
    args.push(src.as_os_str().to_owned());
    let dir = src.parent().unwrap_or(Path::new("."));
    gs.run(&args, &[dir, work], cancel, &mut |_| {})?;
    let count = pages.map(|(a, b)| b + 1 - a).unwrap_or(usize::MAX);
    let mut out = Vec::new();
    for k in 1..=count.min(100_000) {
        let p: PathBuf = work.join(format!("{tag}-{k:04}.{}", if cmyk { "pam" } else { "ppm" }));
        if !p.exists() {
            break;
        }
        out.push(Raster::read(&p)?);
        let _ = std::fs::remove_file(&p);
    }
    if out.is_empty() {
        return Err(Error::Gs(format!(
            "no pages rendered from {}",
            src.display()
        )));
    }
    Ok(out)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn page_map_round_trip_all_rotations() {
        for rot in [0, 90, 180, 270] {
            let m = PageMap {
                mb: [10.0, 20.0, 110.0, 220.0],
                rot,
                scale: 2.0,
            };
            let r = m.rect([30.0, 40.0, 60.0, 100.0]);
            let u = m.user_rect(r);
            for (a, b) in u.iter().zip([30.0, 40.0, 60.0, 100.0]) {
                assert!((a - b).abs() < 0.51, "rot {rot}: {u:?}");
            }
        }
    }

    #[test]
    fn unrotate_turns_back() {
        let r = Raster {
            w: 2,
            h: 1,
            n: 3,
            data: vec![1, 1, 1, 2, 2, 2],
        };
        // shown turned clockwise: a 2×1 strip becomes 1×2 with the first pixel on top
        let u = r.unrotate(90);
        assert_eq!((u.w, u.h), (1, 2));
        assert_eq!(r.unrotate(180).data[0], 2);
    }
}
