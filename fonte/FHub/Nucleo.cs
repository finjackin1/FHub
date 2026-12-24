using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace FHub.App;

/// <summary>O que o hub entrega a cada programa.</summary>
sealed class HubDoPrograma(Nucleo n, IPrograma p) : IHub
{
    public string PastaDados { get; } = Pastas.Dados(p.Id);
    public bool Teste => n.Teste;
    public void Log(string texto) => App.Log.Escrever(p.Id, texto);
    public void NaTela(Action a) { var d = Application.Current?.Dispatcher; if (d == null) return; if (d.CheckAccess()) a(); else d.BeginInvoke(a); }
    public void EstadoMudou() => NaTela(n.EstadoMudou);
    public UIElement CartaoAtalhos() => n.Janela!.CartaoAtalhos(p);
    public void Avisar(string texto) => NaTela(() => n.Avisar(texto));
}

/// <summary>Estado do hub: programas carregados, opções, janela, bandeja e atalhos.</summary>
public sealed class Nucleo
{
    public Config Cfg { get; } = Config.Ler();
    public List<Entrada> Entradas { get; private set; } = [];
    public Janela? Janela { get; private set; }
    Bandeja? _bandeja;
    AtalhosGlobais? _atalhos;
    public bool Teste { get; }
    public string Atual { get; private set; } = "hub";

    public Nucleo(bool teste) { Teste = teste; }

    public IEnumerable<IPrograma> Instalados => Ordenar(Entradas.Where(e => e.Programa != null).Select(e => e.Programa!));
    public IEnumerable<IPrograma> Ativos => Instalados.Where(p => !Cfg.Desativados.Contains(p.Id));
    public IEnumerable<string> Ordem => Ativos.Select(p => p.Id).Append("hub");
    public IPrograma? Prog(string id) => Instalados.FirstOrDefault(p => p.Id == id);

    IEnumerable<IPrograma> Ordenar(IEnumerable<IPrograma> l) => l.OrderBy(p => { var i = Cfg.Ordem.IndexOf(p.Id); return i < 0 ? 999 : i; });

    public void Iniciar(bool minimizado)
    {
        Entradas = Carregador.Todos();
        foreach (var p in Instalados) if (!Cfg.Ordem.Contains(p.Id)) Cfg.Ordem.Add(p.Id);
        foreach (var p in Ativos) IniciarPrograma(p);
        // atalhos que o programa trouxe (importados do programa antigo): só na 1ª vez
        foreach (var p in Instalados.Where(p => !Cfg.AtalhosVistos.Contains(p.Id)))
        {
            foreach (var a in SeguroAtalhos(p).Where(a => a.Padrao != "" && !Cfg.Atalhos.ContainsValue(a.Padrao))) Cfg.Atalhos[$"{p.Id}.{a.Id}"] = a.Padrao;
            Cfg.AtalhosVistos.Add(p.Id);
        }
        Cfg.Gravar();
        Janela = new Janela(this);
        // cria a janela do Windows já (sem mostrar): os atalhos globais precisam dela mesmo quando o FHub abre minimizado
        if (!Teste) new System.Windows.Interop.WindowInteropHelper(Janela).EnsureHandle();
        Atual = Cfg.AoAbrir.StartsWith("Sempre") || string.IsNullOrEmpty(Cfg.Ultima) || !Ordem.Contains(Cfg.Ultima) ? (Ativos.FirstOrDefault()?.Id ?? "hub") : Cfg.Ultima;
        Janela.Montar();
        Janela.Ir(Atual);
        if (!Teste)
        {
            _bandeja = new Bandeja(this);
            if (!minimizado) Janela.Mostrar();
        }
    }

    void IniciarPrograma(IPrograma p)
    {
        try { p.Iniciar(new HubDoPrograma(this, p)); Log.Escrever("hub", $"iniciou {p.Id}"); }
        catch (Exception e) { Log.Escrever("hub", $"{p.Id} falhou ao iniciar: {e}"); }
    }

    /// <summary>Chamado pela janela quando o HWND existe.</summary>
    public void LigarAtalhos(System.Windows.Interop.HwndSource f) { _atalhos = new AtalhosGlobais(f); _atalhos.TecladoMudou += () => RegistrarAtalhos(); RegistrarAtalhos(); }

    /// <summary>Solta todos (gravando uma tecla nova); RegistrarAtalhos volta.</summary>
    public void PausarAtalhos() => _atalhos?.Limpar();

