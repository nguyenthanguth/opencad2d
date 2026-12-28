using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// A drawing file worked on in this process with no app, through the engine itself: the way the Python
    /// <c>open_file</c> works, the commit by <see cref="CadDocument.ApplyEdit"/> and the edits by the <see cref="CadEditor"/> of
    /// a command session, each one undo step.
    /// </summary>
    internal sealed partial class LocalBackend : IDrawingBackend, IDrawingEditing
    {
        // Its handler of the document's Changed is the app's own, not isolated as a plugin's is.
        static LocalBackend() => CadHandlerOwner.Register(typeof(LocalBackend).Assembly);

        private CadCommandSession _session;

        /// <summary>Starts from a document of the engine.</summary>
        public LocalBackend(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            CadRender.Prepare(document);
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Opens a DXF or DWG file.</summary>
        public static LocalBackend Open(string path) => Open(path, false, out _);

        /// <summary>
        /// Opens a DXF or DWG file, a damaged one as what can be read of it where <paramref name="recover"/> is set; the
        /// report is null where it was opened as it is. A recovery tells <paramref name="progress"/> how far it has got and
        /// is given up where <paramref name="stop"/> says so.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for a damaged DWG not asked to be recovered, and where nothing can be.</exception>
        public static LocalBackend Open(
            string path,
            bool recover,
            out DxfRepairReport report,
            IProgress<double> progress = null,
            CancellationToken stop = default
        )
        {
            string full = System.IO.Path.GetFullPath(path);
            report = null;

            try
            {
                return new LocalBackend(CadDocument.Open(full));
            }
            catch (Exception ex)
                when (!(
                        ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is ArgumentException
                        || ex is NotSupportedException
                        || ex is OutOfMemoryException
                    ) && (recover || CadDrawingFile.IsDwg(full))
                )
            {
                if (!recover)
                {
                    throw new ArgumentException(CadRecovery.NotAsked(System.IO.Path.GetFileName(full)), ex);
                }

                CadDocument recovered = CadRecovery.Open(full, progress, stop, out report);

                if (CadRecovery.NothingRecovered(report))
                {
                    throw new ArgumentException("Nothing could be recovered of " + full + ".", ex);
                }

                return new LocalBackend(recovered);
            }
        }

        /// <summary>
        /// Makes a blank drawing with no file, the app's new metric drawing (<see cref="CadTemplate.CreateMetric"/>): AutoCAD
        /// 2013, layer 0 only, MEASUREMENT 1, the styles of acadiso.dwt, Layout1 an A3 sheet in millimetres.
        /// </summary>
        public static LocalBackend New()
        {
            return new LocalBackend(CadDocument.From(CadTemplate.CreateMetric()));
        }

        public string Mode => "file";

        public string Name => Document.Title;

        public string Path =>
            Document.FileName != null && System.IO.Path.IsPathRooted(Document.FileName) ? Document.FileName : null;

        public bool IsModified => Document.IsModified;

        /// <summary>
        /// Gets or sets ISAVEBAK, whether a save keeps the file it replaces as a .bak: 1 as AutoCAD's, one value for every
        /// drawing of the server, as AutoCAD keeps it for the user.
        /// </summary>
        internal StrongBox<bool> SaveBackup { get; set; } = new StrongBox<bool>(true);

        public string CurrentLayout => (Document.CurrentSpace ?? Document.ModelSpace).Name;

        public string CurrentLayer => Document.Database.Clayer;

        public string CurrentDimensionStyle => CadDimStyleEditor.Current(Document.Database);

        public IReadOnlyList<string> Layouts => Spaces().Select(s => s.Name).ToList();

        internal CadCommandSession Session
        {
            get
            {
                if (_session == null)
                {
                    _session = new CadCommandSession(Document) { StepsEmptyCommands = false };
                    _session.Registry.AddVariable(
                        CadSystemVariable
                            .Integer("ISAVEBAK", 0, 1, () => SaveBackup.Value ? 1 : 0, v => SaveBackup.Value = v != 0)
                            .KeptIn(CadVariableStorage.App)
                    );
                }

                return _session;
            }
        }

        private IEnumerable<CadSpace> Spaces() => Document.Spaces.Where(s => !s.IsBlockEditor);

        private CadSpace SpaceNamed(string layout)
        {
            if (string.IsNullOrEmpty(layout) || string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase))
            {
                return Document.ModelSpace;
            }

            return Document.EditorSpaceNamed(layout)
                ?? Spaces().FirstOrDefault(s => string.Equals(s.Name, layout, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("The drawing " + Name + " has no layout named " + layout + ".");
        }

        public IReadOnlyList<EntityRef> Entities(string layout)
        {
            var found = new List<EntityRef>();

            foreach (DxfEntity entity in SpaceNamed(layout).Block)
            {
                if (!entity.IsErased && !string.IsNullOrEmpty(entity.Handle))
                {
                    found.Add(new EntityRef(entity.Handle, entity));
                }
            }

            return found;
        }

        public IReadOnlyList<LayerRow> Layers()
        {
            var rows = new List<LayerRow>();

            foreach (DxfLayerTableRecord layer in Document.Database.LayerTable)
            {
                rows.Add(
                    new LayerRow
                    {
                        Name = layer.Name,
                        Color = layer.ColorIndex,
                        Linetype = layer.LinetypeName,
                        LineWeight = (int)layer.LineWeight,
                        IsOn = !layer.IsOff,
                        IsFrozen = layer.IsFrozen,
                        IsLocked = layer.IsLocked,
                        IsPlottable = layer.IsPlottable,
                        Description = layer.Description,
                    }.AsRead()
                );
            }

            return rows;
        }

        public IReadOnlyList<DxfTextStyleTableRecord> TextStyles() => Document.Database.TextStyleTable.ToList();

        public IReadOnlyList<DxfDimStyleTableRecord> DimensionStyles() => Document.Database.DimStyleTable.ToList();

        private static bool IsListedBlock(DxfBlockTableRecord block) =>
            !block.IsLayout && !block.IsAnonymous && !block.Name.StartsWith("*", StringComparison.Ordinal);

        public IReadOnlyList<DxfBlockTableRecord> Blocks()
        {
            List<DxfBlockTableRecord> list = Document.Database.BlockTable.Where(IsListedBlock).ToList();

            foreach (DxfBlockTableRecord dependent in CadRemoteServer.DependentBlocks(Document))
            {
                if (!Document.Database.BlockTable.Has(dependent.Name))
                {
                    list.Add(dependent);
                }
            }

            return list;
        }

        public BlockSlice BlockPage(string name, int skip, int take)
        {
            if (Document.Database.BlockTable.Has(name))
            {
                DxfBlockTableRecord local = Document.Database.BlockTable[name];
                return IsListedBlock(local) ? BlockSlice.Of(local, skip, take) : null;
            }

            DxfBlockTableRecord dependent = CadRemoteServer.DependentBlock(Document, name, take == 0, out int total);

            if (dependent == null)
            {
                return null;
            }

            if (take == 0)
            {
                return new BlockSlice(
                    dependent,
                    dependent.Where(e => !e.IsErased).OfType<DxfAttributeDefinition>().ToList(),
                    Array.Empty<DxfEntity>(),
                    total
                );
            }

            return BlockSlice.Of(dependent, skip, take);
        }

        public IReadOnlyList<string> Linetypes() => Document.Database.LinetypeTable.Select(l => l.Name).ToList();

        public object Variable(string name) => Session.Editor.GetVariable(name);

        public BoxRows Bounds(string layout)
        {
            CadBoundsTable table = CadSpatial.Bounds(Document, SpaceNamed(layout));
            return new BoxRows(table.Handles, table.Boxes);
        }

        public BoxRows BoundsPage(string layout, int skip, int take)
        {
            CadBoundsTable table = CadSpatial.Bounds(Document, SpaceNamed(layout));
            int first = Math.Min(skip, table.Count);
            int count = Math.Min(take, table.Count - first);
            return new BoxRows(
                table.Handles.Skip(first).Take(count).ToArray(),
                table.Boxes.Skip(4 * first).Take(4 * count).ToArray(),
                table.Count
            );
        }

        public BoxRows BoundsOf(IReadOnlyList<string> handles)
        {
            CadBoundsTable table = CadSpatial.Bounds(Document, handles);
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
            var options = new CadOverlapOptions
            {
                Words = words,
                Over = over,
                Handles = handles,
            };
            CadOverlapTable table = CadSpatial.Overlaps(
                Document,
                SpaceNamed(layout),
                options,
                new Tolerance(tolerance, 1e-5)
            );
            return new OverlapRows(table.Words, table.Others, table.Boxes);
        }

        public MeasureRows Measure(DxfEntity entity) => Measured(CadMeasure.Of(Document, entity));

        public MeasureRows MeasureLeader(
            string style,
            double arrowX,
            double arrowY,
            double landingX,
            double landingY,
            string words,
            double? scale
        ) =>
            Measured(
                CadMeasure.Leader(
                    Document,
                    style,
                    new GeoPoint2(arrowX, arrowY),
                    new GeoPoint2(landingX, landingY),
                    words,
                    scale
                )
            );

        private static MeasureRows Measured(CadMeasurement measured)
        {
            DisplayBox box = measured.Box;
            var frames = new double[5 * measured.Frames.Count];

            for (int i = 0; i < measured.Frames.Count; i++)
            {
                CadFrame frame = measured.Frames[i];
                frames[5 * i] = frame.X;
                frames[5 * i + 1] = frame.Y;
                frames[5 * i + 2] = frame.Width;
                frames[5 * i + 3] = frame.Height;
                frames[5 * i + 4] = frame.Rotation;
            }

            return new MeasureRows(box.IsEmpty ? null : new[] { box.MinX, box.MinY, box.MaxX, box.MaxY }, frames);
        }

        public double[] FreeSpace(
            string layout,
            double[] frame,
            IReadOnlyList<string> kinds,
            double margin,
            double minWidth,
            double minHeight,
            double tolerance
        )
        {
            CadFreeSpace table = CadSpatial.FreeSpace(
                Document,
                SpaceNamed(layout),
                new DisplayBox(frame[0], frame[1], frame[2], frame[3]),
                new CadFreeSpaceOptions
                {
                    Kinds = kinds,
                    Margin = margin,
                    MinWidth = minWidth,
                    MinHeight = minHeight,
                },
                new Tolerance(tolerance, 1e-5)
            );
            return table.Boxes;
        }

        public bool Fits(
            string layout,
            double[] candidate,
            IReadOnlyList<string> kinds,
            double margin,
            double tolerance
        ) =>
            CadSpatial.Fits(
                Document,
                SpaceNamed(layout),
                new CadFrame(candidate[0], candidate[1], candidate[2], candidate[3], candidate[4]),
                new CadFreeSpaceOptions { Kinds = kinds, Margin = margin },
                new Tolerance(tolerance, 1e-5)
            );

        public string DwsStandards(string action, IReadOnlyList<string> files, int problem, string replacement) =>
            CadDwsCheck.ActText(Document, action, files, problem, replacement, Environment.UserName);

        public StandardRows Check(string standard, double modelScale, double tolerance)
        {
            CadStandardResult result = CadStandards.Check(
                Document,
                CadStandard.Parse(standard),
                modelScale,
                new Tolerance(tolerance, 1e-5)
            );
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

        public string ExportJson(string layout) => CadDrawingJson.Write(Document, layout);

        public string ExportGraph(string layout, double tolerance) =>
            CadDrawingGraph.Build(Document, layout, tolerance).ToJson();

        public IReadOnlyList<string> Add(IReadOnlyList<DxfEntity> entities, string layout)
        {
            CadSpace space = SpaceNamed(layout);
            List<DxfEntity> group = BuildBatch(entities, null, out DxfDatabase batch);
            var handles = new List<string>();
            CadEditResult result = Document.ApplyEdit("MCP", Array.Empty<CadEditRecord>(), scope =>
                InsertGroup(scope, batch, space, group, handles)
            );

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }

            return handles;
        }

        /// <summary>Clones entities into a temporary batch database, providing each referenced table record from the drawing (and optionally <paramref name="records"/>).</summary>
        private List<DxfEntity> BuildBatch(
            IReadOnlyList<DxfEntity> entities,
            DxfDatabase records,
            out DxfDatabase batch
        )
        {
            batch = new DxfDatabase("AC1027");
            var group = new List<DxfEntity>();

            foreach (DxfEntity entity in entities)
            {
                DxfEntity copy = entity.Clone();
                ProvideFor(batch, copy, records);

                // The app draws a dimension's picture; the copy only needs a block of its own to be added with.
                if (copy is DxfDimension dimension && dimension.DimBlock == null)
                {
                    var picture = new DxfBlockTableRecord { Name = "*D" };
                    batch.BlockTable.Add(picture);
                    dimension.DimBlock = picture;
                }

                batch.ModelSpace.AppendEntity(copy);
                group.Add(copy);
            }

            return group;
        }

        /// <summary>
        /// Gives the small drawing a record of each name the entity brings that the drawing (or <paramref name="records"/>) has
        /// (its linetype, its text style, its block), so that the copy into the drawing keeps the drawing's own record; refuses a
        /// name neither has.
        /// </summary>
        private void ProvideFor(DxfDatabase batch, DxfEntity entity, DxfDatabase records)
        {
            DxfDatabase database = Document.Database;
            string linetype = entity.Linetype;

            if (
                !string.IsNullOrEmpty(linetype)
                && !string.Equals(linetype, "BYLAYER", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(linetype, "BYBLOCK", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(linetype, "CONTINUOUS", StringComparison.OrdinalIgnoreCase)
            )
            {
                // A linetype of a reference is given to no object; one of the drawing's own with a | (x|zl) is.
                if (
                    database.LinetypeTable.Has(linetype)
                        ? database.LinetypeTable[linetype].IsDependent
                        : !(records != null && records.LinetypeTable.Has(linetype))
                )
                {
                    throw new ArgumentException("The drawing has no linetype " + linetype + ".");
                }

                if (!batch.LinetypeTable.Has(linetype))
                {
                    CadRemoteDocument.AddNamed(batch.LinetypeTable, new DxfLinetypeTableRecord(), linetype);
                }
            }

            string style =
                entity is DxfDBText text ? text.TextStyleName
                : entity is DxfMText mtext ? mtext.TextStyleName
                : null;

            if (!string.IsNullOrEmpty(style) && !string.Equals(style, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                if (!database.TextStyleTable.Has(style) && !(records != null && records.TextStyleTable.Has(style)))
                {
                    throw new ArgumentException(
                        "The drawing has no text style " + style + ": list_text_styles shows the ones it has."
                    );
                }

                if (!batch.TextStyleTable.Has(style))
                {
                    CadRemoteDocument.AddNamed(batch.TextStyleTable, new DxfTextStyleTableRecord(), style);
                }
            }

            if (entity is DxfBlockReference insert)
            {
                if (!database.BlockTable.Has(insert.Name) && !(records != null && records.BlockTable.Has(insert.Name)))
                {
                    throw new ArgumentException(
                        "The drawing has no block " + insert.Name + ": list_blocks shows the ones it has."
                    );
                }

                if (!batch.BlockTable.Has(insert.Name))
                {
                    batch.BlockTable.Add(new DxfBlockTableRecord { Name = insert.Name });
                }

                // Attributes carried by an INSERT are text entities with their own text styles and linetypes.
                foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                {
                    ProvideFor(batch, attribute, records);
                }
            }

            if (entity is DxfDimension dimension)
            {
                string dimStyle = dimension.DimensionStyleName;

                if (
                    !string.IsNullOrEmpty(dimStyle)
                    && !string.Equals(dimStyle, "Standard", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (
                        !database.DimStyleTable.Has(dimStyle)
                        && !(records != null && records.DimStyleTable.Has(dimStyle))
                    )
                    {
                        throw new ArgumentException(
                            "The drawing has no dimension style "
                                + dimStyle
                                + ": list_dimension_styles shows the ones it has."
                        );
                    }

                    if (!batch.DimStyleTable.Has(dimStyle))
                    {
                        CadRemoteDocument.AddNamed(batch.DimStyleTable, new DxfDimStyleTableRecord(), dimStyle);
                    }
                }
            }
        }

        private void InsertGroup(
            CadEditScope scope,
            DxfDatabase batch,
            CadSpace space,
            List<DxfEntity> group,
            List<string> handles
        )
        {
            // A layer the drawing lacks is made by the copy; the layer box and the Layer manager are told.
            List<string> missing = group
                .Select(e => e.Layer)
                .Where(l => !string.IsNullOrEmpty(l) && !Document.Database.LayerTable.Has(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(l => l, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l, StringComparer.Ordinal)
                .ToList();
            IReadOnlyList<DxfEntity> copies = batch.WblockCloneObjects(group, space.Block);

            foreach (DxfEntity copy in copies)
            {
                if (string.IsNullOrEmpty(copy.Handle) || copy.IsErased)
                {
                    throw new InvalidOperationException("The drawing did not take an object.");
                }

                // A dimension made in code comes with a picture that is empty: the engine draws it, as DIM would.
                if (copy is DxfDimension dimension && !dimension.DimBlock.Any(e => !e.IsErased))
                {
                    CadDimensionPicture.Redraw(dimension);
                }

                scope.Added(space, copy);
                CadCommands.RealignAdded(scope.Document, copy);
                handles.Add(copy.Handle);
            }

            foreach (string layer in missing)
            {
                scope.Record(new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer", null, layer));
            }
        }

        public void AddLayer(LayerRow layer) =>
            Group(() =>
            {
                Check(CadLayerEditor.Add(Document, layer.Name));
                Check(CadLayerEditor.SetLinetype(Document, layer.Name, layer.Linetype));
                Check(CadLayerEditor.SetLineWeight(Document, layer.Name, (DxfLineWeight)layer.LineWeight));
                Check(CadLayerEditor.SetColor(Document, layer.Name, layer.Color));

                if (!layer.IsOn)
                {
                    Check(CadLayerEditor.SetOn(Document, layer.Name, false));
                }

                if (layer.IsFrozen)
                {
                    Check(CadLayerEditor.SetFrozen(Document, layer.Name, true));
                }

                if (layer.IsLocked)
                {
                    Check(CadLayerEditor.SetLocked(Document, layer.Name, true));
                }

                if (!layer.IsPlottable)
                {
                    Check(CadLayerEditor.SetPlottable(Document, layer.Name, false));
                }
            });

        private static void Check(CadEditResult result)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }
        }

        private List<DxfEntity> Found(IReadOnlyList<string> handles)
        {
            var entities = new List<DxfEntity>();

            foreach (string handle in handles)
            {
                DxfEntity entity = Document.FindEntity(handle);

                if (entity == null || entity.IsErased)
                {
                    throw new ArgumentException("The drawing " + Name + " has no object " + handle + ".");
                }

                entities.Add(entity);
            }

            return entities;
        }

        public void Move(IReadOnlyList<string> handles, double dx, double dy) =>
            Session.Editor.Move(Found(handles), new GeoVector2(dx, dy));

        public IReadOnlyList<string> Copy(IReadOnlyList<string> handles, IReadOnlyList<GeoVector2> displacements)
        {
            var made = new List<string>();

            // One undo step, however many displacements; a refusal takes the copies made before it back.
            Group(() =>
            {
                foreach (GeoVector2 displacement in displacements)
                {
                    made.AddRange(Session.Editor.Copy(Found(handles), displacement).Select(e => e.Handle));
                }
            });
            return made;
        }

        public void Rotate(IReadOnlyList<string> handles, double x, double y, double radians) =>
            Session.Editor.Rotate(Found(handles), new GeoPoint2(x, y), radians);

        public void Scale(IReadOnlyList<string> handles, double x, double y, double factor) =>
            Session.Editor.Scale(Found(handles), new GeoPoint2(x, y), factor);

        public void Erase(IReadOnlyList<string> handles) => Session.Editor.Erase(Found(handles));

        public void SetProperties(IReadOnlyList<string> handles, string layer, int? color, string linetype)
        {
            Found(handles);
            Group(() =>
            {
                // Layer runs last so moving onto a locked layer does not block color or linetype in the same call.
                Set(handles, "Color", color.HasValue ? ColorText(color.Value) : null);
                Set(handles, "Linetype", linetype);
                Set(handles, "Layer", layer);
            });
        }

        internal static string ColorText(int index) =>
            index == 256 ? "ByLayer"
            : index == 0 ? "ByBlock"
            : index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private void Set(IReadOnlyList<string> handles, string label, string value)
        {
            if (value == null)
            {
                return;
            }

            CadEditResult result = CadPropertyEditor.Set(Document, handles.ToList(), label, value);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }
        }

        public bool Undo()
        {
            CadUndoStep step = Document.NextUndo;

            // As U: nothing from before a group still open is taken back.
            bool undone = !Document.IsAtUndoGroupStart && Document.Undo();

            if (undone)
            {
                McpViews.ApplyUndo(Document, step, Document.NextUndo);
            }

            return undone;
        }

        public string Save(string path)
        {
            Document.ThrowIfDryRun();
            string target = path;

            if (string.IsNullOrEmpty(target))
            {
                target = Path ?? throw new ArgumentException("The drawing has no file yet: give save a path.");
                ThrowIfReadOnly();
                Document.SavingInGroup(() => Document.Save(SaveBackup.Value));
                return target;
            }

            target = System.IO.Path.GetFullPath(target);
            RefuseOverRecovered(target);

            if (Path != null && CadPaths.CompareFiles(Path, target) == CadFileComparison.Same)
            {
                ThrowIfReadOnly();
            }

            Document.SavingInGroup(() => Document.SaveAs(target, null, SaveBackup.Value));
            return target;
        }

        /// <summary>Refuses to write the damaged file the drawing was recovered from.</summary>
        /// <exception cref="ArgumentException">Thrown when <paramref name="target"/> is that file.</exception>
        internal void RefuseOverRecovered(string target)
        {
            string why = CadRecovery.RefusalToWriteOver(Document, target);

            if (why != null)
            {
                throw new ArgumentException(why);
            }
        }

        public byte[] RenderPng(RenderRequest request)
        {
            request.Box = request.Box ?? McpViews.Get(Document, request.Layout);
            return CadOutputJobs.RenderPng(Document, RenderOptions.Remote(request));
        }

        private static Dictionary<object, string> SnapshotLayouts(CadDocument document) =>
            document.Spaces.Where(s => !s.IsBlockEditor && s.Block != null).ToDictionary(McpViews.SheetOf, s => s.Name);

        /// <summary>
        /// Gets or sets whether a plan is running its steps on this drawing: a <c>run_command</c> then may not start a command that
        /// steps through the history or writes or replaces the file, wherever in its text the command stands.
        /// </summary>
        internal bool InPlan { get; set; }

        /// <summary>
        /// Gets or sets whether the plan goes on after a failed step (<c>stop_on_error</c> false): a step that uses <see cref="Group"/>
        /// then takes a savepoint, a save of the drawing as the undo list keeps one (the blocks of the drawing as it was read are packed
        /// once and shared, only the records edited since are packed again), so that a failure takes back that step's edits alone. A
        /// plan that stops at the first failure takes the whole plan back, and pays for none.
        /// </summary>
        internal bool StepSavepoints { get; set; }

        public string RunCommand(string text)
        {
            CadCommandSession session = Session;
            int mark = session.History.Count;
            Dictionary<object, string> currentLayouts = SnapshotLayouts(Document);
            Dictionary<string, double[]> currentViews = McpViews.Capture(Document);
            CadUndoStep lastStep = Document.NextUndo;
            CadUndoStep lastRedo = Document.NextRedo;

            void SyncViews()
            {
                if (Document.IsInGroup)
                {
                    return;
                }

                CadUndoStep now = Document.NextUndo;

                if (ReferenceEquals(now, lastStep))
                {
                    return;
                }

                McpViews.SyncLayouts(Document, currentLayouts);
                Dictionary<string, double[]> afterViews = McpViews.Capture(Document);

                if (now != null && !Document.CanRedo)
                {
                    McpViews.RecordStep(now, currentViews, afterViews, lastStep);
                }

                lastStep = now;
                lastRedo = Document.NextRedo;
                currentLayouts = SnapshotLayouts(Document);
                currentViews = afterViews;
            }

            void OnDocumentChanged(object sender, CadDocumentChangedEventArgs e)
            {
                if (Document.IsInGroup)
                {
                    return;
                }

                if (e.Kind == CadChangeKind.Undo)
                {
                    McpViews.ApplyUndo(Document, lastStep, Document.NextUndo);
                    lastStep = Document.NextUndo;
                    lastRedo = Document.NextRedo;
                    currentLayouts = SnapshotLayouts(Document);
                    currentViews = McpViews.Capture(Document);
                    return;
                }

                if (e.Kind == CadChangeKind.Redo)
                {
                    McpViews.ApplyRedo(Document, lastRedo, Document.NextUndo);
                    lastStep = Document.NextUndo;
                    lastRedo = Document.NextRedo;
                    currentLayouts = SnapshotLayouts(Document);
                    currentViews = McpViews.Capture(Document);
                    return;
                }

                if (e.Kind == CadChangeKind.Edit)
                {
                    SyncViews();
                }
            }

            void OnPromptChanged(object sender, EventArgs e) => SyncViews();

            session.PromptChanged += OnPromptChanged;
            Document.Changed += OnDocumentChanged;
            Func<string, string> wasRefusing = session.RefuseCommandStart;
            session.LastStartRefusal = null;

            if (InPlan)
            {
                session.RefuseCommandStart = PlanRunner.RefusedStart;
            }

            // As the app takes it: a line a time, the empty one a text ends with dropped, an empty line before it Enter.
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int count = lines[lines.Length - 1].Length == 0 ? lines.Length - 1 : lines.Length;
            string waiting = null;

            try
            {
                if (Document.IsDryRun)
                {
                    Document.LastDryRunRefusal = null;
                }

                foreach (string line in lines.Take(count))
                {
                    // The words one at a time, but a prompt that takes spaces (TEXT, -TEXT, -MTEXT, an attribute value) takes the rest of the line whole.
                    session.FeedLine(line);
                    SyncViews();

                    if (session.LastStartRefusal != null)
                    {
                        if (session.IsRunning)
                        {
                            session.EndCommands(CadEndReason.Cancel);
                        }

                        throw new InvalidOperationException(session.LastStartRefusal);
                    }

                    if (Document.IsDryRun && Document.LastDryRunRefusal != null)
                    {
                        string refused = Document.LastDryRunRefusal;

                        if (session.IsRunning)
                        {
                            session.EndCommands(CadEndReason.Cancel);
                        }

                        throw new InvalidOperationException(refused);
                    }
                }

                if (session.IsRunning)
                {
                    waiting = session.PromptText;
                    session.EndCommands(CadEndReason.Cancel);
                }

                if (Document.IsDryRun && Document.LastDryRunRefusal != null)
                {
                    throw new InvalidOperationException(Document.LastDryRunRefusal);
                }
            }
            finally
            {
                session.PromptChanged -= OnPromptChanged;
                Document.Changed -= OnDocumentChanged;
                session.RefuseCommandStart = wasRefusing;

                if (Document.IsInGroup)
                {
                    McpViews.SyncLayouts(Document, currentLayouts);
                }
                else
                {
                    SyncViews();
                    McpViews.SyncLayouts(Document, currentLayouts);
                }
            }

            var output = new List<string>();

            for (int i = mark; i < session.History.Count; i++)
            {
                output.Add(session.History[i]);
            }

            if (waiting != null)
            {
                output.Add("(The command was still asking \"" + waiting + "\" and was cancelled.)");
            }

            return string.Join("\n", output);
        }
    }
}
