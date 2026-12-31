// FHubLuz: aparelho de luz virtual (HID LampArray). Lógica pura, sem WDF, para poder ser testada fora do driver (teste.c).
// O Windows (Iluminação Dinâmica) escreve as cores na coleção 1; o FitaWindows lê o resultado na coleção 2 (relatório 7) e manda para a fita.
// Relatórios 1 a 6: "Lighting And Illumination Page (0x59)" da HID Usage Tables 1.4. Descritor deles: microsoft/ArduinoHidForWindows (MIT).
#pragma once
#include <string.h>

#define LUZ_VID 0x1209          // pid.codes, PID reservado para testes: não é de nenhum aparelho à venda
#define LUZ_PID 0x0001
#define LUZ_VERSAO 0x0100
#define LUZ_DIREITA 17
#define LUZ_TOPO 31
#define LUZ_ESQUERDA 17
#define LUZ_TOTAL (LUZ_DIREITA + LUZ_TOPO + LUZ_ESQUERDA)
// monitor de 27" em micrômetros: só a proporção importa para os efeitos
#define LUZ_LARGURA 600000
#define LUZ_ALTURA 340000

typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32;
#pragma pack(push, 1)
typedef struct { u8 r, g, b, i; } CorHid;
typedef struct { u8 id; u16 total; u32 largura, altura, fundo, tipo, intervalo; } RelAtributos;            // 1
typedef struct { u8 id; u16 lampada; } RelPedido;                                                          // 2
typedef struct { u8 id; u16 lampada; u32 x, y, z, latencia, uso; u8 nr, ng, nb, ni, programavel, tecla; } RelLampada; // 3
typedef struct { u8 id, n, fim; u16 lampadas[8]; CorHid cores[8]; } RelVarias;                              // 4
typedef struct { u8 id, fim; u16 de, ate; CorHid cor; } RelFaixa;                                          // 5
typedef struct { u8 id, autonomo; } RelControle;                                                           // 6
typedef struct { u8 id, autonomo, total; u32 seq; u8 rgb[LUZ_TOTAL * 3]; } RelEstado;                      // 7, lido pelo FitaWindows
#pragma pack(pop)

#define COR4 0x09, 0x51, 0x09, 0x52, 0x09, 0x53, 0x09, 0x54
static const u8 Descritor[] = {
    0x05, 0x59, 0x09, 0x01, 0xA1, 0x01,
    // 1: atributos do conjunto
    0x85, 0x01, 0x09, 0x02, 0xA1, 0x02,
    0x09, 0x03, 0x15, 0x00, 0x27, 0xFF, 0xFF, 0x00, 0x00, 0x95, 0x01, 0x75, 0x10, 0xB1, 0x03,
    0x09, 0x04, 0x09, 0x05, 0x09, 0x06, 0x09, 0x07, 0x09, 0x08, 0x27, 0xFF, 0xFF, 0xFF, 0x7F, 0x95, 0x05, 0x75, 0x20, 0xB1, 0x03,
    0xC0,
    // 2: qual lâmpada o Windows quer conhecer
    0x85, 0x02, 0x09, 0x20, 0xA1, 0x02,
    0x09, 0x21, 0x27, 0xFF, 0xFF, 0x00, 0x00, 0x95, 0x01, 0x75, 0x10, 0xB1, 0x02,
    0xC0,
    // 3: atributos da lâmpada
    0x85, 0x03, 0x09, 0x22, 0xA1, 0x02,
    0x09, 0x21, 0xB1, 0x02,
    0x09, 0x23, 0x09, 0x24, 0x09, 0x25, 0x09, 0x27, 0x09, 0x26, 0x27, 0xFF, 0xFF, 0xFF, 0x7F, 0x95, 0x05, 0x75, 0x20, 0xB1, 0x02,
    0x09, 0x28, 0x09, 0x29, 0x09, 0x2A, 0x09, 0x2B, 0x09, 0x2C, 0x09, 0x2D, 0x26, 0xFF, 0x00, 0x95, 0x06, 0x75, 0x08, 0xB1, 0x02,
    0xC0,
    // 4: até 8 lâmpadas de uma vez
    0x85, 0x04, 0x09, 0x50, 0xA1, 0x02,
    0x09, 0x03, 0x25, 0x08, 0x95, 0x01, 0xB1, 0x02,
    0x09, 0x55, 0x25, 0x01, 0xB1, 0x02,
    0x09, 0x21, 0x27, 0xFF, 0xFF, 0x00, 0x00, 0x95, 0x08, 0x75, 0x10, 0xB1, 0x02,
    COR4, COR4, COR4, COR4, COR4, COR4, COR4, COR4, 0x26, 0xFF, 0x00, 0x95, 0x20, 0x75, 0x08, 0xB1, 0x02,
    0xC0,
    // 5: uma faixa com a mesma cor
    0x85, 0x05, 0x09, 0x60, 0xA1, 0x02,
    0x09, 0x55, 0x25, 0x01, 0x95, 0x01, 0xB1, 0x02,
    0x09, 0x61, 0x09, 0x62, 0x27, 0xFF, 0xFF, 0x00, 0x00, 0x95, 0x02, 0x75, 0x10, 0xB1, 0x02,
    COR4, 0x26, 0xFF, 0x00, 0x95, 0x04, 0x75, 0x08, 0xB1, 0x02,
    0xC0,
    // 6: modo autônomo (1 = o Windows soltou a fita)
    0x85, 0x06, 0x09, 0x70, 0xA1, 0x02,
    0x09, 0x71, 0x25, 0x01, 0x95, 0x01, 0xB1, 0x02,
    0xC0,
    0xC0,
    // coleção 2, só do FitaWindows (página 0xFF00). 7: estado atual, somente leitura
    0x06, 0x00, 0xFF, 0x09, 0x01, 0xA1, 0x01,
    0x85, 0x07, 0x09, 0x02, 0x15, 0x00, 0x26, 0xFF, 0x00, 0x75, 0x08, 0x95, (u8)(sizeof(RelEstado) - 1), 0xB1, 0x03,
    0x09, 0x02, 0x81, 0x03, // o mesmo estado também sai como entrada, só quando muda: quem lê dorme até lá
    0xC0,
};

