using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FHub;

namespace LightWireless;

/// <summary>Config da lâmpada (dados\lightwireless\config.json). SEGREDO: guarda a chave da lâmpada.
/// Na 1ª abertura importa o config.json do LightWireless antigo (chave, agenda, opções).</summary>
public sealed class Config
{
    public string Id { get; set; } = "";
    public string Chave { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Ip { get; set; } = "";
    public int UltimaTemperatura { get; set; } = 400;
    public int Brilho { get; set; } = 1000;
    public int[] UltimaCor { get; set; } = [300, 1000];
    public int TimerMinutos { get; set; } = 60;
    public List<ItemAgenda> Agenda { get; set; } = [];
    public string AoConectar { get; set; } = "nada";
    public string AoSair { get; set; } = "nada";
    public string AoDesligarPc { get; set; } = "nada";
    // tela (ambilight): resposta suave|media|rapida, vivacidade 50..150, mínimo 0..60
    public string TelaResposta { get; set; } = "media";
    public int TelaVivacidade { get; set; } = 100;
    public int TelaMinimo { get; set; } = 10;
    public int TelaMonitor { get; set; } = 0;
    // música
    public string MusicaEstilo { get; set; } = "graves";
    public string MusicaPaleta { get; set; } = "arcoiris";
    public int MusicaIntensidade { get; set; } = 2;
    // presença (celular na rede)
    public bool PresencaAtivo { get; set; }
    public string PresencaMac { get; set; } = "";
    public string PresencaIp { get; set; } = "";
    public string PresencaNome { get; set; } = "";
    public string AoChegar { get; set; } = "ligar";
    public string AoSairDeCasa { get; set; } = "desligar";
    public int AusenteMin { get; set; } = 10;
    /// <summary>Atalhos do LightWireless antigo (o FHub aplica uma vez).</summary>
    public Dictionary<string, string> AtalhosAntigos { get; set; } = [];

    [JsonIgnore] public bool Completo => Id != "" && Chave.Length == 16;
    [JsonIgnore] string _arq = "";
    static readonly JsonSerializerOptions Op = new() { WriteIndented = true };
    readonly object _trava = new();

    public static Config Ler(string pasta, Action<string> log)
    {
        var arq = Path.Combine(pasta, "config.json");
        Config c;
        try { c = File.Exists(arq) ? JsonSerializer.Deserialize<Config>(File.ReadAllText(arq), Op) ?? new() : Importar(log) ?? new(); }
        catch (Exception e) { log("config ilegível, uso o padrão: " + e.Message); c = new(); }
        c._arq = arq;
        if (!File.Exists(arq)) c.Gravar();
        return c;
    }

    public void Gravar()
    {
        lock (_trava)
        {
            try { var t = _arq + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(this, Op)); File.Move(t, _arq, true); } catch { }
        }
    }

    public void LembrarIp(string ip) { if (ip != "" && ip != Ip) { Ip = ip; Gravar(); } }

    /// <summary>Lê o config.json do LightWireless em Python (pasta do .exe antigo ou do projeto).</summary>
    static Config? Importar(Action<string> log)
    {
        string[] onde = [@"A:\Documentos\Claude-Projects\LightWireless\dist\LightWireless\config.json", @"A:\Documentos\Claude-Projects\LightWireless\config.json"];
        foreach (var arq in onde)
        {
            if (!File.Exists(arq)) continue;
            try
            {
                var j = JsonNode.Parse(File.ReadAllText(arq))!.AsObject();
                string S(JsonNode? n, string p = "") => n?.GetValueKind() == JsonValueKind.String ? n.GetValue<string>() : p;
                int I(JsonNode? n, int p) => n != null && n.GetValueKind() == JsonValueKind.Number ? (int)n.GetValue<double>() : p;
                if (S(j["id"]) == "" || S(j["chave"]) == "") continue;
                var c = new Config { Id = S(j["id"]), Chave = S(j["chave"]), Nome = S(j["nome"]), Ip = S(j["ip"]),
                    UltimaTemperatura = I(j["ultima_temperatura"], 400), Brilho = I(j["brilho"], 1000), TimerMinutos = I(j["timer_minutos"], 60) };
                if (j["ultima_cor"] is JsonArray uc && uc.Count >= 2) c.UltimaCor = [I(uc[0], 300), I(uc[1], 1000)];
                if (j["opcoes"] is JsonObject op) { c.AoConectar = S(op["ao_abrir"], "nada"); c.AoSair = S(op["ao_sair"], "nada"); c.AoDesligarPc = S(op["ao_desligar_pc"], "nada"); }
                if (j["agenda"] is JsonArray ag)
                    foreach (var a in ag.OfType<JsonObject>())
                        c.Agenda.Add(new ItemAgenda { Id = S(a["id"], Guid.NewGuid().ToString("N")[..8]), Hora = S(a["hora"], "07:00"), Acao = S(a["acao"], "ligar"), Ligado = a["ligado"]?.GetValueKind() != JsonValueKind.False,
                            Dias = a["dias"] is JsonArray d ? d.Select(x => I(x, 0)).ToList() : [0, 1, 2, 3, 4, 5, 6] });
                if (j["tela"] is JsonObject t) { c.TelaResposta = S(t["velocidade"], "media"); c.TelaVivacidade = I(t["vivacidade"], 100); c.TelaMinimo = I(t["minimo"], 10); c.TelaMonitor = I(t["monitor"], 0); }
                if (j["musica"] is JsonObject m) { c.MusicaEstilo = S(m["estilo"], "graves"); c.MusicaPaleta = S(m["paleta"], "arcoiris"); c.MusicaIntensidade = I(m["intensidade"], 2); }
                if (j["presenca"] is JsonObject pr)
                {
                    c.PresencaAtivo = pr["ativo"]?.GetValueKind() == JsonValueKind.True; c.PresencaMac = S(pr["mac"]); c.PresencaIp = S(pr["ip"]); c.PresencaNome = S(pr["nome"]);
                    c.AoChegar = S(pr["ao_chegar"], "ligar"); c.AoSairDeCasa = S(pr["ao_sair"], "desligar"); c.AusenteMin = I(pr["ausente_min"], 10);
                }
                if (j["atalhos"] is JsonObject at) foreach (var (k, v) in at) if (v?.GetValueKind() == JsonValueKind.String && v.GetValue<string>() != "") c.AtalhosAntigos[k] = v.GetValue<string>();
                log($"importei a lâmpada e as opções do LightWireless antigo ({Path.GetDirectoryName(arq)})");
                return c;
            }
            catch (Exception e) { log($"não importei {arq}: {e.Message}"); }
        }
        return null;
    }
}
