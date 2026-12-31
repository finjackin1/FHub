//! FitaWindows: leva as cores da Iluminação Dinâmica (driver FHubLuz) para a fita Robobloq.
//! Chave da fita desligada nas Configurações = o Windows solta o controle, e a fita segue a tela.
//! O driver é opcional: sem ele não há cores do Windows, e a fita segue a tela sempre.
//! Tudo por evento, sem alocar; o ícone do relógio (icone.rs) fica em outra thread, dormindo. Fita apagada ou desconectada = zero trabalho;
//! cor ou tela parada = um sinal a cada 500 ms (a fita precisa dele); cor mudando = um envio por mudança.
#![no_std]
#![no_main]
#![allow(clippy::missing_safety_doc)]

use core::{ffi::c_void, mem::{size_of, zeroed}, ptr::{null, null_mut}, sync::atomic::{AtomicBool, AtomicPtr, Ordering::Relaxed}};
use captura::{Captura, Leitura};
use cor::{Cores, ESTADO, PACOTE, Tela};

mod captura;
mod desenho;
mod icone;

#[panic_handler]
fn panico(_: &core::panic::PanicInfo) -> ! { unsafe { ExitProcess(3) } }

type H = *mut c_void;
const RUIM: H = -1isize as H;
#[repr(C)] struct Guid(u32, u16, u16, [u8; 8]);
#[repr(C)] struct Overlapped { interno: [usize; 2], pos: u64, evento: H }
#[repr(C)] struct Filtro { tam: u32, flags: u32, tipo: u32, reservado: u32, classe: Guid, resto: [u8; 384] }
#[repr(C)] struct Assinante { f: unsafe extern "system" fn(H, u32, *const Energia) -> u32, ctx: H }
#[repr(C)] struct Energia { qual: Guid, tam: u32, dado: u32 }
const HID: Guid = Guid(0x4d1e55b2, 0xf16f, 0x11cf, [0x88, 0xcb, 0, 0x11, 0x11, 0, 0, 0x30]);
const TELA: Guid = Guid(0x6fe69556, 0x704a, 0x47a0, [0x8f, 0x24, 0xc2, 0x8d, 0x93, 0x6f, 0xda, 0x47]);

unsafe extern "system" {
    fn ExitProcess(c: u32) -> !;
    fn GetCurrentProcess() -> H;
    fn GetLastError() -> u32;
    fn GetTickCount64() -> u64;
    #[link_name = "LoadLibraryExW"] fn LoadLibraryW(n: *const u16, r: H, flags: u32) -> H;
    fn GetProcAddress(m: H, n: *const u8) -> H;
    fn CreateMutexW(s: *const c_void, dono: i32, nome: *const u16) -> H;
    fn CreateEventW(s: *const c_void, manual: i32, ligado: i32, nome: *const u16) -> H;
    fn SetEvent(h: H) -> i32;
    fn CreateWaitableTimerExW(s: *const c_void, nome: *const u16, flags: u32, acesso: u32) -> H;
    fn SetWaitableTimer(h: H, quando: *const i64, periodo: i32, f: *const c_void, a: *const c_void, r: i32) -> i32;
    fn WaitForSingleObject(h: H, ms: u32) -> u32;
    fn WaitForMultipleObjects(n: u32, h: *const H, todos: i32, ms: u32) -> u32;
    fn CreateFileW(n: *const u16, acesso: u32, partilha: u32, s: *const c_void, modo: u32, flags: u32, t: H) -> H;
    fn CloseHandle(h: H) -> i32;
    fn ReadFile(h: H, b: *mut u8, n: u32, lido: *mut u32, o: *mut Overlapped) -> i32;
    fn WriteFile(h: H, b: *const u8, n: u32, foi: *mut u32, o: *mut Overlapped) -> i32;
    fn CancelIoEx(h: H, o: *mut Overlapped) -> i32;
    fn GetOverlappedResult(h: H, o: *mut Overlapped, n: *mut u32, espera: i32) -> i32;
    fn SetProcessInformation(p: H, classe: u32, i: *const c_void, n: u32) -> i32;
    fn SetProcessWorkingSetSize(p: H, min: usize, max: usize) -> i32;
    fn HidD_GetFeature(h: H, b: *mut u8, n: u32) -> u8;
    fn CM_Get_Device_Interface_ListW(g: *const Guid, id: *const u16, b: *mut u16, n: u32, f: u32) -> u32;
    fn CM_Register_Notification(f: *const Filtro, ctx: H, cb: unsafe extern "system" fn(H, H, u32, *const c_void, u32) -> u32, h: *mut H) -> u32;
    fn PowerSettingRegisterNotification(g: *const Guid, flags: u32, a: *const Assinante, h: *mut H) -> u32;
}