    public List<string> RegistrarAtalhos()
    {
        var falhas = new List<string>();
        if (_atalhos == null || Teste) return falhas;
        _atalhos.Limpar();
        if (Cfg.Atalhos.TryGetValue("hub.mostrar", out var th) && th != "" && !_atalhos.Registrar(th, () => Janela?.Alternar())) falhas.Add(th);
        foreach (var p in Ativos)
            foreach (var a in SeguroAtalhos(p))
                if (Cfg.Atalhos.TryGetValue($"{p.Id}.{a.Id}", out var t) && t != "")
                    if (!_atalhos.Registrar(t, a.Acao)) falhas.Add(t);
        if (falhas.Count > 0) Log.Escrever("atalho", "em uso por outro programa: " + string.Join(", ", falhas));
        return falhas;
    }

    public static IEnumerable<AcaoAtalho> SeguroAtalhos(IPrograma p) { try { return p.Atalhos().ToList(); } catch { return []; } }
    public static Estado SeguroEstado(IPrograma p) { try { return p.Estado; } catch { return new(TipoEstado.Erro, "erro"); } }

    public void Ir(string id)
    {
        Atual = Ordem.Contains(id) ? id : "hub";
        if (Atual != "hub") { Cfg.Ultima = Atual; Cfg.Gravar(); }
        Janela?.Ir(Atual);
    }

    DispatcherOperation? _pendente;
    public void EstadoMudou()
    {
        if (_pendente != null) return; // junta várias mudanças seguidas num redesenho só
        _pendente = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _pendente = null; Janela?.AtualizarEstados(); });
    }

    public void Avisar(string t) { Janela?.Avisar(t); if (Janela?.IsVisible != true) _bandeja?.Balao(t); }

    public void OpcoesMudaram(bool redesenharTudo = false)
    {
        Cfg.Gravar();
        if (redesenharTudo) Janela?.Remontar();
    }

    // ------------------------------------------------------------ programas: ativar, mover, remover, adicionar
    public void Ativar(string id, bool on)
    {
        if (on) { Cfg.Desativados.Remove(id); if (Prog(id) is { } p) IniciarPrograma(p); }
        else { if (!Cfg.Desativados.Contains(id)) Cfg.Desativados.Add(id); try { Prog(id)?.Parar(); } catch { } }
        Cfg.Gravar(); RegistrarAtalhos(); Janela?.Remontar();
    }
    public void Mover(string id, int d)
    {
        var l = Instalados.Select(p => p.Id).ToList(); var i = l.IndexOf(id); var j = i + d;
        if (i < 0 || j < 0 || j >= l.Count) return;
        l.RemoveAt(i); l.Insert(j, id); Cfg.Ordem = l; Cfg.Gravar(); Janela?.Remontar();
    }
    public void Remover(Entrada e)
    {
        try { e.Programa?.Parar(); } catch { }
        try { MoverParaLixeira(e.Arquivo); }
        catch (Exception x) { Avisar("Não consegui tirar o arquivo: " + x.Message); return; }
        Entradas.Remove(e);
        if (e.Programa != null) { Cfg.Ordem.Remove(e.Programa.Id); Cfg.Gravar(); }
        RegistrarAtalhos(); Janela?.Remontar();
    }
    static void MoverParaLixeira(string arquivo)
    {
        var pasta = Path.GetDirectoryName(arquivo)!;
        var alvo = Path.GetFileName(pasta) == Path.GetFileNameWithoutExtension(arquivo) && pasta != Pastas.Programas ? pasta : arquivo;
        if (Directory.Exists(alvo)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(alvo, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(alvo, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    /// <summary>Copia o .dll para programas\ e liga. Se já existe (mesmo Id), troca e pede para reabrir o FHub.</summary>
    public string Instalar(string origem)
    {
        var e = Carregador.Ler(origem);
        if (e.Programa == null) return e.Erro!;
        var velho = Entradas.FirstOrDefault(x => x.Programa?.Id == e.Programa.Id);
        var destino = Path.Combine(Pastas.Programas, Path.GetFileName(origem));
        if (velho != null) destino = velho.Arquivo;
        try { File.Copy(origem, destino, true); }
        catch (Exception x) { return "não consegui copiar: " + x.Message; }
        if (velho != null) { Avisar($"{e.Programa.Nome} {e.Programa.Versao} instalado. Reabra o FHub para usar a versão nova."); return ""; }
        var nova = Carregador.Ler(destino);
        Entradas.Add(nova);
        if (nova.Programa != null) { Cfg.Ordem.Add(nova.Programa.Id); Cfg.Gravar(); IniciarPrograma(nova.Programa); RegistrarAtalhos(); Janela?.Remontar(); Ir(nova.Programa.Id); }
        return "";
    }

    public void Sair()
    {
        foreach (var p in Ativos) { try { p.Parar(); } catch (Exception e) { Log.Escrever("hub", $"{p.Id} ao parar: {e.Message}"); } }
        _atalhos?.Limpar();
        _bandeja?.Dispose();
        Cfg.Gravar();
        Log.Escrever("hub", "saiu");
        Application.Current.Shutdown();
    }
}
