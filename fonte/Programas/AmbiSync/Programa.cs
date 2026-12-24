using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using FHub;

[assembly: ProgramaFHub(typeof(AmbiSync.Programa), FHub.Versao.Contrato)]

namespace AmbiSync;

public sealed class Config
{
    public bool Ligada { get; set; } = true;
    public int Brilho { get; set; } = 200;
    public double Saturacao { get; set; } = 1.3;
    public double Gama { get; set; } = 1.0;
    public int Monitor { get; set; } = 0;
    public bool SegueMonitor { get; set; } = true;
    /// <summary>mouse | atalho</summary>
    public string VoltaCom { get; set; } = "mouse";
    public bool PeloCabo { get; set; } = true;
    public bool Animacao { get; set; } = true;
    public int Direita { get; set; } = 17;
    public int Topo { get; set; } = 31;
    public int Esquerda { get; set; } = 17;
    public int Suavizacao { get; set; } = 5;
    public int CorteEscuro { get; set; } = 6;
    public double PesoBorda { get; set; } = 4;
    public Dictionary<string, string> AtalhosAntigos { get; set; } = [];
    static string Tecla(string t) => string.Join("+", t.Split('+').Select(p => p.Length == 0 ? p : char.ToUpper(p[0]) + p[1..]));

    string _arq = "";
    static readonly JsonSerializerOptions Op = new() { WriteIndented = true };
    public static Config Ler(string pasta, Action<string> log)
    {
        var arq = Path.Combine(pasta, "config.json"); Config c;
        try { c = File.Exists(arq) ? JsonSerializer.Deserialize<Config>(File.ReadAllText(arq), Op) ?? new() : Importar(log) ?? new(); } catch { c = new(); }
        c._arq = arq; if (!File.Exists(arq)) c.Gravar();
        // limite seguro da fita (65 LEDs): nunca passa, nem com config mexida à mão
        if (c.Direita + c.Topo + c.Esquerda > Protocolo.LimiteSeguroLeds) { c.Direita = 17; c.Topo = 31; c.Esquerda = 17; }
        return c;
    }
    public void Gravar() { try { var t = _arq + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(this, Op)); File.Move(t, _arq, true); } catch { } }
    static Config? Importar(Action<string> log)
    {
        var arq = Directory.Exists(@"A:\Documentos\Claude-Projects\AmbiSync\dist") ? Directory.GetFiles(@"A:\Documentos\Claude-Projects\AmbiSync\dist", "config.json", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime).FirstOrDefault() : null;
        if (arq == null) return null;
        try
        {
            var j = JsonNode.Parse(File.ReadAllText(arq))!.AsObject();
            double D(JsonNode? n, double p) => n?.GetValueKind() == JsonValueKind.Number ? n.GetValue<double>() : p;
            bool B(JsonNode? n, bool p) => n?.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => p };
            var c = new Config();
            if (j["dispositivo"] is JsonObject d) { c.Brilho = (int)D(d["brilho"], 200); c.Direita = (int)D(d["leds_direita"], 17); c.Topo = (int)D(d["leds_topo"], 31); c.Esquerda = (int)D(d["leds_esquerda"], 17); }
            if (j["captura"] is JsonObject ca) { c.Monitor = (int)D(ca["monitor"], 0); c.PesoBorda = D(ca["peso_borda"], 4); }
            if (j["cor"] is JsonObject co) { c.Saturacao = D(co["saturacao"], 1.3); c.Gama = D(co["gama"], 1); c.Suavizacao = (int)D(co["suavizacao"], 5); c.CorteEscuro = (int)D(co["apagar_abaixo_de_pct"], 6); }
            if (j["app"] is JsonObject ap) { c.SegueMonitor = B(ap["fita_segue_monitor"], true); c.VoltaCom = ap["monitor_volta_com"]?.GetValue<string>() == "atalho" ? "atalho" : "mouse"; c.Ligada = ap["modo"]?.GetValue<string>() != "desligado"; }
            if (j["app"] is JsonObject a2) foreach (var (k, id) in new[] { ("atalho_monitor", "monitor"), ("atalho_fita", "fita"), ("atalho_brilho_mais", "brilho_mais"), ("atalho_brilho_menos", "brilho_menos") })
                    if (a2[k]?.GetValueKind() == JsonValueKind.String && a2[k]!.GetValue<string>() is { Length: > 0 } s) c.AtalhosAntigos[id] = Tecla(s);
            log($"importei as opções do AmbiSync antigo ({Path.GetDirectoryName(arq)})");
            return c;
        }
        catch (Exception e) { log("não importei o AmbiSync antigo: " + e.Message); return null; }
    }
}

