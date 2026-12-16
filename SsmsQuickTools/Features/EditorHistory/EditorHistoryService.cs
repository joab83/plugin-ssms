using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;
using SsmsQuickTools.Ssms;

namespace SsmsQuickTools.Features.EditorHistory
{
    /// <summary>
    /// Engancha los eventos de SSMS que generan snapshots de Editor History (spec 05; eventos
    /// verificados en el spike, docs/PLAN.md M10) y los pasa a <see cref="EditorHistoryWriter"/>:
    /// <list type="bullet">
    /// <item><b>Open</b>: RDT <c>OnBeforeDocumentWindowShow(fFirstShow = 1)</c>. Ahi tambien se toma el
    /// nombre visible de la hoja (<c>SQLQuery1.sql</c>): el caption del frame en ese momento es solo el
    /// nombre; despues SSMS le agrega servidor/base y al cerrar con "No" lo cambia por el moniker temporal.</item>
    /// <item><b>Execute</b>: <c>DTE.Events.CommandEvents</c> sobre el comando Execute del editor SQL
    /// (<see cref="SsmsHost.ExecuteQueryCommandGuid"/>), <c>BeforeExecute</c>: el texto antes de ejecutar.</item>
    /// <item><b>Timer</b>: <see cref="DispatcherTimer"/> cada <c>intervalMinutes</c>, solo la hoja del
    /// documento activo; se reprograma cuando cambia la configuracion.</item>
    /// <item><b>Close</b>: RDT <c>OnAfterDocumentWindowHide</c>: solo se dispara al cerrar (no al cambiar de
    /// pestana), con el frame aun valido; Cancel en el prompt de guardar no lo dispara.</item>
    /// </list>
    /// Ningun error sale de los manejadores: SSMS no debe enterarse de una falla de Editor History.
    /// </summary>
    public sealed class EditorHistoryService : IVsRunningDocTableEvents, IDisposable
    {
        private readonly EditorHistoryCatalog _catalog;
        private readonly EditorHistoryWriter _writer;
        private readonly DispatcherTimer _timer;

        // Nombre visible de cada hoja, tomado en el primer show (clave: DocView).
        private readonly ConditionalWeakTable<object, string> _displayNames = new ConditionalWeakTable<object, string>();

        private IVsRunningDocumentTable _rdt;
        private uint _rdtCookie;

        // Referencia fuerte obligatoria: si el GC junta el CommandEvents, el evento se desengancha.
        private EnvDTE.CommandEvents _executeEvents;

        public EditorHistoryService(EditorHistoryCatalog catalog)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _writer = new EditorHistoryWriter(catalog);

            // Creado en el hilo de UI: los Tick llegan en el hilo de UI.
            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Tick += OnTimerTick;

            SubscribeRunningDocumentTable();
            SubscribeExecuteCommand();

            _catalog.Changed += OnSettingsChanged;
            ApplyTimerSettings();

            _writer.PurgeAsync().Forget();
        }

