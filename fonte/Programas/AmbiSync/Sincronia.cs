using FHub;
using System.Runtime.InteropServices;

namespace AmbiSync;

/// <summary>Ambilight: tela → cor de cada LED → fita, ~30 vezes por segundo (porte do sincronia.py + cor.py + geometria.py).
/// Percurso da fita (medido no hardware): LED 1 embaixo à direita, sobe a direita (17), topo da direita p/ esquerda (31), desce a esquerda (17).
/// Cadeia de cor: média em LUZ (linear) pesando a beirada → suavização adaptativa → corte do escuro → gama → saturação (sem estourar o matiz)
/// → curva do LED 2,2 → teto de corrente (R+G+B ≤ 255). Tarja preta (letterbox) é detectada e pulada.</summary>
public sealed class Sincronia
{
    public int Direita = 17, Topo = 31, Esquerda = 17;
    public int Monitor; public double Profundidade = .1, PesoBorda = 4, Saturacao = 1.3, Gama = 1.0, GamaLed = 2.2; public int Suavizacao = 5, CorteEscuroPct = 6, Fps = 30;
    public bool DetectarBarras = true, Comprimir = true;
    public int Total => Direita + Topo + Esquerda;

    /// <summary>Últimas cores enviadas (para a prévia da tela).</summary>
    public (byte r, byte g, byte b)[] Ultimas { get; private set; } = [];
    public double CpuMs { get; private set; }
    /// <summary>false = o último Quadro() devolveu as mesmas cores de antes (tela parada).</summary>
    public bool Mudou { get; private set; } = true;
    bool _assentada;
    (double, double, int, int, double, int, int, int, int, bool, bool) _chave;

