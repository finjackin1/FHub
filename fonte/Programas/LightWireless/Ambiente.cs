using System.Runtime.InteropServices;

namespace LightWireless;

/// <summary>Luz da tela (ambilight) e luz da música → (h 0-360, s 0-1000, v 10-1000) ~20 vezes por segundo pelo DP 28.
/// Porte fiel do ambiente.py do LightWireless: tela reduzida a 48×27 pelo Windows (StretchBlt), música pelo medidor de pico
/// do Windows (o da barrinha do mixer) e, no estilo Graves, captura em loopback com passa-baixa de 140 Hz. Nada é gravado.</summary>
public abstract class Efeito
{
    public const int EnvioHz = 20, VMin = 10;
    protected readonly Action<int, int, int> AoCor;
    Thread? _t; protected volatile bool Parar;
    public string Erro { get; protected set; } = "";
    protected Efeito(Action<int, int, int> aoCor) { AoCor = aoCor; }
    public Efeito Iniciar() { Parar = false; _t = new Thread(() => { try { Rodar(); } catch (Exception e) { Erro = e.Message; } }) { IsBackground = true }; _t.Start(); return this; }
    public void Encerrar() { Parar = true; _t?.Join(1000); }
    public bool Rodando => _t is { IsAlive: true } && !Parar;
    protected abstract void Rodar();

    public static double MisturarH(double a, double b, double t) { var d = ((b - a + 540) % 360) - 180; return ((a + d * t) % 360 + 360) % 360; }
    protected static bool Mudou((int h, int s, int v) a, (int h, int s, int v) b, bool fino = false)
    {
        var dh = Math.Abs(((a.h - b.h + 180) % 360 + 360) % 360 - 180);
        return fino ? dh >= 1 || Math.Abs(a.s - b.s) >= 5 || Math.Abs(a.v - b.v) >= 3 : dh >= 2 || Math.Abs(a.s - b.s) >= 15 || Math.Abs(a.v - b.v) >= 12;
    }
}

