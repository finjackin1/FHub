using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace FHub;

/// <summary>Um horário da agenda (mesmo formato do LightWireless/VentiladorArno: dias 0 = segunda … 6 = domingo).</summary>
public sealed class ItemAgenda
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Hora { get; set; } = "07:00";
    public List<int> Dias { get; set; } = [0, 1, 2, 3, 4];
    public string Acao { get; set; } = "";
    public bool Ligado { get; set; } = true;
}

/// <summary>Cartão Agenda da casa: lista com interruptor e lápis; o + e o lápis abrem o editor NO PRÓPRIO cartão
/// (hora ±15 min, dias, ação, Excluir/Cancelar + Salvar). Também roda a agenda (Verificar, a cada ~15 s).</summary>
public sealed class Agenda(Func<List<ItemAgenda>> itens, Action gravar, Func<IReadOnlyList<(string id, string nome)>> acoes, Func<string, string> textoAcao, string acaoPadrao)
{
    readonly Border _slot = new();
    string? _edit; ItemAgenda? _r;
    string _ultima = "";
    /// <summary>Ações com 3 opções ou menos viram abas; mais que isso, menu.</summary>
    public Func<ItemAgenda, string>? AcaoAoEscolherTom { get; init; }

    public UIElement Cartao() { Redesenhar(); return _slot; }
    public void Redesenhar() => _slot.Child = Montar();

    UIElement Montar()
    {
        var l = new List<UIElement>();
        if (_edit == "novo") l.Add(Editor(null));
        foreach (var it in itens().OrderBy(a => a.Hora))
        {
            if (_edit == it.Id) { l.Add(Editor(it)); continue; }
            var hora = P.Txt(it.Hora, 13, semi: true); hora.Width = 46;
            var t = P.Txt("");
            t.Inlines.Add(new Run(textoAcao(it.Acao)));
            var r = new Run(" · " + TextoDias(it.Dias)); r.SetResourceReference(TextElement.ForegroundProperty, "Texto2"); t.Inlines.Add(r);
            l.Add(P.Item(P.Lin(10, hora, P.Cresce(t), P.Chave(it.Ligado, v => { it.Ligado = v; gravar(); }),
                P.Botao("", () => { _edit = it.Id; _r = null; Redesenhar(); }, icone: "editar", dica: "Editar"))));
        }
        UIElement corpo = l.Count == 0 ? P.Col(0, P.Vazio("Nenhum horário. Use o + para criar.")) : P.Lista(l);
        return P.Cartao("Agenda", "agenda", corpo, P.Botao("", () => { _edit = "novo"; _r = null; Redesenhar(); }, icone: "mais", dica: "Novo horário"));
    }

