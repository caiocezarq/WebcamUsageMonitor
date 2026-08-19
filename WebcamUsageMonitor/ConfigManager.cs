// ---------------------------------------------------------------------------
// Webcam Usage Monitor
// Autor: Caio Cezar Queiroz
// Licença: MIT (ver LICENSE na raiz do repositório)
// ---------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebcamUsageMonitor
{
    /// <summary>
    /// Configurações persistentes do aplicativo, salvas em "config.json" ao lado do executável.
    /// </summary>
    public sealed class AppConfig
    {
        [JsonPropertyName("iniciarComWindows")]
        public bool StartWithWindows { get; set; } = false;

        [JsonPropertyName("mostrarNotificacoes")]
        public bool ShowNotifications { get; set; } = true;

        [JsonPropertyName("iniciarMinimizado")]
        public bool StartMinimized { get; set; } = true;

        [JsonPropertyName("registrarHistorico")]
        public bool RecordHistory { get; set; } = true;
    }

    /// <summary>
    /// Responsável por carregar e salvar o config.json, e por sincronizar a opção
    /// "iniciar com Windows" com a chave de registro Run (StartupManager).
    /// </summary>
    internal static class ConfigManager
    {
        private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "config.json");
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                    if (config != null)
                        return config;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao carregar config.json. Usando configuração padrão.", ex);
            }

            // Nenhum arquivo válido encontrado: cria configuração padrão e persiste.
            var defaultConfig = new AppConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        public static void Save(AppConfig config)
        {
            try
            {
                string json = JsonSerializer.Serialize(config, JsonOptions);
                File.WriteAllText(ConfigPath, json);
            }
            catch (Exception ex)
            {
                Logger.LogError("Falha ao salvar config.json.", ex);
            }
        }
    }
}
