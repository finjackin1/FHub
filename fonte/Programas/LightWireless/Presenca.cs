using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace LightWireless;

/// <summary>Celular na rede de casa (porte do presenca.py): reconhecido pelo MAC, perguntado por SendARP a cada 30 s;
/// sumiu = varre a sub-rede atrás do MAC (no máximo a cada 3 min); só conta "saiu" depois de N minutos sem resposta.
/// A 1ª leitura só define o estado (abrir o PC com o celular em casa NÃO dispara "chegou").</summary>
public sealed class Presenca
{
    [DllImport("iphlpapi.dll")] static extern int SendARP(uint dest, uint src, byte[] mac, ref uint len);
    public sealed record Aparelho(string Mac, string Ip, string Nome, bool Privado);

    public static string Perguntar(string ip)
    {
        try
        {
            var buf = new byte[8]; uint len = 8;
            if (SendARP(BitConverter.ToUInt32(IPAddress.Parse(ip).GetAddressBytes()), 0, buf, ref len) == 0 && len >= 6) return string.Join(":", buf.Take(6).Select(b => b.ToString("X2")));
        }
        catch { }
        return "";
    }

    public static (string meu, string[] rede)? MinhaRede()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); s.Connect("8.8.8.8", 80);
            var meu = ((IPEndPoint)s.LocalEndPoint!).Address.ToString(); var p = meu.Split('.');
            return (meu, [.. Enumerable.Range(1, 254).Select(i => $"{p[0]}.{p[1]}.{p[2]}.{i}").Where(x => x != meu)]);
        }
        catch { return null; }
    }

    public static Dictionary<string, string> Varrer()
    {
        var r = MinhaRede(); if (r == null) return [];
        var achados = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        Parallel.ForEach(r.Value.rede, new ParallelOptions { MaxDegreeOfParallelism = 64 }, ip => { var m = Perguntar(ip); if (m != "" && m != "00:00:00:00:00:00") achados[m] = ip; });
        return new(achados);
    }

    public static bool MacPrivado(string mac) { try { return (Convert.ToInt32(mac[..2], 16) & 2) != 0; } catch { return false; } }

    /// <summary>Aparelhos na rede agora, celulares (MAC privado) primeiro.</summary>
    public static List<Aparelho> Candidatos()
    {
        var r = MinhaRede(); var roteador = r?.rede.FirstOrDefault() ?? "";
        var l = Varrer().Where(kv => kv.Value != roteador).Select(kv => (kv.Key, kv.Value)).ToList();
        var nomes = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        Parallel.ForEach(l, x => { try { var t = Dns.GetHostEntryAsync(x.Value); if (t.Wait(1500)) nomes[x.Key] = t.Result.HostName.Split('.')[0]; } catch { } });
        return [.. l.Select(x => new Aparelho(x.Key, x.Value, nomes.GetValueOrDefault(x.Key, ""), MacPrivado(x.Key)))
            .OrderBy(a => !a.Privado).ThenBy(a => a.Nome == "").ThenBy(a => Version.TryParse(a.Ip, out var v) ? v : new Version())];
    }

    readonly string _mac; string _ip; readonly int _ausenteS; readonly Action<bool, bool> _aoMudar;
    volatile bool _parar; bool? _presente;
    public Presenca(string mac, string ip, int ausenteMin, Action<bool, bool> aoMudar) { _mac = mac.ToUpperInvariant(); _ip = ip; _ausenteS = Math.Max(1, ausenteMin) * 60; _aoMudar = aoMudar; }
    public bool? Presente => _presente;
    public void Iniciar() => new Thread(Rodar) { IsBackground = true, Name = "presenca" }.Start();
    public void Parar() => _parar = true;

    void Rodar()
    {
        long? vistoEm = null; long varrido = 0;
        while (!_parar)
        {
            var agora = Environment.TickCount64; var achou = false;
            try
            {
                achou = _ip != "" && Perguntar(_ip).Equals(_mac, StringComparison.OrdinalIgnoreCase);
                if (!achou && agora - varrido > 180_000) { varrido = agora; if (Varrer().TryGetValue(_mac, out var novo)) { _ip = novo; achou = true; } }
            }
            catch { }
            if (achou) vistoEm = agora;
            if (_presente == null) { _presente = achou; _aoMudar(achou, true); }
            else if (achou && _presente == false) { _presente = true; _aoMudar(true, false); }
            else if (!achou && _presente == true && (vistoEm == null || agora - vistoEm >= _ausenteS * 1000L)) { _presente = false; _aoMudar(false, false); }
            for (int i = 0; i < 30 && !_parar; i++) Thread.Sleep(1000);
        }
    }
}
