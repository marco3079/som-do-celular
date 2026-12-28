# Som do Celular

O som do celular sai no PC, pela rede. No Windows é um executável de cerca de 115 KB, sem instalação, feito para ficar aberto durante o jogo.

| Fonte | O que toca | Precisa de |
|---|---|---|
| **App Android** (10 ou mais novo) | Som de outros apps | APK |
| **App iPhone** (iOS 16 ou mais novo) | Som de outros apps, pela Transmissão de Tela | App instalado |
| **Página web** | Arquivos de áudio/vídeo e microfone | Só o navegador |
| **Bluetooth** | Som de mídia de todos os apps, em iPhone e Android, sem app | Bluetooth no PC e Windows 10 2004 ou mais novo |
| **Cabo** | Tudo que sai pela saída de fone | Entrada de áudio no PC |

> **Ainda não testado em celulares reais.** O executável e a página foram testados no PC. Os apps compilam e passam nas verificações, mas falta o teste em aparelhos.

## Usar

1. Baixe `SomDoCelular.exe` em [Releases](../../releases) e abra. Na primeira vez, permita o acesso no Firewall do Windows, no tipo de rede que você usa (privada ou pública).
2. Com o celular na mesma rede, aponte a câmera para o QR Code.
3. O navegador avisa que a conexão não é particular, porque o certificado é criado no seu próprio PC. Avance para abrir a página.
4. Escolha um arquivo, ligue o microfone ou toque em **Abrir no app**.

A tela principal mostra os modos de uso e o que está tocando. Clique em um deles ou use as abas: **Wi-Fi / rede**, **Bluetooth** e **Cabo**. A página também separa os modos em abas; trocar de aba não interrompe o som.

**Ligou um fone, cabo, adaptador ou mudou de rede?** Clique em **Atualizar dispositivos**. O que estava escolhido continua escolhido.

**Versão nova:** o programa consulta o GitHub ao abrir e uma vez por dia. Se houver uma nova, aparece um link no rodapé da janela; ele não baixa nada sozinho.

Fechar a janela mantém o programa perto do relógio. Clique no ícone para abrir o menu: conectar o celular, escolher a saída e o volume, preferências e sair.

**O navegador ou o Windows bloqueou o download?** O executável ainda não tem assinatura digital, então o Chrome, o Edge e o SmartScreen avisam que o arquivo é pouco conhecido. Isso é diferente de detectar vírus. Não desligue o antivírus: confira o SHA-256 informado na página da versão ou [compile você mesmo](#compilar), o que leva alguns segundos.

```powershell
Get-FileHash .\SomDoCelular.exe
```

**Fora de casa:** instale o [Tailscale](https://tailscale.com) no PC e no celular e escolha a rede Tailscale na janela. Não abra a porta no roteador.

## Bluetooth

O PC age como uma caixa de som Bluetooth.

1. No PC, abra as configurações de Bluetooth do Windows. No celular, pareie com o nome do PC.
2. Na janela do programa, escolha o celular e clique em **Conectar**. A página web também tem esse botão.
3. Na próxima vez, o programa tenta reconectar sozinho.

O som vai direto para a saída padrão do Windows: os controles **Tocar em**, **Volume** e **Buffer** não valem para ele. O atraso é o do Bluetooth, normalmente bem maior que o do Wi-Fi. Chamadas não passam, porque usam outro perfil Bluetooth.

A conexão com um celular ainda não foi testada: o PC de desenvolvimento não tem adaptador.

## Atraso

1 ms não é possível sem fio: só juntar um pacote de áudio leva 5 ms. O programa usa o menor buffer que a rede aguenta e se ajusta sozinho.

Medido no próprio PC, do envio até a saída de áudio, já descontado o atraso do dispositivo virtual usado no teste:

| Caminho | Atraso somado pelo programa |
|---|---|
| UDP (apps) | cerca de 2 a 11 ms |
| WebSocket com TLS (página) | cerca de 8 ms |

A isso se somam o Wi-Fi, a captura do celular (no iPhone, blocos de cerca de 23 ms) e o fone. Para o menor atraso, ligue o PC no cabo de rede e use Wi-Fi de 5 GHz no celular.

**Uso do PC:** cerca de 1% de um núcleo tocando, 0% parado (o dispositivo de áudio é fechado) e perto de 50 MB de RAM.

## Limites

- **Todo o som pelo navegador:** a página tenta pelo compartilhamento de tela e funciona quando o navegador entrega o áudio, como o Chrome e o Edge no Windows. Nos celulares, segundo a [tabela da MDN](https://developer.mozilla.org/docs/Web/API/MediaDevices/getDisplayMedia#browser_compatibility), o Chrome do Android não tem o recurso e o Safari do iOS 27 compartilha só a imagem. Neles, use o app.
- Alguns apps, como streaming com proteção, bloqueiam a captura. Ligações não são capturadas.
- Toca uma fonte por vez: a última a conectar assume.

## Segurança

- Só toca quem tem o código do QR. Para trocá-lo: ícone perto do relógio → **Preferências** → **Trocar código de acesso**.
- A página usa HTTPS. Os apps autenticam cada pacote com HMAC-SHA256, mas **o áudio deles não é criptografado**: em rede pública, use o Tailscale.
- O áudio não passa por servidores. A única consulta externa é a verificação de versão no GitHub. Veja a [política de privacidade](PRIVACIDADE.md).

## Compilar

**PC** (usa o compilador que já vem no Windows):

```powershell
powershell -ExecutionPolicy Bypass -File pc\build.ps1
```

Com `-Teste`, gera também o `Teste.exe`, que mede o atraso de ponta a ponta.

**Android:** `cd apps/android && ./gradlew assembleDebug`

**iPhone:** com [xtool](https://github.com/xtool-org/xtool), `cd apps && xtool dev build`. Para a App Store, use `apps/ios/gerar_ipa.py`.
