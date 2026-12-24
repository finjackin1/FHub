using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FHub;

[assembly: ProgramaFHub(typeof(LightWireless.Programa), FHub.Versao.Contrato)]

namespace LightWireless;

/// <summary>LightWireless no FHub: lâmpada Elgin Smart 15W (Tuya 3.5), sem nuvem. Tela = proposta C (palco + modo, casa, agenda, opções, atalhos).</summary>
public sealed partial class Programa : IPrograma
{
    public string Id => "lightwireless";
    public string Nome => "LightWireless";
    public string Curto => "Lâmpada";
    public string Versao => "1.0.0";
    public string Cor => "#FF5DE1";
    public string CorEscura => "#3A1534";
    public string Icone => "lampada";
    public string Usa => "Wi-Fi";

    IHub _hub = null!;
    Config _c = null!;
    Lampada _l = null!;
    Efeito? _efeito; string _efeitoTipo = "";
    Presenca? _presenca;
    string _modoUi = "branco";
    bool _conectouUmaVez;
    DateTime? _apagaEm; DispatcherTimer? _tTimer;
    DispatcherTimer? _tAgenda; Agenda _agenda = null!;

    public static readonly (int k, string nome)[] Tons = [(2700, "Vela"), (3000, "Quente"), (3500, "Suave"), (4000, "Neutro"), (5000, "Dia"), (6500, "Frio")];
    public static readonly (int h, string nome)[] Cores9 = [(0, "Vermelho"), (30, "Laranja"), (55, "Amarelo"), (120, "Verde"), (175, "Ciano"), (215, "Azul"), (265, "Roxo"), (300, "Magenta"), (335, "Rosa")];

    // ------------------------------------------------------------ ciclo
    public void Iniciar(IHub hub)
    {
        _hub = hub;
        _c = Config.Ler(hub.PastaDados, hub.Log);
        _l = new Lampada(_c, hub.Log);
        _l.Mudou += () => hub.NaTela(AoMudar);
        if (!hub.Teste)
        {
            _l.Iniciar();
            IniciarPresenca();
            Microsoft.Win32.SystemEvents.SessionEnding += (_, _) => Fazer(_c.AoDesligarPc, agora: true);
        }
        _tAgenda = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _agenda = new Agenda(() => _c.Agenda, _c.Gravar, () => [("ligar", "Ligar"), ("desligar", "Apagar"), ("t:", "Tom")], TextoAcao, "ligar") { AcaoAoEscolherTom = _ => $"t:{_l.Temperatura}" };
        _tAgenda.Tick += (_, _) => _agenda.Verificar(it => { _hub.Log($"agenda {it.Hora}: {it.Acao}"); PararEfeito(false); Fazer(it.Acao); });
        _tAgenda.Start();
    }

    public void Parar()
    {
        _contaCts?.Cancel();
        PararEfeito(false);
        Fazer(_c.AoSair, agora: true);
        _presenca?.Parar();
        _tAgenda?.Stop(); _tTimer?.Stop();
        _l.Encerrar();
    }

    public Estado Estado => _l.Estado switch
    {
        Lampada.Conexao.Conectada => _efeitoTipo != "" ? new(TipoEstado.Ok, _efeitoTipo == "tela" ? "Seguindo a tela" : "Seguindo a música")
            : _l.Ligada ? new(TipoEstado.Ok, $"Ligada · {BrilhoPct}%") : new(TipoEstado.Ok, "Apagada"),
        Lampada.Conexao.SemLampada => new(TipoEstado.Neutro, "Sem lâmpada"),
        Lampada.Conexao.Erro => new(TipoEstado.Aviso, "Não achei a lâmpada"),
        _ => _hub.Teste && _c.Completo ? new(TipoEstado.Ok, "Ligada · 70%") : new(TipoEstado.Neutro, "Procurando…"),
    };
    bool Ok => _l.Estado == Lampada.Conexao.Conectada;

    void AoMudar()
    {
        if (Ok && !_conectouUmaVez) { _conectouUmaVez = true; Fazer(_c.AoConectar); }
        if (_efeitoTipo == "" && Ok) _modoUi = _l.Modo == "colour" ? "cor" : _modoUi is "tela" or "musica" ? _modoUi : "branco";
        Atualizar();
        _hub.EstadoMudou();
    }

    // ------------------------------------------------------------ valores
    int BrilhoPct => (int)Math.Round((_l.Modo == "colour" && _l.Cor is { } c ? c.v : _l.Brilho) / 10.0);
    int Kelvin => 2700 + (int)Math.Round(_l.Temperatura / 1000.0 * 3800 / 50) * 50;
    static int TempDeK(int k) => (int)Math.Round((k - 2700) / 3800.0 * 1000);
    int Hue => _l.Cor?.h ?? _c.UltimaCor[0];

