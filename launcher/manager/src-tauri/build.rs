// Use the original NightFox Windows icon, unchanged from the existing VIP launcher.
fn main() {
    let source = std::path::Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../branding/favicon.ico");
    let dir = std::path::Path::new("icons");
    println!("cargo:rerun-if-changed={}", source.display());
    std::fs::create_dir_all(dir).expect("icons");
    std::fs::copy(source, dir.join("icon.ico")).expect("original NightFox icon");
    tauri_build::build()
}
