using System.IO;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using Windows.Storage.Streams;

namespace VentiladorArno;

/// <summary>Pacotes do ventilador Arno Ultra Silence Force (leitura do app 1.0.33, porte do protocolo.py).
/// Velocidade 0 desliga, 1 (mínima) a 3 (máxima); no fio é INVERTIDO (1 → 03, 3 → 01).</summary>
public static class Protocolo
{
    public static readonly Guid Servico = Guid.Parse("01000000-8000-1000-8000-111111111111");
    public static readonly Guid Status = Guid.Parse("02000000-8000-1000-8000-111111111111");
    public static readonly Guid Controle = Guid.Parse("03000000-8000-1000-8000-111111111111");
    public const string NomeContem = "FAN";
    static byte Codigo(int v) => v switch { 1 => 3, 2 => 2, 3 => 1, _ => 0 };
    static int DoFio(byte b) => b switch { 3 => 1, 2 => 2, 1 => 3, _ => 0 };
    public static byte[] Velocidade(int v) => [0x00, Codigo(v)];
    /// <summary>02 N + N × [min_lo, min_hi, VV, 00]. O timer é um programa de 1 passo.</summary>
    public static byte[] Programa(IEnumerable<(int vel, int min)> passos)
    {
        var l = passos.Take(255).ToList();
        var b = new List<byte> { 0x02, (byte)l.Count };
        foreach (var (v, m) in l) { var x = Math.Clamp(m, 0, 0xFFFF); b.AddRange([(byte)(x & 0xFF), (byte)(x >> 8), Codigo(v), 0]); }
        return [.. b];
    }
    public static (int vel, bool programa)? LerStatus(byte[] d)
    {
        if (d.Length <= 2) return null;
        var prog = d[1] != 0; var i = prog ? 7 : 2;
        return i < d.Length ? (DoFio(d[i]), prog) : null;
    }
}

/// <summary>Conversa BLE numa tarefa própria (porte do ble.py): reconecta direto pelo endereço salvo, senão procura o anúncio "FAN";
/// lê o status a cada 1 s; comandos seguidos viram UM (só o último importa); toda operação tem tempo limite;
/// "soltar" larga o ventilador para o app do celular.</summary>
public sealed class Conexao
{
    public enum Estado { Procurando, Conectando, Conectado, Solto, SemBluetooth }
    public string Endereco { get; private set; }
    public Estado Agora { get; private set; } = Estado.Procurando;
    public string? Dica { get; private set; }
    public (int vel, bool programa)? Status { get; private set; }
    public event Action? Mudou;
    readonly Action<string> _log;
    byte[]? _pedido; readonly object _trava = new();
    volatile bool _solto, _fim;
    readonly SemaphoreSlim _acordar = new(0);
    Task? _t;

    public Conexao(string endereco, Action<string> log) { Endereco = endereco.ToUpperInvariant(); _log = log; }
    public void Iniciar() => _t ??= Task.Run(Rodar);
    public bool Conectado => Agora == Estado.Conectado;
    public bool Enviar(byte[] d) { if (!Conectado) return false; lock (_trava) _pedido = d; Cutucar(); return true; }
    public void Soltar() { _solto = true; Cutucar(); }
    public void Retomar() { _solto = false; Cutucar(); }
    public void ProcurarAgora() => Cutucar();
    public void Esquecer() { Endereco = ""; Cutucar(); }
    /// <summary>Ao sair: manda o pedido pendente e solta o ventilador (o celular pode usar na hora).</summary>
    public void Encerrar() { _fim = true; Cutucar(); _t?.Wait(6000); }
    void Cutucar() { if (_acordar.CurrentCount == 0) _acordar.Release(); }
    Task Dormir(int ms) => _acordar.WaitAsync(ms);
    void Avisar() { try { Mudou?.Invoke(); } catch { } }
    void Mudar(Estado e) { if (e != Agora) { _log("estado: " + e); Agora = e; Avisar(); } }
    void DarDica(string? d) { if (d != Dica) { if (d != null) _log("dica: " + d); Dica = d; Avisar(); } }

