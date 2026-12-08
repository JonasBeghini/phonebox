# Widget Webcam do telefone

Especificação para implementação sobre `395b0ed9`. O resultado esperado é ver a imagem ao vivo do telefone em uma chamada no Windows. O usuário habilita o recurso no computador, toca em **Iniciar webcam** no telefone e seleciona **OBS Virtual Camera** no aplicativo da chamada. **Parar** libera a câmera física mesmo se o OBS tiver travado.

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

O caminho de dados é câmera → codificador H.264 do Android → socket exclusivo via ADB → decodificador Media Foundation → janela do agente → fonte do OBS → câmera selecionável na chamada. O widget transporta apenas comandos e estado. O agente não precisa expor imagens por HTTP, salvar quadros ou instalar um driver. Essa escolha implementa a opção de fonte OBS prevista no [roadmap](ROADMAP.md) e na [issue original](https://github.com/ersinkoc/phonebox/issues/661).

## Sequência de implementação

### 1. Provar o caminho de mídia antes de construir o widget

Trabalhar primeiro em um protótipo local do alvo Windows. Usar `agent/PhoneBox.Agent/PhoneMic.cs`, `PhoneMicStream.cs` e `PhoneDeviceSetup.cs` como referência para localizar ADB, validar o JAR e estabelecer o forward. Separar somente a preparação comum e serializar o push por aparelho. Gerar um SCID exclusivo por sessão, usar porta local alocada pelo ADB e selecionar explicitamente o serial do telefone autorizado. Cada captura é dona de seu processo, socket e forward. Encerrar somente esses recursos.

Invocar o mesmo entry point Java e versão de `ScrcpyAudio.ServerCommand`. Construir internamente as opções `video=true video_source=camera video_codec=h264 audio=false control=false tunnel_forward=true cleanup=false power_on=false`, mais `scid`, `camera_facing`, `camera_size` e `camera_fps` validados. Executar ADB com `ProcessStartInfo.ArgumentList`. Manter os metadados padrão ligados. Separar stderr do fluxo de mídia e limitar sua retenção. Exercitar também o microfone durante a captura para provar que as duas sessões podem coexistir.

Criar um leitor de vídeo testável com `Stream`. Ler exatamente o byte inicial de aceitação, 64 bytes de nome e o identificador de codec de 4 bytes big-endian. Aceitar H.264 e tratar os códigos de erro antes de ler quadros. Em cada cabeçalho de 12 bytes examinar primeiro o bit mais significativo. Se for 1, é pacote de sessão com largura e altura nos dois últimos uint32 e nenhum payload. Se for 0, extrair config, keyframe, PTS de 61 bits e tamanho uint32. Validar dimensões e tamanho antes da alocação (limites propostos de 1920 × 1920 e 8 MiB por pacote). Cobrir leituras fragmentadas, EOF e cancelamento. O parser PCM atual tem formato e limites diferentes. [Protocolo da versão fixada](https://github.com/Genymobile/scrcpy/blob/v5.0.1/doc/develop.md)

No alvo Windows, inicializar Media Foundation e instanciar `CLSID_CMSH264DecoderMFT`. Configurar entrada `MFVideoFormat_H264`, alimentar unidades de acesso Annex B com SPS/PPS disponíveis antes do IDR e converter PTS de microssegundos para unidades de 100 ns. Negociar saída NV12. Drenar `ProcessOutput` até `MF_E_TRANSFORM_NEED_MORE_INPUT`, tratar backpressure e renegociar em `MF_E_TRANSFORM_STREAM_CHANGE`. Converter NV12 em BGRA respeitando stride e área visível. Apresentar na thread WinForms somente o último quadro **já decodificado**, com no máximo uma atualização de pintura pendente. Em mudança de sessão reinicializar o estado do decodificador e aguardar configuração e keyframe. Liberar samples, buffers, objetos COM e bitmaps ao sair. Isolar interop em arquivo Windows conforme `PhoneBox.Agent.csproj`. [Decodificador H.264 da Microsoft](https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-decoder)

**Critério para seguir:** numa máquina real, mostrar uma chamada recebendo a imagem, confirmar a orientação com texto legível, desligar e reabrir a câmera pelo app de câmera do Android. Registrar versões, resolução, fps e atraso observado. Se só houver imagem na janela ou no preview do OBS, a prova ainda está pendente.

### 2. Integrar sessão, configuração e autorização

Criar `PhoneWebcam` como serviço singleton do agente, com implementação de captura Windows e retorno `unsupported` nos demais alvos. Modelar `disabled / unavailable / ready / starting / streaming / stopping / error`. Serializar transições, associar cada início a uma geração e descartar callbacks antigos. Start repetido do mesmo dono retorna a sessão atual. Stop repetido é sucesso. Um stop durante o início cancela o primeiro quadro pendente. Aplicar timeout proposto de 10 s para primeiro quadro e de 5 s sem vídeo. Limpar tudo em `finally`, inclusive após erro parcial.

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
| Compatibilidade | Compilar ambos os TFMs do agente no Windows. Rodar `dotnet test agent/PhoneBox.Agent.Tests`, `python tools/check-release.py` e a suíte Playwright conforme [DEVELOPMENT](DEVELOPMENT.md). Se mudar o APK, executar também `.\gradlew.bat lintDebug assembleDebug` dentro de `android`. |
| Aceite físico | Rodar 10 min a 720p30, medir fps apresentado e atraso filmando cronômetro e retorno lado a lado. Metas propostas de pelo menos 24 fps e mediana até 400 ms. Registrar resultado real, uso de CPU e se houve crescimento contínuo de memória. |
| Recuperação | Testar câmera ocupada e lente ausente, desconectar e reconectar, encerrar OBS, fechar a janela, revogar o controle e executar 10 ciclos iniciar/parar com o microfone ativo. Após stop, câmera disponível para outro app, nenhum forward órfão e nenhuma imagem residual no destinatário. |

Entregar os incrementos na ordem acima. No relatório de cada incremento listar arquivos alterados, testes executados e evidência de aceite. Mock e teste de parser validam o contrato, mas a compatibilidade com aplicativos de reunião exige teste real.

## Trilha para aparelhos Android 5–11

Se o aparelho prioritário for anterior à API 31, substituir a etapa de captura scrcpy por um protótipo no APK antes de desenvolver o painel. Usar Camera2 com `CameraManager`, consultar lentes e tamanhos suportados e alimentar a superfície de entrada de um encoder AVC do `MediaCodec`. Pedir permissão CAMERA na Activity visível quando exigida, oferecer Parar no telefone e encerrar na perda da Activity, revogação da permissão ou queda da conexão. Para este caminho, criar um transporte binário com backpressure pelo túnel USB autenticado e TLS fixado já usado por `AgentLink.kt`. Reservar uma sessão curta vinculada ao aparelho após o gesto e enviar configuração AVC e unidades de acesso com PTS em mensagens de tamanho limitado. Normalizar Annex B na entrada do decodificador compartilhado. Validar em aparelho físico as combinações reais de câmera e encoder e a convivência com o painel antes de assumir 720p. Essa trilha requer alterações nativas, teste de permissões e dimensionamento próprios. [Camera2](https://developer.android.com/reference/android/hardware/camera2/package-summary) · [MediaCodec](https://developer.android.com/reference/android/media/MediaCodec)
