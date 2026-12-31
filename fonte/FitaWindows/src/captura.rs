//! Captura do monitor principal pela DXGI Desktop Duplication. A GPU reduz a imagem a 1/16 e só isso vem para a CPU.
//! O d3d11.dll só é carregado no primeiro uso: com as cores do Windows, o programa continua minúsculo.
//! COM por tabela de funções; os índices são os da vtable do d3d11.h e do dxgi1_2.h.
use crate::{Guid, H, LoadLibraryW, GetProcAddress};
use core::{mem::{transmute, transmute_copy, zeroed}, ptr::{null, null_mut}};

const DISPOSITIVO: Guid = Guid(0x54ec77fa, 0x1377, 0x44e6, [0x8c, 0x32, 0x88, 0xfd, 0x5f, 0x44, 0xc8, 0x4c]);
const SAIDA1: Guid = Guid(0x00cddea8, 0x939b, 0x4b83, [0xa3, 0x40, 0xa6, 0x85, 0x22, 0x66, 0x66, 0xcc]);
const TEXTURA: Guid = Guid(0x6f15aaf2, 0xd208, 0x4e89, [0x9a, 0xb4, 0x48, 0x95, 0x35, 0xd3, 0x4f, 0x9c]);
const NIVEL: u32 = 4; // 1/16
const SEM_QUADRO: i32 = 0x887A0027u32 as i32;

#[repr(C)] #[derive(Clone, Copy, Default)]
struct Desc { l: u32, a: u32, mips: u32, fatias: u32, formato: u32, amostras: u32, qualidade: u32, uso: u32, liga: u32, cpu: u32, extra: u32 }
#[repr(C)] struct Mapa { dados: *const u8, passo: u32, fatia: u32 }

/// Chama o método `$i` da vtable de `$o`.
macro_rules! com {
    ($o:expr, $i:literal, ($($t:ty),*) $(-> $r:ty)?, $($a:expr),*) => {{
        let o: H = $o;
        let f: unsafe extern "system" fn(H $(, $t)*) $(-> $r)? = transmute_copy(&*(*(o as *const *const usize)).add($i));
        f(o $(, $a)*)
    }};
}

/// Ponteiro COM que se solta sozinho.
struct Com(H);
impl Com { fn vazio(&self) -> bool { self.0.is_null() } }
impl Drop for Com { fn drop(&mut self) { if !self.0.is_null() { unsafe { com!(self.0, 2, () -> u32,); } } } }
unsafe fn qual(o: H, g: &Guid) -> Option<Com> {
    let mut p = null_mut();
    unsafe { (com!(o, 0, (*const Guid, *mut H) -> i32, g, &mut p) >= 0).then_some(Com(p)) }
}

pub enum Leitura { Nova, Igual, Caiu }

// a ordem importa: solta de cima para baixo, o dispositivo por último
pub struct Captura { srv: Com, tex: Com, leve: Com, dup: Com, ctx: Com, dev: Com, l: u32, a: u32 }
impl Captura {
    pub unsafe fn abrir() -> Option<Self> {
        unsafe {
            const DLL: [u16; 10] = { let s = b"d3d11.dll\0"; let mut w = [0; 10]; let mut k = 0; while k < 10 { w[k] = s[k] as u16; k += 1; } w };
            type Criar = unsafe extern "system" fn(H, i32, H, u32, *const u32, u32, u32, *mut H, *mut i32, *mut H) -> i32;
            let dll = LoadLibraryW(DLL.as_ptr(), null_mut(), 0x800); // só do System32
            if dll.is_null() { return None; }
            let f = GetProcAddress(dll, c"D3D11CreateDevice".as_ptr().cast());
            if f.is_null() { return None; }
            let (mut dev, mut ctx, mut n) = (null_mut(), null_mut(), 0);
            // SINGLETHREADED | BGRA: sem travas, só esta thread usa
            if transmute::<H, Criar>(f)(null_mut(), 1, null_mut(), 0x21, null(), 0, 7, &mut dev, &mut n, &mut ctx) < 0 { return None; }
            let (dev, ctx) = (Com(dev), Com(ctx));
            let mut p = null_mut();
            if com!(qual(dev.0, &DISPOSITIVO)?.0, 7, (*mut H) -> i32, &mut p) < 0 { return None; } // GetAdapter
            let placa = Com(p);
            let mut i = 0;
            let saida = loop {
                if com!(placa.0, 7, (u32, *mut H) -> i32, i, &mut p) < 0 { return None; } // EnumOutputs
                let s = Com(p);
                let mut d = [0u32; 24];
                com!(s.0, 7, (*mut u32) -> i32, d.as_mut_ptr()); // GetDesc: o retângulo começa no byte 64
                if d[16] == 0 && d[17] == 0 && d[20] != 0 { break s; } // o principal fica em (0, 0)
                i += 1;
            };
            if com!(qual(saida.0, &SAIDA1)?.0, 22, (H, *mut H) -> i32, dev.0, &mut p) < 0 { return None; } // DuplicateOutput
            Some(Self { srv: Com(null_mut()), tex: Com(null_mut()), leve: Com(null_mut()), dup: Com(p), ctx, dev, l: 0, a: 0 })
        }
    }

