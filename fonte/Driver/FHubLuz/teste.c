// Teste da lógica do FHubLuz sem instalar nada: descritor confere com as estruturas, e o protocolo responde como a norma pede.
#include <stdio.h>
#include "luz.h"
static int erros;
#define OK(c) do { if (!(c)) { printf("FALHOU linha %d: %s\n", __LINE__, #c); erros++; } } while (0)

int main(void)
{
    u32 bits[256] = { 0 }, tam = 0, qtd = 0; int id = 0, nivel = 0, raizes = 0; size_t i = 0;
    while (i < sizeof Descritor) {
        u8 h = Descritor[i++]; int n = h & 3; u32 v = 0; if (n == 3) n = 4;
        for (int k = 0; k < n; k++) v |= (u32)Descritor[i++] << (8 * k);
        switch (h & 0xFC) {
        case 0x74: tam = v; break; case 0x94: qtd = v; break; case 0x84: id = (int)v; break;
        case 0x80: OK(id == 7 && tam * qtd == (sizeof(RelEstado) - 1) * 8); break;
        case 0xB0: bits[id] += tam * qtd; break;
        case 0xA0: if (nivel++ == 0) raizes++; break; case 0xC0: nivel--; break;
        }
    }
    OK(i == sizeof Descritor); OK(nivel == 0); OK(raizes == 2);
    u32 esperado[8] = { 0, sizeof(RelAtributos), sizeof(RelPedido), sizeof(RelLampada), sizeof(RelVarias), sizeof(RelFaixa), sizeof(RelControle), sizeof(RelEstado) };
    for (int k = 1; k < 8; k++) { if (bits[k] != (esperado[k] - 1) * 8) printf("relatorio %d: %u bits, estrutura %u\n", k, bits[k], (esperado[k] - 1) * 8); OK(bits[k] == (esperado[k] - 1) * 8); }

    Luz l; u8 b[300]; RelEstado e; LuzIniciar(&l);
    OK(LuzLer(&l, 1, b, sizeof b) == 23 && b[1] == 65 && b[2] == 0);
    OK(LuzLer(&l, 1, b, 22) == 0); OK(LuzLer(&l, 9, b, sizeof b) == 0);
    LuzLer(&l, 7, (u8 *)&e, sizeof e); OK(e.autonomo == 1 && e.total == 65);

    RelPedido p = { 2, 0 }; OK(LuzEscrever(&l, (u8 *)&p, sizeof p));
    for (int k = 0; k < LUZ_TOTAL; k++) { RelLampada r; OK(LuzLer(&l, 3, (u8 *)&r, sizeof r)); OK(r.lampada == k && r.x <= LUZ_LARGURA && r.y <= LUZ_ALTURA); }
    { RelLampada r; LuzLer(&l, 3, (u8 *)&r, sizeof r); OK(r.lampada == 0 && r.x == LUZ_LARGURA && r.y > LUZ_ALTURA / 2); } // deu a volta; LED 1 embaixo à direita
    p.lampada = 999; LuzEscrever(&l, (u8 *)&p, sizeof p); OK(l.pedida == 0);

    RelControle ct = { 6, 0 }; LuzEscrever(&l, (u8 *)&ct, sizeof ct);
    RelFaixa f = { 5, 0, 0, 64, { 10, 20, 30, 1 } }; LuzEscrever(&l, (u8 *)&f, sizeof f);
    LuzLer(&l, 7, (u8 *)&e, sizeof e); OK(e.autonomo == 0 && e.rgb[0] == 0); // sem o "fim" ainda não aparece
    RelVarias v = { 4, 2, 1, { 64, 500 }, { { 1, 2, 3, 1 }, { 9, 9, 9, 9 } } }; LuzEscrever(&l, (u8 *)&v, sizeof v);
    LuzLer(&l, 7, (u8 *)&e, sizeof e); OK(e.rgb[0] == 10 && e.rgb[63 * 3 + 2] == 30 && e.rgb[64 * 3] == 1 && e.rgb[64 * 3 + 2] == 3);
    u32 seq = e.seq; f.ate = 65; f.fim = 1; f.cor.r = 200; LuzEscrever(&l, (u8 *)&f, sizeof f); LuzLer(&l, 7, (u8 *)&e, sizeof e); OK(e.seq == seq && e.rgb[0] == 10); // fora do limite: ignora
    v.n = 255; OK(LuzEscrever(&l, (u8 *)&v, sizeof v)); OK(!LuzEscrever(&l, (u8 *)&v, 10)); OK(!LuzEscrever(&l, b, 0));
    seq = l.seq; f.ate = 64; f.cor = l.pronta[0]; LuzEscrever(&l, (u8 *)&f, sizeof f); LuzEscrever(&l, (u8 *)&f, sizeof f); OK(l.seq == seq + 1); // repetir a mesma cor não acorda ninguém
    LuzEscrever(&l, (u8 *)&ct, sizeof ct); OK(l.seq == seq + 1);
    ct.autonomo = 1; LuzEscrever(&l, (u8 *)&ct, sizeof ct); LuzLer(&l, 7, (u8 *)&e, sizeof e); OK(e.autonomo == 1);
    printf(erros ? "%d erro(s)\n" : "luz.h ok\n", erros); return erros != 0;
}
