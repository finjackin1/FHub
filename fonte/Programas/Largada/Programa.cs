using System.IO;
using System.Windows;
using System.Windows.Controls;
using FHub;
using static Largada.Inicializacao;

[assembly: ProgramaFHub(typeof(Largada.Programa), FHub.Versao.Contrato)]

namespace Largada;

/// <summary>Largada no FHub: tira programas da fila lenta da inicialização do Windows (Run) e põe no caminho rápido
/// (tarefa de logon no Agendador). Tela = proposta C: palco com o resumo e o Acelerar; fila lenta, caminho rápido e adicionar.</summary>
public sealed class Programa : IPrograma
{
    public string Id => "largada";
    public string Nome => "Largada";
    public string Curto => "Inicialização";
    public string Versao => "0.3.0";
    public string Cor => "#A77BFF";
    public string CorEscura => "#2A1F44";
    public string Icone => "largada";
    public string Usa => "Agendador do Windows";

    IHub _hub = null!;
    Quadro _q = new([], [], "");
    readonly HashSet<string> _marcados = [];
    string _op = ""; string _msg = ""; bool _lendo;
    readonly Border _slotPalco = new(), _slotLenta = new(), _slotRapido = new(), _slotAdd = new();
    string _exe = "", _nomeAdd = "", _erroAdd = "";

    public void Iniciar(IHub hub)
    {
        _hub = hub;
        if (hub.Teste)
            _q = new([new("Steam", "\"C:\\Steam\\steam.exe\" -silent", Tipo.Lento, true), new("Spotify", "Spotify.exe /minimized", Tipo.Lento, false), new("Discord", "Update.exe --processStart Discord.exe", Tipo.Duplicado, true), new("Obsidian", "Obsidian.exe", Tipo.Adicionado, false)], ["FHub"], "");
        else Reler();
    }
    public void Parar() { }

    void Reler()
    {
        if (_lendo) return; _lendo = true;
        Task.Run(Ler).ContinueWith(t => _hub.NaTela(() =>
        {
            _lendo = false;
            if (t.IsCompletedSuccessfully) { _q = t.Result; if (_marcados.Count == 0) foreach (var i in _q.Lista.Where(i => i.Estado == Tipo.Lento && !i.GanhoPouco)) _marcados.Add(i.Nome); }
            _marcados.RemoveWhere(n => !_q.Lista.Any(i => i.Nome == n && i.Estado == Tipo.Lento));
            Atualizar(); _hub.EstadoMudou();
        }));
    }

    IEnumerable<Item> Lentos => _q.Lista.Where(i => i.Estado is Tipo.Lento or Tipo.Duplicado);
    IEnumerable<Item> Rapidos => _q.Lista.Where(i => i.Estado is Tipo.Rapido or Tipo.Adicionado);
    List<Item> Duplicados => [.. _q.Lista.Where(i => i.Estado == Tipo.Duplicado)];

    public Estado Estado => Duplicados.Count > 0 ? new(TipoEstado.Aviso, Duplicados.Count == 1 ? "1 duplicado" : $"{Duplicados.Count} duplicados")
        : new(TipoEstado.Ok, $"{_q.Lista.Count(i => i.Estado == Tipo.Lento)} na fila lenta");
    public IEnumerable<ItemBandeja> Bandeja() => [];
    public IEnumerable<AcaoAtalho> Atalhos() => [];

