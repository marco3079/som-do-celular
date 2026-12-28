<div align="center">

<img src="apps/ios/icone.png" width="88" alt="">

# Som do Celular

**O áudio do seu celular, tocando no PC.**

Um executável leve para Windows que recebe o som pela rede, por Bluetooth ou por cabo.

[![Versão](https://img.shields.io/github/v/release/marco3079/som-do-celular?include_prereleases&label=vers%C3%A3o&color=2ea878)](https://github.com/marco3079/som-do-celular/releases)
![Windows 10 e 11](https://img.shields.io/badge/Windows-10%20%7C%2011-3b4252)
![Android 10 ou mais novo](https://img.shields.io/badge/Android-10%2B-3b4252)
![iOS 16 ou mais novo](https://img.shields.io/badge/iOS-16%2B-3b4252)

[**Baixar**](https://github.com/marco3079/som-do-celular/releases) · [Como usar](#como-usar) · [Desempenho](#desempenho) · [Limitações](#limitações) · [Compilar](#compilar)

<img src="docs/janela.png" width="600" alt="Tela principal no Windows, com os modos Wi-Fi / rede, Bluetooth e Cabo e o que está tocando no momento">

</div>

> [!IMPORTANT]
> **Versão de testes.** O programa e a página foram testados no PC. Celulares reais, Bluetooth e entrada por cabo ainda não foram testados.

## Destaques

- **Leve:** cerca de 115 KB, sem instalação. Usa perto de 1% de um núcleo do processador enquanto toca.
- **Atraso baixo:** na rede, o programa soma cerca de 2 a 11 ms ao caminho do áudio.
- **Sem app para começar:** leia o QR Code e use a página web.
- **Privado:** o áudio vai direto do celular para o PC, sem passar por servidores.

## Modos de uso

| Modo | O que toca | Requisitos | Situação |
|---|---|---|---|
| **Página web** | Arquivos de áudio e vídeo, microfone | Navegador na mesma rede | Testada no PC |
| **App Android** | Som de outros apps | Android 10 ou mais novo | Compila; falta testar em aparelho |
| **App iPhone** | Som de outros apps | iOS 16 ou mais novo | Compila; ainda sem versão para baixar |
| **Bluetooth** | Som de mídia dos apps, sem instalar nada no celular | Bluetooth no PC e Windows 10 2004 ou mais novo | Falta testar a conexão |
| **Cabo** | O que sai pela saída de fone | Entrada de áudio no PC | Falta testar |

## Como usar

<img src="docs/pagina.png" width="230" align="right" alt="Página no celular, com as opções Todo o som do celular, Arquivos, Microfone e Bluetooth">

### Pela rede

1. Baixe o `SomDoCelular.exe` na [página de versões](https://github.com/marco3079/som-do-celular/releases) e abra.
2. Se o Firewall do Windows perguntar, permita o acesso no tipo de rede que você usa.
3. Com o celular na mesma rede, abra a aba **Wi-Fi / rede** e aponte a câmera para o QR Code.
4. O navegador avisa que a conexão não é particular, porque o certificado é criado no seu próprio PC. Avance para abrir a página.
5. Escolha o que tocar.

### Por Bluetooth

1. Pareie o celular com o PC nas configurações de Bluetooth do Windows.
2. Na aba **Bluetooth**, escolha o celular e clique em **Conectar**.

O som sai no dispositivo padrão do Windows, sem usar as opções de saída, volume e buffer do programa.

### Por cabo

1. Ligue a saída de fone do celular na entrada de áudio do PC.
2. Na aba **Cabo**, escolha essa entrada.

<br clear="right">

### No dia a dia

- **Segundo plano:** fechar a janela mantém o programa perto do relógio. Clique no ícone para abrir o menu.
- **Dispositivo novo:** ligou um fone, um adaptador ou mudou de rede? Clique em **Atualizar dispositivos**.
- **Versão nova:** o programa avisa no rodapé da janela. Ele não baixa nada sozinho.
- **Fora de casa:** instale o [Tailscale](https://tailscale.com) no PC e no celular e escolha essa rede na janela. Não abra a porta no roteador.

<details>
<summary><b>O navegador ou o Windows bloqueou o download?</b></summary>

<br>

O executável ainda não tem assinatura digital, então o Chrome, o Edge e o SmartScreen podem avisar que o arquivo é pouco conhecido. Isso é diferente de detectar um vírus.

Não desligue o antivírus. Confira se o código abaixo é igual ao SHA-256 informado na página da versão ou [compile você mesmo](#compilar).

```powershell
Get-FileHash .\SomDoCelular.exe
```

</details>

## Desempenho

Medido no próprio PC, do envio até a saída de áudio, sem contar o atraso do dispositivo virtual usado no teste:

| Caminho | Atraso somado pelo programa |
|---|---|
| Apps (UDP) | cerca de 2 a 11 ms |
| Página web (WebSocket com TLS) | cerca de 8 ms |

| Uso do PC | Tocando | Parado |
|---|---|---|
| Processador | cerca de 1% de um núcleo | 0% |
| Memória | cerca de 60 MB | cerca de 50 MB |

O atraso total também inclui o Wi-Fi, a captura no celular e o fone. Por isso, 1 ms não é possível sem fio. Para reduzir ao máximo, ligue o PC no cabo de rede e use Wi-Fi de 5 GHz no celular.

## Limitações

- **Som de outros apps pela página:** depende de o navegador entregar o áudio ao compartilhar a tela, como fazem o Chrome e o Edge no Windows. Os navegadores de celular [não entregam](https://developer.mozilla.org/docs/Web/API/MediaDevices/getDisplayMedia#browser_compatibility); neles, use o app ou o Bluetooth.
- **Apps protegidos:** alguns, como os de streaming, podem bloquear a captura.
- **Chamadas:** não são transmitidas, nem pelos apps nem por Bluetooth.
- **Uma fonte por vez:** a última a conectar assume o som.

## Segurança e privacidade

- **Acesso:** só envia som quem tem o código do QR. Para trocá-lo, use o menu do ícone, em **Preferências → Trocar código de acesso**.
- **Página web:** usa HTTPS.
- **Apps:** cada pacote é autenticado com HMAC-SHA256, mas **o áudio não é criptografado**. Em redes públicas, use o Tailscale.
- **Internet:** a única consulta externa do programa é a verificação de versão no GitHub.

Leia a [política de privacidade](PRIVACIDADE.md).

## Compilar

**Windows.** Usa o compilador que já vem no sistema; não é preciso instalar nada.

```powershell
powershell -ExecutionPolicy Bypass -File pc\build.ps1
```

O executável sai em `pc\dist`. Com `-Teste`, o script gera também o `Teste.exe`, que mede o atraso.

**Android.** Requer o Android SDK e o JDK.

```bash
cd apps/android
./gradlew assembleDebug
```

**iPhone.** Requer o [xtool](https://github.com/xtool-org/xtool).

```bash
cd apps
xtool dev build
```

### Estrutura

| Pasta | Conteúdo |
|---|---|
| [`pc/src`](pc/src) | Programa do Windows, em C# |
| [`pc/web`](pc/web) | Página aberta no celular |
| [`apps/android`](apps/android) | App Android, em Java |
| [`apps/Sources`](apps/Sources) | App iPhone, em Swift |

## Suporte

Encontrou um problema ou tem uma sugestão? [Abra uma issue](https://github.com/marco3079/som-do-celular/issues) e informe a versão do programa, o modelo do celular e o modo de uso.
