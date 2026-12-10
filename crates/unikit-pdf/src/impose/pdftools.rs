//! PDF Tools — the daily PDF surgery, press style: merge, a common back behind every page,
//! repeats, odd / even passes, reverse, custom order, rotate, split. Pages are copied as they
//! are (nothing is re-drawn), so vectors, fonts and colours stay exactly as they came.

use std::collections::BTreeMap;
use std::path::Path;

use lopdf::{Dictionary, Document, Object, ObjectId};
use serde::{Deserialize, Serialize};

use super::render::{RenderError, inherited};

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct SrcFile {
    pub path: String,
    /// "1-end", "5,1-3,9-end", "10-1" (backwards); empty = all
    pub range: String,
}

impl Default for SrcFile {
    fn default() -> Self {
        Self { path: String::new(), range: String::new() }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum Op {
    Merge,
    CommonBack,
    RepeatEach,
    RepeatFile,
    Reverse,
    Odd,
    Even,
    Order,
    Rotate,
    Split,
    /// drop the pages typed in `order` (numbers of the combined sequence)
    Delete,
    /// an empty page after every `n` pages (same size as the page before)
    Blank,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Job {
    pub files: Vec<SrcFile>,
    pub op: Op,
    pub n: usize,
    pub back_first: bool,
    pub order: String,
    pub rotate: i32,
    /// "all" | "odd" | "even"
    pub rotate_which: String,
}

impl Default for Job {
    fn default() -> Self {
        Self { files: Vec::new(), op: Op::Merge, n: 2, back_first: false, order: String::new(), rotate: 180, rotate_which: "all".into() }
    }
}

/// One output page: (file index, page index, extra turn in degrees).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Pick {
    pub file: usize,
    pub page: usize,
    pub rotate: i32,
    /// an empty page the size of (file, page)
    pub blank: bool,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Outcome {
    pub pages: usize,
    pub files: Vec<String>,
}

pub fn count_pages(path: &str) -> Result<usize, RenderError> {
    Ok(Document::load(path)?.get_pages().len())
}

/// "5,1-3,9-end", "10-1" (backwards), "all" → 0-based page indexes. Out-of-range bits are ignored.
pub fn parse_range(text: &str, count: usize) -> Vec<usize> {
    let mut out = Vec::new();
    if count == 0 {
        return out;
    }
    let t = text.trim().to_lowercase();
    if t.is_empty() || t == "all" || t == "1-end" {
        return (0..count).collect();
    }
    for part in t.split(',').map(str::trim).filter(|p| !p.is_empty()) {
        let p = part.replace("end", &count.to_string());
        match p.find('-').filter(|&i| i > 0) {
            None => {
                if let Ok(n) = p.parse::<usize>()
                    && (1..=count).contains(&n)
                {
                    out.push(n - 1);
                }
            }
            Some(i) => {
                let (Ok(a), Ok(b)) = (p[..i].trim().parse::<usize>(), p[i + 1..].trim().parse::<usize>()) else { continue };
                if a.min(b) > count {
                    continue;
                }
                let (a, b) = (a.clamp(1, count), b.clamp(1, count));
                if a <= b {
                    out.extend((a..=b).map(|k| k - 1));
                } else {
                    out.extend((b..=a).rev().map(|k| k - 1));
                }
            }
        }
    }
    out
}

fn base_sequence(job: &Job, counts: &[usize], skip_last: usize) -> Vec<Pick> {
    let mut v = Vec::new();
    for (i, f) in job.files.iter().enumerate().take(job.files.len().saturating_sub(skip_last)) {
        v.extend(parse_range(&f.range, counts[i]).into_iter().map(|page| Pick { file: i, page, rotate: 0, blank: false }));
    }
    v
}

fn msg(s: &str) -> RenderError {
    RenderError::Message(s.into())
}

/// The output pages, in order. `counts[i]` = page count of file i.
pub fn build_plan(job: &Job, counts: &[usize]) -> Result<Vec<Pick>, RenderError> {
    if job.files.is_empty() {
        return Ok(Vec::new());
    }
    let n = job.n.max(1);
    Ok(match job.op {
        Op::CommonBack => {
            if job.files.len() < 2 {
                return Err(msg("Add the fronts file first, then the common back file (last in the list)."));
            }
            let fronts = base_sequence(job, counts, 1);
            let last = job.files.len() - 1;
            let backs = parse_range(&job.files[last].range, counts[last]);
            if backs.is_empty() {
                return Err(msg("The back file has no pages selected."));
            }
            let mut out = Vec::with_capacity(fronts.len() * 2);
            for (i, f) in fronts.iter().enumerate() {
                let b = Pick { file: last, page: backs[i % backs.len()], rotate: 0, blank: false };
                if job.back_first {
                    out.extend([b, *f]);
                } else {
                    out.extend([*f, b]);
                }
            }
            out
        }
        Op::RepeatEach => base_sequence(job, counts, 0).into_iter().flat_map(|p| std::iter::repeat_n(p, n)).collect(),
        Op::RepeatFile => {
            let b = base_sequence(job, counts, 0);
            (0..n).flat_map(|_| b.clone()).collect()
        }
        Op::Reverse => {
            let mut b = base_sequence(job, counts, 0);
            b.reverse();
            b
        }
        Op::Odd => base_sequence(job, counts, 0).into_iter().step_by(2).collect(),
        Op::Even => base_sequence(job, counts, 0).into_iter().skip(1).step_by(2).collect(),
        Op::Order => {
            let seq = base_sequence(job, counts, 0);
            let idx = parse_range(&job.order, seq.len());
            if idx.is_empty() {
                return Err(msg("Type the page order, e.g.  5,1-3,9-end"));
            }
            idx.into_iter().map(|i| seq[i]).collect()
        }
        Op::Rotate => {
            let turn = job.rotate.rem_euclid(360);
            base_sequence(job, counts, 0)
                .into_iter()
                .enumerate()
                .map(|(i, mut p)| {
                    let hit = match job.rotate_which.as_str() {
                        "odd" => i % 2 == 0,
                        "even" => i % 2 == 1,
                        _ => true,
                    };
                    if hit {
                        p.rotate = turn;
                    }
                    p
                })
                .collect()
        }
        Op::Delete => {
            let seq = base_sequence(job, counts, 0);
            let gone: std::collections::HashSet<usize> = parse_range(&job.order, seq.len()).into_iter().collect();
            if gone.is_empty() {
                return Err(msg("Type the pages to delete, e.g.  2,5-7"));
            }
            seq.into_iter().enumerate().filter(|(i, _)| !gone.contains(i)).map(|(_, p)| p).collect()
        }
        Op::Blank => {
            let mut out = Vec::new();
            for (i, p) in base_sequence(job, counts, 0).into_iter().enumerate() {
                out.push(p);
                if (i + 1) % n == 0 {
                    out.push(Pick { blank: true, ..p });
                }
            }
            out
        }
        Op::Merge | Op::Split => base_sequence(job, counts, 0),
    })
}

/// Writes `plan` as one PDF; returns the page count.
pub fn execute(job: &Job, plan: &[Pick], out: &Path) -> Result<usize, RenderError> {
    let mut doc = Document::with_version("1.5");
    let mut max_id = 1;
    // every file once: its objects renumbered into the new document, its pages remembered
    let mut pages: BTreeMap<usize, Vec<ObjectId>> = BTreeMap::new();
    for &i in plan.iter().map(|p| &p.file).collect::<std::collections::BTreeSet<_>>() {
        let mut d = Document::load(&job.files[i].path)?;
        d.renumber_objects_with(max_id);
        max_id = d.max_id + 1;
        let ids: Vec<ObjectId> = d.get_pages().into_values().collect();
        for &id in &ids {
            for key in [&b"MediaBox"[..], b"CropBox", b"Resources", b"Rotate"] {
                if let Some(v) = inherited(&d, id, key)
                    && let Ok(Object::Dictionary(pd)) = d.get_object_mut(id)
                {
                    pd.set(key.to_vec(), v);
                }
            }
        }
        pages.insert(i, ids);
        doc.objects.extend(d.objects);
    }
    doc.max_id = max_id;
    let pages_id = doc.new_object_id();
    let mut kids = Vec::new();
    for p in plan {
        let Some(&src) = pages.get(&p.file).and_then(|v| v.get(p.page)) else { continue };
        let Some(Object::Dictionary(orig)) = doc.objects.get(&src) else { continue };
        let mut pd: Dictionary = orig.clone();
        pd.set("Parent", Object::Reference(pages_id));
        pd.remove(b"Annots");
        if p.blank {
            pd.set("Contents", Object::Reference(doc.add_object(Object::Stream(lopdf::Stream::new(Dictionary::new(), Vec::new())))));
            pd.set("Resources", Object::Dictionary(Dictionary::new()));
        }
        if p.rotate != 0 {
            let cur = pd.get(b"Rotate").ok().and_then(|o| o.as_i64().ok()).unwrap_or(0) as i32;
            pd.set("Rotate", Object::Integer(i64::from((cur + p.rotate).rem_euclid(360))));
        }
        kids.push(Object::Reference(doc.add_object(Object::Dictionary(pd))));
    }
    if kids.is_empty() {
        return Err(msg("There are no pages to write — check the page ranges."));
    }
    let n = kids.len();
    let mut root = Dictionary::new();
    root.set("Type", Object::Name(b"Pages".to_vec()));
    root.set("Kids", Object::Array(kids));
    root.set("Count", Object::Integer(n as i64));
    doc.objects.insert(pages_id, Object::Dictionary(root));
    let mut cat = Dictionary::new();
    cat.set("Type", Object::Name(b"Catalog".to_vec()));
    cat.set("Pages", Object::Reference(pages_id));
    let cat_id = doc.add_object(Object::Dictionary(cat));
    doc.trailer.set("Root", Object::Reference(cat_id));
    doc.prune_objects();
    doc.compress();
    doc.save(out)?;
    Ok(n)
}

/// Parts of `per` pages: `name_part01.pdf`, `name_part02.pdf` … beside `out`.
pub fn execute_split(job: &Job, plan: &[Pick], out: &Path, per: usize) -> Result<Vec<String>, RenderError> {
    let per = per.max(1);
    let dir = out.parent().unwrap_or_else(|| Path::new(""));
    let stem = out.file_stem().and_then(|s| s.to_str()).unwrap_or("part");
    let mut files = Vec::new();
    for (i, chunk) in plan.chunks(per).enumerate() {
        let p = dir.join(format!("{stem}_part{:02}.pdf", i + 1));
        execute(job, chunk, &p)?;
        files.push(p.to_string_lossy().into_owned());
    }
    Ok(files)
}

/// Plans and writes in one go. `split` parts come out beside `out`.
pub fn run(job: &Job, out: &Path) -> Result<Outcome, RenderError> {
    let counts: Vec<usize> = job.files.iter().map(|f| count_pages(&f.path)).collect::<Result<_, _>>()?;
    let plan = build_plan(job, &counts)?;
    if job.op == Op::Split {
        let files = execute_split(job, &plan, out, job.n)?;
        return Ok(Outcome { pages: plan.len(), files });
    }
    let pages = execute(job, &plan, out)?;
    Ok(Outcome { pages, files: vec![out.to_string_lossy().into_owned()] })
}

/// How many pages the job will write (for the readout), or why it cannot.
pub fn preview(job: &Job) -> Result<(usize, usize, Vec<Pick>), RenderError> {
    let counts: Vec<usize> = job.files.iter().map(|f| count_pages(&f.path)).collect::<Result<_, _>>()?;
    let plan = build_plan(job, &counts)?;
    let parts = if job.op == Op::Split { plan.len().div_ceil(job.n.max(1)) } else { 1 };
    Ok((plan.len(), parts, plan))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn pdf(name: &str, pages: usize) -> String {
        use lopdf::content::{Content, Operation};
        let mut doc = Document::with_version("1.5");
        let pages_id = doc.new_object_id();
        let mut kids = Vec::new();
        for n in 1..=pages {
            let c = doc.add_object(lopdf::Stream::new(Dictionary::new(), Content { operations: vec![Operation::new("re", vec![0.into(), 0.into(), (n as i64 * 10).into(), 10.into()]), Operation::new("f", vec![])] }.encode().unwrap()));
            let mut p = Dictionary::new();
            p.set("Type", Object::Name(b"Page".to_vec()));
            p.set("Parent", Object::Reference(pages_id));
            p.set("MediaBox", Object::Array(vec![0.into(), 0.into(), (100 + n as i64).into(), 100.into()]));
            p.set("Contents", Object::Reference(c));
            kids.push(Object::Reference(doc.add_object(Object::Dictionary(p))));
        }
        let mut root = Dictionary::new();
        root.set("Type", Object::Name(b"Pages".to_vec()));
        root.set("Kids", Object::Array(kids));
        root.set("Count", Object::Integer(pages as i64));
        doc.objects.insert(pages_id, Object::Dictionary(root));
        let mut cat = Dictionary::new();
        cat.set("Type", Object::Name(b"Catalog".to_vec()));
        cat.set("Pages", Object::Reference(pages_id));
        let cid = doc.add_object(Object::Dictionary(cat));
        doc.trailer.set("Root", Object::Reference(cid));
        let p = std::env::temp_dir().join(format!("vp_tools_{name}.pdf"));
        doc.save(&p).unwrap();
        p.to_string_lossy().into_owned()
    }

    fn job(files: &[(&str, &str)], op: Op) -> Job {
        Job { files: files.iter().map(|(p, r)| SrcFile { path: (*p).into(), range: (*r).into() }).collect(), op, ..Default::default() }
    }

    /// Page widths of a written file — page n of the fixtures is 100+n wide.
    fn widths(p: &str) -> Vec<i64> {
        let d = Document::load(p).unwrap();
        d.get_pages().into_values().map(|id| inherited(&d, id, b"MediaBox").and_then(|o| o.as_array().ok().and_then(|a| a[2].as_i64().ok())).unwrap_or(0) - 100).collect()
    }

    #[test]
    fn ranges_read_like_the_original() {
        assert_eq!(parse_range("5,1-3,9-end", 10), [4, 0, 1, 2, 8, 9]);
        assert_eq!(parse_range("10-1", 3), [2, 1, 0]);
        assert_eq!(parse_range("", 3), [0, 1, 2]);
        assert_eq!(parse_range("2-99", 5), [1, 2, 3, 4]);
        assert_eq!(parse_range("7,0,x", 5), Vec::<usize>::new());
    }

    #[test]
    fn every_operation_plans_the_right_pages() {
        let counts = [4, 2];
        let p = |op, f: &[(&str, &str)]| -> Vec<(usize, usize)> { build_plan(&job(f, op), &counts).unwrap().iter().map(|k| (k.file, k.page)).collect() };
        let two = [("a", ""), ("b", "")];
        assert_eq!(p(Op::Merge, &two).len(), 6);
        assert_eq!(p(Op::Odd, &[("a", "")]), [(0, 0), (0, 2)]);
        assert_eq!(p(Op::Even, &[("a", "")]), [(0, 1), (0, 3)]);
        assert_eq!(p(Op::Reverse, &[("a", "1-3")]), [(0, 2), (0, 1), (0, 0)]);
        // the last file is the back; its pages cycle behind the fronts
        assert_eq!(p(Op::CommonBack, &[("a", "1-3"), ("b", "")]), [(0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (1, 0)]);
        let mut j = job(&[("a", "1-2"), ("b", "1")], Op::CommonBack);
        j.back_first = true;
        assert_eq!(build_plan(&j, &counts).unwrap()[0].file, 1);
        let mut j = job(&[("a", "1-2")], Op::RepeatEach);
        j.n = 3;
        assert_eq!(build_plan(&j, &counts).unwrap().iter().map(|k| k.page).collect::<Vec<_>>(), [0, 0, 0, 1, 1, 1]);
        j.op = Op::RepeatFile;
        assert_eq!(build_plan(&j, &counts).unwrap().iter().map(|k| k.page).collect::<Vec<_>>(), [0, 1, 0, 1, 0, 1]);
        let mut j = job(&[("a", "")], Op::Order);
        j.order = "4,1-2".into();
        assert_eq!(build_plan(&j, &counts).unwrap().iter().map(|k| k.page).collect::<Vec<_>>(), [3, 0, 1]);
        j.order = "zz".into();
        assert!(build_plan(&j, &counts).is_err());
        assert!(build_plan(&job(&[("a", "")], Op::CommonBack), &counts).is_err());
        let mut j = job(&[("a", "")], Op::Rotate);
        j.rotate = 90;
        j.rotate_which = "even".into();
        assert_eq!(build_plan(&j, &counts).unwrap().iter().map(|k| k.rotate).collect::<Vec<_>>(), [0, 90, 0, 90]);
    }

    #[test]
    fn files_are_written_with_pages_rotation_and_parts() {
        let (a, b) = (pdf("a", 4), pdf("b", 2));
        let out = std::env::temp_dir().join("vp_tools_out.pdf");
        let o = out.to_str().unwrap();
        // merge keeps order across files; page n is 100+n wide
        let r = run(&job(&[(&a, ""), (&b, "")], Op::Merge), &out).unwrap();
        assert_eq!(r.pages, 6);
        assert_eq!(widths(o), [1, 2, 3, 4, 1, 2]);
        // common back, repeated page shares content (file stays small), rotate adds to /Rotate
        run(&job(&[(&a, "1-2"), (&b, "2")], Op::CommonBack), &out).unwrap();
        assert_eq!(widths(o), [1, 2, 2, 2]);
        let mut j = job(&[(&a, "1-2")], Op::Rotate);
        j.rotate = 90;
        run(&j, &out).unwrap();
        let d = Document::load(&out).unwrap();
        assert!(d.get_pages().into_values().all(|id| d.get_object(id).unwrap().as_dict().unwrap().get(b"Rotate").unwrap().as_i64().unwrap() == 90));
        // split: 5 pages in parts of 2 → 3 files
        let mut j = job(&[(&a, ""), (&b, "1")], Op::Split);
        j.n = 2;
        let pv = preview(&j).unwrap();
        assert_eq!((pv.0, pv.1), (5, 3));
        let r = run(&j, &out).unwrap();
        assert_eq!(r.files.len(), 3);
        assert_eq!(widths(&r.files[2]), [1]);
        assert!(run(&job(&[(&a, "99")], Op::Merge), &out).is_err());
        // delete pages 2 and 4 → 1,3 left; blank after every 2nd page → 1,2,blank(2),3,4,blank(4)
        let mut j = job(&[(&a, "")], Op::Delete);
        j.order = "2,4".into();
        run(&j, &out).unwrap();
        assert_eq!(widths(o), [1, 3]);
        let mut j = job(&[(&a, "")], Op::Blank);
        j.n = 2;
        run(&j, &out).unwrap();
        assert_eq!(widths(o), [1, 2, 2, 3, 4, 4]);
    }
}
