//! Cores e protocolo da fita Robobloq, sem alocar e sem biblioteca padrão.
#![cfg_attr(not(test), no_std)]

/// LIMITE SEGURO da fita: 200 já travou a controladora por horas. Não aumente.
pub const LEDS: usize = 65;
/// Percurso da fita: LED 1 embaixo à direita, sobe a direita, topo da direita para a esquerda, desce a esquerda.
pub const DIREITA: usize = 17;
pub const TOPO: usize = 31;
pub const ESQUERDA: usize = LEDS - DIREITA - TOPO;
/// Relatório 7 do FHubLuz: id, autônomo, total, seq (4), RGB × 65.
pub const ESTADO: usize = 7 + LEDS * 3;
pub const PACOTE: usize = 7 + LEDS * 5;
pub type Cores = [[u8; 3]; LEDS];

/// Curva 2,2 com 6 bits de fração, calculada na compilação: maior y com y⁵·255⁶ ≤ x¹¹·64⁵.
/// Serve para o LED e também como "luz" da tela (o sRGB fica a menos de 1% disso).
const CURVA: [u16; 256] = {
    let mut t = [0u16; 256];
    let mut x = 0;
    while x < 256 {
        let alvo = (x as u128).pow(11) << 30;
        let (mut a, mut b) = (0u128, 255 * 64);
        while a < b {
            let m = (a + b + 1) / 2;
            if m.pow(5) * 255u128.pow(6) <= alvo { a = m } else { b = m - 1 }
        }
        t[x] = a as u16;
        x += 1;
    }
    t
};

/// Quanto de cada canal mandar (em 1/256) para a luz refletida não puxar para a cor da parede.
pub type Parede = [u16; 3];
/// O canal que a parede mais reflete é o que mais desce, no máximo até 40%: além disso a fita só ficaria fraca.
const fn parede(c: [u8; 3]) -> Parede {
    let v = [CURVA[c[0] as usize] as u32, CURVA[c[1] as usize] as u32, CURVA[c[2] as usize] as u32];
    let mut menor = v[0];
    if v[1] < menor { menor = v[1] }
    if v[2] < menor { menor = v[2] }
    let (mut g, mut j) = ([0; 3], 0);
    while j < 3 { let x = menor * 256 / v[j]; g[j] = if x < 102 { 102 } else { x as u16 }; j += 1 }
    g
}
/// Na ordem do menu: branca ou cinza, bege, amarela, rosa, vermelha, verde, azul, lilás.
pub const PAREDES: [Parede; 8] = [
    [256; 3], parede([235, 220, 190]), parede([245, 220, 130]), parede([240, 190, 200]),
    parede([190, 70, 60]), parede([170, 205, 165]), parede([150, 185, 225]), parede([200, 180, 225]),
];

/// Compensa a parede e aplica o teto de corrente: R+G+B ≤ 255. Entra em 1/64.
fn teto(v: [u32; 3], p: &Parede) -> [u8; 3] {
    let v = [v[0] * p[0] as u32 / 256, v[1] * p[1] as u32 / 256, v[2] * p[2] as u32 / 256];
    let soma = v[0] + v[1] + v[2];
    if soma > 255 * 64 { v.map(|x| (x * 255 / soma) as u8) } else { v.map(|x| (x / 64) as u8) }
}

/// Cor do Windows → cor do LED: curva e teto.
pub fn para_led(c: [u8; 3], p: &Parede) -> [u8; 3] { teto(c.map(|x| CURVA[x as usize] as u32), p) }

/// A mesma curva para valores quebrados (0 a 255), em 1/64.
fn curva(v: f32) -> f32 {
    let i = (v as usize).min(254);
    let (a, b) = (CURVA[i] as f32, CURVA[i + 1] as f32);
    a + (b - a) * (v - i as f32)
}
/// O inverso: luz em 1/64 → 0 a 255.
fn inversa(l: f32) -> f32 {
    let i = CURVA.partition_point(|x| *x as f32 <= l).clamp(1, 255);
    let (a, b) = (CURVA[i - 1] as f32, CURVA[i] as f32);
    if b > a { ((i - 1) as f32 + (l - a) / (b - a)).min(255.) } else { i as f32 }
}

