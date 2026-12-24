using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FHub.App;

/// <summary>A aba do próprio FHub (programas e opções), toda à vista: grade 1,4 | 1 | 1 (protótipo LAY.hub).</summary>
public sealed class AbaHub(Nucleo n, Janela j)
{
    readonly Border _progs = new(), _add = new();
    string _fase = "soltar"; Entrada? _lido; string _msgErro = "";

    public UIElement Montar()
    {
        var pg = new Pagina { Palco = null, Colunas = [1.4, 1, 1] };
        AtualizarProgramas(); AtualizarAdicionar();
        pg.Celulas.Add(new(_progs, 0, 0, 8));
        pg.Celulas.Add(new(_add, 0, 8, 4));
        pg.Celulas.Add(new(Windows(), 1, 0, 4));
        pg.Celulas.Add(new(JanelaC(), 1, 4, 5));
        pg.Celulas.Add(new(Sobre(), 1, 9, 3));
        pg.Celulas.Add(new(BandejaC(), 2, 0, 6));
        pg.Celulas.Add(new(AtalhosC(), 2, 6, 6));
        return Janela.MontarPagina(pg);
    }

    // ------------------------------------------------------------ programas
    public void AtualizarProgramas()
    {
        var itens = new List<UIElement>();
        foreach (var e in n.Entradas.Where(e => e.Programa == null))
        {
            var tile = Tile("alerta", "Erro");
            var nome = P.Col(0, P.Txt(e.Nome, 13, semi: true), P.Quebra(P.Txt($"{Path.GetFileName(e.Arquivo)} {e.Erro}", 12, "Erro")));
            var it = P.Item(P.Lin(10, tile, P.Cresce(nome), P.Botao("Remover", () => n.Remover(e), P.Tipo.Perigo)), minAltura: 58);
            it.SetResourceReference(Border.BorderBrushProperty, "Erro"); it.Opacity = 1;
            itens.Add(it);
        }
        foreach (var p in n.Instalados)
        {
            var off = n.Cfg.Desativados.Contains(p.Id);
            var est = Nucleo.SeguroEstado(p);
            var e = n.Entradas.First(x => x.Programa == p);
            var tile = Tile(p.Icone, null); Tema.CorDoPrograma(tile, p.Cor, p.CorEscura); ((Icone)tile.Child).SetResourceReference(Icone.ForegroundProperty, "P");
            var nome = P.Col(0, P.Txt(p.Nome, 13, semi: true), P.Txt2($"{Path.GetFileName(e.Arquivo)} · {p.Versao} · usa {p.Usa}", 12));
            var estado = P.Lin(6, P.Bolinha(off ? TipoEstado.Neutro : est.Tipo), P.Largura(P.Txt2(off ? "Desativado" : est.Texto), 130));
            var mais = P.Botao("", () => { }, icone: "mais3", dica: "Mais");
            mais.MouseLeftButtonUp += (_, _) => Menu.Abrir(mais, [
                new ItemMenu(p.Nome, null, Titulo: true),
                new ItemMenu("Abrir", () => n.Ir(p.Id), Icone: "seta"),
                ItemMenu.Sep(),
                new ItemMenu("Mover para cima", () => n.Mover(p.Id, -1), Icone: "voltar"),
                new ItemMenu("Mover para baixo", () => n.Mover(p.Id, 1), Icone: "seta"),
                ItemMenu.Sep(),
                new ItemMenu(off ? "Ativar" : "Desativar", () => n.Ativar(p.Id, off), Icone: "desligar"),
                new ItemMenu("Remover", () => n.Remover(e), Icone: "lixo", Perigo: true)]);
            var abrir = P.Botao("", () => n.Ir(p.Id), icone: "seta", dica: "Abrir"); abrir.Ativo = !off;
            var linha = P.Lin(10, tile, P.Cresce(nome), estado, P.Chave(!off, v => n.Ativar(p.Id, v)), mais, abrir);
            var it = P.Item(linha, minAltura: 58); if (off) it.Opacity = .55;
            itens.Add(it);
        }
        var corpo = P.Col(10, itens.Count == 0 ? P.Vazio("Nenhum programa. Solte um .dll ao lado.") : P.Lista(itens), P.Txt3("A ordem da lista vale para o trilho e para a bandeja. Use o ⋯ para mudar."));
        _progs.Child = P.Cartao("Programas", "pacote", corpo, P.Botao("Abrir a pasta", () => Abrir(Pastas.Programas), icone: "pasta"));
    }