    /// Espera até `ms` por imagem nova e entrega a versão reduzida.
    pub unsafe fn ler(&mut self, ms: u32, usar: impl FnOnce(&cor::Imagem)) -> Leitura {
        unsafe {
            let (mut info, mut rec) = ([0u64; 6], null_mut());
            let r = com!(self.dup.0, 8, (u32, *mut u64, *mut H) -> i32, ms, info.as_mut_ptr(), &mut rec); // AcquireNextFrame
            if r == SEM_QUADRO { return Leitura::Igual; }
            if r < 0 { return Leitura::Caiu; }
            let rec = Com(rec);
            let mudou = info[0] != 0; // LastPresentTime 0: só o ponteiro do mouse andou
            let ok = !mudou || self.reduzir(&rec).is_some();
            drop(rec);
            com!(self.dup.0, 14, () -> i32,); // ReleaseFrame
            if !ok { return Leitura::Caiu; }
            if !mudou { return Leitura::Igual; }
            let mut m: Mapa = zeroed();
            if com!(self.ctx.0, 14, (H, u32, u32, u32, *mut Mapa) -> i32, self.leve.0, 0, 1, 0, &mut m) < 0 { return Leitura::Caiu; } // Map
            let (l, a, passo) = ((self.l >> NIVEL) as usize, (self.a >> NIVEL) as usize, m.passo as usize);
            usar(&cor::Imagem { dados: core::slice::from_raw_parts(m.dados, passo * (a - 1) + l * 4), passo, l, a });
            com!(self.ctx.0, 15, (H, u32), self.leve.0, 0); // Unmap
            Leitura::Nova
        }
    }

    unsafe fn reduzir(&mut self, rec: &Com) -> Option<()> {
        unsafe {
            let tex = qual(rec.0, &TEXTURA)?;
            let mut d = Desc::default();
            com!(tex.0, 10, (*mut Desc), &mut d); // GetDesc
            if self.leve.vazio() || d.l != self.l || d.a != self.a { self.preparar(d)?; }
            com!(self.ctx.0, 46, (H, u32, u32, u32, u32, H, u32, *const u32), self.tex.0, 0, 0, 0, 0, tex.0, 0, null()); // CopySubresourceRegion
            com!(self.ctx.0, 54, (H), self.srv.0); // GenerateMips
            com!(self.ctx.0, 46, (H, u32, u32, u32, u32, H, u32, *const u32), self.leve.0, 0, 0, 0, 0, self.tex.0, NIVEL, null());
            Some(())
        }
    }

    unsafe fn preparar(&mut self, d: Desc) -> Option<()> {
        if d.l >> NIVEL < 8 || d.a >> NIVEL < 8 { return None; }
        let cheia = Desc { l: d.l, a: d.a, mips: NIVEL + 1, fatias: 1, formato: d.formato, amostras: 1, liga: 0x28, extra: 1, ..Desc::default() };
        let leve = Desc { l: d.l >> NIVEL, a: d.a >> NIVEL, mips: 1, fatias: 1, formato: d.formato, amostras: 1, uso: 3, cpu: 0x20000, ..Desc::default() };
        unsafe {
            let mut p = null_mut();
            if com!(self.dev.0, 5, (*const Desc, H, *mut H) -> i32, &cheia, null_mut(), &mut p) < 0 { return None; } // CreateTexture2D
            self.tex = Com(p);
            if com!(self.dev.0, 7, (H, H, *mut H) -> i32, self.tex.0, null_mut(), &mut p) < 0 { return None; } // CreateShaderResourceView
            self.srv = Com(p);
            if com!(self.dev.0, 5, (*const Desc, H, *mut H) -> i32, &leve, null_mut(), &mut p) < 0 { return None; }
            self.leve = Com(p);
        }
        (self.l, self.a) = (d.l, d.a);
        Some(())
    }
}
