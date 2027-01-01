using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// ARRAY, ARRAYRECT, ARRAYPOLAR and -ARRAY as AutoCAD 2021 asks them on the command line, each starting associative or
    /// non-associative from ARRAYASSOCIATIVITY (1 by default, making one associative array via <see cref="CadArrays"/>, or 0
    /// for separate objects, toggled by ASsociative which also updates ARRAYASSOCIATIVITY; the path type, ARRAYPATH, is in
    /// <c>CadCommands.PathArray.cs</c> and ARRAYEDIT in <c>CadCommands.ArrayEdit.cs</c>). -ARRAY makes separate objects only.
    /// The array is made when the options end (eXit or Enter), one undo step; Esc makes none.
    /// </summary>
    internal static partial class CadCommands
    {
        // The session key shared by ARRAYASSOCIATIVITY, MainViewModel settings sync and the ASsociative option of ARRAYRECT, ARRAYPOLAR and ARRAYPATH.
        internal const string ArrayAssociativityKey = "arrayassociativity";

        // The session key of ARRAYTYPE (0 = Rectangular, 1 = Path, 2 = Polar), shared by SETVAR/AutoLISP and ARRAY's default type.
        internal const string ArrayTypeKey = "arraytype";

        // The most rows, columns, items or levels an array takes, as AutoCAD 2021 refuses more.
        private const double MostItems = 32767.0;

        private static readonly string[] RectangularOptions =
        {
            "ASsociative",
            "Base point", // not translated: a keyword
            "COUnt",
            "Spacing",
            "COLumns",
            "Rows",
            "Levels",
            "eXit",
        };

        private static readonly string[] PolarOptions =
        {
            "ASsociative",
            "Base point", // not translated: a keyword
            "Items",
            "Angle between", // not translated: a keyword
            "Fill angle", // not translated: a keyword
            "ROWs",
            "Levels",
            "ROTate items", // not translated: a keyword
            "eXit",
        };

        private static IEnumerable<CadPrompt> ArrayAny(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            int lastType = (int)Kept(c.Session, ArrayTypeKey, 0.0);
            string defaultType =
                lastType == 1 ? "Path"
                : lastType == 2 ? "Polar"
                : "Rectangular";
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.array.enter-array-type"),
                new[] { "Rectangular", "PAth", "POlar" },
                defaultType
            );

            IEnumerable<CadPrompt> rest =
                c.Input.Is("PAth") ? PathArray(c)
                : c.Input.Is("POlar") ? PolarArray(c)
                : c.Input.Kind == CadInputKind.Keyword ? RectangularArray(c)
                : null;

            if (rest == null)
            {
                yield break;
            }

            foreach (CadPrompt prompt in rest)
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> ArrayRectangular(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            foreach (CadPrompt prompt in RectangularArray(c))
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> ArrayPolar(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            foreach (CadPrompt prompt in PolarArray(c))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// The rectangular array of the objects selected: 4 columns and 3 rows until changed, a column and a row apart by half
        /// as much again as the objects' box is wide and high, along the axes of the UCS.
        /// </summary>
        private static IEnumerable<CadPrompt> RectangularArray(CadCommandContext c)
        {
            c.Remember(ArrayTypeKey, 0.0);
            var associative = new Ref<bool> { Value = StartAssociative(c, "Rectangular") };
            GeoAabb3 box = Extents(c, c.Selected);
            int columns = 4;
            int rows = 3;
            double across =
                box.IsEmpty || !(box.Max.X - box.Min.X > c.Session.Tolerance.EqualPoint)
                    ? 1.0
                    : 1.5 * (box.Max.X - box.Min.X);
            double up =
                box.IsEmpty || !(box.Max.Y - box.Min.Y > c.Session.Tolerance.EqualPoint)
                    ? 1.0
                    : 1.5 * (box.Max.Y - box.Min.Y);
            GeoPoint2? baseAt = null;
            double elevation = 0.0;
            var count = new Ref<int?>();
            var distance = new Ref<double?>();

            // The levels asked and how far apart: the array is made in the plan (Planar says so), so only the prompts follow AutoCAD.
            int levels = 1;
            double deep = 1.0;

            // The moves of the copies, each column and row but the first, along the axes of the UCS.
            List<GeoTransform3> Moves() => RectangularMoves(c, rows, columns, across, up);

            while (true)
            {
                // The array as it stands, as AutoCAD 2021 shows it while its grips and options are offered.
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.array.select-grip-to-edit-array"), null, RectangularOptions, "eXit")
                    .WithDefaultTight()
                    .Previewing(CadPreview.Moving(c, c.Selected, input => Moves().ConvertAll(CadPreview.Flat)));

                if (c.Input.IsPoint)
                {
                    c.Write(CadTexts.Get("cmd.array.grips-of-an-array-are-not"));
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

                if (c.Input.Is("Base point"))
                {
                    var picked = new Ref<GeoPoint2?>();

                    foreach (CadPrompt prompt in AskArrayBasePoint(c, "centroid", picked))
                    {
                        yield return prompt;
                    }

                    if (picked.Value.HasValue)
                    {
                        baseAt = picked.Value.Value;
                    }

                    continue;
                }

                if (c.Input.Is("COUnt") || c.Input.Is("COLumns"))
                {
                    bool both = c.Input.Is("COUnt");

                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array.enter-the-number-of-columns"),
                            columns,
                            count,
                            (long)rows * levels
                        )
                    )
                    {
                        yield return prompt;
                    }

                    columns = count.Value ?? columns;

                    if (both)
                    {
                        foreach (
                            CadPrompt prompt in Count(
                                c,
                                CadTexts.Get("cmd.array.enter-the-number-of-rows"),
                                rows,
                                count,
                                (long)columns * levels
                            )
                        )
                        {
                            yield return prompt;
                        }

                        rows = count.Value ?? rows;
                    }
                    else
                    {
                        foreach (
                            CadPrompt prompt in Spacing(
                                c,
                                CadTexts.Get("cmd.array.specify-the-distance-between-columns"),
                                CadTexts.Get("cmd.array.enter-total-distance-between-start-and"),
                                across,
                                columns,
                                distance
                            )
                        )
                        {
                            yield return prompt;
                        }

                        across = distance.Value ?? across;
                    }

                    continue;
                }

                if (c.Input.Is("Rows"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array.enter-the-number-of-rows"),
                            rows,
                            count,
                            (long)columns * levels
                        )
                    )
                    {
                        yield return prompt;
                    }

                    rows = count.Value ?? rows;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array.specify-the-distance-between-rows"),
                            CadTexts.Get("cmd.array.enter-total-distance-between-start-and-2"),
                            up,
                            rows,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    up = distance.Value ?? up;

                    foreach (CadPrompt prompt in AskArrayElevation(c, elevation, distance, true))
                    {
                        yield return prompt;
                    }

                    elevation = distance.Value ?? elevation;
                    continue;
                }

                if (c.Input.Is("Spacing"))
                {
                    bool cellPicked = false;

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.array.specify-the-distance-between-columns"),
                            null,
                            new[] { "Unit cell" },
                            Length(c, across)
                        );

                        if (c.Input.Is("Unit cell"))
                        {
                            yield return CadPrompt.ForPoint(
                                CadTexts.Get("cmd.array.specify-first-corner-point-of-unit")
                            );

                            if (c.Input.IsPoint)
                            {
                                GeoPoint2 corner = c.Input.Point;
                                yield return CadPrompt.ForPoint(
                                    CadTexts.Get("cmd.common.specify-opposite-corner"),
                                    corner
                                );

                                if (c.Input.IsPoint)
                                {
                                    GeoVector2 cell = c.Session.Ucs.ToUcs(c.Input.Point - corner);

                                    if (!IsNought(c, cell.X))
                                    {
                                        across = cell.X;
                                    }

                                    if (!IsNought(c, cell.Y))
                                    {
                                        up = cell.Y;
                                    }
                                }
                            }

                            cellPicked = true;
                            break;
                        }

                        if (c.Input.Kind == CadInputKind.Number && IsNought(c, c.Input.Number))
                        {
                            c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                            continue;
                        }

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            across = c.Input.Number;
                        }

                        break;
                    }

                    if (cellPicked)
                    {
                        continue;
                    }

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.array.specify-the-distance-between-rows"),
                            null,
                            null,
                            Length(c, up)
                        );

                        if (c.Input.Kind == CadInputKind.Number && IsNought(c, c.Input.Number))
                        {
                            c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                            continue;
                        }

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            up = c.Input.Number;
                        }

                        break;
                    }

                    continue;
                }

                if (c.Input.Is("Levels"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array.enter-the-number-of-levels"),
                            levels,
                            count,
                            (long)columns * rows
                        )
                    )
                    {
                        yield return prompt;
                    }

                    levels = count.Value ?? levels;
                    Planar(c, 1.0);

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array.specify-the-distance-between-levels"),
                            CadTexts.Get("cmd.array.enter-total-distance-between-start-and-3"),
                            deep,
                            levels,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    deep = distance.Value ?? deep;
                    continue;
                }

                if (c.Input.Is("eXit") || c.Input.IsNone)
                {
                    break;
                }

                yield break;
            }

            if (associative.Value && CadCommands.MakeAssociative(c, () =>
                {
                    GeoPoint3 at = baseAt.HasValue ? P3(baseAt.Value) : CentreOfBox(box);
                    GeoVector2 along = c.Session.Ucs.ToWorld(new GeoVector2(1.0, 0.0));
                    return new CadAssocArray
                    {
                        Kind = CadArrayKind.Rectangular,
                        Origin = at,
                        BasePoint = at,
                        Columns = columns,
                        ColumnSpacing = across,
                        Rows = rows,
                        RowSpacing = up,
                        RowElevation = elevation,
                        Levels = levels,
                        LevelSpacing = deep,
                        RowAngle = Math.Atan2(along.Y, along.X),
                    };
                }))
            {
                yield break;
            }

            Copies(c, c.Selected, Moves());
        }

        /// <summary>
        /// The polar array of the objects selected about a centre: 6 items filling a whole turn until changed, each turned with
        /// the array, the base point the middle of the objects' box.
        /// </summary>
        private static IEnumerable<CadPrompt> PolarArray(CadCommandContext c)
        {
            c.Remember(ArrayTypeKey, 2.0);
            var associative = new Ref<bool> { Value = StartAssociative(c, "Polar") };
            GeoAabb3 box = Extents(c, c.Selected);
            var basePoint = box.IsEmpty
                ? GeoPoint2.Origin
                : new GeoPoint2((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0);
            GeoPoint2 centre;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.array.specify-center-point-of-array"),
                    null,
                    new[] { "Base point", "Axis of rotation" }
                );

                if (c.Input.Is("Base point"))
                {
                    var picked = new Ref<GeoPoint2?>();

                    foreach (CadPrompt prompt in AskArrayBasePoint(c, "centroid", picked))
                    {
                        yield return prompt;
                    }

                    if (picked.Value.HasValue)
                    {
                        basePoint = picked.Value.Value;
                    }

                    continue;
                }

                if (c.Input.Is("Axis of rotation"))
                {
                    c.Write(CadTexts.Get("cmd.array.an-axis-of-rotation-is-of"));
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                centre = c.Input.Point;
                break;
            }

            int items = 6;
            double step = Math.PI / 3.0;
            int rows = 1;
            double apart = 1.0;
            int levels = 1;
            double deep = 1.0;
            bool turn = true;
            double elevation = 0.0;
            var count = new Ref<int?>();
            var distance = new Ref<double?>();
            var fillExpression = new Ref<double?>();

            while (true)
            {
                // The array as it stands, as AutoCAD 2021 shows it while its grips and options are offered.
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.array.select-grip-to-edit-array"), null, PolarOptions, "eXit")
                    .WithDefaultTight()
                    .Previewing(
                        CadPreview.Moving(c, c.Selected, input =>
                            PolarMoves(centre, basePoint, items, step, rows, apart, turn).ConvertAll(CadPreview.Flat)
                        )
                    );

                if (c.Input.IsPoint)
                {
                    c.Write(CadTexts.Get("cmd.array.grips-of-an-array-are-not"));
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

                if (c.Input.Is("Base point"))
                {
                    var picked = new Ref<GeoPoint2?>();

                    foreach (CadPrompt prompt in AskArrayBasePoint(c, "centroid", picked))
                    {
                        yield return prompt;
                    }

                    if (picked.Value.HasValue)
                    {
                        basePoint = picked.Value.Value;
                    }

                    continue;
                }

                if (c.Input.Is("Items"))
                {
                    double fill = Fill(items, step);

                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array.enter-number-of-items-in-array"),
                            items,
                            count,
                            (long)rows * levels
                        )
                    )
                    {
                        yield return prompt;
                    }

                    items = count.Value ?? items;
                    step = StepOf(items, fill);
                    fillExpression.Value = null;
                    continue;
                }

                if (c.Input.Is("Angle between"))
                {
                    foreach (
                        CadPrompt prompt in AskArrayAngle(
                            c,
                            CadTexts.Get("cmd.array.specify-angle-between-items"),
                            step,
                            distance,
                            positiveOnly: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (distance.Value.HasValue)
                    {
                        step = step < 0.0 ? -Math.Abs(distance.Value.Value) : Math.Abs(distance.Value.Value);
                        fillExpression.Value = null;
                    }

                    continue;
                }

                if (c.Input.Is("Fill angle"))
                {
                    foreach (
                        CadPrompt prompt in AskArrayAngle(
                            c,
                            CadTexts.Get("cmd.array.specify-the-angle-to-fill-ccw"),
                            Fill(items, step),
                            distance,
                            expressionDefaultDeg: fillExpression.Value,
                            expressionOut: fillExpression
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (distance.Value.HasValue)
                    {
                        step = StepOf(items, distance.Value.Value);
                    }

                    continue;
                }

                if (c.Input.Is("ROWs"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array.enter-the-number-of-rows"),
                            rows,
                            count,
                            (long)items * levels
                        )
                    )
                    {
                        yield return prompt;
                    }

                    rows = count.Value ?? rows;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array.specify-the-distance-between-rows"),
                            CadTexts.Get("cmd.array.enter-total-distance-between-start-and-2"),
                            apart,
                            rows,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    apart = distance.Value ?? apart;

                    foreach (CadPrompt prompt in AskArrayElevation(c, elevation, distance, true))
                    {
                        yield return prompt;
                    }

                    elevation = distance.Value ?? elevation;
                    continue;
                }

                if (c.Input.Is("Levels"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array.enter-the-number-of-levels"),
                            levels,
                            count,
                            (long)items * rows
                        )
                    )
                    {
                        yield return prompt;
                    }

                    levels = count.Value ?? levels;
                    Planar(c, 1.0);

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array.specify-the-distance-between-levels"),
                            CadTexts.Get("cmd.array.enter-total-distance-between-start-and-3"),
                            deep,
                            levels,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    deep = distance.Value ?? deep;
                    continue;
                }

                if (c.Input.Is("ROTate items"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.array.rotate-arrayed-items"),
                        new[] { "Yes", "No" },
                        turn ? "Yes" : "No"
                    );
                    turn = c.Input.Kind == CadInputKind.Keyword ? c.Input.Is("Yes") : turn;
                    continue;
                }

                if (c.Input.Is("eXit") || c.Input.IsNone)
                {
                    break;
                }

                yield break;
            }

            if (associative.Value && CadCommands.MakeAssociative(c, () => new CadAssocArray
                    {
                        Kind = CadArrayKind.Polar,
                        Origin = P3(centre),
                        BasePoint = P3(basePoint),
                        Items = items,
                        Between = Math.Abs(step),
                        Clockwise = step < 0.0,
                        Rotate = turn,
                        Rows = rows,
                        RowSpacing = apart,
                        RowElevation = elevation,
                        Levels = levels,
                        LevelSpacing = deep,
                    }))
            {
                yield break;
            }

            Copies(c, c.Selected, PolarMoves(centre, basePoint, items, step, rows, apart, turn));
        }

        /// <summary>
        /// Default base point for classic -ARRAY Polar (Rotate=No) as AutoCAD 2021 picks it: the reference point of the last
        /// selected object (center of circle/arc/ellipse, start point / first vertex of line/polyline/spline, insertion/position
        /// of text/mtext/insert/point), falling back to the selection bounding-box center for other entities.
        /// </summary>
        private static GeoPoint2 ClassicPolarBasePoint(CadCommandContext c, IReadOnlyList<string> handles)
        {
            if (handles.Count > 0)
            {
                DxfEntity last = c.Document.FindEntity(handles[handles.Count - 1]);

                if (TryClassicReferencePoint(last, out GeoPoint2 reference))
                {
                    return reference;
                }
            }

            GeoAabb3 box = Extents(c, handles);
            return box.IsEmpty
                ? GeoPoint2.Origin
                : new GeoPoint2((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0);
        }

        private static bool TryClassicReferencePoint(DxfEntity entity, out GeoPoint2 point)
        {
            switch (entity)
            {
                case DxfCircle circle:
                    point = new GeoPoint2(circle.Center.X, circle.Center.Y);
                    return true;
                case DxfArc arc:
                    point = new GeoPoint2(arc.Center.X, arc.Center.Y);
                    return true;
                case DxfEllipse ellipse:
                    point = new GeoPoint2(ellipse.Center.X, ellipse.Center.Y);
                    return true;
                case DxfLine line:
                    point = new GeoPoint2(line.StartPoint.X, line.StartPoint.Y);
                    return true;
                case DxfPolyline polyline when polyline.NumberOfVertices > 0:
                {
                    GeoPoint3 start = polyline.GetPoint3dAt(0);
                    point = new GeoPoint2(start.X, start.Y);
                    return true;
                }
                case DxfPolyline2d heavy:
                {
                    foreach (DxfVertex2d first in heavy)
                    {
                        GeoPoint3 start = heavy.VertexPosition(first);
                        point = new GeoPoint2(start.X, start.Y);
                        return true;
                    }

                    point = default;
                    return false;
                }
                case DxfPolyline3d poly3d:
                {
                    foreach (DxfPolylineVertex3d _ in poly3d)
                    {
                        GeoPoint3 start = poly3d.StartPoint;
                        point = new GeoPoint2(start.X, start.Y);
                        return true;
                    }

                    point = default;
                    return false;
                }
                case DxfSpline spline when !spline.IsNull:
                {
                    GeoPoint3 start = spline.StartPoint;
                    point = new GeoPoint2(start.X, start.Y);
                    return true;
                }
                case DxfRay ray:
                    point = new GeoPoint2(ray.BasePoint.X, ray.BasePoint.Y);
                    return true;
                case DxfXline xline:
                    point = new GeoPoint2(xline.BasePoint.X, xline.BasePoint.Y);
                    return true;
                case DxfDBText text:
                    point = new GeoPoint2(text.Position.X, text.Position.Y);
                    return true;
                case DxfMText mtext:
                    point = new GeoPoint2(mtext.Location.X, mtext.Location.Y);
                    return true;
                case DxfBlockReference insert:
                    point = new GeoPoint2(insert.Position.X, insert.Position.Y);
                    return true;
                case DxfDBPoint dbPoint:
                    point = new GeoPoint2(dbPoint.Position.X, dbPoint.Position.Y);
                    return true;
                default:
                    point = default;
                    return false;
            }
        }

        /// <summary>-ARRAY: AutoCAD's older array on the command line, Rectangular by rows and columns or Polar by items and the angle to fill.</summary>
        private static IEnumerable<CadPrompt> ArrayTyped(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            bool lastPolar = c.Remembered("array.typed.polar", 0.0) != 0.0;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.array.enter-the-type-of-array"),
                new[] { "Rectangular", "Polar" },
                lastPolar ? "P" : "R"
            );

            if (c.Input.Is("Polar"))
            {
                c.Remember("array.typed.polar", 1.0);
                GeoPoint2 basePoint = ClassicPolarBasePoint(c, c.SelectedInOrder());
                bool baseChosen = false;

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.array.specify-center-point-of-array"),
                        null,
                        baseChosen ? null : new[] { "Base" }
                    );

                    if (baseChosen || !c.Input.Is("Base"))
                    {
                        break;
                    }

                    while (true)
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.array.specify-the-base-point-of-objects"));

                        if (c.Input.IsPoint)
                        {
                            basePoint = c.Input.Point;
                            baseChosen = true;
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.common.invalid-point"));
                    }
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 centre = c.Input.Point;
                var counted = new Ref<int?>();

                foreach (
                    CadPrompt prompt in WholeCount(
                        c,
                        CadTexts.Get("cmd.array.enter-the-number-of-items-in"),
                        null,
                        counted
                    )
                )
                {
                    yield return prompt;
                }

                int items = counted.Value ?? 0;

                // The copies the angle to the cursor from the centre would make, turned as they are unless No is answered after.
                CadPrompt filling = CadPrompt
                    .ForAngle(CadTexts.Format("cmd.array.specify-the-angle-to-fill", FillWays(c)), centre, null, "360")
                    .Turning();
                yield return items < 2 || (long)(items - 1) * c.Selected.Count > CadAssocArray.MostItems
                    ? filling
                    : filling.Previewing(
                        CadPreview.Moving(
                            c,
                            c.Selected,
                            input =>
                                PolarMoves(centre, basePoint, items, StepOf(items, input.Number), 1, 0.0, true)
                                    .ConvertAll(CadPreview.Flat),
                            true
                        )
                    );
                double fill = c.Input.Kind == CadInputKind.Number ? c.Input.Number : 2.0 * Math.PI;
                double step;

                if (items <= 0)
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForAngle(CadTexts.Get("cmd.array.angle-between-items"), centre)
                            .Turning()
                            .Previewing(
                                CadPreview.Moving(
                                    c,
                                    c.Selected,
                                    input =>
                                    {
                                        double previewAngle = input.IsPickedAt ? Turn(input.Number) : input.Number;

                                        if (previewAngle <= AngleEpsilon)
                                        {
                                            return null;
                                        }

                                        double between = previewAngle * Math.Sign(fill == 0.0 ? 1.0 : fill);
                                        int previewItems = Between(fill, between);

                                        if (
                                            previewItems < 2
                                            || (long)(previewItems - 1) * c.Selected.Count > CadAssocArray.MostItems
                                        )
                                        {
                                            return null;
                                        }

                                        return PolarMoves(centre, basePoint, previewItems, between, 1, 0.0, true)
                                            .ConvertAll(CadPreview.Flat);
                                    },
                                    true
                                )
                            );

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            c.Write(CadTexts.Get("cmd.array.requires-valid-numeric-angle-or-second"));
                            continue;
                        }

                        double angle = c.Input.IsPickedAt ? Turn(c.Input.Number) : c.Input.Number;

                        if (angle <= AngleEpsilon)
                        {
                            c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                            continue;
                        }

                        step = angle * Math.Sign(fill == 0.0 ? 1.0 : fill);
                        items = Between(fill, step);
                        break;
                    }
                }
                else if (Math.Abs(fill) <= AngleEpsilon)
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForAngle(CadTexts.Format("cmd.array.angle-between-items-2", FillWays(c)), centre)
                            .Turning();

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            c.Write(CadTexts.Get("cmd.array.requires-valid-numeric-angle-or-second"));
                            continue;
                        }

                        double turn = c.Input.Number % (2.0 * Math.PI);

                        if (Math.Abs(turn) <= AngleEpsilon || Math.Abs(Math.Abs(turn) - 2.0 * Math.PI) <= AngleEpsilon)
                        {
                            c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                            continue;
                        }

                        step = c.Input.Number;
                        break;
                    }
                }
                else
                {
                    step = StepOf(items, fill);
                }

                if (items < 2)
                {
                    c.Write(CadTexts.Get("cmd.array.one-element-array-nothing-to-do"));
                    yield break;
                }

                if (ExceedsMaxArray(c, items))
                {
                    yield break;
                }

                List<Affine2> turned = PolarMoves(centre, basePoint, items, step, 1, 0.0, true)
                    .ConvertAll(CadPreview.Flat);
                yield return CadPrompt
                    .ForKeyword(CadTexts.Get("cmd.array.rotate-arrayed-objects"), new[] { "Yes", "No" }, "Y")
                    .Refusing(CadTexts.Get("cmd.common.yes-or-no"))
                    .Previewing(CadPreview.Moving(c, c.Selected, input => turned));
                Copies(c, c.Selected, PolarMoves(centre, basePoint, items, step, 1, 0.0, !c.Input.Is("No")));
                yield break;
            }

            if (!c.Input.Is("Rectangular"))
            {
                yield break;
            }

            c.Remember("array.typed.polar", 0.0);

            var asked = new Ref<int?>();

            foreach (
                CadPrompt prompt in WholeCount(c, CadTexts.Get("cmd.array.enter-the-number-of-rows-2"), "1", asked)
            )
            {
                yield return prompt;
            }

            int rows = asked.Value ?? 1;

            foreach (
                CadPrompt prompt in WholeCount(
                    c,
                    CadTexts.Get("cmd.array.enter-the-number-of-columns-2"),
                    "1",
                    asked,
                    withoutColon: true
                )
            )
            {
                yield return prompt;
            }

            int columns = asked.Value ?? 1;

            if (rows == 1 && columns == 1)
            {
                c.Write(CadTexts.Get("cmd.array.one-element-array-nothing-to-do"));
                yield break;
            }

            if (ExceedsMaxArray(c, (long)rows * columns))
            {
                yield break;
            }

            double up = 0.0;
            double across = 0.0;
            bool cell = false;

            if (rows > 1)
            {
                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.array.enter-the-distance-between-rows-or"),
                        null,
                        null,
                        null,
                        true
                    );

                    if (c.Input.IsPoint)
                    {
                        GeoPoint2 corner = c.Input.Point;

                        // The unit cell alone, a rectangle square to the UCS from the first corner to the cursor, as AutoCAD's
                        // corner prompt draws it: no copies.
                        CadUcs ucs = c.Session.Ucs;
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), corner)
                            .Previewing(CadPreview.MakingOne(c, input =>
                                {
                                    GeoPoint2 from = ucs.ToUcs(corner);
                                    GeoPoint2 to = ucs.ToUcs(input.Point);
                                    var cell = new DxfPolyline();
                                    cell.AddVertexAt(0, ucs.ToWorld(from), 0.0, 0.0, 0.0);
                                    cell.AddVertexAt(1, ucs.ToWorld(new GeoPoint2(to.X, from.Y)), 0.0, 0.0, 0.0);
                                    cell.AddVertexAt(2, ucs.ToWorld(to), 0.0, 0.0, 0.0);
                                    cell.AddVertexAt(3, ucs.ToWorld(new GeoPoint2(from.X, to.Y)), 0.0, 0.0, 0.0);
                                    cell.Closed = true;
                                    return Current(c, cell);
                                }));

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        GeoVector2 size = c.Session.Ucs.ToUcs(c.Input.Point - corner);
                        across = size.X;
                        up = size.Y;
                        cell = true;
                        break;
                    }

                    if (
                        c.Input.Kind == CadInputKind.Text
                        && CadUnits.TryLength(c.Input.Text, c.Session.Document.Database.Lunits, out up)
                    )
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.array.requires-number-or-two-2d-corner"));
                }
            }

            if (columns > 1 && !cell)
            {
                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.array.specify-the-distance-between-columns-2"),
                        null,
                        null,
                        null,
                        true
                    );

                    if (c.Input.IsPoint)
                    {
                        // The distance shown by two points: the copies it would make to the cursor, the rows as far apart as typed.
                        double typed = up;
                        yield return CadPrompt
                            .ForDistance(CadTexts.Get("cmd.common.specify-second-point"), c.Input.Point)
                            .Previewing(
                                CadPreview.Moving(
                                    c,
                                    c.Selected,
                                    input =>
                                        RectangularMoves(c, rows, columns, input.Number, typed)
                                            .ConvertAll(CadPreview.Flat),
                                    true
                                )
                            );

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            yield break;
                        }

                        across = c.Input.Number;
                        break;
                    }

                    if (
                        c.Input.Kind == CadInputKind.Text
                        && CadUnits.TryLength(c.Input.Text, c.Session.Document.Database.Lunits, out across)
                    )
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.requires-distance-or-two-points"));
                }
            }

            Copies(c, c.Selected, RectangularMoves(c, rows, columns, across, up));
        }

        /// <summary>
        /// The moves of the copies of a rectangular array of -ARRAY, the columns and rows apart by distances along the UCS; the
        /// item in place not moved. Three rows of two columns, 50 across and 30 up, give five copies.
        /// </summary>
        private static List<GeoTransform3> RectangularMoves(
            CadCommandContext c,
            int rows,
            int columns,
            double across,
            double up
        )
        {
            var moves = new List<GeoTransform3>();

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    if (row == 0 && column == 0)
                    {
                        continue;
                    }

                    GeoVector2 step = c.Session.Ucs.ToWorld(new GeoVector2(column * across, row * up));
                    moves.Add(GeoTransform3.Translation(new GeoVector3(step.X, step.Y, 0.0)));
                }
            }

            return moves;
        }

        /// <summary>The ways a fill angle turns, as AutoCAD says them: a number above nought is clockwise with ANGDIR 1.</summary>
        private static string FillWays(CadCommandContext c) => c.Database.Angdir ? "(+=cw, -=ccw)" : "(+=ccw, -=cw)";

        /// <summary>Rejects a -ARRAY request whose copy count exceeds AutoCAD's MaxArray limit (100 000).</summary>
        private static bool ExceedsMaxArray(CadCommandContext c, long totalItems)
        {
            long copies = (totalItems - 1) * c.Selected.Count;

            if (copies <= CadAssocArray.MostItems)
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.array.request-rejected"));
            c.Write(
                CadTexts.Format(
                    "cmd.array.this-would-create-approximately-objects",
                    copies.ToString(CultureInfo.InvariantCulture)
                )
            );
            c.Write(
                CadTexts.Format(
                    "cmd.array.exceeding-the-limit-of-objects-imposed",
                    CadAssocArray.MostItems.ToString(CultureInfo.InvariantCulture)
                )
            );
            c.Write(CadTexts.Get("cmd.array.by-the-maxarray-setting"));
            return true;
        }

        private const double AngleEpsilon = 1E-9;

        /// <summary>The items of a polar array filling an angle a given angle apart: a whole turn by 60 degrees has six, a half turn seven.</summary>
        private static int Between(double fill, double step)
        {
            if (Math.Abs(step) <= AngleEpsilon)
            {
                return 0;
            }

            bool whole = Math.Abs(Math.Abs(fill) - 2.0 * Math.PI) <= AngleEpsilon;
            double count = Math.Floor(Math.Abs(fill / step) + 1E-9) + (whole ? 0 : 1);
            return double.IsNaN(count) || double.IsInfinity(count) || count > MostItems ? 0 : (int)count;
        }

        /// <summary>The angle a polar array fills: a whole turn its items share evenly, else as far as its last item.</summary>
        private static double Fill(int items, double step)
        {
            if (items <= 1)
            {
                return step;
            }

            double whole = step * items;
            return Math.Abs(Math.Abs(whole) - 2.0 * Math.PI) <= 1E-9 ? whole : step * (items - 1);
        }

        /// <summary>The angle between the items of a polar array filling an angle: a whole turn shared by them all, else from the first to the last.</summary>
        private static double StepOf(int items, double fill)
        {
            bool whole = Math.Abs(Math.Abs(fill) - 2.0 * Math.PI) <= AngleEpsilon;
            return whole || items < 2 ? fill / items : fill / (items - 1);
        }

        /// <summary>
        /// The moves of the copies of a polar array: item by item round the centre, row by row out from it along the way from the
        /// centre to the base point; turned with the array, or moved round with the base point upright.
        /// </summary>
        private static List<GeoTransform3> PolarMoves(
            GeoPoint2 centre,
            GeoPoint2 basePoint,
            int items,
            double step,
            int rows,
            double apart,
            bool turn
        )
        {
            GeoVector2 outward = basePoint - centre;
            outward =
                outward.Length > Tolerance.Default.EqualPoint ? outward / outward.Length : new GeoVector2(1.0, 0.0);
            var moves = new List<GeoTransform3>();

            for (int row = 0; row < rows; row++)
            {
                GeoVector2 off = outward * (row * apart);
                GeoTransform3 outwards = GeoTransform3.Translation(new GeoVector3(off.X, off.Y, 0.0));

                for (int item = 0; item < items; item++)
                {
                    if (row == 0 && item == 0)
                    {
                        continue;
                    }

                    double angle = item * step;

                    if (turn)
                    {
                        moves.Add(GeoTransform3.RotationAxis(P3(centre), Up, angle) * outwards);
                    }
                    else
                    {
                        GeoPoint2 from = basePoint + off;
                        GeoVector2 radius = from - centre;
                        var to = new GeoPoint2(
                            centre.X + radius.X * Math.Cos(angle) - radius.Y * Math.Sin(angle),
                            centre.Y + radius.X * Math.Sin(angle) + radius.Y * Math.Cos(angle)
                        );
                        moves.Add(
                            GeoTransform3.Translation(new GeoVector3(to.X - basePoint.X, to.Y - basePoint.Y, 0.0))
                        );
                    }
                }
            }

            return moves;
        }

        /// <summary>Makes a copy of each object for each move, as separate objects, one edit; the copies of an owner's entity are the presenter's own.</summary>
        private static void Copies(CadCommandContext c, IReadOnlyList<string> handles, List<GeoTransform3> moves)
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

            c.Apply(null, s =>
            {
                var redrawDimensions = new List<DxfDimension>();

                // The copies of arrays list their actions once for all the moves.
                using (CadCenterMarks.Gather(s.Database.File))
                {
                    foreach (GeoTransform3 move in moves)
                    {
                        var copies = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                        foreach (string handle in handles)
                        {
                            DxfEntity copy = AppendCopy(s, handle, move);

                            if (copy == null)
                            {
                                continue;
                            }

                            copies[handle] = copy;
                            CollectTurnedDimension(copy, move, c.Session.Tolerance, redrawDimensions);
                        }

                        // A dimension copied with what it is tied to is tied to the copy of it, as AutoCAD 2021 ties it.
                        CadDimAssociation.TieCopies(s, copies);
                        CadLeaderNotes.TieCopies(s, copies);
                        CadLeaderNotes.FollowCopies(copies, true);
                        CadFields.TieCopies(copies);
                        CadArrays.TieCopies(s, handles, copies, move);
                    }
                }

                RedrawDimensions(s.Database, redrawDimensions);
            });
        }

        /// <summary>
        /// Reads ARRAYASSOCIATIVITY (1 by default; 0 for separate objects; always No in a drawing older than R2010) and writes
        /// the header line AutoCAD 2021 prints after object selection.
        /// </summary>
        private static bool StartAssociative(CadCommandContext c, string typeName)
        {
            bool associative = Kept(c.Session, ArrayAssociativityKey, 1.0) != 0.0 && CadArrays.CanTie(c.Database);
            c.Write(CadTexts.Format("cmd.array.type-and-associative", typeName, associative ? "Yes" : "No"));
            return associative;
        }

        /// <summary>
        /// The ASsociative option: whether the array is made as one associative array (Yes), its objects kept in an anonymous
        /// block with the parameters in the drawing's network, or as separate objects (No), starting from ARRAYASSOCIATIVITY
        /// and updating ARRAYASSOCIATIVITY immediately when answered, as AutoCAD 2021 does. A drawing older than R2010 holds
        /// no associations: Yes is answered by saying so, and the items are made as separate objects.
        /// </summary>
        private static IEnumerable<CadPrompt> Associative(CadCommandContext c, Ref<bool> associative)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.array.create-associative-array"),
                new[] { "Yes", "No" },
                associative.Value ? "Yes" : "No"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            bool chosen = c.Input.Is("Yes");

            if (chosen && !CadArrays.CanTie(c.Database))
            {
                associative.Value = false;
                c.Write(CadTexts.Get("cmd.array.associative-arrays-need-a-drawing-of"));
                yield break;
            }

            associative.Value = chosen;
            c.Remember(ArrayAssociativityKey, chosen ? 1.0 : 0.0);
        }

        /// <summary>Says that an elevation or a number of levels asked is of 3D, where a value other than the plain one (nought, or one level) was given.</summary>
        private static void Planar(CadCommandContext c, double plain)
        {
            if (
                c.Input.Kind == CadInputKind.Number
                && Math.Abs(c.Input.Number - plain) > c.Session.Tolerance.EqualPoint
            )
            {
                c.Write(CadTexts.Get("cmd.array.levels-and-elevations-are-of-3d"));
            }
        }

        /// <summary>
        /// Asks a number of columns, rows, items or levels, one or more up to 32767 (and keeping total array items within
        /// <see cref="CadAssocArray.MostItems"/> = 100 000 when <paramref name="otherItems"/> is given), as ARRAYRECT,
        /// ARRAYPOLAR, ARRAYPATH and ARRAYEDIT ask it: text that is no whole number, or 2.5, is "Requires a positive nonzero
        /// integer or option keyword.", nought or less "Value must be positive and nonzero.", more than 32767 "Requires an
        /// integer between 1 and 32767, or option keyword.", and a product above 100 000 re-asks with no message (matching
        /// AutoCAD 2021). When <paramref name="pathMax"/> is set (path Measure), prints <c>Maximum items = N</c>, offers
        /// <c>Fill entire path</c>, clamps accepted counts to <paramref name="pathMax"/> before checking the 100 000 total,
        /// and applies AutoCAD 2021's Measure Expression rules (refusing &lt; 1 or &gt; 32767 with the zero-parameter message
        /// and truncating fractions). When <paramref name="reaskExpressionOverLimit"/> is true (ARRAYEDIT Rows, Levels and
        /// polar Items), an Expression whose total exceeds 100 000 re-asks <c>Enter expression&lt;n&gt;:</c> with no message
        /// instead of returning to the count prompt. The result is null where Enter answered or Fill entire path would exceed
        /// 100 000 items. When <paramref name="expressionCount"/> is given, it receives the <c>Expression</c>'s unclamped whole
        /// count (before clamping to <paramref name="pathMax"/>), or null when the count was typed, answered by
        /// <c>Fill entire path</c>, or left on Enter.
        /// </summary>
        private static IEnumerable<CadPrompt> Count(
            CadCommandContext c,
            string message,
            int now,
            Ref<int?> result,
            long otherItems = 1,
            int? pathMax = null,
            bool reaskExpressionOverLimit = false,
            Ref<int?> expressionCount = null
        )
        {
            result.Value = null;

            if (expressionCount != null)
            {
                expressionCount.Value = null;
            }
            long factor = Math.Max(1L, otherItems);
            string[] keywords = pathMax.HasValue ? new[] { "Fill entire path", "Expression" } : new[] { "Expression" };
            string offered = now.ToString(CultureInfo.InvariantCulture);

            int Whole(double v) => pathMax.HasValue ? (int)Math.Floor(v) : (int)Math.Round(v);

            int Effective(double v)
            {
                int chosen = Whole(v);
                return pathMax.HasValue ? Math.Min(chosen, pathMax.Value) : chosen;
            }

            string ValidateExpression(double v)
            {
                string err = pathMax.HasValue ? ValidatePathMeasureCountExpression(v) : ValidateArrayCount(c, v);

                if (err != null)
                {
                    return err;
                }

                return reaskExpressionOverLimit && (long)Effective(v) * factor > CadAssocArray.MostItems
                    ? string.Empty
                    : null;
            }

            while (true)
            {
                if (pathMax.HasValue)
                {
                    c.Write(
                        CadTexts.Line("cmd.array.maximum-items", pathMax.Value.ToString(CultureInfo.InvariantCulture))
                    );
                }

                yield return CadPrompt
                    .ForInteger(message, keywords, offered)
                    .Refusing(CadTexts.Get("error.array.requires-a-positive-nonzero-integer-or"));

                if (pathMax.HasValue && c.Input.Is("Fill entire path"))
                {
                    if ((long)pathMax.Value * factor <= CadAssocArray.MostItems)
                    {
                        result.Value = pathMax.Value;
                    }

                    yield break;
                }

                if (c.Input.Is("Expression"))
                {
                    var evaluated = new Ref<double?>();

                    foreach (CadPrompt prompt in AskArrayExpression(c, offered, ValidateExpression, evaluated))
                    {
                        yield return prompt;
                    }

                    if (evaluated.Value.HasValue)
                    {
                        int whole = Whole(evaluated.Value.Value);
                        int effective = pathMax.HasValue ? Math.Min(whole, pathMax.Value) : whole;

                        if ((long)effective * factor > CadAssocArray.MostItems)
                        {
                            continue;
                        }

                        result.Value = effective;

                        if (expressionCount != null)
                        {
                            expressionCount.Value = whole;
                        }
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number < 1.0)
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                }
                else if (c.Input.Number > MostItems)
                {
                    c.Write(CadTexts.Get("cmd.array.requires-an-integer-between-1-and"));
                }
                else
                {
                    int effective = pathMax.HasValue
                        ? Math.Min((int)c.Input.Number, pathMax.Value)
                        : (int)c.Input.Number;

                    if ((long)effective * factor > CadAssocArray.MostItems)
                    {
                        // AutoCAD 2021 refuses counts whose total exceeds 100 000 by re-asking with no message.
                        continue;
                    }

                    result.Value = effective;
                    yield break;
                }
            }
        }

        /// <summary>
        /// Asks a number of rows, columns or items of -ARRAY, one or more up to 32767: anything else is "Requires an integer
        /// between 1 and 32767." and is asked again. The result is null where Enter answered.
        /// </summary>
        private static IEnumerable<CadPrompt> WholeCount(
            CadCommandContext c,
            string message,
            string offered,
            Ref<int?> result,
            bool withoutColon = false
        )
        {
            string refused = CadTexts.Get("cmd.array.requires-an-integer-between-1-and-2");
            result.Value = null;

            while (true)
            {
                CadPrompt prompt = CadPrompt.ForInteger(message, null, offered).Refusing(refused);

                if (withoutColon)
                {
                    prompt.WithoutColon();
                }

                yield return prompt;

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number >= 1.0 && c.Input.Number <= MostItems)
                {
                    result.Value = (int)c.Input.Number;
                    yield break;
                }

                c.Write(refused);
            }
        }

        /// <summary>
        /// Asks the distance between columns, rows or levels, or with Total the distance from the first to the last, "Enter total
        /// distance between start and end rows": nought at either is "Value must be nonzero." and asked again, as AutoCAD 2021
        /// asks it.
        /// </summary>
        private static IEnumerable<CadPrompt> Spacing(
            CadCommandContext c,
            string message,
            string total,
            double now,
            int count,
            Ref<double?> result,
            bool offerExpressionDefault = false
        )
        {
            result.Value = null;

            while (true)
            {
                yield return CadPrompt.ForDistance(message, null, new[] { "Total", "Expression" }, Length(c, now));

                if (c.Input.Is("Total"))
                {
                    // Nought is refused and the total asked again, not the distance between.
                    while (true)
                    {
                        yield return CadPrompt.ForDistance(total, null, null, Length(c, now * Math.Max(1, count - 1)));

                        if (c.Input.Kind != CadInputKind.Number || !IsNought(c, c.Input.Number))
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    }

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        result.Value = count > 1 ? c.Input.Number / (count - 1) : now;
                    }

                    yield break;
                }

                if (c.Input.Is("Expression"))
                {
                    foreach (
                        CadPrompt prompt in AskArrayExpression(
                            c,
                            offerExpressionDefault ? Length(c, now) : null,
                            v => IsNought(c, v) ? CadTexts.Get("cmd.array.the-parameter-cannot-be-set-to") : null,
                            result
                        )
                    )
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Kind == CadInputKind.Number && IsNought(c, c.Input.Number))
                {
                    c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    continue;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    result.Value = c.Input.Number;
                }

                yield break;
            }
        }

        private static bool IsNought(CadCommandContext c, double value) =>
            Math.Abs(value) <= c.Session.Tolerance.EqualPoint;

        private delegate GeoPoint2? ArrayKeyPointResolver(GeoPoint2 pick, out bool hitNonSourceItem);

        /// <summary>
        /// Asks the base point of an array, or with Key point a point on one of the source objects, as AutoCAD 2021 asks it:
        /// a key point on another object writes "A key point on the source object of the array must be specified.", and one
        /// on nothing writes "No valid constraint point found.", asking again each time (for a replaced item inside an array,
        /// returning to the base-point prompt as AutoCAD 2021 does).
        /// </summary>
        private static IEnumerable<CadPrompt> AskArrayBasePoint(
            CadCommandContext c,
            string offered,
            Ref<GeoPoint2?> result,
            ArrayKeyPointResolver resolveKeyPoint = null,
            string arrayHandle = null,
            IReadOnlyList<string> sourceHandles = null,
            string message = null,
            string keyWord = "Key point" // not translated: a keyword
        )
        {
            result.Value = null;
            IReadOnlyList<string> sources = sourceHandles ?? c.Selected;

            while (true)
            {
                CadPrompt basePrompt = CadPrompt.ForPoint(
                    message ?? CadTexts.Get("cmd.common.specify-base-point"),
                    null,
                    new[] { keyWord },
                    offered
                );

                if (!string.Equals(keyWord, "Key point", StringComparison.Ordinal))
                {
                    basePrompt.Abbreviating(new[] { keyWord }, new[] { "K" });
                }

                if (offered == null)
                {
                    basePrompt.WithSpaceBeforeColon();
                }

                yield return basePrompt;

                if (c.Input.IsPoint)
                {
                    result.Value = c.Input.Point;
                    yield break;
                }

                if (!c.Input.Is(keyWord))
                {
                    yield break;
                }

                bool returnToBase = false;

                while (true)
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.array.specify-a-key-point-on-a"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 pick = c.Input.Point;
                    bool hitNonSourceItem = false;
                    GeoPoint2? keyPoint =
                        resolveKeyPoint != null ? resolveKeyPoint(pick, out hitNonSourceItem)
                        : TryKeyPointOnSource(c, sources, pick, out GeoPoint2 found) ? found
                        : (GeoPoint2?)null;

                    if (keyPoint.HasValue)
                    {
                        result.Value = keyPoint.Value;
                        yield break;
                    }

                    if (hitNonSourceItem)
                    {
                        c.Write(CadTexts.Get("cmd.array.a-key-point-on-the-source"));
                        returnToBase = true;
                        break;
                    }

                    double aperture = Math.Max(c.Session.PickAperture, c.Session.Tolerance.EqualPoint);
                    IReadOnlyList<string> hits = c.Document.GetPickIndex(c.Space).Pick(pick.X, pick.Y, aperture);
                    bool hitSource = false;
                    bool hitOther = false;

                    foreach (string h in hits)
                    {
                        bool own =
                            arrayHandle != null
                                ? string.Equals(arrayHandle, h, StringComparison.OrdinalIgnoreCase)
                                : ContainsHandle(sources, h);

                        if (own)
                        {
                            hitSource = true;
                        }
                        else
                        {
                            hitOther = true;
                        }
                    }

                    c.Write(
                        hitOther && !hitSource
                            ? CadTexts.Get("cmd.array.a-key-point-on-the-source")
                            : CadTexts.Get("cmd.array.no-valid-constraint-point-found")
                    );
                }

                if (!returnToBase)
                {
                    yield break;
                }
            }
        }

        private static bool ContainsHandle(IReadOnlyList<string> handles, string target)
        {
            foreach (string handle in handles)
            {
                if (string.Equals(handle, target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether a picked point lies on one of the array's source objects within the pick aperture, returning the nearest
        /// constraint point (end, middle or centre, via <see cref="CadConstraintShapes"/> and <see cref="SegmentNear"/>) as
        /// AutoCAD 2021's Key point takes it.
        /// </summary>
        private static bool TryKeyPointOnSource(
            CadCommandContext c,
            IReadOnlyList<string> sources,
            GeoPoint2 pick,
            out GeoPoint2 keyPoint
        )
        {
            keyPoint = default;
            double aperture = Math.Max(c.Session.PickAperture, c.Session.Tolerance.EqualPoint);

            foreach (string handle in c.Document.GetPickIndex(c.Space).Pick(pick.X, pick.Y, aperture))
            {
                if (!ContainsHandle(sources, handle))
                {
                    continue;
                }

                if (TryEntityKeyPoint(c, c.Document.FindEntity(handle), pick, out keyPoint))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The nearest constraint point (end, middle, centre or point position) of <paramref name="entity"/> to
        /// <paramref name="pick"/>, shared by ARRAY and ARRAYEDIT Key point.
        /// </summary>
        private static bool TryEntityKeyPoint(
            CadCommandContext c,
            DxfEntity entity,
            GeoPoint2 pick,
            out GeoPoint2 keyPoint
        )
        {
            keyPoint = default;
            CadShape shape = CadConstraintShapes.Of(entity);

            if (shape == null && entity is DxfPolyline polyline && Flat(polyline))
            {
                shape = CadConstraintShapes.Of(SideAt(polyline, pick, c.Session.Tolerance, out _));
            }

            if (shape != null)
            {
                int segment = shape.Kind == CadShapeKind.Polyline ? SegmentNear(shape, pick) : -1;
                List<KeyValuePair<CadPart, GeoPoint2>> parts = CadConstraintShapes.PartsOf(shape, segment);
                // Of an arc segment only the ends are key points here.
                parts.RemoveAll(p => p.Key == CadPart.Center && shape.IsArc(segment));

                if (parts.Count == 0)
                {
                    return false;
                }

                keyPoint = CadConstraintShapes.NearestPart(parts, pick).Value;
                return true;
            }

            if (entity is DxfDBPoint point)
            {
                keyPoint = P2(point.Position);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Asks an expression for an array parameter (<c>Enter expression&lt;default&gt;:</c> or <c>Enter expression:</c>) and
        /// evaluates it with <see cref="CadConstraintExpression.TryEvaluate"/> against the drawing's parameters, as AutoCAD 2021
        /// asks it: syntax errors or unknown names ask again with AutoCAD's wording, as does a value refused by
        /// <paramref name="validate"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> AskArrayExpression(
            CadCommandContext c,
            string offered,
            Func<double, string> validate,
            Ref<double?> result
        )
        {
            result.Value = null;

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.array.enter-expression"), offered)
                    .WithDefaultTight()
                    .AllowingSpaces();

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                if (!TryEvaluateArrayExpression(c, c.Input.Text, out double value))
                {
                    c.Write(CadTexts.Get("cmd.array.the-syntax-is-incorrect-or-a"));
                    continue;
                }

                string error = validate?.Invoke(value);

                if (error != null)
                {
                    if (error.Length > 0)
                    {
                        c.Write(error);
                    }

                    continue;
                }

                result.Value = value;
                yield break;
            }
        }

        private static bool TryEvaluateArrayExpression(CadCommandContext c, string text, out double value)
        {
            IReadOnlyList<CadParameterRow> rows = CadParameters.Rows(c.Document);
            Dictionary<string, double> lookup = null;

            if (rows.Count > 0)
            {
                lookup = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

                foreach (CadParameterRow row in rows)
                {
                    lookup[row.Name] = row.Value;
                }
            }

            return CadConstraintExpression.TryEvaluate(
                text,
                name => lookup != null && lookup.TryGetValue(name, out double v) ? v : (double?)null,
                out value,
                out _
            );
        }

        // AutoCAD 2021 writes "an" (missing "d") for any out-of-range or non-integer count expression (0, -1, 2.5, 40000).
        private static string ValidateArrayCount(CadCommandContext c, double value) =>
            value >= 1.0 && value <= MostItems && Math.Abs(value - Math.Round(value)) <= c.Session.Tolerance.EqualPoint
                ? null
                : CadTexts.Get("cmd.array.requires-an-integer-between-1-an");

        // AutoCAD 2021's path Measure count Expression refuses 0 and > 32767 with the zero-parameter message and truncates fractions (2.5 -> 2, 2.9 -> 2).
        private static string ValidatePathMeasureCountExpression(double value) =>
            value >= 1.0 && value <= MostItems ? null : CadTexts.Get("cmd.array.the-parameter-cannot-be-set-to");

        /// <summary>
        /// Asks an angle of a polar array, or with EXpression an expression in CCW degrees. When
        /// <paramref name="positiveOnly"/> is true (Angle between), typed angles whose CCW value (after ANGDIR) is zero
        /// or negative are refused with "Value must be positive and nonzero." (matching AutoCAD 2021, where typing 30 under
        /// ANGDIR 1 is refused and -30 places CCW), and zero or negative expressions with "The parameter cannot be set to 0
        /// or negative value.  Enter a positive number or expression."; otherwise (Fill angle), typed zero is refused with
        /// "The parameter cannot be set to 0.  Enter a non-zero number or expression.", an EXpression of zero keeps the
        /// current fill silently and returns to the option prompt, negative typed angles set clockwise (or CCW under ANGDIR 1),
        /// and negative Fill angle expressions are normalised modulo 360 into (0, 360] while remembering the entered expression.
        /// </summary>
        private static IEnumerable<CadPrompt> AskArrayAngle(
            CadCommandContext c,
            string message,
            double nowRad,
            Ref<double?> result,
            bool positiveOnly = false,
            double? expressionDefaultDeg = null,
            Ref<double?> expressionOut = null
        )
        {
            result.Value = null;
            double shownDeg = expressionDefaultDeg ?? (Math.Abs(nowRad) * 180.0 / Math.PI);
            string offered = Number(shownDeg);
            double angleTolRad = AngleEpsilon;
            double angleTolDeg = angleTolRad * 180.0 / Math.PI;

            while (true)
            {
                yield return CadPrompt.ForAngle(message, null, new[] { "EXpression" }, offered).Turning();

                if (c.Input.Is("EXpression"))
                {
                    var evaluated = new Ref<double?>();
                    Func<double, string> validate = positiveOnly
                        ? (Func<double, string>)(
                            v => v <= angleTolDeg ? CadTexts.Get("cmd.array.the-parameter-cannot-be-set-to-2") : null
                        )
                        : null;

                    foreach (CadPrompt prompt in AskArrayExpression(c, offered, validate, evaluated))
                    {
                        yield return prompt;
                    }

                    if (evaluated.Value.HasValue && (positiveOnly || Math.Abs(evaluated.Value.Value) > angleTolDeg))
                    {
                        double deg = evaluated.Value.Value;

                        if (expressionOut != null)
                        {
                            expressionOut.Value = deg;
                        }

                        // AutoCAD 2021 normalizes a negative Fill angle expression modulo 360 into (0, 360] (e.g. -90 -> 270 CCW, Between = 90 for 4 items).
                        if (!positiveOnly && deg < 0.0)
                        {
                            deg = ((deg % 360.0) + 360.0) % 360.0;

                            if (deg <= angleTolDeg)
                            {
                                deg = 360.0;
                            }
                        }

                        result.Value = deg * Math.PI / 180.0;
                    }

                    yield break;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    if (positiveOnly && c.Input.Number <= angleTolRad)
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                        continue;
                    }

                    if (!positiveOnly && Math.Abs(c.Input.Number) <= angleTolRad)
                    {
                        c.Write(CadTexts.Get("cmd.array.the-parameter-cannot-be-set-to"));
                        continue;
                    }

                    if (expressionOut != null)
                    {
                        expressionOut.Value = null;
                    }

                    result.Value = c.Input.Number;
                }

                yield break;
            }
        }

        /// <summary>
        /// Asks the incrementing elevation between rows of an array, matching AutoCAD 2021's <c>[Expresson]</c> prompt
        /// spelling in ARRAYRECT, ARRAYPOLAR, ARRAYPATH and ARRAYEDIT while accepting both <c>Expresson</c> and <c>Expression</c>.
        /// </summary>
        private static IEnumerable<CadPrompt> AskArrayElevation(
            CadCommandContext c,
            double now,
            Ref<double?> result,
            bool warnPlanar
        )
        {
            result.Value = null;
            string offered = Length(c, now);
            yield return CadPrompt
                .ForDistance(
                    CadTexts.Get("cmd.array.specify-the-incrementing-elevation-between-rows"),
                    null,
                    new[] { "Expresson" },
                    offered
                )
                .Hiding("Expression");

            if (c.Input.Is("Expresson") || c.Input.Is("Expression"))
            {
                foreach (CadPrompt prompt in AskArrayExpression(c, offered, null, result))
                {
                    yield return prompt;
                }
            }
            else if (c.Input.Kind == CadInputKind.Number)
            {
                result.Value = c.Input.Number;
            }

            if (warnPlanar && result.Value.HasValue && Math.Abs(result.Value.Value) > c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.array.levels-and-elevations-are-of-3d"));
            }
        }

        /// <summary>The box of the objects, those with none left out.</summary>
        private static GeoAabb3 Extents(CadCommandContext c, IReadOnlyList<string> handles)
        {
            GeoAabb3 box = GeoAabb3.Empty;

            foreach (string handle in handles)
            {
                try
                {
                    GeoAabb3 one = CadSolids.ExtentsOf(c.Document.FindEntity(handle));

                    if (!one.IsEmpty)
                    {
                        box = box.IsEmpty ? one : box.Union(one);
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is NotSupportedException)
                {
                    GeometryHelperLog.Debug("ARRAY: the box of " + handle + " is left out: " + exception.Message);
                }
            }

            return box;
        }
    }
}
