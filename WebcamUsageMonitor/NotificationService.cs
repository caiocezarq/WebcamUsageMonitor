// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using WebcamUsageMonitor.Utils;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Envia notificações Toast nativas do Windows (a mesma tecnologia usada pelo
    /// Windows 11 para notificações de apps modernos), via a API do Windows Runtime
    /// "Windows.UI.Notifications", disponível para projetos .NET Desktop porque o
    /// TargetFramework é "net8.0-windows10.0.19041.0".
    ///
    /// Referência oficial:
    /// https://learn.microsoft.com/windows/apps/design/shell/tiles-and-notifications/send-local-toast?tabs=uwp
    ///
    /// LIMITAÇÃO DOCUMENTADA:
    /// Para apps "unpackaged" (sem empacotamento MSIX), é necessário registrar um
    /// AppUserModelID e um atalho no Menu Iniciar (ver ShortcutHelper) ANTES de a
    /// primeira notificação ser exibida, e chamar SetCurrentProcessExplicitAppUserModelID
    /// no início do processo. Sem isso, o Windows pode ignorar silenciosamente o Show().
    /// </summary>
    internal sealed class NotificationService
    {
        private readonly bool _available;

        public NotificationService()
        {
            try
            {
                // 1) Define a identidade do processo (AUMID) — deve ser chamado antes de
                //    qualquer janela ser criada ou notificação exibida.
                NativeMethods.SetCurrentProcessExplicitAppUserModelID(ShortcutHelper.AppId);

                // 2) Garante que existe um atalho no Menu Iniciar apontando para este AUMID.
                ShortcutHelper.EnsureShortcutExists();

                _available = true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Notificações Toast indisponíveis nesta máquina.", ex);
                _available = false;
            }
        }

        public void ShowCameraStarted(string executableName)
        {
            Show("Webcam em uso", $"{executableName} iniciou o uso da câmera.");
        }

        public void ShowCameraStopped()
        {
            Show("Webcam liberada", "A câmera não está mais sendo utilizada.");
        }

        private void Show(string title, string message)
        {
            if (!_available)
                return;

            try
            {
                // Monta o XML do Toast manualmente (schema documentado "ToastGeneric"),
                // evitando dependência de bibliotecas de terceiros para montar o conteúdo.
                string xml = $"""
                <toast>
                    <visual>
                        <binding template="ToastGeneric">
                            <text>{SecurityElement.Escape(title)}</text>
                            <text>{SecurityElement.Escape(message)}</text>
                        </binding>
                    </visual>
                </toast>
                """;

                var doc = new XmlDocument();
                doc.LoadXml(xml);

                var toast = new ToastNotification(doc);
                ToastNotificationManager.CreateToastNotifier(ShortcutHelper.AppId).Show(toast);
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao exibir notificação Toast.", ex);
            }
        }

        private static class SecurityElement
        {
            // Escapa caracteres especiais de XML (evita quebrar o parser caso o nome do
            // executável contenha caracteres como '&', '<', '>').
            public static string Escape(string value) =>
                value
                    .Replace("&", "&amp;")
                    .Replace("<", "&lt;")
                    .Replace(">", "&gt;")
                    .Replace("\"", "&quot;")
                    .Replace("'", "&apos;");
        }
    }
}