    void DefinirBrilho(int pct, bool gravar = true)
    {
        pct = Math.Clamp(pct, 10, 100);
        if (_l.Modo == "colour") { var (h, s, _) = _l.Cor ?? (_c.UltimaCor[0], _c.UltimaCor[1], 1000); _l.Definir(new() { [Lampada.DpLigado] = true, [Lampada.DpCor] = Lampada.ParaCor(h, s, pct * 10) }); }
        else _l.Definir(new() { [Lampada.DpLigado] = true, [Lampada.DpBrilho] = pct * 10 });
        _c.Brilho = pct * 10; if (gravar) _c.Gravar();
    }
    void DefinirK(int k, bool gravar = true)
    {
        var t = TempDeK(k); _c.UltimaTemperatura = t; if (gravar) _c.Gravar();
        _l.Definir(new() { [Lampada.DpLigado] = true, [Lampada.DpModo] = "white", [Lampada.DpTemp] = t });
    }
    void PassoTom(int d)
    {
        PararEfeito(false);
        var perto = Enumerable.Range(0, Tons.Length).OrderBy(j => Math.Abs(Tons[j].k - Kelvin)).First();
        var i = Math.Clamp(perto + d, 0, Tons.Length - 1);
        _modoUi = "branco"; DefinirK(Tons[i].k); Atualizar();
    }
    void DefinirH(int h)
    {
        _c.UltimaCor = [h, 1000]; _c.Gravar();
        _l.Definir(new() { [Lampada.DpLigado] = true, [Lampada.DpModo] = "colour", [Lampada.DpCor] = Lampada.ParaCor(h, 1000, Math.Max(100, BrilhoPct * 10)) });
    }

    /// <summary>nada | ligar | desligar | t:&lt;0..1000&gt;</summary>
    void Fazer(string acao, bool agora = false)
    {
        Dictionary<string, object>? d = acao switch
        {
            "ligar" => new() { [Lampada.DpLigado] = true },
            "desligar" => new() { [Lampada.DpLigado] = false },
            _ when acao.StartsWith("t:") && int.TryParse(acao[2..], out var t) => new() { [Lampada.DpLigado] = true, [Lampada.DpModo] = "white", [Lampada.DpTemp] = Math.Clamp(t, 0, 1000) },
            _ => null,
        };
        if (d == null) return;
        if (agora) _l.ExecutarAgora(d); else _l.Definir(d);
    }

    // ------------------------------------------------------------ efeitos (tela / música)
    void AlternarEfeito(string tipo)
    {
        if (_efeitoTipo == tipo) { PararEfeito(true); return; }
        PararEfeito(false);
        _l.Definir(new() { [Lampada.DpLigado] = true, [Lampada.DpModo] = "colour" });
        void Cor(int h, int s, int v) => _l.TempoReal("0" + Lampada.ParaCor(h, s, v) + "00000000");
        _efeito = tipo == "tela"
            ? new Tela(Cor, _c.TelaMonitor, _c.TelaResposta, _c.TelaVivacidade / 100.0, _c.TelaMinimo / 100.0).Iniciar()
            : new Musica(Cor, _c.MusicaEstilo, _c.MusicaPaleta, _c.MusicaIntensidade).Iniciar();
        _efeitoTipo = tipo; _modoUi = tipo;
        Atualizar(); _hub.EstadoMudou();
    }
    void PararEfeito(bool restaurar)
    {
        if (_efeito == null) return;
        _efeito.Encerrar(); _efeito = null; var era = _efeitoTipo; _efeitoTipo = "";
        if (restaurar)
        {
            _l.Definir(new() { [Lampada.DpLigado] = true, [Lampada.DpModo] = "white", [Lampada.DpBrilho] = Math.Max(10, _c.Brilho), [Lampada.DpTemp] = _c.UltimaTemperatura });
            _modoUi = era;
        }
        Atualizar(); _hub.EstadoMudou();
    }

