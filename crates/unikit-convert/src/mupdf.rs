//! MuPDF's `mutool` (installed by the user, like Ghostscript). Used where it is the better
//! engine: SVG with text as real paths (`mutool draw -F svg -O text=path`), and as a second,
//! independent renderer for comparisons.

use std::ffi::OsString;
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

use serde::Serialize;

use crate::{Error, Result};

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Mutool {
    pub exe: PathBuf,
    pub version: String,
    /// true: `exe` is a Python with the PyMuPDF package (the same MuPDF engine), used when
    /// `mutool` itself is not installed.
    pub python: bool,
}

const PY_SVG: &str = "import sys, pymupdf\nsrc, pat, sel = sys.argv[1], sys.argv[2], sys.argv[3]\nd = pymupdf.open(src)\npages = [int(x) for x in sel.split(',') if x.strip()] or range(1, len(d) + 1)\nfor n in pages:\n    open(pat.replace('%d', str(n)), 'w', encoding='utf-8').write(d[n - 1].get_svg_image(text_as_path=True))\n";

fn command(exe: &Path) -> Command {
    let mut c = Command::new(exe);
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        c.creation_flags(0x0800_0000);
    }
    c
}

fn version_of(exe: &Path) -> Option<String> {
    let out = command(exe).arg("-v").stdin(Stdio::null()).output().ok()?;
    let text = format!(
        "{}{}",
        String::from_utf8_lossy(&out.stdout),
        String::from_utf8_lossy(&out.stderr)
    );
    // "mutool version 1.26.3"
    let v = text
        .split_whitespace()
        .skip_while(|w| *w != "version")
        .nth(1)?
        .to_string();
    v.chars().next().filter(|c| c.is_ascii_digit()).map(|_| v)
}

pub fn find(custom: Option<&Path>) -> Result<Mutool> {
    let mut list: Vec<PathBuf> = custom.map(|p| vec![p.to_path_buf()]).unwrap_or_default();
    if let Ok(p) = std::env::var("VPRINT_MUTOOL") {
        list.push(PathBuf::from(p));
    }
    #[cfg(windows)]
    {
        for root in [
            "C:/Program Files",
            "C:/Program Files (x86)",
            "C:/Tools",
            "E:/Software/Tools",
        ] {
            if let Ok(rd) = std::fs::read_dir(root) {
                for e in rd.flatten() {
                    let n = e.file_name().to_string_lossy().to_lowercase();
                    if n.starts_with("mupdf") {
                        list.push(e.path().join("mutool.exe"));
                    }
                }
            }
        }
        list.push(PathBuf::from("mutool.exe"));
    }
    list.push(PathBuf::from("mutool"));
    for exe in list {
        if let Some(version) = version_of(&exe) {
            return Ok(Mutool {
                exe,
                version,
                python: false,
            });
        }
    }
    // PyMuPDF (same engine) when mutool is missing
    for py in ["python", "python3", "py"] {
        let out = command(Path::new(py))
            .args(["-I", "-c", "import pymupdf; print(pymupdf.mupdf_version)"])
            .stdin(Stdio::null())
            .output();
        if let Ok(o) = out {
            let v = String::from_utf8_lossy(&o.stdout).trim().to_string();
            if o.status.success() && v.chars().next().is_some_and(|c| c.is_ascii_digit()) {
                return Ok(Mutool {
                    exe: PathBuf::from(py),
                    version: format!("{v} (PyMuPDF)"),
                    python: true,
                });
            }
        }
    }
    Err(Error::Msg("MuPDF (mutool) was not found. SVG export needs it: install MuPDF (mupdf.com) or set its path in Curves settings.".into()))
}

impl Mutool {
    pub fn run(&self, args: &[OsString]) -> Result<String> {
        let out = command(&self.exe)
            .args(args)
            .stdin(Stdio::null())
            .output()
            .map_err(|e| Error::Msg(format!("could not start mutool: {e}")))?;
        let msg = format!(
            "{}{}",
            String::from_utf8_lossy(&out.stdout),
            String::from_utf8_lossy(&out.stderr)
        );
        if !out.status.success() {
            return Err(Error::Msg(format!(
                "mutool failed: {}",
                msg.lines().rev().take(4).collect::<Vec<_>>().join(" | ")
            )));
        }
        Ok(msg)
    }

    /// One SVG per page, text drawn as paths. `pattern` contains `%d` for the page number.
    pub fn svg(&self, src: &Path, pattern: &Path, pages: &str) -> Result<String> {
        if self.python {
            let args: Vec<OsString> = vec![
                "-I".into(),
                "-c".into(),
                PY_SVG.into(),
                src.as_os_str().to_owned(),
                pattern.as_os_str().to_owned(),
                pages.into(),
            ];
            return self.run(&args);
        }
        let mut args: Vec<OsString> = vec![
            "draw".into(),
            "-F".into(),
            "svg".into(),
            "-O".into(),
            "text=path".into(),
            "-o".into(),
        ];
        args.push(pattern.as_os_str().to_owned());
        args.push(src.as_os_str().to_owned());
        if !pages.is_empty() {
            args.push(pages.into());
        }
        self.run(&args)
    }

    /// Renders pages to PNG at `dpi` (second renderer for cross-checks).
    pub fn png(&self, src: &Path, pattern: &Path, dpi: f64, pages: &str) -> Result<String> {
        let mut args: Vec<OsString> = vec![
            "draw".into(),
            "-r".into(),
            format!("{dpi}").into(),
            "-o".into(),
        ];
        args.push(pattern.as_os_str().to_owned());
        args.push(src.as_os_str().to_owned());
        if !pages.is_empty() {
            args.push(pages.into());
        }
        self.run(&args)
    }
}