    static Border Tile(string icone, string? cor)
    {
        var t = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = P.Ic(icone, 22, cor) };
        ((Icone)t.Child).HorizontalAlignment = HorizontalAlignment.Center;
        t.SetResourceReference(Border.BackgroundProperty, "C2"); t.SetResourceReference(Border.BorderBrushProperty, "B2");
        return t;
    }

    // ------------------------------------------------------------ adicionar .dll (soltar ou escolher)
    void AtualizarAdicionar()
    {
        Pilha corpo;
        if (_fase is "ok" or "repetido" && _lido?.Programa is { } p)
        {
            var velho = n.Prog(p.Id);
            var tile = Tile(p.Icone, null); Tema.CorDoPrograma(tile, p.Cor, p.CorEscura); ((Icone)tile.Child).SetResourceReference(Icone.ForegroundProperty, "P");
            var info = P.Col(0, P.Txt(p.Nome, 13, semi: true), P.Txt2($"{Path.GetFileName(_lido.Arquivo)} · {p.Versao}{(velho != null ? $" (instalada: {velho.Versao})" : "")} · usa {p.Usa}", 12));
            corpo = P.Col(10, P.Item(P.Lin(10, tile, P.Cresce(info)), minAltura: 64),
                velho != null ? P.Aviso(P.TipoAviso.Alerta, "info", "Já está instalado. Trocar mantém as opções e os dados.") : null,
                P.Vao(),
                P.Lin(8, P.Vao(), P.Botao("Cancelar", () => Fase("soltar")), P.Botao(velho != null ? $"Trocar pela {p.Versao}" : "Adicionar", Instalar, P.Tipo.Acao)));
        }
        else
        {
            var erro = _fase == "erro";
            var z = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(18), AllowDrop = true };
            z.SetResourceReference(Border.BorderBrushProperty, erro ? "Erro" : "SobreBorda");
            z.BorderBrush = null; z.SetResourceReference(Border.BorderBrushProperty, erro ? "Erro" : "SobreBorda");
            var dentro = P.Col(8,
                P.Ic(erro ? "alerta" : "arquivo", 30, erro ? "Erro" : "Texto2"),
                P.Txt(erro ? _msgErro : "Solte o arquivo .dll aqui", 13, "Texto", true),
                P.Quebra(P.Txt2(erro ? "Só entram arquivos feitos para o FHub (eles trazem nome, ícone e versão)." : "ou copie para a pasta programas: o FHub acha sozinho")),
                P.Botao(erro ? "Escolher outro" : "Escolher arquivo", Escolher, erro ? P.Tipo.Normal : P.Tipo.Acao));
            foreach (FrameworkElement f in dentro.Children) { f.HorizontalAlignment = HorizontalAlignment.Center; if (f is TextBlock tb) tb.TextAlignment = TextAlignment.Center; }
            dentro.VerticalAlignment = VerticalAlignment.Center;
            z.Child = dentro;
            z.DragEnter += (_, e) => z.SetResourceReference(Border.BorderBrushProperty, "Acento");
            z.DragLeave += (_, e) => z.SetResourceReference(Border.BorderBrushProperty, "SobreBorda");
            z.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] fs && fs.Length > 0) Ler(fs[0]); };
            // a borda tracejada do protótipo
            z.BorderThickness = new Thickness(0);
            var tr = new System.Windows.Shapes.Rectangle { RadiusX = 10, RadiusY = 10, StrokeDashArray = [4, 3], StrokeThickness = 1, IsHitTestVisible = false };
            tr.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, erro ? "Erro" : "SobreBorda");
            var g = new Grid { AllowDrop = true }; g.Children.Add(tr); g.Children.Add(z);
            z.Background = System.Windows.Media.Brushes.Transparent;
            corpo = P.Col(0, P.Cresce(g));
        }
        _add.Child = P.Cartao("Adicionar programa", "mais", corpo);
    }
    void Fase(string f) { _fase = f; AtualizarAdicionar(); }
    void Escolher()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Programa do FHub (*.dll)|*.dll", Title = "Escolher programa do FHub" };
        if (d.ShowDialog(j) == true) Ler(d.FileName);
    }
    void Ler(string arq)
    {
        _lido = Carregador.Ler(arq);
        if (_lido.Programa == null) { _msgErro = $"{Path.GetFileName(arq)} {_lido.Erro}"; Fase("erro"); }
        else Fase(n.Prog(_lido.Programa.Id) != null ? "repetido" : "ok");
    }
    void Instalar()
    {
        if (_lido == null) return;
        var r = n.Instalar(_lido.Arquivo);
        if (r != "") { _msgErro = r; Fase("erro"); } else Fase("soltar");
    }

    // ------------------------------------------------------------ opções
    UIElement Windows()
    {
        var c = n.Cfg;
        var rapido = P.Op("Iniciar mais rápido", "Pelo Agendador, sem a fila", P.Chave(c.IniciarRapido, v => { c.IniciarRapido = v; Inicio(); }), sub: true);
        var min = P.Op("Iniciar minimizado", "Só o ícone na bandeja", P.Chave(c.IniciarMinimizado, v => { c.IniciarMinimizado = v; Inicio(); }), sub: true);
        Border? win = null;
        void Vis() { rapido.Visibility = min.Visibility = c.IniciarWindows ? Visibility.Visible : Visibility.Collapsed; if (win != null) win.BorderThickness = new Thickness(0, 0, 0, c.IniciarWindows ? 1 : 0); }
        win = P.Op("Iniciar com o Windows", null, P.Chave(c.IniciarWindows, v => { c.IniciarWindows = v; Vis(); Inicio(); }));
        Vis();
        return P.Cartao("Windows", "windows", P.Linhas(win, rapido, min));
    }
    void Inicio() { n.OpcoesMudaram(); if (!n.Teste) InicioWindows.Aplicar(n.Cfg.IniciarWindows, n.Cfg.IniciarRapido, n.Cfg.IniciarMinimizado); }

    UIElement JanelaC()
    {
        var c = n.Cfg;
        string[] tams = ["Máx. (1440 × 810)", "Mín. (1080 × 608)"];
        return P.Cartao("Janela", "janela", P.Linhas(
            P.Op("Tamanho", null, P.Valor(c.Tamanho == "min" ? tams[1] : tams[0], tams, v => { c.Tamanho = v.StartsWith("Mín") ? "min" : "max"; n.OpcoesMudaram(); j.AplicarTamanho(); })),
            P.Op("Tema", null, P.Valor(c.Tema, ["Escuro", "Claro", "Seguir o Windows"], v => { c.Tema = v; n.OpcoesMudaram(); Programa.AplicarTema(c); })),
            P.Op("Ao clicar no ✕", "Segurar o ✕ por 1 s sempre sai", P.Valor(c.AoFechar, ["Esconder na bandeja", "Sair"], v => { c.AoFechar = v; n.OpcoesMudaram(); })),
            P.Op("Ao abrir", null, P.Valor(c.AoAbrir, ["Último programa usado", "Sempre o primeiro"], v => { c.AoAbrir = v; n.OpcoesMudaram(); }))));
    }

    UIElement BandejaC()
    {
        var c = n.Cfg;
        var linhas = n.Instalados.Select(p =>
        {
            var nome = P.Lin(10, P.Ic(p.Icone, 18), P.Txt(p.Nome));
            Tema.CorDoPrograma(nome, p.Cor, p.CorEscura); ((Icone)nome.Children[0]).SetResourceReference(Icone.ForegroundProperty, "P");
            var l = P.Op("", null, P.Chave(c.NaBandeja.GetValueOrDefault(p.Id, true), v => { c.NaBandeja[p.Id] = v; n.OpcoesMudaram(); }), curta: true);
            ((Pilha)((Pilha)l.Child).Children[0]).Children[0].Visibility = Visibility.Collapsed;
            ((Pilha)((Pilha)l.Child).Children[0]).Children.Add(nome);
            return (UIElement)l;
        }).ToList();
        linhas.Add(P.Op("Clique no ícone", null, P.Valor(c.Clique, ["Abre ou esconde", "Só abre"], v => { c.Clique = v; n.OpcoesMudaram(); }), curta: true));
        linhas.Add(P.Op("Duplo clique", null, P.Valor(c.Duplo, ["Só abre", "Nada"], v => { c.Duplo = v; n.OpcoesMudaram(); }), curta: true));
        return P.Cartao("Menu da bandeja", "bandeja", P.Linhas(linhas.ToArray()));
    }

    UIElement AtalhosC()
    {
        var corpo = P.Col(0);
        void Grupo(string titulo, Pilha lista) { var t = P.Txt2(titulo); t.Margin = new Thickness(0, 4, 0, 0); corpo.Children.Add(t); corpo.Children.Add(lista); }
        Grupo("FHub", j.ListaAtalhos("hub", [("mostrar", "Mostrar ou esconder o FHub")]));
        foreach (var p in n.Ativos)
        {
            var a = Nucleo.SeguroAtalhos(p).Select(x => (x.Id, x.Nome)).ToList();
            if (a.Count > 0) Grupo(p.Nome, j.ListaAtalhos(p.Id, a));
        }
        return P.Cartao("Atalhos globais", "teclado", corpo, P.Txt3("valem com o FHub escondido"));
    }

    UIElement Sobre() => P.Cartao("Sobre", "info", P.Linhas(
        P.Op($"FHub {Versao.Hub}", "Hub dos programas do finjackin · GPLv3", P.Botao("Abrir a pasta", () => Abrir(Pastas.Base))),
        P.Op("Relatório", "relatorios\\fhub.log", P.Botao("Abrir", () => Abrir(Log.Arquivo)))));

    static void Abrir(string caminho) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(caminho) { UseShellExecute = true }); } catch { } }
}