    // ------------------------------------------------------------ timer e agenda
    void AlternarTimer()
    {
        if (_apagaEm != null) { _apagaEm = null; _tTimer?.Stop(); Atualizar(); return; }
        _apagaEm = DateTime.Now.AddMinutes(_c.TimerMinutos);
        _tTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _tTimer.Tick += (_, _) => { if (DateTime.Now >= _apagaEm) { _apagaEm = null; _tTimer!.Stop(); PararEfeito(false); _l.Ligar(false); Atualizar(); } };
        _tTimer.Start(); Atualizar();
    }
    void PassoTimer(int d)
    {
        _c.TimerMinutos = Duracao.Passo(_c.TimerMinutos, d); _c.Gravar();
        if (_apagaEm != null) _apagaEm = DateTime.Now.AddMinutes(_c.TimerMinutos);
        Atualizar();
    }
    static string TextoAcao(string a) => a == "ligar" ? "Ligar" : a == "desligar" ? "Apagar" : a.StartsWith("t:") && int.TryParse(a[2..], out var t) ? $"Tom {2700 + (int)Math.Round(t / 1000.0 * 3800 / 50) * 50} K" : a;
    // ------------------------------------------------------------ presença
    void IniciarPresenca()
    {
        _presenca?.Parar(); _presenca = null;
        if (!_c.PresencaAtivo || _c.PresencaMac == "") return;
        _presenca = new Presenca(_c.PresencaMac, _c.PresencaIp, _c.AusenteMin, (presente, primeira) => _hub.NaTela(() =>
        {
            if (primeira) return;
            _hub.Log(presente ? "celular chegou" : "celular saiu");
            Fazer(presente ? _c.AoChegar : _c.AoSairDeCasa);
        }));
        _presenca.Iniciar();
    }

    // ------------------------------------------------------------ bandeja e atalhos
    public IEnumerable<ItemBandeja> Bandeja() =>
    [
        new(_l.Ligada ? "Apagar" : "Ligar", () => { PararEfeito(false); _l.Ligar(!_l.Ligada); }),
        new("Tom quente (3000 K)", () => { PararEfeito(false); DefinirK(3000); }),
        new(_efeitoTipo == "tela" ? "Parar a luz da tela" : "Luz da tela", () => AlternarEfeito("tela")),
    ];
    public IEnumerable<AcaoAtalho> Atalhos() =>
    [
        new("alternar", "Ligar ou apagar", () => { PararEfeito(false); _l.Alternar(); }, _c.AtalhosAntigos.GetValueOrDefault("alternar", "")),
        new("tom_quente", "Tom mais quente", () => PassoTom(-1), _c.AtalhosAntigos.GetValueOrDefault("temperatura_anterior", "")),
        new("tom_frio", "Tom mais frio", () => PassoTom(1), _c.AtalhosAntigos.GetValueOrDefault("temperatura_seguinte", "")),
        new("brilho_mais", "Brilho +", () => DefinirBrilho(BrilhoPct + 10)),
        new("brilho_menos", "Brilho −", () => DefinirBrilho(BrilhoPct - 10)),
    ];

    Lampada Recriar()
    {
        var l = new Lampada(_c, _hub.Log); l.Mudou += () => _hub.NaTela(AoMudar);
        _conectouUmaVez = false; if (!_hub.Teste) l.Iniciar(); return l;
    }

    // ------------------------------------------------------------ cores
    static Color CorHex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static Color Hsv(double h, double s, double v)
    {
        h = (h % 360 + 360) % 360 / 60; var i = (int)h; var f = h - i; double p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        var (r, g, b) = i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
        return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }
    /// <summary>Kelvin → cor (Kang 2002 + sRGB, normalizada pelo maior canal): porte do kelvin.py.</summary>
    public static Color Kel(double k)
    {
        var t = Math.Clamp(k, 1667, 25000);
        var x = t <= 4000 ? -0.2661239e9 / (t * t * t) - 0.2343589e6 / (t * t) + 0.8776956e3 / t + 0.179910 : -3.0258469e9 / (t * t * t) + 2.1070379e6 / (t * t) + 0.2226347e3 / t + 0.240390;
        var y = t <= 2222 ? -1.1063814 * x * x * x - 1.34811020 * x * x + 2.18555832 * x - 0.20219683
              : t <= 4000 ? -0.9549476 * x * x * x - 1.37418593 * x * x + 2.09137015 * x - 0.16748867
              : 3.0817580 * x * x * x - 5.87338670 * x * x + 3.75112997 * x - 0.37001483;
        double X = x / y, Y = 1, Z = (1 - x - y) / y;
        double r = 3.2406 * X - 1.5372 * Y - 0.4986 * Z, g = -0.9689 * X + 1.8758 * Y + 0.0415 * Z, b = 0.0557 * X - 0.2040 * Y + 1.0570 * Z;
        var m = Math.Max(r, Math.Max(g, Math.Max(b, 1e-9)));
        byte C(double c) { c = Math.Clamp(c / m, 0, 1); c = c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055; return (byte)Math.Round(c * 255); }
        return Color.FromRgb(C(r), C(g), C(b));
    }
}
