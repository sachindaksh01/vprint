//! Estimate: what a printing job costs and what to quote for it.
//!
//! Everything here is a pure calculation. The screen keeps the rates (paper, machines, finishing,
//! packaging) and sends them together with the job, so no price is ever fixed in the program.
//! Money is rounded to paise on every line and added up as whole paise, so the totals never drift.

use serde::{Deserialize, Serialize};

/* ───────── rates (all edited on the Rates screen) ───────── */

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Paper {
    pub id: String,
    pub name: String,
    /// "digital" or "offset": which kind of press the sheet size is meant for
    pub category: String,
    /// "coated" or "uncoated"
    pub finish: String,
    pub gsm: f64,
    pub w_mm: f64,
    pub h_mm: f64,
    pub price: f64,
    /// what `price` is for: "sheet", "ream" (500 sheets) or "kg"
    pub basis: String,
    pub supplier: String,
    /// may be picked by the estimate on its own (off for coloured, grey-back, sticker and other special stock)
    #[serde(default = "yes")]
    pub auto: bool,
}

fn yes() -> bool {
    true
}

impl Paper {
    pub fn per_sheet(&self) -> f64 {
        match self.basis.as_str() {
            "ream" => self.price / 500.0,
            // kg: sheet area (m²) × gsm = grams
            "kg" => self.price * (self.w_mm / 1000.0) * (self.h_mm / 1000.0) * self.gsm / 1000.0,
            _ => self.price,
        }
    }
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct DigitalRates {
    pub colour_per_side: f64,
    pub bw_per_side: f64,
    pub setup: f64,
    pub min_job: f64,
    /// sheets spoiled while the press settles
    pub makeready_sheets: u32,
    pub waste_pct: f64,
    /// area kept clear all round the sheet
    pub margin_mm: f64,
    pub sheets_per_hour: f64,
    pub setup_hours: f64,
    pub lead_days: f64,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct OffsetRates {
    pub plate_each: f64,
    /// fixed charge for setting the machine up
    pub makeready_charge: f64,
    /// sheets spoiled for every plate while the colours settle
    pub makeready_sheets_per_plate: u32,
    pub rate_1c_per_1000: f64,
    pub rate_2c_per_1000: f64,
    pub rate_4c_per_1000: f64,
    pub min_job: f64,
    pub waste_pct: f64,
    /// gripper margin
    pub margin_mm: f64,
    pub sheets_per_hour: f64,
    pub setup_hours: f64,
    pub lead_days: f64,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct CutRates {
    /// "sheet", "cut", "piece", "per100" or "fixed"
    pub method: String,
    pub rate: f64,
    pub setup: f64,
    pub min_job: f64,
    /// sheets cut together in one stroke (for "cut")
    pub lift: f64,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Op {
    pub id: String,
    pub name: String,
    pub group: String,
    /// "sheet", "piece", "per100", "sqft" or "job"
    pub basis: String,
    pub rate: f64,
    pub setup: f64,
    pub min_job: f64,
    pub min_qty: f64,
    pub waste_pct: f64,
    /// the rate is for one side; the job says how many sides
    pub per_side: bool,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Pack {
    pub id: String,
    pub name: String,
    /// "set", "piece" or "job"
    pub basis: String,
    pub rate: f64,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Rates {
    pub papers: Vec<Paper>,
    pub digital: DigitalRates,
    pub offset: OffsetRates,
    pub cutting: CutRates,
    pub finishing: Vec<Op>,
    pub packaging: Vec<Pack>,
    pub overhead_pct: f64,
}

/* ───────── the job ───────── */

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Pick {
    pub op: String,
    pub sides: u8,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Other {
    pub name: String,
    pub amount: f64,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Pricing {
    /// "multiplier", "markup", "margin", "fixed" (whole job) or "override" (per set)
    pub mode: String,
    pub value: f64,
    pub gst_pct: f64,
    pub shipping: f64,
}

#[derive(Deserialize, Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase", default)]
pub struct Job {
    /// "card", "invitation", "letterhead", "envelope", "sticker", "flyer", "brochure", "booklet",
    /// "poster", "certificate", "box" or "custom"
    pub product: String,
    pub name: String,
    pub width_mm: f64,
    pub height_mm: f64,
    pub bleed_mm: f64,
    /// space between pieces on the sheet, measured trim to trim
    pub gutter_mm: f64,
    /// pieces (books for a booklet)
    pub qty: u64,
    /// pieces that go in one box or pack; the price is also shown per set
    pub per_set: u64,
    /// 1 or 2
    pub sides: u8,
    /// colours on each side: 1 = black, 4 = full colour, more = extra spot colours
    pub colours: u8,
    pub variable: bool,
    /// different artworks in the job
    pub designs: u32,
    pub gsm: f64,
    /// "", "coated" or "uncoated"
    pub finish: String,
    /// a paper id, or "auto" to take the cheapest that fits
    pub paper_digital: String,
    pub paper_offset: String,
    /// 0 = work it out; anything else = a layout fixed by hand
    pub ups: u32,
    pub rotate: bool,
    /// "auto", "digital" or "offset"
    pub method: String,
    pub finishing: Vec<Pick>,
    pub packaging: Vec<String>,
    pub other: Vec<Other>,
    pub pricing: Pricing,
    // booklet
    pub pages: u32,
    pub cover_gsm: f64,
    pub self_cover: bool,
}

/* ───────── what comes back ───────── */

#[derive(Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase")]
pub struct Layout {
    pub ups: u32,
    pub cols: u32,
    pub rows: u32,
    pub rotated: bool,
    pub manual: bool,
    pub piece_w: f64,
    pub piece_h: f64,
    pub sheet_w: f64,
    pub sheet_h: f64,
    pub x0: f64,
    pub y0: f64,
    pub gutter: f64,
    pub bleed: f64,
    pub utilisation: f64,
    pub cuts: u32,
}

#[derive(Serialize, Clone, Debug)]
#[serde(rename_all = "camelCase")]
pub struct Line {
    pub group: String,
    pub label: String,
    pub calc: String,
    pub amount: f64,
}

#[derive(Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase")]
pub struct CompOut {
    pub label: String,
    pub paper: String,
    pub supplier: String,
    pub sheet_w: f64,
    pub sheet_h: f64,
    pub gsm: f64,
    pub pieces: u64,
    pub net_sheets: u64,
    pub extra_sheets: u64,
    pub sheets: u64,
    pub layout: Layout,
}

#[derive(Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase")]
pub struct PriceOut {
    pub cost: f64,
    pub price: f64,
    pub profit: f64,
    pub markup_pct: f64,
    pub margin_pct: f64,
    pub gst_pct: f64,
    pub gst: f64,
    pub shipping: f64,
    pub payable: f64,
    pub per_set: f64,
    pub per_piece: f64,
}

#[derive(Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase")]
pub struct MethodOut {
    pub method: String,
    pub available: bool,
    /// can do it, but it is not the right press for this job
    pub suitable: bool,
    pub note: String,
    pub total: f64,
    pub per_piece: f64,
    pub per_set: f64,
    pub hours: f64,
    pub days: f64,
    pub lines: Vec<Line>,
    pub comps: Vec<CompOut>,
    pub price: PriceOut,
}

#[derive(Serialize, Clone, Default, Debug)]
#[serde(rename_all = "camelCase")]
pub struct Outcome {
    pub pieces: u64,
    pub sets: u64,
    pub methods: Vec<MethodOut>,
    /// the press the job should go on
    pub chosen: String,
    pub reason: String,
    pub saving: f64,
    pub warnings: Vec<String>,
}

/* ───────── small helpers ───────── */

fn paise(v: f64) -> i64 {
    (v * 100.0).round() as i64
}

fn rupees(p: i64) -> f64 {
    p as f64 / 100.0
}

/// ₹1,23,456.50 in the Indian grouping; paise only when there are some
pub fn inr(v: f64) -> String {
    let p = paise(v.abs());
    let (whole, frac) = (p / 100, p % 100);
    let digits = whole.to_string();
    let n = digits.len();
    let mut out = String::new();
    for (i, c) in digits.chars().enumerate() {
        let left = n - i;
        if i > 0 && (left == 3 || (left > 3 && (left - 3) % 2 == 0)) {
            out.push(',');
        }
        out.push(c);
    }
    let sign = if v < 0.0 && p != 0 { "-" } else { "" };
    if frac == 0 { format!("{sign}₹{out}") } else { format!("{sign}₹{out}.{frac:02}") }
}

fn num(v: f64) -> String {
    if (v - v.round()).abs() < 1e-9 { format!("{}", v.round() as i64) } else { format!("{v:.2}") }
}

fn line(group: &str, label: impl Into<String>, calc: impl Into<String>, amount: f64) -> Line {
    Line { group: group.into(), label: label.into(), calc: calc.into(), amount: rupees(paise(amount)) }
}

fn used(rate: f64, what: &str, z: &mut Vec<String>) {
    if rate <= 0.0 && !z.iter().any(|x| x == what) {
        z.push(what.to_string());
    }
}

/* ───────── sheet layout ───────── */

fn count(usable: f64, piece: f64, bleed: f64, gutter: f64) -> u32 {
    if piece <= 0.0 {
        return 0;
    }
    (((usable - 2.0 * bleed + gutter) / (piece + gutter)) + 1e-9).floor().max(0.0) as u32
}

/// How many pieces fit on a sheet: the machine margin is kept clear, every piece gets its bleed,
/// and the piece may be turned a quarter turn when that holds more.
#[allow(clippy::too_many_arguments)]
pub fn impose(sw: f64, sh: f64, pw: f64, ph: f64, bleed: f64, gutter: f64, margin: f64, rotate: bool) -> Layout {
    let (uw, uh) = ((sw - 2.0 * margin).max(0.0), (sh - 2.0 * margin).max(0.0));
    let straight = (count(uw, pw, bleed, gutter), count(uh, ph, bleed, gutter));
    let turned = (count(uw, ph, bleed, gutter), count(uh, pw, bleed, gutter));
    let (cols, rows, rotated) = if rotate && turned.0 * turned.1 > straight.0 * straight.1 {
        (turned.0, turned.1, true)
    } else {
        (straight.0, straight.1, false)
    };
    let (w, h) = if rotated { (ph, pw) } else { (pw, ph) };
    let ups = cols * rows;
    let used_w = cols as f64 * w + cols.saturating_sub(1) as f64 * gutter;
    let used_h = rows as f64 * h + rows.saturating_sub(1) as f64 * gutter;
    let gaps = cols.saturating_sub(1) + rows.saturating_sub(1);
    Layout {
        ups,
        cols,
        rows,
        rotated,
        manual: false,
        piece_w: w,
        piece_h: h,
        sheet_w: sw,
        sheet_h: sh,
        x0: margin + (uw - used_w) / 2.0,
        y0: margin + (uh - used_h) / 2.0,
        gutter,
        bleed,
        utilisation: if sw * sh > 0.0 { ups as f64 * pw * ph / (sw * sh) * 100.0 } else { 0.0 },
        cuts: if ups == 0 { 0 } else if gutter > 0.0 { 2 * gaps + 4 } else { gaps + 4 },
    }
}

/* ───────── the parts of a job ───────── */

struct Comp {
    label: String,
    w: f64,
    h: f64,
    pieces: u64,
    sides: u8,
    colours: u8,
    gsm: f64,
    /// a hand-picked paper (the main part only)
    pick: bool,
}

fn parts(job: &Job, notes: &mut Vec<String>) -> Vec<Comp> {
    let sides = job.sides.clamp(1, 2);
    if job.product == "booklet" {
        let mut pages = job.pages.max(4);
        if !pages.is_multiple_of(4) {
            pages = pages.div_ceil(4) * 4;
            notes.push(format!("A booklet needs pages in fours, so {} pages are used.", pages));
        }
        let inner_pages = if job.self_cover { pages } else { pages.saturating_sub(4) };
        let mut v = Vec::new();
        if inner_pages > 0 {
            v.push(Comp {
                label: format!("Inner {} pages", inner_pages),
                w: job.width_mm * 2.0,
                h: job.height_mm,
                pieces: job.qty * (inner_pages / 4) as u64,
                sides: 2,
                colours: job.colours,
                gsm: job.gsm,
                pick: true,
            });
        }
        if !job.self_cover {
            v.push(Comp {
                label: "Cover 4 pages".into(),
                w: job.width_mm * 2.0,
                h: job.height_mm,
                pieces: job.qty,
                sides: 2,
                colours: job.colours,
                gsm: if job.cover_gsm > 0.0 { job.cover_gsm } else { job.gsm },
                pick: v.is_empty(),
            });
        }
        return v;
    }
    vec![Comp {
        label: if job.name.is_empty() { "Job".into() } else { job.name.clone() },
        w: job.width_mm,
        h: job.height_mm,
        pieces: job.qty,
        sides,
        colours: job.colours,
        gsm: job.gsm,
        pick: true,
    }]
}

fn gsm_near(p: &Paper, gsm: f64) -> bool {
    gsm <= 0.0 || (p.gsm - gsm).abs() <= gsm * 0.1 + 0.5
}

/// the paper to use: the one asked for, or the one that costs least per finished piece
fn choose<'a>(job: &Job, rates: &'a Rates, c: &Comp, method: &str, margin: f64) -> Result<(&'a Paper, Layout), String> {
    let asked = if c.pick { if method == "digital" { &job.paper_digital } else { &job.paper_offset } } else { "auto" };
    let rotate = job.rotate;
    let fit = |p: &Paper| impose(p.w_mm, p.h_mm, c.w, c.h, job.bleed_mm, job.gutter_mm, margin, rotate);
    if !asked.is_empty() && asked != "auto" {
        let p = rates.papers.iter().find(|p| p.id == asked).ok_or_else(|| "The paper you picked is not in the paper list any more.".to_string())?;
        return Ok((p, fit(p)));
    }
    let mut best: Option<(&Paper, Layout, f64)> = None;
    let (mut any, mut unpriced) = (false, false);
    for p in rates.papers.iter().filter(|p| p.auto && p.category == method && gsm_near(p, c.gsm) && (job.finish.is_empty() || p.finish == job.finish)) {
        if p.per_sheet() <= 0.0 {
            unpriced = true;
            continue;
        }
        any = true;
        let l = fit(p);
        if l.ups == 0 {
            continue;
        }
        let each = p.per_sheet() / l.ups as f64;
        if best.as_ref().is_none_or(|b| each < b.2) {
            best = Some((p, l, each));
        }
    }
    match best {
        Some((p, l, _)) => Ok((p, l)),
        None if !any && unpriced => Err(format!("The {} paper of about {} GSM has no price yet — set it in Rates › Paper.", method, num(c.gsm))),
        None if any => Err(format!("The piece ({} × {} mm) does not fit on any {} sheet in the paper list.", num(c.w), num(c.h), method)),
        None => Err(format!("No {} paper of about {} GSM in the paper list.", method, num(c.gsm))),
    }
}

fn offset_rate(o: &OffsetRates, colours: u8) -> f64 {
    match colours {
        0 | 1 => o.rate_1c_per_1000,
        2 => o.rate_2c_per_1000,
        3 | 4 => o.rate_4c_per_1000,
        n => o.rate_4c_per_1000 + (n - 4) as f64 * o.rate_1c_per_1000,
    }
}

/// every cost of making the job on one kind of press
fn cost(job: &Job, rates: &Rates, comps: &[Comp], method: &str, warn: &mut Vec<String>) -> MethodOut {
    let mut m = MethodOut { method: method.into(), suitable: true, ..Default::default() };
    let digital = method == "digital";
    let sets = if job.per_set > 0 { job.qty.div_ceil(job.per_set) } else { job.qty };
    let sets = sets.max(1);
    let designs = job.designs.max(1) as u64;
    let margin = if digital { rates.digital.margin_mm } else { rates.offset.margin_mm };
    let mut zero: Vec<String> = Vec::new();

    if !digital && job.variable {
        m.available = false;
        m.suitable = false;
        m.note = "Every piece is different (variable data): offset would need a new plate for each one.".into();
        return m;
    }
    if digital && job.colours > 4 {
        m.suitable = false;
        m.note = "Spot colours can't be matched on a digital press.".into();
    }

    let mut main_sheets = 0u64;
    let mut main_sheet_sqft = 0.0;
    let mut hours = if digital { rates.digital.setup_hours } else { rates.offset.setup_hours };
    let mut run_hours = 0.0;
    let mut first = true;
    for c in comps {
        let (paper, mut lay) = match choose(job, rates, c, method, margin) {
            Ok(x) => x,
            Err(e) => {
                m.available = false;
                m.suitable = false;
                m.note = e;
                return m;
            }
        };
        if job.ups > 0 && c.pick {
            lay.ups = job.ups;
            lay.manual = true;
            lay.utilisation = lay.ups as f64 * c.w * c.h / (paper.w_mm * paper.h_mm) * 100.0;
        }
        if lay.ups == 0 {
            m.available = false;
            m.suitable = false;
            m.note = format!("The piece ({} × {} mm) does not fit on the {} sheet.", num(c.w), num(c.h), paper.name);
            return m;
        }
        let ups = lay.ups as u64;
        let net = c.pieces.div_ceil(ups);
        let sides = c.sides.clamp(1, 2) as u64;
        let colours = c.colours.max(1);
        let passes = colours as u64 * sides;
        let (ready, pct, plates) = if digital {
            (rates.digital.makeready_sheets as u64, rates.digital.waste_pct, 0)
        } else {
            let plates = passes * designs;
            (rates.offset.makeready_sheets_per_plate as u64 * plates, rates.offset.waste_pct, plates)
        };
        let waste = (net as f64 * pct / 100.0).ceil() as u64;
        let printed = net + ready + waste;
        let each = paper.per_sheet();
        used(each, &format!("paper “{}”", paper.name), &mut zero);
        let tag = if comps.len() > 1 { format!(" — {}", c.label) } else { String::new() };
        m.lines.push(line("paper", format!("Paper{tag}"), format!("{} sheets × {}", net, inr(each)), net as f64 * each));
        if ready > 0 {
            m.lines.push(line("makeready", format!("Make-ready sheets{tag}"), format!("{} sheets × {}", ready, inr(each)), ready as f64 * each));
        }
        if waste > 0 {
            m.lines.push(line("wastage", format!("Wastage{tag}"), format!("{} sheets × {} ({}%)", waste, inr(each), num(pct)), waste as f64 * each));
        }

        if digital {
            let d = &rates.digital;
            let rate = if colours <= 1 { d.bw_per_side } else { d.colour_per_side };
            used(rate, "digital printing", &mut zero);
            let clicks = printed * sides;
            let run = d.setup + clicks as f64 * rate;
            let billed = run.max(d.min_job);
            let calc = if billed > run {
                format!("minimum job charge ({} clicks × {})", clicks, inr(rate))
            } else {
                format!("{} sides × {}", clicks, inr(rate))
            };
            m.lines.push(line("printing", format!("Digital printing{tag}"), calc, billed));
            run_hours += printed as f64 / d.sheets_per_hour.max(1.0);
        } else {
            let o = &rates.offset;
            let rate = offset_rate(o, colours);
            used(rate, "offset running", &mut zero);
            used(o.plate_each, "plates", &mut zero);
            let thousands = printed.div_ceil(1000);
            let run = thousands as f64 * rate * sides as f64;
            let billed = (run + o.makeready_charge).max(o.min_job);
            m.lines.push(line(
                "printing",
                format!("Offset running{tag}"),
                format!("{} × 1000 sheets × {} side(s) × {}", thousands, sides, inr(rate)),
                billed,
            ));
            m.lines.push(line("plates", format!("Plates{tag}"), format!("{} plates × {}", plates, inr(o.plate_each)), plates as f64 * o.plate_each));
            run_hours += printed as f64 / o.sheets_per_hour.max(1.0);
        }

        if first {
            main_sheets = printed;
            main_sheet_sqft = paper.w_mm * paper.h_mm / 92_903.04;
        }
        first = false;

        // cutting the printed sheets down to pieces
        let cut = &rates.cutting;
        used(cut.rate, "cutting", &mut zero);
        let (units, what): (f64, String) = match cut.method.as_str() {
            "cut" => {
                let lifts = (printed as f64 / cut.lift.max(1.0)).ceil();
                (lay.cuts as f64 * lifts, format!("{} cuts × {} lifts", lay.cuts, num(lifts)))
            }
            "piece" => (c.pieces as f64, format!("{} pieces", c.pieces)),
            "per100" => ((c.pieces as f64 / 100.0).ceil(), format!("{} × 100 pieces", (c.pieces as f64 / 100.0).ceil())),
            "fixed" => (1.0, "fixed charge".to_string()),
            _ => (printed as f64, format!("{} sheets", printed)),
        };
        let cutting = (cut.setup + units * cut.rate).max(if cut.rate > 0.0 || cut.setup > 0.0 { cut.min_job } else { 0.0 });
        if cutting > 0.0 {
            m.lines.push(line("cutting", format!("Cutting{tag}"), format!("{} × {}", what, inr(cut.rate)), cutting));
        }

        m.comps.push(CompOut {
            label: c.label.clone(),
            paper: paper.name.clone(),
            supplier: paper.supplier.clone(),
            sheet_w: paper.w_mm,
            sheet_h: paper.h_mm,
            gsm: paper.gsm,
            pieces: c.pieces,
            net_sheets: net,
            extra_sheets: printed - net,
            sheets: printed,
            layout: lay,
        });
    }
    hours += run_hours;

    // finishing: everything that happens after printing
    for pick in &job.finishing {
        let Some(op) = rates.finishing.iter().find(|o| o.id == pick.op) else { continue };
        used(op.rate, &op.name, &mut zero);
        let mult = if op.per_side { pick.sides.clamp(1, 2) as f64 } else { 1.0 };
        let (mut units, what) = match op.basis.as_str() {
            "piece" => (job.qty as f64, format!("{} pieces", job.qty)),
            "per100" => ((job.qty as f64 / 100.0).ceil(), format!("{} × 100 pieces", (job.qty as f64 / 100.0).ceil())),
            "sqft" => (main_sheets as f64 * main_sheet_sqft, format!("{} sheets × {} sq ft", main_sheets, num(main_sheet_sqft))),
            "job" => (1.0, "once".to_string()),
            _ => (main_sheets as f64, format!("{} sheets", main_sheets)),
        };
        if op.waste_pct > 0.0 {
            units *= 1.0 + op.waste_pct / 100.0;
        }
        units = units.max(op.min_qty);
        let raw = op.setup + units * op.rate * mult;
        let billed = raw.max(op.min_job);
        let sides = if op.per_side { format!(" × {} side(s)", num(mult)) } else { String::new() };
        let calc = if billed > raw { "minimum job charge".to_string() } else { format!("{} × {}{}", what, inr(op.rate), sides) };
        m.lines.push(line("finishing", op.name.clone(), calc, billed));
    }

    for id in &job.packaging {
        let Some(k) = rates.packaging.iter().find(|k| &k.id == id) else { continue };
        used(k.rate, &k.name, &mut zero);
        let (n, what) = match k.basis.as_str() {
            "piece" => (job.qty as f64, "pieces"),
            "job" => (1.0, "job"),
            _ => (sets as f64, "sets"),
        };
        m.lines.push(line("packaging", k.name.clone(), format!("{} {} × {}", num(n), what, inr(k.rate)), n * k.rate));
    }
    for o in &job.other {
        if o.amount != 0.0 {
            m.lines.push(line("other", if o.name.is_empty() { "Other expense".to_string() } else { o.name.clone() }, "", o.amount));
        }
    }
    if rates.overhead_pct > 0.0 {
        let sub: i64 = m.lines.iter().map(|l| paise(l.amount)).sum();
        m.lines.push(line("overhead", "Overhead", format!("{}% of {}", num(rates.overhead_pct), inr(rupees(sub))), rupees(sub) * rates.overhead_pct / 100.0));
    }

    let total: i64 = m.lines.iter().map(|l| paise(l.amount)).sum();
    m.available = true;
    m.total = rupees(total);
    m.per_piece = if job.qty > 0 { rupees((total as f64 / job.qty as f64).round() as i64) } else { 0.0 };
    m.per_set = rupees((total as f64 / sets as f64).round() as i64);
    m.hours = (hours * 10.0).round() / 10.0;
    let lead = if digital { rates.digital.lead_days } else { rates.offset.lead_days };
    m.days = lead + (hours / 8.0).floor();
    m.price = price(job, m.total, sets);
    if !zero.is_empty() {
        warn.push(format!("No rate set for {} on {} press — counted as ₹0.", zero.join(", "), method));
    }
    m
}

/// cost → what to quote
pub fn price(job: &Job, cost: f64, sets: u64) -> PriceOut {
    let pr = &job.pricing;
    let c = paise(cost);
    let sets = sets.max(1);
    let sell = match pr.mode.as_str() {
        "markup" => (c as f64 * (1.0 + pr.value / 100.0)).round() as i64,
        "margin" => (c as f64 / (1.0 - pr.value.clamp(0.0, 99.9) / 100.0)).round() as i64,
        "fixed" => paise(pr.value),
        "override" => paise(pr.value) * sets as i64,
        _ => (c as f64 * if pr.value > 0.0 { pr.value } else { 1.0 }).round() as i64,
    };
    let ship = paise(pr.shipping);
    let gst = ((sell + ship) as f64 * pr.gst_pct / 100.0).round() as i64;
    let profit = sell - c;
    PriceOut {
        cost: rupees(c),
        price: rupees(sell),
        profit: rupees(profit),
        markup_pct: if c > 0 { profit as f64 / c as f64 * 100.0 } else { 0.0 },
        margin_pct: if sell > 0 { profit as f64 / sell as f64 * 100.0 } else { 0.0 },
        gst_pct: pr.gst_pct,
        gst: rupees(gst),
        shipping: rupees(ship),
        payable: rupees(sell + ship + gst),
        per_set: rupees((sell as f64 / sets as f64).round() as i64),
        per_piece: if job.qty > 0 { rupees((sell as f64 / job.qty as f64).round() as i64) } else { 0.0 },
    }
}

/* ───────── the whole estimate ───────── */

pub fn calculate(job: &Job, rates: &Rates) -> Result<Outcome, String> {
    if job.qty == 0 {
        return Err("Enter the quantity.".into());
    }
    if job.width_mm <= 0.0 || job.height_mm <= 0.0 {
        return Err("Enter the finished size.".into());
    }
    let mut warnings = Vec::new();
    let comps = parts(job, &mut warnings);
    let sets = if job.per_set > 0 { job.qty.div_ceil(job.per_set) } else { job.qty }.max(1);
    let mut out = Outcome { pieces: job.qty, sets, ..Default::default() };

    let mut warn = Vec::new();
    let mut d = cost(job, rates, &comps, "digital", &mut warn);
    let o = cost(job, rates, &comps, "offset", &mut warn);
    if job.variable {
        d.note = "Every piece is different — only digital can print it without a new plate for each.".into();
    }

    // which press: forced by the user, else the cheaper of the suitable ones, the faster when the cost is a tie
    let (chosen, reason) = match job.method.as_str() {
        "digital" if d.available => ("digital", "Digital — chosen by you.".to_string()),
        "offset" if o.available => ("offset", "Offset — chosen by you.".to_string()),
        _ => {
            let fit = |m: &MethodOut| m.available && m.suitable;
            let pick = match (fit(&d), fit(&o)) {
                (true, true) => {
                    let near = (d.total - o.total).abs() <= d.total.min(o.total) * 0.02;
                    if near && d.days != o.days { if d.days < o.days { "digital" } else { "offset" } } else if d.total <= o.total { "digital" } else { "offset" }
                }
                (true, false) => "digital",
                (false, true) => "offset",
                _ => match (d.available, o.available) {
                    (true, true) => if d.total <= o.total { "digital" } else { "offset" },
                    (true, false) => "digital",
                    (false, true) => "offset",
                    _ => "",
                },
            };
            if pick.is_empty() {
                let why = if d.note.is_empty() { o.note.clone() } else { d.note.clone() };
                return Err(if why.is_empty() { "Nothing can make this job with the paper list as it is.".into() } else { why });
            }
            let why = reason_for(pick, &d, &o, job);
            (pick, why)
        }
    };
    out.saving = if d.available && o.available { rupees(paise((d.total - o.total).abs())) } else { 0.0 };
    out.chosen = chosen.into();
    out.reason = reason;
    out.methods = vec![d, o];
    out.warnings = [warnings, warn].concat();
    Ok(out)
}

fn reason_for(pick: &str, d: &MethodOut, o: &MethodOut, job: &Job) -> String {
    let (win, lose) = if pick == "digital" { (d, o) } else { (o, d) };
    if !lose.available {
        return format!("{} — the other press can't do this job: {}", if pick == "digital" { "Digital" } else { "Offset" }, lose.note);
    }
    if !lose.suitable {
        return format!("{} — {}", if pick == "digital" { "Digital" } else { "Offset" }, lose.note);
    }
    let diff = lose.total - win.total;
    let pct = if lose.total > 0.0 { diff / lose.total * 100.0 } else { 0.0 };
    if pick == "digital" {
        if diff.abs() < 0.005 {
            return "Digital — the cost is the same, and it is quicker to set up.".into();
        }
        if (d.total - o.total).abs() <= d.total.min(o.total) * 0.02 && d.days < o.days {
            return format!("Digital — within 2% of offset in cost and {} day(s) quicker.", num(o.days - d.days));
        }
        format!("Digital saves {} ({}%) — at {} pieces the offset plates and make-ready are not spread out enough.", inr(diff), num(pct.round()), job.qty)
    } else {
        if (d.total - o.total).abs() <= d.total.min(o.total) * 0.02 && o.days < d.days {
            return format!("Offset — within 2% of digital in cost and {} day(s) quicker.", num(d.days - o.days));
        }
        format!("Offset saves {} ({}%) — the same design is printed over and over, so the plates are spread across all {} pieces.", inr(diff), num(pct.round()), job.qty)
    }
}

/* ───────── commands ───────── */

#[tauri::command]
pub fn estimate_calc(job: Job, rates: Rates) -> Result<Outcome, String> {
    calculate(&job, &rates)
}

/// the sheet layout alone, for the Imposition calculator
#[tauri::command]
#[allow(clippy::too_many_arguments)]
pub fn estimate_layout(sheet_w: f64, sheet_h: f64, w: f64, h: f64, bleed: f64, gutter: f64, margin: f64, rotate: bool) -> Layout {
    impose(sheet_w, sheet_h, w, h, bleed, gutter, margin, rotate)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn rates() -> Rates {
        Rates {
            papers: vec![Paper { id: "p1".into(), name: "Art card 350".into(), category: "digital".into(), finish: "coated".into(), gsm: 350.0, w_mm: 330.2, h_mm: 482.6, price: 26.0, basis: "sheet".into(), supplier: "Lalshah".into(), auto: true }],
            cutting: CutRates { method: "sheet".into(), rate: 1.0, ..Default::default() },
            finishing: vec![Op { id: "round".into(), name: "Round corner cutting".into(), basis: "per100".into(), rate: 20.0, ..Default::default() }],
            packaging: vec![Pack { id: "box".into(), name: "Individual box".into(), basis: "set".into(), rate: 25.0 }],
            ..Default::default()
        }
    }

    fn job() -> Job {
        Job {
            product: "card".into(),
            width_mm: 88.0,
            height_mm: 55.0,
            qty: 10_000,
            per_set: 100,
            sides: 2,
            colours: 4,
            designs: 1,
            gsm: 350.0,
            method: "digital".into(),
            ups: 10,
            finishing: vec![Pick { op: "round".into(), sides: 1 }],
            packaging: vec!["box".into()],
            paper_digital: "auto".into(),
            paper_offset: "auto".into(),
            pricing: Pricing { mode: "multiplier".into(), value: 2.5, ..Default::default() },
            ..Default::default()
        }
    }

    fn digital(o: &Outcome) -> &MethodOut {
        &o.methods[0]
    }

    #[test]
    fn the_sample_job_comes_to_31500_and_78750() {
        let o = calculate(&job(), &rates()).expect("estimate");
        let d = digital(&o);
        assert_eq!(d.comps[0].net_sheets, 1000);
        assert_eq!(d.total, 31_500.0);
        assert_eq!(d.price.price, 78_750.0);
        assert_eq!(d.price.per_set, 787.5);
    }

    #[test]
    fn sheets_are_always_rounded_up() {
        let mut j = job();
        j.qty = 10_001;
        let o = calculate(&j, &rates()).expect("estimate");
        assert_eq!(digital(&o).comps[0].net_sheets, 1001);
    }

    #[test]
    fn a_piece_is_turned_when_that_holds_more() {
        // 330 × 483 sheet, 88 × 55 card, no margin or bleed
        let l = impose(330.0, 483.0, 88.0, 55.0, 0.0, 0.0, 0.0, true);
        assert_eq!((l.cols, l.rows, l.rotated, l.ups), (6, 5, true, 30));
        let l = impose(330.0, 483.0, 88.0, 55.0, 0.0, 0.0, 0.0, false);
        assert_eq!(l.ups, 24);
        // margin, bleed and gap take room
        let l = impose(330.0, 483.0, 88.0, 55.0, 3.0, 6.0, 5.0, true);
        assert!(l.ups < 30 && l.ups > 0);
    }

    #[test]
    fn markup_and_margin_are_not_the_same_thing() {
        let mut j = job();
        j.pricing = Pricing { mode: "markup".into(), value: 150.0, ..Default::default() };
        let a = price(&j, 31_500.0, 100);
        assert_eq!(a.price, 78_750.0);
        assert_eq!(a.markup_pct, 150.0);
        assert_eq!(a.margin_pct, 60.0);
        j.pricing = Pricing { mode: "margin".into(), value: 60.0, ..Default::default() };
        assert_eq!(price(&j, 31_500.0, 100).price, 78_750.0);
    }

    #[test]
    fn gst_and_shipping_are_added_to_the_payable_amount() {
        let mut j = job();
        j.pricing = Pricing { mode: "fixed".into(), value: 1000.0, gst_pct: 18.0, shipping: 100.0 };
        let p = price(&j, 400.0, 1);
        assert_eq!((p.gst, p.payable), (198.0, 1298.0));
    }

    fn big_rates() -> Rates {
        let mut r = rates();
        r.papers.push(Paper { id: "p2".into(), name: "Art card 350 (20×30)".into(), category: "offset".into(), finish: "coated".into(), gsm: 350.0, w_mm: 508.0, h_mm: 762.0, price: 40.0, basis: "sheet".into(), supplier: "Lalshah".into(), auto: true });
        r.digital = DigitalRates { colour_per_side: 8.0, bw_per_side: 2.0, makeready_sheets: 5, lead_days: 1.0, sheets_per_hour: 1000.0, ..Default::default() };
        r.offset = OffsetRates { plate_each: 300.0, makeready_charge: 500.0, makeready_sheets_per_plate: 25, rate_1c_per_1000: 150.0, rate_2c_per_1000: 300.0, rate_4c_per_1000: 600.0, lead_days: 3.0, sheets_per_hour: 5000.0, margin_mm: 10.0, ..Default::default() };
        r
    }

    #[test]
    fn digital_wins_small_and_offset_wins_big_without_any_fixed_threshold() {
        let mut j = job();
        j.method = "auto".into();
        j.ups = 0;
        j.width_mm = 90.0;
        j.height_mm = 55.0;
        j.finishing.clear();
        j.packaging.clear();
        j.qty = 200;
        let small = calculate(&j, &big_rates()).expect("small");
        assert_eq!(small.chosen, "digital");
        j.qty = 200_000;
        let big = calculate(&j, &big_rates()).expect("big");
        assert_eq!(big.chosen, "offset");
        assert!(big.saving > 0.0);
    }

    #[test]
    fn variable_data_can_only_go_digital() {
        let mut j = job();
        j.method = "auto".into();
        j.ups = 0;
        j.variable = true;
        j.qty = 200_000;
        let o = calculate(&j, &big_rates()).expect("estimate");
        assert_eq!(o.chosen, "digital");
        assert!(!o.methods[1].available);
    }

    #[test]
    fn many_designs_need_a_plate_each() {
        let mut j = job();
        j.ups = 0;
        j.qty = 5000;
        let one = calculate(&j, &big_rates()).expect("one");
        j.designs = 3;
        let three = calculate(&j, &big_rates()).expect("three");
        let plates = |o: &Outcome| o.methods[1].lines.iter().find(|l| l.group == "plates").map(|l| l.amount).unwrap_or(0.0);
        assert_eq!(plates(&one) * 3.0, plates(&three));
    }

    #[test]
    fn a_booklet_counts_inner_sheets_and_a_cover() {
        let mut r = rates();
        r.papers[0].w_mm = 330.0;
        r.papers[0].h_mm = 483.0;
        let mut j = job();
        j.product = "booklet".into();
        j.width_mm = 148.0;
        j.height_mm = 210.0;
        j.qty = 100;
        j.pages = 24;
        j.gsm = 350.0;
        j.cover_gsm = 350.0;
        j.ups = 0;
        j.per_set = 1;
        j.finishing.clear();
        j.packaging.clear();
        let o = calculate(&j, &r).expect("booklet");
        let d = digital(&o);
        assert_eq!(d.comps.len(), 2);
        // 20 inner pages → 5 folded sheets per book; one cover each
        assert_eq!(d.comps[0].pieces, 500);
        assert_eq!(d.comps[1].pieces, 100);
    }

    #[test]
    fn a_piece_too_big_for_the_paper_is_said_so() {
        let mut j = job();
        j.ups = 0;
        j.width_mm = 900.0;
        let e = calculate(&j, &rates()).expect_err("too big");
        assert!(e.contains("fit"), "{e}");
    }

    #[test]
    fn indian_grouping() {
        assert_eq!(inr(31_500.0), "₹31,500");
        assert_eq!(inr(123_456.5), "₹1,23,456.50");
        assert_eq!(inr(787.5), "₹787.50");
        assert_eq!(inr(0.0), "₹0");
    }

    #[test]
    fn paper_is_priced_per_sheet_ream_or_kg() {
        let mut p = rates().papers[0].clone();
        p.basis = "ream".into();
        p.price = 13_000.0;
        assert_eq!(p.per_sheet(), 26.0);
        p.basis = "kg".into();
        p.price = 100.0;
        // 0.3302 × 0.4826 m × 350 g = 55.77 g
        assert!((p.per_sheet() - 5.577).abs() < 0.01);
    }
}
