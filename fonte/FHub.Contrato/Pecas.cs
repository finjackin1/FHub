using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace FHub;

/// <summary>Fábrica das peças da casa (medidas e cores do protótipo proposta-C / base.css).</summary>
public static class P
{
    // ------------------------------------------------------------ texto
    public static TextBlock Txt(string texto, double tam = 13, string cor = "Texto", bool semi = false)
    {
        var t = new TextBlock { Text = texto, FontSize = tam, FontFamily = Tema.Fonte, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (semi) t.FontWeight = FontWeights.SemiBold;
        t.SetResourceReference(TextBlock.ForegroundProperty, cor);
        return t;
    }
    public static TextBlock Txt2(string texto, double tam = 13) => Txt(texto, tam, "Texto2");
    public static TextBlock Txt3(string texto, double tam = 13) => Txt(texto, tam, "Apagado");
    public static TextBlock Quebra(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; return t; }

    /// <summary>Nome em semi + resto em cinza na mesma linha ("Steam · Run do usuário").</summary>
    public static TextBlock NomeCom(string nome, string resto, double tam = 13)
    {
        var t = Txt("", tam);
        t.Inlines.Add(new Run(nome) { FontWeight = FontWeights.SemiBold });
        if (resto != "") { var r = new Run(" · " + resto); r.SetResourceReference(TextElement.ForegroundProperty, "Texto2"); t.Inlines.Add(r); }
        return t;
    }

    public static Icone Ic(string nome, double tam = 20, string? cor = null, double traco = 1.6)
    {
        var i = Icones.Criar(nome, tam, traco);
        if (cor != null) i.SetResourceReference(Icone.ForegroundProperty, cor);
        i.VerticalAlignment = VerticalAlignment.Center;
        return i;
    }

    // ------------------------------------------------------------ montagem
    public static Pilha Col(double espaco, params UIElement?[] filhos) => Montar(new Pilha { Espaco = espaco }, filhos);
    public static Pilha Lin(double espaco, params UIElement?[] filhos) => Montar(new Pilha { Horizontal = true, Espaco = espaco, Centro = true }, filhos);
    static Pilha Montar(Pilha p, UIElement?[] f) { foreach (var x in f) if (x != null) p.Children.Add(x); return p; }
    public static T Cresce<T>(T e, double peso = 1) where T : UIElement { Pilha.SetCresce(e, peso); return e; }
    public static FrameworkElement Vao(double peso = 1) => Cresce(new Border(), peso);
    public static FrameworkElement Largura(FrameworkElement e, double w) { e.Width = w; return e; }

    // ------------------------------------------------------------ cartão
    /// <summary>Cartão: cabeçalho 40 (ícone na cor do programa + título + direita), corpo que rola se passar, rodapé opcional.</summary>
    public static Border Cartao(string titulo, string? icone, UIElement corpo, UIElement? direita = null, UIElement? rodape = null, bool semMargem = false, bool centro = false)
    {
        var b = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), ClipToBounds = true, SnapsToDevicePixels = true };
        b.SetResourceReference(Border.BackgroundProperty, "Painel");
        b.SetResourceReference(Border.BorderBrushProperty, "PainelBorda");
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        g.RowDefinitions.Add(new RowDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cab = Lin(8, icone != null ? Ic(icone, 18, "P") : null, Txt(titulo, 14, semi: true), Vao(), direita);
        cab.Margin = new Thickness(14, 0, 8, 0);
        g.Children.Add(cab);
        FrameworkElement miolo = corpo as FrameworkElement ?? new Border { Child = corpo };
        if (miolo is Pilha pl && centro) miolo = Col(0, Vao(), pl, Vao());
        miolo.Margin = semMargem ? new Thickness(0, 0, 0, 6) : new Thickness(14, 2, 14, 14);
        var rol = new Rolavel(miolo);
        Grid.SetRow(rol, 1); g.Children.Add(rol);
        if (rodape != null)
        {
            var pe = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(14, 10, 14, 10), Child = rodape };
            pe.SetResourceReference(Border.BorderBrushProperty, "PainelBorda");
            Grid.SetRow(pe, 2); g.Children.Add(pe);
        }
        b.Child = g;
        return b;
    }

    /// <summary>Linhas de opção: nome + legenda à esquerda, controle à direita, linha fina entre elas (a última sem linha).</summary>
    public static Pilha Linhas(params UIElement[] linhas)
    {
        var p = Col(0, linhas);
        if (linhas.LastOrDefault() is Border ult) ult.BorderThickness = new Thickness(0);
        return p;
    }
    public static Border Op(string nome, string? legenda, UIElement? direita, bool curta = false, bool sub = false)
    {
        var esq = Col(1, Txt(nome), string.IsNullOrEmpty(legenda) ? null : Txt2(legenda!, 12));
        esq.VerticalAlignment = VerticalAlignment.Center;
        var l = Lin(12, Cresce(esq), direita);
        var b = new Border { Child = l, MinHeight = curta ? 38 : 46, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(sub ? 22 : 0, curta ? 2 : 4, 0, curta ? 2 : 4) };
        b.SetResourceReference(Border.BorderBrushProperty, "PainelBorda");
        return b;
    }
    /// <summary>Rótulo de 96 à esquerda + controle + valor opcional (linha "Brilho ——o—— 70%").</summary>
    public static Pilha Campo(string rotulo, UIElement controle, UIElement? valor = null, double largRot = 96)
    {
        var r = Txt2(rotulo); r.Width = largRot;
        return Lin(10, r, Cresce(controle), valor);
    }

    // ------------------------------------------------------------ peças pequenas
    public static Border Tecla(string t)
    {
        var b = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 1), Child = Txt2(t == "" ? "nenhum" : t, 12), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BorderBrushProperty, "B2");
        return b;
    }
    public static FrameworkElement Bolinha(TipoEstado t)
    {
        var e = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        var chave = t switch { TipoEstado.Ok => "Verde", TipoEstado.Aviso => "Alerta", TipoEstado.Erro => "Erro", _ => "Apagado" };
        e.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, chave);
        if (t == TipoEstado.Ok) e.Effect = new DropShadowEffect { Color = Color.FromRgb(0x57, 0xC2, 0x7A), BlurRadius = 6, ShadowDepth = 0, Opacity = .9 };
        return e;
    }
    public static Border Item(UIElement conteudo, bool sel = false, double minAltura = 44)
    {
        var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 0, 8, 0), MinHeight = minAltura, Child = conteudo };
        b.SetResourceReference(Border.BackgroundProperty, "C1");
        b.SetResourceReference(Border.BorderBrushProperty, sel ? "P" : "B1");
        if (!sel) { b.MouseEnter += (_, _) => b.SetResourceReference(Border.BorderBrushProperty, "B1Sobre"); b.MouseLeave += (_, _) => b.SetResourceReference(Border.BorderBrushProperty, "B1"); }
        return b;
    }
    /// <summary>Item que é clicável inteiro.</summary>
    public static Clicavel ItemClicavel(UIElement conteudo, Action acao, bool sel = false, double minAltura = 44)
    {
        var c = new Clicavel(acao) { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 0, 8, 0), MinHeight = minAltura, Child = conteudo, Fundo = "C1", Borda = sel ? "P" : "B1", BordaSobre = sel ? "P" : "B1Sobre" };
        return c;
    }
    public static Pilha Lista(IEnumerable<UIElement> itens) { var p = new Pilha { Espaco = 6 }; foreach (var i in itens) p.Children.Add(i); return p; }
    public static TextBlock Vazio(string t) { var x = Txt2(t); x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(8, 20, 8, 20); x.TextAlignment = TextAlignment.Center; return Quebra(x); }

    public static Border Caixa(string texto)
    {
        var b = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Height = 32, Padding = new Thickness(10, 0, 10, 0), Child = Txt(texto) };
        b.SetResourceReference(Border.BackgroundProperty, "C1"); b.SetResourceReference(Border.BorderBrushProperty, "B1");
        return b;
    }
    /// <summary>Campo de texto da casa.</summary>
    public static (Border caixa, TextBox texto) Entrada(string valor = "")
    {
        var t = new TextBox { Text = valor, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontFamily = Tema.Fonte, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0) };
        t.SetResourceReference(TextBox.ForegroundProperty, "Texto"); t.SetResourceReference(TextBox.CaretBrushProperty, "Texto");
        var b = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Height = 32, Padding = new Thickness(8, 0, 8, 0), Child = t };
        b.SetResourceReference(Border.BackgroundProperty, "C1"); b.SetResourceReference(Border.BorderBrushProperty, "B1");
        t.GotKeyboardFocus += (_, _) => b.SetResourceReference(Border.BorderBrushProperty, "Foco");
        t.LostKeyboardFocus += (_, _) => b.SetResourceReference(Border.BorderBrushProperty, "B1");
        return (b, t);
    }

    public static Border Dica(string icone, string titulo, string texto, bool alerta, params UIElement[] botoes)
    {
        var tit = Lin(8, Ic(icone, 20, alerta ? "Alerta" : null), Txt(titulo, 13, alerta ? "Alerta" : "Texto", true));
        var corpo = Col(10, tit, Quebra(Txt2(texto)), botoes.Length > 0 ? Lin(8, botoes) : null);
        foreach (var b in botoes) if (b is FrameworkElement f) f.HorizontalAlignment = HorizontalAlignment.Left;
        var d = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(16), Child = corpo };
        d.SetResourceReference(Border.BackgroundProperty, "C1"); d.SetResourceReference(Border.BorderBrushProperty, "B1");
        return d;
    }
    public enum TipoAviso { Alerta, Ok, Neutro }
    public static Border Aviso(TipoAviso t, string icone, string texto, UIElement? botao = null)
    {
        var (f, b, c) = t switch { TipoAviso.Ok => ("OkFundo", "OkBorda", "Verde"), TipoAviso.Neutro => ("C1", "B1", "Texto2"), _ => ("AvisoFundo", "AvisoBorda", "Alerta") };
        var l = Lin(10, Ic(icone, 18, c), Cresce(Quebra(Txt(texto))), botao);
        var x = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 8, 8, 8), Child = l };
        x.SetResourceReference(Border.BackgroundProperty, f); x.SetResourceReference(Border.BorderBrushProperty, b);
        return x;
    }

    // ------------------------------------------------------------ controles
    public enum Tipo { Normal, Acao, Programa, Perigo }
    /// <summary>Botão de 32 (grande = 44). Só ícone = quadrado de 32.</summary>
    public static Clicavel Botao(string texto, Action acao, Tipo tipo = Tipo.Normal, string? icone = null, bool grande = false, string? dica = null)
    {
        var c = new Clicavel(acao) { Height = grande ? 44 : 32, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(texto == "" ? 0 : 12, 0, texto == "" ? 0 : 12, 0) };
        if (texto == "") c.Width = 32;
        if (dica != null) c.ToolTip = dica;
        var fg = tipo switch { Tipo.Acao => "SobreAcento", Tipo.Programa => "SobreAcento", Tipo.Perigo => "Erro", _ => "Texto" };
        (c.Fundo, c.Borda, c.BordaSobre) = tipo switch
        {
            Tipo.Acao => ("Acento", "Acento", "Acento"),
            Tipo.Programa => ("P", "P", "P"),
            _ => ("C2", "B2", "SobreBorda"),
        };
        var l = Lin(6, icone != null ? Ic(icone, 16) : null, texto == "" ? null : Txt(texto, grande ? 14 : 13, fg, tipo is Tipo.Acao or Tipo.Programa));
        l.HorizontalAlignment = HorizontalAlignment.Center;
        TextElement.SetForeground(c, null);
        c.SetResourceReference(TextElement.ForegroundProperty, fg);
        c.Child = l;
        return c;
    }
    /// <summary>Botão de estado grande (diz o ESTADO: "Ligada"). Ligado = fundo escuro do programa + borda e texto na cor dele.</summary>
    public static Clicavel Estado(string texto, bool ligado, Action acao, string? icone = null, double tamTexto = 13)
    {
        var c = new Clicavel(acao) { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), MinHeight = 64 };
        (c.Fundo, c.Borda, c.BordaSobre) = ligado ? ("PEscuro", "P", "P") : ("C1", "B1", "B1Sobre");
        c.SetResourceReference(TextElement.ForegroundProperty, ligado ? "P" : "Texto");
        var t = Txt(texto, tamTexto, ligado ? "P" : "Texto", ligado); t.HorizontalAlignment = HorizontalAlignment.Center;
        var p = Col(6, icone != null ? Ic(icone, 24) : null, t);
        p.HorizontalAlignment = HorizontalAlignment.Center; p.VerticalAlignment = VerticalAlignment.Center;
        if (p.Children.Count > 0 && p.Children[0] is Icone i) i.HorizontalAlignment = HorizontalAlignment.Center;
        c.Child = p;
        return c;
    }
    public static Interruptor Chave(bool ligado, Action<bool> aoMudar) => new(ligado, aoMudar);
    public static Abas Abas(IEnumerable<(string id, string texto, string? icone)> itens, string sel, Action<string> aoEscolher) => new(itens, sel, aoEscolher);
    public static Valor Valor(string atual, IEnumerable<string> opcoes, Action<string> aoEscolher) => new(atual, opcoes, aoEscolher);
}

