using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D
{
    // A geometric constraint put on by a tool of OpenCAD2D.Mgd, with the checks and the solve of the commands. AutoCAD 2021
    // writes such a constraint and moves nothing until the network is evaluated, and then moves the object the tool gave
    // second, or for some kinds the one it gave first.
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
            foreach (KeyValuePair<string, double[]> solved in result.Values)
            {
                if (CadConstraintShapes.Differ(work.Shapes[solved.Key].Values, solved.Value))
                {
                    work.Shapes[solved.Key] = work.Shapes[solved.Key].WithValues(solved.Value);
                }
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
        /// <returns>What came of the edit.</returns>
        internal static CadEditResult EvaluateForTool(
            CadCommandSession session,
            CadConstraints.Work work,
            IReadOnlyList<CadGeoConstraint> waiting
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

                if (ConstrainForTool(session, work, again, later: false, held: true) != null)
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
        /// <returns>Why not, or null; empty where AutoCAD adds nothing and says nothing.</returns>
        internal static string ConstrainForTool(
            CadCommandSession session,
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            bool later,
            bool held = false
        )
        {
            var tool = new ToolConstraint { Later = later, Held = held };
            var context = new CadCommandContext(session, ToolCommand, Array.Empty<string>()) { Tool = tool };
            List<CadRef> refs = constraint.Refs;

            // Of these AutoCAD 2021 moves the object given first and keeps the second.
            tool.Swapped =
                refs.Count == 2
                && (
                    constraint.Kind == CadGeoKind.Parallel
                    || constraint.Kind == CadGeoKind.Perpendicular
                    || constraint.Kind == CadGeoKind.Tangent
                    || constraint.Kind == CadGeoKind.Concentric
                    || constraint.Kind == CadGeoKind.EqualLength
                    || constraint.Kind == CadGeoKind.EqualRadius
                );

            if (tool.Swapped)
            {
                refs.Reverse();
            }

            Dictionary<string, HashSet<int>> pivots = null;

            if (constraint.Kind == CadGeoKind.Parallel || constraint.Kind == CadGeoKind.Perpendicular)
            {
                pivots = PivotMap(
                    work,
                    refs.Select(r => new KeyValuePair<CadRef, CadPart>(r, CadPart.Start)).ToArray()
                );
            }
            else if (
                (constraint.Kind == CadGeoKind.Horizontal || constraint.Kind == CadGeoKind.Vertical)
                && refs.Count == 1
                && work.Shapes[refs[0].Handle].Kind == CadShapeKind.Line
            )
            {
                // A line alone keeps its end.
                pivots = PivotMap(work, new KeyValuePair<CadRef, CadPart>(refs[0], CadPart.End));
            }

            bool made = ApplyGeometric(
                context,
                work,
                constraint,
                allowPartialRank: constraint.Kind == CadGeoKind.Fix,
                pivotVars: pivots,
                pickedSecond: constraint.Kind == CadGeoKind.PointOnCurve ? refs[1] : null
            );
            return made ? null : tool.Refusal ?? string.Empty;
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
