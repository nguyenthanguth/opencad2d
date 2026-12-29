using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips of a spline and the edits of their hover menu: stretch a point, add one, take one out.</summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// Whether a spline has more points than it can do without: more than two fit points, or more grips of control points
        /// than its degree and one.
        /// </summary>
        internal static bool SplineCanLoseAPoint(DxfSpline spline) =>
            spline.HasFitData ? spline.NumFitPoints > 2 : spline.GetGripPoints().Count > spline.Degree + 1;

        /// <summary>
        /// The grips of a spline, as AutoCAD 2021's GetGripPoints gives them: one on each fit point where it has fit data,
        /// else one on each control point, of a periodic spline those of one period, in order (the points of
        /// <see cref="DxfSpline.GetGripPoints"/>), each a <see cref="CadGripKind.Vertex"/>, followed by the method switch
        /// triangle beside the first point (<see cref="CadGripKind.SplineMethod"/>).
        /// </summary>
        private static void SplineGrips(
            DxfSpline spline,
            double unitsPerPixel,
            int gripSize,
            Action<CadGripKind, GeoPoint2, GeoVector2> add
        )
        {
            IReadOnlyList<GeoPoint3> points = spline.IsNull ? Array.Empty<GeoPoint3>() : spline.GetGripPoints();

            foreach (GeoPoint3 at in points)
            {
                add(CadGripKind.Vertex, new GeoPoint2(at.X, at.Y), default);
            }

            if (points.Count > 0)
            {
                // AutoCAD 2021 GetGripPoints (probed): 4 grip sizes right of and below the first point.
                GeoPoint3 first = points[0];
                int size = gripSize > 0 ? gripSize : 5;
                double unit = unitsPerPixel > 0.0 && !double.IsInfinity(unitsPerPixel) ? unitsPerPixel : 1.0;
                double offset = 4.0 * size * unit;
                add(
                    CadGripKind.SplineMethod,
                    new GeoPoint2(first.X + offset, first.Y - offset),
                    new GeoVector2(0.0, -1.0)
                );
            }
        }

        /// <summary>
        /// Takes a point of a spline to a point of the plan, the height it had kept: a fit point moved makes the spline fit
        /// through it, a control point moved bends the curve with it. Also what the Stretch of the menu does to a spline.
        /// </summary>
        private static bool SplineStretchAt(DxfEntity entity, int index, GeoPoint2 to)
        {
            if (!(entity is DxfSpline spline) || index < 0 || !to.IsValid)
            {
                return false;
            }

            IReadOnlyList<GeoPoint3> points = spline.GetGripPoints();

            if (index >= points.Count)
            {
                return false;
            }

            GeoPoint3 was = points[index];
            var moved = new GeoPoint3(to.X, to.Y, was.Z);

            try
            {
                if (MovesByTheLibrary(spline, points))
                {
                    spline.MoveGripPointsAt(new[] { index }, moved - was);
                }
                else if (spline.HasFitData)
                {
                    spline.SetFitPointAt(index, moved);
                }
                else
                {
                    MoveControlVertex(spline, index, moved, Tolerance.Default);
                }

                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>
        /// Whether a spline's grips are moved by the library's <see cref="DxfSpline.MoveGripPointsAt"/>: a closed or periodic
        /// spline of fit points, or a periodic one by control points, whose grips are those of one period and not its control
        /// points. A closed fit spline whose seam moves alone is opened, as AutoCAD 2021 opens it.
        /// </summary>
        internal static bool MovesByTheLibrary(DxfSpline spline, IReadOnlyList<GeoPoint3> grips) =>
            spline.HasFitData
                ? spline.Closed || spline.IsPeriodic
                : spline.IsPeriodic && grips.Count != spline.NumControlPoints;

        /// <summary>
        /// Moves some control points of a spline by one step, each in turn from where it was, the lowest first, as AutoCAD
        /// 2021's MoveGripPointsAt and STRETCH move a spline whose grips are its control points.
        /// </summary>
        internal static void MoveControlVertices(DxfSpline spline, IEnumerable<int> indices, GeoVector3 step)
        {
            IReadOnlyList<GeoPoint3> was = spline.ControlPoints;
            bool met = EndsMeet(spline, Tolerance.Default);

            foreach (int index in indices.OrderBy(i => i))
            {
                MoveTied(spline, index, was[index] + step, Tolerance.Default);
            }

            OpenWhereEndsPart(spline, met, Tolerance.Default);
        }

        /// <summary>
        /// Moves a control point, a spline whose ends meet smoothly staying so, as AutoCAD 2021 moves one by its grip, by
        /// SPLINEDIT and by SetControlPointAt. SPLINE's closed cubic of control vertices has 8 control points, the first and
        /// the last at the seam, half way between the second and the seventh: the second moved to (33, 33) takes the seam to
        /// the middle again, and the seam moved takes the second and the seventh along by the same step. A spline whose ends
        /// meet at a corner, or do not meet, has only the point given moved; one of the two ends moved alone opens it.
        /// </summary>
        internal static void MoveControlVertex(DxfSpline spline, int index, GeoPoint3 target, Tolerance tolerance)
        {
            bool met = EndsMeet(spline, tolerance);
            MoveTied(spline, index, target, tolerance);
            OpenWhereEndsPart(spline, met, tolerance);
        }

        private static bool EndsMeet(DxfSpline spline, Tolerance tolerance) =>
            spline.NumControlPoints > 1
            && spline.GetControlPointAt(0).IsEqualTo(spline.GetControlPointAt(spline.NumControlPoints - 1), tolerance);

        // AutoCAD 2021 calls a spline closed where its ends meet: one end of a corner at the seam moved by its grip left it
        // open (Closed False), both moved left it closed. The library reads the flag, which is taken off here.
        private static void OpenWhereEndsPart(DxfSpline spline, bool met, Tolerance tolerance)
        {
            if (!met || !spline.Closed || EndsMeet(spline, tolerance))
            {
                return;
            }

            List<double> weights = null;

            if (spline.IsRational)
            {
                weights = Enumerable.Range(0, spline.NumControlPoints).Select(spline.WeightAt).ToList();
            }

            spline.SetNurbsData(
                spline.Degree,
                weights != null,
                false,
                false,
                new List<GeoPoint3>(spline.ControlPoints),
                new List<double>(spline.Knots),
                weights
            );
        }

        private static void MoveTied(DxfSpline spline, int index, GeoPoint3 target, Tolerance tolerance)
        {
            int n = spline.NumControlPoints;

            if ((index > 1 && index < n - 2) || !HasSmoothSeam(spline, tolerance, out double share))
            {
                spline.SetControlPointAt(index, target);
                return;
            }

            if (index == 0 || index == n - 1)
            {
                GeoVector3 step = target - spline.GetControlPointAt(index);
                spline.SetControlPointAt(1, spline.GetControlPointAt(1) + step);
                spline.SetControlPointAt(n - 2, spline.GetControlPointAt(n - 2) + step);
            }
            else
            {
                spline.SetControlPointAt(index, target);
                GeoPoint3 before = spline.GetControlPointAt(n - 2);
                target = before + (spline.GetControlPointAt(1) - before) * share;
            }

            spline.SetControlPointAt(0, target);
            spline.SetControlPointAt(n - 1, target);
        }

        // Whether the first control point is the last and the curve passes it without a corner or a change of speed; and where
        // the seam stands on the way from the last point but one to the second.
        private static bool HasSmoothSeam(DxfSpline spline, Tolerance tolerance, out double share)
        {
            share = 0.0;
            int n = spline.NumControlPoints;
            int degree = spline.Degree;

            if (spline.HasFitData || degree < 2 || n < 4)
            {
                return false;
            }

            GeoPoint3 seam = spline.GetControlPointAt(0);

            if (!seam.IsEqualTo(spline.GetControlPointAt(n - 1), tolerance))
            {
                return false;
            }

            IReadOnlyList<double> knots = spline.Knots;
            bool rational = spline.IsRational;
            double first = knots[degree + 1] - knots[degree];
            double last = knots[n] - knots[n - 1];

            if (!(first > 0.0) || !(last > 0.0))
            {
                return false;
            }

            double leaving = (rational ? spline.WeightAt(1) / spline.WeightAt(0) : 1.0) / first;
            double arriving = (rational ? spline.WeightAt(n - 2) / spline.WeightAt(n - 1) : 1.0) / last;
            GeoVector3 out1 = (spline.GetControlPointAt(1) - seam) * leaving;
            GeoVector3 in1 = (seam - spline.GetControlPointAt(n - 2)) * arriving;

            if (!(out1.Subtract(in1).Length <= 1E-9 * (out1.Length + in1.Length)))
            {
                return false;
            }

            share = arriving / (arriving + leaving);
            return true;
        }

        /// <summary>
        /// Puts a point into a spline at a point of the plan, as <see cref="AddVertex"/> says; also what its prompt previews on
        /// a copy. A fit point goes after the fit point of the grip (after the last it extends the end); a control point goes
        /// with the knot at the point of the curve nearest the point, which must be inside the curve.
        /// </summary>
        /// <returns>Whether it was put in.</returns>
        internal static bool SplineAddAt(DxfEntity entity, int gripIndex, GeoPoint2 point)
        {
            if (!(entity is DxfSpline spline) || gripIndex < 0 || !point.IsValid)
            {
                return false;
            }

            IReadOnlyList<GeoPoint3> grips = spline.GetGripPoints();

            if (gripIndex >= grips.Count)
            {
                return false;
            }

            var at = new GeoPoint3(point.X, point.Y, grips[gripIndex].Z);

            try
            {
                if (spline.HasFitData)
                {
                    spline.InsertFitPointAt(gripIndex + 1, at);
                    return true;
                }

                if (TryPeriod(spline, out List<double> period, out List<GeoPoint3> around, out List<double> heavy))
                {
                    AddToPeriod(spline, period, around, heavy, gripIndex, at);
                    return true;
                }

                int degree = spline.Degree;
                var pts = new List<GeoPoint3>(spline.ControlPoints);
                var knots = new List<double>(spline.Knots);
                bool rational = spline.IsRational;
                List<double> weights = null;

                if (rational)
                {
                    weights = new List<double>(pts.Count + 1);

                    for (int i = 0; i < pts.Count; i++)
                    {
                        weights.Add(spline.WeightAt(i));
                    }
                }

                int n = pts.Count;

                if (n < degree + 1 || knots.Count != n + degree + 1)
                {
                    return false;
                }

                pts.Insert(gripIndex + 1, at);
                weights?.Insert(gripIndex + 1, 1.0);

                if (gripIndex < n - 1)
                {
                    double g0 = Greville(knots, degree, gripIndex);
                    double g1 = Greville(knots, degree, gripIndex + 1);
                    double start = knots[degree];
                    double end = knots[n];
                    double inserted = (g0 + g1) / 2.0;

                    if (!(inserted > start && inserted < end))
                    {
                        inserted = (start + end) / 2.0;
                    }

                    int pos = degree + 1;

                    while (pos < n && knots[pos] < inserted)
                    {
                        pos++;
                    }

                    knots.Insert(pos, inserted);
                }
                else
                {
                    double start = knots[degree];
                    double end = knots[n];
                    double span = end - start;
                    double step = span > 1E-12 ? span / Math.Max(1, n - degree) : 1.0;

                    for (int i = n; i < knots.Count; i++)
                    {
                        knots[i] = end + step;
                    }

                    knots.Insert(n, end);
                }

                spline.SetNurbsData(degree, rational, spline.Closed, spline.IsPeriodic, pts, knots, weights);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static CadEditResult AddSplineVertex(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 point
        )
        {
            var spline = (DxfSpline)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, spline.Layer))
            {
                return CadEditResult.Refuse("The object is on a locked layer.");
            }

            IReadOnlyList<GeoPoint3> grips = spline.GetGripPoints();

            if (gripIndex < 0 || gripIndex >= grips.Count)
            {
                return CadEditResult.Refuse("The spline has no grip " + gripIndex + ".");
            }

            if (!SplineAddAt(spline.Clone(), gripIndex, point))
            {
                return CadEditResult.Refuse(
                    spline.HasFitData
                        ? "The fit point cannot be put there."
                        : "The point is not inside the spline's curve."
                );
            }

            GeoPoint3 grip = grips[gripIndex];
            return Reshape(
                document,
                handle,
                spline.HasFitData ? "Add fit point" : "Add vertex",
                CadCommands.Values(grip.X, grip.Y),
                CadCommands.Values(point.X, point.Y),
                () => SplineAddAt(document.FindEntity(handle), gripIndex, point)
            );
        }

        private static CadEditResult RemoveSplineVertex(CadDocument document, string handle, int gripIndex)
        {
            var spline = (DxfSpline)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, spline.Layer))
            {
                return CadEditResult.Refuse("The object is on a locked layer.");
            }

            IReadOnlyList<GeoPoint3> grips = spline.GetGripPoints();

            if (gripIndex < 0 || gripIndex >= grips.Count)
            {
                return CadEditResult.Refuse("The spline has no grip " + gripIndex + ".");
            }

            if (!SplineCanLoseAPoint(spline))
            {
                return CadEditResult.Refuse(
                    spline.HasFitData
                        ? "A spline keeps two fit points at least."
                        : "A spline keeps as many control points as its degree and one."
                );
            }

            GeoPoint3 grip = grips[gripIndex];
            return Reshape(
                document,
                handle,
                spline.HasFitData ? "Remove fit point" : "Remove vertex",
                CadCommands.Values(grip.X, grip.Y),
                null,
                () =>
                {
                    var s = (DxfSpline)document.FindEntity(handle);

                    if (s.HasFitData)
                    {
                        s.RemoveFitPointAt(gripIndex);
                    }
                    else if (TryPeriod(s, out List<double> period, out List<GeoPoint3> around, out List<double> heavy))
                    {
                        RemoveFromPeriod(s, period, around, heavy, gripIndex);
                    }
                    else
                    {
                        s.RemoveControlPointAt(gripIndex);
                    }

                    return true;
                }
            );
        }

        private static double Greville(IReadOnlyList<double> knots, int degree, int index)
        {
            double sum = 0.0;

            for (int j = 1; j <= degree; j++)
            {
                sum += knots[index + j];
            }

            return sum / degree;
        }

        /// <summary>Switches a spline between fit points and control vertices, one undo step.</summary>
        internal static CadEditResult SetSplineMethod(CadDocument document, string handle, bool fitPoints)
        {
            if (!(document.FindEntity(handle) is DxfSpline spline))
            {
                return CadEditResult.Refuse("The drawing has no spline " + handle + ".");
            }

            if (CadLayerEditor.IsLocked(document.Database, spline.Layer))
            {
                return CadEditResult.Refuse("The object is on a locked layer.");
            }

            if (fitPoints == spline.HasFitData)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return Reshape(
                document,
                handle,
                "Spline method",
                spline.HasFitData ? "Fit" : "CV",
                fitPoints ? "Fit" : "CV",
                () =>
                {
                    var s = (DxfSpline)document.FindEntity(handle);

                    if (!fitPoints)
                    {
                        s.PurgeFitData();
                        return true;
                    }

                    return ConvertSplineToFit(s);
                }
            );
        }

        private static bool ConvertSplineToFit(DxfSpline spline)
        {
            try
            {
                double start = spline.StartParam;
                double end = spline.EndParam;

                if (!(end > start))
                {
                    return false;
                }

                var parameters = new List<double>();

                foreach (double k in spline.Knots)
                {
                    if (k >= start - 1E-12 && k <= end + 1E-12)
                    {
                        double clamped = Math.Max(start, Math.Min(end, k));

                        if (parameters.Count == 0 || Math.Abs(clamped - parameters[parameters.Count - 1]) > 1E-9)
                        {
                            parameters.Add(clamped);
                        }
                    }
                }

                int wanted = Math.Max(3, spline.NumControlPoints - spline.Degree + 1);

                if (parameters.Count < wanted)
                {
                    parameters.Clear();

                    for (int i = 0; i < wanted; i++)
                    {
                        parameters.Add(start + (end - start) * i / (wanted - 1));
                    }
                }

                var fit = new List<GeoPoint3>(parameters.Count);

                foreach (double t in parameters)
                {
                    fit.Add(spline.GetPointAtParameter(t));
                }

                GeoVector3 d0 = spline.GetFirstDerivative(start);
                GeoVector3 d1 = spline.GetFirstDerivative(end);
                var data = new DxfFitData(fit, spline.Degree, 0.0);

                if (d0.Length > 1E-9 && d1.Length > 1E-9)
                {
                    data.StartTangent = d0 / d0.Length;
                    data.EndTangent = d1 / d1.Length;
                    data.TangentsExist = true;
                }

                spline.FitData = data;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>Updates the start or end tangent of a fit spline toward <paramref name="target"/>; also previews on a copy.</summary>
        internal static bool SplineTangentAt(DxfEntity entity, int gripIndex, GeoPoint2 target)
        {
            if (
                !(entity is DxfSpline spline)
                || !spline.HasFitData
                || spline.Closed
                || !target.IsValid
                || (gripIndex != 0 && gripIndex != spline.NumFitPoints - 1)
            )
            {
                return false;
            }

            GeoPoint3 anchor = spline.GetFitPointAt(gripIndex);
            var dir = new GeoVector3(target.X - anchor.X, target.Y - anchor.Y, 0.0);

            if (!(dir.Length > 1E-9))
            {
                return false;
            }

            dir = dir / dir.Length;

            try
            {
                DxfFitData data = spline.FitData;

                if (gripIndex == 0)
                {
                    data.StartTangent = dir;
                }
                else
                {
                    data.EndTangent = dir;
                }

                data.TangentsExist = true;
                spline.FitData = data;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>Commits Tangent Direction on a fit spline's start or end grip, one undo step.</summary>
        internal static CadEditResult SetSplineTangent(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 target
        )
        {
            if (!(document.FindEntity(handle) is DxfSpline spline) || !spline.HasFitData)
            {
                return CadEditResult.Refuse("Only a fit spline supports tangent direction editing.");
            }

            if (CadLayerEditor.IsLocked(document.Database, spline.Layer))
            {
                return CadEditResult.Refuse("The object is on a locked layer.");
            }

            if (!SplineTangentAt(spline.Clone(), gripIndex, target))
            {
                return CadEditResult.Refuse("A tangent direction needs a point apart from the fit point.");
            }

            GeoPoint3 anchor = spline.GetFitPointAt(gripIndex);
            return Reshape(
                document,
                handle,
                "Tangent direction",
                CadCommands.Values(anchor.X, anchor.Y),
                CadCommands.Values(target.X, target.Y),
                () => SplineTangentAt(document.FindEntity(handle), gripIndex, target)
            );
        }

        /// <summary>Refines a control-vertex spline near <paramref name="gripIndex"/> by inserting a knot while keeping the curve's shape.</summary>
        internal static CadEditResult RefineSplineVertex(CadDocument document, string handle, int gripIndex)
        {
            if (!(document.FindEntity(handle) is DxfSpline spline) || spline.HasFitData)
            {
                return CadEditResult.Refuse("Only a control-vertex spline can refine vertices.");
            }

            if (CadLayerEditor.IsLocked(document.Database, spline.Layer))
            {
                return CadEditResult.Refuse("The object is on a locked layer.");
            }

            IReadOnlyList<GeoPoint3> grips = spline.GetGripPoints();

            if (gripIndex < 0 || gripIndex >= grips.Count)
            {
                return CadEditResult.Refuse("The spline has no grip " + gripIndex + ".");
            }

            double param;

            if (TryPeriod(spline, out List<double> period, out _, out _))
            {
                param = RefineInPeriod(period, spline.Degree, gripIndex);
            }
            else if (!TryRefineParameter(spline, gripIndex, out param))
            {
                return CadEditResult.Refuse("The spline cannot be refined at that vertex.");
            }

            GeoPoint3 grip = grips[gripIndex];
            return Reshape(document, handle, "Refine vertices", CadCommands.Values(grip.X, grip.Y), null, () =>
            {
                var s = (DxfSpline)document.FindEntity(handle);
                s.InsertKnot(param);
                return true;
            });
        }

        /// <summary>
        /// The knots, control points and weights of one period of a periodic spline by control points, the points being its
        /// grips; false for a spline of another kind.
        /// </summary>
        internal static bool TryPeriod(
            DxfSpline spline,
            out List<double> period,
            out List<GeoPoint3> points,
            out List<double> weights
        )
        {
            period = null;
            points = null;
            weights = null;

            if (spline.HasFitData || !spline.IsPeriodic)
            {
                return false;
            }

            IReadOnlyList<GeoPoint3> control = spline.ControlPoints;
            var held = new List<double>();

            if (spline.IsRational)
            {
                for (int i = 0; i < control.Count; i++)
                {
                    held.Add(spline.WeightAt(i));
                }
            }

            if (
                !DxfNurbsEdit.TryPeriodicForm(
                    spline.Degree,
                    new List<double>(spline.Knots),
                    DxfNurbsEdit.Homogeneous(control, spline.IsRational ? held : null),
                    out period,
                    out List<double[]> polygon
                )
            )
            {
                return false;
            }

            DxfNurbsEdit.Split(polygon, out points, out weights);
            weights = spline.IsRational ? weights : null;
            return true;
        }

        /// <summary>Writes a periodic spline anew from one period, clamped at both ends as AutoCAD keeps one.</summary>
        internal static void SetPeriod(
            DxfSpline spline,
            List<double> period,
            List<GeoPoint3> points,
            List<double> weights
        )
        {
            int degree = spline.Degree;
            DxfNurbsEdit.ClampPeriodic(
                degree,
                period,
                DxfNurbsEdit.Homogeneous(points, weights),
                out List<double> knots,
                out List<double[]> pw
            );
            DxfNurbsEdit.Split(pw, out List<GeoPoint3> control, out List<double> clamped);
            spline.SetNurbsData(
                degree,
                weights != null,
                spline.Closed,
                true,
                control,
                knots,
                weights != null ? clamped : null
            );
        }

        /// <summary>The knot of a periodic spline of any index, a period on for each turn past its own.</summary>
        private static double PeriodKnot(List<double> period, int index)
        {
            int m = period.Count - 1;
            int turns = (index < 0 ? index - m + 1 : index) / m;
            return period[index - turns * m] + turns * (period[m] - period[0]);
        }

        /// <summary>The parameter a grip of a periodic spline works most at, within the period.</summary>
        private static double PeriodGreville(List<double> period, int degree, int index)
        {
            double sum = 0.0;

            for (int j = 1; j <= degree; j++)
            {
                sum += PeriodKnot(period, index + j);
            }

            return Within(period, sum / degree);
        }

        private static double Within(List<double> period, double at)
        {
            double start = period[0];
            double length = period[period.Count - 1] - start;
            at = start + (at - start) % length;
            return at < start ? at + length : at;
        }

        /// <summary>A grip's parameter, or the middle of the span after it where that is a knot already.</summary>
        private static double RefineInPeriod(List<double> period, int degree, int index)
        {
            double at = PeriodGreville(period, degree, index);

            for (int i = 0; i + 1 < period.Count; i++)
            {
                if (at < period[i + 1] - 1E-9 * (period[i + 1] - period[i]))
                {
                    return at > period[i] + 1E-9 * (period[i + 1] - period[i]) ? at : (period[i] + period[i + 1]) / 2.0;
                }
            }

            return (period[0] + period[1]) / 2.0;
        }

        /// <summary>A point put into the period after a grip, with a knot half way between the two grips' parameters.</summary>
        private static void AddToPeriod(
            DxfSpline spline,
            List<double> period,
            List<GeoPoint3> points,
            List<double> weights,
            int index,
            GeoPoint3 at
        )
        {
            double from = PeriodGreville(period, spline.Degree, index);
            double to = PeriodGreville(period, spline.Degree, index + 1);

            if (to < from)
            {
                to += period[period.Count - 1] - period[0];
            }

            double knot = Within(period, (from + to) / 2.0);
            int after = 1;

            while (after < period.Count - 1 && period[after] <= knot)
            {
                after++;
            }

            // A knot there already is not given twice: the middle of the span after it is taken.
            if (!(knot > period[after - 1] && knot < period[after]))
            {
                knot = (period[after - 1] + period[after]) / 2.0;
            }

            period.Insert(after, knot);
            points.Insert(index + 1, at);
            weights?.Insert(index + 1, 1.0);
            SetPeriod(spline, period, points, weights);
        }

        /// <summary>
        /// A point put into a periodic spline where a parameter of the curve is, as SPLINEDIT's Add of AutoCAD 2021 does: the
        /// point itself is the new control point, a knot at the parameter, between the two points that work most about it. On
        /// the periodic cubic of six points and the knots 0 to 6 a point picked where the parameter is 3.58 stands third, and
        /// the knots are 0, 1, 2, 3, 3.58, 4, 5 and 6.
        /// </summary>
        internal static void AddToPeriodAt(
            DxfSpline spline,
            List<double> period,
            List<GeoPoint3> points,
            List<double> weights,
            double parameter,
            GeoPoint3 at
        )
        {
            int m = points.Count;
            double knot = Within(period, parameter);
            int span = 0;

            while (span < m - 1 && period[span + 1] <= knot)
            {
                span++;
            }

            int place = (span - 1 + m) % m;
            period.Insert(span + 1, knot);
            points.Insert(place, at);
            weights?.Insert(place, 1.0);
            SetPeriod(spline, period, points, weights);
        }

        /// <summary>
        /// A point taken out of the period with the knot of its own index, as SPLINEDIT's Delete of AutoCAD 2021 does: the
        /// third point of the knots 0, 1, 3, 4, 6, 7 and 10 takes the knot 3 with it.
        /// </summary>
        internal static void RemoveFromPeriod(
            DxfSpline spline,
            List<double> period,
            List<GeoPoint3> points,
            List<double> weights,
            int index
        )
        {
            period.RemoveAt(index);
            points.RemoveAt(index);
            weights?.RemoveAt(index);
            SetPeriod(spline, period, points, weights);
        }

        private static bool TryRefineParameter(DxfSpline spline, int gripIndex, out double param)
        {
            param = 0.0;
            int p = spline.Degree;
            IReadOnlyList<double> knots = spline.Knots;
            int n = spline.NumControlPoints;

            if (n < p + 1 || knots.Count != n + p + 1)
            {
                return false;
            }

            double start = knots[p];
            double end = knots[n];

            if (!(end > start))
            {
                return false;
            }

            double candidate;

            if (gripIndex == 0)
            {
                double next = end;

                for (int i = p + 1; i <= n; i++)
                {
                    if (knots[i] > start + 1E-12)
                    {
                        next = knots[i];
                        break;
                    }
                }

                candidate = (start + next) / 2.0;
            }
            else if (gripIndex == n - 1)
            {
                double prev = start;

                for (int i = n - 1; i >= p; i--)
                {
                    if (knots[i] < end - 1E-12)
                    {
                        prev = knots[i];
                        break;
                    }
                }

                candidate = (prev + end) / 2.0;
            }
            else
            {
                candidate = Greville(knots, p, gripIndex);
            }

            int mult = 0;

            foreach (double k in knots)
            {
                if (Math.Abs(k - candidate) <= 1E-9)
                {
                    mult++;
                }
            }

            if (!(candidate > start + 1E-12 && candidate < end - 1E-12) || mult >= p)
            {
                double bestSpan = 0.0;

                for (int i = p; i < n; i++)
                {
                    double len = knots[i + 1] - knots[i];

                    if (len > bestSpan)
                    {
                        bestSpan = len;
                        candidate = (knots[i] + knots[i + 1]) / 2.0;
                    }
                }
            }

            param = candidate;
            return param > start && param < end;
        }
    }
}
