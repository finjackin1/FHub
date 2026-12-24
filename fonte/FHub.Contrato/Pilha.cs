using System.Windows;
using System.Windows.Controls;

namespace FHub;

/// <summary>Empilha em linha ou coluna com espaço fixo entre os filhos (o "flex" do protótipo).
/// Filho com <see cref="CresceProperty"/> &gt; 0 divide o espaço que sobra; os outros ficam no tamanho natural.
/// No eixo cruzado os filhos esticam (como align-items: stretch), a não ser que tenham alinhamento próprio.</summary>
public class Pilha : Panel
{
    public static readonly DependencyProperty CresceProperty = DependencyProperty.RegisterAttached("Cresce", typeof(double), typeof(Pilha),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));
    public static double GetCresce(UIElement e) => (double)e.GetValue(CresceProperty);
    public static void SetCresce(UIElement e, double v) => e.SetValue(CresceProperty, v);

    public bool Horizontal { get; set; }
    public double Espaco { get; set; }
    /// <summary>Só horizontal: centraliza os filhos na altura (align-items: center).</summary>
    public bool Centro { get; set; }

    double Prin(Size s) => Horizontal ? s.Width : s.Height;
    double Cruz(Size s) => Horizontal ? s.Height : s.Width;
    Size Tam(double p, double c) => Horizontal ? new Size(p, c) : new Size(c, p);

    protected override Size MeasureOverride(Size disp)
    {
        double usado = 0, cruz = 0, pesos = 0; int n = 0;
        var cr = Cruz(disp);
        foreach (UIElement f in InternalChildren)
        {
            if (f.Visibility == Visibility.Collapsed) continue;
            n++;
            var g = GetCresce(f);
            if (g > 0) { pesos += g; continue; }
            f.Measure(Tam(double.PositiveInfinity, cr));
            usado += Prin(f.DesiredSize); cruz = Math.Max(cruz, Cruz(f.DesiredSize));
        }
        usado += Math.Max(0, n - 1) * Espaco;
        var sobra = double.IsInfinity(Prin(disp)) ? double.PositiveInfinity : Math.Max(0, Prin(disp) - usado);
        foreach (UIElement f in InternalChildren)
        {
            if (f.Visibility == Visibility.Collapsed) continue;
            var g = GetCresce(f); if (g <= 0) continue;
            var parte = double.IsInfinity(sobra) ? double.PositiveInfinity : sobra * g / pesos;
            f.Measure(Tam(parte, cr));
            usado += Prin(f.DesiredSize); cruz = Math.Max(cruz, Cruz(f.DesiredSize));
        }
        return Tam(usado, cruz);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double fixo = 0, pesos = 0, minG = 0; int n = 0;
        foreach (UIElement f in InternalChildren)
        {
            if (f.Visibility == Visibility.Collapsed) continue;
            n++;
            var g = GetCresce(f);
            if (g > 0) { pesos += g; minG += Prin(f.DesiredSize); } else fixo += Prin(f.DesiredSize);
        }
        fixo += Math.Max(0, n - 1) * Espaco;
        var sobra = Math.Max(0, Prin(final) - fixo);
        double pos = 0;
        foreach (UIElement f in InternalChildren)
        {
            if (f.Visibility == Visibility.Collapsed) continue;
            var g = GetCresce(f);
            var p = g > 0 ? Math.Max(sobra * g / pesos, 0) : Prin(f.DesiredSize);
            double c = Cruz(final), off = 0;
            if (Horizontal && Centro) { c = Math.Min(Cruz(f.DesiredSize), Cruz(final)); off = (Cruz(final) - c) / 2; }
            else if (f is FrameworkElement fe)
            {
                var al = Horizontal ? (int)fe.VerticalAlignment : (int)fe.HorizontalAlignment;
                if (al != 3) // não é Stretch
                {
                    c = Math.Min(Cruz(f.DesiredSize), Cruz(final));
                    off = al == 1 ? (Cruz(final) - c) / 2 : al == 2 ? Cruz(final) - c : 0;
                }
            }
            f.Arrange(Horizontal ? new Rect(pos, off, p, c) : new Rect(off, pos, c, p));
            pos += p + Espaco;
        }
        return final;
    }
}

/// <summary>Área que rola só quando o conteúdo não cabe; quando cabe, o conteúdo ocupa a altura toda (os "Cresce" funcionam).</summary>
public sealed class Rolavel : ScrollViewer
{
    public Rolavel(FrameworkElement conteudo)
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Content = conteudo;
        // a altura mínima desconta a margem do conteúdo (senão a margem sempre "passa" e a barra aparece à toa)
        double Alvo() => Math.Max(0, (ViewportHeight > 0 ? ViewportHeight : ActualHeight) - conteudo.Margin.Top - conteudo.Margin.Bottom);
        SizeChanged += (_, _) => conteudo.MinHeight = Alvo();
        ScrollChanged += (_, _) => { var a = Alvo(); if (Math.Abs(conteudo.MinHeight - a) > .5) conteudo.MinHeight = a; };
    }
}