/// Imagem reduzida da tela, BGRA, com `passo` bytes por linha.
pub struct Imagem<'a> { pub dados: &'a [u8], pub passo: usize, pub l: usize, pub a: usize }
impl Imagem<'_> {
    fn px(&self, x: usize, y: usize) -> &[u8] { &self.dados[y * self.passo + x * 4..][..3] }
    fn preta(&self, x0: usize, y0: usize, x1: usize, y1: usize) -> bool {
        (y0..y1).all(|y| (x0..x1).all(|x| self.px(x, y).iter().all(|v| *v <= 18)))
    }
    /// Pula a tarja preta de filme: (x0, y0, x1, y1) da imagem de verdade.
    fn miolo(&self) -> (usize, usize, usize, usize) {
        let (l, a) = (self.l, self.a);
        let (mut x0, mut y0, mut x1, mut y1) = (0, 0, l, a);
        while y0 < a / 3 && self.preta(0, y0, l, y0 + 1) { y0 += 1 }
        while y1 > a - a / 3 && self.preta(0, y1 - 1, l, y1) { y1 -= 1 }
        while x0 < l / 3 && self.preta(x0, y0, x0 + 1, y1) { x0 += 1 }
        while x1 > l - l / 3 && self.preta(x1 - 1, y0, x1, y1) { x1 -= 1 }
        if y0 >= a / 3 || x0 >= l / 3 { (0, 0, l, a) } else { (x0, y0, x1, y1) } // tela toda escura: não é tarja
    }
}

/// Jeito de seguir a tela. `lento` é o passo da suavização para mudança pequena; de `calmo` a `brusco` (0 a 255) ele
/// cresce até ir de uma vez. `vivas` é quanto uma cor viva pesa a mais que um cinza na média.
#[derive(Clone, Copy, Debug)]
pub struct Estilo { pub lento: f32, pub calmo: f32, pub brusco: f32, pub saturacao: f32, pub vivas: f32 }
pub const FILME: Estilo = Estilo { lento: 0.12, calmo: 30., brusco: 140., saturacao: 1.15, vivas: 2. };
pub const JOGO: Estilo = Estilo { lento: 0.5, calmo: 6., brusco: 40., saturacao: 1.35, vivas: 4. };
pub const VIVO: Estilo = Estilo { lento: 0.33, calmo: 12., brusco: 70., saturacao: 1.7, vivas: 8. };
/// Luz fraquinha da cena escura, já em valor de LED.
const PENUMBRA: [u8; 3] = [6, 5, 4];

/// Segue a tela: média da beirada em luz → suavização → corte do escuro → saturação → curva e teto.
pub struct Tela { alvo: [[f32; 3]; LEDS], suave: [[f32; 3]; LEDS], vazia: bool }
impl Default for Tela { fn default() -> Self { Self::NOVA } }
impl Tela {
    pub const NOVA: Self = Self { alvo: [[0.; 3]; LEDS], suave: [[0.; 3]; LEDS], vazia: true };
    const ESCURO: f32 = 255. * 0.06;

    /// Lê a beirada (10% da imagem). O peso cresce com a 4ª potência até a borda, e com o quanto a cor é viva:
    /// a média simples de cores misturadas sai lavada.
    pub fn olhar(&mut self, im: &Imagem, e: &Estilo) {
        if im.l < 8 || im.a < 8 { return; }
        let (x0, y0, x1, y1) = im.miolo();
        let (px, py) = (((x1 - x0) / 10).max(1), ((y1 - y0) / 10).max(1));
        // faixa i de n entre a e b, nunca vazia
        let faixa = |a: usize, b: usize, i: usize, n: usize| { let p = a + (b - a) * i / n; (p, (a + (b - a) * (i + 1) / n).max(p + 1)) };
        for (k, c) in self.alvo.iter_mut().enumerate() {
            let (fx, fy) = if k < DIREITA { ((x1 - px, x1), faixa(y0, y1, DIREITA - 1 - k, DIREITA)) }
                else if k < DIREITA + TOPO { (faixa(x0, x1, DIREITA + TOPO - 1 - k, TOPO), (y0, y0 + py)) }
                else { ((x0, x0 + px), faixa(y0, y1, k - DIREITA - TOPO, ESQUERDA)) };
            let (mut s, mut sp) = ([0f32; 3], 0f32);
            for y in fy.0..fy.1 {
                for x in fx.0..fx.1 {
                    // distância até o lado de dentro (a escala some na média)
                    let f = if k < DIREITA { (x - fx.0) as f32 + 0.5 } else if k < DIREITA + TOPO { (fy.1 - 1 - y) as f32 + 0.5 } else { (fx.1 - 1 - x) as f32 + 0.5 };
                    let q = im.px(x, y);
                    let croma = q[0].max(q[1]).max(q[2]) - q[0].min(q[1]).min(q[2]);
                    let p = f * f * f * f * (1. + e.vivas * croma as f32 / 255.);
                    for j in 0..3 { s[j] += CURVA[q[2 - j] as usize] as f32 * p; }
                    sp += p;
                }
            }
            *c = s.map(|v| inversa(v / sp));
        }
    }

