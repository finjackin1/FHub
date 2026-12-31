# FHub

Monitores, ventilador, lâmpada e inicialização do Windows num programa só. E um programinha separado para a fita de LED.

Existe também a [versão para Linux](https://github.com/finjackin1/FHub-linux).

## O que ele faz

- **Monitores (AmbiSync):** apaga e acende os monitores.
- **Ventilador (VentiladorArno):** velocidades, timer, rotinas e agenda pelo Bluetooth.
- **Lâmpada (LightWireless):** liga, desliga, intensidade e temperatura pela rede de casa.
- **Inicialização (Largada):** tira programas da fila lenta do Windows e abre pelo Agendador de Tarefas.
- **Atalhos de teclado** e ícone na bandeja para tudo isso.

Cada parte é um `.dll` na pasta `programas`. A que você não usa pode ser desativada.

## Aparelhos

Foi feito para estes modelos. Outros podem não funcionar.

| Parte | Aparelho |
|---|---|
| Fita | Robobloq USB para monitor de 27" (`1A86:FE07`, 65 LEDs) |
| Ventilador | Arno Ultra Silence Force com Bluetooth |
| Lâmpada | Elgin Smart 15W (Tuya, protocolo local 3.5) |

## Como usar

1. Baixe `FHub-win-x64.zip` em [Releases](https://github.com/finjackin1/FHub/releases).
2. Extraia a pasta num lugar com permissão de escrita, fora de `Arquivos de Programas`. Os ajustes ficam nela.
3. Abra `FHub.exe`. Não precisa instalar nada. O Windows pode alertar na primeira vez porque o programa não tem assinatura digital.

**Lâmpada:** na aba dela, digite o User Code do app Smart Life ou Tuya Smart e escaneie o QR com o app. Esse login ainda não foi testado do começo ao fim. A internet só é usada nesse passo; depois o controle é local.

A chave da lâmpada fica em `dados\lightwireless\config.json`. Não compartilhe esse arquivo.

**Fita de LED (`FitaWindows.exe`):** é separada do FHub. **Só serve para esta fita exata: Robobloq USB de 27", com 65 LEDs** (17 na direita, 31 em cima, 17 na esquerda, começando embaixo à direita). Em outro tamanho ou modelo as cores saem no lugar errado ou a fita nem acende. A fita segue as cores do monitor principal. O ícone perto do relógio escolhe o modo (Filme, Jogo ou Vivo), a luz fraquinha em cena escura e a cor da parede. Compile o `fonte\FitaWindows` com `cargo build --release` e deixe o `.exe` abrindo com o Windows.

**Fita na Iluminação Dinâmica (opcional, experimental, Windows 11 22H2 ou mais novo):** o driver virtual `FHubLuz` faz a fita aparecer em Configurações > Personalização > Iluminação Dinâmica. Com a chave da fita ligada lá, valem as cores do Windows; desligada, a fita segue a tela. Sem o driver, ela segue a tela sempre. Compile com `ferramentas\compilar-driver.ps1` (precisa do MSVC e do WDK) e, como administrador, rode `dist\driver\driver-instalar.ps1`. Ele põe um certificado local na lista de confiança do Windows e apaga a chave privada. Para desfazer, `driver-remover.ps1`.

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
