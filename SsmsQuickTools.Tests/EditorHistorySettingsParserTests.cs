using System;
using System.IO;
using SsmsQuickTools.Features.EditorHistory;
using Xunit;

namespace SsmsQuickTools.Tests
{
    public class EditorHistorySettingsParserTests
    {
        private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        private static readonly string DefaultLogPath = Path.Combine(AppData, "SsmsQuickTools", "EditorHistory");

        private static EditorHistorySettings ParseOk(string json)
        {
            Assert.True(EditorHistorySettingsParser.TryParse(json, out var settings, out var error), error);
            Assert.NotNull(settings);
            return settings;
        }

        private static string ParseError(string json)
        {
            Assert.False(EditorHistorySettingsParser.TryParse(json, out var settings, out var error));
            Assert.Null(settings);
            Assert.False(string.IsNullOrEmpty(error));
            return error;
        }

        [Fact]
        public void DefaultJson_DaLosValoresPorDefecto()
        {
            var s = ParseOk(EditorHistorySettingsParser.DefaultJson);

            Assert.True(s.Enabled);
            Assert.Equal(DefaultLogPath, s.LogPath);
            Assert.Equal(5, s.IntervalMinutes);
            Assert.Equal(30, s.RetentionDays);
        }

        [Fact]
        public void Default_CoincideConDefaultJson()
        {
            var s = ParseOk(EditorHistorySettingsParser.DefaultJson);
            var d = EditorHistorySettings.Default;

            Assert.Equal(d.Enabled, s.Enabled);
            Assert.Equal(d.LogPath, s.LogPath);
            Assert.Equal(d.IntervalMinutes, s.IntervalMinutes);
            Assert.Equal(d.RetentionDays, s.RetentionDays);
        }

        [Fact]
        public void ObjetoVacio_TodoPorDefecto()
        {
            var s = ParseOk("{}");

            Assert.True(s.Enabled);
            Assert.Equal(DefaultLogPath, s.LogPath);
            Assert.Equal(5, s.IntervalMinutes);
            Assert.Equal(30, s.RetentionDays);
        }

        [Fact]
        public void ValoresExplicitos_SeRespetan()
        {
            var s = ParseOk(@"{ ""enabled"": false, ""logPath"": ""D:\\Logs\\Ssms"", ""intervalMinutes"": 1, ""retentionDays"": 7 }");

            Assert.False(s.Enabled);
            Assert.Equal(@"D:\Logs\Ssms", s.LogPath);
            Assert.Equal(1, s.IntervalMinutes);
            Assert.Equal(7, s.RetentionDays);
        }

        [Fact]
        public void Ceros_SeRespetan_DesactivanTimerYDepuracion()
        {
            var s = ParseOk(@"{ ""intervalMinutes"": 0, ""retentionDays"": 0 }");

            Assert.Equal(0, s.IntervalMinutes);
            Assert.Equal(0, s.RetentionDays);
        }

        [Fact]
        public void Negativos_VuelvenAlDefault()
        {
            var s = ParseOk(@"{ ""intervalMinutes"": -1, ""retentionDays"": -10 }");

            Assert.Equal(5, s.IntervalMinutes);
            Assert.Equal(30, s.RetentionDays);
        }

        [Theory]
        [InlineData(@"{ ""logPath"": """" }")]
        [InlineData(@"{ ""logPath"": ""   "" }")]
        [InlineData(@"{ ""logPath"": null }")]
        public void LogPathVacioONulo_Default(string json)
        {
            Assert.Equal(DefaultLogPath, ParseOk(json).LogPath);
        }

        [Fact]
        public void LogPath_ExpandeVariablesDeEntorno()
        {
            var s = ParseOk(@"{ ""logPath"": ""%APPDATA%\\Otro"" }");

            Assert.Equal(Path.Combine(AppData, "Otro"), s.LogPath);
        }

        [Fact]
        public void LogPath_SeRecortanEspacios()
        {
            Assert.Equal(@"D:\Logs", ParseOk(@"{ ""logPath"": ""  D:\\Logs  "" }").LogPath);
        }

        [Fact]
        public void LlavesYComillasDentroDeStrings_NoConfundenElCierre()
        {
            Assert.Equal(@"C:\a}{\""b", ParseOk(@"{ ""logPath"": ""C:\\a}{\\\""b"" }").LogPath);
        }

        [Fact]
        public void CamposDesconocidos_SeIgnoran()
        {
            var s = ParseOk(@"{ ""enabled"": false, ""otro"": 123 }");

            Assert.False(s.Enabled);
        }

        [Fact]
        public void ConBomUtf8_SeInterpreta()
        {
            var s = ParseOk("\uFEFF{ \"enabled\": false }");

            Assert.False(s.Enabled);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public void Vacio_Error(string json)
        {
            ParseError(json);
        }

        [Theory]
        [InlineData("{ \"enabled\": true ")]
        [InlineData("{ \"logPath\": \"C:\\\\a}\" ")]
        [InlineData("{ \"enabled\": true } basura")]
        [InlineData("{ \"enabled\": true }}")]
        [InlineData("no es json")]
        [InlineData("[1, 2]")]
        [InlineData("null")]
        public void JsonMalFormado_Error(string json)
        {
            ParseError(json);
        }

        [Theory]
        [InlineData(@"{ ""intervalMinutes"": ""cinco"" }")]
        [InlineData(@"{ ""enabled"": ""si"" }")]
        [InlineData(@"{ ""retentionDays"": 1.5 }")]
        public void TipoEquivocado_Error(string json)
        {
            ParseError(json);
        }
    }
}
