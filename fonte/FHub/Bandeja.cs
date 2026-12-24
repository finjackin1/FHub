using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WF = System.Windows.Forms;

namespace FHub.App;

/// <summary>Ícone único na bandeja. Clique: abre/esconde (opção); duplo: só abre; botão direito: menu da casa com os controles de cada programa.</summary>
public sealed class Bandeja : IDisposable
{
    readonly Nucleo _n;
    readonly WF.NotifyIcon _ic;
    readonly Window _apoio; // janelinha invisível: o menu precisa de uma janela ativa para sumir com clique fora

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    public Bandeja(Nucleo n)
    {
        _n = n;
        _ic = new WF.NotifyIcon { Text = "FHub", Visible = true };
        try { _ic.Icon = new System.Drawing.Icon(Path.Combine(Pastas.Base, "fhub.ico")); } catch { _ic.Icon = System.Drawing.SystemIcons.Application; }
        _apoio = new Window { Width = 1, Height = 1, Left = -100, Top = -100, WindowStyle = WindowStyle.None, ShowInTaskbar = false, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, Topmost = true, ShowActivated = true };
        WF.MouseButtons? ultimo = null; var tempo = DateTime.MinValue;
        _ic.MouseUp += (_, e) =>
        {
            if (e.Button == WF.MouseButtons.Right) { AbrirMenu(); return; }
            if (e.Button != WF.MouseButtons.Left) return;
            ultimo = e.Button; tempo = DateTime.Now;
            if (_n.Cfg.Clique == "Só abre") _n.Janela?.Mostrar(); else _n.Janela?.Alternar();
        };
        _ic.MouseDoubleClick += (_, e) => { if (e.Button == WF.MouseButtons.Left && _n.Cfg.Duplo == "Só abre") _n.Janela?.Mostrar(); };
    }

    void AbrirMenu()
    {
        var itens = new List<ItemMenu> { new("Abrir o FHub", () => _n.Janela?.Mostrar(), Icone: "hub"), ItemMenu.Sep() };
        foreach (var p in _n.Ativos)
        {
            if (!_n.Cfg.NaBandeja.GetValueOrDefault(p.Id, true)) continue;
            List<ItemBandeja> b; try { b = p.Bandeja().ToList(); } catch { b = []; }
            if (b.Count == 0) continue;
            itens.Add(ItemMenu.Tit(p.Nome, Nucleo.SeguroEstado(p).Texto, p.Icone));
            itens.AddRange(b.Select(x => new ItemMenu(x.Texto, x.Acao, x.Marcado, true)));
            itens.Add(ItemMenu.Sep());
        }
        itens.Add(new("Opções do FHub", () => { _n.Ir("hub"); _n.Janela?.Mostrar(); }, Icone: "opcoes"));
        itens.Add(new("Sair", _n.Sair, Icone: "desligar"));

        var pos = WF.Cursor.Position;
        _apoio.Show();
        var h = new WindowInteropHelper(_apoio).Handle; SetForegroundWindow(h); _apoio.Activate();
        var m = PresentationSource.FromVisual(_apoio)?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var dip = m.Transform(new Point(pos.X, pos.Y));
        var pop = Menu.Abrir(_apoio, itens, System.Windows.Controls.Primitives.PlacementMode.Absolute, new Rect(dip.X, dip.Y, 0, 0));
        pop.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
        pop.CustomPopupPlacementCallback = (tam, alvo, off) => [new(new Point(-tam.Width + 12, -tam.Height + 4), System.Windows.Controls.Primitives.PopupPrimaryAxis.None)];
        pop.PlacementRectangle = new Rect(dip.X, dip.Y, 0, 0);
        pop.PlacementTarget = null;
        pop.Closed += (_, _) => _apoio.Hide();
    }

    public void Balao(string t) { try { _ic.ShowBalloonTip(4000, "FHub", t, WF.ToolTipIcon.None); } catch { } }

    public void Dispose() { _ic.Visible = false; _ic.Dispose(); _apoio.Close(); }
}
