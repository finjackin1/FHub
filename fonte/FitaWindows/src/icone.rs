//! Ícone perto do relógio com o menu dos modos. Roda em uma thread própria que só acorda quando alguém clica.
//! As escolhas ficam em HKCU\Software\FitaWindows.
use crate::{AVISO, H, SetEvent};
use core::{mem::{size_of, zeroed}, ptr::{null, null_mut}, sync::atomic::{AtomicU32, AtomicBool, Ordering::Relaxed}};

/// 0 filme, 1 jogo, 2 vivo.
pub static MODO: AtomicU32 = AtomicU32::new(1);
/// Cena escura: 1 deixa uma luz fraquinha, 0 apaga.
pub static PENUMBRA: AtomicU32 = AtomicU32::new(0);
/// Índice em cor::PAREDES.
pub static PAREDE: AtomicU32 = AtomicU32::new(0);
/// Sem o driver não há o que trocar nas Configurações do Windows.
pub static TEM_DRIVER: AtomicBool = AtomicBool::new(false);
pub static SAIR: AtomicBool = AtomicBool::new(false);

pub fn estilo() -> &'static cor::Estilo { match MODO.load(Relaxed) { 0 => &cor::FILME, 2 => &cor::VIVO, _ => &cor::JOGO } }

pub fn parede() -> &'static cor::Parede { &cor::PAREDES[PAREDE.load(Relaxed) as usize % cor::PAREDES.len()] }

/// UTF-8 → UTF-16 na compilação (até U+07FF, sobra para o português). O que sobra fica zerado no fim.
const fn largo<const N: usize>(s: &str) -> [u16; N] {
    let (b, mut w, mut i, mut k) = (s.as_bytes(), [0; N], 0, 0);
    while i < b.len() {
        if b[i] < 0x80 { w[k] = b[i] as u16; i += 1 } else { assert!(b[i] < 0xE0); w[k] = ((b[i] as u16 & 31) << 6) | (b[i + 1] as u16 & 63); i += 2 }
        k += 1;
    }
    w
}
macro_rules! w { ($s:literal) => {{ static T: [u16; $s.len() + 1] = largo($s); T.as_ptr() }}; }

#[repr(C)] struct Classe { estilo: u32, f: unsafe extern "system" fn(H, u32, usize, isize) -> isize, a: i32, b: i32, inst: H, icone: H, cursor: H, fundo: H, menu: *const u16, nome: *const u16 }
#[repr(C)] struct Aviso { tam: u32, janela: H, id: u32, flags: u32, msg: u32, icone: H, dica: [u16; 128], estado: u32, mascara: u32, info: [u16; 256], prazo: u32, titulo: [u16; 64], tipo: u32, guid: [u32; 4], balao: H }
#[repr(C)] struct Msg { j: H, m: u32, w: usize, l: isize, t: u32, x: i32, y: i32, z: u32 }
const _: () = assert!(size_of::<Aviso>() == 976);

