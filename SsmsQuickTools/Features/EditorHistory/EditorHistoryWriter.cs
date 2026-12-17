using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>Datos de la hoja en el momento del snapshot (los arma EditorHistoryService).</summary>
    public sealed class SheetSnapshot
    {
        /// <summary>Nombre visible de una hoja sin guardar (<c>SQLQuery1.sql</c>). Se ignora si <see cref="SavedPath"/> tiene valor.</summary>
        public string DisplayName { get; set; }

        /// <summary>Ruta completa si la hoja esta guardada; null si no.</summary>
        public string SavedPath { get; set; }

        public string Server { get; set; }

        public string Database { get; set; }

        public string Text { get; set; }
    }

    /// <summary>
    /// Escribe los snapshots de Editor History (spec 05): dedupe contra el ultimo snapshot de la
    /// ventana, asignacion del archivo de log por ventana y por dia (<see cref="LogFileNamer"/>),
    /// append de cabecera + texto (<see cref="SnapshotFormatter"/>) y depuracion de carpetas
    /// viejas (<see cref="RetentionPolicy"/>). Ningun error sale de aca: se registra en el
    /// ActivityLog y el snapshot se pierde.
    /// <para>
    /// <see cref="Write"/> se llama siempre desde el hilo de UI (eventos de SSMS y DispatcherTimer),
    /// asi que el estado por ventana no necesita lock. La escritura es sincronica a proposito: el
    /// snapshot Close al cerrar SSMS tiene que quedar en disco antes de que termine el proceso.
    /// </para>
    /// </summary>
    public sealed class EditorHistoryWriter
    {
        private readonly EditorHistoryCatalog _catalog;

        // Estado por ventana, con la vista de la hoja (DocView) como clave: se libera solo
        // cuando SSMS descarta la ventana.
        private readonly ConditionalWeakTable<object, WindowState> _windows = new ConditionalWeakTable<object, WindowState>();

        private readonly object _warningLock = new object();
        private string _lastWarning;

        public EditorHistoryWriter(EditorHistoryCatalog catalog)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        private sealed class WindowState
        {
            /// <summary>Ruta completa del log asignado (incluye logPath y carpeta del dia).</summary>
            public string FilePath;

            /// <summary>Identidad con la que se asigno: ruta guardada, o null si la hoja no estaba guardada.</summary>
            public string IdentityPath;

            /// <summary>Hash del ultimo texto grabado en <see cref="FilePath"/>.</summary>
            public string LastHash;
        }

        /// <summary>
        /// Graba un snapshot de la hoja identificada por <paramref name="windowKey"/> (su DocView).
        /// No hace nada si Editor History esta desactivado, si el texto esta vacio o si es igual
        /// al ultimo grabado en el mismo archivo.
        /// </summary>
        public void Write(object windowKey, SnapshotEvent snapshotEvent, SheetSnapshot sheet)
        {
            try
            {
                var settings = _catalog.Settings;
                if (!settings.Enabled || windowKey == null || sheet == null || string.IsNullOrWhiteSpace(sheet.Text))
                {
                    return;
                }

                var now = DateTime.Now;
                var dayDir = Path.Combine(settings.LogPath, LogFileNamer.DayFolderName(now));
                var savedPath = string.IsNullOrEmpty(sheet.SavedPath) ? null : sheet.SavedPath;
                var state = _windows.GetOrCreateValue(windowKey);

                // Archivo nuevo si: primera vez, cambio el dia o logPath, o la hoja se guardo con
                // otro nombre ("guardar como": desde ahi se identifica por la ruta nueva).
                if (state.FilePath == null
                    || !string.Equals(Path.GetDirectoryName(state.FilePath), dayDir, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(state.IdentityPath, savedPath, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(dayDir);
                    var sheetName = savedPath != null ? Path.GetFileName(savedPath) : sheet.DisplayName;
                    var fileName = LogFileNamer.ChooseFileName(sheetName, savedPath, ExistingLogNames(dayDir), name => ReadHeaderDocument(Path.Combine(dayDir, name)));
                    state.FilePath = Path.Combine(dayDir, fileName);
                    state.IdentityPath = savedPath;
                    state.LastHash = null;
                }

                var hash = Hash(sheet.Text);
                if (hash == state.LastHash)
                {
                    return;
                }

                var document = savedPath ?? LogFileNamer.SanitizeFileName(sheet.DisplayName);
                var block = SnapshotFormatter.Format(now, snapshotEvent, sheet.Server, sheet.Database, document, sheet.Text);
                Directory.CreateDirectory(dayDir);
                Append(state.FilePath, block);
                state.LastHash = hash;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                Warn("No se pudo grabar el snapshot " + snapshotEvent + ": " + ex.Message);
            }
        }

        /// <summary>
        /// Borra en segundo plano las carpetas de dia mas viejas que <c>retentionDays</c> dentro
        /// de <c>logPath</c> (solo nombres exactos <c>yyyy-MM-dd</c>). No bloquea al llamador.
        /// </summary>
        public Task PurgeAsync()
        {
            var settings = _catalog.Settings;
            return Task.Run(() => Purge(settings));
        }

        private void Purge(EditorHistorySettings settings)
        {
            if (settings.RetentionDays <= 0)
            {
                return;
            }

            string[] folderNames;
            try
            {
                if (!Directory.Exists(settings.LogPath))
                {
                    return;
                }

                folderNames = Directory.GetDirectories(settings.LogPath).Select(Path.GetFileName).ToArray();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Warn("No se pudo listar " + settings.LogPath + " para depurar: " + ex.Message);
                return;
            }

            foreach (var name in RetentionPolicy.FoldersToDelete(folderNames, DateTime.Now, settings.RetentionDays))
            {
                var dir = Path.Combine(settings.LogPath, name);
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Warn("No se pudo borrar " + dir + ": " + ex.Message);
                }
            }
        }

        private static string[] ExistingLogNames(string dayDir)
        {
            return Directory.EnumerateFiles(dayDir, "*" + LogFileNamer.LogExtension).Select(Path.GetFileName).ToArray();
        }

        /// <summary>Campo documento de la primera cabecera del log, o null si no se puede leer.</summary>
        private static string ReadHeaderDocument(string filePath)
        {
            try
            {
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    return SnapshotFormatter.TryReadDocument(reader.ReadLine());
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Agrega <paramref name="block"/> al final del log con un solo Write y permiso
        /// <c>AppendData</c>: Windows garantiza que cada escritura va al final aunque otra
        /// instancia de SSMS este agregando al mismo archivo. Archivo nuevo: arranca con BOM UTF-8.
        /// </summary>
        private static void Append(string filePath, string block)
        {
            var isNew = !File.Exists(filePath) || new FileInfo(filePath).Length == 0;
            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            var body = encoding.GetBytes(block);
            var bytes = isNew ? encoding.GetPreamble().Concat(body).ToArray() : body;

            using (var stream = new FileStream(filePath, FileMode.Append, FileSystemRights.AppendData, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.None))
            {
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        private static string Hash(string text)
        {
            using (var sha = SHA256.Create())
            {
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
            }
        }

        // Si logPath queda inaccesible, cada F5 fallaria igual: se registra solo cuando el
        // mensaje cambia, para no llenar el ActivityLog.
        private void Warn(string message)
        {
            lock (_warningLock)
            {
                if (message == _lastWarning)
                {
                    return;
                }

                _lastWarning = message;
            }

            EditorHistoryLog.Warning(message);
        }
    }
}
