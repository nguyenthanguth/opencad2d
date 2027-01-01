using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// SKETCH: freehand lines. It writes "Type = Lines  Increment = 0.1000  Tolerance = 0.5000" and asks "Specify sketch or
    /// [Type/Increment/toLerance]:". Type asks "Enter sketch type [Lines/Polyline/Spline] &lt;Lines&gt;:" (SKPOLY 0, 1 or 2),
    /// Increment "Specify sketch increment &lt;0.1000&gt;:" (the least length of a piece, SKETCHINC, which a nought or less is
    /// refused with "Value must be positive."), toLerance "Specify spline fit tolerance &lt;0.5000&gt;:" (SKTOLERANCE, nought to
    /// one, others refused with "Requires a value between 0 and 1."). A point given puts the pen down there: the cursor then
    /// draws, a point recorded each time it has moved the increment from the last one, and Enter lifts the pen, making the
    /// stroke as lines (one for each piece), one polyline or one spline through the points; Enter with the pen up ends the
    /// command. AutoCAD lifts the pen with a click; the presenter's cursor feeds a point at each click as at each move, so
    /// Enter lifts it. Every stroke is part of the command's one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The key SKTOLERANCE is kept under in <see cref="CadCommandSession.Remembered"/>.</summary>
        private const string SketchToleranceKey = "sktolerance";

        private static readonly string[] SketchTypes = { "Lines", "Polyline", "Spline" };

        /// <summary>The type of sketch: $SKPOLY header (0..2), defaulting to 0 when absent.</summary>
        private static int SketchType(CadCommandSession session)
        {
            IReadOnlyList<DxfTypedValue> header = session.Document.Database.GetHeader("$SKPOLY");

            if (
                header != null
                && header.Count > 0
                && int.TryParse(
                    header[0].Value?.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int fromHeader
                )
                && fromHeader >= 0
                && fromHeader <= 2
            )
            {
                return fromHeader;
            }

            return session.Document.Database.Skpoly ? 1 : 0;
        }

        private static double SketchTolerance(CadCommandSession session) =>
            ReadDrawingRealVariable(
                session.Document.Database,
                "SKTOLERANCE",
                0.5,
                Kept(session, SketchToleranceKey, 0.5)
            );

        private static IEnumerable<CadPrompt> Sketch(CadCommandContext c)
        {
            if (c.Session.RunsForLisp)
            {
                foreach (CadPrompt prompt in SketchClassic(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            c.Write(
                CadTexts.Format(
                    "cmd.sketch.type-increment-tolerance",
                    SketchTypes[SketchType(c.Session)],
                    Length(c, c.Database.Sketchinc),
                    Length(c, SketchTolerance(c.Session))
                )
            );

            bool sketched = false;
            int recorded = 0;

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.sketch.specify-sketch"),
                        null,
                        new[] { "Type", "Increment", "toLerance" }
                    )
                    .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"));

                if (c.Input.Is("Type"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.sketch.enter-sketch-type"),
                        SketchTypes,
                        SketchTypes[SketchType(c.Session)]
                    );

                    for (int i = 0; i < SketchTypes.Length; i++)
                    {
                        if (c.Input.Is(SketchTypes[i]))
                        {
                            int chosen = i;
                            SetHeader(c, "$SKPOLY", SketchType(c.Session), chosen, d =>
                                d.SetHeader(
                                    "$SKPOLY",
                                    new DxfTypedValue(70, chosen.ToString(CultureInfo.InvariantCulture))
                                )
                            );
                        }
                    }

                    continue;
                }

                if (c.Input.Is("Increment"))
                {
                    double was = c.Database.Sketchinc;

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.sketch.specify-sketch-increment"),
                            null,
                            null,
                            Length(c, was)
                        );

                        if (c.Input.Kind == CadInputKind.Number && !(c.Input.Number > 0.0))
                        {
                            c.Write(CadTexts.Get("cmd.common.value-positive"));
                            continue;
                        }

                        break;
                    }

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        double typed = c.Input.Number;
                        SetHeader(c, "$SKETCHINC", was, typed, d => d.Sketchinc = typed);
                    }

                    continue;
                }

                if (c.Input.Is("toLerance"))
                {
                    double was = SketchTolerance(c.Session);

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.sketch.specify-spline-fit-tolerance"),
                            null,
                            null,
                            Length(c, was)
                        );

                        if (c.Input.Kind == CadInputKind.Number && !(c.Input.Number >= 0.0 && c.Input.Number <= 1.0))
                        {
                            c.Write(CadTexts.Get("cmd.sketch.requires-a-value-between-0-and"));
                            continue;
                        }

                        break;
                    }

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        double typed = c.Input.Number;
                        WriteDrawingRealVariableStep(c, "SKTOLERANCE", typed, n => c.Remember(SketchToleranceKey, n));
                    }

                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    if (!sketched && c.Input.IsNone)
                    {
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.sketch.specify-sketch"))
                            .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"));

                        if (!c.Input.IsPoint)
                        {
                            if (c.Input.IsNone && recorded == 0)
                            {
                                c.Write(CadTexts.Get("cmd.sketch.nothing-recorded"));
                            }

                            yield break;
                        }
                    }
                    else
                    {
                        if (c.Input.IsNone && recorded == 0)
                        {
                            c.Write(CadTexts.Get("cmd.sketch.nothing-recorded"));
                        }

                        yield break;
                    }
                }

                sketched = true;

                // The pen is down at the point: the cursor records a point each time it has gone the increment from the last.
                double increment = Math.Abs(c.Database.Sketchinc);
                var stroke = new List<GeoPoint3> { InputPoint3(c) };

                while (true)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.sketch.move-the-cursor-to-sketch-enter"),
                            P2(stroke[stroke.Count - 1])
                        )
                        .WithoutColon()
                        .Tracking()
                        .Previewing(CadPreview.MakingOne(c, input =>
                            {
                                var shown = new List<GeoPoint3>(stroke);
                                GeoPoint3 at = P3(input.Point, PointElevation(c, input));

                                if ((P2(at) - P2(shown[shown.Count - 1])).Length >= increment)
                                {
                                    shown.Add(at);
                                }

                                return shown.Count < 2 ? null : Current(c, SketchPolyline(shown));
                            }));

                    if (!c.Input.IsPoint)
                    {
                        break;
                    }

                    GeoPoint3 next = InputPoint3(c);

                    if ((P2(next) - P2(stroke[stroke.Count - 1])).Length >= increment)
                    {
                        stroke.Add(next);
                    }
                }

                recorded += SketchStroke(c, stroke);
            }
        }

        /// <summary>
        /// Classic command-line SKETCH used when invoked from AutoLISP <c>(command "_.SKETCH" ...)</c>, matching AutoCAD 2021:
        /// asks "Record increment &lt;0.1000&gt;:" and loops on "Sketch.  Pen eXit Quit Record Erase Connect .".
        /// </summary>
        private static IEnumerable<CadPrompt> SketchClassic(CadCommandContext c)
        {
            double was = c.Database.Sketchinc;

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.sketch.record-increment"),
                    null,
                    null,
                    Length(c, was)
                );

                if (c.Input.Kind == CadInputKind.Number && !(c.Input.Number > 0.0))
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive"));
                    continue;
                }

                break;
            }

            if (c.Input.Kind == CadInputKind.Number)
            {
                double typed = c.Input.Number;
                SetHeader(c, "$SKETCHINC", was, typed, d => d.Sketchinc = typed);
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            double increment = Math.Abs(c.Database.Sketchinc);
            var strokes = new List<List<GeoPoint3>>();
            List<GeoPoint3> current = null;
            bool penDown = false;
            GeoPoint3? lastPoint = null;

            int CommitBuffered()
            {
                int count = 0;

                foreach (List<GeoPoint3> pending in strokes)
                {
                    count += SketchStroke(c, pending);
                }

                strokes.Clear();
                current = null;
                penDown = false;
                return count;
            }

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        // not translated: a keyword
                        CadTexts.Format("cmd.sketch.sketch-prompt", "Pen eXit Quit Record Erase Connect"),
                        null,
                        null,
                        null,
                        true
                    )
                    .WithoutColon();

                if (c.Input.IsNone)
                {
                    if (CommitBuffered() == 0)
                    {
                        c.Write(CadTexts.Get("cmd.sketch.nothing-recorded"));
                    }

                    yield break;
                }

                if (c.Input.IsPoint)
                {
                    GeoPoint3 pt = InputPoint3(c);
                    lastPoint = pt;

                    if (penDown)
                    {
                        if (current == null)
                        {
                            current = new List<GeoPoint3> { pt };
                            strokes.Add(current);
                        }
                        else if ((P2(pt) - P2(current[current.Count - 1])).Length >= increment)
                        {
                            current.Add(pt);
                        }
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string word = c.Input.Text.Trim();

                if (
                    string.Equals(word, "P", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(word, "Pen", StringComparison.OrdinalIgnoreCase)
                )
                {
                    penDown = !penDown;
                    c.Write(penDown ? "<Pen down>" : "<Pen up>");

                    if (!penDown)
                    {
                        current = null;
                    }

                    continue;
                }

                if (
                    string.Equals(word, "X", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(word, "eXit", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (CommitBuffered() == 0)
                    {
                        c.Write(CadTexts.Get("cmd.sketch.nothing-recorded"));
                    }

                    yield break;
                }

                if (
                    string.Equals(word, "Q", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(word, "Quit", StringComparison.OrdinalIgnoreCase)
                )
                {
                    strokes.Clear();
                    yield break;
                }

                if (
                    string.Equals(word, "R", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(word, "Record", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (CommitBuffered() == 0)
                    {
                        c.Write(CadTexts.Get("cmd.sketch.nothing-recorded"));
                    }

                    continue;
                }

                if (
                    string.Equals(word, "E", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(word, "Erase", StringComparison.OrdinalIgnoreCase)
                )
                {
                    strokes.Clear();
                    current = null;
                    penDown = false;
                    continue;
                }

                if (
                    string.Equals(word, "C", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(word, "Connect", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (lastPoint.HasValue)
                    {
                        penDown = true;
                        current = new List<GeoPoint3> { lastPoint.Value };
                        strokes.Add(current);
                    }

                    continue;
                }

                if (string.Equals(word, ".", StringComparison.Ordinal))
                {
                    continue;
                }

                c.Write(CadTexts.Get("cmd.common.2d-point-or-option"));
            }
        }

        /// <summary>An open polyline through the points of a sketch.</summary>
        private static DxfPolyline SketchPolyline(IReadOnlyList<GeoPoint3> points)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < points.Count; i++)
            {
                polyline.AddVertexAt(i, P2(points[i]), 0.0, 0.0, 0.0);
            }

            if (points.Count > 0)
            {
                polyline.Elevation = points[0].Z;
            }

            return polyline;
        }

        /// <summary>Makes the stroke a pen drew as SKPOLY says: a line for each piece, one polyline, or one spline through the points; returns the number of entities added.</summary>
        private static int SketchStroke(CadCommandContext c, IReadOnlyList<GeoPoint3> stroke)
        {
            if (stroke.Count < 2)
            {
                return 0;
            }

            int type = SketchType(c.Session);

            if (type == 0)
            {
                c.Apply(null, s =>
                {
                    for (int i = 1; i < stroke.Count; i++)
                    {
                        s.Append(c.Space, Current(c, new DxfLine(stroke[i - 1], stroke[i])));
                    }
                });
                return stroke.Count - 1;
            }

            if (type == 1)
            {
                c.Apply(null, s => s.Append(c.Space, Current(c, SketchPolyline(stroke))));
                return 1;
            }

            DxfSpline spline;

            try
            {
                spline = FitSpline(c, stroke, 0, SketchTolerance(c.Session), null, null, false);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                c.Write(CadTexts.Get("cmd.sketch.invalid-the-spline-cannot-be-made"));
                return 0;
            }

            if (spline != null)
            {
                c.Apply(null, s => s.Append(c.Space, spline));
                return 1;
            }

            return 0;
        }
    }
}