#[link(name = "user32")] unsafe extern "system" {
    fn RegisterClassW(c: *const Classe) -> u16;
    fn CreateWindowExW(e: u32, c: *const u16, n: *const u16, s: u32, x: i32, y: i32, l: i32, a: i32, pai: H, m: H, i: H, p: H) -> H;
    fn DefWindowProcW(j: H, m: u32, w: usize, l: isize) -> isize;
    fn GetMessageW(m: *mut Msg, j: H, a: u32, b: u32) -> i32;
    fn DispatchMessageW(m: *const Msg) -> isize;
    fn RegisterWindowMessageW(n: *const u16) -> u32;
    fn CreatePopupMenu() -> H;
    fn AppendMenuW(m: H, f: u32, id: usize, t: *const u16) -> i32;
    fn TrackPopupMenu(m: H, f: u32, x: i32, y: i32, r: i32, j: H, q: *const i32) -> i32;
    fn DestroyMenu(m: H) -> i32;
    fn SetForegroundWindow(j: H) -> i32;
    fn PostMessageW(j: H, m: u32, w: usize, l: isize) -> i32;
    fn GetCursorPos(p: *mut [i32; 2]) -> i32;
    fn CreateIcon(i: H, l: i32, a: i32, planos: u8, bits: u8, e: *const u8, cor: *const u32) -> H;
    fn GetSystemMetrics(q: i32) -> i32;
    fn SetProcessDpiAwarenessContext(c: isize) -> i32;
}
#[link(name = "shell32")] unsafe extern "system" {
    fn Shell_NotifyIconW(o: u32, a: *const Aviso) -> i32;
    fn ShellExecuteW(j: H, v: *const u16, a: *const u16, p: *const u16, d: *const u16, m: i32) -> H;
}
#[link(name = "advapi32")] unsafe extern "system" {
    fn RegGetValueW(k: isize, sub: *const u16, v: *const u16, f: u32, t: *mut u32, d: *mut u32, n: *mut u32) -> i32;
    fn RegSetKeyValueW(k: isize, sub: *const u16, v: *const u16, t: u32, d: *const u32, n: u32) -> i32;
}
unsafe extern "system" { fn CreateThread(s: H, pilha: usize, f: unsafe extern "system" fn(H) -> u32, p: H, fl: u32, id: *mut u32) -> H; }

const HKCU: isize = 0x80000001u32 as i32 as isize;
const CLIQUE: u32 = 0x8001;
const PENUMBRA_ID: usize = 10;
const AJUSTES: usize = 11;
const FECHAR: usize = 12;
const PAREDE_ID: usize = 20;
static VOLTOU: AtomicU32 = AtomicU32::new(0); // a mensagem "a barra de tarefas (re)nasceu"

unsafe fn ler(nome: *const u16, onde: &AtomicU32, max: u32) {
    let (mut v, mut n) = (0, 4);
    if unsafe { RegGetValueW(HKCU, w!("Software\\FitaWindows"), nome, 0x10, null_mut(), &mut v, &mut n) } == 0 && v <= max { onde.store(v, Relaxed); }
}
unsafe fn mudar(nome: *const u16, onde: &AtomicU32, v: u32) {
    onde.store(v, Relaxed);
    unsafe { RegSetKeyValueW(HKCU, w!("Software\\FitaWindows"), nome, 4, &v, 4); SetEvent(AVISO.load(Relaxed)); }
}

pub unsafe fn abrir() {
    unsafe {
        ler(w!("Modo"), &MODO, 2);
        ler(w!("Penumbra"), &PENUMBRA, 1);
        ler(w!("Parede"), &PAREDE, cor::PAREDES.len() as u32 - 1);
        CreateThread(null_mut(), 0, viver, null_mut(), 0, null_mut());
    }
}

unsafe fn desenho() -> H {
    unsafe {
        let n = GetSystemMetrics(49).clamp(16, 64); // tamanho do ícone pequeno nesta escala de tela
        let mut px = [0u32; 64 * 64];
        crate::desenho::pintar(n as usize, &mut px);
        CreateIcon(null_mut(), n, n, 1, 32, [0u8; 64 * 8].as_ptr(), px.as_ptr())
    }
}

unsafe fn aviso(j: H, icone: H) -> Aviso {
    let mut a = Aviso { tam: size_of::<Aviso>() as u32, janela: j, id: 1, flags: 7, msg: CLIQUE, icone, ..unsafe { zeroed() } };
    a.dica[..12].copy_from_slice(&const { largo::<12>("Fita de LED") });
    a
}

