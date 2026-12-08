# Widget Webcam do telefone

## Extensão Wi-Fi

Com **Allow webcam over Wi-Fi ADB** habilitado, o agente aceita também o transporte de rede do ADB selecionado em **Phone to use**. O APK usa o mesmo túnel reverso com TLS e autenticação por chave do aparelho. O agente valida o tipo de transporte informado pelo ADB, mantém a seleção vinculada ao aparelho autenticado e cancela a sessão quando o vínculo ou a autorização é revogado. O fluxo H.264, a janela do PhoneBox e a saída OBS continuam compartilhados com o USB. O usuário inicia a captura novamente após uma desconexão. [Configuração do Wi-Fi](../docs/SETUP.md#use-the-webcam-over-wi-fi)

Especificação para implementação sobre `395b0ed9`. O resultado esperado é ver a imagem ao vivo do telefone em uma chamada no Windows. O usuário habilita o recurso no computador, toca em **Iniciar webcam** no telefone e seleciona **OBS Virtual Camera** no aplicativo da chamada. **Parar** libera a câmera física mesmo se o OBS tiver travado.

## Ponto de partida para continuar neste chat

A raiz Git é `C:\Projetos\PhoneBox\repo`, a branch de trabalho é `spec/phone-webcam` e este arquivo concentra a especificação. A pasta irmã `..\install` contém uma distribuição anterior. Desenvolver e testar o agente e o APK do checkout. A troca de modelo pode continuar nesta mesma branch. Começar com `git status -sb` e `git diff --stat upstream/main...HEAD` para reconhecer trabalho já feito. No momento da redação há apenas documentação e nenhuma validação física registrada.

**Primeira unidade de trabalho.** Identificar o alvo com `adb devices -l` e `adb -s SERIAL shell getprop ro.build.version.sdk`, substituindo SERIAL pelo aparelho escolhido. Sem aparelho disponível, avançar com o parser 5.0.1, fixtures sintéticas, máquina de estados e builds. Registrar a prova física como pendente. Para API 31+ seguir a sequência numerada abaixo. Para um alvo confirmado com API 21–30, usar o capturador da última seção e conservar o mesmo contrato de controle, janela do agente e saída OBS.

## Mapa de integração no projeto

| Entrega | Arquivos e convenções existentes |
|---|---|
| Serviço e transporte | Em `agent/PhoneBox.Agent/`, seguir o registro `AddMonitor<PhoneMic>` de `Program.cs`. Rotas, monitor e desligamento geral devem resolver a mesma instância de `PhoneWebcam`. Seguir o isolamento por `#if WINDOWS` de `PhoneMic.Windows.cs` para compilar o alvo portátil. Concentrar o parser de bytes em arquivo próprio testável neste alvo. |
| Autorização USB | `UsbLink.Allowed(method, path)` já delega rotas comuns a `Lan.AllowedOverLan`. Adicionar as exceções específicas da webcam a `UsbLink.Allowed` e conferir o método na própria rota. Usar `UsbLink.SerialsOf(authorization)` para resolver os candidatos e validar o transporte físico. Um header de identificação fornecido pelo painel, sozinho, não comprova posse. |
| Desligamento geral | Estender `MicsCameraOff` em `ControlDeck.cs` e cobrir o resultado em `ControlDeckPanicTests.cs`. Executar a parada local mesmo se falhar o mute ou o envio de `StopVirtualCam`. Preservar o retorno existente de cada operação e explicitar falha parcial. |
| Editor e configuração | Em `agent/PhoneBox.Agent/`, manter coerentes `Config.cs`, `config.default.json`, `config.default.linux.json`, `config.default.macos.json`, `widgets.json` e `settings.html`. Testar salvar, reabrir e carregar configuração anterior sem a nova chave. |
| Painel Android | Criar `android/app/src/main/assets/www/widgets/phone-webcam.js`, registrar `W['phone-webcam']` via `registry.js`, importar o módulo em `main.js` e acrescentar a entrada em `WIDGET_ICONS` no mesmo arquivo. Usar os helpers de DOM, tradução e chamadas ao agente já empregados pelos widgets, renderizar texto com `textContent` e preservar compatibilidade com Chromium 83. |
| Testes e documentação de uso | Usar `agent/PhoneBox.Agent.Tests/UsbLinkTests.cs` e `PhoneMicTests.cs` como referência. Criar casos da webcam ao lado deles e em `tools/ui-tests/phone-webcam.spec.js`. Na implementação, documentar a preparação em `docs/SETUP.md`, o uso em `docs/GUIDE.md` e o tratamento dos dados em `PRIVACY.md`. |

## Escopo e compatibilidade

| Requisito da primeira versão | Como verificar |
|---|---|
| Windows com sessão gráfica, agente .NET 10 para Windows e decodificador H.264 do Media Foundation | O assistente de configuração instancia o decodificador e informa quando o componente de mídia está ausente. |
| Android 12 ou superior (API 31+), câmera utilizável e depuração USB autorizada | Consultar o SDK e enumerar as câmeras do aparelho escolhido. Verificar a capacidade real de captura no primeiro início. |
| Cabo USB de dados e Platform Tools disponíveis ao agente | Confirmar um transporte USB físico online. O ADB sem fio também pode aparecer em `adb devices`. |
| scrcpy-server 5.0.1 oficial | Usar o arquivo e o SHA-256 já previstos para o microfone. Compartilhar a preparação do arquivo sem habilitar o microfone ou exigir VB-CABLE. |
| OBS Studio com captura de janela e câmera virtual disponíveis | Configurar uma fonte dedicada uma vez no PC e verificar o vídeo no seletor de câmera de um segundo aplicativo. WebSocket só é necessário para controles adicionais do OBS. |

O painel continua compatível com API 21. O UMIDIGI BISON de referência usa Android 11 e **precisa de outro capturador** para funcionar como webcam. Confirmar a versão do aparelho de destino antes de estimar a entrega. Se o alvo for API 21–30, usar a trilha Android ao fim desta spec. Linux, macOS, iOS, transporte Wi-Fi, áudio e câmera virtual nativa do Windows ficam para entregas independentes. [Aparelho de referência](../extras/umidigi-bison/README.md) · [Compatibilidade da câmera do scrcpy](https://github.com/Genymobile/scrcpy/blob/v5.0.1/doc/camera.md)

## Fluxo de uso e de vídeo

1. Em Settings › General, **Preparar webcam** verifica os requisitos e orienta a configuração do OBS. A autorização fica desligada por padrão. Preparar ou abrir o editor nunca liga o sensor.
2. Adicionar o widget `phone-webcam` à página do telefone e habilitar sua opção `control` no editor. Settings permite escolher lente traseira ou frontal. Começar com 1280 × 720 a 30 fps. Oferecer 640 × 480 a 15 fps se anunciado pelo aparelho. Informar os modos indisponíveis antes de tentar capturar.
3. Ao tocar em **Iniciar**, mostrar “Conectando”. Só mostrar “Câmera do telefone ativa” após apresentar o primeiro quadro. O agente cria uma janela com título estável `PhoneBox Webcam`, área cliente contendo apenas o vídeo e proporção preservada. Manter a janela aberta e restaurada durante o uso.
4. No OBS, adicionar **Captura de janela**, selecionar esse título, exigir correspondência exata, capturar apenas a área cliente e desmarcar o cursor. Em **Câmera virtual**, escolher saída do tipo **Fonte** e essa captura. O usuário inicia a câmera virtual e escolhe **OBS Virtual Camera** no Teams, Zoom ou navegador. O status de captura do PhoneBox é independente do estado de transmissão do OBS. [Captura de janela](https://obsproject.com/kb/window-capture-sources) · [Saída por fonte](https://obsproject.com/kb/virtual-camera-guide)
5. Ao parar, apagar a imagem da janela imediatamente e encerrar a captura. Fechar a janela, desabilitar o recurso, revogar o widget ou desconectar o USB também encerra a sessão. A reconexão exige novo toque nesta versão. O controle geral **Mics off, camera off** deve encerrar também a captura do telefone, inclusive quando o OBS estiver indisponível.

O caminho de dados é câmera → codificador H.264 do Android → socket exclusivo via ADB → decodificador Media Foundation → janela do agente → fonte do OBS → câmera selecionável na chamada. O widget transporta apenas comandos e estado. O agente não precisa expor imagens por HTTP, salvar quadros ou instalar um driver. Essa escolha implementa a opção de fonte OBS prevista no [roadmap](../docs/ROADMAP.md) e na [issue original](https://github.com/ersinkoc/phonebox/issues/661).

## Sequência de implementação

### 1. Provar o caminho de mídia antes de construir o widget

Trabalhar primeiro em um protótipo local do alvo Windows. Usar `agent/PhoneBox.Agent/PhoneMic.cs`, `PhoneMicStream.cs` e `PhoneDeviceSetup.cs` como referência para localizar ADB, validar o JAR e estabelecer o forward. Separar somente a preparação comum e serializar o push por aparelho. Gerar um SCID exclusivo por sessão, usar porta local alocada pelo ADB e selecionar explicitamente o serial do telefone autorizado. Cada captura é dona de seu processo, socket e forward. Encerrar somente esses recursos.

Invocar o mesmo entry point Java e versão de `ScrcpyAudio.ServerCommand`. Construir internamente as opções `video=true video_source=camera video_codec=h264 audio=false control=false tunnel_forward=true cleanup=false power_on=false`, mais `scid`, `camera_facing`, `camera_size` e `camera_fps` validados. Executar ADB com `ProcessStartInfo.ArgumentList`. Manter os metadados padrão ligados. Separar stderr do fluxo de mídia e limitar sua retenção. Exercitar também o microfone durante a captura para provar que as duas sessões podem coexistir.

Criar um leitor de vídeo testável com `Stream`. Ler exatamente o byte inicial de aceitação, 64 bytes de nome e o identificador de codec de 4 bytes big-endian. Aceitar H.264 e tratar os códigos de erro antes de ler quadros. Em cada cabeçalho de 12 bytes examinar primeiro o bit mais significativo. Se for 1, é pacote de sessão com largura e altura nos dois últimos uint32 e nenhum payload. Se for 0, extrair config, keyframe, PTS de 61 bits e tamanho uint32. Validar dimensões e tamanho antes da alocação (limites propostos de 1920 × 1920 e 8 MiB por pacote). Cobrir leituras fragmentadas, EOF e cancelamento. O parser PCM atual tem formato e limites diferentes. [Protocolo da versão fixada](https://github.com/Genymobile/scrcpy/blob/v5.0.1/doc/develop.md)

No alvo Windows, inicializar Media Foundation e instanciar `CLSID_CMSH264DecoderMFT`. Configurar entrada `MFVideoFormat_H264`, alimentar unidades de acesso Annex B com SPS/PPS disponíveis antes do IDR e converter PTS de microssegundos para unidades de 100 ns. Negociar saída NV12. Drenar `ProcessOutput` até `MF_E_TRANSFORM_NEED_MORE_INPUT`, tratar backpressure e renegociar em `MF_E_TRANSFORM_STREAM_CHANGE`. Converter NV12 em BGRA respeitando stride e área visível. Apresentar na thread WinForms somente o último quadro **já decodificado**, com no máximo uma atualização de pintura pendente. Em mudança de sessão reinicializar o estado do decodificador e aguardar configuração e keyframe. Liberar samples, buffers, objetos COM e bitmaps ao sair. Isolar interop em arquivo Windows conforme `PhoneBox.Agent.csproj`. [Decodificador H.264 da Microsoft](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-decoder)

**Critério para seguir:** numa máquina real, mostrar uma chamada recebendo a imagem, confirmar a orientação com texto legível, desligar e reabrir a câmera pelo app de câmera do Android. Registrar versões, resolução, fps e atraso observado. Se só houver imagem na janela ou no preview do OBS, a prova ainda está pendente.

### 2. Integrar sessão, configuração e autorização

Criar `PhoneWebcam` como serviço singleton do agente, com implementação de captura Windows e resposta `state=unavailable`, `reason=unsupported-platform` nos demais alvos. Modelar `disabled / unavailable / ready / starting / streaming / stopping / error`. Serializar transições, associar cada início a uma geração e descartar callbacks antigos. Start repetido do mesmo dono retorna a sessão atual. Stop repetido é sucesso. Um stop durante o início cancela o primeiro quadro pendente. Aplicar timeout proposto de 10 s para primeiro quadro e de 5 s sem vídeo. Limpar tudo em `finally`, inclusive após erro parcial.

Em `Config.cs` e nos três `config.default*.json`, propor `phoneWebcam: { enabled: false, facing: "back", width: 1280, height: 720, fps: 30 }`. Normalizar configurações legadas e aceitar somente presets válidos. Configuração e preparação pertencem a `settings.html` e à superfície administrativa local. Excluir detalhes privados de `ToPublic()`. Registrar o serviço e rotas em `Program.cs`.

| Contrato proposto | Comportamento |
|---|---|
| `GET /api/phone-webcam` | Estado sanitizado para o solicitante, por exemplo `{"state":"ready","canStart":true,"canStop":false,"reason":null}`. Sem serial, caminho, imagem ou chave. |
| `POST /api/phone-webcam/start` | Corpo vazio. Revalidar autorização global, `control` no layout habilitado daquele aparelho e identidade do transporte. 202 ao iniciar, 200 se já ativo, 403 se bloqueado, 409 se ocupado ou indisponível. |
| `POST /api/phone-webcam/stop` | Corpo vazio. Permitir ao dono encerrar inclusive após revogação do controle. Devolver estado efetivo. Um segundo telefone não pode encerrar a sessão do primeiro. |
| `POST /api/phone-webcam/setup` | Exclusivo da administração local. Retornar diagnósticos por requisito. Preparar o servidor pelo mecanismo oficial existente somente após o clique explícito. |

Examinar `UsbLink.cs`, `Lan.cs` e o middleware de `Program.cs` antes de adicionar rotas. Autorizar os três endpoints do painel apenas no listener USB autenticado, com método exato. Vincular chave e transporte ao aparelho escolhido no PC, rejeitar serial de rede, ambiguidade entre transporte físico e sem fio e divergência entre solicitante e alvo. Não aceitar serial, caminho ou argumentos do cliente. Nunca adicionar setup à lista do telefone. Testar separadamente listener administrativo, USB, Wi-Fi e tentativa de um segundo painel. Registrar motivo de erro estruturado como `android-too-old`, `usb-required`, `camera-busy`, `decoder-unavailable` ou `no-frames`. Oferecer uma ação específica no painel para cada motivo.

### 3. Entregar o widget e o assistente

Adicionar entrada em `agent/PhoneBox.Agent/widgets.json`, renderer em `android/app/src/main/assets/www/widgets/`, registro junto aos módulos já carregados pelo painel e ícone em `WIDGET_ICONS`. Seguir `widgets/controls.js` para controles e [CONTRIBUTING](../CONTRIBUTING.md) para compatibilidade do WebView. Incluir rótulos localizáveis e estado sem bridge para preview. Consultar o estado apenas enquanto o widget estiver visível e cancelar polling ao desmontar. Remontar ou trocar de página nunca inicia captura. Atualizar mock em `tools/pages/demo.js`, contagem no README, guia de configuração e descrição de privacidade (vídeo local, entrega ao aplicativo escolhido pelo usuário). Demonstrar com dados sintéticos no editor.

### 4. Verificar a entrega

| Camada | Evidência exigida |
|---|---|
| Agente | Testes em `agent/PhoneBox.Agent.Tests` para framing, tamanhos inválidos, stop concorrente, sessão antiga, timeout, política por aparelho e liberação do forward em cada falha. Usar streams sintéticos e transportes falsos. |
| Painel | Playwright em `tools/ui-tests` cobre dois cliques rápidos, ausência de bridge, acesso negado, erro de captura, desmontagem e restauração do estado real após remontar. |
| Compatibilidade | Compilar ambos os TFMs do agente no Windows. Rodar `dotnet test agent/PhoneBox.Agent.Tests`, `python tools/check-release.py` e a suíte Playwright conforme [DEVELOPMENT](../docs/DEVELOPMENT.md). Se mudar o APK, executar também `.\gradlew.bat lintDebug assembleDebug` dentro de `android`. |
| Aceite físico | Rodar 10 min a 720p30, medir fps apresentado e atraso filmando cronômetro e retorno lado a lado. Metas propostas de pelo menos 24 fps e mediana até 400 ms. Registrar resultado real, uso de CPU e se houve crescimento contínuo de memória. |
| Recuperação | Testar câmera ocupada e lente ausente, desconectar e reconectar, encerrar OBS, fechar a janela, revogar o controle e executar 10 ciclos iniciar/parar com o microfone ativo. Após stop, câmera disponível para outro app, nenhum forward órfão e nenhuma imagem residual no destinatário. |

Entregar os incrementos na ordem acima. No relatório de cada incremento listar arquivos alterados, testes executados e evidência de aceite. Mock e teste de parser validam o contrato, mas a compatibilidade com aplicativos de reunião exige teste real.

### 5. Compilar, instalar e repetir o aceite

Usar .NET SDK 10, JDK 17, Android SDK Platform 35, Python 3 e Node 22. Executar em PowerShell a partir da raiz Git, conferindo a saída de cada comando. O widget JS é empacotado no APK mesmo quando toda a captura é implementada em C#.

```powershell
dotnet build agent/PhoneBox.Agent -f net10.0
dotnet build agent/PhoneBox.Agent -f net10.0-windows10.0.19041.0
dotnet test agent/PhoneBox.Agent.Tests
python tools/check-release.py
Push-Location android
.\gradlew.bat lintDebug assembleDebug
Pop-Location
Push-Location tools/ui-tests
npm ci
npx playwright install chromium
npx playwright test
Pop-Location
```

1. Para a demonstração sem hardware, executar `python tools/demo-server.py` e abrir o editor em `http://127.0.0.1:8790/settings/` e o painel em `http://127.0.0.1:8790/panel/`. Adicionar o widget pelo catálogo, salvar e conferir as transições simuladas.
2. Para o teste físico, usar um aparelho de teste com APK de assinatura compatível. Instalar o APK compilado com `adb -s SERIAL install -r android/app/build/outputs/apk/debug/app-debug.apk`. Em caso de conflito de assinatura, usar um aparelho ou build compatível para preservar os dados. Executar uma única instância do agente com `dotnet run --project agent/PhoneBox.Agent -f net10.0-windows10.0.19041.0`. Confirmar a conexão USB do painel antes do setup.
3. Fazer o fluxo descrito em **Fluxo de uso e de vídeo**. Testar com um segundo participante ou cliente que receba a chamada. Observar imagem em movimento, orientação e interrupção no destinatário. Para medir atraso de captura local, comparar relógio e preview local no mesmo registro; anotar separadamente o atraso da chamada, que inclui a rede.
4. Para desligar o recurso, parar a webcam e desativá-la em Settings. Confirmar que a câmera pode ser reaberta no telefone, que o restante do painel e o microfone continuam funcionando e que reiniciar o agente deixa a captura desligada.
5. No fechamento neste chat, informar commit testado, versão do Windows e do OBS, modelo/API do telefone, aplicativo receptor, preset, resultado dos testes e limitações observadas. O aceite físico permanece em aberto até haver imagem recebida e parada confirmada. Para produzir artefatos de distribuição depois do aceite, seguir o fluxo `.\scripts\build.ps1` da raiz e conferir os pacotes em `dist/`.

## Trilha para aparelhos Android 5–11

Se o aparelho prioritário for anterior à API 31, substituir a etapa de captura scrcpy por um protótipo no APK antes de desenvolver o painel. Usar Camera2 com `CameraManager`, consultar lentes e tamanhos suportados e alimentar a superfície de entrada de um encoder AVC do `MediaCodec`. Pedir permissão CAMERA na Activity visível quando exigida, oferecer Parar no telefone e encerrar na perda da Activity, revogação da permissão ou queda da conexão. Para este caminho, criar um transporte binário com backpressure pelo túnel USB autenticado e TLS fixado já usado por `AgentLink.kt`. Reservar uma sessão curta vinculada ao aparelho após o gesto e enviar configuração AVC e unidades de acesso com PTS em mensagens de tamanho limitado. Normalizar Annex B na entrada do decodificador compartilhado. Validar em aparelho físico as combinações reais de câmera e encoder e a convivência com o painel antes de assumir 720p. Essa trilha requer alterações nativas, teste de permissões e dimensionamento próprios. [Camera2](https://developer.android.com/reference/android/hardware/camera2/package-summary) · [MediaCodec](https://developer.android.com/reference/android/media/MediaCodec)
