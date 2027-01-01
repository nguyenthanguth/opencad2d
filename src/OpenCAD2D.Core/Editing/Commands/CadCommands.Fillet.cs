using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// FILLET and CHAMFER as AutoCAD 2021 asks them: two objects picked by the parts to keep, an arc of the radius or a line at
    /// the distances between them, the objects trimmed or run on to it (Trim) or left (No trim); Polyline rounds or cuts every
    /// corner of a polyline, Multiple goes on until Enter, and Undo inside takes the last pick back. The radius and the
    /// distances are the drawing's FILLETRAD and CHAMFERA to CHAMFERD, TRIMMODE the session's.
    /// </summary>
    internal static partial class CadCommands
    {
        // What AutoCAD 2021 lists after "Expects a point or" at "Select 2D polyline" (FILLET's ends in a stray "]:", as it writes it);
        // the Last in it is taken, as at any prompt for one object: L picks the object made last.
        private const string PolylineWords = "Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/";

        private static IEnumerable<CadPrompt> Fillet(CadCommandContext c)
        {
            bool multiple = false;
            var marks = new List<CadGroupMark>();

            bool trim = c.Remembered("trimmode", 1.0) != 0.0;
            c.Write(
                CadTexts.Format(
                    "cmd.fillet.current-settings-mode-radius",
                    (trim ? "TRIM" : "NOTRIM"),
                    Length(c, c.Database.Filletrad)
                )
            );

            while (true)
            {
                yield return CadPrompt
                    .ForEntity(
                        CadTexts.Get("cmd.fillet.select-first-object"),
                        new[] { "Undo", "Polyline", "Radius", "Trim", "Multiple" }
                    )
                    .Expecting("Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/Undo/Polyline/Radius/Trim");

                if (c.Input.Is("Undo"))
                {
                    TakeBackModify(c, marks);
                    continue;
                }

                if (c.Input.Is("Radius"))
                {
                    foreach (CadPrompt prompt in AskRadius(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Trim"))
                {
                    foreach (CadPrompt prompt in AskTrim(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Multiple"))
                {
                    multiple = true;
                    continue;
                }

                if (c.Input.Is("Polyline"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForEntity(CadTexts.Get("cmd.fillet.select-2d-polyline"), new[] { "Radius" })
                            .Expecting(PolylineWords + "Radius]:");

                        if (c.Input.Is("Radius"))
                        {
                            foreach (CadPrompt prompt in AskRadius(c))
                            {
                                yield return prompt;
                            }

                            continue;
                        }

                        if (NoPolylinePicked(c))
                        {
                            continue;
                        }

                        break;
                    }

                    if (c.Input.Kind == CadInputKind.Selection)
                    {
                        Marked(c, marks, () =>
                            AllCorners(
                                c,
                                c.Input.Handles[0],
                                true,
                                c.Database.Filletrad,
                                0.0,
                                c.Remembered("trimmode", 1.0) != 0.0
                            )
                        );
                    }

                    if (multiple)
                    {
                        continue;
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                string first = c.Input.Handles[0];
                GeoPoint2 firstPick = c.Input.Point;
                bool firstPicked = c.Input.IsPickedAt;
                bool firstNamed = c.Input.IsNamed;

                if (!Cornerable(c, first, true))
                {
                    continue;
                }

                while (true)
                {
                    yield return CadPrompt
                        .ForEntity(CadTexts.Get("cmd.fillet.select-second-object-or-shift-select"), new[] { "Radius" })
                        .Expecting("Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/Radius")
                        .Previewing(
                            CadPreview
                                .Making(c, input => Cornered(c, input, true, (second, pick, preview) =>
                                    {
                                        double radius = input.Shift ? 0.0 : c.Database.Filletrad;
                                        GeoPoint2 from = firstPick;
                                        Unpicked(c, first, ref from, firstPicked, second, ref pick, true, radius);
                                        return Round(
                                            c,
                                            first,
                                            from,
                                            second,
                                            pick,
                                            radius,
                                            c.Remembered("trimmode", 1.0) != 0.0,
                                            preview
                                        );
                                    }))
                                .OfResult()
                        );

                    if (c.Input.Is("Radius"))
                    {
                        foreach (CadPrompt prompt in AskRadius(c))
                        {
                            yield return prompt;
                        }

                        continue;
                    }

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (!Cornerable(c, c.Input.Handles[0], true))
                    {
                        continue;
                    }

                    break;
                }

                string second = c.Input.Handles[0];
                GeoPoint2 secondPick = c.Input.Point;
                bool secondPicked = c.Input.IsPickedAt;

                double corner = c.Input.Shift ? 0.0 : c.Database.Filletrad;
                Unpicked(c, first, ref firstPick, firstPicked, second, ref secondPick, secondPicked, corner);

                if (!firstNamed || !c.Input.IsNamed || !LeftAsNamed(c, first, second))
                {
                    Marked(c, marks, () =>
                        Round(c, first, firstPick, second, secondPick, corner, c.Remembered("trimmode", 1.0) != 0.0)
                    );
                }

                if (!multiple)
                {
                    yield break;
                }
            }
        }

        private static IEnumerable<CadPrompt> Chamfer(CadCommandContext c)
        {
            bool multiple = false;
            var marks = new List<CadGroupMark>();

            bool trim = c.Remembered("trimmode", 1.0) != 0.0;
            bool byAngle = ChamferByAngle(c);
            string trimMode = trim ? "TRIM" : "NOTRIM";
            c.Write(
                byAngle
                    ? CadTexts.Format(
                        "cmd.fillet.current-chamfer-length-angle",
                        trimMode,
                        Length(c, c.Database.Chamferc),
                        Number(c.Database.Chamferd * 180.0 / Math.PI)
                    )
                    : CadTexts.Format(
                        "cmd.fillet.current-chamfer-distances",
                        trimMode,
                        Length(c, c.Database.Chamfera),
                        Length(c, c.Database.Chamferb)
                    )
            );

            while (true)
            {
                yield return CadPrompt
                    .ForEntity(
                        CadTexts.Get("cmd.common.select-first-line"),
                        new[] { "Undo", "Polyline", "Distance", "Angle", "Trim", "mEthod", "Multiple" }
                    )
                    .Expecting(
                        "Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/Undo/Polyline/Distance/Angle/Trim/mEthod"
                    );

                if (c.Input.Is("Undo"))
                {
                    TakeBackModify(c, marks);
                    continue;
                }

                if (c.Input.Is("Trim"))
                {
                    foreach (CadPrompt prompt in AskTrim(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Multiple"))
                {
                    multiple = true;
                    continue;
                }

                if (c.Input.Is("Distance") || c.Input.Is("Angle") || c.Input.Is("mEthod"))
                {
                    foreach (CadPrompt prompt in AskChamfer(c, c.Input.Text))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Polyline"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForEntity(
                                CadTexts.Get("cmd.fillet.select-2d-polyline"),
                                new[] { "Distance", "Angle", "Method" }
                            )
                            .Expecting(PolylineWords + "Distance/Angle");

                        if (c.Input.Is("Distance") || c.Input.Is("Angle") || c.Input.Is("Method"))
                        {
                            foreach (CadPrompt prompt in AskChamfer(c, c.Input.Text))
                            {
                                yield return prompt;
                            }

                            continue;
                        }

                        if (NoPolylinePicked(c))
                        {
                            continue;
                        }

                        break;
                    }

                    if (c.Input.Kind == CadInputKind.Selection)
                    {
                        ChamferDistances(c, out double pd1, out double pd2, out double pAngle);
                        Marked(c, marks, () =>
                            AllCorners(
                                c,
                                c.Input.Handles[0],
                                false,
                                pd1,
                                pd2,
                                c.Remembered("trimmode", 1.0) != 0.0,
                                pAngle
                            )
                        );
                    }

                    if (multiple)
                    {
                        continue;
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                string first = c.Input.Handles[0];
                GeoPoint2 firstPick = c.Input.Point;
                bool firstPicked = c.Input.IsPickedAt;
                bool firstNamed = c.Input.IsNamed;

                if (!Cornerable(c, first, false))
                {
                    continue;
                }

                while (true)
                {
                    yield return CadPrompt
                        .ForEntity(
                            CadTexts.Get("cmd.fillet.select-second-line-or-shift-select"),
                            new[] { "Distance", "Angle", "Method" }
                        )
                        .Expecting("Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/Distance/Angle/Method")
                        .Previewing(
                            CadPreview
                                .Making(c, input => Cornered(c, input, false, (second, pick, preview) =>
                                    {
                                        ChamferDistances(c, out double d1, out double d2, out double angle);
                                        if (input.Shift)
                                        {
                                            d1 = 0.0;
                                            d2 = 0.0;
                                            angle = double.NaN;
                                        }

                                        GeoPoint2 from = firstPick;
                                        Unpicked(c, first, ref from, firstPicked, second, ref pick, true, 0.0);

                                        return Cut(
                                            c,
                                            first,
                                            from,
                                            second,
                                            pick,
                                            d1,
                                            d2,
                                            angle,
                                            c.Remembered("trimmode", 1.0) != 0.0,
                                            preview
                                        );
                                    }))
                                .OfResult()
                        );

                    if (c.Input.Is("Distance") || c.Input.Is("Angle") || c.Input.Is("Method"))
                    {
                        foreach (CadPrompt prompt in AskChamfer(c, c.Input.Text))
                        {
                            yield return prompt;
                        }

                        continue;
                    }

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (!Cornerable(c, c.Input.Handles[0], false))
                    {
                        continue;
                    }

                    break;
                }

                string second = c.Input.Handles[0];
                GeoPoint2 secondPick = c.Input.Point;
                bool secondPicked = c.Input.IsPickedAt;
                ChamferDistances(c, out double d1, out double d2, out double angle);

                if (c.Input.Shift)
                {
                    d1 = 0.0;
                    d2 = 0.0;
                    angle = double.NaN;
                }

                Unpicked(c, first, ref firstPick, firstPicked, second, ref secondPick, secondPicked, 0.0);

                if (!firstNamed || !c.Input.IsNamed || !LeftAsNamed(c, first, second))
                {
                    Marked(c, marks, () =>
                        Cut(
                            c,
                            first,
                            firstPick,
                            second,
                            secondPick,
                            d1,
                            d2,
                            angle,
                            c.Remembered("trimmode", 1.0) != 0.0
                        )
                    );
                }

                if (!multiple)
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// What FILLET or CHAMFER would make of the object under the cursor taken as the second: the copies of the objects it
        /// trims and its arc or line, as AutoCAD 2021 previews them; null where the object cannot be taken or nothing is made.
        /// </summary>
        private static IEnumerable<DxfEntity> Cornered(
            CadCommandContext c,
            CadInput input,
            bool fillet,
            Func<string, GeoPoint2, List<DxfEntity>, bool> pick
        )
        {
            if (input.Kind != CadInputKind.Selection || !Cornerable(c, input.Handles[0], fillet))
            {
                return null;
            }

            var preview = new List<DxfEntity>();
            return pick(input.Handles[0], input.Point, preview) ? preview : null;
        }

        // Two light polylines a routine gives by their entity names, with points or without, AutoCAD 2021 leaves as they are,
        // and says nothing; picked at points it joins them.
        private static bool LeftAsNamed(CadCommandContext c, string first, string second) =>
            c.Document.FindEntity(first) is DxfPolyline a
            && c.Document.FindEntity(second) is DxfPolyline b
            && !ReferenceEquals(a, b);

        // An object given to FILLET or CHAMFER by its name alone (an entity name of (command), FeedSelection) has no pick point,
        // and its point here is (0, 0). Two lines that cross AutoCAD 2021 then joins as if each were picked at its middle, a tie
        // going to its end: lines from (95, 100) to (120, 100) and from (100, 95) to (100, 120) keep their longer parts. Parallel
        // lines and the other objects keep (0, 0), as AutoCAD's answers do, and the other objects take their middles only where
        // nothing is made from (0, 0). A line given with a polyline is taken at its middle too, the polyline from (0, 0).
        private static void Unpicked(
            CadCommandContext c,
            string first,
            ref GeoPoint2 firstPick,
            bool firstPicked,
            string second,
            ref GeoPoint2 secondPick,
            bool secondPicked,
            double radius
        )
        {
            if (
                (firstPicked && secondPicked)
                || !(c.Document.FindEntity(first) is DxfCurve a)
                || !(c.Document.FindEntity(second) is DxfCurve b)
            )
            {
                return;
            }

            if (IsPolyline2d(a) || IsPolyline2d(b))
            {
                firstPick = !firstPicked && a is DxfLine ? Middle(a) : firstPick;
                secondPick = !secondPicked && b is DxfLine ? Middle(b) : secondPick;
                return;
            }

            if (a is DxfLine lineA && b is DxfLine lineB)
            {
                GeoVector2 u = P2(lineA.EndPoint) - P2(lineA.StartPoint);
                GeoVector2 v = P2(lineB.EndPoint) - P2(lineB.StartPoint);

                if (Math.Abs(u.X * v.Y - u.Y * v.X) <= c.Session.Tolerance.EqualVector * u.Length * v.Length)
                {
                    return;
                }
            }
            else
            {
                Shape one = Shape.Of(a);
                Shape two = Shape.Of(b);

                if (
                    one == null
                    || two == null
                    || (
                        Tangent(
                            one,
                            firstPick,
                            two,
                            secondPick,
                            radius,
                            c.Session.Tolerance,
                            out _,
                            out var from,
                            out var to
                        )
                        && one.TrimTo(a, from, firstPick, c.Session.Tolerance) != null
                        && two.TrimTo(b, to, secondPick, c.Session.Tolerance) != null
                    )
                )
                {
                    return;
                }
            }

            // A hair past the middle, so that a corner at the very middle keeps the end, as AutoCAD's does.
            GeoPoint2 Middle(DxfCurve curve) =>
                P2(curve.GetPointAtDist(curve.GetDistanceAtParameter(curve.EndParam) * (0.5 + 1E-9)));

            firstPick = firstPicked ? firstPick : Middle(a);
            secondPick = secondPicked ? secondPick : Middle(b);
        }

        /// <summary>Runs one pick of FILLET or CHAMFER after a savepoint, which Undo goes back to where the pick made a change.</summary>
        private static void Marked(CadCommandContext c, List<CadGroupMark> marks, Func<bool> pick)
        {
            c.OpenUndoStep();
            CadGroupMark mark = c.Document.MarkGroup();

            if (pick())
            {
                marks.Add(mark);
            }
        }

        private static IEnumerable<CadPrompt> AskRadius(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.fillet.specify-fillet-radius"),
                    null,
                    null,
                    Length(c, c.Database.Filletrad)
                );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                // A radius below nought is refused and asked again, as AutoCAD 2021 asks it.
                if (c.Input.Number >= 0.0)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive"));
            }

            double radius = c.Input.Number;
            SetHeader(c, "$FILLETRAD", c.Database.Filletrad, radius, d => d.Filletrad = radius);
        }

        private static IEnumerable<CadPrompt> AskTrim(CadCommandContext c)
        {
            bool trim = c.Remembered("trimmode", 1.0) != 0.0;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.fillet.enter-trim-mode-option"),
                new[] { "Trim", "No trim" },
                trim ? "Trim" : "No trim"
            );

            if (c.Input.Kind == CadInputKind.Keyword)
            {
                c.Remember("trimmode", c.Input.Is("Trim") ? 1.0 : 0.0);
            }
        }

        /// <summary>Asks the chamfer's distances, its length and angle, or its method, and keeps them in the drawing's header.</summary>
        private static IEnumerable<CadPrompt> AskChamfer(CadCommandContext c, string option)
        {
            if (string.Equals(option, "Distance", StringComparison.Ordinal))
            {
                // A distance below nought is refused and asked again, as AutoCAD 2021 asks it.
                double first;

                while (true)
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.fillet.specify-first-chamfer-distance"),
                        null,
                        null,
                        Length(c, c.Database.Chamfera)
                    );
                    first = c.Input.Kind == CadInputKind.Number ? c.Input.Number : c.Database.Chamfera;

                    if (first >= 0.0)
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.value-positive"));
                }

                double second;

                while (true)
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.fillet.specify-second-chamfer-distance"),
                        null,
                        null,
                        Length(c, first)
                    );
                    second = c.Input.Kind == CadInputKind.Number ? c.Input.Number : first;

                    if (second >= 0.0)
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.value-positive"));
                }

                SetHeader(c, "$CHAMFERA", c.Database.Chamfera, first, d => d.Chamfera = first);
                SetHeader(c, "$CHAMFERB", c.Database.Chamferb, second, d => d.Chamferb = second);
                SetChamferMode(c, false);
            }
            else if (string.Equals(option, "Angle", StringComparison.Ordinal))
            {
                double length;

                while (true)
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.fillet.specify-chamfer-length-on-the-first"),
                        null,
                        null,
                        Length(c, c.Database.Chamferc)
                    );
                    length = c.Input.Kind == CadInputKind.Number ? c.Input.Number : c.Database.Chamferc;

                    if (length >= 0.0)
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.value-positive"));
                }

                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.fillet.specify-chamfer-angle-from-the-first"),
                        null,
                        null,
                        Number(c.Database.Chamferd * 180.0 / Math.PI)
                    )
                    .Turning();
                double angle = c.Input.Kind == CadInputKind.Number ? Turn(c.Input.Number) : c.Database.Chamferd;
                SetHeader(c, "$CHAMFERC", c.Database.Chamferc, length, d => d.Chamferc = length);
                c.Document.KeptReals.Writing(c.Document, () =>
                    SetHeader(c, "$CHAMFERD", c.Database.Chamferd, angle, d => d.Chamferd = angle)
                );
                SetChamferMode(c, true);
            }
            else
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.fillet.enter-trim-method"),
                    new[] { "Distance", "Angle" },
                    ChamferByAngle(c) ? "Angle" : "Distance"
                );

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    SetChamferMode(c, c.Input.Is("Angle"));
                }
            }
        }

        /// <summary>Reads CHAMMODE from the drawing header: 1 for Length/Angle, 0 for Distance.</summary>
        private static int ReadChamferMode(DxfDatabase database)
        {
            IReadOnlyList<DxfTypedValue> mode = database.GetHeader("$CHAMMODE");
            return mode != null && mode.Count > 0 && mode[0].Value != null && mode[0].Value.Trim() == "1" ? 1 : 0;
        }

        /// <summary>Writes CHAMMODE (0 or 1) to the drawing header.</summary>
        private static void WriteChamferMode(DxfDatabase database, int value) =>
            database.SetHeader("$CHAMMODE", new DxfTypedValue(70, value == 0 ? "0" : "1"));

        /// <summary>Whether CHAMFER cuts by a length and an angle (CHAMMODE 1) rather than two distances.</summary>
        private static bool ChamferByAngle(CadCommandContext c) => ReadChamferMode(c.Database) != 0;

        private static void SetChamferMode(CadCommandContext c, bool byAngle)
        {
            if (ChamferByAngle(c) == byAngle)
            {
                return;
            }

            int next = byAngle ? 1 : 0;
            string value = next == 0 ? "0" : "1";
            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$CHAMMODE", byAngle ? "0" : "1", value),
                },
                s => WriteChamferMode(s.Database, next)
            );
        }

        /// <summary>The chamfer's distances as the method says: two distances, or a length and an angle (NaN for none).</summary>
        private static void ChamferDistances(CadCommandContext c, out double first, out double second, out double angle)
        {
            if (ChamferByAngle(c))
            {
                first = c.Database.Chamferc;
                second = 0.0;
                angle = c.Database.Chamferd;
            }
            else
            {
                first = c.Database.Chamfera;
                second = c.Database.Chamferb;
                angle = double.NaN;
            }
        }

        /// <summary>Writes a variable of the header as one edit of the command, where it changes.</summary>
        private static void SetHeader(
            CadCommandContext c,
            string name,
            double before,
            double after,
            Action<DxfDatabase> set
        )
        {
            if (before.Equals(after))
            {
                return;
            }

            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, name, Values(before), Values(after)),
                },
                s => set(s.Database)
            );
        }

        /// <summary>
        /// Whether an object picked can be filleted (a line, an arc, a circle, a polyline of the plan) or chamfered (a line, a
        /// polyline), on a layer not locked and of no owner, saying why not as AutoCAD does.
        /// </summary>
        private static bool Cornerable(CadCommandContext c, string handle, bool fillet)
        {
            DxfEntity entity = c.Document.FindEntity(handle);

            if (entity is DxfHelix)
            {
                // AutoCAD 2021's words for a helix.
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.unable-to-fillet-curves")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-between-these-two-entities")
                );
                return false;
            }

            bool kind =
                entity is DxfLine
                || entity is DxfPolyline
                || entity is DxfPolyline2d
                || (fillet && (entity is DxfArc || entity is DxfCircle || entity is DxfSpline));

            if (!kind && !fillet && (entity is DxfArc || entity is DxfCircle))
            {
                // AutoCAD 2021's exact wording when picking an arc or circle in CHAMFER.
                c.Write(CadTexts.Get("cmd.fillet.chamfer-requires-2-lines-not-arc"));
                return false;
            }

            if (!kind && CadMlineEdit.IsMline(entity))
            {
                // AutoCAD 2021's own words for a multiline.
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.fillet-requires-2-lines-arcs-or")
                        : CadTexts.Get("cmd.fillet.chamfer-requires-2-lines")
                );
                return false;
            }

            if (!kind)
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-that-object")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-that-object")
                );
                return false;
            }

            if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                c.Write(CadTexts.Get("cmd.fillet.object-is-on-a-locked-layer"));
                return false;
            }

            if (!Flat(entity))
            {
                c.Write(CadTexts.Get("cmd.fillet.the-object-does-not-lie-in"));
                return false;
            }

            if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
            {
                c.Write(
                    fillet
                        ? CadTexts.Format("cmd.fillet.belongs-to-the-model-filleted", CadOwnerEditGate.Describe(entity))
                        : CadTexts.Format(
                            "cmd.fillet.belongs-to-the-model-chamfered",
                            CadOwnerEditGate.Describe(entity)
                        )
                );
                return false;
            }

            return true;
        }

        /// <summary>Whether an entity lies in the plan: a line level, an arc, a circle or a 2D/lightweight polyline whose normal is the plan's either way.</summary>
        private static bool Flat(DxfEntity entity)
        {
            double tolerance = Tolerance.Default.EqualVector;

            switch (entity)
            {
                case DxfLine line:
                    return Math.Abs(line.StartPoint.Z - line.EndPoint.Z) <= Tolerance.Default.EqualPoint;
                case DxfArc arc:
                    return Math.Abs(Math.Abs(arc.Normal.Z) - 1.0) <= tolerance;
                case DxfCircle circle:
                    return Math.Abs(Math.Abs(circle.Normal.Z) - 1.0) <= tolerance;
                case DxfPolyline polyline:
                    return Math.Abs(Math.Abs(polyline.Normal.Z) - 1.0) <= tolerance;
                case DxfPolyline2d heavy:
                    return Math.Abs(Math.Abs(heavy.Normal.Z) - 1.0) <= tolerance;
                case DxfSpline spline:
                    return IsFlatSpline(spline);
                default:
                    return false;
            }
        }

        /// <summary>Whether a spline has valid curve data and lies in a horizontal plane (constant Z within point tolerance).</summary>
        private static bool IsFlatSpline(DxfSpline spline)
        {
            try
            {
                double z = spline.StartPoint.Z;
                double eps = Tolerance.Default.EqualPoint;

                for (int i = 0; i < spline.NumControlPoints; i++)
                {
                    if (Math.Abs(spline.GetControlPointAt(i).Z - z) > eps)
                    {
                        return false;
                    }
                }

                for (int i = 0; i < spline.NumFitPoints; i++)
                {
                    if (Math.Abs(spline.GetFitPointAt(i).Z - z) > eps)
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>
        /// The heights two flat objects may differ by and still lie in one plane, as AutoCAD 2021's FILLET and CHAMFER allow it
        /// (measured in accoreconsole on lines 1000 long: a line at Z 0.000008 above the other is rounded with it, one at 0.00001 is
        /// refused).
        /// </summary>
        private const double SamePlaneHeight = 1E-5;

        /// <summary>
        /// Whether two objects of a FILLET or CHAMFER lie in two planes, not one, writing it as AutoCAD 2021 does: lines at
        /// different heights that cross in the plan ("Lines are non coplanar."; two parallel lines share a plane at any
        /// heights), a line and a polyline ("Line and polyline are non coplanar."), or any other two objects ("Two entities are
        /// non coplanar."). An arc, circle or spline with a polyline is left to the refusal that comes first for any heights,
        /// "Cannot fillet between these two entities." Heights come from <see cref="ConstantZOf"/>.
        /// </summary>
        private static bool NonCoplanar(CadCommandContext c, DxfEntity a, DxfEntity b)
        {
            bool polylineWithOther =
                (IsPolyline2d(a) && !(b is DxfLine || IsPolyline2d(b)))
                || (IsPolyline2d(b) && !(a is DxfLine || IsPolyline2d(a)));
            double? za = polylineWithOther ? null : ConstantZOf(a, null);
            double? zb = polylineWithOther ? null : ConstantZOf(b, null);

            if (!za.HasValue || !zb.HasValue || Math.Abs(za.Value - zb.Value) < SamePlaneHeight)
            {
                return false;
            }

            if (a is DxfLine lineA && b is DxfLine lineB)
            {
                GeoVector2 u = P2(lineA.EndPoint) - P2(lineA.StartPoint);
                GeoVector2 v = P2(lineB.EndPoint) - P2(lineB.StartPoint);

                if (Math.Abs(u.X * v.Y - u.Y * v.X) <= c.Session.Tolerance.EqualVector * u.Length * v.Length)
                {
                    return false;
                }

                c.Write(CadTexts.Get("cmd.fillet.lines-are-non-coplanar"));
                return true;
            }

            bool lineAndPolyline = (a is DxfLine && IsPolyline2d(b)) || (b is DxfLine && IsPolyline2d(a));
            c.Write(
                lineAndPolyline
                    ? CadTexts.Get("cmd.fillet.line-and-polyline-are-non-coplanar")
                    : CadTexts.Get("cmd.fillet.two-entities-are-non-coplanar")
            );
            return true;
        }

        /// <summary>One FILLET pick: the two objects rounded by an arc of the radius, or run to a corner where it is nought.</summary>
        private static bool Round(
            CadCommandContext c,
            string first,
            GeoPoint2 firstPick,
            string second,
            GeoPoint2 secondPick,
            double radius,
            bool trim,
            List<DxfEntity> preview = null
        )
        {
            DxfEntity a = c.Document.FindEntity(first);
            DxfEntity b = c.Document.FindEntity(second);

            if (NonCoplanar(c, a, b))
            {
                return false;
            }

            if (IsPolyline2d(a) || IsPolyline2d(b))
            {
                return PolylineCorner(
                    c,
                    first,
                    firstPick,
                    second,
                    secondPick,
                    true,
                    radius,
                    0.0,
                    0.0,
                    double.NaN,
                    trim,
                    preview
                );
            }

            if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.fillet.cannot-fillet-an-entity-with-itself"));
                return false;
            }

            if (a is DxfSpline || b is DxfSpline)
            {
                return FilletSpline(c, first, firstPick, second, secondPick, radius, trim, preview);
            }

            var ends = new List<Trimmed>();
            GeoPoint2 centre;
            GeoPoint2 from;
            GeoPoint2 to;

            if (a is DxfLine lineA && b is DxfLine lineB)
            {
                if (
                    !LineCorner(
                        c,
                        lineA,
                        firstPick,
                        lineB,
                        secondPick,
                        radius,
                        out GeoPoint2 corner,
                        out GeoVector2 u1,
                        out GeoVector2 u2,
                        out bool parallel
                    )
                )
                {
                    if (parallel)
                    {
                        return ParallelFillet(c, lineA, firstPick, lineB, trim, preview);
                    }

                    return false;
                }

                double half = Math.Acos(Math.Max(-1.0, Math.Min(1.0, u1.X * u2.X + u1.Y * u2.Y))) / 2.0;
                double along = radius > 0.0 ? radius / Math.Tan(half) : 0.0;
                from = corner + u1 * along;
                to = corner + u2 * along;

                if (!KeepsRoom(lineA, corner, u1, along, c) || !KeepsRoom(lineB, corner, u2, along, c))
                {
                    c.Write(CadTexts.Get("cmd.fillet.fillet-radius-is-too-large"));
                    return false;
                }

                ends.Add(Trimmed.Line(lineA, corner, u1, from));
                ends.Add(Trimmed.Line(lineB, corner, u2, to));
                GeoVector2 bisector = u1 + u2;
                centre = corner + bisector / bisector.Length * (radius / Math.Sin(half));
            }
            else
            {
                Shape one = Shape.Of(a);
                Shape two = Shape.Of(b);

                if (one == null || two == null)
                {
                    c.Write(CadTexts.Get("cmd.fillet.a-line-of-no-length-cannot"));
                    return false;
                }

                if (
                    !Tangent(one, firstPick, two, secondPick, radius, c.Session.Tolerance, out centre, out from, out to)
                )
                {
                    c.Write(
                        radius > 0.0
                            ? CadTexts.Get("cmd.fillet.fillet-radius-is-too-large")
                            : CadTexts.Get("cmd.fillet.the-objects-do-not-meet")
                    );
                    return false;
                }

                Trimmed endA = one.TrimTo(a, from, firstPick, c.Session.Tolerance);
                Trimmed endB = two.TrimTo(b, to, secondPick, c.Session.Tolerance);

                if (endA == null || endB == null)
                {
                    c.Write(CadTexts.Get("cmd.fillet.fillet-radius-is-too-large"));
                    return false;
                }

                foreach (Trimmed end in new[] { endA, endB })
                {
                    if (end != Trimmed.Whole)
                    {
                        ends.Add(end);
                    }
                }
            }

            DxfArc round = null;

            if (radius > c.Session.Tolerance.EqualPoint)
            {
                double start = Math.Atan2(from.Y - centre.Y, from.X - centre.X);
                double end = Math.Atan2(to.Y - centre.Y, to.X - centre.X);

                if (Turn(end - start) > Math.PI)
                {
                    double swap = start;
                    start = end;
                    end = swap;
                }

                if (Turn(end - start) <= AngleEpsilon)
                {
                    return false;
                }

                round = Current(
                    c,
                    new DxfArc(new GeoPoint3(centre.X, centre.Y, Height(a)), radius, Turn(start), Turn(end))
                );
                SameLayer(round, a, b);
            }
            else if (!trim)
            {
                return false;
            }

            return Write(c, trim ? ends : new List<Trimmed>(), round, preview, PlaceTaken(a, b));
        }

        /// <summary>One CHAMFER pick of two lines: a line cut across the corner at the distances, or the corner where both are nought.</summary>
        private static bool Cut(
            CadCommandContext c,
            string first,
            GeoPoint2 firstPick,
            string second,
            GeoPoint2 secondPick,
            double d1,
            double d2,
            double angle,
            bool trim,
            List<DxfEntity> preview = null
        )
        {
            DxfEntity a = c.Document.FindEntity(first);
            DxfEntity b = c.Document.FindEntity(second);

            if (NonCoplanar(c, a, b))
            {
                return false;
            }

            if (IsPolyline2d(a) || IsPolyline2d(b))
            {
                return PolylineCorner(
                    c,
                    first,
                    firstPick,
                    second,
                    secondPick,
                    false,
                    0.0,
                    d1,
                    d2,
                    angle,
                    trim,
                    preview
                );
            }

            if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.fillet.cannot-chamfer-an-entity-with-itself"));
                return false;
            }

            var lineA = (DxfLine)a;
            var lineB = (DxfLine)b;

            if (
                !LineCorner(
                    c,
                    lineA,
                    firstPick,
                    lineB,
                    secondPick,
                    0.0,
                    out GeoPoint2 corner,
                    out GeoVector2 u1,
                    out GeoVector2 u2,
                    out bool parallel
                )
            )
            {
                if (parallel)
                {
                    WriteParallelChamferError(c, lineA, lineB);
                }

                return false;
            }

            double along2 = d2;

            if (!double.IsNaN(angle))
            {
                // A length along the first line and an angle from it: the second distance by the law of sines.
                double between = Math.Acos(Math.Max(-1.0, Math.Min(1.0, u1.X * u2.X + u1.Y * u2.Y)));

                if (!TryChamferSecondDistance(d1, angle, between, out along2))
                {
                    c.Write(CadTexts.Get("cmd.fillet.invalid-chamfer-angle"));
                    return false;
                }
            }

            GeoPoint2 from = corner + u1 * d1;
            GeoPoint2 to = corner + u2 * along2;

            if (!KeepsRoom(lineA, corner, u1, d1, c) || !KeepsRoom(lineB, corner, u2, along2, c))
            {
                c.Write(CadTexts.Get("cmd.fillet.distance-is-too-large"));
                return false;
            }

            DxfLine cut = null;

            if ((to - from).Length > c.Session.Tolerance.EqualPoint)
            {
                cut = Current(
                    c,
                    new DxfLine(new GeoPoint3(from.X, from.Y, Height(a)), new GeoPoint3(to.X, to.Y, Height(a)))
                );
                SameLayer(cut, a, b);
            }
            else if (!trim)
            {
                return false;
            }

            var ends = new List<Trimmed>();

            if (trim)
            {
                ends.Add(Trimmed.Line(lineA, corner, u1, from));
                ends.Add(Trimmed.Line(lineB, corner, u2, to));
            }

            return Write(c, ends, cut, preview, PlaceTaken(a, b));
        }

        /// <summary>
        /// The corner of two lines that are not parallel and the way from it along each to the part picked: the side of the
        /// corner its pick lies on, or the far end where the pick is at the corner.
        /// </summary>
        private static bool LineCorner(
            CadCommandContext c,
            DxfLine a,
            GeoPoint2 pickA,
            DxfLine b,
            GeoPoint2 pickB,
            double radius,
            out GeoPoint2 corner,
            out GeoVector2 u1,
            out GeoVector2 u2,
            out bool parallel
        )
        {
            corner = default;
            u1 = default;
            u2 = default;
            GeoPoint2 a0 = P2(a.StartPoint),
                a1 = P2(a.EndPoint),
                b0 = P2(b.StartPoint),
                b1 = P2(b.EndPoint);
            GeoVector2 da = a1 - a0;
            GeoVector2 db = b1 - b0;

            if (da.Length <= c.Session.Tolerance.EqualPoint || db.Length <= c.Session.Tolerance.EqualPoint)
            {
                parallel = false;
                c.Write(CadTexts.Get("cmd.fillet.a-line-of-no-length-cannot"));
                return false;
            }

            da /= da.Length;
            db /= db.Length;
            double cross = da.X * db.Y - da.Y * db.X;
            parallel = Math.Abs(cross) <= c.Session.Tolerance.EqualVector;

            if (parallel)
            {
                return false;
            }

            GeoVector2 gap = b0 - a0;
            double t = (gap.X * db.Y - gap.Y * db.X) / cross;
            corner = a0 + da * t;
            u1 = Toward(corner, da, pickA, a0, a1);
            u2 = Toward(corner, db, pickB, b0, b1);
            return true;
        }

        /// <summary>The way from a corner along a line to the part of it picked.</summary>
        private static GeoVector2 Toward(
            GeoPoint2 corner,
            GeoVector2 along,
            GeoPoint2 pick,
            GeoPoint2 start,
            GeoPoint2 end
        )
        {
            double side = (pick - corner).X * along.X + (pick - corner).Y * along.Y;

            if (Math.Abs(side) <= 1E-12)
            {
                GeoPoint2 far = (start - corner).Length >= (end - corner).Length ? start : end;
                side = (far - corner).X * along.X + (far - corner).Y * along.Y;
            }

            return side >= 0.0 ? along : along * -1.0;
        }

        /// <summary>Whether the part of a line kept reaches past the point a distance from the corner, so something of it is left.</summary>
        private static bool KeepsRoom(DxfLine line, GeoPoint2 corner, GeoVector2 way, double along, CadCommandContext c)
        {
            double reach = Math.Max(Dot(P2(line.StartPoint) - corner, way), Dot(P2(line.EndPoint) - corner, way));
            return reach > along + c.Session.Tolerance.EqualPoint;
        }

        /// <summary>
        /// Two parallel lines joined by a half circle as AutoCAD joins them, whatever the radius: at the end of the first line
        /// nearer its pick, the second run on or cut back to stand across from it.
        /// </summary>
        private static bool ParallelFillet(
            CadCommandContext c,
            DxfLine a,
            GeoPoint2 pickA,
            DxfLine b,
            bool trim,
            List<DxfEntity> preview
        )
        {
            GeoPoint2 a0 = P2(a.StartPoint),
                a1 = P2(a.EndPoint),
                b0 = P2(b.StartPoint),
                b1 = P2(b.EndPoint);
            GeoVector2 da = (a1 - a0) / (a1 - a0).Length;
            GeoVector2 db = (b1 - b0) / (b1 - b0).Length;
            double width = Math.Abs((b0 - a0).X * da.Y - (b0 - a0).Y * da.X);

            if (width <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.fillet.collinear-lines-connot-be-filleted"));
                return false;
            }

            bool atEnd = (pickA - a1).Length < (pickA - a0).Length;
            GeoPoint2 end = atEnd ? a1 : a0;
            GeoVector2 outward = atEnd ? da : da * -1.0;
            GeoPoint2 across = b0 + db * Dot(end - b0, db);
            GeoPoint2 centre = new GeoPoint2((end.X + across.X) / 2.0, (end.Y + across.Y) / 2.0);
            double start = Math.Atan2(end.Y - centre.Y, end.X - centre.X);
            double finish = Math.Atan2(across.Y - centre.Y, across.X - centre.X);
            double middle = Math.Atan2(outward.Y, outward.X);

            if (Turn(middle - start) > Turn(finish - start))
            {
                double swap = start;
                start = finish;
                finish = swap;
            }

            DxfArc round = Current(
                c,
                new DxfArc(new GeoPoint3(centre.X, centre.Y, a.StartPoint.Z), width / 2.0, Turn(start), Turn(finish))
            );
            SameLayer(round, a, b);
            var ends = new List<Trimmed>();

            if (trim)
            {
                bool moveStart = Dot(b0 - end, outward) > Dot(b1 - end, outward);
                ends.Add(new Trimmed(b.Handle, moveStart, across));
            }

            return Write(c, ends, round, preview, b);
        }

        /// <summary>
        /// The circle of a radius touching two shapes (a line, an arc's or a circle's circle) nearest the picks: of the centres
        /// where the shapes moved the radius either way cross, the one whose points of touching lie nearest the picks; at a
        /// radius of nought, the crossing of the shapes nearest them. With <paramref name="forCircle"/>, as CIRCLE Ttr takes it,
        /// the circle may also enclose a circle or arc it touches, its centre the radius less that of the shape from the shape's
        /// (the circle of 30 round two circles of 10 about (0, 0) and (30, 0)), and the nearest is the one whose points of
        /// touching lie the least squared distance from the picks in all, as AutoCAD 2021 takes it; FILLET takes the arcs that lie
        /// outside or inside the shapes, nearest by the sum of the distances.
        /// </summary>
        private static bool Tangent(
            Shape one,
            GeoPoint2 pickOne,
            Shape two,
            GeoPoint2 pickTwo,
            double radius,
            Tolerance tolerance,
            out GeoPoint2 centre,
            out GeoPoint2 from,
            out GeoPoint2 to,
            bool forCircle = false
        )
        {
            centre = default;
            from = default;
            to = default;
            double best = double.PositiveInfinity;
            bool found = false;
            double[] sides = radius > tolerance.EqualPoint ? new[] { radius, -radius } : new[] { 0.0 };

            foreach (double s1 in sides)
            {
                foreach (double s2 in sides)
                {
                    Shape moved1 = one.Moved(s1, tolerance, forCircle);
                    Shape moved2 = two.Moved(s2, tolerance, forCircle);

                    if (moved1 == null || moved2 == null)
                    {
                        continue;
                    }

                    foreach (GeoPoint2 at in moved1.Crossings(moved2, tolerance))
                    {
                        if (
                            !one.TryFoot(at, tolerance, out GeoPoint2 f1, forCircle ? radius : 0.0)
                            || !two.TryFoot(at, tolerance, out GeoPoint2 f2, forCircle ? radius : 0.0)
                        )
                        {
                            continue;
                        }

                        if (radius > tolerance.EqualPoint && (f1 - f2).Length <= tolerance.EqualPoint)
                        {
                            continue;
                        }

                        double score = forCircle
                            ? (f1 - pickOne).LengthSquared + (f2 - pickTwo).LengthSquared
                            : (f1 - pickOne).Length + (f2 - pickTwo).Length;
                        double slack = forCircle ? TouchScoreSlack : 1E-12;

                        if (
                            score < best - slack
                            || (
                                Math.Abs(score - best) <= slack
                                && (at.X < centre.X || (at.X == centre.X && at.Y < centre.Y))
                            )
                        )
                        {
                            best = score;
                            centre = at;
                            from = f1;
                            to = f2;
                            found = true;
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// The object whose place in the draw order the new arc or line takes, as AutoCAD 2021 gives it: the one picked
        /// second, or a full circle where one is, the first picked of two.
        /// </summary>
        private static DxfEntity PlaceTaken(DxfEntity first, DxfEntity second) => first is DxfCircle ? first : second;

        /// <summary>Appends a new arc or line just above the object whose place it takes, where DRAWORDERCTL has it so.</summary>
        private static void TakePlace(
            CadCommandContext c,
            CadEditScope s,
            CadSpace space,
            DxfEntity takes,
            DxfEntity added
        )
        {
            s.Append(space, added);

            if (takes != null)
            {
                var places = new CadDrawPlaces(space, CadDrawPlaces.Inherits(c.Session), once: true);
                places.Above(s.Document.FindEntity(takes.Handle), new[] { added });
                places.Finish(s);
            }
        }

        /// <summary>
        /// Writes the trims and the new arc or line as one edit; gives whether it was made. Given a list to preview into, it adds
        /// the copies of the objects trimmed and the arc or line to it instead, and writes nothing.
        /// </summary>
        private static bool Write(
            CadCommandContext c,
            List<Trimmed> ends,
            DxfEntity added,
            List<DxfEntity> preview,
            DxfEntity takes = null
        )
        {
            var planned = new List<CadEditRecord>();

            foreach (Trimmed end in ends)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, end.Handle, c.Command.Name));
            }

            if (planned.Count == 0 && added == null)
            {
                return false;
            }

            if (preview != null)
            {
                foreach (Trimmed end in ends)
                {
                    var copy = (DxfEntity)c.Document.FindEntity(end.Handle).Clone();
                    end.Apply(copy);
                    preview.Add(copy);
                }

                if (added != null)
                {
                    preview.Add(added);
                }

                return true;
            }

            CadEditResult result = c.Apply(planned, s =>
            {
                CadSpace space = null;

                foreach (Trimmed end in ends)
                {
                    end.Apply(s.Document.FindEntity(end.Handle));
                    space = space ?? s.Document.FindSpace(end.Handle);
                }

                if (added != null)
                {
                    TakePlace(c, s, space ?? s.Document.WorkingSpace, takes, added);
                }
            });

            return result.Succeeded;
        }

        /// <summary>Puts a new arc or line on the layer of the two objects where they share one, as AutoCAD does; else it keeps the current layer.</summary>
        private static void SameLayer(DxfEntity made, DxfEntity a, DxfEntity b)
        {
            if (string.Equals(a.Layer, b.Layer, StringComparison.OrdinalIgnoreCase))
            {
                made.Layer = a.Layer;
            }
        }

        private static double Height(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine line:
                    return line.StartPoint.Z;
                case DxfArc arc:
                    return arc.Center.Z;
                case DxfCircle circle:
                    return circle.Center.Z;
                default:
                    return 0.0;
            }
        }

        private static double Dot(GeoVector2 a, GeoVector2 b) => a.X * b.X + a.Y * b.Y;

        /// <summary>An angle turned into [0, 2 pi).</summary>
        private static double Turn(double angle)
        {
            double turned = angle % (2.0 * Math.PI);
            return turned < 0.0 ? turned + 2.0 * Math.PI : turned;
        }

        private static bool IsValidChamferAngle(double angle) =>
            !double.IsNaN(angle) && !double.IsInfinity(angle) && angle >= -1E-12 && angle < Math.PI - 1E-12;

        private static bool TryChamferSecondDistance(double d1, double angle, double between, out double along2)
        {
            along2 = 0.0;

            if (!IsValidChamferAngle(angle))
            {
                return false;
            }

            if (angle <= 1E-12)
            {
                return true;
            }

            double sum = between + angle;
            double sine = Math.Sin(sum);

            if (sum >= Math.PI - 1E-12 || !(sine > 1E-12))
            {
                return false;
            }

            along2 = d1 * Math.Sin(angle) / sine;
            return true;
        }

        /// <summary>Writes AutoCAD 2021's exact message when CHAMFER encounters collinear or parallel lines.</summary>
        private static void WriteParallelChamferError(CadCommandContext c, DxfLine a, DxfLine b)
        {
            GeoPoint2 a0 = P2(a.StartPoint),
                a1 = P2(a.EndPoint),
                b0 = P2(b.StartPoint);
            GeoVector2 da = a1 - a0;
            double len = da.Length;

            if (len > c.Session.Tolerance.EqualPoint)
            {
                da /= len;
                double width = Math.Abs((b0 - a0).X * da.Y - (b0 - a0).Y * da.X);

                if (width <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.fillet.collinear-lines-connot-be-chamfered"));
                    return;
                }
            }

            c.Write(CadTexts.Get("cmd.fillet.lines-are-parallel"));
            c.Write(CadTexts.Get("cmd.common.invalid-mark"));
        }

        /// <summary>Whether an entity is a 2D lightweight or heavy polyline.</summary>
        private static bool IsPolyline2d(DxfEntity entity) => entity is DxfPolyline || entity is DxfPolyline2d;

        /// <summary>Whether an entity is a curve-fit or spline-fit old-style 2D polyline.</summary>
        private static bool IsFittedHeavyPolyline(DxfEntity entity) =>
            entity is DxfPolyline2d heavy && heavy.PolyType != DxfPoly2dType.SimplePoly;

        /// <summary>Whether an entity is a quadratic or cubic spline-fit old-style 2D polyline.</summary>
        private static bool IsSplineFitHeavyPolyline(DxfEntity entity) =>
            entity is DxfPolyline2d heavy
            && (heavy.PolyType == DxfPoly2dType.QuadSplinePoly || heavy.PolyType == DxfPoly2dType.CubicSplinePoly);

        /// <summary>
        /// Converts a <see cref="DxfPolyline"/> (by cloning) or a <see cref="DxfPolyline2d"/> (directly for simple/curve-fit
        /// polylines, or by copying the non-control drawn vertices 1-to-1 for spline-fit polylines) into an isolated working
        /// <see cref="DxfPolyline"/>.
        /// </summary>
        private static bool TryAsLightweight(DxfEntity entity, out DxfPolyline light)
        {
            if (entity is DxfPolyline lw)
            {
                light = (DxfPolyline)lw.Clone();
                return light.NumberOfVertices >= 2;
            }

            if (entity is DxfPolyline2d heavy)
            {
                if (IsSplineFitHeavyPolyline(heavy))
                {
                    var drawn = new DxfPolyline
                    {
                        Normal = heavy.Normal,
                        Elevation = heavy.Elevation,
                        Thickness = heavy.Thickness,
                        Closed = heavy.Closed,
                        Plinegen = heavy.LinetypeGenerationOn,
                    };
                    drawn.SetPropertiesFrom(heavy);
                    int idx = 0;

                    foreach (DxfVertex2d vertex in heavy)
                    {
                        if (vertex.VertexType == DxfVertex2dType.SplineControlVertex)
                        {
                            continue;
                        }

                        GeoPoint3 pos = vertex.Position;
                        drawn.AddVertexAt(
                            idx++,
                            new GeoPoint2(pos.X, pos.Y),
                            vertex.Bulge,
                            vertex.StartWidth,
                            vertex.EndWidth
                        );
                    }

                    light = drawn;
                    return light.NumberOfVertices >= 2;
                }

                var converted = new DxfPolyline();

                try
                {
                    converted.ConvertFrom(heavy, false);
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    light = null;
                    return false;
                }

                light = converted;
                return light.NumberOfVertices >= 2;
            }

            light = null;
            return false;
        }

        /// <summary>Returns the updated polyline as a heavy <see cref="DxfPolyline2d"/> when requested, else lightweight.</summary>
        private static DxfEntity ToPolylineKind(DxfPolyline updated, bool asHeavy) =>
            asHeavy ? (DxfEntity)updated.ConvertTo(false) : updated;

        /// <summary>
        /// Rebuilds the target polyline entity for the given corners: updates a spline-fit <see cref="DxfPolyline2d"/> in
        /// place so group 70 (<c>f70=4</c>) and <c>f16</c> control frame vertices stay intact, and converts simple polylines
        /// back to their original heavy/lightweight kind.
        /// </summary>
        private static DxfEntity RebuildTargetPolyline(
            DxfEntity original,
            DxfPolyline working,
            IReadOnlyList<PolyCorner> corners,
            bool fillet
        )
        {
            if (original is DxfPolyline2d splineHeavy && IsSplineFitHeavyPolyline(splineHeavy))
            {
                return RebuildSplineHeavyPolyline(splineHeavy, working, corners, fillet);
            }

            DxfPolyline rebuilt = RebuildPolyline(working, corners, fillet);
            return ToPolylineKind(rebuilt, original is DxfPolyline2d);
        }

        /// <summary>
        /// FILLET or CHAMFER where at least one picked object is a 2D polyline (lightweight or heavy): handles two segments
        /// of the same polyline (adjacent straight/arc or non-adjacent straight) and a polyline paired with a line or a
        /// second polyline (joining them into one polyline on Trim, or adding a separate arc/line on No trim).
        /// </summary>
        private static bool PolylineCorner(
            CadCommandContext c,
            string first,
            GeoPoint2 firstPick,
            string second,
            GeoPoint2 secondPick,
            bool fillet,
            double radius,
            double d1,
            double d2,
            double angle,
            bool trim,
            List<DxfEntity> preview
        )
        {
            if (!string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            {
                return PolylinePair(
                    c,
                    first,
                    firstPick,
                    second,
                    secondPick,
                    fillet,
                    radius,
                    d1,
                    d2,
                    angle,
                    trim,
                    preview
                );
            }

            DxfEntity entity = c.Document.FindEntity(first);

            if (entity is DxfPolyline2d fitHeavy && fitHeavy.PolyType == DxfPoly2dType.FitCurvePoly)
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-polyline-arc-segments")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-polyline-arc-segments")
                );
                return false;
            }

            if (!TryAsLightweight(entity, out DxfPolyline polyline))
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-that-object")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-that-object")
                );
                return false;
            }

            int count = polyline.NumberOfVertices;
            bool closed = polyline.Closed;
            int segments = closed ? count : count - 1;
            int i = SegmentAt(polyline, firstPick, segments);
            int j = SegmentAt(polyline, secondPick, segments);

            if (i == j)
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-an-entity-with-itself")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-an-entity-with-itself")
                );
                return false;
            }

            int vertex = -1;
            bool reversed = false;

            if (j == (i + 1) % count && (closed || j > i))
            {
                vertex = j;
            }
            else if (i == (j + 1) % count && (closed || i > j))
            {
                vertex = i;
                reversed = true;
            }

            if (vertex < 0)
            {
                return SamePolylineNonAdjacent(
                    c,
                    first,
                    entity,
                    polyline,
                    i,
                    firstPick,
                    j,
                    secondPick,
                    fillet,
                    radius,
                    d1,
                    d2,
                    angle,
                    trim,
                    preview
                );
            }

            if (
                !Corner(
                    polyline,
                    vertex,
                    fillet,
                    radius,
                    d1,
                    d2,
                    angle,
                    reversed,
                    c.Session.Tolerance,
                    out PolyCorner corner
                ) || corner.Straight
            )
            {
                // AutoCAD 2021's words: two straight segments that run on along one line, or double back, are parallel; a
                // line and an arc segment it does not fillet.
                if (SegmentsParallel(polyline, i, j))
                {
                    return NoCorner(c, CadTexts.Get("cmd.fillet.lines-are-parallel"));
                }

                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities")
                        : CadTexts.Get("cmd.fillet.only-two-straight-segments-of-a")
                );
                return false;
            }

            if (corner.InvalidAngle)
            {
                c.Write(CadTexts.Get("cmd.fillet.invalid-chamfer-angle"));
                return false;
            }

            if (
                corner.Along1 > corner.Length1 + c.Session.Tolerance.EqualPoint
                || corner.Along2 > corner.Length2 + c.Session.Tolerance.EqualPoint
            )
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.fillet-radius-is-too-large")
                        : CadTexts.Get("cmd.fillet.distance-is-too-large")
                );
                return false;
            }

            if (corner.Along1 <= c.Session.Tolerance.EqualPoint && corner.Along2 <= c.Session.Tolerance.EqualPoint)
            {
                return false;
            }

            string handle = first;

            if (!trim)
            {
                DxfEntity apart = fillet ? (DxfEntity)corner.ArcInWorld(polyline) : corner.LineInWorld(polyline);
                apart = Current(c, apart);
                apart.Layer = polyline.Layer;
                return Write(c, new List<Trimmed>(), apart, preview, c.Document.FindEntity(second));
            }

            DxfEntity updated = RebuildTargetPolyline(entity, polyline, new[] { corner }, fillet);

            if (preview != null)
            {
                preview.Add(updated);
                return true;
            }

            CadEditResult result = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, c.Command.Name) },
                s => s.Document.FindEntity(handle).HandOverTo(updated, true, true)
            );

            return result.Succeeded;
        }

        // Writes why two segments make no corner, "*Invalid*" after it as AutoCAD 2021 does.
        private static bool NoCorner(CadCommandContext c, string why)
        {
            c.Write(why);
            c.Write(CadTexts.Get("cmd.common.invalid-mark"));
            return false;
        }

        // Whether two segments of a polyline are straight and lie along parallel lines.
        private static bool SegmentsParallel(DxfPolyline polyline, int one, int other)
        {
            if (polyline.GetBulgeAt(one) != 0.0 || polyline.GetBulgeAt(other) != 0.0)
            {
                return false;
            }

            int count = polyline.NumberOfVertices;
            GeoVector2 a = polyline.GetPoint2dAt((one + 1) % count) - polyline.GetPoint2dAt(one);
            GeoVector2 b = polyline.GetPoint2dAt((other + 1) % count) - polyline.GetPoint2dAt(other);
            return a.Length > 0.0
                && b.Length > 0.0
                && Math.Abs(a.X * b.Y - a.Y * b.X) <= Tolerance.Default.EqualVector * a.Length * b.Length;
        }

        /// <summary>
        /// FILLET or CHAMFER between two straight segments of the same polyline with one segment between them, as AutoCAD 2021
        /// takes them: the segment between, a line or an arc, goes, and the two are joined by the fillet arc or chamfer line.
        /// With more between, an open polyline says "Lines diverge" and a closed one "Lines belonging to polylines must be
        /// consecutive or separated by one segment". In a closed polyline of four the side goes that the two lines meet
        /// beyond: of the sides of (0, 0), (100, 0), (90, 80), (10, 120) along the bottom and the top, the right one, and the
        /// corner is at (250, 0).
        /// </summary>
        private static bool SamePolylineNonAdjacent(
            CadCommandContext c,
            string handle,
            DxfEntity original,
            DxfPolyline polyline,
            int segFirst,
            GeoPoint2 firstPick,
            int segSecond,
            GeoPoint2 secondPick,
            bool fillet,
            double radius,
            double d1,
            double d2,
            double angle,
            bool trim,
            List<DxfEntity> preview
        )
        {
            if (
                IsFittedHeavyPolyline(original)
                || polyline.GetBulgeAt(segFirst) != 0.0
                || polyline.GetBulgeAt(segSecond) != 0.0
            )
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-between-these-two-entities")
                );
                return false;
            }

            int count = polyline.NumberOfVertices;
            bool closed = polyline.Closed;
            bool forward = closed ? (segSecond - segFirst + count) % count == 2 : segSecond - segFirst == 2;
            bool backward = closed ? (segFirst - segSecond + count) % count == 2 : segFirst - segSecond == 2;

            // The first and last segments of an open polyline, however many lie between.
            bool ends = !closed && Math.Min(segFirst, segSecond) == 0 && Math.Max(segFirst, segSecond) == count - 2;

            if (!forward && !backward && !ends)
            {
                return NoCorner(
                    c,
                    closed
                        ? CadTexts.Get("cmd.fillet.lines-belonging-to-polylines-must-be")
                        : CadTexts.Get("cmd.fillet.lines-diverge")
                );
            }

            if (SegmentsParallel(polyline, segFirst, segSecond))
            {
                return NoCorner(c, CadTexts.Get("cmd.fillet.lines-are-parallel"));
            }

            DxfLine lineFirst = SegmentLineWorld(polyline, segFirst);
            DxfLine lineSecond = SegmentLineWorld(polyline, segSecond);

            if (
                !ComputeStraightPair(
                    c,
                    lineFirst,
                    firstPick,
                    lineSecond,
                    secondPick,
                    fillet,
                    radius,
                    d1,
                    d2,
                    angle,
                    out GeoPoint2 corner,
                    out GeoVector2 u1,
                    out GeoVector2 u2,
                    out GeoPoint2 from,
                    out GeoPoint2 to,
                    out GeoPoint2 centre,
                    out double arcRadius,
                    out bool isParallel
                )
            )
            {
                return false;
            }

            if (isParallel)
            {
                return NoCorner(c, CadTexts.Get("cmd.fillet.lines-are-parallel"));
            }

            // The segment between goes on the side that runs from the one segment, past its end, round to the other's
            // start, the corner beyond that side: u1 and u2 run from the corner to the parts picked and kept.
            bool Beyond(GeoVector2 from1, GeoVector2 to2, int one, int other) =>
                Along(from1, one) < 0.0 && Along(to2, other) > 0.0;

            double Along(GeoVector2 way, int segment)
            {
                GeoVector2 world =
                    World(polyline, polyline.GetPoint2dAt((segment + 1) % count))
                    - World(polyline, polyline.GetPoint2dAt(segment));
                return way.X * world.X + way.Y * world.Y;
            }

            // The corner beyond both free ends, the kept parts running from it into the polyline: the corner closes it.
            bool closes =
                ends && Along(segFirst == 0 ? u1 : u2, 0) > 0.0 && Along(segFirst == 0 ? u2 : u1, count - 2) < 0.0;
            bool firstLow = closes ? segSecond == 0 : forward && Beyond(u1, u2, segFirst, segSecond);
            bool secondLow = closes ? segFirst == 0 : !firstLow && backward && Beyond(u2, u1, segSecond, segFirst);

            if (!firstLow && !secondLow)
            {
                return NoCorner(c, CadTexts.Get("cmd.fillet.lines-diverge"));
            }

            if (!trim)
            {
                DxfEntity apart = MakeConnectorEntity(c, original, original, fillet, from, to, centre, arcRadius);

                if (apart == null)
                {
                    return false;
                }

                return Write(c, new List<Trimmed>(), apart, preview, original);
            }

            // Low runs into the segment that goes, high out of it; round a closed polyline high may come first.
            int low = firstLow ? segFirst : segSecond;
            int high = firstLow ? segSecond : segFirst;
            GeoPoint2 lowPt = Local(polyline, firstLow ? from : to);
            GeoPoint2 highPt = Local(polyline, firstLow ? to : from);
            GeoPoint2 lowPrev = polyline.GetPoint2dAt(low);
            GeoPoint2 highNext = polyline.GetPoint2dAt((high + 1) % count);
            double bulge = 0.0;

            if (fillet && arcRadius > c.Session.Tolerance.EqualPoint)
            {
                bulge = ArcBulge(Local(polyline, centre), lowPt, highPt, lowPrev, highNext);
            }

            bool met = (highPt - lowPt).Length <= c.Session.Tolerance.EqualPoint;
            var rebuilt = CloneEmptyPolyline(polyline, closed || closes);
            int idx = 0;

            // The vertices in their order: the two ends of the segment that goes give way to the two points of touching. A
            // polyline the corner closes loses no segment: its two free ends give way to them.
            for (int k = 0; k < count; k++)
            {
                if (k == (closes ? count - 1 : (low + 1) % count))
                {
                    if (!met)
                    {
                        rebuilt.AddVertexAt(
                            idx++,
                            lowPt,
                            bulge,
                            polyline.GetStartWidthAt(low),
                            polyline.GetEndWidthAt(low)
                        );
                    }
                }
                else if (k == high)
                {
                    rebuilt.AddVertexAt(
                        idx++,
                        met ? lowPt : highPt,
                        polyline.GetBulgeAt(high),
                        polyline.GetStartWidthAt(high),
                        polyline.GetEndWidthAt(high)
                    );
                }
                else
                {
                    rebuilt.AddVertexAt(
                        idx++,
                        polyline.GetPoint2dAt(k),
                        polyline.GetBulgeAt(k),
                        polyline.GetStartWidthAt(k),
                        polyline.GetEndWidthAt(k)
                    );
                }
            }

            DxfEntity updated = ToPolylineKind(rebuilt, original is DxfPolyline2d);

            if (preview != null)
            {
                preview.Add(updated);
                return true;
            }

            return c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, c.Command.Name) }, s =>
                s.Document.FindEntity(handle).HandOverTo(updated, true, true)
            ).Succeeded;
        }

        /// <summary>
        /// FILLET or CHAMFER between two distinct entities where at least one is a 2D polyline (lightweight or heavy):
        /// supports polyline+line, line+polyline, and polyline+polyline, joining into the surviving polyline on Trim or
        /// emitting a standalone arc/line on No trim.
        /// </summary>
        private static bool PolylinePair(
            CadCommandContext c,
            string first,
            GeoPoint2 firstPick,
            string second,
            GeoPoint2 secondPick,
            bool fillet,
            double radius,
            double d1,
            double d2,
            double angle,
            bool trim,
            List<DxfEntity> preview
        )
        {
            DxfEntity a = c.Document.FindEntity(first);
            DxfEntity b = c.Document.FindEntity(second);
            bool aIsPoly = IsPolyline2d(a);
            bool bIsPoly = IsPolyline2d(b);

            if (!(aIsPoly || a is DxfLine) || !(bIsPoly || b is DxfLine))
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities")
                        : CadTexts.Get("cmd.fillet.cannot-chamfer-between-these-two-entities")
                );
                return false;
            }

            if (IsFittedHeavyPolyline(a) || IsFittedHeavyPolyline(b))
            {
                if (a is DxfLine || b is DxfLine)
                {
                    c.Write(
                        fillet
                            ? CadTexts.Get("cmd.fillet.cannot-fillet-a-line-with-a")
                            : CadTexts.Get("cmd.fillet.cannot-chamfer-a-line-with-a")
                    );
                }
                else
                {
                    c.Write(
                        fillet
                            ? CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities")
                            : CadTexts.Get("cmd.fillet.cannot-chamfer-between-these-two-entities")
                    );
                }

                return false;
            }

            DxfPolyline polyA = null;
            DxfPolyline polyB = null;
            int segA = -1;
            int segB = -1;
            DxfLine lineA;
            DxfLine lineB;

            if (aIsPoly)
            {
                if (!TryAsLightweight(a, out polyA))
                {
                    c.Write(
                        fillet
                            ? CadTexts.Get("cmd.fillet.cannot-fillet-that-object")
                            : CadTexts.Get("cmd.fillet.cannot-chamfer-that-object")
                    );
                    return false;
                }

                segA = SegmentAt(polyA, firstPick, polyA.Closed ? polyA.NumberOfVertices : polyA.NumberOfVertices - 1);

                if (polyA.GetBulgeAt(segA) != 0.0)
                {
                    c.Write(
                        fillet
                            ? CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities")
                            : CadTexts.Get("cmd.fillet.chamfer-requires-2-lines-not-arc")
                    );
                    return false;
                }

                lineA = SegmentLineWorld(polyA, segA);
            }
            else
            {
                lineA = (DxfLine)a;
            }

            if (bIsPoly)
            {
                if (!TryAsLightweight(b, out polyB))
                {
                    c.Write(
                        fillet
                            ? CadTexts.Get("cmd.fillet.cannot-fillet-that-object")
                            : CadTexts.Get("cmd.fillet.cannot-chamfer-that-object")
                    );
                    return false;
                }

                segB = SegmentAt(polyB, secondPick, polyB.Closed ? polyB.NumberOfVertices : polyB.NumberOfVertices - 1);

                if (polyB.GetBulgeAt(segB) != 0.0)
                {
                    c.Write(
                        fillet
                            ? CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities")
                            : CadTexts.Get("cmd.fillet.chamfer-requires-2-lines-not-arc")
                    );
                    return false;
                }

                lineB = SegmentLineWorld(polyB, segB);
            }
            else
            {
                lineB = (DxfLine)b;
            }

            if (
                !ComputeStraightPair(
                    c,
                    lineA,
                    firstPick,
                    lineB,
                    secondPick,
                    fillet,
                    radius,
                    d1,
                    d2,
                    angle,
                    out GeoPoint2 corner,
                    out GeoVector2 u1,
                    out GeoVector2 u2,
                    out GeoPoint2 from,
                    out GeoPoint2 to,
                    out GeoPoint2 centre,
                    out double arcRadius,
                    out bool isParallel
                )
            )
            {
                return false;
            }

            if (!trim)
            {
                DxfEntity apart = MakeConnectorEntity(c, a, b, fillet, from, to, centre, arcRadius);

                if (apart == null)
                {
                    return false;
                }

                return Write(c, new List<Trimmed>(), apart, preview, c.Document.FindEntity(second));
            }

            // AutoCAD 2021 keeps the first picked polyline (or the second when a LINE was picked first).
            bool keepFirst = aIsPoly;
            string keepHandle = keepFirst ? first : second;
            string eraseHandle = keepFirst ? second : first;
            DxfEntity keeperEntity = keepFirst ? a : b;
            DxfPolyline template = keepFirst ? polyA : polyB;
            bool asHeavy = keeperEntity is DxfPolyline2d;

            List<PolyVert> chainA = BuildTrimmedChain(
                aIsPoly ? null : lineA,
                polyA,
                segA,
                corner,
                u1,
                from,
                endsAtTrim: true,
                template
            );
            List<PolyVert> chainB = BuildTrimmedChain(
                bIsPoly ? null : lineB,
                polyB,
                segB,
                corner,
                u2,
                to,
                endsAtTrim: false,
                template
            );

            double connectorBulge = 0.0;

            if (fillet && arcRadius > c.Session.Tolerance.EqualPoint)
            {
                GeoPoint2 localFrom = Local(template, from);
                GeoPoint2 localTo = Local(template, to);
                GeoPoint2 localCentre = Local(template, centre);
                GeoPoint2 localPrev = chainA.Count >= 2 ? chainA[chainA.Count - 2].Point : localFrom;
                GeoPoint2 localNext = chainB.Count >= 2 ? chainB[1].Point : localTo;
                connectorBulge = isParallel
                    ? ParallelBulge(localCentre, localFrom, localTo, localFrom - localPrev)
                    : ArcBulge(localCentre, localFrom, localTo, localPrev, localNext);
            }

            List<PolyVert> combined = MergeChains(chainA, chainB, connectorBulge, c.Session.Tolerance.EqualPoint);

            // The polyline AutoCAD 2021 makes runs the way the first object picked ran where that is a polyline, and the way the
            // polyline ran where a line was picked first. The chains are built with the first object first and ending at the
            // corner, so the result is turned wherever that puts that polyline backwards.
            bool reverse = aIsPoly
                ? !KeepsStartVertex(polyA, segA, corner, u1)
                : KeepsStartVertex(polyB, segB, corner, u2);

            if (reverse)
            {
                combined = ReverseChain(combined);
            }

            DxfPolyline merged = CloneEmptyPolyline(template, false);

            for (int k = 0; k < combined.Count; k++)
            {
                PolyVert v = combined[k];
                merged.AddVertexAt(k, v.Point, v.Bulge, v.StartWidth, v.EndWidth);
            }

            DxfEntity updated = ToPolylineKind(merged, asHeavy);

            if (preview != null)
            {
                preview.Add(updated);
                return true;
            }

            return c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.Reshaped, keepHandle, c.Command.Name),
                    new CadEditRecord(CadEditRecordKind.Erased, eraseHandle, c.Command.Name),
                },
                s =>
                {
                    s.Document.FindEntity(keepHandle).HandOverTo(updated, true, true);
                    s.Document.FindEntity(eraseHandle).Erase();
                }
            ).Succeeded;
        }

        private struct PolyVert
        {
            public GeoPoint2 Point;
            public double Bulge;
            public double StartWidth;
            public double EndWidth;
        }

        private static bool ComputeStraightPair(
            CadCommandContext c,
            DxfLine lineA,
            GeoPoint2 firstPick,
            DxfLine lineB,
            GeoPoint2 secondPick,
            bool fillet,
            double radius,
            double d1,
            double d2,
            double angle,
            out GeoPoint2 corner,
            out GeoVector2 u1,
            out GeoVector2 u2,
            out GeoPoint2 from,
            out GeoPoint2 to,
            out GeoPoint2 centre,
            out double arcRadius,
            out bool isParallel
        )
        {
            corner = default;
            u1 = default;
            u2 = default;
            from = default;
            to = default;
            centre = default;
            arcRadius = radius;
            isParallel = false;

            if (
                !LineCorner(
                    c,
                    lineA,
                    firstPick,
                    lineB,
                    secondPick,
                    fillet ? radius : 0.0,
                    out corner,
                    out u1,
                    out u2,
                    out bool parallel
                )
            )
            {
                if (!parallel)
                {
                    return false;
                }

                if (!fillet)
                {
                    WriteParallelChamferError(c, lineA, lineB);
                    return false;
                }

                GeoPoint2 a0 = P2(lineA.StartPoint),
                    a1 = P2(lineA.EndPoint),
                    b0 = P2(lineB.StartPoint),
                    b1 = P2(lineB.EndPoint);
                GeoVector2 da = (a1 - a0) / (a1 - a0).Length;
                GeoVector2 db = (b1 - b0) / (b1 - b0).Length;
                double width = Math.Abs((b0 - a0).X * da.Y - (b0 - a0).Y * da.X);

                if (width <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.fillet.collinear-lines-connot-be-filleted"));
                    return false;
                }

                bool atEnd = (firstPick - a1).Length < (firstPick - a0).Length;
                from = atEnd ? a1 : a0;
                GeoVector2 outward = atEnd ? da : da * -1.0;
                to = b0 + db * Dot(from - b0, db);
                centre = new GeoPoint2((from.X + to.X) / 2.0, (from.Y + to.Y) / 2.0);
                arcRadius = width / 2.0;
                corner = from;
                u1 = outward * -1.0;
                u2 = Dot(b0 - from, outward) > Dot(b1 - from, outward) ? (b1 - to) : (b0 - to);
                double u2Len = u2.Length;
                u2 = u2Len > 1E-12 ? u2 / u2Len : outward * -1.0;
                isParallel = true;
                return true;
            }

            if (fillet)
            {
                double half = Math.Acos(Math.Max(-1.0, Math.Min(1.0, u1.X * u2.X + u1.Y * u2.Y))) / 2.0;
                double along = radius > 0.0 ? radius / Math.Tan(half) : 0.0;
                from = corner + u1 * along;
                to = corner + u2 * along;

                if (!KeepsRoom(lineA, corner, u1, along, c) || !KeepsRoom(lineB, corner, u2, along, c))
                {
                    c.Write(CadTexts.Get("cmd.fillet.fillet-radius-is-too-large"));
                    return false;
                }

                GeoVector2 bisector = u1 + u2;
                centre = corner + bisector / bisector.Length * (radius / Math.Sin(half));
                arcRadius = radius;
                return true;
            }

            double along2 = d2;

            if (!double.IsNaN(angle))
            {
                double between = Math.Acos(Math.Max(-1.0, Math.Min(1.0, u1.X * u2.X + u1.Y * u2.Y)));

                if (!TryChamferSecondDistance(d1, angle, between, out along2))
                {
                    c.Write(CadTexts.Get("cmd.fillet.invalid-chamfer-angle"));
                    return false;
                }
            }

            from = corner + u1 * d1;
            to = corner + u2 * along2;

            if (!KeepsRoom(lineA, corner, u1, d1, c) || !KeepsRoom(lineB, corner, u2, along2, c))
            {
                c.Write(CadTexts.Get("cmd.fillet.distance-is-too-large"));
                return false;
            }

            return true;
        }

        private static DxfEntity MakeConnectorEntity(
            CadCommandContext c,
            DxfEntity a,
            DxfEntity b,
            bool fillet,
            GeoPoint2 from,
            GeoPoint2 to,
            GeoPoint2 centre,
            double arcRadius
        )
        {
            if (fillet)
            {
                if (arcRadius <= c.Session.Tolerance.EqualPoint)
                {
                    return null;
                }

                double start = Math.Atan2(from.Y - centre.Y, from.X - centre.X);
                double end = Math.Atan2(to.Y - centre.Y, to.X - centre.X);

                if (Turn(end - start) > Math.PI)
                {
                    double swap = start;
                    start = end;
                    end = swap;
                }

                if (Turn(end - start) <= AngleEpsilon)
                {
                    return null;
                }

                DxfArc arc = Current(
                    c,
                    new DxfArc(new GeoPoint3(centre.X, centre.Y, Height(a)), arcRadius, Turn(start), Turn(end))
                );
                SameLayer(arc, a, b);
                return arc;
            }

            if ((to - from).Length <= c.Session.Tolerance.EqualPoint)
            {
                return null;
            }

            DxfLine cut = Current(
                c,
                new DxfLine(new GeoPoint3(from.X, from.Y, Height(a)), new GeoPoint3(to.X, to.Y, Height(a)))
            );
            SameLayer(cut, a, b);
            return cut;
        }

        /// <summary>
        /// Whether the end of a polyline segment that a fillet or chamfer keeps is its first vertex (the one the polyline reaches
        /// first): the vertex nearer the side the trimmed line goes towards, <paramref name="way"/> from the corner.
        /// </summary>
        private static bool KeepsStartVertex(DxfPolyline poly, int seg, GeoPoint2 corner, GeoVector2 way)
        {
            GeoPoint2 p0World = World(poly, poly.GetPoint2dAt(seg));
            GeoPoint2 p1World = World(poly, poly.GetPoint2dAt((seg + 1) % poly.NumberOfVertices));
            return Dot(p0World - corner, way) >= Dot(p1World - corner, way);
        }

        private static List<PolyVert> BuildTrimmedChain(
            DxfLine line,
            DxfPolyline poly,
            int seg,
            GeoPoint2 corner,
            GeoVector2 way,
            GeoPoint2 trimWorld,
            bool endsAtTrim,
            DxfPolyline targetFrame
        )
        {
            var chain = new List<PolyVert>();

            if (line != null)
            {
                GeoPoint2 s = P2(line.StartPoint);
                GeoPoint2 e = P2(line.EndPoint);
                GeoPoint2 kept = Dot(s - corner, way) >= Dot(e - corner, way) ? s : e;
                GeoPoint2 keptLocal = Local(targetFrame, kept);
                GeoPoint2 trimLocal = Local(targetFrame, trimWorld);

                if (endsAtTrim)
                {
                    chain.Add(new PolyVert { Point = keptLocal });
                    chain.Add(new PolyVert { Point = trimLocal });
                }
                else
                {
                    chain.Add(new PolyVert { Point = trimLocal });
                    chain.Add(new PolyVert { Point = keptLocal });
                }

                return chain;
            }

            int count = poly.NumberOfVertices;
            int v0 = seg;
            int v1 = (seg + 1) % count;
            bool keepV0 = KeepsStartVertex(poly, seg, corner, way);
            GeoPoint2 trimLocalPt = Local(targetFrame, trimWorld);
            double flipSign = (poly.Normal.Z < 0.0) != (targetFrame.Normal.Z < 0.0) ? -1.0 : 1.0;

            if (keepV0)
            {
                // Keep vertices 0..v0 and end at trimLocalPt.
                for (int k = 0; k <= v0; k++)
                {
                    chain.Add(
                        new PolyVert
                        {
                            Point = Local(targetFrame, World(poly, poly.GetPoint2dAt(k))),
                            Bulge = k < v0 ? poly.GetBulgeAt(k) * flipSign : 0.0,
                            StartWidth = poly.GetStartWidthAt(k),
                            EndWidth = poly.GetEndWidthAt(k),
                        }
                    );
                }

                chain.Add(
                    new PolyVert
                    {
                        Point = trimLocalPt,
                        StartWidth = poly.GetEndWidthAt(v0),
                        EndWidth = poly.GetEndWidthAt(v0),
                    }
                );

                return endsAtTrim ? chain : ReverseChain(chain);
            }

            // Keep from trimLocalPt forward through v1..end; round a closed polyline's ring to v0, where the part of the segment
            // that was cut ends, so that every side the trim did not cut stays.
            chain.Add(
                new PolyVert
                {
                    Point = trimLocalPt,
                    Bulge = 0.0,
                    StartWidth = poly.GetStartWidthAt(v0),
                    EndWidth = poly.GetEndWidthAt(v0),
                }
            );

            if (poly.Closed)
            {
                for (int step = 0; step < count; step++)
                {
                    int k = (v1 + step) % count;
                    bool last = step == count - 1;
                    chain.Add(
                        new PolyVert
                        {
                            Point = Local(targetFrame, World(poly, poly.GetPoint2dAt(k))),
                            Bulge = last ? 0.0 : poly.GetBulgeAt(k) * flipSign,
                            StartWidth = poly.GetStartWidthAt(k),
                            EndWidth = poly.GetEndWidthAt(k),
                        }
                    );
                }
            }
            else
            {
                for (int k = v1; k < count; k++)
                {
                    chain.Add(
                        new PolyVert
                        {
                            Point = Local(targetFrame, World(poly, poly.GetPoint2dAt(k))),
                            Bulge = k < count - 1 ? poly.GetBulgeAt(k) * flipSign : 0.0,
                            StartWidth = poly.GetStartWidthAt(k),
                            EndWidth = poly.GetEndWidthAt(k),
                        }
                    );
                }
            }

            return endsAtTrim ? ReverseChain(chain) : chain;
        }

        private static List<PolyVert> ReverseChain(List<PolyVert> chain)
        {
            int n = chain.Count;
            var reversed = new List<PolyVert>(n);

            for (int k = n - 1; k >= 0; k--)
            {
                reversed.Add(
                    new PolyVert
                    {
                        Point = chain[k].Point,
                        Bulge = k > 0 ? -chain[k - 1].Bulge : 0.0,
                        StartWidth = k > 0 ? chain[k - 1].EndWidth : 0.0,
                        EndWidth = k > 0 ? chain[k - 1].StartWidth : 0.0,
                    }
                );
            }

            return reversed;
        }

        private static List<PolyVert> MergeChains(
            List<PolyVert> chainA,
            List<PolyVert> chainB,
            double connectorBulge,
            double tol
        )
        {
            var merged = new List<PolyVert>(chainA.Count + chainB.Count);
            merged.AddRange(chainA);
            PolyVert joinA = merged[merged.Count - 1];
            PolyVert joinB = chainB[0];

            if ((joinB.Point - joinA.Point).Length <= tol)
            {
                joinA.Bulge = joinB.Bulge;
                joinA.StartWidth = joinB.StartWidth;
                joinA.EndWidth = joinB.EndWidth;
                merged[merged.Count - 1] = joinA;

                for (int k = 1; k < chainB.Count; k++)
                {
                    merged.Add(chainB[k]);
                }
            }
            else
            {
                joinA.Bulge = connectorBulge;
                merged[merged.Count - 1] = joinA;
                merged.AddRange(chainB);
            }

            return merged;
        }

        private static double ArcBulge(GeoPoint2 centre, GeoPoint2 from, GeoPoint2 to, GeoPoint2 prev, GeoPoint2 next)
        {
            double aFrom = Math.Atan2(from.Y - centre.Y, from.X - centre.X);
            double aTo = Math.Atan2(to.Y - centre.Y, to.X - centre.X);
            double ccw = Turn(aTo - aFrom);
            double cw = Turn(aFrom - aTo);

            if (Math.Abs(ccw - cw) > AngleEpsilon)
            {
                return ccw < cw ? Math.Tan(ccw / 4.0) : -Math.Tan(cw / 4.0);
            }

            GeoVector2 inDir = from - prev;
            GeoVector2 outDir = next - to;
            double turn = inDir.X * outDir.Y - inDir.Y * outDir.X;
            return turn >= 0.0 ? 1.0 : -1.0;
        }

        private static double ParallelBulge(GeoPoint2 centre, GeoPoint2 from, GeoPoint2 to, GeoVector2 outward)
        {
            GeoVector2 radial = from - centre;
            double ccwTanDot = (-radial.Y) * outward.X + radial.X * outward.Y;
            return ccwTanDot >= 0.0 ? 1.0 : -1.0;
        }

        private static DxfLine SegmentLineWorld(DxfPolyline polyline, int seg)
        {
            int next = (seg + 1) % polyline.NumberOfVertices;
            GeoPoint2 p0 = World(polyline, polyline.GetPoint2dAt(seg));
            GeoPoint2 p1 = World(polyline, polyline.GetPoint2dAt(next));
            double z = ElevationZ(polyline);
            return new DxfLine(new GeoPoint3(p0.X, p0.Y, z), new GeoPoint3(p1.X, p1.Y, z));
        }

        private static DxfPolyline CloneEmptyPolyline(DxfPolyline template, bool closed)
        {
            var copy = new DxfPolyline
            {
                Normal = template.Normal,
                Elevation = template.Elevation,
                Thickness = template.Thickness,
                Closed = closed,
                Plinegen = template.Plinegen,
            };
            copy.SetPropertiesFrom(template);
            return copy;
        }

        private static GeoPoint2 World(DxfPolyline polyline, GeoPoint2 point) =>
            polyline.Normal.Z < 0.0 ? new GeoPoint2(-point.X, point.Y) : point;

        private static GeoPoint2 Local(DxfPolyline polyline, GeoPoint2 world) =>
            polyline.Normal.Z < 0.0 ? new GeoPoint2(-world.X, world.Y) : world;

        private static double ElevationZ(DxfPolyline polyline) =>
            polyline.Normal.Z < 0.0 ? -polyline.Elevation : polyline.Elevation;

        /// <summary>The segment of a polyline nearest a point picked on it.</summary>
        private static int SegmentAt(DxfPolyline polyline, GeoPoint2 pick, int segments)
        {
            GeoPoint3 near = polyline.GetClosestPointTo(P3(pick), false);
            double parameter = polyline.GetParameterAtPoint(near);
            int segment = (int)Math.Floor(parameter);
            return Math.Max(0, Math.Min(segments - 1, segment));
        }

        /// <summary>
        /// Whether what was picked at "Select 2D polyline", or the object made last that L takes, is no 2D polyline (a line, say):
        /// "Object selected is not a 2D polyline" is written and the prompt is asked again, as AutoCAD 2021 asks it.
        /// </summary>
        private static bool NoPolylinePicked(CadCommandContext c)
        {
            if (
                c.Input.Kind != CadInputKind.Selection
                || c.Input.Handles.Count == 0
                || IsPolyline2d(c.Document.FindEntity(c.Input.Handles[0]))
            )
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.fillet.object-selected-is-not-a-2d"));
            return true;
        }

        /// <summary>
        /// Polyline of FILLET or CHAMFER: every corner of a lightweight or heavy 2D polyline rounded or cut where both
        /// adjacent segments have room for it (including corners next to arc segments), the corners taken in turn and one
        /// left where its neighbour took the room, with AutoCAD's count of lines filleted and of those too short.
        /// </summary>
        private static bool AllCorners(
            CadCommandContext c,
            string handle,
            bool fillet,
            double first,
            double second,
            bool trim,
            double angle = double.NaN
        )
        {
            DxfEntity entity = c.Document.FindEntity(handle);

            if (!IsPolyline2d(entity))
            {
                c.Write(CadTexts.Get("cmd.fillet.object-is-not-a-polyline"));
                return false;
            }

            if (!Cornerable(c, handle, fillet))
            {
                return false;
            }

            if (entity is DxfPolyline2d fitHeavy && fitHeavy.PolyType == DxfPoly2dType.FitCurvePoly)
            {
                c.Write(
                    fillet
                        ? CadTexts.Get("cmd.fillet.0-lines-were-filleted")
                        : CadTexts.Get("cmd.fillet.0-lines-were-chamfered")
                );
                return false;
            }

            if (!TryAsLightweight(entity, out DxfPolyline polyline))
            {
                c.Write(CadTexts.Get("cmd.fillet.object-is-not-a-polyline"));
                return false;
            }

            if (!fillet && !double.IsNaN(angle) && !IsValidChamferAngle(angle))
            {
                c.Write(CadTexts.Get("cmd.fillet.invalid-chamfer-angle"));
                c.Write(CadTexts.Get("cmd.fillet.0-lines-were-chamfered"));
                return false;
            }

            int count = polyline.NumberOfVertices;
            bool closed = polyline.Closed;
            var corners = new List<PolyCorner>();
            var cutIn = new double[count];
            var cutOut = new double[count];
            int done = 0;
            int tooShort = 0;
            int parallel = 0;
            double slack = c.Session.Tolerance.EqualPoint;

            for (int k = closed ? 0 : 1; k < (closed ? count : count - 1); k++)
            {
                if (
                    !Corner(
                        polyline,
                        k,
                        fillet,
                        first,
                        first,
                        second,
                        angle,
                        false,
                        c.Session.Tolerance,
                        out PolyCorner corner
                    ) || corner.InvalidAngle
                )
                {
                    if (fillet && corner == null && ArcRunsIntoLine(polyline, k, c.Session.Tolerance))
                    {
                        parallel++;
                    }

                    continue;
                }

                if (corner.Straight)
                {
                    parallel++;
                    continue;
                }

                if (fillet ? !(first > slack) : !(corner.Along1 > slack || corner.Along2 > slack))
                {
                    continue;
                }

                int before = (k - 1 + count) % count;
                int after = (k + 1) % count;

                if (
                    corner.Along1 > corner.Length1 - cutOut[before] + slack
                    || corner.Along2 > corner.Length2 - cutIn[after] + slack
                )
                {
                    tooShort++;
                    continue;
                }

                cutIn[k] = corner.Along1;
                cutOut[k] = corner.Along2;
                corners.Add(corner);
                done++;
            }

            if (corners.Count == 0)
            {
                WritePolylineCounts(c, fillet, done, tooShort, parallel);
                return false;
            }

            CadEditResult result;

            if (!trim)
            {
                var added = new List<DxfEntity>(corners.Count);

                foreach (PolyCorner corner in corners)
                {
                    DxfEntity apart = fillet ? (DxfEntity)corner.ArcInWorld(polyline) : corner.LineInWorld(polyline);
                    apart = Current(c, apart);
                    apart.Layer = polyline.Layer;
                    added.Add(apart);
                }

                result = c.Apply(null, s =>
                {
                    foreach (DxfEntity apart in added)
                    {
                        s.Append(c.Space, apart);
                    }
                });
            }
            else
            {
                DxfEntity updated = RebuildTargetPolyline(entity, polyline, corners, fillet);
                result = c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, c.Command.Name) }, s =>
                    s.Document.FindEntity(handle).HandOverTo(updated, true, true)
                );
            }

            if (result.Succeeded)
            {
                WritePolylineCounts(c, fillet, done, tooShort, parallel);
            }

            return result.Succeeded;
        }

        private static void WritePolylineCounts(CadCommandContext c, bool fillet, int done, int tooShort, int parallel)
        {
            c.Write(
                fillet
                    ? CadTexts.Plural("cmd.fillet.lines-were-filleted", done)
                    : CadTexts.Plural("cmd.fillet.lines-were-chamfered", done)
            );

            if (tooShort > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.fillet.were-too-short",
                        tooShort,
                        tooShort.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            if (parallel > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.fillet.were-parallel",
                        parallel,
                        parallel.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }
        }

        /// <summary>
        /// Applies fillet/chamfer corners to a cloned spline-fit <see cref="DxfPolyline2d"/> in place so its spline-fit
        /// flags (<c>f70=4</c>, group 75) and <c>f16</c> control frame vertices remain intact, matching AutoCAD 2021.
        /// </summary>
        private static DxfPolyline2d RebuildSplineHeavyPolyline(
            DxfPolyline2d source,
            DxfPolyline working,
            IReadOnlyList<PolyCorner> corners,
            bool fillet
        )
        {
            var updated = (DxfPolyline2d)source.Clone();
            var drawn = new List<DxfVertex2d>();

            foreach (DxfVertex2d vertex in updated)
            {
                if (vertex.VertexType != DxfVertex2dType.SplineControlVertex)
                {
                    drawn.Add(vertex);
                }
            }

            int count = drawn.Count;
            var byVertex = new PolyCorner[count];

            foreach (PolyCorner corner in corners)
            {
                if (corner.Vertex >= 0 && corner.Vertex < count)
                {
                    byVertex[corner.Vertex] = corner;
                }
            }

            double elevation = updated.Elevation;

            for (int k = 0; k < count; k++)
            {
                int next = (k + 1) % count;
                double origBulge = working.GetBulgeAt(k);
                GeoPoint2 segStart = byVertex[k] != null ? byVertex[k].To : working.GetPoint2dAt(k);
                GeoPoint2 segEnd =
                    (working.Closed || next > k) && byVertex[next] != null
                        ? byVertex[next].From
                        : working.GetPoint2dAt(next);

                double segBulge = origBulge;

                if (origBulge != 0.0 && (working.Closed || next > k))
                {
                    GeoPoint2 origP0 = working.GetPoint2dAt(k);
                    GeoPoint2 origP1 = working.GetPoint2dAt(next);

                    if (fillet)
                    {
                        if (
                            DxfBulgeChain.TryArc(
                                origP0.X,
                                origP0.Y,
                                origP1.X,
                                origP1.Y,
                                origBulge,
                                out double cx,
                                out double cy,
                                out _,
                                out _,
                                out _
                            )
                        )
                        {
                            segBulge = RemainingArcBulge(new GeoPoint2(cx, cy), segStart, segEnd, origBulge > 0.0);
                        }
                    }
                    else
                    {
                        segBulge = ShortenedBulge(origBulge, (origP1 - origP0).Length, (segEnd - segStart).Length);
                    }
                }

                if (byVertex[k] != null)
                {
                    DxfVertex2d v = drawn[k];
                    double sw = v.StartWidth;
                    double ew = v.EndWidth;
                    v.Position = new GeoPoint3(byVertex[k].From.X, byVertex[k].From.Y, elevation);
                    v.Bulge = fillet ? byVertex[k].Bulge : 0.0;
                    v.SetFlags(0);
                    var after = new DxfVertex2d(
                        new GeoPoint3(byVertex[k].To.X, byVertex[k].To.Y, elevation),
                        segBulge,
                        sw,
                        ew,
                        0.0
                    );
                    after.SetFlags(8);
                    updated.InsertVertexAt(v, after);
                }
                else if (origBulge != 0.0 && segBulge != origBulge)
                {
                    drawn[k].Bulge = segBulge;
                }
            }

            return updated;
        }

        /// <summary>
        /// Rebuilds a polyline after applying one or more corners, updating the bulge of any shortened arc segment
        /// (preserving original arc radius on chamfer, and exact circle endpoints on fillet).
        /// </summary>
        private static DxfPolyline RebuildPolyline(DxfPolyline source, IReadOnlyList<PolyCorner> corners, bool fillet)
        {
            int count = source.NumberOfVertices;
            var byVertex = new PolyCorner[count];

            foreach (PolyCorner corner in corners)
            {
                byVertex[corner.Vertex] = corner;
            }

            var updated = CloneEmptyPolyline(source, source.Closed);
            var verts = new List<PolyVert>(count + corners.Count);

            for (int k = 0; k < count; k++)
            {
                int next = (k + 1) % count;
                double origBulge = source.GetBulgeAt(k);
                double sw = source.GetStartWidthAt(k);
                double ew = source.GetEndWidthAt(k);
                GeoPoint2 segStart = byVertex[k] != null ? byVertex[k].To : source.GetPoint2dAt(k);
                GeoPoint2 segEnd =
                    (source.Closed || next > k) && byVertex[next] != null
                        ? byVertex[next].From
                        : source.GetPoint2dAt(next);

                double segBulge = origBulge;

                if (origBulge != 0.0 && (source.Closed || next > k))
                {
                    GeoPoint2 origP0 = source.GetPoint2dAt(k);
                    GeoPoint2 origP1 = source.GetPoint2dAt(next);

                    if (fillet)
                    {
                        if (
                            DxfBulgeChain.TryArc(
                                origP0.X,
                                origP0.Y,
                                origP1.X,
                                origP1.Y,
                                origBulge,
                                out double cx,
                                out double cy,
                                out _,
                                out _,
                                out _
                            )
                        )
                        {
                            segBulge = RemainingArcBulge(new GeoPoint2(cx, cy), segStart, segEnd, origBulge > 0.0);
                        }
                    }
                    else
                    {
                        segBulge = ShortenedBulge(origBulge, (origP1 - origP0).Length, (segEnd - segStart).Length);
                    }
                }

                if (byVertex[k] != null)
                {
                    verts.Add(
                        new PolyVert
                        {
                            Point = byVertex[k].From,
                            Bulge = fillet ? byVertex[k].Bulge : 0.0,
                            StartWidth = sw,
                            EndWidth = ew,
                        }
                    );
                    verts.Add(
                        new PolyVert
                        {
                            Point = byVertex[k].To,
                            Bulge = segBulge,
                            StartWidth = sw,
                            EndWidth = ew,
                        }
                    );
                }
                else
                {
                    verts.Add(
                        new PolyVert
                        {
                            Point = source.GetPoint2dAt(k),
                            Bulge = segBulge,
                            StartWidth = sw,
                            EndWidth = ew,
                        }
                    );
                }
            }

            // AutoCAD 2021 starts a closed polyline whose first vertex was rounded or cut at the end of that corner: a closed 20 by 20
            // square from (0,0) with a fillet of 3 reads (3,0) (17,0) ... (0,17) (0,3), the corner's first point last.
            if (source.Closed && byVertex[0] != null)
            {
                PolyVert head = verts[0];
                verts.RemoveAt(0);
                verts.Add(head);
            }

            for (int k = 0; k < verts.Count; k++)
            {
                PolyVert v = verts[k];
                updated.AddVertexAt(k, v.Point, v.Bulge, v.StartWidth, v.EndWidth);
            }

            return updated;
        }

        /// <summary>
        /// Recomputes a polyline arc segment's bulge after CHAMFER shortens its chord from <paramref name="origChord"/> to
        /// <paramref name="newChord"/>, preserving the original arc radius and sign as AutoCAD 2021 does.
        /// </summary>
        private static double ShortenedBulge(double origBulge, double origChord, double newChord)
        {
            double absB = Math.Abs(origBulge);

            if (absB <= 1E-12 || !(origChord > 1E-12) || !(newChord > 1E-12))
            {
                return 0.0;
            }

            double radius = origChord * (1.0 + absB * absB) / (4.0 * absB);
            double halfSin = (newChord / 2.0) / radius;

            if (halfSin >= 1.0 - 1E-12)
            {
                return Math.Sign(origBulge);
            }

            double cosHalf = Math.Sqrt(Math.Max(0.0, 1.0 - halfSin * halfSin));
            double newAbs = absB <= 1.0 ? (1.0 - cosHalf) / halfSin : (1.0 + cosHalf) / halfSin;
            return Math.Sign(origBulge) * newAbs;
        }

        /// <summary>Recomputes a polyline arc segment's bulge on its original circle between trimmed endpoints.</summary>
        private static double RemainingArcBulge(GeoPoint2 centre, GeoPoint2 start, GeoPoint2 end, bool ccw)
        {
            double a0 = Math.Atan2(start.Y - centre.Y, start.X - centre.X);
            double a1 = Math.Atan2(end.Y - centre.Y, end.X - centre.X);
            double sweep = ccw ? Turn(a1 - a0) : Turn(a0 - a1);

            if (sweep <= AngleEpsilon || sweep >= 2.0 * Math.PI - AngleEpsilon)
            {
                return 0.0;
            }

            return (ccw ? 1.0 : -1.0) * Math.Tan(sweep / 4.0);
        }

        /// <summary>Deterministic coordinate tie-breaker banded by <paramref name="tol"/>.</summary>
        private static bool TieBefore(GeoPoint2 a, GeoPoint2 b, Tolerance tol)
        {
            double dx = a.X - b.X;

            if (Math.Abs(dx) > tol.EqualPoint)
            {
                return dx < 0.0;
            }

            return a.Y < b.Y - tol.EqualPoint;
        }

        /// <summary>
        /// Whether the corner at a vertex is an arc that runs on into a line in the same direction (the arc's end tangent is the
        /// line's direction), which AutoCAD 2021's FILLET Polyline counts as "parallel" and leaves as it is; a line running
        /// into an arc, or an arc into an arc, tangent as well, it does not count.
        /// </summary>
        private static bool ArcRunsIntoLine(DxfPolyline polyline, int vertex, Tolerance tolerance)
        {
            int count = polyline.NumberOfVertices;
            int before = (vertex - 1 + count) % count;
            int after = (vertex + 1) % count;
            double bulge = polyline.GetBulgeAt(before);

            if (bulge == 0.0 || polyline.GetBulgeAt(vertex) != 0.0)
            {
                return false;
            }

            GeoPoint2 p = polyline.GetPoint2dAt(before);
            GeoPoint2 v = polyline.GetPoint2dAt(vertex);
            GeoPoint2 n = polyline.GetPoint2dAt(after);
            double chord = (v - p).Length;
            double line = (n - v).Length;

            if (!(chord > 0.0) || !(line > 0.0))
            {
                return false;
            }

            // The arc turns through four times the arctangent of its bulge; it leaves the chord at half that on each side.
            double heading = Math.Atan2(v.Y - p.Y, v.X - p.X) + 2.0 * Math.Atan(bulge);
            GeoVector2 along = new GeoVector2(Math.Cos(heading), Math.Sin(heading));
            GeoVector2 onward = (n - v) / line;
            return Dot(along, onward) > 0.0
                && Math.Abs(along.X * onward.Y - along.Y * onward.X) <= tolerance.EqualVector;
        }

        /// <summary>
        /// The corner of a polyline at a vertex, in the polyline's own plane: handles straight-straight corners, chamfer
        /// adjacent to arc segments (along chords, preserving arc radius), and fillet adjacent to arc segments (exact
        /// tangent arc via <see cref="Shape"/>).
        /// </summary>
        private static bool Corner(
            DxfPolyline polyline,
            int vertex,
            bool fillet,
            double radius,
            double d1,
            double d2,
            double angle,
            bool reversed,
            Tolerance tolerance,
            out PolyCorner corner
        )
        {
            corner = null;
            int count = polyline.NumberOfVertices;
            int before = (vertex - 1 + count) % count;
            int after = (vertex + 1) % count;
            double bIn = polyline.GetBulgeAt(before);
            double bOut = polyline.GetBulgeAt(vertex);

            if (fillet && (bIn != 0.0 || bOut != 0.0))
            {
                return ArcCorner(polyline, before, vertex, after, bIn, bOut, radius, tolerance, out corner);
            }

            GeoPoint2 p = polyline.GetPoint2dAt(before);
            GeoPoint2 v = polyline.GetPoint2dAt(vertex);
            GeoPoint2 n = polyline.GetPoint2dAt(after);
            double length1 = (p - v).Length;
            double length2 = (n - v).Length;

            if (!(length1 > 0.0) || !(length2 > 0.0))
            {
                return false;
            }

            GeoVector2 u1 = (p - v) / length1;
            GeoVector2 u2 = (n - v) / length2;
            double between = Math.Acos(Math.Max(-1.0, Math.Min(1.0, Dot(u1, u2))));
            var made = new PolyCorner
            {
                Vertex = vertex,
                Length1 = length1,
                Length2 = length2,
                Corner = v,
                U1 = u1,
                U2 = u2,
                Fillet = fillet,
            };

            if (between >= Math.PI - AngleEpsilon || !(between > AngleEpsilon))
            {
                made.Straight = true;
                corner = made;
                return true;
            }

            if (fillet)
            {
                double along = radius / Math.Tan(between / 2.0);

                if (double.IsNaN(along) || double.IsInfinity(along))
                {
                    made.Straight = true;
                    corner = made;
                    return true;
                }

                made.Along1 = along;
                made.Along2 = along;
                double turn = (v - p).X * (n - v).Y - (v - p).Y * (n - v).X;
                made.Bulge = Math.Tan((Math.PI - between) / 4.0) * (turn >= 0.0 ? 1.0 : -1.0);
                made.Radius = radius;
                made.Half = between / 2.0;
                made.FromPoint = v + u1 * along;
                made.ToPoint = v + u2 * along;
                GeoVector2 bisector = u1 + u2;
                made.ArcCentre = v + bisector / bisector.Length * (radius / Math.Sin(made.Half));
            }
            else if (!double.IsNaN(angle))
            {
                if (!TryChamferSecondDistance(d1, angle, between, out double other))
                {
                    made.InvalidAngle = true;
                }
                else if (reversed)
                {
                    made.Along1 = other;
                    made.Along2 = d1;
                }
                else
                {
                    made.Along1 = d1;
                    made.Along2 = other;
                }

                made.FromPoint = v + u1 * made.Along1;
                made.ToPoint = v + u2 * made.Along2;
            }
            else if (reversed)
            {
                made.Along1 = d2;
                made.Along2 = d1;
                made.FromPoint = v + u1 * made.Along1;
                made.ToPoint = v + u2 * made.Along2;
            }
            else
            {
                made.Along1 = d1;
                made.Along2 = d2;
                made.FromPoint = v + u1 * made.Along1;
                made.ToPoint = v + u2 * made.Along2;
            }

            corner = made;
            return true;
        }

        /// <summary>
        /// Computes an exact tangent fillet arc at a polyline vertex where at least one adjacent segment is an arc
        /// (<c>bulge != 0</c>), reusing <see cref="Shape"/> offset crossings and checking forward tangent continuity.
        /// </summary>
        private static bool ArcCorner(
            DxfPolyline polyline,
            int before,
            int vertex,
            int after,
            double bIn,
            double bOut,
            double radius,
            Tolerance tolerance,
            out PolyCorner corner
        )
        {
            corner = null;

            if (!(radius > tolerance.EqualPoint))
            {
                return false;
            }

            GeoPoint2 p = polyline.GetPoint2dAt(before);
            GeoPoint2 v = polyline.GetPoint2dAt(vertex);
            GeoPoint2 n = polyline.GetPoint2dAt(after);

            if (
                !TryBuildSegShape(p, v, bIn, out Shape s1, out GeoPoint2 c1, out double r1, out double len1)
                || !TryBuildSegShape(v, n, bOut, out Shape s2, out GeoPoint2 c2, out double r2, out double len2)
            )
            {
                return false;
            }

            double bestDist = double.PositiveInfinity;
            PolyCorner best = null;
            double[] sides = { radius, -radius };

            foreach (double off1 in sides)
            {
                Shape m1 = s1.Moved(off1, tolerance);

                if (m1 == null)
                {
                    continue;
                }

                foreach (double off2 in sides)
                {
                    Shape m2 = s2.Moved(off2, tolerance);

                    if (m2 == null)
                    {
                        continue;
                    }

                    foreach (GeoPoint2 at in m1.Crossings(m2, tolerance))
                    {
                        if (
                            !s1.TryFoot(at, tolerance, out GeoPoint2 f1) || !s2.TryFoot(at, tolerance, out GeoPoint2 f2)
                        )
                        {
                            continue;
                        }

                        if (
                            !TrySegmentPosition(
                                p,
                                v,
                                bIn,
                                c1,
                                r1,
                                f1,
                                tolerance,
                                out double distFromStart1,
                                out GeoVector2 tan1
                            )
                            || !TrySegmentPosition(
                                v,
                                n,
                                bOut,
                                c2,
                                r2,
                                f2,
                                tolerance,
                                out double distFromStart2,
                                out GeoVector2 tan2
                            )
                        )
                        {
                            continue;
                        }

                        double cut1 = len1 - distFromStart1;
                        double cut2 = distFromStart2;

                        if (cut1 <= tolerance.EqualPoint && cut2 <= tolerance.EqualPoint)
                        {
                            continue;
                        }

                        // Forward tangent of the fillet arc at f1 must match tan1, and at f2 must match tan2.
                        GeoVector2 rad1 = (f1 - at) / radius;
                        GeoVector2 rad2 = (f2 - at) / radius;
                        GeoVector2 ccw1 = new GeoVector2(-rad1.Y, rad1.X);
                        GeoVector2 ccw2 = new GeoVector2(-rad2.Y, rad2.X);
                        bool ccwMatch = Dot(ccw1, tan1) > 0.999 && Dot(ccw2, tan2) > 0.999;
                        bool cwMatch = Dot(ccw1, tan1) < -0.999 && Dot(ccw2, tan2) < -0.999;

                        if (!ccwMatch && !cwMatch)
                        {
                            continue;
                        }

                        double a1 = Math.Atan2(f1.Y - at.Y, f1.X - at.X);
                        double a2 = Math.Atan2(f2.Y - at.Y, f2.X - at.X);
                        double sweep = ccwMatch ? Turn(a2 - a1) : Turn(a1 - a2);

                        if (sweep <= AngleEpsilon || sweep >= Math.PI + AngleEpsilon)
                        {
                            continue;
                        }

                        double score = cut1 + cut2;

                        if (
                            score < bestDist - tolerance.EqualPoint
                            || (
                                Math.Abs(score - bestDist) <= tolerance.EqualPoint
                                && (best == null || TieBefore(at, best.ArcCentre, tolerance))
                            )
                        )
                        {
                            bestDist = score;
                            best = new PolyCorner
                            {
                                Vertex = vertex,
                                Length1 = len1,
                                Length2 = len2,
                                Along1 = cut1,
                                Along2 = cut2,
                                Corner = v,
                                FromPoint = f1,
                                ToPoint = f2,
                                ArcCentre = at,
                                Radius = radius,
                                Bulge = (ccwMatch ? 1.0 : -1.0) * Math.Tan(sweep / 4.0),
                                Fillet = true,
                            };
                        }
                    }
                }
            }

            if (best == null)
            {
                return false;
            }

            corner = best;
            return true;
        }

        private static bool TryBuildSegShape(
            GeoPoint2 p0,
            GeoPoint2 p1,
            double bulge,
            out Shape shape,
            out GeoPoint2 centre,
            out double radius,
            out double segLength
        )
        {
            shape = null;
            centre = default;
            radius = 0.0;
            segLength = 0.0;

            if (bulge == 0.0)
            {
                double len = (p1 - p0).Length;

                if (!(len > 1E-12))
                {
                    return false;
                }

                shape = Shape.Line(p0, (p1 - p0) / len);
                segLength = len;
                return true;
            }

            if (
                !DxfBulgeChain.TryArc(
                    p0.X,
                    p0.Y,
                    p1.X,
                    p1.Y,
                    bulge,
                    out double cx,
                    out double cy,
                    out radius,
                    out _,
                    out _
                )
            )
            {
                return false;
            }

            centre = new GeoPoint2(cx, cy);

            double sweep = 4.0 * Math.Atan(Math.Abs(bulge));
            segLength = radius * sweep;
            shape = Shape.Circle(centre, radius);
            return true;
        }

        /// <summary>
        /// Checks whether <paramref name="pt"/> lies on the polyline segment from <paramref name="p0"/> to
        /// <paramref name="p1"/> (straight or arc), returning its arc-length distance from <paramref name="p0"/> and
        /// the unit forward tangent at <paramref name="pt"/>.
        /// </summary>
        private static bool TrySegmentPosition(
            GeoPoint2 p0,
            GeoPoint2 p1,
            double bulge,
            GeoPoint2 centre,
            double radius,
            GeoPoint2 pt,
            Tolerance tolerance,
            out double distFromStart,
            out GeoVector2 tangent
        )
        {
            distFromStart = 0.0;
            tangent = default;

            if (bulge == 0.0)
            {
                GeoVector2 d = p1 - p0;
                double len = d.Length;

                if (!(len > tolerance.EqualPoint))
                {
                    return false;
                }

                GeoVector2 u = d / len;
                double t = Dot(pt - p0, u);

                if (t < -tolerance.EqualPoint || t > len + tolerance.EqualPoint)
                {
                    return false;
                }

                distFromStart = Math.Max(0.0, Math.Min(len, t));
                tangent = u;
                return true;
            }

            bool ccw = bulge > 0.0;
            double a0 = Math.Atan2(p0.Y - centre.Y, p0.X - centre.X);
            double aPt = Math.Atan2(pt.Y - centre.Y, pt.X - centre.X);
            double totalSweep = 4.0 * Math.Atan(Math.Abs(bulge));
            double delta = ccw ? Turn(aPt - a0) : Turn(a0 - aPt);

            if (delta > totalSweep + 1E-4)
            {
                if (2.0 * Math.PI - delta <= 1E-4)
                {
                    delta = 0.0;
                }
                else
                {
                    return false;
                }
            }

            distFromStart = radius * Math.Min(delta, totalSweep);
            GeoVector2 rad = (pt - centre) / radius;
            tangent = ccw ? new GeoVector2(-rad.Y, rad.X) : new GeoVector2(rad.Y, -rad.X);
            return true;
        }

        /// <summary>A corner of a polyline to round or cut, in its own plane.</summary>
        private sealed class PolyCorner
        {
            public int Vertex;
            public double Length1;
            public double Length2;
            public double Along1;
            public double Along2;
            public GeoPoint2 Corner;
            public GeoVector2 U1;
            public GeoVector2 U2;
            public GeoPoint2 FromPoint;
            public GeoPoint2 ToPoint;
            public GeoPoint2 ArcCentre;
            public double Bulge;
            public double Radius;
            public double Half;
            public bool Fillet;
            public bool Straight;
            public bool InvalidAngle;

            public GeoPoint2 From => FromPoint;

            public GeoPoint2 To => ToPoint;

            public DxfArc ArcInWorld(DxfPolyline polyline)
            {
                GeoPoint2 a = World(polyline, From);
                GeoPoint2 b = World(polyline, To);
                GeoPoint2 c = World(polyline, ArcCentre);
                double start = Math.Atan2(a.Y - c.Y, a.X - c.X);
                double end = Math.Atan2(b.Y - c.Y, b.X - c.X);

                if (Turn(end - start) > Math.PI)
                {
                    double swap = start;
                    start = end;
                    end = swap;
                }

                return new DxfArc(new GeoPoint3(c.X, c.Y, ElevationZ(polyline)), Radius, Turn(start), Turn(end));
            }

            public DxfLine LineInWorld(DxfPolyline polyline)
            {
                GeoPoint2 a = World(polyline, From);
                GeoPoint2 b = World(polyline, To);
                return new DxfLine(
                    new GeoPoint3(a.X, a.Y, ElevationZ(polyline)),
                    new GeoPoint3(b.X, b.Y, ElevationZ(polyline))
                );
            }
        }

        /// <summary>
        /// FILLET between a planar <see cref="DxfSpline"/> and a <see cref="DxfLine"/>, <see cref="DxfArc"/> or
        /// <see cref="DxfCircle"/>: supports R=0 (extend/trim to intersection) and R&gt;0 (tangent arc via offset curves
        /// and spline extension paths from <see cref="DxfSpline.TryExtensionPath"/>), both TRIM and NOTRIM.
        /// </summary>
        private static bool FilletSpline(
            CadCommandContext c,
            string first,
            GeoPoint2 firstPick,
            string second,
            GeoPoint2 secondPick,
            double radius,
            bool trim,
            List<DxfEntity> preview
        )
        {
            DxfEntity a = c.Document.FindEntity(first);
            DxfEntity b = c.Document.FindEntity(second);
            bool splineFirst = a is DxfSpline;
            DxfSpline spline = splineFirst ? (DxfSpline)a : (DxfSpline)b;
            DxfEntity other = splineFirst ? b : a;
            string splineHandle = splineFirst ? first : second;
            GeoPoint2 splinePick = splineFirst ? firstPick : secondPick;
            GeoPoint2 otherPick = splineFirst ? secondPick : firstPick;

            if (!(other is DxfLine || other is DxfArc || other is DxfCircle))
            {
                c.Write(CadTexts.Get("cmd.fillet.cannot-fillet-between-these-two-entities"));
                return false;
            }

            Shape otherShape = Shape.Of(other);

            if (otherShape == null)
            {
                c.Write(CadTexts.Get("cmd.fillet.a-line-of-no-length-cannot"));
                return false;
            }

            Tolerance tol = c.Session.Tolerance;
            double z = spline.StartPoint.Z;
            DisplayBox box = c
                .Document.GetDisplay(c.Space)
                .Bounds.Add(splinePick.X, splinePick.Y)
                .Add(otherPick.X, otherPick.Y);
            double diag = Math.Sqrt(box.Width * box.Width + box.Height * box.Height);
            double reach = Math.Max(1000.0, 20.0 * diag);

            // Build the spline itself plus its start/end AutoCAD extension pieces (curved transition + straight ray).
            var pieces = new List<(DxfCurve curve, bool isExt, bool extStart)> { (spline, false, false) };

            if (!spline.Closed)
            {
                foreach (bool atStart in new[] { true, false })
                {
                    if (
                        spline.TryExtensionPath(
                            atStart,
                            reach,
                            out DxfSpline curved,
                            out _,
                            out _,
                            out DxfRay straight,
                            out _
                        )
                    )
                    {
                        if (curved != null)
                        {
                            pieces.Add((curved, true, atStart));
                        }

                        if (straight != null)
                        {
                            pieces.Add((straight, true, atStart));
                        }
                    }
                }
            }

            GeoPoint2 bestCentre = default;
            GeoPoint2 bestF1 = default;
            GeoPoint2 bestF2 = default;
            bool bestIsExt = false;
            bool bestExtStart = false;
            double bestScore = double.PositiveInfinity;
            bool found = false;

            if (radius <= tol.EqualPoint)
            {
                DxfCurve otherInf = InfiniteCurveOf(other, z);

                foreach ((DxfCurve piece, bool isExt, bool extStart) in pieces)
                {
                    IReadOnlyList<GeoPoint3> hits;

                    try
                    {
                        hits = piece.IntersectWith(otherInf, DxfIntersect.OnBothOperands);
                    }
                    catch (Exception exception)
                        when (exception is InvalidOperationException || exception is ArgumentException)
                    {
                        continue;
                    }

                    foreach (GeoPoint3 hit in hits)
                    {
                        GeoPoint2 pt = P2(hit);
                        double score = (pt - splinePick).Length + (pt - otherPick).Length;

                        if (
                            score < bestScore - tol.EqualPoint
                            || (Math.Abs(score - bestScore) <= tol.EqualPoint && (!found || TieBefore(pt, bestF1, tol)))
                        )
                        {
                            bestScore = score;
                            bestCentre = pt;
                            bestF1 = pt;
                            bestF2 = pt;
                            bestIsExt = isExt;
                            bestExtStart = extStart;
                            found = true;
                        }
                    }
                }

                if (!found)
                {
                    c.Write(CadTexts.Get("cmd.fillet.the-objects-do-not-meet"));
                    return false;
                }
            }
            else
            {
                double[] sides = { radius, -radius };

                foreach (double s2 in sides)
                {
                    Shape movedOther = otherShape.Moved(s2, tol);

                    if (movedOther == null)
                    {
                        continue;
                    }

                    DxfCurve otherOffsetCurve = movedOther.ToInfiniteCurve(z);

                    foreach ((DxfCurve piece, bool isExt, bool extStart) in pieces)
                    {
                        if (piece is DxfRay ray)
                        {
                            GeoPoint2 rBase = P2(ray.BasePoint);
                            GeoVector2 rDir = new GeoVector2(ray.UnitDir.X, ray.UnitDir.Y);
                            double rLen = rDir.Length;

                            if (!(rLen > tol.EqualVector))
                            {
                                continue;
                            }

                            rDir /= rLen;
                            Shape rayShape = Shape.Line(rBase, rDir);

                            foreach (double s1 in sides)
                            {
                                Shape movedRay = rayShape.Moved(s1, tol);

                                foreach (GeoPoint2 cand in movedRay.Crossings(movedOther, tol))
                                {
                                    if (!rayShape.TryFoot(cand, tol, out GeoPoint2 f1))
                                    {
                                        continue;
                                    }

                                    if (Dot(f1 - rBase, rDir) < -tol.EqualPoint)
                                    {
                                        continue;
                                    }

                                    if (!otherShape.TryFoot(cand, tol, out GeoPoint2 f2))
                                    {
                                        continue;
                                    }

                                    ConsiderSplineCandidate(
                                        c,
                                        cand,
                                        f1,
                                        rDir,
                                        f2,
                                        other,
                                        radius,
                                        isExt,
                                        extStart,
                                        splinePick,
                                        otherPick,
                                        tol,
                                        ref found,
                                        ref bestScore,
                                        ref bestCentre,
                                        ref bestF1,
                                        ref bestF2,
                                        ref bestIsExt,
                                        ref bestExtStart
                                    );
                                }
                            }
                        }
                        else if (piece is DxfSpline sp)
                        {
                            foreach (double s1 in sides)
                            {
                                IReadOnlyList<DxfCurve> offsets;

                                try
                                {
                                    offsets = sp.GetOffsetCurvesGivenPlaneNormal(new GeoVector3(0.0, 0.0, 1.0), s1);
                                }
                                catch (Exception exception)
                                    when (exception is InvalidOperationException || exception is ArgumentException)
                                {
                                    continue;
                                }

                                foreach (DxfCurve offsetSp in offsets)
                                {
                                    IReadOnlyList<GeoPoint3> hits;

                                    try
                                    {
                                        hits = offsetSp.IntersectWith(otherOffsetCurve, DxfIntersect.OnBothOperands);
                                    }
                                    catch (Exception exception)
                                        when (exception is InvalidOperationException || exception is ArgumentException)
                                    {
                                        continue;
                                    }

                                    foreach (GeoPoint3 hit in hits)
                                    {
                                        GeoPoint2 cand = P2(hit);

                                        if (
                                            !TryRefineSplineFillet(
                                                sp,
                                                cand,
                                                radius,
                                                movedOther,
                                                otherShape,
                                                isExt,
                                                extStart,
                                                splinePick,
                                                tol,
                                                out GeoPoint2 refinedCentre,
                                                out GeoPoint2 f1,
                                                out GeoVector2 arr1,
                                                out GeoPoint2 f2
                                            )
                                        )
                                        {
                                            continue;
                                        }

                                        ConsiderSplineCandidate(
                                            c,
                                            refinedCentre,
                                            f1,
                                            arr1,
                                            f2,
                                            other,
                                            radius,
                                            isExt,
                                            extStart,
                                            splinePick,
                                            otherPick,
                                            tol,
                                            ref found,
                                            ref bestScore,
                                            ref bestCentre,
                                            ref bestF1,
                                            ref bestF2,
                                            ref bestIsExt,
                                            ref bestExtStart
                                        );
                                    }
                                }
                            }
                        }
                    }
                }

                if (!found)
                {
                    c.Write(CadTexts.Get("cmd.fillet.fillet-radius-is-too-large"));
                    return false;
                }
            }

            DxfArc round = null;

            if (radius > tol.EqualPoint)
            {
                double start = Math.Atan2(bestF1.Y - bestCentre.Y, bestF1.X - bestCentre.X);
                double end = Math.Atan2(bestF2.Y - bestCentre.Y, bestF2.X - bestCentre.X);

                if (Turn(end - start) > Math.PI)
                {
                    double swap = start;
                    start = end;
                    end = swap;
                }

                if (Turn(end - start) <= AngleEpsilon)
                {
                    return false;
                }

                round = Current(
                    c,
                    new DxfArc(new GeoPoint3(bestCentre.X, bestCentre.Y, z), radius, Turn(start), Turn(end))
                );
                SameLayer(round, a, b);
            }
            else if (!trim)
            {
                return false;
            }

            if (!trim)
            {
                return Write(c, new List<Trimmed>(), round, preview, PlaceTaken(a, b));
            }

            Trimmed endOther;

            if (other is DxfLine otherLine && radius > tol.EqualPoint)
            {
                GeoVector2 lineVec = P2(otherLine.EndPoint) - P2(otherLine.StartPoint);
                GeoVector2 lineDir = lineVec / lineVec.Length;
                GeoVector2 keptWay = Dot(bestF2 - bestF1, lineDir) >= 0.0 ? lineDir : lineDir * -1.0;
                endOther = KeepsRoom(otherLine, bestF2, keptWay, 0.0, c)
                    ? Trimmed.Line(otherLine, bestF2, keptWay, bestF2)
                    : null;
            }
            else
            {
                endOther = otherShape.TrimTo(other, bestF2, otherPick, tol);
            }

            if (endOther == null)
            {
                c.Write(CadTexts.Get("cmd.fillet.fillet-radius-is-too-large"));
                return false;
            }

            DxfSpline updatedSpline = BuildUpdatedSpline(spline, bestIsExt, bestExtStart, bestF1, splinePick, z, tol);

            if (updatedSpline == null)
            {
                c.Write(CadTexts.Get("cmd.fillet.fillet-radius-is-too-large"));
                return false;
            }

            if (preview != null)
            {
                preview.Add(updatedSpline);

                if (endOther != Trimmed.Whole)
                {
                    var otherCopy = (DxfEntity)other.Clone();
                    endOther.Apply(otherCopy);
                    preview.Add(otherCopy);
                }

                if (round != null)
                {
                    preview.Add(round);
                }

                return true;
            }

            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.Reshaped, splineHandle, c.Command.Name),
            };

            if (endOther != Trimmed.Whole)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, endOther.Handle, c.Command.Name));
            }

            return c.Apply(planned, s =>
            {
                CadSpace space = s.Document.FindSpace(splineHandle) ?? s.Document.WorkingSpace;
                s.Document.FindEntity(splineHandle).HandOverTo(updatedSpline, true, true);

                if (endOther != Trimmed.Whole)
                {
                    endOther.Apply(s.Document.FindEntity(endOther.Handle));
                }

                if (round != null)
                {
                    TakePlace(c, s, space, PlaceTaken(a, b), round);
                }
            }).Succeeded;
        }

        private static void ConsiderSplineCandidate(
            CadCommandContext c,
            GeoPoint2 centre,
            GeoPoint2 f1,
            GeoVector2 arr1,
            GeoPoint2 f2,
            DxfEntity other,
            double radius,
            bool isExt,
            bool extStart,
            GeoPoint2 splinePick,
            GeoPoint2 otherPick,
            Tolerance tol,
            ref bool found,
            ref double bestScore,
            ref GeoPoint2 bestCentre,
            ref GeoPoint2 bestF1,
            ref GeoPoint2 bestF2,
            ref bool bestIsExt,
            ref bool bestExtStart
        )
        {
            if ((f1 - f2).Length <= tol.EqualPoint)
            {
                return;
            }

            // Verify smooth tangent continuation from the kept part of the spline into a convex fillet arc (sweep <= pi).
            GeoVector2 rad1 = (f1 - centre) / radius;
            GeoVector2 ccw1 = new GeoVector2(-rad1.Y, rad1.X);
            double tanDot = Dot(ccw1, arr1);

            if (Math.Abs(tanDot) < 0.95)
            {
                return;
            }

            bool ccw = tanDot > 0.0;
            double a1 = Math.Atan2(f1.Y - centre.Y, f1.X - centre.X);
            double a2 = Math.Atan2(f2.Y - centre.Y, f2.X - centre.X);
            double sweep = ccw ? Turn(a2 - a1) : Turn(a1 - a2);

            if (sweep <= AngleEpsilon || sweep > Math.PI + AngleEpsilon)
            {
                return;
            }

            if (other is DxfLine otherLine)
            {
                GeoVector2 rad2 = (f2 - centre) / radius;
                GeoVector2 dep2 = ccw ? new GeoVector2(-rad2.Y, rad2.X) : new GeoVector2(rad2.Y, -rad2.X);

                if (!KeepsRoom(otherLine, f2, dep2, 0.0, c))
                {
                    return;
                }

                // AutoCAD places the fillet arc on the same side of the line as the picked point on the spline.
                GeoPoint2 lp0 = P2(otherLine.StartPoint);
                GeoVector2 ldir = P2(otherLine.EndPoint) - lp0;
                double pickSide = (splinePick.X - lp0.X) * ldir.Y - (splinePick.Y - lp0.Y) * ldir.X;
                double centreSide = (centre.X - lp0.X) * ldir.Y - (centre.Y - lp0.Y) * ldir.X;

                if (Math.Abs(pickSide) > tol.EqualPoint * ldir.Length && pickSide * centreSide < 0.0)
                {
                    return;
                }
            }

            double score = (f1 - splinePick).Length + (f2 - otherPick).Length;

            if (
                score < bestScore - tol.EqualPoint
                || (Math.Abs(score - bestScore) <= tol.EqualPoint && (!found || TieBefore(centre, bestCentre, tol)))
            )
            {
                found = true;
                bestScore = score;
                bestCentre = centre;
                bestF1 = f1;
                bestF2 = f2;
                bestIsExt = isExt;
                bestExtStart = extStart;
            }
        }

        /// <summary>Refines a spline fillet centre from the offset intersection using 1D secant steps along the spline parameter.</summary>
        private static bool TryRefineSplineFillet(
            DxfSpline sp,
            GeoPoint2 initialCentre,
            double radius,
            Shape movedOther,
            Shape otherShape,
            bool isExt,
            bool extStart,
            GeoPoint2 splinePick,
            Tolerance tol,
            out GeoPoint2 centre,
            out GeoPoint2 f1,
            out GeoVector2 arr1,
            out GeoPoint2 f2
        )
        {
            centre = initialCentre;
            f1 = default;
            arr1 = default;
            f2 = default;
            double z = sp.StartPoint.Z;
            GeoPoint3 closest = sp.GetClosestPointTo(new GeoPoint3(initialCentre.X, initialCentre.Y, z), false);
            double t = sp.GetParameterAtPoint(closest);
            double tMin = sp.StartParam;
            double tMax = sp.EndParam;
            double normalSign = 1.0;

            GeoPoint2 q0 = P2(closest);
            GeoVector3 d0 = sp.GetFirstDerivative(t);
            GeoVector2 tan0 = new GeoVector2(d0.X, d0.Y);

            if (!(tan0.Length > 1E-12))
            {
                return false;
            }

            tan0 /= tan0.Length;
            GeoVector2 n0 = new GeoVector2(-tan0.Y, tan0.X);

            if (Dot(initialCentre - q0, n0) < 0.0)
            {
                normalSign = -1.0;
            }

            Func<double, double> eval = u =>
            {
                double clamped = Math.Max(tMin, Math.Min(tMax, u));
                GeoPoint2 q = P2(sp.GetPointAtParameter(clamped));
                GeoVector3 dv = sp.GetFirstDerivative(clamped);
                GeoVector2 tan = new GeoVector2(dv.X, dv.Y);
                double len = tan.Length;

                if (!(len > 1E-12))
                {
                    return double.NaN;
                }

                tan /= len;
                GeoPoint2 p = q + new GeoVector2(-tan.Y, tan.X) * (normalSign * radius);
                return movedOther.SignedDistance(p);
            };

            double span = Math.Max(1E-6, (tMax - tMin) * 1E-5);
            double tPrev = Math.Max(tMin, Math.Min(tMax, t - span));
            double fPrev = eval(tPrev);
            double fCur = eval(t);

            for (int iter = 0; iter < 8 && !double.IsNaN(fCur) && Math.Abs(fCur) > 1E-9; iter++)
            {
                double df = fCur - fPrev;

                if (Math.Abs(df) <= 1E-14)
                {
                    break;
                }

                double step = fCur * (t - tPrev) / df;
                double tNext = Math.Max(tMin, Math.Min(tMax, t - step));
                tPrev = t;
                fPrev = fCur;
                t = tNext;
                fCur = eval(t);
            }

            if (double.IsNaN(fCur) || Math.Abs(fCur) > Math.Max(0.05, 50.0 * tol.EqualPoint))
            {
                return false;
            }

            f1 = P2(sp.GetPointAtParameter(t));
            GeoVector3 finalDv = sp.GetFirstDerivative(t);
            GeoVector2 finalTan = new GeoVector2(finalDv.X, finalDv.Y);

            if (!(finalTan.Length > 1E-12))
            {
                return false;
            }

            finalTan /= finalTan.Length;

            if (isExt)
            {
                // Extension curve runs outwards from the spline end.
                arr1 = finalTan;
            }
            else
            {
                GeoPoint3 pickOnSp = sp.GetClosestPointTo(new GeoPoint3(splinePick.X, splinePick.Y, z), false);
                double tPick = sp.GetParameterAtPoint(pickOnSp);
                arr1 = tPick <= t ? finalTan : finalTan * -1.0;
            }

            centre = f1 + new GeoVector2(-finalTan.Y, finalTan.X) * (normalSign * radius);
            return otherShape.TryFoot(centre, tol, out f2);
        }

        private static DxfSpline BuildUpdatedSpline(
            DxfSpline spline,
            bool isExt,
            bool extStart,
            GeoPoint2 foot,
            GeoPoint2 splinePick,
            double z,
            Tolerance tol
        )
        {
            if (isExt)
            {
                var extended = (DxfSpline)spline.Clone();

                try
                {
                    extended.Extend(extStart, new GeoPoint3(foot.X, foot.Y, z));
                    return extended;
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    return null;
                }
            }

            try
            {
                GeoPoint3 onCurve = spline.GetClosestPointTo(new GeoPoint3(foot.X, foot.Y, z), false);
                double param = spline.GetParameterAtPoint(onCurve);

                if (param <= spline.StartParam + 1E-9 || param >= spline.EndParam - 1E-9)
                {
                    return (DxfSpline)spline.Clone();
                }

                IReadOnlyList<DxfCurve> pieces = spline.GetSplitCurves(new[] { param });

                if (pieces.Count < 2)
                {
                    return null;
                }

                GeoPoint3 pick3 = new GeoPoint3(splinePick.X, splinePick.Y, z);
                DxfSpline best = null;
                double bestDist = double.PositiveInfinity;

                foreach (DxfCurve piece in pieces)
                {
                    if (!(piece is DxfSpline candidate))
                    {
                        continue;
                    }

                    double d = (candidate.GetClosestPointTo(pick3, false) - pick3).Length;

                    if (d < bestDist - 1E-12)
                    {
                        bestDist = d;
                        best = candidate;
                    }
                }

                if (best != null)
                {
                    best.SetPropertiesFrom(spline);
                }

                return best;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return null;
            }
        }

        private static DxfCurve InfiniteCurveOf(DxfEntity entity, double z)
        {
            var unitZ = new GeoVector3(0.0, 0.0, 1.0);

            switch (entity)
            {
                case DxfLine line:
                    GeoVector2 dir = P2(line.EndPoint) - P2(line.StartPoint);
                    return new DxfXline
                    {
                        BasePoint = new GeoPoint3(line.StartPoint.X, line.StartPoint.Y, z),
                        UnitDir = new GeoVector3(dir.X, dir.Y, 0.0),
                    };
                case DxfArc arc:
                    return new DxfCircle(new GeoPoint3(arc.Center.X, arc.Center.Y, z), unitZ, arc.Radius);
                default:
                    var circle = (DxfCircle)entity;
                    return new DxfCircle(new GeoPoint3(circle.Center.X, circle.Center.Y, z), unitZ, circle.Radius);
            }
        }

        /// <summary>A change of one object a fillet or a chamfer trims: a line's end moved, or an arc's angles set.</summary>
        private sealed class Trimmed
        {
            private readonly bool _isArc;
            private readonly bool _moveStart;
            private readonly GeoPoint2 _to;
            private readonly double _start;
            private readonly double _end;

            public Trimmed(string handle, bool moveStart, GeoPoint2 to)
            {
                Handle = handle;
                _moveStart = moveStart;
                _to = to;
            }

            private Trimmed(string handle, double start, double end)
            {
                Handle = handle;
                _isArc = true;
                _start = start;
                _end = end;
            }

            public string Handle { get; }

            /// <summary>Gets the change of a circle, which a fillet leaves whole, as AutoCAD leaves it.</summary>
            public static Trimmed Whole { get; } = new Trimmed(null, false, default);

            /// <summary>A line trimmed or run on to a point, the end on the side of the corner away from the way kept moved.</summary>
            public static Trimmed Line(DxfLine line, GeoPoint2 corner, GeoVector2 way, GeoPoint2 to)
            {
                bool moveStart = Dot(P2(line.StartPoint) - corner, way) < Dot(P2(line.EndPoint) - corner, way);
                return new Trimmed(line.Handle, moveStart, to);
            }

            /// <summary>An arc given new angles, counter-clockwise in the world.</summary>
            public static Trimmed Arc(string handle, double start, double end) => new Trimmed(handle, start, end);

            public void Apply(DxfEntity entity)
            {
                if (_isArc)
                {
                    var arc = (DxfArc)entity;

                    if (arc.Normal.Z < 0.0)
                    {
                        // About a normal pointing down the arc runs the other way and its plane's x is the world's -x.
                        arc.StartAngle = Turn(Math.PI - _end);
                        arc.EndAngle = Turn(Math.PI - _start);
                    }
                    else
                    {
                        arc.StartAngle = Turn(_start);
                        arc.EndAngle = Turn(_end);
                    }

                    return;
                }

                var line = (DxfLine)entity;

                if (_moveStart)
                {
                    line.StartPoint = new GeoPoint3(_to.X, _to.Y, line.StartPoint.Z);
                }
                else
                {
                    line.EndPoint = new GeoPoint3(_to.X, _to.Y, line.EndPoint.Z);
                }
            }
        }

        /// <summary>A shape a fillet touches: a line run on both ways, or the circle of an arc or of a circle.</summary>
        private sealed class Shape
        {
            private GeoPoint2 _point;
            private GeoVector2 _way;
            private double _radius;
            private bool _isLine;
            private bool _isArc;
            private double _start;
            private double _end;

            public static Shape Line(GeoPoint2 point, GeoVector2 unitDir) =>
                new Shape
                {
                    _isLine = true,
                    _point = point,
                    _way = unitDir,
                };

            public static Shape Circle(GeoPoint2 centre, double radius) =>
                new Shape { _point = centre, _radius = radius };

            public DxfCurve ToInfiniteCurve(double z) =>
                _isLine
                    ? (DxfCurve)
                        new DxfXline
                        {
                            BasePoint = new GeoPoint3(_point.X, _point.Y, z),
                            UnitDir = new GeoVector3(_way.X, _way.Y, 0.0),
                        }
                    : new DxfCircle(new GeoPoint3(_point.X, _point.Y, z), new GeoVector3(0.0, 0.0, 1.0), _radius);

            public double SignedDistance(GeoPoint2 at) =>
                _isLine ? (at.X - _point.X) * (-_way.Y) + (at.Y - _point.Y) * _way.X : (at - _point).Length - _radius;

            public static Shape Of(DxfEntity entity)
            {
                switch (entity)
                {
                    case DxfLine line:
                        GeoVector2 way = P2(line.EndPoint) - P2(line.StartPoint);

                        if (!(way.Length > 0.0))
                        {
                            return null;
                        }

                        return new Shape
                        {
                            _isLine = true,
                            _point = P2(line.StartPoint),
                            _way = way / way.Length,
                        };
                    case DxfArc arc:
                        bool down = arc.Normal.Z < 0.0;
                        return new Shape
                        {
                            _point = P2(arc.Center),
                            _radius = arc.Radius,
                            _isArc = true,
                            _start = down ? Turn(Math.PI - arc.EndAngle) : arc.StartAngle,
                            _end = down ? Turn(Math.PI - arc.StartAngle) : arc.EndAngle,
                        };
                    default:
                        var circle = (DxfCircle)entity;
                        return new Shape { _point = P2(circle.Center), _radius = circle.Radius };
                }
            }

            /// <summary>
            /// The shape moved a distance across: a line to its left, a circle's radius grown; null where nothing is left. A circle
            /// shrunk past nought is, with <paramref name="enclosing"/>, the circle of the radius it is short of, where the centres
            /// of the circles that enclose it lie.
            /// </summary>
            public Shape Moved(double distance, Tolerance tolerance, bool enclosing = false)
            {
                if (_isLine)
                {
                    return new Shape
                    {
                        _isLine = true,
                        _point = _point + new GeoVector2(-_way.Y, _way.X) * distance,
                        _way = _way,
                    };
                }

                double radius = enclosing ? Math.Abs(_radius + distance) : _radius + distance;
                return radius > tolerance.EqualPoint ? new Shape { _point = _point, _radius = radius } : null;
            }

            /// <summary>
            /// The point of the shape nearest a point; false for the centre of a circle, which has none. With a
            /// <paramref name="touching"/> radius above nought, the point of a circle that a circle of that radius about
            /// <paramref name="at"/> touches it at, which is the point farthest from <paramref name="at"/> where that circle
            /// encloses it.
            /// </summary>
            public bool TryFoot(GeoPoint2 at, Tolerance tolerance, out GeoPoint2 foot, double touching = 0.0)
            {
                if (_isLine)
                {
                    foot = _point + _way * Dot(at - _point, _way);
                    return true;
                }

                GeoVector2 out1 = at - _point;
                double length = out1.Length;
                foot = default;

                if (length <= tolerance.EqualPoint)
                {
                    return false;
                }

                foot = _point + out1 * (_radius / length);

                if (
                    touching > 0.0
                    && Math.Abs(length + _radius - touching) < Math.Abs(Math.Abs(length - _radius) - touching)
                )
                {
                    foot = _point - out1 * (_radius / length);
                }

                return true;
            }

            /// <summary>Where two shapes cross, in a fixed order.</summary>
            public List<GeoPoint2> Crossings(Shape other, Tolerance tolerance)
            {
                var found = new List<GeoPoint2>();

                if (_isLine && other._isLine)
                {
                    double cross = _way.X * other._way.Y - _way.Y * other._way.X;

                    if (Math.Abs(cross) > tolerance.EqualVector)
                    {
                        GeoVector2 gap = other._point - _point;
                        found.Add(_point + _way * ((gap.X * other._way.Y - gap.Y * other._way.X) / cross));
                    }

                    return found;
                }

                if (_isLine || other._isLine)
                {
                    Shape line = _isLine ? this : other;
                    Shape circle = _isLine ? other : this;
                    GeoPoint2 foot = line._point + line._way * Dot(circle._point - line._point, line._way);
                    double off = (circle._point - foot).Length;

                    if (off > circle._radius + tolerance.EqualPoint)
                    {
                        return found;
                    }

                    double half = Math.Sqrt(Math.Max(0.0, circle._radius * circle._radius - off * off));
                    found.Add(foot - line._way * half);

                    if (half > tolerance.EqualPoint)
                    {
                        found.Add(foot + line._way * half);
                    }

                    return found;
                }

                GeoVector2 between = other._point - _point;
                double d = between.Length;

                if (
                    d <= tolerance.EqualPoint
                    || d > _radius + other._radius + tolerance.EqualPoint
                    || d < Math.Abs(_radius - other._radius) - tolerance.EqualPoint
                )
                {
                    return found;
                }

                double a = (_radius * _radius - other._radius * other._radius + d * d) / (2.0 * d);
                double h = Math.Sqrt(Math.Max(0.0, _radius * _radius - a * a));
                GeoVector2 unit = between / d;
                GeoPoint2 mid = _point + unit * a;
                var across = new GeoVector2(-unit.Y, unit.X);
                found.Add(mid - across * h);

                if (h > tolerance.EqualPoint)
                {
                    found.Add(mid + across * h);
                }

                return found;
            }

            /// <summary>
            /// The change trimming the object to a point keeps the part picked with: a line its end beyond the point on the pick's
            /// side, an arc the shortest run from the point to one of its ends that holds the pick; a circle is left whole.
            /// Null where nothing would be left.
            /// </summary>
            public Trimmed TrimTo(DxfEntity entity, GeoPoint2 at, GeoPoint2 pick, Tolerance tolerance)
            {
                if (!_isLine && !_isArc)
                {
                    return Trimmed.Whole;
                }

                if (_isLine)
                {
                    var line = (DxfLine)entity;
                    GeoPoint2 start = P2(line.StartPoint);
                    GeoPoint2 end = P2(line.EndPoint);
                    GeoVector2 way = Toward(at, _way, pick, start, end);
                    double reach = Math.Max(Dot(start - at, way), Dot(end - at, way));
                    return reach > tolerance.EqualPoint ? Trimmed.Line(line, at, way, at) : null;
                }

                double t = Turn(Math.Atan2(at.Y - _point.Y, at.X - _point.X));
                double p = Turn(Math.Atan2(pick.Y - _point.Y, pick.X - _point.X));
                double origSweep = Turn(_end - _start);

                // A pick slightly past either end within the pick box belongs to that end of the arc.
                if (Turn(p - _start) > origSweep)
                {
                    p = Turn(p - _end) <= Turn(_start - p) ? _end : _start;
                }

                double least = 2.0 * Math.PI - AngleEpsilon;
                Trimmed best = null;

                // The run from the point to the end, keeping the end; or from the start to the point, keeping the start.
                foreach (bool keepEnd in new[] { true, false })
                {
                    double a0 = keepEnd ? t : _start;
                    double a1 = keepEnd ? _end : t;
                    double sweep = Turn(a1 - a0);

                    if (sweep <= AngleEpsilon || sweep >= least || Turn(p - a0) > sweep + AngleEpsilon)
                    {
                        continue;
                    }

                    least = sweep;
                    best = Trimmed.Arc(entity.Handle, a0, a1);
                }

                return best;
            }
        }
    }
}
