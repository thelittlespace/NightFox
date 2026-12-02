// Preserve the original artwork, re-encode as a 32-bit ICO for Tauri/Windows.
fn main(){
    let root=std::path::Path::new(env!("CARGO_MANIFEST_DIR"));
    let source=root.join("../../../branding/startup.png");
    let dir=root.join("icons");
    println!("cargo:rerun-if-changed={}",source.display());
    std::fs::create_dir_all(&dir).expect("icons");
    let icon=image::open(&source).expect("original NightFox art").resize_exact(64,64,image::imageops::FilterType::Lanczos3).to_rgba8();
    image::DynamicImage::ImageRgba8(icon).save_with_format(dir.join("icon.ico"),image::ImageFormat::Ico).expect("write 32-bit icon");
    tauri_build::build()
}
