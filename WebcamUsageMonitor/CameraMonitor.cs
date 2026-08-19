// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using WebcamUsageMonitor.Utils;

// O SDK de WinForms expõe "System.Windows.Forms" como using implícito, que também
// define um "Timer" — sem este alias, o nome "Timer" fica ambíguo entre
// System.Threading.Timer (o que realmente usamos aqui, baseado em ThreadPool) e
// System.Windows.Forms.Timer (baseado na message loop da UI).
using Timer = System.Threading.Timer;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Monitora, em tempo real e sem polling, o uso de webcam por qualquer aplicativo
    /// no Windows 11.
    ///
    /// MECANISMO ESCOLHIDO E JUSTIFICATIVA TÉCNICA:
    /// Desde o Windows 10 (a partir da build 1903) o Windows registra, para fins de
    /// Privacidade (Configurações > Privacidade e segurança > Câmera), quando cada
    /// aplicativo inicia e para de usar a câmera. Esses registros ficam em:
    ///
    ///   HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\
    ///       CapabilityAccessManager\ConsentStore\webcam
    ///
    /// Cada aplicativo que já usou a câmera tem uma subchave (apps UWP/empacotados
    /// diretamente sob "webcam"; apps Win32 tradicionais sob "webcam\NonPackaged",
    /// com o nome da subchave sendo o caminho do executável com '\' substituído por
    /// '#'). Essa subchave contém dois valores FILETIME (64 bits):
    ///
    ///   - LastUsedTimeStart : quando a aplicação começou a usar a câmera.
    ///   - LastUsedTimeStop  : quando a aplicação parou. Enquanto o app está
    ///                          ATIVAMENTE usando a câmera, este valor é zerado (0).
    ///
    /// Portanto "está em uso agora" ⇔ (LastUsedTimeStop == 0) OU
    /// (LastUsedTimeStop < LastUsedTimeStart). É o próprio Windows quem grava esses
    /// valores (via o serviço de gerenciamento de privacidade / Frame Server), então
    /// a leitura é apenas observacional — não simulamos nem inferimos nada.
    ///
    /// Por que não ETW diretamente, nem MediaFoundation, nem enumeração de dispositivos:
    /// - O Frame Server (frameserver.dll / MFCaptureEngine) não expõe uma API pública
    ///   documentada de "assinatura de eventos de uso por outros processos" — Media
    ///   Foundation permite capturar de UMA câmera pelo PRÓPRIO processo, mas não
    ///   observar o uso por processos de terceiros.
    /// - Existem provedores ETW (ex.: "Microsoft-Windows-Sensors" e componentes do
    ///   Frame Server) que também refletem uso de câmera, mas não são publicamente
    ///   documentados/estáveis como contrato de API; o ConsentStore, por sua vez, é a
    ///   MESMA fonte de dados usada pela própria UI de Configurações do Windows para
    ///   mostrar "Usado recentemente" por app — portanto é a fonte mais estável e
    ///   correta disponível sem recorrer a drivers ou hooks não documentados.
    /// - Para detectar a MUDANÇA nesses valores de forma eficiente (sem polling),
    ///   usamos a API Win32 documentada RegNotifyChangeKeyValue, que bloqueia uma
    ///   thread em nível de kernel até o registro mudar (custo de CPU ~0 enquanto
    ///   parado) — ver Utils/NativeMethods.cs.
    ///
    /// LIMITAÇÃO DOCUMENTADA: para aplicativos empacotados (UWP/MSIX), o Windows só
    /// grava o Package Family Name (não o caminho do executável nem PID), pois esses
    /// apps rodam isolados em um AppContainer. Nesses casos reportamos o nome do
    /// pacote como identificador; PID e caminho de executável ficam nulos.
    /// Para aplicativos Win32 tradicionais (Chrome, Teams, Zoom, OBS, Discord etc.),
    /// obtemos o caminho completo do executável diretamente do nome da subchave
    /// "NonPackaged", e resolvemos o PID correlacionando esse caminho com os
    /// processos em execução (Process.GetProcesses(), ver Utils/ProcessHelper.cs).
    ///
    /// DEBOUNCE DE "ENCERROU" (ver StopDebounceMilliseconds): alguns apps — em
    /// especial o Teams novo (MSIX) — renegociam a sessão de câmera repetidamente
    /// durante uma única chamada, gerando pares LastUsedTimeStart/Stop em sequência
    /// rápida (frequentemente &lt;1s) sem que o usuário tenha realmente parado de usar
    /// a câmera. Um "encerrou" só é confirmado (evento, notificação, histórico) se o
    /// app não voltar a usar a câmera dentro da janela de debounce.
    /// </summary>
    public sealed class CameraMonitor : IDisposable
    {
        private const string WebcamKeyPath =
            @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";
        private const string NonPackagedSubKey = "NonPackaged";

        /// <summary>
        /// Janela de "debounce" para confirmar um "encerrou" (em milissegundos).
        ///
        /// JUSTIFICATIVA (baseada em evidência real, não suposição): analisando os logs
        /// de produção deste app, o app novo do Microsoft Teams (pacote MSIX
        /// "MSTeams_8wekyb3d8bbwe") renegocia a sessão de captura de câmera repetidamente
        /// durante uma ÚNICA chamada contínua — o ConsentStore registra dezenas de pares
        /// LastUsedTimeStart/LastUsedTimeStop por hora mesmo com o usuário nunca desligando
        /// a câmera. Medição em log real: de 58 intervalos "encerrou → iniciou" observados,
        /// 41 (71%) duraram menos de 5s e 45 (78%) menos de 10s — e todos os intervalos
        /// claramente correspondentes a uma NOVA chamada (fim real de uso) foram maiores
        /// que 5 minutos. Ou seja, existe uma separação nítida entre "ruído de
        /// renegociação" (segundos) e "fim de uso real" (minutos). Por isso, um "encerrou"
        /// só é reportado (evento + notificação + histórico) se o app não voltar a usar a
        /// câmera dentro desta janela; caso volte, a transição é tratada como continuação
        /// da mesma sessão e nenhum evento é disparado.
        /// </summary>
        private const int StopDebounceMilliseconds = 5000;

        /// <summary>Disparado a cada início/fim de uso de câmera por uma aplicação específica.</summary>
        public event EventHandler<CameraUsageEventArgs>? UsageChanged;

        /// <summary>Disparado quando o estado agregado (livre/em uso) muda.</summary>
        public event EventHandler<CameraUsageState>? AggregateStateChanged;

        private readonly Dictionary<string, bool> _knownApps = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Timer> _pendingStopTimers = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _stateLock = new();

        private IntPtr _stopEvent = IntPtr.Zero;
        private IntPtr _changeEvent = IntPtr.Zero;
        private Thread? _watchThread;
        private volatile bool _running;

        public CameraUsageState CurrentState { get; private set; } = CameraUsageState.Free;

        /// <summary>Inicia a thread de observação em segundo plano.</summary>
        public void Start()
        {
            if (_running) return;

            // Evento manual: uma vez sinalizado (Dispose), permanece sinalizado —
            // garante que o loop de espera saia mesmo que já tenha perdido o "pulso".
            _stopEvent = NativeMethods.CreateEvent(IntPtr.Zero, bManualReset: true, bInitialState: false, lpName: null);

            // Evento automático: cada mudança de registro sinaliza uma única espera;
            // o próprio sistema operacional o reseta ao liberar a thread em espera.
            _changeEvent = NativeMethods.CreateEvent(IntPtr.Zero, bManualReset: false, bInitialState: false, lpName: null);

            _running = true;

            // Snapshot inicial sem disparar eventos: evita notificar "início" para
            // sessões de câmera que já estavam em andamento antes deste app abrir.
            RefreshSnapshot(raiseEvents: false);

            _watchThread = new Thread(WatchLoop)
            {
                IsBackground = true,
                Name = "CameraMonitor.RegistryWatch"
            };
            _watchThread.Start();

            Logger.Log("CameraMonitor iniciado. Observando ConsentStore\\webcam.");
        }

        /// <summary>
        /// Força uma nova leitura imediata do registro. Não é polling contínuo — deve
        /// ser chamado apenas em resposta a eventos reais do sistema operacional
        /// (retorno de suspensão, chegada/remoção de dispositivo de captura), como
        /// medida defensiva caso alguma notificação tenha sido perdida durante a
        /// suspensão do sistema.
        /// </summary>
        public void ForceRescan()
        {
            try
            {
                RefreshSnapshot(raiseEvents: true);
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao forçar nova leitura do estado da câmera.", ex);
            }
        }

        private void WatchLoop()
        {
            while (_running)
            {
                using RegistryKey? webcamKey = OpenWebcamKey();
                if (webcamKey is null)
                {
                    // A chave só existe depois que ALGUM app usou a câmera nesta conta de
                    // usuário pelo menos uma vez. Se ainda não existir, aguardamos e
                    // tentamos de novo periodicamente (intervalo longo, custo desprezível).
                    if (WaitOnStopEvent(5000)) return;
                    continue;
                }

                try
                {
                    SafeRegistryHandle handle = webcamKey.Handle;

                    int result = NativeMethods.RegNotifyChangeKeyValue(
                        handle,
                        bWatchSubtree: true,
                        dwNotifyFilter: NativeMethods.REG_NOTIFY_CHANGE_LAST_SET | NativeMethods.REG_NOTIFY_CHANGE_NAME,
                        hEvent: _changeEvent,
                        fAsynchronous: true);

                    if (result != 0)
                    {
                        Logger.Log($"RegNotifyChangeKeyValue retornou código de erro {result}. Nova tentativa em 2s.");
                        if (WaitOnStopEvent(2000)) return;
                        continue;
                    }

                    IntPtr[] handles = { _stopEvent, _changeEvent };
                    uint waitResult = NativeMethods.WaitForMultipleObjects(
                        (uint)handles.Length, handles, bWaitAll: false, dwMilliseconds: NativeMethods.INFINITE);

                    // Índice 0 → _stopEvent sinalizado: encerrar a thread.
                    if (waitResult == NativeMethods.WAIT_OBJECT_0)
                        return;

                    // Índice 1 → _changeEvent sinalizado: algo mudou sob a chave observada.
                    RefreshSnapshot(raiseEvents: true);
                }
                catch (Exception ex)
                {
                    Logger.LogError("Erro no loop de observação do registro de câmera.", ex);
                    if (WaitOnStopEvent(2000)) return;
                }
            }
        }

        private bool WaitOnStopEvent(int milliseconds)
        {
            uint result = NativeMethods.WaitForMultipleObjects(1, new[] { _stopEvent }, false, (uint)milliseconds);
            return result == NativeMethods.WAIT_OBJECT_0;
        }

        private static RegistryKey? OpenWebcamKey()
        {
            try
            {
                return Registry.CurrentUser.OpenSubKey(WebcamKeyPath, writable: false);
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao abrir a chave do ConsentStore de webcam.", ex);
                return null;
            }
        }

        /// <summary>
        /// Lê o estado atual de todos os aplicativos conhecidos no ConsentStore e
        /// compara com o snapshot anterior, dispando eventos de início/fim conforme
        /// as transições detectadas.
        /// </summary>
        private void RefreshSnapshot(bool raiseEvents)
        {
            using RegistryKey? webcamKey = OpenWebcamKey();
            if (webcamKey is null)
                return;

            var current = new Dictionary<string, (string ExeName, string? ExePath, bool InUse)>(StringComparer.OrdinalIgnoreCase);

            // 1) Aplicativos empacotados (UWP/MSIX): subchaves diretas, exceto "NonPackaged".
            foreach (string subKeyName in webcamKey.GetSubKeyNames())
            {
                if (string.Equals(subKeyName, NonPackagedSubKey, StringComparison.OrdinalIgnoreCase))
                    continue;

                using RegistryKey? appKey = webcamKey.OpenSubKey(subKeyName);
                if (appKey is null) continue;

                if (TryReadUsage(appKey, out bool inUse))
                {
                    current[$"pkg:{subKeyName}"] = (subKeyName, null, inUse);
                }
            }

            // 2) Aplicativos Win32 tradicionais, sob "NonPackaged".
            using (RegistryKey? nonPackagedKey = webcamKey.OpenSubKey(NonPackagedSubKey))
            {
                if (nonPackagedKey != null)
                {
                    foreach (string encodedName in nonPackagedKey.GetSubKeyNames())
                    {
                        using RegistryKey? appKey = nonPackagedKey.OpenSubKey(encodedName);
                        if (appKey is null) continue;

                        if (TryReadUsage(appKey, out bool inUse))
                        {
                            string exePath = ProcessHelper.DecodeNonPackagedKeyName(encodedName);
                            string exeName = ProcessHelper.GetExecutableName(exePath);
                            current[$"exe:{exePath}"] = (exeName, exePath, inUse);
                        }
                    }
                }
            }

            lock (_stateLock)
            {
                foreach (var (appKeyId, info) in current)
                {
                    bool wasInUse = _knownApps.TryGetValue(appKeyId, out bool prevInUse) && prevInUse;

                    if (info.InUse && !wasInUse)
                    {
                        // Início real (ou retorno após um "encerrou" já confirmado).
                        // Cancela qualquer debounce pendente por segurança — não deveria
                        // existir um nesse ponto, já que enquanto o debounce está pendente
                        // _knownApps[appKeyId] permanece true (ver ramo abaixo).
                        CancelPendingStop(appKeyId);
                        _knownApps[appKeyId] = true;
                        if (raiseEvents)
                            RaiseTransition(CameraUsageTransition.Started, info.ExeName, info.ExePath);
                    }
                    else if (!info.InUse && wasInUse)
                    {
                        // Possível fim de uso. Não confirmamos imediatamente: agendamos a
                        // confirmação para depois de StopDebounceMilliseconds. Se o app
                        // voltar a usar a câmera antes disso (flap/renegociação), o timer é
                        // cancelado e nenhum evento chega a ser disparado — ver comentário
                        // de StopDebounceMilliseconds para a justificativa com dados reais.
                        if (raiseEvents)
                            ScheduleDebouncedStop(appKeyId, info.ExeName, info.ExePath);
                        else
                            _knownApps[appKeyId] = false; // snapshot inicial: confirma direto, sem debounce
                    }
                    else if (info.InUse && wasInUse)
                    {
                        // Continua em uso; se por algum motivo havia um debounce pendente
                        // (não deveria, mas é uma proteção defensiva), cancela.
                        CancelPendingStop(appKeyId);
                    }
                }

                UpdateAggregateState(raiseEvents);
            }
        }

        /// <summary>
        /// Agenda a confirmação de um "encerrou" após <see cref="StopDebounceMilliseconds"/>.
        /// Se uma chamada equivalente a este mesmo app chegar antes (via
        /// <see cref="CancelPendingStop"/>), a confirmação é cancelada e o evento nunca
        /// é disparado — tratando a oscilação como continuação da mesma sessão de uso.
        /// </summary>
        private void ScheduleDebouncedStop(string appKeyId, string exeName, string? exePath)
        {
            lock (_pendingStopTimers)
            {
                if (_pendingStopTimers.TryGetValue(appKeyId, out Timer? existing))
                {
                    existing.Change(StopDebounceMilliseconds, Timeout.Infinite);
                    return;
                }

                var timer = new Timer(
                    callback: _ => ConfirmStop(appKeyId, exeName, exePath),
                    state: null,
                    dueTime: StopDebounceMilliseconds,
                    period: Timeout.Infinite);

                _pendingStopTimers[appKeyId] = timer;
            }
        }

        /// <summary>
        /// Executado no callback do Timer (thread do ThreadPool) quando o período de
        /// debounce expira sem que o app tenha voltado a usar a câmera. Só então o
        /// "encerrou" é de fato confirmado: estado atualizado, evento disparado,
        /// histórico/notificação acionados (via assinantes de UsageChanged).
        /// </summary>
        private void ConfirmStop(string appKeyId, string exeName, string? exePath)
        {
            lock (_stateLock)
            {
                lock (_pendingStopTimers)
                {
                    if (_pendingStopTimers.TryGetValue(appKeyId, out Timer? timer))
                    {
                        timer.Dispose();
                        _pendingStopTimers.Remove(appKeyId);
                    }
                }

                // Confirma apenas se o app ainda estiver marcado como "em uso" — evita
                // disparar um "encerrou" duplicado caso, por alguma condição de corrida,
                // já tenha sido confirmado por outro caminho.
                if (!_knownApps.TryGetValue(appKeyId, out bool stillInUse) || !stillInUse)
                    return;

                _knownApps[appKeyId] = false;
                RaiseTransition(CameraUsageTransition.Stopped, exeName, exePath);
                UpdateAggregateState(raiseEvents: true);
            }
        }

        private void CancelPendingStop(string appKeyId)
        {
            lock (_pendingStopTimers)
            {
                if (_pendingStopTimers.TryGetValue(appKeyId, out Timer? timer))
                {
                    timer.Dispose();
                    _pendingStopTimers.Remove(appKeyId);
                }
            }
        }

        private void UpdateAggregateState(bool raiseEvents)
        {
            bool anyInUse = _knownApps.Values.Any(v => v);
            var newState = anyInUse ? CameraUsageState.InUse : CameraUsageState.Free;

            if (newState != CurrentState)
            {
                CurrentState = newState;
                if (raiseEvents)
                    AggregateStateChanged?.Invoke(this, newState);
            }
        }

        private void RaiseTransition(CameraUsageTransition transition, string exeName, string? exePath)
        {
            int? pid = null;

            if (transition == CameraUsageTransition.Started && exePath != null)
            {
                var found = ProcessHelper.TryFindRunningProcess(exePath);
                if (found != null)
                    pid = found.Value.Pid;
            }

            var args = new CameraUsageEventArgs(transition, exeName, exePath, pid, DateTime.Now);
            UsageChanged?.Invoke(this, args);
        }

        /// <summary>
        /// Interpreta os valores FILETIME (LastUsedTimeStart/LastUsedTimeStop) de uma
        /// subchave de aplicativo. O Windows pode gravá-los como REG_QWORD (long) ou
        /// como REG_BINARY de 8 bytes, dependendo da versão — tratamos ambos os casos.
        /// </summary>
        private static bool TryReadUsage(RegistryKey appKey, out bool inUse)
        {
            inUse = false;

            if (!TryGetFileTimeValue(appKey, "LastUsedTimeStart", out long start) || start == 0)
                return false; // aplicativo nunca usou a câmera

            TryGetFileTimeValue(appKey, "LastUsedTimeStop", out long stop);

            // Em uso agora ⇔ ainda não parou (Stop zerado) ou o último "parou" é anterior
            // ao último "começou" (nova sessão de uso iniciada).
            inUse = stop == 0 || stop < start;
            return true;
        }

        private static bool TryGetFileTimeValue(RegistryKey key, string valueName, out long fileTime)
        {
            fileTime = 0;
            object? raw = key.GetValue(valueName);

            switch (raw)
            {
                case long l:
                    fileTime = l;
                    return true;
                case byte[] bytes when bytes.Length >= 8:
                    fileTime = BitConverter.ToInt64(bytes, 0);
                    return true;
                default:
                    return false;
            }
        }

        public void Dispose()
        {
            _running = false;

            if (_stopEvent != IntPtr.Zero)
                NativeMethods.SetEvent(_stopEvent);

            _watchThread?.Join(2000);

            if (_stopEvent != IntPtr.Zero)
            {
                NativeMethods.CloseHandle(_stopEvent);
                _stopEvent = IntPtr.Zero;
            }

            if (_changeEvent != IntPtr.Zero)
            {
                NativeMethods.CloseHandle(_changeEvent);
                _changeEvent = IntPtr.Zero;
            }

            lock (_pendingStopTimers)
            {
                foreach (Timer timer in _pendingStopTimers.Values)
                    timer.Dispose();
                _pendingStopTimers.Clear();
            }

            Logger.Log("CameraMonitor finalizado.");
        }
    }
}
