//! Finding and running Ghostscript (GPL Ghostscript 10, installed by the user — Vprint does not
//! ship it). Every run is a separate process: it can be cancelled, it cannot take Vprint down,
//! and what it says about fonts is captured for the report.

use std::ffi::OsString;
use std::io::{BufRead, BufReader, Read};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::atomic::{AtomicBool, Ordering};

use serde::Serialize;

use crate::{Error, Result};

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Ghostscript {
    pub exe: PathBuf,
    pub version: String,
    /// `…/iccprofiles` next to `bin`, when present.
    pub icc_dir: Option<PathBuf>,
}

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RunLog {
    pub pages: usize,
    /// Fonts Ghostscript had to load from its own library or the system (= not embedded).
    pub substituted: Vec<String>,
    pub warnings: Vec<String>,
    pub errors: Vec<String>,
}

fn command(exe: &Path) -> Command {
    let mut c = Command::new(exe);
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        c.creation_flags(0x0800_0000); // CREATE_NO_WINDOW
    }
    c
}

fn version_of(exe: &Path) -> Option<String> {
    let out = command(exe).arg("--version").output().ok()?;
    let v = String::from_utf8_lossy(&out.stdout).trim().to_string();
    (!v.is_empty() && v.chars().next().is_some_and(|c| c.is_ascii_digit())).then_some(v)
}

fn candidates() -> Vec<PathBuf> {
    let mut out = Vec::new();
    if let Ok(p) = std::env::var("VPRINT_GS") {
        out.push(PathBuf::from(p));
    }
    #[cfg(windows)]
    {
        for root in ["C:/Program Files/gs", "C:/Program Files (x86)/gs"] {
            if let Ok(rd) = std::fs::read_dir(root) {
                let mut dirs: Vec<PathBuf> = rd.filter_map(|e| e.ok().map(|e| e.path())).collect();
                // newest version first: gs10.05.1 > gs10.04.0 > gs9.56.1
                dirs.sort_by_key(|d| {
                    let n = d
                        .file_name()
                        .map(|s| s.to_string_lossy().to_string())
                        .unwrap_or_default();
                    n.trim_start_matches("gs")
                        .split('.')
                        .map(|p| p.parse::<u32>().unwrap_or(0))
                        .collect::<Vec<_>>()
                });
                for d in dirs.into_iter().rev() {
                    out.push(d.join("bin/gswin64c.exe"));
                    out.push(d.join("bin/gswin32c.exe"));
                }
            }
        }
        out.push(PathBuf::from("gswin64c.exe"));
        out.push(PathBuf::from("gswin32c.exe"));
    }
    out.push(PathBuf::from("gs"));
    out
}

/// Finds Ghostscript: the given path, `VPRINT_GS`, Program Files, then PATH.
pub fn find(custom: Option<&Path>) -> Result<Ghostscript> {
    let mut tried = Vec::new();
    let list: Vec<PathBuf> = custom
        .map(|p| vec![p.to_path_buf()])
        .unwrap_or_default()
        .into_iter()
        .chain(candidates())
        .collect();
    for exe in list {
        if let Some(version) = version_of(&exe) {
            let major: u32 = version
                .split('.')
                .next()
                .and_then(|v| v.parse().ok())
                .unwrap_or(0);
            if major < 9 {
                tried.push(format!(
                    "{} is version {version}; 9.56 or newer is needed",
                    exe.display()
                ));
                continue;
            }
            let icc_dir = exe
                .parent()
                .and_then(|b| b.parent())
                .map(|r| r.join("iccprofiles"))
                .filter(|d| d.is_dir());
            return Ok(Ghostscript {
                exe,
                version,
                icc_dir,
            });
        }
        tried.push(exe.display().to_string());
    }
    Err(Error::NoGhostscript(format!(
        "looked for {}",
        tried.into_iter().take(4).collect::<Vec<_>>().join(", ")
    )))
}

impl Ghostscript {
    /// Runs Ghostscript with `-dNOPAUSE -dBATCH -dSAFER` plus `args`. `on_page` gets each page
    /// number as Ghostscript reaches it. A set `cancel` kills the process.
    pub fn run(
        &self,
        args: &[OsString],
        read_dirs: &[&Path],
        cancel: &AtomicBool,
        on_page: &mut dyn FnMut(usize),
    ) -> Result<RunLog> {
        let mut cmd = command(&self.exe);
        cmd.arg("-dNOPAUSE").arg("-dBATCH").arg("-dSAFER");
        for d in read_dirs {
            let mut a = OsString::from("--permit-file-read=");
            a.push(d.as_os_str());
            a.push("/");
            cmd.arg(a);
        }
        cmd.args(args)
            .stdin(Stdio::null())
            .stdout(Stdio::piped())
            .stderr(Stdio::piped());
        let mut child = cmd
            .spawn()
            .map_err(|e| Error::Gs(format!("could not start {}: {e}", self.exe.display())))?;
        let stderr = child.stderr.take();
        let err_thread = std::thread::spawn(move || {
            let mut s = String::new();
            if let Some(mut e) = stderr {
                let _ = e.read_to_string(&mut s);
            }
            s
        });
        let mut log = RunLog::default();
        let mut lines = Vec::new();
        if let Some(out) = child.stdout.take() {
            for line in BufReader::new(out).lines() {
                if cancel.load(Ordering::Relaxed) {
                    let _ = child.kill();
                    let _ = child.wait();
                    return Err(Error::Cancelled);
                }
                let Ok(line) = line else { break };
                if let Some(n) = line
                    .strip_prefix("Page ")
                    .and_then(|r| r.trim().parse::<usize>().ok())
                {
                    log.pages = log.pages.max(n);
                    on_page(n);
                }
                lines.push(line);
            }
        }
        let status = child.wait()?;
        let err = err_thread.join().unwrap_or_default();
        for l in lines.iter().map(|s| s.as_str()).chain(err.lines()) {
            let t = l.trim();
            if t.starts_with("Loading font")
                || t.starts_with("Loading CIDFont")
                || t.contains("substitut")
                || t.starts_with("Can't find")
            {
                if !log.substituted.iter().any(|s| s == t) {
                    log.substituted.push(t.to_string());
                }
            } else if t.contains("**** Error")
                || t.starts_with("Error:")
                || t.contains("Unrecoverable error")
            {
                log.errors.push(t.to_string());
            } else if t.contains("**** Warning") || t.starts_with("   **** ") {
                if log.warnings.len() < 50 && !log.warnings.iter().any(|s| s == t) {
                    log.warnings.push(t.to_string());
                }
            }
        }
        if !status.success() {
            let tail: Vec<&str> = err
                .lines()
                .chain(lines.iter().map(|s| s.as_str()))
                .filter(|l| !l.trim().is_empty())
                .rev()
                .take(6)
                .collect();
            return Err(Error::Gs(
                tail.into_iter().rev().collect::<Vec<_>>().join(" | "),
            ));
        }
        Ok(log)
    }
}

pub fn os(s: impl Into<OsString>) -> OsString {
    s.into()
}

/// `-sOutputFile=<path>` without shell quoting troubles.
pub fn out_arg(p: &Path) -> OsString {
    let mut a = OsString::from("-sOutputFile=");
    a.push(p.as_os_str());
    a
}
