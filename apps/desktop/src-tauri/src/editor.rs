//! The Editor's PDF engine: PdfCraft (MIT OR Apache-2.0, https://github.com/storytold/pdfcraft),
//! run as `pdfcraft-cli mcp --headless` — one long-lived process that holds the open documents,
//! their undo history and the whole tool catalogue. Vprint talks to it in JSON-RPC over stdio, so
//! the Editor's screen is Vprint's own and the PDF work is PdfCraft's.

use std::io::{BufRead, BufReader, Write};
use std::path::PathBuf;
use std::process::{Child, ChildStdin, ChildStdout, Command, Stdio};
use std::sync::Mutex;

use serde_json::{Value, json};

struct Engine {
    child: Child,
    stdin: ChildStdin,
    out: BufReader<ChildStdout>,
    id: u64,
}

static ENGINE: Mutex<Option<Engine>> = Mutex::new(None);

/// Where `pdfcraft-cli` lives: `VPRINT_PDFCRAFT`, beside the app, or the dev `binaries/` folder.
pub fn find_exe() -> Option<PathBuf> {
    let mut c: Vec<PathBuf> = Vec::new();
    if let Ok(p) = std::env::var("VPRINT_PDFCRAFT") {
        c.push(PathBuf::from(p));
    }
    if let Ok(me) = std::env::current_exe()
        && let Some(dir) = me.parent()
    {
        c.push(dir.join("pdfcraft-cli.exe"));
        c.push(dir.join("pdfcraft-cli"));
        c.push(dir.join("binaries").join("pdfcraft-cli.exe"));
    }
    c.push(PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("binaries").join("pdfcraft-cli.exe"));
    c.push(PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("binaries").join("pdfcraft-cli"));
    c.into_iter().find(|p| p.is_file())
}

fn start() -> Result<Engine, String> {
    let exe = find_exe().ok_or("The PDF engine (pdfcraft-cli) is not installed. Run scripts/build-pdfcraft.ps1 once.")?;
    let mut cmd = Command::new(exe);
    cmd.args(["mcp", "--headless"]).stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null());
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x0800_0000); // no console window
    }
    let mut child = cmd.spawn().map_err(|e| format!("Could not start the PDF engine: {e}"))?;
    let stdin = child.stdin.take().ok_or("no stdin")?;
    let out = BufReader::new(child.stdout.take().ok_or("no stdout")?);
    let mut e = Engine { child, stdin, out, id: 0 };
    e.rpc("initialize", json!({"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "vprint", "version": "1"}}))?;
    e.send(&json!({"jsonrpc": "2.0", "method": "notifications/initialized"}))?;
    Ok(e)
}

impl Engine {
    fn send(&mut self, v: &Value) -> Result<(), String> {
        let mut line = v.to_string();
        line.push('\n');
        self.stdin.write_all(line.as_bytes()).and_then(|()| self.stdin.flush()).map_err(|e| format!("engine write: {e}"))
    }

    fn rpc(&mut self, method: &str, params: Value) -> Result<Value, String> {
        self.id += 1;
        let id = self.id;
        self.send(&json!({"jsonrpc": "2.0", "id": id, "method": method, "params": params}))?;
        loop {
            let mut line = String::new();
            if self.out.read_line(&mut line).map_err(|e| format!("engine read: {e}"))? == 0 {
                return Err("The PDF engine stopped.".into());
            }
            let Ok(m) = serde_json::from_str::<Value>(line.trim()) else { continue };
            if m.get("id").and_then(Value::as_u64) != Some(id) {
                continue;
            }
            if let Some(e) = m.get("error") {
                return Err(e.get("message").and_then(Value::as_str).unwrap_or("engine error").to_string());
            }
            return Ok(m.get("result").cloned().unwrap_or(Value::Null));
        }
    }
}

/// Runs one tool. Returns `{ "data": <structured result or parsed text>, "image": <base64 png>? }`.
pub fn call(tool: &str, args: Value) -> Result<Value, String> {
    let mut guard = ENGINE.lock().map_err(|_| "engine lock")?;
    if let Some(e) = guard.as_mut()
        && matches!(e.child.try_wait(), Ok(Some(_)))
    {
        *guard = None;
    }
    if guard.is_none() {
        *guard = Some(start()?);
    }
    let e = guard.as_mut().ok_or("engine")?;
    let r = match e.rpc("tools/call", json!({"name": tool, "arguments": args})) {
        Ok(r) => r,
        Err(err) => {
            *guard = None; // dead: the next call starts a fresh one
            return Err(err);
        }
    };
    let content = r.get("content").and_then(Value::as_array).cloned().unwrap_or_default();
    let text = content.iter().find(|c| c["type"] == "text").and_then(|c| c["text"].as_str()).unwrap_or("").to_string();
    if r.get("isError").and_then(Value::as_bool) == Some(true) {
        return Err(if text.is_empty() { format!("{tool} failed") } else { text });
    }
    let image = content.iter().find(|c| c["type"] == "image").and_then(|c| c["data"].as_str()).map(str::to_string);
    let data = r.get("structuredContent").cloned().or_else(|| serde_json::from_str(&text).ok()).unwrap_or_else(|| json!(text));
    Ok(json!({"data": data, "image": image}))
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Drives the real engine when it is installed: open → add text → render → undo.
    #[test]
    fn engine_round_trip() {
        if find_exe().is_none() {
            eprintln!("pdfcraft-cli not installed — skipped");
            return;
        }
        let dir = std::env::temp_dir();
        let pdf = dir.join("vp_editor_test.pdf");
        // smallest valid one-page PDF
        std::fs::write(&pdf, b"%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R/Size 4>>\n").unwrap();
        let r = call("doc_open", json!({"path": pdf.to_string_lossy()})).unwrap();
        let doc = r["data"]["doc"].as_u64().unwrap();
        call("page_add_text", json!({"doc": doc, "page": 1, "text": "Hello", "at": [20, 20], "size": 12})).unwrap();
        let l = call("content_list", json!({"doc": doc})).unwrap();
        assert_eq!(l["data"]["count"], 1);
        let img = call("page_render", json!({"doc": doc, "page": 1, "dpi": 72})).unwrap();
        assert!(img["image"].as_str().is_some_and(|s| s.len() > 100));
        let u = call("edit_undo", json!({"doc": doc})).unwrap();
        assert_eq!(u["data"]["document"]["dirty"], false);
        assert!(call("no_such_tool", json!({})).is_err());
    }
}
