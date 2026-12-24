using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace FHub.App;

/// <summary>Iniciar com o Windows: Run do usuário (sem admin) ou, "mais rápido", tarefa de logon no Agendador (pede admin se precisar).</summary>
public static class InicioWindows
{
    const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Nome = "FHub";
    static string Exe => Environment.ProcessPath ?? Path.Combine(Pastas.Base, "FHub.exe");
    static string Comando(bool min) => $"\"{Exe}\"" + (min ? " --minimizado" : "");

    public static void Aplicar(bool ligado, bool rapido, bool min)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(ChaveRun);
            if (ligado && !rapido) k.SetValue(Nome, Comando(min)); else k.DeleteValue(Nome, false);
        }
        catch (Exception e) { Log.Escrever("inicio", "Run: " + e.Message); }
        var existe = TarefaExiste();
        if (ligado && rapido) CriarTarefa(min);
        else if (existe) Schtasks($"/Delete /TN \"{Nome}\" /F", elevar: true);
    }

    public static bool TarefaExiste() => Schtasks($"/Query /TN \"{Nome}\"", false) == 0;

    static void CriarTarefa(bool min)
    {
        var usuario = $"{Environment.UserDomainName}\\{Environment.UserName}";
        var tr = Comando(min).Replace("\"", "\\\"");
        var a = $"/Create /TN \"{Nome}\" /TR \"{tr}\" /SC ONLOGON /RU \"{usuario}\" /IT /RL LIMITED /F";
        if (Schtasks(a, false) != 0) Schtasks(a, true);
    }

    static int Schtasks(string args, bool elevar)
    {
        try
        {
            var si = new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = elevar, WindowStyle = ProcessWindowStyle.Hidden };
            if (elevar) si.Verb = "runas";
            using var p = Process.Start(si)!; p.WaitForExit(15000);
            return p.ExitCode;
        }
        catch (Exception e) { Log.Escrever("inicio", "schtasks: " + e.Message); return -1; }
    }
}

/// <summary>Atalhos globais (RegisterHotKey na janela do hub). Texto no formato "Ctrl+Alt+L".</summary>
public sealed class AtalhosGlobais
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanEx(char c, IntPtr hkl);
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, IntPtr[]? l);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint c, uint t);
    const int WM_HOTKEY = 0x0312;
    readonly IntPtr _h;
    readonly Dictionary<int, Action> _acoes = [];
    readonly Dictionary<int, string> _nomes = [];
    public event Action? TecladoMudou;
    int _prox = 1;

    public AtalhosGlobais(HwndSource fonte)
    {
        _h = fonte.Handle;
        fonte.AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool tratado) =>
        {
            if (msg == 0x0051 /* WM_INPUTLANGCHANGE */) { Log.Escrever("atalho", "o teclado mudou: refaço os atalhos"); TecladoMudou?.Invoke(); }
            if (msg == WM_HOTKEY && _acoes.TryGetValue(wp.ToInt32(), out var a)) { tratado = true; Log.Escrever("atalho", $"recebido {_nomes.GetValueOrDefault(wp.ToInt32())}"); try { a(); } catch (Exception e) { Log.Escrever("atalho", $"{_nomes.GetValueOrDefault(wp.ToInt32())} falhou: {e}"); } }
            return IntPtr.Zero;
        });
    }

    public void Limpar() { foreach (var id in _acoes.Keys) UnregisterHotKey(_h, id); _acoes.Clear(); _nomes.Clear(); }

    /// <summary>false = tecla já usada por outro programa.</summary>
    public bool Registrar(string tecla, Action acao)
    {
        var algum = false;
        foreach (var (mod, vk) in Variantes(tecla))
        {
            var id = _prox++;
            if (!RegisterHotKey(_h, id, mod | 0x4000 /* sem repetir */, vk)) { Log.Escrever("atalho", $"não registrei {tecla} (vk 0x{vk:X2}): em uso"); continue; }
            _acoes[id] = acao; _nomes[id] = tecla; algum = true;
            Log.Escrever("atalho", $"registrado {tecla} (mod 0x{mod:X}, vk 0x{vk:X2})");
        }
        return algum;
    }

    /// <summary>A tecla no teclado (layout) que o FHub está usando agora — o mesmo que a captura usou.</summary>
    static IEnumerable<(uint mod, uint vk)> Variantes(string tecla)
    {
        if (Ler(tecla, out var mod, out var vk)) yield return (mod, vk);
    }

    public static bool Ler(string t, out uint mod, out uint vk)
    {
        mod = 0; vk = 0;
        if (string.IsNullOrWhiteSpace(t)) return false;
        foreach (var p in t.Split('+'))
        {
            switch (p.Trim())
            {
                case "Ctrl": mod |= 2; break;
                case "Alt": mod |= 1; break;
                case "Shift": mod |= 4; break;
                case "Win": mod |= 8; break;
                default:
                    var s = p.Trim();
                    if (s == "" && t.EndsWith("++")) s = "+";
                    if (s.Length == 1 && char.IsDigit(s[0])) s = "D" + s;
                    if (s.Length == 1 && !char.IsLetterOrDigit(s[0])) { var v = VkKeyScan(s[0]); if (v == -1) return false; vk = (uint)(v & 0xFF); break; }
                    if (!Enum.TryParse<Key>(s, true, out var k)) return false;
                    vk = (uint)KeyInterop.VirtualKeyFromKey(k); break;
            }
        }
        return vk != 0 && mod != 0;
    }

    /// <summary>Texto da tecla apertada ("Ctrl+Alt+L"), ou null se for só modificador.</summary>
    public static string? Texto(Key k, ModifierKeys m)
    {
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System) return null;
        var partes = new List<string>();
        if (m.HasFlag(ModifierKeys.Control)) partes.Add("Ctrl");
        if (m.HasFlag(ModifierKeys.Alt)) partes.Add("Alt");
        if (m.HasFlag(ModifierKeys.Shift)) partes.Add("Shift");
        if (m.HasFlag(ModifierKeys.Windows)) partes.Add("Win");
        var n = k.ToString();
        if (n.StartsWith("Oem") || n.StartsWith("Abnt")) { var ch = (char)(MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(k), 2) & 0xFFFF); if (ch > 32) n = ch.ToString(); }
        if (n.Length == 2 && n[0] == 'D' && char.IsDigit(n[1])) n = n[1..];
        if (n.StartsWith("NumPad")) n = "Num" + n[6..];
        partes.Add(n);
        return partes.Count > 1 ? string.Join("+", partes) : null;
    }
}

public static class Dwm
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    /// <summary>Cantos redondos do Win11 + barra escura.</summary>
    public static void Cantos(IntPtr h, bool escuro)
    {
        int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4);
        int e = escuro ? 1 : 0; DwmSetWindowAttribute(h, 20, ref e, 4);
    }
    public static bool WindowsClaro()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return (k?.GetValue("AppsUseLightTheme") as int?) == 1; }
        catch { return false; }
    }
}
