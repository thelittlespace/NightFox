// Generate an original, small fox icon from geometry; no binary artwork is tracked.
fn main() {
    let dir = std::path::Path::new("icons");
    std::fs::create_dir_all(dir).expect("icons");
    let mut ico = Vec::new();
    fn word(b: &mut Vec<u8>, v: u16) { b.extend(v.to_le_bytes()); }
    fn dword(b: &mut Vec<u8>, v: u32) { b.extend(v.to_le_bytes()); }
    word(&mut ico, 0); word(&mut ico, 1); word(&mut ico, 1);
    ico.extend([32, 32, 0, 0]); word(&mut ico, 1); word(&mut ico, 32);
    dword(&mut ico, 40 + 4096 + 128); dword(&mut ico, 22);
    dword(&mut ico, 40); dword(&mut ico, 32); dword(&mut ico, 64);
    word(&mut ico, 1); word(&mut ico, 32);
    for v in [0, 4096, 0, 0, 0, 0] { dword(&mut ico, v); }
    for y in (0i32..32).rev() {
        for x in 0i32..32 {
            let d = (x - 15).abs();
            let fur = (y >= 4 && y <= 13 && d >= 5 && d <= 12 && d >= 12 - (y-4)) ||
                      (y >= 11 && y <= 27 && d <= 13 - (y-11)*3/4);
            let eye = y >= 16 && y <= 17 && (5..=8).contains(&d);
            let rgba = if eye { [31, 26, 24, 255] } else if fur { [48, 142, 232, 255] } else { [31, 26, 24, 255] };
            ico.extend(rgba);
        }
    }
    ico.extend([0u8; 128]);
    std::fs::write(dir.join("icon.ico"), ico).expect("generated icon");
    tauri_build::build()
}
