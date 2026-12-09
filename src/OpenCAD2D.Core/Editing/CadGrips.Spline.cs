using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips of a spline and the edits of their hover menu: stretch a point, add one, take one out.</summary>
    public static partial class CadGrips
    {
        /// <summary>How many points a spline's grips stand on: its fit points where it has them, else its control points.</summary>
        internal static int SplineGripCount(DxfSpline spline) =>
            spline.HasFitData ? spline.NumFitPoints : spline.NumControlPoints;

        internal static GeoPoint3 SplinePoint(DxfSpline spline, int index) =>
            spline.HasFitData ? spline.GetFitPointAt(index) : spline.GetControlPointAt(index);

        /// <summary>Whether a spline has more points than it can do without: more than two fit points, or more control points than its degree.</summary>
        internal static bool SplineCanLoseAPoint(DxfSpline spline) =>
            spline.HasFitData ? spline.NumFitPoints > 2 : spline.NumControlPoints > spline.Degree + 1;

        /// <summary>
        /// The grips of a spline, as AutoCAD 2021's GetGripPoints gives them: one on each fit point where it has fit data,
        /// else one on each control point, in order, each a <see cref="CadGripKind.Vertex"/>, followed by the method switch
        /// triangle beside the first point (<see cref="CadGripKind.SplineMethod"/>).
        /// </summary>
        private static void SplineGrips(
            DxfSpline spline,
            double unitsPerPixel,
            int gripSize,
            Action<CadGripKind, GeoPoint2, GeoVector2> add
        )
        {
            int n = spline.IsNull ? 0 : SplineGripCount(spline);

            for (int i = 0; i < n; i++)
            {
                GeoPoint3 at = SplinePoint(spline, i);
                add(CadGripKind.Vertex, new GeoPoint2(at.X, at.Y), default);
            }

            if (n > 0)
            {
                // AutoCAD 2021 GetGripPoints (probed): 4 grip sizes right of and below the first point.
                GeoPoint3 first = SplinePoint(spline, 0);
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
            if (!(entity is DxfSpline spline) || index < 0 || index >= SplineGripCount(spline) || !to.IsValid)
            {
                return false;
            }

            GeoPoint3 was = SplinePoint(spline, index);
            var moved = new GeoPoint3(to.X, to.Y, was.Z);

            try
            {
                if (spline.HasFitData)
                {
                    spline.SetFitPointAt(index, moved);
                }
                else
                {
                    spline.SetControlPointAt(index, moved);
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
        /// Puts a point into a spline at a point of the plan, as <see cref="AddVertex"/> says; also what its prompt previews on
        /// a copy. A fit point goes after the fit point of the grip (after the last it extends the end); a control point goes
        /// with the knot at the point of the curve nearest the point, which must be inside the curve.
        /// </summary>
        /// <returns>Whether it was put in.</returns>
        internal static bool SplineAddAt(DxfEntity entity, int gripIndex, GeoPoint2 point)
        {
            if (
                !(entity is DxfSpline spline)
                || gripIndex < 0
                || gripIndex >= SplineGripCount(spline)
                || !point.IsValid
            )
            {
                return false;
            }

            var at = new GeoPoint3(point.X, point.Y, SplinePoint(spline, gripIndex).Z);

            try
            {
                if (spline.HasFitData)
                {
                    spline.InsertFitPointAt(gripIndex + 1, at);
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

            if (gripIndex < 0 || gripIndex >= SplineGripCount(spline))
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

            GeoPoint3 grip = SplinePoint(spline, gripIndex);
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

            if (gripIndex < 0 || gripIndex >= SplineGripCount(spline))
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

            GeoPoint3 grip = SplinePoint(spline, gripIndex);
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

            if (gripIndex < 0 || gripIndex >= spline.NumControlPoints)
            {
                return CadEditResult.Refuse("The spline has no grip " + gripIndex + ".");
            }

            if (!TryRefineParameter(spline, gripIndex, out double param))
            {
                return CadEditResult.Refuse("The spline cannot be refined at that vertex.");
            }

            GeoPoint3 grip = spline.GetControlPointAt(gripIndex);
            return Reshape(document, handle, "Refine vertices", CadCommands.Values(grip.X, grip.Y), null, () =>
            {
                var s = (DxfSpline)document.FindEntity(handle);
                s.InsertKnot(param);
                return true;
            });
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
