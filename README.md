# Webcam Usage Monitor

![Platform](https://img.shields.io/badge/platform-Windows%2011-0078D6)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)
![License](https://img.shields.io/badge/license-MIT-green)
![Status](https://img.shields.io/badge/status-estável-brightgreen)

Utilitário de bandeja do sistema (System Tray) para Windows 11 24H2/25H2 que monitora,
em tempo real, quando qualquer webcam (USB ou integrada) está sendo utilizada por
qualquer aplicativo — como o LED físico de uma webcam.

Desenvolvido em C# / .NET 8 (WinForms), sem janela principal visível, sem dependências
comerciais e sem privilégios administrativos.

**Autor:** [Caio Cezar Queiroz](https://github.com/caiocezarq)

## Funcionalidades

- Detecta em tempo real início/fim de uso de webcam por qualquer aplicativo (Chrome,
  Teams, Zoom, Discord, OBS etc.), sem polling.
- Ícone de bandeja dinâmico: 🟢 livre / 🔴 em uso / ⚪ inicializando.
- Notificação Toast nativa do Windows a cada início/fim de uso.
- Histórico dos últimos 100 eventos, acessível pelo menu da bandeja.
- Configuração persistida em JSON (notificações, histórico, iniciar com o Windows).
- Resiliente a múltiplas webcams, troca de dispositivo e suspensão/retorno do sistema.
- Meta de recursos: CPU < 0,1% e RAM < 30 MB em repouso (sem polling ativo).

## Sumário

1. [Arquitetura](#1-arquitetura)
2. [Mecanismo de detecção escolhido — justificativa técnica](#2-mecanismo-de-detecção-escolhido--justificativa-técnica)
3. [Como compilar (Visual Studio 2022)](#3-como-compilar-visual-studio-2022)
4. [Como compilar (linha de comando)](#4-como-compilar-linha-de-comando)
5. [Como publicar como Single File (um único .exe)](#5-como-publicar-como-single-file-um-único-exe)
6. [Permissões necessárias](#6-permissões-necessárias)
7. [Limitações conhecidas da API utilizada](#7-limitações-conhecidas-da-api-utilizada)
8. [Referências oficiais da Microsoft](#8-referências-oficiais-da-microsoft)
9. [Contribuindo](#9-contribuindo)
10. [Licença](#10-licença)

---

## 1. Arquitetura

```
WebcamUsageMonitor.sln
└── WebcamUsageMonitor/
    ├── Program.cs              Ponto de entrada; instância única; bootstrap do WinForms
    ├── TrayApplication.cs      Form invisível: NotifyIcon, menu de contexto, WM_DEVICECHANGE/WM_POWERBROADCAST
    ├── CameraMonitor.cs        Núcleo do monitoramento (ConsentStore + RegNotifyChangeKeyValue)
    ├── CameraEvents.cs         DTOs/enums de eventos (CameraUsageEventArgs, CameraHistoryEntry, ...)
    ├── NotificationService.cs Toasts nativos do Windows (Windows.UI.Notifications)
    ├── HistoryManager.cs      Últimos 100 eventos, em memória + history.json
    ├── ConfigManager.cs       Configuração persistida em config.json
    ├── Logger.cs              Logger simples (logs\yyyy-MM-dd.log)
    ├── Icons.cs               Geração dos ícones verde/vermelho/cinza via GDI+ (sem .ico externo)
    ├── app.manifest           Nível de execução asInvoker + compatibilidade com Windows 10/11
    └── Utils/
        ├── NativeMethods.cs             P/Invoke (RegNotifyChangeKeyValue, eventos Win32, AUMID)
        ├── ProcessHelper.cs             Decodifica caminho do executável e resolve PID
        ├── StartupManager.cs            Chave HKCU...\Run (iniciar com o Windows)
        ├── ShortcutHelper.cs            Atalho no Menu Iniciar + AppUserModelID (necessário para Toasts)
        └── DeviceNotificationHelper.cs  RegisterDeviceNotification (plug/unplug de câmera) + WM_POWERBROADCAST
```

### Fluxo principal

1. `Program.Main` garante instância única (Mutex nomeado), configura DPI/estilos visuais e
   chama `Application.Run(new TrayApplication())`.
2. `TrayApplication` é um `Form` que **nunca é exibido** (técnica padrão de app "somente
   bandeja": `Opacity = 0`, `ShowInTaskbar = false`, `Visible = false` logo após o `OnLoad`).
   Ele existe apenas para:
   - hospedar o `NotifyIcon` e seu menu de contexto (Status, Histórico, Iniciar com Windows,
     Mostrar notificações, Sobre, Sair);
   - ter um HWND capaz de receber `WM_DEVICECHANGE` e `WM_POWERBROADCAST`.
3. `CameraMonitor` abre a chave de registro do ConsentStore e usa `RegNotifyChangeKeyValue`
   (bloqueio eficiente em nível de kernel, sem polling) para saber quando algo mudou.
   A cada mudança, relê os valores `LastUsedTimeStart`/`LastUsedTimeStop` de cada aplicativo
   conhecido e dispara eventos de início/fim de uso.
4. `TrayApplication` reage a esses eventos: atualiza o ícone (🟢/🔴), o tooltip, o item de
   menu "Status", grava no `HistoryManager` e dispara um Toast via `NotificationService`.

## 2. Mecanismo de detecção escolhido — justificativa técnica

**Fonte de dados: Registro do Windows — ConsentStore de privacidade**

```
HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\
    CapabilityAccessManager\ConsentStore\webcam
    └── NonPackaged
        └── <caminho do executável, com '\' substituído por '#'>
            ├── LastUsedTimeStart  (FILETIME, REG_QWORD ou REG_BINARY de 8 bytes)
            └── LastUsedTimeStop   (FILETIME; 0 enquanto o app está usando a câmera)
```

Desde o Windows 10 (build 1903) o próprio sistema operacional grava esses valores toda vez
que um aplicativo começa/termina de usar a câmera — é a **mesma fonte de dados** usada pela
tela *Configurações > Privacidade e segurança > Câmera* para mostrar "usado recentemente por
app". Por isso:

- **Não há necessidade de driver, hook ou API não documentada.** É apenas leitura de um valor
  de registro que o próprio Windows mantém.
- **"Em uso agora"** é definido como: `LastUsedTimeStop == 0` OU `LastUsedTimeStop < LastUsedTimeStart`
  (quando o app começa a usar a câmera, o Windows zera `LastUsedTimeStop`; quando ele para,
  grava um novo timestamp em `LastUsedTimeStop`).
- **Identificação do processo:** para apps Win32 tradicionais (Chrome, Teams, Zoom, OBS,
  Discord etc.), o nome da subchave sob `NonPackaged` É o caminho completo do executável
  (com `#` no lugar de `\` e de `:`). Extraímos o caminho diretamente daí (`ProcessHelper.
  DecodeNonPackagedKeyName`) e, para obter o PID no momento do evento, correlacionamos esse
  caminho com os processos em execução via `Process.GetProcesses()` +
  `MainModule.FileName` (API gerenciada documentada, `System.Diagnostics`).
- **Detecção de mudança sem polling:** usamos a API Win32 `RegNotifyChangeKeyValue` em modo
  assíncrono com um `Event` do Windows e `WaitForMultipleObjects`. A thread de observação
  fica bloqueada em modo kernel (custo de CPU virtualmente zero) até o registro mudar.

**Por que não Media Foundation / Frame Server diretamente:**
Media Foundation (`IMFCaptureEngine`, `MediaCapture`) permite que o **próprio processo**
capture vídeo de uma câmera, mas não expõe uma API pública para *observar* o uso feito por
**outros** processos. O Frame Server (Windows Camera Frame Server, `frameserver.dll`) é o
componente que arbitra o acesso de múltiplos apps a uma mesma câmera, mas não documenta uma
API de assinatura de eventos de terceiros.

**Por que não ETW diretamente:** existem provedores ETW internos relacionados a câmera/sensor
(ex.: `Microsoft-Windows-Sensors`), mas eles não são um contrato de API público e estável —
podem mudar entre builds sem aviso. O ConsentStore, por ser a fonte usada pela própria UI de
Configurações do Windows, é o mecanismo mais estável e correto disponível para este cenário
sem recorrer a drivers ou instrumentação não suportada.

**Robustez a troca de dispositivo / múltiplas webcams / suspensão:** como o ConsentStore
reflete o uso **por aplicativo**, não por dispositivo físico, o mecanismo já funciona
corretamente independente de qual câmera está conectada, mesmo com múltiplas webcams ou
troca a quente. Como reforço defensivo (não como dependência), o app também escuta:
- `WM_POWERBROADCAST` (`PBT_APMRESUMESUSPEND`/`PBT_APMRESUMEAUTOMATIC`) para forçar uma
  releitura do registro logo após o sistema retomar da suspensão, evitando perder alguma
  transição ocorrida durante o sono;
- `WM_DEVICECHANGE` filtrado pela classe de interface `KSCATEGORY_VIDEO_CAMERA`, para log e
  releitura defensiva quando uma câmera é conectada/removida.

## 3. Como compilar (Visual Studio 2022)

1. Instale o **Visual Studio 2022** (17.8+) com a carga de trabalho **".NET Desktop
   Development"**.
2. Garanta que o **SDK do .NET 8** e o **Windows SDK 10.0.19041.0 (ou superior)** estejam
   instalados (Visual Studio Installer → Componentes individuais → "Windows 10 SDK
   (10.0.19041.0)" ou superior).
3. Abra `WebcamUsageMonitor.sln`.
4. Selecione a configuração `Release` e a plataforma `x64` (ou `Any CPU`).
5. `Compilar > Compilar Solução` (Ctrl+Shift+B).
6. Execute com F5 (ou Ctrl+F5 para rodar sem depurador) — o ícone aparecerá na bandeja.

> O projeto já foi validado com `dotnet build` (0 erros, 0 avisos) antes da entrega.

## 4. Como compilar (linha de comando)

```powershell
cd WebcamUsageMonitor
dotnet restore
dotnet build -c Release
```

O executável de desenvolvimento (dependente do runtime instalado) fica em:
`WebcamUsageMonitor\bin\Release\net8.0-windows10.0.19041.0\WebcamUsageMonitor.exe`

## 5. Como publicar como Single File (um único .exe)

```powershell
cd WebcamUsageMonitor
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Saída: `bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\WebcamUsageMonitor.exe`

Variações úteis:

- **Menor tamanho, mas exige .NET 8 Desktop Runtime instalado na máquina de destino**
  (`--self-contained false`):
  ```powershell
  dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
  ```
- **Arquitetura ARM64** (ex.: Snapdragon X / Windows on ARM): troque `win-x64` por `win-arm64`.
- **Compressão adicional** (reduz o tamanho do .exe): adicione
  `-p:EnableCompressionInSingleFile=true`.
- **Trimming (IL Trimming)**: **não recomendado** para este projeto. WinForms usa
  reflexão/serialização interna que o *trimmer* pode remover incorretamente, quebrando a UI
  em tempo de execução (limitação documentada da Microsoft para apps WinForms/WPF).

### ⚠️ Limitação real observada durante a validação deste projeto

Mesmo com `PublishSingleFile=true`, algumas bibliotecas nativas do runtime Desktop do
Windows (`D3DCompiler_47_cor3.dll`, `PenImc_cor3.dll`, `PresentationNative_cor3.dll`,
`wpfgfx_cor3.dll`, `vcruntime140_cor3.dll`) **permanecem como arquivos separados** ao lado do
`.exe`. Isso é uma limitação conhecida e documentada do `PublishSingleFile` para aplicativos
Desktop do Windows: bibliotecas nativas (não gerenciadas) não podem ser embutidas no único
arquivo executável, apenas assemblies gerenciados (.dll IL) são embutidos. Ou seja, "Single
File" aqui significa "um único .exe com toda a lógica gerenciada", mas a pasta de publicação
ainda deve ser distribuída como um todo (não apenas o .exe isolado) se essas DLLs nativas
estiverem presentes. Isso foi confirmado em uma publicação de teste real durante o
desenvolvimento deste projeto.

## 6. Permissões necessárias

- **Nenhum privilégio administrativo é necessário.** O `app.manifest` solicita
  explicitamente `requestedExecutionLevel level="asInvoker"`.
- A chave de registro monitorada (`HKEY_CURRENT_USER\...\ConsentStore\webcam`) e a chave de
  inicialização automática (`HKEY_CURRENT_USER\...\CurrentVersion\Run`) são ambas de escopo
  do **usuário atual** — leitura/escrita não exige elevação.
- Para exibir notificações Toast como aplicativo "unpackaged", o app cria (uma única vez) um
  atalho em `%AppData%\Microsoft\Windows\Start Menu\Programs\`, o que também não exige
  privilégios elevados (é uma pasta do perfil do usuário).
- Não é necessário nenhum acesso de câmera/microfone pelo próprio aplicativo — ele **não
  captura vídeo**, apenas lê metadados de uso já publicados pelo Windows.

## 7. Limitações conhecidas da API utilizada

1. **Aplicativos empacotados (UWP/MSIX)**: o ConsentStore só registra o *Package Family
   Name*, não o caminho do executável nem o PID (esses apps rodam isolados em um
   AppContainer). Nesses casos o aplicativo reporta o nome do pacote como identificador, e
   os campos de caminho/PID ficam nulos. Isso é uma limitação da própria fonte de dados do
   Windows, não uma limitação de implementação.
2. **Resolução de PID é best-effort**: o ConsentStore não grava PID (o valor sobrevive a
   múltiplas execuções do mesmo programa). O PID é inferido correlacionando o caminho do
   executável com os processos em execução no momento do evento; se o processo já tiver
   encerrado ou se houver múltiplas instâncias do mesmo executável, o PID reportado pode
   ser impreciso ou nulo.
3. **Processos de outro usuário/sessão ou protegidos**: `Process.MainModule` pode lançar
   `Win32Exception` (acesso negado) para processos de outro usuário ou com proteção especial;
   nesses casos o aplicativo simplesmente não reporta o PID, sem falhar.
4. **A chave do ConsentStore só existe após o primeiro uso**: se o usuário nunca usou
   nenhuma câmera nesta conta do Windows, a chave `...\ConsentStore\webcam` pode não existir
   ainda. O monitor trata esse caso aguardando e tentando novamente periodicamente (sem
   polling agressivo).
5. **Escopo por usuário, não por sistema**: como a chave é `HKEY_CURRENT_USER`, o monitor
   só enxerga o uso de câmera feito por processos rodando na **mesma sessão/usuário**
   Windows em que o `WebcamUsageMonitor.exe` está sendo executado.
6. **Não documentado como "API pública formal"**: embora seja a mesma fonte usada pela UI
   de Configurações do Windows e amplamente referenciado em análises forenses e artigos
   técnicos (ver referências abaixo), o layout exato do ConsentStore não é uma API COM/Win32
   com contrato de estabilidade garantido pela Microsoft — é um detalhe de implementação do
   subsistema de privacidade. Pode, em tese, mudar em versões futuras do Windows.
7. **Notificações Toast em apps "unpackaged"**: exigem a criação de um atalho no Menu
   Iniciar com AppUserModelID associado (`ShortcutHelper.cs`). Sem esse atalho, o Windows
   pode não exibir a notificação ou exibi-la sem os metadados corretos de identidade do app.
8. **PublishSingleFile não embute bibliotecas nativas** (ver seção 5) — algumas DLLs do
   runtime Desktop do Windows continuam como arquivos separados.

## 8. Referências oficiais da Microsoft utilizadas na implementação

- RegNotifyChangeKeyValue — https://learn.microsoft.com/windows/win32/api/winreg/nf-winreg-regnotifychangekeyvalue
- RegistryKey.Handle (SafeRegistryHandle a partir de uma chave gerenciada) — https://learn.microsoft.com/dotnet/api/microsoft.win32.registrykey.handle
- WaitForMultipleObjects — https://learn.microsoft.com/windows/win32/api/synchapi/nf-synchapi-waitformultipleobjects
- CreateEvent — https://learn.microsoft.com/windows/win32/api/synchapi/nf-synchapi-createeventw
- RegisterDeviceNotification — https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerdevicenotificationw
- Device Events (WM_DEVICECHANGE) — https://learn.microsoft.com/windows/win32/devio/device-events
- WM_POWERBROADCAST — https://learn.microsoft.com/windows/win32/power/wm-powerbroadcast
- SetCurrentProcessExplicitAppUserModelID — https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-setcurrentprocessexplicitappusermodelid
- Send a local toast notification from a C# app (inclui seção "Unpackaged apps") — https://learn.microsoft.com/windows/apps/design/shell/tiles-and-notifications/send-local-toast?tabs=uwp
- Toast notifications from desktop apps (Desktop Bridge) — https://learn.microsoft.com/windows/uwp/design/shell/tiles-and-notifications/toast-desktop-apps
- Run and RunOnce Registry Keys — https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys
- Retrieving Data from the Registry — https://learn.microsoft.com/windows/win32/sysinfo/retrieving-data-from-the-registry
- PropertyKey PKEY_AppUserModel_ID — https://learn.microsoft.com/windows/win32/properties/props-system-appusermodel-id
- .NET publish single-file deployment — https://learn.microsoft.com/dotnet/core/deploying/single-file/overview
- Trim self-contained deployments (limitações conhecidas com WinForms/WPF) — https://learn.microsoft.com/dotnet/core/deploying/trimming/trim-self-contained

**Fontes de análise técnica sobre o ConsentStore (usadas para validar o layout dos valores
`LastUsedTimeStart`/`LastUsedTimeStop`, já que a Microsoft não publica um esquema formal
desses valores, apenas os expõe através da UI de Configurações):**

- "MS Teams On Air Sign — Using the registry to monitor webcam and microphone use" — https://davidarno.org/using-the-registry-to-monitor-webcam-and-microphone-use/
- "Can you track processes accessing the camera and microphone?" (DFIR Review) — https://dfir.pubpub.org/pub/nm5b39ae
- Velociraptor — Windows.Registry.CapabilityAccessManager — https://docs.velociraptor.app/exchange/artifacts/pages/windows.registry.capabilityaccessmanager/

## 9. Contribuindo

Contribuições são bem-vindas. Veja [CONTRIBUTING.md](CONTRIBUTING.md) para o fluxo de
issues/PRs, padrões de código e como configurar o ambiente de desenvolvimento. Mudanças
notáveis são registradas em [CHANGELOG.md](CHANGELOG.md).

## 10. Licença

Distribuído sob a licença MIT. Veja [LICENSE](LICENSE) para o texto completo.

```
Copyright (c) 2026 Caio Cezar Queiroz
```

---

Feito por [Caio Cezar Queiroz](https://github.com/caiocezarq).