    async Task Rodar()
    {
        long semVerDesde = Environment.TickCount64, diretoEm = 0; var recusas = 0;
        while (!_fim)
        {
            try
            {
                if (_solto) { Mudar(Estado.Solto); DarDica(null); await Dormir(3_600_000); semVerDesde = Environment.TickCount64; diretoEm = 0; continue; }
                // o VentiladorArno antigo aberto segura o ventilador (ele aceita uma conexão por vez): espera ele fechar
                if (FHub.Antigo.Aberto("VentiladorArno")) { Mudar(Estado.Procurando); DarDica("antigo"); await Dormir(3000); continue; }
                if (Dica == "antigo") DarDica(null);
                var radio = (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
                if (radio == null) { Mudar(Estado.SemBluetooth); DarDica("bt_ausente"); await Dormir(6000); continue; }
                if (radio.State != RadioState.On) { Mudar(Estado.SemBluetooth); DarDica("bt_desligado"); await Dormir(3000); continue; }
                ulong? alvo = null;
                if (Endereco != "" && Environment.TickCount64 - diretoEm > 30_000) { diretoEm = Environment.TickCount64; alvo = Mac(Endereco); }
                else
                {
                    Mudar(Estado.Procurando);
                    alvo = await ProcurarAnuncio(10_000);
                    if (_fim || _solto) continue;
                    if (alvo == null) { if (Environment.TickCount64 - semVerDesde > 20_000) DarDica("nao_achado"); await Dormir(3000); continue; }
                    semVerDesde = Environment.TickCount64;
                    if (Dica is "nao_achado" or "bt_desligado" or "bt_ausente") DarDica(null);
                }
                Mudar(Estado.Conectando);
                var r = await Sessao(alvo!.Value);
                if (r == "conectou") { recusas = 0; diretoEm = 0; if (!_fim && !_solto) DarDica("caiu"); }
                else if (r == "errado") DarDica("aparelho_errado");
                else if (++recusas >= 2) DarDica("recusou");
                if (!_fim && !_solto) { Mudar(Estado.Procurando); await Dormir(r == "conectou" ? 1000 : 3000); }
            }
            catch (Exception e) { _log("BLE: " + e.Message); Mudar(Estado.Procurando); await Dormir(3000); }
        }
    }

    async Task<ulong?> ProcurarAnuncio(int ms)
    {
        var achou = new TaskCompletionSource<ulong?>();
        var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        var alvo = Endereco != "" ? Mac(Endereco) : (ulong?)null;
        w.Received += (_, a) => { if ((alvo != null && a.BluetoothAddress == alvo) || (a.Advertisement.LocalName ?? "").Contains(Protocolo.NomeContem)) achou.TrySetResult(a.BluetoothAddress); };
        w.Start();
        try { var acordou = Dormir(ms); var t = await Task.WhenAny(achou.Task, acordou); return achou.Task.IsCompleted ? achou.Task.Result : null; }
        finally { w.Stop(); }
    }

    async Task<string> Sessao(ulong endereco)
    {
        using var cts = new CancellationTokenSource(10_000);
        BluetoothLEDevice? dev = null; GattSession? ses = null;
        try
        {
            dev = await BluetoothLEDevice.FromBluetoothAddressAsync(endereco).AsTask(cts.Token);
            if (dev == null) return "falhou";
            ses = await GattSession.FromDeviceIdAsync(dev.BluetoothDeviceId).AsTask(cts.Token);
            ses.MaintainConnection = true;
            var sv = await dev.GetGattServicesForUuidAsync(Protocolo.Servico, BluetoothCacheMode.Uncached).AsTask(cts.Token);
            if (sv.Status != GattCommunicationStatus.Success) { _log("serviços: " + sv.Status); return "falhou"; }
            if (sv.Services.Count == 0) return "errado";
            var s = sv.Services[0];
            var cc = await s.GetCharacteristicsForUuidAsync(Protocolo.Controle, BluetoothCacheMode.Uncached).AsTask(cts.Token);
            var cs = await s.GetCharacteristicsForUuidAsync(Protocolo.Status, BluetoothCacheMode.Uncached).AsTask(cts.Token);
            if (cc.Characteristics.Count == 0 || cs.Characteristics.Count == 0) return "errado";
            var ctl = cc.Characteristics[0]; var st = cs.Characteristics[0];
            var comResposta = ctl.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write);
            Endereco = endereco.ToString("X12"); Endereco = string.Join(":", Enumerable.Range(0, 6).Select(i => Endereco.Substring(i * 2, 2)));
            lock (_trava) _pedido = null;
            Mudar(Estado.Conectado); DarDica(null);
            var falhas = 0; long proxLeitura = 0;
            while (!_fim && !_solto && dev.ConnectionStatus == BluetoothConnectionStatus.Connected)
            {
                byte[]? d; lock (_trava) { d = _pedido; _pedido = null; }
                try
                {
                    if (d != null)
                    {
                        _log("escreve " + Convert.ToHexString(d));
                        await Escrever(ctl, d, comResposta);
                        await Task.Delay(120); proxLeitura = 0;
                    }
                    if (Environment.TickCount64 >= proxLeitura)
                    {
                        var rr = await st.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(new CancellationTokenSource(5000).Token);
                        if (rr.Status != GattCommunicationStatus.Success) throw new IOException("leitura " + rr.Status);
                        var cru = Ler(rr.Value);
                        if (Protocolo.LerStatus(cru) is { } x) { Status = x; Avisar(); }
                        proxLeitura = Environment.TickCount64 + 1000;
                    }
                    falhas = 0;
                }
                catch (Exception e) { if (++falhas >= 3) break; _log($"operação falhou ({falhas}/3): {e.Message}"); proxLeitura = Environment.TickCount64 + 500; }
                bool tem; lock (_trava) tem = _pedido != null;
                if (!tem) await Dormir((int)Math.Max(20, proxLeitura - Environment.TickCount64));
            }
            byte[]? fimD; lock (_trava) { fimD = _pedido; _pedido = null; }
            if (fimD != null && _fim && dev.ConnectionStatus == BluetoothConnectionStatus.Connected) { try { await Escrever(ctl, fimD, comResposta); } catch (Exception e) { _log("pedido de saída não foi: " + e.Message); } }
            return "conectou";
        }
        catch (Exception e) { _log("conexão: " + e.Message); return "falhou"; }
        finally
        {
            // disconnect explícito: o ventilador fica livre na hora
            try { if (ses != null) { ses.MaintainConnection = false; ses.Dispose(); } } catch { }
            try { dev?.Dispose(); } catch { }
            GC.Collect();
        }
    }

    static async Task Escrever(GattCharacteristic c, byte[] d, bool resp)
    {
        var w = new DataWriter(); w.WriteBytes(d);
        var r = await c.WriteValueWithResultAsync(w.DetachBuffer(), resp ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse).AsTask(new CancellationTokenSource(5000).Token);
        if (r.Status != GattCommunicationStatus.Success) throw new IOException("escrita " + r.Status);
    }
    static byte[] Ler(IBuffer b) { var r = DataReader.FromBuffer(b); var x = new byte[b.Length]; r.ReadBytes(x); return x; }
    static ulong Mac(string m) => Convert.ToUInt64(m.Replace(":", ""), 16);
}
