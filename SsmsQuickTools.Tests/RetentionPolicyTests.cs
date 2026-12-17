using System;
using SsmsQuickTools.Features.EditorHistory;
using Xunit;

namespace SsmsQuickTools.Tests
{
    public class RetentionPolicyTests
    {
        private static readonly DateTime Today = new DateTime(2026, 12, 15, 18, 30, 0);

        [Fact]
        public void Retencion30_ConservaHoyYLos29Anteriores()
        {
            var folders = new[] { "2026-12-15", "2026-11-16", "2026-11-15", "2026-11-14" };

            Assert.Equal(new[] { "2026-11-15", "2026-11-14" }, RetentionPolicy.FoldersToDelete(folders, Today, 30));
        }

        [Fact]
        public void Retencion1_SoloQuedaHoy()
        {
            var folders = new[] { "2026-12-15", "2026-12-14" };

            Assert.Equal(new[] { "2026-12-14" }, RetentionPolicy.FoldersToDelete(folders, Today, 1));
        }

        [Fact]
        public void HoraDeHoy_NoAfectaElCorte()
        {
            var folders = new[] { "2026-12-14" };

            Assert.Empty(RetentionPolicy.FoldersToDelete(folders, new DateTime(2026, 12, 15, 0, 0, 1), 2));
            Assert.Empty(RetentionPolicy.FoldersToDelete(folders, new DateTime(2026, 12, 15, 23, 59, 59), 2));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void RetencionCeroONegativa_NoBorraNada(int retentionDays)
        {
            var folders = new[] { "2000-01-01", "2026-12-14" };

            Assert.Empty(RetentionPolicy.FoldersToDelete(folders, Today, retentionDays));
        }

        [Fact]
        public void FechaFutura_NoSeBorra()
        {
            Assert.Empty(RetentionPolicy.FoldersToDelete(new[] { "2027-01-01" }, Today, 1));
        }

        [Theory]
        [InlineData("EditorHistory")]
        [InlineData("2026-1-05")]
        [InlineData("2026-01-5")]
        [InlineData("20260105")]
        [InlineData("2026-01-05 ")]
        [InlineData(" 2026-01-05")]
        [InlineData("2026-01-05_bak")]
        [InlineData("2026-02-30")]
        [InlineData("2026-13-01")]
        [InlineData("05-01-2026")]
        [InlineData("")]
        public void NombreQueNoEsFechaExacta_SeIgnora(string name)
        {
            Assert.Empty(RetentionPolicy.FoldersToDelete(new[] { name }, Today, 1));
        }

        [Fact]
        public void Null_ListaVacia()
        {
            Assert.Empty(RetentionPolicy.FoldersToDelete(null, Today, 30));
            Assert.Empty(RetentionPolicy.FoldersToDelete(new string[] { null }, Today, 30));
        }

        [Fact]
        public void MezclaDeNombres_SoloBorraFechasViejas_EnOrdenRecibido()
        {
            var folders = new[] { "2026-01-02", "otra", "2026-12-15", "2026-01-01", "connections.json" };

            Assert.Equal(new[] { "2026-01-02", "2026-01-01" }, RetentionPolicy.FoldersToDelete(folders, Today, 30));
        }
    }
}
