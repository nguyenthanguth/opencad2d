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
        // or cut away, the dimensions between such ends too, and keeps those on the whole object: a line broken at 40 of 100
        // stays level, and the line joined to its far end stays where it is. A circle broken into an arc loses all of its own.
        private static bool DropCut(Work work, ISet<string> cut, List<CadEditRecord> followed)
        {
            bool any = false;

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
                    any |= RemoveOn(work, handle, followed);
                    continue;
                }

                var values = (double[])shape.Values.Clone();

                foreach (KeyValuePair<int, double> was in cached)
                {
                    values[was.Key] = was.Value;
                }

                CadShape before = shape.WithValues(values);

                bool Gone(CadRef r) =>
                    r.IsPoint
                    && string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase)
                    && CadConstraintShapes.PointOf(before, r) is GeoPoint2 old
                    && CadConstraintShapes.PointOf(shape, r) is GeoPoint2 now
                    && !Same(old, now);

                any |= work.Set.Geometric.RemoveAll(g => g.Refs.Exists(Gone)) > 0;

                foreach (CadDimConstraint constraint in work.Set.Dimensional.Where(d => d.Refs.Exists(Gone)).ToList())
                {
                    Remove(work, constraint, followed);
                    any = true;
                }
            }

            return any;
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
        /// Opens the constraints on a polyline that is about to be cut in pieces, for <see cref="CarryPieces"/>; null where
        /// there are none.
        /// </summary>
        internal static Work BeforeCut(CadDocument document, CadSpace space, string handle)
        {
            if (!HoldsAny(document.Database))
            {
                return null;
            }

            Work work = Open(document, space, true);
            return
                work.Set.Refusal == null
                && !work.Set.BlockParameters
                && work.Set.ArcSegments.Count == 0
                && work.Set.Handles().Contains(handle, StringComparer.OrdinalIgnoreCase)
                ? work
                : null;
        }

        /// <summary>
        /// Puts the constraints of a polyline cut in pieces where AutoCAD 2021 has them: what is on a segment that stayed
        /// whole goes with it to the piece that holds it, what is on the segment that was cut stays with the first piece while
        /// its point is there, and the rest goes. A dimension is never taken to another object: it goes.
        /// </summary>
        /// <param name="work">What <see cref="BeforeCut"/> opened.</param>
        /// <param name="handle">The polyline's handle, which the first piece has now.</param>
        /// <param name="added">The other pieces, in the drawing.</param>
        /// <param name="records">Where the dimensions erased are recorded.</param>
        internal static void CarryPieces(
            Work work,
            string handle,
            IReadOnlyList<DxfEntity> added,
            List<CadEditRecord> records
        )
        {
            // The pieces are found by their handles from here on, before the edit ends.
            work.Document.InvalidateHandles();
            CadShape before = work.Shapes[handle];
            work.Shapes.Remove(handle);

            if (!work.Take(handle) || work.Shapes[handle].Kind != CadShapeKind.Polyline)
            {
                return;
            }

            var pieces = new List<string> { handle };
            pieces.AddRange(added.Where(e => work.Take(e.Handle)).Select(e => e.Handle));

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

                foreach (string piece in pieces)
                {
                    CadShape shape = work.Shapes[piece];

                    for (int i = 0; shape.Kind == CadShapeKind.Polyline && i < shape.Segments; i++)
                    {
                        if (Same(Vertex(shape, i), a) && Same(Vertex(shape, (i + 1) % shape.Vertices), b))
                        {
                            return new CadRef(piece, i, r.Part);
                        }
                    }
                }

                CadShape head = work.Shapes[handle];

                for (int i = 0; i < head.Segments; i++)
                {
                    if (!Same(Vertex(head, i), a) && !Same(Vertex(head, (i + 1) % head.Vertices), b))
                    {
                        continue;
                    }

                    var kept = new CadRef(handle, i, r.Part);
                    bool there =
                        !r.IsPoint
                        || (
                            CadConstraintShapes.PointOf(before, r) is GeoPoint2 old
                            && CadConstraintShapes.PointOf(head, kept) is GeoPoint2 now
                            && Same(old, now)
                        );
                    return there ? kept : null;
                }

                return null;
            }

            foreach (CadGeoConstraint g in work.Set.Geometric.ToList())
            {
                List<CadRef> refs = g.Refs.Select(Carried).ToList();

                if (refs.Contains(null))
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

                if (
                    refs.Where(
                            (r, i) =>
                                r == null
                                || !string.Equals(
                                    r.Handle,
                                    constraint.Refs[i].Handle,
                                    StringComparison.OrdinalIgnoreCase
                                )
                        )
                        .Any()
                )
                {
                    Remove(work, constraint, records);
                    continue;
                }

                for (int i = 0; i < refs.Count; i++)
                {
                    constraint.Refs[i] = refs[i];
                }
            }

            Write(work);
        }

        private static GeoPoint2 Vertex(CadShape shape, int vertex) =>
            new GeoPoint2(shape.Values[2 * vertex], shape.Values[2 * vertex + 1]);

        /// <summary>
        /// Writes again, as the drawing is saved, a network in which an angle of three points lacks a construction line
        /// (<see cref="CadConstraintSet.LacksArm"/>): AutoCAD 2021 drops or does not drive such an angle.
        /// </summary>
        internal static void RepairArms(CadDocument document)
        {
            if (!HoldsAny(document.Database))
            {
                return;
            }

            foreach (CadSpace space in document.AllSpaces)
            {
                if (!CadConstraintStore.HoldsThreePointAngle(document.Database.File, space.Block))
                {
                    continue;
                }

                Work work = Open(document, space);

                if (work.Set.LacksArm && work.Set.Refusal == null && work.Set.Handles().All(work.Take))
                {
                    Write(work);
                    document.InvalidateHandles();
                }
            }
        }

        // A SCALE leaves a dimensioned size as it was, as AutoCAD 2021 does: a line with its start where it was put and its
        // length; an arc with a radius with both ends where they were put, about a new centre, where the chord still fits,
        // and else with its start and its sweep. Adds the shapes as the edit left them to asEdited.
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
                    constraint.IsReference
                    || !scaled.Contains(r.Handle)
                    || !editedMine.Contains(r.Handle)
                    || !(work.Set.Parameter(constraint.Name)?.Value is double value)
                    || !constraint.Refs.All(e => e.SameObject(r))
                    || !work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                )
                {
                    continue;
                }

                double size = Math.Abs(value);
                double[] values = null;

                if (constraint.Kind == CadDimKind.Radius || constraint.Kind == CadDimKind.Diameter)
                {
                    double radius = constraint.Kind == CadDimKind.Diameter ? size / 2.0 : size;

                    if (shape.Kind == CadShapeKind.Arc)
                    {
                        values = ArcOfRadius(shape.Values, radius);
                    }
                }
                else if (
                    constraint.Kind == CadDimKind.Aligned
                    && shape.Kind == CadShapeKind.Line
                    && constraint.Refs.Count == 2
                    && constraint.Refs.All(e => e.IsPoint)
                )
                {
                    double[] v = shape.Values;
                    double dx = v[2] - v[0];
                    double dy = v[3] - v[1];
                    double length = Math.Sqrt(dx * dx + dy * dy);

                    if (length > 0.0 && CadConstraintShapes.Differs(length, size))
                    {
                        values = new[] { v[0], v[1], v[0] + dx * size / length, v[1] + dy * size / length };
                    }
                }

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