public sealed class Tela(Action<int, int, int> aoCor, int monitor, string resposta, double vivacidade, double minimo) : Efeito(aoCor)
{
    public string Resposta = resposta; public double Vivacidade = vivacidade, Minimo = minimo;
    static readonly Dictionary<string, double> Respostas = new() { ["suave"] = .22, ["media"] = .45, ["rapida"] = .8 };
    const int L = 48, A = 27;

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint op);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint ini, uint linhas, byte[] bits, ref BITMAPINFOHEADER bmi, uint uso);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int biX, biY; public uint biClrUsed, biClrImportant; }

    public static List<System.Drawing.Rectangle> Monitores() =>
        [.. System.Windows.Forms.Screen.AllScreens.OrderByDescending(s => s.Primary).Select(s => s.Bounds)];

    protected override void Rodar()
    {
        var mons = Monitores(); var r = mons[monitor >= 0 && monitor < mons.Count ? monitor : 0];
        // pela GPU (DXGI, < 1 ms) quando der; senão GDI (~7 ms por leitura)
        FHub.Dxgi? dx = null; try { dx = new FHub.Dxgi(r); } catch { }
        if (dx != null) { try { RodarDxgi(dx); } finally { dx.Dispose(); } return; }
        var tela = GetDC(IntPtr.Zero); var mem = CreateCompatibleDC(tela); var bmp = CreateCompatibleBitmap(tela, L, A);
        SelectObject(mem, bmp); SetStretchBltMode(mem, 3);
        var bmi = new BITMAPINFOHEADER { biSize = 40, biWidth = L, biHeight = -A, biPlanes = 1, biBitCount = 32 };
        var buf = new byte[L * A * 4];
        double[]? atual = null; (int, int, int)? ultimo = null;
        try
        {
            while (!Parar)
            {
                var t0 = Environment.TickCount64;
                StretchBlt(mem, 0, 0, L, A, tela, r.X, r.Y, r.Width, r.Height, 0x00CC0020);
                GetDIBits(mem, bmp, 0, A, buf, ref bmi, 0);
                var alvo = CorDaImagem(buf);
                atual = Passo(atual, alvo, Respostas.GetValueOrDefault(Resposta, .45));
                var s = Math.Clamp(atual[1] * Vivacidade, 0, 1); var v = Math.Max(Minimo, Math.Pow(atual[2], .8));
                var envio = ((int)atual[0] % 360, (int)(s * 1000), Math.Max(VMin, (int)(Math.Min(1, v) * 1000)));
                if (ultimo == null || Mudou(ultimo.Value, envio)) { AoCor(envio.Item1, envio.Item2, envio.Item3); ultimo = envio; }
                var resta = 1000 / EnvioHz - (int)(Environment.TickCount64 - t0);
                if (resta > 0) Thread.Sleep(resta);
            }
        }
        finally { DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, tela); }
    }

    void RodarDxgi(FHub.Dxgi dx)
    {
        double[]? atual = null; (int, int, int)? ultimo = null; var amostra = new byte[L * A * 4];
        while (!Parar)
        {
            var t0 = Environment.TickCount64;
            try { dx.Ler(40); } catch { return; }
            if (dx.Buf.Length >= dx.L * dx.A * 4 && dx.L > 0)
            {
                // reduz 240×135 → 48×27 pegando pontos espalhados (igual à amostra do GDI)
                for (int y = 0; y < A; y++) for (int x = 0; x < L; x++) { var sx = x * dx.L / L; var sy = y * dx.A / A; Array.Copy(dx.Buf, (sy * dx.L + sx) * 4, amostra, (y * L + x) * 4, 4); }
                var alvo = CorDaImagem(amostra);
                atual = Passo(atual, alvo, Respostas.GetValueOrDefault(Resposta, .45));
                var s = Math.Clamp(atual[1] * Vivacidade, 0, 1); var v = Math.Max(Minimo, Math.Pow(atual[2], .8));
                var envio = ((int)atual[0] % 360, (int)(s * 1000), Math.Max(VMin, (int)(Math.Min(1, v) * 1000)));
                if (ultimo == null || Mudou(ultimo.Value, envio)) { AoCor(envio.Item1, envio.Item2, envio.Item3); ultimo = envio; }
            }
            var resta = 1000 / EnvioHz - (int)(Environment.TickCount64 - t0);
            if (resta > 0) Thread.Sleep(resta);
        }
    }

    /// <summary>Cor dominante: pixel colorido e claro pesa mais; matiz médio por vetor.</summary>
    static double[] CorDaImagem(byte[] bgra)
    {
        double sx = 0, sy = 0, peso = 0, somaV = 0; var n = bgra.Length / 4;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
            var (h, s, v) = Hsv(r, g, b);
            somaV += v; var p = s * v * v;
            if (p > .002) { var a = h * 2 * Math.PI; sx += Math.Cos(a) * p; sy += Math.Sin(a) * p; peso += p; }
        }
        var vMed = somaV / Math.Max(1, n);
        if (peso < .01 * n) return [0, 0, vMed];
        var hh = (Math.Atan2(sy, sx) * 180 / Math.PI + 360) % 360;
        var forca = Math.Sqrt(sx * sx + sy * sy) / peso;
        return [hh, Math.Clamp(.35 + .65 * forca, 0, 1), Math.Max(vMed, .15)];
    }
    static (double h, double s, double v) Hsv(double r, double g, double b)
    {
        var max = Math.Max(r, Math.Max(g, b)); var min = Math.Min(r, Math.Min(g, b)); var d = max - min;
        double h = 0;
        if (d > 0) h = max == r ? ((g - b) / d % 6 + 6) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h / 6, max == 0 ? 0 : d / max, max);
    }
    static double[] Passo(double[]? atual, double[] alvo, double basee)
    {
        if (atual == null) return [.. alvo];
        var (hh, ss, vv) = (alvo[0], alvo[1], alvo[2]);
        var dh = ss > .05 ? Math.Abs(((hh - atual[0] + 180) % 360 + 360) % 360 - 180) : 0;
        var corte = dh > 60 || Math.Abs(vv - atual[2]) > .35;
        var a = corte ? Math.Max(basee, .85) : basee;
        var av = vv > atual[2] ? Math.Min(1, a * 1.4) : a;
        if (ss > .05) atual[0] = MisturarH(atual[0], hh, a);
        atual[1] += (ss - atual[1]) * a; atual[2] += (vv - atual[2]) * av;
        return atual;
    }
}

public sealed class Musica(Action<int, int, int> aoCor, string estilo, string paleta, int intensidade) : Efeito(aoCor)
{
    public static readonly (string id, string nome)[] Estilos = [("graves", "Graves"), ("pulso", "Pulso"), ("classico", "Clássico"), ("flash", "Flash"), ("fogos", "Fogos"), ("onda", "Onda")];
    public static readonly Dictionary<string, (string nome, double[] h)> Paletas = new()
    {
        ["arcoiris"] = ("Arco-íris", [0, 60, 120, 180, 240, 300]), ["quente"] = ("Quente", [350, 10, 25, 40, 55]),
        ["frio"] = ("Frio", [170, 195, 220, 250, 275]), ["neon"] = ("Neon", [300, 185, 275, 330, 150]),
    };
    static readonly Dictionary<int, (double piso, double forca)> Intensidades = new() { [1] = (.45, .70), [2] = (.28, .85), [3] = (.14, 1), [4] = (.04, 1) };