        private void SubscribeRunningDocumentTable()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            _rdt = ServiceProvider.GlobalProvider.GetService(typeof(SVsRunningDocumentTable)) as IVsRunningDocumentTable;
            if (_rdt == null || ErrorHandler.Failed(_rdt.AdviseRunningDocTableEvents(this, out _rdtCookie)))
            {
                _rdt = null;
                EditorHistoryLog.Warning("Running Document Table no disponible: no se graban snapshots Open/Close.");
            }
        }

        private void SubscribeExecuteCommand()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var dte = ServiceProvider.GlobalProvider.GetService(typeof(EnvDTE.DTE)) as EnvDTE.DTE;
                if (dte == null)
                {
                    EditorHistoryLog.Warning("DTE no disponible: no se graban snapshots Execute.");
                    return;
                }

                _executeEvents = dte.Events.get_CommandEvents(SsmsHost.ExecuteQueryCommandGuid, SsmsHost.ExecuteQueryCommandId);
                _executeEvents.BeforeExecute += OnBeforeExecuteQuery;
            }
            catch (Exception ex) when (!ErrorHandler.IsCriticalException(ex))
            {
                EditorHistoryLog.Warning("No se pudo enganchar el comando Execute: " + ex.Message);
            }
        }

        // ---------- Eventos ----------

        public int OnBeforeDocumentWindowShow(uint docCookie, int fFirstShow, IVsWindowFrame pFrame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (fFirstShow == 0)
            {
                return VSConstants.S_OK;
            }

            try
            {
                var docView = GetDocView(pFrame);
                if (SsmsHost.IsQueryWindowDocView(docView))
                {
                    var caption = GetCaption(pFrame);
                    if (!string.IsNullOrEmpty(caption))
                    {
                        _displayNames.Remove(docView);
                        _displayNames.Add(docView, NameFromCaption(caption));
                    }

                    Snapshot(SnapshotEvent.Open, pFrame, docView, docCookie);
                }
            }
            catch (Exception ex) when (!ErrorHandler.IsCriticalException(ex))
            {
                Report(SnapshotEvent.Open, ex);
            }

            return VSConstants.S_OK;
        }

        public int OnAfterDocumentWindowHide(uint docCookie, IVsWindowFrame pFrame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                // El frame ya no reporta su cookie (vale 0): se usa el del evento.
                Snapshot(SnapshotEvent.Close, pFrame, GetDocView(pFrame), docCookie);
            }
            catch (Exception ex) when (!ErrorHandler.IsCriticalException(ex))
            {
                Report(SnapshotEvent.Close, ex);
            }

            return VSConstants.S_OK;
        }

        private void OnBeforeExecuteQuery(string guid, int id, object customIn, object customOut, ref bool cancelDefault)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            SnapshotActiveDocument(SnapshotEvent.Execute);
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            SnapshotActiveDocument(SnapshotEvent.Timer);
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            // El catalogo avisa desde el hilo del FileSystemWatcher; el timer vive en el de UI.
            // Fire-and-forget a proposito: no hay nadie que esperar en el hilo del watcher.
#pragma warning disable VSSDK007
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                ApplyTimerSettings();
            }).FileAndForget("SsmsQuickTools/EditorHistory/ApplyTimerSettings");
