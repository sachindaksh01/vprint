use super::*;

fn num_job() -> Job {
    Job {
        data: DataSpec { start: 98, count: 5, pad: 4, prefix: "A-".into(), ..Default::default() },
        front: vec![Field { text: "No. {number}".into(), w: 60.0, ..Default::default() }],
        ..Default::default()
    }
}

fn rec_of(pairs: &[(&str, &str)], seq: usize) -> Rec {
    let map = pairs.iter().map(|(k, v)| (pic::loose(k), (*v).to_string())).collect();
    Rec { row: Row { map, seq }, copy: 1, total: 10 }
}

fn tmp(name: &str) -> std::path::PathBuf {
    std::env::temp_dir().join(format!("vprint_vdp_{name}"))
}

fn page_bytes(doc: &Document) -> Vec<u8> {
    let mut v = Vec::new();
    let mut d = doc.clone();
    d.save_to(&mut v).unwrap();
    v
}

fn count(hay: &[u8], needle: &[u8]) -> usize {
    hay.windows(needle.len()).filter(|w| *w == needle).count()
}

#[test]
fn numbering_pads_prefixes_repeats_and_counts_down() {
    let d = DataSpec { start: 98, count: 3, pad: 4, prefix: "A-".into(), repeat: 2, ..Default::default() };
    let ds = Dataset::load(&d).unwrap();
    assert_eq!(ds.len(), 6);
    let v: Vec<String> = (0..6).map(|i| fill("{number}", &ds.get(i))).collect();
    assert_eq!(v, ["A-0098", "A-0098", "A-0099", "A-0099", "A-0100", "A-0100"]);
    // {n} is the padded core, {num} the raw number, {copy} tells a counterfoil from its original
    let r = ds.get(3);
    assert_eq!(fill("{n}/{num}/{seq}/{copy}/{total}", &r), "0099/99/2/2/6");
    // an end value with a smaller start counts down
    let down = DataSpec { start: 10, end: Some(4), step: 3, pad: 0, ..Default::default() };
    let ds = Dataset::load(&down).unwrap();
    let v: Vec<String> = (0..ds.len()).map(|i| fill("{n}", &ds.get(i))).collect();
    assert_eq!(v, ["10", "7", "4"]);
}

#[test]
fn placeholders_match_loosely_and_know_the_press_helpers() {
    let r = rec_of(&[("S. No", "7"), ("Name", "ravi kumar"), ("City", ""), ("Amount", "1234567.5")], 120);
    assert_eq!(fill("{sno}-{S.No}", &r), "7-7");
    assert_eq!(fill("{Name|upper} / {name|title}", &r), "RAVI KUMAR / Ravi Kumar");
    assert_eq!(fill("{City|-}{Missing}", &r), "-");
    assert_eq!(fill("{{literal}} {Name}", &r), "{literal} ravi kumar");
    assert_eq!(fill("{book:50}/{leaf:50}", &r), "3/20");
    assert_eq!(fill("{Amount|money}", &r), "12,34,567.5");
    assert_eq!(fill("{Amount|inr}", &r), "₹ 12,34,567.5");
    assert_eq!(fill("{date:yyyy}", &r).len(), 4);
    assert_eq!(fill("{total} of", &r), "10 of");
    assert_eq!(fill("no braces", &r), "no braces");
    assert_eq!(fill("{unclosed", &r), "{unclosed");
}

#[test]
fn data_files_survive_bom_semicolons_and_old_encodings() {
    // Excel "CSV UTF-8": BOM + semicolons + a blank line + an empty header
    let p = tmp("bom.csv");
    std::fs::write(&p, "\u{feff}Name;City;\n\nAsha;Pune;x\nRavi;;y\n").unwrap();
    let (cols, rows, sheets) = data_columns(p.to_str().unwrap(), "").unwrap();
    assert_eq!((cols.as_slice(), rows, sheets.len()), (["Name".to_string(), "City".to_string(), "col3".to_string()].as_slice(), 2, 0));
    let ds = Dataset::load(&DataSpec { kind: "csv".into(), path: p.to_string_lossy().into(), ..Default::default() }).unwrap();
    assert_eq!(fill("{Name} / {city} / {seq}", &ds.get(0)), "Asha / Pune / 1");
    assert_eq!(fill("{City|none}", &ds.get(1)), "none");
    // Windows-1252 (a name with é) is read, not rejected
    let p = tmp("cp1252.csv");
    std::fs::write(&p, b"Name\nRen\xe9\n").unwrap();
    let ds = Dataset::load(&DataSpec { kind: "csv".into(), path: p.to_string_lossy().into(), ..Default::default() }).unwrap();
    assert_eq!(fill("{Name}", &ds.get(0)), "René");
}