    public string Estilo = estilo, Paleta = paleta; public int Intensidade = intensidade;
    double _pos, _env, _clarao, _fase, _hG = Random.Shared.NextDouble() * 360, _hAlvo, _tTroca;
    const double Base = .35, CorFraca = .55, TrocaS = 6;

    static double CorDaPaleta(string p, double pos)
    {
        var h = Paletas.GetValueOrDefault(p, Paletas["arcoiris"]).h; var n = h.Length;
        pos = (pos % n + n) % n; var i = (int)pos;
        return MisturarH(h[i], h[(i + 1) % n], pos - i);
    }

    (double h, int s, int v) Quadro(double nivel, bool batida, double dt)
    {
        var (p, f) = Intensidades.GetValueOrDefault(Intensidade, Intensidades[2]);
        var a = nivel > _env ? .6 : .25;
        _env += (nivel - _env) * Math.Min(1, a * dt * 30);
        if (batida) _clarao = 1;
        _clarao *= Math.Exp(-dt / (Estilo == "fogos" ? .45 : .22));
        double s = 1000, v;
        switch (Estilo)
        {
            case "pulso": if (batida) _pos += 1; v = p + (1 - p) * Math.Min(1, Math.Pow(_env, .8)) * f; break;
            case "classico": _pos += dt * (.12 + .9 * _env); v = p + (1 - p) * Math.Min(1, Math.Pow(_env, .7)) * f * .9 + .1 * _clarao; break;
            case "flash": if (batida) _pos += 1; v = p * .6 + (1 - p * .6) * _clarao * f; break;
            case "fogos": if (batida) _pos = Random.Shared.NextDouble() * 12; v = p * .5 + (1 - p * .5) * _clarao * f; s = 1000 * (1 - .55 * _clarao * _clarao); break;
            case "graves":
                _tTroca -= dt;
                if (_tTroca <= 0) { _tTroca = TrocaS * (.7 + Random.Shared.NextDouble() * .6); _hAlvo = (_hG + 70 + Random.Shared.NextDouble() * 180) % 360; }
                _hG = MisturarH(_hG, _hAlvo, Math.Min(1, dt / Math.Max(.3, TrocaS * .45)));
                v = Base + (1 - Base) * Math.Min(1, Math.Pow(_env, .85)); s = 1000 * CorFraca; break;
            default:
                _fase += dt * (.8 + 2 * _env); _pos += dt * (.25 + .8 * _env);
                var resp = .5 + .5 * Math.Sin(_fase * 2);
                v = p + (1 - p) * (.35 * resp + .65 * Math.Min(1, Math.Pow(_env, .8))) * f; break;
        }
        var h = Estilo == "graves" ? _hG : CorDaPaleta(Paleta, _pos);
        return (h, (int)s, Math.Max(VMin, (int)(Math.Min(1, v) * 1000)));
    }

    protected override void Rodar()
    {
        var med = new Medidor(); Graves? gr = null;
        try
        {
            med.Abrir();
            double teto = .2, media = 0; long ultimaBatida = 0, reabrir = Environment.TickCount64 + 5000, ultimoT = 0, antes = Environment.TickCount64;
            (int, int, int)? ultimo = null;
            while (!Parar)
            {
                var t0 = Environment.TickCount64;
                var graves = Estilo == "graves";
                double pico; try { pico = med.Pico(); } catch { pico = 0; }
                if (graves && gr == null) { try { gr = new Graves(); gr.Abrir(); } catch { gr = null; graves = false; } }
                if (!graves && gr != null) { gr.Fechar(); gr = null; }
                if (graves && gr != null) { try { pico = gr.Ler(); } catch { gr.Fechar(); gr = null; } }
                if (t0 >= reabrir) { reabrir = t0 + 5000; try { med.Abrir(); gr?.Abrir(); } catch { } }
                var comGraves = graves && gr != null;
                var piso = comGraves ? .012 : .05;
                teto = Math.Max(pico, Math.Max(teto * .995, piso));
                var nivel = Math.Min(1, pico / teto);
                media += (nivel - media) * .08;
                var batida = nivel > .35 && nivel > media * 1.3 && t0 - ultimaBatida > 180;
                if (batida) ultimaBatida = t0;
                var dt = Math.Max(.001, (t0 - antes) / 1000.0); antes = t0;
                var muda = comGraves ? .0004 : .003;
                var (h, s, v) = Quadro(pico >= muda ? nivel : 0, batida, dt);
                if (pico < muda) v = comGraves ? (int)(Base * 1000) : 60;
                var envio = ((int)h % 360, s, v);
                if ((ultimo == null || Mudou(ultimo.Value, envio, true)) && t0 - ultimoT >= 900 / EnvioHz) { AoCor(envio.Item1, envio.Item2, envio.Item3); ultimo = envio; ultimoT = t0; }
                var resta = 25 - (int)(Environment.TickCount64 - t0);
                if (resta > 0) Thread.Sleep(resta);
            }
        }
        finally { med.Fechar(); gr?.Fechar(); }
    }
}

