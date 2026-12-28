using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// A drawing of a running OpenCAD2D worked on through its Remote API, the way a Python script outside the app does
    /// (<c>_remote.py</c>): the app does the work and keeps its own undo steps, and what is drawn is what its window shows.
    /// </summary>
    internal sealed partial class RemoteBackend : IDrawingBackend, IDrawingEditing
    {
        /// <summary>How long run_command waits for a command to end, in seconds, before it says the command is still waiting.</summary>
        private const int CommandSeconds = 10;

        /// <summary>Starts from a drawing of an app the session's connection is made to.</summary>
        public RemoteBackend(CadRemoteDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Shallow = document.AppAnnounces("objectsShallow");
            Document.ShallowAnswers = Shallow;
            IgnoresSelection = document.AppAnnounces("ignoreSelection");
            UndoesInApp = document.AppAnnounces(RemoteOps.Undo);
            RedoesInApp = document.AppAnnounces(RemoteOps.Redo);
            GroupsInApp = document.AppAnnounces(RemoteOps.UndoGroup);
            OffsetsInApp = document.AppAnnounces("offsetThrough");
        }

        /// <summary>Gets the drawing of the app.</summary>
        public CadRemoteDocument Document { get; }

        /// <summary>
        /// Gets whether the app starts a typed command with none of the user's selection implied (<c>ignoreSelection</c>). An app of
        /// an older version takes the selection as the command's objects, so a tool that types a command which takes it is refused
        /// while something is selected.
        /// </summary>
        private bool IgnoresSelection { get; }

        /// <summary>
        /// Gets whether the app takes steps back (<c>undo</c>), puts them forward again (<c>redo</c>), groups them (<c>undoGroup</c>)
        /// and offsets through a point or with the source erased (<c>offsetThrough</c>) through its own operations, which write
        /// nothing on the command line. An app of an older version has none of them, and the tools type U, REDO, UNDO BEgin and End
        /// and OFFSET as the earlier versions did.
        /// </summary>
        private bool UndoesInApp { get; }

        /// <summary>Gets whether the app puts steps forward again by its own operation (see <see cref="UndoesInApp"/>).</summary>
        private bool RedoesInApp { get; }

        /// <summary>Gets whether the app groups steps by its own operation (see <see cref="UndoesInApp"/>).</summary>
        internal bool GroupsInApp { get; }

        /// <summary>Gets whether the app offsets by its own operation (see <see cref="UndoesInApp"/>).</summary>
        private bool OffsetsInApp { get; }

        /// <summary>
        /// Gets whether the app reads objects with the blocks they place left out (<c>objectsShallow</c>): then the answer of an INSERT
        /// does not grow with its block, and a viewport comes with no copy of the whole database. An app of an older version does not,
        /// and the paths the earlier versions took are used with it. A block is read a page at a time where the app announces
        /// <c>block</c>, which <see cref="BlockPage"/> asks for itself.
        /// </summary>
        private bool Shallow { get; }

        /// <summary>
        /// Reads from an app that does not announce the feature that bounds the read, as the earlier versions did; where the app
        /// fails for the size of what it was asked to send, the sentence that says to update it is added.
        /// </summary>
        private static T OldApp<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (CadRemoteException ex)
                when (ex.Message.IndexOf("memory", StringComparison.OrdinalIgnoreCase) >= 0
                    || ex.Message.IndexOf("channel takes", StringComparison.OrdinalIgnoreCase) >= 0
                )
            {
                throw new CadRemoteException(ex.Message + " " + McpSession.UpdateHint, ex);
            }
        }

        public string Mode => "app";

        public string Name => Document.Name;

        public string Path => string.IsNullOrEmpty(Document.Path) ? null : Document.Path;

        public bool IsModified => Document.IsModified;

        public string ReadOnlyReason => Document.IsReadOnly ? Document.ReadOnlyReason : null;

        public IReadOnlyList<string> ReadLosses => Document.ReadLosses;

        public string CurrentLayout => Document.CurrentLayout;

        public string CurrentLayer => Document.CurrentLayer;

        public string CurrentDimensionStyle => Document.CurrentDimensionStyle;

        public IReadOnlyList<string> Layouts => Document.Layouts;

        private static string Layout(string layout) => string.IsNullOrEmpty(layout) ? "Model" : layout;

        public IReadOnlyList<EntityRef> Entities(string layout)
        {
            return EntitiesOf(layout);
        }

        private List<EntityRef> EntitiesOf(string layout)
        {
            var found = new List<EntityRef>();

            foreach (DxfEntity entity in Document.GetObjects(new CadObjectFilter { Layout = Layout(layout) }))
            {
                string handle = Document.HandleOf(entity);

                if (handle != null)
                {
                    found.Add(new EntityRef(handle, entity));
                }
            }

            // A query of the app cannot carry a viewport, which only a layout has: the handles of the layout, in the order it draws
            // them, name the ones that are missing, and they are read from a copy of the app's database.
            if (!string.Equals(Layout(layout), "Model", StringComparison.OrdinalIgnoreCase))
            {
                IReadOnlyList<string> order = Document.Make("handles", new CadMakeArgs().Set("layout", layout).Values);
                var have = new HashSet<string>(found.Select(f => f.Handle), StringComparer.OrdinalIgnoreCase);

                if (order.Any(h => !have.Contains(h)))
                {
                    Dictionary<string, DxfEntity> viewports = ViewportsOf(order.Where(h => !have.Contains(h)));
                    var byHandle = found.ToDictionary(f => f.Handle, StringComparer.OrdinalIgnoreCase);
                    var all = new List<EntityRef>();

                    foreach (string handle in order)
                    {
                        if (byHandle.TryGetValue(handle, out EntityRef known))
                        {
                            all.Add(known);
                        }
                        else if (viewports.TryGetValue(handle, out DxfEntity viewport))
                        {
                            all.Add(new EntityRef(handle, viewport));
                        }
                    }

                    var ordered = new HashSet<string>(order, StringComparer.OrdinalIgnoreCase);
                    all.AddRange(found.Where(f => !ordered.Contains(f.Handle)));
                    return all;
                }
            }

            return found;
        }

        /// <summary>The viewports among some handles, as entities: read by their handles from an app that gives them, else out of a copy of the app's database (the app's queries do not carry them).</summary>
        private Dictionary<string, DxfEntity> ViewportsOf(IEnumerable<string> handles)
        {
            var viewports = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            if (Shallow)
            {
                foreach (DxfViewport viewport in Document.GetObjectsByHandle(handles).OfType<DxfViewport>())
                {
                    string handle = Document.HandleOf(viewport);

                    if (handle != null)
                    {
                        viewports[handle] = viewport;
                    }
                }

                return viewports;
            }

            CadDocument copy = OldApp(() => CadDocument.From(Document.GetDatabase(), Name));

            foreach (string handle in handles)
            {
                if (copy.FindEntity(handle) is DxfViewport viewport && !viewport.IsErased)
                {
                    viewports[handle] = viewport;
                }
            }

            return viewports;
        }

        public IReadOnlyList<LayerRow> Layers() =>
            Document
                .Layers.Select(l =>
                    new LayerRow
                    {
                        Name = l.Name,
                        Color = l.Color.ColorIndex,
                        Linetype = l.Linetype,
                        LineWeight = (int)l.LineWeight,
                        IsOn = l.IsOn,
                        IsFrozen = l.IsFrozen,
                        IsLocked = l.IsLocked,
                        IsPlottable = l.IsPlottable,
                        Description = l.Description,
                    }.AsRead()
                )
                .ToList();

        public IReadOnlyList<DxfTextStyleTableRecord> TextStyles() => Document.TextStyles;

        public IReadOnlyList<DxfDimStyleTableRecord> DimensionStyles() => Document.DimensionStyles;

        public IReadOnlyList<DxfBlockTableRecord> Blocks() => OldApp(() => Document.Blocks);

        public BlockSlice BlockPage(string name, int skip, int take)
        {
            if (!Document.AppAnnounces("block"))
            {
                DxfBlockTableRecord whole = Blocks()
                    .FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
                return whole == null ? null : BlockSlice.Of(whole, skip, take);
            }

            // A dynamic block comes whole with the first page of a read only, so that reading a block in pages does not carry the
            // whole of it with each.
            CadRemoteBlockPage page = Document.GetBlock(name, skip, take, take > 0 && skip == 0);

            if (page == null)
            {
                return null;
            }

            List<DxfEntity> parts = page.Block.Where(e => !e.IsErased).ToList();
            return new BlockSlice(
                page.Block,
                parts.OfType<DxfAttributeDefinition>().ToList(),
                parts.Where(e => !(e is DxfAttributeDefinition)).ToList(),
                page.Total,
                page.Dynamic
            );
        }

        public IReadOnlyList<string> Linetypes() => Document.Linetypes;

        public object Variable(string name) => Document.GetVariable(name);

        public BoxRows Bounds(string layout)
        {
            CadRemoteBounds table = Document.GetBounds(Layout(layout));
            return new BoxRows(table.Handles, table.Boxes);
        }

        public BoxRows BoundsPage(string layout, int skip, int take)
        {
            CadRemoteBounds table = Document.GetBounds(Layout(layout), skip, take);
            return new BoxRows(table.Handles, table.Boxes, table.Total);
        }

        public BoxRows BoundsOf(IReadOnlyList<string> handles)
        {
            CadRemoteBounds table = Document.GetBoundsOf(handles);
            return new BoxRows(table.Handles, table.Boxes);
        }

        public OverlapRows Overlaps(
            string layout,
            IReadOnlyList<string> words,
            IReadOnlyList<string> over,
            IReadOnlyList<string> handles,
            double tolerance
        )
        {
            CadRemoteOverlaps table = Document.GetOverlaps(Layout(layout), words, over, handles, tolerance);
            return new OverlapRows(table.Words, table.Others, table.Boxes);
        }

        public MeasureRows Measure(DxfEntity entity) => Measured(Document.Measure(entity));

        public MeasureRows MeasureLeader(
            string style,
            double arrowX,
            double arrowY,
            double landingX,
            double landingY,
            string words,
            double? scale
        ) => Measured(Document.MeasureLeader(style, arrowX, arrowY, landingX, landingY, words, scale));

        private static MeasureRows Measured(CadRemoteMeasurement measured) =>
            new MeasureRows(measured.Box.Length == 0 ? null : measured.Box, measured.Frames);

        public double[] FreeSpace(
            string layout,
            double[] frame,
            IReadOnlyList<string> kinds,
            double margin,
            double minWidth,
            double minHeight,
            double tolerance
        ) =>
            Document
                .GetFreeSpace(
                    Layout(layout),
                    frame[0],
                    frame[1],
                    frame[2],
                    frame[3],
                    kinds,
                    margin,
                    minWidth,
                    minHeight,
                    tolerance
                )
                .Boxes;

        public bool Fits(
            string layout,
            double[] candidate,
            IReadOnlyList<string> kinds,
            double margin,
            double tolerance
        ) =>
            Document.Fits(
                Layout(layout),
                candidate[0],
                candidate[1],
                candidate[2],
                candidate[3],
                candidate[4],
                kinds,
                margin,
                tolerance
            );

        public string DwsStandards(string action, IReadOnlyList<string> files, int problem, string replacement) =>
            Document.DwsStandards(action, files, problem, replacement);

        public StandardRows Check(string standard, double modelScale, double tolerance)
        {
            CadRemoteStandardResult result = Document.CheckStandard(standard, modelScale, tolerance);
            return new StandardRows(
                result.Name,
                result.Total,
                result
                    .Rules.Select(r => new RuleScoreInfo
                    {
                        Rule = r.Rule,
                        Score = r.Score,
                        Subjects = r.Subjects,
                        Offenders = r.Offenders,
                        Weight = r.Weight,
                    })
                    .ToList(),
                result
                    .Violations.Select(v => new ViolationInfo
                    {
                        Rule = v.Rule,
                        Handle = v.Handle,
                        Other = v.Other,
                        Space = v.Space,
                        Through = v.Through,
                        Box = v.Box,
                        Measured = v.Measured,
                        Allowed = v.Allowed,
                        Value = double.IsNaN(v.Value) ? (double?)null : v.Value,
                        Limit = double.IsNaN(v.Limit) ? (double?)null : v.Limit,
                    })
                    .ToList()
            );
        }

        public string ExportJson(string layout) => Document.ExportJson(layout);

        public string ExportGraph(string layout, double tolerance) => Document.ExportGraph(layout, tolerance);

        private IReadOnlyList<string> CommitQueued(Action queue)
        {
            try
            {
                queue();
                return Document.CommitChanges();
            }
            catch
            {
                Document.DiscardPending();
                throw;
            }
        }

        public IReadOnlyList<string> Add(IReadOnlyList<DxfEntity> entities, string layout) =>
            CommitQueued(() =>
            {
                foreach (DxfEntity entity in entities)
                {
                    Document.Insert(entity, string.IsNullOrEmpty(layout) ? null : layout);
                }
            });

        public void AddLayer(LayerRow layer) =>
            CommitQueued(() =>
                Document.AddLayer(
                    new CadRemoteLayer(layer.Name)
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)layer.Color),
                        Linetype = layer.Linetype,
                        LineWeight = (DxfLineWeight)layer.LineWeight,
                        IsOn = layer.IsOn,
                        IsFrozen = layer.IsFrozen,
                        IsLocked = layer.IsLocked,
                        IsPlottable = layer.IsPlottable,
                    }
                )
            );

        /// <summary>The objects of some handles read from an app that gives them with their blocks left out, by the handle the drawing has them under; a handle with no object has no entry.</summary>
        private Dictionary<string, DxfEntity> ReadShallow(IReadOnlyList<string> handles)
        {
            var read = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in Document.GetObjectsByHandle(handles))
            {
                string handle = Document.HandleOf(entity);

                if (handle != null && !read.ContainsKey(handle))
                {
                    read[handle] = entity;
                }
            }

            return read;
        }

        private List<DxfEntity> FoundOnOldApp(IReadOnlyList<string> handles)
        {
            var found = new List<DxfEntity>(handles.Count);

            foreach (string handle in handles)
            {
                DxfEntity entity = OldApp(() => Document.GetObject(handle));
                found.Add(
                    entity ?? throw new ArgumentException("The drawing " + Name + " has no object " + handle + ".")
                );
            }

            return found;
        }

        // From the handles alone on a current app: nothing is read first or packed back, so large transforms stay one small commit.
        // Older apps without objectsShallow keep the client-side GetObject lookup so objects the older app omits (viewports) are still refused.
        public void Move(IReadOnlyList<string> handles, double dx, double dy)
        {
            var delta = new GeoVector2(dx, dy);

            if (Shallow)
            {
                Document.MoveHandles(handles, delta);
            }
            else
            {
                Document.Move(FoundOnOldApp(handles), delta);
            }
        }

        // From the handles alone: nothing is read first, so a viewport, which the app does not hand out, is copied too.
        public IReadOnlyList<string> Copy(IReadOnlyList<string> handles, IReadOnlyList<GeoVector2> displacements) =>
            Document.CopyHandles(handles, displacements);

        public void Rotate(IReadOnlyList<string> handles, double x, double y, double radians)
        {
            var origin = new GeoPoint2(x, y);

            if (Shallow)
            {
                Document.RotateHandles(handles, origin, radians);
            }
            else
            {
                Document.Rotate(FoundOnOldApp(handles), origin, radians);
            }
        }

        public void Scale(IReadOnlyList<string> handles, double x, double y, double factor)
        {
            var origin = new GeoPoint2(x, y);

            if (Shallow)
            {
                Document.ScaleHandles(handles, origin, factor);
            }
            else
            {
                Document.Scale(FoundOnOldApp(handles), origin, factor);
            }
        }

        public void Erase(IReadOnlyList<string> handles)
        {
            if (Document.AppAnnounces("refuseLockedDelete"))
            {
                CommitQueued(() =>
                {
                    foreach (string handle in handles)
                    {
                        Document.DeleteUnlocked(handle);
                    }
                });
                return;
            }

            var locked = new HashSet<string>(
                Document.Layers.Where(l => l.IsLocked).Select(l => l.Name),
                StringComparer.OrdinalIgnoreCase
            );

            if (locked.Count > 0)
            {
                var byHandle = new Dictionary<string, EntityRef>(StringComparer.OrdinalIgnoreCase);

                foreach (EntityRef item in Objects(handles))
                {
                    if (!byHandle.ContainsKey(item.Handle))
                    {
                        byHandle[item.Handle] = item;
                    }
                }

                foreach (string handle in handles)
                {
                    if (!byHandle.TryGetValue(Document.HandleOfTicket(handle), out EntityRef item))
                    {
                        throw new ArgumentException("The drawing " + Name + " has no object " + handle + ".");
                    }

                    if (!string.IsNullOrEmpty(item.Entity.Layer) && locked.Contains(item.Entity.Layer))
                    {
                        throw new InvalidOperationException(
                            "The object " + item.Handle + " is on the locked layer " + item.Entity.Layer + "."
                        );
                    }
                }
            }

            CommitQueued(() =>
            {
                foreach (string handle in handles)
                {
                    Document.Delete(handle);
                }
            });
        }

        public void SetProperties(IReadOnlyList<string> handles, string layer, int? color, string linetype)
        {
            var rows = new List<string[]>();

            if (layer != null)
            {
                rows.Add(new[] { "Layer", layer.Trim() });
            }

            if (color.HasValue)
            {
                rows.Add(new[] { "Color", LocalBackend.ColorText(color.Value) });
            }

            if (linetype != null)
            {
                rows.Add(new[] { "Linetype", linetype.Trim() });
            }

            if (rows.Count == 0)
            {
                return;
            }

            Make("set_rows", new CadMakeArgs().Set("handles", handles.ToArray()).Set("rows", rows.ToArray()));
        }

        public bool Undo()
        {
            // The app answers a command of the user that runs by itself, in the words of RefuseWhileRunning.
            if (UndoesInApp)
            {
                return Document.Undo().Done;
            }

            RefuseWhileRunning("Nothing was undone.");
            CadRemoteTyped sent = Document.TypeScript("U\n", false);
            ThrowIfFailed(sent.Output, "undo");
            return sent.Completed && TookBack(sent.Output, "Everything has been undone", "Nothing to undo");
        }

        /// <summary>
        /// Refuses with the app's own words where U or REDO failed in the app: an app short of memory writes
        /// <c>*Error* Exception of type 'System.OutOfMemoryException' was thrown.</c> on the command line, which is no step taken.
        /// </summary>
        /// <param name="output">What the command line wrote.</param>
        /// <param name="what"><c>undo</c> or <c>redo</c>.</param>
        /// <exception cref="InvalidOperationException">Thrown when a line is an error of the app.</exception>
        internal static void ThrowIfFailed(IReadOnlyList<string> output, string what)
        {
            string error = output.FirstOrDefault(l => l.TrimStart().StartsWith("*Error*", StringComparison.Ordinal));

            if (error != null)
            {
                throw new InvalidOperationException("The app could not " + what + ": " + error.Trim());
            }
        }

        /// <summary>
        /// Whether what the command line wrote after U or REDO says a step was taken: a line that is not the command's echo and not
        /// a sentence that says there was none (<paramref name="none"/>: U says "Everything has been undone" as it takes the last
        /// step, and "Nothing to undo" when it has none left), nor the line that says the command is turned off (UNDO Control None:
        /// "U command disabled", "REDO command disabled").
        /// </summary>
        private static bool TookBack(IReadOnlyList<string> output, params string[] none) =>
            output.Any(l =>
            {
                string line = l.Trim();
                return line.Length > 0
                    && !line.StartsWith("Command:", StringComparison.OrdinalIgnoreCase)
                    && !none.Any(n => line.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    && line.IndexOf("command disabled", StringComparison.OrdinalIgnoreCase) < 0;
            });

        public string Save(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                Document.Save();
            }
            else
            {
                Document.SaveAs(System.IO.Path.GetFullPath(path));
            }

            return Document.Path;
        }

        public byte[] RenderPng(RenderRequest request)
        {
            // The app draws its own drawing as it stands (changes not saved included) from the display it has; the app's file is
            // never written and the drawing does not cross the pipe.
            if (
                TryInApp(
                    request.PlotPreview || request.PlotStyle != null
                        ? new[] { RemoteOps.RenderPng, "plotStyle" }
                        : new[] { RemoteOps.RenderPng },
                    document => document.RenderPng(RenderOptions.Remote(request)),
                    out byte[] png
                )
            )
            {
                return png;
            }

            // An app that cannot: its drawing is read into a document of this process and drawn here.
            LocalBackend local = new LocalBackend(CadDocument.FromSnapshot(ReadDatabase(), Name, Path));
            return local.RenderPng(request);
        }

        public string RunCommand(string text)
        {
            CadRemoteCommandResult result = Document.SendCommand(text, TimeSpan.FromSeconds(CommandSeconds));
            string output = string.Join("\n", result.Output);
            return result.Completed
                ? output
                : output
                    + "\n(The command is still waiting for an answer in the app: answer it with another run_command, or press Esc in the app.)";
        }

        /// <summary>
        /// Types a fixed text of the tool's own, as <see cref="RunCommand"/> does, but strictly: the app refuses it where a command is
        /// running by the time it types the first line, and types none once the command has ended.
        /// </summary>
        public string RunFixed(string text)
        {
            CadRemoteTyped sent = Document.TypeScript(text + "\n", false);
            string output = string.Join("\n", sent.Output);
            return sent.Completed ? output : output + "\n(The command is still waiting for an answer in the app.)";
        }

        /// <summary>A call of the drawing's app, watched for its progress and its cancel (<see cref="CadApplication.Watched{T}"/>).</summary>
        public T Watched<T>(Func<T> call, IProgress<double> progress, CancellationToken stop) =>
            Document.Application.Watched(call, progress, stop);

        public void Dispose() { }
    }
}
