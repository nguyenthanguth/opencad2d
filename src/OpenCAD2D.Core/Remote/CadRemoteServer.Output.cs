using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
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
            CadRemoteRenderRequest render = RenderOf(document, request);
            ICadRemoteOutput output = OutputOf();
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
            CadRemoteRenderRequest render = RenderOf(document, request);

            if (!string.IsNullOrEmpty(render.Layout))
            {
                SpaceNamed(document, render.Layout);
            }

            ICadRemoteOutput output = OutputOf();

            string full = OutputTarget(document, request, ".svg");
            WithOutputFolder(full, () => Output(document, () =>
                {
                    output.WriteSvg(document, full, render);
                    return 0;
                }));
            return new JsonObject().Set("path", full).Set("bytes", new FileInfo(full).Length);
        }

        private JsonObject PlotPdf(CadDocument document, JsonObject request)
        {
            CadRemotePlotRequest plot = PlotOf(document, request, null);
            ICadRemoteOutput output = OutputOf();
            string full = OutputTarget(document, request, ".pdf");
            CadPlotPage page = WithOutputFolder(full, () =>
                Output(document, () => output.PlotPdf(document, full, plot))
            );
            return PlottedAnswer(full, new[] { plot }, new[] { page });
        }

        private JsonObject PublishPdf(CadDocument document, JsonObject request)
        {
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

            ICadRemoteOutput output = OutputOf();

            // The folder is made by the job once every sheet is planned: a publish that is refused leaves none.
            string full = OutputTarget(document, request, ".pdf");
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
            string full = OutputTarget(document, request, "." + kind);
            IReadOnlyList<string> left = WithOutputFolder(full, () => Output(document, () =>
                {
                    // The copy is written from the drawing as it stands; in a group of edits (a plan, a command) the drawing cannot be
                    // saved as it is, so the copy is made from its text, as a copy of the app's database always was.
                    CadDocument source = document;

                    if (document.IsInGroup)
                    {
                        source = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), document.Title);
                    }

                    return CadCopyWriter.Write(source, full, kind, version);
                }));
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
                // REGEN is the window's own work, not output: the layouts a viewport maximized are left as they are.
                CadEditor editor = EditorOf(document, false);
                once = editor.Regen;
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

                if (what == "regen")
                {
                    once();
                }
                else
                {
                    Output(document, () =>
                    {
                        once();
                        return 0;
                    });
                }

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
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException
                )
            {
                throw new Refusal(exception.Message.Split('\n')[0].TrimEnd('\r'));
            }
        }

        private static readonly char[] InvalidPathChars = new[] { '"', '<', '>', '|', '*', '?' };

        private static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        private static bool IsSlash(char c) => c == '\\' || c == '/';

        private static bool IsExtendedPrefix(string path) =>
            path.Length >= 4 && IsSlash(path[0]) && IsSlash(path[1]) && path[2] == '?' && IsSlash(path[3]);

        private static bool IsDevicePrefix(string path) =>
            path.Length >= 4 && IsSlash(path[0]) && IsSlash(path[1]) && path[2] == '.' && IsSlash(path[3]);

        private static bool HasInvalidPathChars(string text, int startIndex, bool allowColon)
        {
            for (int i = startIndex; i < text.Length; i++)
            {
                char c = text[i];

                if (c < 0x20 || Array.IndexOf(InvalidPathChars, c) >= 0 || (!allowColon && c == ':'))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Strips a Win32 extended-length (<c>\\?\</c>, <c>\\?\UNC\</c>) or device (<c>\\.\</c>, <c>\\.\UNC\</c>) prefix from a
        /// drive or UNC share path, returning the plain drive or UNC form; other paths are returned unchanged.
        /// </summary>
        internal static string StripExtendedPrefix(string path)
        {
            if (string.IsNullOrEmpty(path) || (!IsExtendedPrefix(path) && !IsDevicePrefix(path)))
            {
                return path;
            }

            if (
                path.Length >= 8
                && string.Equals(path.Substring(4, 3), "UNC", StringComparison.OrdinalIgnoreCase)
                && IsSlash(path[7])
            )
            {
                return @"\\" + path.Substring(8);
            }

            if (path.Length >= 7 && IsAsciiLetter(path[4]) && path[5] == ':' && IsSlash(path[6]))
            {
                return path.Substring(4);
            }

            return path;
        }

        /// <summary>
        /// Canonical full path used to compare two file paths for equality across plain, extended (<c>\\?\</c>), device
        /// (<c>\\.\</c>), UNC extended (<c>\\?\UNC\</c>), forward-slash, 8.3 short-name and symlink spellings.
        /// </summary>
        internal static string CanonicalPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            string work = IsDevicePrefix(path) ? StripExtendedPrefix(path) : path;

            if (!work.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                try
                {
                    work = Path.GetFullPath(work);
                }
                catch (Exception ex)
                    when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
                {
                    work = work.Replace('/', '\\');
                }
            }

            work = CadSettingsFile.ResolveLink(work);
            work = LongPath(work);
            work = StripExtendedPrefix(work);
            return work.Replace('/', '\\');
        }

        /// <summary>Validates Win32 extended-length (<c>\\?\</c>) and device (<c>\\.\</c>) path forms before the filesystem is touched.</summary>
        private static void ValidatePrefixedPath(string path, string extension)
        {
            if (IsExtendedPrefix(path))
            {
                if (path.IndexOf('/') >= 0)
                {
                    throw new Refusal("The extended path " + path + " cannot use forward slashes: use backslashes.");
                }

                string rest;
                int minSegments;

                if (path.Length >= 7 && IsAsciiLetter(path[4]) && path[5] == ':' && path[6] == '\\')
                {
                    rest = path.Substring(7);
                    minSegments = 1;
                }
                else if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                {
                    rest = path.Substring(8);
                    minSegments = 3;
                }
                else
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }

                if (HasInvalidPathChars(rest, 0, false))
                {
                    throw new Refusal("The path " + path + " contains invalid characters.");
                }

                string[] segments = rest.Split('\\');

                if (segments.Length < minSegments)
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }

                for (int i = 0; i < segments.Length; i++)
                {
                    string segment = segments[i];

                    if (segment.Length == 0)
                    {
                        throw new Refusal("The extended path " + path + " is not valid: empty path segment.");
                    }

                    if (segment == "." || segment == "..")
                    {
                        throw new Refusal("The extended path " + path + " cannot contain relative segments (. or ..).");
                    }
                }

                return;
            }

            if (IsDevicePrefix(path))
            {
                string stripped = StripExtendedPrefix(path);

                if (ReferenceEquals(stripped, path))
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }

                if (stripped.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    string[] parts = stripped.Substring(2).Split('\\', '/');

                    if (parts.Length < 3 || parts[0].Length == 0 || parts[1].Length == 0)
                    {
                        throw new Refusal(
                            "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                        );
                    }

                    if (HasInvalidPathChars(stripped, 2, false))
                    {
                        throw new Refusal("The path " + path + " contains invalid characters.");
                    }
                }
                else if (HasInvalidPathChars(stripped, 2, false))
                {
                    throw new Refusal("The path " + path + " contains invalid characters.");
                }
            }
        }

        /// <summary>
        /// The file a request asks the app to write, checked: a full path, with the extension asked for, that is not the open
        /// drawing's own file and not a file that is there unless <c>overwrite</c> says so.
        /// </summary>
        private string OutputTarget(CadDocument document, JsonObject request, string extension)
        {
            string path = TextMember(request, "path");

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new Refusal("Give the path of the " + extension + " file to write.");
            }

            ValidatePrefixedPath(path, extension);

            if (!IsExtendedPrefix(path) && !IsDevicePrefix(path))
            {
                int scanStart = path.Length >= 2 && IsAsciiLetter(path[0]) && path[1] == ':' ? 2 : 0;

                if (HasInvalidPathChars(path, scanStart, false))
                {
                    throw new Refusal("The path " + path + " contains invalid characters.");
                }
            }

            string full;

            try
            {
                string root = Path.IsPathRooted(path) ? Path.GetPathRoot(path) : string.Empty;

                if (root.Length < 3 && !root.StartsWith("\\\\", StringComparison.Ordinal))
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }

                full = Path.GetFullPath(path);
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                throw new Refusal("The path " + path + " is not valid: " + ex.Message.Split('\n')[0].TrimEnd('\r'));
            }

            // Guard against a \\.\ path whose relative segments climbed out of its drive or share root.
            if (IsDevicePrefix(full) && ReferenceEquals(StripExtendedPrefix(full), full))
            {
                throw new Refusal("Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one.");
            }
            if (!string.Equals(Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
            {
                throw new Refusal("The file is " + extension + ", not " + Path.GetExtension(full) + ": " + full + ".");
            }

            if (document.HasFile || _host.Documents.Any(d => !ReferenceEquals(d, document) && d.HasFile))
            {
                string wanted = CanonicalPath(full);

                if (
                    document.HasFile
                    && string.Equals(CanonicalPath(document.FileName), wanted, StringComparison.OrdinalIgnoreCase)
                )
                {
                    throw new Refusal(
                        "That is the open drawing's own file, "
                            + full
                            + ": no request but save writes it. Give another path."
                    );
                }

                // The file of another drawing open in the app is no more to be overwritten than this one's: the app would hold a drawing its file no longer is.
                foreach (CadDocument other in _host.Documents)
                {
                    if (
                        !ReferenceEquals(other, document)
                        && other.HasFile
                        && string.Equals(CanonicalPath(other.FileName), wanted, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        throw new Refusal(
                            "That is the file of the drawing "
                                + other.Title
                                + ", open in the app, "
                                + full
                                + ": give another path."
                        );
                    }
                }
            }

            if (File.Exists(full) && !request.GetBool("overwrite"))
            {
                throw new Refusal(
                    "The file " + full + " is there already: pass overwrite true to replace it, or give another path."
                );
            }

            return full;
        }

        /// <summary>Creates any missing parent folders of <paramref name="full"/> for <paramref name="work"/>, and deletes the empty folders it created if the job fails.</summary>
        private static T WithOutputFolder<T>(string full, Func<T> work)
        {
            var created = new List<string>();
            string folder = Path.GetDirectoryName(full);

            for (
                string dir = folder;
                !string.IsNullOrEmpty(dir) && !Directory.Exists(dir);
                dir = Path.GetDirectoryName(dir)
            )
            {
                created.Add(dir);
            }

            if (created.Count > 0)
            {
                try
                {
                    Directory.CreateDirectory(folder);
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is ArgumentException
                        || ex is NotSupportedException
                    )
                {
                    throw new Refusal(
                        "The folder for "
                            + full
                            + " could not be created: "
                            + ex.Message.Split('\n')[0].TrimEnd('\r')
                    );
                }
            }

            try
            {
                return work();
            }
            catch
            {
                foreach (string dir in created)
                {
                    try
                    {
                        if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                        {
                            Directory.Delete(dir);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                }

                throw;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetLongPathNameW", SetLastError = true)]
        private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint size);

        /// <summary>
        /// A full path with the short (8.3) names of the part that exists written out, so that two names of one file compare
        /// equal; what does not exist yet is kept as it is.
        /// </summary>
        internal static string LongPath(string full)
        {
            if (string.IsNullOrEmpty(full) || full.IndexOf('~') < 0)
            {
                return full;
            }

            string rest = string.Empty;
            string head = full;

            while (head != null && !File.Exists(head) && !Directory.Exists(head))
            {
                string name = Path.GetFileName(head);
                rest = rest.Length == 0 ? name : name + Path.DirectorySeparatorChar + rest;
                head = Path.GetDirectoryName(head);
            }

            if (head == null)
            {
                return full;
            }

            var longHead = new StringBuilder(1024);
            uint n = GetLongPathName(head, longHead, (uint)longHead.Capacity);

            if (n >= longHead.Capacity)
            {
                longHead = new StringBuilder((int)n + 1);
                n = GetLongPathName(head, longHead, (uint)longHead.Capacity);
            }

            string expanded = n > 0 && n < longHead.Capacity ? longHead.ToString() : head;
            return rest.Length == 0 ? expanded : Path.Combine(expanded, rest);
        }

        /// <summary>A picture's request: the layout, the part, the size, the ground and the level of detail of small text.</summary>
        private static CadRemoteRenderRequest RenderOf(CadDocument document, JsonObject request) =>
            new CadRemoteRenderRequest
            {
                Layout = TextMember(request, "layout"),
                Box = BoxMember(request),
                Width = SizeMember(request, "width"),
                Height = SizeMember(request, "height"),
                Dpi = NumberMember(request, "dpi", 0.0),
                Background = TextMember(request, "background"),
                Text = TextMember(request, "text"),
                PlotPreview = request.GetBool("plotPreview"),
                PlotStyle = StyleOf(document, TextMember(request, "plotStyle"), null),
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
                layout = SpaceNamed(document, layout, place).Name;
            }

            var plot = new CadRemotePlotRequest
            {
                Layout = layout,
                Box = BoxMember(request),
                Paper = TextMember(request, "paper"),
                Scale = TextMember(request, "scale"),
                Fit = request.GetBool("fit"),
                PlotStyle = StyleOf(document, TextMember(request, "plotStyle"), place),
            };

            // What the plotter would refuse is refused here, naming the sheet, before the host or a file is asked.
            try
            {
                if (plot.Scale != null && plot.Fit)
                {
                    throw new ArgumentException(
                        "Give a scale or fit, not both: a scale is how big the drawing is plotted."
                    );
                }

                if (plot.Paper != null)
                {
                    CadLayouts.Paper(plot.Paper);
                }

                if (plot.Scale != null)
                {
                    CadLayouts.ParseScale(plot.Scale, out _, out _);
                }
            }
            catch (ArgumentException exception)
            {
                throw new Refusal((place ?? string.Empty) + exception.Message.Split('\n')[0].TrimEnd('\r'));
            }

            return plot;
        }

        /// <summary>
        /// The plot style table a request asks for, as the plot takes it: null where none is asked for (the page setup's own), empty for
        /// <c>none</c>, else the name of a table of the drawing's plot style folder as the folder spells it, letters of either case the same.
        /// </summary>
        private static string StyleOf(CadDocument document, string plotStyle, string place)
        {
            if (plotStyle == null)
            {
                return null;
            }

            string wanted = plotStyle.Trim();

            if (wanted.Length == 0 || string.Equals(wanted, "none", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            List<string> names = CadPlotStyleFolder
                .Names(document.PlotStyleFolder, false)
                .Concat(CadPlotStyleFolder.Names(document.PlotStyleFolder, true))
                .ToList();
            return names.FirstOrDefault(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase))
                ?? throw new Refusal(
                    (place ?? string.Empty)
                        + "The drawing has no plot style table "
                        + plotStyle
                        + ": give none or one of "
                        + string.Join(", ", names)
                        + "."
                );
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

                if (!page.Area.IsEmpty && !page.IsBlank)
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
