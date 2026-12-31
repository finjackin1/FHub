//! Mostra o que a captura vê, sem mexer na fita: cargo run --release --example ver
type H = *mut core::ffi::c_void;
#[repr(C)] struct Guid(u32, u16, u16, [u8; 8]);
unsafe extern "system" {
    #[link_name = "LoadLibraryExW"] fn LoadLibraryW(n: *const u16, r: H, flags: u32) -> H;
    fn GetProcAddress(m: H, n: *const u8) -> H;
}
#[path = "../src/captura.rs"] mod captura;
fn main() {
    let mut c = unsafe { captura::Captura::abrir() }.expect("não abriu a captura");
    let (mut t, mut cores) = (cor::Tela::NOVA, [[0; 3]; cor::LEDS]);
    for _ in 0..40 {
        let t0 = std::time::Instant::now();
        let mut cpu = std::time::Duration::ZERO;
        match unsafe { c.ler(500, |im| { let t1 = std::time::Instant::now(); if std::env::args().len() > 1 {
            let m = |x: usize, y: usize| { let p = &im.dados[y * im.passo + x * 4..]; (p[2], p[1], p[0]) };
            println!("{}x{} cantos {:?} {:?} {:?} {:?} meio {:?}", im.l, im.a, m(1, 1), m(im.l - 2, 1), m(1, im.a - 2), m(im.l - 2, im.a - 2), m(im.l / 2, im.a / 2)); }
            t.olhar(im, &cor::JOGO); cpu = t1.elapsed(); }) } {
            captura::Leitura::Nova => { t.passo(&cor::JOGO, false, &cor::PAREDES[0], &mut cores); println!("novo em {:?}, conta {cpu:?}", t0.elapsed()); if std::env::args().len() > 1 { println!("{cores:?}"); return; } }
            captura::Leitura::Igual => println!("parada {:?}", t0.elapsed()),
            captura::Leitura::Caiu => { println!("caiu"); return; }
        }
        std::thread::sleep(std::time::Duration::from_millis(33));
    }
}
