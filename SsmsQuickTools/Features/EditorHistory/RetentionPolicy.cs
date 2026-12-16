using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Logica pura: decide que carpetas de dia de <c>logPath</c> se borran al depurar (spec 05).
    /// Se conservan exactamente <c>retentionDays</c> dias: hoy y los <c>retentionDays - 1</c>
    /// anteriores. Solo se consideran carpetas cuyo nombre sea exactamente una fecha
    /// <c>yyyy-MM-dd</c>; cualquier otro nombre se ignora (nunca se borra).
    /// </summary>
    public static class RetentionPolicy
    {
        /// <summary>
        /// Nombres de <paramref name="folderNames"/> a borrar, en el orden recibido.
        /// <paramref name="retentionDays"/> &lt;= 0 -> ninguno (depuracion desactivada).
        /// Una carpeta con fecha futura (reloj cambiado) no se borra.
        /// </summary>
        public static IReadOnlyList<string> FoldersToDelete(IEnumerable<string> folderNames, DateTime today, int retentionDays)
        {
            if (retentionDays <= 0 || folderNames == null)
            {
                return new string[0];
            }

            var oldestKept = today.Date.AddDays(-(retentionDays - 1));
            return folderNames
                .Where(name => TryParseDayFolder(name, out var date) && date < oldestKept)
                .ToList();
        }

        /// <summary>True si <paramref name="name"/> es exactamente <c>yyyy-MM-dd</c> y una fecha valida.</summary>
        public static bool TryParseDayFolder(string name, out DateTime date)
        {
            date = default(DateTime);
            return name != null
                && name.Length == LogFileNamer.DayFolderFormat.Length
                && DateTime.TryParseExact(name, LogFileNamer.DayFolderFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }
    }
}
