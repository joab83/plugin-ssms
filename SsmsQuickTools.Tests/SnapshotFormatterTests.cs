using System;
using SsmsQuickTools.Features.EditorHistory;
using Xunit;

namespace SsmsQuickTools.Tests
{
    public class SnapshotFormatterTests
    {
        private static readonly DateTime Ts = new DateTime(2026, 12, 15, 14, 32, 5);

        [Fact]
        public void FormatHeader_FormatoDelSpec()
        {
            Assert.Equal(
                @"-- ==== 2026-12-15 14:32:05 | Execute | SERVER\INST | MiBase | C:\x\foo.sql ====",
                SnapshotFormatter.FormatHeader(Ts, SnapshotEvent.Execute, @"SERVER\INST", "MiBase", @"C:\x\foo.sql"));
        }

        [Fact]
        public void FormatHeader_SinConexion_CamposVacios()
        {
            Assert.Equal(
                "-- ==== 2026-12-15 14:32:05 | Open |  |  | SQLQuery1.sql ====",
                SnapshotFormatter.FormatHeader(Ts, SnapshotEvent.Open, null, null, "SQLQuery1.sql"));
        }

        [Theory]
        [InlineData(SnapshotEvent.Open, "Open")]
        [InlineData(SnapshotEvent.Execute, "Execute")]
        [InlineData(SnapshotEvent.Timer, "Timer")]
        [InlineData(SnapshotEvent.Close, "Close")]
        public void FormatHeader_NombreDelEvento(SnapshotEvent snapshotEvent, string expected)
        {
            Assert.Contains(" | " + expected + " | ", SnapshotFormatter.FormatHeader(Ts, snapshotEvent, "s", "d", "x.sql"));
        }

        [Fact]
        public void FormatHeader_SaltosDeLineaEnCampos_SeReemplazan()
        {
            var header = SnapshotFormatter.FormatHeader(Ts, SnapshotEvent.Timer, "s\r\nx", "d\ny", "x.sql");

            Assert.DoesNotContain("\n", header);
            Assert.DoesNotContain("\r", header);
        }

        [Fact]
        public void Format_TextoSinSaltoFinal_AgregaSaltoYLineaEnBlanco()
        {
            var block = SnapshotFormatter.Format(Ts, SnapshotEvent.Execute, "s", "d", "x.sql", "select 1");

            Assert.Equal("-- ==== 2026-12-15 14:32:05 | Execute | s | d | x.sql ====\r\nselect 1\r\n\r\n", block);
        }

        [Fact]
        public void Format_TextoConSaltoFinal_NoLoDuplica()
        {
            var block = SnapshotFormatter.Format(Ts, SnapshotEvent.Execute, "s", "d", "x.sql", "select 1\r\n");

            Assert.Equal("-- ==== 2026-12-15 14:32:05 | Execute | s | d | x.sql ====\r\nselect 1\r\n\r\n", block);
        }

        [Fact]
        public void Format_TextoMultilinea_VaTalCual()
        {
            var block = SnapshotFormatter.Format(Ts, SnapshotEvent.Close, "s", "d", "x.sql", "select 1\nfrom t");

            Assert.EndsWith("====\r\nselect 1\nfrom t\r\n\r\n", block);
        }

        [Fact]
        public void TryReadDocument_DevuelveElUltimoCampo()
        {
            var header = SnapshotFormatter.FormatHeader(Ts, SnapshotEvent.Open, "s", "d", @"C:\x\foo.sql");

            Assert.Equal(@"C:\x\foo.sql", SnapshotFormatter.TryReadDocument(header));
        }

        [Fact]
        public void TryReadDocument_BaseConBarraVertical_NoConfunde()
        {
            var header = SnapshotFormatter.FormatHeader(Ts, SnapshotEvent.Open, "s", "a | b", @"C:\x\foo.sql");

            Assert.Equal(@"C:\x\foo.sql", SnapshotFormatter.TryReadDocument(header));
        }

        [Fact]
        public void TryReadDocument_ToleraCrLfYBom()
        {
            var header = "\uFEFF" + SnapshotFormatter.FormatHeader(Ts, SnapshotEvent.Open, "s", "d", "SQLQuery1.sql") + "\r\n";

            Assert.Equal("SQLQuery1.sql", SnapshotFormatter.TryReadDocument(header));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("select 1")]
        [InlineData("-- ==== sin cierre")]
        [InlineData("-- ==== sin separadores ====")]
        public void TryReadDocument_NoEsCabecera_Null(string line)
        {
            Assert.Null(SnapshotFormatter.TryReadDocument(line));
        }
    }
}