#[test]
fn random_codes_are_unique_grouped_and_repeatable() {
    let d = DataSpec { kind: "random".into(), count: 500, code_len: 8, group: 4, seed: 7, prefix: "V-".into(), ..Default::default() };
    let a = Dataset::load(&d).unwrap();
    let codes: Vec<String> = (0..a.len()).map(|i| fill("{number}", &a.get(i))).collect();
    let set: HashSet<&String> = codes.iter().collect();
    assert_eq!(set.len(), 500);
    assert!(codes[0].starts_with("V-") && codes[0].len() == 2 + 9, "{}", codes[0]);
    let again = Dataset::load(&d).unwrap();
    assert_eq!(fill("{code}", &again.get(3)), fill("{code}", &a.get(3)));
    assert!(Dataset::load(&DataSpec { kind: "random".into(), count: 1000, code_len: 3, charset: "digits".into(), ..Default::default() }).is_err());
}

#[test]
fn pick_list_and_range_choose_the_records() {
    let mut j = num_job();
    j.data.count = 200;
    j.pick = "1-3, 10, 198-".into();
    assert_eq!(selected(&j, 200), [0, 1, 2, 9, 197, 198, 199]);
    j.pick.clear();
    j.record_from = 101;
    j.record_to = 103;
    assert_eq!(selected(&j, 200), [100, 101, 102]);
}

#[test]
fn one_page_per_record_two_when_duplex_and_range_limits() {
    let (doc, n, rep) = build(&num_job(), None).unwrap();
    assert_eq!((doc.get_pages().len(), n), (5, 5));
    assert!(rep.clean(), "{rep:?}");
    let mut j = num_job();
    j.duplex = true;
    j.back = vec![Field { text: "terms".into(), ..Default::default() }];
    j.record_from = 2;
    j.record_to = 3;
    let (doc, n, _) = build(&j, None).unwrap();
    assert_eq!((doc.get_pages().len(), n), (4, 2));
    // duplex with nothing for the back prints one side only
    j.back.clear();
    let (doc, _, _) = build(&j, None).unwrap();
    assert_eq!(doc.get_pages().len(), 2);
}

#[test]
fn black_is_k_only_and_cmyk_is_real() {
    assert!(matches!(parse_color("#000000"), Col::Gray(g) if g == 0.0));
    assert!(matches!(parse_color("#111111"), Col::Gray(g) if g == 0.0));
    assert!(matches!(parse_color("#808080"), Col::Gray(g) if (g - 0.502).abs() < 0.01));
    assert!(matches!(parse_color("0,100,100,0"), Col::Cmyk(c, m, y, k) if c == 0.0 && m == 1.0 && y == 1.0 && k == 0.0));
    assert!(matches!(parse_color("#ff0000"), Col::Rgb(..)));
    let (doc, _, _) = build(&num_job(), Some(0)).unwrap();
    let bytes = page_bytes(&doc);
    assert_eq!(count(&bytes, b" rg"), 0, "black text must not be four-colour RGB");
}

#[test]
fn text_stays_its_size_shrinks_only_when_too_wide_and_reports() {
    let f = Face::Std("Helvetica");
    let l = layout_text("Hello", &f, 14.0, 6.0, 100.0, 20.0, "shrink", 1.2);
    assert!(l.fits && (l.size - 14.0).abs() < 1e-9);
    let l = layout_text("A very long name that cannot fit", &f, 14.0, 6.0, 40.0, 20.0, "shrink", 1.2);
    assert!(l.size < 14.0 && l.size >= 6.0 && l.widths[0] <= 40.5 || !l.fits);
    let l = layout_text("one two three four five six seven", &f, 12.0, 6.0, 60.0, 60.0, "wrap", 1.2);
    assert!(l.lines.len() > 1 && l.fits, "{:?}", l.lines);
    let l = layout_text("A very long name that cannot fit", &f, 14.0, 6.0, 40.0, 20.0, "none", 1.2);
    assert!(!l.fits && (l.size - 14.0).abs() < 1e-9);
    // the box decides when nothing is said: tall boxes wrap from the top, one-line boxes shrink, centred
    let mut fld = Field { size: 12.0, ..Default::default() };
    assert_eq!(text_mode(&fld, 12.0, 40.0, 1.2), ("wrap".to_string(), "middle".to_string()));
    fld.valign.clear();
    assert_eq!(text_mode(&fld, 12.0, 40.0, 1.2), ("wrap".to_string(), "top".to_string()));
    assert_eq!(text_mode(&fld, 12.0, 10.0, 1.2), ("shrink".to_string(), "middle".to_string()));

    let mut j = num_job();
    j.front[0] = Field { text: "A very long name that cannot fit".into(), w: 20.0, h: 6.0, size: 14.0, fit: "shrink".into(), min_size: 6.0, ..Default::default() };
    let (_, _, rep) = build(&j, Some(0)).unwrap();
    assert!(rep.shrunk == 1 && rep.overflow == 1, "{rep:?}");
    assert_eq!(rep.shrunk_samples[0].from, 14.0);
    assert!(rep.shrunk_samples[0].to < 14.0);
}