    /// Dá um passo na suavização e grava as cores prontas. Devolve (alguma mudou, já chegou no alvo).
    pub fn passo(&mut self, e: &Estilo, penumbra: bool, p: &Parede, saida: &mut Cores) -> (bool, bool) {
        let (mut mudou, mut chegou) = (false, true);
        for ((s, a), o) in self.suave.iter_mut().zip(&self.alvo).zip(saida.iter_mut()) {
            // mudança pequena filtra; troca de verdade passa direto
            let dist = (0..3).map(|j| (a[j] - s[j]).abs()).fold(0., f32::max);
            let anda = if self.vazia || dist < 1. { 1. } else { e.lento + (1. - e.lento) * ((dist - e.calmo) / (e.brusco - e.calmo)).clamp(0., 1.) };
            chegou &= anda == 1.;
            for j in 0..3 { s[j] += anda * (a[j] - s[j]); }
            let c = Self::pronta(*s, e.saturacao, penumbra, p);
            mudou |= c != *o;
            *o = c;
        }
        self.vazia = false;
        (mudou, chegou)
    }

    fn pronta(c: [f32; 3], saturacao: f32, penumbra: bool, p: &Parede) -> [u8; 3] {
        let v = Self::acesa(c, saturacao, p);
        if !penumbra { return v; }
        // entra aos poucos conforme a cor some, para não piscar na passagem
        let falta = 24u32.saturating_sub(v[0].max(v[1]).max(v[2]) as u32);
        [0, 1, 2].map(|j| v[j] + (PENUMBRA[j] as u32 * falta / 24) as u8)
    }
    fn acesa(c: [f32; 3], saturacao: f32, p: &Parede) -> [u8; 3] {
        if c[0].max(c[1]).max(c[2]) < Self::ESCURO { return [0; 3]; }
        let luz = 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2];
        // satura só até onde nenhum canal estoura, para não mudar o matiz
        let t = c.iter().fold(saturacao, |t, v| {
            let d = v - luz;
            if d > 0. { t.min((255. - luz) / d) } else if d < 0. { t.min(-luz / d) } else { t }
        }).max(0.);
        teto(c.map(|v| curva((luz + (v - luz) * t).clamp(0., 255.)) as u32), p)
    }
}

fn soma(b: &[u8]) -> u8 { b.iter().fold(0, |s, x| s.wrapping_add(*x)) }

/// As cores que o Windows pediu, do estado do driver.
pub fn do_windows(estado: &[u8; ESTADO], p: &Parede, saida: &mut Cores) {
    for (o, c) in saida.iter_mut().zip(estado[7..].chunks_exact(3)) { *o = para_led([c[0], c[1], c[2]], p); }
}

/// Quadro de cores ("SC").
pub fn quadro(cores: &Cores, sessao: u8, p: &mut [u8; PACOTE]) {
    p[..6].copy_from_slice(&[b'S', b'C', (PACOTE >> 8) as u8, PACOTE as u8, sessao, 0x80]);
    for (k, (d, [r, g, b])) in p[6..PACOTE - 1].chunks_exact_mut(5).zip(cores).enumerate() {
        d.copy_from_slice(&[k as u8 + 1, *r, *g, *b, k as u8 + 1]);
    }
    p[PACOTE - 1] = soma(&p[..PACOTE - 1]);
}

pub fn brilho(v: u8, sessao: u8) -> [u8; 7] {
    let mut p = [b'R', b'B', 7, sessao, 0x87, v, 0];
    p[6] = soma(&p[..6]);
    p
}
pub fn desligar(sessao: u8) -> [u8; 6] {
    let mut p = [b'R', b'B', 6, sessao, 0x97, 0];
    p[5] = soma(&p[..5]);
    p
}

#[cfg(test)]
mod testes {
    use super::*;
    const NEUTRA: &Parede = &PAREDES[0];
    const L: usize = 120;
    const A: usize = 67;
    const PASSO: usize = L * 4 + 32; // a GPU deixa sobra no fim da linha

