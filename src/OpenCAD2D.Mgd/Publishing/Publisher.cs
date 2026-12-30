using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Publishing
{
    /// <summary>
    /// Publishes lists of sheets to PDF, as AutoCAD's <c>Publisher</c>, through the writers of the app's PUBLISH, and tells the
    /// events of every publish, a tool's and the app's own: AboutToBeginPublishing; for each sheet BeginPublishingSheet, the
    /// plot's BeginPage, BeginSheet, EndSheet and the plot's EndPage; then AboutToEndPublishing and EndPublish, or
    /// CancelledOrFailedPublishing. Handlers run on the thread of the window. <see cref="ApplicationServices.Core.Application.Publisher"/> gives it.
    /// </summary>
    public sealed class Publisher : MarshalByRefObject
    {
        private static readonly EventList AboutToBeginHandlers = new EventList();
        private static readonly EventList BeginPublishingSheetHandlers = new EventList();
        private static readonly EventList BeginSheetHandlers = new EventList();
        private static readonly EventList EndSheetHandlers = new EventList();
        private static readonly EventList AboutToEndHandlers = new EventList();
        private static readonly EventList EndPublishHandlers = new EventList();
        private static readonly EventList CancelledHandlers = new EventList();

        // The ids of layouts, kept while their objects live.
        private static readonly ConditionalWeakTable<object, string> Ids = new ConditionalWeakTable<object, string>();

        // The publish under way, run or waited for by the window's thread. A tool is refused a second one; the app's own,
        // started while a sheet set's waits for a handler, stands over it until it ends.
        private static Job _job;

        internal static Publisher Instance { get; } = new Publisher();

        private Publisher() { }

        /// <summary>Raised as a publish begins, its sheets listed.</summary>
        public event AboutToBeginPublishingEventHandler AboutToBeginPublishing
        {
            add => AboutToBeginHandlers.Add(value);
            remove => AboutToBeginHandlers.Remove(value);
        }

        /// <summary>Raised before each sheet.</summary>
        public event BeginPublishingSheetEventHandler BeginPublishingSheet
        {
            add => BeginPublishingSheetHandlers.Add(value);
            remove => BeginPublishingSheetHandlers.Remove(value);
        }

        /// <summary>Raised as a sheet begins to be drawn.</summary>
        public event BeginSheetEventHandler BeginSheet
        {
            add => BeginSheetHandlers.Add(value);
            remove => BeginSheetHandlers.Remove(value);
        }

        /// <summary>Raised once a sheet is drawn.</summary>
        public event EndSheetEventHandler EndSheet
        {
            add => EndSheetHandlers.Add(value);
            remove => EndSheetHandlers.Remove(value);
        }

        /// <summary>Raised once every sheet is written.</summary>
        public event AboutToEndPublishingEventHandler AboutToEndPublishing
        {
            add => AboutToEndHandlers.Add(value);
            remove => AboutToEndHandlers.Remove(value);
        }

        /// <summary>Raised as a publish ends.</summary>
        public event EndPublishEventHandler EndPublish
        {
            add => EndPublishHandlers.Add(value);
            remove => EndPublishHandlers.Remove(value);
        }

        /// <summary>Raised in place of the two above where a publish is cancelled or publishes nothing.</summary>
        public event CancelledOrFailedPublishingEventHandler CancelledOrFailedPublishing
        {
            add => CancelledHandlers.Add(value);
            remove => CancelledHandlers.Remove(value);
        }

        /// <summary>Gets the file of the sheet set being published; empty where none is.</summary>
        public string CurrentPublishedSheetSetPath => _job?.List.SheetSetFile ?? string.Empty;

        /// <summary>
        /// Publishes the sheets of a list, as the app's PUBLISH does: a sheet that cannot be plotted is passed over and told on
        /// the command line. The name of a file of all the sheets is asked for where
        /// <see cref="DsdData.PromptForDwfName"/> says so. The call returns once the files are written.
        /// </summary>
        /// <param name="dsdData">The sheets and where they go.</param>
        /// <param name="plotConfig">The device a tool sets for PDF. The sheets of a PDF are written by the app's own writer
        /// whatever it is.</param>
        /// <exception cref="NullReferenceException">Thrown when an argument is null, as AutoCAD 2021 throws.</exception>
        /// <exception cref="Runtime.Exception">eNotApplicable for DWF, which is not written here, and with no window;
        /// ePlotAlreadyStarted from a handler of a publish.</exception>
        public void PublishExecute(DsdData dsdData, PlotConfig plotConfig)
        {
            if (dsdData == null || plotConfig == null)
            {
                throw new NullReferenceException();
            }

            Refuse((int)dsdData.SheetType);
            CadCommandSession session = Session();
            string folder = session.Document.HasFile ? Path.GetDirectoryName(session.Document.FileName) : string.Empty;
            CadDsdFile file = dsdData.ToFile(false);
            bool askName = dsdData.PromptForDwfName && dsdData.SheetType == SheetType.MultiPdf;
            Publish(session, list => list.LoadRead(file, folder, false), askName);
        }

        /// <summary>
        /// Publishes the sheets of a list file, as <see cref="PublishExecute"/> does but asking for no name; relative paths
        /// are taken from the list's folder. A file that cannot be read is told on the command line.
        /// </summary>
        /// <param name="dsdFile">The list's file.</param>
        /// <param name="plotProgressDialog">A tool's progress; the app's own is what shows.</param>
        /// <returns>1, as AutoCAD 2021 answers.</returns>
        /// <exception cref="NullReferenceException">Thrown when an argument is null, as AutoCAD 2021 throws.</exception>
        /// <exception cref="Runtime.Exception">As <see cref="PublishExecute"/>.</exception>
        public int PublishDsd(string dsdFile, PlotProgressDialog plotProgressDialog)
        {
            if (dsdFile == null || plotProgressDialog == null)
            {
                throw new NullReferenceException();
            }

            CadCommandSession session = Session();
            CadDsdFile file;
            string folder;

            try
            {
                folder = Path.GetDirectoryName(Path.GetFullPath(dsdFile));
                file = CadDsdFile.Read(dsdFile);
            }
            catch (System.Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Warn("Publisher: the sheet list " + dsdFile + " could not be read.", exception);
                OnWindow(session, () => session.Write("Error reading list file."));
                return 1;
            }

            string type = file.Find("Target")?.Get("Type");
            Refuse(int.TryParse(type, out int number) ? number : (int)SheetType.SingleDwf);
            Publish(session, list => list.LoadRead(file, folder, false), false);
            return 1;
        }

        private static void Refuse(int type)
        {
            var kind = (SheetType)type;

            if (kind is not (SheetType.SinglePdf or SheetType.MultiPdf or SheetType.OriginalDevice))
            {
                throw new Exception(
                    ErrorStatus.NotApplicable,
                    "DWF and DWFx are not written here: set SheetType to SinglePdf, MultiPdf or OriginalDevice."
                );
            }
        }

        private static CadCommandSession Session()
        {
            if (_job != null)
            {
                throw new Exception(ErrorStatus.PlotAlreadyStarted);
            }

            return HostApplicationServices.Here() ?? throw NoWindow();
        }

        private static Exception NoWindow() =>
            new Exception(ErrorStatus.NotApplicable, "Publishing needs the window's writers: there is no window.");

        private static void OnWindow(CadCommandSession session, Action work) =>
            Database.Of(session.Document).OnOwner(work);

        private static void Publish(CadCommandSession session, Action<CadPublishList> load, bool askName)
        {
            bool handled = false;
            OnWindow(session, () =>
            {
                CadDocument document = session.Document;
                CadPublishList list = CadCommands.NewPublishList(session, document);
                load(list);

                // What a transaction still open has written is not in the lists the writers draw: AutoCAD 2021 plots it. The
                // lists are made again for the publish, and once more after it, as the plot engine does for a page.
                bool uncommitted = document.OpenEdit?.WroteWhatDraws == true;

                if (uncommitted)
                {
                    document.Regen();
                }

                try
                {
                    handled = session.Request("PUBLISHTOOL", document, new CadToolPublishRequest(list, askName));
                }
                finally
                {
                    if (uncommitted)
                    {
                        document.Regen();
                    }
                }
            });

            if (!handled)
            {
                throw NoWindow();
            }
        }

        internal static void Began(CadPublishList list, IReadOnlyList<CadPublishStep> steps)
        {
            _job = new Job(list, _job);

            if (!AboutToBeginHandlers.IsEmpty)
            {
                var data = new DsdData();
                data.Take(list.ToDsd());
                var args = new AboutToBeginPublishingEventArgs(data);
                AboutToBeginHandlers.Invoke(h => ((AboutToBeginPublishingEventHandler)h)(Instance, args));
            }
        }

        // Before a page of the publish under way begins.
        internal static void Sheet(CadPlotJob page)
        {
            if (_job == null || page.Step == null || BeginPublishingSheetHandlers.IsEmpty)
            {
                return;
            }

            CadPublishSheet sheet = page.Step.Sheet;
            var entry = new DsdEntry
            {
                DwgName = sheet.DrawingFile,
                Layout = sheet.LayoutName,
                Title = sheet.Name,
                Nps = sheet.PageSetup,
                NpsSourceDwg = sheet.PageSetupFile,
                OriginalSheetPath = sheet.DrawingFile,
            };
            var args = new BeginPublishingSheetEventArgs(entry, IdOf(sheet.Document, page));
            BeginPublishingSheetHandlers.Invoke(h => ((BeginPublishingSheetEventHandler)h)(Instance, args));
        }

        // As a page of the publish is about to be drawn.
        internal static void SheetBegins(CadDocument document, CadPlotJob page)
        {
            if (_job == null || page.Step == null || (BeginSheetHandlers.IsEmpty && EndSheetHandlers.IsEmpty))
            {
                return;
            }

            Database database = Database.Of(document);
            var setup = new PlotSettings(page.Space.IsModel);
            setup.Write(s => page.Settings.Write(document.Database, s));
            DxfLayout layout = CadPlotSettings.LayoutOf(document, page.Space);
            var args = new PublishSheetEventArgs(setup)
            {
                Database = database,
                PlotLayoutId = layout == null ? ObjectId.Null : database.IdOf(layout),
                UniqueLayoutId = IdOf(document, page),
                DrawingScale = CadPlotPage.Compute(document, page.Space, page.Settings, page.Display).Scale,
                PlotToFileName = page.Step.File == null ? string.Empty : Path.GetFileName(page.Step.File),
                PlotToFilePath =
                    page.Step.File == null
                        ? string.Empty
                        : Path.GetDirectoryName(page.Step.File) + Path.DirectorySeparatorChar,
            };
            _job.Sheet = args;
            BeginSheetHandlers.Invoke(h => ((BeginSheetEventHandler)h)(Instance, args));
        }

        internal static void SheetEnds()
        {
            PublishSheetEventArgs args = _job?.Sheet;

            if (args != null)
            {
                _job.Sheet = null;
                EndSheetHandlers.Invoke(h => ((EndSheetEventHandler)h)(Instance, args));
            }
        }

        internal static void Ended(IReadOnlyList<string> files, bool failed)
        {
            Job job = _job;

            if (job == null)
            {
                return;
            }

            var args = new PublishEventArgs(
                files.LastOrDefault() ?? string.Empty,
                string.Empty,
                job.List.Options.PublishTo == CadPublishTo.Pdf && job.List.Options.MultiSheet
            );

            try
            {
                if (failed)
                {
                    CancelledHandlers.Invoke(h => ((CancelledOrFailedPublishingEventHandler)h)(Instance, args));
                }
                else
                {
                    AboutToEndHandlers.Invoke(h => ((AboutToEndPublishingEventHandler)h)(Instance, args));
                    EndPublishHandlers.Invoke(h => ((EndPublishEventHandler)h)(Instance, args));
                }
            }
            finally
            {
                _job = job.Outer;
            }
        }

        // A drawing the list read may be read again between two sheets of one layout: the list's own key of it stays.
        private static string IdOf(CadDocument document, CadPlotJob page) =>
            Ids.GetValue(
                page.Step.Sheet.LayoutKey ?? CadPlotSettings.LayoutOf(document, page.Space) ?? (object)page.Space,
                _ => Guid.NewGuid().ToString("D").ToUpperInvariant()
            );

        private sealed class Job
        {
            internal Job(CadPublishList list, Job outer)
            {
                List = list;
                Outer = outer;
            }

            internal CadPublishList List { get; }

            internal Job Outer { get; }

            internal PublishSheetEventArgs Sheet { get; set; }
        }
    }
}