/// <summary>AmbiSync no FHub: fita RGBIC do monitor (Robobloq, USB) seguindo a tela, e apagar monitores. Tela = proposta C.</summary>
public sealed class Programa : IPrograma
{
    public string Id => "ambisync";
    public string Nome => "AmbiSync";
    public string Curto => "Fita de LED";
    public string Versao => "1.2.0";
    public string Cor => "#5DE1FF";
    public string CorEscura => "#12303A";
    public string Icone => "monitor";
    public string Usa => "USB";

    IHub _hub = null!; Config _c = null!; Monitores _mon = null!;
    readonly Sincronia _sinc = new();
    Thread? _t; volatile bool _parar, _telaApagada, _mandarBrilho = true;
    volatile Fita? _fita; string _erroFita = "";

    public void Iniciar(IHub hub)
    {
        _hub = hub; _c = Config.Ler(hub.PastaDados, hub.Log);
        Aplicar();
        _mon = new Monitores(hub.Log, hub.PastaDados) { Animacao = _c.Animacao, PeloCabo = _c.PeloCabo, SoAtalho = true };   // sempre: nenhuma entrada (teclado, mouse, outros atalhos) acende o monitor
        _mon.TelaMudou += e => { _telaApagada = e == 0; hub.Log(e == 0 ? "tela apagou" : "tela acendeu"); hub.EstadoMudou(); };
        _mon.Mudou += hub.EstadoMudou;
        if (hub.Teste) return;
        _mon.Vigiar();
        _t = new Thread(Rodar) { IsBackground = true, Name = "ambisync", Priority = ThreadPriority.AboveNormal };
        _t.Start();
    }
    void Aplicar()
    {
        _sinc.Direita = _c.Direita; _sinc.Topo = _c.Topo; _sinc.Esquerda = _c.Esquerda; _sinc.Monitor = _c.Monitor;
        _sinc.Saturacao = _c.Saturacao; _sinc.Gama = _c.Gama; _sinc.Suavizacao = _c.Suavizacao; _sinc.CorteEscuroPct = _c.CorteEscuro; _sinc.PesoBorda = _c.PesoBorda;
    }

    public void Parar()
    {
        _parar = true; _t?.Join(2000);
        _mon.Encerrar();
    }

    /// <summary>O laço da fita: acha/reabre (a cada 3 s), manda o brilho quando muda e as cores a ~30 quadros por segundo.</summary>
    void Rodar()
    {
        var apagadaEnviada = false; long proxTentativa = 0, proxAntigo = 0, ultimoEnvio = 0;
        _sinc.Abrir();
        try
        {
            while (!_parar)
            {
                var t0 = Environment.TickCount64;
                if (_fita == null)
                {
                    if (t0 < proxTentativa) { Thread.Sleep(100); continue; }
                    // o AmbiSync antigo aberto também manda cores: os dois brigariam pela fita. Espera ele fechar.
                    if (Antigo.Aberto("AmbiSync")) { proxTentativa = t0 + 2000; Erro("O AmbiSync antigo está aberto"); _hub.NaTela(Atualizar); continue; }
                    proxTentativa = t0 + 3000;
                    try
                    {
                        var f = Fita.Abrir();
                        if (f == null) { Erro("Procurando a fita no USB"); continue; }
                        _fita = f; _erroFita = ""; _mandarBrilho = true; apagadaEnviada = false; _hub.Log("fita conectada"); _hub.EstadoMudou();
                    }
                    catch (Exception e) { Erro(e.Message); continue; }
                }
                if (t0 >= proxAntigo) { proxAntigo = t0 + 2000; if (Antigo.Aberto("AmbiSync")) { _fita.Dispose(); _fita = null; continue; } } // listar processos custa caro: só a cada 2 s
                try
                {
                    if (_mandarBrilho) { _mandarBrilho = false; _fita.EnviarELer(Protocolo.Brilho(_c.Brilho)); }
                    var ativa = _c.Ligada && !(_c.SegueMonitor && (_telaApagada || _mon.LedApagado));
                    if (ativa)
                    {
                        var q = _sinc.Quadro();
                        // tela parada: não reenvia as mesmas cores; só um sinal a cada 500 ms para a fita não achar que o PC sumiu
                        if (_sinc.Mudou || apagadaEnviada || t0 - ultimoEnvio >= 500) { _fita.Enviar(Protocolo.Cores(q)); ultimoEnvio = t0; }
                        apagadaEnviada = false;
                    }
                    else if (!apagadaEnviada) { _fita.EnviarELer(Protocolo.Desligar()); apagadaEnviada = true; _sinc.Fechar(); _sinc.Abrir(); }
                    var resta = 1000 / _sinc.Fps - (int)(Environment.TickCount64 - t0);
                    Thread.Sleep(Math.Max(ativa ? 1 : 100, resta));
                }
                catch (Exception e) { _hub.Log("fita caiu: " + e.Message); _fita?.Dispose(); _fita = null; Erro("A conexão com a fita caiu; reconectando"); }
            }
            try { _fita?.EnviarELer(Protocolo.Desligar()); } catch { }
        }
        finally { _fita?.Dispose(); _fita = null; _sinc.Fechar(); }
    }
    void Erro(string e) { if (e != _erroFita) { _erroFita = e; _hub.Log(e); _hub.EstadoMudou(); } }

