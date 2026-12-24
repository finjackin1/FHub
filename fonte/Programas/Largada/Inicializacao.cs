using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Largada;

/// <summary>A inicialização do Windows lida e mexida (porte de registro.py, aprovacao.py, consolidado.py, tarefas.py, migracao.py).
/// Fila LENTA = HKCU\...\Run (o Explorer espera a área de trabalho e abre um por vez). Caminho RÁPIDO = tarefa de logon
/// "Largada - Nome" no Agendador (abre junto com o logon). Ligado/desligado mora em StartupApproved\Run (12 bytes: 02 = ligado,
/// 03 + FILETIME = desligado), o mesmo do Gerenciador de Tarefas. Desliga, nunca apaga: é reversível.</summary>
public static class Inicializacao
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Aprovado = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string Prefixo = "Largada - ";
    static readonly string[] Atualizador = ["update.exe", "-silent", "launch-background-mode", "uplay_silent"];

    public enum Tipo { Lento, Rapido, Duplicado, DesligadoFora, Adicionado }
    public sealed record Item(string Nome, string Comando, Tipo Estado, bool GanhoPouco);
    public sealed record Quadro(List<Item> Lista, List<string> Fora, string ErroAgendador);

    public static Quadro Ler()
    {
        var run = new Dictionary<string, string>();
        using (var k = Registry.CurrentUser.OpenSubKey(Run)) if (k != null) foreach (var n in k.GetValueNames()) run[n] = k.GetValue(n)?.ToString() ?? "";
        var apr = new Dictionary<string, byte[]>();
        using (var k = Registry.CurrentUser.OpenSubKey(Aprovado)) if (k != null) foreach (var n in k.GetValueNames()) if (k.GetValue(n) is byte[] b) apr[n] = b;
        var (tarefas, erro) = TarefasDeLogon();
        var migrados = tarefas.Where(t => t.nome.StartsWith(Prefixo)).Select(t => t.nome[Prefixo.Length..]).ToHashSet();
        var lista = new List<Item>();
        foreach (var (nome, cmd) in run.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
        {
            var ligado = !apr.TryGetValue(nome, out var b) || b.Length == 0 || b[0] % 2 == 0;
            var tem = migrados.Contains(nome);
            var e = ligado && tem ? Tipo.Duplicado : ligado ? Tipo.Lento : tem ? Tipo.Rapido : Tipo.DesligadoFora;
            lista.Add(new(nome, cmd, e, Atualizador.Any(p => cmd.Contains(p, StringComparison.OrdinalIgnoreCase))));
        }
        foreach (var t in tarefas.Where(t => t.nome.StartsWith(Prefixo) && !run.ContainsKey(t.nome[Prefixo.Length..])).OrderBy(t => t.nome))
            lista.Add(new(t.nome[Prefixo.Length..], t.cmd, Tipo.Adicionado, false));
        return new(lista, [.. tarefas.Where(t => !t.nome.StartsWith(Prefixo)).Select(t => t.nome).OrderBy(x => x)], erro);
    }

    /// <summary>Tarefas da RAIZ do Agendador que têm gatilho de logon (COM Schedule.Service, só leitura).</summary>
    static (List<(string nome, string cmd)>, string) TarefasDeLogon()
    {
        var l = new List<(string, string)>();
        try
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
            s.Connect();
            dynamic pasta = s.GetFolder("\\");
            foreach (dynamic t in pasta.GetTasks(1))
            {
                var logon = false;
                foreach (dynamic g in t.Definition.Triggers) if ((int)g.Type == 9) logon = true;
                if (!logon) continue;
                var cmd = "";
                foreach (dynamic a in t.Definition.Actions) { if ((int)a.Type == 0) { cmd = $"{a.Path} {a.Arguments}".Trim(); break; } }
                l.Add(((string)t.Name, cmd));
            }
            return (l, "");
        }
        catch (Exception e) { return (l, e.Message); }
    }
    public static bool TarefaExiste(string nome)
    {
        try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!; s.Connect(); s.GetFolder("\\").GetTask(Prefixo + nome); return true; }
        catch { return false; }
    }

    /// <summary>Liga/desliga a entrada antiga (HKCU, sem administrador).</summary>
    public static bool Definir(string nome, bool ligado)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Aprovado);
            var v = new byte[12]; v[0] = (byte)(ligado ? 2 : 3);
            if (!ligado) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(v, 4);
            k.SetValue(nome, v, RegistryValueKind.Binary);
            return true;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------ o lote elevado (uma janela de administrador)
    static string Usuario => $"{Environment.UserDomainName}\\{Environment.UserName}";
    static string Escapar(string c) => c.Replace("\"", "\\\"");
    public static string LinhaCriar(string nome, string cmd) => $"schtasks /Create /TN \"{Prefixo}{nome}\" /TR \"{Escapar(cmd)}\" /SC ONLOGON /RU \"{Usuario}\" /IT /F";
    public static string LinhaRemover(string nome) => $"schtasks /Delete /TN \"{Prefixo}{nome}\" /F";

    /// <summary>Roda as linhas num .bat elevado (fica em dados\largada\ para rodar à mão se precisar) e espera o FIM. (ok, motivo, saída)</summary>
    public static (bool ok, string motivo, string saida) Elevado(string pasta, string titulo, IEnumerable<string> linhas)
    {
        var bat = Path.Combine(pasta, "executar.bat"); var said = Path.Combine(pasta, "executar-saida.txt");
        var c = new StringBuilder();
        c.AppendLine("@echo off").AppendLine("chcp 65001 > nul").AppendLine($"REM {titulo}").AppendLine("REM Gerado pelo FHub (Largada). Pode rodar à mão: botão direito -> Executar como administrador.");
        c.AppendLine($"set SAIDA={said}").AppendLine($"> \"%SAIDA%\" echo LARGADA -- {titulo}");
        var i = 0;
        foreach (var l in linhas) { i++; c.AppendLine("> nul echo.").AppendLine($">> \"%SAIDA%\" echo --- comando {i} ---").AppendLine($"{l.Replace("%", "%%")} >> \"%SAIDA%\" 2>&1").AppendLine(">> \"%SAIDA%\" echo CODIGO=%ERRORLEVEL%"); }
        c.AppendLine(">> \"%SAIDA%\" echo FIM");
        File.WriteAllText(bat, c.ToString().Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"), new UTF8Encoding(false));
        try { File.Delete(said); } catch { }
        try { Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = pasta }); }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return (false, "a confirmação de administrador foi recusada", ""); }
        catch (Exception e) { return (false, e.Message, ""); }
        var fim = DateTime.Now.AddSeconds(120);
        while (DateTime.Now < fim)
        {
            try { if (File.Exists(said)) { var t = File.ReadAllText(said); if (t.Contains("FIM")) return (true, "", t); } } catch { }
            Thread.Sleep(400);
        }
        return (false, "passou de 120 s sem terminar", "");
    }

    public sealed record Resultado(bool Rodou, string Motivo, List<string> Feitos, List<string> Falhas, List<string> Duplicados);

    /// <summary>Acelerar: cria as tarefas (admin 1 vez) → CONFERE no Agendador → só então desliga as entradas antigas confirmadas.</summary>
    public static Resultado Migrar(string pasta, Dictionary<string, string> sel)
    {
        var (ok, motivo, _) = Elevado(pasta, "acelerar", sel.Select(x => LinhaCriar(x.Key, x.Value)));
        if (!ok) return new(false, motivo, [], [.. sel.Keys], []);
        var feitos = new List<string>(); var falhas = new List<string>(); var dup = new List<string>();
        foreach (var n in sel.Keys)
        {
            if (!TarefaExiste(n)) { falhas.Add(n); continue; }
            if (Definir(n, false)) feitos.Add(n); else dup.Add(n);
        }
        return new(true, "", feitos, falhas, dup);
    }
    /// <summary>Desfazer: religa a entrada antiga PRIMEIRO (pior caso = abrir duas vezes, nunca nenhuma), depois remove a tarefa.</summary>
    public static Resultado Desfazer(string pasta, List<string> nomes, HashSet<string> semEntrada)
    {
        var falhas = new List<string>(); var religados = new List<string>();
        foreach (var n in nomes) { if (semEntrada.Contains(n)) continue; if (Definir(n, true)) religados.Add(n); else falhas.Add(n); }
        var remover = nomes.Where(n => semEntrada.Contains(n) || religados.Contains(n)).ToList();
        if (remover.Count == 0) return new(true, "", [], falhas, []);
        var (ok, motivo, _) = Elevado(pasta, "desfazer", remover.Select(LinhaRemover));
        if (!ok) return new(false, motivo, [], [.. falhas, .. remover], religados);
        var feitos = new List<string>(); var dup = new List<string>();
        foreach (var n in remover) { if (TarefaExiste(n)) { falhas.Add(n); if (religados.Contains(n)) dup.Add(n); } else feitos.Add(n); }
        return new(true, "", feitos, falhas, dup);
    }
    public static Resultado Adicionar(string pasta, string nome, string cmd)
    {
        var (ok, motivo, _) = Elevado(pasta, "adicionar programa", [LinhaCriar(nome, cmd)]);
        return ok && TarefaExiste(nome) ? new(true, "", [nome], [], []) : new(ok, ok ? "a tarefa não apareceu no Agendador" : motivo, [], [nome], []);
    }

    public static string ValidarNome(string nome, IEnumerable<string> existentes)
    {
        nome = nome.Trim();
        if (nome == "") return "Dê um nome ao programa.";
        if (nome.Length > 60) return "Nome longo demais (máximo 60 letras).";
        var ruins = nome.Where(c => "\\/:*?\"<>|".Contains(c)).Distinct().ToList();
        if (ruins.Count > 0) return "O nome não pode ter " + string.Join(" ", ruins);
        if (existentes.Any(e => e.Equals(nome, StringComparison.OrdinalIgnoreCase))) return "Já existe um programa com esse nome na lista.";
        return "";
    }
}
