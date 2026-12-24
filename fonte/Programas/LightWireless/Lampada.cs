using System.Collections.Concurrent;
using System.Text.Json;

namespace LightWireless;

/// <summary>A lâmpada vista pela tela. Toda a rede mora numa thread: a tela só enfileira e volta na hora
/// (mesma regra do LightWireless em Python). Comandos seguidos viram um só (vale o último valor de cada DP).
/// A conexão fica aberta: a lâmpada avisa sozinha o que muda por fora (app do celular, interruptor).</summary>
public sealed class Lampada
{
    public const string DpLigado = "20", DpModo = "21", DpBrilho = "22", DpTemp = "23", DpCor = "24", DpTempoReal = "28";
    public enum Conexao { Parado, Procurando, Conectada, SemLampada, Erro }

    readonly Config _cfg;
    readonly Action<string> _log;
    readonly BlockingCollection<(string acao, object? valor)> _fila = new();
    Thread? _t;
    volatile bool _parar;
    readonly AutoResetEvent _acordar = new(false);
    TuyaSessao? _s;
    readonly object _trava = new();
    Dictionary<string, JsonElement> _dps = [];

    public Conexao Estado { get; private set; } = Conexao.Parado;
    public string Detalhe { get; private set; } = "";
    public string Ip => _s?.Ip ?? _cfg.Ip;
    /// <summary>Saem da thread da rede: quem ouve leva para a tela.</summary>
    public event Action? Mudou;

    public Lampada(Config cfg, Action<string> log) { _cfg = cfg; _log = log; }

