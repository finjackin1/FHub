using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LightWireless;

/// <summary>Protocolo local Tuya 3.5 (o mesmo do tinytuya, reescrito): quadro 0x6699 com AES-GCM, chave de sessão negociada
/// em 3 passos, comandos 0x10 (ler) e 0x0d (mandar). Referência: tinytuya core/XenonDevice.py e message_helper.py.</summary>
public sealed class TuyaSessao : IDisposable
{
    public const int Porta = 6668;
    const uint Prefixo = 0x00006699, Sufixo = 0x00009966;
    public const uint NegInicio = 3, NegResp = 4, NegFim = 5, Batida = 9, Mandar = 0x0d, Ler = 0x10;
    static readonly byte[] Cabecalho35 = [.. "3.5"u8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    readonly TcpClient _tcp;
    readonly NetworkStream _s;
    readonly byte[] _chaveReal;
    byte[] _chave;
    uint _seq = 1;
    readonly List<byte> _buf = [];

    public string Ip { get; }

    TuyaSessao(string ip, TcpClient tcp, byte[] chave)
    {
        Ip = ip; _tcp = tcp; _s = tcp.GetStream(); _chaveReal = chave; _chave = chave;
    }

    /// <summary>Conecta e negocia. Lança exceção se não der (tempo, chave errada).</summary>
    public static TuyaSessao Abrir(string ip, string chave, int esperaMs)
    {
        var k = Encoding.ASCII.GetBytes(chave);
        if (k.Length != 16) throw new InvalidOperationException("a chave da lâmpada tem que ter 16 caracteres");
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            if (!tcp.ConnectAsync(ip, Porta).Wait(esperaMs)) throw new TimeoutException("a lâmpada não respondeu em " + ip);
            var s = new TuyaSessao(ip, tcp, k);
            s.Negociar(esperaMs);
            return s;
        }
        catch { tcp.Dispose(); throw; }
    }

    void Negociar(int esperaMs)
    {
        var local = RandomNumberGenerator.GetBytes(16);
        Enviar(NegInicio, local);
        var r = Receber(esperaMs) ?? throw new TimeoutException("a lâmpada não respondeu à chave");
        if (r.Cmd != NegResp || r.Dados.Length < 48) throw new InvalidOperationException("resposta errada na troca de chave (chave da lâmpada errada?)");
        var remoto = r.Dados[..16];
        if (!HMACSHA256.HashData(_chaveReal, local).AsSpan().SequenceEqual(r.Dados.AsSpan(16, 32)))
            throw new InvalidOperationException("a lâmpada não reconheceu a chave (chave errada)");
        Enviar(NegFim, HMACSHA256.HashData(_chaveReal, remoto));
        var x = new byte[16];
        for (int i = 0; i < 16; i++) x[i] = (byte)(local[i] ^ remoto[i]);
        using var g = new AesGcm(_chaveReal, 16);
        var ct = new byte[16]; var tag = new byte[16];
        g.Encrypt(local.AsSpan(0, 12), x, ct, tag);
        _chave = ct;
    }

    // ------------------------------------------------------------ quadros
    public static byte[] Empacotar(uint seq, uint cmd, byte[] dados, byte[] chave)
    {
        var q = new byte[18 + 12 + dados.Length + 16 + 4];
        BinaryPrimitives.WriteUInt32BigEndian(q.AsSpan(0), Prefixo);
        BinaryPrimitives.WriteUInt16BigEndian(q.AsSpan(4), 0);
        BinaryPrimitives.WriteUInt32BigEndian(q.AsSpan(6), seq);
        BinaryPrimitives.WriteUInt32BigEndian(q.AsSpan(10), cmd);
        BinaryPrimitives.WriteUInt32BigEndian(q.AsSpan(14), (uint)(12 + dados.Length + 16));
        var iv = RandomNumberGenerator.GetBytes(12);
        iv.CopyTo(q, 18);
        using var g = new AesGcm(chave, 16);
        g.Encrypt(iv, dados, q.AsSpan(30, dados.Length), q.AsSpan(30 + dados.Length, 16), q.AsSpan(4, 14));
        BinaryPrimitives.WriteUInt32BigEndian(q.AsSpan(q.Length - 4), Sufixo);
        return q;
    }

    public readonly record struct Mensagem(uint Cmd, uint Retorno, byte[] Dados);

