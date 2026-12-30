using System;
using System.Collections.Generic;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Publishing;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>
    /// The events of every plot, a tool's own and the app's PLOT, -PLOT and PUBLISH, as AutoCAD's
    /// <c>PlotReactorManager</c>: BeginPlot, BeginDocument, then BeginPage and EndPage of each page, EndDocument, EndPlot.
    /// </summary>
    public sealed class PlotReactorManager
    {
        private static readonly EventList BeginPlotHandlers = new EventList();
        private static readonly EventList BeginDocumentHandlers = new EventList();
        private static readonly EventList BeginPageHandlers = new EventList();
        private static readonly EventList EndPageHandlers = new EventList();
        private static readonly EventList EndDocumentHandlers = new EventList();
        private static readonly EventList EndPlotHandlers = new EventList();
        private static readonly EventList PageCancelledHandlers = new EventList();
        private static readonly EventList PlotCancelledHandlers = new EventList();

        // Who a handler is given as the sender.
        private static readonly PlotReactorManager Sender = new PlotReactorManager();

        /// <summary>Makes a manager; a handler added to any hears every plot.</summary>
        public PlotReactorManager() { }

        /// <summary>Raised as a plot begins.</summary>
        public event BeginPlotEventHandler BeginPlot
        {
            add => BeginPlotHandlers.Add(value);
            remove => BeginPlotHandlers.Remove(value);
        }

        /// <summary>Raised as a document of the plot begins.</summary>
        public event BeginDocumentEventHandler BeginDocument
        {
            add => BeginDocumentHandlers.Add(value);
            remove => BeginDocumentHandlers.Remove(value);
        }

        /// <summary>Raised as a page begins.</summary>
        public event BeginPageEventHandler BeginPage
        {
            add => BeginPageHandlers.Add(value);
            remove => BeginPageHandlers.Remove(value);
        }

        /// <summary>Raised as a page ends.</summary>
        public event EndPageEventHandler EndPage
        {
            add => EndPageHandlers.Add(value);
            remove => EndPageHandlers.Remove(value);
        }

        /// <summary>Raised once a document is over, its file written.</summary>
        public event EndDocumentEventHandler EndDocument
        {
            add => EndDocumentHandlers.Add(value);
            remove => EndDocumentHandlers.Remove(value);
        }

        /// <summary>Raised as a plot ends.</summary>
        public event EndPlotEventHandler EndPlot
        {
            add => EndPlotHandlers.Add(value);
            remove => EndPlotHandlers.Remove(value);
        }

        /// <summary>Raised where a page is cancelled.</summary>
        public event PageCancelledEventHandler PageCancelled
        {
            add => PageCancelledHandlers.Add(value);
            remove => PageCancelledHandlers.Remove(value);
        }

        /// <summary>Raised where the plot is cancelled.</summary>
        public event PlotCancelledEventHandler PlotCancelled
        {
            add => PlotCancelledHandlers.Add(value);
            remove => PlotCancelledHandlers.Remove(value);
        }

        internal static void Began(PlotProgress progress, PlotType type) =>
            BeginPlotHandlers.Invoke(h => ((BeginPlotEventHandler)h)(Sender, new BeginPlotEventArgs(progress, type)));

        internal static void BeganDocument(PlotInfo info, string name, int copies, bool toFile, string file) =>
            BeginDocumentHandlers.Invoke(h =>
                ((BeginDocumentEventHandler)h)(Sender, new BeginDocumentEventArgs(info, name, copies, toFile, file))
            );

        internal static void BeganPage(PlotPageInfo page, PlotInfo info, bool last) =>
            BeginPageHandlers.Invoke(h => ((BeginPageEventHandler)h)(Sender, new BeginPageEventArgs(page, info, last)));

        internal static void EndedPage(SheetCancelStatus status) =>
            EndPageHandlers.Invoke(h => ((EndPageEventHandler)h)(Sender, new EndPageEventArgs(status)));

        internal static void EndedDocument(PlotCancelStatus status) =>
            EndDocumentHandlers.Invoke(h => ((EndDocumentEventHandler)h)(Sender, new EndDocumentEventArgs(status)));

        internal static void Ended(PlotCancelStatus status) =>
            EndPlotHandlers.Invoke(h => ((EndPlotEventHandler)h)(Sender, new EndPlotEventArgs(status)));

        internal static void CancelledPage() =>
            PageCancelledHandlers.Invoke(h => ((PageCancelledEventHandler)h)(Sender, EventArgs.Empty));

        internal static void CancelledPlot() =>
            PlotCancelledHandlers.Invoke(h => ((PlotCancelledEventHandler)h)(Sender, EventArgs.Empty));

        internal static bool Heard =>
            !(
                BeginPlotHandlers.IsEmpty
                && BeginDocumentHandlers.IsEmpty
                && BeginPageHandlers.IsEmpty
                && EndPageHandlers.IsEmpty
                && EndDocumentHandlers.IsEmpty
                && EndPlotHandlers.IsEmpty
                && PlotCancelledHandlers.IsEmpty
            );
    }

    // The app's own plots, told to the tools. One that fails is logged and does not stop the plot.
    internal sealed class AppPlots : ICadPlotListener
    {
        internal static readonly AppPlots Instance = new AppPlots();

        // Counted by several threads: a sheet set publishes on one of its own.
        private static int _underWay;

        /// <summary>Gets how many plots of the app are under way.</summary>
        internal static int UnderWay => Volatile.Read(ref _underWay);

        private static void Tell(Action raise)
        {
            try
            {
                if (PlotReactorManager.Heard)
                {
                    raise();
                }
            }
            catch (System.Exception exception)
            {
                GeometryHelperLog.Warn("OpenCAD2D.Mgd: a plot could not be told of.", exception);
            }
        }

        // The page as a handler reads it: the layout, its page setup and the device the app plots it on.
        private static PlotInfo Info(CadDocument document, CadPlotJob page)
        {
            Database database = Database.Of(document);
            var layout = CadPlotSettings.LayoutOf(document, page.Space);
            var info = new PlotInfo { Layout = layout == null ? ObjectId.Null : database.IdOf(layout) };
            var setup = new PlotSettings(page.Space.IsModel);

            if (layout != null)
            {
                setup.Write(s => s.CopyFrom(layout));
            }

            setup.Write(s => s.PlotConfigurationName = page.Settings.DeviceName);
            info.ValidatedSettings = setup;
            info.ValidatedConfig = new PlotConfig(
                PlotDevices.Of(page.Settings.DeviceName) ?? new PlotDevice(PlotDevices.None, PlotDeviceKind.None)
            );
            info.IsValidated = true;
            return info;
        }

        public void BeginPlot()
        {
            Interlocked.Increment(ref _underWay);
            Tell(() => PlotReactorManager.Began(null, PlotType.BackgroundPlot));
        }

        public void BeginDocument(CadDocument document, CadPlotJob first, string file) =>
            Tell(() =>
                PlotReactorManager.BeganDocument(Info(document, first), document.Title, 1, file.Length > 0, file)
            );

        public void BeginPage(CadDocument document, CadPlotJob page, bool last)
        {
            Published(() => Publisher.Sheet(page));
            Tell(() =>
            {
                var counts = new PlotPageInfo();

                if (CadPlotSettings.LayoutOf(document, page.Space)?.BlockTableRecord is { } block)
                {
                    counts.Count(block);
                }

                PlotReactorManager.BeganPage(counts, Info(document, page), last);
            });
            Published(() => Publisher.SheetBegins(document, page));
        }

        public void EndPage()
        {
            Published(Publisher.SheetEnds);
            Tell(() => PlotReactorManager.EndedPage(SheetCancelStatus.Continue));
        }

        public void BeginPublish(CadPublishList list, IReadOnlyList<CadPublishStep> steps) =>
            Published(() => Publisher.Began(list, steps));

        public void EndPublish(IReadOnlyList<string> files, bool failed) =>
            Published(() => Publisher.Ended(files, failed));

        private static void Published(Action raise)
        {
            try
            {
                raise();
            }
            catch (System.Exception exception)
            {
                GeometryHelperLog.Warn("OpenCAD2D.Mgd: a publish could not be told of.", exception);
            }
        }

        public void EndDocument(bool cancelled) => Tell(() => PlotReactorManager.EndedDocument(Status(cancelled)));

        public void EndPlot(bool cancelled)
        {
            Interlocked.Decrement(ref _underWay);
            Tell(() =>
            {
                if (cancelled)
                {
                    PlotReactorManager.CancelledPlot();
                }

                PlotReactorManager.Ended(Status(cancelled));
            });
        }

        private static PlotCancelStatus Status(bool cancelled) =>
            cancelled ? PlotCancelStatus.CanceledByCancelAllButton : PlotCancelStatus.Continue;
    }
}
