using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>SPLINE in AutoCAD 2021's words: Method Fit or CV, Knots, Degree, Object, start and end Tangency, toLerance, Undo and Close.</summary>
    internal static partial class CadCommands
    {
        internal const double DefaultSplineFitTolerance = 1E-10;

        // not translated: a keyword
        internal static readonly string[] SplineKnotNames = { "Chord", "Square root", "Uniform" };

        /// <summary>
        /// SPLINE: "Current settings: Method=Fit   Knots=Chord" and "Specify first point or [Method/Knots/Object]:", or for the
        /// control-vertex method "Method=CV   Degree=3" and "[Method/Degree/Object]". Method asks "Enter spline creation method
        /// [Fit/CV] &lt;Fit&gt;:", Knots "Enter knot parameterization [Chord/Square root/Uniform] &lt;Chord&gt;:" and Degree "Enter
        /// degree of spline &lt;3&gt;:", 1 to 10; each is kept as SPLMETHOD, SPLKNOTS and SPLDEGREE for the next SPLINE. Object asks
        /// "Select spline-fit polyline:" and turns each 2D polyline fitted with a spline into the spline on its frame, the
        /// polyline erased (AutoCAD's DELOBJ of 3), and ends the command; anything else picked is "Only spline fitted polylines
        /// can be converted to splines." and "Unable to convert the selected object.". The points go on with "Enter next point or
        /// [start Tangency/toLerance]:", then "[end Tangency/toLerance/Undo]:" and from the third point "[end Tangency/toLerance/Undo/Close]:"
        /// for the fit method (the cubic through the points, <see cref="DxfSpline.FitData"/>), "Enter next point:", "[Undo]:" and
        /// "[Close/Undo]:" for control vertices (the clamped uniform spline on them, of the degree set, lowered where there are
        /// fewer points). A start tangent is a point picked, the direction to it from the first point; an end tangent the direction
        /// to it from the last point, which ends the command. toLerance asks "Specify fit tolerance &lt;0.0000&gt;:" (written to
        /// the spline, which the library still fits through the points). Close makes the spline closed through its first point
        /// (fit) or the periodic spline on its points (CV). Enter ends the command, which makes nothing of a single point. The
        /// spline through the points and the cursor is drawn while the next point is asked.
        /// </summary>
        private static IEnumerable<CadPrompt> Spline(CadCommandContext c)
        {
            GeoPoint3 first;

            while (true)
            {
                bool vertices = c.Remembered("spline.method", 0.0) != 0.0;
                int knots = (int)c.Remembered("spline.knots", 0.0);
                int degree = (int)c.Remembered("spline.degree", 3.0);
                c.Write(
                    vertices
                        ? CadTexts.Format(
                            "cmd.spline.current-settings-method-cv-degree",
                            degree.ToString(CultureInfo.InvariantCulture)
                        )
                        : CadTexts.Format("cmd.spline.current-settings-method-fit-knots", SplineKnotNames[knots])
                );
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-first-point"),
                    null,
                    vertices ? new[] { "Method", "Degree", "Object" } : new[] { "Method", "Knots", "Object" }
                );

                if (c.Input.Is("Method"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.spline.enter-spline-creation-method"),
                        new[] { "Fit", "CV" },
                        vertices ? "CV" : "Fit"
                    );

                    if (c.Input.Is("Fit") || c.Input.Is("CV"))
                    {
                        c.Remember("spline.method", c.Input.Is("CV") ? 1.0 : 0.0);
                    }
                }
                else if (c.Input.Is("Knots"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.spline.enter-knot-parameterization"),
                        SplineKnotNames,
                        SplineKnotNames[knots]
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        c.Remember("spline.knots", Array.IndexOf(SplineKnotNames, c.Input.Text));
                    }
                }
                else if (c.Input.Is("Degree"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForInteger(
                                CadTexts.Get("cmd.spline.enter-degree-of-spline"),
                                null,
                                degree.ToString(CultureInfo.InvariantCulture)
                            )
                            .Refusing(CadTexts.Get("error.spline.requires-an-integer-between-32768-and"));

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            break;
                        }

                        // AutoCAD 2021 asks again, with no words, for a degree outside 1 to 10.
                        if (c.Input.Number >= 1.0 && c.Input.Number <= 10.0)
                        {
                            c.Remember("spline.degree", c.Input.Number);
                            break;
                        }
                    }
                }
                else if (c.Input.Is("Object"))
                {
                    foreach (CadPrompt prompt in SplineObjects(c, vertices))
                    {
                        yield return prompt;
                    }

                    yield break;
                }
                else if (c.Input.IsPoint)
                {
                    first = InputPoint3(c);
                    break;
                }
                else
                {
                    yield break;
                }
            }

            bool cv = c.Remembered("spline.method", 0.0) != 0.0;
            int parameters = (int)c.Remembered("spline.knots", 0.0);
            int order = (int)c.Remembered("spline.degree", 3.0);
            var points = new List<GeoPoint3> { first };
            GeoVector2? startTangent = null;
            GeoVector2? endTangent = null;
            double tolerance = 0.0;
            bool toleranceSet = false;

            DxfSpline Made(IReadOnlyList<GeoPoint3> through, bool close, GeoVector2? closeTangent = null) =>
                cv
                    ? ControlSpline(c, through, order, close)
                    : FitSpline(
                        c,
                        through,
                        parameters,
                        toleranceSet ? tolerance : DefaultSplineFitTolerance,
                        startTangent,
                        endTangent,
                        close,
                        closeTangent
                    );

            while (true)
            {
                int count = points.Count;
                string[] words = cv
                    ? (
                        count == 1 ? null
                        : count == 2 ? new[] { "Undo" }
                        : new[] { "Close", "Undo" }
                    )
                    : (
                        count == 1
                            // not translated: keywords
                            ? new[] { "start Tangency", "toLerance" }
                        // not translated: a keyword
                        : count == 2 ? new[] { "end Tangency", "toLerance", "Undo" }
                        // not translated: a keyword
                        : new[] { "end Tangency", "toLerance", "Undo", "Close" }
                    );
                CadPrompt nextPrompt = CadPrompt
                    .ForPoint(CadTexts.Get("cmd.spline.enter-next-point"), P2(points[count - 1]), words)
                    .FromZ(points[count - 1].Z)
                    .Previewing(
                        CadPreview.MakingOne(c, input =>
                            Made(points.Concat(new[] { P3(input.Point, PointElevation(c, input)) }).ToList(), false)
                        )
                    );

                if (cv && count == 1)
                {
                    nextPrompt.Refusing(CadTexts.Get("cmd.common.point-or-option"));
                }

                yield return nextPrompt;

                if (c.Input.IsPoint)
                {
                    GeoPoint3 next = InputPoint3(c);

                    if (!P2(next).IsEqualTo(P2(points[count - 1]), c.Session.Tolerance))
                    {
                        points.Add(next);
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    points.RemoveAt(count - 1);
                    c.Session.SetLastPoint(points[points.Count - 1]);
                    continue;
                }

                if (c.Input.Is("toLerance"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.spline.specify-fit-tolerance"),
                                P2(points[count - 1]),
                                null,
                                Length(c, tolerance)
                            )
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"));

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            break;
                        }

                        if (c.Input.Number < 0.0)
                        {
                            c.Write(CadTexts.Get("cmd.common.value-positive"));
                            continue;
                        }

                        tolerance = c.Input.Number;
                        toleranceSet = true;
                        break;
                    }

                    continue;
                }

                if (c.Input.Is("start Tangency"))
                {
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.spline.specify-start-tangent"), P2(points[0]))
                        .FromZ(points[0].Z);

                    if (c.Input.IsPoint)
                    {
                        startTangent = c.Input.Point - P2(points[0]);
                    }

                    continue;
                }

                bool close = c.Input.Is("Close");
                GeoVector2? closeTangent = null;

                if (!cv && close)
                {
                    GeoPoint2 seam = P2(points[0]);

                    GeoVector2? CloseTangentOf(GeoPoint2 picked)
                    {
                        GeoVector2 way = seam - picked;
                        return way.Length > c.Session.Tolerance.EqualPoint ? way / way.Length : (GeoVector2?)null;
                    }

                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.spline.specify-tangent"), seam)
                        .FromZ(points[0].Z)
                        .Refusing(CadTexts.Get("cmd.common.invalid-point"))
                        .Previewing(CadPreview.MakingOne(c, input => Made(points, true, CloseTangentOf(input.Point))));

                    if (c.Input.IsPoint)
                    {
                        closeTangent = CloseTangentOf(c.Input.Point);
                    }
                }
                else if (c.Input.Is("end Tangency"))
                {
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.spline.specify-end-tangent"), P2(points[count - 1]))
                        .FromZ(points[count - 1].Z);

                    if (
                        c.Input.IsPoint
                        && (c.Input.Point - P2(points[count - 1])).Length > c.Session.Tolerance.EqualPoint
                    )
                    {
                        GeoVector2 way = c.Input.Point - P2(points[count - 1]);
                        endTangent = way / way.Length;
                    }
                }

                DxfSpline spline;

                try
                {
                    spline = Made(points, close, closeTangent);
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                {
                    c.Write(CadTexts.Get("cmd.spline.invalid-the-spline-cannot-be-made"));
                    yield break;
                }

                if (spline != null)
                {
                    c.Apply(null, s => s.Append(c.Space, spline));
                }

                yield break;
            }
        }

        /// <summary>
        /// The cubic AutoCAD's SPLINE of the fit method makes through points: knots by the chord, the square root of it or one
        /// step each, the tolerance written, the start tangent as the vector it was given and the end tangent as given,
        /// closed through the first point where asked; null for fewer than two points, or three for a closed one.
        /// </summary>
        private static DxfSpline FitSpline(
            CadCommandContext c,
            IReadOnlyList<GeoPoint3> points,
            int knots,
            double tolerance,
            GeoVector2? start,
            GeoVector2? end,
            bool close,
            GeoVector2? closeTangent = null
        )
        {
            if (points.Count < (close ? 3 : 2))
            {
                return null;
            }

            DxfKnotParameterizationEnum knotParam =
                knots == 1 ? DxfKnotParameterizationEnum.SqrtChord
                : knots == 2 ? DxfKnotParameterizationEnum.Uniform
                : DxfKnotParameterizationEnum.Chord;

            if (close)
            {
                var ring = new List<GeoPoint3>(points);

                if (!ring[0].IsEqualTo(ring[ring.Count - 1], c.Session.Tolerance))
                {
                    ring.Add(ring[0]);
                }

                GeoVector3? seamDir = closeTangent.HasValue
                    ? new GeoVector3(closeTangent.Value.X, closeTangent.Value.Y, 0.0)
                    : DefaultCloseTangent(ring);

                if (seamDir.HasValue)
                {
                    var closedSpline = new DxfSpline();
                    CloseFitSpline(closedSpline, ring, tolerance, knotParam, seamDir.Value);
                    return Current(c, closedSpline);
                }
            }

            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(points, 3, tolerance)
            {
                KnotParam = knotParam,
                StartTangent = !close && start.HasValue ? new GeoVector3(start.Value.X, start.Value.Y, 0.0) : default,
                EndTangent = !close && end.HasValue ? new GeoVector3(end.Value.X, end.Value.Y, 0.0) : default,
                TangentsExist = !close && (start.HasValue || end.HasValue),
                Periodic = close,
            };
            return Current(c, spline);
        }

        /// <summary>
        /// Makes <paramref name="spline"/> the closed spline of fit points AutoCAD 2021 makes: one clamped cubic through the
        /// ring (the points and the first again as the last), closed and not periodic, with the same unit tangent at both
        /// ends. The ring (30, 30), (70, 30), (70, 70), (30, 70) and (30, 30) gives 7 control points, the first and the last
        /// at (30, 30).
        /// </summary>
        internal static void CloseFitSpline(
            DxfSpline spline,
            IReadOnlyList<GeoPoint3> ring,
            double tolerance,
            DxfKnotParameterizationEnum knotParam,
            GeoVector3 seamTangent
        )
        {
            // Mark the spline closed first so FitData's setter passes closed=true, periodic=false and keeps the seam tangent.
            spline.NurbsData = new DxfSpline(
                1,
                false,
                true,
                false,
                new[] { ring[0], ring[1] },
                new[] { 0.0, 0.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-10
            ).NurbsData;
            spline.FitData = new DxfFitData(ring, 3, tolerance)
            {
                KnotParam = knotParam,
                StartTangent = seamTangent,
                EndTangent = seamTangent,
                TangentsExist = true,
                Periodic = false,
            };
        }

        /// <summary>
        /// AutoCAD 2021's default seam tangent when Enter is pressed at fit-mode SPLINE's <c>Specify tangent:</c> prompt:
        /// the unit derivative at <c>t = 0</c> of the cubic Lagrange polynomial through the first four points of the closed
        /// ring (<c>P0, P1, P2, P3</c>, with <c>P3 = P0</c> on a 3-point loop) under centripetal (square-root-chord)
        /// parameterization, regardless of the spline's <c>SPLKNOTS</c> setting.
        /// </summary>
        internal static GeoVector3? DefaultCloseTangent(IReadOnlyList<GeoPoint3> ring)
        {
            if (ring.Count < 4)
            {
                return null;
            }

            GeoPoint3 p0 = ring[0];
            GeoPoint3 p1 = ring[1];
            GeoPoint3 p2 = ring[2];
            GeoPoint3 p3 = ring[3];
            double d1 = Math.Sqrt((p1 - p0).Length);
            double d2 = Math.Sqrt((p2 - p1).Length);
            double d3 = Math.Sqrt((p3 - p2).Length);

            if (d1 <= 1E-12 || d2 <= 1E-12 || d3 <= 1E-12)
            {
                return null;
            }

            double t1 = d1;
            double t2 = t1 + d2;
            double t3 = t2 + d3;
            double c1 = (t2 * t3) / (t1 * d2 * (d2 + d3));
            double c2 = -(t1 * t3) / (t2 * d2 * d3);
            double c3 = (t1 * t2) / (t3 * (d2 + d3) * d3);
            GeoVector3 tangent = (p1 - p0) * c1 + (p2 - p0) * c2 + (p3 - p0) * c3;
            double len = tangent.Length;
            return len > 1E-12 ? tangent / len : (GeoVector3?)null;
        }

        /// <summary>
        /// Builds a closed periodic NURBS spline on control points using AutoCAD 2021's clamped periodic representation
        /// (shared by the SPLINE command and MCP <c>add_spline</c>).
        /// </summary>
        internal static DxfSpline PeriodicControlSpline(int degree, IReadOnlyList<GeoPoint3> points)
        {
            var spline = new DxfSpline();
            spline.SetPeriodicControlPoints(degree, points.ToList());
            return spline;
        }

        /// <summary>
        /// The spline of control vertices AutoCAD's SPLINE of the CV method makes on points: of the degree, lowered to the
        /// points less one where they are fewer, clamped, its knots a step apart; closed, the periodic spline on the points as
        /// SPLINEDIT closes one, of the degree asked however few the points. Null for fewer than two points, or three for a
        /// closed one.
        /// </summary>
        private static DxfSpline ControlSpline(
            CadCommandContext c,
            IReadOnlyList<GeoPoint3> points,
            int degree,
            bool close
        )
        {
            if (points.Count < (close ? 3 : 2))
            {
                return null;
            }

            List<GeoPoint3> polygon = points.ToList();
            DxfSpline spline;

            if (close)
            {
                return Current(c, PeriodicControlSpline(degree, polygon));
            }

            int p = Math.Min(degree, polygon.Count - 1);
            var knots = new List<double>(polygon.Count + p + 1);

            for (int i = 0; i <= p; i++)
            {
                knots.Add(0.0);
            }

            for (int i = 1; i < polygon.Count - p; i++)
            {
                knots.Add(i);
            }

            for (int i = 0; i <= p; i++)
            {
                knots.Add(polygon.Count - p);
            }

            spline = new DxfSpline(p, false, false, false, polygon, knots, null, 1E-10, 1E-10);
            return Current(c, spline);
        }

        /// <summary>
        /// The Object option: "Select polyline:" until Enter, each 2D polyline fitted with a spline (PEDIT Spline)
        /// replaced by the spline on its frame, with the polyline's layer, colour and look, all in one undo step. What else was
        /// picked, a polyline that is not so fitted among it, is "Only spline fitted polylines can be converted to splines."
        /// and "Unable to convert the selected object." (or "Unable to convert 3 selected objects."); nothing picked is "None
        /// found.".
        /// </summary>
        private static IEnumerable<CadPrompt> SplineObjects(CadCommandContext c, bool cv)
        {
            yield return CadPrompt.ForSelection(
                cv ? CadTexts.Get("cmd.spline.select-polyline") : CadTexts.Get("cmd.spline.select-spline-fit-polyline")
            );
            IReadOnlyList<string> picked =
                c.Input.Kind == CadInputKind.Selection ? c.Input.Handles : Array.Empty<string>();

            if (picked.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.spline.none-found"));
                yield break;
            }

            bool erase = EraseDefiningObjects(c.Session);
            var convert = new List<string>();
            int refused = 0;

            foreach (string handle in picked.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (
                    c.Document.FindEntity(handle) is DxfPolyline2d polyline
                    && (
                        polyline.PolyType == DxfPoly2dType.QuadSplinePoly
                        || polyline.PolyType == DxfPoly2dType.CubicSplinePoly
                    )
                )
                {
                    if (!erase || CanChange(c, handle, "converted"))
                    {
                        convert.Add(handle);
                    }
                }
                else
                {
                    refused++;
                }
            }

            if (convert.Count > 0)
            {
                List<CadEditRecord> planned = erase
                    ? convert.Select(h => new CadEditRecord(CadEditRecordKind.Erased, h)).ToList()
                    : null;
                c.Apply(planned, s =>
                {
                    foreach (string handle in convert)
                    {
                        var polyline = (DxfPolyline2d)s.Document.FindEntity(handle);
                        DxfSpline spline = polyline.Spline;
                        spline.SetPropertiesFrom(polyline);
                        CadSpace where = s.Document.FindSpace(handle);

                        if (erase)
                        {
                            polyline.Erase();
                        }

                        s.Append(where, spline);
                    }
                });
            }

            if (refused > 0)
            {
                c.Write(CadTexts.Get("cmd.spline.only-spline-fitted-polylines-can-be"));
                c.Write(
                    refused == 1
                        ? CadTexts.Get("cmd.spline.unable-to-convert-the-selected-object")
                        : CadTexts.Plural("cmd.spline.unable-to-convert-selected-objects", refused)
                );
            }
        }
    }
}