    /// <summary>Abre um quadro 0x6699 completo (cabeçalho até o sufixo). semRetorno: null = adivinha (UDP).</summary>
    public static Mensagem? Abrir6699(ReadOnlySpan<byte> q, byte[] chave, bool? semRetorno = false)
    {
        if (q.Length < 18 + 12 + 16 + 4 || BinaryPrimitives.ReadUInt32BigEndian(q) != Prefixo) return null;
        var cmd = BinaryPrimitives.ReadUInt32BigEndian(q[10..]);
        var len = (int)BinaryPrimitives.ReadUInt32BigEndian(q[14..]);
        if (q.Length < 18 + len + 4 || len < 28) return null;
        var iv = q.Slice(18, 12);
        var ct = q.Slice(30, len - 28);
        var tag = q.Slice(18 + len - 16, 16);
        var pt = new byte[ct.Length];
        try { using var g = new AesGcm(chave, 16); g.Decrypt(iv, ct, tag, pt, q.Slice(4, 14)); }
        catch (CryptographicException) { return null; }
        uint ret = 0; var dados = pt;
        var tirar = semRetorno == false || (semRetorno == null && pt.Length > 4 && pt[0] != '{' && pt[4] == '{');
        if (tirar && pt.Length >= 4) { ret = BinaryPrimitives.ReadUInt32BigEndian(pt); dados = pt[4..]; }
        return new Mensagem(cmd, ret, dados);
    }

    void Enviar(uint cmd, byte[] dados)
    {
        var q = Empacotar(_seq++, cmd, dados, _chave);
        _s.Write(q);
    }

    /// <summary>Recebe uma mensagem, esperando até esperaMs. null = nada chegou no tempo.</summary>
    public Mensagem? Receber(int esperaMs)
    {
        var fim = Environment.TickCount64 + esperaMs;
        while (true)
        {
            // procura o prefixo no que já chegou
            var i = Achar(_buf);
            if (i > 0) _buf.RemoveRange(0, i);
            else if (i < 0 && _buf.Count > 3) _buf.RemoveRange(0, _buf.Count - 3);
            if (i >= 0 && _buf.Count >= 18)
            {
                var len = (int)BinaryPrimitives.ReadUInt32BigEndian(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_buf).Slice(14, 4));
                if (len > 100_000) { _buf.Clear(); continue; }
                var total = 18 + len + 4;
                if (_buf.Count >= total)
                {
                    var q = _buf.GetRange(0, total).ToArray();
                    _buf.RemoveRange(0, total);
                    var m = Abrir6699(q, _chave);
                    if (m != null) return m;
                    continue;
                }
            }
            var resta = (int)(fim - Environment.TickCount64);
            if (resta <= 0) return null;
            if (!_s.Socket().Poll(Math.Min(resta, 1000) * 1000, SelectMode.SelectRead)) { if (Environment.TickCount64 >= fim) return null; continue; }
            var tmp = new byte[4096];
            var n = _s.Read(tmp, 0, tmp.Length);
            if (n <= 0) throw new System.IO.IOException("a lâmpada fechou a conexão");
            _buf.AddRange(tmp.AsSpan(0, n));
        }
    }

    static int Achar(List<byte> b)
    {
        for (int i = 0; i + 3 < b.Count; i++) if (b[i] == 0 && b[i + 1] == 0 && b[i + 2] == 0x66 && b[i + 3] == 0x99) return i;
        return -1;
    }

    public bool TemDados => _buf.Count > 0 || _s.DataAvailable;

    /// <summary>Joga fora, sem abrir nem interpretar, tudo o que a lâmpada mandou (não espera nada: volta na hora).
    /// Lança se a lâmpada fechou a conexão.</summary>
    public void Descartar()
    {
        _buf.Clear();
        var tmp = new byte[4096];
        while (_s.Socket().Available > 0) _s.Read(tmp, 0, tmp.Length);
        if (_s.Socket().Poll(0, SelectMode.SelectRead) && _s.Socket().Available == 0) throw new System.IO.IOException("a lâmpada fechou a conexão");
    }

    // ------------------------------------------------------------ comandos
    public void PedirEstado() => Enviar(Ler, "{}"u8.ToArray());
    public void BaterCoracao() => Enviar(Batida, "{}"u8.ToArray());
    public void MandarDps(IDictionary<string, object> dps)
    {
        var obj = new JsonObject { ["protocol"] = 5, ["t"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ["data"] = new JsonObject { ["dps"] = JsonSerializer.SerializeToNode(dps) } };
        var json = Encoding.UTF8.GetBytes(obj.ToJsonString());
        Enviar(Mandar, [.. Cabecalho35, .. json]);
    }

    /// <summary>Tira os DPs de uma mensagem (null = não tem estado: eco, batida).</summary>
    public static Dictionary<string, JsonElement>? Dps(Mensagem m)
    {
        var d = m.Dados.AsSpan();
        if (d.Length >= 15 && d[0] == '3' && d[1] == '.' && d[2] == '5') d = d[15..];
        var i = d.IndexOf((byte)'{'); if (i < 0) return null;
        try
        {
            using var doc = JsonDocument.Parse(d[i..].ToArray());
            var r = doc.RootElement;
            if (r.TryGetProperty("dps", out var dps) || (r.TryGetProperty("data", out var dt) && dt.ValueKind == JsonValueKind.Object && dt.TryGetProperty("dps", out dps)))
                return dps.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        }
        catch (JsonException) { }
        return null;
    }

    public void Dispose() { try { _tcp.Dispose(); } catch { } }
}

