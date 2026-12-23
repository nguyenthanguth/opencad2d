using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools that help find what is wrong: the app's own picture and command line, its faults, a dump of its drawing, a comparison of two drawings and the time things take.</summary>
    internal sealed partial class DrawingTools
    {
        [McpServerTool(
            Name = "app_screenshot",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The picture of the drawing canvas of the running app, as the window last drew it (the pixels the user sees under the cursor, grips and command line), returned as an image, with its size and the part of the drawing it shows: render_png with that box and size draws the same part from the drawing, to compare what the user sees with what the drawing holds. The app shows nothing and changes nothing for it. Only for a server attached to an app; a drawing file has no canvas (use render_png)."
        )]
        public CallToolResult AppScreenshot(
            [Description("The most pixels along a side; a larger picture is made smaller. 0 leaves it as it is.")]
                int max_side = 0
        ) =>
            _session.RunWithout(() =>
            {
                CadApplication app = _session.Application
                    ?? throw new ArgumentException(
                        "app_screenshot looks at a running app, and this server works on a drawing file: use render_png to draw the file."
                    );
                CadRemoteScreenshot shot = app.GetScreenshot(max_side);
                double[] view = shot.View.Select(EntityDescriber.R).ToArray();
                string text = string.Format(
                    CultureInfo.InvariantCulture,
                    "PNG {0} by {1} pixels, {2} bytes, the canvas of {3}. It shows [{4}, {5}, {6}, {7}] of the drawing: render_png with box [{4}, {5}, {6}, {7}], width {0} and height {1} draws the same part.",
                    shot.Width,
                    shot.Height,
                    shot.Png.Length,
                    shot.Document,
                    view[0],
                    view[1],
                    view[2],
                    view[3]
                );
                return new CallToolResult
                {
                    Content = new List<ContentBlock>
                    {
                        ImageContentBlock.FromBytes(shot.Png, "image/png"),
                        new TextContentBlock { Text = text },
                    },
                };
            });

        [McpServerTool(
            Name = "command_history",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The last lines of the drawing's command line, the oldest first: each command, each prompt with its answer, each message, as the user sees them in the history above the command line. Shows how a drawing came to be as it is. Attached to an app it is the app's command line, whoever typed; on a drawing file it is this server's own session, which holds what went through the command line (run_command, purge, audit with fix), not the edits the typed tools make."
        )]
        public HistoryResult CommandHistory([Description("How many lines, 1 to 1000.")] int count = 20) =>
            _session.Run("command_history", false, drawing =>
            {
                if (count < 1 || count > 1000)
                {
                    throw new ArgumentException("count is from 1 to 1000.");
                }

                if (drawing is RemoteBackend app)
                {
                    CadRemoteHistory history = app.Document.GetHistory(count);
                    return new HistoryResult
                    {
                        Lines = history.Lines,
                        Total = history.Total,
                        Running = history.IsRunning,
                        Prompt = history.Prompt,
                    };
                }

                CadCommandSession session = ((LocalBackend)drawing).Session;
                IReadOnlyList<string> all = session.History;
                return new HistoryResult
                {
                    Lines = all.Skip(Math.Max(0, all.Count - count)).ToList(),
                    Total = all.Count,
                    Running = session.IsRunning,
                    Prompt = session.PromptText,
                };
            });

        [McpServerTool(
            Name = "last_errors",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "What went wrong lately. app: the running app's own faults, the entries of its crash log (%AppData%\\OpenCAD2D\\crash.log, then crash.old.log: the exception nobody caught, where it was caught, the command running then, the head of the stack) and the requests the app could not answer since it started. server: the tool calls this server could not do, with the message and, for a fault that is no plain refusal, the head of the stack. Newest first."
        )]
        public ErrorsResult LastErrors([Description("How many of each, 1 to 1000.")] int count = 10) =>
            _session.RunWithout(() =>
            {
                if (count < 1 || count > 1000)
                {
                    throw new ArgumentException("count is from 1 to 1000.");
                }

                var result = new ErrorsResult
                {
                    App = Array.Empty<ErrorRow>(),
                    Server = _session
                        .Failures(count)
                        .Select(f =>
                        {
                            var text = new List<string> { f.Message };
                            text.AddRange(f.Stack);
                            return new ErrorRow
                            {
                                Time = McpFailures.Stamp(f.Time),
                                Source = f.IsRefusal ? "tool refused" : "tool failed",
                                Where = f.Tool ?? "open or new drawing",
                                Text = text,
                            };
                        })
                        .ToList(),
                };

                try
                {
                    CadApplication app = _session.Application;

                    if (app == null)
                    {
                        result.Note =
                            "A drawing file worked on in this server has no app: only the tool calls this server could not do are listed.";
                        return result;
                    }

                    CadRemoteErrors errors = app.GetErrors(count);
                    result.CrashLog = errors.CrashLogPath;
                    result.App = errors
                        .CrashLog.Select(e => new ErrorRow
                        {
                            Time = e.Time,
                            Source = "crash log: " + e.Source,
                            Where = e.Command,
                            Fatal = e.IsFatal,
                            Text = e.Head,
                        })
                        .Concat(
                            errors.Requests.Select(r => new ErrorRow
                            {
                                Time = r.Time,
                                Source = "app request",
                                Where = r.Source.StartsWith("request ", StringComparison.Ordinal)
                                    ? r.Source.Substring("request ".Length)
                                    : r.Source,
                                Text = r.Head,
                            })
                        )
                        .ToList();

                    if (errors.CrashLogPath == null)
                    {
                        result.Note = "This app writes no crash log: only the requests it could not answer are listed.";
                    }
                }
                catch (CadRemoteException exception) when (exception.Message.Contains("does not know the request"))
                {
                    result.Note = "This app is of a version that does not tell its faults: " + exception.Message;
                }
                catch (Exception exception) when (exception is McpException || exception is CadRemoteException)
                {
                    result.Note =
                        "The app could not be reached ("
                        + exception.Message
                        + "): only the tool calls this server could not do are listed.";
                }

                return result;
            });

        [McpServerTool(
            Name = "get_events",
            ReadOnly = true,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "What happened in the running app, as a log you poll: each event has a number (seq), a kind, the drawing (document, and path, its file's full path) and the time, with the words of its kind: commandWillStart, commandEnded, commandCancelled, commandFailed and unknownCommand give the command; lispWillStart gives the first line of the AutoLISP form; systemVariableChanged gives the variable; objectAppended, objectModified and objectErased give the handle, the entity (LINE) or the table and name of a record (a layer), the block it is inside, the cause (edit, undo, redo, rollback) and, for erased, whether it was erased or brought back; beginSave, saveComplete and abortSave; beginDeepClone, deepCloneEnded and deepCloneAborted for each copy a COPY, -BLOCK, -WBLOCK, -INSERT of a file or an xref makes; beginInsert, insertEnded and insertAborted (name, file); beginWblock (text block, objects or drawing), wblockEnded and wblockAborted (name, file); xrefSubCommandStart, xrefSubCommandEnd and xrefSubCommandAborted (text the operation, name the xrefs, file); and documentCreated, documentActivated, documentToBeDestroyed, documentDestroyed and the other events of the drawings coming and going, beginQuit. They come from every change, whoever made it (the user, a command, a plugin, another tool). The app keeps the last 10000 and starts keeping them at the first call, so the first call returns no past: call it once with the defaults to start the log, then call again with since set to the next of the last answer. dropped is true where the log went round and events after since were lost. The events are not the drawing's own history: use command_history for what the command line says. Attached only: a drawing file has no app to log events."
        )]
        public EventsResult GetEvents(
            [Description(
                "The number (seq) of the last event you have seen, 0 for none; the answer's next is what to give here the next time."
            )]
                long since = 0,
            [Description("The most events to give, 1 to 1000.")] int max = 100,
            [Description(
                "The kinds wanted, as [\"objectAppended\", \"commandEnded\"]; every kind where left out. An event of another kind is passed over and counted as seen."
            )]
                string[] kinds = null
        ) => _session.RunWithout("get_events", () =>
            {
                if (since < 0)
                {
                    throw new ArgumentException(
                        "since is 0 or more: the seq of the last event you have seen, 0 for none."
                    );
                }

                if (max < 1 || max > 1000)
                {
                    throw new ArgumentException("max is from 1 to 1000.");
                }

                CadApplication app = _session.Application
                    ?? throw new ArgumentException(
                        "get_events reads the log of a running app, and this server works on a drawing file: there is no app to log events."
                    );

                if (!app.Features.Contains("events"))
                {
                    throw new ArgumentException(
                        "This app is of a version that keeps no event log: update OpenCAD2D to read its events."
                    );
                }

                CadRemoteEvents read = app.GetEvents(since, max, kinds);
                return new EventsResult
                {
                    Events = read.Events.Select(EventRow.Of).ToList(),
                    Next = read.Next,
                    Dropped = read.Dropped,
                };
            });

        [WritesFile]
        [ReadOnlyAllowed]
        [McpServerTool(
            Name = "dump_drawing",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Saves the drawing as it is now as a DXF file in the debug folder (%TEMP%\\OpenCAD2D\\mcp-debug), so that it can be kept, opened, or compared later with compare_drawings. Attached to an app it is the app's drawing as it stands, changes not saved included. It writes only inside the debug folder, never the drawing's own file, so it is allowed with --read-only. The default name is the drawing's with the time."
        )]
        public DumpResult DumpDrawing(
            [Description(
                "A file name in the debug folder, as before.dxf, or a path inside it; the drawing's name and the time where left out."
            )]
                string path = null
        ) => _session.Run("dump_drawing", false, drawing =>
            {
                string folder = Path.GetFullPath(McpKit.DebugFolder());
                string full = DumpPath(drawing, folder, path);

                if (drawing is RemoteBackend app && app.AppHas(OpenCAD2D.Remote.RemoteOps.SaveCopy))
                {
                    McpOutput.Dump(drawing, full);
                }
                else
                {
                    McpOutput.WithOutputFolder(full, () =>
                    {
                        McpOutput.Dump(drawing, full);
                        return 0;
                    });
                }

                return new DumpResult
                {
                    Path = full,
                    Bytes = new FileInfo(full).Length,
                    Mode = drawing.Mode,
                };
            });

        private static string DumpPath(IDrawingBackend drawing, string folder, string path)
        {
            string full;

            if (string.IsNullOrWhiteSpace(path))
            {
                string name = Path.GetFileNameWithoutExtension(drawing.Name ?? "drawing");
                string safe = new string(
                    name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()
                );
                full = Path.Combine(
                    folder,
                    safe + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".dxf"
                );
            }
            else
            {
                string given = path.Trim();

                if (
                    given.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    || given.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                )
                {
                    throw new ArgumentException("Give a file path, not a folder: " + given + ".");
                }

                if (Path.GetExtension(given).Length == 0)
                {
                    given += ".dxf";
                }
                else if (!string.Equals(Path.GetExtension(given), ".dxf", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("A dump is a DXF file: " + given + " does not end in .dxf.");
                }

                full = Path.GetFullPath(Path.IsPathRooted(given) ? given : Path.Combine(folder, given));
            }

            string longFolder = CadLoadSecurity
                .StripExtendedPrefix(CadRemoteServer.LongPath(folder))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string longFull = CadLoadSecurity.StripExtendedPrefix(CadRemoteServer.LongPath(full));

            if (!longFull.StartsWith(longFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "A dump is written inside the debug folder "
                        + folder
                        + ", and "
                        + full
                        + " is not in it. Use save_as to write a copy elsewhere."
                );
            }

            if (drawing.Path != null)
            {
                CadFileComparison match = CadPaths.CompareFiles(Path.GetFullPath(drawing.Path), full);

                if (match == CadFileComparison.Same)
                {
                    throw new ArgumentException("That is the open drawing's own file: a dump never writes it.");
                }

                if (match == CadFileComparison.Unknown)
                {
                    throw new ArgumentException(
                        "Cannot tell whether " + full + " is the open drawing's own file: give another name."
                    );
                }
            }

            return full;
        }

        [McpServerTool(
            Name = "compare_drawings",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Compares two states of a drawing object by object, by handle: the objects added, the objects removed, and the objects changed with the names of the properties that differ (layer, color, start, end, box, text ...) and how far their box moved. Each of a and b is current (the drawing the tools work on, as it is now) or the path of a DXF or DWG file, a dump_drawing file for one. Lengths are millimetres and compared to 0.001 mm; block pieces are told apart by their place in the block. Two drawings drawn separately share no handles: everything of one is added and removed. Lists are cut at max_rows, the counts are of everything."
        )]
        public DiffResult CompareDrawings(
            [Description(
                "The first state: current, or a file path (a dump: its full path, or its name in the debug folder, with or without .dxf as dump_drawing took it)."
            )]
                string a,
            [Description("The second state: current, or a file path.")] string b = "current",
            [Description("The most rows of each list, 1 to 500.")] int max_rows = DefaultPageSize
        ) => _session.Run("compare_drawings", false, drawing =>
            {
                if (max_rows < 1 || max_rows > MostPageSize)
                {
                    throw new ArgumentException("max_rows is from 1 to " + MostPageSize + ".");
                }

                CadDocument first = Compared(drawing, a, "a", !_session.DryRun);
                CadDocument second = Compared(drawing, b, "b", !_session.DryRun);
                CadDrawingDiffResult diff = CadDrawingDiff.Compare(first, second, Tol);
                bool cut =
                    diff.Added.Count > max_rows || diff.Removed.Count > max_rows || diff.Changed.Count > max_rows;
                return new DiffResult
                {
                    A = a,
                    B = b,
                    Same = diff.IsSame,
                    AddedCount = diff.Added.Count,
                    RemovedCount = diff.Removed.Count,
                    ChangedCount = diff.Changed.Count,
                    Unchanged = diff.Unchanged,
                    Truncated = cut,
                    Added = diff.Added.Take(max_rows).Select(Row).ToList(),
                    Removed = diff.Removed.Take(max_rows).Select(Row).ToList(),
                    Changed = diff.Changed.Take(max_rows).Select(Row).ToList(),
                };
            });

        private static ChangeRow Row(CadDrawingChange change) =>
            new ChangeRow
            {
                Handle = change.Handle,
                Kind = change.Kind,
                Layout = change.Layout,
                Layer = change.Layer,
                Properties = change.Properties.Count == 0 ? null : change.Properties,
                BoxBefore = Rounded(change.BoxBefore),
                BoxAfter = Rounded(change.BoxAfter),
                MovedBy = Rounded(change.MovedBy),
            };

        private static CadDocument Compared(IDrawingBackend drawing, string which, string name, bool allowTempFile)
        {
            if (string.IsNullOrWhiteSpace(which))
            {
                throw new ArgumentException(name + " is current, or the path of a DXF or DWG file.");
            }

            if (string.Equals(which.Trim(), "current", StringComparison.OrdinalIgnoreCase))
            {
                return McpOutput.Current(drawing, allowTempFile);
            }

            string given = which.Trim();

            // A name with no folder is a dump of the debug folder, and one with no extension is the .dxf that dump_drawing
            // adds to it, so the name given to dump_drawing finds its file here.
            string[] names = Path.GetExtension(given).Length == 0 ? new[] { given, given + ".dxf" } : new[] { given };
            string full = null;

            foreach (string candidate in names)
            {
                full =
                    Path.GetFileName(candidate) == candidate
                        ? Path.GetFullPath(Path.Combine(McpKit.DebugFolder(), candidate))
                        : McpKit.FullPath(candidate);

                if (File.Exists(full))
                {
                    return McpKit.Prepared(CadDocument.Open(full));
                }
            }

            throw new ArgumentException(name + " is current, or the path of a file; there is no file " + full + ".");
        }

        /// <summary>Renders the full layout for <c>timings("render")</c> without being narrowed by file-mode zoom views.</summary>
        internal static byte[] RenderForTimings(IDrawingBackend drawing, string space)
        {
            var request = new RenderRequest
            {
                Layout = space,
                Box = null,
                Width = RenderOptions.DefaultWidth,
            };
            return drawing is LocalBackend local
                ? CadOutputJobs.RenderPng(local.Document, RenderOptions.Remote(request))
                : drawing.RenderPng(request);
        }

        [McpServerTool(Name = "timings", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Times a thing the drawing makes slow, in milliseconds, to find which: regen (REGEN of the current space: the display list built again), render (a render_png of the whole layout, with the picture made, nothing returned) or open (reading the drawing's file into a new document in this process). Each run is timed; the first often includes warming up, so ask for 3 or more and read the median. Attached to an app, regen and render are timed in the app itself without the request or the picture crossing the pipe (older apps fall back to timing across the request). Nothing is written or changed."
        )]
        public TimingResult Timings(
            [Description("regen, render or open.")] string what,
            [Description("How many times, 1 to 20.")] int runs = 1,
            [Description(
                "The layout a render is of; model space where left out (the open block while the Block Editor is open)."
            )]
                string layout = null
        ) => _session.Run("timings", false, drawing =>
            {
                string kind = (what ?? string.Empty).Trim().ToLowerInvariant();

                if (runs < 1 || runs > 20)
                {
                    throw new ArgumentException("runs is from 1 to 20.");
                }

                string space = null;
                Action once;
                string note;
                double[] inApp = null;

                switch (kind)
                {
                    case "regen":
                        space = drawing.CurrentLayout;
                        note =
                            "REGEN of " + space + (McpKit.IsApp(drawing) ? ", the request to the app included." : ".");
                        once = drawing is RemoteBackend app
                            ? (Action)(() => app.Document.Regen())
                            : () => ((LocalBackend)drawing).Session.Editor.Regen();
                        break;
                    case "render":
                        space = Layout(drawing, layout);
                        note =
                            "A picture of "
                            + space
                            + " at "
                            + RenderOptions.DefaultWidth
                            + " pixels wide, drawn and encoded"
                            + (McpKit.IsApp(drawing) ? ", the drawing read from the app included." : ".");
                        once = () => RenderForTimings(drawing, space);
                        break;
                    case "open":
                        string file = drawing.Path
                            ?? throw new ArgumentException(
                                "The drawing has no file yet: save it first, there is nothing to open."
                            );
                        note = "Reading " + file + " into a new document in this process.";
                        once = () => CadDocument.Open(file);
                        break;
                    default:
                        throw new ArgumentException("what is regen, render or open.");
                }

                // An app that times it itself does it on its own thread, and the pipe is not in the times.
                if (
                    drawing is RemoteBackend timed
                    && (kind == "regen" || kind == "render")
                    && timed.TryInApp(RemoteOps.Timings, d => d.Timings(kind, space, runs), out inApp)
                )
                {
                    note =
                        kind == "regen"
                            ? "REGEN of " + space + ", in the app; the request to the app is not in the time."
                            : "A picture of "
                                + space
                                + " at "
                                + RenderOptions.DefaultWidth
                                + " pixels wide, drawn and encoded in the app; the request and the picture sent back are not in the time.";
                }

                var times = new double[runs];

                for (int i = 0; i < runs; i++)
                {
                    if (inApp != null)
                    {
                        times[i] = inApp[i];
                        continue;
                    }

                    var watch = Stopwatch.StartNew();
                    once();
                    watch.Stop();
                    times[i] = Math.Round(watch.Elapsed.TotalMilliseconds, 2);
                }

                double[] sorted = times.OrderBy(t => t).ToArray();
                double median = runs % 2 == 1 ? sorted[runs / 2] : (sorted[runs / 2 - 1] + sorted[runs / 2]) / 2.0;
                return new TimingResult
                {
                    What = kind,
                    Mode = drawing.Mode,
                    Layout = kind == "render" ? space : null,
                    Ms = times,
                    MedianMs = Math.Round(median, 2),
                    Entities = kind == "open" ? 0 : CountOf(drawing, space),
                    Note = note,
                };
            });
    }
}
