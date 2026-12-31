//! Desenha o ícone como o Windows desenharia, em 16, 24 e 32 px, no escuro e no claro: cargo run --example icone -- saida.bmp
#[path = "../src/desenho.rs"] mod desenho;
type H = *mut core::ffi::c_void;
#[link(name = "user32")] unsafe extern "system" {
    fn CreateIcon(i: H, l: i32, a: i32, planos: u8, bits: u8, e: *const u8, cor: *const u32) -> H;
    fn DrawIconEx(dc: H, x: i32, y: i32, i: H, l: i32, a: i32, q: u32, b: H, f: u32) -> i32;
}
#[link(name = "gdi32")] unsafe extern "system" {
    fn CreateCompatibleDC(d: H) -> H;
    fn CreateDIBSection(d: H, b: *const [u32; 10], u: u32, p: *mut *mut u32, s: H, o: u32) -> H;
    fn SelectObject(d: H, o: H) -> H;
}
fn main() {
    let (l, a) = (96usize, 80usize);
    let cab = [40, l as u32, (-(a as i32)) as u32, 1 | 32 << 16, 0, 0, 0, 0, 0, 0];
    let mut p = std::ptr::null_mut();
    let im = unsafe {
        let dc = CreateCompatibleDC(std::ptr::null_mut());
        SelectObject(dc, CreateDIBSection(dc, &cab, 0, &mut p, std::ptr::null_mut(), 0));
        let im = std::slice::from_raw_parts_mut(p, l * a);
        for (i, v) in im.iter_mut().enumerate() { *v = if i < l * a / 2 { 0x202020 } else { 0xEEEEEE }; }
        for (n, x) in [(16usize, 4), (24, 26), (32, 56)] {
            let mut px = vec![0; n * n];
            desenho::pintar(n, &mut px);
            let i = CreateIcon(std::ptr::null_mut(), n as i32, n as i32, 1, 32, vec![0u8; n * 8].as_ptr(), px.as_ptr());
            for y in [4, 44] { DrawIconEx(dc, x, y, i, n as i32, n as i32, 0, std::ptr::null_mut(), 3); }
        }
        im.iter().map(|v| v & 0xFFFFFF).collect::<Vec<_>>()
    };
    let mut f = b"BM".to_vec();
    for v in [54 + (l * a * 4) as u32, 0, 54] { f.extend(v.to_le_bytes()); }
    for v in cab { f.extend(v.to_le_bytes()); }
    for v in im { f.extend(v.to_le_bytes()); }
    std::fs::write(std::env::args().nth(1).expect("diga o arquivo de saída"), f).unwrap();
}