    public Estado Estado =>
        _hub.Teste ? new(TipoEstado.Ok, "Ligada · 65 LEDs")
        : _fita == null ? new(TipoEstado.Aviso, _erroFita.Contains("antigo") ? "Feche o AmbiSync antigo" : "Procurando a fita")
        : _mon.Apagada || (_c.SegueMonitor && _telaApagada) ? new(TipoEstado.Neutro, "Monitor apagado")
        : _c.Ligada ? new(TipoEstado.Ok, $"Ligada · {_sinc.Total} LEDs") : new(TipoEstado.Ok, "Parada");

    string A(string id) => _c.AtalhosAntigos.GetValueOrDefault(id, "");
    void AlternarFita() { _c.Ligada = !_c.Ligada; _c.Gravar(); Atualizar(); _hub.EstadoMudou(); }
    void Brilho(int v) { _c.Brilho = Math.Clamp(v, 5, 255); _c.Gravar(); _mandarBrilho = true; }

    public IEnumerable<ItemBandeja> Bandeja() => [new(_c.Ligada ? "Parar a fita" : "Ligar a fita", AlternarFita), new("Apagar monitores", () => _mon.Apagar())];
    public IEnumerable<AcaoAtalho> Atalhos() =>
    [
        new("monitor", "Apagar monitores", () => _hub.NaTela(_mon.ToqueAtalho), A("monitor")), new("fita", "Ligar ou parar a fita", () => _hub.NaTela(AlternarFita), A("fita")),
        new("brilho_mais", "Brilho +", () => _hub.NaTela(() => Brilho(_c.Brilho + 25)), A("brilho_mais")), new("brilho_menos", "Brilho −", () => _hub.NaTela(() => Brilho(_c.Brilho - 25)), A("brilho_menos")),
    ];

    // ============================================================ TELA
    readonly Border _slotCentro = new(), _slotFita = new(), _slotApagar = new();
    readonly Canvas _brilho = new(), _leds = new();
    TextBlock? _rodape, _bolinhaTxt; Border? _monitor;
    DispatcherTimer? _tPrevia;