#[test]
fn every_barcode_symbology_and_its_checks() {
    for (sym, v) in [("code128", "AB-123"), ("code39", "abc 123"), ("code93", "ABC123"), ("i2of5", "12345"), ("ean13", "590123412345"), ("ean13", "5901234123457"), ("ean8", "9638507"), ("upca", "03600029145"), ("isbn", "978316148410"), ("codabar", "A1234B")] {
        let m = barcode_modules(sym, v).unwrap_or_else(|e| panic!("{sym} {v}: {e}"));
        assert!(m.len() > 20 && m.contains(&1), "{sym}");
    }
    assert!(barcode_modules("ean13", "123").is_err());
    assert!(barcode_modules("i2of5", "12a").is_err());
    assert!(barcode_modules("code39", "a_b").is_err());
    assert!(barcode_modules("code128", "ÄÖ€").is_err());
    let mut j = num_job();
    j.front = vec![
        Field { kind: "qr".into(), text: "{number}".into(), w: 20.0, h: 20.0, ..Default::default() },
        Field { kind: "barcode".into(), text: "{number}".into(), y: 40.0, w: 50.0, h: 15.0, ..Default::default() },
        Field { kind: "barcode".into(), text: "ÄÖ€".into(), y: 60.0, ..Default::default() },
        Field { kind: "barcode".into(), text: "{num}".into(), symbology: "ean13".into(), y: 70.0, ..Default::default() },
    ];
    let (mut doc, _, rep) = build(&j, Some(0)).unwrap();
    assert_eq!(rep.bad_codes, 2, "{rep:?}");
    assert_eq!(rep.bad_code_samples[1].why, "EAN-13 needs 12 or 13 digits");
    let out = tmp("codes.pdf");
    doc.save(&out).unwrap();
    assert_eq!(Source::load(&out).unwrap().page_count(), 1);
    // the pre-flight finds the same two without writing a PDF
    let (n, c) = check(&j).unwrap();
    assert_eq!((n, c.bad_codes), (5, 10));
}

#[test]
fn duplicate_codes_are_reported_per_field() {
    let p = tmp("dupes.csv");
    std::fs::write(&p, "Roll,Name\n101,A\n102,B\n101,C\n").unwrap();
    let mut j = num_job();
    j.data = DataSpec { kind: "csv".into(), path: p.to_string_lossy().into(), ..Default::default() };
    j.front = vec![Field { kind: "barcode".into(), name: "Roll code".into(), text: "{Roll}".into(), ..Default::default() }, Field { text: "{Name}".into(), ..Default::default() }];
    let (_, rep) = check(&j).unwrap();
    assert_eq!(rep.duplicates["Roll code"].values, 1);
    assert_eq!(rep.duplicates["Roll code"].samples, ["101"]);
    assert!(rep.duplicates.get("Name").is_none());
}

#[test]
fn hindi_and_rupee_are_shaped_and_embedded() {
    if !font::index().iter().any(|e| e.family == "nirmala ui") {
        eprintln!("(no Nirmala UI on this machine — skipped)");
        return;
    }
    let mut j = num_job();
    j.front = vec![Field { text: "राजेश कुमार  ₹ 1,200".into(), w: 90.0, h: 12.0, size: 16.0, bold: true, ..Default::default() }];
    let (mut doc, _, rep) = build(&j, Some(0)).unwrap();
    assert!(rep.clean(), "{rep:?}");
    let bytes = page_bytes(&doc);
    assert!(count(&bytes, b"/FontFile2") == 1, "one embedded face");
    assert!(count(&bytes, b"/Identity-H") >= 1);
    let out = tmp("hindi.pdf");
    doc.save(&out).unwrap();
    assert_eq!(Source::load(&out).unwrap().page_count(), 1);
    let Face::Ttf(t, _) = font::resolve("Helvetica", false, false, "क्षि") else { panic!("Indic text needs a real face") };
    let s = font::shape(&t, "क्षि");
    assert!(s.glyphs.len() < 4, "a conjunct is fewer glyphs than letters: {}", s.glyphs.len());
}

