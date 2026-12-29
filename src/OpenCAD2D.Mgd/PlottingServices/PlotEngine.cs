using System;
using System.Collections.Generic;
using System.IO;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>Makes the plot engines, as AutoCAD's <c>PlotFactory</c>.</summary>
    public sealed class PlotFactory
    {
        private PlotFactory() { }

        /// <summary>Makes the engine that plots; ePlotAlreadyStarted while another one is.</summary>
        /// <returns>The engine.</returns>
        public static PlotEngine CreatePublishEngine() => PlotEngine.Start(false);

        /// <summary>Makes the engine that shows previews; ePlotAlreadyStarted while another one is.</summary>
        /// <param name="previewFlags">The buttons of <see cref="PreviewEngineFlags"/>: the app's preview has Plot and Close.</param>
        /// <returns>The engine.</returns>
        public static PlotEngine CreatePreviewEngine(int previewFlags)
        {
            _ = previewFlags;
            return PlotEngine.Start(true);
        }

        /// <summary>Gets whether a plot is under way: a tool's engine that is not destroyed, or the app's own plot.</summary>
        public static ProcessPlotState ProcessPlotState =>
            PlotEngine.Running != null || AppPlots.UnderWay > 0
                ? ProcessPlotState.ForegroundPlotting
                : ProcessPlotState.NotPlotting;
    }

    /// <summary>The answer of a preview, as AutoCAD's <c>PreviewEndPlotInfo</c>.</summary>
    public sealed class PreviewEndPlotInfo : DisposableWrapper, IDisposable
    {
        /// <summary>Makes one to hand to <see cref="PlotEngine.EndPage"/>.</summary>
        public PreviewEndPlotInfo() { }

        /// <summary>Gets <see cref="PreviewEndPlotStatus.Plot"/> where the preview's Plot button was pressed, else Normal.</summary>
        public PreviewEndPlotStatus Status { get; internal set; }
    }

    /// <summary>
    /// Plots pages as AutoCAD's <c>PlotEngine</c> does, in its order: BeginPlot, then for each document BeginDocument, for
    /// each page BeginPage, BeginGenerateGraphics, EndGenerateGraphics and EndPage, then EndDocument and EndPlot; a call out
    /// of order is eInvalidEngineState. The pages are drawn by the writers of the window, as PLOT draws them: a page as it
    /// is at EndGenerateGraphics, a PDF written at EndDocument.
    /// </summary>
    public sealed class PlotEngine : DisposableWrapper, IDisposable
    {
        private enum State
        {
            Made,
            Plot,
            Document,
            Page,
            Graphics,
            Drawn,
        }

        private static WeakReference<PlotEngine> _running;

        // The PDFs being written, held until their document ends: one a tool never lets go of would else be collected with
        // Skia still writing it into a stream finalized before it, which ends the whole app.
        private static readonly List<(WeakReference<PlotEngine> Engine, ICadPlotPages Pages)> Writing =
            new List<(WeakReference<PlotEngine>, ICadPlotPages)>();

        private readonly bool _preview;

        // The run of the command that made the engine: one a command left behind does not stop the next command's plot.
        private readonly CadCodeRun _command = CadCodeRun.Current;

        private State _state;
        private PlotProgress _progress;
        private PlotInfo _first;
        private CadDocument _document;
        private ICadPlotPages _pages;
        private PlotDevice _device;
        private string _file;
        private int _copies;
        private int _count;
        private bool _last;
        private PlotInfo _page;
        private PreviewEndPlotStatus _previewed;
        private bool _cancelTold;

        private PlotEngine(bool preview) => _preview = preview;

        internal static PlotEngine Running =>
            _running != null && _running.TryGetTarget(out PlotEngine engine) && engine._command?.IsDone != true
                ? engine
                : null;

        internal static PlotEngine Start(bool preview)
        {
            if (Running != null)
            {
                throw new Exception(ErrorStatus.PlotAlreadyStarted);
            }

            LetGoOfTheAbandoned();
            var made = new PlotEngine(preview);
            _running = new WeakReference<PlotEngine>(made);
            return made;
        }

        private static void LetGoOfTheAbandoned()
        {
            lock (Writing)
            {
                for (int i = Writing.Count - 1; i >= 0; i--)
                {
                    if (!Writing[i].Engine.TryGetTarget(out PlotEngine engine) || engine._command?.IsDone == true)
                    {
                        Writing[i].Pages.Dispose();
                        Writing.RemoveAt(i);
                    }
                }
            }
        }

        private void DropPages()
        {
            if (_pages == null)
            {
                return;
            }

            lock (Writing)
            {
                Writing.RemoveAll(held => ReferenceEquals(held.Pages, _pages));
            }

            _pages.Dispose();
            _pages = null;
        }

        /// <summary>Gets false: OpenCAD2D plots in the foreground.</summary>
        public bool IsBackgroundPackaging
        {
            get
            {
                Alive();
                return false;
            }
        }

        private void Alive()
        {
            if (IsDisposed)
            {
                throw new NullReferenceException();
            }
        }

        private void At(params State[] allowed)
        {
            Alive();

            if (Array.IndexOf(allowed, _state) < 0)
            {
                throw new Exception(ErrorStatus.InvalidEngineState);
            }
        }

        private bool Cancelled => _progress?.IsPlotCancelled == true;

        private PlotCancelStatus Status =>
            Cancelled ? PlotCancelStatus.CanceledByCancelAllButton : PlotCancelStatus.Continue;

        private void TellCancelled()
        {
            if (Cancelled && !_cancelTold)
            {
                _cancelTold = true;
                PlotReactorManager.CancelledPlot();
            }
        }

        /// <summary>Begins the plot.</summary>
        /// <param name="plotProgress">The progress shown, whose Cancel stops the plot; null for none.</param>
        /// <param name="parameters">Ignored.</param>
        public void BeginPlot(PlotProgress plotProgress, object parameters)
        {
            At(State.Made);
            _progress = plotProgress;
            _state = State.Plot;
            _cancelTold = false;
            PlotReactorManager.Began(plotProgress, _preview ? PlotType.Preview : PlotType.BackgroundPlot);
        }

        /// <summary>
        /// Begins a document: a PDF of a page each, or one image, or what a printer prints. The first page's info must be
        /// validated (eInvalidPlotInfo), a writer of files must write one (eMustPlotToFile), and there must be a window,
        /// whose writers draw (eNotApplicable).
        /// </summary>
        /// <param name="plotInfo">The first page.</param>
        /// <param name="documentName">The document's name, told to who listens.</param>
        /// <param name="parameters">Ignored.</param>
        /// <param name="copies">How many copies a printer prints; a file is written once.</param>
        /// <param name="plotToFile">Whether a file is written.</param>
        /// <param name="fileName">The file, taken as it is given.</param>
        public void BeginDocument(
            PlotInfo plotInfo,
            string documentName,
            object parameters,
            int copies,
            bool plotToFile,
            string fileName
        )
        {
            At(State.Plot);
            ArgumentNullException.ThrowIfNull(plotInfo);
            Validated(plotInfo);
            PlotDevice device = plotInfo.ValidatedConfig.Device;
            string file = null;

            if (!_preview)
            {
                if (device.Kind == PlotDeviceKind.Printer)
                {
                    if (plotToFile)
                    {
                        throw new Exception(
                            ErrorStatus.NotApplicable,
                            "Plot to file is not supported for this printer."
                        );
                    }
                }
                else
                {
                    if (!plotToFile)
                    {
                        throw new Exception(ErrorStatus.MustPlotToFile);
                    }

                    if (string.IsNullOrWhiteSpace(fileName))
                    {
                        throw new Exception(ErrorStatus.InvalidInput);
                    }

                    file = Run(() => Path.GetFullPath(fileName));
                }
            }

            CadDocument document = DocumentOf(plotInfo);

            if (!_preview && device.Kind == PlotDeviceKind.Pdf)
            {
                var request = new CadPlotOutputRequest();
                Ask("PLOTOUTPUT", document, request);
                _pages = request.Pages ?? throw NoWindow();

                lock (Writing)
                {
                    Writing.Add((new WeakReference<PlotEngine>(this), _pages));
                }
            }

            _document = document;
            _first = plotInfo;
            _device = device;
            _file = file;
            _copies = Math.Max(1, copies);
            _count = 0;
            _last = false;
            _state = State.Document;
            PlotReactorManager.BeganDocument(plotInfo, documentName ?? string.Empty, copies, plotToFile, fileName);
        }

        /// <summary>
        /// Begins a page: of the sheet size of the first one (eInvalidPlotInfo), and none after the page that was said to be
        /// the last (eInvalidEngineState). A PNG or JPG holds one.
        /// </summary>
        /// <param name="pageInfo">Filled with what the page holds.</param>
        /// <param name="plotInfo">The page.</param>
        /// <param name="lastPage">Whether it is the last.</param>
        /// <param name="parameters">Ignored.</param>
        public void BeginPage(PlotPageInfo pageInfo, PlotInfo plotInfo, bool lastPage, object parameters)
        {
            At(State.Document);

            if (_last || (_count > 0 && _device.IsRaster))
            {
                throw new Exception(ErrorStatus.InvalidEngineState);
            }

            ArgumentNullException.ThrowIfNull(pageInfo);
            ArgumentNullException.ThrowIfNull(plotInfo);
            Validated(plotInfo);

            if (!_first.IsCompatibleDocument(plotInfo) || !ReferenceEquals(DocumentOf(plotInfo), _document))
            {
                throw new Exception(ErrorStatus.InvalidPlotInfo);
            }

            if (Layout(plotInfo).BlockTableRecord is DxfBlockTableRecord block)
            {
                pageInfo.Count(block);
            }

            _page = plotInfo;
            _last = lastPage;
            _state = State.Page;
            PlotReactorManager.BeganPage(pageInfo, plotInfo, lastPage);
        }

        /// <summary>Begins the drawing of the page.</summary>
        /// <param name="parameters">Ignored.</param>
        public void BeginGenerateGraphics(object parameters)
        {
            At(State.Page);
            _state = State.Graphics;
        }

        /// <summary>
        /// Draws the page as the drawing now is; eGraphicsNotGenerated where its file cannot be written or there is nothing
        /// to plot.
        /// </summary>
        /// <param name="parameters">Ignored.</param>
        public void EndGenerateGraphics(object parameters)
        {
            At(State.Graphics);
            _state = State.Drawn;
            Draw();
        }

        /// <summary>Ends the page; one that was not drawn is drawn now.</summary>
        /// <param name="parameters">A <see cref="PreviewEndPlotInfo"/> of a preview takes its answer; else ignored.</param>
        public void EndPage(object parameters)
        {
            At(State.Page, State.Drawn);

            if (_state == State.Page)
            {
                Draw();
            }

            _state = State.Document;
            Answer(parameters);
            SheetCancelStatus status = _progress?.SheetCancelStatus ?? SheetCancelStatus.Continue;

            if (status != SheetCancelStatus.Continue)
            {
                PlotReactorManager.CancelledPage();
            }

            PlotReactorManager.EndedPage(status);
        }

        /// <summary>Ends the document and writes its PDF; a plot cancelled writes none.</summary>
        /// <param name="parameters">A <see cref="PreviewEndPlotInfo"/> of a preview takes its answer; else ignored.</param>
        public void EndDocument(object parameters)
        {
            At(State.Document);
            Answer(parameters);
            TellCancelled();

            try
            {
                if (_pages != null && _count > 0 && !Cancelled)
                {
                    Run(() =>
                    {
                        _pages.Write(_file);
                        return true;
                    });
                }
            }
            finally
            {
                DropPages();
                _state = State.Plot;
            }

            PlotReactorManager.EndedDocument(Status);
        }

        /// <summary>Ends the plot.</summary>
        /// <param name="parameters">A <see cref="PreviewEndPlotInfo"/> of a preview takes its answer; else ignored.</param>
        public void EndPlot(object parameters)
        {
            At(State.Plot);
            Answer(parameters);
            TellCancelled();
            _state = State.Made;
            PlotReactorManager.Ended(Status);
        }

        /// <summary>Lets go of the engine: a document that is not ended writes nothing, and another engine may be made.</summary>
        public void Destroy() => Dispose();

        /// <inheritdoc/>
        protected override void Dispose(bool A_0)
        {
            DropPages();

            if (_running != null && _running.TryGetTarget(out PlotEngine engine) && ReferenceEquals(engine, this))
            {
                _running = null;
            }

            base.Dispose(A_0);
        }

        private void Answer(object parameters)
        {
            if (parameters is PreviewEndPlotInfo info)
            {
                info.Status = _previewed;
            }
        }

        private static void Validated(PlotInfo info)
        {
            if (!info.IsValidated || info.ValidatedSettings == null || info.ValidatedConfig == null)
            {
                throw new Exception(ErrorStatus.InvalidPlotInfo);
            }
        }

        private static DxfLayout Layout(PlotInfo info) =>
            info.Layout.Database.Find(info.Layout.Number) as DxfLayout
            ?? throw new Exception(ErrorStatus.InvalidPlotInfo);

        private readonly Dictionary<Database, CadDocument> _side = new Dictionary<Database, CadDocument>();

        // The drawing of a page as the writers take it: the window's document, or one made about a drawing in the background.
        private CadDocument DocumentOf(PlotInfo info)
        {
            Database database = info.Layout.Database;

            if (database.Document != null)
            {
                return database.Document;
            }

            if (!_side.TryGetValue(database, out CadDocument made))
            {
                // With the file's path where it was read from one: its xrefs and pictures are found from its folder.
                string path = database.Filename;
                made = CadDocument.From(database.Drawing, path, path.Length > 0);

                // The fonts of the window's drawing, which hold what the user set: else the words of this one are drawn
                // with other fonts than the same drawing opened.
                if (HostApplicationServices.Here() is { } session)
                {
                    made.Fonts = session.Document.Fonts;
                }

                _side.Add(database, made);
            }

            return made;
        }

        private static Exception NoWindow() =>
            new Exception(ErrorStatus.NotApplicable, "Plotting needs the window's writers: there is no window.");

        private static bool Ask(string request, CadDocument document, object payload)
        {
            CadCommandSession session = HostApplicationServices.Here() ?? throw NoWindow();
            bool handled = false;
            Database
                .Of(session.Document)
                .OnOwner(() =>
                {
                    // The engine raises the events of its plot itself; the writers, on this thread, are to tell of none.
                    using (CadPlotListening.Quiet())
                    {
                        handled = session.Request(request, document, payload);
                    }
                });
            return handled;
        }

        // What the writers refuse, as the engine refuses it.
        private static T Run<T>(Func<T> write)
        {
            try
            {
                return write();
            }
            catch (System.Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                throw new Exception(ErrorStatus.GraphicsNotGenerated, exception.Message, exception);
            }
        }

        // A file that could not be written at the end is refused at the first page, where AutoCAD 2021 refuses it.
        private static void Writable(string file)
        {
            Run(() =>
            {
                string folder = Path.GetDirectoryName(file);

                if (!Directory.Exists(folder))
                {
                    throw new IOException("There is no folder " + folder + ".");
                }

                if (File.Exists(file))
                {
                    using var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                }

                return true;
            });
        }

        private void Draw()
        {
            if (Cancelled || _progress?.SheetCancelStatus is not (null or SheetCancelStatus.Continue))
            {
                return;
            }

            DxfLayout layout = Layout(_page);
            CadSpace space = null;
            _document.ListSpacesAgain();

            foreach (CadSpace each in _document.Spaces)
            {
                if (ReferenceEquals(each.Block, layout.BlockTableRecord))
                {
                    space = each;
                }
            }

            if (space == null)
            {
                throw new Exception(ErrorStatus.InvalidPlotInfo);
            }

            CadCommandSession session = HostApplicationServices.Here() ?? throw NoWindow();

            // What a transaction still open has written is not in the lists the writers draw: AutoCAD 2021 plots it (a circle
            // appended and plotted before the commit is on the page). The lists are made again for the page, and once more
            // after it, so that the screen keeps nothing of a transaction that is then aborted.
            // A drawing in the background tells its document of nothing: it is made again for every page.
            bool uncommitted = _document.OpenEdit?.WroteWhatDraws == true || _side.ContainsValue(_document);
            Remake(session, uncommitted);

            try
            {
                Draw(session, space);
            }
            finally
            {
                Remake(session, uncommitted);
            }
        }

        private void Remake(CadCommandSession session, bool uncommitted)
        {
            if (uncommitted)
            {
                Database.Of(session.Document).OnOwner(_document.Regen);
            }
        }

        private void Draw(CadCommandSession session, CadSpace space)
        {
            CadPlotSettings settings = Settings(session);
            var job = new CadPlotJob(space, settings, CadCommands.DisplayOf(session, _document, space), _file);

            if (_preview)
            {
                var shown = new CadPlotPreviewRequest(job);

                if (!Ask("PLOTPREVIEW", _document, shown))
                {
                    throw NoWindow();
                }

                _previewed = shown.Plot ? PreviewEndPlotStatus.Plot : PreviewEndPlotStatus.Normal;
                _count++;
                return;
            }

            if (_file != null && _count == 0)
            {
                Writable(_file);
            }

            Run(() =>
            {
                if (_pages != null)
                {
                    Database
                        .Of(session.Document)
                        .OnOwner(() =>
                        {
                            // The fields are evaluated once a document, as -PLOT evaluates them once a plot.
                            if (_count == 0)
                            {
                                _document.UpdateFields(CadFieldContexts.Plot, CadCommands.VariableLookup(session));
                            }

                            _pages.Add(_document, job, !_last);
                        });
                }
                else
                {
                    // A printer's page and an image are what -PLOT asks the window for.
                    for (int i = 0; i < (_device.Kind == PlotDeviceKind.Printer ? _copies : 1); i++)
                    {
                        if (!Ask("-PLOT", _document, job))
                        {
                            throw NoWindow();
                        }
                    }

                    if (job.Failed)
                    {
                        throw new Exception(ErrorStatus.GraphicsNotGenerated);
                    }
                }

                return true;
            });
            _count++;
        }

        // The validated page setup as the app reads a page setup of the drawing, on the device validated, with what the
        // session adds to every plot: the plot stamp, PDFSHX and the transparency override.
        private CadPlotSettings Settings(CadCommandSession session)
        {
            DxfPlotSettings own = _page.ValidatedSettings.Settings;
            CadPlotSettings settings = CadPlotSettings.Of(_document.Database, own, own.ModelType);
            PlotDevice device = _page.ValidatedConfig.Device;

            switch (device.Kind)
            {
                case PlotDeviceKind.Pdf:
                    settings.UseDevice(CadPlotSettings.PdfDevice);
                    break;
                case PlotDeviceKind.Printer:
                    settings.UsePrinter(device.Name);
                    settings.Paper = CadPaper.ClosestIn(device.Sheets, settings.Paper);
                    break;
                default:
                    var size = own.PlotPaperSize;
                    settings.UseDevice(
                        device.Kind == PlotDeviceKind.Png ? CadPlotSettings.PngDevice : CadPlotSettings.JpgDevice
                    );
                    int width = (int)Math.Round(size.X);
                    int height = (int)Math.Round(size.Y);

                    if (device.SheetNamed(_page.ValidatedSettings.CanonicalMediaName) is CadPaper named)
                    {
                        settings.Paper = named;
                    }
                    else if (
                        width >= CadPaper.MinPixels
                        && width <= CadPaper.MaxPixels
                        && height >= CadPaper.MinPixels
                        && height <= CadPaper.MaxPixels
                    )
                    {
                        settings.Paper = CadPaper.Pixels(width, height);
                    }

                    break;
            }

            CadCommands.WithOutputOptions(session, settings);
            return settings;
        }
    }
}
