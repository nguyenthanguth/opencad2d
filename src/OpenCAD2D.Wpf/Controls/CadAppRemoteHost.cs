using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Threading;
using OpenCAD2D.Remote;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The app's drawings for the remote channel: a <see cref="CadRemoteServer"/> reads the window's view model through this,
    /// and runs its work on the window's thread through <see cref="Dispatcher"/>. Given the window's canvas it also tells a program
    /// that debugs the app what the canvas shows, and where the crash log is.
    /// </summary>
    internal sealed class CadAppRemoteHost
        : ICadRemoteHost,
            ICadRemoteDispatcher,
            ICadRemoteOwnerThread,
            ICadRemoteDialogs,
            ICadRemoteDiagnostics,
            ICadRemoteOutput,
            ICadRemoteDocumentEvents,
            ICadRemoteRecoveringHost
    {
        private readonly MainViewModel _model;
        private readonly Func<string> _title;
        private readonly Dispatcher _dispatcher;
        private readonly Func<CadCanvas> _canvas;
        private readonly string _crashLog;
        private readonly CadLiveOutput _output;

        public CadAppRemoteHost(
            MainViewModel model,
            Func<string> title,
            Dispatcher dispatcher,
            Func<CadCanvas> canvas = null,
            string crashLog = null
        )
        {
            _model = model;
            _title = title;
            _dispatcher = dispatcher;
            _canvas = canvas;
            _crashLog = crashLog ?? CadCrashLog.DefaultPath;
            _output = new CadLiveOutput(SessionOf);
        }

        public string Title => _title();

        public IReadOnlyList<CadDocument> Documents => _model.RemoteDocuments();

        public CadDocument ActiveDocument => _model.Document;

        public CadDocuments DocumentEvents => _model.PluginDocuments;

        public CadDocument Open(string path) => _model.OpenForRemote(path);

        CadDocument ICadRemoteRecoveringHost.OpenRecovering(
            string path,
            out GeometryHelper.Dxf.DxfRepairReport report
        ) => _model.OpenRecoveringForRemote(path, out report);

        public CadDocument New(string template) => _model.NewForRemote(template);

        public void Activate(CadDocument document) => _model.ShowDocument(document);

        public CadCommandSession SessionOf(CadDocument document) => _model.SessionOfDocument(document);

        public void Type(CadDocument document, string line)
        {
            _model.ShowDocument(document);
            _model.TypeForRemote(line);
        }

        public void Save(CadDocument document) => _model.SaveForRemote(document);

        public void SaveAs(CadDocument document, string path, string version) =>
            _model.SaveAsForRemote(document, path, version);

        public void Close(CadDocument document) => _model.CloseForRemote(document);

        public void Invoke(Action action)
        {
            if (_dispatcher.CheckAccess())
            {
                _dispatcher.Invoke(action, DispatcherPriority.Normal);
                return;
            }

            // The meter of a save lets the window's thread run what is queued on it while the file is written; the work waits
            // for the save to end, asked again every few milliseconds, rather than change the drawing half written; the same for
            // a sheet set publish, whose worker reads the drawings meanwhile. A DCL dialog,
            // modal to the whole app, is not waited for: the server refuses a new request while one is up (<see cref="IsDialogUp"/>),
            // and the polls of a run already going pass through here.
            bool ran = false;

            while (!ran)
            {
                _dispatcher.Invoke(
                    () =>
                    {
                        if (!_model.IsSaving && !_model.IsPublishing)
                        {
                            ran = true;
                            action();
                        }
                    },
                    DispatcherPriority.Normal
                );

                if (!ran)
                {
                    Thread.Sleep(10);
                }
            }
        }

        public bool IsOwnerThread() => _dispatcher.CheckAccess();

        /// <summary>
        /// Gets whether a dialog modal to the whole app is up: a DCL dialog (a routine waits in <c>start_dialog</c>), a style dialog,
        /// BATTMAN or FIND, whose undo step the work would join, the question "Save changes?", or any other window shown modally
        /// on the window's thread (PLOT, OPTIONS), whose message loop the work would run in. Read on the window's thread.
        /// </summary>
        public bool IsDialogUp =>
            _model.IsDclDialogUp || _model.IsModalDialogUp || System.Windows.Interop.ComponentDispatcher.IsThreadModal;

        public string CrashLogPath => _crashLog;

        public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
            _output.RenderPng(document, request);

        public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) =>
            _output.WriteSvg(document, path, request);

        public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request) =>
            _output.PlotPdf(document, path, request);

        public IReadOnlyList<CadPlotPage> PublishPdf(
            CadDocument document,
            string path,
            IReadOnlyList<CadRemotePlotRequest> sheets
        ) => _output.PublishPdf(document, path, sheets);

        /// <summary>
        /// The canvas's own bitmap as last drawn (what the user sees under the overlays), made smaller to a side of
        /// <paramref name="maxSide"/> pixels where it is larger. The canvas is not drawn again as a window draws it, which commits
        /// a viewport's view, a change that a request to look must not make; a frame it drew in bands is drawn once more by one
        /// thread without that, so that the picture is the one <c>CadRender</c> gives.
        /// </summary>
        public CadRemotePicture CanvasPicture(int maxSide)
        {
            byte[] png = _canvas?.Invoke()?.BitmapPngOfOneBand();

            if (png == null)
            {
                return null;
            }

            using (SKBitmap picture = SKBitmap.Decode(png))
            {
                int longer = Math.Max(picture.Width, picture.Height);

                if (maxSide <= 0 || longer <= maxSide)
                {
                    return new CadRemotePicture(png, picture.Width, picture.Height);
                }

                double factor = (double)maxSide / longer;
                var size = new SKImageInfo(
                    Math.Max(1, (int)Math.Round(picture.Width * factor)),
                    Math.Max(1, (int)Math.Round(picture.Height * factor)),
                    SKColorType.Bgra8888,
                    SKAlphaType.Premul
                );

                using (
                    SKBitmap small = picture.Resize(
                        size,
                        new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
                    )
                )
                {
                    return new CadRemotePicture(
                        CadRasterWriter.Encode(small, CadImageFormat.Png),
                        small.Width,
                        small.Height
                    );
                }
            }
        }
    }
}
