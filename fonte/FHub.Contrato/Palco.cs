using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FHub;

/// <summary>O palco (coluna da esquerda da aba): visual do aparelho em cima (cresce, mín. 210, com o estado no canto),
/// controles principais no meio e a conexão no rodapé. Medidas do protótipo (.palco, .visual, .rodape).</summary>
public static class Palco
{
    /// <summary>Área do visual: fundo do cartão, linha embaixo, conteúdo centralizado, título + legenda no canto de baixo.</summary>
    public sealed class Visual : Grid
    {
        readonly TextBlock _tit, _leg;
        public Visual(UIElement desenho, string titulo, string legenda)
        {
            MinHeight = 210; ClipToBounds = true;
            var linha = new Border { BorderThickness = new Thickness(0, 0, 0, 1) };
            linha.SetResourceReference(Border.BorderBrushProperty, "PainelBorda");
            Children.Add(linha);
            if (desenho is FrameworkElement f) { f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; }
            Children.Add(desenho);
            _tit = P.Txt(titulo, 22, semi: true); _leg = P.Txt2(legenda);
            var r = P.Col(0, _tit, _leg); r.HorizontalAlignment = HorizontalAlignment.Left; r.VerticalAlignment = VerticalAlignment.Bottom; r.Margin = new Thickness(18, 0, 18, 14);
            Children.Add(r);
        }
        public void Textos(string titulo, string? legenda = null) { _tit.Text = titulo; if (legenda != null) _leg.Text = legenda; }
    }

    /// <summary>Monta o palco: visual (cresce) + controles (espaço 14) + rodapé (ícone, texto, botões).</summary>
    public static FrameworkElement Montar(UIElement visual, UIElement controles, string iconeRodape, string textoRodape, params UIElement[] botoesRodape)
    {
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 210 });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.Children.Add(visual);
        if (controles is FrameworkElement c) c.Margin = new Thickness(18, 14, 18, 14);
        Grid.SetRow(controles, 1); g.Children.Add(controles);
        var nome = P.Txt2(textoRodape);
        var rod = P.Lin(10, P.Ic(iconeRodape, 18, "Texto2"), P.Cresce(nome), botoesRodape.Length > 0 ? P.Lin(8, botoesRodape) : null);
        var pe = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 14), Margin = new Thickness(18, 0, 18, 0), Child = rod };
        pe.SetResourceReference(Border.BorderBrushProperty, "PainelBorda");
        Grid.SetRow(pe, 2); g.Children.Add(pe);
        return g;
    }

    /// <summary>Halo radial (luz da lâmpada, brilho do ventilador): cor + força (0..1) + escala.</summary>
    public sealed class Halo : FrameworkElement
    {
        Color _cor = Colors.Transparent; double _forca, _escala = 1;
        public Halo(double tamanho = 300) { Width = Height = tamanho; IsHitTestVisible = false; }
        public void Definir(Color cor, double forca, double escala) { _cor = cor; _forca = forca; _escala = escala; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            if (_forca <= 0) return;
            var gb = new RadialGradientBrush();
            gb.GradientStops.Add(new GradientStop(_cor, 0));
            gb.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * .35), _cor.R, _cor.G, _cor.B), .35 * 2 / 1.36));
            gb.GradientStops.Add(new GradientStop(Color.FromArgb(0, _cor.R, _cor.G, _cor.B), 1));
            gb.Opacity = Math.Clamp(_forca, 0, 1);
            var r = Width / 2 * Math.Sqrt(2) * .68 * _escala; // CSS circle = raio até o canto; transparente em 68% dele
            dc.DrawEllipse(gb, null, new Point(Width / 2, Height / 2), r, r);
        }
    }
}
