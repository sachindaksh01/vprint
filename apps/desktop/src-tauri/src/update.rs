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
    ureq::get(url).header("User-Agent", "Vprint-updater").call().map_err(|e| match e {
        ureq::Error::StatusCode(404) => "This version is still being published on GitHub. Try again in a few minutes.".to_string(),
        e => format!("Download failed: {e}"),
    })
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

#[derive(Serialize)]
pub struct Latest {
    tag: String,
    date: String,
    notes: String,
    url: String,
    asset: Option<AssetInfo>,
}

#[derive(Serialize)]
struct AssetInfo {
    name: String,
    url: String,
    size: u64,
    sha: Option<String>,
}

const REPO_PAGE: &str = "https://github.com/sachindaksh01/vprint";

fn unescape(s: &str) -> String {
    s.replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", "\"").replace("&#39;", "'").replace("&amp;", "&")
}

/// Release notes from the first entry of the releases feed, as plain text.
fn notes_from_feed(feed: &str) -> (String, String) {
    let Some(entry) = feed.split("<entry>").nth(1) else { return (String::new(), String::new()) };
    let tag = |name: &str| -> String {
        let open = format!("<{name}");
        entry.split_once(&open).and_then(|(_, r)| r.split_once('>')).and_then(|(_, r)| r.split_once(&format!("</{name}>"))).map(|(t, _)| t.trim().to_string()).unwrap_or_default()
    };
    let html = unescape(&tag("content"));
    let mut text = String::new();
    let mut in_tag = false;
    let mut tagbuf = String::new();
    for c in html.chars() {
        match c {
            '<' => {
                in_tag = true;
                tagbuf.clear();
            }
            '>' if in_tag => {
                in_tag = false;
                let t = tagbuf.trim_start_matches('/').to_ascii_lowercase();
                if t.starts_with("li") && !tagbuf.starts_with('/') {
                    text.push_str("\n• ");
                } else if t.starts_with('p') || t.starts_with("br") || t.starts_with('h') || t.starts_with("/ul") || tagbuf.starts_with('/') && (t.starts_with("li") || t.starts_with("ul")) {
                    text.push('\n');
                }
            }
            _ if in_tag => tagbuf.push(c),
            _ => text.push(c),
        }
    }
    let notes = unescape(&text).lines().map(str::trim).filter(|l| !l.is_empty()).collect::<Vec<_>>().join("\n");
    (tag("updated"), notes)
}

/// The newest release, read from the public release pages (not the rate-limited API):
/// `releases/latest` forwards to `releases/tag/<tag>`.
fn latest() -> Result<Option<Latest>, String> {
    let agent: ureq::Agent = ureq::Agent::config_builder()
        .max_redirects(0)
        .max_redirects_will_error(false)
        .http_status_as_error(false)
        .user_agent("Vprint-updater")
        .build()
        .into();
    let r = agent.get(&format!("{REPO_PAGE}/releases/latest")).call().map_err(|e| format!("Could not reach GitHub: {e}"))?;
    let loc = r.headers().get("location").and_then(|v| v.to_str().ok()).unwrap_or("").to_string();
    let Some(tag) = loc.rsplit_once("/releases/tag/").map(|(_, t)| t.trim().to_string()).filter(|t| !t.is_empty() && !t.contains('/')) else {
        // no release yet: GitHub answers with the releases list instead of a tag
        return Ok(None);
    };
    let ver = tag.trim_start_matches(['v', 'V']);
    let name = format!("Vprint_{ver}_x64-setup.exe");
    let url = format!("{REPO_PAGE}/releases/download/{tag}/{name}");
    let sha_url = format!("{url}.sha256");
    let exists = |u: &str| -> Option<u64> {
        let r = ureq::head(u).header("User-Agent", "Vprint-updater").call().ok()?;
        Some(r.headers().get("content-length").and_then(|v| v.to_str().ok()).and_then(|v| v.parse().ok()).unwrap_or(0))
    };
    let size = exists(&url);
    let sha = exists(&sha_url).map(|_| sha_url);
    let (date, notes) = get(&format!("{REPO_PAGE}/releases.atom")).ok().and_then(|r| r.into_body().read_to_string().ok()).map(|f| notes_from_feed(&f)).unwrap_or_default();
    Ok(Some(Latest {
        date,
        notes,
        url: format!("{REPO_PAGE}/releases/tag/{tag}"),
        asset: size.map(|size| AssetInfo { name, url, size, sha }),
        tag,
    }))
}

/// Asks GitHub for the newest release of Vprint. None = nothing published yet.
#[tauri::command]
pub async fn update_latest() -> Result<Option<Latest>, String> {
    tauri::async_runtime::spawn_blocking(latest).await.map_err(|e| e.to_string())?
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

#[cfg(test)]
mod tests {
    #[test]
    #[ignore = "asks GitHub"]
    fn finds_the_newest_release_without_the_api() {
        let l = super::latest().unwrap().expect("a release exists");
        println!("{} {} | {:?} | {}", l.tag, l.date, l.asset.as_ref().map(|a| (&a.name, a.size, a.sha.is_some())), l.notes.lines().take(4).collect::<Vec<_>>().join(" / "));
        assert!(l.tag.starts_with('v'));
        assert!(l.asset.is_some_and(|a| a.size > 1_000_000 && a.sha.is_some()));
    }
}