    /// A conta original do AmbiSync, em ponto flutuante.
    fn original(c: [u8; 3]) -> [u8; 3] {
        let v = c.map(|x| (x as f64 / 255.).powf(2.2) * 255.);
        let s: f64 = v.iter().sum();
        v.map(|x| (if s > 255. { x * 255. / s } else { x }) as u8)
    }
    fn tela(f: impl Fn(usize, usize) -> [u8; 3]) -> Cores {
        let mut d = vec![0u8; PASSO * A];
        for y in 0..A { for x in 0..L { let [r, g, b] = f(x, y); d[y * PASSO + x * 4..][..3].copy_from_slice(&[b, g, r]); } }
        let (mut t, mut o) = (Tela::NOVA, [[0; 3]; LEDS]);
        t.olhar(&Imagem { dados: &d, passo: PASSO, l: L, a: A }, &JOGO);
        t.passo(&JOGO, false, NEUTRA, &mut o);
        o
    }

    #[test]
    fn cor_igual_a_original() {
        for r in (0..=255).step_by(5) { for g in (0..=255).step_by(5) { for b in (0..=255).step_by(5) {
            let (a, e) = (para_led([r, g, b], NEUTRA), original([r, g, b]));
            assert!((0..3).all(|k| a[k].abs_diff(e[k]) <= 1), "{r},{g},{b}: {a:?} {e:?}");
            assert!(a.iter().map(|x| *x as u32).sum::<u32>() <= 255);
        } } }
    }
    #[test]
    fn ida_e_volta_da_curva() { for v in 0..=255 { assert!((inversa(CURVA[v] as f32) - v as f32).abs() < 3. || v < 6, "{v}"); } }
    #[test]
    fn cada_lado_no_lugar() {
        // direita vermelha, topo verde, esquerda azul, miolo branco que não pode vazar
        let o = tela(|x, y| if y < 7 { [0, 255, 0] } else if x >= 105 { [255, 0, 0] } else if x < 15 { [0, 0, 255] } else { [255; 3] });
        assert_eq!(o[0], [255, 0, 0]);
        assert_eq!(o[DIREITA - 3], [255, 0, 0]);
        assert!(o[DIREITA..DIREITA + TOPO].iter().all(|c| *c == [0, 255, 0]), "{o:?}");
        assert_eq!(o[LEDS - 1], [0, 0, 255]);
        // o topo começa pela direita, e o LED 1 é embaixo
        let o = tela(|x, y| if x >= L / 2 && y < A / 2 { [255, 0, 0] } else { [0, 0, 255] });
        assert_eq!((o[0], o[DIREITA - 1], o[DIREITA], o[DIREITA + TOPO - 1], o[LEDS - 1]), ([0, 0, 255], [255, 0, 0], [255, 0, 0], [0, 0, 255], [0, 0, 255]));
    }
    #[test]
    fn tarja_escuro_e_teto() {
        let o = tela(|_, y| if (10..A - 10).contains(&y) { [255, 0, 0] } else { [0; 3] });
        assert!(o.iter().all(|c| *c == [255, 0, 0]), "tarja: {o:?}");
        assert!(tela(|_, _| [12; 3]).iter().all(|c| *c == [0; 3]));
        assert!(tela(|_, _| [255; 3]).iter().all(|c| c.iter().map(|v| *v as u32).sum::<u32>() <= 255 && c[0] >= 84));
    }
    #[test]
    fn suaviza_e_assenta() {
        for e in [FILME, JOGO, VIVO] {
            let im = |t: &mut Tela, v: u8| t.olhar(&Imagem { dados: &vec![v; PASSO * A], passo: PASSO, l: L, a: A }, &e);
            let (mut t, mut o) = (Tela::NOVA, [[0; 3]; LEDS]);
            im(&mut t, 100);
            assert_eq!(t.passo(&e, false, NEUTRA, &mut o), (true, true)); assert_eq!(t.passo(&e, false, NEUTRA, &mut o), (false, true));
            im(&mut t, 115);
            let passos = (0..99).take_while(|_| !t.passo(&e, false, NEUTRA, &mut o).1).count();
            assert!((2..40).contains(&passos), "{e:?} {passos}");
            assert!(t.suave.iter().zip(&t.alvo).all(|(s, a)| s == a)); // chega mesmo, não para no meio
            im(&mut t, 255); // troca brusca: de uma vez, em qualquer modo
            t.passo(&e, false, NEUTRA, &mut o); assert_eq!(o[0], [85; 3], "{e:?}");
        }
    }
    #[test]
    fn filme_mais_lento_que_jogo() {
        let anda = |e: Estilo| {
            let (mut t, mut o) = (Tela::NOVA, [[0; 3]; LEDS]);
            for v in [100, 120] { t.olhar(&Imagem { dados: &vec![v; PASSO * A], passo: PASSO, l: L, a: A }, &e); t.passo(&e, false, NEUTRA, &mut o); }
            t.suave[0][0]
        };
        assert!(anda(FILME) + 4. < anda(JOGO));
    }
    #[test]
    fn cor_viva_ganha_do_cinza() {
        // xadrez de vermelho com cinza de mesma luz
        let d: Vec<u8> = (0..PASSO * A).map(|i| { let (x, y) = (i % PASSO / 4, i / PASSO); if (x + y) % 2 == 0 { 120 } else { [0, 0, 200, 0][i % 4] } }).collect();
        let vermelho = |vivas| { let (mut t, e) = (Tela::NOVA, Estilo { vivas, ..JOGO }); t.olhar(&Imagem { dados: &d, passo: PASSO, l: L, a: A }, &e); t.alvo[40][0] - t.alvo[40][1] };
        assert!(vermelho(4.) > vermelho(0.) + 20., "{} {}", vermelho(4.), vermelho(0.));
    }
    #[test]
    fn penumbra_so_no_escuro_e_sem_degrau() {
        assert_eq!(Tela::pronta([0.; 3], 1.3, true, NEUTRA), PENUMBRA);
        assert_eq!(Tela::pronta([0.; 3], 1.3, false, NEUTRA), [0; 3]);
        assert_eq!(Tela::pronta([255., 0., 0.], 1.3, true, NEUTRA), [255, 0, 0]);
        let mut antes = Tela::pronta([0.; 3], 1., true, NEUTRA)[0];
        for v in 1..=255 { let c = Tela::pronta([v as f32; 3], 1., true, NEUTRA); assert!(c[0].abs_diff(antes) <= 2, "{v}"); antes = c[0]; assert!(c.iter().map(|x| *x as u32).sum::<u32>() <= 255); }
    }
    #[test]
    fn parede_volta_a_ser_branca() {
        let cores = [[235, 220, 190], [245, 220, 130], [240, 190, 200], [170, 205, 165], [150, 185, 225], [200, 180, 225]];
        for (c, p) in cores.iter().zip([1, 2, 3, 5, 6, 7]) {
            let led = para_led([255; 3], &PAREDES[p]);
            assert!(led.iter().map(|x| *x as u32).sum::<u32>() <= 255);
            // luz da fita vezes o que a parede reflete: os três canais têm que sair parecidos
            let v = [0, 1, 2].map(|j| led[j] as f32 * CURVA[c[j] as usize] as f32);
            let (maior, menor) = (v[0].max(v[1]).max(v[2]), v[0].min(v[1]).min(v[2]));
            assert!(menor / maior > 0.6, "{p}: {v:?}");
        }
        assert_eq!(PAREDES[0], parede([255; 3]));
        assert_eq!(para_led([255, 0, 0], &PAREDES[4])[1..], [0, 0]); // cor pura continua pura
    }
    #[test]
    fn pacotes() {
        let mut e = [0; ESTADO];
        e[7..10].copy_from_slice(&[255, 0, 0]);
        let (mut p, mut c) = ([0; PACOTE], [[0; 3]; LEDS]);
        do_windows(&e, NEUTRA, &mut c);
        quadro(&c, 9, &mut p);
        assert_eq!(p[..11], [b'S', b'C', 1, 76, 9, 0x80, 1, 255, 0, 0, 1]);
        assert_eq!(p[PACOTE - 6], 65);
        assert_eq!(p[PACOTE - 1], p[..PACOTE - 1].iter().fold(0u8, |s, x| s.wrapping_add(*x)));
        assert_eq!(brilho(200, 1), [82, 66, 7, 1, 0x87, 200, (82 + 66 + 7 + 1 + 0x87 + 200u32) as u8]);
        assert_eq!(desligar(2), [82, 66, 6, 2, 0x97, (82 + 66 + 6 + 2 + 0x97u32) as u8]);
    }
}