    // ------------------------------------------------------------ ações (com a janela de administrador)
    void Rodar(string aviso, Func<Resultado> f, string feito)
    {
        _op = "admin"; _msg = aviso; Atualizar();
        Task.Run(f).ContinueWith(t => _hub.NaTela(() =>
        {
            var r = t.IsCompletedSuccessfully ? t.Result : new Resultado(false, t.Exception?.InnerException?.Message ?? "erro", [], [], []);
            _hub.Log($"{feito}: rodou={r.Rodou} feitos={string.Join(",", r.Feitos)} falhas={string.Join(",", r.Falhas)} duplicados={string.Join(",", r.Duplicados)} {r.Motivo}");
            if (!r.Rodou) { _op = "erro"; _msg = $"Não deu: {r.Motivo}. Nada foi desligado; a inicialização continua como estava."; }
            else if (r.Duplicados.Count > 0) { _op = "erro"; _msg = $"{string.Join(", ", r.Duplicados)} vai abrir duas vezes até corrigir (use Corrigir)."; }
            else if (r.Falhas.Count > 0) { _op = "erro"; _msg = $"Não confirmei no Agendador: {string.Join(", ", r.Falhas)}. Esses continuam como estavam."; }
            else { _op = "feito"; _msg = $"{r.Feitos.Count} {(r.Feitos.Count == 1 ? "programa" : "programas")} {feito}. Vale no próximo logon."; }
            _marcados.Clear(); Reler();
        }));
    }
    void Acelerar() { var sel = _q.Lista.Where(i => _marcados.Contains(i.Nome) && i.Estado == Tipo.Lento).ToDictionary(i => i.Nome, i => i.Comando); if (sel.Count > 0) Rodar("Aguardando a janela de administrador do Windows…", () => Migrar(_hub.PastaDados, sel), "acelerados"); }
    void DesfazerTudo() { var l = Rapidos.ToList(); if (l.Count > 0) Rodar("Aguardando a janela de administrador do Windows…", () => Desfazer(_hub.PastaDados, [.. l.Select(i => i.Nome)], [.. l.Where(i => i.Estado == Tipo.Adicionado).Select(i => i.Nome)]), "devolvidos à fila normal"); }
    void DesfazerUm(Item i) => Rodar("Aguardando a janela de administrador do Windows…", () => Desfazer(_hub.PastaDados, [i.Nome], i.Estado == Tipo.Adicionado ? [i.Nome] : []), "devolvido à fila normal");
    void Corrigir() { foreach (var d in Duplicados) Definir(d.Nome, false); _op = "feito"; _msg = "Duplicado corrigido: agora abre uma vez só, pelo caminho rápido."; Reler(); }

    // ============================================================ TELA
    public Pagina CriarPagina()
    {
        var pg = new Pagina { Palco = Palco.Montar(_slotPalco, new Border(), "escudo", "Agendador do Windows · pede administrador"), LarguraPalco = 380, Colunas = [1, 1] };
        ((Grid)pg.Palco).RowDefinitions[0].MinHeight = 0;
        pg.Celulas.Add(new(_slotLenta, 0, 0, 12));
        pg.Celulas.Add(new(_slotRapido, 1, 0, 6));
        pg.Celulas.Add(new(_slotAdd, 1, 6, 6));
        Atualizar();
        return pg;
    }

    void Atualizar()
    {
        var nLentos = _q.Lista.Count(i => i.Estado == Tipo.Lento);
        var marc = _q.Lista.Count(i => _marcados.Contains(i.Nome) && i.Estado == Tipo.Lento);
        var num = P.Txt($"{Lentos.Count()}", 44, semi: true); num.FontFamily = Tema.FonteTitulo;
        var cab = P.Lin(14, num, P.Col(0, P.Txt("programas na fila lenta", 15, semi: true), P.Quebra(P.Txt2("abrem só depois da espera do Windows, um por vez"))));
        UIElement? topo = null;
        if (_op == "admin") topo = P.Aviso(P.TipoAviso.Neutro, "escudo", _msg);
        else if (_op == "feito") topo = P.Aviso(P.TipoAviso.Ok, "check", _msg, P.Botao("Ok", () => { _op = ""; Atualizar(); }, P.Tipo.Programa));
        else if (_op == "erro") topo = P.Aviso(P.TipoAviso.Alerta, "alerta", _msg, P.Botao("Ok", () => { _op = ""; Atualizar(); }));
        else if (Duplicados.Count > 0) topo = P.Aviso(P.TipoAviso.Alerta, "alerta", $"{string.Join(", ", Duplicados.Select(d => d.Nome))} abre duas vezes (tarefa e entrada antiga). Acelerar fica parado até corrigir.", P.Botao("Corrigir", Corrigir, P.Tipo.Programa));
        else if (_q.ErroAgendador != "") topo = P.Aviso(P.TipoAviso.Alerta, "alerta", "Não consegui ler o Agendador; a lista pode estar incompleta.");
        var acel = P.Botao(marc > 0 ? $"Acelerar {marc}" : "Marque quem acelerar", Acelerar, P.Tipo.Programa, grande: true);
        acel.Ativo = marc > 0 && Duplicados.Count == 0 && _op != "admin";
        var desf = P.Botao("Desfazer tudo", DesfazerTudo); desf.Ativo = Rapidos.Any() && _op != "admin";
        _slotPalco.Child = P.Col(14, cab, topo, P.Vao(), acel, P.Lin(8, desf, P.Vao(), P.Botao(_lendo ? "Lendo…" : "Reler", Reler, icone: "atualizar")));
        ((FrameworkElement)_slotPalco.Child).Margin = new Thickness(18, 16, 18, 14);

        var lent = Lentos.Select(i =>
        {
            var dup = i.Estado == Tipo.Duplicado; var on = _marcados.Contains(i.Nome);
            var ck = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Child = on ? P.Ic("check", 14, "SobreAcento", 2.4) : null };
            ck.SetResourceReference(Border.BackgroundProperty, on ? "P" : "Transparente"); ck.SetResourceReference(Border.BorderBrushProperty, on ? "P" : "SobreBorda");
            if (ck.Child is FrameworkElement f) f.HorizontalAlignment = HorizontalAlignment.Center;
            var lin = P.Lin(10, dup ? P.Ic("alerta", 18, "Alerta") : ck, P.Cresce(P.NomeCom(i.Nome, dup ? "abre duas vezes" : "Run do usuário")), P.Txt2(dup ? "" : i.GanhoPouco ? "ganho pequeno" : "ganho grande"));
            UIElement it = dup ? P.Item(lin) : P.ItemClicavel(lin, () => { if (!_marcados.Remove(i.Nome)) _marcados.Add(i.Nome); Atualizar(); });
            if (!dup) ((FrameworkElement)it).ToolTip = i.Comando;
            return it;
        }).ToList();
        _slotLenta.Child = P.Cartao("Fila lenta", "timer", lent.Count == 0 ? P.Col(0, P.Vazio(nLentos == 0 ? "Nada na fila lenta. Tudo abre rápido." : "")) : P.Lista(lent), P.Txt3("marque para acelerar"));

