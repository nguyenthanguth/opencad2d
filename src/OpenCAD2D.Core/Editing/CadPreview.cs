using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What a prompt draws under the cursor while it waits, as AutoCAD 2021 drags the object a command is about to make: the
    /// entities the command would make were a point picked at the cursor the answer, made by the same code that makes them
    /// when it is, and the copies of objects it would move, each under a transformation. RECTANG asking its other corner, the
    /// cursor at (30, 20) from a first corner at the origin, previews the closed polyline 30 by 20 it makes when (30, 20) is
    /// picked.
    /// </summary>
    public sealed class CadPreview
    {
        private static readonly IReadOnlyList<DisplayItem2> NoItems = Array.Empty<DisplayItem2>();
        private static readonly IReadOnlyList<Affine2> NoMoves = Array.Empty<Affine2>();

        // A tolerance of nought: the same cursor to the bit draws the copy made for it.
        private static readonly Tolerance Exactly = new Tolerance(0.0, 0.0);

        private readonly CadCommandSession _session;
        private readonly Func<CadInput, IEnumerable<DxfEntity>> _make;
        private readonly Func<CadInput, IReadOnlyList<Affine2>> _moves;
        private Func<CadInput, IReadOnlyList<DisplayItem2>> _drawn;
        private Action _forget;
        private bool _fades;
        private bool _swaps;
        private bool _result;

        // A tool's jig may change the drawing while it draws: what it was given for is read again after it.
        private bool _jig;

        // What Items and Moves last gave, and what they were given for (StateAt).
        private IReadOnlyList<DisplayItem2> _items;
        private object _itemsAt;
        private CadHatchSettings _hatchedBy;
        private IReadOnlyList<Affine2> _moved;
        private object _movedAt;
        private DisplayBuilder _builder;
        private DxfDatabase _database;

        private CadPreview(
            CadCommandSession session,
            Func<CadInput, IEnumerable<DxfEntity>> make,
            IReadOnlyList<string> handles,
            Func<CadInput, IReadOnlyList<Affine2>> moves,
            bool band
        )
        {
            _session = session;
            _make = make;
            _moves = moves;
            Handles = handles ?? Array.Empty<string>();
            ShowsBand = band;
        }

        /// <summary>
        /// Gets whether the rubber band from the prompt's base point is drawn with the preview, as CIRCLE draws its radius to
        /// the cursor; false where AutoCAD draws the object alone, as RECTANG draws its rectangle.
        /// </summary>
        public bool ShowsBand { get; }

        /// <summary>
        /// Gets whether <see cref="Items"/> are pieces the answer takes out of the drawing rather than objects it makes, drawn
        /// faded as AutoCAD 2021's TRIM draws the piece under the cursor it would cut away: of a line 150 long crossed at 50,
        /// the 50 on the cursor's side. With <see cref="Shift"/> held at TRIM or EXTEND it is the other command's: TRIM then
        /// previews the object extended, not faded, and EXTEND fades the piece a trim takes out.
        /// </summary>
        public bool Fades => _fades != (_swaps && Shift);

        /// <summary>
        /// Gets whether the preview is of the result of TRIM, EXTEND (a fence and a crossing box too), BREAK, LENGTHEN DElta, Percent or Total, OFFSET, FILLET, CHAMFER or BLEND and
        /// COMMANDPREVIEW is 0, so that the prompt is given none, as AutoCAD 2021 draws no preview of the result then.
        /// </summary>
        internal bool IsOff => (_fades || _swaps || _result) && !_session.PreviewsResults;

        /// <summary>Marks the preview as that of the result of a command (LENGTHEN DElta, Percent and Total, the EXTEND fence and crossing box, OFFSET, FILLET, CHAMFER, BLEND), which COMMANDPREVIEW 0 leaves out.</summary>
        internal CadPreview OfResult()
        {
            _result = true;
            return this;
        }

        /// <summary>
        /// Gets whether the objects of <see cref="Handles"/> leave where they stand once the answer is given, so that they are
        /// drawn faded there while their copies follow the cursor, as AutoCAD 2021's SCALE and ROTATE draw them; false where
        /// they stay, as with the Copy option, or where the preview moves none.
        /// </summary>
        public bool FadesOriginals { get; private set; }

        /// <summary>
        /// Gets or sets whether Shift is held, which a window sets before it asks for the preview: the answer previewed then
        /// carries it (<see cref="CadInput.Shift"/>), as a pick with Shift held does, so that TRIM previews what EXTEND would
        /// do to the object under the cursor and EXTEND what TRIM would.
        /// </summary>
        public bool Shift { get; set; }

        /// <summary>
        /// Gets or sets the path a press dragged on nothing has drawn so far, which a window sets before it asks for the
        /// preview where the prompt takes such a path (TRIM and EXTEND in Quick mode): the answer previewed is then that path,
        /// as it is once the button is let go, so that TRIM previews the pieces a path of 3 crossings takes out. Null, or fewer
        /// than 2 points, previews the answer of the point at the cursor.
        /// </summary>
        internal IReadOnlyList<GeoPoint2> Dragged { get; set; }

        /// <summary>
        /// Gets or sets the text typed so far at a prompt for a line of text, which a window sets before it asks for the
        /// preview: the answer previewed is then that text, so that TEXT at "Enter text" previews the words typed where the
        /// line will stand. Null or empty previews nothing there.
        /// </summary>
        public string Typed { get; set; }

        /// <summary>Gets the objects whose copies <see cref="Moves"/> places, in ordinal order; empty where the preview moves none.</summary>
        public IReadOnlyList<string> Handles { get; }

        /// <summary>The prompt the preview is drawn for, which <see cref="CadPrompt.Previewing"/> gives it.</summary>
        internal CadPrompt Prompt { get; set; }

        /// <summary>
        /// The number of objects a preview of another drawing's objects has drawn from their entities, each counted every time:
        /// all of them once for the first cursor, then none for a cursor that only moves them.
        /// </summary>
        internal int DrawnAnew { get; private set; }

        /// <summary>
        /// Gets the display items of the entities the command would make were a point picked at the cursor, drawn as they will
        /// be once made: their layer, colour and linetype the current ones. The canvas draws a line, a polyline or an arc of
        /// them with the dashes of its linetype and, with line weights shown (LWDISPLAY), its width: a 0.70 mm polyline is
        /// 2.6 pixels wide, a HIDDEN line dashed. Empty where the point makes nothing, as a second corner in line with the
        /// first makes no rectangle.
        /// </summary>
        /// <remarks>Kept for the cursor: a canvas drawn again with nothing changed is given the same list, not made anew.</remarks>
        /// <param name="cursor">The cursor, in drawing units.</param>
        /// <returns>The items.</returns>
        public IReadOnlyList<DisplayItem2> Items(GeoPoint2 cursor)
        {
            object state = StateAt(cursor);

            // The Hatch tab writes the settings of the next hatch with no edit and no answer: they are compared as they stand.
            CadHatchSettings hatched = _session.Document.HatchSettings;

            if (_items == null || !state.Equals(_itemsAt) || !hatched.SameAs(_hatchedBy))
            {
                _items = MadeAt(cursor);
                _itemsAt = _jig ? StateAt(cursor) : state;
                _hatchedBy = hatched.Clone();
            }

            return _items;
        }

        /// <summary>
        /// All that what a preview gives depends on: the cursor, Shift, the text typed and the path dragged; the view and the
        /// pick box; and the drawing and the session as they stand, told by the count of the changes of the one and of the
        /// prompts of the other.
        /// </summary>
        private object StateAt(GeoPoint2 cursor)
        {
            CadView view = _session.View;
            CadDocument document = _session.Document;
            int dragged = Dragged?.Count ?? 0;

            return (
                (cursor.X, cursor.Y, Shift, Typed, dragged, dragged > 0 ? Dragged[dragged - 1] : default),
                (view?.CenterX, view?.CenterY, view?.PixelsPerUnit, view?.Width, view?.Height, view?.Twist),
                (_session.PickAperture, document, document.ChangeCount, _session.PromptCount, document.ActiveViewport)
            );
        }

        private IReadOnlyList<DisplayItem2> MadeAt(GeoPoint2 cursor)
        {
            if (_drawn != null)
            {
                try
                {
                    return _drawn(Answer(cursor)) ?? NoItems;
                }
                catch (Exception)
                {
                    return NoItems;
                }
            }

            if (_make == null)
            {
                return NoItems;
            }

            IReadOnlyList<DxfEntity> loose;
            bool quiet = _session.Quiet;

            try
            {
                // What the command's code would say of the point, as "Radius is too large.", is not written for a preview.
                _session.Quiet = true;
                IEnumerable<DxfEntity> made = _make(Answer(cursor));
                loose = made == null ? null : made as IReadOnlyList<DxfEntity> ?? new List<DxfEntity>(made);
            }
            catch (Exception)
            {
                // A point the command's code cannot make anything of previews nothing.
                return NoItems;
            }
            finally
            {
                _session.Quiet = quiet;
            }

            if (loose == null || loose.Count == 0)
            {
                return NoItems;
            }

            // Made once a prompt, as the layers and styles stand while it waits; anew after an undo gave another drawing.
            CadDocument document = _session.Document;

            if (_builder == null || !ReferenceEquals(_database, document.Database))
            {
                _database = document.Database;
                _builder = new DisplayBuilder(_database, document).AsOnSheetOf(document);
            }

            // A viewport shows model space through its frame: the model as the drawing has it, whatever the preview edits.
            if (loose.Any(e => e is DxfViewport))
            {
                _builder.UseModel(document.GetDisplay(document.ModelSpace));
            }

            return _builder.BuildLoose(loose);
        }

        /// <summary>
        /// Gets the transformations the copies of <see cref="Handles"/> are drawn under were a point picked at the cursor: one
        /// for ROTATE by a reference, one for each copy a rectangular array of 4 columns and 3 rows adds. Empty for none.
        /// </summary>
        /// <param name="cursor">The cursor, in drawing units.</param>
        /// <returns>The transformations.</returns>
        public IReadOnlyList<Affine2> Moves(GeoPoint2 cursor)
        {
            if (_moves == null)
            {
                return NoMoves;
            }

            object state = StateAt(cursor);

            if (_moved == null || !state.Equals(_movedAt))
            {
                _moved = MovesAt(cursor);
                _movedAt = _jig ? StateAt(cursor) : state;
            }

            return _moved;
        }

        private IReadOnlyList<Affine2> MovesAt(GeoPoint2 cursor)
        {
            try
            {
                return _moves(Answer(cursor)) ?? NoMoves;
            }
            catch (Exception)
            {
                return NoMoves;
            }
        }

        /// <summary>
        /// The answer a point picked at the cursor gives the prompt, as the session gives it: the point itself at a prompt for
        /// a point or an object; its distance from the base point at a prompt for a distance; at a prompt for an angle, the
        /// direction to it from the base point, measured in the UCS; at a prompt for one object, the object under the cursor
        /// with the point it is picked at, or the point alone where none is.
        /// </summary>
        private CadInput Answer(GeoPoint2 cursor)
        {
            CadInput answer = AnswerAt(cursor);
            answer.Shift = Shift;
            return answer;
        }

        private CadInput AnswerAt(GeoPoint2 cursor)
        {
            CadPrompt prompt = Prompt;
            GeoPoint2? from = prompt?.BasePoint;

            // A path dragged on nothing is answered as FeedPath answers it: its first point, the whole path with it.
            if (prompt != null && prompt.StartsFenceOnMiss && Dragged != null && Dragged.Count >= 2)
            {
                return new CadInput(CadInputKind.Point, Dragged[0], 0.0, null, null) { Path = Dragged };
            }

            if (prompt != null && prompt.Kind == CadPromptKind.Entity)
            {
                CadDocument document = _session.Document;
                IReadOnlyList<string> picked = document
                    .GetPickIndex(document.WorkingSpace)
                    .Pick(cursor.X, cursor.Y, _session.PickAperture);

                if (picked.Count > 0 && document.FindEntity(picked[0]) != null)
                {
                    return new CadInput(CadInputKind.Selection, cursor, 0.0, null, new[] { picked[0] });
                }
            }

            if (prompt != null && prompt.Kind == CadPromptKind.String)
            {
                return new CadInput(CadInputKind.Text, cursor, 0.0, Typed ?? string.Empty, null);
            }

            if (
                prompt == null
                || (prompt.Kind != CadPromptKind.Distance && prompt.Kind != CadPromptKind.Angle)
                || !from.HasValue
            )
            {
                return new CadInput(CadInputKind.Point, cursor, 0.0, null, null);
            }

            GeoVector2 way = cursor - from.Value;
            double number = prompt.Kind == CadPromptKind.Distance ? way.Length : _session.PickedAngle(prompt, way);
            return new CadInput(CadInputKind.Number, cursor, number, null, null) { IsPickedAt = true };
        }

        /// <summary>
        /// A preview a tool's jig draws itself: <paramref name="drawn"/> gives the items for the answer at the cursor, and
        /// <paramref name="moves"/> the transformations the copies of <paramref name="handles"/> are drawn under. Either may be null.
        /// </summary>
        internal static CadPreview Jigging(
            CadCommandSession session,
            Func<CadInput, IReadOnlyList<DisplayItem2>> drawn,
            IReadOnlyList<string> handles,
            Func<CadInput, IReadOnlyList<Affine2>> moves,
            bool band
        ) =>
            new CadPreview(session, null, handles == null ? null : Sorted(handles), moves, band)
            {
                _drawn = drawn,
                _jig = true,
            };

        /// <summary>A preview of entities made from the answer a point picked at the cursor gives.</summary>
        internal static CadPreview Making(
            CadCommandContext c,
            Func<CadInput, IEnumerable<DxfEntity>> make,
            bool band = false
        ) => new CadPreview(c.Session, make, null, null, band);

        /// <summary>A preview of the pieces the answer at the cursor takes out of the drawing, drawn faded, as TRIM previews them.</summary>
        internal static CadPreview Fading(CadCommandContext c, Func<CadInput, IEnumerable<DxfEntity>> make) =>
            new CadPreview(c.Session, make, null, null, false) { _fades = true };

        /// <summary>
        /// A preview of TRIM or EXTEND, which Shift held turns into the other's: faded for the piece a trim takes out, and not
        /// for the object an extension runs on.
        /// </summary>
        internal static CadPreview Cutting(
            CadCommandContext c,
            Func<CadInput, IEnumerable<DxfEntity>> make,
            bool extend
        ) => new CadPreview(c.Session, make, null, null, false) { _fades = !extend, _swaps = true };

        /// <summary>
        /// A preview of the objects of another drawing, drawn by its own layers, styles and blocks under the move the answer at
        /// the cursor gives, as PASTECLIP shows the Clipboard's objects before the drawing has them.
        /// </summary>
        internal static CadPreview Bringing(
            CadCommandContext c,
            DxfDatabase from,
            Func<CadInput, Affine2> move,
            IEnumerable<DxfEntity> held = null
        )
        {
            var builder = new DisplayBuilder(from, c.Document).AsOnSheetOf(c.Document);
            var entities = new List<DxfEntity>(held ?? from.ModelSpace);

            // The viewports of a layout among them show model space through their frames, the model of the drawing they go into.
            if (entities.Exists(e => e is DxfViewport))
            {
                builder.UseModel(c.Document.GetDisplay(c.Document.ModelSpace));
            }

            // Each object is drawn once where it is, and its items moved to the cursor after: a Clipboard of 24 000 items
            // took 34 ms a move drawn anew. An object with an item that cannot be moved so, as an image, is drawn anew each time.
            IReadOnlyList<DisplayItem2>[] drawn = null;
            CadPreview preview = null;
            preview = new CadPreview(c.Session, null, null, null, false)
            {
                _drawn = input =>
                {
                    Affine2 m = move(input);

                    if (m.A != 1.0 || m.B != 0.0 || m.C != 0.0 || m.D != 1.0)
                    {
                        preview.DrawnAnew += entities.Count;
                        return builder.BuildLoose(entities, m);
                    }

                    if (drawn == null)
                    {
                        drawn = new IReadOnlyList<DisplayItem2>[entities.Count];
                        preview.DrawnAnew += entities.Count;

                        for (int i = 0; i < entities.Count; i++)
                        {
                            drawn[i] = builder.BuildLoose(new[] { entities[i] });
                        }
                    }

                    var items = new List<DisplayItem2>();

                    for (int i = 0; i < entities.Count; i++)
                    {
                        int start = items.Count;

                        foreach (DisplayItem2 item in drawn[i])
                        {
                            DisplayItem2 moved = item.Moved(m.E, m.F);

                            if (moved != null && item.BlockClip != null)
                            {
                                moved.BlockClip = item.BlockClip.Moved(m.E, m.F);
                            }

                            if (moved == null)
                            {
                                items.RemoveRange(start, items.Count - start);
                                preview.DrawnAnew++;
                                items.AddRange(builder.BuildLoose(new[] { entities[i] }, m));
                                break;
                            }

                            items.Add(moved);
                        }
                    }

                    return items;
                },
            };
            return preview;
        }

        /// <summary>
        /// A preview of an entity of the drawing as an edit at the cursor would leave it: a copy of it, with its block and
        /// layer, in a drawing of its own, made anew from the drawing at each point, the edit made on the copy and the copy
        /// drawn by that drawing's layers and styles; nothing where the edit says false. The last point's drawing is kept,
        /// so that a canvas drawn again with the cursor still makes no copy.
        /// </summary>
        internal static CadPreview Reshaping(CadCommandContext c, string handle, Func<DxfEntity, GeoPoint2, bool> edit)
        {
            GeoPoint2? last = null;
            IReadOnlyList<DisplayItem2> drawn = NoItems;
            return new CadPreview(c.Session, null, null, null, true)
            {
                _forget = () => last = null,
                _drawn = input =>
                {
                    if (last.HasValue && last.Value.IsEqualTo(input.Point, Exactly))
                    {
                        return drawn;
                    }

                    last = input.Point;
                    drawn = NoItems;
                    CadDocument document = c.Document;
                    DxfEntity entity = document.FindEntity(handle);

                    if (entity == null)
                    {
                        return drawn;
                    }

                    if (entity is DxfViewport)
                    {
                        var shown = (DxfEntity)entity.Clone();

                        if (edit(shown, input.Point))
                        {
                            var own = new DisplayBuilder(document.Database, document).AsOnSheetOf(document);
                            own.UseModel(document.GetDisplay(document.ModelSpace));
                            drawn = own.BuildLoose(new[] { shown });
                        }

                        return drawn;
                    }

                    var copy = new DxfDatabase(document.Database.Version);
                    document.Database.WblockCloneObjects(new[] { entity }, copy.ModelSpace);
                    DxfEntity made = null;

                    foreach (DxfEntity e in copy.ModelSpace)
                    {
                        made = e;
                    }

                    if (made != null && edit(made, input.Point))
                    {
                        drawn = new DisplayBuilder(copy, document).AsOnSheetOf(document).BuildLoose(new[] { made });
                    }

                    return drawn;
                },
            };
        }

        /// <summary>
        /// A preview of one or more entities stretched by hot grips, running <see cref="CadGrips.DragMany"/> directly on
        /// clones inside a scratch <see cref="CadDocument"/> so preview and committed result share one code path. Returns
        /// nothing at zero displacement so an unmoved click leaves the hot grip square unblended. The copy of a
        /// block reference that the first cursor point makes is kept for the drag, and put back as it was cloned at each point
        /// after it, so that a reference of 5 013 objects is cloned once and not at every point.
        /// </summary>
        internal static CadPreview Stretching(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            IReadOnlyDictionary<string, List<int>> hotIndices,
            Func<GeoPoint2> basePoint,
            double unitsPerPixel
        )
        {
            GeoPoint2? last = null;
            IReadOnlyList<DisplayItem2> drawn = NoItems;

            // The copy of the entities made for the first cursor point, kept for the rest of the drag where each can be put
            // back as it was cloned (<see cref="IsReusable"/>): the copy, its drawing, the entity of it that stands now and the
            // untouched clone it is put back from.
            CadDocument kept = null;
            DxfDatabase keptCopy = null;
            DxfEntity[] keptEntities = null;
            DxfEntity[] pristine = null;

            // A long polyline of straight segments is drawn once, and only its hot vertices move after.
            LongPolylineStretch longLine = null;
            bool askedLongLine = false;

            return new CadPreview(c.Session, null, null, null, true)
            {
                _forget = () =>
                {
                    last = null;
                    kept = null;
                    longLine = null;
                    askedLongLine = false;
                },
                _drawn = input =>
                {
                    if (last.HasValue && last.Value.IsEqualTo(input.Point, Exactly))
                    {
                        return drawn;
                    }

                    last = input.Point;
                    drawn = NoItems;
                    GeoVector2 offset = input.Point - basePoint();

                    if (Math.Abs(offset.X) <= 1E-12 && Math.Abs(offset.Y) <= 1E-12)
                    {
                        return drawn;
                    }

                    CadDocument document = c.Document;

                    if (!askedLongLine)
                    {
                        askedLongLine = true;
                        longLine = LongPolylineStretch.Of(document, handles, hotIndices);
                    }

                    if (longLine != null)
                    {
                        drawn = longLine.Moved(offset);
                        return drawn;
                    }

                    List<KeyValuePair<string, DxfViewport>> viewports = null;
                    List<KeyValuePair<string, DxfEntity>> others = null;

                    for (int i = 0; i < handles.Count; i++)
                    {
                        string handle = handles[i];
                        DxfEntity entity = document.FindEntity(handle);

                        if (entity == null)
                        {
                            continue;
                        }

                        if (entity is DxfViewport vp)
                        {
                            if (viewports == null)
                            {
                                viewports = new List<KeyValuePair<string, DxfViewport>>();
                            }

                            viewports.Add(new KeyValuePair<string, DxfViewport>(handle, vp));
                        }
                        else
                        {
                            if (others == null)
                            {
                                others = new List<KeyValuePair<string, DxfEntity>>();
                            }

                            others.Add(new KeyValuePair<string, DxfEntity>(handle, entity));
                        }
                    }

                    List<DisplayItem2> combined = null;

                    if (others != null)
                    {
                        bool reused = kept != null && keptEntities.Length == others.Count;
                        CadDocument scratch = reused ? kept : null;
                        DxfDatabase copy = reused ? keptCopy : null;
                        var cloneHandles = new string[others.Count];

                        if (reused)
                        {
                            // The copy the first cursor point made is kept for the drag: each entity of it is put back as it
                            // was cloned, so that a block reference of 22 000 objects is cloned once, not at every point.
                            for (int i = 0; i < others.Count; i++)
                            {
                                keptEntities[i].Erase();
                                DxfEntity fresh = (DxfEntity)pristine[i].Clone();
                                copy.ModelSpace.AppendEntity(fresh);
                                keptEntities[i] = fresh;
                                cloneHandles[i] = fresh.Handle;
                            }

                            scratch.InvalidateHandles();
                        }
                        else
                        {
                            copy = new DxfDatabase(document.Database.Version);
                            var sourceEntities = new DxfEntity[others.Count];

                            for (int i = 0; i < others.Count; i++)
                            {
                                sourceEntities[i] = others[i].Value;
                            }

                            // Use the returned clone list in input order so entities that pull in annotations (such as LEADER
                            // with MTEXT) do not mismatch ModelSpace's total count and empty the preview.
                            IReadOnlyList<DxfEntity> cloned = document.Database.WblockCloneObjects(
                                sourceEntities,
                                copy.ModelSpace
                            );

                            if (cloned.Count == others.Count)
                            {
                                scratch = CadDocument.From(copy, document.FileName);
                                scratch.IsPreviewScratch = true;
                                scratch.RevCloudGrips = document.RevCloudGrips;
                                scratch.Grips = document.Grips;
                                scratch.GripBlock = document.GripBlock;

                                for (int i = 0; i < others.Count; i++)
                                {
                                    cloneHandles[i] = cloned[i].Handle;
                                }

                                if (others.TrueForAll(o => IsReusable(document, o.Value)))
                                {
                                    kept = scratch;
                                    keptCopy = copy;
                                    keptEntities = new DxfEntity[others.Count];
                                    pristine = new DxfEntity[others.Count];

                                    for (int i = 0; i < others.Count; i++)
                                    {
                                        keptEntities[i] = cloned[i];
                                        pristine[i] = (DxfEntity)cloned[i].Clone();
                                    }
                                }
                            }
                        }

                        if (scratch != null)
                        {
                            var builder = new DisplayBuilder(copy, document).AsOnSheetOf(document);
                            var mutated = new List<DxfEntity>(others.Count);

                            for (int i = 0; i < others.Count; i++)
                            {
                                string cloneHandle = cloneHandles[i];
                                CadEditResult res = CadGrips.DragMany(
                                    scratch,
                                    cloneHandle,
                                    hotIndices[others[i].Key],
                                    offset,
                                    unitsPerPixel
                                );

                                if (res.Succeeded)
                                {
                                    DxfEntity stretched = scratch.FindEntity(cloneHandle);

                                    if (stretched != null)
                                    {
                                        mutated.Add(stretched);
                                    }
                                }
                            }

                            if (mutated.Count > 0)
                            {
                                IReadOnlyList<DisplayItem2> built = builder.BuildLoose(mutated);

                                if (viewports == null)
                                {
                                    drawn = built;
                                    return drawn;
                                }

                                combined = new List<DisplayItem2>(built);
                            }
                        }
                    }

                    if (viewports != null)
                    {
                        var vpDb = new DxfDatabase(document.Database.Version);
                        DxfBlockTableRecord vpSpace = vpDb.PaperSpace ?? vpDb.ModelSpace;
                        var clonedPairs = new List<KeyValuePair<string, DxfViewport>>(viewports.Count);

                        for (int i = 0; i < viewports.Count; i++)
                        {
                            DxfViewport source = viewports[i].Value;

                            if (source.NonRectClipEntity != null)
                            {
                                document.Database.WblockCloneObjects(
                                    new DxfEntity[] { source, source.NonRectClipEntity },
                                    vpSpace
                                );
                                DxfViewport clonedVp = null;

                                foreach (DxfEntity e in vpSpace)
                                {
                                    if (e is DxfViewport v)
                                    {
                                        clonedVp = v;
                                    }
                                }

                                if (clonedVp != null)
                                {
                                    clonedPairs.Add(new KeyValuePair<string, DxfViewport>(viewports[i].Key, clonedVp));
                                }
                            }
                            else
                            {
                                var clone = (DxfViewport)source.Clone();
                                vpSpace.AppendEntity(clone);
                                clonedPairs.Add(new KeyValuePair<string, DxfViewport>(viewports[i].Key, clone));
                            }
                        }

                        if (clonedPairs.Count > 0)
                        {
                            CadDocument vpScratch = CadDocument.From(vpDb, document.FileName);
                            vpScratch.IsPreviewScratch = true;
                            vpScratch.Grips = document.Grips;
                            vpScratch.GripBlock = document.GripBlock;
                            var mutatedVps = new List<DxfEntity>(clonedPairs.Count);

                            for (int i = 0; i < clonedPairs.Count; i++)
                            {
                                string cloneHandle = clonedPairs[i].Value.Handle;
                                CadEditResult res = CadGrips.DragMany(
                                    vpScratch,
                                    cloneHandle,
                                    hotIndices[clonedPairs[i].Key],
                                    offset,
                                    unitsPerPixel
                                );

                                if (res.Succeeded)
                                {
                                    DxfEntity stretched = vpScratch.FindEntity(cloneHandle);

                                    if (stretched != null)
                                    {
                                        mutatedVps.Add(stretched);
                                    }
                                }
                            }

                            if (mutatedVps.Count > 0)
                            {
                                var own = new DisplayBuilder(document.Database, document).AsOnSheetOf(document);
                                own.UseModel(document.GetDisplay(document.ModelSpace));
                                IReadOnlyList<DisplayItem2> vpItems = own.BuildLoose(mutatedVps);

                                if (combined == null)
                                {
                                    drawn = vpItems;
                                    return drawn;
                                }

                                combined.AddRange(vpItems);
                            }
                        }
                    }

                    if (combined != null)
                    {
                        drawn = combined;
                    }

                    return drawn;
                },
            };
        }

        /// <summary>
        /// Whether a copy of an entity put back from its first clone is stretched as a copy of the drawing's own is: a block
        /// reference whose stretch writes only to itself, so not a dynamic block, whose grips write to the block it draws, nor
        /// an associative array, whose items the drawing holds apart from it, nor a reference with a clip (XCLIP), whose
        /// spatial filter lives in its extension dictionary, which a clone of the entity alone does not keep.
        /// </summary>
        private static bool IsReusable(CadDocument document, DxfEntity entity) =>
            entity is DxfBlockReference insert
            && insert.SpatialFilter == null
            && CadDynamicBlocks.GripsOf(insert).Count == 0
            && CadArrays.Find(document.Database, insert, collectModifyActions: false) == null;

        /// <summary>
        /// Drops the drawing a <see cref="Reshaping"/> preview kept for the last cursor point, for the next to be made anew: the
        /// drawing or the base point it was made from has changed while the cursor stood still. Does nothing for another preview.
        /// </summary>
        internal void Forget()
        {
            _items = null;
            _moved = null;
            _forget?.Invoke();
        }

        /// <summary>A preview of one entity made from the answer a point picked at the cursor gives; null from the maker previews nothing.</summary>
        internal static CadPreview MakingOne(CadCommandContext c, Func<CadInput, DxfEntity> make, bool band = false) =>
            Making(c, input => One(make(input)), band);

        /// <summary>A preview of the copies of objects, each under the transformations the answer at the cursor gives.</summary>
        internal static CadPreview Moving(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            Func<CadInput, IReadOnlyList<Affine2>> moves,
            bool band = false
        ) => new CadPreview(c.Session, null, Sorted(handles), moves, band);

        /// <summary>
        /// A preview of the copies of objects under one transformation the answer at the cursor gives; null gives none. With
        /// <paramref name="fade"/> the objects themselves are drawn faded where they stand (<see cref="FadesOriginals"/>).
        /// </summary>
        internal static CadPreview MovingOne(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            Func<CadInput, Affine2?> move,
            bool band = false,
            bool fade = false
        )
        {
            CadPreview preview = Moving(c, handles, OneMove(move), band);
            preview.FadesOriginals = fade && preview.Handles.Count > 0;
            return preview;
        }

        /// <summary>
        /// A preview of the copies of some objects under one transformation the answer at the cursor gives, as
        /// <see cref="MovingOne"/> draws them, and of other entities the answer makes, as <see cref="Making"/> draws them: STRETCH
        /// drawing the block reference its window moves whole as MOVE does, and made anew only the polyline it stretches (at the
        /// base point itself, where the move gives none, the polyline is still made, stretched by nought, and stands on its original).
        /// </summary>
        internal static CadPreview MovingAndMaking(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            Func<CadInput, Affine2?> move,
            Func<CadInput, IEnumerable<DxfEntity>> make,
            bool band = false
        ) => new CadPreview(c.Session, make, Sorted(handles), OneMove(move), band);

        private static List<string> Sorted(IReadOnlyList<string> handles)
        {
            var sorted = new List<string>(handles);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            return sorted;
        }

        private static Func<CadInput, IReadOnlyList<Affine2>> OneMove(Func<CadInput, Affine2?> move) =>
            input => move(input) is Affine2 m ? new[] { m } : NoMoves;

        /// <summary>
        /// A preview of a mirror that keeps words readable: <paramref name="plain"/> moved as <see cref="MovingOne"/> draws them,
        /// and <paramref name="words"/> drawn from copies mirrored as MIRROR with MIRRTEXT 0 writes them
        /// (<see cref="CadCommands.MirrorReadable"/>). The copies are made in a drawing of their own at the first cursor point
        /// and mirrored anew from those at each point after it.
        /// </summary>
        internal static CadPreview Mirroring(
            CadCommandContext c,
            IReadOnlyList<string> plain,
            IReadOnlyList<string> words,
            Func<CadInput, Affine2?> move,
            Func<CadInput, GeoTransform3> across
        )
        {
            DxfDatabase copy = null;
            DxfEntity[] originals = null;
            IReadOnlyList<DxfEntity> pristine = null;
            DxfEntity[] shown = null;
            GeoPoint2? last = null;
            IReadOnlyList<DisplayItem2> drawn = NoItems;

            // The copies erased stay in their drawing: past this many it is made anew.
            const int Spent = 5000;
            int erased = 0;

            var preview = new CadPreview(c.Session, null, Sorted(plain), OneMove(move), true)
            {
                _forget = () =>
                {
                    copy = null;
                    last = null;
                },
                _drawn = input =>
                {
                    if (last.HasValue && last.Value.IsEqualTo(input.Point, Exactly))
                    {
                        return drawn;
                    }

                    last = input.Point;
                    drawn = NoItems;
                    CadDocument document = c.Document;
                    GeoTransform3 mirror = across(input);

                    if (mirror == null)
                    {
                        return drawn;
                    }

                    if (copy == null || erased > Spent)
                    {
                        erased = 0;
                        originals = words.Select(document.FindEntity).Where(e => e != null).ToArray();
                        copy = new DxfDatabase(document.Database.Version);
                        pristine = document.Database.WblockCloneObjects(originals, copy.ModelSpace);
                        shown = null;

                        if (pristine.Count != originals.Length)
                        {
                            return drawn;
                        }
                    }

                    // The pristine copies are not drawn; each point draws fresh ones of them.
                    if (shown != null)
                    {
                        foreach (DxfEntity gone in shown)
                        {
                            gone.Erase();
                        }

                        erased += shown.Length;
                    }

                    shown = new DxfEntity[originals.Length];

                    using (new Lisp.LispActiveX.MeasuringScope(document))
                    {
                        Func<DxfEntity, CadCommands.ReadableMirror> readable = CadCommands.MirrorReadable(
                            c.Session,
                            mirror
                        );

                        for (int i = 0; i < originals.Length; i++)
                        {
                            var made = (DxfEntity)pristine[i].Clone();
                            copy.ModelSpace.AppendEntity(made);
                            CadCommands.ReadableMirror how = readable(originals[i]);
                            made.TransformBy(how?.Transform ?? mirror);
                            how?.Finish(made);
                            shown[i] = made;
                        }
                    }

                    drawn = new DisplayBuilder(copy, document).AsOnSheetOf(document).BuildLoose(shown);
                    return drawn;
                },
            };
            return preview;
        }

        /// <summary>The transformation of the plane a transformation of space makes, its Z left out.</summary>
        internal static Affine2 Flat(GeoTransform3 t) =>
            new Affine2(t[0, 0], t[1, 0], t[0, 1], t[1, 1], t[0, 3], t[1, 3]);

        private static IEnumerable<DxfEntity> One(DxfEntity entity) => entity == null ? null : new[] { entity };
    }
}