static class Extensoes
{
    public static Socket Socket(this NetworkStream s) => s.Socket;
}

/// <summary>Busca na rede: os aparelhos Tuya 3.5 se anunciam por UDP (porta 6667, quadro 0x6699 com a chave fixa do protocolo).
/// Pede o anúncio na porta 7000 (REQ_DEVINFO) para eles responderem logo.</summary>
public static class Descoberta
{
    static readonly byte[] ChaveUdp = MD5.HashData("yGAdlopoPVldABfn"u8);
    public sealed record Achado(string Id, string Ip, string Versao, string Produto);

    public static List<Achado> Procurar(int esperaMs, string? soId = null, CancellationToken cancelar = default)
    {
        var achados = new Dictionary<string, Achado>();
        var portas = new List<UdpClient>();
        try
        {
            foreach (var porta in new[] { 6667, 6666 })
            {
                try
                {
                    var u = new UdpClient { ExclusiveAddressUse = false };
                    u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    u.Client.Bind(new IPEndPoint(IPAddress.Any, porta));
                    portas.Add(u);
                }
                catch { }
            }
            Pedir();
            var fim = Environment.TickCount64 + esperaMs; var proxPedido = Environment.TickCount64 + 1500;
            while (Environment.TickCount64 < fim && !cancelar.IsCancellationRequested)
            {
                if (Environment.TickCount64 > proxPedido) { Pedir(); proxPedido = Environment.TickCount64 + 1500; }
                var algum = false;
                foreach (var u in portas)
                {
                    if (u.Available <= 0) continue;
                    algum = true;
                    IPEndPoint? de = null;
                    var d = u.Receive(ref de);
                    if (Ler(d, de?.Address.ToString()) is { } a) { achados[a.Id] = a; if (soId != null && a.Id == soId) return [a]; }
                }
                if (!algum) Thread.Sleep(50);
            }
        }
        finally { foreach (var u in portas) u.Dispose(); }
        return soId != null ? [.. achados.Values.Where(a => a.Id == soId)] : [.. achados.Values];
    }

    static Achado? Ler(byte[] d, string? de)
    {
        var m = TuyaSessao.Abrir6699(d, ChaveUdp, null);
        if (m == null) return null;
        try
        {
            var i = Array.IndexOf(m.Value.Dados, (byte)'{'); if (i < 0) return null;
            using var doc = JsonDocument.Parse(m.Value.Dados.AsMemory(i));
            var r = doc.RootElement;
            var id = r.TryGetProperty("gwId", out var g) ? g.GetString() : r.TryGetProperty("id", out var g2) ? g2.GetString() : null;
            if (string.IsNullOrEmpty(id)) return null;
            var ip = r.TryGetProperty("ip", out var x) ? x.GetString() : de;
            var v = r.TryGetProperty("version", out var vv) ? vv.GetString() ?? "" : "";
            var p = r.TryGetProperty("productKey", out var pk) ? pk.GetString() ?? "" : "";
            return new Achado(id!, ip ?? de ?? "", v, p);
        }
        catch { return null; }
    }

    static void Pedir()
    {
        try
        {
            using var u = new UdpClient { EnableBroadcast = true };
            var json = Encoding.UTF8.GetBytes("{\"from\":\"app\",\"ip\":\"" + MeuIp() + "\"}");
            var q = TuyaSessao.Empacotar(0, 0x25, json, ChaveUdp);
            u.Send(q, q.Length, new IPEndPoint(IPAddress.Broadcast, 7000));
        }
        catch { }
    }

    static string MeuIp()
    {
        try { using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); s.Connect("8.8.8.8", 53); return ((IPEndPoint)s.LocalEndPoint!).Address.ToString(); }
        catch { return "0.0.0.0"; }
    }
}
