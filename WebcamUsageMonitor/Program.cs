// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Threading;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Ponto de entrada do aplicativo. Não há janela principal visível: o aplicativo
    /// existe inteiramente na bandeja do sistema (ver TrayApplication.cs).
    /// </summary>
    internal static class Program
    {
        // Nome único para o Mutex de instância única. Evita que o usuário abra o
        // aplicativo duas vezes (o que duplicaria o ícone na bandeja e o monitoramento).
        private const string SingleInstanceMutexName = "Landix.WebcamUsageMonitor.SingleInstance";

        [STAThread]
        private static void Main()
        {
            using var singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isNewInstance);

            if (!isNewInstance)
            {
                Logger.Log("Já existe uma instância em execução. Encerrando esta nova instância.");
                return;
            }

            try
            {
                // Configurações padrão de um aplicativo WinForms moderno (DPI, estilos visuais).
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                // Encerra o processo completamente quando o "motor" de bandeja for finalizado
                // (Sair no menu), mesmo sem nenhum Form visível "principal" no sentido clássico.
                Application.ThreadException += (_, e) =>
                    Logger.LogError("Exceção não tratada na thread de UI.", e.Exception);

                AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                {
                    if (e.ExceptionObject is Exception ex)
                        Logger.LogError("Exceção não tratada fora da thread de UI.", ex);
                };

                Logger.Log("WebcamUsageMonitor iniciado.");
                Application.Run(new TrayApplication());
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha fatal ao iniciar o aplicativo.", ex);
            }
            finally
            {
                Logger.Log("WebcamUsageMonitor encerrado.");
            }
        }
    }
}
