// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using WebcamUsageMonitor.Utils;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Janela raiz do aplicativo. É um Form comum do WinForms (necessário para ter um
    /// HWND capaz de receber WM_DEVICECHANGE / WM_POWERBROADCAST e hospedar o
    /// NotifyIcon), mas NUNCA é exibida ao usuário: assim que o Load dispara, ela se
    /// oculta (Visible = false) e permanece apenas como "motor" de mensagens em segundo
    /// plano. Essa é a técnica padrão e amplamente usada para aplicativos "somente de
    /// bandeja" em WinForms — não há nenhuma API inventada aqui, apenas o ciclo de vida
    /// normal de Form + Control.WndProc.
    /// </summary>
    public sealed class TrayApplication : Form
    {
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _statusMenuItem;
        private readonly ToolStripMenuItem _startWithWindowsMenuItem;
        private readonly ToolStripMenuItem _showNotificationsMenuItem;

        private readonly AppConfig _config;
        private readonly HistoryManager _history;
        private readonly NotificationService _notifications;
        private readonly CameraMonitor _monitor;

        private IntPtr _deviceNotificationHandle = IntPtr.Zero;

        public TrayApplication()
        {
            // Torna a janela indetectável: sem borda, sem espaço na barra de tarefas,
            // totalmente transparente e fora da área visível da tela.
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Opacity = 0;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-3000, -3000);
            Size = new Size(1, 1);
            WindowState = FormWindowState.Minimized;
            Text = "WebcamUsageMonitor";

            _config = ConfigManager.Load();
            _history = new HistoryManager();
            _notifications = new NotificationService();
            _monitor = new CameraMonitor();

            _statusMenuItem = new ToolStripMenuItem("Status: inicializando...") { Enabled = false };
            _startWithWindowsMenuItem = new ToolStripMenuItem("Iniciar com Windows") { CheckOnClick = false };
            _showNotificationsMenuItem = new ToolStripMenuItem("Mostrar notificações") { CheckOnClick = false };

            _trayIcon = BuildNotifyIcon();

            _monitor.UsageChanged += OnUsageChanged;
            _monitor.AggregateStateChanged += OnAggregateStateChanged;
        }

        private NotifyIcon BuildNotifyIcon()
        {
            var menu = new ContextMenuStrip();

            menu.Items.Add(_statusMenuItem);
            menu.Items.Add(new ToolStripSeparator());

            var historyItem = new ToolStripMenuItem("Histórico");
            historyItem.Click += (_, _) => ShowHistoryWindow();
            menu.Items.Add(historyItem);

            menu.Items.Add(new ToolStripSeparator());

            _startWithWindowsMenuItem.Checked = _config.StartWithWindows;
            _startWithWindowsMenuItem.Click += (_, _) => ToggleStartWithWindows();
            menu.Items.Add(_startWithWindowsMenuItem);

            _showNotificationsMenuItem.Checked = _config.ShowNotifications;
            _showNotificationsMenuItem.Click += (_, _) => ToggleShowNotifications();
            menu.Items.Add(_showNotificationsMenuItem);

            menu.Items.Add(new ToolStripSeparator());

            var aboutItem = new ToolStripMenuItem("Sobre");
            aboutItem.Click += (_, _) => ShowAboutDialog();
            menu.Items.Add(aboutItem);

            var exitItem = new ToolStripMenuItem("Sair");
            exitItem.Click += (_, _) => ExitApplication();
            menu.Items.Add(exitItem);

            return new NotifyIcon
            {
                Icon = Icons.Gray,
                Text = "Webcam Usage Monitor — inicializando...",
                ContextMenuStrip = menu,
                Visible = true
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            // Handle já existe neste ponto: seguro registrar notificações de dispositivo.
            _deviceNotificationHandle = DeviceNotificationHelper.RegisterForVideoCaptureDevices(Handle);

            _monitor.Start();
            UpdateIconAndTooltip(_monitor.CurrentState);
            UpdateStatusMenuItem(_monitor.CurrentState);

            // Oculta a janela imediatamente após a inicialização — nunca é exibida ao usuário.
            Visible = false;
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case DeviceNotificationHelper.WM_DEVICECHANGE:
                    HandleDeviceChange(m);
                    break;

                case DeviceNotificationHelper.WM_POWERBROADCAST:
                    HandlePowerBroadcast(m);
                    break;
            }

            base.WndProc(ref m);
        }

        private void HandleDeviceChange(Message m)
        {
            int eventType = m.WParam.ToInt32();

            if (eventType == DeviceNotificationHelper.DBT_DEVICEARRIVAL)
            {
                Logger.Log("Dispositivo de captura de vídeo conectado. Forçando nova leitura do estado da câmera.");
                _monitor.ForceRescan();
            }
            else if (eventType == DeviceNotificationHelper.DBT_DEVICEREMOVECOMPLETE)
            {
                Logger.Log("Dispositivo de captura de vídeo removido. Forçando nova leitura do estado da câmera.");
                _monitor.ForceRescan();
            }
        }

        private void HandlePowerBroadcast(Message m)
        {
            int eventType = m.WParam.ToInt32();

            if (eventType == DeviceNotificationHelper.PBT_APMSUSPEND)
            {
                Logger.Log("Sistema entrando em suspensão.");
            }
            else if (eventType is DeviceNotificationHelper.PBT_APMRESUMESUSPEND
                                or DeviceNotificationHelper.PBT_APMRESUMEAUTOMATIC)
            {
                // Após retomar de uma suspensão, forçamos uma leitura para garantir que
                // nenhuma transição ocorrida durante o sono do sistema seja perdida.
                Logger.Log("Sistema retomado da suspensão. Forçando nova leitura do estado da câmera.");
                _monitor.ForceRescan();
            }
        }

        private void OnUsageChanged(object? sender, CameraUsageEventArgs e)
        {
            // Os callbacks do CameraMonitor chegam na thread de observação do registro,
            // não na thread de UI — todo acesso a controles do WinForms precisa ser
            // marshalled de volta via Invoke/BeginInvoke.
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => OnUsageChanged(sender, e)));
                return;
            }

            string quem = ComposeDisplayName(e);
            string descricao = e.Transition == CameraUsageTransition.Started
                ? $"{quem} iniciou"
                : $"{quem} encerrou";

            if (_config.RecordHistory)
            {
                _history.Add(descricao, e.Timestamp);
            }

            Logger.Log($"{descricao} (pid={e.ProcessId?.ToString() ?? "desconhecido"}, caminho={e.ExecutablePath ?? "n/d"})");

            if (_config.ShowNotifications)
            {
                if (e.Transition == CameraUsageTransition.Started)
                    _notifications.ShowCameraStarted(quem);
                else
                    _notifications.ShowCameraStopped();
            }
        }

        private static string ComposeDisplayName(CameraUsageEventArgs e) => e.ExecutableName;

        private void OnAggregateStateChanged(object? sender, CameraUsageState newState)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => OnAggregateStateChanged(sender, newState)));
                return;
            }

            UpdateIconAndTooltip(newState);
            UpdateStatusMenuItem(newState);
        }

        private void UpdateIconAndTooltip(CameraUsageState state)
        {
            // Cores invertidas a pedido: verde = em uso, vermelho = livre.
            _trayIcon.Icon = state == CameraUsageState.InUse ? Icons.Green : Icons.Red;
            _trayIcon.Text = state == CameraUsageState.InUse ? "Webcam em uso" : "Webcam livre";
        }

        private void UpdateStatusMenuItem(CameraUsageState state)
        {
            _statusMenuItem.Text = state == CameraUsageState.InUse
                ? "Status: 🟢 Webcam em uso"
                : "Status: 🔴 Webcam livre";
        }

        private void ToggleStartWithWindows()
        {
            _config.StartWithWindows = !_config.StartWithWindows;
            _startWithWindowsMenuItem.Checked = _config.StartWithWindows;
            StartupManager.SetStartupEnabled(_config.StartWithWindows);
            ConfigManager.Save(_config);
        }

        private void ToggleShowNotifications()
        {
            _config.ShowNotifications = !_config.ShowNotifications;
            _showNotificationsMenuItem.Checked = _config.ShowNotifications;
            ConfigManager.Save(_config);
        }

        private void ShowHistoryWindow()
        {
            using var window = new HistoryWindow(_history.GetAll());
            window.ShowDialog();
        }

        private static void ShowAboutDialog()
        {
            MessageBox.Show(
                "Webcam Usage Monitor 1.0\n" +
                "Autor: Caio Cezar Queiroz\n" +
                "Utilitário de bandeja para monitorar o uso de webcam em tempo real.\n\n" +
                "Mecanismo de detecção: registro de privacidade do Windows " +
                "(CapabilityAccessManager\\ConsentStore\\webcam), o mesmo usado pela tela " +
                "Configurações > Privacidade > Câmera.\n\n" +
                "Repositório e código-fonte: consulte o README.md deste projeto.",
                "Sobre",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void ExitApplication()
        {
            _trayIcon.Visible = false;
            DeviceNotificationHelper.Unregister(_deviceNotificationHandle);
            _monitor.Dispose();
            _trayIcon.Dispose();
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _monitor.Dispose();
                _trayIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Pequena janela para exibir os últimos eventos registrados no histórico.
        /// Mantida como classe aninhada para preservar a estrutura de arquivos solicitada.
        /// </summary>
        private sealed class HistoryWindow : Form
        {
            public HistoryWindow(IReadOnlyList<CameraHistoryEntry> entries)
            {
                Text = "Histórico de uso da webcam";
                Width = 420;
                Height = 480;
                StartPosition = FormStartPosition.CenterScreen;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = true;

                var listBox = new ListBox
                {
                    Dock = DockStyle.Fill,
                    Font = new Font("Consolas", 9F)
                };

                if (entries.Count == 0)
                {
                    listBox.Items.Add("Nenhum evento registrado ainda.");
                }
                else
                {
                    foreach (var entry in entries)
                    {
                        listBox.Items.Add(entry.ToString());
                    }
                }

                Controls.Add(listBox);
            }
        }
    }
}
