using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FHub.App;

/// <summary>Janela da proposta C: trilho de abas à esquerda (estado de cada programa), cabeçalho, palco + grade de 12 linhas.
/// Tamanho do PowerampPC: projeto 1440×810, a tela inteira escala (Máx. 1 / Mín. 0,75) e encolhe para caber.</summary>
public sealed class Janela : Window
{
    public const double W = 1440, H = 810;
    readonly Nucleo _n;
    readonly Grid _raiz = new() { Width = W, Height = H };
    readonly Border _moldura = new() { BorderThickness = new Thickness(1) };
    readonly StackPanel _abas = new();
    readonly Border _abaHub = new();
    readonly Border _cab = new() { Height = 52 };
    readonly Border _corpo = new() { Padding = new Thickness(16, 0, 16, 16) };
    readonly Border _aviso = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 24), CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 8, 16, 8), BorderThickness = new Thickness(1) };
    readonly Dictionary<string, UIElement> _paginas = [];
    public Dictionary<string, string> ErrosPagina { get; } = [];
    readonly ScaleTransform _escala = new(1, 1);
    AbaHub? _hub;

    public Janela(Nucleo n)
    {
        _n = n;
        Title = "FHub";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true;
        SnapsToDevicePixels = true; UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        FontFamily = Tema.Fonte; FontSize = 13;
        SetResourceReference(BackgroundProperty, "Fundo");
        SetResourceReference(TextElement.ForegroundProperty, "Texto");
        try { Icon = BitmapFrame.Create(new Uri(Path.Combine(Pastas.Base, "fhub.ico"))); } catch { }
        _moldura.SetResourceReference(Border.BorderBrushProperty, "LinhaForte");
        _raiz.LayoutTransform = _escala;
        _raiz.SetResourceReference(Panel.BackgroundProperty, "Fundo");
        _moldura.Child = _raiz;
        Content = _moldura;
        _aviso.SetResourceReference(Border.BackgroundProperty, "Sup"); _aviso.SetResourceReference(Border.BorderBrushProperty, "SupBorda");
        AplicarTamanho();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Dwm.Cantos(h, !Tema.EhClaro);
            _n.LigarAtalhos(HwndSource.FromHwnd(h));
        };
        Closing += (s, e) => { e.Cancel = true; FecharPeloX(); };
        PreviewKeyDown += Tecla;
        Tema.Mudou += () => { if (IsLoaded) Dwm.Cantos(new WindowInteropHelper(this).Handle, !Tema.EhClaro); };
    }

    // ------------------------------------------------------------ tamanho (PowerampPC)
    public double Zoom { get; private set; } = 1;
    public void AplicarTamanho()
    {
        var alvo = _n.Cfg.Tamanho == "min" ? .75 : 1;
        var wa = SystemParameters.WorkArea;
        Zoom = Math.Max(.5, Math.Min(alvo, Math.Min(wa.Width * .96 / W, wa.Height * .94 / H)));
        if (_n.Teste) Zoom = alvo;
        _escala.ScaleX = _escala.ScaleY = Zoom;
        Width = Math.Round(W * Zoom) + 2; Height = Math.Round(H * Zoom) + 2;
        Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Top + (wa.Height - Height) / 2;
    }

    // ------------------------------------------------------------ montagem
    public void Montar()
    {
        _raiz.Children.Clear(); _raiz.ColumnDefinitions.Clear();
        _raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(248) });
        _raiz.ColumnDefinitions.Add(new ColumnDefinition());

        // trilho
        var trilho = new Border { Padding = new Thickness(0, 0, 0, 10) };
        trilho.SetResourceReference(Border.BackgroundProperty, "FundoFundo");
        var marca = P.Lin(10, P.Ic("hub", 20, "Acento"), P.Txt("FHub", 15, semi: true));
        marca.Height = 52; marca.Margin = new Thickness(18, 0, 18, 0);
        marca.MouseLeftButtonDown += Arrastar;
        var sep = new Border { Height = 1, Margin = new Thickness(16, 6, 16, 10) }; sep.SetResourceReference(Border.BackgroundProperty, "Linha");
        var tg = new Grid();
        tg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tg.RowDefinitions.Add(new RowDefinition());
        tg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var vaoArrasto = new Border { Background = Brushes.Transparent }; vaoArrasto.MouseLeftButtonDown += Arrastar;
        Grid.SetRow(_abas, 1); Grid.SetRow(vaoArrasto, 2); Grid.SetRow(sep, 3); Grid.SetRow(_abaHub, 4);
        tg.Children.Add(marca); tg.Children.Add(_abas); tg.Children.Add(vaoArrasto); tg.Children.Add(sep); tg.Children.Add(_abaHub);
        trilho.Child = tg;
        _raiz.Children.Add(trilho);

        // lado
        var lado = new Grid();
        lado.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        lado.RowDefinitions.Add(new RowDefinition());
        Grid.SetColumn(lado, 1);
        _cab.Background = Brushes.Transparent;
        _cab.MouseLeftButtonDown += Arrastar;
        Grid.SetRow(_corpo, 1);
        lado.Children.Add(_cab); lado.Children.Add(_corpo);
        _raiz.Children.Add(lado);
        Grid.SetColumnSpan(_aviso, 2);
        _raiz.Children.Add(_aviso);
        DesenharTrilho();
    }

    public void Remontar()
    {
        foreach (var k in _paginas.Keys.Where(k => k != "hub" && !_n.Ordem.Contains(k)).ToList()) _paginas.Remove(k);
        _paginas.Remove("hub"); _hub = null;
        Ir(_n.Ordem.Contains(_n.Atual) ? _n.Atual : "hub");
    }

    void Arrastar(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed && e.ClickCount == 1) try { DragMove(); } catch { } }

    void DesenharTrilho()
    {
        _abas.Children.Clear();
        foreach (var p in _n.Instalados)
        {
            var off = _n.Cfg.Desativados.Contains(p.Id);
            _abas.Children.Add(Aba(p.Id, p.Curto, p.Icone, p.Cor, p.CorEscura, off ? null : Nucleo.SeguroEstado(p), off));
        }
        _abaHub.Child = Aba("hub", "FHub", "opcoes", Tema.Escuro["Acento"], Tema.Escuro["AcentoEscuro"], null, false);
    }

    FrameworkElement Aba(string id, string nome, string icone, string cor, string escura, Estado? est, bool off)
    {
        var sel = _n.Atual == id;
        var c = new Clicavel(() => _n.Ir(id)) { Height = 62, Margin = new Thickness(8, 0, 8, 4), Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(0),
            Fundo = sel ? "Fundo" : "Transparente", FundoSobre = sel ? "Fundo" : "TrilhoSobre", Borda = "Transparente", BordaSobre = "Transparente", ToolTip = null };
        if (off) { c.Ativo = false; c.Opacity = .5; }
        Tema.CorDoPrograma(c, cor, escura);
        var tile = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = P.Ic(icone, 20, "P") };
        tile.SetResourceReference(Border.BackgroundProperty, sel ? "PEscuro" : "C2");
        tile.SetResourceReference(Border.BorderBrushProperty, sel ? "P" : "B2");
        ((Icone)tile.Child).HorizontalAlignment = HorizontalAlignment.Center;
        UIElement linha2 = id == "hub" ? P.Txt("programas e opções", 12, sel ? "Texto" : "Texto2")
            : off ? P.Txt("desativado", 12, "Texto2")
            : P.Lin(6, P.Bolinha(est!.Value.Tipo), P.Txt(est.Value.Texto, 12, sel ? "Texto" : "Texto2"));
        var txt = P.Col(0, P.Txt(nome, 13, semi: true), linha2); txt.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid { ClipToBounds = false };
        g.Children.Add(P.Lin(12, tile, P.Cresce(txt)));
        if (sel)
        {
            var barra = new Border { Width = 3, Margin = new Thickness(-18, 16, 0, 16), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(0, 3, 3, 0) };
            barra.SetResourceReference(Border.BackgroundProperty, "P");
            g.Children.Add(barra);
        }
        c.Child = g;
        Automacao(c, id == "hub" ? "FHub, programas e opções" : $"{nome}, {(off ? "desativado" : est!.Value.Texto)}");
        return c;
    }
    static void Automacao(UIElement e, string nome) => System.Windows.Automation.AutomationProperties.SetName(e, nome);

    void DesenharCabecalho(string id)
    {
        var p = _n.Prog(id);
        var titulo = P.Txt(p?.Nome ?? "FHub", 18, semi: true); titulo.FontFamily = Tema.FonteTitulo;
        var arq = p == null ? "programas e opções" : $"{Path.GetFileName(_n.Entradas.First(e => e.Programa == p).Arquivo)} · {p.Versao}";
        var min = BotaoBarra("min", 40, false, () => WindowState = WindowState.Minimized, "Minimizar");
        var fechar = BotaoFechar();
        var l = P.Lin(10, titulo, P.Txt3(arq), P.Vao(), min, fechar);
        min.VerticalAlignment = VerticalAlignment.Top; fechar.VerticalAlignment = VerticalAlignment.Top;
        l.Margin = new Thickness(18, 0, 0, 0);
        var g = new Pilha { Horizontal = true, Espaco = 10 };
        _cab.Child = l;
    }

    Clicavel BotaoBarra(string icone, double largura, bool vermelho, Action a, string dica)
    {
        var b = new Clicavel(a) { Width = largura, Height = 40, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0), Fundo = "Transparente", Borda = "Transparente", BordaSobre = "Transparente", FundoSobre = vermelho ? "Fechar" : "C2", ToolTip = dica, Child = P.Ic(icone, 16) };
        b.SetResourceReference(TextElement.ForegroundProperty, "Texto2");
        b.MouseEnter += (_, _) => { if (vermelho) TextElement.SetForeground(b, Brushes.White); else b.SetResourceReference(TextElement.ForegroundProperty, "Texto"); };
        b.MouseLeave += (_, _) => b.SetResourceReference(TextElement.ForegroundProperty, "Texto2");
        ((FrameworkElement)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
        return b;
    }

    // ✕: clique esconde na bandeja (ou sai, pela opção); segurar 1 s sempre sai (com o vermelho enchendo)
    Clicavel BotaoFechar()
    {
        Clicavel? b = null;
        b = BotaoBarra("fechar", 46, true, () => { }, "Esconder na bandeja (segure 1 s para sair)");
        var enche = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Background = new SolidColorBrush(Color.FromArgb(120, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false };
        var g = new Grid(); var ic = b.Child; b.Child = null; g.Children.Add(enche); g.Children.Add(ic); b.Child = g;
        DispatcherTimer? t = null; var inicio = DateTime.MinValue; var saiu = false;
        b.PreviewMouseLeftButtonDown += (_, e) =>
        {
            saiu = false; inicio = DateTime.Now; b.CaptureMouse();
            t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            t.Tick += (_, _) =>
            {
                var f = (DateTime.Now - inicio).TotalMilliseconds / 1000;
                enche.Width = Math.Min(1, f) * 46;
                if (f >= 1 && !saiu) { saiu = true; t!.Stop(); b.ReleaseMouseCapture(); _n.Sair(); }
            };
            t.Start(); e.Handled = true;
        };
        b.PreviewMouseLeftButtonUp += (_, e) =>
        {
            t?.Stop(); enche.Width = 0; b.ReleaseMouseCapture(); e.Handled = true;
            if (!saiu && b.IsMouseOver) FecharPeloX();
        };
        return b;
    }

    void FecharPeloX() { if (_n.Cfg.AoFechar == "Sair") _n.Sair(); else Hide(); }

    // ------------------------------------------------------------ abas
    public void Ir(string id)
    {
        DesenharTrilho();
        DesenharCabecalho(id);
        _corpo.Child = Pagina(id);
        var p = _n.Prog(id);
        if (p != null) Tema.CorDoPrograma(_raiz, p.Cor, p.CorEscura); else Tema.CorDoPrograma(_raiz, Tema.Escuro["Acento"], Tema.Escuro["AcentoEscuro"]);
    }

    UIElement Pagina(string id)
    {
        if (_paginas.TryGetValue(id, out var pg)) return pg;
        if (id == "hub") { _hub = new AbaHub(_n, this); return _paginas["hub"] = _hub.Montar(); }
        var p = _n.Prog(id)!;
        try { pg = MontarPagina(p.CriarPagina()); }
        catch (Exception e)
        {
            Log.Escrever("hub", $"{id} não montou a página: {e}"); ErrosPagina[id] = e.Message;
            pg = P.Dica("alerta", $"{p.Nome} não abriu", "O programa deu erro ao montar a tela. O relatório está em relatorios\\fhub.log.", true);
        }
        return _paginas[id] = pg;
    }

    /// <summary>Palco + grade de 12 linhas (gap 12) com as larguras de coluna pedidas.</summary>
    public static UIElement MontarPagina(Pagina pg)
    {
        var g = new Grid();
        for (int c = 0; c < pg.Colunas.Length; c++)
        {
            if (c > 0) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pg.Colunas[c], GridUnitType.Star) });
        }
        for (int r = 0; r < 12; r++)
        {
            if (r > 0) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }
        foreach (var cel in pg.Celulas)
        {
            Grid.SetColumn(cel.Cartao, cel.Coluna * 2); Grid.SetRow(cel.Cartao, cel.Linha * 2); Grid.SetRowSpan(cel.Cartao, cel.Linhas * 2 - 1);
            g.Children.Add(cel.Cartao);
        }
        if (pg.Palco == null) return Cobrir(g, pg.Cortina);
        var palco = new Border { Width = pg.LarguraPalco, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), ClipToBounds = true, Child = pg.Palco };
        palco.SetResourceReference(Border.BackgroundProperty, "Painel"); palco.SetResourceReference(Border.BorderBrushProperty, "PainelBorda");
        var tudo = new Pilha { Horizontal = true, Espaco = 12 };
        tudo.Children.Add(palco); tudo.Children.Add(P.Cresce(g));
        return Cobrir(tudo, pg.Cortina);
    }

    static UIElement Cobrir(UIElement pagina, UIElement? cortina)
    {
        if (cortina == null) return pagina;
        var g = new Grid(); g.Children.Add(pagina); g.Children.Add(cortina);
        return g;
    }

    public void AtualizarEstados()
    {
        DesenharTrilho();
        if (_n.Atual == "hub" && _hub != null) _hub.AtualizarProgramas();
    }

    // ------------------------------------------------------------ mostrar, esconder, aviso
    public void Mostrar()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate(); Topmost = true; Topmost = false; Focus();
    }
    public void Alternar() { if (IsVisible && IsActive) Hide(); else Mostrar(); }

    DispatcherTimer? _tAviso;
    public void Avisar(string texto)
    {
        _aviso.Child = P.Txt(texto);
        _aviso.Visibility = Visibility.Visible;
        _aviso.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        _tAviso?.Stop();
        _tAviso = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _tAviso.Tick += (_, _) => { _tAviso!.Stop(); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)); a.Completed += (_, _) => _aviso.Visibility = Visibility.Collapsed; _aviso.BeginAnimation(OpacityProperty, a); };
        _tAviso.Start();
    }

    // ------------------------------------------------------------ teclado
    Action<string?>? _capturando;
    void Tecla(object s, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_capturando != null)
        {
            e.Handled = true;
            Log.Escrever("atalho", $"tecla na gravação: {k} (modificadores {Keyboard.Modifiers})");
            if (k == Key.Escape) { var c = _capturando; _capturando = null; c(null); return; }
            if (k is Key.Back or Key.Delete) { var c = _capturando; _capturando = null; c(""); return; }
            var t = AtalhosGlobais.Texto(k, Keyboard.Modifiers);
            if (t != null) { var c = _capturando; _capturando = null; c(t); }
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && k >= Key.D1 && k <= Key.D9)
        {
            var l = _n.Ordem.ToList(); var i = k - Key.D1; if (i < l.Count) _n.Ir(l[i]); e.Handled = true;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && k == Key.Tab)
        {
            var l = _n.Ordem.ToList(); var i = l.IndexOf(_n.Atual); var d = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
            _n.Ir(l[(i + d + l.Count) % l.Count]); e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && k == Key.OemComma) { _n.Ir("hub"); e.Handled = true; }
    }

    // ------------------------------------------------------------ cartão de atalhos (o hub grava e registra)
    public UIElement CartaoAtalhos(IPrograma p) => P.Cartao("Atalhos", "teclado", ListaAtalhos(p.Id, Nucleo.SeguroAtalhos(p).Select(a => (a.Id, a.Nome))), P.Txt3("valem com o FHub escondido"));

    public Pilha ListaAtalhos(string prog, IEnumerable<(string id, string nome)> acoes)
    {
        var linhas = new List<UIElement>();
        foreach (var (id, nome) in acoes)
        {
            var chave = $"{prog}.{id}";
            Clicavel? b = null;
            b = new Clicavel(() =>
            {
                b!.Child = P.Tecla("aperte a tecla…");
                b.Focus(); Keyboard.Focus(b);
                _n.PausarAtalhos();
                _capturando = t =>
                {
                    Log.Escrever("atalho", $"gravando {chave}: {(t == null ? "cancelado" : t == "" ? "tirado" : t)}");
                    if (t != null) { if (t == "") _n.Cfg.Atalhos.Remove(chave); else _n.Cfg.Atalhos[chave] = t; _n.Cfg.Gravar(); }
                    var falhas = _n.RegistrarAtalhos();
                    if (t is { Length: > 0 } && falhas.Contains(t)) _n.Avisar($"{t} já é usado por outro programa. Escolha outra tecla.");
                    b.Child = P.Tecla(_n.Cfg.Atalhos.GetValueOrDefault(chave, ""));
                };
            }) { BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(4), Fundo = "Transparente", Borda = "Transparente", BordaSobre = "Transparente", ToolTip = "Clique e aperte a tecla (Esc cancela, Delete tira)" };
            b.Child = P.Tecla(_n.Cfg.Atalhos.GetValueOrDefault(chave, ""));
            linhas.Add(P.Op(nome, null, b, curta: true));
        }
        return linhas.Count == 0 ? P.Col(0, P.Vazio("Este programa não tem atalhos.")) : P.Linhas(linhas.ToArray());
    }

    // ------------------------------------------------------------ fotos (autoteste): a janela fora da tela, cada aba vira PNG
    public void Foto(string arquivo)
    {
        _raiz.UpdateLayout();
        var z = 1.0;
        var rtb = new RenderTargetBitmap((int)(W * z), (int)(H * z), 96 * z, 96 * z, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(_raiz), null, new Rect(0, 0, W, H));
        rtb.Render(dv);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(arquivo); enc.Save(f);
    }
}
