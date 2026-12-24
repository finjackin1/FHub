using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FHub;

namespace LightWireless;

/// <summary>A tela da Lâmpada: palco (halo + ligar/apagar + intensidade + temperatura) e, à direita, os atalhos.
/// Sem lâmpada conectada, uma cortina cobre tudo: área do QR, caixa do User Code com o botão "Gerar QR" (apagado até o código estar completo).</summary>
public sealed partial class Programa
{
    const int TamUserCode = 7;      // o User Code do app Smart Life/Tuya Smart do usuário tem 7 caracteres (confirmado por ele)

    readonly Border _slotControles = new(), _slotModo = new(), _slotCasa = new(), _slotOpcoes = new();
    Palco.Halo? _halo; Icone? _icone; Palco.Visual? _visual; TextBlock? _rodapeTxt;
    Pilula? _pBrilho, _pTemp;

    // login na conta Tuya
    string _contaFase = "codigo", _contaMsg = "", _qrTexto = ""; List<Aparelho> _conta = []; CancellationTokenSource? _contaCts;
    // cortina
    Grid? _cortina; readonly Border _qrSlot = new() { Width = 228, MinHeight = 228 }; TextBox? _tCod; TextBlock? _tPista, _msg; Clicavel? _btnGerar;
    UIElement? _qrEl; string _qrElTexto = "";

    public Pagina CriarPagina()
    {
        _halo = new Palco.Halo(300);
        _icone = P.Ic("lampada", 72, null, 1.3);
        var desenho = new Grid(); desenho.Children.Add(_halo); desenho.Children.Add(_icone);
        _icone.HorizontalAlignment = HorizontalAlignment.Center;
        _visual = new Palco.Visual(desenho, "", "");
        _rodapeTxt = P.Txt2("");
        var palco = Palco.Montar(_visual, _slotControles, "wifi", "");
        // o texto do rodapé fica atualizável
        var rod = (Border)((Grid)palco).Children[2]; var lin = (Pilha)rod.Child; lin.Children.RemoveAt(1); lin.Children.Insert(1, P.Cresce(_rodapeTxt));

        var pg = new Pagina { Palco = palco, LarguraPalco = 400, Colunas = [1], Cortina = MontarCortina() };
        pg.Celulas.Add(new(_hub.CartaoAtalhos(), 0, 0, 12));
        Atualizar(tudo: true);
        return pg;
    }

