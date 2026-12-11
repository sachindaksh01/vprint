//! Visual comparison. Both sides are rendered by the same renderer at the same resolution,
//! then compared three ways: strict pixel difference, a shift-tolerant difference that ignores
//! one-pixel anti-aliasing changes (glyph hinting vs. filled outlines), and SSIM on luminance.
//! Changed areas are grouped into regions and reported in mm. No single number is offered as
//! proof of print accuracy: the verdict says what was measured, with which renderer.

use std::collections::VecDeque;
use std::path::{Path, PathBuf};
use std::sync::atomic::AtomicBool;

use image::{Rgba, RgbaImage};
use serde::Serialize;

use crate::gs::Ghostscript;
use crate::render::render;
use crate::{Error, Result};

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct PageCompare {
    pub page: usize,
    pub size_match: bool,
    pub original_px: [u32; 2],
    pub result_px: [u32; 2],
    pub mean_diff: f64,
    /// % of pixels differing by more than 32/255 in any channel.
    pub strict_pct: f64,
    /// % of pixels that differ even allowing a 1-pixel shift (real changes, not anti-aliasing).
    pub tolerant_pct: f64,
    pub ssim: f64,
    /// Changed regions as x, y, w, h in mm from the top-left corner.
    pub regions: Vec<[f64; 4]>,
    pub verdict: String,
    pub diff_png: Option<PathBuf>,
    pub side_png: Option<PathBuf>,
    pub original_png: Option<PathBuf>,
    pub result_png: Option<PathBuf>,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct Comparison {
    /// "PDF → PDF", "PDF → EPS", "PDF → SVG", "PDF → PNG", "PDF → CDR (CorelDRAW export)"
    pub kind: String,
    pub renderer: String,
    pub dpi: f64,
    pub pages: Vec<PageCompare>,
    pub note: String,
}

fn lum(p: &Rgba<u8>) -> f64 {
    0.299 * p.0[0] as f64 + 0.587 * p.0[1] as f64 + 0.114 * p.0[2] as f64
}

fn chan_diff(a: &Rgba<u8>, b: &Rgba<u8>) -> u8 {
    (0..3).map(|k| a.0[k].abs_diff(b.0[k])).max().unwrap_or(0)
}

fn blur(img: &RgbaImage) -> RgbaImage {
    let (w, h) = img.dimensions();
    let mut out = img.clone();
    for y in 0..h {
        for x in 0..w {
            let mut acc = [0u32; 3];
            let mut n = 0;
            for yy in y.saturating_sub(1)..(y + 2).min(h) {
                for xx in x.saturating_sub(1)..(x + 2).min(w) {
                    let p = img.get_pixel(xx, yy);
                    for k in 0..3 {
                        acc[k] += p.0[k] as u32;
                    }
                    n += 1;
                }
            }
            *out.get_pixel_mut(x, y) = Rgba([
                (acc[0] / n) as u8,
                (acc[1] / n) as u8,
                (acc[2] / n) as u8,
                255,
            ]);
        }
    }
    out
}

/// Compares two renders. `mm_per_px` converts regions to mm. `soft`: the two sides come from
/// different renderers or resolutions, so both are slightly blurred before looking for real
/// changes (hairline weight and edge smoothing differ between renderers).
pub fn measure(a_in: &RgbaImage, b_in: &RgbaImage, mm_per_px: f64, soft: bool) -> PageCompare {
    let (w, h) = a_in.dimensions();
    // same shape (aspect ratio) — the result may be at another resolution
    let (bw, bh) = b_in.dimensions();
    let size_match =
        h > 0 && bh > 0 && ((w as f64 / h as f64) / (bw as f64 / bh as f64) - 1.0).abs() < 0.01;
    let b = if b_in.dimensions() == (w, h) {
        b_in.clone()
    } else {
        image::imageops::resize(b_in, w, h, image::imageops::FilterType::Triangle)
    };
    let (a, b) = if soft {
        (blur(a_in), blur(&b))
    } else {
        (a_in.clone(), b)
    };
    let a = &a;
    let mut out = PageCompare {
        size_match,
        original_px: [w, h],
        result_px: [b_in.width(), b_in.height()],
        ..Default::default()
    };
    let n = (w as f64 * h as f64).max(1.0);
    let mut sum = 0.0;
    let mut strict = 0usize;
    let mut tol = vec![false; (w * h) as usize];
    let mut tolerant = 0usize;
    for y in 0..h {
        for x in 0..w {
            let pa = a.get_pixel(x, y);
            let d = chan_diff(pa, b.get_pixel(x, y));
            sum += d as f64;
            if d > 32 {
                strict += 1;
                // look for the same colour within one pixel in the other image
                let mut best = d;
                'n: for dy in -1i32..=1 {
                    for dx in -1i32..=1 {
                        let (nx, ny) = (x as i32 + dx, y as i32 + dy);
                        if nx >= 0 && ny >= 0 && (nx as u32) < w && (ny as u32) < h {
                            best = best.min(chan_diff(pa, b.get_pixel(nx as u32, ny as u32)));
                            if best <= 48 {
                                break 'n;
                            }
                        }
                    }
                }
                if best > 48 {
                    tolerant += 1;
                    tol[(y * w + x) as usize] = true;
                }
            }
        }
    }
    out.mean_diff = (sum / n * 1000.0).round() / 1000.0;
    out.strict_pct = (strict as f64 / n * 100.0 * 10000.0).round() / 10000.0;
    out.tolerant_pct = (tolerant as f64 / n * 100.0 * 10000.0).round() / 10000.0;
    // SSIM on 8×8 blocks of luminance
    let (c1, c2) = ((0.01f64 * 255.0).powi(2), (0.03f64 * 255.0).powi(2));
    let mut ssim_sum = 0.0;
    let mut blocks = 0.0;
    let mut by = 0;
    while by + 8 <= h {
        let mut bx = 0;
        while bx + 8 <= w {
            let (mut ma, mut mb, mut va, mut vb, mut cov) = (0.0, 0.0, 0.0, 0.0, 0.0);
            for y in by..by + 8 {
                for x in bx..bx + 8 {
                    ma += lum(a.get_pixel(x, y));
                    mb += lum(b.get_pixel(x, y));
                }
            }
            ma /= 64.0;
            mb /= 64.0;
            for y in by..by + 8 {
                for x in bx..bx + 8 {
                    let (la, lb) = (lum(a.get_pixel(x, y)) - ma, lum(b.get_pixel(x, y)) - mb);
                    va += la * la;
                    vb += lb * lb;
                    cov += la * lb;
                }
            }
            va /= 63.0;
            vb /= 63.0;
            cov /= 63.0;
            ssim_sum += ((2.0 * ma * mb + c1) * (2.0 * cov + c2))
                / ((ma * ma + mb * mb + c1) * (va + vb + c2));
            blocks += 1.0;
            bx += 8;
        }
        by += 8;
    }
    out.ssim = if blocks > 0.0 {
        (ssim_sum / blocks * 10000.0).round() / 10000.0
    } else {
        1.0
    };
    // regions: 16 px cells with more than 4 changed pixels, joined when touching
    let cell = 16u32;
    let (cw, ch) = (w.div_ceil(cell), h.div_ceil(cell));
    let mut hot = vec![false; (cw * ch) as usize];
    for cy in 0..ch {
        for cx in 0..cw {
            let mut c = 0;
            for y in cy * cell..((cy + 1) * cell).min(h) {
                for x in cx * cell..((cx + 1) * cell).min(w) {
                    if tol[(y * w + x) as usize] {
                        c += 1;
                    }
                }
            }
            hot[(cy * cw + cx) as usize] = c > 4;
        }
    }
    let mut seen = vec![false; hot.len()];
    for i in 0..hot.len() {
        if !hot[i] || seen[i] {
            continue;
        }
        let mut q = VecDeque::from([i]);
        seen[i] = true;
        let (mut x0, mut y0, mut x1, mut y1) = (u32::MAX, u32::MAX, 0, 0);
        while let Some(k) = q.pop_front() {
            let (cx, cy) = (k as u32 % cw, k as u32 / cw);
            x0 = x0.min(cx);
            y0 = y0.min(cy);
            x1 = x1.max(cx + 1);
            y1 = y1.max(cy + 1);
            for (dx, dy) in [
                (-1i32, 0i32),
                (1, 0),
                (0, -1),
                (0, 1),
                (-1, -1),
                (1, 1),
                (-1, 1),
                (1, -1),
            ] {
                let (nx, ny) = (cx as i32 + dx, cy as i32 + dy);
                if nx >= 0 && ny >= 0 && (nx as u32) < cw && (ny as u32) < ch {
                    let j = (ny as u32 * cw + nx as u32) as usize;
                    if hot[j] && !seen[j] {
                        seen[j] = true;
                        q.push_back(j);
                    }
                }
            }
        }
        let r = |v: u32| ((v * cell) as f64 * mm_per_px * 10.0).round() / 10.0;
        out.regions
            .push([r(x0), r(y0), r((x1 - x0).min(cw)), r((y1 - y0).min(ch))]);
        if out.regions.len() >= 50 {
            break;
        }
    }
    out.verdict = if !size_match {
        "Page size differs".into()
    } else if out.tolerant_pct < 0.01 && out.ssim > 0.98 {
        "No visible change found (differences only along edges: anti-aliasing / hinting)".into()
    } else if out.tolerant_pct < 0.5 {
        format!(
            "Small changes in {} region(s): check them in the difference view",
            out.regions.len()
        )
    } else {
        format!("Visible changes in {} region(s)", out.regions.len())
    };
    out
}

