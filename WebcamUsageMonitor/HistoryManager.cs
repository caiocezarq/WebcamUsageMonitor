// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Text.Json;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Mantém os últimos 100 eventos de uso de câmera em memória (para exibição rápida
    /// no menu "Histórico") e os persiste em "history.json" para sobreviver a reinícios
    /// do aplicativo.
    /// </summary>
    internal sealed class HistoryManager
    {
        private const int MaxEntries = 100;
        private static readonly string HistoryPath = Path.Combine(AppContext.BaseDirectory, "history.json");

        private readonly LinkedList<CameraHistoryEntry> _entries = new();
        private readonly object _lock = new();

        public HistoryManager()
        {
            LoadFromDisk();
        }

        /// <summary>Adiciona um novo evento ao histórico, descartando o mais antigo se necessário.</summary>
        public void Add(string description, DateTime timestamp)
        {
            lock (_lock)
            {
                _entries.AddFirst(new CameraHistoryEntry(timestamp, description));
                while (_entries.Count > MaxEntries)
                {
                    _entries.RemoveLast();
                }
                SaveToDisk();
            }
        }

        /// <summary>Retorna uma cópia da lista, do evento mais recente para o mais antigo.</summary>
        public IReadOnlyList<CameraHistoryEntry> GetAll()
        {
            lock (_lock)
            {
                return _entries.ToList();
            }
        }

        private void LoadFromDisk()
        {
            try
            {
                if (!File.Exists(HistoryPath))
                    return;

                string json = File.ReadAllText(HistoryPath);
                var raw = JsonSerializer.Deserialize<List<PersistedEntry>>(json);
                if (raw == null)
                    return;

                foreach (var item in raw)
                {
                    _entries.AddLast(new CameraHistoryEntry(item.Timestamp, item.Description));
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao carregar history.json.", ex);
            }
        }

        private void SaveToDisk()
        {
            try
            {
                var raw = _entries.Select(e => new PersistedEntry(e.Timestamp, e.Description)).ToList();
                string json = JsonSerializer.Serialize(raw, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(HistoryPath, json);
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao salvar history.json.", ex);
            }
        }

        private sealed record PersistedEntry(DateTime Timestamp, string Description);
    }
}
