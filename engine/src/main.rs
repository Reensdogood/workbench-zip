use serde::{Deserialize, Serialize};
use std::io::{self, Read, Write};
use std::time::UNIX_EPOCH;

#[derive(Deserialize)]
struct Request { mode: String, path: String, password: Option<String>, index: Option<usize> }
#[derive(Serialize)]
struct Entry { name: String, size: u64, packed_size: u64, modified: Option<u64>, is_directory: bool, is_encrypted: bool }
#[derive(Serialize)]
struct Listing { entries: Vec<Entry>, is_solid: bool }

fn main() {
    if let Err(e) = run() { eprintln!("{e}"); std::process::exit(1); }
}

fn run() -> Result<(), Box<dyn std::error::Error>> {
    let mut input = String::new();
    io::stdin().take(1024 * 1024).read_to_string(&mut input)?;
    let request: Request = serde_json::from_str(&input)?;
    let password = request.password.as_deref().filter(|p| !p.is_empty());
    let mut stdout = io::stdout().lock();
    if request.path.to_ascii_lowercase().ends_with(".alz") {
        let mut arc = unalz::AlzArchive::open(&request.path)?;
        if arc.is_truncated() { return Err("ALZ 분할 파일이 없거나 손상되었습니다.".into()); }
        match request.mode.as_str() {
            "list" => {
                let entries = arc.entries().iter().map(|e| Entry { name: e.file_name.clone(), size: e.uncompressed_size, packed_size: e.compressed_size, modified: e.modified_time().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map(|d| d.as_secs()), is_directory: e.is_directory(), is_encrypted: e.is_encrypted() }).collect();
                serde_json::to_writer(&mut stdout, &Listing { entries, is_solid: false })?;
            }
            "extract" => arc.extract_to(request.index.ok_or("항목 번호가 없습니다.")?, &mut stdout, password)?,
            "test" => if !arc.test_all(password)? { return Err("ALZ 분할 파일이 없거나 손상되었습니다.".into()); },
            _ => return Err("지원하지 않는 작업입니다.".into()),
        }
    } else if request.path.to_ascii_lowercase().ends_with(".egg") {
        let mut arc = unegg::EggArchive::open_path(&request.path)?;
        match request.mode.as_str() {
            "list" => {
                let entries = arc.entries().iter().map(|e| Entry { name: e.file_name.clone(), size: e.uncompressed_size, packed_size: e.compressed_size(), modified: e.modified_time().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map(|d| d.as_secs()), is_directory: e.is_directory(), is_encrypted: e.is_encrypted() }).collect();
                serde_json::to_writer(&mut stdout, &Listing { entries, is_solid: arc.is_solid() })?;
            }
            "extract" => arc.extract_to(request.index.ok_or("항목 번호가 없습니다.")?, &mut stdout, password)?,
            "test" => arc.test_all(password)?,
            _ => return Err("지원하지 않는 작업입니다.".into()),
        }
    } else { return Err("지원하지 않는 압축 형식입니다.".into()); }
    stdout.flush()?;
    Ok(())
}
