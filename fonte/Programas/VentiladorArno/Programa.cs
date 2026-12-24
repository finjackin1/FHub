using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FHub;

[assembly: ProgramaFHub(typeof(VentiladorArno.Programa), FHub.Versao.Contrato)]

namespace VentiladorArno;

/// <summary>VentiladorArno no FHub: Arno Ultra Silence Force pelo Bluetooth. Tela = proposta C
/// (palco com o ventilador girando + velocidades + timer; rotinas, editar rotina, agenda, ao conectar/sair, atalhos).</summary>
public sealed class Programa : IPrograma
{
    public string Id => "ventiladorarno";
    public string Nome => "VentiladorArno";
    public string Curto => "Ventilador";
    public string Versao => "0.2.0";
    public string Cor => "#FF8A4C";
    public string CorEscura => "#3A2014";
    public string Icone => "ventilador";
    public string Usa => "Bluetooth";

    IHub _hub = null!; Config _c = null!; Conexao _cx = null!; Agenda _agenda = null!;
    int _vel; long _ignorarAte;
    DateTime? _timerFim; (string id, DateTime inicio, DateTime fim)? _rodando;
    string? _rotSel; Rotina? _rascunho;
    bool _conectouUmaVez;
    DispatcherTimer? _t;

    public void Iniciar(IHub hub)
    {
        _hub = hub; _c = Config.Ler(hub.PastaDados, hub.Log);
        _vel = _c.UltimaVelocidade; _rotSel = _c.Rotinas.FirstOrDefault()?.Id;
        _cx = new Conexao(_c.Endereco, hub.Log);
        _cx.Mudou += () => hub.NaTela(AoMudar);
        if (!hub.Teste) _cx.Iniciar();
        _agenda = new Agenda(() => _c.Agenda, _c.Gravar, () => Acoes(false), Rotulo, "v0");
        _t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _t.Tick += (_, _) => { _agenda.Verificar(it => { hub.Log($"agenda {it.Hora}: {it.Acao}"); Executar(it.Acao); }); ConferirFins(); };
        _t.Start();
    }

    public void Parar()
    {
        if (_c.AoSair != "nada") Executar(_c.AoSair);
        _t?.Stop();
        _cx.Encerrar();
    }

    public Estado Estado => _cx.Agora switch
    {
        Conexao.Estado.Conectado => new(TipoEstado.Ok, _vel == 0 ? "Desligado" : $"Velocidade {_vel}"),
        Conexao.Estado.Solto => new(TipoEstado.Neutro, "Solto para o celular"),
        Conexao.Estado.SemBluetooth => new(TipoEstado.Aviso, "Bluetooth desligado"),
        _ when _hub.Teste => new(TipoEstado.Ok, $"Velocidade {_vel}"),
        _ => _cx.Dica == "antigo" ? new(TipoEstado.Aviso, "Feche o VentiladorArno antigo") : _cx.Dica != null ? new(TipoEstado.Aviso, "Não encontrei o ventilador") : new(TipoEstado.Neutro, "Procurando…"),
    };
    bool Ok => _cx.Conectado || _hub.Teste;

    void AoMudar()
    {
        if (_cx.Conectado && _cx.Endereco != _c.Endereco) { _c.Endereco = _cx.Endereco; _c.Gravar(); }
        if (_cx.Conectado && !_conectouUmaVez) { _conectouUmaVez = true; if (_c.AoConectar != "nada") Executar(_c.AoConectar); }
        if (_cx.Status is { } s && Environment.TickCount64 > _ignorarAte)
        {
            _vel = s.vel;
            if (!s.programa && (_timerFim != null || _rodando != null) && s.vel == 0) { _timerFim = null; _rodando = null; }
        }
        Atualizar(); _hub.EstadoMudou();
    }