/// Difference picture: the original faded, real changes in red, anti-aliasing changes in orange.
pub fn diff_image(a: &RgbaImage, b_in: &RgbaImage) -> RgbaImage {
    let (w, h) = a.dimensions();
    let b = if b_in.dimensions() == (w, h) {
        b_in.clone()
    } else {
        image::imageops::resize(b_in, w, h, image::imageops::FilterType::Triangle)
    };
    let mut out = RgbaImage::new(w, h);
    for y in 0..h {
        for x in 0..w {
            let pa = a.get_pixel(x, y);
            let d = chan_diff(pa, b.get_pixel(x, y));
            let g = (lum(pa) * 0.25 + 191.0) as u8;
            *out.get_pixel_mut(x, y) = if d > 32 {
                let mut best = d;
                for dy in -1i32..=1 {
                    for dx in -1i32..=1 {
                        let (nx, ny) = (x as i32 + dx, y as i32 + dy);
                        if nx >= 0 && ny >= 0 && (nx as u32) < w && (ny as u32) < h {
                            best = best.min(chan_diff(pa, b.get_pixel(nx as u32, ny as u32)));
                        }
                    }
                }
                if best > 48 {
                    Rgba([230, 0, 0, 255])
                } else {
                    Rgba([255, 170, 60, 255])
                }
            } else {
                Rgba([g, g, g, 255])
            };
        }
    }
    out
}