    UIElement Editor(ItemAgenda? it)
    {
        _r ??= it == null ? new ItemAgenda { Acao = acaoPadrao } : new ItemAgenda { Id = it.Id, Hora = it.Hora, Dias = [.. it.Dias], Acao = it.Acao, Ligado = it.Ligado };
        var r = _r;
        var hora = P.Txt(r.Hora, 13, semi: true); hora.Width = 56; hora.TextAlignment = TextAlignment.Center;
        void Mexer(int d)
        {
            var m = (int)TimeSpan.Parse(r.Hora).TotalMinutes + d * 15; m = ((m % 1440) + 1440) % 1440;
            r.Hora = $"{m / 60:00}:{m % 60:00}"; hora.Text = r.Hora;
        }
        var linhaHora = P.Lin(10, P.Botao("", () => Mexer(-1), icone: "voltar", dica: "15 min antes"), hora, P.Botao("", () => Mexer(1), icone: "seta", dica: "15 min depois"));
        var dias = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(2) };
        dias.SetResourceReference(Border.BackgroundProperty, "C1"); dias.SetResourceReference(Border.BorderBrushProperty, "B1");
        var ug = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        string[] letras = ["D", "S", "T", "Q", "Q", "S", "S"]; int[] idx = [6, 0, 1, 2, 3, 4, 5];
        string[] nomes = ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"];
        for (int i = 0; i < 7; i++)
        {
            var di = idx[i]; var on = r.Dias.Contains(di);
            var b = new Clicavel(() => { if (!r.Dias.Remove(di)) r.Dias.Add(di); Redesenhar(); }) { Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(0), Fundo = on ? "Sup" : "Transparente", Borda = "Transparente", BordaSobre = "Transparente", FundoSobre = on ? "Sup" : "C2", Child = P.Txt(letras[i], 13, on ? "Texto" : "Texto2", on), ToolTip = nomes[i] };
            ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
            ug.Children.Add(b);
        }
        dias.Child = ug;
        var ops = acoes();
        var atual = ops.FirstOrDefault(o => o.id == r.Acao || (o.id.EndsWith(':') && r.Acao.StartsWith(o.id)));
        UIElement acao = ops.Count <= 3
            ? P.Abas(ops.Select(o => (o.id, o.nome, (string?)null)), atual.id ?? ops[0].id, v => { r.Acao = v.EndsWith(':') && AcaoAoEscolherTom != null ? AcaoAoEscolherTom(r) : v; Redesenhar(); })
            : P.Valor(atual.nome ?? textoAcao(r.Acao), ops.Select(o => o.nome), v => { r.Acao = ops.First(o => o.nome == v).id; });
        var botoes = P.Lin(8,
            it != null ? P.Botao("Excluir", () => { itens().RemoveAll(a => a.Id == it.Id); gravar(); _edit = null; _r = null; Redesenhar(); }, P.Tipo.Perigo, "lixo")
                       : P.Botao("Cancelar", () => { _edit = null; _r = null; Redesenhar(); }),
            P.Vao(),
            P.Botao("Salvar", () =>
            {
                if (r.Dias.Count == 0) return;
                var l = itens(); var i = l.FindIndex(a => a.Id == r.Id); if (i >= 0) l[i] = r; else l.Add(r);
                gravar(); _edit = null; _r = null; Redesenhar();
            }, P.Tipo.Programa));
        var ed = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12),
            Child = P.Col(10, P.Campo("Hora", linhaHora, null, 56), P.Campo("Dias", dias, null, 56), P.Campo("Ação", acao, null, 56), botoes) };
        ed.SetResourceReference(Border.BackgroundProperty, "C1"); ed.SetResourceReference(Border.BorderBrushProperty, "P");
        return ed;
    }

    /// <summary>Roda o que chegou na hora (uma vez por minuto). Chame a cada ~15 s.</summary>
    public void Verificar(Action<ItemAgenda> fazer)
    {
        var agora = DateTime.Now; var chave = agora.ToString("yyyyMMddHHmm");
        if (chave == _ultima) return;
        var dia = ((int)agora.DayOfWeek + 6) % 7;
        foreach (var it in itens().Where(a => a.Ligado && a.Hora == agora.ToString("HH:mm") && a.Dias.Contains(dia)).ToList()) { _ultima = chave; fazer(it); }
    }

    static readonly string[] Nomes = ["Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom"];
    public static string TextoDias(List<int> d)
    {
        var s = d.Distinct().OrderBy(x => x).ToList();
        if (s.Count == 7) return "Todos";
        if (s.SequenceEqual([0, 1, 2, 3, 4])) return "Seg a Sex";
        if (s.SequenceEqual([5, 6])) return "Sáb, Dom";
        return string.Join(", ", s.Select(x => Nomes[x]));
    }
}

/// <summary>Seletor de duração ◀ 30 min ▶ (lista fixa de minutos da casa).</summary>
public static class Duracao
{
    public static readonly int[] Minutos = [15, 30, 45, 60, 90, 120, 180, 240, 300, 360, 480, 600, 720];
    public static string Fmt(int m) => m < 60 ? $"{m} min" : m % 60 != 0 ? $"{m / 60} h {m % 60}" : $"{m / 60} h";
    public static int Passo(int atual, int d) { var i = Array.IndexOf(Minutos, atual); if (i < 0) i = 3; return Minutos[Math.Clamp(i + d, 0, Minutos.Length - 1)]; }
    public static UIElement Seletor(int min, Action<int> passo, double largura = 70)
    {
        var t = P.Txt(Fmt(min), 15, semi: true); t.Width = largura; t.TextAlignment = TextAlignment.Center;
        return P.Lin(10, P.Botao("", () => passo(-1), icone: "voltar", dica: "Menos"), t, P.Botao("", () => passo(1), icone: "seta", dica: "Mais"));
    }
}