    // ------------------------------------------------------------ comandos
    bool PedirVelocidade(int v)
    {
        if (!_cx.Enviar(Protocolo.Velocidade(v)) && !_hub.Teste) { _hub.Avisar("O ventilador não está conectado."); return false; }
        _vel = v; if (v > 0) { _c.UltimaVelocidade = v; _c.Gravar(); }
        _ignorarAte = Environment.TickCount64 + 1500; _timerFim = null; _rodando = null;
        Atualizar(); _hub.EstadoMudou(); return true;
    }
    void AlternarTimer()
    {
        if (_timerFim != null) { PedirVelocidade(_vel); return; }
        var v = _vel > 0 ? _vel : _c.UltimaVelocidade;
        if (!_cx.Enviar(Protocolo.Programa([(v, _c.TimerMinutos)])) && !_hub.Teste) { _hub.Avisar("O ventilador não está conectado."); return; }
        _rodando = null; _timerFim = DateTime.Now.AddMinutes(_c.TimerMinutos); _vel = v; _ignorarAte = Environment.TickCount64 + 1500;
        Atualizar(); _hub.EstadoMudou();
    }
    bool RodarRotina(string id)
    {
        var r = _c.Rotina(id); if (r == null || r.Passos.Count == 0) return false;
        if (_rodando?.id == id) { PedirVelocidade(0); return true; }
        if (!_cx.Enviar(Protocolo.Programa(r.Passos.Select(p => (p[0], p[1])))) && !_hub.Teste) { _hub.Avisar("O ventilador não está conectado."); return false; }
        _rodando = (id, DateTime.Now, DateTime.Now.AddMinutes(r.Passos.Sum(p => p[1]))); _timerFim = null; _vel = r.Passos[0][0]; _ignorarAte = Environment.TickCount64 + 1500;
        Atualizar(); _hub.EstadoMudou(); return true;
    }
    void Executar(string a)
    {
        if (a.Length == 2 && a[0] == 'v' && char.IsDigit(a[1])) PedirVelocidade(a[1] - '0');
        else if (a.StartsWith("rotina:")) RodarRotina(a[7..]);
    }
    void ConferirFins()
    {
        var mudou = false;
        if (_timerFim != null && DateTime.Now >= _timerFim) { _timerFim = null; _vel = 0; mudou = true; }
        if (_rodando != null && DateTime.Now >= _rodando.Value.fim) { _rodando = null; _vel = 0; mudou = true; }
        if (mudou) { Atualizar(); _hub.EstadoMudou(); }
    }
    (int passo, int total) PassoAtual()
    {
        if (_rodando is not { } r || _c.Rotina(r.id) is not { } rot) return (0, 0);
        var min = (DateTime.Now - r.inicio).TotalMinutes; var soma = 0;
        for (int i = 0; i < rot.Passos.Count; i++) { soma += rot.Passos[i][1]; if (min < soma) return (i + 1, rot.Passos.Count); }
        return (rot.Passos.Count, rot.Passos.Count);
    }

    IReadOnlyList<(string id, string nome)> Acoes(bool nada) =>
        [.. (nada ? new[] { ("nada", "Nada") } : []), ("v0", "Desligar"), ("v1", "Velocidade 1"), ("v2", "Velocidade 2"), ("v3", "Velocidade 3"), .. _c.Rotinas.Select(r => ("rotina:" + r.Id, "Rotina " + r.Nome))];
    string Rotulo(string a) => a == "nada" ? "Nada" : a == "v0" ? "Desligar" : a.Length == 2 && a[0] == 'v' ? $"Velocidade {a[1]}" : a.StartsWith("rotina:") ? "Rotina " + (_c.Rotina(a[7..])?.Nome ?? "?") : a;

    public IEnumerable<ItemBandeja> Bandeja() =>
        [.. new[] { 1, 2, 3 }.Select(v => new ItemBandeja($"Velocidade {v}", () => PedirVelocidade(v), _vel == v)), new("Desligar", () => PedirVelocidade(0), _vel == 0)];
    public IEnumerable<AcaoAtalho> Atalhos() =>
    [
        new("alternar", "Ligar ou desligar", () => PedirVelocidade(_vel > 0 ? 0 : _c.UltimaVelocidade), A("alternar")),
        new("v1", "Velocidade 1", () => PedirVelocidade(1), A("v1")), new("v2", "Velocidade 2", () => PedirVelocidade(2), A("v2")), new("v3", "Velocidade 3", () => PedirVelocidade(3), A("v3")),
        new("v0", "Desligar", () => PedirVelocidade(0), A("v0")), new("soltar", "Soltar a conexão", Soltar),
    ];
    string A(string id) => _c.AtalhosAntigos.GetValueOrDefault(id, "");
    void Soltar() { if (_cx.Agora == Conexao.Estado.Solto) { _cx.Retomar(); _hub.Avisar("Pegando o ventilador de volta…"); } else { _cx.Soltar(); _hub.Avisar("Ventilador solto: o app do celular já pode conectar."); } }