/// <summary>Base clicável: hover clareia a borda, foco por teclado mostra a borda de foco, Enter/Espaço clicam.</summary>
public class Clicavel : Border
{
    readonly Action? _acao;
    public string Fundo { get; set { field = value; Pintar(); } } = "C2";
    public string Borda { get; set { field = value; Pintar(); } } = "B2";
    public string BordaSobre { get; set { field = value; Pintar(); } } = "SobreBorda";
    public string? FundoSobre { get; set { field = value; Pintar(); } }
    bool _sobre, _ativo = true;
    public bool Ativo { get => _ativo; set { _ativo = value; Opacity = value ? 1 : .45; Cursor = value ? Cursors.Hand : Cursors.Arrow; Focusable = value; } }

    public Clicavel(Action? acao)
    {
        _acao = acao;
        Focusable = true; Cursor = Cursors.Hand; FocusVisualStyle = null; SnapsToDevicePixels = true;
        MouseEnter += (_, _) => { _sobre = true; Pintar(); };
        MouseLeave += (_, _) => { _sobre = false; Pintar(); };
        MouseLeftButtonUp += (_, e) => { if (_ativo && IsMouseOver) { e.Handled = true; Clicar(); } };
        MouseLeftButtonDown += (_, e) => { if (_ativo) e.Handled = true; };
        KeyDown += (_, e) => { if (_ativo && e.Key is Key.Enter or Key.Space) { e.Handled = true; Clicar(); } };
        IsKeyboardFocusedChanged += (_, _) => Pintar();
        Pintar();
    }
    protected virtual void Clicar() => _acao?.Invoke();
    void Pintar()
    {
        SetResourceReference(BackgroundProperty, _sobre && FundoSobre != null ? FundoSobre : Fundo);
        SetResourceReference(BorderBrushProperty, IsKeyboardFocused ? "Foco" : _sobre ? BordaSobre : Borda);
    }
}