pub fn side_by_side(a: &RgbaImage, b: &RgbaImage) -> RgbaImage {
    let gap = 12;
    let (w, h) = (a.width() + gap + b.width(), a.height().max(b.height()));
    let mut out = RgbaImage::from_pixel(w, h, Rgba([200, 200, 200, 255]));
    image::imageops::overlay(&mut out, a, 0, 0);
    image::imageops::overlay(&mut out, b, (a.width() + gap) as i64, 0);
    out
}

/// Renders an SVG at `dpi` (its width/height in pt, mm or px) onto white.
pub fn render_svg(path: &Path, dpi: f64) -> Result<RgbaImage> {
    let data = std::fs::read(path)?;
    let mut opt = resvg::usvg::Options::default();
    opt.resources_dir = path.parent().map(|p| p.to_path_buf());
    let tree = resvg::usvg::Tree::from_data(&data, &opt)
        .map_err(|e| Error::Msg(format!("SVG could not be read: {e}")))?;
    // usvg sizes are in CSS px (96 per inch)
    let s = dpi / 96.0;
    let size = tree.size();
    let (w, h) = (
        (size.width() as f64 * s).round().max(1.0) as u32,
        (size.height() as f64 * s).round().max(1.0) as u32,
    );
    let mut pix = resvg::tiny_skia::Pixmap::new(w, h)
        .ok_or_else(|| Error::Msg("SVG too large to render".into()))?;
    pix.fill(resvg::tiny_skia::Color::WHITE);
    resvg::render(
        &tree,
        resvg::tiny_skia::Transform::from_scale(s as f32, s as f32),
        &mut pix.as_mut(),
    );
    let mut img = RgbaImage::new(w, h);
    for (i, p) in img.pixels_mut().enumerate() {
        let c = pix.pixels()[i].demultiply();
        *p = Rgba([c.red(), c.green(), c.blue(), 255]);
    }
    Ok(img)
}

pub fn read_png(path: &Path) -> Result<RgbaImage> {
    let img = image::open(path)
        .map_err(|e| Error::Msg(format!("{}: {e}", path.display())))?
        .to_rgba8();
    // flatten alpha onto white
    let mut out = img.clone();
    for p in out.pixels_mut() {
        let a = p.0[3] as u32;
        for k in 0..3 {
            p.0[k] = ((p.0[k] as u32 * a + 255 * (255 - a)) / 255) as u8;
        }
        p.0[3] = 255;
    }
    Ok(out)
}

