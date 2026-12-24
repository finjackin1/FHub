using System.Text;

namespace LightWireless;

/// <summary>Gerador de QR Code mínimo (modo byte, correção M, versões 1 a 10 = até ~210 bytes). Algoritmo da ISO 18004,
/// no desenho do gerador do Project Nayuki. Devolve a grade de módulos (true = escuro), sem a borda branca.</summary>
public static class Qr
{
    static readonly int[] EccPorBloco = [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
    static readonly int[] Blocos = [-1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5];

    public static bool[,] Codificar(string texto)
    {
        var dados = Encoding.UTF8.GetBytes(texto);
        int ver = 1;
        for (; ; ver++)
        {
            if (ver > 10) throw new ArgumentException("texto grande demais para o QR");
            int cap = Palavras(ver) - EccPorBloco[ver] * Blocos[ver];
            if (4 + (ver < 10 ? 8 : 16) + 8 * dados.Length <= cap * 8) break;
        }
        int capBits = (Palavras(ver) - EccPorBloco[ver] * Blocos[ver]) * 8;
        var bits = new List<bool>();
        void Bit(int v, int n) { for (int i = n - 1; i >= 0; i--) bits.Add(((v >> i) & 1) != 0); }
        Bit(4, 4); Bit(dados.Length, ver < 10 ? 8 : 16);
        foreach (var b in dados) Bit(b, 8);
        Bit(0, Math.Min(4, capBits - bits.Count));
        Bit(0, (8 - bits.Count % 8) % 8);
        for (int pad = 0xEC; bits.Count < capBits; pad ^= 0xEC ^ 0x11) Bit(pad, 8);
        var cod = new byte[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) cod[i >> 3] |= (byte)(0x80 >> (i & 7));

        var todas = Intercalar(cod, ver);
        int n = ver * 4 + 17;
        var m = new bool[n, n]; var fn = new bool[n, n];
        Funcoes(m, fn, ver, n);
        Zigue(m, fn, todas, n);
        int melhor = 0; long pior = long.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            Mascara(m, fn, mask, n); Formato(m, fn, mask, n);
            long p = Penalidade(m, n);
            if (p < pior) { pior = p; melhor = mask; }
            Mascara(m, fn, mask, n);
        }
        Mascara(m, fn, melhor, n); Formato(m, fn, melhor, n);
        return m;
    }

    static int Palavras(int ver)
    {
        int n = ver * 4 + 17, r = n * n - 8 * 8 * 3 - 15 * 2 - 1 - (n - 16) * 2;
        if (ver >= 2) { int a = ver / 7 + 2; r -= (a - 1) * (a - 1) * 25 + (a - 2) * 2 * 20; if (ver >= 7) r -= 36; }
        return r / 8;
    }

