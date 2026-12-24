using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AmbiSync;

/// <summary>Apagar os monitores. Porte FIEL do jeito que ele aprovou no AmbiSync Python (11/out/2026,
/// monitor.py + telas.py) + pesquisa de 05/nov (docs/contexto/pesquisa-monitor-off.md).
/// Máquina de estados própria (Acesa → Escurecendo → Apagada → Acendendo → Acesa) manda na fita:
/// o Windows não avisa nada quando o apagar é pelo cabo.
/// "Mouse ou teclado": SC_MONITORPOWER pela própria janela (não broadcast); 1 s de carência para o tremor
/// do mouse/soltar da tecla (se acordar nesse tempo, reapaga); depois qualquer entrada acende.
/// "Só o atalho" (pelo cabo): monitor com DDC/CI → D6=04 (espera); sem DDC → tirado do Windows (Win+P,
/// sem gravar); Windows proibido de apagar sozinho. Volta: ciclo de sinal (apaga 1,2 s, acende) que
/// acorda o monitor em espera (o AOC NÃO volta com D6=01), depois topologia de volta + D6=01.
/// Arquivo-marca: se o FHub cair apagado pelo cabo, a próxima abertura religa.
/// Atalho 3x em 3 s = religar à força (ciclo + topologia), apagado ou não.</summary>
public sealed class Monitores
{
    // ------------------------------------------------------------ Win32
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint s);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, EnumProc p, IntPtr d);
    delegate bool EnumProc(IntPtr h, IntPtr dc, IntPtr r, IntPtr d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX i);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MONITORINFOEX { public int cbSize; public int l, t, r, b, wl, wt, wr, wb; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dev; }
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint n, [Out] PHYSICAL_MONITOR[] a);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PHYSICAL_MONITOR[] a);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte c, uint v);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte c, IntPtr t, out uint atual, out uint max);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PHYSICAL_MONITOR { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string d; }
    [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int f);
    static Guid GuidTela = new("6FE69556-704A-47A0-8F24-C28D936FDA47"); // GUID_CONSOLE_DISPLAY_STATE
    // topologia (QueryDisplayConfig / SetDisplayConfig)
    [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] struct PATH
    {
        public LUID sA; public uint sId, sMode, sFlags;
        public LUID tA; public uint tId, tMode, tech, rot, scale, rN, rD, scan; public int avail; public uint tFlags;
        public uint flags;
    } // DISPLAYCONFIG_PATH_INFO, 72 bytes
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SOURCE_NAME { public uint type, size; public LUID a; public uint id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdi; }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out uint np, out uint nm);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref uint np, [In, Out] PATH[] p, ref uint nm, [In, Out] byte[] m, IntPtr topo);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint np, [In] PATH[]? p, uint nm, [In] byte[]? m, uint f);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME r);

    const uint WM_SYSCOMMAND = 0x0112; const int SC_MONITORPOWER = 0xF170;
    const uint ES_CONTINUOUS = 0x80000000, ES_DISPLAY_REQUIRED = 0x2;

    // ------------------------------------------------------------ tempos (medidos no Python, 02 e 11/out)
    const double CARENCIA = 1.0;            // depois de apagar: entrada ignorada (tremor, soltar da tecla)
    const double QUIETO_REAPAGAR = 0.4;     // reapagar só com o mouse parado
    const double ESPERA_TECLAS = 3.0;       // espera soltar as teclas do atalho antes de apagar
    const double ESPERA_PEGAR = 2.0;        // o Windows não deu "apagou": tenta o broadcast antigo
    const double ESPERA_IMAGEM = 1.0, ESPERA_IMAGEM_CABO = 1.5, MINIMO_CABO = 1.6, MAX_ACENDER = 6.0;
    const int CICLO_SINAL_MS = 1200, ESPERA_TOPOLOGIA_MS = 1500;
    const int PIXELS_CANCELAR = 12;

    enum Fase { Acesa, Escurecendo, Apagada, Acendendo }

    public bool Animacao = true, PeloCabo = true, SoAtalho;
    /// <summary>true do começo do apagar até a imagem voltar (texto "Monitor apagado").</summary>
    public bool Apagada => _fase != Fase.Acesa;
    /// <summary>A fita apaga junto: com a tela já apagada ou esperando a imagem voltar. No escurecer e no
    /// clarear a fita segue a captura (que vê a cortina), então ela escurece e volta junto com a tela.</summary>
    public bool LedApagado => _fase is Fase.Apagada or Fase.Acendendo;
    /// <summary>0 apagada, 1 acesa, 2 esmaecida (avisos do Windows).</summary>
    public event Action<int>? TelaMudou;
    /// <summary>A fase mudou (redesenhar estado).</summary>
    public event Action? Mudou;

    readonly Action<string> _log;
    readonly string _marca;
    readonly List<Window> _cortinas = [];
    readonly List<DateTime> _toques = [];
    readonly object _travaCabo = new();
    volatile Fase _fase;
    DispatcherTimer? _tick;
    IntPtr _hwnd, _avisoTela;
    HwndSource? _janela;
    int _estadoTela = -1;       // último aviso do Windows (-1 = nenhum)
    double _t0;                 // quando a fase atual começou
    // escurecer
    POINT _cursorRef;
    // apagada
    volatile bool _peloCabo;             // este apagar é pelo cabo (bool? enquanto decide: _caboDecidindo)
    volatile bool _caboDecidindo, _caboAtivo;
    bool _viuApagar, _broadcastTentado;
    uint _entradaRef, _entradaVista; double _entradaMudouEm; int _reapagados;
    // acendendo
    double _acesaDesde = -1, _esperaImagem, _minimo;
    double _acordouPeloAtalhoEm = -99;

    public Monitores(Action<string> log, string pastaDados)
    {
        _log = log;
        _marca = Path.Combine(pastaDados, "apagado_pelo_cabo.json");
    }

    static double Agora => Environment.TickCount64 / 1000.0;

    /// <summary>Liga o aviso do Windows de tela apagada/acesa (janela invisível, também usada para apagar).
    /// Se o FHub caiu com os monitores apagados pelo cabo, religa agora.</summary>
    public void Vigiar()
    {
        var p = new HwndSourceParameters("FHub-AmbiSync-tela") { Width = 0, Height = 0, WindowStyle = 0 };
        var src = _janela = new HwndSource(p);
        src.AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool t) =>
        {
            if (msg == 0x0218 && wp == 0x8013) // WM_POWERBROADCAST / PBT_POWERSETTINGCHANGE
            {
                var dado = Marshal.ReadInt32(lp, 20);
                _estadoTela = dado;
                if (dado == 0) _viuApagar = true;
                try { TelaMudou?.Invoke(dado); } catch { }
            }
            return IntPtr.Zero;
        });
        _hwnd = src.Handle;
        _avisoTela = RegisterPowerSettingNotification(_hwnd, ref GuidTela, 0);
        if (File.Exists(_marca))
        {
            _log("monitores ficaram apagados pelo cabo na última vez: religando");
            Task.Run(() => AcenderCabo("pendente"));
        }
    }

    // ------------------------------------------------------------ entradas
    public void Alternar() { if (Apagada) Acender("botão"); else Apagar(); }

    /// <summary>Chamado pelo atalho. 3 toques em 3 s religam à força; com o escurecer em andamento, cancela;
    /// apagada, acende (nos dois modos); logo depois de acender por ele, não reapaga (aperto nervoso).</summary>
    public void ToqueAtalho()
    {
        var agora = DateTime.Now;
        _toques.Add(agora); _toques.RemoveAll(t => (agora - t).TotalSeconds > 3);
        if (_toques.Count >= 3) { _toques.Clear(); ForcarAcender(); return; }
        switch (_fase)
        {
            case Fase.Escurecendo: Cancelar("atalho de novo"); return;
            case Fase.Apagada: _acordouPeloAtalhoEm = Agora; Acender("atalho"); return;
            case Fase.Acendendo: return;
        }
        if (Agora - _acordouPeloAtalhoEm <= 3) return;
        Apagar();
    }

    public void Apagar()
    {
        if (_fase != Fase.Acesa) return;
        GetCursorPos(out _cursorRef);
        Mudar(Fase.Escurecendo);
        if (Animacao) Cortina(); else _t0 -= 0.7; // sem animação: só espera soltar as teclas
        Ligar();
    }

    void Cancelar(string motivo)
    {
        _log("apagar cancelado (" + motivo + ")");
        Mudar(Fase.Acesa);
        Clarear(.25);
    }

    // ------------------------------------------------------------ laço (50 ms enquanto não está acesa)
    void Ligar()
    {
        if (_tick != null) return;
        _tick = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };
        _tick.Tick += (_, _) => { try { Passo(); } catch (Exception e) { _log("monitor: " + e.Message); } };
        _tick.Start();
    }

    void Passo()
    {
        var agora = Agora; var dt = agora - _t0;
        switch (_fase)
        {
            case Fase.Acesa: _tick?.Stop(); _tick = null; return;
            case Fase.Escurecendo:
                GetCursorPos(out var c);
                if (Math.Abs(c.X - _cursorRef.X) + Math.Abs(c.Y - _cursorRef.Y) >= PIXELS_CANCELAR) { Cancelar("mexeu o mouse"); return; }
                if (dt < 0.7) return;
                if (dt < 0.7 + ESPERA_TECLAS && TeclaApertada()) return; // soltar a tecla seria entrada → acordaria
                Desligar();
                return;
            case Fase.Apagada: ManterApagada(agora, dt); return;
            case Fase.Acendendo:
                if (_estadoTela != 0) { if (_acesaDesde < 0) _acesaDesde = agora; } else _acesaDesde = -1;
                var pronta = _acesaDesde >= 0 && agora - _acesaDesde >= _esperaImagem && dt >= _minimo;
                if (pronta || dt >= Math.Max(MAX_ACENDER, _minimo + 4))
                {
                    if (!pronta) _log("a tela não confirmou que acendeu: tirando a cortina mesmo assim");
                    Mudar(Fase.Acesa); Clarear(.6);
                }
                return;
        }
    }

    void Desligar()
    {
        _peloCabo = SoAtalho && PeloCabo;
        _viuApagar = _estadoTela == 0; _broadcastTentado = false; _reapagados = 0;
        _entradaRef = _entradaVista = UltimaEntrada(); _entradaMudouEm = 0;
        Mudar(Fase.Apagada);
        if (_peloCabo)
        {
            SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED); // o apagar/acordar do Windows acordaria o monitor em espera
            _caboDecidindo = true; _caboAtivo = false;
            Task.Run(ApagarCabo);
        }
        else ApagarWindows();
        _log($"monitores apagados (volta com: {(SoAtalho ? "atalho" : "mouse")}{(_peloCabo ? ", pelo cabo" : "")})");
    }

    void ManterApagada(double agora, double dt)
    {
        if (_peloCabo && (_caboDecidindo || _caboAtivo)) return; // pelo cabo o Windows nem sabe; mouse não faz nada
        // o pedido não pegou (algum programa segurou a tela): tenta uma vez o jeito antigo (broadcast)
        if (!_viuApagar && !_broadcastTentado && dt >= ESPERA_PEGAR && _estadoTela != -1)
        { _broadcastTentado = true; _log("o Windows não apagou a tela: tentando de novo (broadcast)"); PostMessage(0xFFFF, WM_SYSCOMMAND, SC_MONITORPOWER, 2); }
        var e = UltimaEntrada();
        if (e != _entradaVista) { _entradaVista = e; _entradaMudouEm = agora; }
        if (!SoAtalho && dt < CARENCIA) _entradaRef = e; // tremor do mouse / soltar da tecla não conta
        var mexeu = e != _entradaRef;
        if (!SoAtalho && dt >= CARENCIA && mexeu) { Acender("mexeu"); return; }
        if (!SoAtalho && dt >= CARENCIA && _viuApagar && _estadoTela == 1) { Acender("a tela voltou"); return; }
        // carência (modo mouse) ou "só o atalho" sem cabo: a tela acordou sozinha → reapaga com o mouse parado
        var acordou = _viuApagar && _estadoTela == 1;
        // "só o atalho": reapaga na hora (outro atalho/tecla acordou a tela); no modo mouse espera o mouse parar
        if (acordou && (SoAtalho || agora - _entradaMudouEm >= QUIETO_REAPAGAR) && _reapagados < 2000)
        {
            _reapagados++; _entradaRef = e; _viuApagar = false; ApagarWindows();
            if (_reapagados <= 20 || _reapagados % 20 == 0) _log($"reapagado ({_reapagados}x, {dt:0.0} s depois de apagar)");
        }
    }

    public void Acender(string motivo)
    {
        if (_fase is Fase.Acesa or Fase.Acendendo) return;
        if (_fase == Fase.Escurecendo) { Cancelar(motivo); return; }
        var cabo = _peloCabo;
        _peloCabo = false;
        _log("acendendo (" + motivo + ")");
        _acesaDesde = -1; _esperaImagem = cabo ? ESPERA_IMAGEM_CABO : ESPERA_IMAGEM; _minimo = cabo ? MINIMO_CABO : 0;
        Mudar(Fase.Acendendo); Ligar();
        if (cabo) { SetThreadExecutionState(ES_CONTINUOUS); Task.Run(() => AcenderCabo(motivo)); }
        else Acordar();
    }

    /// <summary>Socorro: ciclo de sinal + topologia + D6=01, apagado por nós ou não.</summary>
    public void ForcarAcender()
    {
        _log("religar à força (atalho 3 vezes)");
        SetThreadExecutionState(ES_CONTINUOUS);
        _peloCabo = false;
        _acesaDesde = -1; _esperaImagem = ESPERA_IMAGEM_CABO; _minimo = MINIMO_CABO;
        if (_fase == Fase.Acesa && _cortinas.Count == 0) { Task.Run(() => AcenderCabo("à força")); return; }
        Mudar(Fase.Acendendo); Ligar();
        Task.Run(() => AcenderCabo("à força"));
    }

    void Mudar(Fase f) { _fase = f; _t0 = Agora; try { Mudou?.Invoke(); } catch { } }

    // ------------------------------------------------------------ Windows: apagar / acordar
    /// <summary>SC_MONITORPOWER 2 postado na PRÓPRIA janela (o DefWindowProc dela executa): sem broadcast, que
    /// trava em janela pendurada e deixa programa que responde 0 manter a tela acesa. Serve de qualquer thread.</summary>
    void ApagarWindows() => Energia(2);
    void Acordar()
    {
        SetThreadExecutionState(ES_DISPLAY_REQUIRED);
        Energia(-1);
        mouse_event(1, 1, 0, 0, 0); mouse_event(1, -1, 0, 0, 0);
    }
    /// <summary>Na thread da janela (ex.: Encerrar) o PostMessage só rodaria depois do Sleep do ciclo, ou nunca
    /// ao sair: lá executa na hora (SendMessage na própria thread = chamada direta).</summary>
    void Energia(int v)
    {
        if (_hwnd == IntPtr.Zero) { PostMessage(0xFFFF, WM_SYSCOMMAND, SC_MONITORPOWER, v); return; }
        if (_janela?.Dispatcher.CheckAccess() == true) SendMessage(_hwnd, WM_SYSCOMMAND, SC_MONITORPOWER, v);
        else PostMessage(_hwnd, WM_SYSCOMMAND, SC_MONITORPOWER, v);
    }
    static void NaTelaDepois(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);
    static uint UltimaEntrada() { var i = new LASTINPUTINFO { cbSize = 8 }; return GetLastInputInfo(ref i) ? i.dwTime : 0; }
    static bool TeclaApertada() { for (var vk = 1; vk < 0xFF; vk++) if (vk is not (<= 0x06 or 0x15 or 0x19) && (GetAsyncKeyState(vk) & 0x8000) != 0) return true; return false; }

    // ------------------------------------------------------------ pelo cabo (em segundo plano)
    void ApagarCabo()
    {
        lock (_travaCabo)
        {
            try
            {
                if (_fase != Fase.Apagada) return; // o acender ganhou a trava antes: nada a desfazer depois
                var com = new List<string>(); var sem = new List<string>();
                ComFisicos((h, dev) => { if (LerD6(h) != null) com.Add(dev); else sem.Add(dev); });
                if (com.Count == 0)
                {
                    _log($"pelo cabo: nenhum monitor com DDC/CI ({sem.Count}): apago pelo Windows");
                    _caboAtivo = false; _caboDecidindo = false;
                    NaTelaDepois(() => { if (_fase == Fase.Apagada) { _peloCabo = false; SetThreadExecutionState(ES_CONTINUOUS); ApagarWindows(); } });
                    return;
                }
                var tirar = sem.Except(com).Distinct().ToList();
                File.WriteAllText(_marca, "{\"tirados\":" + (tirar.Count > 0 ? "true" : "false") + "}");
                var tirou = tirar.Count > 0 && TirarDoWindows(tirar);
                if (tirou) Thread.Sleep(ESPERA_TOPOLOGIA_MS); // a troca de topologia mexe no sinal de todos
                if (_fase != Fase.Apagada) { _caboDecidindo = false; return; } // acendeu no meio: o acender desfaz
                var ok = 0;
                ComFisicos((h, _) => { if (LerD6(h) != null && SetVCPFeature(h, 0xD6, 4)) ok++; });
                _caboAtivo = true;
                _log($"pelo cabo: {ok} em espera (D6=04), {(tirou ? tirar.Count : 0)} tirado(s) do Windows");
            }
            catch (Exception e) { _log("apagar pelo cabo falhou: " + e.Message); ApagarWindows(); }
            finally { _caboDecidindo = false; }
        }
    }

    /// <summary>Ciclo de sinal ANTES de religar o monitor tirado (11/out: religado antes, ele piscava 2x).</summary>
    void AcenderCabo(string motivo)
    {
        lock (_travaCabo)
        {
            try
            {
                var tirados = false;
                try { tirados = File.Exists(_marca) && File.ReadAllText(_marca).Contains("true"); } catch { }
                ApagarWindows();
                Thread.Sleep(CICLO_SINAL_MS);
                Acordar();
                if (tirados || motivo == "à força") { var r = SetDisplayConfig(0, null, 0, null, 0x80 | 0x4); _log($"topologia: estender de volta (código {r})"); }
                var ok = 0;
                ComFisicos((h, _) => { if (LerD6(h) != null && SetVCPFeature(h, 0xD6, 1)) ok++; });
                _log($"pelo cabo: religado ({motivo}; D6=01 em {ok})");
            }
            catch (Exception e) { _log("religar pelo cabo falhou: " + e.Message); Acordar(); }
            finally { _caboAtivo = false; try { File.Delete(_marca); } catch { } }
        }
    }

    /// <summary>Tira estes monitores da área de trabalho (como Win+P), sem gravar na base do Windows.</summary>
    bool TirarDoWindows(List<string> devs)
    {
        if (GetDisplayConfigBufferSizes(2, out var np, out var nm) != 0) return false;
        var ps = new PATH[np]; var ms = new byte[64 * Math.Max(1, nm)];
        if (QueryDisplayConfig(2, ref np, ps, ref nm, ms, IntPtr.Zero) != 0) return false;
        var tirados = 0;
        for (var i = 0; i < np; i++)
            if (devs.Contains(NomeGdi(ps[i]))) { ps[i].flags &= ~1u; ps[i].sMode = 0xFFFFFFFF; ps[i].tMode = 0xFFFFFFFF; tirados++; }
        if (tirados == 0 || tirados == np) return false; // nada a tirar, ou não sobraria monitor
        var r = SetDisplayConfig(np, ps, nm, ms, 0x80 | 0x20 | 0x400); // APPLY | USE_SUPPLIED | ALLOW_CHANGES
        _log($"topologia: {tirados} monitor(es) tirado(s) do Windows (código {r})");
        return r == 0;
    }
    static string NomeGdi(PATH p)
    {
        var s = new SOURCE_NAME { type = 1, a = p.sA, id = p.sId, gdi = "" };
        s.size = (uint)Marshal.SizeOf<SOURCE_NAME>();
        return DisplayConfigGetDeviceInfo(ref s) == 0 ? s.gdi : "";
    }

    static void ComFisicos(Action<IntPtr, string> acao)
    {
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            try
            {
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(h, out var n) || n == 0) return true;
                var a = new PHYSICAL_MONITOR[n];
                if (!GetPhysicalMonitorsFromHMONITOR(h, n, a)) return true;
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), dev = "" };
                var dev = GetMonitorInfo(h, ref mi) ? mi.dev : "";
                try { foreach (var m in a) acao(m.h, dev); } finally { DestroyPhysicalMonitors(n, a); }
            }
            catch { }
            return true;
        }, IntPtr.Zero);
    }
    static uint? LerD6(IntPtr h) => GetVCPFeatureAndVCPFeatureReply(h, 0xD6, IntPtr.Zero, out var v, out _) ? v : null;

    /// <summary>Só leitura (autoteste/diagnóstico): monitores, quem responde DDC e o nome GDI casado na topologia.</summary>
    public static string Diagnostico()
    {
        var l = new List<string>();
        ComFisicos((h, dev) => l.Add($"{dev}: D6={(LerD6(h)?.ToString() ?? "sem DDC")}"));
        if (GetDisplayConfigBufferSizes(2, out var np, out var nm) == 0)
        {
            var ps = new PATH[np]; var ms = new byte[64 * Math.Max(1, nm)];
            if (QueryDisplayConfig(2, ref np, ps, ref nm, ms, IntPtr.Zero) == 0)
                for (var i = 0; i < np; i++) l.Add($"caminho {i}: {NomeGdi(ps[i])} ativo={(ps[i].flags & 1) == 1}");
        }
        return string.Join("; ", l);
    }

    // ------------------------------------------------------------ cortina de TV de tubo (cada tela)
    /// <summary>Foto de cada tela achatando em linha, a linha virando ponto, o ponto sumindo (0,6 s). A captura
    /// da fita vê a cortina, então os LEDs escurecem junto com a imagem.</summary>
    void Cortina()
    {
        foreach (var w in _cortinas) w.Close();
        _cortinas.Clear();
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
        {
            var b = s.Bounds;
            BitmapSource? foto = null;
            try
            {
                using var bmp = new System.Drawing.Bitmap(b.Width, b.Height);
                using (var g0 = System.Drawing.Graphics.FromImage(bmp)) g0.CopyFromScreen(b.Left, b.Top, 0, 0, bmp.Size);
                var hb = bmp.GetHbitmap();
                try { foto = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); foto.Freeze(); }
                finally { DeleteObject(hb); }
            }
            catch { }
            var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, Cursor = Cursors.None, Left = b.Left, Top = b.Top, Width = 10, Height = 10 };
            var g = new System.Windows.Controls.Grid();
            var preto = new System.Windows.Controls.Border { Background = Brushes.Black, Opacity = foto != null ? 1 : 0 };
            var luz = new System.Windows.Controls.Border
            {
                Background = foto != null ? new ImageBrush(foto) { Stretch = Stretch.Fill } : new SolidColorBrush(Color.FromRgb(230, 230, 235)),
                Opacity = foto != null ? 1 : 0, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1)
            };
            g.Children.Add(preto); g.Children.Add(luz); w.Content = g;
            w.Show();
            // posição em pixels físicos (monitores com escalas diferentes: o jeito WPF saía cortado no de 125%)
            SetWindowPos(new WindowInteropHelper(w).Handle, new IntPtr(-1), b.Left, b.Top, b.Width, b.Height, 0x0010 | 0x0040);
            var dur = TimeSpan.FromSeconds(.6);
            if (foto == null) preto.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.12)));
            var st = (ScaleTransform)luz.RenderTransform;
            var achata = new DoubleAnimationUsingKeyFrames { Duration = dur };
            achata.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0)));
            achata.KeyFrames.Add(new EasingDoubleKeyFrame(.004, KeyTime.FromPercent(.55), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            achata.KeyFrames.Add(new EasingDoubleKeyFrame(.004, KeyTime.FromPercent(1)));
            var encolhe = new DoubleAnimationUsingKeyFrames { Duration = dur };
            encolhe.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(.55)));
            encolhe.KeyFrames.Add(new EasingDoubleKeyFrame(.003, KeyTime.FromPercent(.85), new QuadraticEase()));
            var some = new DoubleAnimationUsingKeyFrames { Duration = dur };
            some.KeyFrames.Add(new LinearDoubleKeyFrame(foto != null ? 1 : 0, KeyTime.FromPercent(0)));
            if (foto == null) some.KeyFrames.Add(new LinearDoubleKeyFrame(.9, KeyTime.FromPercent(.15)));
            some.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.85)));
            some.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            st.BeginAnimation(ScaleTransform.ScaleYProperty, achata); st.BeginAnimation(ScaleTransform.ScaleXProperty, encolhe); luz.BeginAnimation(UIElement.OpacityProperty, some);
            _cortinas.Add(w);
        }
    }
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    void Clarear(double segundos)
    {
        foreach (var w in _cortinas.ToList())
        {
            var a = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(segundos)); a.Completed += (_, _) => w.Close();
            ((UIElement)w.Content).BeginAnimation(UIElement.OpacityProperty, a);
        }
        _cortinas.Clear();
    }

    /// <summary>Ao fechar o FHub: religa antes (pelo cabo, esperando; uma thread em fundo morreria junto).</summary>
    public void Encerrar()
    {
        _tick?.Stop(); _tick = null;
        if (_fase != Fase.Acesa)
        {
            var cabo = _peloCabo || File.Exists(_marca);
            _fase = Fase.Acesa;
            SetThreadExecutionState(ES_CONTINUOUS);
            if (cabo) AcenderCabo("fechando"); else Acordar();
        }
        foreach (var w in _cortinas) w.Close();
        _cortinas.Clear();
        if (_avisoTela != IntPtr.Zero) { UnregisterPowerSettingNotification(_avisoTela); _avisoTela = IntPtr.Zero; }
        _janela?.Dispose(); _janela = null; _hwnd = IntPtr.Zero;
    }
}
