using Microsoft.VisualStudio.Shell;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Avisos de Editor History al ActivityLog de SSMS (spec 05: errores silenciosos para el
    /// usuario). Se puede llamar desde cualquier hilo -- el <c>FileSystemWatcher</c> y la
    /// depuracion corren fuera del hilo de UI -- y nunca bloquea al llamador: el registro se hace
    /// en el hilo de UI de forma asincronica.
    /// </summary>
    internal static class EditorHistoryLog
    {
        private const string Source = "SsmsQuickTools.EditorHistory";

        public static void Warning(string message)
        {
            // Fire-and-forget a proposito: esperar el hilo de UI desde el watcher o desde una
            // escritura en segundo plano podria trabarlos. FileAndForget reporta fallas a la
            // telemetria de VS en vez de perderlas.
#pragma warning disable VSSDK007
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                ActivityLog.TryLogWarning(Source, message);
            }).FileAndForget("SsmsQuickTools/EditorHistory/Log");
#pragma warning restore VSSDK007
        }
    }
}
