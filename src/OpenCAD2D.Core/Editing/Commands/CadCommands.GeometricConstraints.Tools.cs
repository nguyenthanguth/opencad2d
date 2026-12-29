using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D
{
    // A geometric constraint put on by a tool of OpenCAD2D.Mgd, with the checks and the solve of the commands. AutoCAD 2021
    // writes such a constraint and moves nothing until the network is evaluated; which object then moves is told by Stays.
    internal static partial class CadCommands
    {
        /// <summary>What a tool asks of a constraint and what it is told.</summary>
        internal sealed class ToolConstraint
        {
            /// <summary>Whether the constraint is written and nothing moved, the solve left to the evaluation.</summary>
            internal bool Later;

            /// <summary>Whether the solution is only taken into the shapes, to be written with others.</summary>
            internal bool Held;

            /// <summary>Whether the two references are solved the other way round, the first given moving.</summary>
            internal bool Swapped;

            /// <summary>Why the constraint was not put on; null where it was, or where nothing is to be done.</summary>
            internal string Refusal;
        }

        private static readonly CadCommand ToolCommand = new CadCommand("GEOMCONSTRAINT", _ =>
            Array.Empty<CadPrompt>()
        );

        // Reverses the references back before they are written, and says so where only the constraint is written.
        private static void ReadyForTool(ToolConstraint tool, CadGeoConstraint constraint, List<CadEditRecord> planned)
        {
            if (tool.Swapped)
            {
                constraint.Refs.Reverse();
            }

            if (tool.Later)
            {
                // The objects stay: the edit is one of the constraint alone.
                planned.Clear();
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        constraint.Refs[0].Handle,
                        CadConstraints.OwnProperty
                    )
                );
            }
        }

        // Gives the shapes of the work the numbers of a solution, the drawing left as it is.
        private static void Take(CadConstraints.Work work, CadSolveResult result)
        {
            // The specks too, below what is written back: several solves are written once, and a line left 6E-8 short of
            // where the next solve moved a point to is one AutoCAD 2021's AUDIT counts.
            foreach (KeyValuePair<string, double[]> solved in result.Values)
            {
                work.Shapes[solved.Key] = work.Shapes[solved.Key].WithValues(solved.Value);
            }
        }

        /// <summary>
        /// Solves the constraints of a set that wait for an evaluation, one at a time in their order, each as the command
        /// solves it on what those before it came to, and writes the objects and the set once. What cannot be met stays
        /// written and unmet.
        /// </summary>
        /// <param name="session">A session of the drawing; nothing is written to its history.</param>
        /// <param name="work">The constraints of the space, the waiting ones among them.</param>
        /// <param name="waiting">The waiting constraints, of the set.</param>
        /// <param name="secondAddedFirst">As <see cref="ConstrainForTool"/> takes it, asked of each.</param>
        /// <returns>What came of the edit.</returns>
        internal static CadEditResult EvaluateForTool(
            CadCommandSession session,
            CadConstraints.Work work,
            IReadOnlyList<CadGeoConstraint> waiting,
            Func<CadGeoConstraint, bool> secondAddedFirst
        )
        {
            var before = new Dictionary<string, CadShape>(work.Shapes, StringComparer.OrdinalIgnoreCase);
            var refused = new List<CadGeoConstraint>();

            foreach (CadGeoConstraint constraint in waiting)
            {
                work.Set.Geometric.Remove(constraint);
            }

            foreach (CadGeoConstraint constraint in waiting)
            {
                var again = new CadGeoConstraint(constraint.Kind, constraint.Refs);

                bool second = secondAddedFirst(constraint);

                if (ConstrainForTool(session, work, again, later: false, held: true, secondAddedFirst: second) != null)
                {
                    refused.Add(constraint);
                }
            }

            work.Set.Geometric.AddRange(refused);
            work.Set.Unevaluated = refused.Count > 0;
            var moved = work
                .Shapes.Keys.Where(h =>
                    before.TryGetValue(h, out CadShape was)
                    && CadConstraintShapes.Differ(was.Values, work.Shapes[h].Values)
                )
                .OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
                .ToList();
            List<CadEditRecord> planned = moved
                .Select(h => new CadEditRecord(CadEditRecordKind.Reshaped, h, CadConstraints.OwnProperty))
                .Concat(CadConstraints.DimensionRecords(work))
                .ToList();

            if (planned.Count == 0)
            {
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        waiting[0].Refs[0].Handle,
                        CadConstraints.OwnProperty
                    )
                );
            }

            return session.Document.ApplyEdit("GEOMCONSTRAINT", planned, _ =>
            {
                foreach (string handle in moved)
                {
                    CadConstraintShapes.Apply(work.Entity(handle), before[handle], work.Shapes[handle].Values);
                }

                CadConstraints.RefreshDimensions(work, true);
                CadConstraints.Write(work);
            });
        }

        /// <summary>
        /// Puts a geometric constraint on for a tool: with <paramref name="later"/> it is checked and written and nothing
        /// moves; else it is solved as the command solves it, the constraint as written taken out of the set first. A line
        /// (0, 0) to (100, 10) made horizontal keeps its end, (100, 10), and starts at (-0.4988, 10).
        /// </summary>
        /// <param name="session">A session of the drawing; nothing is written to its history.</param>
        /// <param name="work">The constraints of the space, the objects of the references taken.</param>
        /// <param name="constraint">The constraint, its references in the order the tool gave them.</param>
        /// <param name="later">Whether the solve is left to the evaluation.</param>
        /// <param name="held">Whether nothing is written at all: the shapes of the work take the solution.</param>
        /// <param name="secondAddedFirst">Whether the tool added the object of the second reference before the first's.</param>
        /// <returns>Why not, or null; empty where AutoCAD adds nothing and says nothing.</returns>
        internal static string ConstrainForTool(
            CadCommandSession session,
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            bool later,
            bool held = false,
            bool secondAddedFirst = false
        )
        {
            var tool = new ToolConstraint { Later = later, Held = held };
            var context = new CadCommandContext(session, ToolCommand, Array.Empty<string>()) { Tool = tool };
            List<CadRef> refs = constraint.Refs;
            int stays = refs.Count == 2 ? Stays(work, constraint, secondAddedFirst) : 0;

            // The solve holds what is named first; a point on a curve keeps its order, and the one that stays is told apart.
            tool.Swapped = stays == 1 && constraint.Kind != CadGeoKind.PointOnCurve;

            if (tool.Swapped)
            {
                refs.Reverse();
            }

            Dictionary<string, HashSet<int>> pivots = null;

            // Of what moves, one end of a line stays: its end, or where a point of it is tied the other one.
            if (refs.Count == 1)
            {
                if (
                    (constraint.Kind == CadGeoKind.Horizontal || constraint.Kind == CadGeoKind.Vertical)
                    && work.Shapes[refs[0].Handle].Kind == CadShapeKind.Line
                )
                {
                    pivots = PivotMap(work, new KeyValuePair<CadRef, CadPart>(refs[0], CadPart.End));
                }
            }
            else if (refs.Count == 2 && !refs[0].SameObject(refs[1]))
            {
                int moves = constraint.Kind == CadGeoKind.PointOnCurve ? 1 - stays : 1;
                CadRef moved = refs[moves];

                if (moved.Part == CadPart.Start || moved.Part == CadPart.End)
                {
                    CadPart other = moved.Part == CadPart.Start ? CadPart.End : CadPart.Start;
                    pivots = PivotMap(work, new KeyValuePair<CadRef, CadPart>(moved, other));
                }
                else if (IsLine(work, moved) && constraint.Kind != CadGeoKind.Collinear)
                {
                    pivots = PivotMap(work, new KeyValuePair<CadRef, CadPart>(moved, CadPart.End));
                }
            }

            bool made = ApplyGeometric(
                context,
                work,
                constraint,
                allowPartialRank: constraint.Kind == CadGeoKind.Fix,
                pivotVars: pivots,
                anchorOverride: constraint.Kind == CadGeoKind.PointOnCurve ? refs[stays].Handle : null,
                pickedSecond: constraint.Kind == CadGeoKind.PointOnCurve ? refs[1] : null
            );
            return made ? null : tool.Refusal ?? string.Empty;
        }

        // Which of the two a tool's constraint ties stays where it is, as AutoCAD 2021 keeps them with one constraint or a
        // few, in whatever order the constraint names them: a circle, an arc or an ellipse, or its centre, that a line or a
        // point of one is tied to stays; of two lines or points the object the tool added to the group first.
        private static int Stays(CadConstraints.Work work, CadGeoConstraint constraint, bool secondAddedFirst)
        {
            List<CadRef> refs = constraint.Refs;
            bool Curved(CadRef r) =>
                (!r.IsPoint || r.Part == CadPart.Center)
                && RoundOrOwn(work, r).Kind is CadShapeKind.Circle or CadShapeKind.Arc or CadShapeKind.Ellipse;
            bool Straight(CadRef r) => IsLine(work, r.IsPoint ? r.Of(CadPart.Whole) : r);

            if (Curved(refs[0]) && Straight(refs[1]))
            {
                return 0;
            }

            if (Straight(refs[0]) && Curved(refs[1]))
            {
                return 1;
            }

            // Of two circles or arcs it is the other way round: the one added first moves to the later one.
            if (IsRound(work, refs[0]) && IsRound(work, refs[1]))
            {
                return secondAddedFirst ? 0 : 1;
            }

            return secondAddedFirst ? 1 : 0;
        }

        /// <summary>A point a tool gives, named as the commands name it: a polyline's vertex by the segment it starts.</summary>
        internal static CadRef NamedForTool(CadConstraints.Work work, CadRef reference) =>
            reference.IsPoint && reference.Part != CadPart.Mid ? NameVertex(work, reference) : reference;

        /// <summary>Whether a reference is to a line or a straight segment, whole.</summary>
        internal static bool IsLineForTool(CadConstraints.Work work, CadRef reference) =>
            !reference.IsPoint && IsLine(work, reference);

        /// <summary>Whether a reference is to a circle, an arc or an arc segment, whole.</summary>
        internal static bool IsRoundForTool(CadConstraints.Work work, CadRef reference) =>
            !reference.IsPoint && IsRound(work, reference);

        /// <summary>Whether a constraint of this kind and these references is in the set, in either order.</summary>
        internal static CadGeoConstraint Same(CadConstraintSet set, CadGeoKind kind, IReadOnlyList<CadRef> refs) =>
            set.Geometric.Find(g => g.Kind == kind && SameRefs(g.Refs, refs));
    }
}