/// <summary>Interruptor 40×20 (ligado = acento da casa).</summary>
public sealed class Interruptor : Clicavel
{
    readonly Border _bola;
    public bool Ligado { get; private set; }
    readonly Action<bool> _aoMudar;
    public Interruptor(bool ligado, Action<bool> aoMudar) : base(null)
    {
        _aoMudar = aoMudar;
        Width = 40; Height = 20; CornerRadius = new CornerRadius(10); BorderThickness = new Thickness(1); VerticalAlignment = VerticalAlignment.Center;
        _bola = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 0, 0) };
        Child = _bola;
        Definir(ligado);
    }
    public void Definir(bool v)
    {
        Ligado = v;
        (Fundo, Borda, BordaSobre) = v ? ("Acento", "Acento", "Acento") : ("Painel", "SobreBorda", "Foco");
        if (!v) Fundo = "Transparente";
        _bola.SetResourceReference(Border.BackgroundProperty, v ? "SobreAcento" : "Texto2");
        _bola.Margin = new Thickness(v ? 23 : 3, 0, 0, 0);
        SetValue(System.Windows.Automation.AutomationProperties.ItemStatusProperty, v ? "ligado" : "desligado");
    }
    protected override void Clicar() { Definir(!Ligado); _aoMudar(Ligado); }
}

