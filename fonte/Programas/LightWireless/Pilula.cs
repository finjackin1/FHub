using System.Globalization;
using FHub;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace LightWireless;

/// <summary>Slider em pílula horizontal (44 px): rótulo à esquerda, valor à direita, preenchimento até o valor.
/// Com gradiente vira uma faixa de cor (temperatura) com uma marca branca no valor.</summary>
public sealed class Pilula : FrameworkElement
{
    readonly double _min, _max, _passo;
    readonly string _rotulo; readonly Func<double, string> _fmt; readonly Brush? _grad;
    double _v; bool _arrastando;
    public event Action<double>? AoMudar;
    public event Action<double>? AoSoltar;
    public bool Arrastando => _arrastando;
    public double Valor { get => _v; set { _v = Math.Clamp(value, _min, _max); InvalidateVisual(); } }

    public Pilula(string rotulo, double min, double max, double valor, Func<double, string> fmt, double passo = 1, Brush? gradiente = null)
    {
        _rotulo = rotulo; _min = min; _max = max; _v = Math.Clamp(valor, min, max); _fmt = fmt; _passo = passo; _grad = gradiente;
        Height = 44; MinWidth = 120; Focusable = true; Cursor = Cursors.Hand; FocusVisualStyle = null;
    }

    Brush R(string k) => (TryFindResource(k) as Brush) ?? Brushes.Gray;
    double Frac => _max > _min ? (_v - _min) / (_max - _min) : 0;

    FormattedText Texto(string t, Brush cor, bool forte)
    {
        var tf = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, forte ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
        return new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 14, cor, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var pilula = new RectangleGeometry(new Rect(0, 0, w, h), h / 2, h / 2);
        var x = h / 2 + Frac * (w - h);                                  // centro da ponta / marca
        dc.DrawGeometry(_grad ?? R("C2"), new Pen(R(IsKeyboardFocused ? "Foco" : "B2"), 1), pilula);
        dc.PushClip(pilula);
        if (_grad == null) dc.DrawRectangle(R("P"), null, new Rect(0, 0, x + h / 2, h));
        dc.Pop();

        var rot = _rotulo; var val = _fmt(_v);
        if (_grad != null)
        {
            var escuro = Tema.Pincel("#16161A");
            dc.DrawEllipse(Brushes.White, new Pen(escuro, 2), new Point(x, h / 2), 10, 10);
            DesenharTextos(dc, rot, val, escuro, w, h);
            return;
        }
        // texto em duas cores: sobre o preenchimento (SobreAcento) e sobre o fundo (Texto)
        var fim = x + h / 2;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, fim, h))); DesenharTextos(dc, rot, val, R("SobreAcento"), w, h); dc.Pop();
        dc.PushClip(new RectangleGeometry(new Rect(fim, 0, Math.Max(0, w - fim), h))); DesenharTextos(dc, rot, val, R("Texto"), w, h); dc.Pop();
    }

    void DesenharTextos(DrawingContext dc, string rot, string val, Brush cor, double w, double h)
    {
        var a = Texto(rot, cor, true); var b = Texto(val, cor, false);
        dc.DrawText(a, new Point(18, (h - a.Height) / 2));
        dc.DrawText(b, new Point(w - 18 - b.Width, (h - b.Height) / 2));
    }

    double DeX(double px)
    {
        double h = ActualHeight, w = ActualWidth;
        var f = Math.Clamp((px - h / 2) / Math.Max(1, w - h), 0, 1);
        var v = _min + f * (_max - _min);
        return Math.Clamp(Math.Round(v / _passo) * _passo, _min, _max);
    }

    void Mudar(double v)
    {
        if (v == _v) return;
        _v = v; InvalidateVisual(); AoMudar?.Invoke(v);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus(); _arrastando = true; CaptureMouse(); Mudar(DeX(e.GetPosition(this).X)); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (_arrastando) Mudar(DeX(e.GetPosition(this).X)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_arrastando) return;
        _arrastando = false; ReleaseMouseCapture(); AoSoltar?.Invoke(_v); e.Handled = true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var d = e.Key is Key.Right or Key.Up ? 1 : e.Key is Key.Left or Key.Down ? -1 : 0;
        if (d == 0) return;
        Mudar(Math.Clamp(_v + d * _passo, _min, _max)); AoSoltar?.Invoke(_v); e.Handled = true;
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
}
