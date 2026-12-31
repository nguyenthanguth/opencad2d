using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The object inside a block reference that a point reaches, which LAYOFF and LAYFRZ take the layer of by their Block
    /// selection setting.
    /// </summary>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// The object a pick on a block reference means at a nesting level, as AutoCAD 2021's LAYOFF and LAYFRZ take it: going
        /// down from the reference, at each block the object whose box, put where the references draw it, holds the point within
        /// the aperture, the smallest where several do and the first of the block on a tie (the way REFEDIT's nested pick takes
        /// one); a reference it finds is gone into, an object that is none ends the descent. Block nesting level Block takes the
        /// reference the object is in, the innermost; Entity the object itself; None the reference picked.
        /// </summary>
        /// <param name="database">The drawing, whose layers say which objects are drawn: one on a frozen or switched-off layer
        /// (layer 0 inside a block being the layer of the reference it is in), or made invisible, is not reached.</param>
        /// <param name="top">The reference picked, in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        /// <param name="aperture">How far from an object's box the point still reaches it.</param>
        /// <param name="entity">Whether the object itself is wanted rather than the reference it is in.</param>
        /// <returns>The object; <paramref name="top"/> where nothing inside it is reached, or the block is an external
        /// reference's or an array's, whose objects are not gone into.</returns>
        internal static DxfEntity FindNestedPick(
            DxfDatabase database,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity
        ) => NestedFrom(database, null, null, top, at, aperture, entity, out _, out _);

        /// <summary>
        /// Where an object a nested pick reaches stands: the references gone through from the one picked to the one holding it,
        /// the transformation that places that holder's block in the drawing, the drawing the object is in (this one, or an
        /// external reference's) and the name of the innermost external reference gone into, empty where none was.
        /// </summary>
        internal sealed class NestedObject
        {
            internal List<DxfBlockReference> Chain { get; } = new List<DxfBlockReference>();

            internal DxfEntity Entity { get; set; }

            internal GeoTransform3 Placing { get; set; }

            internal DxfDatabase Owner { get; set; }

            internal string Xref { get; set; } = string.Empty;
        }

        /// <summary>
        /// The object inside a block reference a point reaches, as NCOPY picks it: the drawn object nearest the point within the
        /// aperture, however deep, going into external references and every cell of a MINSERT, and only where an XCLIP shows it.
        /// A circle of radius 100 is taken at a point on it over a short line 4 away, though the line's box is far smaller.
        /// </summary>
        /// <param name="top">The reference picked, in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        /// <param name="aperture">How far from an object the point still reaches it.</param>
        /// <returns>The object and where it stands, in the first cell of a MINSERT; null where the pick reaches nothing inside.</returns>
        internal NestedObject FindNestedObject(DxfBlockReference top, GeoPoint2 at, double aperture)
        {
            using (var measures = new TextMeasures(Xrefs?.Document))
            {
                var walk = new NestedWalk(this, measures, at, aperture);
                walk.Enter(top, GeoTransform3.Identity, Database, top.Layer, string.Empty, DrawingFolder);
                return walk.Best;
            }
        }

        // One NCOPY pick: down every drawn object of a reference, keeping the one nearest the point.
        private sealed class NestedWalk
        {
            private readonly CadDocument _document;
            private readonly TextMeasures _measures;
            private readonly GeoPoint2 _at;
            private readonly double _aperture;
            private readonly List<DxfBlockReference> _chain = new List<DxfBlockReference>();

            // The MINSERTs gone through, each as the steps between its columns and rows in the drawing.
            private readonly List<(GeoVector3 Across, GeoVector3 Up, int Columns, int Rows)> _grids =
                new List<(GeoVector3 Across, GeoVector3 Up, int Columns, int Rows)>();

            // The XCLIP boundaries gone through, each with how many MINSERTs lie above it.
            private readonly List<(int Level, IReadOnlyList<GeoPoint2> Ring)> _clips =
                new List<(int Level, IReadOnlyList<GeoPoint2> Ring)>();
            private double _least = double.PositiveInfinity;
            private double _area = double.PositiveInfinity;

            // The box of what each block holds, in its own coordinates, worked out once in the pick; null where it has no bound.
            private readonly Dictionary<DxfBlockTableRecord, GeoAabb3?> _boxes =
                new Dictionary<DxfBlockTableRecord, GeoAabb3?>();

            // What draws an object to ask it how far the point is, one for each drawing.
            private readonly Dictionary<DxfDatabase, DisplayBuilder> _builders =
                new Dictionary<DxfDatabase, DisplayBuilder>();

            internal NestedWalk(CadDocument document, TextMeasures measures, GeoPoint2 at, double aperture)
            {
                _document = document;
                _measures = measures;
                _at = at;
                _aperture = aperture;
            }

            internal NestedObject Best { get; private set; }

            internal void Enter(
                DxfBlockReference reference,
                GeoTransform3 outer,
                DxfDatabase owner,
                string carrier,
                string where,
                string folder
            )
            {
                DxfBlockTableRecord block = reference.BlockTableRecord;

                // The same eight levels as REFEDIT's list of nested references.
                if (block == null || _chain.Count >= 8)
                {
                    return;
                }

                CadXrefContent opened = null;
                DxfBlockTableRecord source = block;
                GeoTransform3 into = outer.Multiply(reference.BlockTransform);
                string inside = where;
                string below = carrier;

                if (block.IsFromExternalReference)
                {
                    opened = _document.Xrefs?.ContentOf(block, folder, out _);

                    if (opened == null)
                    {
                        return;
                    }

                    source = opened.Database.ModelSpace;
                    into = outer.Multiply(PlacingOf(reference, opened));
                    inside = block.Name + "|";
                    folder = System.IO.Path.GetDirectoryName(opened.FullPath);
                    below = null;
                }

                int grids = _grids.Count;
                int clips = _clips.Count;

                if (reference is DxfMInsertBlock array)
                {
                    _grids.Add(GridOf(array, outer));
                }

                _chain.Add(reference);

                // Attributes stand beside the reference, not inside its block.
                foreach (DxfAttributeReference attribute in reference.AttributeCollection.Cast<DxfAttributeReference>())
                {
                    if (!attribute.Invisible && IsDrawn(_document.Database, attribute, carrier, where))
                    {
                        Offer(attribute, outer, owner, where);
                    }
                }

                // The clip is of the block's content, and not of the attributes.
                DxfSpatialFilter filter = reference.DrawnFilter;

                if (
                    filter != null
                    && filter.IsEnabled
                    && CadSpatialClips.ShownOutline(_document, reference, filter) is IReadOnlyList<GeoPoint2> ring
                )
                {
                    _clips.Add(
                        (
                            _grids.Count,
                            ring.Select(p => into.Transform(new GeoPoint3(p.X, p.Y, 0.0)))
                                .Select(p => new GeoPoint2(p.X, p.Y))
                                .ToList()
                        )
                    );
                }

                DxfDatabase held = opened != null ? opened.Database : owner;

                // The objects of an external reference come with their boxes worked out once: outside a MINSERT, what is not
                // near the point is skipped before it is copied and placed.
                IEnumerable<(DxfEntity Entity, GeoAabb3? Known)> pool =
                    opened != null
                        ? opened
                            .BoxedObjects()
                            .Select(b => (b.Entity, _measures.CoarseBoxOf(b.Entity, b.Box, opened.Database)))
                        : Candidates(source, false).Select(e => (e, (GeoAabb3?)null));

                foreach ((DxfEntity candidate, GeoAabb3? known) in pool)
                {
                    if (CadTextBorders.IsBorder(candidate))
                    {
                        continue;
                    }

                    if (
                        _grids.Count == 0
                        && !(candidate is DxfBlockReference)
                        && known is GeoAabb3 kept
                        && (kept.IsEmpty || !Near(kept.TransformBy(into)))
                    )
                    {
                        continue;
                    }

                    if (!IsDrawn(_document.Database, candidate, below, inside))
                    {
                        continue;
                    }

                    if (candidate is DxfBlockReference nested)
                    {
                        if (!Reaches(nested, into, held))
                        {
                            continue;
                        }

                        Enter(nested, into, held, LayerInBlock(nested, below, inside), inside, folder);
                    }
                    else
                    {
                        Offer(candidate, into, held, inside);
                    }
                }

                _chain.RemoveAt(_chain.Count - 1);
                _grids.RemoveRange(grids, _grids.Count - grids);
                _clips.RemoveRange(clips, _clips.Count - clips);
            }

            private bool Near(GeoAabb3 box) => Near(box, _at);

            // Whether the point, seen through the MINSERTs and clips gone through, comes near a box of the drawing.
            private bool Reaches(GeoAabb3 box) => !box.IsEmpty && Points(box, 0, _at).Any(point => Near(box, point));

            // Whether anything a reference shows can be near the point: its block's box put where it stands, in every cell of a
            // MINSERT, and its attributes. One whose box has no bound, or is an external reference's, is gone into.
            private bool Reaches(DxfBlockReference reference, GeoTransform3 outer, DxfDatabase owner)
            {
                try
                {
                    GeoAabb3? box = ShownBox(reference, owner);

                    return !(box is GeoAabb3 kept) || !kept.IsEmpty && Reaches(outer.Transform(kept));
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    return true;
                }
            }

            // The box of what a reference shows, in the coordinates it stands in.
            private GeoAabb3? ShownBox(DxfBlockReference reference, DxfDatabase owner)
            {
                DxfBlockTableRecord block = reference.BlockTableRecord;

                if (block == null)
                {
                    return GeoAabb3.Empty;
                }

                if (block.IsFromExternalReference || !(BlockBox(block, owner) is GeoAabb3 held))
                {
                    return null;
                }

                GeoAabb3 box = held.IsEmpty ? held : reference.BlockTransform.Transform(held);

                if (reference is DxfMInsertBlock array && !box.IsEmpty)
                {
                    (GeoVector3 across, GeoVector3 up, int columns, int rows) = GridOf(array, GeoTransform3.Identity);
                    GeoVector3 wide = across * (columns - 1);
                    GeoVector3 high = up * (rows - 1);
                    GeoAabb3 first = box;

                    foreach (GeoVector3 shift in new[] { wide, high, wide + high })
                    {
                        box = box.Union(GeoTransform3.Translation(shift).Transform(first));
                    }
                }

                foreach (DxfAttributeReference attribute in reference.AttributeCollection.Cast<DxfAttributeReference>())
                {
                    box = box.Union(_measures.ExtentsOf(attribute, GeoTransform3.Identity, owner));
                }

                return box;
            }

            private GeoAabb3? BlockBox(DxfBlockTableRecord block, DxfDatabase owner)
            {
                if (_boxes.TryGetValue(block, out GeoAabb3? known))
                {
                    return known;
                }

                // A block that inserts itself adds nothing to its own box.
                _boxes[block] = GeoAabb3.Empty;
                GeoAabb3 whole = GeoAabb3.Empty;
                bool bounded = true;

                foreach (DxfEntity entity in Candidates(block, false))
                {
                    try
                    {
                        GeoAabb3? box =
                            entity is DxfBlockReference reference ? ShownBox(reference, owner)
                            : entity is DxfRay || entity is DxfXline ? (GeoAabb3?)null
                            : entity is DxfDBText || entity is DxfMText
                                ? _measures.ExtentsOf(entity, GeoTransform3.Identity, owner)
                            : Widened(entity, CadSolids.ExtentsOf(entity));

                        if (box is GeoAabb3 found)
                        {
                            whole = found.IsEmpty ? whole : whole.Union(found);
                        }
                        else
                        {
                            bounded = false;
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is NotSupportedException
                        )
                    {
                        bounded = false;
                    }
                }

                GeoAabb3? result = bounded ? whole : (GeoAabb3?)null;
                _boxes[block] = result;
                return result;
            }

            // The polyline whose width makes it wider than its points say.
            private static DxfPolyline WideOf(DxfEntity entity)
            {
                DxfPolyline polyline =
                    entity as DxfPolyline ?? (entity is DxfPolyline2d heavy ? CadCommands.LightweightOf(heavy) : null);

                return polyline != null && HalfWidthOf(polyline) > 0.0 ? polyline : null;
            }

            private static double HalfWidthOf(DxfPolyline polyline)
            {
                double widest = 0.0;

                for (int i = 0; i < polyline.NumberOfVertices; i++)
                {
                    widest = Math.Max(widest, Math.Max(polyline.GetStartWidthAt(i), polyline.GetEndWidthAt(i)));
                }

                return widest / 2.0;
            }

            private static GeoAabb3 Widened(DxfEntity entity, GeoAabb3 box)
            {
                if (box.IsEmpty || !(WideOf(entity) is DxfPolyline wide))
                {
                    return box;
                }

                double half = HalfWidthOf(wide);
                var reach = new GeoVector3(half, half, 0.0);
                return box.Union(new GeoAabb3(box.Min - reach, box.Max + reach));
            }

            // How far a point is from the border of a wide polyline, as AutoCAD 2021 picks one: of a polyline 20 wide, a point 10
            // from its centre line is on it and one 8 from it is not.
            private static double BorderAway(DxfPolyline wide, GeoPoint2 point)
            {
                GeoPoint3 near = wide.GetClosestPointTo(new GeoPoint3(point.X, point.Y, wide.GetPoint3dAt(0).Z), false);
                double parameter = wide.GetParameterAtPoint(near);
                int count = wide.NumberOfVertices;
                int segments = wide.Closed ? count : count - 1;
                int index = Math.Max(0, Math.Min(segments - 1, (int)Math.Floor(parameter)));
                double fraction = Math.Max(0.0, Math.Min(1.0, parameter - index));
                double half =
                    (wide.GetStartWidthAt(index) * (1.0 - fraction) + wide.GetEndWidthAt(index) * fraction) / 2.0;
                double x = point.X - near.X;
                double y = point.Y - near.Y;
                double away = Math.Sqrt(x * x + y * y);
                bool atEnd = !wide.Closed && (parameter <= 1E-9 || parameter >= segments - 1E-9);

                if (atEnd)
                {
                    // Past an open end the border is the cap across it.
                    GeoPoint3 other = wide.GetPointAtParameter(parameter <= 1E-9 ? 1E-6 : segments - 1E-6);
                    double wayX = other.X - near.X;
                    double wayY = other.Y - near.Y;
                    double length = Math.Sqrt(wayX * wayX + wayY * wayY);

                    if (length > 0.0)
                    {
                        double along = (x * wayX + y * wayY) / length;
                        double across = Math.Abs(x * wayY - y * wayX) / length;

                        if (along < -1E-9)
                        {
                            double beyond = Math.Max(0.0, across - half);
                            return Math.Sqrt(along * along + beyond * beyond);
                        }
                    }
                }

                return Math.Abs(away - half);
            }

            private bool Near(GeoAabb3 box, GeoPoint2 point) =>
                point.X >= box.Min.X - _aperture
                && point.X <= box.Max.X + _aperture
                && point.Y >= box.Min.Y - _aperture
                && point.Y <= box.Max.Y + _aperture;

            private static (GeoVector3 Across, GeoVector3 Up, int Columns, int Rows) GridOf(
                DxfMInsertBlock array,
                GeoTransform3 outer
            )
            {
                int columns = Math.Max(1, (int)array.Columns);
                int rows = Math.Max(1, (int)array.Rows);
                GeoPoint3 origin = outer.Transform(GeoPoint3.Origin);

                // The shifts come row by row: the second is a column's step, the one after a whole row a row's.
                GeoVector3 Step(int index) =>
                    outer.Transform(GeoPoint3.Origin + array.InternalCellShifts(false).ElementAt(index)) - origin;

                return (
                    columns > 1 ? Step(1) : GeoVector3.Zero,
                    rows > 1 ? Step(columns) : GeoVector3.Zero,
                    columns,
                    rows
                );
            }

            private void Offer(DxfEntity entity, GeoTransform3 into, DxfDatabase owner, string inside)
            {
                // AutoCAD 2021's NCOPY copies a PDF underlay out of an external reference, and not out of a block.
                if (entity is DxfPdfUnderlay && inside.Length == 0)
                {
                    return;
                }

                try
                {
                    // A table, a multiline and an underlay have no extents of their own: they are boxed and measured by
                    // what is drawn of them. A table is taken whole, on its lines and its words.
                    // So is a text a mirrored reference draws backwards, which a copy turned readable would put elsewhere.
                    // A text of a mirrored reference is turned and laid out to be picked, which one that is away is spared.
                    if (
                        entity is DxfDBText words
                        && !(words is DxfAttributeDefinition)
                        && !Reaches(into.Transform(AtMost(words)))
                    )
                    {
                        return;
                    }

                    DxfDBText mirrored = CadCommands.SeenInMirror(entity, into);
                    IReadOnlyList<DisplayItem2> drawn =
                        entity is DxfTable || entity is DxfPdfUnderlay || entity is DxfUnknownEntity
                            ? ItemsOf(entity, into, owner)
                        : mirrored != null ? Builder(owner).BuildLoose(new DxfEntity[] { mirrored })
                        : null;

                    // Most objects are away: their own box, put where they stand, says so without placing them.
                    if (
                        drawn == null
                        && !(entity is DxfDBText || entity is DxfMText || entity is DxfDimension)
                        && !(entity is DxfRay || entity is DxfXline)
                        && !Reaches(into.Transform(Widened(entity, entity.GeometricExtents)))
                    )
                    {
                        return;
                    }

                    GeoAabb3 box = drawn == null ? BoxOf(entity, into, owner) : BoxOf(drawn);

                    if (box.IsEmpty)
                    {
                        return;
                    }

                    double distance = double.PositiveInfinity;

                    foreach (GeoPoint2 point in Points(box, 0, _at))
                    {
                        double away =
                            drawn == null ? Away(entity, into, owner, box, point)
                            : Near(box, point) ? drawn.Min(item => item.DistanceTo(point.X, point.Y))
                            : double.PositiveInfinity;
                        distance = Math.Min(distance, away);
                    }

                    double area = (box.Max.X - box.Min.X) * (box.Max.Y - box.Min.Y);

                    // AutoCAD 2021 takes a line within the aperture before the fill the pick is inside of: a fill reached
                    // only by being picked in counts as one at the aperture's edge.
                    if (distance <= 1E-9 && (entity is DxfHatch || entity is DxfSolid || entity is DxfWipeout))
                    {
                        distance = _aperture;
                    }

                    if (
                        distance <= _aperture
                        && (distance < _least - 1E-9 || distance <= _least + 1E-9 && area < _area)
                    )
                    {
                        _least = distance;
                        _area = area;
                        Best = new NestedObject
                        {
                            Entity = entity,
                            Placing = into,
                            Owner = owner,
                            Xref = inside.TrimEnd('|'),
                        };
                        Best.Chain.AddRange(_chain);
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

            // A box no words of a text leave, found without laying them out: about the points it is held at, as far as its
            // characters reach at twice as wide as high. A font not found gives the words no extents to go by.
            private static GeoAabb3 AtMost(DxfDBText text)
            {
                double reach =
                    text.Height * (1.0 + 2.0 * Math.Max(1.0, Math.Abs(text.WidthFactor)) * text.TextString.Length);
                var room = new GeoVector3(reach, reach, reach);
                GeoPoint3 a = text.Position;
                GeoPoint3 b = text.AlignmentPoint;
                var low = new GeoPoint3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
                var high = new GeoPoint3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
                return new GeoAabb3(low - room, high + room);
            }

            private GeoAabb3 BoxOf(DxfEntity entity, GeoTransform3 into, DxfDatabase owner)
            {
                if (entity is DxfDimension dimension)
                {
                    return into.Transform(dimension.GeometricExtents);
                }

                // A circle of a block scaled unlike along its axes is measured as the ellipse it is drawn as.
                return entity is DxfCircle || entity is DxfArc || entity is DxfEllipse
                    ? CadCommands.Placed(entity, into).GeometricExtents
                    : Widened(entity, _measures.ExtentsOf(entity, into, owner));
            }

            // The pick point as the first cell of each MINSERT sees it, for the cells that bring the box near it and the clips.
            private IEnumerable<GeoPoint2> Points(GeoAabb3 box, int level, GeoPoint2 point)
            {
                foreach ((int Level, IReadOnlyList<GeoPoint2> Ring) clip in _clips)
                {
                    if (clip.Level == level && !CadBoundaryFinder.Inside(clip.Ring, point))
                    {
                        yield break;
                    }
                }

                if (level == _grids.Count)
                {
                    yield return point;
                    yield break;
                }

                (GeoVector3 across, GeoVector3 up, int columns, int rows) = _grids[level];
                double halfX = (box.Max.X - box.Min.X) / 2.0;
                double halfY = (box.Max.Y - box.Min.Y) / 2.0;
                double reach = Math.Sqrt(halfX * halfX + halfY * halfY) + _aperture;

                // The cells of the MINSERTs further in carry the box further still.
                for (int i = level + 1; i < _grids.Count; i++)
                {
                    reach +=
                        _grids[i].Across.Length * (_grids[i].Columns - 1) + _grids[i].Up.Length * (_grids[i].Rows - 1);
                }

                double x = point.X - (box.Min.X + box.Max.X) / 2.0;
                double y = point.Y - (box.Min.Y + box.Max.Y) / 2.0;
                double cross = across.X * up.Y - across.Y * up.X;
                (int First, int Last) Cells(GeoVector3 step, GeoVector3 other, int count, double sign)
                {
                    double square = step.X * step.X + step.Y * step.Y;

                    if (square <= 1E-18)
                    {
                        return (0, 0);
                    }

                    double middle;
                    double half;

                    if (Math.Abs(cross) > 1E-9 * square)
                    {
                        middle = sign * (x * other.Y - y * other.X) / cross;
                        half = reach * other.Length / Math.Abs(cross);
                    }
                    else
                    {
                        middle = (x * step.X + y * step.Y) / square;
                        half = reach / Math.Sqrt(square);
                    }

                    int from = (int)Math.Max(0.0, Math.Min(count - 1, Math.Ceiling(middle - half)));
                    int to = (int)Math.Max(0.0, Math.Min(count - 1, Math.Floor(middle + half)));
                    return (from, Math.Min(to, from + 63));
                }

                (int First, int Last) column = Cells(across, up, columns, 1.0);
                (int First, int Last) row = Cells(up, across, rows, -1.0);

                for (int r = row.First; r <= row.Last; r++)
                {
                    for (int k = column.First; k <= column.Last; k++)
                    {
                        var shifted = new GeoPoint2(
                            point.X - across.X * k - up.X * r,
                            point.Y - across.Y * k - up.Y * r
                        );

                        foreach (GeoPoint2 found in Points(box, level + 1, shifted))
                        {
                            yield return found;
                        }
                    }
                }
            }

            // How far a point is from an object as it is drawn: from a curve itself or a wide polyline's border, from what a
            // dimension is drawn with, and for anything else from what the display draws of it, a fill or a text's letters.
            private double Away(DxfEntity entity, GeoTransform3 into, DxfDatabase owner, GeoAabb3 box, GeoPoint2 point)
            {
                if (!Near(box, point))
                {
                    return double.PositiveInfinity;
                }

                if (entity is DxfDimension dimension && dimension.DimBlock != null)
                {
                    double least = _aperture;

                    foreach (DxfEntity part in Candidates(dimension.DimBlock, false))
                    {
                        if (part is DxfCurve)
                        {
                            least = Math.Min(least, Away(part, into, owner, BoxOf(part, into, owner), point));
                        }
                    }

                    return least;
                }

                if (WideOf(entity) != null && WideOf(CadCommands.Placed(entity, into)) is DxfPolyline wide)
                {
                    return BorderAway(wide, point);
                }

                if (entity is DxfCurve && CadCommands.Placed(entity, into) is DxfCurve curve)
                {
                    GeoPoint3 near = curve.GetClosestPointTo(new GeoPoint3(point.X, point.Y, box.Min.Z), false);
                    double x = near.X - point.X;
                    double y = near.Y - point.Y;
                    return Math.Sqrt(x * x + y * y);
                }

                return Drawn(entity, into, owner, point);
            }

            // What cannot be drawn alone stays reachable by its box.
            private double Drawn(DxfEntity entity, GeoTransform3 into, DxfDatabase owner, GeoPoint2 point)
            {
                if (_document == null)
                {
                    return _aperture;
                }

                try
                {
                    IReadOnlyList<DisplayItem2> items = ItemsOf(entity, into, owner);

                    return items.Count == 0 ? _aperture : items.Min(item => item.DistanceTo(point.X, point.Y));
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    return _aperture;
                }
            }

            private DisplayBuilder Builder(DxfDatabase owner)
            {
                if (!_builders.TryGetValue(owner, out DisplayBuilder builder))
                {
                    _builders.Add(owner, builder = new DisplayBuilder(owner, _document));
                }

                return builder;
            }

            // What the display draws of an object put where it stands.
            private IReadOnlyList<DisplayItem2> ItemsOf(DxfEntity entity, GeoTransform3 into, DxfDatabase owner)
            {
                DisplayBuilder builder = Builder(owner);

                // A table is drawn by its block, which a copy of it in no drawing has not: what it is drawn with is placed, each
                // on its own, which any scale can do.
                return builder.BuildLoose(
                    entity is DxfTable table && table.BlockTableRecord != null
                        ? table.Explode().Select(part => PartPlaced(part, into)).ToArray()
                        : new[] { CadCommands.Placed(entity, into) }
                );
            }

            // A part of a table put where it stands; words a sheared insert cannot hold are reached by their box so placed.
            private static DxfEntity PartPlaced(DxfEntity part, GeoTransform3 into)
            {
                try
                {
                    return CadCommands.Placed(part, into);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    GeoAabb3 box = part.GeometricExtents;
                    var outline = new DxfPolyline { Closed = true };

                    foreach (
                        GeoPoint3 corner in new[]
                        {
                            box.Min,
                            new GeoPoint3(box.Max.X, box.Min.Y, box.Min.Z),
                            box.Max,
                            new GeoPoint3(box.Min.X, box.Max.Y, box.Min.Z),
                        }
                    )
                    {
                        GeoPoint3 at = into.Transform(corner);
                        outline.AddVertexAt(outline.NumberOfVertices, new GeoPoint2(at.X, at.Y), 0.0, 0.0, 0.0);
                    }

                    return outline;
                }
            }

            private static GeoAabb3 BoxOf(IReadOnlyList<DisplayItem2> items)
            {
                GeoAabb3 whole = GeoAabb3.Empty;

                foreach (DisplayBox box in items.Select(item => item.Bounds))
                {
                    var found = new GeoAabb3(
                        new GeoPoint3(box.MinX, box.MinY, 0.0),
                        new GeoPoint3(box.MaxX, box.MaxY, 0.0)
                    );
                    whole = whole.IsEmpty ? found : whole.Union(found);
                }

                return whole;
            }
        }

        /// <summary>
        /// The name of the layer a pick on a block reference means for LAYOFF and LAYFRZ, which <see cref="FindNestedPick"/>
        /// gives the object of, but going into an external reference as into a block, as AutoCAD 2021 does: the object of the
        /// drawing it names is on that drawing's layer under the reference's name (<c>grid|WALL</c>), layer 0 staying layer 0, and an
        /// external reference inside that drawing is gone into the same way, its layers named after it (<c>column|WALL</c>).
        /// Block nesting level Block takes the layer of the object itself where it stands in the external reference (not in a
        /// block of it), the layer of the innermost block reference it is in otherwise whatever layer the object is on (a line on
        /// layer 0 in a block on FURN of grid: <c>grid|FURN</c>; where that block is itself on layer 0, in a block on FURN, layer
        /// 0); Entity the layer of the object itself; None the layer of the reference picked.
        /// </summary>
        /// <param name="top">The reference picked, in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        /// <param name="aperture">How far from an object's box the point still reaches it.</param>
        /// <param name="entity">Whether the object itself is wanted rather than the block reference it is in.</param>
        /// <param name="holder">The layer of the reference the object is in, the innermost, named as the layer is (<c>a|FURN</c>
        /// for one placed in the external reference a on FURN, the layer of <paramref name="top"/> for one placed in the drawing):
        /// what a layer the drawing has no record of falls back to.</param>
        /// <returns>The layer's name as the drawing's table holds it; where nothing inside the reference is reached, or its
        /// file is not found or is unloaded, the layer of the reference.</returns>
        internal string FindNestedLayer(
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            out string holder
        )
        {
            NestedFrom(Database, Xrefs, DrawingFolder, top, at, aperture, entity, out string layer, out holder);
            return layer;
        }

        // The descent of FindNestedPick; given the external references of the drawing and its folder it goes into them too, and
        // says the name of the layer it means in the drawing's table, and the layer of the reference the object is in. A text is
        // reached anywhere on its box where the drawing's fonts are known (that is, where the references are given, as for LAYOFF),
        // at its point alone where they are not (the pick of a snap or of nentselp).
        private static DxfEntity NestedFrom(
            DxfDatabase database,
            CadXrefManager xrefs,
            string folder,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            out string layer,
            out string holder
        )
        {
            using (var measures = new TextMeasures(xrefs?.Document))
            {
                return NestedFrom(database, xrefs, folder, top, at, aperture, entity, measures, out layer, out holder);
            }
        }

        private static DxfEntity NestedFrom(
            DxfDatabase database,
            CadXrefManager xrefs,
            string folder,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            TextMeasures measures,
            out string layer,
            out string holder
        )
        {
            DxfBlockReference current = top;
            GeoTransform3 outer = GeoTransform3.Identity;
            GeoTransform3 placing = top.BlockTransform;
            string carrier = top.Layer;

            // What the layers of the drawing the objects in hand come from are named after: "" for the drawing itself,
            // "grid|" for the objects of an external reference named grid, as the layer table and the display name them (the
            // objects of a reference inside grid are "column|", not "grid|column|": AutoCAD 2021 names a nested one so).
            // Where is that of the reference in hand, inside that of the objects of its block or of the drawing it names.
            string where = string.Empty;

            // The drawing the objects in hand are in: the host's, or the one the last external reference gone into names.
            DxfDatabase owner = database;

            // The same eight levels as REFEDIT's list of nested references.
            for (int depth = 0; depth < 8; depth++)
            {
                DxfBlockTableRecord block = current.BlockTableRecord;
                DxfBlockTableRecord source = null;
                CadXrefContent opened = null;
                GeoTransform3 into = placing;
                string inside = where;
                bool inXref = false;

                if (block != null && !(current is DxfMInsertBlock))
                {
                    if (!block.IsFromExternalReference)
                    {
                        source = block;
                    }
                    else
                    {
                        CadXrefContent content = xrefs?.ContentOf(block, folder, out _);

                        if (content != null)
                        {
                            opened = content;
                            source = content.Database.ModelSpace;
                            into = outer.Multiply(PlacingOf(current, content));
                            inside = block.Name + "|";
                            inXref = true;
                            folder = System.IO.Path.GetDirectoryName(content.FullPath);
                            carrier = null;
                        }
                    }
                }

                if (source == null)
                {
                    layer = holder = NameOf(current.Layer, where);
                    return current;
                }

                DxfEntity best = null;
                double least = double.PositiveInfinity;

                // The objects of a drawing an external reference names come with their boxes in its own coordinates, worked out
                // once: a pick skips at once those that, moved to where the reference draws them, are not near the point, and
                // copies and places only the rest.
                IEnumerable<(DxfEntity Entity, GeoAabb3? Known)> pool =
                    opened != null
                        ? opened
                            .BoxedObjects()
                            .Select(b => (b.Entity, measures.CoarseBoxOf(b.Entity, b.Box, opened.Database)))
                        : Candidates(source, false).Select(e => (e, (GeoAabb3?)null));
                owner = opened != null ? opened.Database : owner;

                foreach ((DxfEntity candidate, GeoAabb3? known) in pool)
                {
                    if (CadTextBorders.IsBorder(candidate))
                    {
                        continue;
                    }

                    if (known is GeoAabb3 kept)
                    {
                        GeoAabb3 coarse = kept.IsEmpty ? kept : kept.TransformBy(into);

                        if (
                            coarse.IsEmpty
                            || at.X < coarse.Min.X - aperture
                            || at.X > coarse.Max.X + aperture
                            || at.Y < coarse.Min.Y - aperture
                            || at.Y > coarse.Max.Y + aperture
                        )
                        {
                            continue;
                        }
                    }

                    if (!IsDrawn(database, candidate, carrier, inside))
                    {
                        continue;
                    }

                    GeoAabb3 box;
                    bool unbounded = false;

                    try
                    {
                        if (
                            xrefs != null
                            && candidate is DxfBlockReference nested
                            && !(nested is DxfMInsertBlock)
                            && nested.BlockTableRecord != null
                            && nested.BlockTableRecord.IsFromExternalReference
                        )
                        {
                            // A reference to an external reference of its own: its block holds no shape here, so it is
                            // boxed by the drawing it names, as REFEDIT boxes it.
                            CadXrefContent below = xrefs.ContentOf(nested.BlockTableRecord, folder, out _);

                            if (below == null)
                            {
                                continue;
                            }

                            GeoAabb3? model = below.ModelBox();
                            unbounded = model == null;
                            box = unbounded
                                ? GeoAabb3.Empty
                                : model.Value.TransformBy(into.Multiply(PlacingOf(nested, below)));
                        }
                        else
                        {
                            box =
                                candidate is DxfBlockReference reference ? measures.ExtentsOf(reference, into, owner)
                                : candidate is DxfDimension dimension ? into.Transform(dimension.GeometricExtents)
                                : measures.ExtentsOf(candidate, into, owner);
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is NotSupportedException
                        )
                    {
                        // An object that cannot be placed is not one the pick can reach.
                        continue;
                    }

                    if (
                        !unbounded
                        && (
                            box.IsEmpty
                            || at.X < box.Min.X - aperture
                            || at.X > box.Max.X + aperture
                            || at.Y < box.Min.Y - aperture
                            || at.Y > box.Max.Y + aperture
                        )
                    )
                    {
                        continue;
                    }

                    double area = unbounded ? double.MaxValue : (box.Max.X - box.Min.X) * (box.Max.Y - box.Min.Y);

                    if (best == null || area < least)
                    {
                        least = area;
                        best = candidate;
                    }
                }

                if (best == null)
                {
                    layer = holder = NameOf(current.Layer, where);
                    return current;
                }

                if (!(best is DxfBlockReference inner))
                {
                    // AutoCAD 2021 (accoreconsole, LAYOFF with Block nesting level Block): an object standing in an external
                    // reference itself gives its own layer, layer 0 too; one inside a block of it gives the layer of that block's
                    // reference, whatever layer the object is on (a line on layer 0 in a block on FURN of grid: grid|FURN), however
                    // deep the reference is nested.
                    if (entity || inXref)
                    {
                        layer = NameOf(best.Layer, inside);
                        holder = NameOf(current.Layer, where);
                        return best;
                    }

                    layer = holder = NameOf(current.Layer, where);
                    return current;
                }

                current = inner;
                carrier = LayerInBlock(inner, carrier, inside);
                outer = into;
                placing = into.Multiply(inner.BlockTransform);
                where = inside;
            }

            layer = holder = NameOf(current.Layer, where);
            return current;
        }

        /// <summary>
        /// The words of the texts a pick measures, in the fonts of the document that shows the drawing: the drawing of a text (the
        /// host's, or one an external reference names) is lent them once for the pick, whatever number of texts it meets, and the
        /// box of what a block holds is worked out once for each block, whatever number of references to it there are.
        /// </summary>
        internal sealed class TextMeasures : IDisposable
        {
            private readonly CadDocument _document;
            private readonly Dictionary<DxfDatabase, IDisposable> _lent = new Dictionary<DxfDatabase, IDisposable>();
            private readonly Dictionary<DxfBlockTableRecord, bool> _holds = new Dictionary<DxfBlockTableRecord, bool>();
            private readonly HashSet<DxfBlockTableRecord> _walking = new HashSet<DxfBlockTableRecord>();
            private readonly HashSet<DxfBlockTableRecord> _boxing = new HashSet<DxfBlockTableRecord>();
            private bool _met;
            private readonly Dictionary<DxfBlockTableRecord, GeoAabb3> _boxes =
                new Dictionary<DxfBlockTableRecord, GeoAabb3>();

            internal TextMeasures(CadDocument document)
            {
                _document = document;
            }

            /// <summary>
            /// The box the pool of a drawing's objects is first sifted by: that of a text taken from where it is placed and how many
            /// letters it has (a box that holds its words however the fonts draw them, as the hatch finder takes it); that of a
            /// reference to a block that holds a text, the box of what the block holds, measured once for the block, put where the
            /// reference places it, not the point the drawing's extents give for it before its fonts are known; any other object keeps
            /// the box it has.
            /// </summary>
            internal GeoAabb3? CoarseBoxOf(DxfEntity entity, GeoAabb3? known, DxfDatabase owner)
            {
                if (_document == null)
                {
                    return known;
                }

                if (
                    (entity is DxfDBText || entity is DxfMText)
                    && CadBoundaryFinder.CoarseTextBox(entity, out DisplayBox coarse)
                )
                {
                    return new GeoAabb3(
                        new GeoPoint3(coarse.MinX, coarse.MinY, 0.0),
                        new GeoPoint3(coarse.MaxX, coarse.MaxY, 0.0)
                    );
                }

                if (
                    !(entity is DxfBlockReference reference)
                    || reference is DxfMInsertBlock
                    || !Holds(reference.BlockTableRecord, 0)
                )
                {
                    return known;
                }

                try
                {
                    return Placed(HeldBox(reference.BlockTableRecord, owner), reference.BlockTransform);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    // What cannot be measured is not sifted out: its box is the one it has.
                    return null;
                }
            }

            /// <summary>The extents of an object put where a reference draws it; a text, or a block that holds one, measured in its drawing's fonts where they are known.</summary>
            internal GeoAabb3 ExtentsOf(DxfEntity entity, GeoTransform3 into, DxfDatabase owner)
            {
                if (_document != null && (entity is DxfDBText || entity is DxfMText))
                {
                    Lend(owner);
                }

                if (
                    _document != null
                    && entity is DxfBlockReference reference
                    && !(reference is DxfMInsertBlock)
                    && Holds(reference.BlockTableRecord, 0)
                )
                {
                    return Placed(HeldBox(reference.BlockTableRecord, owner), into.Multiply(reference.BlockTransform));
                }

                return entity is DxfBlockReference placed ? placed.GeometryExtentsBestFit(into)
                    : CadSolids.Is(entity) ? Placed(CadSolids.ExtentsOf(entity), into)
                    : entity.GetTransformedCopy(into).GeometricExtents;
            }

            // The box of what a block holds, in the block's own coordinates, its texts by their words: worked out once.
            private GeoAabb3 HeldBox(DxfBlockTableRecord block, DxfDatabase owner)
            {
                if (_boxes.TryGetValue(block, out GeoAabb3 kept))
                {
                    return kept;
                }

                if (!_boxing.Add(block))
                {
                    // A block that inserts itself, through others or not, adds nothing to its own box here.
                    _met = true;
                    return GeoAabb3.Empty;
                }

                Lend(owner);
                bool metBefore = _met;
                _met = false;
                GeoAabb3 whole = GeoAabb3.Empty;

                foreach (DxfEntity inner in block)
                {
                    if (inner.IsErased || inner is DxfAttributeDefinition)
                    {
                        continue;
                    }

                    GeoAabb3 box =
                        inner is DxfBlockReference nested
                        && !(nested is DxfMInsertBlock)
                        && Holds(nested.BlockTableRecord, 0)
                            ? Placed(HeldBox(nested.BlockTableRecord, owner), nested.BlockTransform)
                        : inner is DxfBlockReference other ? other.GeometryExtentsBestFit(GeoTransform3.Identity)
                        : CadSolids.ExtentsOf(inner);

                    if (!box.IsEmpty)
                    {
                        whole = whole.Union(box);
                    }
                }

                _boxing.Remove(block);

                if (!_met)
                {
                    _boxes[block] = whole;
                }

                _met |= metBefore;
                return whole;
            }

            // A box moved by a transform; an empty one stays empty.
            private static GeoAabb3 Placed(GeoAabb3 box, GeoTransform3 transform) =>
                box.IsEmpty ? box : box.TransformBy(transform);

            // Lends the fonts of a drawing, once for the pick.
            private void Lend(DxfDatabase owner)
            {
                if (!_lent.ContainsKey(owner))
                {
                    _lent.Add(owner, new Lisp.LispActiveX.MeasuringScope(_document, owner));
                }
            }

            // Whether a block holds a text, or a reference to a block that holds one, down the four levels the pick goes below it.
            // What is known of a block is kept only where it is the whole answer: a yes always, a no only where the walk was not
            // cut short by the four levels, or by the block inserting itself, as the same block reached from further up has less
            // of the four levels left to see its text with.
            private bool Holds(DxfBlockTableRecord block, int depth) => Holds(block, depth, out _);

            private bool Holds(DxfBlockTableRecord block, int depth, out bool whole)
            {
                whole = true;

                if (block == null)
                {
                    return false;
                }

                if (_holds.TryGetValue(block, out bool held))
                {
                    return held;
                }

                if (depth >= 4 || !_walking.Add(block))
                {
                    whole = false;
                    return false;
                }

                bool complete = true;

                foreach (DxfEntity inner in block)
                {
                    if (inner is DxfDBText || inner is DxfMText)
                    {
                        held = true;
                        break;
                    }

                    if (inner is DxfBlockReference reference)
                    {
                        if (Holds(reference.BlockTableRecord, depth + 1, out bool innerWhole))
                        {
                            held = true;
                            break;
                        }

                        complete &= innerWhole;
                    }
                }

                _walking.Remove(block);
                whole = held || complete;

                if (whole)
                {
                    _holds[block] = held;
                }

                return held;
            }

            public void Dispose()
            {
                foreach (IDisposable scope in _lent.Values)
                {
                    scope.Dispose();
                }
            }
        }

        /// <summary>The name a layer of an object has in the drawing's table: layer 0 is layer 0, any other under the name of the external reference its drawing is read as, <c>grid|WALL</c>; the layer itself for an object of the drawing.</summary>
        private static string NameOf(string layer, string prefix) =>
            prefix.Length == 0 || string.Equals(layer, "0", StringComparison.Ordinal) ? layer : prefix + layer;

        /// <summary>The layer an object of a block is drawn on: its own, or where that is layer 0 the layer of the reference it is in.</summary>
        internal static string LayerInBlock(DxfEntity entity, string carrier) =>
            LayerInBlock(entity, carrier, string.Empty);

        // As above for an object of a drawing an external reference names, whose layers are in the table under prefix.
        private static string LayerInBlock(DxfEntity entity, string carrier, string prefix) =>
            carrier != null && string.Equals(entity.Layer, "0", StringComparison.Ordinal)
                ? carrier
                : NameOf(entity.Layer, prefix);

        /// <summary>
        /// Whether an object of a block is drawn: not made invisible, and on a layer that is on and thawed, as AutoCAD's nested
        /// pick reaches only what is drawn. A block reference counts on a thawed layer that is off too, since what it holds on
        /// other layers is drawn. A layer the drawing does not hold is taken as drawn.
        /// </summary>
        internal static bool IsDrawn(DxfDatabase database, DxfEntity entity, string carrier) =>
            IsDrawn(database, entity, carrier, string.Empty);

        /// <summary>
        /// A test of whether an object is drawn, as <see cref="IsDrawn(DxfDatabase, DxfEntity, string)"/> says it, for a walk over
        /// many objects of one drawing: the layers are read once into a name map that answers for each object, with each
        /// layer's IsOff and IsFrozen kept in it, so that no object asks the layer table at all. The drawing's layers are
        /// not to change while the test is in use.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The test.</returns>
        internal static Func<DxfEntity, bool> DrawnTest(DxfDatabase database)
        {
            var hidden = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var frozen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                string layerName = layer.Name;

                // The first of two layers named alike but for their case is the one a name finds.
                if (layerName != null && !hidden.ContainsKey(layerName))
                {
                    hidden.Add(layerName, layer.IsOff || layer.IsFrozen);

                    if (layer.IsFrozen)
                    {
                        frozen.Add(layerName);
                    }
                }
            }

            return entity =>
            {
                if (!entity.Visible)
                {
                    return false;
                }

                string name = LayerInBlock(entity, null);

                // A block reference on a layer off is gone into, as below.
                return string.IsNullOrEmpty(name)
                    || !hidden.TryGetValue(name.Trim(), out bool off)
                    || !off
                    || (entity is DxfBlockReference && !frozen.Contains(name.Trim()));
            };
        }

        // As above for an object of a drawing an external reference names, whose layers are in the table under prefix.
        private static bool IsDrawn(DxfDatabase database, DxfEntity entity, string carrier, string prefix)
        {
            if (!entity.Visible)
            {
                return false;
            }

            string name = LayerInBlock(entity, carrier, prefix);

            if (string.IsNullOrEmpty(name) || !database.LayerTable.Has(name))
            {
                return true;
            }

            // A block reference on a layer off is gone into: it shows what it holds on other layers.
            DxfLayerTableRecord layer = database.LayerTable[name];
            return !layer.IsFrozen && (!layer.IsOff || entity is DxfBlockReference);
        }
    }
}