    public Pagina CriarPagina()
    {
        // prévia: monitor escuro, LEDs em volta com as cores que estão indo para a fita, e o brilho deles atrás (desfocado)
        _monitor = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(16, 16, 16, 6) };
        _monitor.SetResourceReference(Border.BackgroundProperty, "Monitor"); _monitor.SetResourceReference(Border.BorderBrushProperty, "B1");
        _brilho.Effect = new BlurEffect { Radius = 28 }; _brilho.Opacity = .6; _brilho.Margin = new Thickness(16, 16, 16, 6);
        var tela = new Grid { ClipToBounds = false };
        tela.Children.Add(_brilho); tela.Children.Add(_monitor); tela.Children.Add(_leds); tela.Children.Add(_slotCentro);
        _leds.Margin = new Thickness(16, 16, 16, 6);
        _slotCentro.HorizontalAlignment = HorizontalAlignment.Center; _slotCentro.VerticalAlignment = VerticalAlignment.Center;
        var est = P.Lin(8, P.Bolinha(TipoEstado.Ok), _bolinhaTxt = P.Txt2("")); est.HorizontalAlignment = HorizontalAlignment.Right; est.VerticalAlignment = VerticalAlignment.Top; est.Margin = new Thickness(0, 26, 28, 0);
        tela.Children.Add(est);
        var (lb, _) = Deslizador.Campo("Brilho", 5, 255, _c.Brilho, v => $"{v:0}", v => Brilho((int)v));
        var (ls, _) = Deslizador.Campo("Saturação", 0, 30, _c.Saturacao * 10, v => $"{v / 10:0.0}".Replace('.', ','), v => { _c.Saturacao = v / 10; _c.Gravar(); Aplicar(); }, v => { _sinc.Saturacao = v / 10; });
        var (lg, _) = Deslizador.Campo("Gama", 1, 30, _c.Gama * 10, v => $"{v / 10:0.0}".Replace('.', ','), v => { _c.Gama = v / 10; _c.Gravar(); Aplicar(); }, v => { _sinc.Gama = v / 10; });
        _rodape = P.Txt2("");
        var palco = Palco.Montar(tela, P.Col(14, lb, ls, lg), "usb", "");
        var lin = (Pilha)((Border)((Grid)palco).Children[2]).Child; lin.Children.RemoveAt(1); lin.Children.Insert(1, P.Cresce(_rodape));
        ((Grid)palco).RowDefinitions[0].MinHeight = 300;
        var pg = new Pagina { Palco = palco, LarguraPalco = 700, Colunas = [1] };
        pg.Celulas.Add(new(_slotFita, 0, 0, 4));
        pg.Celulas.Add(new(_slotApagar, 0, 4, 4));
        pg.Celulas.Add(new(_hub.CartaoAtalhos(), 0, 8, 4));
        Atualizar();
        _tPrevia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _tPrevia.Tick += (_, _) => { if (_monitor.IsVisible) DesenharLeds(); };
        _tPrevia.Start();
        _monitor.SizeChanged += (_, _) => DesenharLeds();
        return pg;
    }

    void Atualizar()
    {
        if (_rodape == null) return;
        var ok = _fita != null || _hub.Teste;
        _rodape.Text = ok ? $"Fita Robobloq RGBIC · {_sinc.Total} LEDs · USB{(_sinc.CpuMs > 0 ? $" · {_sinc.CpuMs:0.0} ms por quadro" : "")}" : "Procurando a fita no USB…";
        _bolinhaTxt!.Text = ok ? "Fita conectada pelo USB" : "Procurando a fita…";
        if (!ok && !_hub.Teste)
        {
            var antigo = Antigo.Aberto("AmbiSync");
            _slotCentro.Child = P.Largura(P.Dica("usb", antigo ? "O AmbiSync antigo está segurando a fita" : "Fita não encontrada",
                antigo ? "O FHub substitui o AmbiSync. Feche o antigo para a fita vir para cá." : "Ligue o cabo USB da fita no PC. Ela aparece sozinha, sem driver.", true,
                antigo ? P.Botao("Fechar o AmbiSync antigo", () => Antigo.Fechar("AmbiSync").ContinueWith(_ => _hub.NaTela(Atualizar)), P.Tipo.Programa) : P.Botao("Procurar agora", Atualizar)), 380);
        }
        else
        {
            var b = P.Botao(_c.Ligada ? "Ligada" : "Parada", AlternarFita, _c.Ligada ? P.Tipo.Programa : P.Tipo.Normal, "desligar", grande: true); b.Width = 150;
            _slotCentro.Child = b;
        }
        _slotFita.Child = P.Cartao("Fita e monitor", "usb", P.Linhas(
            P.Op("A fita segue o monitor", "Monitor apagado = fita apagada", P.Chave(_c.SegueMonitor, v => { _c.SegueMonitor = v; _c.Gravar(); })),
            P.Op("Monitor capturado", null, P.Valor(NomeMonitor(_c.Monitor), Enumerable.Range(0, System.Windows.Forms.Screen.AllScreens.Length).Select(NomeMonitor), v => { _c.Monitor = Enumerable.Range(0, 9).First(i => NomeMonitor(i) == v); _c.Gravar(); Aplicar(); })),
            P.Op("Fita", $"Robobloq RGBIC · {_sinc.Total} LEDs", P.Txt2("USB"))));
        var apagar = P.Botao("Apagar agora", () => _mon.Apagar(), icone: "apagarmon", grande: true);
        _slotApagar.Child = P.Cartao("Apagar monitores", "apagarmon", P.Col(10, apagar, P.Linhas(
            P.Op("Volta com", "Só o mesmo atalho de novo, ou desligando/ligando o PC ou o monitor", P.Txt2("Só o atalho")),
            P.Op("Desligar pelo cabo", "DDC/CI, quando o monitor aceita", P.Chave(_c.PeloCabo, v => { _c.PeloCabo = v; _c.Gravar(); _mon.PeloCabo = v; })),
            P.Op("Animação", "Tela de tubo, 0,6 s", P.Chave(_c.Animacao, v => { _c.Animacao = v; _c.Gravar(); _mon.Animacao = v; })))));
    }
    static string NomeMonitor(int i)
    {
        var s = System.Windows.Forms.Screen.AllScreens.OrderByDescending(x => x.Primary).ToArray();
        return i < s.Length ? $"Monitor {i + 1}{(s[i].Primary ? " (principal)" : "")} · {s[i].Bounds.Width}×{s[i].Bounds.Height}" : $"Monitor {i + 1}";
    }

    string _ultimoEstado = "";
    void DesenharLeds()
    {
        if (_monitor == null) return;
        var est = Estado.Texto; if (est != _ultimoEstado) { _ultimoEstado = est; Atualizar(); }
        double w = _monitor.ActualWidth, h = _monitor.ActualHeight; if (w < 10) return;
        var n = _sinc.Total; var cores = _sinc.Ultimas;
        var ativa = (_fita != null || _hub.Teste) && _c.Ligada && cores.Length == n;
        if (_leds.Children.Count != n) { _leds.Children.Clear(); _brilho.Children.Clear(); for (int i = 0; i < n; i++) { _leds.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2) }); _brilho.Children.Add(new Border { Width = 30, Height = 30 }); } }
        for (int i = 0; i < n; i++)
        {
            // posição do LED i no percurso: direita de baixo p/ cima, topo da direita p/ esquerda, esquerda de cima p/ baixo
            double x, y;
            if (i < _sinc.Direita) { x = w; y = h - (i + .5) * h / _sinc.Direita; }
            else if (i < _sinc.Direita + _sinc.Topo) { var k = i - _sinc.Direita; x = w - (k + .5) * w / _sinc.Topo; y = 0; }
            else { var k = i - _sinc.Direita - _sinc.Topo; x = 0; y = (k + .5) * h / _sinc.Esquerda; }
            Color c;
            if (ativa) { var (r, g, b) = cores[i]; c = Color.FromRgb(Vis(r), Vis(g), Vis(b)); }
            else if (_hub.Teste && _c.Ligada) { var hh = (200 + i * 7) % 360; c = Hsv(hh); }
            else c = Color.FromRgb(0x2C, 0x2C, 0x33);
            var led = (Border)_leds.Children[i]; led.Background = new SolidColorBrush(c); Canvas.SetLeft(led, x - 4); Canvas.SetTop(led, y - 4);
            var bl = (Border)_brilho.Children[i]; bl.Background = ativa || (_hub.Teste && _c.Ligada) ? new SolidColorBrush(c) : Brushes.Transparent; Canvas.SetLeft(bl, x - 15); Canvas.SetTop(bl, y - 15);
        }
    }
    /// <summary>Desfaz a curva do LED (2,2) só para mostrar na tela.</summary>
    static byte Vis(byte v) => (byte)Math.Round(Math.Pow(v / 255.0, 1 / 2.2) * 255);
    static Color Hsv(double h) { h /= 60; var i = (int)h % 6; var f = h - (int)h; double v = .9, s = .85, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f)); var (r, g, b) = i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) }; return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255)); }
}
