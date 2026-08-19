// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Diagnostics;

namespace WebcamUsageMonitor.Utils
{
    /// <summary>
    /// Resolve informações de processo (PID, nome, caminho) a partir do caminho de
    /// executável exposto pela chave de registro do ConsentStore.
    ///
    /// JUSTIFICATIVA TÉCNICA:
    /// O ConsentStore (HKCU\...\CapabilityAccessManager\ConsentStore\webcam\NonPackaged)
    /// identifica o aplicativo apenas pelo CAMINHO DO EXECUTÁVEL (o nome da subchave é o
    /// caminho completo com '\' substituído por '#'). O Windows não grava o PID nessa
    /// chave porque o valor de registro sobrevive a múltiplas execuções do mesmo programa
    /// e não faz sentido associá-lo a um processo específico.
    ///
    /// Para obter o PID no momento do evento, correlacionamos o caminho do executável com
    /// os processos atualmente em execução via Process.GetProcesses() + MainModule.FileName
    /// (System.Diagnostics, documentado pela Microsoft). Essa é a forma suportada e não
    /// exige privilégios administrativos para processos do mesmo usuário. Processos de
    /// outro usuário/sessão ou protegidos (ex.: alguns serviços) podem negar acesso ao
    /// MainModule — nesse caso, o PID fica como null e apenas nome/caminho são reportados.
    /// </summary>
    internal static class ProcessHelper
    {
        /// <summary>
        /// Converte o nome de subchave do NonPackaged (ex.: "C#Program Files#App#app.exe")
        /// para o caminho real do executável (ex.: "C:\Program Files\App\app.exe").
        /// </summary>
        public static string DecodeNonPackagedKeyName(string keyName)
        {
            // O primeiro '#' após a letra da unidade substitui o ':'; os demais substituem '\'.
            // Exemplo observado: "C#Users#user#AppData#Local#Discord#app-1.0#Discord.exe"
            if (string.IsNullOrEmpty(keyName)) return keyName;

            var chars = keyName.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] == '#')
                {
                    chars[i] = (i == 1) ? ':' : '\\';
                }
            }
            return new string(chars);
        }

        /// <summary>
        /// Extrai apenas o nome do executável (ex.: "chrome.exe") a partir de um caminho completo.
        /// </summary>
        public static string GetExecutableName(string fullPath)
        {
            try
            {
                return Path.GetFileName(fullPath);
            }
            catch
            {
                return fullPath;
            }
        }

        /// <summary>
        /// Procura, entre os processos em execução, aquele cujo módulo principal corresponde
        /// ao caminho de executável informado. Retorna null se não encontrar (processo pode já
        /// ter encerrado) ou se o acesso ao módulo for negado.
        /// </summary>
        public static (int Pid, string ExecutablePath)? TryFindRunningProcess(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
                return null;

            Process[] processes = Process.GetProcesses();
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        string? modulePath = process.MainModule?.FileName;
                        if (modulePath != null &&
                            string.Equals(modulePath, executablePath, StringComparison.OrdinalIgnoreCase))
                        {
                            return (process.Id, modulePath);
                        }
                    }
                    catch
                    {
                        // Acesso negado (processo de outro usuário/elevado) ou processo
                        // encerrado entre a enumeração e a leitura — ignorar e seguir.
                    }
                }
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }

            return null;
        }
    }
}