    // ============================================================ TELA
    readonly Border _slotCtl = new(), _slotRotinas = new(), _slotRotina = new(), _slotOpcoes = new();
    Palco.Visual? _visual; Palco.Halo? _halo; Icone? _icone; RotateTransform _giro = new(); TextBlock? _rodape;

    public Pagina CriarPagina()
    {
        _halo = new Palco.Halo(300);
        _icone = P.Ic("ventilador", 96, null, 1.2); _icone.RenderTransformOrigin = new Point(.5, .5); _icone.RenderTransform = _giro;
        var g = new Grid(); g.Children.Add(_halo); g.Children.Add(_icone); _icone.HorizontalAlignment = HorizontalAlignment.Center;
        _icone.IsVisibleChanged += (_, _) => { _velGiro = -1; Atualizar(); }; // girando só enquanto aparece: animação infinita gasta CPU mesmo com a janela na bandeja
        _visual = new Palco.Visual(g, "", "");
        _rodape = P.Txt2("");
        var soltar = P.Botao("Soltar", Soltar, dica: "Soltar a conexão para usar o app do celular");
        var palco = Palco.Montar(_visual, _slotCtl, "bt", "", P.Botao("Trocar", () => { _cx.Esquecer(); _c.Endereco = ""; _c.Gravar(); _hub.Avisar("Procurando outro ventilador “FAN” por perto…"); }), soltar);
        var lin = (Pilha)((Border)((Grid)palco).Children[2]).Child; lin.Children.RemoveAt(1); lin.Children.Insert(1, P.Cresce(_rodape));
        var pg = new Pagina { Palco = palco, LarguraPalco = 400, Colunas = [1, 1] };
        pg.Celulas.Add(new(_slotRotinas, 0, 0, 5));
        pg.Celulas.Add(new(_slotRotina, 0, 5, 7));
        pg.Celulas.Add(new(_agenda.Cartao(), 1, 0, 4));
        pg.Celulas.Add(new(_slotOpcoes, 1, 4, 3));
        pg.Celulas.Add(new(_hub.CartaoAtalhos(), 1, 7, 5));
        Atualizar(true);
        return pg;
    }

