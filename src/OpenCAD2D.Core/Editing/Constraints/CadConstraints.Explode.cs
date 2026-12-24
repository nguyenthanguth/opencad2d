using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // The constraints of a block an exploded reference brings into its space, as AutoCAD 2021's EXPLODE and -INSERT with *
    // bring them.
    internal static partial class CadConstraints
    {
        /// <summary>The constraints of a block on the pieces an explode of a reference to it makes, read before the edit.</summary>
        internal sealed class Exploding
        {
            internal CadConstraintSet Block;

            /// <summary>Each piece by the handle its object has in the block.</summary>
            internal Dictionary<string, DxfEntity> Pieces;

            /// <summary>The turn, scale and mirroring the reference gives its block.</summary>
            internal GeoTransform3 Transform;

            /// <summary>Whether the reference is scaled, evenly: its lengths are then not kept.</summary>
            internal bool Scaled;
        }

        /// <summary>
        /// Reads the constraints the pieces of a block reference take with them, and takes out of the pieces the constraint
        /// dimensions of a reference scaled, which keeps no lengths. Null where there are none to take: a block of none, a
        /// reference scaled unevenly, and one whose pieces are not the objects of its block one for one.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="insert">The reference, not yet erased.</param>
        /// <param name="pieces">What the explode makes of it.</param>
        internal static Exploding ReadExploded(
            DxfDatabase database,
            DxfBlockReference insert,
            ref IReadOnlyList<DxfEntity> pieces
        )
        {
            DxfBlockTableRecord block = insert.BlockTableRecord;

            if (block == null || !HoldsAny(database) || CadConstraintStore.NetworkOf(block) == null)
            {
                return null;
            }

            GeoTransform3 by = insert.BlockTransform;
            GeoPoint3 origin = by.Transform(GeoPoint3.Origin);
            GeoVector3 x = by.Transform(new GeoPoint3(1, 0, 0)) - origin;
            GeoVector3 y = by.Transform(new GeoPoint3(0, 1, 0)) - origin;
            double tolerance = Tolerance.Default.EqualVector;

            if (
                Math.Abs(x.Length - y.Length) > tolerance * x.Length
                || Math.Abs(x.DotProduct(y)) > tolerance * x.Length * y.Length
            )
            {
                return null;
            }

            Func<DxfEntity, bool> kept = CadConstructionGeometry.KeptByExploding(insert);
            List<DxfEntity> definitions = block.Where(e => !e.IsErased && kept(e)).ToList();

            if (
                definitions.Count != pieces.Count
                || definitions.Zip(pieces, (d, p) => d.GetType() != p.GetType()).Any(differs => differs)
            )
            {
                return null;
            }

            var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
            var made = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < definitions.Count; i++)
            {
                own[definitions[i].Handle] = definitions[i];
                made[definitions[i].Handle] = pieces[i];
            }

            CadConstraintSet set = CadConstraintStore.Read(database, block, h =>
                own.TryGetValue(h, out DxfEntity found) ? found : null
            );

            // The parameters of a dynamic block measure its geometry: AutoCAD leaves the pieces free.
            if (set.Refusal != null || set.IsEmpty || set.BlockParameters)
            {
                return null;
            }

            bool scaled = Math.Abs(x.Length - 1.0) > tolerance;

            if (scaled)
            {
                var gone = new HashSet<DxfEntity>(
                    set.Dimensional.Where(d => d.DimensionHandle != null && made.ContainsKey(d.DimensionHandle))
                        .Select(d => made[d.DimensionHandle])
                );
                pieces = pieces.Where(p => !gone.Contains(p)).ToList();
            }

            return new Exploding
            {
                Block = set,
                Pieces = made,
                Transform = by,
                Scaled = scaled,
            };
        }

        /// <summary>
        /// Gives the pieces of an exploded reference the constraints read by <see cref="ReadExploded"/>, after they were
        /// appended: the geometric ones but for Fix, and the lengths and angles of a reference not scaled, under the next
        /// free names; the parameters of a scaled one stay as user parameters. A user parameter an expression reads is the
        /// space's where it has one of that name, expression and value, else a new one, numbered where the name is taken.
        /// </summary>
        internal static void WriteExploded(CadEditScope s, CadSpace space, Exploding exploding)
        {
            if (exploding == null)
            {
                return;
            }

            var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in space.Block)
            {
                if (entity.Handle != null && !entity.IsErased)
                {
                    own[entity.Handle] = entity;
                }
            }

            var work = new Work
            {
                Document = s.Document,
                Space = space,
                Own = own,
            };
            CadConstraintSet set = work.Set = CadConstraintStore.Read(s.Database, space.Block, work.Entity);

            if (set.Refusal != null || set.BlockParameters)
            {
                return;
            }

            foreach (string handle in set.Handles())
            {
                work.Take(handle);
            }

            bool copied = false;

            foreach (CadGeoConstraint constraint in exploding.Block.Geometric)
            {
                // AutoCAD 2021 leaves out a Fix.
                if (
                    constraint.Kind != CadGeoKind.Fix
                    && TurnedKind(constraint.Kind, exploding.Transform) is CadGeoKind kind
                    && ExplodedRefs(constraint.Refs, exploding, work) is List<CadRef> refs
                )
                {
                    var made = new CadGeoConstraint(kind, refs);
                    set.Geometric.Add(made);
                    s.Document.ConstraintBars.Added(made);
                    copied = true;
                }
            }

            var carried = new List<(CadDimConstraint Source, List<CadRef> Refs, CadDimKind Kind, int Direction)>();

            foreach (CadDimConstraint constraint in exploding.Block.Dimensional)
            {
                if (
                    ExplodedRefs(constraint.Refs, exploding, work) is List<CadRef> refs
                    && Turned(constraint, exploding.Transform, out CadDimKind kind, out int direction)
                )
                {
                    carried.Add((constraint, refs, kind, direction));
                }
            }

            // AutoCAD 2021 names them last first, and lists them in the order the block has them.
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var named = new CadParameter[carried.Count];

            for (int i = carried.Count - 1; i >= 0; i--)
            {
                CadDimConstraint source = carried[i].Source;
                CadParameter was = exploding.Block.Parameter(source.Name);

                if (was == null)
                {
                    continue;
                }

                string name = set.NextName(CadDimConstraint.PrefixOf(source.Kind));
                named[i] = new CadParameter(name, was.Expression, was.Value, exploding.Scaled);
                renamed[source.Name] = name;
                set.Parameters.Add(named[i]);
            }

            int first = set.Parameters.Count - named.Count(p => p != null);
            set.Parameters.RemoveRange(first, set.Parameters.Count - first);
            set.Parameters.AddRange(named.Where(p => p != null));

            // The parameters the expressions read, each after those it reads itself.
            var brought = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Bring(string expression)
            {
                foreach (string name in CadConstraintExpression.NamesIn(expression))
                {
                    if (
                        renamed.ContainsKey(name)
                        || !(exploding.Block.Parameter(name) is CadParameter was)
                        || !brought.Add(name)
                    )
                    {
                        continue;
                    }

                    Bring(was.Expression);
                    string read = DxfFile.Renamed(was.Expression, renamed);
                    CadParameter there = set.Parameter(name);
                    string now = name;

                    // Two numbers are the same however each is written: AutoCAD keeps 7 with no expression, the presenter as "7".
                    if (
                        there != null
                        && !CadConstraintShapes.Differs(there.Value, was.Value)
                        && (
                            string.Equals(there.Expression, read, StringComparison.OrdinalIgnoreCase)
                            || CadConstraintExpression.NamesIn(there.Expression).Count == 0
                                && CadConstraintExpression.NamesIn(read).Count == 0
                        )
                    )
                    {
                        continue;
                    }

                    for (int i = 1; set.Parameter(now) != null; i++)
                    {
                        now = name + i.ToString(CultureInfo.InvariantCulture);
                    }

                    if (now != name)
                    {
                        renamed[name] = now;
                    }

                    set.Parameters.Add(new CadParameter(now, read, was.Value, true));
                    copied = true;
                }
            }

            foreach (CadParameter parameter in named.Where(p => p != null).ToList())
            {
                Bring(parameter.Expression);
            }

            foreach (CadParameter parameter in named.Where(p => p != null))
            {
                parameter.Expression = DxfFile.Renamed(parameter.Expression, renamed);
                copied = true;
            }

            var shown = new List<CadDimConstraint>();

            for (int i = 0; i < carried.Count && !exploding.Scaled; i++)
            {
                (CadDimConstraint source, List<CadRef> refs, CadDimKind kind, int direction) = carried[i];

                if (
                    named[i] == null
                    || source.DimensionHandle == null
                    || !exploding.Pieces.TryGetValue(source.DimensionHandle, out DxfEntity piece)
                )
                {
                    continue;
                }

                var made = new CadDimConstraint(kind, refs, named[i].Name)
                {
                    Direction = direction,
                    Dynamic = source.Dynamic,
                    NameFormat = source.NameFormat,
                    IsReference = source.IsReference,
                    DimensionHandle = piece.Handle,
                };
                set.Dimensional.Add(made);
                shown.Add(made);
            }

            if (!copied || !Evaluate(set, out _))
            {
                return;
            }

            foreach (CadDimConstraint constraint in shown)
            {
                if (work.Entity(constraint.DimensionHandle) is DxfDimension dimension)
                {
                    CadCommands.RefreshConstraintDimension(work, constraint, dimension);
                }
            }

            CadConstraintStore.Write(s.Database, space.Block, set, work.Shapes, work.Entity);
        }

        /// <summary>The pieces a constraint ties; null where one of its objects made none.</summary>
        private static List<CadRef> ExplodedRefs(List<CadRef> refs, Exploding exploding, Work work)
        {
            var now = new List<CadRef>(refs.Count);
            GeoTransform3 by = exploding.Transform;
            bool mirrored = Cross(by) < 0.0;

            foreach (CadRef r in refs)
            {
                if (!exploding.Pieces.TryGetValue(r.Handle, out DxfEntity piece) || !work.Take(piece.Handle))
                {
                    return null;
                }

                // A mirrored arc runs from where it ended.
                CadPart part =
                    mirrored && piece is DxfArc
                        ? r.Part == CadPart.Start
                            ? CadPart.End
                            : r.Part == CadPart.End
                                ? CadPart.Start
                                : r.Part
                        : r.Part;
                now.Add(new CadRef(piece.Handle, r.Segment, part));
            }

            return now;
        }

        // The turn from the x axis to the y axis a transformation gives: below nought where it mirrors.
        private static double Cross(GeoTransform3 by)
        {
            GeoPoint3 origin = by.Transform(GeoPoint3.Origin);
            GeoVector3 x = by.Transform(new GeoPoint3(1, 0, 0)) - origin;
            GeoVector3 y = by.Transform(new GeoPoint3(0, 1, 0)) - origin;
            return x.X * y.Y - x.Y * y.X;
        }

        // Where a transformation takes the x or y axis: 0 for x, 1 for y, with the way along it; null where it lies along neither.
        private static (int Axis, int Way)? Onto(int axis, GeoTransform3 by)
        {
            GeoPoint3 unit = axis == 0 ? new GeoPoint3(1, 0, 0) : new GeoPoint3(0, 1, 0);
            GeoVector3 to = by.Transform(unit) - by.Transform(GeoPoint3.Origin);
            double slant = Tolerance.Default.EqualVector * to.Length;

            if (Math.Abs(to.Y) <= slant)
            {
                return (0, to.X < 0.0 ? -1 : 1);
            }

            return Math.Abs(to.X) <= slant ? (1, to.Y < 0.0 ? -1 : 1) : ((int, int)?)null;
        }

        // Horizontal and Vertical change places where the reference is turned a quarter; turned otherwise they are not kept,
        // as the presenter holds no slanting one.
        private static CadGeoKind? TurnedKind(CadGeoKind kind, GeoTransform3 by)
        {
            if (kind != CadGeoKind.Horizontal && kind != CadGeoKind.Vertical)
            {
                return kind;
            }

            return Onto(kind == CadGeoKind.Horizontal ? 0 : 1, by) is (int axis, _)
                ? axis == 0
                    ? CadGeoKind.Horizontal
                    : CadGeoKind.Vertical
                : (CadGeoKind?)null;
        }

        // A horizontal or vertical distance turned, mirrored or both: the axis it measures along then, and the way.
        private static bool Turned(
            CadDimConstraint constraint,
            GeoTransform3 by,
            out CadDimKind kind,
            out int direction
        )
        {
            kind = constraint.Kind;
            direction = constraint.Direction;

            if (kind != CadDimKind.Horizontal && kind != CadDimKind.Vertical)
            {
                return true;
            }

            if (!(Onto(kind == CadDimKind.Horizontal ? 0 : 1, by) is (int axis, int way)))
            {
                return false;
            }

            kind = axis == 0 ? CadDimKind.Horizontal : CadDimKind.Vertical;
            direction *= way;
            return true;
        }
    }
}
