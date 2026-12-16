namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>Evento que dispara un snapshot de la hoja de query (spec 05).</summary>
    public enum SnapshotEvent
    {
        Open,
        Execute,
        Timer,
        Close,
    }

    /// <summary>
    /// Configuracion de Editor History ya normalizada (ver <see cref="EditorHistorySettingsParser"/>):
    /// <see cref="LogPath"/> con variables de entorno expandidas y valores fuera de rango
    /// reemplazados por sus defaults. Inmutable: una recarga del JSON produce una instancia nueva.
    /// </summary>
    public sealed class EditorHistorySettings
    {
        /// <summary>Valor de <c>logPath</c> en el JSON generado y cuando falta o esta vacio.</summary>
        public const string DefaultLogPathTemplate = @"%APPDATA%\SsmsQuickTools\EditorHistory";

        public const int DefaultIntervalMinutes = 5;

        public const int DefaultRetentionDays = 30;

        public EditorHistorySettings(bool enabled, string logPath, int intervalMinutes, int retentionDays)
        {
            Enabled = enabled;
            LogPath = logPath;
            IntervalMinutes = intervalMinutes;
            RetentionDays = retentionDays;
        }

        public static EditorHistorySettings Default { get; } = new EditorHistorySettings(
            enabled: true,
            logPath: EditorHistorySettingsParser.ExpandLogPath(DefaultLogPathTemplate),
            intervalMinutes: DefaultIntervalMinutes,
            retentionDays: DefaultRetentionDays);

        public bool Enabled { get; }

        /// <summary>Carpeta raiz de los logs, ya expandida (sin <c>%VAR%</c>).</summary>
        public string LogPath { get; }

        /// <summary>Minutos entre snapshots <see cref="SnapshotEvent.Timer"/>; 0 = sin timer.</summary>
        public int IntervalMinutes { get; }

        /// <summary>Dias de logs que se conservan al depurar; 0 = sin depuracion.</summary>
        public int RetentionDays { get; }
    }
}
