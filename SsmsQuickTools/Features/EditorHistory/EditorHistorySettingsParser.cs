using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Logica pura: texto de <c>editorhistory.json</c> -> <see cref="EditorHistorySettings"/>
    /// normalizado. Reglas (spec 05, "Modelo de datos"):
    /// <c>logPath</c> vacio o ausente -> default; <c>intervalMinutes</c> ausente o negativo -> 5
    /// (0 = sin timer); <c>retentionDays</c> ausente o negativo -> 30 (0 = sin depuracion);
    /// <c>enabled</c> ausente -> true. JSON mal formado o con tipos equivocados -> error, para que
    /// el llamador conserve la ultima configuracion valida.
    /// </summary>
    public static class EditorHistorySettingsParser
    {
        /// <summary>Contenido del archivo que se genera cuando no existe.</summary>
        public const string DefaultJson = @"{
  ""enabled"": true,
  ""logPath"": ""%APPDATA%\\SsmsQuickTools\\EditorHistory"",
  ""intervalMinutes"": 5,
  ""retentionDays"": 30
}";

        [DataContract]
        private sealed class SettingsDto
        {
            [DataMember(Name = "enabled")]
            public bool? Enabled { get; set; }

            [DataMember(Name = "logPath")]
            public string LogPath { get; set; }

            [DataMember(Name = "intervalMinutes")]
            public int? IntervalMinutes { get; set; }

            [DataMember(Name = "retentionDays")]
            public int? RetentionDays { get; set; }
        }

        /// <summary>
        /// Interpreta <paramref name="json"/>. Devuelve false (y <paramref name="error"/> con el
        /// motivo) si el texto no es un objeto JSON valido para este esquema.
        /// </summary>
        public static bool TryParse(string json, out EditorHistorySettings settings, out string error)
        {
            settings = null;
            error = null;

            // DataContractJsonSerializer no tolera un BOM al inicio (ver ConnectionCatalog).
            var text = (json ?? string.Empty).TrimStart('﻿');
            if (text.Trim().Length == 0)
            {
                error = "El archivo esta vacio.";
                return false;
            }

            if (!IsCompleteJsonObject(text))
            {
                error = "El archivo no contiene un objeto JSON completo.";
                return false;
            }

            SettingsDto dto;
            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                {
                    dto = new DataContractJsonSerializer(typeof(SettingsDto)).ReadObject(stream) as SettingsDto;
                }
            }
            catch (Exception ex) when (ex is SerializationException || ex is XmlException || ex is InvalidCastException || ex is FormatException || ex is OverflowException)
            {
                error = "JSON invalido: " + ex.Message;
                return false;
            }

            if (dto == null)
            {
                error = "El archivo no contiene un objeto JSON.";
                return false;
            }

            var logPath = string.IsNullOrWhiteSpace(dto.LogPath)
                ? EditorHistorySettings.DefaultLogPathTemplate
                : dto.LogPath.Trim();

            settings = new EditorHistorySettings(
                enabled: dto.Enabled ?? true,
                logPath: ExpandLogPath(logPath),
                intervalMinutes: NonNegativeOrDefault(dto.IntervalMinutes, EditorHistorySettings.DefaultIntervalMinutes),
                retentionDays: NonNegativeOrDefault(dto.RetentionDays, EditorHistorySettings.DefaultRetentionDays));
            return true;
        }

        /// <summary>Expande <c>%VAR%</c> en <paramref name="logPath"/>.</summary>
        public static string ExpandLogPath(string logPath)
        {
            return Environment.ExpandEnvironmentVariables(logPath ?? string.Empty);
        }

        /// <summary>
        /// <see cref="DataContractJsonSerializer"/> (y el lector JSON de la misma libreria) aceptan
        /// un objeto sin cerrar -- archivo truncado, por ejemplo leido a mitad de una escritura -- y
        /// un array en la raiz. Esta pasada exige que la raiz sea un objeto y que sus llaves y
        /// corchetes cierren (fuera de strings) sin texto despues. La sintaxis del contenido la
        /// valida despues el propio serializador.
        /// </summary>
        private static bool IsCompleteJsonObject(string text)
        {
            var start = SkipWhitespace(text, 0);
            if (start >= text.Length || text[start] != '{')
            {
                return false;
            }

            var depth = 0;
            var inString = false;
            for (var i = start; i < text.Length; i++)
            {
                var c = text[i];
                if (inString)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                switch (c)
                {
                    case '"':
                        inString = true;
                        break;
                    case '{':
                    case '[':
                        depth++;
                        break;
                    case '}':
                    case ']':
                        depth--;
                        if (depth == 0)
                        {
                            return SkipWhitespace(text, i + 1) == text.Length;
                        }

                        break;
                }
            }

            return false;
        }

        private static int SkipWhitespace(string text, int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            return index;
        }

        private static int NonNegativeOrDefault(int? value, int defaultValue)
        {
            return value.HasValue && value.Value >= 0 ? value.Value : defaultValue;
        }
    }
}
