using System.Diagnostics;

namespace FHub;

/// <summary>O programa avulso antigo (que o FHub substitui) aberto segura o aparelho (Bluetooth/USB).
/// O programa do FHub avisa e oferece fechar — só quando ele clica.</summary>
public static class Antigo
{
    public static bool Aberto(string processo) { try { return Process.GetProcessesByName(processo).Length > 0; } catch { return false; } }

    /// <summary>Pede para fechar (sai pelo caminho normal); à força só se não atender em 4 s.</summary>
    public static Task Fechar(string processo) => Task.Run(() =>
    {
        foreach (var p in Process.GetProcessesByName(processo))
        {
            try
            {
                p.CloseMainWindow();
                if (!p.WaitForExit(4000)) { p.Kill(); p.WaitForExit(2000); }
            }
            catch { }
        }
    });
}