    // ------------------------------------------------------------ estado lido
    public Dictionary<string, JsonElement> Dps { get { lock (_trava) return new(_dps); } }
    public bool Ligada => Dps.TryGetValue(DpLigado, out var v) && v.ValueKind == JsonValueKind.True;
    public string Modo => Dps.TryGetValue(DpModo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "white";
    public int Brilho => Dps.TryGetValue(DpBrilho, out var v) && v.TryGetInt32(out var i) ? i : _cfg.Brilho;
    public int Temperatura => Dps.TryGetValue(DpTemp, out var v) && v.TryGetInt32(out var i) ? i : _cfg.UltimaTemperatura;
    public (int h, int s, int v)? Cor => Dps.TryGetValue(DpCor, out var v) && v.ValueKind == JsonValueKind.String ? DeCor(v.GetString()!) : null;

    public static string ParaCor(int h, int s, int v) => $"{((h % 360) + 360) % 360:x4}{Math.Clamp(s, 0, 1000):x4}{Math.Clamp(v, 10, 1000):x4}";
    public static (int, int, int)? DeCor(string t)
    {
        try { return (Convert.ToInt32(t[..4], 16), Convert.ToInt32(t[4..8], 16), Convert.ToInt32(t[8..12], 16)); } catch { return null; }
    }

    // ------------------------------------------------------------ o que a tela chama (só enfileira)
    public void Iniciar()
    {
        if (_t is { IsAlive: true }) return;
        _parar = false;
        _t = new Thread(Rodar) { IsBackground = true, Name = "lampada" };
        _t.Start();
    }
    public void Reconectar() { _acordar.Set(); Iniciar(); }
    public void Encerrar(int esperaMs = 2000) { _parar = true; _acordar.Set(); _fila.Add(("sair", null)); _t?.Join(esperaMs); }
    public void Ligar(bool v) => _fila.Add(("definir", new Dictionary<string, object> { [DpLigado] = v }));
    public void Alternar() => _fila.Add(("alternar", null));
    public void Definir(Dictionary<string, object> dps) => _fila.Add(("definir", dps));
    public void TempoReal(string dado) => _fila.Add(("tempo_real", dado));
    public void Atualizar() => _fila.Add(("atualizar", null));

    /// <summary>Manda e ESPERA (desligamento do PC: o processo pode morrer logo depois).</summary>
    public bool ExecutarAgora(Dictionary<string, object> dps, int esperaMs = 3000)
    {
        if (Estado != Conexao.Conectada) return false;
        var feito = new ManualResetEventSlim();
        _fila.Add(("agora", (dps, feito)));
        return feito.Wait(esperaMs);
    }

    void Avisar() { try { Mudou?.Invoke(); } catch (Exception e) { _log("aviso: " + e.Message); } }
    void MudouConexao(Conexao c, string d = "")
    {
        if (c == Estado && d == Detalhe) return;
        if (c != Estado) _log($"conexão: {c}{(d != "" ? $" ({d})" : "")}");
        Estado = c; Detalhe = d; Avisar();
    }
    void Juntar(Dictionary<string, JsonElement> novos)
    {
        bool mudou;
        lock (_trava)
        {
            mudou = novos.Any(kv => !_dps.TryGetValue(kv.Key, out var v) || v.GetRawText() != kv.Value.GetRawText());
            foreach (var (k, v) in novos) _dps[k] = v;
        }
        if (mudou) Avisar();
    }

    /// <summary>Como a lâmpada não responde, o estado local é o que o PC mandou por último.</summary>
    void Lembrar(Dictionary<string, object> dps)
        => Juntar(dps.ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value)));

    // ------------------------------------------------------------ a thread
    void Rodar()
    {
        while (!_parar)
        {
            if (!_cfg.Completo) { MudouConexao(Conexao.SemLampada, "nenhuma lâmpada configurada"); _acordar.WaitOne(); continue; }
            if (_s == null && !Conectar()) { _acordar.WaitOne(5000); continue; }
            var sondar = Environment.TickCount64 + 15000; long efeitoAte = 0;
            try
            {
                while (!_parar && _s != null)
                {
                    if (_fila.TryTake(out var p, 1000)) // pedido novo acorda na hora; sem pedido, só a cada 1 s esvazia o canal e vê o coração
                    {
                        var pedidos = new List<(string acao, object? valor)> { p };
                        while (_fila.TryTake(out var mais)) pedidos.Add(mais);
                        // definir seguidos viram um; tempo_real só o último
                        var juntos = new List<(string acao, object? valor)>();
                        foreach (var x in pedidos)
                        {
                            if (x.acao == "definir" && juntos.Count > 0 && juntos[^1].acao == "definir")
                            {
                                var m = new Dictionary<string, object>((Dictionary<string, object>)juntos[^1].valor!);
                                foreach (var kv in (Dictionary<string, object>)x.valor!) m[kv.Key] = kv.Value;
                                juntos[^1] = ("definir", m);
                            }
                            else juntos.Add(x);
                        }
                        var ultimoTr = juntos.FindLastIndex(x => x.acao == "tempo_real");
                        for (int i = 0; i < juntos.Count; i++)
                        {
                            var (acao, valor) = juntos[i];
                            if (acao == "sair") { _parar = true; break; }
                            if (acao == "tempo_real" && i != ultimoTr) continue;
                            switch (acao)
                            {
                                case "atualizar": break;   // não lê mais a lâmpada
                                case "alternar": { var d = new Dictionary<string, object> { [DpLigado] = !Ligada }; _s.MandarDps(d); Lembrar(d); break; }
                                case "tempo_real": _s.MandarDps(new Dictionary<string, object> { [DpTempoReal] = (string)valor! }); efeitoAte = Environment.TickCount64 + 1500; break;
                                case "definir": { var d = (Dictionary<string, object>)valor!; _s.MandarDps(d); Lembrar(d); break; }
                                case "agora":
                                    var (dps, feito) = ((Dictionary<string, object>, ManualResetEventSlim))valor!;
                                    try { _s.MandarDps(dps); Lembrar(dps); Thread.Sleep(150); } finally { feito.Set(); }
                                    break;
                            }
                        }
                        sondar = Environment.TickCount64 + 15000;
                        continue;
                    }
                    // só o PC fala: o que a lâmpada devolver é descartado (só esvazia o canal)
                    _s.Descartar();
                    var agora = Environment.TickCount64;
                    if (agora >= sondar) { _s.BaterCoracao(); sondar = agora + 8000; }   // só mantém a conexão viva
                }
            }
            catch (Exception e) { Perdeu(e.Message); }
        }
        _s?.Dispose(); _s = null;
        MudouConexao(Conexao.Parado);
    }

    bool Conectar()
    {
        if (_cfg.Ip != "")
        {
            MudouConexao(Conexao.Procurando, "tentando " + _cfg.Ip);
            if (Abrir(_cfg.Ip, 2000)) return true;
            _log($"a lâmpada não respondeu em {_cfg.Ip}; procurando na rede");
        }
        MudouConexao(Conexao.Procurando, "procurando na rede");
        var achado = Descoberta.Procurar(6000, _cfg.Id).FirstOrDefault();
        if (achado == null) { MudouConexao(Conexao.Erro, "lâmpada não encontrada na rede"); return false; }
        if (Abrir(achado.Ip, 5000) || Abrir(achado.Ip, 5000)) { _cfg.LembrarIp(achado.Ip); return true; }
        MudouConexao(Conexao.Erro, "não consegui falar com a lâmpada");
        return false;
    }

    bool Abrir(string ip, int espera)
    {
        try
        {
            var s = TuyaSessao.Abrir(ip, _cfg.Chave, espera);
            s.PedirEstado();
            var fim = Environment.TickCount64 + espera;
            while (Environment.TickCount64 < fim)
            {
                var m = s.Receber((int)Math.Max(1, fim - Environment.TickCount64));
                if (m == null) break;
                if (TuyaSessao.Dps(m.Value) is { Count: > 0 } d)
                {
                    lock (_trava) _dps = d;
                    _s = s;
                    MudouConexao(Conexao.Conectada, ip);
                    Avisar();
                    return true;
                }
            }
            s.Dispose();
        }
        catch (Exception e) { _log($"não abri em {ip}: {e.Message}"); }
        return false;
    }

    void Perdeu(string motivo)
    {
        _log("conexão perdida: " + motivo);
        _s?.Dispose(); _s = null;
        MudouConexao(Conexao.Erro, motivo);
    }
}
