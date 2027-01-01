using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// ARRAYPATH and the PAth type of ARRAY as AutoCAD 2021 asks them on the command line (probed through its console): the
    /// objects, the path curve (a line, arc, circle, ellipse, polyline or spline) and then the options of the array until
    /// eXit or Enter makes it, one associative array when ARRAYASSOCIATIVITY is 1 (the default) or separate objects when 0,
    /// one undo step. Items follow the path from the end nearest the pick, a step of the Measure distance or an equal share
    /// (Divide) from one another, turned by how the path turns unless Align items is No. A path of 100 measured by 30 from
    /// its start gives items at 0, 30, 60 and 90.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] PathOptions =
        {
            "ASsociative",
            "Method",
            "Base point", // not translated: a keyword
            "Tangent direction", // not translated: a keyword
            "Items",
            "Rows",
            "Levels",
            "Align items", // not translated: a keyword
            "Z direction",
            "eXit",
        };

        private static IEnumerable<CadPrompt> ArrayPathCommand(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            foreach (CadPrompt prompt in PathArray(c))
            {
                yield return prompt;
            }
        }

        // Align items as ARRAYPATH left it last, which AutoCAD 2021 keeps for the session; U does not take it back.
        private const string PathAlignKey = "arraypathalign";

        /// <summary>
        /// The path array of the objects selected: the path curve asked, then the options of the array offered with the array as
        /// it stands shown, until eXit or Enter makes it. The first item stays where the objects are when the array begins at
        /// the base point, the start of the path, and moves where another base point or a direction changes it.
        /// </summary>
        private static IEnumerable<CadPrompt> PathArray(CadCommandContext c)
        {
            c.Remember(ArrayTypeKey, 1.0);
            var associative = new Ref<bool> { Value = StartAssociative(c, "Path") };
            DxfCurve curve;
            double total;
            GeoPoint2? pickedAt;

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.path-array.select-path-curve"));

                if (c.Input.IsNone)
                {
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                string handle = c.Input.Handles[0];

                if (c.Selected.Any(h => string.Equals(h, handle, StringComparison.OrdinalIgnoreCase)))
                {
                    c.Write(CadTexts.Get("cmd.path-array.objects-selected-to-be-arrayed-may"));
                    c.Write(CadTexts.Plural("cmd.common.filtered-out", 1));
                    continue;
                }

                curve = c.Document.FindEntity(handle) as DxfCurve;
                total =
                    curve == null || curve is DxfXline || curve is DxfRay || curve is DxfLeader
                        ? 0.0
                        : CurveLength(curve);

                if (!(total > 0.0))
                {
                    c.Write(CadTexts.Plural("cmd.common.filtered-out", 1));
                    continue;
                }

                pickedAt = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;
                break;
            }

            bool closed = curve.Closed || curve.StartPoint.DistanceTo(curve.EndPoint) <= 1E-10 * Math.Max(1.0, total);
            bool fromEnd =
                pickedAt.HasValue
                && (
                    closed
                        ? PickPastHalf(curve, pickedAt.Value, total)
                        : Flat(curve.EndPoint).DistanceTo(pickedAt.Value)
                            < Flat(curve.StartPoint).DistanceTo(pickedAt.Value)
                );
            var array = new CadPathArray(curve, total, closed, fromEnd)
            {
                Align = c.Remembered(PathAlignKey, 1.0) != 0.0,
            };
            GeoAabb3 box = Extents(c, c.Selected);
            double wide =
                box.IsEmpty || !(box.Max.X - box.Min.X > c.Session.Tolerance.EqualPoint)
                    ? 1.0
                    : 1.5 * (box.Max.X - box.Min.X);
            double high =
                box.IsEmpty || !(box.Max.Y - box.Min.Y > c.Session.Tolerance.EqualPoint)
                    ? 1.0
                    : 1.5 * (box.Max.Y - box.Min.Y);
            array.Spacing = wide;
            array.Items = array.MaxItems(wide);
            array.RowSpacing = high;
            bool fillPath = true;
            bool maintainZ = true;
            var count = new Ref<int?>();
            var distance = new Ref<double?>();

            while (true)
            {
                // The array as it stands, as AutoCAD 2021 shows it while its grips and options are offered.
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.path-array.select-grip-to-edit-array"), null, PathOptions, "eXit")
                    .WithDefaultTight()
                    .Previewing(CadPreview.Moving(c, c.Selected, input => array.Moves().ConvertAll(CadPreview.Flat)));

                if (c.Input.IsPoint)
                {
                    c.Write(CadTexts.Get("cmd.path-array.grips-of-an-array-are-not"));
                    continue;
                }

                if (c.Input.Is("ASsociative"))
                {
                    foreach (CadPrompt prompt in Associative(c, associative))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Method"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.path-array.enter-path-method"),
                        new[] { "Divide", "Measure" },
                        array.Divide ? "Divide" : "Measure"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        array.Divide = c.Input.Is("Divide");

                        if (array.Divide)
                        {
                            fillPath = false;
                            array.Spacing = CadPathArray.DivideSpacing(total, closed, array.Items);
                        }
                        else
                        {
                            array.Items = Math.Min(array.Items, array.MaxItems(array.Spacing));
                        }
                    }

                    continue;
                }

                if (c.Input.Is("Base point"))
                {
                    var picked = new Ref<GeoPoint2?>();

                    // not translated: the default in angle brackets, which no language changes
                    foreach (CadPrompt prompt in AskArrayBasePoint(c, "end of path curve", picked))
                    {
                        yield return prompt;
                    }

                    if (picked.Value.HasValue)
                    {
                        array.Base = P3(picked.Value.Value);
                    }

                    continue;
                }

                if (c.Input.Is("Tangent direction"))
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.path-array.specify-first-point-of-tangent-direction"),
                        null,
                        new[] { "Normal" }
                    );

                    if (c.Input.Is("Normal"))
                    {
                        array.Tangent = CadPathTangent.Normal;
                    }
                    else if (c.Input.IsPoint)
                    {
                        GeoPoint2 first = c.Input.Point;
                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.path-array.specify-second-point-of-tangent-direction"),
                            first
                        );

                        if (c.Input.IsPoint && c.Input.Point.DistanceTo(first) > c.Session.Tolerance.EqualPoint)
                        {
                            GeoVector2 way = c.Input.Point - first;
                            array.Tangent = CadPathTangent.Vector;
                            array.TangentAngle = Math.Atan2(way.Y, way.X);
                        }
                    }

                    continue;
                }

                if (c.Input.Is("Items"))
                {
                    if (array.Divide)
                    {
                        foreach (
                            CadPrompt prompt in Count(
                                c,
                                CadTexts.Get("cmd.path-array.enter-number-of-items-along-path"),
                                array.Items,
                                count,
                                (long)array.Rows * array.Levels
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (count.Value.HasValue)
                        {
                            array.Items = count.Value.Value;
                            array.Spacing = CadPathArray.DivideSpacing(total, closed, array.Items);
                            fillPath = false;
                        }

                        continue;
                    }

                    var spacingRef = new Ref<double> { Value = array.Spacing };
                    var itemsRef = new Ref<int> { Value = array.Items };
                    var fillRef = new Ref<bool> { Value = fillPath };

                    foreach (
                        CadPrompt prompt in AskPathMeasureItems(
                            c,
                            array.Spacing,
                            array.Items,
                            fillPath,
                            (long)array.Rows * array.Levels,
                            array.MaxItems,
                            spacingRef,
                            itemsRef,
                            fillRef
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Spacing = spacingRef.Value;
                    array.Items = itemsRef.Value;
                    fillPath = fillRef.Value;
                    continue;
                }

                if (c.Input.Is("Rows"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.path-array.enter-the-number-of-rows"),
                            array.Rows,
                            count,
                            (long)array.Items * array.Levels
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Rows = count.Value ?? array.Rows;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.path-array.specify-the-distance-between-rows"),
                            CadTexts.Get("cmd.path-array.enter-total-distance-between-start-and"),
                            array.RowSpacing,
                            array.Rows,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.RowSpacing = distance.Value ?? array.RowSpacing;

                    foreach (CadPrompt prompt in AskArrayElevation(c, array.Elevation, distance, false))
                    {
                        yield return prompt;
                    }

                    array.Elevation = distance.Value ?? array.Elevation;
                    continue;
                }

                if (c.Input.Is("Levels"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.path-array.enter-the-number-of-levels"),
                            array.Levels,
                            count,
                            (long)array.Items * array.Rows
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Levels = count.Value ?? array.Levels;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.path-array.specify-the-distance-between-levels"),
                            CadTexts.Get("cmd.path-array.enter-total-distance-between-start-and-2"),
                            array.LevelSpacing,
                            array.Levels,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.LevelSpacing = distance.Value ?? array.LevelSpacing;
                    continue;
                }

                if (c.Input.Is("Align items"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.path-array.align-arrayed-items-to-path"),
                        new[] { "Yes", "No" },
                        array.Align ? "Yes" : "No"
                    );
                    array.Align = c.Input.Kind == CadInputKind.Keyword ? c.Input.Is("Yes") : array.Align;
                    c.Remember(PathAlignKey, array.Align ? 1.0 : 0.0);
                    continue;
                }

                if (c.Input.Is("Z direction"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.path-array.maintain-z-direction-for-all-items"),
                        new[] { "Yes", "No" },
                        maintainZ ? "Yes" : "No"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        maintainZ = c.Input.Is("Yes");

                        if (!maintainZ)
                        {
                            c.Write(CadTexts.Get("cmd.path-array.a-path-in-the-plan-carries"));
                        }
                    }

                    continue;
                }

                if (c.Input.Is("eXit") || c.Input.IsNone)
                {
                    break;
                }

                yield break;
            }

            if (associative.Value && !CadArrays.CanBePath(curve))
            {
                associative.Value = false;
                c.Write(CadTexts.Get("cmd.path-array.the-path-is-not-a-line"));
            }

            if (associative.Value && CadCommands.MakeAssociative(c, () => new CadAssocArray
                    {
                        Kind = CadArrayKind.Path,
                        Origin = GeoPoint3.Origin,
                        BasePoint = array.Base ?? curve.GetPointAtDist(fromEnd ? total : 0.0),
                        Path = curve,
                        PathLength = total,
                        PathClosed = closed,
                        FromEnd = array.FromEnd,
                        Divide = array.Divide,
                        FillPath = !array.Divide && fillPath,
                        Spacing = array.Spacing,
                        Items = array.Items,
                        Tangent = array.Tangent,
                        TangentAngle = array.TangentAngle,
                        Align = array.Align,
                        MaintainZ = maintainZ,
                        Rows = array.Rows,
                        RowSpacing = array.RowSpacing,
                        RowElevation = array.Elevation,
                        Levels = array.Levels,
                        LevelSpacing = array.LevelSpacing,
                    }))
            {
                yield break;
            }

            PathCopies(c, c.Selected, array.Moves());
        }

        /// <summary>
        /// Whether a pick on a closed path curve lies past half its length (so AutoCAD 2021 runs the array clockwise with
        /// <c>PathDirection = 0</c>).
        /// </summary>
        private static bool PickPastHalf(DxfCurve curve, GeoPoint2 pick, double total)
        {
            try
            {
                GeoPoint3 nearest = curve.GetClosestPointTo(P3(pick), false);
                return curve.GetDistAtPoint(nearest) > 0.5 * total;
            }
            catch (Exception e)
                when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
            {
                return false;
            }
        }

        /// <summary>
        /// Asks the Measure spacing and item count of a path array, shared by ARRAYPATH and ARRAYEDIT: prints the path fit
        /// as <c>Maximum items = N</c>, delegates count validation and the 100 000 total-item re-ask guard to <c>Count</c>,
        /// clamps counts above <c>N</c> to <c>N</c> when <c>N * otherItems &lt;= 100 000</c>, keeps the prior count or
        /// spacing when filling the path would exceed 100 000 items, and preserves <c>FillPath</c> when an <c>Expression</c>
        /// evaluates to a whole count strictly above <c>N</c> (such as 7 or 32767 on <c>Maximum items = 6</c>) on an
        /// already-filled array (in both ARRAYPATH and ARRAYEDIT) while clearing it at or below <c>N</c> (such as 6 or 6.5) or
        /// for typed integers (matching AutoCAD 2021).
        /// </summary>
        private static IEnumerable<CadPrompt> AskPathMeasureItems(
            CadCommandContext c,
            double currentSpacing,
            int currentItems,
            bool fillPath,
            long otherItems,
            Func<double, int> maxAlongPath,
            Ref<double> spacingResult,
            Ref<int> itemsResult,
            Ref<bool> fillResult
        )
        {
            double chosenSpacing = currentSpacing;
            string spacingDefault = Length(c, currentSpacing);

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.path-array.specify-the-distance-between-items-along"),
                    null,
                    new[] { "Expression" },
                    spacingDefault
                );

                if (c.Input.Is("Expression"))
                {
                    var evaluated = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in AskArrayExpression(
                            c,
                            spacingDefault,
                            v =>
                                !(v > c.Session.Tolerance.EqualPoint)
                                    ? CadTexts.Get("cmd.common.value-positive-nonzero")
                                    : null,
                            evaluated
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (evaluated.Value.HasValue)
                    {
                        chosenSpacing = evaluated.Value.Value;
                    }

                    break;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    if (
                        c.Input.Number > c.Session.Tolerance.EqualPoint
                        && !double.IsInfinity(c.Input.Number)
                        && !double.IsNaN(c.Input.Number)
                    )
                    {
                        chosenSpacing = c.Input.Number;
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                break;
            }

            long factor = Math.Max(1L, otherItems);
            int pathMax = maxAlongPath(chosenSpacing);

            if (fillPath && (long)pathMax * factor > CadAssocArray.MostItems)
            {
                chosenSpacing = currentSpacing;
                pathMax = maxAlongPath(chosenSpacing);
            }

            int offered = fillPath ? pathMax : Math.Min(currentItems, pathMax);
            var count = new Ref<int?>();
            var expressionCount = new Ref<int?>();

            foreach (
                CadPrompt prompt in Count(
                    c,
                    CadTexts.Get("cmd.path-array.specify-number-of-items"),
                    offered,
                    count,
                    factor,
                    pathMax,
                    expressionCount: expressionCount
                )
            )
            {
                yield return prompt;
            }

            spacingResult.Value = chosenSpacing;
            itemsResult.Value = count.Value ?? offered;
            fillResult.Value =
                c.Input.Is("Fill entire path") ? count.Value.HasValue
                : count.Value.HasValue ? fillPath && expressionCount.Value > pathMax
                : fillPath;
        }

        /// <summary>
        /// Makes the items of a path array in one edit: a copy of each object for each transformation but the first, and the
        /// objects themselves moved by the first where it is not the identity (a base point away from the path's start).
        /// </summary>
        private static void PathCopies(CadCommandContext c, IReadOnlyList<string> handles, List<GeoTransform3> moves)
        {
            if (moves.Count == 0)
            {
                return;
            }

            handles = CadBodies.Going(c, handles, moves[0], "copied");

            if (handles.Count == 0)
            {
                return;
            }

            bool moveFirst = !moves[0].IsIdentity(c.Session.Tolerance);
            List<CadEditRecord> planned = null;

            if (moveFirst)
            {
                planned = new List<CadEditRecord>();

                foreach (string handle in handles)
                {
                    planned.Add(new CadEditRecord(CadEditRecordKind.Transformed, handle, "Move", null, null));
                }
            }
            else if (moves.Count == 1)
            {
                return;
            }

            c.Apply(planned, s =>
            {
                var redrawDimensions = new List<DxfDimension>();

                // The copies of arrays list their actions once for all the moves.
                using (CadCenterMarks.Gather(s.Database.File))
                {
                    for (int k = 1; k < moves.Count; k++)
                    {
                        var copies = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                        foreach (string handle in handles)
                        {
                            DxfEntity copy = AppendCopy(s, handle, moves[k]);

                            if (copy == null)
                            {
                                continue;
                            }

                            copies[handle] = copy;
                            CollectTurnedDimension(copy, moves[k], c.Session.Tolerance, redrawDimensions);
                        }

                        CadDimAssociation.TieCopies(s, copies);
                        CadLeaderNotes.TieCopies(s, copies);
                        CadLeaderNotes.FollowCopies(copies, true);
                        CadFields.TieCopies(copies);
                    }
                }

                if (moveFirst)
                {
                    foreach (string handle in handles)
                    {
                        DxfEntity entity = s.Document.FindEntity(handle);
                        entity.TransformBy(moves[0]);
                        CollectTurnedDimension(entity, moves[0], c.Session.Tolerance, redrawDimensions);
                    }
                }

                RedrawDimensions(s.Database, redrawDimensions);
            });
        }
    }
}