typedef struct { u8 autonomo; u16 pedida; u32 seq, avisada; // avisada = última seq entregue como entrada
    CorHid montando[LUZ_TOTAL], pronta[LUZ_TOTAL]; } Luz;

static void LuzIniciar(Luz *l) { memset(l, 0, sizeof *l); l->autonomo = 1; }

// posição da lâmpada k no percurso da fita (medido no hardware): x para a direita, y para baixo
static void LuzPosicao(u16 k, u32 *x, u32 *y)
{
    if (k < LUZ_DIREITA) { *x = LUZ_LARGURA; *y = LUZ_ALTURA - (2 * k + 1) * (LUZ_ALTURA / (2 * LUZ_DIREITA)); }
    else if (k < LUZ_DIREITA + LUZ_TOPO) { *x = LUZ_LARGURA - (2 * (k - LUZ_DIREITA) + 1) * (LUZ_LARGURA / (2 * LUZ_TOPO)); *y = 0; }
    else { *x = 0; *y = (2 * (k - LUZ_DIREITA - LUZ_TOPO) + 1) * (LUZ_ALTURA / (2 * LUZ_ESQUERDA)); }
}

// Devolve quantos bytes escreveu (com o id), ou 0 se o relatório não existe ou não cabe.
static u32 LuzLer(Luz *l, u8 id, u8 *buf, u32 tam)
{
    if (id == 1 && tam >= sizeof(RelAtributos)) {
        RelAtributos r = { 1, LUZ_TOTAL, LUZ_LARGURA, LUZ_ALTURA, 1000, 5 /* cena: iluminação de ambiente */, 33000 };
        memcpy(buf, &r, sizeof r); return sizeof r;
    }
    if (id == 3 && tam >= sizeof(RelLampada)) {
        RelLampada r = { 3 }; u32 x, y;
        LuzPosicao(l->pedida, &x, &y);
        r.lampada = l->pedida; r.x = x; r.y = y; r.latencia = 33000; r.uso = 2 /* destaque */;
        r.nr = r.ng = r.nb = 255; r.ni = 1; r.programavel = 1;
        l->pedida = (u16)((l->pedida + 1) % LUZ_TOTAL); // a norma manda avançar sozinho
        memcpy(buf, &r, sizeof r); return sizeof r;
    }
    if (id == 7 && tam >= sizeof(RelEstado)) {
        RelEstado r; int k;
        r.id = 7; r.autonomo = l->autonomo; r.total = LUZ_TOTAL; r.seq = l->seq;
        for (k = 0; k < LUZ_TOTAL; k++) { r.rgb[k * 3] = l->pronta[k].r; r.rgb[k * 3 + 1] = l->pronta[k].g; r.rgb[k * 3 + 2] = l->pronta[k].b; }
        memcpy(buf, &r, sizeof r); return sizeof r;
    }
    return 0;
}

static void LuzPublicar(Luz *l) { if (!memcmp(l->pronta, l->montando, sizeof l->pronta)) return; memcpy(l->pronta, l->montando, sizeof l->pronta); l->seq++; }

// Devolve quantos bytes usou, ou 0 se o relatório é inválido.
static u32 LuzEscrever(Luz *l, const u8 *buf, u32 tam)
{
    int k;
    if (tam < 1) return 0;
    if (buf[0] == 2 && tam >= sizeof(RelPedido)) {
        RelPedido r; memcpy(&r, buf, sizeof r);
        l->pedida = r.lampada < LUZ_TOTAL ? r.lampada : 0; return sizeof r;
    }
    if (buf[0] == 4 && tam >= sizeof(RelVarias)) {
        RelVarias r; memcpy(&r, buf, sizeof r);
        for (k = 0; k < r.n && k < 8; k++) if (r.lampadas[k] < LUZ_TOTAL) l->montando[r.lampadas[k]] = r.cores[k];
        if (r.fim & 1) LuzPublicar(l);
        return sizeof r;
    }
    if (buf[0] == 5 && tam >= sizeof(RelFaixa)) {
        RelFaixa r; memcpy(&r, buf, sizeof r);
        if (r.de <= r.ate && r.ate < LUZ_TOTAL) { for (k = r.de; k <= r.ate; k++) l->montando[k] = r.cor; if (r.fim & 1) LuzPublicar(l); }
        return sizeof r;
    }
    if (buf[0] == 6 && tam >= sizeof(RelControle)) { u8 a = buf[1] != 0; if (l->autonomo != a) { l->autonomo = a; l->seq++; } return sizeof(RelControle); }
    return 0;
}
