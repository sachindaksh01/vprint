//! Manual smoke test: build a small source PDF with a distinct shape per
//! page, impose it 2x2 (business-card size on A4), and save the result so
//! it can be opened/rendered and checked by eye.
//!
//! Run: `cargo run -p unikit-pdf --example nup_demo -- <output.pdf>`
#![allow(clippy::expect_used)] // a throwaway demo binary, not library code

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object};
use unikit_pdf::impose::render::impose_document;
use unikit_pdf::impose::{NUpSettings, Placement, ScaleMode};

fn mm_to_pt(mm: f64) -> f64 {
    mm / 25.4 * 72.0
}

/// A 3-page source (90x55mm card size): a red square, a blue circle-ish
/// octagon, and a diagonal line, so each page is visually distinct in the
/// rendered output.
fn sample_source() -> Document {
    let w = mm_to_pt(90.0);
    let h = mm_to_pt(55.0);
    let mut doc = Document::with_version("1.5");
    let pages_id = doc.new_object_id();

    let page_contents: Vec<Vec<Operation>> = vec![
        vec![
            Operation::new("1 0 0 rg", vec![]),
            Operation::new("re", vec![10.into(), 10.into(), 60.into(), 40.into()]),
            Operation::new("f", vec![]),
        ],
        vec![
            Operation::new("0 0 1 rg", vec![]),
            Operation::new("re", vec![20.into(), 5.into(), 50.into(), 45.into()]),
            Operation::new("f", vec![]),
        ],
        vec![
            Operation::new("0 1 0 RG", vec![]),
            Operation::new("4 w", vec![]),
            Operation::new("m", vec![5.into(), 5.into()]),
            Operation::new("l", vec![(w - 5.0).into(), (h - 5.0).into()]),
            Operation::new("S", vec![]),
        ],
    ];

    let mut kids = Vec::new();
    for ops in page_contents {
        let content_id = doc.add_object(lopdf::Stream::new(
            Dictionary::new(),
            Content { operations: ops }
                .encode()
                .expect("encode content"),
        ));
        let mut page_dict = Dictionary::new();
        page_dict.set("Type", Object::Name(b"Page".to_vec()));
        page_dict.set("Parent", Object::Reference(pages_id));
        page_dict.set(
            "MediaBox",
            Object::Array(vec![0.0.into(), 0.0.into(), w.into(), h.into()]),
        );
        page_dict.set("Resources", Object::Dictionary(Dictionary::new()));
        page_dict.set("Contents", Object::Reference(content_id));
        let page_id = doc.add_object(Object::Dictionary(page_dict));
        kids.push(Object::Reference(page_id));
    }

    let mut pages_dict = Dictionary::new();
    pages_dict.set("Type", Object::Name(b"Pages".to_vec()));
    pages_dict.set("Count", Object::Integer(kids.len() as i64));
    pages_dict.set("Kids", Object::Array(kids));
    doc.objects.insert(pages_id, Object::Dictionary(pages_dict));

    let mut catalog = Dictionary::new();
    catalog.set("Type", Object::Name(b"Catalog".to_vec()));
    catalog.set("Pages", Object::Reference(pages_id));
    let catalog_id = doc.add_object(Object::Dictionary(catalog));
    doc.trailer.set("Root", Object::Reference(catalog_id));
    doc
}

fn main() {
    let out_path = std::env::args()
        .nth(1)
        .unwrap_or_else(|| "nup_demo_output.pdf".to_string());

    let source = sample_source();
    let settings = NUpSettings {
        sheet_width_mm: 210.0,
        sheet_height_mm: 297.0,
        rows: 4,
        columns: 2,
        gap_mm: 3.0,
        row_gap_mm: 3.0,
        margin_top_mm: 12.0,
        margin_bottom_mm: 12.0,
        margin_left_mm: 12.0,
        margin_right_mm: 12.0,
        scale_mode: ScaleMode::FitToCell,
        placement: Placement::Center,
        page_width_mm: 90.0,
        page_height_mm: 55.0,
        ..Default::default()
    };

    let (mut doc, summary) = impose_document(&source, &settings).expect("impose");
    doc.save(&out_path).expect("save output pdf");
    println!(
        "wrote {out_path}: {} source page(s) -> {} sheet(s), cell {:.1}x{:.1}mm",
        summary.source_pages, summary.sheets_written, summary.cell_width_mm, summary.cell_height_mm
    );
}
