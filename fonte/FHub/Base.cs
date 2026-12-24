using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FHub.App;

/// <summary>Pastas do FHub (tudo ao lado do .exe: portátil).</summary>
public static class Pastas
{
    public static readonly string Base = AppContext.BaseDirectory;
    public static string Programas => Criar(Path.Combine(Base, "programas"));
    public static string Config => Criar(Path.Combine(Base, "config"));
    public static string Dados(string id) => Criar(Path.Combine(Base, "dados", id));
    public static string Relatorios => Criar(Path.Combine(Base, "relatorios"));
    static string Criar(string p) { Directory.CreateDirectory(p); return p; }
}

/// <summary>Relatório em relatorios\fhub.log (gira em 1 MB).</summary>
public static class Log
{
    static readonly object Trava = new();
    public static string Arquivo => Path.Combine(Pastas.Relatorios, "fhub.log");
    public static void Escrever(string origem, string texto)
    {
        try
        {
            lock (Trava)
            {
                var f = new FileInfo(Arquivo);
                if (f.Exists && f.Length > 1_000_000) File.Move(f.FullName, f.FullName + ".1", true);
                File.AppendAllText(Arquivo, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{origem}] {texto}{Environment.NewLine}");
            }
        }
        catch { }
    }
}

/// <summary>Opções do FHub (config\fhub.json).</summary>
public sealed class Config
{
    public string Tema { get; set; } = "Escuro";
    public string Tamanho { get; set; } = "max";
    public string AoFechar { get; set; } = "Esconder na bandeja";
    public string AoAbrir { get; set; } = "Último programa usado";
    public string Clique { get; set; } = "Abre ou esconde";
    public string Duplo { get; set; } = "Só abre";
    public string Ultima { get; set; } = "";
    public bool IniciarWindows { get; set; }
    public bool IniciarRapido { get; set; }
    public bool IniciarMinimizado { get; set; } = true;
    public List<string> Ordem { get; set; } = [];
    public List<string> Desativados { get; set; } = [];
    public Dictionary<string, bool> NaBandeja { get; set; } = [];
    /// <summary>"programa.acao" → "Ctrl+Alt+L".</summary>
    public Dictionary<string, string> Atalhos { get; set; } = [];
    /// <summary>Programas que já tiveram os atalhos sugeridos aplicados (só na 1ª vez: depois vale o que ele escolher).</summary>
    public List<string> AtalhosVistos { get; set; } = [];

    static string Arquivo => Path.Combine(Pastas.Config, "fhub.json");
    static readonly JsonSerializerOptions Op = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static Config Ler()
    {
        try { if (File.Exists(Arquivo)) return JsonSerializer.Deserialize<Config>(File.ReadAllText(Arquivo), Op) ?? new(); }
        catch (Exception e) { Log.Escrever("config", "não li a config, uso a padrão: " + e.Message); }
        return new();
    }
    /// <summary>Autoteste: nada é gravado na config de verdade.</summary>
    public static bool SomenteLeitura;
    public void Gravar()
    {
        if (SomenteLeitura) return;
        try { var tmp = Arquivo + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(this, Op)); File.Move(tmp, Arquivo, true); }
        catch (Exception e) { Log.Escrever("config", "não gravei a config: " + e.Message); }
    }
}
