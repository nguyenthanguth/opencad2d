using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The basic commands of AutoCAD 2021's acad.pgp the presenter lacked: DIVIDE and MEASURE, DIMCENTER, COLOR and -COLOR,
    /// LWEIGHT and -LWEIGHT, REDRAW, REDRAWALL, REGENALL, and ISOLATEOBJECTS, HIDEOBJECTS and UNISOLATEOBJECTS; each asks
    /// AutoCAD's prompts, checked in its console, and makes one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        // AutoCAD's lineweights, in hundredths of a millimetre, as -LWEIGHT ? lists them.
        private static readonly int[] Lineweights =
        {
            0,
            5,
            9,
            13,
            15,
            18,
            20,
            25,
            30,
            35,
            40,
            50,
            53,
            60,
            70,
            80,
            90,
            100,
            106,
            120,
            140,
            158,
            200,
            211,
        };

        private static void AddPgpBasicsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("REDRAW", Redraw));
            registry.Add(new CadCommand("REDRAWALL", Redraw));
            registry.Add(new CadCommand("REGENALL", RegenAll));
            registry.Add(new CadCommand("COLOR", Color));
            registry.Add(
                new CadCommand("-COLOR", c =>
                    CurrentColorAsked(c, CadTexts.Get("cmd.pgp-basics.enter-default-object-color"), ColorOffered)
                )
            );
            registry.Add(new CadCommand("LWEIGHT", Lineweight));
            registry.Add(new CadCommand("-LWEIGHT", LineweightTyped));
            registry.Add(new CadCommand("DIVIDE", c => DivideOrMeasure(c, false)));
            registry.Add(new CadCommand("MEASURE", c => DivideOrMeasure(c, true)));
            registry.Add(new CadCommand("DIMCENTER", DimCenter));
            registry.Add(new CadCommand("ISOLATEOBJECTS", c => IsolateOrHide(c, true), true));
            registry.Add(new CadCommand("HIDEOBJECTS", c => IsolateOrHide(c, false), true));
            registry.Add(new CadCommand("UNISOLATEOBJECTS", Unisolate));
        }

        /// <summary>REDRAW and REDRAWALL: the window draws every change as it is made, so nothing is left to draw but the vectors <c>grdraw</c> put on the screen, which it takes off; AutoCAD says nothing either.</summary>
        private static IEnumerable<CadPrompt> Redraw(CadCommandContext c)
        {
            c.Session.ClearTemporaryGraphics();
            yield break;
        }

        /// <summary>COLOR: the window's Select Color dialog for the colour of new objects; with no window, -COLOR's prompt.</summary>
        private static IEnumerable<CadPrompt> Color(CadCommandContext c) =>
            c.Session.Request("COLOR")
                ? Array.Empty<CadPrompt>()
                : CurrentColorAsked(c, CadTexts.Get("cmd.pgp-basics.enter-default-object-color"), ColorOffered);

        /// <summary>The colour of new objects as -COLOR offers it: BYLAYER, BYBLOCK, "1 (red)" for the seven named, else the index.</summary>
        private static string ColorOffered(DxfColor color)
        {
            string name = CadPropertyEditor.ColorName(color);

            if (color.IsByLayer || color.IsByBlock)
            {
                return name.ToUpperInvariant();
            }

            if (color.IsByColor)
            {
                return name;
            }

            return color.ColorIndex >= 1 && color.ColorIndex <= 7
                ? color.ColorIndex.ToString(CultureInfo.InvariantCulture) + " (" + name.ToLowerInvariant() + ")"
                : name;
        }

        /// <summary>LWEIGHT: the window's Lineweight Settings dialog; with no window, -LWEIGHT's prompt.</summary>
        private static IEnumerable<CadPrompt> Lineweight(CadCommandContext c) =>
            c.Session.Request("LWEIGHT") ? Array.Empty<CadPrompt>() : LineweightTyped(c);

        /// <summary>
        /// -LWEIGHT: the lineweight of new objects ($CELWEIGHT), as AutoCAD 2021 asks it: ByLayer, ByBlock, Default or a width
        /// in millimetres (LWUNITS = 1) or inches (LWUNITS = 0), rounded to the nearest of AutoCAD's with a word where it is
        /// not one ("0.33" gives 0.35 mm); ? lists them. One undo step; Enter keeps it.
        /// </summary>
        private static IEnumerable<CadPrompt> LineweightTyped(CadCommandContext c)
        {
            DxfLineWeight old = c.Database.Celweight;
            bool inches = LineweightsInInches(c.Session);
            c.Write(CadTexts.Format("cmd.pgp-basics.current-lineweight", LineweightShown(old, inches)));

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.pgp-basics.enter-default-lineweight-for-new-objects"),
                    new[] { "?" },
                    null
                );

                if (c.Input.Is("?"))
                {
                    if (inches)
                    {
                        c.Write("ByLayer ByBlock  Default"); // not translated: the keywords the prompt takes
                        c.Write(" 0.000\"  0.002\"   0.004\"     0.005\"  0.006\"   0.007\"");
                        c.Write(" 0.008\"  0.010\"   0.012\"     0.014\"  0.016\"   0.020\"");
                        c.Write(" 0.021\"  0.024\"   0.028\"     0.031\"  0.035\"   0.039\"");
                        c.Write(" 0.042\"  0.047\"   0.055\"     0.062\"  0.079\"   0.083\"");
                    }
                    else
                    {
                        c.Write("ByLayer   ByBlock      Default"); // not translated: the keywords the prompt takes
                        c.Write("0.00 mm 0.05 mm  0.09 mm    0.13 mm 0.15 mm  0.18 mm"); // not translated: weights
                        c.Write("0.20 mm 0.25 mm  0.30 mm    0.35 mm 0.40 mm  0.50 mm"); // not translated: weights
                        c.Write("0.53 mm 0.60 mm  0.70 mm    0.80 mm 0.90 mm  1.00 mm"); // not translated: weights
                        c.Write("1.06 mm 1.20 mm  1.40 mm    1.58 mm 2.00 mm  2.11 mm"); // not translated: weights
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim().TrimStart('_');

                if (!ChangeWeight(c, typed, out DxfLineWeight weight))
                {
                    continue;
                }

                if (weight != old)
                {
                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(
                                CadEditRecordKind.SettingChanged,
                                null,
                                "$CELWEIGHT",
                                ((int)old).ToString(CultureInfo.InvariantCulture),
                                ((int)weight).ToString(CultureInfo.InvariantCulture)
                            ),
                        },
                        s => s.Database.Celweight = weight
                    );
                }

                yield break;
            }
        }

        /// <summary>Whether LWUNITS is 0 (inches); 1 (millimetres) by default.</summary>
        private static bool LineweightsInInches(CadCommandSession session) =>
            (int)Kept(session, LineweightUnitsKey, 1.0) == 0;

        /// <summary>AutoCAD's 3-decimal inch width corresponding to a lineweight in hundredths of a millimetre.</summary>
        private static double LineweightInches(int hundredths) =>
            Math.Round(hundredths / 2540.0, 3, MidpointRounding.AwayFromZero);

        /// <summary>
        /// A lineweight formatted in the active LWUNITS: BYLAYER/ByLayer, BYBLOCK/ByBlock, Default, None for 0,
        /// else "0.35 mm" (LWUNITS = 1) or " 0.012\"" (LWUNITS = 0).
        /// </summary>
        private static string LineweightShown(DxfLineWeight weight, bool inches = false, bool titleBy = false)
        {
            switch (weight)
            {
                case DxfLineWeight.ByLayer:
                    return titleBy ? "ByLayer" : "BYLAYER";
                case DxfLineWeight.ByBlock:
                    return titleBy ? "ByBlock" : "BYBLOCK";
                case DxfLineWeight.ByLineWeightDefault:
                    return "Default";
                case DxfLineWeight.LineWeight000:
                    return "None";
                default:
                    return inches
                        ? " " + LineweightInches((int)weight).ToString("0.000", CultureInfo.InvariantCulture) + "\""
                        : ((int)weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm";
            }
        }

        /// <summary>A lineweight formatted for the rounding notice ("0.00 mm" or " 0.000\"" for zero).</summary>
        private static string LineweightRoundedText(DxfLineWeight weight, bool inches) =>
            weight == DxfLineWeight.LineWeight000 ? (inches ? " 0.000\"" : "0.00 mm") : LineweightShown(weight, inches);

        /// <summary>Prompt message for -LAYER / VPLAYER LWeight in the active LWUNITS.</summary>
        private static string LineweightPromptRange(bool inches) =>
            inches
                ? CadTexts.Get("cmd.pgp-basics.enter-lineweight-0-0-0-08")
                : CadTexts.Get("cmd.pgp-basics.enter-lineweight-0-0mm-2-11mm");

        /// <summary>Lineweight label in -LAYER LWeight's layer-list prompt ("Default", "0.30mm", or "0.01\"").</summary>
        private static string LineweightLayerPromptLabel(DxfLineWeight weight, bool inches) =>
            weight == DxfLineWeight.ByLineWeightDefault ? "Default" // not translated: a keyword of the prompt
            : inches ? ((int)weight / 2540.0).ToString("0.00", CultureInfo.InvariantCulture) + "\""
            : ((int)weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "mm";

        /// <summary>Lineweight column in -LAYER ? ("  Default", " 0.300 mm.", or " 0.012 \".").</summary>
        private static string LineweightLayerRow(DxfLineWeight weight, bool inches) =>
            weight == DxfLineWeight.ByLineWeightDefault || (int)weight < 0 ? "  Default"
            : inches ? " " + LineweightInches((int)weight).ToString("0.000", CultureInfo.InvariantCulture) + " \"."
            : " " + ((int)weight / 100.0).ToString("0.000", CultureInfo.InvariantCulture) + " mm.";

        /// <summary>The lineweight of AutoCAD's nearest a width in hundredths of a millimetre; the thinner of two as near.</summary>
        internal static int NearestLineweight(double hundredths)
        {
            int best = Lineweights[0];

            foreach (int weight in Lineweights)
            {
                if (Math.Abs(weight - hundredths) < Math.Abs(best - hundredths))
                {
                    best = weight;
                }
            }

            return best;
        }

        /// <summary>
        /// DIVIDE and MEASURE, as AutoCAD 2021's: points (or a block, turned along the curve unless told not to) at equal
        /// lengths along a line, arc, circle, ellipse, polyline or spline. DIVIDE puts one between each of the segments asked
        /// for, 2 to 32767, and on a closed curve one at its start too; MEASURE steps the length given from the end nearest
        /// the pick, from the start of a closed curve, a circle from angle nought, and says "Object isn't that long." where the
        /// length is past the curve. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> DivideOrMeasure(CadCommandContext c, bool measure)
        {
            yield return CadPrompt
                .ForEntity(
                    measure
                        ? CadTexts.Get("cmd.pgp-basics.select-object-to-measure")
                        : CadTexts.Get("cmd.pgp-basics.select-object-to-divide")
                )
                .EndingOnNumber();

            if (c.Input.Kind != CadInputKind.Selection)
            {
                if (c.Input.Kind == CadInputKind.Text)
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                }

                yield break;
            }

            GeoPoint2? pickedAt = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;
            DxfEntity entity = c.Document.FindEntity(c.Input.Handles[0]);

            if (entity != null && CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                yield break;
            }

            var curve = entity as DxfCurve;
            double total = curve == null || curve is DxfXline || curve is DxfRay ? 0.0 : CurveLength(curve);

            if (!(total > 0.0))
            {
                c.Write(
                    measure
                        ? CadTexts.Get("cmd.pgp-basics.cannot-measure-that-object-invalid")
                        : CadTexts.Get("cmd.pgp-basics.cannot-divide-that-object-invalid")
                );
                yield break;
            }

            string block = null;
            bool align = true;
            double answer;

            while (true)
            {
                string[] options = block == null ? new[] { "Block" } : null;
                string refusal = measure
                    ? (
                        block == null
                            ? CadTexts.Get("cmd.common.requires-distance-points-or-option")
                            : CadTexts.Get("cmd.common.requires-distance-or-two-points")
                    )
                    : (
                        block == null
                            ? CadTexts.Get("error.pgp-basics.requires-an-integer-between-2-and")
                            : CadTexts.Get("error.pgp-basics.requires-an-integer-between-2-and-2")
                    );

                if (measure)
                {
                    yield return CadPrompt
                        .ForDistance(CadTexts.Get("cmd.pgp-basics.specify-length-of-segment"), pickedAt, options)
                        .Refusing(refusal);
                }
                else
                {
                    yield return CadPrompt
                        .ForInteger(CadTexts.Get("cmd.pgp-basics.enter-the-number-of-segments"), options)
                        .Refusing(refusal);
                }

                if (block == null && c.Input.Is("Block"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-basics.enter-name-of-block-to-insert"));

                        string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                        if (!IsBlockName(name))
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                            continue;
                        }

                        if (c.Database.BlockTable.Has(name))
                        {
                            DxfBlockTableRecord record = c.Database.BlockTable[name];

                            if (!record.IsLayout && !record.IsAnonymous)
                            {
                                block = record.Name;
                                break;
                            }

                            c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                            continue;
                        }

                        c.Write(CadTexts.Format("cmd.pgp-basics.cannot-find-block", name));
                    }

                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.pgp-basics.align-block-with-object"),
                        new[] { "Yes", "No" },
                        "Y"
                    );
                    align = !c.Input.Is("No");
                    continue;
                }

                if (c.Input.Kind == CadInputKind.None)
                {
                    c.Write(refusal);
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                answer = c.Input.Number;

                if (measure ? answer > 0.0 : answer >= 2 && answer <= 32767)
                {
                    break;
                }

                c.Write(measure ? CadTexts.Get("cmd.common.value-positive-nonzero") : refusal);
            }

            bool closed =
                curve.Closed
                || (curve is DxfSpline && curve.StartPoint.DistanceTo(curve.EndPoint) <= 1E-10 * Math.Max(1.0, total));
            var distances = new List<double>();

            if (!measure)
            {
                int segments = (int)answer;

                for (int k = closed ? 0 : 1; k < segments; k++)
                {
                    distances.Add(total * k / segments);
                }
            }
            else if (answer > total + 1E-10 * total)
            {
                c.Write(CadTexts.Get("cmd.pgp-basics.object-isnt-that-long"));
                yield break;
            }
            else if (!(total / answer <= 32767.0))
            {
                c.Write(CadTexts.Get("cmd.pgp-basics.object-is-too-long"));
                yield break;
            }
            else
            {
                // An open curve is measured from the end nearest the pick along the curve, as AutoCAD 2021 does.
                bool fromEnd =
                    !closed
                    && pickedAt.HasValue
                    && CloserToEndAlongCurve(curve, pickedAt.Value, total, c.Session.Tolerance);

                for (int k = 1; k * answer <= total + 1E-10 * total; k++)
                {
                    double step = Math.Min(total, k * answer);
                    distances.Add(fromEnd ? Math.Max(0.0, total - step) : step);
                }
            }

            if (distances.Count == 0)
            {
                yield break;
            }

            CadSpace space = c.Space;
            var created = new List<string>(distances.Count);
            c.Apply(null, s =>
            {
                // Every entity is made and given the drawing's defaults before the first is appended: each append leaves the
                // header's $HANDSEED and extents to be brought up to date, and reading the defaults of the next entity brings
                // them up to date again (1 000 points in a drawing of 50 000 lines: 38 to 46 ms, 9 to 12 ms made first). The handles are given at the append, in the
                // same order.
                var made = new List<DxfEntity>(distances.Count);

                foreach (double distance in distances)
                {
                    GeoPoint3 at = curve.GetPointAtDist(distance);

                    if (block == null)
                    {
                        made.Add(Current(c, new DxfDBPoint(at)));
                        continue;
                    }

                    var insert = Current(c, new DxfBlockReference(at, s.Database.BlockTable[block]));

                    if (align)
                    {
                        GeoVector3 along = curve.GetFirstDerivative(curve.GetParameterAtDistance(distance));
                        double angle = Math.Atan2(along.Y, along.X);
                        insert.Rotation = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
                    }

                    made.Add(insert);
                }

                foreach (DxfEntity entity in made)
                {
                    s.Append(space, entity);

                    if (!string.IsNullOrEmpty(entity.Handle))
                    {
                        created.Add(entity.Handle);
                    }
                }
            });

            if (created.Count > 0)
            {
                c.Session.RememberSelection(created);
            }
        }

        /// <summary>The length of a curve, nought where it cannot be measured.</summary>
        internal static double CurveLength(DxfCurve curve)
        {
            try
            {
                return curve.GetDistanceAtParameter(curve.EndParam);
            }
            catch (Exception e)
                when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
            {
                return 0.0;
            }
        }

        /// <summary>
        /// Whether a pick on an open curve lies closer along the curve's arc length to its end than to its start,
        /// breaking an exact midpoint tie toward the end as AutoCAD 2021's MEASURE does.
        /// </summary>
        private static bool CloserToEndAlongCurve(DxfCurve curve, GeoPoint2 picked, double total, Tolerance tolerance)
        {
            try
            {
                GeoPoint3 near = curve.GetClosestPointTo(P3(picked, curve.StartPoint.Z), false);
                double along = curve.GetDistAtPoint(near);
                return total - along <= along + tolerance.EqualPoint;
            }
            catch (Exception e)
                when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
            {
                return Flat(curve.EndPoint).DistanceTo(picked)
                    <= Flat(curve.StartPoint).DistanceTo(picked) + tolerance.EqualPoint;
            }
        }

        /// <summary>
        /// DIMCENTER: the centre mark of DIMCEN (times DIMSCALE) on a circle or arc, as lines of the current layer and
        /// properties: a cross DIMCEN long each way, and where DIMCEN is below nought centre lines from twice its length out to
        /// its length past the rim, where the radius is over twice it, as AutoCAD 2021 draws them. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> DimCenter(CadCommandContext c)
        {
            DxfDimStyleTableRecord style = DimStyle(c, null);
            double dimcen = style?.Dimcen ?? c.Database.Dimcen;

            if (dimcen == 0.0)
            {
                c.Write(CadTexts.Get("cmd.pgp-basics.dimcen-0-0-not-drawing-center"));
                yield break;
            }

            DxfEntity picked = null;
            GeoPoint2 center = default;
            double z = 0.0;
            double radius = 0.0;

            foreach (
                CadPrompt prompt in PickArcOrCircle(
                    c,
                    CadTexts.Get("cmd.pgp-basics.no-object-found"),
                    (entity, origin, r, _) =>
                    {
                        picked = entity;
                        center = Flat(origin);
                        z = origin.Z;
                        radius = r;
                    }
                )
            )
            {
                yield return prompt;
            }

            if (picked == null)
            {
                yield break;
            }

            double mark = Math.Abs(dimcen) * Dimscale(c);
            double ucsAngle = c.Session.Ucs.AngleToWorld(0.0);
            var x = new GeoVector2(Math.Cos(ucsAngle), Math.Sin(ucsAngle));
            var y = new GeoVector2(-Math.Sin(ucsAngle), Math.Cos(ucsAngle));
            var lines = new List<DxfLine>
            {
                new DxfLine(P3(center - x * mark, z), P3(center + x * mark, z)),
                new DxfLine(P3(center - y * mark, z), P3(center + y * mark, z)),
            };

            if (dimcen < 0.0 && CentreLinesFit(radius, mark))
            {
                foreach (GeoVector2 way in new[] { x, -x, y, -y })
                {
                    lines.Add(new DxfLine(P3(center + way * (2.0 * mark), z), P3(center + way * (radius + mark), z)));
                }
            }

            CadSpace space = c.Space;
            c.Apply(null, s =>
            {
                foreach (DxfLine line in lines)
                {
                    s.Append(space, Current(c, line));
                }
            });
        }

        /// <summary>Whether centre lines are drawn past a mark: where the radius is over twice the mark, as AutoCAD 2021 (5.01 under 2.5 has them, 5 none).</summary>
        private static bool CentreLinesFit(double radius, double mark) => radius > 2.0 * mark;

        /// <summary>
        /// ISOLATEOBJECTS and HIDEOBJECTS: the other objects of the space, or those selected, hidden as AutoCAD 2021 hides them
        /// (their Visible off, group 60). With OBJECTISOLATIONMODE 0 they are hidden for the session, the drawing remembering
        /// them and writing them shown when saved; with 1 they are saved hidden, each with its mark in extended data. Either
        /// way the drawing lists them (AEC_ISOLATED_OBJECTS) for UNISOLATEOBJECTS. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> IsolateOrHide(CadCommandContext c, bool isolate)
        {
            // R12 writes no visibility of an entity (group 60 came with R13).
            if (string.Equals(c.Database.Version, "AC1009", StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.pgp-basics.a-drawing-of-r12-cannot-hide"));
                yield break;
            }

            foreach (
                CadPrompt prompt in c.SelectFirst(CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects")))
            )
            {
                yield return prompt;
            }

            IReadOnlyList<string> selected =
                c.Input.Kind == CadInputKind.Selection ? c.Input.Handles : Array.Empty<string>();

            if (selected.Count == 0)
            {
                yield break;
            }

            Func<string, bool> held = c.Document.RefEditLockTest();
            var hidden = new List<string>();

            if (isolate)
            {
                var kept = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);

                foreach (DxfEntity entity in c.Space.Block)
                {
                    if (
                        !string.IsNullOrEmpty(entity.Handle)
                        && !kept.Contains(entity.Handle)
                        && !(entity is DxfViewport)
                        && !CadTextBorders.IsBorder(entity)
                        && entity.Visible
                        && (held == null || !held(entity.Handle))
                    )
                    {
                        hidden.Add(entity.Handle);
                    }
                }
            }
            else
            {
                foreach (string handle in selected)
                {
                    DxfEntity entity = c.Document.FindEntity(handle);

                    if (entity != null && !(entity is DxfViewport) && entity.Visible && (held == null || !held(handle)))
                    {
                        hidden.Add(handle);
                    }
                }
            }

            bool saved = IsolationSaved(c.Session);

            if (!SetShown(c, hidden, false, s =>
                {
                    var listed = IsolatedList(s.Database);

                    foreach (string handle in hidden)
                    {
                        if (!listed.Contains(handle, StringComparer.OrdinalIgnoreCase))
                        {
                            listed.Add(handle);
                        }

                        if (saved && s.Document.FindEntity(handle) is DxfEntity entity)
                        {
                            entity.XData = new[]
                            {
                                new DxfTypedValue(1001, IsolationMark),
                                new DxfTypedValue(1070, "100"),
                                new DxfTypedValue(1070, "1"),
                            };
                        }
                    }

                    WriteIsolatedList(s.Database, listed);

                    // What is hidden for the session only goes with the step, so that U and REDO move the list with the objects.
                    if (!saved)
                    {
                        s.Record(IsolationListRecord(s.Document, s.Document.IsolationHidden.Concat(hidden)));
                    }
                }))
            {
                yield break;
            }

            c.Remember(IsolationKindKey, isolate ? 0.0 : 1.0);

            if (!saved)
            {
                foreach (string handle in hidden)
                {
                    c.Document.IsolationHidden.Add(handle);
                }
            }
        }

        private const string IsolationKindKey = "isolation.kind";
        private const string IsolationModeKey = "objectisolationmode";
        private const string IsolationMark = "AEC_ISOLATEDOBJECTS_XDATA";
        private const string IsolatedKey = "AEC_ISOLATED_OBJECTS";
        private const string IsolatedRecordKey = "AEC_ISOLATED_OBJECTS_XRECORD";
        private const string IsolationRecordKey = "ACAD_OBJECTISOLATION";

        /// <summary>Whether what is hidden is saved hidden: OBJECTISOLATIONMODE 1.</summary>
        private static bool IsolationSaved(CadCommandSession session) => Kept(session, IsolationModeKey, 0.0) == 1.0;

        /// <summary>The handles the drawing lists as hidden by isolation (the 340 of the record of AEC_ISOLATED_OBJECTS), in order.</summary>
        private static List<string> IsolatedList(DxfDatabase database)
        {
            var handles = new List<string>();

            if (
                database.File.HoldsObjects
                && database.NamedObjectsDictionary.Contains(IsolatedKey)
                && database.NamedObjectsDictionary[IsolatedKey] is DxfDBDictionary held
                && held.Contains(IsolatedRecordKey)
            )
            {
                foreach (DxfTypedValue group in held[IsolatedRecordKey].Item.Groups)
                {
                    if (group.TypeCode == 340)
                    {
                        handles.Add(group.Value.Trim());
                    }
                }
            }

            return handles;
        }

        /// <summary>The groups of the record of the list, as AutoCAD 2021 writes it: 280 of 1 and the handles hidden, 340 each, or 70 of -1 where none is.</summary>
        private static CadCenterMarks.Gs ListGroups(IReadOnlyList<string> handles)
        {
            var g = new CadCenterMarks.Gs();
            g.G(100, "AcDbXrecord");
            g.G(280, 1);

            foreach (string handle in handles)
            {
                g.G(340, handle);
            }

            if (handles.Count == 0)
            {
                g.G(70, -1);
            }

            return g;
        }

        /// <summary>Writes the list of the objects hidden into the drawing: the dictionary AEC_ISOLATED_OBJECTS of the named objects and its record, made where there are none.</summary>
        private static void WriteIsolatedList(DxfDatabase database, IReadOnlyList<string> handles)
        {
            if (!database.File.HoldsObjects)
            {
                return;
            }

            DxfDBDictionary root = database.NamedObjectsDictionary;

            if (!root.Contains(IsolatedKey))
            {
                root.Add(IsolatedKey, "DICTIONARY", b =>
                {
                    b.Group(100, "AcDbDictionary");
                    b.Group(280, "0");
                    b.Group(281, "1");
                });
            }

            var held = (DxfDBDictionary)root[IsolatedKey];
            CadCenterMarks.Gs groups = ListGroups(handles);

            if (!held.Contains(IsolatedRecordKey))
            {
                held.Add(IsolatedRecordKey, "XRECORD", groups.Emit);
                return;
            }

            ReplaceRecord(database, held[IsolatedRecordKey].Item, groups);
        }

        /// <summary>Writes the record of the last isolation: ACAD_OBJECTISOLATION of the named objects, 280 of 1, 70 of 0 for an isolation or 1 for a hiding, and 70 of -1.</summary>
        private static void WriteIsolationRecord(DxfDatabase database, int kind)
        {
            if (!database.File.HoldsObjects)
            {
                return;
            }

            DxfDBDictionary root = database.NamedObjectsDictionary;
            var g = new CadCenterMarks.Gs();
            g.G(100, "AcDbXrecord");
            g.G(280, 1);
            g.G(70, kind);
            g.G(70, -1);

            if (!root.Contains(IsolationRecordKey))
            {
                root.Add(IsolationRecordKey, "XRECORD", g.Emit);
                return;
            }

            ReplaceRecord(database, root[IsolationRecordKey].Item, g);
        }

        /// <summary>Gives a record the groups of its own after its marker, the groups before it kept.</summary>
        private static void ReplaceRecord(DxfDatabase database, DxfItem item, CadCenterMarks.Gs groups)
        {
            List<KeyValuePair<int, string>> raw = CadCenterMarks.Raw(item);
            int marker = raw.FindIndex(g => g.Key == 100 && g.Value.Trim() == "AcDbXrecord");
            var whole = new List<KeyValuePair<int, string>>(raw.Take(marker < 0 ? raw.Count : marker));
            whole.AddRange(groups);
            database.File.ReplaceTail(item, 0, whole);
        }

        /// <summary>
        /// UNISOLATEOBJECTS: the objects ISOLATEOBJECTS and HIDEOBJECTS hid shown again, "1 object(s) unisolated.", or "No
        /// objects to unisolate." where none is hidden still (erased, or shown again by U). One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> Unisolate(CadCommandContext c)
        {
            var shown = new List<string>();
            List<string> listed = IsolatedList(c.Database);

            foreach (
                string handle in c.Document.IsolationHidden.Concat(listed).Distinct(StringComparer.OrdinalIgnoreCase)
            )
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && !entity.Visible)
                {
                    shown.Add(handle);
                }
            }

            if (shown.Count == 0)
            {
                c.Document.IsolationHidden.Clear();
                c.Write(CadTexts.Get("cmd.pgp-basics.no-objects-to-unisolate"));
                yield break;
            }

            int kind = (int)Kept(c.Session, IsolationKindKey, 0.0);

            if (!SetShown(c, shown, true, s =>
                {
                    foreach (string handle in shown)
                    {
                        if (
                            s.Document.FindEntity(handle) is DxfEntity entity
                            && (entity.GetXDataForApplication(IsolationMark)?.Count ?? 0) > 0
                        )
                        {
                            entity.XData = new[] { new DxfTypedValue(1001, IsolationMark) };
                        }
                    }

                    WriteIsolatedList(s.Database, Array.Empty<string>());
                    WriteIsolationRecord(s.Database, kind);
                    s.Record(IsolationListRecord(s.Document, Array.Empty<string>()));
                }))
            {
                yield break;
            }

            c.Document.IsolationHidden.Clear();
            c.Write(CadTexts.Plural("cmd.pgp-basics.object-s-unisolated", shown.Count));
        }

        /// <summary>
        /// The record that puts the list of objects hidden for the session back as it was (undo) or on as it is after the step (redo):
        /// the list as it stands and the list the step leaves, an in-memory record, as the list is kept in the session and not in the drawing.
        /// </summary>
        private static CadEditRecord IsolationListRecord(CadDocument document, IEnumerable<string> after)
        {
            string[] was = document.IsolationHidden.ToArray();
            string[] now = new SortedSet<string>(after, StringComparer.OrdinalIgnoreCase).ToArray();
            return new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                "IsolationHidden",
                string.Join(" ", was),
                string.Join(" ", now)
            )
            {
                InMemory = true,
                Replay = (target, forward) =>
                {
                    target.IsolationHidden.Clear();

                    foreach (string handle in forward ? now : was)
                    {
                        target.IsolationHidden.Add(handle);
                    }
                },
            };
        }

        private static bool SetShown(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            bool visible,
            Action<CadEditScope> also = null
        )
        {
            if (handles.Count == 0)
            {
                return true;
            }

            var records = new List<CadEditRecord>();

            foreach (string handle in handles)
            {
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Visible",
                        visible ? "No" : "Yes",
                        visible ? "Yes" : "No"
                    )
                );
            }

            CadEditResult result = c.Apply(records, s =>
            {
                foreach (string handle in handles)
                {
                    DxfEntity entity = s.Document.FindEntity(handle);

                    if (entity != null)
                    {
                        entity.Visible = visible;
                    }
                }

                also?.Invoke(s);
            });

            return result.Succeeded;
        }
    }
}