/// <summary>Grupo de abas segmentadas (Branco | Cor | Tela | Música).</summary>
public sealed class Abas : Border
{
    public Abas(IEnumerable<(string id, string texto, string? icone)> itens, string sel, Action<string> aoEscolher)
    {
        CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Padding = new Thickness(2);
        SetResourceReference(BackgroundProperty, "C1"); SetResourceReference(BorderBrushProperty, "B1");
        var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var (id, texto, icone) in itens)
        {
            var eh = id == sel;
            var b = new Clicavel(() => aoEscolher(id)) { Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(0), Fundo = eh ? "Sup" : "Transparente", Borda = "Transparente", BordaSobre = "Transparente", FundoSobre = eh ? "Sup" : "C2", Margin = new Thickness(1, 0, 1, 0) };
            b.SetResourceReference(TextElement.ForegroundProperty, eh ? "Texto" : "Texto2");
            var l = P.Lin(6, icone != null ? P.Ic(icone, 16) : null, P.Txt(texto, 13, eh ? "Texto" : "Texto2", eh));
            l.HorizontalAlignment = HorizontalAlignment.Center;
            b.Child = l;
            g.Children.Add(b);
        }
        Child = g;
    }
}

/// <summary>Valor com seta que abre um menu de escolha (menu some com clique fora).</summary>
public sealed class Valor : Clicavel
{
    readonly TextBlock _t;
    readonly string[] _ops;
    readonly Action<string> _aoEscolher;
    public string Atual { get; private set; }
    public Valor(string atual, IEnumerable<string> opcoes, Action<string> aoEscolher) : base(null)
    {
        Atual = atual; _ops = opcoes.ToArray(); _aoEscolher = aoEscolher;
        Height = 30; CornerRadius = new CornerRadius(6); BorderThickness = new Thickness(0); Padding = new Thickness(8, 0, 4, 0);
        Fundo = "Transparente"; Borda = "Transparente"; BordaSobre = "Transparente"; FundoSobre = "C2";
        VerticalAlignment = VerticalAlignment.Center;
        _t = P.Txt2(atual);
        SetResourceReference(TextElement.ForegroundProperty, "Texto2");
        Child = P.Lin(4, _t, P.Ic("baixo", 16));
    }
    protected override void Clicar() => Menu.Abrir(this, _ops.Select(o => new ItemMenu(o, () => { Atual = o; _t.Text = o; _aoEscolher(o); }, o == Atual, true)));
}

