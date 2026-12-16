using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Logica pura: elige el archivo de log de una hoja dentro de la carpeta del dia (spec 05,
    /// "Identidad de la hoja").
    /// <list type="bullet">
    /// <item>Hoja guardada: reusa el log cuya cabecera tenga la misma ruta completa; si no hay,
    /// el primer nombre libre.</item>
    /// <item>Hoja sin guardar: siempre el primer nombre libre (cada ventana su archivo).</item>
    /// </list>
    /// Nombres candidatos: <c>SQLQuery1.sql.log</c>, <c>SQLQuery1 (2).sql.log</c>,
    /// <c>SQLQuery1 (3).sql.log</c>...
    /// </summary>
    public static class LogFileNamer
    {
        public const string DayFolderFormat = "yyyy-MM-dd";

        public const string LogExtension = ".log";

        private const string FallbackName = "SinNombre.sql";

        /// <summary>Nombre de la carpeta del dia (fecha local) dentro de <c>logPath</c>.</summary>
        public static string DayFolderName(DateTime localDate)
        {
            return localDate.ToString(DayFolderFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Nombre de archivo (sin carpeta) para la hoja.
        /// </summary>
        /// <param name="sheetName">Nombre visible de la hoja (<c>SQLQuery1.sql</c>, <c>foo.sql</c>).</param>
        /// <param name="savedPath">Ruta completa si la hoja esta guardada; null o vacio si no.</param>
        /// <param name="existingFileNames">Archivos que ya existen (o estan reservados) en la carpeta del dia.</param>
        /// <param name="readHeaderDocument">
        /// Devuelve el campo documento de la primera cabecera de un archivo existente, o null si no
        /// se puede leer. Solo se usa para hojas guardadas.
        /// </param>
        public static string ChooseFileName(string sheetName, string savedPath, IEnumerable<string> existingFileNames, Func<string, string> readHeaderDocument)
        {
            var existing = new HashSet<string>(existingFileNames ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var baseName = SanitizeFileName(sheetName);
            var isSaved = !string.IsNullOrEmpty(savedPath);

            for (var n = 1; ; n++)
            {
                var candidate = CandidateName(baseName, n);
                if (!existing.Contains(candidate))
                {
                    return candidate;
                }

                if (isSaved && readHeaderDocument != null
                    && string.Equals(readHeaderDocument(candidate), savedPath, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }

        /// <summary>
        /// Candidato numero <paramref name="n"/>: 1 = <c>nombre.ext.log</c>;
        /// n &gt; 1 = <c>nombre (n).ext.log</c>.
        /// </summary>
        public static string CandidateName(string baseName, int n)
        {
            if (n <= 1)
            {
                return baseName + LogExtension;
            }

            var extension = Path.GetExtension(baseName);
            var stem = baseName.Substring(0, baseName.Length - extension.Length);
            return stem + " (" + n.ToString(CultureInfo.InvariantCulture) + ")" + extension + LogExtension;
        }

        /// <summary>
        /// Reemplaza caracteres invalidos para un nombre de archivo por <c>_</c> y quita puntos y
        /// espacios finales (Windows los descarta). Vacio -> <c>SinNombre.sql</c>.
        /// </summary>
        public static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = (name ?? string.Empty).Trim().Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray();
            var cleaned = new string(chars).TrimEnd('.', ' ');
            return cleaned.Length == 0 ? FallbackName : cleaned;
        }
    }
}