/// What the other side is.
pub enum Other<'a> {
    Pdf(&'a Path),
    Eps(&'a [PathBuf]),
    Svg(&'a [PathBuf]),
    Png(&'a [PathBuf]),
}

/// Compares the original PDF with a result. Visual files go to `out_dir` as
/// `<stem>-p<N>-{original,result,diff,side}.png`.
pub fn compare(
    gs: &Ghostscript,
    original: &Path,
    other: Other,
    work: &Path,
    out_dir: &Path,
    stem: &str,
    dpi: f64,
    max_pages: usize,
    cancel: &AtomicBool,
) -> Result<Comparison> {
    std::fs::create_dir_all(out_dir)?;
    let originals = render(
        gs,
        original,
        work,
        "cmpA",
        Some((1, max_pages.max(1))),
        dpi,
        false,
        false,
        cancel,
    )?;
    let soft = !matches!(other, Other::Pdf(_));
    let (kind, renderer, results): (&str, String, Vec<RgbaImage>) = match other {
        Other::Pdf(p) => (
            "PDF → PDF",
            format!("Ghostscript {} on both", gs.version),
            render(
                gs,
                p,
                work,
                "cmpB",
                Some((1, max_pages.max(1))),
                dpi,
                false,
                false,
                cancel,
            )?
            .iter()
            .map(|r| r.to_rgba())
            .collect(),
        ),
        Other::Eps(list) => {
            let mut v = Vec::new();
            for (i, p) in list.iter().take(max_pages).enumerate() {
                let r = render(
                    gs,
                    p,
                    work,
                    &format!("cmpE{i}"),
                    None,
                    dpi,
                    false,
                    true,
                    cancel,
                )?;
                v.push(r[0].to_rgba());
            }
            (
                "PDF → EPS",
                format!(
                    "Ghostscript {} on both (EPS read back by Ghostscript, cropped to its bounding box)",
                    gs.version
                ),
                v,
            )
        }
        Other::Svg(list) => {
            let mut v = Vec::new();
            for p in list.iter().take(max_pages) {
                v.push(render_svg(p, dpi)?);
            }
            (
                "PDF → SVG",
                format!(
                    "Original by Ghostscript {}, SVG by resvg (a different renderer: small edge differences are expected)",
                    gs.version
                ),
                v,
            )
        }
        Other::Png(list) => {
            let mut v = Vec::new();
            for p in list.iter().take(max_pages) {
                v.push(read_png(p)?);
            }
            (
                "PDF → PNG",
                format!(
                    "Ghostscript {} for the original; the PNG as written",
                    gs.version
                ),
                v,
            )
        }
    };
    let mm_per_px = 25.4 / dpi;
    let mut cmp = Comparison {
        kind: kind.into(),
        renderer,
        dpi,
        ..Default::default()
    };
    for (i, (a, b)) in originals
        .iter()
        .map(|r| r.to_rgba())
        .zip(results.iter())
        .enumerate()
    {
        let mut m = measure(&a, b, mm_per_px, soft);
        m.page = i + 1;
        let f = |s: &str| out_dir.join(format!("{stem}-p{:02}-{s}.png", i + 1));
        let save = |img: &RgbaImage, p: &PathBuf| img.save(p).ok().map(|_| p.clone());
        m.original_png = save(&a, &f("original"));
        m.result_png = save(b, &f("result"));
        m.diff_png = save(&diff_image(&a, b), &f("diff"));
        m.side_png = save(&side_by_side(&a, b), &f("side"));
        cmp.pages.push(m);
    }
    if originals.len() > results.len() {
        cmp.note = format!(
            "{} page(s) in the original, {} in the result",
            originals.len(),
            results.len()
        );
    }
    Ok(cmp)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn identical_and_shifted_images() {
        let mut a = RgbaImage::from_pixel(64, 64, Rgba([255, 255, 255, 255]));
        for y in 20..40 {
            for x in 20..40 {
                a.put_pixel(x, y, Rgba([0, 0, 0, 255]));
            }
        }
        let m = measure(&a, &a, 0.1, false);
        assert_eq!(m.tolerant_pct, 0.0);
        assert!(m.ssim > 0.999);
        // one-pixel shift: strict differences, no tolerant ones
        let mut b = RgbaImage::from_pixel(64, 64, Rgba([255, 255, 255, 255]));
        for y in 20..40 {
            for x in 21..41 {
                b.put_pixel(x, y, Rgba([0, 0, 0, 255]));
            }
        }
        let m = measure(&a, &b, 0.1, false);
        assert!(m.strict_pct > 0.0);
        assert_eq!(m.tolerant_pct, 0.0);
        // a new square: tolerant change and one region
        let mut c = a.clone();
        for y in 50..60 {
            for x in 5..15 {
                c.put_pixel(x, y, Rgba([255, 0, 0, 255]));
            }
        }
        let m = measure(&a, &c, 0.1, false);
        assert!(m.tolerant_pct > 1.0);
        assert_eq!(m.regions.len(), 1);
    }
}
