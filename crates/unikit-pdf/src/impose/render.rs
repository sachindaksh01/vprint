//! Turns an [`super::NUpSettings`] + [`super::layout`] result into a real PDF:
//! each source page becomes a reusable Form XObject, placed on sheet pages
//! at the computed positions.
//!
//! Built on `lopdf` (pure Rust, no system PDF library needed). This module
//! edits a clone of the source document in place: new "sheet" pages are
//! added and the document's page tree is pointed at them, which avoids
//! having to re-number every object a source page's resources refer to.

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use thiserror::Error;

use super::{ContentMode, ImposeError, NUpSettings, PagePlacement, SheetLayout, layout};

const MM_PER_INCH: f64 = 25.4;
const PT_PER_INCH: f64 = 72.0;

fn mm_to_pt(mm: f64) -> f64 {
    mm / MM_PER_INCH * PT_PER_INCH
}

fn pt_to_mm(pt: f64) -> f64 {
    pt / PT_PER_INCH * MM_PER_INCH
}

#[derive(Debug, Error)]
pub enum RenderError {
    #[error("layout error: {0}")]
    Layout(#[from] ImposeError),
    #[error("PDF error: {0}")]
    Pdf(#[from] lopdf::Error),
    #[error("could not read or write the file: {0}")]
    Io(#[from] std::io::Error),
    #[error("source PDF has no pages")]
    NoPages,
    #[error("source page {0} has no readable MediaBox")]
    MissingMediaBox(u32),
}

/// Summary of one imposition run, for the caller/UI to report.
#[derive(Debug, Clone, PartialEq)]
pub struct ImposeSummary {
    pub source_pages: u32,
    pub sheets_written: u32,
    pub cell_width_mm: f64,
    pub cell_height_mm: f64,
}

/// Impose `source` onto sheets using `settings`. `settings.page_width_mm` /
/// `page_height_mm` are overridden with the source's own first-page size
/// when `scale_mode` is [`super::ScaleMode::Native`] and a page size wasn't
/// explicitly meaningful; callers typically pass the real source size up
/// front.
///
/// [`ContentMode::Sequential`] (the default, and what "N-up" means for a
/// multi-page document) places consecutive source pages into consecutive
/// cells, sheet after sheet, repeating the whole sequence `settings.copies`
/// times. [`ContentMode::RepeatEachPage`] instead gives every source page
/// its own sheet(s), with that one page repeated in every cell — for
/// printing many copies of a single design (business cards, labels).
pub fn impose_document(
    source: &Document,
    settings: &NUpSettings,
) -> Result<(Document, ImposeSummary), RenderError> {
    let mut doc = source.clone();
    let sheet_layout = layout(settings)?;
    let cells_per_sheet = sheet_layout.placements.len();

    let page_ids: Vec<ObjectId> = doc.get_pages().into_values().collect();
    if page_ids.is_empty() {
        return Err(RenderError::NoPages);
    }

    // One Form XObject per source page, reused by name across every sheet
    // that places it.
    let mut forms = Vec::with_capacity(page_ids.len());
    for &page_id in &page_ids {
        forms.push(page_to_form_xobject(&mut doc, page_id)?);
    }

    let pages_root = doc
        .get_pages()
        .values()
        .next()
        .and_then(|&id| parent_of(&doc, id))
        .ok_or(RenderError::NoPages)?;

    let sheet_w_pt = mm_to_pt(sheet_layout.sheet_width_mm);
    let sheet_h_pt = mm_to_pt(sheet_layout.sheet_height_mm);

    let mut new_kids = Vec::new();
    let mut sheets_written = 0u32;

    match settings.content_mode {
        ContentMode::RepeatEachPage => {
            for &form in &forms {
                let cell_contents = vec![Some(form); cells_per_sheet];
                let sheet_id = build_sheet_page(
                    &mut doc,
                    pages_root,
                    &cell_contents,
                    &sheet_layout,
                    sheet_w_pt,
                    sheet_h_pt,
                )?;
                new_kids.push(Object::Reference(sheet_id));
                sheets_written += 1;
            }
        }
        ContentMode::Sequential => {
            let copies = settings.copies.max(1) as usize;
            let mut sequence = Vec::with_capacity(forms.len() * copies);
            for _ in 0..copies {
                sequence.extend_from_slice(&forms);
            }
            for chunk in sequence.chunks(cells_per_sheet.max(1)) {
                let mut cell_contents: Vec<Option<(ObjectId, SourceSize)>> =
                    chunk.iter().map(|&f| Some(f)).collect();
                cell_contents.resize(cells_per_sheet, None);
                let sheet_id = build_sheet_page(
                    &mut doc,
                    pages_root,
                    &cell_contents,
                    &sheet_layout,
                    sheet_w_pt,
                    sheet_h_pt,
                )?;
                new_kids.push(Object::Reference(sheet_id));
                sheets_written += 1;
            }
        }
    }

    if let Ok(pages_dict) = doc.get_dictionary(pages_root) {
        let mut pages_dict = pages_dict.clone();
        pages_dict.set("Kids", Object::Array(new_kids));
        pages_dict.set("Count", Object::Integer(sheets_written as i64));
        doc.objects
            .insert(pages_root, Object::Dictionary(pages_dict));
    }

    Ok((
        doc,
        ImposeSummary {
            source_pages: page_ids.len() as u32,
            sheets_written,
            cell_width_mm: sheet_layout.cell_width_mm,
            cell_height_mm: sheet_layout.cell_height_mm,
        },
    ))
}

/// The first page's own size, in millimetres, read from its MediaBox. This
/// is what a UI uses to fill in "source page size" without asking the user
/// to measure it — callers typically copy this into
/// [`NUpSettings::page_width_mm`] / `page_height_mm` before calling
/// [`layout`] or [`impose_document`].
pub fn first_page_size_mm(source: &Document) -> Result<(f64, f64), RenderError> {
    let first_id = *source
        .get_pages()
        .values()
        .next()
        .ok_or(RenderError::NoPages)?;
    let page_dict = source.get_dictionary(first_id)?;
    let media_box = page_dict
        .get(b"MediaBox")
        .ok()
        .and_then(|o| o.as_array().ok())
        .ok_or(RenderError::MissingMediaBox(1))?;
    let as_f64 = |o: &Object| -> f64 {
        o.as_float()
            .map(f64::from)
            .or_else(|_| o.as_i64().map(|v| v as f64))
            .unwrap_or(0.0)
    };
    let width_pt = as_f64(&media_box[2]) - as_f64(&media_box[0]);
    let height_pt = as_f64(&media_box[3]) - as_f64(&media_box[1]);
    Ok((pt_to_mm(width_pt), pt_to_mm(height_pt)))
}

/// Load `input_path`, impose it per `settings` (its `page_width_mm` /
/// `page_height_mm` are overwritten with the source's own first-page size),
/// and save the result to `output_path`. The one call a UI command needs.
pub fn impose_file(
    input_path: &std::path::Path,
    output_path: &std::path::Path,
    mut settings: NUpSettings,
) -> Result<ImposeSummary, RenderError> {
    let source = Document::load(input_path)?;
    let (page_width_mm, page_height_mm) = first_page_size_mm(&source)?;
    settings.page_width_mm = page_width_mm;
    settings.page_height_mm = page_height_mm;
    let (mut doc, summary) = impose_document(&source, &settings)?;
    doc.save(output_path)?;
    Ok(summary)
}

fn parent_of(doc: &Document, page_id: ObjectId) -> Option<ObjectId> {
    doc.get_dictionary(page_id)
        .ok()
        .and_then(|d| d.get(b"Parent").ok())
        .and_then(|o| o.as_reference().ok())
}

/// A source page's size in points, as given by its own MediaBox (what a
/// Form XObject wrapping it must be scaled *from*, not to).
#[derive(Debug, Clone, Copy)]
struct SourceSize {
    width_pt: f64,
    height_pt: f64,
}

/// Wrap an existing page's content + resources as a reusable Form XObject
/// in the same document (no object renumbering needed). Returns the new
/// object id and the page's own size, needed to scale it onto a cell later
/// (a Form XObject's content is drawn in ITS OWN BBox coordinates — the
/// `cm` matrix at `Do` time must convert cell-size-in-points into a ratio
/// of that BBox, not use the cell size directly).
fn page_to_form_xobject(
    doc: &mut Document,
    page_id: ObjectId,
) -> Result<(ObjectId, SourceSize), RenderError> {
    let page_dict = doc.get_dictionary(page_id)?.clone();

    let media_box = page_dict
        .get(b"MediaBox")
        .ok()
        .and_then(|o| o.as_array().ok())
        .map(|a| a.to_vec())
        .unwrap_or_else(|| {
            vec![
                Object::Real(0.0),
                Object::Real(0.0),
                Object::Real(595.0),
                Object::Real(842.0),
            ]
        });
    let as_f64 = |o: &Object| -> f64 {
        o.as_float()
            .map(f64::from)
            .or_else(|_| o.as_i64().map(|v| v as f64))
            .unwrap_or(0.0)
    };
    let source_size = SourceSize {
        width_pt: as_f64(&media_box[2]) - as_f64(&media_box[0]),
        height_pt: as_f64(&media_box[3]) - as_f64(&media_box[1]),
    };

    let resources = page_dict
        .get(b"Resources")
        .ok()
        .cloned()
        .unwrap_or_else(|| Object::Dictionary(Dictionary::new()));

    let content_bytes = doc.get_page_content(page_id)?;

    let mut form_dict = Dictionary::new();
    form_dict.set("Type", Object::Name(b"XObject".to_vec()));
    form_dict.set("Subtype", Object::Name(b"Form".to_vec()));
    form_dict.set("FormType", Object::Integer(1));
    form_dict.set("BBox", Object::Array(media_box));
    form_dict.set("Resources", resources);

    let stream = Stream::new(form_dict, content_bytes);
    Ok((doc.add_object(Object::Stream(stream)), source_size))
}

/// Build one sheet page. `cell_contents` is parallel to
/// `sheet_layout.placements`: `None` leaves that cell empty (the last,
/// partly-filled sheet of a sequential run).
fn build_sheet_page(
    doc: &mut Document,
    pages_root: ObjectId,
    cell_contents: &[Option<(ObjectId, SourceSize)>],
    sheet_layout: &SheetLayout,
    sheet_w_pt: f64,
    sheet_h_pt: f64,
) -> Result<ObjectId, RenderError> {
    let mut operations = Vec::new();
    let mut xobjects = Dictionary::new();
    for (i, placement) in sheet_layout.placements.iter().enumerate() {
        let Some((form_id, source_size)) = cell_contents.get(i).copied().flatten() else {
            continue;
        };
        let name = format!("Fx{i}").into_bytes();
        xobjects.set(name.clone(), Object::Reference(form_id));
        operations.extend(placement_operations(placement, source_size, &name));
    }
    let content_bytes = Content { operations }.encode()?;
    let content_id = doc.add_object(Object::Stream(Stream::new(
        Dictionary::new(),
        content_bytes,
    )));

    let mut resources = Dictionary::new();
    resources.set("XObject", Object::Dictionary(xobjects));

    let mut page_dict = Dictionary::new();
    page_dict.set("Type", Object::Name(b"Page".to_vec()));
    page_dict.set("Parent", Object::Reference(pages_root));
    page_dict.set(
        "MediaBox",
        Object::Array(vec![
            Object::Real(0.0),
            Object::Real(0.0),
            Object::Real(sheet_w_pt as f32),
            Object::Real(sheet_h_pt as f32),
        ]),
    );
    page_dict.set("Resources", Object::Dictionary(resources));
    page_dict.set("Contents", Object::Reference(content_id));

    Ok(doc.add_object(Object::Dictionary(page_dict)))
}

/// `q [sx 0 0 sy x y] cm /Fx0 Do Q` — place one source page at `placement`.
/// A Form XObject draws its content in its OWN BBox coordinate space, so the
/// `cm` scale factors must be the ratio of the target cell size to the
/// source page's own size (points per point), not the cell size itself.
fn placement_operations(
    placement: &PagePlacement,
    source_size: SourceSize,
    xobject_name: &[u8],
) -> Vec<Operation> {
    let x = mm_to_pt(placement.x_mm);
    let y = mm_to_pt(placement.y_mm);
    let w = mm_to_pt(placement.w_mm);
    let h = mm_to_pt(placement.h_mm);
    let scale_x = if source_size.width_pt > 0.0 {
        w / source_size.width_pt
    } else {
        1.0
    };
    let scale_y = if source_size.height_pt > 0.0 {
        h / source_size.height_pt
    } else {
        1.0
    };
    vec![
        Operation::new("q", vec![]),
        Operation::new(
            "cm",
            vec![
                scale_x.into(),
                0.0.into(),
                0.0.into(),
                scale_y.into(),
                x.into(),
                y.into(),
            ],
        ),
        Operation::new("Do", vec![Object::Name(xobject_name.to_vec())]),
        Operation::new("Q", vec![]),
    ]
}

#[cfg(test)]
#[allow(clippy::unwrap_used)]
mod tests {
    use super::*;
    use crate::impose::{Placement, ScaleMode};

    /// A tiny one-page PDF to impose, built with lopdf itself so this test
    /// needs no external fixture file.
    fn one_page_source(width_pt: f64, height_pt: f64) -> Document {
        let mut doc = Document::with_version("1.5");
        let pages_id = doc.new_object_id();

        let content = Content {
            operations: vec![Operation::new(
                "re",
                vec![0.into(), 0.into(), 10.into(), 10.into()],
            )],
        };
        let content_id = doc.add_object(Stream::new(Dictionary::new(), content.encode().unwrap()));

        let mut page_dict = Dictionary::new();
        page_dict.set("Type", Object::Name(b"Page".to_vec()));
        page_dict.set("Parent", Object::Reference(pages_id));
        page_dict.set(
            "MediaBox",
            Object::Array(vec![
                0.0.into(),
                0.0.into(),
                width_pt.into(),
                height_pt.into(),
            ]),
        );
        page_dict.set("Resources", Object::Dictionary(Dictionary::new()));
        page_dict.set("Contents", Object::Reference(content_id));
        let page_id = doc.add_object(Object::Dictionary(page_dict));

        let mut pages_dict = Dictionary::new();
        pages_dict.set("Type", Object::Name(b"Pages".to_vec()));
        pages_dict.set("Kids", Object::Array(vec![Object::Reference(page_id)]));
        pages_dict.set("Count", Object::Integer(1));
        doc.objects.insert(pages_id, Object::Dictionary(pages_dict));

        let mut catalog = Dictionary::new();
        catalog.set("Type", Object::Name(b"Catalog".to_vec()));
        catalog.set("Pages", Object::Reference(pages_id));
        let catalog_id = doc.add_object(Object::Dictionary(catalog));
        doc.trailer.set("Root", Object::Reference(catalog_id));
        doc
    }

    fn settings_4up() -> NUpSettings {
        NUpSettings {
            sheet_width_mm: 210.0,
            sheet_height_mm: 297.0,
            rows: 2,
            columns: 2,
            gap_mm: 3.0,
            row_gap_mm: 3.0,
            margin_top_mm: 10.0,
            margin_bottom_mm: 10.0,
            margin_left_mm: 10.0,
            margin_right_mm: 10.0,
            scale_mode: ScaleMode::FitToCell,
            placement: Placement::Center,
            page_width_mm: 90.0,
            page_height_mm: 55.0,
            ..Default::default()
        }
    }

    #[test]
    fn imposes_a_single_source_page_four_up() {
        let source = one_page_source(90.0 / 25.4 * 72.0, 55.0 / 25.4 * 72.0);
        let (doc, summary) = impose_document(&source, &settings_4up()).unwrap();

        assert_eq!(summary.source_pages, 1);
        assert_eq!(summary.sheets_written, 1);
        assert_eq!(doc.get_pages().len(), 1);
    }

    /// Builds a source document with `n` pages by cloning one page's
    /// dictionary `n - 1` times into the pages tree.
    fn multi_page_source(n: usize) -> Document {
        let mut source = one_page_source(200.0, 200.0);
        let pages_id = source.trailer.get(b"Root").unwrap().as_reference().unwrap();
        let catalog = source.get_dictionary(pages_id).unwrap().clone();
        let pages_root = catalog.get(b"Pages").unwrap().as_reference().unwrap();
        let first_kid = source
            .get_dictionary(pages_root)
            .unwrap()
            .get(b"Kids")
            .unwrap()
            .as_array()
            .unwrap()[0]
            .as_reference()
            .unwrap();
        let page_dict = source.get_dictionary(first_kid).unwrap().clone();
        let mut kids = vec![Object::Reference(first_kid)];
        for _ in 1..n {
            let new_id = source.add_object(Object::Dictionary(page_dict.clone()));
            kids.push(Object::Reference(new_id));
        }
        let mut pages_dict = source.get_dictionary(pages_root).unwrap().clone();
        pages_dict.set("Kids", Object::Array(kids));
        pages_dict.set("Count", Object::Integer(n as i64));
        source
            .objects
            .insert(pages_root, Object::Dictionary(pages_dict));
        source
    }

    #[test]
    fn repeat_each_page_mode_gives_every_page_its_own_sheet() {
        let source = multi_page_source(3);
        let mut settings = settings_4up();
        settings.content_mode = ContentMode::RepeatEachPage;

        let (doc, summary) = impose_document(&source, &settings).unwrap();
        assert_eq!(summary.source_pages, 3);
        assert_eq!(summary.sheets_written, 3);
        assert_eq!(doc.get_pages().len(), 3);
    }

    #[test]
    fn sequential_mode_packs_consecutive_pages_onto_shared_sheets() {
        // 2x2 grid = 4 cells/sheet; 6 pages -> ceil(6/4) = 2 sheets, not 6.
        let source = multi_page_source(6);
        let (doc, summary) = impose_document(&source, &settings_4up()).unwrap();
        assert_eq!(summary.source_pages, 6);
        assert_eq!(summary.sheets_written, 2);
        assert_eq!(doc.get_pages().len(), 2);
    }

    #[test]
    fn sequential_mode_repeats_the_whole_sequence_for_copies() {
        let source = multi_page_source(3);
        let mut settings = settings_4up();
        settings.copies = 2; // 3 pages x 2 copies = 6 "pages" -> ceil(6/4) = 2 sheets
        let (_doc, summary) = impose_document(&source, &settings).unwrap();
        assert_eq!(summary.sheets_written, 2);
    }

    #[test]
    fn empty_document_is_an_error() {
        let mut doc = Document::with_version("1.5");
        let pages_id = doc.new_object_id();
        doc.objects.insert(
            pages_id,
            Object::Dictionary({
                let mut d = Dictionary::new();
                d.set("Type", Object::Name(b"Pages".to_vec()));
                d.set("Kids", Object::Array(vec![]));
                d.set("Count", Object::Integer(0));
                d
            }),
        );
        let mut catalog = Dictionary::new();
        catalog.set("Type", Object::Name(b"Catalog".to_vec()));
        catalog.set("Pages", Object::Reference(pages_id));
        let catalog_id = doc.add_object(Object::Dictionary(catalog));
        doc.trailer.set("Root", Object::Reference(catalog_id));

        let err = impose_document(&doc, &settings_4up()).unwrap_err();
        assert!(matches!(err, RenderError::NoPages));
    }

    /// Exercises the exact path the desktop app's Tauri command uses:
    /// load from a file, auto-detect the source page size, save to a file.
    #[test]
    fn impose_file_round_trips_through_disk() {
        let source = one_page_source(90.0 / 25.4 * 72.0, 55.0 / 25.4 * 72.0);
        let dir = std::env::temp_dir().join(format!("unikit-pdf-test-{}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let in_path = dir.join("in.pdf");
        let out_path = dir.join("out.pdf");
        source.clone().save(&in_path).unwrap();

        let mut settings = settings_4up();
        // page_width/height are overwritten by impose_file from the real
        // source file, so deliberately wrong values here must be ignored.
        settings.page_width_mm = 1.0;
        settings.page_height_mm = 1.0;

        let summary = impose_file(&in_path, &out_path, settings).unwrap();
        assert_eq!(summary.source_pages, 1);
        assert_eq!(summary.sheets_written, 1);

        let saved = Document::load(&out_path).unwrap();
        assert_eq!(saved.get_pages().len(), 1);

        let _ = std::fs::remove_dir_all(&dir);
    }
}