public sealed record ItemMenu(string Texto, Action? Acao, bool Marcado = false, bool ComCheck = false, string? Icone = null, bool Perigo = false, bool Titulo = false, bool Separador = false, string? Direita = null)
{
    public static ItemMenu Sep() => new("", null, Separador: true);
    public static ItemMenu Tit(string t, string? direita = null, string? icone = null) => new(t, null, Titulo: true, Direita: direita, Icone: icone);
}

/// <summary>Menu da casa (camada de cima, curva do Win11, some com clique fora; setas navegam).</summary>
public static class Menu
{
    static Popup? _aberto;
    public static void Fechar() { if (_aberto != null) _aberto.IsOpen = false; _aberto = null; }

    public static Popup Abrir(UIElement alvo, IEnumerable<ItemMenu> itens, PlacementMode modo = PlacementMode.Bottom, Rect? onde = null)
    {
        Fechar();
        var pilha = new StackPanel();
        Clicavel? primeiro = null;
        var pop = new Popup { StaysOpen = false, AllowsTransparency = true, PlacementTarget = alvo, Placement = onde.HasValue ? PlacementMode.Absolute : modo, VerticalOffset = 4, PopupAnimation = PopupAnimation.Fade };
        if (onde.HasValue) { pop.HorizontalOffset = onde.Value.X; pop.VerticalOffset = onde.Value.Y; }
        foreach (var it in itens)
        {
            if (it.Separador) { var s = new Border { Height = 1, Margin = new Thickness(6, 4, 6, 4) }; s.SetResourceReference(Border.BackgroundProperty, "SupBorda"); pilha.Children.Add(s); continue; }
            if (it.Titulo)
            {
                var tl = P.Lin(8, it.Icone != null ? P.Ic(it.Icone, 14, null) : null, P.Txt3(it.Texto, 12), P.Vao(), it.Direita != null ? P.Txt3(it.Direita, 12) : null);
                tl.Margin = new Thickness(10, 6, 10, 2); pilha.Children.Add(tl); continue;
            }
            var b = new Clicavel(() => { Fechar(); it.Acao?.Invoke(); }) { Height = 32, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(0), Padding = new Thickness(10, 0, 10, 0), Fundo = "Transparente", Borda = "Transparente", BordaSobre = "Transparente", FundoSobre = "SupSobre" };
            b.SetResourceReference(TextElement.ForegroundProperty, it.Perigo ? "Erro" : "Texto");
            var check = it.ComCheck || it.Marcado ? (UIElement)(it.Marcado ? P.Ic("check", 16) : new Border { Width = 16 }) : null;
            b.Child = P.Lin(10, check, it.Icone != null ? P.Ic(it.Icone, 16) : null, P.Txt(it.Texto, 13, it.Perigo ? "Erro" : "Texto"));
            b.GotKeyboardFocus += (_, _) => b.FundoSobre = "SupSobre";
            pilha.Children.Add(b);
            primeiro ??= b;
        }
        var caixa = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(4), MinWidth = 230, Child = pilha, Margin = new Thickness(12, 4, 12, 16),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = .35, Color = Colors.Black } };
        caixa.SetResourceReference(Border.BackgroundProperty, "Sup"); caixa.SetResourceReference(Border.BorderBrushProperty, "SupBorda");
        TextElement.SetFontFamily(caixa, Tema.Fonte);
        pop.Child = caixa;
        pop.HorizontalOffset -= 12;
        caixa.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Fechar(); e.Handled = true; }
            else if (e.Key is Key.Down or Key.Up)
            {
                var bs = pilha.Children.OfType<Clicavel>().ToList(); if (bs.Count == 0) return;
                var i = bs.FindIndex(x => x.IsKeyboardFocused);
                i = e.Key == Key.Down ? (i + 1) % bs.Count : (i - 1 + bs.Count) % bs.Count;
                bs[i].Focus(); e.Handled = true;
            }
        };
        pop.Opened += (_, _) => primeiro?.Focus();
        _aberto = pop;
        pop.IsOpen = true;
        return pop;
    }
}