unsafe extern "system" fn viver(_: H) -> u32 {
    unsafe {
        SetProcessDpiAwarenessContext(-4);
        VOLTOU.store(RegisterWindowMessageW(w!("TaskbarCreated")), Relaxed);
        let c = Classe { f: janela, nome: w!("FitaWindows"), ..zeroed_classe() };
        RegisterClassW(&c);
        // janela comum escondida, não "só de mensagens": essas não recebem o TaskbarCreated
        let j = CreateWindowExW(0, w!("FitaWindows"), w!("Fita de LED"), 0, 0, 0, 0, 0, null_mut(), null_mut(), null_mut(), null_mut());
        Shell_NotifyIconW(0, &aviso(j, desenho()));
        let mut m: Msg = zeroed();
        while GetMessageW(&mut m, null_mut(), 0, 0) > 0 { DispatchMessageW(&m); }
    }
    0
}
fn zeroed_classe() -> Classe { Classe { estilo: 0, f: janela, a: 0, b: 0, inst: null_mut(), icone: null_mut(), cursor: null_mut(), fundo: null_mut(), menu: null(), nome: null() } }

unsafe extern "system" fn janela(j: H, m: u32, w: usize, l: isize) -> isize {
    unsafe {
        match m {
            CLIQUE if l == 0x202 || l == 0x205 => menu(j),
            0x111 => match w & 0xFFFF { // WM_COMMAND
                i @ 1..=3 => mudar(w!("Modo"), &MODO, i as u32 - 1),
                PENUMBRA_ID => mudar(w!("Penumbra"), &PENUMBRA, 1 - PENUMBRA.load(Relaxed)),
                i @ PAREDE_ID..28 => mudar(w!("Parede"), &PAREDE, (i - PAREDE_ID) as u32),
                AJUSTES => { ShellExecuteW(null_mut(), null(), w!("ms-settings:personalization-lighting"), null(), null(), 1); }
                FECHAR => {
                    Shell_NotifyIconW(2, &aviso(j, null_mut()));
                    SAIR.store(true, Relaxed);
                    SetEvent(AVISO.load(Relaxed));
                }
                _ => {}
            },
            _ if m != 0 && m == VOLTOU.load(Relaxed) => { Shell_NotifyIconW(0, &aviso(j, desenho())); }
            _ => return DefWindowProcW(j, m, w, l),
        }
    }
    0
}

unsafe fn menu(j: H) {
    unsafe {
        let m = CreatePopupMenu();
        let atual = MODO.load(Relaxed);
        let marca = |sim: bool| if sim { 8 } else { 0 };
        AppendMenuW(m, 2, 0, w!("Ao seguir a tela"));
        AppendMenuW(m, marca(atual == 0), 1, w!("Filme (suave)"));
        AppendMenuW(m, marca(atual == 1), 2, w!("Jogo (rápido)"));
        AppendMenuW(m, marca(atual == 2), 3, w!("Vivo (cor forte)"));
        AppendMenuW(m, 0x800, 0, null());
        AppendMenuW(m, marca(PENUMBRA.load(Relaxed) == 1), PENUMBRA_ID, w!("Luz fraquinha em cena escura"));
        AppendMenuW(m, 0x800, 0, null());
        let p = CreatePopupMenu(); // o DestroyMenu do principal leva este junto
        let nomes = [w!("Branca ou cinza"), w!("Bege"), w!("Amarela"), w!("Rosa"), w!("Vermelha"), w!("Verde"), w!("Azul"), w!("Lilás")];
        for (k, n) in nomes.into_iter().enumerate() { AppendMenuW(p, marca(PAREDE.load(Relaxed) as usize == k), PAREDE_ID + k, n); }
        AppendMenuW(m, 0x10, p as usize, w!("Cor da parede"));
        AppendMenuW(m, 0x800, 0, null());
        if TEM_DRIVER.load(Relaxed) { AppendMenuW(m, 0, AJUSTES, w!("Trocar entre tela e cores do Windows...")); }
        AppendMenuW(m, 0, FECHAR, w!("Fechar e apagar a fita"));
        let mut p = [0; 2];
        GetCursorPos(&mut p);
        SetForegroundWindow(j); // sem isto o menu não fecha ao clicar fora
        TrackPopupMenu(m, 0x20, p[0], p[1], 0, j, null());
        PostMessageW(j, 0, 0, 0);
        DestroyMenu(m);
    }
}
