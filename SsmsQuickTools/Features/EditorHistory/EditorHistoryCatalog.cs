using System;
using System.IO;
using System.Text;
using System.Threading;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Carga y observa la configuracion de Editor History
    /// (<c>%APPDATA%\SsmsQuickTools\editorhistory.json</c>, spec 05). Si el archivo no existe lo
    /// genera con <see cref="EditorHistorySettingsParser.DefaultJson"/>. Recarga en caliente con
    /// <see cref="FileSystemWatcher"/>, como <c>ConnectionCatalog</c>. Un JSON invalido no cambia
    /// nada: se conserva la ultima configuracion valida (o los defaults si nunca hubo una) y se
    /// registra en el ActivityLog.
    /// </summary>
    public sealed class EditorHistoryCatalog : IDisposable
    {
        public const string FileName = "editorhistory.json";

        // El watcher suele disparar mientras el editor todavia tiene el archivo abierto para
        // escritura; unos reintentos cortos evitan perder ese cambio (puede no haber otro evento).
        private const int ReadAttempts = 3;
        private const int ReadRetryDelayMs = 150;

        private readonly string _configPath;
        private readonly FileSystemWatcher _watcher;
        private readonly object _reloadLock = new object();
        private volatile EditorHistorySettings _settings = EditorHistorySettings.Default;

        /// <summary>
        /// Se dispara (en un hilo cualquiera) cuando una recarga produce una configuracion
        /// distinta de la anterior.
        /// </summary>
        public event EventHandler Changed;

        public EditorHistoryCatalog()
        {
            var configDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SsmsQuickTools");
            _configPath = Path.Combine(configDir, FileName);

            try
            {
                Directory.CreateDirectory(configDir);
                if (!File.Exists(_configPath))
                {
                    File.WriteAllText(_configPath, EditorHistorySettingsParser.DefaultJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                EditorHistoryLog.Warning("No se pudo crear " + _configPath + ": " + ex.Message + ". Se usa la configuracion por defecto.");
            }

            Reload();

            try
            {
                _watcher = new FileSystemWatcher(configDir, FileName)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                _watcher.Changed += (s, e) => Reload();
                _watcher.Created += (s, e) => Reload();
                _watcher.Renamed += (s, e) => Reload();
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException)
            {
                EditorHistoryLog.Warning("No se pudo observar " + _configPath + ": " + ex.Message + ". Los cambios aplican al reiniciar SSMS.");
            }
        }

        public string ConfigPath => _configPath;

        /// <summary>Configuracion vigente (ultima valida). Nunca null.</summary>
        public EditorHistorySettings Settings => _settings;

        public void Reload()
        {
            bool changed;
            lock (_reloadLock)
            {
                if (!TryReadConfig(out var json))
                {
                    return;
                }

                if (!EditorHistorySettingsParser.TryParse(json, out var parsed, out var error))
                {
                    EditorHistoryLog.Warning(_configPath + " invalido, se mantiene la configuracion anterior. " + error);
                    return;
                }

                changed = !SameValues(parsed, _settings);
                _settings = parsed;
            }

            if (changed)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private bool TryReadConfig(out string json)
        {
            json = null;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using (var stream = new FileStream(_configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                    {
                        json = reader.ReadToEnd();
                        return true;
                    }
                }
                catch (FileNotFoundException)
                {
                    // Borrado o renombrado en medio de un guardado: se conserva lo que habia.
                    return false;
                }
                catch (DirectoryNotFoundException)
                {
                    return false;
                }
                catch (IOException ex)
                {
                    if (attempt >= ReadAttempts)
                    {
                        EditorHistoryLog.Warning("No se pudo leer " + _configPath + ": " + ex.Message);
                        return false;
                    }

                    Thread.Sleep(ReadRetryDelayMs);
                }
                catch (UnauthorizedAccessException ex)
                {
                    EditorHistoryLog.Warning("No se pudo leer " + _configPath + ": " + ex.Message);
                    return false;
                }
            }
        }

        private static bool SameValues(EditorHistorySettings a, EditorHistorySettings b)
        {
            return a.Enabled == b.Enabled
                && string.Equals(a.LogPath, b.LogPath, StringComparison.OrdinalIgnoreCase)
                && a.IntervalMinutes == b.IntervalMinutes
                && a.RetentionDays == b.RetentionDays;
        }

        public void Dispose()
        {
            _watcher?.Dispose();
        }
    }
}
