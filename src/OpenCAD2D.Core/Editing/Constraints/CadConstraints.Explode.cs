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
        /// dimensions of a reference scaled, which keeps no lengths. Of a block with constraint parameters only the geometric
        /// ones are taken. Null where there are none to take: a block of none, a reference scaled unevenly, and one whose
        /// pieces are not the objects of its block one for one.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="insert">The reference, not yet erased.</param>
        /// <param name="pieces">What the explode makes of it.</param>
        /// <param name="added">The pieces that are no object of the block, as the texts BURST makes of attributes; null for none.</param>
        internal static Exploding ReadExploded(
            DxfDatabase database,
            DxfBlockReference insert,
            ref IReadOnlyList<DxfEntity> pieces,
            ICollection<DxfEntity> added = null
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

            List<KeyValuePair<DxfEntity, DxfEntity>> pairs = PairExploded(insert, pieces, added);

            if (pairs == null)
            {
                return null;
            }

            var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
            var made = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<DxfEntity, DxfEntity> pair in pairs)
            {
                own[pair.Key.Handle] = pair.Key;
                made[pair.Key.Handle] = pair.Value;
            }

            CadConstraintSet set = CadConstraintStore.Read(database, block, h =>
                own.TryGetValue(h, out DxfEntity found) ? found : null
            );

            // A block with constraint parameters is refused for editing alone: Unread is what was not understood.
            if (set.Unread != null || set.IsEmpty)
            {
                return null;
            }

            // Of a block with constraint parameters AutoCAD 2021 brings the geometric constraints alone, no lengths.
            if (set.BlockParameters)
            {
                set.Dimensional.Clear();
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
        /// Each object of a reference's block with the piece the explode makes of it, in the order of the block, attribute
        /// definitions apart (they hold no constraint and no tie, and BURST makes a text of one or nothing). Null where the
        /// pieces are not the objects one for one, as for a reference scaled unevenly whose arcs come out as ellipses.
        /// </summary>
        /// <param name="insert">The reference, not yet erased.</param>
        /// <param name="pieces">What the explode makes of it.</param>
        /// <param name="added">The pieces that are no object of the block; null for none.</param>
        internal static List<KeyValuePair<DxfEntity, DxfEntity>> PairExploded(
            DxfBlockReference insert,
            IReadOnlyList<DxfEntity> pieces,
            ICollection<DxfEntity> added = null
        )
        {
            DxfBlockTableRecord block = insert.BlockTableRecord;

            if (block == null)
            {
                return null;
            }

            Func<DxfEntity, bool> kept = CadConstructionGeometry.KeptByExploding(insert);
            List<DxfEntity> definitions = block
                .Where(e => !e.IsErased && kept(e) && !(e is DxfAttributeDefinition))
                .ToList();
            List<DxfEntity> of = pieces
                .Where(p => !(p is DxfAttributeDefinition) && added?.Contains(p) != true)
                .ToList();

            if (
                definitions.Count != of.Count
                || definitions.Zip(of, (d, p) => d.GetType() != p.GetType()).Any(differs => differs)
            )
            {
                return null;
            }

            return definitions.Zip(of, (d, p) => new KeyValuePair<DxfEntity, DxfEntity>(d, p)).ToList();
        }

        /// <summary>
        /// Gives the pieces of the references exploded in a space the constraints read by <see cref="ReadExploded"/>, after
        /// they were appended, the references taken in the order given: the geometric ones but for Fix, and the lengths and
        /// angles of a reference not scaled, under the next free names; the parameters of a scaled one stay as user
        /// parameters. A user parameter an expression reads is the space's where it has one of that name, expression and
        /// value, else a new one, numbered where the name is taken. The space's constraints are read and written once, however
        /// many references there are: 1,000 of a line with a length take about a second.
        /// </summary>
        internal static void WriteExploded(CadEditScope s, CadSpace space, IReadOnlyList<Exploding> exploding)
        {
            if (exploding.Count > 0 && !TryWriteExploded(s, space, exploding) && exploding.Count > 1)
            {
                // The expressions of one of them have no value in the space: each by itself, and that one is left out.
                foreach (Exploding one in exploding)
                {
                    TryWriteExploded(s, space, new[] { one });
                }
            }
        }

        // False where the constraints brought cannot be worked out, and nothing is written then.
        private static bool TryWriteExploded(CadEditScope s, CadSpace space, IReadOnlyList<Exploding> exploding)
        {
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
                return true;
            }

            foreach (string handle in set.Handles())
            {
                work.Take(handle);
            }

            bool copied = false;
            var shown = new List<CadDimConstraint>();
            var added = new List<CadGeoConstraint>();

            // The parameters by their names, and where the numbering of each prefix and each name taken has got to.
            var byName = new Dictionary<string, CadParameter>(StringComparer.OrdinalIgnoreCase);
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (CadParameter parameter in set.Parameters)
            {
                byName[parameter.Name] = parameter;
            }

            string Free(string prefix)
            {
                counts.TryGetValue(prefix, out int i);
                string name;

                do
                {
                    name = prefix + (++i).ToString(CultureInfo.InvariantCulture);
                } while (byName.ContainsKey(name));

                counts[prefix] = i;
                return name;
            }

            foreach (Exploding one in exploding)
            {
                Bring(one);
            }

            if (!copied)
            {
                return true;
            }

            if (!Evaluate(set, out _))
            {
                return false;
            }

            foreach (CadGeoConstraint made in added)
            {
                s.Document.ConstraintBars.Added(made);
            }

            foreach (CadDimConstraint constraint in shown)
            {
                if (work.Entity(constraint.DimensionHandle) is DxfDimension dimension)
                {
                    CadCommands.RefreshConstraintDimension(work, constraint, dimension);
                }
            }

            NoteWritten(s.Document, space.Block);
            CadConstraintStore.Write(s.Database, space.Block, set, work.Shapes, work.Entity, s.Document.TextWidth);
            return true;

            void Bring(Exploding one)
            {
                foreach (CadGeoConstraint constraint in one.Block.Geometric)
                {
                    // AutoCAD 2021 leaves out a Fix.
                    if (
                        constraint.Kind != CadGeoKind.Fix
                        && TurnedKind(constraint.Kind, one.Transform) is CadGeoKind kind
                        && ExplodedRefs(constraint.Refs, one, work) is List<CadRef> refs
                    )
                    {
                        var made = new CadGeoConstraint(kind, refs);
                        set.Geometric.Add(made);
                        added.Add(made);
                        copied = true;
                    }
                }

                var carried = new List<(CadDimConstraint Source, List<CadRef> Refs, CadDimKind Kind, int Direction)>();

                foreach (CadDimConstraint constraint in one.Block.Dimensional)
                {
                    if (
                        ExplodedRefs(constraint.Refs, one, work) is List<CadRef> refs
                        && Turned(constraint, one.Transform, out CadDimKind kind, out int direction)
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
                    CadParameter was = one.Block.Parameter(source.Name);

                    if (was == null)
                    {
                        continue;
                    }

                    string name = Free(CadDimConstraint.PrefixOf(source.Kind));
                    named[i] = new CadParameter(name, was.Expression, was.Value, one.Scaled);
                    renamed[source.Name] = name;
                    set.Parameters.Add(named[i]);
                    byName[name] = named[i];
                }

                int first = set.Parameters.Count - named.Count(p => p != null);
                set.Parameters.RemoveRange(first, set.Parameters.Count - first);
                set.Parameters.AddRange(named.Where(p => p != null));

                // The parameters the expressions read, each after those it reads itself.
                var brought = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                void Read(string expression)
                {
                    foreach (string name in CadConstraintExpression.NamesIn(expression))
                    {
                        if (
                            renamed.ContainsKey(name)
                            || !(one.Block.Parameter(name) is CadParameter was)
                            || !brought.Add(name)
                        )
                        {
                            continue;
                        }

                        Read(was.Expression);
                        string read = DxfFile.Renamed(was.Expression, renamed);
                        byName.TryGetValue(name, out CadParameter there);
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

                        if (byName.ContainsKey(now))
                        {
                            now = Free(name);
                        }

                        if (now != name)
                        {
                            renamed[name] = now;
                        }

                        set.Parameters.Add(byName[now] = new CadParameter(now, read, was.Value, true));
                        copied = true;
                    }
                }

                foreach (CadParameter parameter in named.Where(p => p != null).ToList())
                {
                    Read(parameter.Expression);
                }

                foreach (CadParameter parameter in named.Where(p => p != null))
                {
                    parameter.Expression = DxfFile.Renamed(parameter.Expression, renamed);
                    copied = true;
                }

                for (int i = 0; i < carried.Count && !one.Scaled; i++)
                {
                    (CadDimConstraint source, List<CadRef> refs, CadDimKind kind, int direction) = carried[i];

                    if (
                        named[i] == null
                        || source.DimensionHandle == null
                        || !one.Pieces.TryGetValue(source.DimensionHandle, out DxfEntity piece)
                    )
                    {
                        continue;
                    }

                    var made = new CadDimConstraint(kind, refs, named[i].Name)
                    {
                        Direction = direction,
                        Dynamic = source.Dynamic,
                        // In a block a dimension shows its value alone; out of it, as the drawing names its constraints.
                        NameFormat = s.Document.ConstraintSettings.NameFormat,
                        IsReference = source.IsReference,
                        DimensionHandle = piece.Handle,
                    };
                    set.Dimensional.Add(made);
                    shown.Add(made);
                }
            }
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
