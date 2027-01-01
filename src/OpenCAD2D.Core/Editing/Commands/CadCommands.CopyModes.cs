using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// COPY's Array and mOde options and the variable COPYMODE, as AutoCAD 2021 asks them: "Enter number of items to array:" and
    /// "Specify second point or [Fit]:", where the point is the step from one copy to the next, or with Fit the place of the
    /// last copy, the others spaced evenly between it and the base point.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The key of COPYMODE in <see cref="CadCommandSession.Remembered"/>: 0 copies again and again (Multiple), 1 makes one copy (Single).</summary>
        private const string CopyModeKey = "copymode";

        /// <summary>The key of the number of items COPY's Array asked last in this run, offered again as its default.</summary>
        private const string CopyArrayKey = "copy.array";

        private static void AddCopyModesTo(CadCommandRegistry registry) =>
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "COPYMODE",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, CopyModeKey, 0.0),
                        (c, v) => c.Remember(CopyModeKey, v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

        /// <summary>
        /// COPY's Array: the number of items, the original counted, from 2 to 32767 (a number outside is "Requires an integer
        /// between 2 and 32767." and asked again), then the second point; Fit and Array turn between the two ways of reading the
        /// point. Enter at the number without one offered, or at the point, makes none and goes back to COPY's prompt.
        /// <paramref name="copyItems"/> makes the copies (<see cref="CopyItems"/> for COPY), which are added to
        /// <paramref name="made"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> CopyArray(
            CadCommandContext c,
            GeoPoint3 from,
            Func<IReadOnlyList<GeoTransform3>, List<string>> copyItems,
            List<string> made
        )
        {
            string refused = CadTexts.Get("cmd.copy-modes.requires-an-integer-between-2-and");
            int last = (int)c.Remembered(CopyArrayKey, 0.0);
            int count;

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        CadTexts.Get("cmd.copy-modes.enter-number-of-items-to-array"),
                        null,
                        last >= 2 ? last.ToString(CultureInfo.InvariantCulture) : null
                    )
                    .Refusing(refused);

                if (c.Input.IsNone && last >= 2)
                {
                    count = last;
                    break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number >= 2.0 && c.Input.Number <= MostItems)
                {
                    count = (int)c.Input.Number;
                    break;
                }

                c.Write(refused);
            }

            c.Remember(CopyArrayKey, count);
            bool fit = false;

            var from2 = new GeoPoint2(from.X, from.Y);

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-second-point"), from2, new[] { fit ? "Array" : "Fit" })
                    .FromZ(from.Z);

                if (c.Input.Is("Fit") || c.Input.Is("Array"))
                {
                    fit = c.Input.Is("Fit");
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoVector3 step = InputPoint3(c) - from;

                if (fit)
                {
                    step = step / (count - 1);
                }

                var moves = new List<GeoTransform3>(count - 1);

                for (int i = 1; i < count; i++)
                {
                    moves.Add(GeoTransform3.Translation(step * i));
                }

                made.AddRange(copyItems(moves));
                yield break;
            }
        }

        /// <summary>The copies of the selected objects at each of some moves, made in one step; what they made.</summary>
        private static List<string> CopyItems(CadCommandContext c, IReadOnlyList<GeoTransform3> moves)
        {
            var plans = new List<CadEditPlan>(moves.Count);
            IReadOnlyList<string> selected =
                moves.Count == 0 ? c.Selected : CadBodies.Going(c, c.Selected, moves[0], "copied");

            if (selected.Count == 0)
            {
                return new List<string>();
            }

            foreach (GeoTransform3 move in moves)
            {
                plans.Add(CadEdits.Transform(selected, move, true));
            }

            CadEditResult applied = c.Apply(null, s =>
            {
                foreach (CadEditPlan plan in plans)
                {
                    plan.Write(s);
                }
            });

            // Each copy is a deep clone of its own, as AutoCAD 2021 raises them (probe ev5: begin, Xlation, end for one copy, then the next).
            // The copies of an array are made in one step, so the events of every copy come once that step is in the drawing.
            if (c.Session.HearsDeepClone)
            {
                foreach (CadEditPlan plan in plans)
                {
                    c.Session.RaiseDeepCloneBegins(selected);
                    c.Session.RaiseDeepCloneEnds(selected, applied.Succeeded ? plan.Made : null, applied.Succeeded);
                }
            }

            var made = new List<string>();

            if (applied.Succeeded)
            {
                foreach (CadEditPlan plan in plans)
                {
                    made.AddRange(plan.Made);
                }
            }

            return made;
        }
    }
}
