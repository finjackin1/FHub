//! O ícone: um monitor com pé e a luz colorida saindo por trás. Desenhado em conta, no tamanho exato que a tela pede,
//! para ficar nítido em 16 px. Sem arquivo.

/// Cor e opacidade (0 a 1) de um ponto; o desenho vive num quadrado de 32×32.
fn ponto(x: f32, y: f32) -> ([f32; 3], f32) {
    let dentro = |x0: f32, y0: f32, x1: f32, y1: f32| x >= x0 && x < x1 && y >= y0 && y < y1;
    // medidas pares: em 16 px cada borda cai certinho num pixel
    if dentro(8., 8., 24., 18.) { return ([24., 26., 34.], 1.); }
    if dentro(6., 6., 26., 20.) { return ([225., 228., 235.], 1.); }
    if dentro(14., 20., 18., 26.) || dentro(10., 26., 22., 28.) { return ([150., 155., 168.], 1.); } // o pé aparece em barra clara e escura
    // o brilho: azul à esquerda, rosa em cima, laranja à direita, sumindo com a distância da tela
    let (dx, dy) = ((6. - x).max(x - 26.).max(0.), (6. - y).max(y - 20.).max(0.));
    let d2 = (dx * dx + dy * dy) / 40.;
    if d2 >= 1. { return ([0.; 3], 0.); }
    const CORES: [[f32; 3]; 4] = [[0., 150., 255.], [150., 70., 255.], [255., 50., 150.], [255., 150., 0.]];
    let t = (x / 32. * 3.).clamp(0., 2.999);
    let (i, f) = (t as usize, t - t as usize as f32);
    let c = [0, 1, 2].map(|j| CORES[i][j] + (CORES[i + 1][j] - CORES[i][j]) * f);
    (c, 1. - d2)
}

/// Preenche `px` (n×n, BGRA) com 4×4 amostras por pixel.
pub fn pintar(n: usize, px: &mut [u32]) {
    for (k, p) in px[..n * n].iter_mut().enumerate() {
        let (mut c, mut a) = ([0f32; 3], 0f32);
        for s in 0..16 {
            let em = |q: usize, s: usize| (q as f32 + (s as f32 + 0.5) / 4.) * 32. / n as f32;
            let (cor, op) = ponto(em(k % n, s % 4), em(k / n, s / 4));
            for j in 0..3 { c[j] += cor[j] * op; }
            a += op;
        }
        *p = if a > 0. { let v = c.map(|x| (x / a) as u32); ((a / 16. * 255.) as u32) << 24 | v[0] << 16 | v[1] << 8 | v[2] } else { 0 };
    }
}
