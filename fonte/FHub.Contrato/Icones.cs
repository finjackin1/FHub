using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace FHub;

/// <summary>Ícones da casa (grade 24, 1 traço), os mesmos do protótipo.</summary>
public static class Icones
{
    public static readonly Dictionary<string, string> Dados = new()
    {
        ["lampada"] = "M9 18h6M10 21h4M12 3a6 6 0 0 0-3.6 10.8c.7.6 1.1 1.3 1.1 2.2h5c0-.9.4-1.6 1.1-2.2A6 6 0 0 0 12 3z",
        ["ventilador"] = "M12 10.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3M12 10.5c-.5-4 .5-7 3-7.5s3.5 3-3 7.5M13.3 12.8c3.7 1.6 5.6 4 4.8 6.4s-4.5 1.4-4.8-6.4M10.7 12.8c-3.2 2.4-6.3 2.9-7.7.8s1.6-4.6 7.7-.8",
        ["monitor"] = "M4 6h16v10H4zM9 20h6M12 16v4M2 9v4M22 9v4M7 3h10",
        ["largada"] = "M5 6l6 6-6 6M13 6l6 6-6 6",
        ["hub"] = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z",
        ["opcoes"] = "M4 7h9M17 7h3M4 17h3M11 17h9M15 5v4M9 15v4",
        ["agenda"] = "M12 7v5l3 2M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18",
        ["timer"] = "M12 9v4l2 2M12 5a8 8 0 1 0 0 16a8 8 0 1 0 0-16M10 2h4",
        ["mais"] = "M12 5v14M5 12h14", ["min"] = "M6 12h12", ["fechar"] = "M6 6l12 12M18 6L6 18",
        ["pacote"] = "M4 8l8-4 8 4v8l-8 4-8-4zM4 8l8 4 8-4M12 12v8", ["lixo"] = "M5 7h14M10 7V4h4v3M7 7l1 13h8l1-13",
        ["editar"] = "M4 20h4L19 9l-4-4L4 16z", ["tocar"] = "M8 5v14l11-7z", ["parar"] = "M7 7h10v10H7z",
        ["alerta"] = "M12 4L2 20h20zM12 10v4M12 17v.5", ["voltar"] = "M15 6l-6 6 6 6", ["seta"] = "M9 6l6 6-6 6", ["baixo"] = "M6 9l6 6 6-6",
        ["check"] = "M5 12l5 5 9-10", ["pasta"] = "M3 6h6l2 2h10v11H3z", ["desligar"] = "M12 3v8M7 6a8 8 0 1 0 10 0",
        ["arquivo"] = "M6 3h8l4 4v14H6zM14 3v4h4",
        ["usb"] = "M12 3v14M12 21a2 2 0 1 0 0-4a2 2 0 1 0 0 4M12 13l-4-3V7M12 11l4-3V5M7 5h2v2H7zM15 3h2v2h-2z",
        ["wifi"] = "M2 9a15 15 0 0 1 20 0M5 12.5a10 10 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0M12 19.5v.1",
        ["chave"] = "M8 15a4 4 0 1 0 0-8a4 4 0 1 0 0 8M12 11h9M18 11v3M15 11v2", ["bt"] = "M7 7l10 10-5 4V3l5 4L7 17",
        ["mais3"] = "M5 12h.1M12 12h.1M19 12h.1", ["atualizar"] = "M20 11a8 8 0 1 0-2.3 5.7M20 5v6h-6",
        ["bandeja"] = "M4 14h16v6H4zM8 17h.1M12 4v7M9 8l3 3 3-3", ["teclado"] = "M3 7h18v10H3zM7 11h.1M11 11h.1M15 11h.1M7 14h10",
        ["sol"] = "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.4 1.4M17.6 17.6L19 19M5 19l1.4-1.4M17.6 6.4L19 5",
        ["info"] = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18M12 11v6M12 7.5v.1", ["apagarmon"] = "M4 6h16v10H4zM9 20h6M12 16v4M4 6l16 10",
        ["celular"] = "M8 3h8v18H8zM11 18h2",
        ["cor"] = "M12 3a9 9 0 1 0 0 18c1 0 1.5-.8 1.2-1.7-.4-1 .3-2.3 1.5-2.3H17a4 4 0 0 0 4-4c0-5.5-4-10-9-10zM7.5 12h.1M10 7.5h.1M15 7.5h.1",
        ["janela"] = "M4 5h16v14H4zM4 9h16", ["windows"] = "M4 5l7-1v7H4zM13 4l7-1v8h-7zM4 13h7v7l-7-1zM13 13h7v8l-7-1z",
        ["escudo"] = "M12 3l8 3v6c0 4.5-3.5 8-8 9-4.5-1-8-4.5-8-9V6z",
    };

    public static Icone Criar(string nome, double tamanho = 20, double traco = 1.6) => new(nome, tamanho, traco);
}

/// <summary>Ícone de traço; a cor vem do TextElement.Foreground herdado (como o currentColor do protótipo).</summary>
public sealed class Icone : FrameworkElement
{
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icone),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    readonly Geometry _g;
    readonly double _tam, _traco;
    static readonly Dictionary<string, Geometry> Cache = [];

    public Icone(string nome, double tamanho, double traco)
    {
        _tam = tamanho; _traco = traco;
        if (!Cache.TryGetValue(nome, out var g))
        {
            g = Geometry.Parse(Icones.Dados.TryGetValue(nome, out var d) ? d : nome);
            g.Freeze(); Cache[nome] = g;
        }
        _g = g;
        Width = Height = tamanho;
        SnapsToDevicePixels = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var pen = new Pen(Foreground, _traco) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.PushTransform(new ScaleTransform(_tam / 24, _tam / 24));
        dc.DrawGeometry(null, pen, _g);
        dc.Pop();
    }
}
