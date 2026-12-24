using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FHub;

/// <summary>Deslizador da casa (24 de altura). Normal: trilho de 4 + preenchido na cor do programa + bola de 16 com aro de 3.
/// Gradiente: trilho de 10 com o gradiente e bola de 18 vazada. AoMudar = ao vivo (arrastando); AoSoltar = valor final.
/// Ajustar NUNCA redesenha a tela (GOSTOS 08/out): só este controle se repinta.</summary>
public sealed class Deslizador : FrameworkElement
{
    readonly double _min, _max, _passo;
    readonly Brush? _grad;
    double _v;
    bool _arrastando;
    public event Action<double>? AoMudar;
    public event Action<double>? AoSoltar;
    public double Valor { get => _v; set { _v = Math.Clamp(value, _min, _max); InvalidateVisual(); } }

    public Deslizador(double min, double max, double valor, double passo = 1, Brush? gradiente = null)
    {
        _min = min; _max = max; _passo = passo; _grad = gradiente; _v = Math.Clamp(valor, min, max);
        Height = 24; MinWidth = 80; Focusable = true; Cursor = Cursors.Hand; FocusVisualStyle = null;
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
    }

    Brush R(string k) => (TryFindResource(k) as Brush) ?? Brushes.Gray;
    double Frac => _max > _min ? (_v - _min) / (_max - _min) : 0;

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var cy = ActualHeight / 2;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        var x = Frac * w;
        if (_grad != null)
        {
            dc.DrawRoundedRectangle(_grad, null, new Rect(0, cy - 5, w, 10), 5, 5);
            dc.DrawEllipse(R("Fundo"), new Pen(R("Texto"), 3), new Point(Math.Clamp(x, 9, w - 9), cy), 7.5, 7.5);
        }
        else
        {
            dc.DrawRoundedRectangle(R("B2"), null, new Rect(0, cy - 2, w, 4), 2, 2);
            dc.DrawRoundedRectangle(R("P"), null, new Rect(0, cy - 2, Math.Max(0, x), 4), 2, 2);
            dc.DrawEllipse(R("Texto"), new Pen(R("P"), 3), new Point(Math.Clamp(x, 8, w - 8), cy), 6.5, 6.5);
        }
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen(R("Foco"), 1), new Rect(-3, 0, w + 6, ActualHeight), 6, 6);
    }

    void Ir(double px, bool final)
    {
        var t = ActualWidth > 0 ? Math.Clamp(px / ActualWidth, 0, 1) : 0;
        var v = _min + t * (_max - _min);
        v = Math.Round(v / _passo) * _passo;
        if (v != _v) { _v = v; InvalidateVisual(); AoMudar?.Invoke(_v); }
        if (final) AoSoltar?.Invoke(_v);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); _arrastando = true; Ir(e.GetPosition(this).X, false); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (_arrastando) Ir(e.GetPosition(this).X, false); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!_arrastando) return; _arrastando = false; ReleaseMouseCapture(); Ir(e.GetPosition(this).X, true); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var p = Math.Max(_passo, (_max - _min) / 20);
        double? n = e.Key switch { Key.Left or Key.Down => _v - p, Key.Right or Key.Up => _v + p, Key.Home => _min, Key.End => _max, _ => null };
        if (n == null) return;
        _v = Math.Clamp(Math.Round(n.Value / _passo) * _passo, _min, _max); InvalidateVisual(); AoMudar?.Invoke(_v); AoSoltar?.Invoke(_v); e.Handled = true;
    }

    /// <summary>Atalho: rótulo + deslizador + valor ao vivo.</summary>
    public static (UIElement linha, Deslizador d) Campo(string rotulo, double min, double max, double valor, Func<double, string> fmt, Action<double> aoSoltar, Action<double>? aoMudar = null, double passo = 1)
    {
        var d = new Deslizador(min, max, valor, passo);
        var val = P.Txt(fmt(valor)); val.Width = 44; val.TextAlignment = TextAlignment.Right;
        d.AoMudar += v => { val.Text = fmt(v); aoMudar?.Invoke(v); };
        d.AoSoltar += aoSoltar;
        return (P.Campo(rotulo, d, val), d);
    }
}
