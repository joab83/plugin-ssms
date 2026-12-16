using System;
using System.ComponentModel.Design;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Comando "Open Editor History Folder" en el menu Quick Tools (spec 05): abre <c>logPath</c>
    /// (configuracion vigente) en el Explorador de Windows; si la carpeta no existe la crea.
    /// </summary>
    public sealed class OpenEditorHistoryFolderCommand
    {
        private readonly AsyncPackage _package;
        private readonly OleMenuCommandService _commandService;
        private readonly EditorHistoryCatalog _catalog;

        public OpenEditorHistoryFolderCommand(AsyncPackage package, OleMenuCommandService commandService, EditorHistoryCatalog catalog)
        {
            _package = package;
            _commandService = commandService;
            _catalog = catalog;
        }

        public void Register()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var commandId = new CommandID(PackageGuids.QuickToolsCmdSet, (int)PkgCmdId.OpenEditorHistoryFolderCommand);
            _commandService.AddCommand(new OleMenuCommand(Execute, commandId));
        }

        private void Execute(object sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var logPath = _catalog.Settings.LogPath;
            try
            {
                Directory.CreateDirectory(logPath);
                Process.Start("explorer.exe", "\"" + logPath + "\"");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                || ex is NotSupportedException || ex is System.ComponentModel.Win32Exception)
            {
                VsShellUtilities.ShowMessageBox(
                    _package,
                    "No se pudo abrir la carpeta de Editor History:" + Environment.NewLine + logPath + Environment.NewLine + Environment.NewLine + ex.Message,
                    "SsmsQuickTools",
                    OLEMSGICON.OLEMSGICON_WARNING,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            }
        }
    }
}
