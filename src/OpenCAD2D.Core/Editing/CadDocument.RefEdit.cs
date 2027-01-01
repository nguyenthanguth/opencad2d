using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// In-place editing of a block reference, as AutoCAD 2021's REFEDIT: the objects of the reference's block copied into the
    /// drawing where the reference draws them (the working set), edited there with every command, REFSET adding objects to the
    /// set and taking them out, REFCLOSE writing them back into the block or discarding them. The other objects of the drawing
    /// are locked while it lasts and faded.
    /// </summary>
    /// <remarks>
    /// <para>
    /// How it works. The block keeps its objects while the session lasts; the copies in the drawing are new objects, each tied to
    /// the object of the block it came from in an XRECORD of the named object dictionary (<c>OPENCAD2D_REFEDIT</c>), which also holds the
    /// reference chosen, the settings and the first handle the session gave. Everything the session needs to go on is in the
    /// drawing, so that an undo, a redo, a save and an opening of the file find it as it stood: a drawing saved in the middle of
    /// an edit opens with the edit still open. The references of the block draw it without the objects the copies stand for; REFCLOSE
    /// Save writes each copy into the block as a new object, put through the reference's transformation the other way, and
    /// erases the object it came from; Discard erases the copies. A copy erased in the session leaves the block when saved.
    /// </para>
    /// <para>
    /// The steps of the session are the steps of the commands run in it. Undo stops where the session opened, and once it is
    /// closed its steps are one, "REFEDIT", which one undo takes back whole, as BEDIT's are.
    /// </para>
    /// <para>
    /// An external reference is edited the same way: the objects of its drawing's model space are copied into the drawing
    /// (the drawing the reference names is only read, and stays as it is while the session lasts), and REFCLOSE Save writes
    /// them back into the file, the names <c>XREF|NAME</c> and <c>$0$NAME</c> (see <see cref="RefEditUniqueNames"/>) becoming
    /// the names the file gave. The file is written whole, DWG or DXF, in the version it had, and read again, so that every
    /// reference of it shows the change at once.
    /// </para>
    /// <para>
    /// AutoCAD 2021's accoreconsole has none of REFEDIT, REFSET and REFCLOSE (they are of the drawing editor), so their words
    /// are those of the string table of AcRefEdRes.dll, its own resource file; the variables XFADECTL and REFEDITNAME were probed there.
    /// </para>
    /// </remarks>
    public sealed partial class CadDocument
    {
        private const string RefEditKey = "OPENCAD2D_REFEDIT";

        private CadRefEdit _refEdit;

        /// <summary>Raised when an in-place edit opens or closes.</summary>
        public event EventHandler RefEditChanged;

        /// <summary>Gets the in-place edit open on this drawing (REFEDIT); null where none is.</summary>
        public CadRefEdit RefEdit => _refEdit;

        /// <summary>
        /// Gets or sets XFADECTL, as AutoCAD's: how far the objects outside the working set are faded while a reference is edited
        /// in place, from 0 to 90 per cent, 70 as AutoCAD 2021 gives it. Kept by the presenter, not in the drawing, as AutoCAD
        /// keeps it in the registry.
        /// </summary>
        public int XFadeControl { get; set; } = 70;

        /// <summary>
        /// Gets or sets LAYLOCKFADECTL, as AutoCAD 2021's: how far objects on locked layers are faded on screen, from -90 to 90
        /// per cent (50 by default; 0 or negative turns fading off while keeping the magnitude). Never applied when plotting.
        /// </summary>
        public int LayerLockFadeControl { get; set; } = 50;

        /// <summary>
        /// Gets or sets whether REFEDIT brings the attribute definitions of the block into the working set, as the Reference Edit
        /// dialog's "Display attribute definitions for editing" does; false, the default, leaves them in the block.
        /// </summary>
        public bool RefEditAttributeDefinitions { get; set; }

        /// <summary>
        /// Gets or sets whether REFEDIT locks the objects outside the working set, as the Reference Edit dialog's "Lock objects not
        /// in working set" does; true by default. A session keeps the setting it opened with.
        /// </summary>
        public bool RefEditLocksObjects { get; set; } = true;

        /// <summary>
        /// Gets or sets whether REFEDIT of an external reference gives the layers of the working set names of their own, as the
        /// Reference Edit dialog's "Enable unique layer and symbol names" does; true by default. On, the layer WALL of the
        /// reference's drawing is the layer <c>$0$WALL</c> in this drawing while the edit lasts (the number raised past a name
        /// this drawing has), a copy of it no layer of this drawing can clash with, and goes back to WALL in the file when
        /// saved; off, it stays WALL and shares the layer of this drawing of that name, if there is one. A session keeps the
        /// setting it opened with; the edit of a block, whose objects stand on this drawing's own layers, is not changed by it.
        /// </summary>
        public bool RefEditUniqueNames { get; set; } = true;

        /// <summary>
        /// Gets the lines AutoCAD 2021 says after REFCLOSE Save of an external reference (the symbols added to the reference's
        /// file, how many references were updated, that it was reloaded), those of the last one; empty before one.
        /// </summary>
        internal IReadOnlyList<string> RefEditNotes { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// The references a point on a reference of the drawing can mean, the outermost first: the reference itself, then each
        /// reference nested in its block whose objects reach the point, and each nested in those, as the Reference Edit dialog
        /// lists them. A reference with nothing nested at the point gives its own level alone.
        /// </summary>
        /// <param name="handle">The handle of the reference in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing; null for none, which gives no nested level.</param>
        /// <param name="aperture">How far from an object's box a point still reaches it.</param>
        /// <returns>The levels, none where the handle is not a block reference of a space.</returns>
        public IReadOnlyList<CadRefEditLevel> FindRefEditLevels(string handle, GeoPoint2? at, double aperture)
        {
            var levels = new List<CadRefEditLevel>();

            if (!(FindEntity(handle) is DxfBlockReference top) || FindSpace(handle) == null)
            {
                return levels;
            }

            string file = ExternalFileOf(top, DrawingFolder);
            levels.Add(
                new CadRefEditLevel(
                    top.Name,
                    new[] { top.Handle },
                    top.Name,
                    top.BlockTableRecord != null && top.BlockTableRecord.IsFromExternalReference,
                    file
                )
            );

            if (at != null && !(top is DxfMInsertBlock))
            {
                DxfBlockTableRecord topBlock = top.BlockTableRecord;
                CadXrefContent content =
                    topBlock != null && topBlock.IsFromExternalReference
                        ? Xrefs.ContentOf(topBlock, DrawingFolder, out _)
                        : null;
                Descend(
                    top,
                    new List<string> { top.Handle },
                    top.Name,
                    PlacingOf(top, content),
                    content?.FullPath,
                    content,
                    at.Value,
                    aperture,
                    levels
                );
            }

            return levels;
        }

        /// <summary>
        /// The full path of the file the INSERT of an external reference names, found as AutoCAD looks for it from a folder; null
        /// for an INSERT of any other block and for a reference whose file is not found.
        /// </summary>
        private string ExternalFileOf(DxfBlockReference insert, string folder)
        {
            DxfBlockTableRecord block = insert.BlockTableRecord;
            return block != null && block.IsFromExternalReference ? Xrefs.Locate(block.PathName, folder) : null;
        }

        /// <summary>
        /// The transformation an INSERT puts its block's coordinates through, <see cref="DxfBlockReference.BlockTransform"/>; for
        /// an external reference the drawing it names as well, which draws with its base point (<c>$INSBASE</c>) at the
        /// block's origin, so that a point of it moves by the block's origin less that base point first.
        /// </summary>
        internal static GeoTransform3 PlacingOf(DxfBlockReference insert, CadXrefContent xref)
        {
            if (xref == null)
            {
                return insert.BlockTransform;
            }

            GeoPoint3 origin = insert.BlockTableRecord.Origin;
            GeoPoint3 basePoint = GeoPoint3.Origin;

            try
            {
                basePoint = xref.Database.Insbase;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                basePoint = GeoPoint3.Origin;
            }

            return insert.BlockTransform.Multiply(GeoTransform3.Translation(origin - basePoint));
        }

        /// <summary>
        /// Lists the references nested in a reference's block, or in the drawing an external reference names, that reach a point,
        /// and those nested in them, depth first. The blocks of a drawing an external reference names are not listed: they are
        /// not edited in place.
        /// </summary>
        private void Descend(
            DxfBlockReference parent,
            List<string> chain,
            string path,
            GeoTransform3 placing,
            string file,
            CadXrefContent content,
            GeoPoint2 at,
            double aperture,
            List<CadRefEditLevel> levels
        )
        {
            DxfBlockTableRecord block = content != null ? content.Database.ModelSpace : parent.BlockTableRecord;

            if (block == null || chain.Count >= 8)
            {
                return;
            }

            string folder = content != null ? System.IO.Path.GetDirectoryName(content.FullPath) : DrawingFolder;

            foreach (DxfEntity entity in block)
            {
                if (
                    !(entity is DxfBlockReference child)
                    || child is DxfMInsertBlock
                    || child.IsErased
                    || child.Handle == null
                    || child.BlockTableRecord == null
                )
                {
                    continue;
                }

                CadXrefContent below = null;

                if (child.BlockTableRecord.IsFromExternalReference)
                {
                    below = Xrefs.ContentOf(child.BlockTableRecord, folder, out _);
                }
                else if (content != null)
                {
                    continue;
                }

                GeoTransform3 placed = placing.Multiply(PlacingOf(child, below));

                if (!(below != null ? XrefReaches(below, placed, at, aperture) : Reaches(child, placing, at, aperture)))
                {
                    continue;
                }

                var deeper = new List<string>(chain) { child.Handle };
                string under = path + " > " + child.Name;
                string childFile = ExternalFileOf(child, folder);
                levels.Add(
                    new CadRefEditLevel(
                        child.Name,
                        deeper.ToArray(),
                        under,
                        child.BlockTableRecord.IsFromExternalReference,
                        childFile
                    )
                );
                Descend(child, deeper, under, placed, childFile, below, at, aperture, levels);
            }
        }

        /// <summary>Whether the box of the shapes a nested reference places, moved by the transformation of the references outside it, reaches a point within an aperture.</summary>
        private static bool Reaches(DxfBlockReference child, GeoTransform3 placing, GeoPoint2 at, double aperture)
        {
            try
            {
                GeoAabb3 box = child.GeometryExtentsBestFit(placing);
                return !box.IsEmpty
                    && at.X >= box.Min.X - aperture
                    && at.X <= box.Max.X + aperture
                    && at.Y >= box.Min.Y - aperture
                    && at.Y <= box.Max.Y + aperture;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return false;
            }
        }

        /// <summary>Whether the box of the objects of a drawing an external reference names, moved by a transformation, reaches a point within an aperture.</summary>
        private static bool XrefReaches(CadXrefContent xref, GeoTransform3 placing, GeoPoint2 at, double aperture)
        {
            foreach (DxfEntity entity in xref.Database.ModelSpace)
            {
                if (entity.IsErased)
                {
                    continue;
                }

                try
                {
                    GeoAabb3 box = CadSolids.ExtentsOf(entity, placing);

                    if (
                        !box.IsEmpty
                        && at.X >= box.Min.X - aperture
                        && at.X <= box.Max.X + aperture
                        && at.Y >= box.Min.Y - aperture
                        && at.Y <= box.Max.Y + aperture
                    )
                    {
                        return true;
                    }
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    // An object that cannot be placed does not reach the point.
                }
            }

            return false;
        }

        /// <summary>
        /// The object of the block a reference chain edits that a point reaches, as REFEDIT's "Prompt to select nested objects"
        /// takes one, the block's objects not being picked in the drawing: the one whose own line lies nearest the point, where it
        /// is within the aperture of it (a line, arc, circle, polyline or spline, put where the reference draws it, by its distance
        /// to the point, so that a point in the middle of a circle or in the box of a slanting line reaches neither); an object of
        /// no line of its own (a text, a hatch, a reference) by its box, put where the reference draws it, as near as the point is
        /// to the box. A tie goes to the object whose box is the smaller, and then to the first of the block; null for none.
        /// </summary>
        /// <param name="chain">The handles of the references, outermost first, as <see cref="CadRefEditLevel.Chain"/> has them.</param>
        /// <param name="at">The point, in the drawing.</param>
        /// <param name="aperture">How far from an object the point still reaches it.</param>
        /// <returns>The handle of the object of the block, or null.</returns>
        public string FindRefEditObject(IReadOnlyList<string> chain, GeoPoint2 at, double aperture)
        {
            if (!ResolveChain(chain, out List<RefLevel> levels, out _) || levels[levels.Count - 1].Content == null)
            {
                return null;
            }

            GeoTransform3 placing = ChainTransform(levels);
            string found = null;
            double least = double.MaxValue;
            double smallest = double.MaxValue;
            double within = Tolerance.Default.EqualPoint;

            foreach (DxfEntity entity in Candidates(levels[levels.Count - 1].Drawn, RefEditAttributeDefinitions))
            {
                try
                {
                    // A solid is taken by its box, which any reference places; the library moves none unevenly.
                    DxfEntity placed = CadSolids.Is(entity) ? entity : entity.GetTransformedCopy(placing);
                    GeoAabb3 box = CadSolids.Is(entity)
                        ? CadSolids.ExtentsOf(entity, placing)
                        : placed.GeometricExtents;

                    if (
                        box.IsEmpty
                        || at.X < box.Min.X - aperture
                        || at.X > box.Max.X + aperture
                        || at.Y < box.Min.Y - aperture
                        || at.Y > box.Max.Y + aperture
                    )
                    {
                        continue;
                    }

                    double distance = DistanceToBox(box, at);

                    if (placed is DxfCurve curve)
                    {
                        GeoPoint3 near = curve.GetClosestPointTo(
                            new GeoPoint3(at.X, at.Y, (box.Min.Z + box.Max.Z) / 2.0),
                            false
                        );
                        distance = Math.Sqrt((near.X - at.X) * (near.X - at.X) + (near.Y - at.Y) * (near.Y - at.Y));

                        if (distance > aperture)
                        {
                            continue;
                        }
                    }

                    double area = (box.Max.X - box.Min.X) * (box.Max.Y - box.Min.Y);

                    if (distance < least - within || (distance <= least + within && area < smallest))
                    {
                        least = distance;
                        smallest = area;
                        found = DefinitionHandle(levels[levels.Count - 1].Insert, entity.Handle);
                    }
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    // An object that cannot be placed is not one the pick can reach.
                }
            }

            return found;
        }

        /// <summary>How far a point is from a box, in the plane: nought inside it or on it.</summary>
        private static double DistanceToBox(GeoAabb3 box, GeoPoint2 at)
        {
            double dx = Math.Max(Math.Max(box.Min.X - at.X, at.X - box.Max.X), 0.0);
            double dy = Math.Max(Math.Max(box.Min.Y - at.Y, at.Y - box.Max.Y), 0.0);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// The objects of the block a reference chain edits that a window or a crossing takes, as REFEDIT's "Prompt to select
        /// nested objects" takes them when the point picked reaches no object and a second corner is given: the corners drawn from
        /// left to right make a window, taking the objects whose box, put where the reference draws it, lies wholly inside; from
        /// right to left a crossing, taking those whose box meets it.
        /// </summary>
        /// <param name="chain">The handles of the references, outermost first, as <see cref="CadRefEditLevel.Chain"/> has them.</param>
        /// <param name="first">The first corner, in the drawing.</param>
        /// <param name="opposite">The opposite corner, in the drawing.</param>
        /// <returns>The handles of the objects, in the order of the block; none for a chain that does not name a reference.</returns>
        public IReadOnlyList<string> FindRefEditObjects(
            IReadOnlyList<string> chain,
            GeoPoint2 first,
            GeoPoint2 opposite
        )
        {
            var found = new List<string>();

            if (!ResolveChain(chain, out List<RefLevel> levels, out _) || levels[levels.Count - 1].Content == null)
            {
                return found;
            }

            GeoTransform3 placing = ChainTransform(levels);
            bool window = opposite.X >= first.X;
            double minX = Math.Min(first.X, opposite.X);
            double maxX = Math.Max(first.X, opposite.X);
            double minY = Math.Min(first.Y, opposite.Y);
            double maxY = Math.Max(first.Y, opposite.Y);

            foreach (DxfEntity entity in Candidates(levels[levels.Count - 1].Drawn, RefEditAttributeDefinitions))
            {
                try
                {
                    GeoAabb3 box = CadSolids.ExtentsOf(entity, placing);

                    if (box.IsEmpty)
                    {
                        continue;
                    }

                    bool inside = box.Min.X >= minX && box.Max.X <= maxX && box.Min.Y >= minY && box.Max.Y <= maxY;
                    bool meets = box.Max.X >= minX && box.Min.X <= maxX && box.Max.Y >= minY && box.Min.Y <= maxY;

                    if (window ? inside : meets)
                    {
                        found.Add(DefinitionHandle(levels[levels.Count - 1].Insert, entity.Handle));
                    }
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    // An object that cannot be placed is not one the box can take.
                }
            }

            return found;
        }

        /// <summary>
        /// Opens the in-place edit of a reference, as REFEDIT: the objects of its block copied into the drawing where the
        /// reference draws them, the working set. One undo step while the session lasts. The objects the reference's placing
        /// cannot hold (a circle under a scale unlike along its axes) are left in the block.
        /// </summary>
        /// <param name="chain">The handles of the references: the one in a space first, then, to edit a nested reference, each
        /// reference nested in the block of the one before it, as <see cref="FindRefEditLevels"/> gives them.</param>
        /// <param name="objects">The handles of the objects of the block to take, as "Prompt to select nested objects" does; null
        /// takes every object, as "Automatically select all nested objects" does.</param>
        /// <returns>What came of it: refused where an edit is open already, the Block Editor is, a command's group of edits is, the
        /// chain names no reference, or the block is an external reference, anonymous (a dynamic block's, a dimension's), an array
        /// or has no object to edit.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the chain is null.</exception>
        public CadEditResult OpenRefEdit(IReadOnlyList<string> chain, IReadOnlyList<string> objects)
        {
            ThrowIfInObjectHandler(nameof(OpenRefEdit));
            return OpenRefEditCore(chain, objects, arraySource: false);
        }

        /// <summary>Opens in-place source editing for an associative array item (ARRAYEDIT Source), reusing the REFEDIT working-set machinery.</summary>
        internal CadEditResult OpenArraySourceEdit(IReadOnlyList<string> chain) =>
            OpenRefEditCore(chain, null, arraySource: true);

        /// <summary>
        /// The record of a reference edit opened on a block: the references that place it draw it without the objects the copies
        /// stand for. Where the block is in this drawing only they are drawn again (<see cref="CadEditRecord.RedrawsUsersOfBlock"/>);
        /// any other makes every space draw again.
        /// </summary>
        private static CadEditRecord OpenedRecord(string block, bool inThisDrawing) =>
            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Reference edit", null, block) // not translated: the name of an edit, read by programs
            {
                RedrawsUsersOfBlock = inThisDrawing,
            };

        private CadEditResult OpenRefEditCore(
            IReadOnlyList<string> chain,
            IReadOnlyList<string> objects,
            bool arraySource
        )
        {
            if (chain == null)
            {
                throw new ArgumentNullException(nameof(chain));
            }

            if (_blockEditor != null)
            {
                return CadEditResult.Refuse(CadBlockEditor.NotAllowedSaid);
            }

            if (_refEdit != null)
            {
                return CadEditResult.Refuse(_refEdit.NotAllowedFor(arraySource ? "ARRAYEDIT" : "REFEDIT"));
            }

            if (_groupDepth > 0)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.a-command-is-running-end-it"));
            }

            if (!ResolveChain(chain, out List<RefLevel> levels, out string refusal))
            {
                return CadEditResult.Refuse(refusal);
            }

            CadSpace host = FindSpace(levels[0].Insert.Handle);
            RefLevel last = levels[levels.Count - 1];
            DxfBlockTableRecord block = last.Block;

            if (host == null || host.IsBlockEditor)
            {
                return CadEditResult.Refuse(CadRefEdit.NotAValidReference);
            }

            if (levels.Exists(l => l.Insert is DxfMInsertBlock))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.a-block-array-cannot-be-edited"));
            }

            if (levels.Exists(l => l.Insert.BlockTableRecord == null))
            {
                return CadEditResult.Refuse(CadRefEdit.NotAValidReference);
            }

            string notEditable = XrefRefusal(levels);

            if (notEditable != null)
            {
                return CadEditResult.Refuse(notEditable);
            }

            if (!arraySource && levels.Exists(l => l.Block.IsAnonymous))
            {
                return CadEditResult.Refuse(
                    block.Name.StartsWith("*D", StringComparison.OrdinalIgnoreCase)
                    || block.Name.StartsWith("*T", StringComparison.OrdinalIgnoreCase)
                        ? CadRefEdit.DimensionOrTable
                        : CadRefEdit.Anonymous
                );
            }

            if (levels.Exists(l => !IsUniform(l.Insert.ScaleFactors)))
            {
                return CadEditResult.Refuse(CadRefEdit.NonUniform);
            }

            if (Database.NamedObjectsDictionary == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.this-drawing-cannot-hold-an-in"));
            }

            GeoTransform3 placing = ChainTransform(levels);

            if (!placing.TryGetInverse(out _))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-references-scale-cannot-be-undone"));
            }

            List<DxfEntity> taken = Candidates(last.Content, RefEditAttributeDefinitions).ToList();

            if (objects != null)
            {
                var wanted = new HashSet<string>(
                    objects.Select(h => DefinitionHandle(last.Insert, h)),
                    StringComparer.OrdinalIgnoreCase
                );
                taken = taken.Where(e => wanted.Contains(e.Handle)).ToList();
            }

            // A leader brings its note: a copy of the leader alone points to none, and saved back in its place would let go of it.
            if (objects != null)
            {
                var notes = new HashSet<string>(
                    taken.OfType<DxfLeader>().Select(l => l.AnnotationHandle).Where(h => h != null),
                    StringComparer.OrdinalIgnoreCase
                );
                notes.ExceptWith(taken.Select(e => e.Handle));

                if (notes.Count > 0)
                {
                    taken.AddRange(
                        Candidates(last.Content, RefEditAttributeDefinitions).Where(e => notes.Contains(e.Handle))
                    );
                }
            }

            // A framed text's border polyline is part of it and joins no working set.
            taken.RemoveAll(CadTextBorders.IsBorder);

            // The copies are made in the order the block draws its objects in, so that they are drawn as it draws them.
            if (last.Content.DrawOrderTable != null)
            {
                var places = DrawnOrderOf(last.Content)
                    .Select((entity, at) => new KeyValuePair<DxfEntity, int>(entity, at))
                    .ToDictionary(p => p.Key, p => p.Value);
                taken = taken.OrderBy(e => places.TryGetValue(e, out int at) ? at : int.MaxValue).ToList();
            }

            if (taken.Count == 0)
            {
                return CadEditResult.Refuse(CadRefEdit.NoObjects);
            }

            EnsureStart();
            int start = _position;
            ulong first = HandseedOf(Database);
            bool unique = last.IsExternal && RefEditUniqueNames;

            // A block of this drawing is drawn without its originals by the references that place it and nothing else changes in what
            // is drawn; the objects of an external reference are hidden in the drawing read from its file, which is drawn whole.
            bool inThisDrawing = !levels.Exists(l => l.IsExternal);

            // The *U blocks of a dynamic block draw without the originals too, so every space is drawn again.
            bool usersOnly = inThisDrawing && !block.IsDynamicBlock;
            var header = new RefEditHeader(
                block.Name,
                first,
                chain.ToArray(),
                RefEditLocksObjects,
                RefEditAttributeDefinitions,
                unique,
                last.IsExternal,
                arraySource,
                last.IsExternal ? StampOf(last.Xref.FullPath) : string.Empty
            );
            var pairs = new List<RefEditPair>();
            int skipped = 0;
            IReadOnlyList<string> leftOut = Array.Empty<string>();
            CadEditResult result = ApplyEdit(
                arraySource ? "ARRAYEDIT" : "REFEDIT",
                new[] { OpenedRecord(block.Name, usersOnly) },
                s =>
                {
                    pairs.Clear();
                    skipped = 0;

                    if (last.IsExternal)
                    {
                        CopyFromXref(s, host, last, taken, placing, unique, pairs, out skipped);
                        leftOut = s.Database.CopyWarnings;
                    }
                    else
                    {
                        var copied = new List<KeyValuePair<DxfEntity, DxfEntity>>(taken.Count);

                        foreach (DxfEntity source in taken)
                        {
                            DxfEntity copy;

                            try
                            {
                                copy = CadDefinitionWords.Moved(this, source, placing, host.Block.IsLayout);
                            }
                            catch (Exception exception)
                                when (exception is ArgumentException
                                    || exception is InvalidOperationException
                                    || exception is NotSupportedException
                                )
                            {
                                skipped++;
                                continue;
                            }

                            s.Append(host, copy);
                            CadEntityCopy.KeepClip(copy, source);
                            copied.Add(new KeyValuePair<DxfEntity, DxfEntity>(source, copy));
                            pairs.Add(new RefEditPair(copy.Handle, source.Handle, false));
                        }

                        TieAsCopied(s, host.Block, copied);
                    }

                    if (pairs.Count == 0)
                    {
                        throw new InvalidOperationException(CadRefEdit.NoObjects);
                    }

                    WriteRefEdit(s.Database, header, pairs);
                }
            );

            if (!result.Succeeded)
            {
                return result;
            }

            // What a list kept from before drew of the block being edited, it drew with no original hidden.
            ForgetEarlierDisplays();
            _refEdit = new CadRefEdit(this, header, start, _position)
            {
                Skipped = skipped,
                LeftOut = leftOut,
                XrefFile = last.Xref?.FullPath,
                FormatNotice = last.IsExternal ? FormatNoticeOf(last.Xref.Database) : null,
            };
            Selection.Clear();

            // The step announced itself before the edit was open, so the spaces are drawn again now that the references draw the block without the copies.
            Announce(CadChangeKind.Edit, "REFEDIT", new[] { OpenedRecord(block.Name, inThisDrawing) });
            GeometryHelperLog.Info(
                "CadDocument: REFEDIT opened "
                    + block.Name
                    + " with "
                    + pairs.Count.ToString(CultureInfo.InvariantCulture)
                    + " objects."
            );
            RefEditChanged?.Invoke(this, EventArgs.Empty);
            return result;
        }

        /// <summary>
        /// Adds objects of the drawing to the working set, as REFSET Add: they are written into the block when the edit is
        /// saved, and the objects of the block that were taken out of the set (<see cref="RemoveFromRefEdit"/>) go back into it.
        /// Objects that are in the set already, are not in the space the reference stands in, are the reference itself, or are
        /// references of the block being edited or of a block that places it (they would make it place itself) are left out.
        /// One undo step.
        /// </summary>
        /// <param name="handles">The handles of the objects.</param>
        /// <returns>What came of it: refused where no edit is open or a command's group of edits is; done with no record where no
        /// object could be added.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        public CadEditResult AddToRefEdit(IReadOnlyList<string> handles)
        {
            ThrowIfInObjectHandler(nameof(AddToRefEdit));

            string refused = RefEditRefused(handles);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            RefEditHeader header = _refEdit.Header;
            List<RefEditPair> pairs = ReadRefEditPairs(Database, out _);
            CadSpace host = FindSpace(header.Chain[0]);

            // The block the edit writes back to: an INSERT of it, or of a block that places it, would make it place itself.
            string edited = EditedBlockName(header);

            // An object made during the edit is in the set already, with no pair of its own until REFSET Remove writes a released one.
            var madeNow = new HashSet<string>(
                ObjectsMadeDuringEdit(header, HostsOf(pairs)).Select(e => e.Handle),
                StringComparer.OrdinalIgnoreCase
            );
            var added = new List<RefEditPair>();
            var back = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in handles.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                DxfEntity entity = FindEntity(handle);

                if (
                    entity == null
                    || host == null
                    || !ReferenceEquals(FindSpace(handle), host)
                    || string.Equals(handle, header.Chain[0], StringComparison.OrdinalIgnoreCase)
                    || madeNow.Contains(handle)
                    || (entity is DxfBlockReference reference && PlacesEdited(reference, edited))
                )
                {
                    continue;
                }

                int at = pairs.FindIndex(p => string.Equals(p.Host, handle, StringComparison.OrdinalIgnoreCase));

                if (at < 0)
                {
                    added.Add(new RefEditPair(entity.Handle, RefEditPair.None, false));
                }
                else if (pairs[at].Released)
                {
                    back.Add(handle);
                }
            }

            if (added.Count == 0 && back.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return ApplyEdit(
                "REFSET",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Working set", null, header.Name) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = true,
                    },
                },
                s =>
                {
                    List<RefEditPair> now = ReadRefEditPairs(s.Database, out _);

                    for (int i = now.Count - 1; i >= 0; i--)
                    {
                        if (!back.Contains(now[i].Host))
                        {
                            continue;
                        }

                        // An object made during the edit is in the set with no pair; one the edit copied or the drawing had has its pair back.
                        if (now[i].Original == RefEditPair.None && MadeDuringEdit(header, now[i].Host))
                        {
                            now.RemoveAt(i);
                        }
                        else
                        {
                            now[i] = new RefEditPair(now[i].Host, now[i].Original, false);
                        }
                    }

                    now.AddRange(added);
                    WriteRefEdit(s.Database, header, now);
                }
            );
        }

        /// <summary>
        /// Takes objects out of the working set, as REFSET Remove: they stay in the drawing as its own objects, and the objects of
        /// the block they came from leave the block when the edit is saved, and come back to it if the edit is discarded; an object
        /// added to the set from the drawing is simply the drawing's again. Objects not in the set are left out. One undo step.
        /// </summary>
        /// <param name="handles">The handles of the objects.</param>
        /// <returns>What came of it: refused where no edit is open or a command's group of edits is; done with no record where no
        /// object was in the set.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        public CadEditResult RemoveFromRefEdit(IReadOnlyList<string> handles)
        {
            ThrowIfInObjectHandler(nameof(RemoveFromRefEdit));

            string refused = RefEditRefused(handles);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            RefEditHeader header = _refEdit.Header;
            var leaving = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            List<RefEditPair> pairs = ReadRefEditPairs(Database, out _);

            List<string> fresh = ObjectsMadeDuringEdit(header, HostsOf(pairs))
                .Where(e => leaving.Contains(e.Handle))
                .Select(e => e.Handle)
                .ToList();

            if (fresh.Count == 0 && !pairs.Exists(p => !p.Released && leaving.Contains(p.Host)))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return ApplyEdit(
                "REFSET",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Working set", null, header.Name) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = true,
                    },
                },
                s =>
                {
                    var kept = new List<RefEditPair>();

                    foreach (RefEditPair pair in ReadRefEditPairs(s.Database, out _))
                    {
                        if (pair.Released || !leaving.Contains(pair.Host))
                        {
                            kept.Add(pair);
                        }
                        else if (pair.Original != RefEditPair.None)
                        {
                            kept.Add(new RefEditPair(pair.Host, pair.Original, true));
                        }
                    }

                    // An object made during the edit is released by a pair of its own, which the close leaves out.
                    kept.AddRange(fresh.Select(h => new RefEditPair(h, RefEditPair.None, true)));
                    WriteRefEdit(s.Database, header, kept);
                }
            );
        }

        /// <summary>Whether the scale factors of a reference are equal in size, as REFEDIT asks; a factor below nought only mirrors.</summary>
        private static bool IsUniform(GeoVector3 scale)
        {
            double x = Math.Abs(scale.X);
            double y = Math.Abs(scale.Y);
            double z = Math.Abs(scale.Z);
            double most = Math.Max(x, Math.Max(y, z));
            return Math.Abs(x - y) <= 1E-9 * most && Math.Abs(x - z) <= 1E-9 * most;
        }

        /// <summary>Whether the block of the reference a chain ends in holds attribute definitions, which REFEDIT asks about.</summary>
        internal bool RefEditBlockHasAttributeDefinitions(IReadOnlyList<string> chain) =>
            ResolveChain(chain, out List<RefLevel> levels, out _)
            && levels[levels.Count - 1].Content != null
            && levels[levels.Count - 1].Content.OfType<DxfAttributeDefinition>().Any(e => !e.IsErased);

        /// <summary>
        /// The full path of the file a chain's external reference was read from, when its drawing is not as it was read: changed
        /// on disk since, which REFEDIT of it says must be reloaded first (AutoCAD's "Xref may have changed and must be
        /// reloaded"); null for a chain that ends in a block, in a reference whose file is as it was read, or in none.
        /// </summary>
        internal string RefEditXrefToReload(IReadOnlyList<string> chain) =>
            ResolveChain(chain, out List<RefLevel> levels, out _)
            && levels[levels.Count - 1].Xref != null
            && levels[levels.Count - 1].Xref.HasChanged
                ? levels[levels.Count - 1].Xref.FullPath
                : null;

        /// <summary>
        /// Why the chain's references cannot be edited in place, in AutoCAD 2021's words, as far as external references go; null
        /// where they can. A reference whose file is unloaded, not found or cannot be read is not editable, and neither is a block
        /// of a drawing an external reference names; the one the edit is on must be no more changed on disk since it was read, and
        /// the file must have no lock of another AutoCAD (a <c>.dwl</c> file beside it).
        /// </summary>
        private string XrefRefusal(List<RefLevel> levels)
        {
            for (int i = 0; i < levels.Count; i++)
            {
                RefLevel level = levels[i];

                if (level.IsExternal && level.Xref == null)
                {
                    return CadRefEdit.XrefNotEditable(level.Insert.BlockTableRecord.PathName);
                }

                if (i > 0 && levels[i - 1].IsExternal && !level.IsExternal)
                {
                    return CadRefEdit.XrefBlockNotEditable;
                }
            }

            RefLevel last = levels[levels.Count - 1];

            if (!last.IsExternal)
            {
                return null;
            }

            if (last.Xref.HasChanged)
            {
                return CadRefEdit.XrefChanged(last.Xref.FullPath);
            }

            if (last.Xref.Database != null && !last.Xref.Database.XrefEditEnabled)
            {
                return CadRefEdit.XrefNotEditable(last.Insert.BlockTableRecord.PathName);
            }

            foreach (string extension in new[] { ".dwl", ".dwl2" })
            {
                string locked = System.IO.Path.ChangeExtension(last.Xref.FullPath, extension);

                if (System.IO.File.Exists(locked))
                {
                    return CadRefEdit.XrefLocked(last.Xref.FullPath);
                }
            }

            return null;
        }

        /// <summary>
        /// What AutoCAD 2021 says when the drawing an external reference names is of an older release than this one: that its
        /// file is saved in its own release. Null for a drawing of the same or a later release.
        /// </summary>
        private string FormatNoticeOf(DxfDatabase referenced)
        {
            int theirs = DxfVersions.Number(referenced.Version);
            int ours = DxfVersions.Number(Database.Version);
            return theirs > 0 && ours > 0 && theirs < ours ? CadRefEdit.XrefOlderFormat : null;
        }

        /// <summary>
        /// What REFCLOSE Save will write into the block, for the lines AutoCAD says after it: the objects of the working set that
        /// came from the drawing (added), the objects of the block erased or taken out of the set (removed), and the references of
        /// the block drawn anew (updated).
        /// </summary>
        internal void RefEditSaveCounts(out int added, out int removed, out int updated)
        {
            added = 0;
            removed = 0;
            updated = 0;

            if (_refEdit == null || !ResolveChain(_refEdit.Header.Chain, out List<RefLevel> levels, out _))
            {
                return;
            }

            RefLevel last = levels[levels.Count - 1];
            DxfBlockTableRecord block = last.Block;
            var originals = new HashSet<string>(
                (last.Content ?? block).Where(e => !e.IsErased && e.Handle != null).Select(e => e.Handle),
                StringComparer.OrdinalIgnoreCase
            );

            List<RefEditPair> pairs = ReadRefEditPairs(Database, out _);
            GeoTransform3 placing = ChainTransform(levels);

            // One that cannot be put into the block stays in the drawing and is not added.
            bool Goes(DxfEntity entity) =>
                DxfOcsTransform.IsIdentity(placing)
                || !placing.TryGetInverse(out GeoTransform3 inverse)
                || CadBodies.Goes(entity, inverse);

            foreach (RefEditPair pair in pairs)
            {
                DxfEntity host = pair.Released ? null : FindEntity(pair.Host);
                bool there = host != null;

                if (pair.Original == RefEditPair.None)
                {
                    added += there && Goes(host) ? 1 : 0;
                }
                else if (!there && originals.Contains(pair.Original))
                {
                    removed++;
                }
            }

            added += ObjectsMadeDuringEdit(_refEdit.Header, HostsOf(pairs)).Count(Goes);

            foreach (DxfBlockTableRecord record in last.Owner.BlockTable)
            {
                updated += record
                    .OfType<DxfBlockReference>()
                    .Count(r => !r.IsErased && ReferenceEquals(r.BlockTableRecord, block));
            }
        }

        /// <summary>Why the working set cannot be changed now; null where it can.</summary>
        private string RefEditRefused(IReadOnlyList<string> handles)
        {
            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            if (_refEdit == null)
            {
                return CadRefEdit.NotEditing;
            }

            return _groupDepth > 0 ? CadTexts.Get("error.document.a-command-is-running-end-it") : null;
        }

        /// <summary>
        /// Closes the in-place edit, as REFCLOSE: saved, each object of the working set written into the block as a new object put
        /// through the reference's transformation the other way and the object it came from erased (an object erased in the
        /// drawing leaves the block, one taken out of the set leaves it too), every reference of the block drawn anew; or
        /// discarded, the copies erased and the block as it was. The objects made while the edit ran are in the working set and are saved or erased with it, unless REFSET Remove took them out. The
        /// session's steps become one, "REFEDIT", which one undo takes back.
        /// </summary>
        /// <remarks>
        /// An external reference saved is written to its file, whole and in the version the file had, DWG or DXF, and read again,
        /// so that every reference of it draws the change; the objects of the file that are not in the working set are written as
        /// they were. Once its file is written the session cannot be taken back by undo, as the file cannot, so undo stops where
        /// it closed. A file that is gone, read only, locked or changed on disk since it was read refuses the save, the session
        /// still open to be saved again or discarded.
        /// </remarks>
        /// <param name="save">Whether the changes are saved; false discards them.</param>
        /// <returns>What came of it: refused where no edit is open or a command's group of edits is, or where the file of an
        /// external reference cannot be written (<c>** Failed to Saveback Xref file **</c>); failed, the session still
        /// open, where an object cannot be put back through the reference's placing or the file cannot be written.</returns>
        public CadEditResult CloseRefEdit(bool save)
        {
            ThrowIfInObjectHandler(nameof(CloseRefEdit));
            return CloseRefEditCore(save, arraySource: false);
        }

        /// <summary>Closes an active array source edit (ARRAYCLOSE / -ARRAYCLOSE), saving or discarding the working set back into the array's source block.</summary>
        internal CadEditResult CloseArraySourceEdit(bool save) => CloseRefEditCore(save, arraySource: true);

        private CadEditResult CloseRefEditCore(bool save, bool arraySource)
        {
            if (_refEdit == null || _refEdit.IsArraySource != arraySource)
            {
                return CadEditResult.Refuse(arraySource ? CadRefEdit.NotEditingArraySource : CadRefEdit.NotEditing);
            }

            if (_groupDepth > 0)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.a-command-is-running-end-it"));
            }

            CadRefEdit edit = _refEdit;
            RefEditHeader header = edit.Header;
            string name = header.Name;
            bool toFile = save && header.External;

            if (toFile)
            {
                string unwritable = XrefSaveRefusal(header);

                if (unwritable != null)
                {
                    return CadEditResult.Refuse(unwritable);
                }
            }

            List<string> notes = null;
            string closeName = arraySource ? "ARRAYCLOSE" : "REFCLOSE";
            string mergeName = arraySource ? "ARRAYEDIT" : "REFEDIT";

            // A block of this drawing, whose references stand in a space found now, is drawn again by its references and the copies
            // erased; the objects of an external reference, or a chain no longer found, make every space draw again.
            string hostSpace = FindSpace(header.Chain[0])?.Name;
            bool inThisDrawing =
                hostSpace != null
                && ResolveChain(header.Chain, out List<RefLevel> levels, out _)
                && !levels.Exists(l => l.IsExternal);
            var closing = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Reference edit", name, null) // not translated: the name of an edit, read by programs
            {
                RedrawsUsersOfBlock = inThisDrawing,
                Space = inThisDrawing ? hostSpace : null,
            };
            CadEditResult result = ApplyEdit(closeName, new[] { closing }, s =>
            {
                closing.RedrawnHandles.Clear();
                var replaced = new HashSet<DxfBlockTableRecord>();
                HashSet<DxfBlockTableRecord> drawn = DrawnByWorkingSet(s.Database, header);
                notes = WriteBack(s, header, save, closing.RedrawnHandles, replaced);
                PurgeUnnamed(s.Database, header, drawn, replaced);

                // The constraints on the copies erased go; those of the drawing's own objects in the same space stay.
                CadConstraints.FollowErased(this, closing.RedrawnHandles, notes);

                if (save && inThisDrawing && s.Database.BlockTable.Has(name))
                {
                    notes = notes ?? new List<string>();
                    CadConstraints.FollowSaved(this, s.Database.BlockTable[name], notes);
                }

                if (save && s.Database.BlockTable.Has(name) && s.Database.BlockTable[name].IsDynamicBlock)
                {
                    UpdateAnonymousBlocksOf(s.Database, name);
                }
            });

            if (!result.Succeeded)
            {
                return result;
            }

            var redrawn = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, name) // not translated: the name of an edit, read by programs
            {
                RedrawsUsersOfBlock = inThisDrawing,
            };
            Merge(edit.Start, mergeName, redrawn);

            if (toFile || edit.Resumed)
            {
                // The file written, or a session resumed from a file already in REFEDIT, cannot be taken back to before it.
                _undoLimit = Math.Max(_undoLimit, _position);
                ForgetUndoMarks();
            }

            RefEditNotes = (IReadOnlyList<string>)notes ?? Array.Empty<string>();
            _refEdit = null;
            ForgetEarlierDisplays();
            Selection.Clear();
            Announce(CadChangeKind.Edit, closeName, new[] { redrawn });
            GeometryHelperLog.Info(
                "CadDocument: " + closeName + " closed " + name + (save ? ", saved." : ", discarded.")
            );
            RefEditChanged?.Invoke(this, EventArgs.Empty);
            return result;
        }

        // The objects of a block in the order they are drawn in: by its draw order table, else as they stand in it.
        private static List<DxfEntity> DrawnOrderOf(DxfBlockTableRecord block) =>
            (block.DrawOrderTable?.GetFullDrawOrder() ?? (IEnumerable<DxfEntity>)block)
                .Where(e => !e.IsErased)
                .ToList();

        // The order a block draws its objects in, read before the save takes the working set's originals out, and given to
        // what comes back: where the block held a draw order table, or DRAWORDER turned the copies round. What comes back
        // takes the places of the originals, in the order the copies are drawn in; what is more than them goes on top.
        private sealed class RefEditOrder
        {
            private readonly DxfBlockTableRecord _block;
            private readonly List<DxfEntity> _was;
            private readonly bool _tabled;
            private readonly HashSet<DxfEntity> _taken = new HashSet<DxfEntity>();

            internal RefEditOrder(DxfBlockTableRecord block)
            {
                _block = block;
                _was = DrawnOrderOf(block);
                _tabled = block.DrawOrderTable != null;
            }

            internal void Takes(DxfEntity original)
            {
                if (original != null)
                {
                    _taken.Add(original);
                }
            }

            // The copies of the space, each with what it was saved as, in the order they were made.
            internal void Give(List<KeyValuePair<DxfEntity, DxfEntity>> saved)
            {
                if (saved.Count == 0 || !(saved[0].Key.Owner is DxfBlockTableRecord space))
                {
                    return;
                }

                var drawn = new Dictionary<DxfEntity, int>();

                foreach (DxfEntity entity in DrawnOrderOf(space))
                {
                    drawn[entity] = drawn.Count;
                }

                List<int> places = saved.Select(p => drawn.TryGetValue(p.Key, out int at) ? at : int.MaxValue).ToList();

                if (!_tabled && places.SequenceEqual(places.OrderBy(at => at)))
                {
                    return;
                }

                var backs = new Queue<DxfEntity>(
                    Enumerable.Range(0, saved.Count).OrderBy(i => places[i]).ThenBy(i => i).Select(i => saved[i].Value)
                );
                var order = new List<DxfEntity>();

                foreach (DxfEntity entity in _was)
                {
                    if (!_taken.Contains(entity))
                    {
                        order.Add(entity);
                    }
                    else if (backs.Count > 0)
                    {
                        order.Add(backs.Dequeue());
                    }
                }

                order.AddRange(backs);
                Put(order);
            }

            // MoveToTop keeps the order of what it moves among itself, so each run that already stands in order goes at once.
            private void Put(List<DxfEntity> order)
            {
                var at = new Dictionary<DxfEntity, int>();

                foreach (DxfEntity entity in DrawnOrderOf(_block))
                {
                    at[entity] = at.Count;
                }

                DxfDrawOrderTable table = _block.CreateDrawOrderTable();
                var run = new List<DxfEntity>();

                foreach (DxfEntity entity in order.Where(at.ContainsKey))
                {
                    if (run.Count > 0 && at[entity] < at[run[run.Count - 1]])
                    {
                        table.MoveToTop(run.ToArray());
                        run.Clear();
                    }

                    run.Add(entity);
                }

                if (run.Count > 0)
                {
                    table.MoveToTop(run.ToArray());
                }
            }
        }

        // The arrays of the block are tied to what took the places of their INSERTs and paths. One the working set holds as an
        // array is written as it stands there, so that what the edit changed of it stays. Where the set could not tie it to its
        // path (a reference scaled, or the path left in the block) and the array was not moved, it is tied there again and its
        // items follow the path. An array the set does not hold as one keeps the record and the items it had.
        private void RetieArrays(
            DxfDatabase database,
            DxfBlockTableRecord block,
            List<(string Handle, CadArrays.Record Record, DxfBlockTableRecord Items, GeoTransform3 Placed)> arrays,
            Dictionary<string, DxfEntity> backs,
            Dictionary<string, DxfEntity> originals,
            List<KeyValuePair<DxfEntity, DxfEntity>> saved,
            HashSet<string> taken
        )
        {
            var copies = saved.ToDictionary(p => p.Key.Handle, p => p.Value, StringComparer.OrdinalIgnoreCase);
            var held = arrays.ToDictionary(a => a.Handle, a => a, StringComparer.OrdinalIgnoreCase);
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<DxfEntity, DxfEntity> pair in saved)
            {
                if (
                    !(pair.Key is DxfBlockReference host && pair.Value is DxfBlockReference insert)
                    || !(CadArrays.Find(database, host) is CadArrays.Record record)
                )
                {
                    continue;
                }

                var was = held.Values.FirstOrDefault(a =>
                    backs.TryGetValue(a.Handle, out DxfEntity back) && back == insert
                );
                DxfEntity path = null;
                bool again = false;

                if (record.PathHandle != null)
                {
                    copies.TryGetValue(record.PathHandle, out path);
                }
                else if (
                    was.Record?.PathHandle != null
                    && !taken.Contains(was.Record.PathHandle)
                    && insert
                        .BlockTransform.Multiply(was.Placed.Inverse(Tolerance.Default))
                        .IsIdentity(Tolerance.Default)
                )
                {
                    // A path taken into the edit has a new object in its place; one left in the block is still there.
                    if (
                        !backs.TryGetValue(was.Record.PathHandle, out path)
                        && originals.TryGetValue(was.Record.PathHandle, out DxfEntity left)
                        && !left.IsErased
                    )
                    {
                        path = left;
                    }

                    again = path != null;
                }

                CadArrays.MoveInto(database, block, host, insert, path as DxfCurve);

                if (again && CadArrays.Find(database, insert) is CadArrays.Record tied)
                {
                    CadArrays.FollowPath(this, tied, insert);
                }

                if (was.Record != null)
                {
                    CadArrays.Release(database, was.Record);
                    written.Add(was.Handle);
                }
            }

            foreach ((string handle, CadArrays.Record record, DxfBlockTableRecord items, _) in arrays)
            {
                if (written.Contains(handle))
                {
                    continue;
                }

                if (backs.TryGetValue(handle, out DxfEntity back) && back is DxfBlockReference insert)
                {
                    DxfEntity path = null;

                    if (record.PathHandle != null)
                    {
                        // A path taken into the edit has a new object in its place; one left in the block is still there.
                        if (
                            !backs.TryGetValue(record.PathHandle, out path)
                            && originals.TryGetValue(record.PathHandle, out DxfEntity left)
                            && !left.IsErased
                        )
                        {
                            path = left;
                        }
                    }

                    insert.BlockTableRecord = items;
                    CadArrays.Retie(this, record, insert, path);
                }
                else
                {
                    CadArrays.Release(database, record);
                }
            }
        }

        // The ties among objects copied into the working set, or saved back out of it, are made among the copies, as a COPY's
        // are: an associative dimension and hatch to their objects, a leader to its note, an array to its path.
        private static void TieAsCopied(
            CadEditScope s,
            DxfBlockTableRecord into,
            IReadOnlyList<KeyValuePair<DxfEntity, DxfEntity>> set
        )
        {
            var copies = set.ToDictionary(p => p.Key.Handle, p => p.Value, StringComparer.OrdinalIgnoreCase);
            var originals = set.ToDictionary(p => p.Key.Handle, p => p.Key, StringComparer.OrdinalIgnoreCase);
            DxfEntity Original(string handle) => originals.TryGetValue(handle, out DxfEntity found) ? found : null;
            CadDimAssociation.TieCopies(copies, Original);
            CadHatchAssociation.TieCopies(copies, Original);
            CadLeaderNotes.TieCopies(set);
            CadArrays.ReassociateCopies(
                s.Database,
                into,
                set.Select(p => p.Key).ToList(),
                set.Select(p => p.Value).ToList()
            );
        }

        // An object of the working set put back into the block: a definition goes from the space into it.
        private void AppendBack(DxfDatabase database, DxfBlockTableRecord block, DxfEntity back)
        {
            using (CadDefinitionWords.Measuring(this, database, new[] { back }))
            {
                block.AppendEntity(back);
            }
        }

        // An object of the working set put in the place of its original in the block, its handle kept.
        private void HandOver(DxfDatabase database, DxfEntity original, DxfEntity back)
        {
            using (CadDefinitionWords.Measuring(this, database, new[] { back }))
            {
                original.HandOverTo(back, false, false);
            }
        }

        /// <summary>
        /// Writes the working set back into the block, or erases its copies, and takes the XRECORD out; run inside the closing edit.
        /// The handles of the copies and objects erased are added to <paramref name="erased"/>, where it is given.
        /// </summary>
        private List<string> WriteBack(
            CadEditScope s,
            RefEditHeader header,
            bool save,
            List<string> erased,
            HashSet<DxfBlockTableRecord> replaced
        )
        {
            DxfDatabase database = s.Database;

            if (!ResolveChain(header.Chain, out List<RefLevel> levels, out string refusal))
            {
                // Discarding only erases the working-set copies and removes the XRECORD, needing neither the reference nor its file.
                if (!save)
                {
                    return DiscardRefEdit(database, header, erased);
                }

                throw new InvalidOperationException(refusal);
            }

            if (levels[levels.Count - 1].IsExternal)
            {
                return WriteBackXref(database, header, levels, save, erased);
            }

            DxfBlockTableRecord block = levels[levels.Count - 1].Block;
            GeoTransform3 inverse = save ? BackFrom(ChainTransform(levels)) : null;
            var originals = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in block)
            {
                if (entity.Handle != null)
                {
                    originals[entity.Handle] = entity;
                }
            }

            var seenHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stay = new List<DxfEntity>();
            var saved = new List<KeyValuePair<DxfEntity, DxfEntity>>();
            // The arrays the block held, with the block of items and the placing of each, and the copies of the working set
            // saved back.
            var arrays =
                new List<(string Handle, CadArrays.Record Record, DxfBlockTableRecord Items, GeoTransform3 Placed)>();
            var finished = new List<DxfEntity>();
            var backs = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
            var order = save ? new RefEditOrder(block) : null;

            // The array the block held is tied to what takes its place once every object is back.
            void Array(DxfEntity original)
            {
                if (CadArrays.Find(database, original) is CadArrays.Record record)
                {
                    var insert = (DxfBlockReference)original;
                    arrays.Add((original.Handle, record, insert.BlockTableRecord, insert.BlockTransform));
                    replaced.UnionWith(CadArrays.BlocksOf(database, record, insert));
                }
            }

            foreach (RefEditPair pair in ReadRefEditPairs(database, out _))
            {
                if (pair.Host != null)
                {
                    seenHosts.Add(pair.Host);
                }

                DxfEntity host = FindEntity(pair.Host);
                DxfEntity original = null;

                if (pair.Original != RefEditPair.None)
                {
                    originals.TryGetValue(pair.Original, out original);
                    order?.Takes(original);
                }

                if (save)
                {
                    bool handedOver = false;

                    if (!pair.Released && host != null && !CadBodies.Goes(host, inverse))
                    {
                        stay.Add(host);
                    }
                    else if (!pair.Released && host != null)
                    {
                        DxfEntity back = CadDefinitionWords.MovedBack(this, host, inverse);

                        if (original is DxfTable was && back is DxfTable now)
                        {
                            CadTableEditor.UnscaleStyledWords(was, now, inverse);
                        }

                        // The actions and parameters of a dynamic block name its objects by handle: the object written back
                        // takes the place of its original, handle and all.
                        handedOver =
                            block.IsDynamicBlock
                            && original != null
                            && !original.IsErased
                            && original.GetType() == back.GetType();

                        if (handedOver)
                        {
                            Array(original);
                            HandOver(database, original, back);
                        }
                        else
                        {
                            AppendBack(database, block, back);
                        }

                        CadEntityCopy.KeepClip(back, host);
                        saved.Add(new KeyValuePair<DxfEntity, DxfEntity>(host, back));
                        finished.Add(host);

                        if (original != null)
                        {
                            backs[handedOver ? back.Handle : original.Handle] = back;
                        }
                    }

                    if (!handedOver && original != null && !original.IsErased)
                    {
                        Array(original);
                        original.Erase();
                    }
                }
                else if (host != null && ErasedOnDiscard(header, pair))
                {
                    CadArrays.ReleaseOf(database, host);
                    host.Erase();
                    erased?.Add(host.Handle);
                }
            }

            // The dimensions tied into the INSERTs of the block are tied to what took the places of their objects.
            CadDimAssociation.Rehandle(database, backs);

            var made = new List<DxfEntity>();

            foreach (DxfEntity added in ObjectsMadeDuringEdit(header, seenHosts))
            {
                if (save && !CadBodies.Goes(added, inverse))
                {
                    // It stays in the drawing: it cannot be put into the block's coordinates.
                    stay.Add(added);
                    continue;
                }

                if (save)
                {
                    DxfEntity back = CadDefinitionWords.MovedBack(this, added, inverse);
                    AppendBack(database, block, back);
                    CadEntityCopy.KeepClip(back, added);
                    saved.Add(new KeyValuePair<DxfEntity, DxfEntity>(added, back));
                }

                made.Add(added);
            }

            // What the working set ties is tied among what was saved, before it is erased; an array made while the edit was
            // open goes into the block as one, on its path where that went there too.
            var working = new HashSet<DxfEntity>(finished);
            TieAsCopied(s, block, saved.Where(p => !(p.Key is DxfBlockReference && working.Contains(p.Key))).ToList());
            if (save)
            {
                // The working set could tie an array to its path where the path was taken into it and nothing was scaled.
                var taken = new HashSet<string>(
                    ReadRefEditPairs(database, out _).Select(p => p.Original),
                    StringComparer.OrdinalIgnoreCase
                );

                if (!CadArrays.Rigid(inverse, out _))
                {
                    taken.Clear();
                }

                List<KeyValuePair<DxfEntity, DxfEntity>> set = saved.Where(p => working.Contains(p.Key)).ToList();
                RetieArrays(database, block, arrays, backs, originals, set, taken);
                order.Give(saved);
            }

            foreach (DxfEntity added in finished.Concat(made))
            {
                CadArrays.ReleaseOf(database, added);
                added.Erase();
                erased?.Add(added.Handle);
            }

            database.NamedObjectsDictionary.Remove(RefEditKey);
            return stay.Count == 0 ? null : new List<string> { CadBodies.Sentence(stay, "saved back") }; // not translated: the name of an edit, or a word a sentence is chosen by
        }

        // The blocks the objects of an edit draw with, and those nested in them: of the copies of the working set, one erased
        // or exploded while it was open too, and of the objects made in it. Read before the close erases them.
        private HashSet<DxfBlockTableRecord> DrawnByWorkingSet(DxfDatabase database, RefEditHeader header)
        {
            var drawn = new HashSet<DxfBlockTableRecord>();
            HashSet<string> hosts = HostsOf(ReadRefEditPairs(database, out _));
            var left = new Stack<DxfEntity>(
                hosts.Select(FindKept).Where(e => e != null).Concat(ObjectsMadeDuringEdit(header, hosts))
            );

            while (left.Count > 0)
            {
                if (!(left.Pop() is DxfBlockReference insert))
                {
                    continue;
                }

                var blocks = new List<DxfBlockTableRecord> { insert.BlockTableRecord };

                // An array names the block of a replaced item that is erased in its record alone.
                if (!insert.IsErased && CadArrays.Find(database, insert) is CadArrays.Record record)
                {
                    blocks.AddRange(CadArrays.BlocksOf(database, record, insert));
                }

                foreach (DxfBlockTableRecord block in blocks)
                {
                    if (block != null && drawn.Add(block))
                    {
                        foreach (DxfEntity nested in block)
                        {
                            left.Push(nested);
                        }
                    }
                }
            }

            return drawn;
        }

        // The unnamed blocks a closed edit leaves with nothing to name them are erased: those it made for its working set, as
        // the items of the arrays copied into it, and those of the arrays of the block that the copies took the places of. One
        // made in the meantime that no object of the set draws with, as a routine makes one to insert later, stays. The items
        // block of an array names its source block, so it is asked again until nothing more is free.
        private static void PurgeUnnamed(
            DxfDatabase database,
            RefEditHeader header,
            HashSet<DxfBlockTableRecord> drawn,
            HashSet<DxfBlockTableRecord> replaced
        )
        {
            List<DxfDBObject> left = database
                .BlockTable.Where(b =>
                    !b.IsErased
                    && b.Name.StartsWith("*U", StringComparison.OrdinalIgnoreCase)
                    && (replaced.Contains(b) || (drawn.Contains(b) && MadeDuringEdit(header, b.Handle)))
                )
                .ToList<DxfDBObject>();

            while (left.Count > 0)
            {
                var free = new HashSet<DxfDBObject>(database.Purge(left));

                if (free.Count == 0)
                {
                    return;
                }

                foreach (DxfBlockTableRecord block in left.Where(free.Contains))
                {
                    block.Erase();
                }

                left.RemoveAll(free.Contains);
            }
        }

        /// <summary>
        /// The objects made while an edit ran, as AutoCAD 2021 joins them to the working set: those of the space that holds the
        /// reference whose handle the session gave (a handle at or past the first it gave) that no pair of the edit names, in the
        /// order the space holds them. Drawn, copied, offset, mirrored or exploded during the edit, they go into the block or the
        /// file on Save and are erased on Discard.
        /// </summary>
        /// <param name="header">The settings of the edit.</param>
        /// <param name="hosts">The handles of the objects the pairs of the edit name.</param>
        /// <returns>The objects, not yet erased; empty where the space or the reference is gone.</returns>
        private List<DxfEntity> ObjectsMadeDuringEdit(RefEditHeader header, HashSet<string> hosts)
        {
            var made = new List<DxfEntity>();
            CadSpace hostSpace = FindSpace(header.Chain[0]);

            if (hostSpace == null)
            {
                return made;
            }

            string edited = null;
            bool resolved = false;

            foreach (DxfEntity added in hostSpace.Block.Where(e => !e.IsErased))
            {
                if (
                    added.Handle == null
                    || hosts.Contains(added.Handle)
                    || string.Equals(added.Handle, header.Chain[0], StringComparison.OrdinalIgnoreCase)
                    || !MadeDuringEdit(header, added.Handle)
                )
                {
                    continue;
                }

                // An INSERT of the block being edited, or of one that places it, would make the block place itself: it stays in the drawing.
                if (added is DxfBlockReference reference)
                {
                    if (!resolved)
                    {
                        edited = EditedBlockName(header);
                        resolved = true;
                    }

                    if (PlacesEdited(reference, edited))
                    {
                        continue;
                    }
                }

                made.Add(added);
            }

            return made;
        }

        /// <summary>The name of the block, or of the external reference's block, the edit is on; null where the chain no longer resolves.</summary>
        private string EditedBlockName(RefEditHeader header) =>
            ResolveChain(header.Chain, out List<RefLevel> levels, out _) ? levels[levels.Count - 1].Block.Name : null;

        /// <summary>Whether an INSERT is of the edited block or of a block that places it.</summary>
        private bool PlacesEdited(DxfBlockReference reference, string edited) =>
            edited != null
            && CadCommands.Places(
                Database,
                CadDynamicBlocks.NameOf(reference),
                edited,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            );

        /// <summary>Whether a handle is one the session gave, at or past the first it gave.</summary>
        private static bool MadeDuringEdit(RefEditHeader header, string handle) =>
            ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong number)
            && number >= header.FirstNewHandle;

        /// <summary>
        /// Whether Discard erases the object a pair names in the drawing: a copy of an object of the block always, an object the
        /// session made while it is in the working set; one taken in from the drawing by REFSET, or taken out again, stays.
        /// </summary>
        private static bool ErasedOnDiscard(RefEditHeader header, RefEditPair pair) =>
            pair.Original != RefEditPair.None || (!pair.Released && MadeDuringEdit(header, pair.Host));

        /// <summary>The handles of the objects the pairs of an edit name as the copies it made.</summary>
        private static HashSet<string> HostsOf(IEnumerable<RefEditPair> pairs) =>
            new HashSet<string>(pairs.Where(p => p.Host != null).Select(p => p.Host), StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Why the file of the external reference being edited cannot be written, in AutoCAD 2021's words
        /// (<c>** Failed to Saveback Xref file **</c>); null where it can: the file is gone, read only, held by another program,
        /// or changed on disk since the edit read it (which the words of REFEDIT say must be reloaded).
        /// </summary>
        private string XrefSaveRefusal(RefEditHeader header)
        {
            if (!ResolveChain(header.Chain, out List<RefLevel> levels, out _))
            {
                return CadRefEdit.NotAValidReference;
            }

            CadXrefContent xref = levels[levels.Count - 1].Xref;

            if (xref == null)
            {
                return CadRefEdit.XrefSaveFailed;
            }

            if (xref.HasChanged)
            {
                return CadRefEdit.XrefChanged(xref.FullPath);
            }

            string longPath = CadSettingsFile.LongIfNeeded(xref.FullPath);

            if (!System.IO.File.Exists(longPath) || CadSettingsFile.IsReadOnly(longPath))
            {
                return CadRefEdit.XrefSaveFailed;
            }

            try
            {
                using (
                    new System.IO.FileStream(
                        longPath,
                        System.IO.FileMode.Open,
                        System.IO.FileAccess.ReadWrite,
                        System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete
                    )
                )
                {
                    return null;
                }
            }
            catch (Exception exception)
                when (exception is System.IO.IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException
                )
            {
                if (CadPaths.CanDelete(xref.FullPath))
                {
                    return null;
                }

                GeometryHelperLog.Warn("CadDocument: REFCLOSE cannot write " + xref.FullPath + ".", exception);
                return CadRefEdit.XrefSaveFailed;
            }
        }

        /// <summary>
        /// Copies the objects of the drawing an external reference names into this drawing's space where the reference draws
        /// them (<see cref="DxfDatabase.WblockCloneObjects(IEnumerable{DxfEntity}, DxfBlockTableRecord)"/>, with their layers, linetypes, styles and blocks, and the drawing
        /// they come from left as it is), each put through the placing of the chain; with unique names the layers the copies
        /// stand on are copies of their own, <c>$0$WALL</c> for WALL. An object the placing cannot hold is not copied, and
        /// counted.
        /// </summary>
        private static void CopyFromXref(
            CadEditScope s,
            CadSpace host,
            RefLevel last,
            List<DxfEntity> taken,
            GeoTransform3 placing,
            bool unique,
            List<RefEditPair> pairs,
            out int skipped
        )
        {
            skipped = 0;
            DxfDatabase hostDatabase = s.Database;
            DxfDatabase from = last.Xref.Database;
            var layersBefore = new HashSet<string>(
                hostDatabase.LayerTable.Select(l => l.Name),
                StringComparer.OrdinalIgnoreCase
            );
            IReadOnlyList<DxfEntity> copies;
            taken = WithWhatComesAlong(from, taken, host.Block);

            // The definitions of the block go into the space, and back when the edit is saved.
            using (CadDefinitionWords.Measuring(s.Document, hostDatabase, taken))
            {
                copies = CadBodies.Clone(from, taken, host.Block, placing, false, 1.0, out _);
            }
            var kept = new List<DxfEntity>(copies.Count);

            for (int i = 0; i < copies.Count && i < taken.Count; i++)
            {
                DxfEntity copy = copies[i];

                if (!copy.IsResident)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    copy.TransformBy(placing);
                    CadBodies.MoveTie(copy, placing);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    copy.Erase();
                    skipped++;
                    continue;
                }

                s.Added(host, copy);
                kept.Add(copy);
                pairs.Add(new RefEditPair(copy.Handle, taken[i].Handle, false));
            }

            CadArrays.FollowCopies(s.Document, kept);

            if (unique)
            {
                GiveUniqueLayers(hostDatabase, from, kept, layersBefore);
            }
        }

        /// <summary>
        /// The objects taken with those a copy of them brings along, the dimensions of their constraints and the text of a
        /// leader, so that each copy is known by the object of the file it stands for and goes back in its place; without the
        /// constraint dimensions whose geometry is not taken, which stay with it in the file.
        /// </summary>
        private static List<DxfEntity> WithWhatComesAlong(
            DxfDatabase from,
            List<DxfEntity> taken,
            DxfBlockTableRecord into
        )
        {
            from.File.ConstraintDimensions(
                into,
                taken.Select(e => e.Item).ToList(),
                out List<DxfItem> dimensions,
                out HashSet<DxfItem> left
            );
            List<DxfEntity> all = left == null ? taken : taken.Where(e => !left.Contains(e.Item)).ToList();
            var texts = new HashSet<string>(
                taken.OfType<DxfLeader>().Select(l => l.AnnotationHandle).Where(h => h != null),
                StringComparer.OrdinalIgnoreCase
            );
            texts.ExceptWith(taken.Select(e => e.Handle));
            return all.Concat((dimensions ?? new List<DxfItem>()).Select(DxfEntity.Of))
                .Concat(
                    texts.Count == 0
                        ? Enumerable.Empty<DxfEntity>()
                        : from.ModelSpace.Where(e => e.Handle != null && texts.Contains(e.Handle))
                )
                .ToList();
        }

        /// <summary>
        /// Puts each layer the copies stand on onto a layer of its own name, <c>$0$WALL</c> for WALL, the number raised past a
        /// name this drawing's layer table has: a copy of the reference's layer, its colour, linetype (where this drawing has it),
        /// lineweight, switches and plotting. Layer 0 and Defpoints stay as they are; so does a layer of a reference nested in the
        /// drawing (it has a | in it), and AutoCAD's own *ADSK_CONSTRAINTS, whose name no other can hold. The layer the copies
        /// brought under its own name is erased where no object stands on it now and this drawing had none before.
        /// </summary>
        private static void GiveUniqueLayers(
            DxfDatabase host,
            DxfDatabase from,
            List<DxfEntity> copies,
            HashSet<string> layersBefore
        )
        {
            var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity copy in copies)
            {
                string own = copy.Layer;

                if (
                    own == "0"
                    || string.Equals(own, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    || own.IndexOf('|') >= 0
                    || own.StartsWith("*", StringComparison.Ordinal)
                )
                {
                    continue;
                }

                if (!given.TryGetValue(own, out string unique))
                {
                    unique = UniqueName(host.LayerTable, own);
                    given[own] = unique;
                    var layer = new DxfLayerTableRecord { Name = unique };
                    host.LayerTable.Add(layer);

                    if (from.LayerTable.Has(own))
                    {
                        CopyLayerLook(from.LayerTable[own], layer, host);
                    }
                }

                copy.RenameLayer(unique);
            }

            foreach (string own in given.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                if (!layersBefore.Contains(own) && host.LayerTable.Has(own))
                {
                    try
                    {
                        DxfLayerTableRecord brought = host.LayerTable[own];

                        if (!brought.IsUsed)
                        {
                            brought.Erase();
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException || exception is InvalidOperationException)
                    {
                        // A layer that cannot be erased stays, as a layer an INSERT of the copies still draws on does.
                    }
                }
            }
        }

        /// <summary>The first of <c>$0$WALL</c>, <c>$1$WALL</c> and on that the table has no record of.</summary>
        private static string UniqueName(DxfSymbolTable table, string own)
        {
            for (int i = 0; ; i++)
            {
                string name = "$" + i.ToString(CultureInfo.InvariantCulture) + "$" + own;

                if (!table.Has(name))
                {
                    return name;
                }
            }
        }

        /// <summary>Gives a layer made in the drawing the look of the layer it copies: colour, linetype, lineweight, off, frozen, locked and plotted.</summary>
        private static void CopyLayerLook(DxfLayerTableRecord from, DxfLayerTableRecord to, DxfDatabase host)
        {
            try
            {
                to.Color = from.Color;
                to.LineWeight = from.LineWeight;
                to.IsFrozen = from.IsFrozen;
                to.IsLocked = from.IsLocked;
                to.IsOff = from.IsOff;
                to.IsPlottable = from.IsPlottable;

                if (host.LinetypeTable.Has(from.LinetypeName))
                {
                    to.LinetypeName = from.LinetypeName;
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                // A look this drawing's version cannot hold (a true colour in an old file) is left as the layer made it.
                GeometryHelperLog.Debug("CadDocument: a layer's look was not copied: " + exception.Message);
            }
        }

        /// <summary>
        /// Saves the working set of an edit of an external reference into the file it names, or discards it, as the closing edit
        /// of <see cref="CloseRefEdit"/>. Saved, the file is read afresh, each object of the working set copied into its model
        /// space put through the chain's placing the other way and the names it stands on (<c>$0$WALL</c>, <c>XREF|WALL</c>)
        /// turned into the file's own, the objects they came from erased, and the file written whole, as the version it had, over
        /// the old one; the references of it are read again. Either way the copies are erased from this drawing, the layers made
        /// for the session that nothing stands on now with them.
        /// </summary>
        /// <returns>The lines AutoCAD says after it: the symbols added to the file, how many references were updated, that it was reloaded.</returns>
        private List<string> WriteBackXref(
            DxfDatabase database,
            RefEditHeader header,
            List<RefLevel> levels,
            bool save,
            List<string> erased
        )
        {
            RefLevel last = levels[levels.Count - 1];
            List<RefEditPair> pairs = ReadRefEditPairs(database, out _);
            var notes = new List<string>();
            var hostEntities = new List<DxfEntity>();

            foreach (RefEditPair pair in pairs)
            {
                DxfEntity host = FindEntity(pair.Host);

                if (save && !pair.Released && host != null)
                {
                    hostEntities.Add(host);
                }
            }

            if (save)
            {
                hostEntities.AddRange(ObjectsMadeDuringEdit(header, HostsOf(pairs)));
                string path = last.Xref.FullPath;
                DxfDatabase file = CadDrawingFile.OpenAsStored(path);

                // The edit of a drawing of R12 was made on it as brought to a later version, whose handles may be new ones.
                DxfDatabase view = CadR12.AsCurrent(file, CancellationToken.None);

                // An edit taken up again from a saved drawing knows the objects of a changed file only by handles that
                // are the file's own: without them, or where the conversion gives others, it is not written.
                if (
                    header.FileStamp.Length > 0
                    && header.FileStamp != StampOf(path)
                    && (
                        file.ModelSpace.Any(entity => entity.Handle == null)
                        || (CadR12.IsConverted(view) && !SameHandles(file, view))
                    )
                )
                {
                    throw new InvalidOperationException(CadRefEdit.XrefChangedSinceEdit(path));
                }

                var before = SymbolNames(file);
                GeoTransform3 placing = ChainTransform(levels);

                // What cannot be put into the file's coordinates stays in the drawing, said.
                GeoTransform3 back = BackFrom(placing);
                List<DxfEntity> stay = hostEntities.Where(host => !CadBodies.Goes(host, back)).ToList();

                if (stay.Count > 0)
                {
                    hostEntities = hostEntities.Except(stay).ToList();
                    notes.Add(CadBodies.Sentence(stay, "saved back")); // not translated: the name of an edit, or a word a sentence is chosen by
                }

                if (CadR12.IsConverted(view))
                {
                    if (DrawnInAnotherOrder(view, pairs))
                    {
                        notes.Add(CadRefEdit.DrawOrderNotInR12);
                    }

                    file = SaveIntoR12(database, view, file, pairs, hostEntities, placing, before);
                    notes.AddRange(AddedSymbolLines(file, before));
                }
                else
                {
                    var originals = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                    foreach (DxfEntity entity in file.ModelSpace)
                    {
                        if (entity.Handle != null)
                        {
                            originals[entity.Handle] = entity;
                        }
                    }

                    GeoTransform3 inverse = BackFrom(placing);
                    var order = new RefEditOrder(file.ModelSpace);

                    // The constraints of the file come out first: an original erased would take them all along.
                    CadConstraintSet constraints = CadConstraints.TakeOut(file);

                    foreach (RefEditPair pair in pairs)
                    {
                        if (
                            pair.Original != RefEditPair.None
                            && originals.TryGetValue(pair.Original, out DxfEntity original)
                            && !original.IsErased
                        )
                        {
                            order.Takes(original);
                            CadTextBorders.EraseWith(file, original);
                            CadArrays.ReleaseOf(file, original);
                            original.Erase();
                        }
                    }

                    IReadOnlyList<DxfEntity> brought = Array.Empty<DxfEntity>();
                    IReadOnlyList<DxfEntity> copies =
                        hostEntities.Count == 0
                            ? Array.Empty<DxfEntity>()
                            : database.CloneWithConstraints(hostEntities, file.ModelSpace, inverse, out brought);

                    foreach (DxfEntity copy in copies.Concat(brought))
                    {
                        if (copy.IsResident)
                        {
                            copy.TransformBy(inverse);
                            CadBodies.MoveTie(copy, inverse);
                        }
                    }

                    // A table scaled back where it stands keeps no words of the scale it was opened at.
                    foreach (KeyValuePair<string, DxfEntity> pair in CopiesOf(pairs, originals, hostEntities, copies))
                    {
                        if (originals[pair.Key] is DxfTable was && pair.Value is DxfTable now)
                        {
                            CadTableEditor.UnscaleStyledWords(was, now, inverse);
                        }
                    }

                    notes.AddRange(hostEntities.Count == 0 ? Array.Empty<string>() : file.CopyWarnings);
                    CadArrays.FollowCopies(file, copies);
                    order.Give(
                        hostEntities.Zip(copies, (a, b) => new KeyValuePair<DxfEntity, DxfEntity>(a, b)).ToList()
                    );
                    GiveOwnNames(file, copies.Concat(brought).ToList(), before);
                    notes.AddRange(AddedSymbolLines(file, before));

                    if (constraints != null)
                    {
                        // The copies of a drawing older than R2000 held none, and scaled copies no lengths.
                        bool held = database.File.Supports(1015);
                        double scale = placing.Transform(new GeoVector3(1.0, 0.0, 0.0)).Length;
                        CadConstraints.PutBack(
                            this,
                            file,
                            constraints,
                            CopiesOf(pairs, originals, hostEntities, copies),
                            held,
                            held && Math.Abs(scale - 1.0) <= 1E-9
                        );
                    }
                }

                ThrowIfDryRun();
                WriteXrefFile(file, path);

                foreach (DxfEntity host in hostEntities)
                {
                    CadArrays.ReleaseOf(database, host);
                    host.Erase();
                    erased?.Add(host.Handle);
                }

                string name = header.Name;
                Xrefs.Forget(path);
                CadXrefContent reread = Xrefs.Read(path);

                // The layers of the reference the drawing holds as it brought them come anew from the file saved.
                if (levels.Count == 1 && reread.Database != null)
                {
                    CadXrefLayers.Bring(
                        database,
                        name,
                        reread.Database,
                        true,
                        Xrefs,
                        System.IO.Path.GetDirectoryName(path)
                    );
                }
            }
            else
            {
                return DiscardRefEdit(database, header, erased);
            }

            ErasePassingLayers(database, header);
            database.NamedObjectsDictionary.Remove(RefEditKey);
            return notes;
        }

        /// <summary>
        /// Saves the working set of an edit into the file of a reference of R12. The edit was made on <paramref name="view"/>,
        /// the file as brought to a later version, so each object of the file is known by the one at its place there. An object
        /// the edit left as it was stays as the file stores it; a changed or new one is written, a LWPOLYLINE as the POLYLINE
        /// R12 has. Refused, nothing changed, where the objects cannot be matched or one of them has no place in R12.
        /// </summary>
        private DxfDatabase SaveIntoR12(
            DxfDatabase database,
            DxfDatabase view,
            DxfDatabase file,
            List<RefEditPair> pairs,
            List<DxfEntity> hosts,
            GeoTransform3 placing,
            Dictionary<string, HashSet<string>> before
        )
        {
            List<DxfEntity> stored = file.ModelSpace.ToList();
            List<DxfEntity> made = view.ModelSpace.ToList();

            if (stored.Count != made.Count || stored.Where((entity, i) => !StandsFor(entity, made[i])).Any())
            {
                throw Unmatched();
            }

            var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < made.Count; i++)
            {
                places[made[i].Handle] = i;
            }

            GeoTransform3 inverse = BackFrom(placing);

            try
            {
                var viewNames = SymbolNames(view);
                List<DxfEntity> copies =
                    hosts.Count == 0
                        ? new List<DxfEntity>()
                        : database.WblockCloneObjects(hosts, view.ModelSpace).ToList();

                GiveOwnNames(view, copies, viewNames);
                var given = new Dictionary<DxfEntity, int>();

                for (int i = 0; i < hosts.Count; i++)
                {
                    given[hosts[i]] = i;
                }

                // The places in the file of the objects to be erased.
                var gone = new List<int>();
                var matched = new List<KeyValuePair<int, int>>();

                foreach (RefEditPair pair in pairs)
                {
                    if (pair.Original == RefEditPair.None)
                    {
                        continue;
                    }

                    if (!places.TryGetValue(pair.Original, out int place))
                    {
                        throw Unmatched();
                    }

                    DxfEntity host = FindEntity(pair.Host);

                    if (host != null && given.TryGetValue(host, out int at))
                    {
                        matched.Add(new KeyValuePair<int, int>(place, at));
                    }
                    else
                    {
                        gone.Add(place);
                    }
                }

                // Each original put where the reference draws it, as REFEDIT made its copy, so that only what the edit did
                // differs from the object of this drawing.
                IReadOnlyList<DxfEntity> rounds =
                    matched.Count == 0
                        ? Array.Empty<DxfEntity>()
                        : view.WblockCloneObjects(matched.Select(m => made[m.Key]).ToList(), view.ModelSpace);
                var kept = new HashSet<DxfEntity>();

                for (int i = 0; i < matched.Count; i++)
                {
                    DxfEntity round = rounds[i];
                    round.TransformBy(placing);
                    CadBodies.MoveTie(round, placing);

                    if (SameGroups(view, round, copies[matched[i].Value], places))
                    {
                        kept.Add(copies[matched[i].Value]);
                    }
                    else
                    {
                        gone.Add(matched[i].Key);
                    }
                }

                // The copies by the handles they have here: one converted below leaves its handle to what it becomes.
                List<string> handles = copies.Select(copy => copy.Handle).ToList();

                foreach (DxfEntity copy in copies.Where(copy => !kept.Contains(copy)))
                {
                    copy.TransformBy(inverse);
                    CadBodies.MoveTie(copy, inverse);
                }

                List<int> anew = Enumerable.Range(0, copies.Count).Where(i => !kept.Contains(copies[i])).ToList();
                List<DxfEntity> written = anew.Select(i => copies[i])
                    .Select(copy => copy is DxfPolyline polyline ? DxfPolylineConvert.Out(polyline, true) : copy)
                    .ToList();

                IReadOnlyList<DxfEntity> saved = Array.Empty<DxfEntity>();

                if (written.Count > 0)
                {
                    // A file without its TABLES or BLOCKS section is given them, so that what is added has its places.
                    DxfDatabase completed = file.CompletedR12();

                    if (!ReferenceEquals(completed, file))
                    {
                        file = completed;
                        stored = file.ModelSpace.ToList();

                        foreach (KeyValuePair<string, HashSet<string>> names in SymbolNames(file))
                        {
                            before[names.Key] = names.Value;
                        }
                    }

                    GiveR12Names(view, file);
                    GiveR12ApplicationNames(view, file, written);

                    // Lineweights and the like are left out as SAVEAS to R12 leaves them out; the blocks the file is to gain
                    // hold their polylines as R12 does.
                    foreach (DxfBlockTableRecord block in view.BlockTable.Where(b => !file.BlockTable.Has(b.Name)))
                    {
                        foreach (DxfPolyline polyline in block.OfType<DxfPolyline>().ToList())
                        {
                            DxfPolylineConvert.Out(polyline, true);
                        }
                    }

                    file.File.ReducesToR12 = true;
                    saved = view.WblockCloneObjects(written, file.ModelSpace);
                    file.File.ReducesToR12 = false;
                    GiveOwnNames(file, saved, before);
                    GiveTextStyleOverrides(file, written, saved);

                    foreach (KeyValuePair<int, int> match in matched)
                    {
                        int at = anew.IndexOf(match.Value);

                        if (at >= 0)
                        {
                            GiveVertexLayers(stored[match.Key], saved[at]);
                        }
                    }
                }

                // What each object a link of extended data can name stands for: the one of the file it came from.
                var origins = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<int, int> match in matched)
                {
                    origins[handles[match.Value]] = stored[match.Key];
                }

                List<DxfEntity> replaced = gone.Select(place => stored[place]).ToList();
                GiveLinks(written, saved, origins, matched, copies, handles, made, places, stored, replaced);

                foreach (DxfEntity original in replaced)
                {
                    if (!original.IsErased)
                    {
                        original.Erase();
                    }
                }

                return file;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                throw new InvalidOperationException(CadRefEdit.XrefSaveFailed + " " + exception.Message, exception);
            }
        }

        // Whether DRAWORDER put the objects of the set in another order than the file holds them in, which a file of R12 has
        // no table for: AutoCAD 2021 writes R12 in the order of the database.
        private bool DrawnInAnotherOrder(DxfDatabase view, List<RefEditPair> pairs)
        {
            var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in view.ModelSpace)
            {
                places[entity.Handle] = places.Count;
            }

            var set = new List<KeyValuePair<int, DxfEntity>>();

            foreach (RefEditPair pair in pairs)
            {
                if (
                    pair.Original != RefEditPair.None
                    && places.TryGetValue(pair.Original, out int place)
                    && FindEntity(pair.Host) is DxfEntity host
                )
                {
                    set.Add(new KeyValuePair<int, DxfEntity>(place, host));
                }
            }

            DxfDrawOrderTable table = set.Count < 2 ? null : FindSpace(set[0].Value.Handle)?.Block.DrawOrderTable;

            if (table == null)
            {
                return false;
            }

            var drawn = new Dictionary<DxfEntity, int>();

            foreach (DxfEntity entity in table.GetFullDrawOrder())
            {
                drawn[entity] = drawn.Count;
            }

            int last = -1;

            foreach (KeyValuePair<int, DxfEntity> pair in set.OrderBy(p => p.Key))
            {
                if (drawn.TryGetValue(pair.Value, out int at))
                {
                    if (at < last)
                    {
                        return true;
                    }

                    last = at;
                }
            }

            return false;
        }

        // The layers, linetypes, styles and blocks the file of R12 is to gain take names R12 holds, as SAVEAS to R12 gives
        // them: "New layer" is NEW_LAYER, with a number after it where the file or the edit has that name already. AutoCAD
        // 2021 refuses a file with a name it does not allow.
        private static void GiveR12Names(DxfDatabase view, DxfDatabase file)
        {
            Rename(view.LayerTable, file.LayerTable);
            Rename(view.LinetypeTable, file.LinetypeTable);
            Rename(view.TextStyleTable, file.TextStyleTable);
            Rename(view.DimStyleTable, file.DimStyleTable);
            Rename(view.BlockTable, file.BlockTable);

            static void Rename(DxfSymbolTable held, DxfSymbolTable stored)
            {
                foreach (DxfSymbolTableRecord record in held.Cast<DxfSymbolTableRecord>().ToList())
                {
                    string name = record.Name;

                    // A block without a name of its own, and a name of the reference's linetype or layer, are no user's.
                    if (name.Length == 0 || name[0] == '*' || name.IndexOf('|') >= 0 || stored.Has(name))
                    {
                        continue;
                    }

                    string cleaned = DxfVersionConverter.CleanR12Name(name, false);

                    if (string.Equals(cleaned, name, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string made = cleaned;

                    for (int number = 0; held.Has(made) || stored.Has(made); number++)
                    {
                        made = cleaned + number.ToString(CultureInfo.InvariantCulture);
                    }

                    record.Name = made;
                }
            }
        }

        // The handles the extended data of an object names (1005) outside AutoCAD's own, whose overrides name records of
        // the tables and go with their names.
        private static List<string> LinksOf(DxfEntity entity)
        {
            var links = new List<string>();
            bool own = false;

            foreach (DxfTypedValue group in entity.XData)
            {
                if (group.TypeCode == 1001)
                {
                    own = string.Equals(group.Value, "ACAD", StringComparison.OrdinalIgnoreCase);
                }
                else if (group.TypeCode == 1005 && !own)
                {
                    links.Add(group.Value);
                }
            }

            return links;
        }

        // Gives an object the handles of the objects its links are to name, one for one in the order it holds them; null
        // leaves a link as it is.
        private static void Relink(DxfEntity entity, List<string> names)
        {
            List<DxfTypedValue> data = entity.XData.ToList();
            bool own = false;
            bool changed = false;
            int at = 0;

            for (int i = 0; i < data.Count; i++)
            {
                if (data[i].TypeCode == 1001)
                {
                    own = string.Equals(data[i].Value, "ACAD", StringComparison.OrdinalIgnoreCase);
                }
                else if (data[i].TypeCode == 1005 && !own)
                {
                    if (at < names.Count && names[at] != null && names[at] != data[i].Value)
                    {
                        data[i] = new DxfTypedValue(1005, names[at]);
                        changed = true;
                    }

                    at++;
                }
            }

            if (changed)
            {
                entity.XData = data;
            }
        }

        // The links of the objects of the set, in the file: one to an object written anew names the new one, and one to an
        // object outside the set, which the copy of REFEDIT holds as null, names it still.
        private static void GiveLinks(
            List<DxfEntity> written,
            IReadOnlyList<DxfEntity> saved,
            Dictionary<string, DxfEntity> origins,
            List<KeyValuePair<int, int>> matched,
            List<DxfEntity> copies,
            List<string> handles,
            List<DxfEntity> made,
            Dictionary<string, int> places,
            List<DxfEntity> stored,
            List<DxfEntity> replaced
        )
        {
            var now = new Dictionary<string, DxfEntity>(origins, StringComparer.OrdinalIgnoreCase);

            var holders = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < copies.Count; i++)
            {
                holders[handles[i]] = copies[i];
            }

            for (int i = 0; i < written.Count; i++)
            {
                now[written[i].Handle] = saved[i];
                holders[written[i].Handle] = written[i];
            }

            var source = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<int, int> match in matched)
            {
                source[handles[match.Value]] = match.Key;
            }

            var dropped = new HashSet<DxfEntity>(replaced);
            var anew = new HashSet<DxfEntity>(saved);
            var inSet = new HashSet<int>(matched.Select(m => m.Key));

            foreach (KeyValuePair<string, DxfEntity> pair in now)
            {
                if (pair.Value.IsErased || !pair.Value.IsResident)
                {
                    continue;
                }

                List<string> names = LinksOf(holders[pair.Key]);

                if (names.Count == 0)
                {
                    continue;
                }

                List<string> originals = source.TryGetValue(pair.Key, out int place)
                    ? LinksOf(made[place])
                    : new List<string>();

                for (int i = 0; i < names.Count; i++)
                {
                    if (now.TryGetValue(names[i], out DxfEntity target))
                    {
                        // A file with $HANDLING off gives a new object no handle: a link to or from one cannot be written.
                        // One between objects left as they are stays as the file has it.
                        if (target.Handle == null && (anew.Contains(pair.Value) || anew.Contains(target)))
                        {
                            throw Unlinkable();
                        }

                        names[i] = target.Handle;
                    }
                    else if (
                        names[i] == "0"
                        && i < originals.Count
                        && places.TryGetValue(originals[i], out int other)
                        && !inSet.Contains(other)
                        && !dropped.Contains(stored[other])
                    )
                    {
                        names[i] = stored[other].Handle ?? throw Unlinkable();
                    }
                    else
                    {
                        names[i] = null;
                    }
                }

                Relink(pair.Value, names);
            }
        }

        // A copy into a file of R12 leaves out the text style of one dimension (the override 340), R12 having no variable
        // for it. AutoCAD keeps it there all the same, so it is written back where the style of the file has a handle to name
        // it by; where it has none, as in the files AutoCAD writes itself, it is left out as SAVEAS leaves it out.
        private static void GiveTextStyleOverrides(
            DxfDatabase file,
            List<DxfEntity> from,
            IReadOnlyList<DxfEntity> copies
        )
        {
            for (int i = 0; i < from.Count; i++)
            {
                if (
                    !(from[i] is DxfDimension dimension)
                    || !copies[i].IsResident
                    || !(dimension.TextStyle is DxfTextStyleTableRecord style)
                    || !file.TextStyleTable.Has(style.Name)
                    || !(file.TextStyleTable[style.Name].Handle is string handle)
                )
                {
                    continue;
                }

                List<DxfTypedValue> data = (
                    copies[i].GetXDataForApplication("ACAD") ?? Array.Empty<DxfTypedValue>()
                ).ToList();
                int list = data.FindIndex(g => g.TypeCode == 1000 && g.Value == "DSTYLE") + 1;

                // The text style of the dimension's own style is no override.
                if (
                    list == 0
                    || string.Equals(
                        dimension.DimensionStyle?.Dimtxsty?.Name,
                        style.Name,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    continue;
                }

                data.InsertRange(list + 1, new[] { new DxfTypedValue(1070, "340"), new DxfTypedValue(1005, handle) });
                copies[i].XData = data;
            }
        }

        // The length and the SHA-256 of what a file holds: a copy of it, or one only touched, is the same file.
        private static string StampOf(string path)
        {
            using (
                var stream = new System.IO.FileStream(
                    path,
                    System.IO.FileMode.Open,
                    System.IO.FileAccess.Read,
                    System.IO.FileShare.ReadWrite
                )
            )
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                long length = stream.Length;
                return length.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool SameHandles(DxfDatabase file, DxfDatabase view) =>
            file
                .ModelSpace.Select(entity => entity.Handle)
                .SequenceEqual(view.ModelSpace.Select(entity => entity.Handle), StringComparer.OrdinalIgnoreCase);

        // A LWPOLYLINE of the edit holds no layer for each vertex: those of a POLYLINE of the file that were on another
        // layer than the polyline go back onto theirs. Where the sides keep their lengths one way round and not the other (all
        // moved, turned or scaled, reversed or not), the vertices go by their order; else to the vertex at the same point, so
        // that a polyline given or short of a vertex keeps them, and else, where it has as many as before, to the one in its
        // place.
        private static void GiveVertexLayers(DxfEntity old, DxfEntity written)
        {
            if (!(old is DxfPolyline2d from && written is DxfPolyline2d to))
            {
                return;
            }

            List<DxfVertex2d> before = from.ToList();
            List<DxfVertex2d> after = to.ToList();

            var taken = new bool[before.Count];
            var source = new int[after.Count];

            bool Same(int i, int j) => before[j].Position.DistanceTo(after[i].Position) <= Tolerance.Default.EqualPoint;

            // Reversed whole, the order tells the vertices of one point apart.
            bool reversed =
                before.Count == after.Count
                && Enumerable.Range(0, after.Count).All(i => Same(i, after.Count - 1 - i))
                && !Enumerable.Range(0, after.Count).All(i => Same(i, i));

            bool forward = false;

            if (before.Count == after.Count && before.Count > 2)
            {
                bool along = SidesKept(before, after, from.Closed, false);
                bool against = SidesKept(before, after, from.Closed, true);
                forward = along && !against;
                reversed = against && !along || reversed && along == against;
            }

            for (int i = 0; i < after.Count; i++)
            {
                if (reversed || forward)
                {
                    source[i] = reversed ? after.Count - 1 - i : i;
                    taken[source[i]] = true;
                    continue;
                }

                source[i] = -1;

                // Of two vertices of one point, the one nearest in the order.
                for (int j = 0; j < before.Count; j++)
                {
                    if (!taken[j] && Same(i, j) && (source[i] < 0 || Math.Abs(j - i) < Math.Abs(source[i] - i)))
                    {
                        source[i] = j;
                    }
                }

                if (source[i] >= 0)
                {
                    taken[source[i]] = true;
                }
            }

            for (int i = 0; i < after.Count; i++)
            {
                int j =
                    source[i] >= 0 ? source[i]
                    : before.Count == after.Count && !taken[i] ? i
                    : -1;

                if (j >= 0 && !string.Equals(before[j].Layer, from.Layer, StringComparison.OrdinalIgnoreCase))
                {
                    after[i].Layer = before[j].Layer;
                }
            }
        }

        // Whether the sides of the written vertices are those of the stored ones in their order, or in the other order, each by
        // one factor: what a move, a turn, a mirror or a scale leaves them.
        private static bool SidesKept(List<DxfVertex2d> before, List<DxfVertex2d> after, bool closed, bool reversed)
        {
            int count = before.Count;
            int sides = closed ? count : count - 1;

            double Side(List<DxfVertex2d> vertices, int i) =>
                vertices[i].Position.DistanceTo(vertices[(i + 1) % count].Position);

            double[] was = Enumerable.Range(0, sides).Select(i => Side(before, i)).ToArray();
            double[] now = Enumerable.Range(0, sides).Select(i => Side(after, i)).ToArray();

            if (!(was.Sum() > 0.0))
            {
                return false;
            }

            double factor = now.Sum() / was.Sum();
            double near = Tolerance.Default.EqualPoint * Math.Max(1.0, factor);

            // Reversed, the side from the vertex i goes to the one that stood from count - 2 - i, the closing side to itself.
            return Enumerable
                .Range(0, sides)
                .All(i => Math.Abs(now[i] - factor * was[reversed ? (2 * count - 2 - i) % count : i]) <= near);
        }

        private static InvalidOperationException Unlinkable() =>
            new InvalidOperationException(
                CadTexts.Format("cmd.document.an-object-of-this-drawing-of", CadRefEdit.XrefSaveFailed)
            );

        // AutoCAD 2021 discards a file of R12 whose extended data names an application R12 does not take: what is added
        // names it as SAVEAS to R12 does, "My App" as MY_APP, with a number after it where that is the name of another.
        private static void GiveR12ApplicationNames(DxfDatabase view, DxfDatabase file, List<DxfEntity> written)
        {
            List<DxfDBObject> added = written
                .Concat(view.BlockTable.Where(block => !file.BlockTable.Has(block.Name)).SelectMany(block => block))
                .SelectMany(WithParts)
                .Concat(view.LayerTable.Where(layer => !file.LayerTable.Has(layer.Name)))
                .Where(o => o.XData.Count > 0)
                .ToList();

            List<string> names = added
                .SelectMany(o => o.XData)
                .Where(value => value.TypeCode == 1001)
                .Select(value => value.Value)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            var taken = new HashSet<string>(
                names.Where(name => Same(name, DxfVersionConverter.CleanR12Name(name, true))),
                StringComparer.OrdinalIgnoreCase
            );
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string name in names.Where(name => !taken.Contains(name)))
            {
                string clean = DxfVersionConverter.CleanR12Name(name, true);
                string unique = clean;

                for (int i = 0; !taken.Add(unique); i++)
                {
                    unique = clean + i.ToString(CultureInfo.InvariantCulture);
                }

                renamed[name] = unique;
            }

            foreach (DxfDBObject item in added)
            {
                List<DxfTypedValue> data = item.XData.ToList();
                var changed = new List<DxfTypedValue>();
                var old = new List<DxfTypedValue>();
                bool taking = false;

                foreach (DxfTypedValue value in data)
                {
                    if (value.TypeCode == 1001)
                    {
                        taking = renamed.TryGetValue(value.Value, out string to);

                        if (taking)
                        {
                            // A 1001 with nothing after it takes the application's data off the object.
                            old.Add(value);
                            changed.Add(new DxfTypedValue(1001, to));
                            continue;
                        }
                    }

                    if (taking)
                    {
                        changed.Add(value);
                    }
                }

                if (changed.Count > 0)
                {
                    item.XData = old.Concat(changed).ToList();
                }
            }

            // The applications the file's objects name already are put in its table, which it may have just been given.
            foreach (
                string name in file
                    .ModelSpace.Concat(file.BlockTable.SelectMany(block => block))
                    .SelectMany(WithParts)
                    .SelectMany(o => o.XData)
                    .Where(value => value.TypeCode == 1001)
                    .Select(value => value.Value)
                    .Where(name => Same(name, DxfVersionConverter.CleanR12Name(name, true)))
                    .ToList()
            )
            {
                file.File.EnsureApplication(name);
            }

            bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // An object and the objects written after it in a file: the attributes of an INSERT, the vertices of a POLYLINE.
        private static IEnumerable<DxfDBObject> WithParts(DxfEntity entity)
        {
            yield return entity;

            System.Collections.IEnumerable parts = entity is DxfBlockReference insert
                ? insert.AttributeCollection
                : entity as System.Collections.IEnumerable;

            foreach (object part in parts ?? Array.Empty<object>())
            {
                if (part is DxfDBObject owned)
                {
                    yield return owned;
                }
            }
        }

        private static InvalidOperationException Unmatched() =>
            new InvalidOperationException(
                CadTexts.Format("cmd.document.the-objects-of-this-drawing-of", CadRefEdit.XrefSaveFailed)
            );

        // Whether an object of a file of R12 is the one that stands for another once the file is brought to a later version.
        private static bool StandsFor(DxfEntity stored, DxfEntity made) =>
            string.Equals(stored.Layer, made.Layer, StringComparison.OrdinalIgnoreCase)
            && (stored.GetType() == made.GetType() || (stored is DxfPolyline2d && made is DxfPolyline));

        // Twice the same computation gives the same number but for its last digits.
        private const double SameNumber = 1e-14;

        // Whether two objects of a drawing are written alike, but for their handles. A real number is compared as a number
        // ("10" is "10.0"), everything else character by character (the text "10" is not "10.0"), and a handle of the
        // extended data by what it names. The second is a copy REFEDIT made, whose link to an object left out of the set is
        // null; the first, made within its own drawing, keeps that link, to an object of outside.
        private static bool SameGroups(
            DxfDatabase database,
            DxfEntity first,
            DxfEntity second,
            Dictionary<string, int> outside
        )
        {
            List<DxfTypedValue> one = OwnData(first);
            List<DxfTypedValue> other = OwnData(second);

            if (first.GetType() != second.GetType() || one.Count != other.Count)
            {
                return false;
            }

            for (int i = 0; i < one.Count; i++)
            {
                int code = one[i].TypeCode;

                if (code != other[i].TypeCode)
                {
                    return false;
                }

                string a = one[i].Value;
                string b = other[i].Value;

                if (string.Equals(a, b, StringComparison.Ordinal))
                {
                    continue;
                }

                if (code == 1005)
                {
                    if (
                        (b == "0" && outside.ContainsKey(a))
                        || (NamedBy(database, a) is string named && named == NamedBy(database, b))
                    )
                    {
                        continue;
                    }

                    return false;
                }

                bool real =
                    (code >= 10 && code <= 59)
                    || (code >= 140 && code <= 149)
                    || (code >= 210 && code <= 239)
                    || (code >= 1010 && code <= 1059);

                if (
                    !real
                    || !double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                    || !double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                    || Math.Abs(x - y) > SameNumber * Math.Max(1.0, Math.Max(Math.Abs(x), Math.Abs(y)))
                )
                {
                    return false;
                }
            }

            return true;
        }

        // What a handle of a drawing stands for, to compare two of them: a table record by its table and name, an object by
        // its type, for each copy of it has a handle of its own. Null where it names nothing.
        private static string NamedBy(DxfDatabase database, string handle) =>
            !database.TryGetObject(handle, out DxfDBObject named) ? null
            : named is DxfSymbolTableRecord record ? record.GetType().Name + " " + record.Name.ToUpperInvariant()
            : named.GetType().Name;

        private static List<DxfTypedValue> OwnData(DxfEntity entity) =>
            entity
                .Item.Groups.Where(g =>
                    g.TypeCode != 5
                    && g.TypeCode != 105
                    && g.TypeCode != 102
                    && !(g.TypeCode >= 320 && g.TypeCode <= 399)
                    && !(g.TypeCode >= 480 && g.TypeCode <= 481)
                    // The block of a dimension is made anew for each copy.
                    && !(g.TypeCode == 2 && entity is DxfDimension)
                )
                // Nor does bit 32 of its 70 say more than whether the block is the dimension's own.
                .Select(g =>
                    g.TypeCode == 70 && entity is DxfDimension
                        ? new DxfTypedValue(
                            70,
                            (int.Parse(g.Value, CultureInfo.InvariantCulture) & ~32).ToString(
                                CultureInfo.InvariantCulture
                            )
                        )
                        : g
                )
                .ToList();

        /// <summary>
        /// Discards an in-place edit: the copies of its objects erased, any unique XREF layers with them, and the XRECORD removed.
        /// The handles of the objects erased are added to <paramref name="erased"/>, where it is given.
        /// </summary>
        private List<string> DiscardRefEdit(DxfDatabase database, RefEditHeader header, List<string> erased = null)
        {
            List<RefEditPair> pairs = ReadRefEditPairs(database, out _);

            foreach (RefEditPair pair in pairs)
            {
                DxfEntity host = FindEntity(pair.Host);

                if (host != null && ErasedOnDiscard(header, pair))
                {
                    CadArrays.ReleaseOf(database, host);
                    host.Erase();
                    erased?.Add(host.Handle);
                }
            }

            foreach (DxfEntity added in ObjectsMadeDuringEdit(header, HostsOf(pairs)))
            {
                CadArrays.ReleaseOf(database, added);
                added.Erase();
                erased?.Add(added.Handle);
            }

            if (header.External)
            {
                ErasePassingLayers(database, header);
            }

            database.NamedObjectsDictionary.Remove(RefEditKey);
            return header.External ? new List<string>() : null;
        }

        /// <summary>
        /// The layers an edit with unique names made, <c>$0$WALL</c> and the like and that of dynamic constraint dimensions, that no
        /// object stands on once the copies are gone, are erased: those the table gave a handle past the first the session gave.
        /// </summary>
        private static void ErasePassingLayers(DxfDatabase database, RefEditHeader header)
        {
            if (!header.UniqueNames)
            {
                return;
            }

            foreach (DxfLayerTableRecord layer in database.LayerTable.ToList())
            {
                if (
                    layer.Handle != null
                    && ulong.TryParse(
                        layer.Handle,
                        NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture,
                        out ulong made
                    )
                    && made >= header.FirstNewHandle
                    && (OwnNameOf(layer.Name) != null || layer.Name.StartsWith("*", StringComparison.Ordinal))
                )
                {
                    try
                    {
                        if (!layer.IsUsed)
                        {
                            layer.Erase();
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException || exception is InvalidOperationException)
                    {
                        // A layer that cannot be erased stays.
                    }
                }
            }
        }

        /// <summary>The name a layer, linetype, style or block of the session goes by in the file of the reference: <c>WALL</c> for <c>$0$WALL</c> and for <c>XREF|WALL</c>; null where it is its own.</summary>
        internal static string OwnNameOf(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (name.Length > 3 && name[0] == '$')
            {
                int close = name.IndexOf('$', 1);

                if (close > 1 && close < name.Length - 1 && name.Substring(1, close - 1).All(char.IsDigit))
                {
                    return name.Substring(close + 1);
                }
            }

            int bar = name.LastIndexOf('|');
            return bar >= 0 && bar < name.Length - 1 ? name.Substring(bar + 1) : null;
        }

        /// <summary>The names in the tables of layers, linetypes, text styles, dimension styles and (named) blocks of a drawing.</summary>
        private static Dictionary<string, HashSet<string>> SymbolNames(DxfDatabase database)
        {
            var names = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
            {
                { "Layers", NamesOf(database.LayerTable) },
                { "Linetypes", NamesOf(database.LinetypeTable) },
                { CadTexts.Get("cmd.document.text-styles"), NamesOf(database.TextStyleTable) },
                { CadTexts.Get("cmd.document.dim-styles"), NamesOf(database.DimStyleTable) },
                {
                    "Blocks",
                    NamesOf(
                        database
                            .BlockTable.Cast<DxfBlockTableRecord>()
                            .Where(b => !b.IsLayout && !b.Name.StartsWith("*", StringComparison.Ordinal))
                    )
                },
            };
            return names;
        }

        private static HashSet<string> NamesOf(System.Collections.IEnumerable records) =>
            new HashSet<string>(
                records.Cast<DxfSymbolTableRecord>().Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase
            );

        /// <summary>What stands in the file for each of its objects that was in the working set, by the handle it had; null for one that is gone.</summary>
        private static Dictionary<string, DxfEntity> CopiesOf(
            List<RefEditPair> pairs,
            Dictionary<string, DxfEntity> originals,
            List<DxfEntity> hosts,
            IReadOnlyList<DxfEntity> copies
        )
        {
            var made = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < copies.Count; i++)
            {
                made[hosts[i].Handle] = copies[i].IsResident ? copies[i] : null;
            }

            var standing = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (RefEditPair pair in pairs.Where(p => originals.ContainsKey(p.Original)))
            {
                standing[pair.Original] =
                    !pair.Released && pair.Host != null && made.TryGetValue(pair.Host, out DxfEntity copy)
                        ? copy
                        : null;
            }

            return standing;
        }

        /// <summary>
        /// Turns the names the copies stand on in the file into the file's own: the layer, linetype, text style, dimension style
        /// or block <c>$0$WALL</c> or <c>XREF|WALL</c> of a copy becomes WALL where the file has one, or the record the copy
        /// brought is renamed to it where it has none; a record the copies brought under a name of this drawing's, and no
        /// object stands on now, is erased.
        /// </summary>
        private static void GiveOwnNames(
            DxfDatabase file,
            IReadOnlyList<DxfEntity> copies,
            Dictionary<string, HashSet<string>> before
        )
        {
            foreach (DxfEntity copy in copies)
            {
                if (!copy.IsResident)
                {
                    continue;
                }

                string layer = OwnNameOf(copy.Layer);

                if (layer != null)
                {
                    if (!file.LayerTable.Has(layer) && file.LayerTable.Has(copy.Layer))
                    {
                        try
                        {
                            file.LayerTable[copy.Layer].Name = layer;
                        }
                        catch (Exception exception)
                            when (exception is ArgumentException || exception is InvalidOperationException)
                        {
                            GeometryHelperLog.Debug(
                                "CadDocument: the layer " + copy.Layer + " is kept: " + exception.Message
                            );
                        }
                    }

                    if (!string.Equals(copy.Layer, layer, StringComparison.Ordinal) && file.LayerTable.Has(layer))
                    {
                        copy.RenameLayer(layer);
                    }
                }

                string linetype = OwnNameOf(copy.Linetype);

                if (linetype != null && file.LinetypeTable.Has(linetype))
                {
                    copy.Linetype = linetype;
                }

                if (
                    copy is DxfDBText text
                    && OwnNameOf(text.TextStyleName) is string style
                    && file.TextStyleTable.Has(style)
                )
                {
                    text.TextStyleName = style;
                }
                else if (
                    copy is DxfMText mtext
                    && OwnNameOf(mtext.TextStyleName) is string mstyle
                    && file.TextStyleTable.Has(mstyle)
                )
                {
                    mtext.TextStyleName = mstyle;
                }
                else if (
                    copy is DxfDimension dimension
                    && OwnNameOf(dimension.DimensionStyleName) is string dim
                    && file.DimStyleTable.Has(dim)
                )
                {
                    dimension.DimensionStyleName = dim;
                }
                else if (
                    copy is DxfBlockReference insert
                    && OwnNameOf(insert.Name) is string block
                    && file.BlockTable.Has(block)
                )
                {
                    insert.BlockTableRecord = file.BlockTable[block];
                }
            }

            // What the copies brought under the names of this drawing's session no longer stands on is taken out.
            foreach (DxfLayerTableRecord layer in file.LayerTable.ToList())
            {
                if (OwnNameOf(layer.Name) != null && !before["Layers"].Contains(layer.Name))
                {
                    TryErase(layer);
                }
            }

            foreach (DxfLinetypeTableRecord linetype in file.LinetypeTable.ToList())
            {
                if (OwnNameOf(linetype.Name) != null && !before["Linetypes"].Contains(linetype.Name))
                {
                    TryErase(linetype);
                }
            }
        }

        private static void TryErase(DxfSymbolTableRecord record)
        {
            try
            {
                record.Erase();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                // A record something still stands on stays.
            }
        }

        /// <summary>
        /// The lines of the symbols a file gained from the copies, as AutoCAD 2021 lists them before it writes them (<c>The
        /// following symbols will be added to Xref file:</c>, then <c>Layers: A, B</c> and the like), in ordinal order; none where
        /// it gained none.
        /// </summary>
        private static IEnumerable<string> AddedSymbolLines(
            DxfDatabase file,
            Dictionary<string, HashSet<string>> before
        )
        {
            var lines = new List<string>();
            Dictionary<string, HashSet<string>> now = SymbolNames(file);

            foreach (
                string table in new[]
                {
                    "Layers",
                    "Linetypes",
                    CadTexts.Get("cmd.document.text-styles"),
                    CadTexts.Get("cmd.document.dim-styles"),
                    "Blocks",
                }
            )
            {
                List<string> added = now[table]
                    .Where(n => !before[table].Contains(n))
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToList();

                if (added.Count > 0)
                {
                    lines.Add(table + ": " + string.Join(", ", added));
                }
            }

            if (lines.Count > 0)
            {
                lines.Insert(0, CadRefEdit.SymbolsAdded);
            }

            return lines;
        }

        /// <summary>
        /// Writes the drawing of an external reference over its file: to a file beside it first, in the file's own version (a DWG
        /// as the version its first bytes name, a DXF as its own), then over the old one, so that a write that fails leaves the old
        /// file as it was. A DWG the writer cannot write whole (it leaves out an object type it has no writer for) is not
        /// written, rather than losing those objects.
        /// </summary>
        private static void WriteXrefFile(DxfDatabase file, string path)
        {
            try
            {
                string version = CadDrawingFile.ReadDwgVersion(path);

                if (
                    CadDrawingFile.IsDwgName(path)
                    || CadDrawingFile.IsTemplateName(path)
                    || CadDrawingFile.IsStandardsName(path)
                )
                {
                    byte[] bytes = CadDrawingFile.EncodeDwg(file, version, null, null, out string left);

                    if (left.Length > 0)
                    {
                        throw new NotSupportedException(
                            CadTexts.Format("cmd.document.the-dwg-writer-leaves-out", left)
                        );
                    }

                    CadDrawingFile.WriteAtomically(
                        path,
                        temporary => System.IO.File.WriteAllBytes(temporary, bytes),
                        false
                    );
                }
                else
                {
                    CadDrawingFile.WriteDxf(file, path, version, false);
                }
            }
            catch (Exception exception)
                when (exception is System.IO.IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException
                    || exception is ArgumentException
                )
            {
                GeometryHelperLog.Warn("CadDocument: REFCLOSE could not write " + path + ".", exception);
                throw new InvalidOperationException(CadRefEdit.XrefSaveFailed + " " + exception.Message, exception);
            }
        }

        /// <summary>One reference of a chain: the INSERT, what it places (its block, or the drawing an external reference names) and how.</summary>
        private sealed class RefLevel
        {
            internal RefLevel(
                DxfBlockReference insert,
                DxfDatabase owner,
                DxfBlockTableRecord content,
                CadXrefContent xref,
                GeoTransform3 placing
            )
            {
                Insert = insert;
                Owner = owner;
                Content = content;
                Xref = xref;
                Placing = placing;
            }

            /// <summary>The INSERT.</summary>
            internal DxfBlockReference Insert { get; }

            /// <summary>The block an edit of this reference edits (<see cref="EditedBlockOf"/>).</summary>
            internal DxfBlockTableRecord Block => EditedBlockOf(Insert);

            /// <summary>The objects the reference shows: those of the block it places, where it places one of this drawing.</summary>
            internal DxfBlockTableRecord Drawn => IsExternal ? Content : Insert.BlockTableRecord;

            /// <summary>The drawing the INSERT stands in: this one, or the drawing of an external reference above it.</summary>
            internal DxfDatabase Owner { get; }

            /// <summary>The objects it places: its block's, or those of the model space of the drawing its external reference names; null for a reference whose file is not read.</summary>
            internal DxfBlockTableRecord Content { get; }

            /// <summary>The drawing read where the INSERT places an external reference; null for a block and for a reference not read.</summary>
            internal CadXrefContent Xref { get; }

            /// <summary>Whether the INSERT places an external reference.</summary>
            internal bool IsExternal =>
                Insert.BlockTableRecord != null && Insert.BlockTableRecord.IsFromExternalReference;

            /// <summary>The transformation from the coordinates of what it places to those of the drawing it stands in.</summary>
            internal GeoTransform3 Placing { get; }
        }

        /// <summary>
        /// Resolves a chain of handles into the references: the first in a space, each next nested in the block of the one before,
        /// or in the drawing of the external reference before it.
        /// </summary>
        private bool ResolveChain(IReadOnlyList<string> chain, out List<RefLevel> levels, out string refusal)
        {
            levels = new List<RefLevel>();
            refusal = CadRefEdit.NotAValidReference;

            if (chain == null || chain.Count == 0 || !(FindEntity(chain[0]) is DxfBlockReference top))
            {
                return false;
            }

            DxfDatabase owner = Database;
            string folder = DrawingFolder;
            DxfBlockReference insert = top;

            for (int i = 0; ; i++)
            {
                DxfBlockTableRecord block = EditedBlockOf(insert);
                CadXrefContent xref = null;
                DxfBlockTableRecord content = block;

                if (block != null && block.IsFromExternalReference)
                {
                    xref = Xrefs.ContentOf(block, folder, out _);
                    content = xref?.Database.ModelSpace;
                }

                levels.Add(new RefLevel(insert, owner, content, xref, PlacingOf(insert, xref)));

                if (i + 1 == chain.Count)
                {
                    refusal = null;
                    return true;
                }

                string handle = chain[i + 1];
                DxfBlockReference next = content
                    ?.OfType<DxfBlockReference>()
                    .FirstOrDefault(r =>
                        !r.IsErased && string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase)
                    );

                if (next == null)
                {
                    // Picked in the *U block a changed dynamic block reference draws: the same object of the definition.
                    string same = DefinitionHandle(insert, handle);
                    next = content
                        ?.OfType<DxfBlockReference>()
                        .FirstOrDefault(r => !r.IsErased && DxfDatabase.SameHandle(r.Handle, same));
                }

                if (next == null)
                {
                    return false;
                }

                if (xref != null)
                {
                    owner = xref.Database;
                    folder = System.IO.Path.GetDirectoryName(xref.FullPath);
                }

                insert = next;
            }
        }

        /// <summary>
        /// The names of the blocks redefined since the drawing was opened, each with how many redefinitions of it stand (UNDO
        /// takes one back, REDO puts it again): the hatches of their references read their loops anew when a reference is next
        /// modified.
        /// </summary>
        internal Dictionary<string, int> RedefinedBlocks { get; } =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The block a reference in place edits: the one the INSERT places, or for one that places a *U block of a dynamic
        /// block (its values changed), the dynamic block, whose edit the *U blocks are then worked out from anew.
        /// </summary>
        private static DxfBlockTableRecord EditedBlockOf(DxfBlockReference insert)
        {
            DxfBlockTableRecord block = insert.BlockTableRecord;
            return block != null && block.IsAnonymous && CadDynamicBlocks.IsDynamic(insert)
                ? insert.DynamicBlockTableRecord ?? block
                : block;
        }

        /// <summary>
        /// The handle of the object of the edited block that an object of the block an INSERT draws stands for, by their
        /// representation tags; the handle itself where the two blocks are one or no object answers to it.
        /// </summary>
        private static string DefinitionHandle(DxfBlockReference insert, string handle)
        {
            DxfBlockTableRecord drawn = insert.BlockTableRecord;
            DxfBlockTableRecord edited = EditedBlockOf(insert);

            if (handle == null || ReferenceEquals(drawn, edited))
            {
                return handle;
            }

            DxfEntity picked = drawn.FirstOrDefault(e => !e.IsErased && DxfDatabase.SameHandle(e.Handle, handle));
            string tag = picked == null ? null : CadDimAssociation.TagOf(picked);
            return tag != null && CadDimAssociation.Tagged(edited).TryGetValue(tag, out DxfEntity same)
                ? same.Handle
                : handle;
        }

        /// <summary>The transformation from the coordinates of the last block of a chain to the drawing: each reference's placing, the outer one applied last.</summary>
        private static GeoTransform3 ChainTransform(List<RefLevel> levels)
        {
            GeoTransform3 placing = levels[0].Placing;

            for (int i = 1; i < levels.Count; i++)
            {
                placing = placing.Multiply(levels[i].Placing);
            }

            return placing;
        }

        /// <summary>
        /// The way back into the block from where a reference draws it. That of no move at all is itself: the inverse worked
        /// out has noughts below zero, a move to the library, which refuses one of an extruded surface REFEDIT took out.
        /// </summary>
        private static GeoTransform3 BackFrom(GeoTransform3 placing) =>
            DxfOcsTransform.IsIdentity(placing) ? placing : placing.Inverse();

        /// <summary>The objects of a block the working set can take: those not erased, the attribute definitions only where asked.</summary>
        private static IEnumerable<DxfEntity> Candidates(DxfBlockTableRecord block, bool attributeDefinitions) =>
            block.Where(e =>
                !e.IsErased && e.Handle != null && (attributeDefinitions || !(e is DxfAttributeDefinition))
            );

        /// <summary>The first handle a drawing will give next, <c>$HANDSEED</c>; 0 where it gives none.</summary>
        private static ulong HandseedOf(DxfDatabase database) =>
            ulong.TryParse(
                database.Handseed ?? string.Empty,
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out ulong seed
            )
                ? seed
                : 0UL;

        /// <summary>Picks the edit up again where a drawing holds one: opened from a file saved in the middle of it. The session's steps are those since.</summary>
        private CadRefEdit ResumeRefEdit()
        {
            RefEditHeader header = ReadRefEditHeader(Database);
            return header == null ? null : new CadRefEdit(this, header, 0, 0, resumed: true);
        }

        /// <summary>The full path of the file the external reference an edit is on names, found now; null where it is not found (or the edit is on a block).</summary>
        internal string RefEditFileOf(IReadOnlyList<string> chain) =>
            ResolveChain(chain, out List<RefLevel> levels, out _) ? levels[levels.Count - 1].Xref?.FullPath : null;

        /// <summary>
        /// The test of whether the REFEDIT lock holds an object, by its handle: true for an object that is not in the working set and
        /// was in the drawing before the session opened, or that REFSET Remove took out of the set (it is the drawing's again, and
        /// locked like the rest of it, so that no command cuts it into pieces that would join the set); null where nothing is locked.
        /// </summary>
        internal Func<string, bool> RefEditLockTest()
        {
            CadRefEdit edit = _refEdit;

            if (edit == null || !edit.LocksObjects)
            {
                return null;
            }

            var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var released = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (RefEditPair pair in ReadRefEditPairs(Database, out _))
            {
                (pair.Released ? released : open).Add(pair.Host);
            }

            ulong first = edit.Header.FirstNewHandle;
            return handle =>
                handle != null
                && !open.Contains(handle)
                && (
                    released.Contains(handle)
                    || !(
                        ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong made)
                        && made >= first
                    )
                );
        }

        /// <summary>
        /// The handles of the objects the canvas fades while an edit is open, in ordinal order: those the lock holds (the ones in
        /// the spaces that are not in the working set and were there before the session). Empty where no edit is open or the lock is off.
        /// </summary>
        /// <returns>The handles.</returns>
        public IReadOnlyList<string> RefEditLockedHandles()
        {
            Func<string, bool> locked = RefEditLockTest();
            var handles = new List<string>();

            if (locked == null)
            {
                return handles;
            }

            foreach (CadSpace space in _spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    string handle = entity.IsErased ? null : entity.Handle;

                    if (handle != null && locked(handle))
                    {
                        handles.Add(handle);
                    }
                }
            }

            handles.Sort(StringComparer.Ordinal);
            return handles;
        }

        /// <summary>The handles of the working set's objects still in the drawing, in ordinal order.</summary>
        internal IReadOnlyList<string> RefEditWorkingSet()
        {
            var set = new List<string>();

            if (_refEdit == null)
            {
                return set;
            }

            List<RefEditPair> pairs = ReadRefEditPairs(Database, out _);

            foreach (RefEditPair pair in pairs)
            {
                if (!pair.Released && FindEntity(pair.Host) != null)
                {
                    set.Add(pair.Host);
                }
            }

            set.AddRange(ObjectsMadeDuringEdit(_refEdit.Header, HostsOf(pairs)).Select(e => e.Handle));
            set.Sort(StringComparer.Ordinal);
            return set;
        }

        /// <summary>
        /// The handles of the objects of blocks the references draw without while an edit is open: those the copies in the
        /// drawing stand for. Null where no edit is open.
        /// </summary>
        internal HashSet<string> RefEditHiddenOriginals()
        {
            // The objects of an external reference's drawing are hidden where that drawing is drawn, not among this drawing's own.
            if (_refEdit == null || _refEdit.Header.External)
            {
                return null;
            }

            HashSet<string> hidden = RefEditOriginals();

            // The *U blocks of a dynamic block draw without their copies of the originals.
            string name = EditedBlockName(_refEdit.Header);

            if (name != null && Database.BlockTable.Has(name) && Database.BlockTable[name].IsDynamicBlock)
            {
                DxfBlockTableRecord definition = Database.BlockTable[name];
                var tags = new HashSet<string>(
                    definition.Where(e => hidden.Contains(e.Handle)).Select(CadDimAssociation.TagOf),
                    StringComparer.Ordinal
                );
                tags.Remove(null);

                foreach (DxfBlockTableRecord anonymous in definition.GetAnonymousBlocks())
                {
                    hidden.UnionWith(
                        anonymous
                            .Where(e => CadDimAssociation.TagOf(e) is string tag && tags.Contains(tag))
                            .Select(e => e.Handle)
                    );
                }
            }

            return hidden;
        }

        /// <summary>
        /// The handles of the objects of the drawing an external reference names that the references draw without while an edit
        /// of it is open: those the copies in this drawing stand for, by the full path of its file. Null where no edit is open,
        /// it is of another file or of a block.
        /// </summary>
        internal HashSet<string> RefEditHiddenInFile(string fullPath) =>
            _refEdit != null
            && _refEdit.Header.External
            && string.Equals(_refEdit.XrefFile, fullPath, StringComparison.OrdinalIgnoreCase)
                ? RefEditOriginals()
                : null;

        /// <summary>The handles of the objects the copies of the working set stand for, in the object's own drawing; null where none.</summary>
        private HashSet<string> RefEditOriginals()
        {
            var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (RefEditPair pair in ReadRefEditPairs(Database, out _))
            {
                if (pair.Original != RefEditPair.None)
                {
                    hidden.Add(pair.Original);
                }
            }

            return hidden.Count == 0 ? null : hidden;
        }

        /// <summary>The XRECORD of the edit in a drawing, null where it has none.</summary>
        private static DxfXrecord RefEditRecord(DxfDatabase database)
        {
            DxfDBDictionary named = database.NamedObjectsDictionary;
            return named != null && named.Contains(RefEditKey) ? named.GetAt(RefEditKey) as DxfXrecord : null;
        }

        /// <summary>The settings of the edit a drawing holds; null where it holds none.</summary>
        private static RefEditHeader ReadRefEditHeader(DxfDatabase database)
        {
            DxfXrecord record = RefEditRecord(database);

            if (record == null)
            {
                return null;
            }

            IReadOnlyList<DxfTypedValue> data = record.Data;

            if (
                data.Count < 4
                || !ulong.TryParse(data[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong first)
            )
            {
                return null;
            }

            string flags = data[3].Value ?? string.Empty;
            string letters = flags.Split('-')[0];
            return new RefEditHeader(
                data[0].Value,
                first,
                (data[2].Value ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                letters.IndexOf('L') >= 0,
                letters.IndexOf('A') >= 0,
                letters.IndexOf('U') >= 0,
                letters.IndexOf('X') >= 0,
                letters.IndexOf('S') >= 0,
                flags.IndexOf('-') < 0 ? string.Empty : flags.Substring(flags.IndexOf('-') + 1)
            );
        }

        /// <summary>The copies of the working set and what each stands for, in the order the session made them.</summary>
        private static List<RefEditPair> ReadRefEditPairs(DxfDatabase database, out RefEditHeader header)
        {
            header = null;
            var pairs = new List<RefEditPair>();
            DxfXrecord record = RefEditRecord(database);

            if (record == null)
            {
                return pairs;
            }

            header = ReadRefEditHeader(database);
            IReadOnlyList<DxfTypedValue> data = record.Data;

            for (int i = 4; i + 2 < data.Count; i += 3)
            {
                pairs.Add(new RefEditPair(data[i].Value, data[i + 1].Value, data[i + 2].Value == "R"));
            }

            return pairs;
        }

        /// <summary>Writes the XRECORD of the edit: its settings, then three groups for each copy.</summary>
        private static void WriteRefEdit(DxfDatabase database, RefEditHeader header, List<RefEditPair> pairs)
        {
            var data = new List<DxfTypedValue>(4 + pairs.Count * 3)
            {
                new DxfTypedValue(1, header.Name),
                new DxfTypedValue(2, header.FirstNewHandle.ToString("X", CultureInfo.InvariantCulture)),
                new DxfTypedValue(3, string.Join(",", header.Chain)),
                new DxfTypedValue(
                    4,
                    (header.LocksObjects ? "L" : string.Empty)
                        + (header.AttributeDefinitions ? "A" : string.Empty)
                        + (header.UniqueNames ? "U" : string.Empty)
                        + (header.External ? "X" : string.Empty)
                        + (header.ArraySource ? "S" : string.Empty)
                        + "-"
                        + header.FileStamp
                ),
            };

            foreach (RefEditPair pair in pairs)
            {
                data.Add(new DxfTypedValue(1, pair.Host));
                data.Add(new DxfTypedValue(2, pair.Original));
                data.Add(new DxfTypedValue(3, pair.Released ? "R" : "M"));
            }

            database.NamedObjectsDictionary.SetAt(RefEditKey, new DxfXrecord { Data = data });
        }
    }

    /// <summary>One copy of the working set: the handle of the object in the drawing, the one of the block it came from, and whether it was taken out of the set.</summary>
    internal readonly struct RefEditPair
    {
        /// <summary>The text for an object added from the drawing, which no object of the block stands behind.</summary>
        internal const string None = "0";

        internal RefEditPair(string host, string original, bool released)
        {
            Host = host;
            Original = original;
            Released = released;
        }

        internal string Host { get; }

        internal string Original { get; }

        internal bool Released { get; }
    }

    /// <summary>What an in-place edit is kept as in the drawing: the block, the handle its objects were numbered from, the references, the settings.</summary>
    internal sealed class RefEditHeader
    {
        internal RefEditHeader(
            string name,
            ulong first,
            string[] chain,
            bool locks,
            bool attributeDefinitions,
            bool uniqueNames,
            bool external,
            bool arraySource = false,
            string fileStamp = ""
        )
        {
            FileStamp = fileStamp;
            Name = name;
            FirstNewHandle = first;
            Chain = chain;
            LocksObjects = locks;
            AttributeDefinitions = attributeDefinitions;
            UniqueNames = uniqueNames;
            External = external;
            ArraySource = arraySource;
        }

        internal string Name { get; }

        internal ulong FirstNewHandle { get; }

        internal string[] Chain { get; }

        internal bool LocksObjects { get; }

        internal bool AttributeDefinitions { get; }

        internal bool UniqueNames { get; }

        internal bool External { get; }

        internal bool ArraySource { get; }

        // The length and time of an external reference's file as the edit found it, "1024,638000000000000000"; empty for
        // another edit.
        internal string FileStamp { get; }
    }

    /// <summary>One reference the Reference Edit dialog lists: its block's name and the chain of references that reach it.</summary>
    public sealed class CadRefEditLevel
    {
        internal CadRefEditLevel(string name, string[] chain, string path, bool isExternalReference, string fileName)
        {
            Name = name;
            Chain = chain;
            Path = path;
            IsExternalReference = isExternalReference;
            FileName = fileName;
        }

        /// <summary>Gets the name of the reference's block.</summary>
        public string Name { get; }

        /// <summary>Gets whether the reference places an external reference rather than a block.</summary>
        public bool IsExternalReference { get; }

        /// <summary>
        /// Gets the full path of the file the reference names, found as AutoCAD looks for it, which the dialog's "Reference
        /// name" and path columns show for an external reference; null for a block, and for an external reference whose file
        /// is not found.
        /// </summary>
        public string FileName { get; }

        /// <summary>Gets the handles of the references, the one in a space first and the reference itself last.</summary>
        public IReadOnlyList<string> Chain { get; }

        /// <summary>Gets the level as the command line writes it: "A" for a reference in a space, "A &gt; B" for B nested in it.</summary>
        public string Path { get; }

        /// <inheritdoc/>
        public override string ToString() => Path;
    }

    /// <summary>
    /// The in-place edit open on a drawing (<see cref="CadDocument.RefEdit"/>): the block being edited, the references that
    /// lead to it, the working set and the settings the edit opened with.
    /// </summary>
    public sealed class CadRefEdit
    {
        /// <summary>What REFSET and REFCLOSE say where no reference is being edited, in AutoCAD 2021's words.</summary>
        public const string NotEditing =
            "** Command not allowed unless a reference is checked out with REFEDIT command **"; // not translated: a public constant, compared with and handed to programs

        internal static readonly string NotEditingArraySource = CadTexts.Get(
            "cmd.document.command-not-allowed-unless-an-associative"
        );

        internal static readonly string NotAValidReference = CadTexts.Get(
            "cmd.document.object-is-not-a-valid-reference"
        );
        internal static readonly string NoObjects = CadTexts.Get("cmd.document.at-least-one-object-must-be");
        internal static readonly string Anonymous = CadTexts.Get("cmd.document.cannot-refedit-anonymous-block");
        internal static readonly string DimensionOrTable = CadTexts.Get(
            "cmd.document.cannot-refedit-dimension-or-table-blocks"
        );
        internal static readonly string NonUniform = CadTexts.Get("cmd.document.cannot-refedit-a-non-uniformly-scaled");
        internal static readonly string XrefSaveFailed = CadTexts.Get("cmd.document.failed-to-saveback-xref-file");
        internal static readonly string XrefBlockNotEditable = CadTexts.Get(
            "cmd.document.selected-xref-block-is-not-editable"
        );
        internal static readonly string DrawOrderNotInR12 = CadTexts.Get("cmd.document.the-draw-order-is-not-saved");
        internal static readonly string SymbolsAdded = CadTexts.Get("cmd.document.the-following-symbols-will-be-added");
        internal static readonly string XrefOlderFormat = CadTexts.Get(
            "cmd.document.the-xref-selected-references-a-previous"
        );

        /// <summary>What REFEDIT says of an external reference whose drawing it cannot read, in AutoCAD 2021's words.</summary>
        internal static string XrefNotEditable(string path) =>
            CadTexts.Format("cmd.document.selected-xref-block-is-not-editable-2", path);

        /// <summary>What REFEDIT says of an external reference whose file changed on disk since it was read.</summary>
        internal static string XrefChanged(string path) =>
            CadTexts.Format("cmd.document.xref-may-have-changed-and-must", path);

        /// <summary>
        /// What REFCLOSE says of an external reference of R12 whose file changed since an edit of a saved drawing began, so
        /// that its objects can no longer be told: discarding the edit and editing the reference again takes them anew.
        /// </summary>
        internal static string XrefChangedSinceEdit(string path) =>
            CadTexts.Format("cmd.document.xref-has-changed-since-the-edit", path);

        /// <summary>What REFEDIT says of an external reference whose file another AutoCAD holds open (a .dwl file beside it).</summary>
        internal static string XrefLocked(string path) =>
            CadTexts.Format("cmd.document.xref-cannot-be-checked-out-for", path);

        internal static string XrefInstancesUpdated(int count) =>
            CadTexts.Plural("cmd.document.xref-instances-updated", count);

        internal static string XrefRedefined(string name) =>
            CadTexts.Format("cmd.document.redefined-and-reloaded", name);

        private readonly CadDocument _document;
        private string _xrefFile;

        internal CadRefEdit(CadDocument document, RefEditHeader header, int start, int floor, bool resumed = false)
        {
            _document = document;
            Header = header;
            Start = start;
            Floor = floor;
            Resumed = resumed;
        }

        internal RefEditHeader Header { get; }

        /// <summary>Whether the edit was resumed from a file opened mid-REFEDIT, whose initial undo state holds <c>OPENCAD2D_REFEDIT</c>.</summary>
        internal bool Resumed { get; }

        /// <summary>The undo position before REFEDIT, which the session's steps are merged from.</summary>
        internal int Start { get; }

        /// <summary>The undo position the session opened at, which undo stops at.</summary>
        internal int Floor { get; }

        /// <summary>Gets how many objects the reference's placing could not hold, left in the block, when the edit opened.</summary>
        public int Skipped { get; internal set; }

        /// <summary>
        /// Gets the full path of the file REFCLOSE Save writes, where the reference edited is an external reference; null for a
        /// block.
        /// </summary>
        public string XrefFile
        {
            get
            {
                if (_xrefFile == null && Header.External)
                {
                    _xrefFile = _document.RefEditFileOf(Header.Chain);
                }

                return _xrefFile;
            }
            internal set => _xrefFile = value;
        }

        /// <summary>Gets whether the reference edited is an external reference, whose file REFCLOSE Save writes.</summary>
        public bool IsExternalReference => Header.External;

        /// <summary>Whether this in-place edit was opened via ARRAYEDIT Source and must be closed with ARRAYCLOSE / -ARRAYCLOSE.</summary>
        internal bool IsArraySource => Header.ArraySource;

        /// <summary>
        /// Gets what AutoCAD 2021 says when the edit opened on an external reference whose drawing is of an older release than the
        /// drawing: that the edits saved back are in the release of the file; null otherwise.
        /// </summary>
        public string FormatNotice { get; internal set; }

        /// <summary>What the copy of the reference's objects into the drawing left out or made plain, as <c>CopyWarnings</c> says it.</summary>
        internal IReadOnlyList<string> LeftOut { get; set; } = Array.Empty<string>();

        /// <summary>Gets the name of the block being edited: REFEDITNAME.</summary>
        public string Name => Header.Name;

        /// <summary>
        /// What a command that cannot run while a reference is edited says, in AutoCAD 2021's words: a second REFEDIT names the
        /// block checked out, QSAVE and SAVEAS say the drawing cannot be saved, any other (BEDIT) is named.
        /// </summary>
        /// <param name="command">The command, "-" of its typed form left off if given.</param>
        /// <returns>The line.</returns>
        public string NotAllowedFor(string command)
        {
            string name = (command ?? string.Empty).TrimStart('-').ToUpperInvariant();

            if (name == "REFEDIT")
            {
                return CadTexts.Format("cmd.document.command-not-allowed-already-checked-out", Name);
            }

            return name == "QSAVE" || name == "SAVEAS"
                ? CadTexts.Get("cmd.document.drawing-save-not-allowed-during-reference")
                : CadTexts.Format("cmd.document.command-not-allowed-during-reference-editing", name);
        }

        /// <summary>Gets the handles of the references that lead to the block, the one in a space first; one for a reference of a space, two for a reference nested in it.</summary>
        public IReadOnlyList<string> Chain => Header.Chain;

        /// <summary>Gets whether the objects outside the working set are locked, as the edit opened.</summary>
        public bool LocksObjects => Header.LocksObjects;

        /// <summary>Gets whether the attribute definitions of the block are in the working set, as the edit opened.</summary>
        public bool ShowsAttributeDefinitions => Header.AttributeDefinitions;

        /// <summary>
        /// Gets the handles of the objects in the working set that are still in the drawing, in ordinal order: the copies of the
        /// block's objects and the objects added since, those erased or taken out left out.
        /// </summary>
        public IReadOnlyList<string> WorkingSet => _document.RefEditWorkingSet();
    }
}
