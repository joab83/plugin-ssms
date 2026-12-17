using System;
using System.Globalization;
using System.Text;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Logica pura: arma el bloque que se agrega al log por cada snapshot (spec 05):
    /// una cabecera de una linea, comentario T-SQL para que el log se pueda abrir como <c>.sql</c>,
    /// seguida del texto completo de la hoja y una linea en blanco.
    /// <code>-- ==== 2026-12-15 14:32:05 | Execute | SERVER\INST | MiBase | C:\x\foo.sql ====</code>
    /// </summary>
    public static class SnapshotFormatter
    {
        public const string HeaderPrefix = "-- ==== ";

        public const string HeaderSuffix = " ====";

        private const string FieldSeparator = " | ";

        private const string NewLine = "\r\n";

        /// <summary>
        /// Cabecera del snapshot. <paramref name="server"/> y <paramref name="database"/> quedan
        /// vacios si la hoja no esta conectada. <paramref name="document"/> es la ruta completa
        /// si la hoja esta guardada, o su nombre visible (<c>SQLQuery1.sql</c>) si no.
        /// </summary>
        public static string FormatHeader(DateTime timestamp, SnapshotEvent snapshotEvent, string server, string database, string document)
        {
            return HeaderPrefix
                + timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + FieldSeparator
                + snapshotEvent + FieldSeparator
                + Clean(server) + FieldSeparator
                + Clean(database) + FieldSeparator
                + Clean(document)
                + HeaderSuffix;
        }

        /// <summary>
        /// Bloque completo: cabecera, texto de la hoja (con salto de linea final si no lo tiene) y
        /// una linea en blanco. Saltos de linea CRLF en lo que agrega el formateador; el texto de
        /// la hoja va tal cual.
        /// </summary>
        public static string Format(DateTime timestamp, SnapshotEvent snapshotEvent, string server, string database, string document, string text)
        {
            var body = text ?? string.Empty;
            var sb = new StringBuilder(body.Length + 128);
            sb.Append(FormatHeader(timestamp, snapshotEvent, server, database, document)).Append(NewLine);
            sb.Append(body);
            if (!body.EndsWith("\n", StringComparison.Ordinal))
            {
                sb.Append(NewLine);
            }

            sb.Append(NewLine);
            return sb.ToString();
        }

        /// <summary>
        /// Devuelve el campo documento (ruta o nombre) de una linea de cabecera, o null si
        /// <paramref name="headerLine"/> no es una cabecera de snapshot. Se toma el ultimo campo:
        /// una ruta de Windows no puede contener <c>|</c>, pero un nombre de base si.
        /// </summary>
        public static string TryReadDocument(string headerLine)
        {
            if (headerLine == null)
            {
                return null;
            }

            var line = headerLine.TrimStart('\uFEFF').TrimEnd('\r', '\n');
            if (!line.StartsWith(HeaderPrefix, StringComparison.Ordinal) || !line.EndsWith(HeaderSuffix, StringComparison.Ordinal))
            {
                return null;
            }

            var inner = line.Substring(HeaderPrefix.Length, line.Length - HeaderPrefix.Length - HeaderSuffix.Length);
            var lastSeparator = inner.LastIndexOf(FieldSeparator, StringComparison.Ordinal);
            if (lastSeparator < 0)
            {
                return null;
            }

            return inner.Substring(lastSeparator + FieldSeparator.Length);
        }

        // Un salto de linea en un campo partiria la cabecera en dos.
        private static string Clean(string value)
        {
            return (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }
    }
}