#pragma warning restore VSSDK007
        }

        // ---------- Snapshot ----------

        /// <summary>
        /// Snapshot de la hoja del documento activo (<c>SEID_DocumentFrame</c>: la pestana
        /// seleccionada, aunque el foco este en una ventana de herramientas como Object Explorer).
        /// </summary>
        private void SnapshotActiveDocument(SnapshotEvent snapshotEvent)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var monitorSelection = ServiceProvider.GlobalProvider.GetService(typeof(SVsShellMonitorSelection)) as IVsMonitorSelection;
                if (monitorSelection == null
                    || ErrorHandler.Failed(monitorSelection.GetCurrentElementValue((uint)VSConstants.VSSELELEMID.SEID_DocumentFrame, out var frameObj))
                    || !(frameObj is IVsWindowFrame frame))
                {
                    return;
                }

                var cookie = ErrorHandler.Succeeded(frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocCookie, out var cookieObj)) && cookieObj != null
                    ? Convert.ToUInt32(cookieObj)
                    : 0u;

                Snapshot(snapshotEvent, frame, GetDocView(frame), cookie);
            }
            catch (Exception ex) when (!ErrorHandler.IsCriticalException(ex))
            {
                Report(snapshotEvent, ex);
            }
        }

        private void Snapshot(SnapshotEvent snapshotEvent, IVsWindowFrame frame, object docView, uint docCookie)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (!_catalog.Settings.Enabled || !SsmsHost.IsQueryWindowDocView(docView))
            {
                return;
            }

            SsmsHost.ReadQueryWindowState(docView, out var text, out var server, out var database);
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var savedPath = GetSavedPath(docCookie);
            string displayName = null;
            if (savedPath == null && !_displayNames.TryGetValue(docView, out displayName))
            {
                // Ventana abierta antes de que cargara el paquete: se deduce del caption actual.
                displayName = NameFromCaption(GetCaption(frame));
            }

            _writer.Write(docView, snapshotEvent, new SheetSnapshot
            {
                DisplayName = displayName,
                SavedPath = savedPath,
                Server = server,
                Database = database,
                Text = text,
            });
        }

        /// <summary>
        /// Ruta del documento si esta guardado, o null si es una hoja sin guardar. Una hoja nueva
        /// tiene moniker absoluto en %TEMP% (<c>&lt;random&gt;..sql</c>): lo que la distingue es el flag
        /// <c>RDT_DontAddToMRU</c> (desaparece al guardarla). Ver docs/PLAN.md M10.
        /// </summary>
        private string GetSavedPath(uint docCookie)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (_rdt == null || docCookie == 0)
            {
                return null;
            }

            var docData = IntPtr.Zero;
            try
            {
                if (ErrorHandler.Failed(_rdt.GetDocumentInfo(docCookie, out var flags, out _, out _, out var moniker, out _, out _, out docData)))
                {
                    return null;
                }

                var unsaved = (flags & (uint)_VSRDTFLAGS.RDT_DontAddToMRU) != 0;
                return unsaved || string.IsNullOrEmpty(moniker) ? null : moniker;
            }
            finally
            {
                if (docData != IntPtr.Zero)
                {
                    Marshal.Release(docData);
                }
            }
        }

        private static object GetDocView(IVsWindowFrame frame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            return frame != null && ErrorHandler.Succeeded(frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocView, out var docView))
                ? docView
                : null;
        }

        private static string GetCaption(IVsWindowFrame frame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            return frame != null && ErrorHandler.Succeeded(frame.GetProperty((int)__VSFPROPID.VSFPROPID_Caption, out var caption))
                ? caption as string
                : null;
        }

        /// <summary>
        /// <c>SQLQuery1.sql - SERVER.db (user (75))*</c> -> <c>SQLQuery1.sql</c>. En el primer show el
        /// caption ya es solo el nombre y queda igual.
        /// </summary>
        private static string NameFromCaption(string caption)
        {
            var name = (caption ?? string.Empty).Trim().TrimEnd('*');
            var separator = name.IndexOf(" - ", StringComparison.Ordinal);
            return (separator > 0 ? name.Substring(0, separator) : name).Trim();
        }

        // ---------- Timer ----------

        private void ApplyTimerSettings()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var settings = _catalog.Settings;
            if (!settings.Enabled || settings.IntervalMinutes <= 0)
            {
                _timer.Stop();
                return;
            }

            var interval = TimeSpan.FromMinutes(settings.IntervalMinutes);
            if (!_timer.IsEnabled || _timer.Interval != interval)
            {
                _timer.Stop();
                _timer.Interval = interval;
                _timer.Start();
            }
        }

        private static void Report(SnapshotEvent snapshotEvent, Exception ex)
        {
            EditorHistoryLog.Warning("Error en el snapshot " + snapshotEvent + ": " + ex.Message);
        }

        // ---------- Resto de IVsRunningDocTableEvents (no aplican) ----------

        public int OnAfterFirstDocumentLock(uint docCookie, uint dwRDTLockType, uint dwReadLocksRemaining, uint dwEditLocksRemaining) => VSConstants.S_OK;

        public int OnBeforeLastDocumentUnlock(uint docCookie, uint dwRDTLockType, uint dwReadLocksRemaining, uint dwEditLocksRemaining) => VSConstants.S_OK;

        public int OnAfterSave(uint docCookie) => VSConstants.S_OK;

        public int OnAfterAttributeChange(uint docCookie, uint grfAttribs) => VSConstants.S_OK;

        public void Dispose()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            _timer.Stop();
            _catalog.Changed -= OnSettingsChanged;

            if (_executeEvents != null)
            {
                _executeEvents.BeforeExecute -= OnBeforeExecuteQuery;
                _executeEvents = null;
            }

            if (_rdt != null)
            {
                _rdt.UnadviseRunningDocTableEvents(_rdtCookie);
                _rdt = null;
            }
        }
    }
}
