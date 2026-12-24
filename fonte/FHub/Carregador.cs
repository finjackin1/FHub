using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace FHub.App;

/// <summary>Um .dll da pasta programas: carregado (Programa) ou com erro (Erro).</summary>
public sealed class Entrada
{
    public required string Arquivo { get; init; }
    public IPrograma? Programa { get; init; }
    public string? Erro { get; init; }
    public string Nome => Programa?.Nome ?? Path.GetFileNameWithoutExtension(Arquivo);
}

/// <summary>Lê os .dll de programas\ (soltos ou programas\Nome\Nome.dll com dependências ao lado).
/// Cada um em contexto próprio; o contrato (FHub.Contrato) é sempre o do hub. Lê o arquivo em memória: dá para trocar o .dll com o FHub aberto.</summary>
public static class Carregador
{
    sealed class Contexto(string pasta) : AssemblyLoadContext(isCollectible: false)
    {
        protected override Assembly? Load(AssemblyName n)
        {
            if (n.Name is "FHub.Contrato") return null; // usa o do hub
            var p = Path.Combine(pasta, n.Name + ".dll");
            if (File.Exists(p)) { using var s = File.OpenRead(p); return LoadFromStream(s); }
            return null;
        }
    }

    public static IEnumerable<string> Arquivos()
    {
        var raiz = Pastas.Programas;
        foreach (var f in Directory.GetFiles(raiz, "*.dll")) yield return f;
        foreach (var d in Directory.GetDirectories(raiz))
        {
            var f = Path.Combine(d, Path.GetFileName(d) + ".dll");
            if (File.Exists(f)) yield return f;
        }
    }

    /// <summary>Confere sem instalar (Adicionar programa): devolve nome/versão/erro.</summary>
    public static Entrada Ler(string arquivo)
    {
        try
        {
            var ctx = new Contexto(Path.GetDirectoryName(arquivo)!);
            Assembly a;
            using (var s = new MemoryStream(File.ReadAllBytes(arquivo))) a = ctx.LoadFromStream(s);
            var at = a.GetCustomAttribute<ProgramaFHubAttribute>();
            if (at == null) return new() { Arquivo = arquivo, Erro = "não é um programa do FHub (sem nome, ícone e versão)." };
            if (at.Contrato != Versao.Contrato)
                return new() { Arquivo = arquivo, Erro = at.Contrato > Versao.Contrato ? $"feito para um FHub mais novo (contrato {at.Contrato}; este é o {Versao.Contrato}). Atualize o FHub." : $"feito para um FHub antigo (contrato {at.Contrato}). Atualize o programa." };
            if (Activator.CreateInstance(at.Classe) is not IPrograma p) return new() { Arquivo = arquivo, Erro = "a classe do programa não segue o contrato." };
            return new() { Arquivo = arquivo, Programa = p };
        }
        catch (BadImageFormatException) { return new() { Arquivo = arquivo, Erro = "não é um programa do FHub (arquivo .dll de outro tipo)." }; }
        catch (Exception e) { return new() { Arquivo = arquivo, Erro = "não carregou: " + (e.InnerException ?? e).Message }; }
    }

    public static List<Entrada> Todos()
    {
        var l = new List<Entrada>();
        foreach (var f in Arquivos()) { var e = Ler(f); l.Add(e); Log.Escrever("carregador", e.Erro == null ? $"{Path.GetFileName(f)} → {e.Programa!.Nome} {e.Programa.Versao}" : $"{Path.GetFileName(f)}: {e.Erro}"); }
        // mesmo Id duas vezes: fica o primeiro
        return l.GroupBy(e => e.Programa?.Id ?? e.Arquivo).Select(g => g.First()).ToList();
    }
}
