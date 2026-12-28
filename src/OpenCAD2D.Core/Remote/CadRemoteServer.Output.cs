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
            CadRemotePicture picture = Output(document, () =>
                Stoppable(document, "Drawing a picture", () => output.RenderPng(document, render))
            );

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
            if (document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            CadRemoteRenderRequest render = RenderOf(document, request);

            if (!string.IsNullOrEmpty(render.Layout))
            {
                SpaceNamed(document, render.Layout);
            }

            ICadRemoteOutput output = OutputOf();

            string full = OutputTarget(document, request, ".svg");
            long bytes = WithOutputFolder(full, () => Output(document, () => Stoppable(document, "Writing SVG", () =>
                    {
                        output.WriteSvg(document, full, render);
                        return new FileInfo(full).Length;
                    })));
            return new JsonObject().Set("path", full).Set("bytes", bytes);
        }

        private JsonObject PlotPdf(CadDocument document, JsonObject request)
        {
            if (document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            CadRemotePlotRequest plot = PlotOf(document, request, null);
            ICadRemoteOutput output = OutputOf();
            string full = OutputTarget(document, request, ".pdf");
            (CadPlotPage page, long bytes) = WithOutputFolder(full, () =>
                Output(document, () =>
                    Stoppable(document, "Plotting", () =>
                        (output.PlotPdf(document, full, plot), new FileInfo(full).Length)
                    )
                )
            );
            return PlottedAnswer(full, bytes, new[] { plot }, new[] { page });
        }

        private JsonObject PublishPdf(CadDocument document, JsonObject request)
        {
            if (document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            if (!(request.Get("sheets") is JsonArray given) || given.Count == 0 || given.Count > MostPublishedSheets)
            {
                throw new Refusal(
                    "Give the sheets to publish: a list of 1 to "
                        + MostPublishedSheets
                        + ", each {layout, box, paper, scale, fit}."
                );
            }

            StyleOf(document, TextMember(request, "plotStyle"), null);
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

            // The folder is made once every sheet is planned, and any empty folders created are removed if writing fails.
            string full = OutputTarget(document, request, ".pdf");
            (IReadOnlyList<CadPlotPage> pages, long bytes) = WithOutputFolder(full, () =>
                Output(document, () =>
                    Stoppable(document, "Publishing", () =>
                        (output.PublishPdf(document, full, sheets), new FileInfo(full).Length)
                    )
                )
            );
            return PlottedAnswer(full, bytes, sheets, pages);
        }

        private JsonObject SaveCopy(CadDocument document, JsonObject request)
        {
            if (document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            string kind = (TextMember(request, "format") ?? string.Empty).Trim().ToLowerInvariant();

            if (kind != "dxf" && kind != "dwg")
            {
                throw new Refusal("The format is dxf or dwg, not " + (TextMember(request, "format") ?? "none") + ".");
            }

            string version = TextMember(request, "version");
            string full = OutputTarget(document, request, "." + kind);
            // A copy the caller asks for is told as a save is; one a tool writes for its own reading ("quiet") is not.
            (IReadOnlyList<string> left, long bytes) Write() => WithOutputFolder(full, () => Output(document, () =>
                    {
                        // The copy is written from the drawing as it stands; in a group of edits (a plan, a command) the drawing cannot be
                        // saved as it is, so the copy is made from its text, as a copy of the app's database always was.
                        CadDocument source = document;

                        if (document.IsInGroup)
                        {
                            if (kind == "dxf" && version == null)
                            {
                                using (document.MinimizedForOutput())
                                {
                                    return (
                                        CadDrawingFile.WriteDxf(document.Database, full, null, false),
                                        new FileInfo(full).Length
                                    );
                                }
                            }

                            source = CadDocument.From(CadDrawingFile.CopyOf(document.Database), document.Title);
                        }

                        return (CadCopyWriter.Write(source, full, kind, version), new FileInfo(full).Length);
                    }));

            (IReadOnlyList<string> left, long bytes) = request.GetBool("quiet")
                ? Write()
                : document.ToldAsCopy(full, Write);
            var leftOut = new JsonArray();

            foreach (string sentence in left)
            {
                leftOut.Add(sentence);
            }

            return new JsonObject().Set("path", full).Set("bytes", bytes).Set("leftOut", leftOut);
        }

        private JsonObject Audit(CadDocument document)
        {
            DxfRepairReport report;

            // Under a meter of the app's status bar, which Esc stops, and a client that goes away.
            using (
                CadProgressMeter meter = _host
                    .SessionOf(document)
                    .Progress.Start("Auditing " + document.Title, "objects", true)
            )
            // The drawing as a save writes it, as the copy of its text that was audited before was; the audit fixes nothing.
            using (document.MinimizedForOutput())
            {
                report = document.Database.Audit(false, meter.Part(0.0, 1.0), meter.Token);
                meter.ThrowIfCancelled();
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
        // Under a meter of the app's status bar, which Esc stops, and a client that goes away or cancels: nothing is written then.
        private T Stoppable<T>(CadDocument document, string label, Func<T> job)
        {
            using (_host.SessionOf(document).Progress.Start(label, null, true).MakeCurrent())
            {
                try
                {
                    return job();
                }
                catch (OperationCanceledException)
                {
                    throw new Refusal("The work was stopped in the app: nothing was written.", true);
                }
            }
        }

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
                throw new Refusal(FirstLine(exception));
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
                throw new Refusal(FirstLine(exception));
            }
        }

        private static bool IsExtendedPrefix(string path) =>
            path.Length >= 4
            && CadLoadSecurity.IsSlash(path[0])
            && CadLoadSecurity.IsSlash(path[1])
            && path[2] == '?'
            && CadLoadSecurity.IsSlash(path[3]);

        private static bool IsDevicePrefix(string path) =>
            path.Length >= 4
            && CadLoadSecurity.IsSlash(path[0])
            && CadLoadSecurity.IsSlash(path[1])
            && path[2] == '.'
            && CadLoadSecurity.IsSlash(path[3]);

        private static bool IsDeviceUncPrefix(string path) =>
            path.Length >= 8
            && string.Equals(path.Substring(4, 3), "UNC", StringComparison.OrdinalIgnoreCase)
            && CadLoadSecurity.IsSlash(path[7]);

        private static bool IsDeviceDriveOrUnc(string path) =>
            (
                path.Length >= 7
                && CadLoadSecurity.IsAsciiLetter(path[4])
                && path[5] == ':'
                && CadLoadSecurity.IsSlash(path[6])
            ) || IsDeviceUncPrefix(path);

        private static bool HasUncFileTarget(string rest)
        {
            string[] parts = rest.Split('\\', '/');
            return parts.Length >= 3
                && !string.IsNullOrWhiteSpace(parts[0])
                && !string.IsNullOrWhiteSpace(parts[1])
                && parts[0] != "."
                && parts[0] != "?"
                && parts[parts.Length - 1].Length > 0;
        }

        private static bool HasInvalidPathChars(string text, int startIndex)
        {
            for (int i = startIndex; i < text.Length; i++)
            {
                char c = text[i];

                if (c < 0x20 || c == ':' || Array.IndexOf(CadLoadSecurity.InvalidPathChars, c) >= 0)
                {
                    return true;
                }
            }

            return false;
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

                string plain = CadLoadSecurity.StripExtendedPrefix(path);

                if (ReferenceEquals(plain, path))
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }

                bool isUnc = plain.StartsWith(@"\\", StringComparison.Ordinal);
                string rest = isUnc ? plain.Substring(2) : plain.Substring(3);
                int minSegments = isUnc ? 3 : 1;

                if (HasInvalidPathChars(rest, 0))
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

                    if (
                        segment.EndsWith(" ", StringComparison.Ordinal)
                        || segment.EndsWith(".", StringComparison.Ordinal)
                    )
                    {
                        throw new Refusal(
                            "The extended path "
                                + path
                                + " is not valid: the name \""
                                + segment
                                + "\" ends in a space or dot."
                        );
                    }
                }

                return;
            }

            if (IsDevicePrefix(path))
            {
                if (!IsDeviceDriveOrUnc(path))
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }

                if (
                    path.Length >= 8
                    && string.Equals(path.Substring(4, 3), "UNC", StringComparison.OrdinalIgnoreCase)
                    && CadLoadSecurity.IsSlash(path[7])
                )
                {
                    string rest = path.Substring(8);
                    string[] parts = rest.Split('\\', '/');

                    if (parts.Length < 3 || parts[0].Length == 0 || parts[1].Length == 0)
                    {
                        throw new Refusal(
                            "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                        );
                    }

                    if (HasInvalidPathChars(rest, 0))
                    {
                        throw new Refusal("The path " + path + " contains invalid characters.");
                    }
                }
                else if (HasInvalidPathChars(path, 6))
                {
                    throw new Refusal("The path " + path + " contains invalid characters.");
                }
            }
        }

        /// <summary>
        /// Validates and normalizes a full file path from a remote request, covering plain, UNC, Win32 extended-length
        /// (<c>\\?\</c>) and Win32 device (<c>\\.\</c>) forms before the filesystem is touched.
        /// </summary>
        private static string ValidateFullPath(string path, string extension, string emptyMessage)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new Refusal(emptyMessage);
            }

            ValidatePrefixedPath(path, extension);

            if (!IsExtendedPrefix(path) && !IsDevicePrefix(path))
            {
                int scanStart = path.Length >= 2 && CadLoadSecurity.IsAsciiLetter(path[0]) && path[1] == ':' ? 2 : 0;

                if (HasInvalidPathChars(path, scanStart))
                {
                    throw new Refusal("The path " + path + " contains invalid characters.");
                }

                if (
                    path.Length >= 2
                    && CadLoadSecurity.IsSlash(path[0])
                    && CadLoadSecurity.IsSlash(path[1])
                    && !HasUncFileTarget(path.Substring(2))
                )
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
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
                throw new Refusal("The path " + path + " is not valid: " + FirstLine(ex));
            }

            // Guard against a \\.\ or UNC path whose relative segments climbed out of its drive or share root.
            if (IsDevicePrefix(full))
            {
                if (!IsDeviceDriveOrUnc(full) || (IsDeviceUncPrefix(full) && !HasUncFileTarget(full.Substring(8))))
                {
                    throw new Refusal(
                        "Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one."
                    );
                }
            }
            else if (
                !IsExtendedPrefix(full)
                && full.StartsWith(@"\\", StringComparison.Ordinal)
                && !HasUncFileTarget(full.Substring(2))
            )
            {
                throw new Refusal("Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one.");
            }

            if (string.IsNullOrEmpty(Path.GetDirectoryName(full)))
            {
                throw new Refusal("Give a full path, as C:\\plans\\A-101" + extension + ": " + path + " is not one.");
            }

            return full;
        }

        /// <summary>Refuses a target path that matches (or cannot be distinguished from) any other open drawing's file.</summary>
        private void CheckNotOtherOpenDrawing(CadDocument document, string full)
        {
            foreach (CadDocument other in _host.Documents)
            {
                if (!ReferenceEquals(other, document) && other.HasFile)
                {
                    CadFileComparison otherMatch = CadPaths.CompareFiles(other.FileName, full);

                    if (otherMatch == CadFileComparison.Same)
                    {
                        throw new Refusal(
                            "That is the file of the drawing "
                                + other.Title
                                + ", open in the app, "
                                + full
                                + ": give another path."
                        );
                    }

                    if (otherMatch == CadFileComparison.Unknown)
                    {
                        throw new Refusal(
                            "Cannot tell whether " + full + " is an open drawing's file: give another path."
                        );
                    }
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
            string full = ValidateFullPath(path, extension, "Give the path of the " + extension + " file to write.");

            if (!string.Equals(Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
            {
                throw new Refusal("The file is " + extension + ", not " + Path.GetExtension(full) + ": " + full + ".");
            }

            if (document.HasFile)
            {
                CadFileComparison ownMatch = CadPaths.CompareFiles(document.FileName, full);

                if (ownMatch == CadFileComparison.Same)
                {
                    throw new Refusal(
                        "That is the open drawing's own file, "
                            + full
                            + ": no request but save writes it. Give another path."
                    );
                }

                if (ownMatch == CadFileComparison.Unknown)
                {
                    throw new Refusal("Cannot tell whether " + full + " is an open drawing's file: give another path.");
                }
            }

            RefuseOverRecovered(document, full);

            // The file of another drawing open in the app is no more to be overwritten than this one's: the app would hold a drawing its file no longer is.
            CheckNotOtherOpenDrawing(document, full);

            if (File.Exists(full) && !request.GetBool("overwrite"))
            {
                throw new Refusal(
                    "The file " + full + " is there already: pass overwrite true to replace it, or give another path."
                );
            }

            return full;
        }

        // The damaged file a drawing was recovered from is written by no request.
        private static void RefuseOverRecovered(CadDocument document, string full)
        {
            string why = CadRecovery.RefusalToWriteOver(document, full);

            if (why != null)
            {
                throw new Refusal(why);
            }
        }

        /// <summary>Creates any missing parent folders of <paramref name="full"/> for <paramref name="work"/>, and deletes the empty folders it created if the job fails.</summary>
        internal static T WithOutputFolder<T>(string full, Func<T> work, bool refuseCreateError = true)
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
                    when (refuseCreateError
                        && (
                            ex is IOException
                            || ex is UnauthorizedAccessException
                            || ex is ArgumentException
                            || ex is NotSupportedException
                        )
                    )
                {
                    throw new Refusal("The folder for " + full + " could not be created: " + FirstLine(ex));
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
                throw new Refusal((place ?? string.Empty) + FirstLine(exception));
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
            long bytes,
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
                        .Set("warning", page.Warning)
                );
            }

            return new JsonObject().Set("path", full).Set("bytes", bytes).Set("pages", list);
        }
    }
}
