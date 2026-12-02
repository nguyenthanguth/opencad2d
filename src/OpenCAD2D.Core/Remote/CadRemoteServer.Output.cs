using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The pictures, plots, copies and checks a program asks of the drawing as it stands, made in the app and, where they make a file,
    /// written by the app: the drawing never crosses the pipe, the answer is a picture, a few numbers or the path of the file.
    /// </summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>The most sheets one publish takes.</summary>
        private const int MostPublishedSheets = 100;

        /// <summary>The most bytes of a picture or an export one reply carries: 64 MiB, a quarter of what the channel takes after the text is quoted.</summary>
        private const int MostReplyBytes = 64 * 1024 * 1024;

        /// <summary>The first sentences of an audit a reply carries.</summary>
        private const int MostAuditMessages = 20;

        /// <summary>Gets the host's way to draw, refused in words where the host has none.</summary>
        private ICadRemoteOutput OutputOf() =>
            _host as ICadRemoteOutput
            ?? throw new Refusal(
                "This OpenCAD2D cannot draw from outside: its host has no drawing of its own. Read the drawing with the database request and draw it in your own process."
            );

        private JsonObject RenderPng(CadDocument document, JsonObject request)
        {
            ICadRemoteOutput output = OutputOf();
            CadRemoteRenderRequest render = RenderOf(request);
            CadRemotePicture picture = Output(document, () => output.RenderPng(document, render));

            if (picture.Png.Length > MostReplyBytes)
            {
                throw new Refusal(
                    "The picture is "
                        + (picture.Png.Length / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)
                        + " MiB, over the "
                        + (MostReplyBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)
                        + " MiB a reply holds: draw a part of the layout, or fewer pixels."
                );
            }

            return new JsonObject()
                .Set("png", Convert.ToBase64String(picture.Png))
                .Set("width", (long)picture.Width)
                .Set("height", (long)picture.Height);
        }

        private JsonObject ExportSvg(CadDocument document, JsonObject request)
        {
            ICadRemoteOutput output = OutputOf();
            CadRemoteRenderRequest render = RenderOf(request);
            string full = OutputTarget(document, request, ".svg", true);
            Output(document, () =>
            {
                output.WriteSvg(document, full, render);
                return 0;
            });
            return new JsonObject().Set("path", full).Set("bytes", new FileInfo(full).Length);
        }

        private JsonObject PlotPdf(CadDocument document, JsonObject request)
        {
            ICadRemoteOutput output = OutputOf();
            CadRemotePlotRequest plot = PlotOf(document, request, null);
            string full = OutputTarget(document, request, ".pdf", true);
            CadPlotPage page = Output(document, () => output.PlotPdf(document, full, plot));
            return PlottedAnswer(full, new[] { plot }, new[] { page });
        }

        private JsonObject PublishPdf(CadDocument document, JsonObject request)
        {
            ICadRemoteOutput output = OutputOf();

            if (!(request.Get("sheets") is JsonArray given) || given.Count == 0 || given.Count > MostPublishedSheets)
            {
                throw new Refusal(
                    "Give the sheets to publish: a list of 1 to "
                        + MostPublishedSheets
                        + ", each {layout, box, paper, scale, fit}."
                );
            }

            var sheets = new List<CadRemotePlotRequest>();

            for (int i = 0; i < given.Count; i++)
            {
                sheets.Add(
                    PlotOf(
                        document,
                        given[i] as JsonObject ?? throw new Refusal("Sheet " + (i + 1) + " has to be an object."),
                        "Sheet " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": "
                    )
                );
            }

            // The folder is made by the job once every sheet is planned: a publish that is refused leaves none.
            string full = OutputTarget(document, request, ".pdf", false);
            IReadOnlyList<CadPlotPage> pages = Output(document, () => output.PublishPdf(document, full, sheets));
            return PlottedAnswer(full, sheets, pages);
        }

        private JsonObject SaveCopy(CadDocument document, JsonObject request)
        {
            string kind = (TextMember(request, "format") ?? string.Empty).Trim().ToLowerInvariant();

            if (kind != "dxf" && kind != "dwg")
            {
                throw new Refusal("The format is dxf or dwg, not " + (TextMember(request, "format") ?? "none") + ".");
            }

            string version = TextMember(request, "version");
            string full = OutputTarget(document, request, "." + kind, true);
            IReadOnlyList<string> left = Output(document, () =>
            {
                // The copy is written from the drawing as it stands; in a group of edits (a plan, a command) the drawing cannot be
                // saved as it is, so the copy is made from its text, as a copy of the app's database always was.
                CadDocument source = document;

                if (document.IsInGroup)
                {
                    source = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), document.Title);
                }

                return CadCopyWriter.Write(source, full, kind, version);
            });
            var leftOut = new JsonArray();

            foreach (string sentence in left)
            {
                leftOut.Add(sentence);
            }

            return new JsonObject().Set("path", full).Set("bytes", new FileInfo(full).Length).Set("leftOut", leftOut);
        }

        private static JsonObject Audit(CadDocument document)
        {
            DxfRepairReport report;

            // The drawing as a save writes it, as the copy of its text that was audited before was; the audit fixes nothing.
            using (document.MinimizedForOutput())
            {
                report = document.Database.Audit(false);
            }

            var kinds = new SortedDictionary<string, long>(StringComparer.Ordinal);

            foreach (DxfRepair repair in report.Repairs)
            {
                string kind = repair.Kind.ToString();
                kinds[kind] = (kinds.TryGetValue(kind, out long n) ? n : 0) + 1;
            }

            var counts = new JsonObject();

            foreach (KeyValuePair<string, long> kind in kinds)
            {
                counts.Set(kind.Key, kind.Value);
            }

            var messages = new JsonArray();

            foreach (DxfRepair repair in report.Repairs.Take(MostAuditMessages))
            {
                messages.Add(repair.Message);
            }

            return new JsonObject().Set("found", (long)report.Count).Set("kinds", counts).Set("messages", messages);
        }

        private JsonObject Timings(CadDocument document, JsonObject request)
        {
            string what = (TextMember(request, "what") ?? string.Empty).Trim().ToLowerInvariant();
            long runs = request.GetLong("runs", 1);

            if (what != "regen" && what != "render")
            {
                throw new Refusal("what is regen or render.");
            }

            if (runs < 1 || runs > 20)
            {
                throw new Refusal("runs is from 1 to 20.");
            }

            Action once;

            if (what == "regen")
            {
                CadEditor editor = EditorOf(document, false);
                once = () => editor.Regen();
            }
            else
            {
                ICadRemoteOutput output = OutputOf();
                CadRemoteRenderRequest render = new CadRemoteRenderRequest
                {
                    Layout = TextMember(request, "layout"),
                    Width = 1024,
                };
                once = () => output.RenderPng(document, render);
            }

            var times = new JsonArray();

            for (long run = 0; run < runs; run++)
            {
                var watch = Stopwatch.StartNew();
                Output(document, () =>
                {
                    once();
                    return 0;
                });
                watch.Stop();
                times.Add(Math.Round(watch.Elapsed.TotalMilliseconds, 2));
            }

            return new JsonObject().Set("ms", times);
        }

        /// <summary>
        /// Runs a job of the host on the document with the layouts a viewport maximized put as they were before it, as a save writes
        /// them. The words a job refuses with (a layout the drawing has not, a sheet the plotter does not list, nothing to plot) go to
        /// the client as they are; the parameter name the framework adds after a line break does not.
        /// </summary>
        private static T Output<T>(CadDocument document, Func<T> job)
        {
            try
            {
                using (document.MinimizedForOutput())
                {
                    return job();
                }
            }
            catch (ArgumentException exception)
            {
                throw new Refusal(exception.Message.Split('\n')[0].TrimEnd('\r'));
            }
            catch (InvalidOperationException exception)
            {
                throw new Refusal(exception.Message);
            }
        }

        /// <summary>
        /// The file a request asks the app to write, checked: a full path, with the extension asked for, that is not the open
        /// drawing's own file and not a file that is there unless <c>overwrite</c> says so. The folder is made where it is not there
        /// and <paramref name="makeFolder"/>.
        /// </summary>
        private static string OutputTarget(CadDocument document, JsonObject request, string extension, bool makeFolder)
        {
            string path = TextMember(request, "path");

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new Refusal("Give the path of the " + extension + " file to write.");
            }

            string root = Path.IsPathRooted(path) ? Path.GetPathRoot(path) : string.Empty;

            if (root.Length < 3 && !root.StartsWith("\\\\", StringComparison.Ordinal))
            {
                throw new Refusal("Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one.");
            }

            string full = Path.GetFullPath(path);

            if (!string.Equals(Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
            {
                throw new Refusal("The file is " + extension + ", not " + Path.GetExtension(full) + ": " + full + ".");
            }

            if (
                document.HasFile
                && string.Equals(Path.GetFullPath(document.FileName), full, StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new Refusal(
                    "That is the open drawing's own file, "
                        + full
                        + ": no request but save writes it. Give another path."
                );
            }

            if (File.Exists(full) && !request.GetBool("overwrite"))
            {
                throw new Refusal(
                    "The file " + full + " is there already: pass overwrite true to replace it, or give another path."
                );
            }

            if (makeFolder)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
            }

            return full;
        }

        /// <summary>A picture's request: the layout, the part, the size, the ground and the level of detail of small text.</summary>
        private static CadRemoteRenderRequest RenderOf(JsonObject request) =>
            new CadRemoteRenderRequest
            {
                Layout = TextMember(request, "layout"),
                Box = BoxMember(request),
                Width = SizeMember(request, "width"),
                Height = SizeMember(request, "height"),
                Dpi = NumberMember(request, "dpi", 0.0),
                Background = TextMember(request, "background"),
                Text = TextMember(request, "text"),
            };

        /// <summary>A plot's request, with the layout named as the drawing has it; a refusal begins with <paramref name="place"/> where there is one.</summary>
        private static CadRemotePlotRequest PlotOf(CadDocument document, JsonObject request, string place)
        {
            string layout = TextMember(request, "layout");

            if (string.IsNullOrEmpty(layout) || string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase))
            {
                layout = "Model";
            }
            else
            {
                CadSpace space = document.Spaces.FirstOrDefault(s =>
                    !s.IsBlockEditor && string.Equals(s.Name, layout, StringComparison.OrdinalIgnoreCase)
                );
                layout = space?.Name
                    ?? throw new Refusal(
                        (place ?? string.Empty)
                            + "The drawing "
                            + document.Title
                            + " has no layout named "
                            + layout
                            + "."
                    );
            }

            return new CadRemotePlotRequest
            {
                Layout = layout,
                Box = BoxMember(request),
                Paper = TextMember(request, "paper"),
                Scale = TextMember(request, "scale"),
                Fit = request.GetBool("fit"),
            };
        }

        /// <summary>The part of a space a request names, <c>box</c> as four numbers; null where it has none.</summary>
        private static double[] BoxMember(JsonObject request) =>
            request.Get("box") == null
                ? null
                : NumbersMember(request, "box", 4, "The member box has to be 4 numbers: [minX, minY, maxX, maxY].");

        /// <summary>A size in pixels, whole; 0 where the request has none. A negative one is passed on for the drawing to refuse.</summary>
        private static int SizeMember(JsonObject request, string member)
        {
            double size = NumberMember(request, member, 0.0);
            return (int)Math.Max(Math.Min(Math.Round(size), int.MaxValue), int.MinValue);
        }

        private static JsonObject PlottedAnswer(
            string full,
            IReadOnlyList<CadRemotePlotRequest> sheets,
            IReadOnlyList<CadPlotPage> pages
        )
        {
            var list = new JsonArray();

            for (int i = 0; i < pages.Count; i++)
            {
                CadPlotPage page = pages[i];
                var sheet = new JsonArray();
                sheet.Add(page.SheetWidth);
                sheet.Add(page.SheetHeight);
                var area = new JsonArray();

                if (!page.Area.IsEmpty)
                {
                    area.Add(page.Area.MinX);
                    area.Add(page.Area.MinY);
                    area.Add(page.Area.MaxX);
                    area.Add(page.Area.MaxY);
                }

                list.Add(
                    new JsonObject()
                        .Set("layout", sheets[i].Layout)
                        .Set("sheet", sheet)
                        .Set("scale", CadLayouts.ScaleText(page.Scale))
                        .Set("area", area)
                );
            }

            return new JsonObject().Set("path", full).Set("bytes", new FileInfo(full).Length).Set("pages", list);
        }
    }
}