    // a tela reduzida: pela GPU (DXGI, ~1/8, < 1 ms) ou, se não der, pelo GDI (384×216, ~7 ms por quadro)
    int L = 384, A = 216;
    Dxgi? _dx; public string Motor { get; private set; } = "";
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint op);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint ini, uint linhas, byte[] bits, ref BMI bmi, uint uso);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [StructLayout(LayoutKind.Sequential)] struct BMI { public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int x, y; public uint u, i; }

    static readonly float[] Lin = [.. Enumerable.Range(0, 256).Select(i => { var x = i / 255f; return (float)((x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4)) * 255); })];
    static float ParaSrgb(float l) { var y = Math.Clamp(l / 255f, 0, 1); return (float)((y <= .0031308 ? y * 12.92 : 1.055 * Math.Pow(y, 1 / 2.4) - .055) * 255); }

    IntPtr _tela, _mem, _bmp; BMI _bmi; byte[] _buf = new byte[384 * 216 * 4];
    float[,]? _ant;

    System.Drawing.Rectangle Bounds() { var m = System.Windows.Forms.Screen.AllScreens.OrderByDescending(s => s.Primary).ToArray(); return m[Monitor >= 0 && Monitor < m.Length ? Monitor : 0].Bounds; }
    System.Drawing.Rectangle _area;
    public void Abrir()
    {
        _area = Bounds();
        try { _dx = new Dxgi(_area); Motor = "DXGI"; _ant = null; return; } catch (Exception e) { _dx = null; Motor = "GDI (" + e.Message + ")"; }
        L = 384; A = 216; _buf = new byte[L * A * 4];
        _tela = GetDC(IntPtr.Zero); _mem = CreateCompatibleDC(_tela); _bmp = CreateCompatibleBitmap(_tela, L, A);
        SelectObject(_mem, _bmp); SetStretchBltMode(_mem, 3);
        _bmi = new BMI { biSize = 40, biWidth = L, biHeight = -A, biPlanes = 1, biBitCount = 32 };
        _ant = null;
    }
    public void Fechar() { _dx?.Dispose(); _dx = null; if (_bmp != 0) { DeleteObject(_bmp); DeleteDC(_mem); ReleaseDC(IntPtr.Zero, _tela); _bmp = 0; } }

    /// <summary>Um quadro: captura e devolve as cores prontas para a fita (já na ordem do LED 1 em diante).</summary>
    public (byte r, byte g, byte b)[] Quadro()
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Mudou = true;
        var chave = (Saturacao, Gama, Suavizacao, CorteEscuroPct, PesoBorda, Direita, Topo, Esquerda, Monitor, DetectarBarras, Comprimir);
        if (!chave.Equals(_chave)) { _chave = chave; _assentada = false; } // mexeu num ajuste: recalcula mesmo com a tela parada
        if (_dx != null)
        {
            try
            {
                var novo = _dx.Ler(_assentada ? 250 : 30); // tela parada: dorme mais; quadro novo acorda na hora de qualquer jeito
                if (novo || _buf.Length != _dx.Buf.Length) { _buf = _dx.Buf; L = _dx.L; A = _dx.A; }
                // tela parada e cores já assentadas: nada a recalcular nem a mandar
                else if (_assentada && Ultimas.Length == Total) { Mudou = false; return Ultimas; }
            }
            catch { Fechar(); Abrir(); } // tela bloqueada, troca de resolução, UAC: refaz a duplicação
        }
        else
        {
            var r = _area;
            StretchBlt(_mem, 0, 0, L, A, _tela, r.X, r.Y, r.Width, r.Height, 0x00CC0020);
            GetDIBits(_mem, _bmp, 0, (uint)A, _buf, ref _bmi, 0);
        }
        if (_buf.Length < L * A * 4) return Ultimas.Length == Total ? Ultimas : new (byte, byte, byte)[Total];
        var (x0, y0, x1, y1) = DetectarBarras ? Barras() : (0, 0, L, A);
        var cores = Extrair(x0, y0, x1, y1);
        var saida = Processar(cores);
        _assentada = saida.AsSpan().SequenceEqual(Ultimas);
        Ultimas = saida;
        CpuMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        return saida;
    }

    // -------------------------------------------------- tarja preta: linhas/colunas inteiras quase pretas nas bordas
    (int, int, int, int) Barras()
    {
        bool Preta(int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y < y1; y += 2) for (int x = x0; x < x1; x += 2) { var i = (y * L + x) * 4; if (_buf[i] > 18 || _buf[i + 1] > 18 || _buf[i + 2] > 18) return false; }
            return true;
        }
        int topo = 0, base_ = A, esq = 0, dir = L;
        while (topo < A / 3 && Preta(0, topo, L, topo + 1)) topo++;
        while (base_ > A * 2 / 3 && Preta(0, base_ - 1, L, base_)) base_--;
        while (esq < L / 3 && Preta(esq, topo, esq + 1, base_)) esq++;
        while (dir > L * 2 / 3 && Preta(dir - 1, topo, dir, base_)) dir--;
        if (topo >= A / 3 || esq >= L / 3) return (0, 0, L, A); // tela toda escura: não é tarja
        return (esq, topo, dir, base_);
    }

    static List<(int a, int b)> Faixas(int ini, int fim, int n)
    {
        var l = new List<(int, int)>(); var tot = fim - ini; if (n <= 0) return l;
        if (tot < n) { for (int i = 0; i < n; i++) { var a = ini + i * Math.Max(tot, 1) / n; l.Add((a, Math.Min(fim, a + 1))); } return l; }
        int b = tot / n, resto = tot % n, pos = ini;
        for (int i = 0; i < n; i++) { var t = b + (i < resto ? 1 : 0); l.Add((pos, pos + t)); pos += t; }
        return l;
    }

    readonly Dictionary<int, double[]> _tabelas = [];
    double _tabelasBorda = double.NaN;
    double[] Pesos(int n)
    {
        if (_tabelasBorda != PesoBorda) { _tabelasBorda = PesoBorda; _tabelas.Clear(); }
        if (!_tabelas.TryGetValue(n, out var t))
        {
            t = new double[n];
            for (int k = 0; k < n; k++) { var f = (k + .5) / n; t[k] = PesoBorda > 0 ? Math.Pow(f, PesoBorda) : 1; }
            _tabelas[n] = t;
        }
        return t;
    }

    float[,] Extrair(int X0, int Y0, int X1, int Y1)
    {
        int w = X1 - X0, h = Y1 - Y0, px = Math.Max(1, (int)(w * Profundidade)), py = Math.Max(1, (int)(h * Profundidade));
        var reg = new List<(int x0, int y0, int x1, int y1, char lado)>();
        foreach (var (a, b) in Enumerable.Reverse(Faixas(Y0, Y1, Direita))) reg.Add((X1 - px, a, X1, b, 'd'));
        foreach (var (a, b) in Enumerable.Reverse(Faixas(X0, X1, Topo))) reg.Add((a, Y0, b, Y0 + py, 't'));
        foreach (var (a, b) in Faixas(Y0, Y1, Esquerda)) reg.Add((X0, a, X0 + px, b, 'e'));
        var c = new float[reg.Count, 3];
        for (int k = 0; k < reg.Count; k++)
        {
            var (x0, y0, x1, y1, lado) = reg[k];
            double sr = 0, sg = 0, sb = 0, sp = 0;
            // o peso só depende da distância até a beirada (uma dimensão): tabela em vez de Math.Pow por pixel
            var horiz = lado != 't'; var n = horiz ? x1 - x0 : y1 - y0;
            var pesos = Pesos(n);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    var p = pesos[lado == 'd' ? x - x0 : lado == 'e' ? x1 - 1 - x : y1 - 1 - y];
                    var i = (y * L + x) * 4;
                    sb += Lin[_buf[i]] * p; sg += Lin[_buf[i + 1]] * p; sr += Lin[_buf[i + 2]] * p; sp += p;
                }
            if (sp > 0) { c[k, 0] = ParaSrgb((float)(sr / sp)); c[k, 1] = ParaSrgb((float)(sg / sp)); c[k, 2] = ParaSrgb((float)(sb / sp)); }
        }
        return c;
    }

    (byte, byte, byte)[] Processar(float[,] c)
    {
        int n = c.GetLength(0);
        // suavização adaptativa: mudança pequena filtra, troca de verdade passa direto
        if (_ant == null || _ant.GetLength(0) != n) _ant = (float[,])c.Clone();
        else
        {
            var aLento = 2.0 / (Math.Max(1, Suavizacao) + 1.0);
            for (int i = 0; i < n; i++)
            {
                var dist = Math.Max(Math.Abs(c[i, 0] - _ant[i, 0]), Math.Max(Math.Abs(c[i, 1] - _ant[i, 1]), Math.Abs(c[i, 2] - _ant[i, 2])));
                var peso = Math.Clamp((dist - 12.0) / (70.0 - 12.0), 0, 1);
                var a = (float)(aLento + (1 - aLento) * peso);
                for (int k = 0; k < 3; k++) _ant[i, k] += a * (c[i, k] - _ant[i, k]);
            }
        }
        var s = new (byte, byte, byte)[n];
        for (int i = 0; i < n; i++)
        {
            double r = _ant[i, 0], g = _ant[i, 1], b = _ant[i, 2];
            if (CorteEscuroPct > 0 && Math.Max(r, Math.Max(g, b)) < 255.0 * CorteEscuroPct / 100) { s[i] = (0, 0, 0); continue; }
            if (Math.Abs(Gama - 1) > .001) { r = Math.Pow(Math.Clamp(r / 255, 0, 1), Gama) * 255; g = Math.Pow(Math.Clamp(g / 255, 0, 1), Gama) * 255; b = Math.Pow(Math.Clamp(b / 255, 0, 1), Gama) * 255; }
            if (Math.Abs(Saturacao - 1) > .001)
            {
                var luz = .299 * r + .587 * g + .114 * b; double lim = double.PositiveInfinity;
                foreach (var v in new[] { r, g, b }) { var d = v - luz; if (d > 0) lim = Math.Min(lim, (255 - luz) / d); else if (d < 0) lim = Math.Min(lim, -luz / d); }
                var t = Math.Max(0, Math.Min(Saturacao, lim));
                r = luz + (r - luz) * t; g = luz + (g - luz) * t; b = luz + (b - luz) * t;
            }
            if (Math.Abs(GamaLed - 1) > .001) { r = Math.Pow(Math.Clamp(r / 255, 0, 1), GamaLed) * 255; g = Math.Pow(Math.Clamp(g / 255, 0, 1), GamaLed) * 255; b = Math.Pow(Math.Clamp(b / 255, 0, 1), GamaLed) * 255; }
            var soma = r + g + b;
            if (Comprimir && soma > 255) { var f = 255 / soma; r *= f; g *= f; b *= f; }
            s[i] = ((byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(b, 0, 255));
        }
        return s;
    }
}