static AVISO: AtomicPtr<c_void> = AtomicPtr::new(null_mut());
static TELA_LIGADA: AtomicBool = AtomicBool::new(true);
/// A tela reacendeu ou um aparelho chegou: a fita pode ter perdido o brilho.
static REFAZER: AtomicBool = AtomicBool::new(false);

unsafe extern "system" fn ao_chegar(_: H, _: H, acao: u32, _: *const c_void, _: u32) -> u32 {
    if acao == 0 { unsafe { SetEvent(AVISO.load(Relaxed)); } }
    0
}
unsafe extern "system" fn ao_mudar_tela(_: H, _: u32, e: *const Energia) -> u32 {
    let ligada = unsafe { (*e).dado } != 0; // 0 apagada, 1 acesa, 2 escurecida
    if TELA_LIGADA.swap(ligada, Relaxed) != ligada {
        REFAZER.store(true, Relaxed);
        unsafe { SetEvent(AVISO.load(Relaxed)); }
    }
    0
}

const SEMPRE: u32 = u32::MAX;
const PENDENTE: u32 = 997;
const BRILHO: u8 = 255; // o máximo da fita; o teto de corrente por LED (cor.rs) continua valendo

/// Procura no caminho do aparelho, sem diferenciar maiúsculas.
fn tem(p: &[u16], parte: &[u8]) -> bool {
    p.windows(parte.len()).any(|j| j.iter().zip(parte).all(|(a, b)| *a < 128 && (*a as u8).eq_ignore_ascii_case(b)))
}

enum Achado { Aberto(H), Ocupado, Nada }
unsafe fn abrir(lista: &[u16], parte: &[u8]) -> Achado {
    // a lista é "caminho\0caminho\0\0"
    for p in lista.split_inclusive(|c| *c == 0).take_while(|p| p.len() > 1) {
        if tem(p, parte) {
            let h = unsafe { CreateFileW(p.as_ptr(), 0xC000_0000, 3, null(), 3, 0x4000_0000, null_mut()) };
            return if h == RUIM { Achado::Ocupado } else { Achado::Aberto(h) };
        }
    }
    Achado::Nada
}

#[derive(Clone, Copy, PartialEq)] enum Modo { Apagada, Windows, Tela }

struct Fita { h: H, ov: Overlapped, relogio: H, sessao: u8 }
impl Fita {
    fn sessao(&mut self) -> u8 { self.sessao = self.sessao % 255 + 1; self.sessao }
    /// Pacotes de 64 bytes com 0,5 ms entre eles: colados, travam a controladora. O respiro dorme em vez de girar.
    unsafe fn enviar(&mut self, pacote: &[u8]) -> bool {
        for (k, parte) in pacote.chunks(64).enumerate() {
            let mut rel = [0u8; 65];
            rel[1..=parte.len()].copy_from_slice(parte);
            unsafe {
                if k > 0 { self.pausa(5_000); }
                let mut n = 0;
                if WriteFile(self.h, rel.as_ptr(), 65, null_mut(), &mut self.ov) == 0 {
                    if GetLastError() != PENDENTE { return false; }
                    if WaitForSingleObject(self.ov.evento, 1000) != 0 { CancelIoEx(self.h, &mut self.ov); }
                }
                // espera de verdade: o buffer não pode sair da pilha com a escrita em andamento
                if GetOverlappedResult(self.h, &mut self.ov, &mut n, 1) == 0 { return false; }
            }
        }
        true
    }
    /// Em unidades de 100 ns.
    unsafe fn pausa(&self, t: i64) {
        unsafe { if SetWaitableTimer(self.relogio, &-t, 0, null(), null(), 0) != 0 { WaitForSingleObject(self.relogio, 50); } }
    }
    unsafe fn fechar(&mut self) { if !self.h.is_null() { unsafe { CloseHandle(self.h); } self.h = null_mut(); } }
}

