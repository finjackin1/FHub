using System.Runtime.InteropServices;

namespace FHub;

/// <summary>Captura da tela pela DXGI Desktop Duplication (a mesma tecnologia do app oficial e da dxcam), sem biblioteca:
/// o quadro fica na GPU, é copiado para uma textura com mipmaps, a GPU tira as médias (GenerateMips) e só um nível pequeno
/// (1/8 da tela, ~240×135) vem para a CPU. Medido: GDI custa ~7 ms fixos por chamada; aqui &lt; 1 ms.
/// COM por tabela de funções (índices da vtable do d3d11.h/dxgi.h, anotados em cada chamada).</summary>
public sealed unsafe class Dxgi : IDisposable
{
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr sw, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr dev, out int nivel, out IntPtr ctx);
    static readonly Guid IID_IDXGIDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    static readonly Guid IID_IDXGIOutput1 = new("00cddea8-939b-4b83-a340-a685226666cc");
    static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    const int Nivel = 3; // 1/8

    [StructLayout(LayoutKind.Sequential)] struct TexDesc { public uint W, H, Mip, Array, Format, SCount, SQual, Usage, Bind, Cpu, Misc; }
    [StructLayout(LayoutKind.Sequential)] struct Mapeado { public IntPtr Dados; public uint Linha, Fatia; }

    IntPtr _dev, _ctx, _dup, _tex, _srv, _stg;
    uint _w, _h;
    public int L { get; private set; }
    public int A { get; private set; }
    public byte[] Buf { get; private set; } = [];
    public System.Drawing.Rectangle Area { get; private set; }

    static T F<T>(IntPtr obj, int i) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(((IntPtr*)*(IntPtr*)obj)[i]);
    static IntPtr V(IntPtr obj, int i) => ((IntPtr*)*(IntPtr*)obj)[i];
    static void Soltar(ref IntPtr p) { if (p != 0) { ((delegate* unmanaged[Stdcall]<IntPtr, uint>)V(p, 2))(p); p = 0; } }
    static IntPtr Qi(IntPtr p, Guid g) { IntPtr o; var r = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)V(p, 0))(p, &g, &o); if (r < 0) throw new COMException("QueryInterface", r); return o; }
    static void Ok(int hr, string onde) { if (hr < 0) throw new COMException(onde, hr); }

    /// <summary>Abre a duplicação do monitor que está em `area` (coordenadas da área de trabalho).</summary>
    public Dxgi(System.Drawing.Rectangle area)
    {
        Area = area;
        Ok(D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out _dev, out _, out _ctx), "D3D11CreateDevice");
        var dxDev = Qi(_dev, IID_IDXGIDevice);
        IntPtr adap; Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(dxDev, 7))(dxDev, &adap), "GetAdapter"); // IDXGIDevice::GetAdapter
        Soltar(ref dxDev);
        IntPtr saida = 0;
        try
        {
            for (uint i = 0; ; i++)
            {
                IntPtr o; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)V(adap, 7))(adap, i, &o) < 0) break; // IDXGIAdapter::EnumOutputs
                var desc = stackalloc byte[96];
                ((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)V(o, 7))(o, desc); // IDXGIOutput::GetDesc
                var r = (int*)(desc + 64);
                if (r[0] == area.Left && r[1] == area.Top && r[2] == area.Right && r[3] == area.Bottom) { saida = o; break; }
                Soltar(ref o);
            }
        }
        finally { Soltar(ref adap); }
        if (saida == 0) throw new InvalidOperationException("monitor não está na placa principal (DXGI)");
        var o1 = Qi(saida, IID_IDXGIOutput1); Soltar(ref saida);
        try { IntPtr d; Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)V(o1, 22))(o1, _dev, &d), "DuplicateOutput"); _dup = d; } // IDXGIOutput1::DuplicateOutput
        finally { Soltar(ref o1); }
    }

    /// <summary>Pega o quadro (espera até `esperaMs`). false = nada novo (o Buf continua o anterior). Lança se a duplicação caiu.</summary>
    public bool Ler(int esperaMs)
    {
        var info = stackalloc byte[48]; IntPtr rec;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, byte*, IntPtr*, int>)V(_dup, 8))(_dup, (uint)esperaMs, info, &rec); // AcquireNextFrame
        if (hr == unchecked((int)0x887A0027)) return false; // WAIT_TIMEOUT: a tela não mudou
        Ok(hr, "AcquireNextFrame");
        try
        {
            var tex = Qi(rec, IID_ID3D11Texture2D);
            try
            {
                TexDesc d; ((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, void>)V(tex, 10))(tex, &d); // ID3D11Texture2D::GetDesc
                if (_tex == 0 || d.W != _w || d.H != _h) Preparar(d);
                // fonte → nível 0 da textura com mipmaps → a GPU faz as médias → nível pequeno para a CPU
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, IntPtr, void>)V(_ctx, 46))(_ctx, _tex, 0, 0, 0, 0, tex, 0, 0); // CopySubresourceRegion
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)V(_ctx, 54))(_ctx, _srv); // GenerateMips
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, IntPtr, void>)V(_ctx, 46))(_ctx, _stg, 0, 0, 0, 0, _tex, Nivel, 0);
                Mapeado m; Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapeado*, int>)V(_ctx, 14))(_ctx, _stg, 0, 1, 0, &m), "Map");
                try { for (int y = 0; y < A; y++) Marshal.Copy(m.Dados + (int)(y * m.Linha), Buf, y * L * 4, L * 4); }
                finally { ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)V(_ctx, 15))(_ctx, _stg, 0); } // Unmap
            }
            finally { Soltar(ref tex); }
        }
        finally { Soltar(ref rec); ((delegate* unmanaged[Stdcall]<IntPtr, int>)V(_dup, 14))(_dup); } // ReleaseFrame
        return true;
    }

    void Preparar(TexDesc f)
    {
        Soltar(ref _srv); Soltar(ref _tex); Soltar(ref _stg);
        _w = f.W; _h = f.H; L = (int)Math.Max(1, f.W >> Nivel); A = (int)Math.Max(1, f.H >> Nivel); Buf = new byte[L * A * 4];
        var t = new TexDesc { W = f.W, H = f.H, Mip = Nivel + 1, Array = 1, Format = f.Format, SCount = 1, Usage = 0, Bind = 0x8 | 0x20, Misc = 0x1 };
        IntPtr p; Ok(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)V(_dev, 5))(_dev, &t, 0, &p), "CreateTexture2D"); _tex = p; // ID3D11Device::CreateTexture2D
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)V(_dev, 7))(_dev, _tex, 0, &p), "CreateShaderResourceView"); _srv = p;
        var s = new TexDesc { W = (uint)L, H = (uint)A, Mip = 1, Array = 1, Format = f.Format, SCount = 1, Usage = 3, Cpu = 0x20000 };
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)V(_dev, 5))(_dev, &s, 0, &p), "CreateTexture2D staging"); _stg = p;
    }

    public void Dispose() { Soltar(ref _srv); Soltar(ref _tex); Soltar(ref _stg); Soltar(ref _dup); Soltar(ref _ctx); Soltar(ref _dev); }
}
