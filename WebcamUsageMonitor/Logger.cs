// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Logger simples, thread-safe, com rotação diária de arquivo.
    /// Escreve em "logs\yyyy-MM-dd.log", ao lado do executável.
    ///
    /// Projetado para custo mínimo de CPU: cada chamada faz um append de uma linha
    /// (FileStream com FileMode.Append), sem manter buffers em memória nem threads
    /// dedicadas. O lock garante segurança entre a thread de UI, a thread de
    /// observação de registro e a thread de mensagens do Win32.
    /// </summary>
    internal static class Logger
    {
        private static readonly object _lock = new();
        private static string LogDirectory => Path.Combine(AppContext.BaseDirectory, "logs");

        public static void Log(string message)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(LogDirectory);
                    string file = Path.Combine(LogDirectory, $"{DateTime.Now:yyyy-MM-dd}.log");
                    string line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}";
                    File.AppendAllText(file, line);
                }
            }
            catch
            {
                // O logging nunca deve derrubar o aplicativo (ex.: disco cheio,
                // pasta sem permissão de escrita). Falha de log é silenciosamente ignorada.
            }
        }

        public static void LogError(string message, Exception ex)
        {
            Log($"ERRO: {message} | {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
        }
    }
}
