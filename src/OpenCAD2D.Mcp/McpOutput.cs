using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>What <c>audit</c> found: how many errors, of what kinds, and the sentences of the first few.</summary>
    internal sealed class AuditRows
    {
        /// <summary>The most sentences an audit gives.</summary>
        public const int MostMessages = 20;

        public AuditRows(int found, SortedDictionary<string, int> kinds, List<string> messages)
        {
            Found = found;
            Kinds = kinds;
            Messages = messages;
        }

        public int Found { get; }

        public SortedDictionary<string, int> Kinds { get; }

        public List<string> Messages { get; }
    }

    /// <summary>
    /// The output tools' ways to a file or a picture of a drawing: an app that announces the feature does the work itself on its own
    /// drawing and writes the file, so that the drawing never crosses the pipe; a drawing file worked on in this process, and an app
    /// that cannot (an older one, or a host with no drawing of its own), is read as a document of this process and drawn here, as
    /// the tools did before. Both ways make the same pictures and pages, by the same <see cref="CadOutputJobs"/>.
    /// </summary>
    internal static class McpOutput
    {
        /// <summary>The feature words a job needs: its own, and <c>plotStyle</c> where a plot style table is asked for.</summary>
        private static string[] Needs(string feature, bool style) =>
            style ? new[] { feature, "plotStyle" } : new[] { feature };

        /// <summary>
        /// Does a work on a drawing file that a cancelled request stops, as AUDIT of a file is stopped: under a meter of its
        /// own, which asks the request as it goes. A file the work writes is put in place whole or not at all.
        /// </summary>
        /// <exception cref="OperationCanceledException">Thrown when the request was cancelled before the work was done.</exception>
        public static T Heard<T>(CancellationToken stop, string label, Func<T> job)
        {
            if (!stop.CanBeCanceled)
            {
                return job();
            }

            stop.ThrowIfCancellationRequested();
            CadProgress.StopAsked = () => stop.IsCancellationRequested;

            try
            {
                using (new CadProgress().Start(label, null, true).MakeCurrent())
                {
                    return job();
                }
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                throw new OperationCanceledException(stop);
            }
            finally
            {
                CadProgress.StopAsked = null;
            }
        }

        /// <summary>Plots a layout to a one-page PDF; the folder of the file is made once the plot is asked for, and not by a request the plot refuses.</summary>
        public static CadRemotePlottedPage Plot(
            IDrawingBackend drawing,
            string full,
            bool overwrite,
            CadRemotePlotRequest request,
            CancellationToken stop = default
        )
        {
            if (
                drawing is RemoteBackend app
                && app.TryInApp(
                    Needs(RemoteOps.PlotPdf, request.PlotStyle != null),
                    d => d.Application.Watched(() => d.PlotPdf(full, overwrite, request), null, stop),
                    out CadRemotePlotResult done
                )
            )
            {
                return done.Pages[0];
            }

            CadDocument document = McpKit.Snapshot(drawing);
            return WithOutputFolder(full, () =>
                Heard(stop, "Plotting", () => PageOf(request.Layout, CadOutputJobs.PlotPdf(full, document, request)))
            );
        }

        /// <summary>
        /// Plots several sheets to one PDF, a page each. Every sheet is planned before the file's folder is made, so a publish that
        /// is refused leaves no folder: the folder is not made by the caller.
        /// </summary>
        public static IReadOnlyList<CadRemotePlottedPage> Publish(
            IDrawingBackend drawing,
            string full,
            bool overwrite,
            IReadOnlyList<CadRemotePlotRequest> sheets,
            string defaultPlotStyle = null,
            CancellationToken stop = default
        )
        {
            if (
                drawing is RemoteBackend app
                && app.TryInApp(
                    Needs(
                        RemoteOps.PublishPdf,
                        defaultPlotStyle != null || sheets.Any(sheet => sheet.PlotStyle != null)
                    ),
                    d =>
                        d.Application.Watched(
                            () => d.PublishPdfWithDefaultStyle(full, overwrite, sheets, defaultPlotStyle),
                            null,
                            stop
                        ),
                    out CadRemotePlotResult done
                )
            )
            {
                return done.Pages;
            }

            CadDocument document = McpKit.Snapshot(drawing);
            IReadOnlyList<CadPlotPage> pages = Heard(stop, "Publishing", () =>
                CadOutputJobs.PublishPdf(full, document, sheets)
            );
            return pages.Select((page, index) => PageOf(sheets[index].Layout, page)).ToList();
        }

        /// <summary>Draws a layout to an SVG file; the folder of the file is there. Where no part is asked for, a drawing file draws the view <c>zoom_window</c> or <c>zoom_object</c> set.</summary>
        public static void Svg(
            IDrawingBackend drawing,
            string full,
            bool overwrite,
            RenderRequest request,
            CancellationToken stop = default
        )
        {
            if (
                drawing is RemoteBackend app
                && app.TryInApp(
                    Needs(RemoteOps.ExportSvg, request.PlotPreview || request.PlotStyle != null),
                    d =>
                        d.Application.Watched(
                            () => d.ExportSvg(full, overwrite, RenderOptions.Remote(request)),
                            null,
                            stop
                        ),
                    out CadRemoteFileResult _
                )
            )
            {
                return;
            }

            CadDocument document = McpKit.Snapshot(drawing);
            request.Box = request.Box ?? (McpKit.IsApp(drawing) ? null : McpViews.Get(document, request.Layout));
            WithOutputFolder(full, () => Heard(stop, "Writing SVG", () =>
                {
                    CadOutputJobs.WriteSvg(full, document, RenderOptions.Remote(request));
                    return 0;
                }));
        }

        /// <summary>
        /// Writes a copy of the drawing as it stands as a DXF or a DWG, and leaves the drawing as it is; the folder of the file is
        /// there. Gives what the file could not hold.
        /// </summary>
        public static IReadOnlyList<string> SaveCopy(
            IDrawingBackend drawing,
            string full,
            string kind,
            string code,
            bool overwrite
        )
        {
            if (
                drawing is RemoteBackend app
                && app.TryInApp(
                    RemoteOps.SaveCopy,
                    d => d.SaveCopy(full, kind, code, overwrite),
                    out CadRemoteSavedCopy done
                )
            )
            {
                return done.LeftOut;
            }

            CadDocument source = McpKit.Snapshot(drawing);

            // A file's own drawing is told of the copy as of a save; an app's is told by the app.
            return drawing is LocalBackend
                ? source.ToldAsCopy(full, () => CadCopyWriter.Write(source, full, kind, code))
                : CadCopyWriter.Write(source, full, kind, code);
        }

        /// <summary>Writes the drawing as it stands as a DXF of its own version, replacing a file of the name, for <c>dump_drawing</c>.</summary>
        public static void Dump(IDrawingBackend drawing, string full)
        {
            if (
                drawing is RemoteBackend app
                && app.TryInApp(
                    RemoteOps.SaveCopy,
                    d => d.SaveCopy(full, "dxf", null, true, quiet: true),
                    out CadRemoteSavedCopy _
                )
            )
            {
                return;
            }

            McpKit.Snapshot(drawing).SaveCopy(full, null);
        }

        /// <summary>
        /// The drawing as it stands as a document of this process, to be read and never changed, for <c>compare_drawings</c>: an app
        /// that writes copies writes a DXF of it to a file of its own, which is read and deleted, so that no copy crosses the pipe.
        /// </summary>
        public static CadDocument Current(IDrawingBackend drawing, bool allowTempFile = true)
        {
            if (allowTempFile && drawing is RemoteBackend app && app.AppHas(RemoteOps.SaveCopy))
            {
                string temporary = Path.Combine(
                    Path.GetTempPath(),
                    "opencad2d-mcp-" + Guid.NewGuid().ToString("N") + ".dxf"
                );

                try
                {
                    if (
                        app.TryInApp(
                            RemoteOps.SaveCopy,
                            d => d.SaveCopy(temporary, "dxf", null, true, quiet: true),
                            out CadRemoteSavedCopy _
                        )
                    )
                    {
                        return McpKit.Prepared(CadDocument.OpenSnapshot(temporary, app.Path, app.Name));
                    }
                }
                finally
                {
                    try
                    {
                        if (File.Exists(temporary))
                        {
                            File.Delete(temporary);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                }
            }

            return McpKit.Snapshot(drawing);
        }

        /// <summary>Checks the drawing as AUDIT does and fixes nothing: in the app for an app that does it, else on a copy.</summary>
        public static AuditRows Audit(
            IDrawingBackend drawing,
            IProgress<double> progress = null,
            CancellationToken stop = default
        )
        {
            if (
                drawing is RemoteBackend app
                && app.TryInApp(
                    RemoteOps.Audit,
                    d => d.Application.Watched(() => d.Audit(), progress, stop),
                    out CadRemoteAuditReport done
                )
            )
            {
                return new AuditRows(
                    done.Found,
                    new SortedDictionary<string, int>(
                        done.Kinds.ToDictionary(k => k.Key, k => k.Value),
                        StringComparer.Ordinal
                    ),
                    done.Messages.ToList()
                );
            }

            DxfRepairReport report = McpKit.Snapshot(drawing).Database.Audit(false, progress, stop);
            var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);

            foreach (DxfRepair repair in report.Repairs)
            {
                string kind = repair.Kind.ToString();
                kinds[kind] = (kinds.TryGetValue(kind, out int n) ? n : 0) + 1;
            }

            return new AuditRows(
                report.Count,
                kinds,
                report.Repairs.Take(AuditRows.MostMessages).Select(r => r.Message).ToList()
            );
        }

        /// <summary>
        /// Has the app write the export to its file, for an app that does; null where it does not, and the caller exports the text and
        /// writes it.
        /// </summary>
        public static CadRemoteFileResult ExportToFile(
            IDrawingBackend drawing,
            string what,
            string layout,
            double tolerance,
            string full,
            bool overwrite
        ) =>
            drawing is RemoteBackend app
            && app.TryInApp(
                "exportPath",
                d => d.ExportToFile(what, layout, tolerance, full, overwrite),
                out CadRemoteFileResult done
            )
                ? done
                : null;

        /// <summary>Creates missing parent folders of <paramref name="full"/> for <paramref name="work"/>, and removes empty folders it created if <paramref name="work"/> fails.</summary>
        internal static T WithOutputFolder<T>(string full, Func<T> work) =>
            CadRemoteServer.WithOutputFolder(full, work, refuseCreateError: false);

        private static CadRemotePlottedPage PageOf(string layout, CadPlotPage page) =>
            new CadRemotePlottedPage(
                layout,
                new[] { page.SheetWidth, page.SheetHeight },
                CadLayouts.ScaleText(page.Scale),
                page.Area.IsEmpty || page.IsBlank
                    ? null
                    : new[] { page.Area.MinX, page.Area.MinY, page.Area.MaxX, page.Area.MaxY },
                page.Warning
            );
    }
}
