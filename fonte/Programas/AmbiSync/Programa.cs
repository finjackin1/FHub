using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using FHub;

[assembly: ProgramaFHub(typeof(AmbiSync.Programa), FHub.Versao.Contrato)]

namespace AmbiSync;

/// <summary>Opções. Os campos da fita que existirem num config.json antigo são ignorados.</summary>
public sealed class Config
{
    public bool PeloCabo { get; set; } = true;
    public bool Animacao { get; set; } = true;
    public Dictionary<string, string> AtalhosAntigos { get; set; } = [];
    static string Tecla(string t) => string.Join("+", t.Split('+').Select(p => p.Length == 0 ? p : char.ToUpper(p[0]) + p[1..]));

    string _arq = "";
    static readonly JsonSerializerOptions Op = new() { WriteIndented = true };
    public static Config Ler(string pasta, Action<string> log)
    {
        var arq = Path.Combine(pasta, "config.json"); Config c;
        try { c = File.Exists(arq) ? JsonSerializer.Deserialize<Config>(File.ReadAllText(arq), Op) ?? new() : Importar(log) ?? new(); } catch { c = new(); }
        c._arq = arq; if (!File.Exists(arq)) c.Gravar();
        return c;
    }
    public void Gravar() { try { var t = _arq + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(this, Op)); File.Move(t, _arq, true); } catch { } }
    static Config? Importar(Action<string> log)
    {
        var arq = Directory.Exists(@"A:\Documentos\Claude-Projects\AmbiSync\dist") ? Directory.GetFiles(@"A:\Documentos\Claude-Projects\AmbiSync\dist", "config.json", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime).FirstOrDefault() : null;
        if (arq == null) return null;
        try
        {
            var c = new Config();
            if (JsonNode.Parse(File.ReadAllText(arq))!["app"] is JsonObject a && a["atalho_monitor"] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0) c.AtalhosAntigos["monitor"] = Tecla(s);
            log($"importei o atalho do AmbiSync antigo ({Path.GetDirectoryName(arq)})");
            return c;
        }
        catch (Exception e) { log("não importei o AmbiSync antigo: " + e.Message); return null; }
    }
}

/// <summary>Apagar e acender os monitores. A fita de LED saiu daqui: agora é da Iluminação Dinâmica do Windows (fonte\FitaWindows).
/// O id e o nome do .dll continuam "ambisync" para não perder os atalhos e as opções de quem já usava.</summary>
public sealed class Programa : IPrograma
{
    public string Id => "ambisync";
    public string Nome => "Monitores";
    public string Curto => "Monitores";
    public string Versao => "2.0.0";
    public string Cor => "#5DE1FF";
    public string CorEscura => "#12303A";
    public string Icone => "monitor";
    public string Usa => "Vídeo";

    IHub _hub = null!; Config _c = null!; Monitores _mon = null!;

    public void Iniciar(IHub hub)
    {
        _hub = hub; _c = Config.Ler(hub.PastaDados, hub.Log);
        _mon = new Monitores(hub.Log, hub.PastaDados) { Animacao = _c.Animacao, PeloCabo = _c.PeloCabo, SoAtalho = true };   // sempre: nenhuma entrada (teclado, mouse, outros atalhos) acende o monitor
        _mon.TelaMudou += e => { hub.Log(e == 0 ? "tela apagou" : "tela acendeu"); hub.EstadoMudou(); };
        _mon.Mudou += hub.EstadoMudou;
        if (!hub.Teste) _mon.Vigiar();
    }
    public void Parar() => _mon.Encerrar();

    public Estado Estado => _mon.Apagada ? new(TipoEstado.Neutro, "Apagados") : new(TipoEstado.Ok, "Acesos");
    public IEnumerable<ItemBandeja> Bandeja() => [new("Apagar monitores", () => _mon.Apagar())];
    public IEnumerable<AcaoAtalho> Atalhos() => [new("monitor", "Apagar monitores", () => _hub.NaTela(_mon.ToqueAtalho), _c.AtalhosAntigos.GetValueOrDefault("monitor", ""))];

    public Pagina CriarPagina()
    {
        var tela = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(16) };
        tela.SetResourceReference(Border.BackgroundProperty, "Monitor"); tela.SetResourceReference(Border.BorderBrushProperty, "B1");
        var apagar = P.Botao("Apagar agora", () => _mon.Apagar(), P.Tipo.Programa, "apagarmon", grande: true);
        apagar.HorizontalAlignment = HorizontalAlignment.Center; apagar.VerticalAlignment = VerticalAlignment.Center;
        tela.Child = apagar;
        var pg = new Pagina { Palco = tela, LarguraPalco = 700, Colunas = [1] };
        pg.Celulas.Add(new(P.Cartao("Apagar monitores", "apagarmon", P.Linhas(
            P.Op("Volta com", "Só o mesmo atalho de novo, ou desligando/ligando o PC ou o monitor", P.Txt2("Só o atalho")),
            P.Op("Desligar pelo cabo", "DDC/CI, quando o monitor aceita", P.Chave(_c.PeloCabo, v => { _c.PeloCabo = v; _c.Gravar(); _mon.PeloCabo = v; })),
            P.Op("Animação", "Tela de tubo, 0,6 s", P.Chave(_c.Animacao, v => { _c.Animacao = v; _c.Gravar(); _mon.Animacao = v; })))), 0, 0, 4));
        pg.Celulas.Add(new(_hub.CartaoAtalhos(), 0, 4, 4));
        return pg;
    }
}