#[test]
fn photos_are_found_by_name_cropped_and_missing_ones_reported() {
    let dir = tmp("photos");
    let _ = std::fs::remove_dir_all(&dir);
    std::fs::create_dir_all(&dir).unwrap();
    let img = image::RgbImage::from_fn(60, 40, |x, y| image::Rgb([(x * 4) as u8, (y * 6) as u8, 90]));
    img.save(dir.join("Roll-101.png")).unwrap();
    img.save(dir.join("101.png")).unwrap();
    img.save(dir.join("102.jpg")).unwrap();
    assert_eq!(photo_count(dir.to_str().unwrap()), 3);
    assert!(pic::find_image("ROLL101", dir.to_str().unwrap()).is_some());
    assert!(pic::find_image("102.JPG", dir.to_str().unwrap()).is_some());
    assert!(pic::find_image("103", dir.to_str().unwrap()).is_none());

    let p = tmp("photos.csv");
    std::fs::write(&p, "Roll\n101\n102\n103\n").unwrap();
    let mut j = num_job();
    j.image_dir = dir.to_string_lossy().into();
    j.data = DataSpec { kind: "csv".into(), path: p.to_string_lossy().into(), ..Default::default() };
    j.front = vec![
        Field { kind: "image".into(), text: "{Roll}".into(), w: 30.0, h: 30.0, fit: "cover".into(), shape: "circle".into(), ..Default::default() },
        Field { kind: "image".into(), text: "{Roll}".into(), x: 50.0, w: 30.0, h: 20.0, ..Default::default() },
    ];
    let (doc, n, rep) = build(&j, None).unwrap();
    assert_eq!(n, 3);
    assert_eq!(rep.missing_images, 2, "record 3 has no photo in either field: {rep:?}");
    assert_eq!(rep.missing_samples[0].record, 3);
    let bytes = page_bytes(&doc);
    assert!(count(&bytes, b"/DCTDecode") >= 1 || count(&bytes, b"/Subtype /Image") + count(&bytes, b"/Subtype/Image") >= 2);
    let (_, c) = check(&j).unwrap();
    assert_eq!(c.missing_images, 2);
}

#[test]
fn several_records_to_a_sheet_with_a_mirrored_back() {
    let mut j = num_job();
    j.data.count = 25;
    j.page_w_mm = 90.0;
    j.page_h_mm = 55.0;
    j.sheet = SheetSpec { on: true, w_mm: 210.0, h_mm: 297.0, margin_mm: 10.0, ..Default::default() };
    let (cols, rows, _, _) = grid(&j.sheet, mm_to_pt(90.0), mm_to_pt(55.0));
    assert_eq!((cols, rows), (2, 5));
    let (doc, n, _) = build(&j, None).unwrap();
    assert_eq!((n, doc.get_pages().len()), (25, 3), "25 cards, 10 to a sheet");
    j.duplex = true;
    j.back = vec![Field { text: "back".into(), ..Default::default() }];
    let (doc, _, _) = build(&j, None).unwrap();
    assert_eq!(doc.get_pages().len(), 6, "front sheet then back sheet");
    // the preview shows the whole sheet a record is on
    let (doc, n, _) = build(&j, Some(13)).unwrap();
    assert_eq!((n, doc.get_pages().len()), (10, 2));
}

#[test]
fn a_turned_field_reads_upward_and_stays_in_its_box() {
    let mut j = num_job();
    j.front = vec![Field { text: "SPINE".into(), rotate: 90, w: 8.0, h: 40.0, ..Default::default() }];
    let (doc, _, rep) = build(&j, Some(0)).unwrap();
    assert!(rep.clean(), "{rep:?}");
    let page = *doc.get_pages().values().next().unwrap();
    let content = doc.get_and_decode_page_content(page).unwrap();
    let cm = content.operations.iter().find(|o| o.operator == "cm").unwrap();
    let v: Vec<f32> = cm.operands.iter().filter_map(|o| o.as_float().ok()).collect();
    assert!((v[0] - 0.0).abs() < 1e-4 && (v[1] - 1.0).abs() < 1e-4, "x axis points up for 90: {v:?}");
}

