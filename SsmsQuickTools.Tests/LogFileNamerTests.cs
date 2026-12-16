using System;
using System.Collections.Generic;
using SsmsQuickTools.Features.EditorHistory;
using Xunit;

namespace SsmsQuickTools.Tests
{
    public class LogFileNamerTests
    {
        private static Func<string, string> Headers(Dictionary<string, string> documentByFile)
        {
            return file => documentByFile.TryGetValue(file, out var document) ? document : null;
        }

        [Fact]
        public void DayFolderName_FormatoFecha()
        {
            Assert.Equal("2026-12-05", LogFileNamer.DayFolderName(new DateTime(2026, 12, 5, 23, 59, 59)));
        }

        [Theory]
        [InlineData("SQLQuery1.sql", 1, "SQLQuery1.sql.log")]
        [InlineData("SQLQuery1.sql", 2, "SQLQuery1 (2).sql.log")]
        [InlineData("SQLQuery1.sql", 3, "SQLQuery1 (3).sql.log")]
        [InlineData("foo", 2, "foo (2).log")]
        [InlineData("a.b.sql", 2, "a.b (2).sql.log")]
        public void CandidateName(string baseName, int n, string expected)
        {
            Assert.Equal(expected, LogFileNamer.CandidateName(baseName, n));
        }

        [Fact]
        public void SinGuardar_CarpetaVacia_PrimerNombre()
        {
            Assert.Equal("SQLQuery1.sql.log", LogFileNamer.ChooseFileName("SQLQuery1.sql", null, new string[0], null));
        }

        [Fact]
        public void SinGuardar_ColisionDeNombre_SiguienteLibre()
        {
            var existing = new[] { "SQLQuery1.sql.log", "SQLQuery1 (2).sql.log" };

            Assert.Equal("SQLQuery1 (3).sql.log", LogFileNamer.ChooseFileName("SQLQuery1.sql", null, existing, null));
        }

        [Fact]
        public void SinGuardar_HuecoEnLaNumeracion_UsaElPrimerHueco()
        {
            var existing = new[] { "SQLQuery1.sql.log", "SQLQuery1 (3).sql.log" };

            Assert.Equal("SQLQuery1 (2).sql.log", LogFileNamer.ChooseFileName("SQLQuery1.sql", null, existing, null));
        }

        [Fact]
        public void SinGuardar_NuncaReusaAunqueLaCabeceraCoincida()
        {
            var existing = new[] { "SQLQuery1.sql.log" };
            var headers = Headers(new Dictionary<string, string> { ["SQLQuery1.sql.log"] = "SQLQuery1.sql" });

            Assert.Equal("SQLQuery1 (2).sql.log", LogFileNamer.ChooseFileName("SQLQuery1.sql", null, existing, headers));
        }

        [Fact]
        public void SinGuardar_ComparaNombresSinDistinguirMayusculas()
        {
            var existing = new[] { "sqlquery1.SQL.LOG" };

            Assert.Equal("SQLQuery1 (2).sql.log", LogFileNamer.ChooseFileName("SQLQuery1.sql", null, existing, null));
        }

        [Fact]
        public void Guardada_MismaRuta_ReusaElArchivo()
        {
            var existing = new[] { "foo.sql.log" };
            var headers = Headers(new Dictionary<string, string> { ["foo.sql.log"] = @"C:\x\foo.sql" });

            Assert.Equal("foo.sql.log", LogFileNamer.ChooseFileName("foo.sql", @"C:\x\foo.sql", existing, headers));
        }

        [Fact]
        public void Guardada_RutaSinDistinguirMayusculas_Reusa()
        {
            var existing = new[] { "foo.sql.log" };
            var headers = Headers(new Dictionary<string, string> { ["foo.sql.log"] = @"c:\X\FOO.sql" });

            Assert.Equal("foo.sql.log", LogFileNamer.ChooseFileName("foo.sql", @"C:\x\foo.sql", existing, headers));
        }

        [Fact]
        public void Guardada_OtraRutaMismoNombre_SiguienteLibre()
        {
            var existing = new[] { "foo.sql.log" };
            var headers = Headers(new Dictionary<string, string> { ["foo.sql.log"] = @"C:\x\foo.sql" });

            Assert.Equal("foo (2).sql.log", LogFileNamer.ChooseFileName("foo.sql", @"C:\y\foo.sql", existing, headers));
        }

        [Fact]
        public void Guardada_ReusaElSegundoSiEsElDeSuRuta()
        {
            var existing = new[] { "foo.sql.log", "foo (2).sql.log" };
            var headers = Headers(new Dictionary<string, string>
            {
                ["foo.sql.log"] = @"C:\x\foo.sql",
                ["foo (2).sql.log"] = @"C:\y\foo.sql",
            });

            Assert.Equal("foo (2).sql.log", LogFileNamer.ChooseFileName("foo.sql", @"C:\y\foo.sql", existing, headers));
        }

        [Fact]
        public void Guardada_CabeceraIlegible_NoReusa()
        {
            var existing = new[] { "foo.sql.log" };

            Assert.Equal("foo (2).sql.log", LogFileNamer.ChooseFileName("foo.sql", @"C:\x\foo.sql", existing, _ => null));
        }

        [Fact]
        public void Guardada_NoReusaElLogDeUnaHojaSinGuardarConElMismoNombre()
        {
            // Una hoja guardada como C:\x\SQLQuery1.sql no se mezcla con el log de la hoja nueva SQLQuery1.sql.
            var existing = new[] { "SQLQuery1.sql.log" };
            var headers = Headers(new Dictionary<string, string> { ["SQLQuery1.sql.log"] = "SQLQuery1.sql" });

            Assert.Equal("SQLQuery1 (2).sql.log", LogFileNamer.ChooseFileName("SQLQuery1.sql", @"C:\x\SQLQuery1.sql", existing, headers));
        }

        [Theory]
        [InlineData("a<b>c.sql", "a_b_c.sql")]
        [InlineData("a:b|c?.sql", "a_b_c_.sql")]
        [InlineData("con*asterisco.sql", "con_asterisco.sql")]
        [InlineData("termina en punto. ", "termina en punto")]
        [InlineData("  espacios.sql  ", "espacios.sql")]
        [InlineData("", "SinNombre.sql")]
        [InlineData("...", "SinNombre.sql")]
        [InlineData(null, "SinNombre.sql")]
        public void SanitizeFileName(string name, string expected)
        {
            Assert.Equal(expected, LogFileNamer.SanitizeFileName(name));
        }

        [Fact]
        public void NombreConCaracteresInvalidos_SeUsaSaneado()
        {
            Assert.Equal("a_b.sql.log", LogFileNamer.ChooseFileName("a/b.sql", null, new string[0], null));
        }
    }
}
