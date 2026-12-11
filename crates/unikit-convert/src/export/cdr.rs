//! CDR through CorelDRAW itself (COM automation). No renamed files and no guessed CDR
//! writer: CorelDRAW opens the processed PDF, saves a real .cdr, opens that .cdr again, counts
//! pages and objects (text left, pictures) and exports each page to PNG for the comparison.
//!
//! A CorelDRAW that is already running is shared, never closed: only the documents this export
//! opened are closed. CorelDRAW is quit only when this export started it.

use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::atomic::Ordering;
use std::time::{Duration, Instant};

use serde::{Deserialize, Serialize};

use super::{Check, Ctx, Format, FormatResult, Spec, file};
use crate::{Error, Result};

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct CdrOpts {
    /// CorelDRAW file version to save (cdrVersion: 17 = X7, 18 = X8, 19 = 2017, 20 = 2018,
    /// 21 = 2019, 22 = 2020, 23 = 2021, 24 = 2022, 25 = 2023, 26 = 2024). 0 = CorelDRAW's own.
    pub version: u32,
    /// "pdf" (the processed PDF) or "eps".
    pub source: String,
    pub timeout_s: u64,
}

impl Default for CdrOpts {
    fn default() -> Self {
        CdrOpts {
            version: 0,
            source: "pdf".into(),
            timeout_s: 600,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct CorelInfo {
    pub prog_id: String,
    pub version: String,
    pub running: bool,
}

#[derive(Debug, Clone, Deserialize, Default)]
#[serde(rename_all = "camelCase", default)]
struct ScriptOut {
    ok: bool,
    error: String,
    version: String,
    started: bool,
    pages: usize,
    shapes: usize,
    text: usize,
    bitmaps: usize,
    pngs: Vec<String>,
    notes: Vec<String>,
}

fn powershell() -> Command {
    let mut c = Command::new("powershell.exe");
    c.args([
        "-NoProfile",
        "-NonInteractive",
        "-ExecutionPolicy",
        "Bypass",
    ]);
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        c.creation_flags(0x0800_0000);
    }
    c
}

/// Finds an installed CorelDRAW by its COM registration (newest first). Does not start it.
pub fn find() -> Option<CorelInfo> {
    let script = r#"
$ids = Get-ChildItem 'Registry::HKEY_CLASSES_ROOT' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -match '^CorelDRAW\.Application\.\d+$' } | ForEach-Object { $_.PSChildName } | Sort-Object { [int]($_ -replace '\D','') } -Descending
$run = @(Get-Process -Name CorelDRW -ErrorAction SilentlyContinue).Count -gt 0
if ($ids) { @{ progId = @($ids)[0]; version = (@($ids)[0] -replace '\D',''); running = $run } | ConvertTo-Json -Compress }
"#;
    let out = powershell()
        .args(["-Command", script])
        .stdin(Stdio::null())
        .output()
        .ok()?;
    serde_json::from_slice(String::from_utf8_lossy(&out.stdout).trim().as_bytes()).ok()
}

const SCRIPT: &str = r#"
param([string]$ProgId, [string]$Src, [string]$Out, [string]$PngDir, [int]$Ver, [double]$Dpi)
$ErrorActionPreference = 'Stop'
$r = @{ ok = $false; error = ''; version = ''; started = $false; pages = 0; shapes = 0; text = 0; bitmaps = 0; pngs = @(); notes = @() }
$app = $null; $doc = $null; $d2 = $null
try {
  $before = @(Get-Process -Name CorelDRW -ErrorAction SilentlyContinue).Count
  $app = New-Object -ComObject $ProgId
  $r.started = ($before -eq 0)
  $r.version = [string]$app.Version
  $doc = $app.OpenDocument($Src)
  if ($null -eq $doc) { throw "CorelDRAW could not open the file" }
  if ($Ver -gt 0) {
    $opt = $app.CreateStructSaveAsOptions()
    $opt.Version = $Ver
    $doc.SaveAs($Out, $opt)
  } else { $doc.SaveAs($Out) }
  $doc.Dirty = $false; $doc.Close(); $doc = $null
  if (-not (Test-Path $Out)) { throw "CorelDRAW reported no error but wrote no file" }
  # check: open the saved CDR again
  $d2 = $app.OpenDocument($Out)
  $d2.Unit = 1
  $r.pages = $d2.Pages.Count
  for ($i = 1; $i -le $d2.Pages.Count; $i++) {
    $p = $d2.Pages.Item($i)
    $all = $p.Shapes.FindShapes($null, 0, $true)
    $r.shapes += $all.Count
    $r.text += $p.Shapes.FindShapes($null, 6, $true).Count
    $r.bitmaps += $p.Shapes.FindShapes($null, 5, $true).Count
    if ($PngDir -ne '') {
      try {
        $p.Activate()
        $w = [int][math]::Round($p.SizeWidth * $Dpi); $h = [int][math]::Round($p.SizeHeight * $Dpi)
        $f = Join-Path $PngDir ("corel-p{0:D2}.png" -f $i)
        $ex = $d2.ExportBitmap($f, 802, 1, 4, $w, $h, $Dpi, $Dpi, 1, $false, $false, $false, $false, 0)
        $ex.Finish()
        $r.pngs += $f
      } catch { $r.notes += "Page ${i}: CorelDRAW could not export a PNG for checking ($($_.Exception.Message))" }
    }
  }
  $d2.Dirty = $false; $d2.Close(); $d2 = $null
  $r.ok = $true
} catch {
  $r.error = $_.Exception.Message
} finally {
  try { if ($doc) { $doc.Dirty = $false; $doc.Close() } } catch {}
  try { if ($d2) { $d2.Dirty = $false; $d2.Close() } } catch {}
  try { if ($app -and $r.started -and $app.Documents.Count -eq 0) { $app.Quit() } } catch {}
}
$r | ConvertTo-Json -Compress
"#;

pub fn export(ctx: &Ctx, spec: &Spec) -> Result<FormatResult> {
    let o = &spec.cdr;
    let info = find().ok_or_else(|| Error::Msg("CDR needs CorelDRAW installed on this computer (it writes the .cdr itself). CorelDRAW was not found.".into()))?;
    let mut res = FormatResult::default();
    let src: PathBuf = if o.source == "eps" {
        let eps = ctx.work.join("corel-src.eps");
        let mut args = vec![
            crate::gs::os("-sDEVICE=eps2write"),
            crate::gs::os("-dNoOutputFonts"),
            crate::gs::os("-dQUIET"),
        ];
        args.push(crate::gs::out_arg(&eps));
        args.push(ctx.processed.path.as_os_str().to_owned());
        ctx.gs.run(&args, &[ctx.work], ctx.cancel, &mut |_| {})?;
        eps
    } else {
        // CorelDRAW is handed a copy in the work folder (plain ASCII path)
        let p = ctx.work.join("corel-src.pdf");
        std::fs::copy(&ctx.processed.path, &p)?;
        p
    };
    if ctx.processed.log.mode == crate::process::Mode::Preserve
        || ctx.processed.log.mode == crate::process::Mode::Outline
    {
        res.notes.push("Tip: \"Corel compatibility\" mode removes the effects CorelDRAW imports badly before the CDR is made".into());
    }
    let out = ctx.out(".cdr");
    let tmp_out = ctx.work.join("corel-out.cdr");
    let png_dir = ctx.work.join("corel-png");
    std::fs::create_dir_all(&png_dir)?;
    let script = ctx.work.join("corel-save.ps1");
    std::fs::write(&script, SCRIPT)?;
    let mut child = powershell()
        .arg("-File")
        .arg(&script)
        .arg("-ProgId")
        .arg(&info.prog_id)
        .arg("-Src")
        .arg(&src)
        .arg("-Out")
        .arg(&tmp_out)
        .arg("-PngDir")
        .arg(if spec.compare {
            png_dir.as_os_str()
        } else {
            std::ffi::OsStr::new("")
        })
        .arg("-Ver")
        .arg(o.version.to_string())
        .arg("-Dpi")
        .arg(format!("{}", spec.compare_dpi))
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .map_err(|e| Error::Msg(format!("could not start PowerShell: {e}")))?;
    let start = Instant::now();
    loop {
        if child.try_wait().ok().flatten().is_some() {
            break;
        }
        if ctx.cancel.load(Ordering::Relaxed)
            || start.elapsed() > Duration::from_secs(o.timeout_s.max(30))
        {
            // stops our script only; CorelDRAW itself is left as it is
            let _ = child.kill();
            let _ = child.wait();
            if ctx.cancel.load(Ordering::Relaxed) {
                return Err(Error::Cancelled);
            }
            return Err(Error::Msg("CorelDRAW did not finish in time (a dialog may be open in CorelDRAW). It was left open; check it and try again.".into()));
        }
        std::thread::sleep(Duration::from_millis(200));
    }
    let output = child.wait_with_output().map_err(Error::Io)?;
    let text = String::from_utf8_lossy(&output.stdout).to_string();
    let json = text
        .lines()
        .rev()
        .find(|l| l.trim_start().starts_with('{'))
        .unwrap_or("");
    let r: ScriptOut = serde_json::from_str(json).map_err(|_| {
        Error::Msg(format!(
            "CorelDRAW automation gave no result: {}",
            String::from_utf8_lossy(&output.stderr)
                .lines()
                .take(3)
                .collect::<Vec<_>>()
                .join(" ")
        ))
    })?;
    if !r.ok {
        return Err(Error::Msg(format!("CorelDRAW: {}", r.error)));
    }
    std::fs::copy(&tmp_out, &out)?;
    res.files.push(file(
        Format::Cdr,
        out.clone(),
        format!(
            "CDR saved by CorelDRAW {} and opened again to check",
            r.version
        ),
    ));
    res.notes.extend(r.notes.clone());
    let want = ctx.analysis.page_count;
    res.checks.push(Check {
        name: "CorelDRAW opens the saved CDR".into(),
        pass: true,
        detail: format!("CorelDRAW {}", r.version),
    });
    res.checks.push(Check {
        name: "Page count".into(),
        pass: r.pages == want,
        detail: format!("{} in CDR, {} in PDF", r.pages, want),
    });
    res.checks.push(Check {
        name: "No live text left".into(),
        pass: r.text == 0,
        detail: format!("{} text object(s)", r.text),
    });
    res.checks.push(Check {
        name: "Objects".into(),
        pass: r.shapes > 0,
        detail: format!("{} object(s), {} picture(s)", r.shapes, r.bitmaps),
    });
    if r.started {
        res.notes
            .push("CorelDRAW was started for this export and closed again".into());
    } else {
        res.notes.push("The CorelDRAW that was already open was used; only the documents opened for this export were closed".into());
    }
    if spec.compare && !r.pngs.is_empty() {
        let list: Vec<PathBuf> = r
            .pngs
            .iter()
            .map(PathBuf::from)
            .filter(|p| p.exists())
            .collect();
        let dir = ctx.out_dir.join("compare");
        match crate::compare::compare(
            ctx.gs,
            ctx.original,
            crate::compare::Other::Png(&list),
            ctx.work,
            &dir,
            &format!("{}_cdr", ctx.stem),
            spec.compare_dpi,
            spec.compare_pages,
            ctx.cancel,
        ) {
            Ok(mut c) => {
                c.kind = "PDF → CDR (CorelDRAW reopened the CDR and exported it)".into();
                c.renderer = format!(
                    "Original by Ghostscript {}, CDR by CorelDRAW {} itself",
                    ctx.gs.version, r.version
                );
                res.comparisons.push(c);
            }
            Err(e) => res.problems.push(format!("Comparison failed: {e}")),
        }
    }
    let _ = Path::new(&tmp_out);
    Ok(res)
}