// ------------------------------------------------------------ áudio do Windows (Core Audio por COM, sem biblioteca)
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { int EnumAudioEndpoints(int f, int m, out IntPtr d); int GetDefaultAudioEndpoint(int fluxo, int papel, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioMeterInformation { int GetPeakValue(out float v); }
[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    int Initialize(int modo, int flags, long buffer, long periodo, IntPtr formato, IntPtr sessao);
    int GetBufferSize(out uint n); int GetStreamLatency(out long l); int GetCurrentPadding(out uint p);
    int IsFormatSupported(int m, IntPtr f, out IntPtr c); int GetMixFormat(out IntPtr f); int GetDevicePeriod(out long a, out long b);
    int Start(); int Stop(); int Reset(); int SetEventHandle(IntPtr h);
    int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioCaptureClient { int GetBuffer(out IntPtr dados, out uint quadros, out uint flags, out long pos, out long qpc); int ReleaseBuffer(uint quadros); int GetNextPacketSize(out uint n); }
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

sealed class Medidor
{
    IAudioMeterInformation? _m;
    public void Abrir()
    {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        en.GetDefaultAudioEndpoint(0, 1, out var dev);
        var iid = typeof(IAudioMeterInformation).GUID;
        dev.Activate(ref iid, 0x17, IntPtr.Zero, out var o);
        _m = (IAudioMeterInformation)o;
    }
    public double Pico() { if (_m == null) return 0; _m.GetPeakValue(out var v); return v; }
    public void Fechar() { if (_m != null) Marshal.ReleaseComObject(_m); _m = null; }
}

sealed class Graves
{
    IAudioClient? _cli; IAudioCaptureClient? _cap;
    int _canais = 2; bool _flut = true; double _a = .02, _y1, _y2;
    public void Abrir()
    {
        Fechar();
        var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        en.GetDefaultAudioEndpoint(0, 1, out var dev);
        var iid = typeof(IAudioClient).GUID;
        dev.Activate(ref iid, 0x17, IntPtr.Zero, out var o);
        _cli = (IAudioClient)o;
        _cli.GetMixFormat(out var fmt);
        var tag = (ushort)Marshal.ReadInt16(fmt); _canais = Marshal.ReadInt16(fmt, 2); var taxa = Marshal.ReadInt32(fmt, 4); var bits = Marshal.ReadInt16(fmt, 14);
        _flut = tag == 3 || (tag == 0xFFFE && Marshal.ReadInt32(fmt, 24) == 3);
        if (!((_flut && bits == 32) || (!_flut && bits == 16))) throw new NotSupportedException("formato de áudio não suportado");
        _a = 1 - Math.Exp(-2 * Math.PI * 140.0 / taxa);
        Marshal.ThrowExceptionForHR(_cli.Initialize(0, 0x20000, 1_000_000, 0, fmt, IntPtr.Zero));
        var iidc = typeof(IAudioCaptureClient).GUID;
        _cli.GetService(ref iidc, out var c);
        _cap = (IAudioCaptureClient)c;
        _cli.Start();
    }
    public double Ler()
    {
        if (_cap == null) return 0;
        double tot = 0; long n = 0;
        while (true)
        {
            _cap.GetNextPacketSize(out var qtd); if (qtd == 0) break;
            _cap.GetBuffer(out var p, out var quadros, out var flags, out _, out _);
            try
            {
                for (int i = 0; i < quadros; i++)
                {
                    double x = (flags & 2) != 0 || p == IntPtr.Zero ? 0 : _flut ? BitConverter.Int32BitsToSingle(Marshal.ReadInt32(p, i * _canais * 4)) : Marshal.ReadInt16(p, i * _canais * 2) / 32768.0;
                    _y1 += _a * (x - _y1); _y2 += _a * (_y1 - _y2); tot += _y2 * _y2;
                }
                n += quadros;
            }
            finally { _cap.ReleaseBuffer(quadros); }
        }
        return n > 0 ? Math.Sqrt(tot / n) : 0;
    }
    public void Fechar()
    {
        try { _cli?.Stop(); } catch { }
        if (_cap != null) Marshal.ReleaseComObject(_cap);
        if (_cli != null) Marshal.ReleaseComObject(_cli);
        _cap = null; _cli = null;
    }
}
