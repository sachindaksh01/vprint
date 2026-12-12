//! In-app update: downloads the new setup from this project's GitHub releases, checks its
//! SHA-256 against the `.sha256` file published beside it, then starts it and closes Vprint.
//! Only release files of the Vprint repository are accepted.

use std::io::{Read, Write};
use std::path::{Path, PathBuf};

use serde::Serialize;
use sha2::{Digest, Sha256};
use tauri::{AppHandle, Emitter};

/// The project's release downloads; the old repository name (unikit) still forwards here.
const RELEASES: [&str; 2] = [
    "https://github.com/sachindaksh01/vprint/releases/download/",
    "https://github.com/sachindaksh01/unikit/releases/download/",
];

fn folder() -> PathBuf {
    std::env::temp_dir().join("vprint-update")
}

fn allowed(url: &str) -> Result<(), String> {
    if RELEASES.iter().any(|r| url.starts_with(r)) && !url.contains("..") {
        Ok(())
    } else {
        Err("Updates are only downloaded from Vprint's own GitHub releases.".into())
    }
}

#[derive(Serialize, Clone)]
struct Progress {
    done: u64,
    total: u64,
}

fn get(url: &str) -> Result<ureq::http::Response<ureq::Body>, String> {
    ureq::get(url)
        .header("User-Agent", "Vprint-updater")
        .call()
        .map_err(|e| format!("Download failed: {e}"))
}

fn fetch_sha(url: &str) -> Result<String, String> {
    let text = get(url)?
        .into_body()
        .read_to_string()
        .map_err(|e| format!("Could not read the checksum: {e}"))?;
    // "abc123…  file.exe" or just the hash
    let hash = text.split_whitespace().next().unwrap_or("").to_ascii_lowercase();
    if hash.len() == 64 && hash.chars().all(|c| c.is_ascii_hexdigit()) {
        Ok(hash)
    } else {
        Err("The published checksum is not readable.".into())
    }
}

fn download(app: &AppHandle, url: &str, sha_url: Option<&str>, name: &str) -> Result<PathBuf, String> {
    allowed(url)?;
    if let Some(s) = sha_url {
        allowed(s)?;
    }
    let safe: String = name
        .chars()
        .map(|c| if c.is_ascii_alphanumeric() || "._-".contains(c) { c } else { '_' })
        .collect();
    let lower = safe.to_ascii_lowercase();
    if !(lower.ends_with(".exe") || lower.ends_with(".msi")) {
        return Err("The update is not a Windows setup file.".into());
    }
    let expected = sha_url.map(fetch_sha).transpose()?;
    let dir = folder();
    std::fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    let path = dir.join(&safe);
    let part = dir.join(format!("{safe}.part"));

    let resp = get(url)?;
    let total = resp
        .headers()
        .get("content-length")
        .and_then(|v| v.to_str().ok())
        .and_then(|v| v.parse::<u64>().ok())
        .unwrap_or(0);
    let mut reader = resp.into_body().into_with_config().limit(1 << 31).reader();
    let mut file = std::fs::File::create(&part).map_err(|e| e.to_string())?;
    let mut hasher = Sha256::new();
    let mut buf = vec![0u8; 1 << 16];
    let mut done = 0u64;
    let mut last = 0u64;
    loop {
        let n = reader.read(&mut buf).map_err(|e| format!("Download failed: {e}"))?;
        if n == 0 {
            break;
        }
        file.write_all(&buf[..n]).map_err(|e| e.to_string())?;
        hasher.update(&buf[..n]);
        done += n as u64;
        if done - last > 256 * 1024 || done == total {
            last = done;
            let _ = app.emit("update-progress", Progress { done, total });
        }
    }
    file.flush().map_err(|e| e.to_string())?;
    drop(file);
    let got = format!("{:x}", hasher.finalize());
    if let Some(want) = expected {
        if got != want {
            let _ = std::fs::remove_file(&part);
            return Err("The downloaded file does not match the published checksum, so it was not used. Try again.".into());
        }
    }
    let _ = std::fs::remove_file(&path);
    std::fs::rename(&part, &path).map_err(|e| e.to_string())?;
    let _ = app.emit("update-progress", Progress { done, total: done });
    Ok(path)
}

/// Downloads the setup file; returns where it was saved.
#[tauri::command]
pub async fn update_download(app: AppHandle, url: String, sha_url: Option<String>, name: String) -> Result<String, String> {
    tauri::async_runtime::spawn_blocking(move || download(&app, &url, sha_url.as_deref(), &name))
        .await
        .map_err(|e| e.to_string())?
        .map(|p| p.to_string_lossy().into_owned())
}

/// Starts the downloaded setup and closes Vprint so the files can be replaced.
#[tauri::command]
pub fn update_install(app: AppHandle, path: String) -> Result<(), String> {
    let p = Path::new(&path);
    let dir = folder();
    if p.parent() != Some(dir.as_path()) || !p.is_file() {
        return Err("That is not a downloaded Vprint update.".into());
    }
    let msi = p.extension().is_some_and(|e| e.eq_ignore_ascii_case("msi"));
    let started = if msi {
        std::process::Command::new("msiexec").arg("/i").arg(p).spawn()
    } else {
        std::process::Command::new(p).spawn()
    };
    started.map_err(|e| format!("Could not start the setup: {e}"))?;
    app.exit(0);
    Ok(())
}
