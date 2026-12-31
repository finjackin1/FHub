// FHubLuz: casca UMDF 2 em volta de luz.h. Roda em modo usuário (WUDFHost), abaixo do mshidumdf.sys do próprio Windows.
#include <windows.h>
#include <wdf.h>
#include <hidport.h>
#include "luz.h"

typedef struct { Luz luz; WDFQUEUE espera; } Contexto;
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(Contexto, PegarContexto)

DRIVER_INITIALIZE DriverEntry;
EVT_WDF_DRIVER_DEVICE_ADD AoAdicionar;
EVT_WDF_IO_QUEUE_IO_DEVICE_CONTROL AoPedir;

NTSTATUS DriverEntry(PDRIVER_OBJECT drv, PUNICODE_STRING reg)
{
    WDF_DRIVER_CONFIG c;
    WDF_DRIVER_CONFIG_INIT(&c, AoAdicionar);
    return WdfDriverCreate(drv, reg, WDF_NO_OBJECT_ATTRIBUTES, &c, WDF_NO_HANDLE);
}

NTSTATUS AoAdicionar(WDFDRIVER drv, PWDFDEVICE_INIT init)
{
    WDF_OBJECT_ATTRIBUTES at; WDFDEVICE dev; WDF_IO_QUEUE_CONFIG q; NTSTATUS s;
    UNREFERENCED_PARAMETER(drv);
    WdfFdoInitSetFilter(init); // quem manda na energia é o mshidumdf
    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&at, Contexto);
    s = WdfDeviceCreate(&init, &at, &dev);
    if (!NT_SUCCESS(s)) return s;
    LuzIniciar(&PegarContexto(dev)->luz);

    // leituras de entrada esperam aqui até o estado mudar
    WDF_IO_QUEUE_CONFIG_INIT(&q, WdfIoQueueDispatchManual);
    s = WdfIoQueueCreate(dev, &q, WDF_NO_OBJECT_ATTRIBUTES, &PegarContexto(dev)->espera);
    if (!NT_SUCCESS(s)) return s;

    // sequencial: um pedido por vez, então o estado não precisa de trava
    WDF_IO_QUEUE_CONFIG_INIT_DEFAULT_QUEUE(&q, WdfIoQueueDispatchSequential);
    q.EvtIoDeviceControl = AoPedir;
    return WdfIoQueueCreate(dev, &q, WDF_NO_OBJECT_ATTRIBUTES, WDF_NO_HANDLE);
}

static NTSTATUS Responder(WDFREQUEST req, const void *dados, size_t tam)
{
    void *buf; size_t cabe;
    NTSTATUS s = WdfRequestRetrieveOutputBuffer(req, tam, &buf, &cabe);
    if (!NT_SUCCESS(s)) return s;
    memcpy(buf, dados, tam);
    WdfRequestSetInformation(req, tam);
    return s;
}

static NTSTATUS Texto(WDFREQUEST req)
{
    ULONG *qual; const WCHAR *t; NTSTATUS s = WdfRequestRetrieveInputBuffer(req, sizeof(ULONG), (void **)&qual, NULL);
    if (!NT_SUCCESS(s)) return s;
    switch (*qual & 0xFFFF) { // a parte alta é o idioma
    case HID_STRING_ID_IMANUFACTURER: t = L"FHub"; break;
    case HID_STRING_ID_IPRODUCT: t = L"Fita de LED (FHub)"; break;
    case HID_STRING_ID_ISERIALNUMBER: t = L"FHubLuz"; break;
    default: return STATUS_INVALID_PARAMETER;
    }
    return Responder(req, t, (wcslen(t) + 1) * sizeof(WCHAR));
}

// entrega o estado novo a quem estiver esperando; mudanças sem ninguém esperando se juntam numa só
static VOID Avisar(Contexto *c)
{
    WDFREQUEST req; RelEstado e; NTSTATUS s;
    if (c->luz.avisada == c->luz.seq || !NT_SUCCESS(WdfIoQueueRetrieveNextRequest(c->espera, &req))) return;
    LuzLer(&c->luz, 7, (u8 *)&e, sizeof e);
    s = Responder(req, &e, sizeof e);
    if (NT_SUCCESS(s)) c->luz.avisada = c->luz.seq;
    WdfRequestComplete(req, s);
}

VOID AoPedir(WDFQUEUE fila, WDFREQUEST req, size_t saida, size_t entrada, ULONG codigo)
{
    Contexto *c = PegarContexto(WdfIoQueueGetDevice(fila));
    NTSTATUS s = STATUS_NOT_IMPLEMENTED; void *buf = NULL; size_t tam = 0; UCHAR *id = NULL; u32 n;
    UNREFERENCED_PARAMETER(saida); UNREFERENCED_PARAMETER(entrada);

    switch (codigo) {
    case IOCTL_HID_GET_DEVICE_DESCRIPTOR: {
        HID_DESCRIPTOR d = { 0 };
        d.bLength = sizeof d; d.bDescriptorType = HID_HID_DESCRIPTOR_TYPE; d.bcdHID = 0x0111; d.bNumDescriptors = 1;
        d.DescriptorList[0].bReportType = HID_REPORT_DESCRIPTOR_TYPE; d.DescriptorList[0].wReportLength = sizeof Descritor;
        s = Responder(req, &d, sizeof d); break;
    }
    case IOCTL_HID_GET_REPORT_DESCRIPTOR: s = Responder(req, Descritor, sizeof Descritor); break;
    case IOCTL_HID_GET_DEVICE_ATTRIBUTES: {
        HID_DEVICE_ATTRIBUTES a = { 0 };
        a.Size = sizeof a; a.VendorID = LUZ_VID; a.ProductID = LUZ_PID; a.VersionNumber = LUZ_VERSAO;
        s = Responder(req, &a, sizeof a); break;
    }
    case IOCTL_HID_GET_STRING: s = Texto(req); break;
    case IOCTL_HID_READ_REPORT:
        s = WdfRequestForwardToIoQueue(req, c->espera);
        if (NT_SUCCESS(s)) { Avisar(c); return; }
        break;
    case IOCTL_UMDF_HID_GET_FEATURE: // id no buffer de entrada, relatório no de saída
        s = WdfRequestRetrieveInputBuffer(req, 1, (void **)&id, NULL);
        if (NT_SUCCESS(s)) s = WdfRequestRetrieveOutputBuffer(req, 1, &buf, &tam);
        if (!NT_SUCCESS(s)) break;
        n = LuzLer(&c->luz, *id, (u8 *)buf, (u32)tam);
        if (n) WdfRequestSetInformation(req, n); else s = STATUS_INVALID_PARAMETER;
        break;
    case IOCTL_UMDF_HID_SET_FEATURE: // relatório (já com o id) no buffer de entrada
        s = WdfRequestRetrieveInputBuffer(req, 1, &buf, &tam);
        if (!NT_SUCCESS(s)) break;
        n = LuzEscrever(&c->luz, (const u8 *)buf, (u32)tam);
        if (n) WdfRequestSetInformation(req, n); else s = STATUS_INVALID_PARAMETER;
        break;
    }
    WdfRequestComplete(req, s);
    if (codigo == IOCTL_UMDF_HID_SET_FEATURE) Avisar(c);
}