/// O driver FHubLuz: uma leitura fica pendente até o Windows mudar alguma cor.
struct Luz { h: H, ov: Overlapped, buf: [u8; ESTADO], estado: [u8; ESTADO] }
impl Luz {
    unsafe fn pedir(&mut self) -> bool {
        unsafe { ReadFile(self.h, self.buf.as_mut_ptr(), ESTADO as u32, null_mut(), &mut self.ov) != 0 || GetLastError() == PENDENTE }
    }
    /// Recolhe tudo que já chegou e fica com o mais novo. false = o driver sumiu.
    unsafe fn colher(&mut self) -> bool {
        loop {
            let mut n = 0;
            unsafe {
                if GetOverlappedResult(self.h, &mut self.ov, &mut n, 0) == 0 { return GetLastError() == 996; } // 996 = ainda esperando
                if n as usize == ESTADO && self.buf[0] == 7 { self.estado = self.buf; }
                if !self.pedir() { return false; }
            }
        }
    }
    unsafe fn fechar(&mut self) {
        if self.h.is_null() { return; }
        unsafe {
            let mut n = 0;
            if CancelIoEx(self.h, &mut self.ov) != 0 { GetOverlappedResult(self.h, &mut self.ov, &mut n, 1); }
            CloseHandle(self.h);
        }
        self.h = null_mut();
    }
    /// Quem manda na fita agora: o Windows, ou a tela quando ele solta o controle ou não há driver.
    fn modo(&self) -> Modo {
        if !self.h.is_null() && self.estado[1] == 0 && self.estado[2] as usize == cor::LEDS { Modo::Windows } else { Modo::Tela }
    }
}

