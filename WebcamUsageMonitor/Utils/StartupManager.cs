// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using Microsoft.Win32;

namespace WebcamUsageMonitor.Utils
{
    /// <summary>
    /// Gerencia a inicialização automática do aplicativo junto com o Windows.
    ///
    /// JUSTIFICATIVA TÉCNICA:
    /// Utilizamos a chave documentada
    /// HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run
    /// (https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys)
    /// em vez de uma Tarefa Agendada ou de um atalho na pasta Startup, porque:
    /// 1) Não exige privilégios administrativos (chave de escopo do usuário atual).
    /// 2) É o mecanismo mais simples e amplamente suportado para "iniciar com o Windows"
    ///    em aplicativos desktop Win32/.NET não empacotados.
    /// 3) É respeitado pelo Gerenciador de Tarefas (aba Inicializar), permitindo ao
    ///    usuário desabilitar a inicialização por fora do próprio aplicativo, se desejar.
    /// </summary>
    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "WebcamUsageMonitor";

        /// <summary>
        /// Habilita ou desabilita a inicialização automática com o Windows.
        /// </summary>
        public static void SetStartupEnabled(bool enabled)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

            if (key is null)
                return;

            if (enabled)
            {
                string exePath = Application.ExecutablePath;
                // Aspas ao redor do caminho protegem contra espaços (ex.: "Program Files").
                key.SetValue(ValueName, $"\"{exePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }

        /// <summary>
        /// Verifica se a inicialização automática está habilitada e aponta para o
        /// executável atual (evita relatar "habilitado" caso o valor aponte para outro caminho).
        /// </summary>
        public static bool IsStartupEnabled()
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            string? value = key?.GetValue(ValueName) as string;
            if (string.IsNullOrEmpty(value))
                return false;

            string exePath = Application.ExecutablePath;
            return value.Trim('"').Equals(exePath, StringComparison.OrdinalIgnoreCase);
        }
    }
}
