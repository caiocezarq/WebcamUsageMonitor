// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

namespace WebcamUsageMonitor
{
    /// <summary>Estado atual (agregado, considerando todas as aplicações) da webcam.</summary>
    public enum CameraUsageState
    {
        Free,
        InUse
    }

    /// <summary>Tipo de transição detectada para uma aplicação específica.</summary>
    public enum CameraUsageTransition
    {
        Started,
        Stopped
    }

    /// <summary>
    /// Dados de um evento de início/fim de uso de câmera por uma aplicação específica.
    /// </summary>
    public sealed class CameraUsageEventArgs : EventArgs
    {
        public CameraUsageTransition Transition { get; }
        public string ExecutableName { get; }
        public string? ExecutablePath { get; }
        public int? ProcessId { get; }
        public DateTime Timestamp { get; }

        public CameraUsageEventArgs(
            CameraUsageTransition transition,
            string executableName,
            string? executablePath,
            int? processId,
            DateTime timestamp)
        {
            Transition = transition;
            ExecutableName = executableName;
            ExecutablePath = executablePath;
            ProcessId = processId;
            Timestamp = timestamp;
        }
    }

    /// <summary>Um registro de histórico exibido no menu "Histórico".</summary>
    public sealed class CameraHistoryEntry
    {
        public DateTime Timestamp { get; }
        public string Description { get; }

        public CameraHistoryEntry(DateTime timestamp, string description)
        {
            Timestamp = timestamp;
            Description = description;
        }

        public override string ToString() => $"{Timestamp:HH:mm:ss}  {Description}";
    }
}