        var rap = Rapidos.Select(i => (UIElement)P.Item(P.Lin(10, P.Ic("largada", 16, "Verde"), P.Cresce(P.NomeCom(i.Nome, i.Estado == Tipo.Adicionado ? "adicionado por você" : "tarefa de logon")), P.Botao("Desfazer", () => DesfazerUm(i))))).ToList();
        rap.AddRange(_q.Fora.Select(f => (UIElement)P.Item(P.Lin(10, P.Ic("largada", 16, "Texto2"), P.Cresce(P.NomeCom(f, "já rápido, fora do Largada"))))));
        _slotRapido.Child = P.Cartao("Caminho rápido", "largada", rap.Count == 0 ? P.Col(0, P.Vazio("Ninguém no caminho rápido ainda.")) : P.Lista(rap), P.Txt3("abrem junto com o logon"));

        var (bExe, tExe) = P.Entrada(_exe); tExe.IsReadOnly = true;
        var (bNome, tNome) = P.Entrada(_nomeAdd); tNome.TextChanged += (_, _) => _nomeAdd = tNome.Text;
        var escolher = P.Botao("Escolher", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Programa ou atalho (*.exe;*.lnk)|*.exe;*.lnk", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) };
            if (d.ShowDialog() != true) return;
            _exe = Resolver(d.FileName); _nomeAdd = Path.GetFileNameWithoutExtension(d.FileName); _erroAdd = ""; Atualizar();
        });
        var add = P.Botao("Adicionar", () =>
        {
            _erroAdd = _exe == "" ? "Escolha o programa." : ValidarNome(_nomeAdd, _q.Lista.Select(i => i.Nome));
            if (_erroAdd != "") { Atualizar(); return; }
            var (n, c) = (_nomeAdd.Trim(), _exe); _exe = ""; _nomeAdd = "";
            Rodar("Aguardando a janela de administrador do Windows…", () => Inicializacao.Adicionar(_hub.PastaDados, n, c), "adicionado ao caminho rápido");
        }, P.Tipo.Programa);
        add.Ativo = _op != "admin";
        _slotAdd.Child = P.Cartao("Adicionar programa", "mais", P.Col(10,
            P.Quebra(P.Txt2("Um .exe ou atalho do Menu Iniciar passa a abrir junto com o logon, sem fila.")),
            P.Campo("Programa", P.Lin(8, P.Cresce(bExe), escolher)), P.Campo("Nome", bNome),
            _erroAdd != "" ? P.Txt(_erroAdd, 12, "Erro") : null, P.Vao(),
            P.Lin(8, P.Ic("escudo", 14, "Apagado"), P.Cresce(P.Txt3("Pede o administrador uma vez.")), add)));
    }

    /// <summary>Atalho .lnk vira o comando de verdade (alvo + argumentos), que é o que o Agendador sabe rodar.</summary>
    static string Resolver(string arq)
    {
        if (!arq.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return $"\"{arq}\"";
        try
        {
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic l = sh.CreateShortcut(arq);
            string alvo = l.TargetPath, args = l.Arguments;
            return string.IsNullOrEmpty(alvo) ? $"\"{arq}\"" : ($"\"{alvo}\" {args}").Trim();
        }
        catch { return $"\"{arq}\""; }
    }
}