    static IEnumerable<T> Achar<T>(DependencyObject r) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(r); i++) { var c = VisualTreeHelper.GetChild(r, i); if (c is T t) yield return t; foreach (var x in Achar<T>(c)) yield return x; }
    }

    void Atualizar(bool tudo = false)
    {
        if (_visual == null) return;
        AtualizarVisual();
        if (_pBrilho is { Arrastando: true } || _pTemp is { Arrastando: true }) { } else _slotControles.Child = Controles();
        AtualizarCortina();
    }

    /// <summary>Halo + textos do palco (chamado ao vivo pela pílula de intensidade: não redesenha nada).</summary>
    void AtualizarVisual(int? brilhoAoVivo = null)
    {
        var ligada = (Ok && _l.Ligada) || (_hub.Teste && _c.Completo);
        var b = brilhoAoVivo ?? (Ok ? BrilhoPct : 70);
        var cor = !ligada ? Colors.Transparent : _modoUi == "cor" || _efeitoTipo != "" ? Hsv(Hue, 1, 1) : Kel(Kelvin);
        var f = (b - 10) / 90.0;
        _halo!.Definir(cor, ligada ? .18 + .82 * f : 0, .55 + .5 * f);
        _icone!.Foreground = ligada ? Tema.Pincel("#16161A") : (Brush)(Application.Current.TryFindResource("Apagado") ?? Brushes.Gray);
        var tit = !_c.Completo ? "Sem lâmpada" : Ok ? (_l.Ligada ? $"Ligada · {b}%" : "Apagada") : _hub.Teste ? $"Ligada · {b}%" : _l.Estado == Lampada.Conexao.Erro ? "Não achei a lâmpada" : "Procurando…";
        var leg = !Ok && !_hub.Teste ? (_c.Nome != "" ? _c.Nome : "Elgin Smart 15W") : _efeitoTipo == "tela" ? "Segue a tela" : _efeitoTipo == "musica" ? "Segue a música" : _modoUi == "cor" ? "Cor" : $"Branco · {Kelvin} K";
        _visual!.Textos(tit, leg);
        _rodapeTxt!.Text = $"{(_c.Nome != "" ? _c.Nome : "Elgin Smart 15W")} · {(_l.Ip != "" ? _l.Ip : "sem IP")}";
    }

    // ------------------------------------------------------------ controles: ligar/apagar + intensidade + temperatura
    UIElement Controles()
    {
        var lig = _l.Ligada || _hub.Teste;
        var botao = P.Estado(lig ? "Ligada" : "Apagada", lig, () => { PararEfeito(false); _l.Ligar(!_l.Ligada); }, "lampada");

        var gradB = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        gradB.GradientStops.Add(new GradientStop(CorHex("#4A4A52"), 0)); gradB.GradientStops.Add(new GradientStop(CorHex("#FFF3E0"), 1));
        _pBrilho = new Pilula("Intensidade", 10, 100, Ok ? BrilhoPct : 70, v => $"{v:0}%", 1, gradB);
        _pBrilho.AoMudar += v => { AtualizarVisual((int)v); DefinirBrilho((int)v, false); };
        _pBrilho.AoSoltar += v => DefinirBrilho((int)v);

        var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        grad.GradientStops.Add(new GradientStop(CorHex("#FFB266"), 0)); grad.GradientStops.Add(new GradientStop(CorHex("#FFE7C9"), .5)); grad.GradientStops.Add(new GradientStop(CorHex("#E6F0FF"), 1));
        _pTemp = new Pilula("Temperatura", 2700, 6500, Kelvin, v => $"{v:0} K", 50, grad);
        _pTemp.AoMudar += v => { PararEfeito(false); _modoUi = "branco"; DefinirK((int)v, false); };
        _pTemp.AoSoltar += v => { PararEfeito(false); _modoUi = "branco"; DefinirK((int)v); };

        return P.Col(14, botao, _pBrilho, _pTemp);
    }

    // ------------------------------------------------------------ cortina (sem lâmpada): QR + User Code
    UIElement MontarCortina()
    {
        var (caixa, t) = P.Entrada(""); _tCod = t;
        caixa.Height = 48; caixa.CornerRadius = new CornerRadius(10);
        t.Margin = new Thickness(0, 0, 112, 0);                       // o botão fica por cima, à direita
        t.TextChanged += (_, _) => AtualizarCortina();
        t.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && _btnGerar is { Ativo: true }) Gerar(); };
        _tPista = P.Txt3("User Code", 13); _tPista.IsHitTestVisible = false; _tPista.VerticalAlignment = VerticalAlignment.Center; _tPista.Margin = new Thickness(9, 0, 0, 0);
        _btnGerar = P.Botao("Gerar QR", Gerar, P.Tipo.Programa); _btnGerar.Ativo = false;
        _btnGerar.HorizontalAlignment = HorizontalAlignment.Right; _btnGerar.VerticalAlignment = VerticalAlignment.Center; _btnGerar.Margin = new Thickness(0, 0, 8, 0);
        var linha = new Grid { Width = 360 };
        linha.Children.Add(caixa); linha.Children.Add(_tPista); linha.Children.Add(_btnGerar);

        _msg = P.Quebra(P.Txt3("", 12)); _msg.TextAlignment = TextAlignment.Center; _msg.Width = 360;

        var col = P.Col(16, P.Txt("Conecte sua lâmpada", 18, semi: true), _qrSlot, linha, _msg);
        col.HorizontalAlignment = HorizontalAlignment.Center; col.VerticalAlignment = VerticalAlignment.Center;
        foreach (UIElement f in col.Children) if (f is FrameworkElement fe && fe is not Grid) fe.HorizontalAlignment = HorizontalAlignment.Center;

        _cortina = new Grid();
        var fundo = new Border { CornerRadius = new CornerRadius(10) };
        fundo.SetResourceReference(Border.BackgroundProperty, "Fundo");
        _cortina.Children.Add(fundo); _cortina.Children.Add(col);
        return _cortina;
    }

    static string Limpo(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));

    void Gerar()
    {
        var uc = Limpo(_tCod!.Text);
        if (uc.Length == TamUserCode) IniciarConta(uc);
    }

    void AtualizarCortina()
    {
        if (_cortina == null) return;
        var precisa = !_c.Completo || (!_hub.Teste && _l.Estado == Lampada.Conexao.Erro);
        _cortina.Visibility = precisa ? Visibility.Visible : Visibility.Collapsed;
        if (!precisa) return;

        _tPista!.Visibility = _tCod!.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _btnGerar!.Ativo = Limpo(_tCod.Text).Length == TamUserCode && _contaFase != "buscando";

        _qrSlot.Child = _contaFase switch
        {
            "qr" when _qrTexto != "" => QrAtual(),
            "lista" => ListaAparelhos(),
            "qr" => QrVazio("Pedindo o QR à Tuya…"),
            "buscando" => QrVazio("Login confirmado.\nLendo a conta…"),
            _ => QrVazio("O QR aparece aqui"),
        };
        var (txt, cor) = _contaFase switch
        {
            "qr" => ("No app Smart Life (ou Tuya Smart), escaneie este QR e confirme o login.", "Texto2"),
            "buscando" => ("", "Apagado"),
            "lista" => ("Escolha a lâmpada da conta.", "Texto2"),
            "erro" => (_contaMsg, "Erro"),
            _ => (_c.Completo ? "Não achei a lâmpada na rede. Veja se está ligada no mesmo Wi-Fi do PC, ou entre de novo pela conta."
                              : "No app: Eu → Configurações → Conta e segurança → User Code. Digite o código (9 caracteres) e gere o QR.", "Apagado"),
        };
        _msg!.Text = txt; _msg.SetResourceReference(TextBlock.ForegroundProperty, cor);
    }

    UIElement QrAtual()
    {
        if (_qrEl == null || _qrElTexto != _qrTexto) { _qrEl = DesenharQr(_qrTexto); _qrElTexto = _qrTexto; }
        return _qrEl;
    }

    static UIElement QrVazio(string texto)
    {
        var t = P.Txt3(texto, 13); t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border { Width = 228, Height = 228, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), Child = t };
        b.SetResourceReference(Border.BackgroundProperty, "C2"); b.SetResourceReference(Border.BorderBrushProperty, "B2");
        return b;
    }

    UIElement ListaAparelhos()
    {
        var itens = _conta.Select(a => (UIElement)P.ItemClicavel(
            P.Lin(10, P.Ic("lampada", 16, "Texto2"), P.Cresce(P.NomeCom(a.Nome != "" ? a.Nome : a.Id, a.Categoria == "dj" ? "lâmpada" : a.Produto)), P.Txt2("usar")),
            () => EscolherAparelho(a), a.Id == _c.Id));
        var l = P.Lista(itens); l.Width = 340;
        return l;
    }

    void IniciarConta(string userCode)
    {
        _contaCts?.Cancel();
        var cts = _contaCts = new CancellationTokenSource();
        _contaFase = "qr"; _qrTexto = ""; _contaMsg = ""; Atualizar();
        Task.Run(async () =>
        {
            try
            {
                var lista = await ContaTuya.Entrar(userCode,
                    qr => _hub.NaTela(() => { if (cts.IsCancellationRequested) return; _qrTexto = qr; Atualizar(); }),
                    () => _hub.NaTela(() => { if (cts.IsCancellationRequested) return; _contaFase = "buscando"; Atualizar(); }),
                    _hub.Log, cts.Token);
                _hub.NaTela(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    _conta = lista;
                    var lampadas = lista.Where(a => a.Categoria == "dj").ToList();
                    if (lista.Count == 0) { _contaFase = "erro"; _contaMsg = "A conta não tem nenhum aparelho. A lâmpada foi cadastrada no Smart Life/Tuya Smart com esta conta?"; }
                    else if (lampadas.Count == 1 || lista.Count == 1) { EscolherAparelho(lampadas.Count == 1 ? lampadas[0] : lista[0]); return; }
                    else _contaFase = "lista";
                    Atualizar();
                });
            }
            catch (OperationCanceledException) { }
            catch (ErroConta e) { _hub.NaTela(() => { if (cts.IsCancellationRequested) return; _contaFase = "erro"; _contaMsg = e.Message; Atualizar(); }); }
        });
    }

    void EscolherAparelho(Aparelho a)
    {
        var motivo = ContaTuya.ChaveValida(a.Chave);
        if (motivo != "") { _contaFase = "erro"; _contaMsg = motivo; Atualizar(); return; }
        _c.Id = a.Id; _c.Chave = a.Chave; _c.Nome = a.Nome; _c.Ip = ""; _c.Gravar();
        _contaCts = null; _conta = []; _contaFase = "codigo"; _tCod!.Text = "";
        _l.Encerrar(500); _l = Recriar(); Atualizar();
        _hub.Avisar("Lâmpada configurada pela conta Tuya.");
    }

    /// <summary>QR em preto sobre branco com borda (zona silenciosa), 200 px.</summary>
    static UIElement DesenharQr(string texto)
    {
        var m = Qr.Codificar(texto); int n = m.GetLength(0);
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                if (m[y, x]) { c.BeginFigure(new Point(x, y), true, true); c.LineTo(new Point(x + 1, y), false, false); c.LineTo(new Point(x + 1, y + 1), false, false); c.LineTo(new Point(x, y + 1), false, false); }
        g.Freeze();
        var p = new System.Windows.Shapes.Path { Data = g, Fill = Brushes.Black, Stretch = Stretch.Uniform, Width = 200, Height = 200, SnapsToDevicePixels = true };
        RenderOptions.SetEdgeMode(p, EdgeMode.Aliased);
        return new Border { Background = Brushes.White, Padding = new Thickness(14), CornerRadius = new CornerRadius(14), Width = 228, Height = 228, Child = p };
    }
}
