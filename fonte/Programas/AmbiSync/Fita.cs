using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AmbiSync;

/// <summary>Protocolo da fita Robobloq (USB HID), porte do protocolo.py. RB = comando; SC = cor de cada LED (streaming).
/// Checksum = soma dos bytes. LIMITE SEGURO 65 LEDs (200 já travou a controladora por horas: não aumente).</summary>
public static class Protocolo
{
    public const ushort Vid = 0x1A86, Pid = 0xFE07;
    public const int LimiteSeguroLeds = 65;
    static int _sessao;
    static byte Sessao() { _sessao = _sessao % 255 + 1; return (byte)_sessao; }
    static byte Soma(IEnumerable<byte> b) => (byte)(b.Sum(x => x) & 0xFF);
    static byte[] Rb(byte acao, params byte[] carga)
    {
        var p = new List<byte> { (byte)'R', (byte)'B', (byte)(6 + carga.Length), Sessao(), acao };
        p.AddRange(carga); p.Add(Soma(p)); return [.. p];
    }
    public static byte[] LerInfo() => Rb(0x82);
    public static byte[] Brilho(int v) => Rb(0x87, (byte)Math.Clamp(v, 5, 255));
    public static byte[] Desligar() => Rb(0x97);
    public static byte[] Cores(IReadOnlyList<(byte r, byte g, byte b)> c)
    {
        if (c.Count > LimiteSeguroLeds) throw new ArgumentException($"{c.Count} LEDs passa do limite seguro de {LimiteSeguroLeds}");
        var d = new List<byte>(c.Count * 5 + 7);
        var tam = 7 + c.Count * 5;
        d.AddRange([(byte)'S', (byte)'C', (byte)(tam >> 8), (byte)tam, Sessao(), 0x80]);
        for (int i = 0; i < c.Count; i++) { var n = (byte)(i + 1); d.AddRange([n, c[i].r, c[i].g, c[i].b, n]); }
        d.Add(Soma(d)); return [.. d];
    }
}

/// <summary>A fita aberta pelo HID do Windows (sem biblioteca): relatório = 0x00 + 64 bytes; pacote grande vai em vários,
/// com um respiro de 0,5 ms entre eles (o CH55x trava se chegarem colados).</summary>
public sealed class Fita : IDisposable
{
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS c);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr h, int f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA o);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA d, IntPtr det, int tam, out int req, IntPtr di);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint acc, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [StructLayout(LayoutKind.Sequential)] struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }
    [StructLayout(LayoutKind.Sequential)] struct HIDP_CAPS { public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved; public ushort a, b, c, d, e, f, g, h, i, j; }
    [StructLayout(LayoutKind.Sequential)] struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int f; public IntPtr r; }

    readonly SafeFileHandle _h; readonly FileStream _s; readonly int _tamSaida, _tamEntrada;
    public string Caminho { get; }

    Fita(string caminho, SafeFileHandle h, int saida, int entrada)
    {
        Caminho = caminho; _h = h; _tamSaida = Math.Max(65, saida); _tamEntrada = Math.Max(65, entrada);
        _s = new FileStream(h, FileAccess.ReadWrite, 0, true);
    }

    public static IEnumerable<string> Caminhos()
    {
        HidD_GetHidGuid(out var g);
        var set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
        try
        {
            for (int i = 0; ; i++)
            {
                var d = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) yield break;
                SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out var req, IntPtr.Zero);
                var buf = Marshal.AllocHGlobal(req);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out _, IntPtr.Zero))
                    {
                        var p = Marshal.PtrToStringUni(buf + 4)!;
                        if (p.Contains("vid_1a86", StringComparison.OrdinalIgnoreCase) && p.Contains("pid_fe07", StringComparison.OrdinalIgnoreCase)) yield return p;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    /// <summary>Acha e abre (interface 0 primeiro). null = não está no USB; lança se achou mas não abriu (outro programa segurando).</summary>
    public static Fita? Abrir()
    {
        var l = Caminhos().OrderBy(p => p.Contains("mi_00", StringComparison.OrdinalIgnoreCase) ? 0 : p.Contains("mi_", StringComparison.OrdinalIgnoreCase) ? 2 : 1).ToList();
        if (l.Count == 0) return null;
        Exception? erro = null;
        foreach (var p in l)
        {
            var h = CreateFile(p, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000 /* overlapped */, IntPtr.Zero);
            if (h.IsInvalid) { erro = new IOException("a fita foi encontrada mas não abriu (outro programa está segurando: feche o AmbiSync antigo ou o SyncLight)"); continue; }
            int saida = 65, entrada = 65;
            if (HidD_GetPreparsedData(h, out var pp)) { if (HidP_GetCaps(pp, out var c) >= 0) { saida = c.OutputReportByteLength; entrada = c.InputReportByteLength; } HidD_FreePreparsedData(pp); }
            if (saida < 2) { h.Dispose(); continue; }
            return new Fita(p, h, saida, entrada);
        }
        throw erro ?? new IOException("a fita não aceitou a conexão");
    }

    public void Enviar(byte[] pacote)
    {
        for (int i = 0; i < pacote.Length; i += 64)
        {
            if (i > 0) Respiro();
            var rel = new byte[_tamSaida];
            Array.Copy(pacote, i, rel, 1, Math.Min(64, pacote.Length - i));
            using var cts = new CancellationTokenSource(1000);
            try { _s.WriteAsync(rel, 0, rel.Length, cts.Token).GetAwaiter().GetResult(); }
            catch (Exception e) { throw new IOException("a escrita na USB falhou (o firmware da fita travou? desligue e religue o cabo)", e); }
        }
    }
    static void Respiro() { var fim = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 2000; while (System.Diagnostics.Stopwatch.GetTimestamp() < fim) { } }

    /// <summary>Manda e espera a resposta RB (até 0,7 s). null = não respondeu.</summary>
    public byte[]? EnviarELer(byte[] pacote)
    {
        Enviar(pacote);
        var buf = new byte[_tamEntrada];
        using var cts = new CancellationTokenSource(700);
        try
        {
            var n = _s.ReadAsync(buf, 0, buf.Length, cts.Token).GetAwaiter().GetResult();
            var d = buf.AsSpan(1, Math.Max(0, n - 1));
            if (d.Length < 6 || d[0] != 'R' || d[1] != 'B') return null;
            var tam = d[2]; return tam >= 6 && d.Length >= tam ? d[5..(tam - 1)].ToArray() : null;
        }
        catch { return null; }
    }
    public bool Viva() => EnviarELer(Protocolo.LerInfo()) != null;

    public void Dispose() { try { _s.Dispose(); } catch { } try { _h.Dispose(); } catch { } }
}
