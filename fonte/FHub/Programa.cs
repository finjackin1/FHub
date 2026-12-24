using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace FHub.App;

/// <summary>Entrada. Uso: FHub.exe [--minimizado] | --sair (fecha o que está aberto, pelo caminho normal) | --teste | --foto &lt;pasta&gt; [--tam min] [--tema claro].</summary>
public static class Programa
{
    public static Nucleo? N { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        bool teste = args.Contains("--teste"), foto = args.Contains("--foto");
        string? Arg(string n) { var i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        Mutex? unico = null; EventWaitHandle? mostrar = null, sair = null;
        if (!teste && !foto)
        {
            unico = new Mutex(true, @"Local\FHub-unico", out var novo);
            if (!novo)
            {
                try { EventWaitHandle.OpenExisting(args.Contains("--sair") ? @"Local\FHub-sair" : @"Local\FHub-mostrar").Set(); } catch { }
                return 0;
            }
            if (args.Contains("--sair")) return 0;
            mostrar = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FHub-mostrar");
            sair = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FHub-sair");
        }

        Log.Escrever("hub", $"abriu {Versao.Hub} {string.Join(' ', args)}");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log.Escrever("erro", e.Exception.ToString()); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Escrever("erro", e.ExceptionObject?.ToString() ?? "?");

        Config.SomenteLeitura = teste || foto;
        var n = N = new Nucleo(teste || foto);
        if (Arg("--tam") is { } tam) n.Cfg.Tamanho = tam;
        if (Arg("--tema") is { } tema) n.Cfg.Tema = tema == "claro" ? "Claro" : "Escuro";
        AplicarTema(n.Cfg);
        var codigo = 0;
        app.Startup += (_, _) =>
        {
            try
            {
                n.Iniciar(args.Contains("--minimizado") || teste || foto);
                if (teste || foto) { codigo = Autoteste(n, foto ? Arg("--foto") : null); app.Shutdown(codigo); return; }
                if (mostrar != null)
                {
                    var t = new Thread(() => { while (mostrar.WaitOne()) app.Dispatcher.BeginInvoke(() => n.Janela?.Mostrar()); }) { IsBackground = true };
                    t.Start();
                    new Thread(() => { if (sair!.WaitOne()) app.Dispatcher.BeginInvoke(() => n.Sair()); }) { IsBackground = true }.Start();
                }
            }
            catch (Exception e) { Log.Escrever("erro", "início: " + e); codigo = 2; app.Shutdown(2); }
        };
        app.Run();
        GC.KeepAlive(unico);
        return codigo;
    }

    public static void AplicarTema(Config c)
    {
        var claro = c.Tema == "Claro" || (c.Tema == "Seguir o Windows" && Dwm.WindowsClaro());
        Tema.Aplicar(Application.Current.Resources, claro);
    }

    /// <summary>Autoteste: monta cada aba fora da tela, confere e (com --foto) salva PNG. Resultado em relatorios\autoteste.txt.</summary>
    static int Autoteste(Nucleo n, string? pastaFoto)
    {
        var r = new List<string>(); var ok = true;
        var j = n.Janela!;
        j.ShowActivated = false; j.ShowInTaskbar = false; j.Left = -30000; j.Top = -30000;
        j.Show();
        foreach (var e in n.Entradas) r.Add(e.Programa != null ? $"ok   {Path.GetFileName(e.Arquivo)} → {e.Programa.Nome} {e.Programa.Versao}" : $"ERRO {Path.GetFileName(e.Arquivo)}: {e.Erro}");
        foreach (var id in n.Ordem.ToList())
        {
            try
            {
                n.Ir(id);
                j.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                if (pastaFoto != null) { Directory.CreateDirectory(pastaFoto); j.Foto(Path.Combine(pastaFoto, $"{id}.png")); }
                if (j.ErrosPagina.TryGetValue(id, out var ep)) { ok = false; r.Add($"ERRO aba {id}: {ep}"); } else r.Add($"ok   aba {id}");
            }
            catch (Exception e) { ok = false; r.Add($"ERRO aba {id}: {e.Message}"); }
        }
        File.WriteAllLines(Path.Combine(Pastas.Relatorios, "autoteste.txt"), r.Prepend($"FHub {Versao.Hub} autoteste {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {(ok ? "PASSOU" : "FALHOU")}"));
        j.Hide();
        return ok ? 0 : 1;
    }
}