#[unsafe(no_mangle)]
pub unsafe extern "system" fn inicio() -> ! {
    unsafe {
        const NOME: [u16; 12] = { let s = b"FitaWindows\0"; let mut w = [0; 12]; let mut k = 0; while k < 12 { w[k] = s[k] as u16; k += 1; } w };
        CreateMutexW(null(), 0, NOME.as_ptr());
        if GetLastError() == 183 { ExitProcess(0); } // já está rodando

        // modo eficiente do Windows 11: núcleos econômicos e relógio sem pressa
        SetProcessInformation(GetCurrentProcess(), 4, [1u32, 1, 1].as_ptr().cast(), 12);

        let evento = |manual| CreateEventW(null(), manual, 0, null());
        let ov = |e| Overlapped { interno: [0; 2], pos: 0, evento: e };
        let aviso = evento(0);
        AVISO.store(aviso, Relaxed);
        let mut fita = Fita { h: null_mut(), ov: ov(evento(1)), relogio: CreateWaitableTimerExW(null(), null(), 2, 0x1F0003), sessao: 0 };
        let mut luz = Luz { h: null_mut(), ov: ov(evento(1)), buf: [0; ESTADO], estado: [0; ESTADO] };

        // assina antes de procurar, para não perder um aparelho que chegue no meio
        let filtro = Filtro { tam: size_of::<Filtro>() as u32, classe: HID, ..zeroed() };
        let mut h = null_mut();
        CM_Register_Notification(&filtro, null_mut(), ao_chegar, &mut h);
        let assinante = Assinante { f: ao_mudar_tela, ctx: null_mut() };
        PowerSettingRegisterNotification(&TELA, 2, &assinante, &mut h);

        icone::abrir();
        let mut pacote = [0u8; PACOTE];
        let mut cores: Cores = [[0; 3]; cor::LEDS];
        let mut tela = Tela::NOVA;
        let mut captura: Option<Captura> = None;
        let mut antes = Modo::Apagada;
        let mut ajuste = (9, 9);
        // só procura aparelho quando algum chega (aviso) ou na hora marcada: sem driver, a lista não é relida a cada quadro
        let (mut procurar, mut tentar_em) = (true, u64::MAX);
        let mut pintura = cor::PAREDES[0];
        let (mut brilho, mut acesa, mut novo) = (true, true, true); // acesa = como a fita está; começa true para poder apagar
        let (mut enxuto, mut assentada, mut enviado) = (false, false, 0u64);
        loop {
            let mut tentar = false; // achou o aparelho mas não abriu ou falhou: tenta de novo em 3 s
            if (fita.h.is_null() || luz.h.is_null()) && (procurar || GetTickCount64() >= tentar_em) {
                (procurar, tentar_em) = (false, u64::MAX);
                let mut lista = [0u16; 8192];
                if CM_Get_Device_Interface_ListW(&HID, null(), lista.as_mut_ptr(), 8192, 0) != 0 { tentar = true; }
                if fita.h.is_null() {
                    match abrir(&lista, b"vid_1a86&pid_fe07&mi_00") {
                        Achado::Aberto(h) => { fita.h = h; brilho = true; acesa = true; novo = true; }
                        Achado::Ocupado => tentar = true,
                        Achado::Nada => {}
                    }
                }
                if luz.h.is_null() {
                    match abrir(&lista, b"fhubluz&col02") {
                        Achado::Aberto(h) => {
                            luz.h = h; luz.estado[0] = 7; novo = true;
                            if HidD_GetFeature(h, luz.estado.as_mut_ptr(), ESTADO as u32) == 0 || !luz.pedir() { luz.fechar(); tentar = true; }
                        }
                        Achado::Ocupado => tentar = true,
                        Achado::Nada => {}
                    }
                    icone::TEM_DRIVER.store(!luz.h.is_null(), Relaxed);
                }
            }

            if icone::SAIR.load(Relaxed) {
                if !fita.h.is_null() { let s = fita.sessao(); fita.enviar(&cor::desligar(s)); }
                ExitProcess(0);
            }
            if REFAZER.swap(false, Relaxed) { brilho = true; novo = true; }
            let parede = icone::parede(); // vale nos dois modos
            if *parede != pintura { pintura = *parede; novo = true; assentada = false; }
            let modo = if fita.h.is_null() || !TELA_LIGADA.load(Relaxed) { Modo::Apagada } else { luz.modo() };
            if modo != antes {
                antes = modo; novo = true; assentada = false; tela = Tela::NOVA;
                if modo != Modo::Tela && captura.take().is_some() { enxuto = false; }
            }

            let mut prazo = match modo { Modo::Apagada => SEMPRE, _ => 500 };
            if modo == Modo::Tela {
                let (estilo, penumbra) = (icone::estilo(), icone::PENUMBRA.load(Relaxed));
                if ajuste != (icone::MODO.load(Relaxed), penumbra) { ajuste = (icone::MODO.load(Relaxed), penumbra); assentada = false; captura = None; } // reabrir traz a tela inteira de novo, mesmo parada
                if captura.is_none() { captura = Captura::abrir(); }
                // tela parada e cores assentadas: dorme até a imagem mudar
                let l = match &mut captura { Some(c) => c.ler(if assentada && !novo { 500 } else { 0 }, |im| tela.olhar(im, estilo)), None => Leitura::Caiu };
                match l {
                    // bloqueio, UAC, troca de resolução: fica na última cor e refaz
                    Leitura::Caiu => { captura = None; assentada = false; prazo = 2000; }
                    _ => {
                        let parada = assentada && matches!(l, Leitura::Igual);
                        if !parada { let (m, chegou) = tela.passo(estilo, penumbra == 1, parede, &mut cores); novo |= m; assentada = chegou; }
                        // no máximo 30 por segundo; quem espera a tela parada é o próprio ler()
                        prazo = if parada && GetTickCount64() - enviado >= 500 { 0 } else { 33 };
                    }
                }
            }

            if !fita.h.is_null() {
                let mut ok = true;
                if modo != Modo::Apagada {
                    if brilho { let s = fita.sessao(); ok = fita.enviar(&cor::brilho(BRILHO, s)); fita.pausa(500_000); brilho = false; }
                    if novo { if modo == Modo::Windows { cor::do_windows(&luz.estado, parede, &mut cores); } let s = fita.sessao(); cor::quadro(&cores, s, &mut pacote); }
                    // sem mudança, só o sinal de vida
                    if novo || GetTickCount64() - enviado >= 450 { ok = ok && fita.enviar(&pacote); enviado = GetTickCount64(); }
                    acesa = true;
                } else if acesa { let s = fita.sessao(); ok = fita.enviar(&cor::desligar(s)); acesa = false; brilho = true; }
                novo = false;
                if !ok { fita.fechar(); tentar = true; }
            }

            if !enxuto { enxuto = true; SetProcessWorkingSetSize(GetCurrentProcess(), usize::MAX, usize::MAX); } // devolve a memória da partida
            if tentar { tentar_em = GetTickCount64() + 3000; }
            if fita.h.is_null() || luz.h.is_null() { prazo = prazo.min(tentar_em.saturating_sub(GetTickCount64()).min(SEMPRE as u64) as u32); }
            let esperas = [aviso, luz.ov.evento];
            match WaitForMultipleObjects(if luz.h.is_null() { 1 } else { 2 }, esperas.as_ptr(), 0, prazo) {
                0 => procurar = true,
                1 => { novo = true; if !luz.colher() { luz.fechar(); procurar = true; } }
                _ => {}
            }
        }
    }
}