    double _velGiro = -1;
    void Atualizar(bool tudo = false)
    {
        if (_visual == null) return;
        var on = Ok && _vel > 0;
        _halo!.Definir(on ? Color.FromRgb(0xFF, 0x8A, 0x4C) : Colors.Transparent, on ? .15 + _vel * .12 : 0, 1);
        _icone!.Foreground = on ? (Brush)Application.Current.FindResource("Texto") : (Brush)Application.Current.FindResource("Apagado");
        var t = on && _icone.IsVisible ? new[] { 0, 1.6, .9, .5 }[_vel] : 0;
        if (t != _velGiro)
        {
            _velGiro = t;
            if (t == 0) _giro.BeginAnimation(RotateTransform.AngleProperty, null);
            else _giro.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(_giro.Angle % 360, _giro.Angle % 360 + 360, TimeSpan.FromSeconds(t)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        var (pa, pt) = PassoAtual();
        var leg = _rodando is { } r ? $"Rotina {_c.Rotina(r.id)?.Nome} · passo {pa} de {pt}" : _timerFim != null ? $"desliga às {_timerFim:HH:mm}" : "Arno Ultra Silence Force";
        _visual.Textos(Estado.Texto, leg);
        _rodape!.Text = _c.Endereco != "" ? $"Arno · {_c.Endereco}" : "Arno · ainda não pareado";
        _slotCtl.Child = Controles();
        _slotRotinas.Child = CartaoRotinas();
        if (tudo || _slotRotina.Child == null) _slotRotina.Child = CartaoRotina();
        if (tudo || _slotOpcoes.Child == null) _slotOpcoes.Child = CartaoOpcoes();
    }

    static readonly Dictionary<string, (string tit, string txt)> Dicas = new()
    {
        ["bt_desligado"] = ("O Bluetooth do PC está desligado", "Ligue em Configurações › Bluetooth e dispositivos. Conecto sozinho assim que ligar."),
        ["bt_ausente"] = ("Não achei o Bluetooth do PC", "O PC precisa de Bluetooth 4.0 ou mais novo (um adaptador USB serve)."),
        ["nao_achado"] = ("Não encontrei o ventilador", "Está na tomada e perto do PC? Se o app do celular estiver conectado, feche-o: o ventilador aceita uma conexão por vez."),
        ["recusou"] = ("O ventilador não aceitou a conexão", "Quase sempre é o celular conectado nele. Feche o app ou desligue o Bluetooth do celular; tento de novo sozinho."),
        ["caiu"] = ("A conexão caiu", "Reconectando sozinho. Se demorar: o ventilador saiu da tomada ou o celular pegou a conexão."),
        ["aparelho_errado"] = ("Achei um aparelho que não é este ventilador", "Ele tem “FAN” no nome mas não fala o protocolo da Arno. Deixe só o ventilador ligado perto do PC."),
    };

    UIElement Controles()
    {
        if (!Ok)
        {
            if (_cx.Agora == Conexao.Estado.Solto) return P.Dica("bt", "Ventilador solto", "O app do celular pode conectar agora. Quando quiser de volta, pegue aqui.", false, P.Botao("Pegar de volta", Soltar, P.Tipo.Programa));
            if (_cx.Dica == "antigo" || Antigo.Aberto("VentiladorArno"))
                return P.Dica("bt", "O VentiladorArno antigo está segurando o ventilador", "O FHub substitui o VentiladorArno. Feche o antigo para o ventilador vir para cá (ele aceita uma conexão por vez).", true,
                    P.Botao("Fechar o VentiladorArno antigo", () => Antigo.Fechar("VentiladorArno").ContinueWith(_ => _hub.NaTela(() => { _cx.ProcurarAgora(); Atualizar(); })), P.Tipo.Programa));
            var (tit, txt) = Dicas.GetValueOrDefault(_cx.Dica ?? "", ("Procurando o ventilador…", "Conecto direto no último ventilador; se não der, procuro o anúncio “FAN”."));
            return P.Dica("bt", tit, txt, _cx.Dica != null, P.Botao("Procurar agora", _cx.ProcurarAgora));
        }
        var vel = P.Lin(8, [.. new[] { 1, 2, 3 }.Select(v => { var b = P.Estado($"{v}", _vel == v, () => PedirVelocidade(v), null, 24); b.MinHeight = 72; return (UIElement)P.Cresce(b); })]);
        var desl = P.Botao(_vel == 0 ? "Desligado" : "Desligar", () => PedirVelocidade(0), _vel == 0 ? P.Tipo.Programa : P.Tipo.Normal, "desligar", grande: true);
        var timer = P.Campo("Timer", P.Lin(10, Duracao.Seletor(_c.TimerMinutos, d => { _c.TimerMinutos = Duracao.Passo(_c.TimerMinutos, d); _c.Gravar(); Atualizar(); }), P.Vao(),
            P.Botao(_timerFim != null ? "Cancelar" : "Iniciar", AlternarTimer, _timerFim != null ? P.Tipo.Normal : P.Tipo.Programa)));
        var nota = P.Quebra(P.Txt3("O timer e as rotinas rodam no ventilador: valem com o PC desligado."));
        nota.Margin = new Thickness(0, -6, 0, 0);
        return P.Col(14, vel, desl, timer, nota);
    }

    UIElement CartaoRotinas()
    {
        var itens = _c.Rotinas.Select(r =>
        {
            var roda = _rodando?.id == r.Id;
            var (pa, pt) = PassoAtual();
            var tocar = P.Botao("", () => RodarRotina(r.Id), roda ? P.Tipo.Programa : P.Tipo.Normal, roda ? "parar" : "tocar", dica: roda ? "Parar" : "Rodar");
            var txt = P.Col(0, P.Txt(r.Nome), P.Txt2(roda ? $"Rodando · passo {pa} de {pt}" : string.Join(", ", r.Passos.Select(p => $"{p[0]} por {Duracao.Fmt(p[1])}")), 12));
            return (UIElement)P.ItemClicavel(P.Lin(10, tocar, P.Cresce(txt)), () => { _rotSel = r.Id; _rascunho = null; _slotRotina.Child = CartaoRotina(); _slotRotinas.Child = CartaoRotinas(); }, _rotSel == r.Id);
        }).ToList();
        var novo = P.Botao("", () => { var r = new Rotina(); _c.Rotinas.Add(r); _c.Gravar(); _rotSel = r.Id; _rascunho = null; Atualizar(true); }, icone: "mais", dica: "Nova rotina");
        return P.Cartao("Rotinas", "tocar", itens.Count == 0 ? P.Col(0, P.Vazio("Nenhuma rotina. Use o + para criar.")) : P.Lista(itens), novo);
    }

    UIElement CartaoRotina()
    {
        var r0 = _rotSel != null ? _c.Rotina(_rotSel) : null;
        if (r0 == null) return P.Cartao("Editar rotina", "editar", P.Col(0, P.Vazio("Escolha uma rotina ao lado.")));
        _rascunho ??= new Rotina { Id = r0.Id, Nome = r0.Nome, Passos = [.. r0.Passos.Select(p => (int[])p.Clone())] };
        var r = _rascunho;
        var (bn, tn) = P.Entrada(r.Nome); tn.TextChanged += (_, _) => r.Nome = tn.Text;
        var passos = r.Passos.Select((p, i) =>
        {
            var num = P.Txt2($"{i + 1}"); num.Width = 14;
            var vel = P.Largura(P.Abas([("1", "1", null), ("2", "2", null), ("3", "3", null)], $"{p[0]}", v => { p[0] = int.Parse(v); _slotRotina.Child = CartaoRotina(); }), 132);
            var dur = P.Valor(Duracao.Fmt(p[1]), Duracao.Minutos.Select(Duracao.Fmt), v => { p[1] = Duracao.Minutos.First(m => Duracao.Fmt(m) == v); });
            var tirar = P.Botao("", () => { r.Passos.RemoveAt(i); _slotRotina.Child = CartaoRotina(); }, icone: "lixo", dica: "Tirar o passo");
            tirar.Ativo = r.Passos.Count > 1;
            return (UIElement)P.Item(P.Lin(8, num, vel, P.Txt2("por"), P.Cresce(dur), tirar));
        }).ToList();
        var mais = P.Botao("Passo", () => { r.Passos.Add([r.Passos.LastOrDefault()?[0] ?? 2, 60]); _slotRotina.Child = CartaoRotina(); }, icone: "mais");
        mais.HorizontalAlignment = HorizontalAlignment.Stretch;
        var corpo = P.Col(12, P.Campo("Nome", bn, null, 56), P.Lista(passos), mais);
        var pe = P.Lin(8,
            P.Botao("Excluir", () => { _c.Rotinas.RemoveAll(x => x.Id == r.Id); _c.Gravar(); _rotSel = _c.Rotinas.FirstOrDefault()?.Id; _rascunho = null; Atualizar(true); }, P.Tipo.Perigo, "lixo"),
            P.Vao(),
            P.Botao("Salvar", () => { var i = _c.Rotinas.FindIndex(x => x.Id == r.Id); if (i >= 0) _c.Rotinas[i] = r; _c.Gravar(); _rascunho = null; Atualizar(true); _hub.Avisar($"Rotina “{r.Nome}” salva."); }, P.Tipo.Programa));
        return P.Cartao("Editar rotina", "editar", corpo, null, pe);
    }

    UIElement CartaoOpcoes()
    {
        var ops = Acoes(true);
        return P.Cartao("Ao conectar e ao sair", "opcoes", P.Linhas(
            P.Op("Ao conectar", null, P.Valor(Rotulo(_c.AoConectar), ops.Select(o => o.nome), v => { _c.AoConectar = ops.First(o => o.nome == v).id; _c.Gravar(); })),
            P.Op("Ao fechar o FHub", null, P.Valor(Rotulo(_c.AoSair), ops.Select(o => o.nome), v => { _c.AoSair = ops.First(o => o.nome == v).id; _c.Gravar(); }))));
    }
}
