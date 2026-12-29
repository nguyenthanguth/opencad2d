using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // What the commands that cut, run on or scale objects leave of their constraints, as AutoCAD 2021 leaves it.
    internal static partial class CadConstraints
    {
        // The edits after which a constraint on a point that is no longer where it was goes, and moves nothing.
        private static bool Cuts(string command) =>
            command == "Trim"
            || command == "Extend"
            || command == "Break"
            || command == "FILLET"
            || command == "CHAMFER";

        // AutoCAD 2021 takes the constraints off the end of a line or arc that TRIM, EXTEND, BREAK, FILLET or CHAMFER moved
        // or cut away, the dimensions between such ends too, takes an equal length off a line it made longer or shorter, and
        // keeps the rest of those on the whole object: a line broken at 40 of 100 stays level, and the line joined to its far
        // end stays where it is. A circle broken into an arc loses all of its own. Returns how many went.
        private static int DropCut(Work work, ISet<string> cut, List<CadEditRecord> followed)
        {
            int before = Count(work.Set);

            foreach (string handle in cut)
            {
                if (
                    !work.Set.Cached.TryGetValue(handle, out Dictionary<int, double> cached)
                    || !work.Take(handle)
                    || !(work.Shapes[handle] is CadShape shape)
                    || (shape.Kind != CadShapeKind.Line && shape.Kind != CadShapeKind.Arc)
                )
                {
                    continue;
                }

                // A circle keeps three numbers, an arc its ends beside them.
                if (shape.Kind == CadShapeKind.Arc && !cached.ContainsKey(3))
                {
                    RemoveOn(work, handle, followed);
                    continue;
                }

                CadShape was = WasOf(shape, cached);
                bool resized =
                    shape.Kind == CadShapeKind.Line
                    && CadConstraintShapes.Differs(LengthOf(was, 0), LengthOf(shape, 0));

                bool Gone(CadRef r) =>
                    r.IsPoint
                    && string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase)
                    && CadConstraintShapes.PointOf(was, r) is GeoPoint2 old
                    && CadConstraintShapes.PointOf(shape, r) is GeoPoint2 now
                    && !Same(old, now);

                work.Set.Geometric.RemoveAll(g =>
                    g.Refs.Exists(Gone)
                    || resized
                        && g.Kind == CadGeoKind.EqualLength
                        && g.Refs.Exists(r => string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase))
                        && !StillEqual(work, g.Refs)
                );

                foreach (CadDimConstraint constraint in work.Set.Dimensional.Where(d => d.Refs.Exists(Gone)).ToList())
                {
                    Remove(work, constraint, followed);
                }
            }

            return before - Count(work.Set);
        }

        private static int Count(CadConstraintSet set) => set.Geometric.Count + set.Dimensional.Count;

        // Whether two lines or segments made equal are of one length still: AutoCAD 2021 keeps the constraint through a cut
        // that leaves them so, as a corner of two equal sides chamfered 10 and 10 does.
        private static bool StillEqual(Work work, IReadOnlyList<CadRef> refs) =>
            refs.Count == 2
            && work.Take(refs[0].Handle)
            && work.Take(refs[1].Handle)
            && !CadConstraintShapes.Differs(
                LengthOf(work.Shapes[refs[0].Handle], Math.Max(0, refs[0].Segment)),
                LengthOf(work.Shapes[refs[1].Handle], Math.Max(0, refs[1].Segment))
            );

        // An object as it was before the edit, by the numbers its constraint group still holds.
        private static CadShape WasOf(CadShape shape, IReadOnlyDictionary<int, double> cached)
        {
            var values = (double[])shape.Values.Clone();

            foreach (KeyValuePair<int, double> was in cached)
            {
                if (was.Key < values.Length)
                {
                    values[was.Key] = was.Value;
                }
            }

            return shape.WithValues(values);
        }

        // The chord of a segment of a polyline, or the length of a line (segment 0).
        private static double LengthOf(CadShape shape, int segment)
        {
            int next = shape.Kind == CadShapeKind.Line ? 1 : (segment + 1) % shape.Vertices;
            return (Vertex(shape, next) - Vertex(shape, segment)).Length;
        }

        private static bool Same(GeoPoint2 a, GeoPoint2 b) =>
            !CadConstraintShapes.Differs(a.X, b.X) && !CadConstraintShapes.Differs(a.Y, b.Y);

        private static void Remove(Work work, CadDimConstraint constraint, List<CadEditRecord> followed)
        {
            work.Set.Dimensional.Remove(constraint);
            EraseDimension(work, constraint, followed);
            DropParameter(work, constraint.Name);
        }

        /// <summary>
        /// Opens the constraints on the polylines an edit is about to cut, for <see cref="CarryPieces"/>; null where it cuts
        /// none that has any.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="planned">The changes the edit plans.</param>
        internal static List<(Work Work, string Handle)> BeforeCut(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned
        )
        {
            List<(Work, string)> opened = null;
            var works = new Dictionary<string, Work>(StringComparer.Ordinal);
            var tied = new SortedSet<string>(StringComparer.Ordinal);

            foreach (CadEditRecord record in planned)
            {
                if (
                    record.Kind != CadEditRecordKind.Reshaped
                    || record.Space == null
                    || !Cuts(record.Property)
                    || !HoldsAny(document.Database)
                    || !(document.FindEntity(record.Handle) is DxfPolyline)
                )
                {
                    continue;
                }

                // A polyline nothing is tied to is cut without the network being read.
                tied.Clear();
                CollectNetworks(document, document.Database.File, record.Handle, tied);

                if (tied.Count == 0)
                {
                    continue;
                }

                if (!works.TryGetValue(record.Space, out Work work))
                {
                    CadSpace space = document.AllSpaces.FirstOrDefault(s => s.Name == record.Space);
                    work = space == null ? null : Open(document, space, true);
                    works.Add(record.Space, work);
                }

                if (
                    work != null
                    && work.Set.Refusal == null
                    && !work.Set.BlockParameters
                    && work.Set.ArcSegments.Count == 0
                    && work.Set.Handles().Contains(record.Handle, StringComparer.OrdinalIgnoreCase)
                )
                {
                    (opened ??= new List<(Work, string)>()).Add((work, record.Handle));
                }
            }

            return opened;
        }

        /// <summary>
        /// Puts the constraints of polylines an edit cut where AutoCAD 2021 has them: what is on a segment that stayed whole
        /// goes with it to the piece that holds it, what is on a segment that was cut or run on stays with what the first piece
        /// keeps of it while its point is there, and the rest goes, an equal length too where the segment's length changed.
        /// </summary>
        /// <param name="opened">What <see cref="BeforeCut"/> opened.</param>
        /// <param name="made">What the edit recorded: the entities it added are the other pieces.</param>
        /// <param name="records">Where the dimensions erased are recorded.</param>
        /// <returns>How many constraints went.</returns>
        internal static int CarryPieces(
            List<(Work Work, string Handle)> opened,
            IReadOnlyList<CadEditRecord> made,
            List<CadEditRecord> records
        )
        {
            CadDocument document = opened[0].Work.Document;

            // The pieces are found by their handles from here on, before the edit ends.
            document.InvalidateHandles();
            int removed = 0;

            foreach ((Work work, string handle) in opened)
            {
                int before = Count(work.Set);
                Carry(work, handle, made, records);
                removed += before - Count(work.Set);
            }

            foreach (Work work in opened.Select(o => o.Work).Distinct())
            {
                Write(work);
            }

            return removed;
        }

        private static void Carry(
            Work work,
            string handle,
            IReadOnlyList<CadEditRecord> made,
            List<CadEditRecord> records
        )
        {
            CadShape before = work.Shapes[handle];
            work.Shapes.Remove(handle);

            if (!work.Take(handle) || work.Shapes[handle].Kind != CadShapeKind.Polyline)
            {
                return;
            }

            var pieces = new List<string> { handle };

            foreach (CadEditRecord record in made)
            {
                if (
                    record.Kind == CadEditRecordKind.Added
                    && work.Document.FindEntity(record.Handle) is DxfPolyline
                    && work.Take(record.Handle)
                )
                {
                    pieces.Add(record.Handle);
                }
            }

            // Where a reference of the polyline as it was stands now; null where it is nowhere.
            CadRef Carried(CadRef r)
            {
                if (!string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return r;
                }

                if (r.Segment < 0 || r.Segment >= before.Segments)
                {
                    return null;
                }

                GeoPoint2 a = Vertex(before, r.Segment);
                GeoPoint2 b = Vertex(before, (r.Segment + 1) % before.Vertices);
                CadRef kept = null;

                foreach (string piece in pieces)
                {
                    CadShape shape = work.Shapes[piece];

                    for (int i = 0; kept == null && i < shape.Segments; i++)
                    {
                        if (Same(Vertex(shape, i), a) && Same(Vertex(shape, (i + 1) % shape.Vertices), b))
                        {
                            kept = new CadRef(piece, i, r.Part);
                        }
                    }
                }

                CadShape head = work.Shapes[handle];
                double most = 0.0;

                for (int i = 0; kept == null && i < head.Segments; i++)
                {
                    most = Math.Max(most, Shared(before, r.Segment, head, i));
                }

                for (int i = 0; kept == null && most > 0.0 && i < head.Segments; i++)
                {
                    if (Shared(before, r.Segment, head, i) >= most)
                    {
                        kept = new CadRef(handle, i, r.Part);
                    }
                }

                if (kept == null || !r.IsPoint)
                {
                    return kept;
                }

                return
                    CadConstraintShapes.PointOf(before, r) is GeoPoint2 old
                    && CadConstraintShapes.PointOf(work.Shapes[kept.Handle], kept) is GeoPoint2 now
                    && Same(old, now)
                    ? kept
                    : null;
            }

            // Whether the segment a reference was on is longer or shorter where it is now.
            bool Resized(CadRef was, CadRef now) =>
                string.Equals(was.Handle, handle, StringComparison.OrdinalIgnoreCase)
                && CadConstraintShapes.Differs(
                    LengthOf(before, was.Segment),
                    LengthOf(work.Shapes[now.Handle], now.Segment)
                );

            foreach (CadGeoConstraint g in work.Set.Geometric.ToList())
            {
                List<CadRef> refs = g.Refs.Select(Carried).ToList();

                if (
                    refs.Contains(null)
                    || g.Kind == CadGeoKind.EqualLength
                        && g.Refs.Where((r, i) => Resized(r, refs[i])).Any()
                        && !StillEqual(work, refs)
                )
                {
                    work.Set.Geometric.Remove(g);
                    continue;
                }

                for (int i = 0; i < refs.Count; i++)
                {
                    g.Refs[i] = refs[i];
                }
            }

            foreach (CadDimConstraint constraint in work.Set.Dimensional.ToList())
            {
                List<CadRef> refs = constraint.Refs.Select(Carried).ToList();

                if (refs.Contains(null))
                {
                    Remove(work, constraint, records);
                    continue;
                }

                for (int i = 0; i < refs.Count; i++)
                {
                    constraint.Refs[i] = refs[i];
                }
            }
        }

        // How much of a segment of the polyline as it was a segment of a piece runs along: the length along its line, or the
        // chord of an arc of the same circle that keeps one of its ends.
        private static double Shared(CadShape before, int segment, CadShape shape, int i)
        {
            if (before.IsArc(segment) != shape.IsArc(i))
            {
                return 0.0;
            }

            GeoPoint2 a = Vertex(before, segment);
            GeoPoint2 b = Vertex(before, (segment + 1) % before.Vertices);
            GeoPoint2 c = Vertex(shape, i);
            GeoPoint2 d = Vertex(shape, (i + 1) % shape.Vertices);

            if (before.IsArc(segment))
            {
                var centre = new CadRef(string.Empty, segment, CadPart.Center);
                return
                    CadConstraintShapes.PointOf(before, centre) is GeoPoint2 was
                    && CadConstraintShapes.PointOf(shape, new CadRef(string.Empty, i, CadPart.Center)) is GeoPoint2 now
                    && Same(was, now)
                    && (Same(a, c) || Same(b, d))
                    ? (d - c).Length
                    : 0.0;
            }

            GeoVector2 along = b - a;
            double length = along.Length;

            if (!(length > 0.0))
            {
                return 0.0;
            }

            double Off(GeoPoint2 p) => Math.Abs(along.X * (p.Y - a.Y) - along.Y * (p.X - a.X)) / length;
            double At(GeoPoint2 p) => (along.X * (p.X - a.X) + along.Y * (p.Y - a.Y)) / length;

            if (CadConstraintShapes.Differs(Off(c), 0.0) || CadConstraintShapes.Differs(Off(d), 0.0))
            {
                return 0.0;
            }

            double shared = Math.Min(length, Math.Max(At(c), At(d))) - Math.Max(0.0, Math.Min(At(c), At(d)));
            return shared > 0.0 && CadConstraintShapes.Differs(shared, 0.0) ? shared : 0.0;
        }

        private static GeoPoint2 Vertex(CadShape shape, int vertex) =>
            new GeoPoint2(shape.Values[2 * vertex], shape.Values[2 * vertex + 1]);

        /// <summary>
        /// Writes again, as the drawing is saved, a network in which an angle of three points lacks a construction line
        /// (<see cref="CadConstraintSet.LacksArm"/>), of a layout or of a block: AutoCAD 2021 drops or does not drive such an
        /// angle, and its AUDIT reports the one of a block in a DWG.
        /// </summary>
        internal static void RepairArms(CadDocument document)
        {
            if (!HoldsAny(document.Database))
            {
                return;
            }

            foreach (DxfBlockTableRecord block in document.Database.BlockTable.ToList())
            {
                if (!CadConstraintStore.HoldsThreePointAngle(document.Database.File, block))
                {
                    continue;
                }

                Work work;

                if (block.IsLayout)
                {
                    CadSpace space = document.AllSpaces.FirstOrDefault(s => s.Block.Handle == block.Handle);

                    if (space == null)
                    {
                        continue;
                    }

                    work = Open(document, space);
                }
                else
                {
                    var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                    foreach (DxfEntity entity in block)
                    {
                        own[entity.Handle] = entity;
                    }

                    work = Open(document, new CadSpace(document, block.Name, true, block, null), false, own);
                }

                if (work.Set.LacksArm && work.Set.Refusal == null && work.Set.Handles().All(work.Take))
                {
                    Write(work);
                    document.InvalidateHandles();
                }
            }
        }

        // A SCALE leaves a dimensioned size as it was, as AutoCAD 2021 does: an arc with a radius with both ends where they
        // were put, about a new centre, where the chord still fits, and else with its start and its sweep; a distance between
        // two points as RestoreDistances says. Adds the shapes as the edit left them to asEdited.
        private static void RestoreSizes(
            Work work,
            ISet<string> scaled,
            HashSet<string> editedMine,
            Dictionary<string, CadShape> asEdited
        )
        {
            foreach (CadDimConstraint constraint in work.Set.Dimensional)
            {
                CadRef r = constraint.Refs[0];

                if (
                    (constraint.Kind != CadDimKind.Radius && constraint.Kind != CadDimKind.Diameter)
                    || constraint.IsReference
                    || !scaled.Contains(r.Handle)
                    || !editedMine.Contains(r.Handle)
                    || !(work.Set.Parameter(constraint.Name)?.Value is double value)
                    || !work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                    || shape.Kind != CadShapeKind.Arc
                )
                {
                    continue;
                }

                double size = Math.Abs(value);
                double[] values = ArcOfRadius(shape.Values, constraint.Kind == CadDimKind.Diameter ? size / 2.0 : size);

                if (values == null)
                {
                    continue;
                }

                if (!asEdited.ContainsKey(r.Handle))
                {
                    asEdited.Add(r.Handle, shape);
                }

                work.Shapes[r.Handle] = shape.WithValues(values);
            }

            RestoreDistances(work, scaled, editedMine, asEdited);
        }

        // The distances between points of the lines and polylines a SCALE took, as AutoCAD 2021 keeps them, the last made
        // first. One point is held and the other moved, along the way it now lies: the point GCFIX holds, else one already
        // placed, else the earlier vertex of one object, or, of two objects, the point picked second.
        private static void RestoreDistances(
            Work work,
            ISet<string> scaled,
            HashSet<string> editedMine,
            Dictionary<string, CadShape> asEdited
        )
        {
            var after = new Dictionary<string, CadShape>(work.Shapes, StringComparer.OrdinalIgnoreCase);
            var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // The vertex of a line or polyline a point is, or -1.
            int At(CadRef r)
            {
                if (
                    !scaled.Contains(r.Handle)
                    || !editedMine.Contains(r.Handle)
                    || !work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                    || (r.Part != CadPart.Start && r.Part != CadPart.End)
                )
                {
                    return -1;
                }

                int end = r.Part == CadPart.End ? 1 : 0;

                return shape.Kind == CadShapeKind.Line ? end
                    : shape.Kind == CadShapeKind.Polyline && r.Segment >= 0 && r.Segment < shape.Segments
                        ? (r.Segment + end) % shape.Vertices
                    : -1;
            }

            bool Fixed(CadRef r) =>
                work.Set.Geometric.Exists(g =>
                    g.Kind == CadGeoKind.Fix
                    && g.Refs[0].IsPoint
                    && string.Equals(g.Refs[0].Handle, r.Handle, StringComparison.OrdinalIgnoreCase)
                    && At(g.Refs[0]) == At(r)
                );

            void Put(string handle, int vertex, GeoPoint2 point)
            {
                CadShape shape = work.Shapes[handle];
                var values = (double[])shape.Values.Clone();
                values[2 * vertex] = point.X;
                values[2 * vertex + 1] = point.Y;

                if (!asEdited.ContainsKey(handle))
                {
                    asEdited.Add(handle, after[handle]);
                }

                work.Shapes[handle] = shape.WithValues(values);
            }

            for (int i = work.Set.Dimensional.Count - 1; i >= 0; i--)
            {
                CadDimConstraint constraint = work.Set.Dimensional[i];
                bool x = constraint.Kind != CadDimKind.Vertical;
                bool y = constraint.Kind != CadDimKind.Horizontal;

                if (
                    (x && y && constraint.Kind != CadDimKind.Aligned)
                    || constraint.IsReference
                    || constraint.Refs.Count != 2
                    || !(work.Set.Parameter(constraint.Name)?.Value is double value)
                )
                {
                    continue;
                }

                CadRef[] refs = { constraint.Refs[0], constraint.Refs[1] };
                int[] at = { At(refs[0]), At(refs[1]) };

                if (at[0] < 0 || at[1] < 0)
                {
                    continue;
                }

                string Key(int end, char axis) => refs[end].Handle + " " + at[end] + axis;
                bool Placed(int end) => x && placed.Contains(Key(end, 'x')) || y && placed.Contains(Key(end, 'y'));
                bool[] held = { Fixed(refs[0]), Fixed(refs[1]) };
                bool one = string.Equals(refs[0].Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase);

                // Whether the SCALE moved a point from where the constraints last had it.
                bool Took(int end)
                {
                    if (!work.Set.Cached.TryGetValue(refs[end].Handle, out Dictionary<int, double> last))
                    {
                        return true;
                    }

                    CadShape now = after[refs[end].Handle];
                    return !Same(Vertex(WasOf(now, last), at[end]), Vertex(now, at[end]));
                }

                int earlier = at[0] <= at[1] ? 0 : 1;
                int anchor =
                    held[0] || held[1] ? (held[0] ? 0 : 1)
                    : Placed(0) || Placed(1) ? (Placed(0) ? 0 : 1)
                    // Of one object its earlier vertex stands; the later one where the SCALE was made about the earlier, as
                    // AutoCAD 2021 keeps the end of a line of 80 scaled 1.5 about its start: (60, 20) to (140, 20).
                    : !one ? 1
                    : !Took(earlier) && Took(1 - earlier) ? 1 - earlier
                    : earlier;
                int other = 1 - anchor;

                if (held[other] || Placed(other))
                {
                    continue;
                }

                GeoPoint2 from = Vertex(work.Shapes[refs[anchor].Handle], at[anchor]);
                GeoPoint2 origin = Vertex(after[refs[anchor].Handle], at[anchor]);

                if (
                    held[anchor] && work.Set.Cached.TryGetValue(refs[anchor].Handle, out Dictionary<int, double> cached)
                )
                {
                    from = Vertex(WasOf(after[refs[anchor].Handle], cached), at[anchor]);
                    origin = from;
                }

                GeoVector2 way = Vertex(after[refs[other].Handle], at[other]) - origin;
                GeoPoint2 now = Vertex(work.Shapes[refs[other].Handle], at[other]);
                double size = Math.Abs(value);
                double length = x && y ? way.Length : Math.Abs(x ? way.X : way.Y);

                if (!(length > 0.0))
                {
                    continue;
                }

                GeoPoint2 to = new GeoPoint2(
                    x ? from.X + way.X * size / length : now.X,
                    y ? from.Y + way.Y * size / length : now.Y
                );

                foreach (int end in new[] { anchor, other })
                {
                    if (x)
                    {
                        placed.Add(Key(end, 'x'));
                    }

                    if (y)
                    {
                        placed.Add(Key(end, 'y'));
                    }
                }

                if (!Same(from, Vertex(work.Shapes[refs[anchor].Handle], at[anchor])))
                {
                    Put(refs[anchor].Handle, at[anchor], from);
                }

                if (!Same(now, to))
                {
                    Put(refs[other].Handle, at[other], to);
                }
            }
        }

        // An arc's numbers (centre, radius, start, end) at another radius; null where it has that radius.
        private static double[] ArcOfRadius(double[] v, double radius)
        {
            if (!CadConstraintShapes.Differs(v[2], radius) || !(v[2] > 0.0) || !(radius > 0.0))
            {
                return null;
            }

            var values = (double[])v.Clone();
            values[2] = radius;
            double dx = v[5] - v[3];
            double dy = v[6] - v[4];
            double chord = Math.Sqrt(dx * dx + dy * dy);

            if (chord > 0.0 && !CadConstraintShapes.Differs(Math.Max(chord, 2.0 * radius), 2.0 * radius))
            {
                // The centre stays on the side of the chord it was.
                double side = dx * (v[1] - v[4]) - dy * (v[0] - v[3]) >= 0.0 ? 1.0 : -1.0;
                double away = side * Math.Sqrt(Math.Max(0.0, radius * radius - chord * chord / 4.0)) / chord;
                values[0] = v[3] + dx / 2.0 - away * dy;
                values[1] = v[4] + dy / 2.0 + away * dx;
                return values;
            }

            double share = radius / v[2];
            values[0] = v[3] + (v[0] - v[3]) * share;
            values[1] = v[4] + (v[1] - v[4]) * share;
            values[5] = values[0] + (v[5] - v[0]) * share;
            values[6] = values[1] + (v[6] - v[1]) * share;
            return values;
        }
    }
}