    // ---- Reed-Solomon (GF 256, polinômio 0x11D)
    static int Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; } return z; }
    static byte[] Divisor(int g)
    {
        var r = new byte[g]; r[g - 1] = 1; int raiz = 1;
        for (int i = 0; i < g; i++) { for (int j = 0; j < g; j++) { r[j] = (byte)Mul(r[j], raiz); if (j + 1 < g) r[j] ^= r[j + 1]; } raiz = Mul(raiz, 2); }
        return r;
    }
    static byte[] Resto(byte[] d, byte[] div)
    {
        var r = new byte[div.Length];
        foreach (var b in d)
        {
            int f = b ^ r[0];
            Array.Copy(r, 1, r, 0, r.Length - 1); r[^1] = 0;
            for (int i = 0; i < r.Length; i++) r[i] ^= (byte)Mul(div[i], f);
        }
        return r;
    }

    static byte[] Intercalar(byte[] dados, int ver)
    {
        int nb = Blocos[ver], ecc = EccPorBloco[ver], total = Palavras(ver);
        int curtos = nb - total % nb, lenCurto = total / nb;
        var div = Divisor(ecc);
        var bl = new byte[nb][];
        for (int i = 0, k = 0; i < nb; i++)
        {
            int dl = lenCurto - ecc + (i < curtos ? 0 : 1);
            var dat = dados.AsSpan(k, dl).ToArray(); k += dl;
            var e = Resto(dat, div);
            var b = new byte[lenCurto + 1];
            Array.Copy(dat, b, dl);
            Array.Copy(e, 0, b, dl + (i < curtos ? 1 : 0), ecc);   // nos blocos curtos sobra uma casa no meio
            bl[i] = b;
        }
        var res = new List<byte>();
        for (int i = 0; i <= lenCurto; i++)
            for (int j = 0; j < nb; j++)
                if (i != lenCurto - ecc || j >= curtos) res.Add(bl[j][i]);
        return res.ToArray();
    }

    // ---- desenho
    static void Poe(bool[,] m, bool[,] fn, int x, int y, bool v) { m[y, x] = v; fn[y, x] = true; }

    static void Funcoes(bool[,] m, bool[,] fn, int ver, int n)
    {
        for (int i = 0; i < n; i++) { Poe(m, fn, 6, i, i % 2 == 0); Poe(m, fn, i, 6, i % 2 == 0); }
        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
            {
                int d = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = cx + dx, y = cy + dy;
                if (x >= 0 && x < n && y >= 0 && y < n) Poe(m, fn, x, y, d != 2 && d != 4);
            }
        }
        Finder(3, 3); Finder(n - 4, 3); Finder(3, n - 4);
        var al = Alinhamento(ver, n);
        for (int i = 0; i < al.Length; i++) for (int j = 0; j < al.Length; j++)
        {
            if ((i == 0 && j == 0) || (i == 0 && j == al.Length - 1) || (i == al.Length - 1 && j == 0)) continue;
            for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
                Poe(m, fn, al[i] + dx, al[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }
        Formato(m, fn, 0, n);
        if (ver >= 7)
        {
            int rem = ver;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = ver << 12 | rem;
            for (int i = 0; i < 18; i++) { bool b = ((bits >> i) & 1) != 0; int a = n - 11 + i % 3, c = i / 3; Poe(m, fn, a, c, b); Poe(m, fn, c, a, b); }
        }
    }

    static int[] Alinhamento(int ver, int n)
    {
        if (ver == 1) return [];
        int na = ver / 7 + 2, passo = (ver * 4 + na * 2 + 1) / (na * 2 - 2) * 2;
        var r = new int[na]; r[0] = 6;
        for (int i = na - 1, pos = n - 7; i >= 1; i--, pos -= passo) r[i] = pos;
        return r;
    }

    static void Formato(bool[,] m, bool[,] fn, int mask, int n)
    {
        int dados = mask, rem = dados;                       // correção M = 00
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = (dados << 10 | rem) ^ 0x5412;
        bool B(int i) => ((bits >> i) & 1) != 0;
        for (int i = 0; i <= 5; i++) Poe(m, fn, 8, i, B(i));
        Poe(m, fn, 8, 7, B(6)); Poe(m, fn, 8, 8, B(7)); Poe(m, fn, 7, 8, B(8));
        for (int i = 9; i < 15; i++) Poe(m, fn, 14 - i, 8, B(i));
        for (int i = 0; i < 8; i++) Poe(m, fn, n - 1 - i, 8, B(i));
        for (int i = 8; i < 15; i++) Poe(m, fn, 8, n - 15 + i, B(i));
        Poe(m, fn, 8, n - 8, true);
    }

    static void Zigue(bool[,] m, bool[,] fn, byte[] dados, int n)
    {
        int i = 0;
        for (int dir = n - 1; dir >= 1; dir -= 2)
        {
            if (dir == 6) dir = 5;
            for (int v = 0; v < n; v++) for (int j = 0; j < 2; j++)
            {
                int x = dir - j, y = ((dir + 1) & 2) == 0 ? n - 1 - v : v;
                if (!fn[y, x] && i < dados.Length * 8) { m[y, x] = ((dados[i >> 3] >> (7 - (i & 7))) & 1) != 0; i++; }
            }
        }
    }

    static void Mascara(bool[,] m, bool[,] fn, int mask, int n)
    {
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            bool inv = mask switch
            {
                0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0,
                4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0,
                6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0
            };
            if (inv && !fn[y, x]) m[y, x] ^= true;
        }
    }

    /// <summary>Pontuação simplificada (sequências, blocos 2x2 e equilíbrio claro/escuro) só para escolher a máscara.</summary>
    static long Penalidade(bool[,] m, int n)
    {
        long p = 0; int escuros = 0;
        for (int a = 0; a < n; a++)
            for (int sentido = 0; sentido < 2; sentido++)
            {
                int seq = 0; bool ult = false;
                for (int b = 0; b < n; b++)
                {
                    bool v = sentido == 0 ? m[a, b] : m[b, a];
                    if (b > 0 && v == ult) { seq++; if (seq == 5) p += 3; else if (seq > 5) p++; } else seq = 1;
                    ult = v;
                }
            }
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            if (m[y, x]) escuros++;
            if (x + 1 < n && y + 1 < n && m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1]) p += 3;
        }
        int k = (int)((Math.Abs(escuros * 20L - n * n * 10L) + n * n - 1) / (n * n)) - 1;
        return p + Math.Max(0, k) * 10;
    }
}
