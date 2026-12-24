# FHub

Fita de LED, ventilador, lâmpada e inicialização do Windows num programa só.

Existe também a [versão para Linux](https://github.com/finjackin1/FHub-linux).

## O que ele faz

- **Fita (AmbiSync):** a fita de LED atrás do monitor acompanha as cores da tela. Também apaga e acende os monitores.
- **Ventilador (VentiladorArno):** velocidades, timer, rotinas e agenda pelo Bluetooth.
- **Lâmpada (LightWireless):** liga, desliga, intensidade e temperatura pela rede de casa.
- **Inicialização (Largada):** tira programas da fila lenta do Windows e abre pelo Agendador de Tarefas.
- **Atalhos de teclado** e ícone na bandeja para tudo isso.

Cada parte é um `.dll` na pasta `programas`. A que você não usa pode ser desativada.

## Aparelhos

Foi feito para estes modelos. Outros podem não funcionar.

| Parte | Aparelho |
|---|---|
| Fita | Robobloq USB (`1A86:FE07`) |
| Ventilador | Arno Ultra Silence Force com Bluetooth |
| Lâmpada | Elgin Smart 15W (Tuya, protocolo local 3.5) |

## Como usar

1. Baixe `FHub-win-x64.zip` em [Releases](https://github.com/finjackin1/FHub/releases).
2. Extraia a pasta num lugar com permissão de escrita, fora de `Arquivos de Programas`. Os ajustes ficam nela.
3. Abra `FHub.exe`. Não precisa instalar nada. O Windows pode alertar na primeira vez porque o programa não tem assinatura digital.

**Lâmpada:** na aba dela, digite o User Code do app Smart Life ou Tuya Smart e escaneie o QR com o app. Esse login ainda não foi testado do começo ao fim. A internet só é usada nesse passo; depois o controle é local.

A chave da lâmpada fica em `dados\lightwireless\config.json`. Não compartilhe esse arquivo.

## Requisitos

- Windows 10 versão 2004 ou mais novo, 64 bits.
- Bluetooth no PC, só para o ventilador.

## Como compilar

Precisa do [SDK do .NET 10](https://dotnet.microsoft.com/download).

```
git clone https://github.com/finjackin1/FHub.git
cd FHub
powershell -ExecutionPolicy Bypass -File ferramentas\empacotar.ps1
```

O programa sai em `dist\FHub`, e o script roda o autoteste no fim.

## Licença

GPLv3, veja [LICENSE](LICENSE). Componentes de terceiros em [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

O FHub não tem ligação com os fabricantes dos aparelhos.