/// `VDP_OUT=<folder> cargo test -p unikit-pdf vdp_visual -- --ignored` writes demo PDFs to look at.
#[test]
#[ignore = "writes demo PDFs for a visual check"]
fn vdp_visual() {
    let out = std::path::PathBuf::from(std::env::var("VDP_OUT").unwrap_or_else(|_| std::env::temp_dir().to_string_lossy().into()));
    let dir = tmp("visual_photos");
    std::fs::create_dir_all(&dir).unwrap();
    image::RgbImage::from_fn(300, 400, |x, y| image::Rgb([(x / 2) as u8, (y / 3) as u8, 140])).save(dir.join("101.png")).unwrap();
    let csv = tmp("visual.csv");
    std::fs::write(&csv, "Roll;Name;Class;Fee\n101;राजेश कुमार शर्मा;10-A;12500\n102;Ananya Venkataraman-Subramaniam;9-B;8000\n").unwrap();
    let f = |kind: &str, text: &str, x: f64, y: f64, w: f64, h: f64| Field { kind: kind.into(), text: text.into(), x, y, w, h, ..Default::default() };
    let job = Job {
        page_w_mm: 90.0,
        page_h_mm: 55.0,
        image_dir: dir.to_string_lossy().into(),
        data: DataSpec { kind: "csv".into(), path: csv.to_string_lossy().into(), ..Default::default() },
        front: vec![
            Field { size: 12.0, bold: true, fit: "shrink".into(), ..f("text", "{Name|upper}", 24.0, 4.0, 62.0, 8.0) },
            Field { size: 9.0, ..f("text", "Class {Class}  ·  Fee {Fee|inr}", 24.0, 13.0, 62.0, 6.0) },
            Field { fit: "cover".into(), shape: "circle".into(), ..f("image", "{Roll}", 4.0, 4.0, 18.0, 22.0) },
            f("qr", "https://school.example/{Roll}", 66.0, 30.0, 20.0, 20.0),
            f("barcode", "{Roll}", 4.0, 32.0, 50.0, 16.0),
            Field { rotate: 90, size: 7.0, align: "center".into(), ..f("text", "VALID 2026", 58.0, 22.0, 5.0, 26.0) },
            Field { size: 8.0, valign: "top".into(), fit: "wrap".into(), ..f("text", "Address: 12, Nehru Road, Opp. Central Library, Pune 411001", 24.0, 20.0, 40.0, 10.0) },
        ],
        sheet: SheetSpec { on: true, w_mm: 210.0, h_mm: 148.0, margin_mm: 6.0, gap_x_mm: 4.0, gap_y_mm: 4.0, ..Default::default() },
        ..Default::default()
    };
    let (mut doc, _, rep) = build(&job, None).unwrap();
    eprintln!("{rep:#?}");
    doc.save(out.join("vdp_demo_sheet.pdf")).unwrap();
}

#[test]
fn the_panel_json_reads_into_a_job() {
    // exactly what the desktop panel sends (VDP_DEFAULT + one field of each kind)
    let j: Job = serde_json::from_str(
        r##"{"pageWMm":148,"pageHMm":105,"template":"","duplex":false,
        "data":{"kind":"number","start":1,"step":1,"count":100,"end":null,"pad":4,"repeat":1,"prefix":"","suffix":"","path":"","sheet":"","addSeq":true,"seqPad":0,"codeLen":8,"charset":"safe","group":4,"seed":1},
        "front":[{"kind":"image","name":"Photo","x":10,"y":10,"w":25,"h":30,"text":"{photo}","font":"Helvetica","bold":false,"italic":false,"underline":false,"size":14,"align":"left","valign":"middle","fit":"cover","minSize":6,"lineheight":1.2,"rotate":0,"color":"#000000","level":"M","textBelow":true,"symbology":"code128","shape":"circle","keepProportion":true,"locked":false,"manualSize":false}],
        "back":[],"recordFrom":1,"recordTo":0,"pick":"","imageDir":"","imageDpi":300,
        "sheet":{"on":true,"wMm":210,"hMm":297,"cols":0,"rows":0,"marginMm":8,"gapXMm":0,"gapYMm":0,"marks":true}}"##,
    )
    .unwrap();
    assert_eq!((j.front[0].shape.as_str(), j.data.end, j.sheet.on, j.sheet.margin_mm), ("circle", None, true, 8.0));
    assert_eq!(j.front[0].fit, "cover");
}
