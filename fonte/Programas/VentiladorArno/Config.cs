using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using FHub;

namespace VentiladorArno;

public sealed class Rotina
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Nome { get; set; } = "Nova rotina";
    /// <summary>[velocidade 1..3, minutos]</summary>
    public List<int[]> Passos { get; set; } = [[2, 60]];
}

/// <summary>Config do ventilador (dados\ventiladorarno\config.json). Na 1ª abertura importa a do VentiladorArno antigo.</summary>
public sealed class Config
{
    public string Endereco { get; set; } = "";
    public int UltimaVelocidade { get; set; } = 1;
    public int TimerMinutos { get; set; } = 60;
    public List<Rotina> Rotinas { get; set; } =
    [
        new() { Id = "default1", Nome = "Manhã quente", Passos = [[3, 60], [2, 120]] },
        new() { Id = "default2", Nome = "Tarde intensa", Passos = [[3, 180], [2, 60]] },
        new() { Id = "default3", Nome = "Noite tranquila", Passos = [[2, 120], [1, 120]] },
        new() { Id = "default4", Nome = "Sono profundo", Passos = [[2, 30], [1, 360]] },
    ];
    public List<ItemAgenda> Agenda { get; set; } = [];
    /// <summary>nada | v0..v3 | rotina:&lt;id&gt;</summary>
    public string AoConectar { get; set; } = "nada";
    public string AoSair { get; set; } = "nada";
    public Dictionary<string, string> AtalhosAntigos { get; set; } = [];

    string _arq = "";
    static readonly JsonSerializerOptions Op = new() { WriteIndented = true };

    public static Config Ler(string pasta, Action<string> log)
    {
        var arq = Path.Combine(pasta, "config.json");
        Config c;
        try { c = File.Exists(arq) ? JsonSerializer.Deserialize<Config>(File.ReadAllText(arq), Op) ?? new() : Importar(log) ?? new(); }
        catch (Exception e) { log("config ilegível, uso o padrão: " + e.Message); c = new(); }
        c._arq = arq; if (!File.Exists(arq)) c.Gravar();
        return c;
    }
    public void Gravar() { try { var t = _arq + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(this, Op)); File.Move(t, _arq, true); } catch { } }
    public Rotina? Rotina(string id) => Rotinas.FirstOrDefault(r => r.Id == id);

    static Config? Importar(Action<string> log)
    {
        foreach (var arq in new[] { @"A:\Documentos\Claude-Projects\VentiladorArno\dist\VentiladorArno\config.json", @"A:\Documentos\Claude-Projects\VentiladorArno\config.json" })
        {
            if (!File.Exists(arq)) continue;
            try
            {
                var j = JsonNode.Parse(File.ReadAllText(arq))!.AsObject();
                string S(JsonNode? n, string p = "") => n?.GetValueKind() == JsonValueKind.String ? n.GetValue<string>() : p;
                int I(JsonNode? n, int p) => n?.GetValueKind() == JsonValueKind.Number ? (int)n.GetValue<double>() : p;
                var c = new Config { Endereco = S(j["endereco"]), UltimaVelocidade = I(j["ultima_velocidade"], 1), TimerMinutos = I(j["timer_minutos"], 60) };
                if (j["rotinas"] is JsonArray rs && rs.Count > 0)
                    c.Rotinas = [.. rs.OfType<JsonObject>().Select(r => new Rotina { Id = S(r["id"], Guid.NewGuid().ToString("N")[..8]), Nome = S(r["nome"], "Rotina"),
                        Passos = r["passos"] is JsonArray ps ? [.. ps.OfType<JsonArray>().Where(p => p.Count >= 2).Select(p => new[] { I(p[0], 1), I(p[1], 60) })] : [] })];
                if (j["agenda"] is JsonArray ag)
                    c.Agenda = [.. ag.OfType<JsonObject>().Select(a => new ItemAgenda { Id = S(a["id"], Guid.NewGuid().ToString("N")[..8]), Hora = S(a["hora"], "07:00"), Acao = S(a["acao"], "v0"),
                        Ligado = a["ligado"]?.GetValueKind() != JsonValueKind.False, Dias = a["dias"] is JsonArray d ? [.. d.Select(x => I(x, 0))] : [0, 1, 2, 3, 4, 5, 6] })];
                if (j["opcoes"] is JsonObject op) { c.AoConectar = S(op["ao_abrir"], "nada"); c.AoSair = S(op["ao_sair"], "nada"); }
                if (j["atalhos"] is JsonObject at) foreach (var (k, v) in at) if (v?.GetValueKind() == JsonValueKind.String && v.GetValue<string>() != "") c.AtalhosAntigos[k] = v.GetValue<string>();
                log($"importei o ventilador, rotinas e agenda do VentiladorArno antigo ({Path.GetDirectoryName(arq)})");
                return c;
            }
            catch (Exception e) { log($"não importei {arq}: {e.Message}"); }
        }
        return null;
    }
}
