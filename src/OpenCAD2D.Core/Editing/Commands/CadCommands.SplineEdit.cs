using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>SPLINEDIT in AutoCAD 2021's words: Close/Open, Join, Fit data, Edit vertex, convert to Polyline, Reverse, Undo and eXit.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// SPLINEDIT: "Select spline:" (a pick that is no spline asks again), then "Enter an option
        /// [Close/Join/Fit data/Edit vertex/convert to Polyline/Reverse/Undo/eXit] &lt;eXit&gt;:" until Enter, Open in place
        /// of Close and without Join for a closed spline, Fit data offered for both fit and CV splines. Fit data asks "Enter a
        /// fit data option [Add/Close/Delete/Kink/Move/Purge/Tangents/toLerance/eXit]" (see <see cref="SplineFitData"/>). Close
        /// makes a spline of fit points the periodic cubic through its points (<see cref="DxfFitData.Periodic"/>) and one of
        /// control points the periodic one of those points with uniform knots; Open on a closed fit spline purges fit data and
        /// splits off the closing span at the last interior knot (<see cref="SplineClosed"/>), and on a CV spline gives the open
        /// uniform cubic back. Join asks "Select any open curves to join to source:", takes what meets the spline end to end and
        /// says "1 object joined to source". Edit vertex asks "Enter a vertex editing option
        /// [Add/Delete/Elevate order/Move/Weight/eXit]" (see <see cref="SplineRefine"/>). Reverse turns the spline round,
        /// "Spline has been reversed.". convert to Polyline asks "Specify a precision &lt;10&gt;:" (sharing PEDIT's remembered
        /// precision and loop, honouring PLINECONVERTMODE and PLINETYPE), replaces the spline and ends the command. Undo takes
        /// back the last change. Each change is a step of undo within the command, the whole one step.
        /// </summary>
        private static IEnumerable<CadPrompt> SplineEdit(CadCommandContext c)
        {
            string handle = null;

            while (handle == null)
            {
                foreach (
                    CadPrompt asked in c.SelectOneFirst(
                        CadPrompt
                            .ForEntity(CadTexts.Get("cmd.spline-edit.select-spline"))
                            .Expecting("Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Previous/AUto"),
                        e => e is DxfSpline,
                        true
                    )
                )
                {
                    yield return asked;
                }

                string picked = c.Input.Handles.FirstOrDefault();

                if (picked == null)
                {
                    yield break;
                }

                if (!(c.Document.FindEntity(picked) is DxfSpline))
                {
                    c.Write(CadTexts.Get("cmd.spline-edit.object-selected-is-not-a-spline"));
                    continue;
                }

                if (CanChange(c, picked, "edited"))
                {
                    handle = picked;
                }
            }

            var marks = new List<CadGroupMark>();

            while (true)
            {
                if (!(c.Document.FindEntity(handle) is DxfSpline spline))
                {
                    yield break;
                }

                var options = new List<string> { spline.Closed ? "Open" : "Close" };

                if (!spline.Closed)
                {
                    options.Add("Join");
                }

                // not translated: a keyword
                options.AddRange(new[] { "Fit data", "Edit vertex", "convert to Polyline", "Reverse", "Undo", "eXit" });
                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), options, "eXit");

                if (c.Input.IsNone || c.Input.Is("eXit"))
                {
                    break;
                }

                if (c.Input.Is("Undo"))
                {
                    PeditUndo(c, marks);
                }
                else if (c.Input.Is("Fit data"))
                {
                    foreach (CadPrompt prompt in SplineFitData(c, handle, marks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Close") || c.Input.Is("Open"))
                {
                    SplineCloseOrOpen(c, handle, marks, c.Input.Is("Close"));
                }
                else if (c.Input.Is("Join"))
                {
                    yield return CadPrompt.ForSelection(CadTexts.Get("cmd.spline-edit.select-any-open-curves-to-join"));

                    if (c.Input.Kind == CadInputKind.Selection)
                    {
                        SplineJoin(c, handle, marks, c.Input.Handles);
                    }
                }
                else if (c.Input.Is("Edit vertex"))
                {
                    foreach (CadPrompt prompt in SplineRefine(c, handle, marks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Reverse"))
                {
                    if (PeditEach(c, new[] { handle }, "Reverse", marks, (s, curve) => curve.ReverseCurve()))
                    {
                        c.Write(CadTexts.Get("cmd.spline-edit.spline-has-been-reversed"));
                    }
                }
                else if (c.Input.Is("convert to Polyline"))
                {
                    var precision = new Ref<int> { Value = 10 };

                    foreach (
                        CadPrompt prompt in PeditPrecision(
                            c,
                            new[] { spline },
                            CadTexts.Get("cmd.spline-edit.specify-a-precision"),
                            precision
                        )
                    )
                    {
                        yield return prompt;
                    }

                    SplineToPolyline(c, handle, precision.Value);
                    yield break;
                }
                else
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-option"));
                }
            }
        }

        /// <summary>
        /// Close and Open of the top menu: a spline of fit points closed through its first point or opened again
        /// (<see cref="SplineClosed"/>), one of control points closed as AutoCAD 2021 closes it, its curve kept and one span
        /// added from its end back to its start (<c>DxfSpline.CloseBySpan</c>), and opened by taking that span off.
        /// </summary>
        private static void SplineCloseOrOpen(CadCommandContext c, string handle, List<CadGroupMark> marks, bool close)
        {
            PeditEach(c, new[] { handle }, close ? "Close" : "Open", marks, (s, curve) =>
                CloseOrOpenSpline((DxfSpline)curve, close, c.Session.Tolerance)
            );
        }

        /// <summary>SPLINEDIT's Close or Open of one spline, which the Closed row of Properties makes too.</summary>
        internal static void CloseOrOpenSpline(DxfSpline spline, bool close, Tolerance tolerance)
        {
            if (spline.HasFitData)
            {
                SplineClosed(spline, close, tolerance);
            }
            else if (close)
            {
                spline.CloseBySpan();
            }
            else if (spline.IsPeriodic)
            {
                spline.OpenPeriodic();
            }
            else
            {
                DropClosingSpan(spline);
            }
        }

        /// <summary>Maps a non-writable custom knot parameterization (from Kink/Trim/Break) to Chord before writing FitData.</summary>
        internal static DxfKnotParameterizationEnum WritableKnotParam(DxfKnotParameterizationEnum param) =>
            param == DxfKnotParameterizationEnum.CustomParameterization ? DxfKnotParameterizationEnum.Chord : param;

        /// <summary>Builds a writable copy of <paramref name="data"/> with <paramref name="points"/>.</summary>
        private static DxfFitData RebuildFitData(DxfFitData data, IReadOnlyList<GeoPoint3> points) =>
            new DxfFitData(points, data.Degree, data.FitTolerance)
            {
                KnotParam = WritableKnotParam(data.KnotParam),
                StartTangent = data.StartTangent,
                EndTangent = data.EndTangent,
                TangentsExist = data.TangentsExist,
                Periodic = data.Periodic,
            };

        /// <summary>
        /// Closes a fit spline through its first point (one clamped cubic through the points and the first again, not
        /// periodic, as AutoCAD 2021 makes it), or opens a closed fit spline as AutoCAD 2021 does
        /// (<see cref="DropClosingSpan"/>).
        /// </summary>
        private static void SplineClosed(DxfSpline spline, bool close, Tolerance tolerance)
        {
            DxfFitData data = spline.FitData;

            if (close)
            {
                data.KnotParam = WritableKnotParam(data.KnotParam);

                // AutoCAD 2021 closes it as one clamped cubic through the points and the first again, not periodic, the
                // seam tangent the unit vector from the last point to the second.
                var ring = data.GetFitPoints().ToList();

                if (ring.Count >= 3)
                {
                    if (!ring[0].IsEqualTo(ring[ring.Count - 1], tolerance))
                    {
                        ring.Add(ring[0]);
                    }

                    GeoVector3 seam = ring[1] - ring[ring.Count - 2];

                    // A ring of fewer than four points or a seam of no length (P1 = Pn-1) keeps the periodic form:
                    // AutoCAD was not probed for those degenerate cases.
                    if (ring.Count >= 4 && seam.Length > 1E-9)
                    {
                        CloseFitSpline(spline, ring, data.FitTolerance, data.KnotParam, seam / seam.Length);
                        return;
                    }
                }

                data.Periodic = true;
                spline.FitData = data;
                return;
            }

            DropClosingSpan(spline);
        }

        /// <summary>
        /// Opens a closed spline that is not periodic as AutoCAD 2021 does: purges any fit data and drops the closing span by
        /// splitting at the largest interior knot strictly below <see cref="DxfCurve.EndParam"/> (falling back to
        /// <see cref="DxfSpline.OpenPeriodic"/> if none exists).
        /// </summary>
        /// <summary>Whether a spline has a knot inside its range, where its closing span can be split off.</summary>
        internal static bool HasInteriorKnot(DxfSpline spline)
        {
            double start = spline.StartParam;
            double end = spline.EndParam;
            double knotTol = Math.Max(1E-9, (end - start) * 1E-9);
            return spline.Knots.Any(k => k < end - knotTol && k > start + knotTol);
        }

        private static void DropClosingSpan(DxfSpline spline)
        {
            IReadOnlyList<double> knots = spline.Knots;
            double start = spline.StartParam;
            double end = spline.EndParam;
            double knotTol = Math.Max(1E-9, (end - start) * 1E-9);
            double splitAt = double.NaN;

            for (int i = knots.Count - 1; i >= 0; i--)
            {
                if (knots[i] < end - knotTol && knots[i] > start + knotTol)
                {
                    splitAt = knots[i];
                    break;
                }
            }

            if (!double.IsNaN(splitAt))
            {
                IReadOnlyList<DxfCurve> pieces = spline.GetSplitCurves(new[] { start, splitAt });

                if (pieces.Count > 0 && pieces[0] is DxfSpline opened)
                {
                    spline.PurgeFitData();
                    spline.NurbsData = opened.NurbsData;
                    return;
                }
            }

            spline.PurgeFitData();
            spline.OpenPeriodic();
        }

        /// <summary>
        /// Join: what of the curves picked is open and meets the spline joins into it, as JOIN joins them into a spline picked
        /// first (the spline's fit data go, as it is made of NURBS); says "1 object joined to source", and where some were
        /// not taken ", 1 object discarded from the operation".
        /// </summary>
        private static void SplineJoin(
            CadCommandContext c,
            string handle,
            List<CadGroupMark> marks,
            IReadOnlyList<string> picked
        )
        {
            var others = new List<string>();
            int discarded = 0;

            Func<string, bool> held = c.Document.RefEditLockTest();

            foreach (string other in picked.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.Equals(other, handle, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (
                    (held == null || !held(other))
                    && CanChange(c, other, "joined")
                    && Joinable(c.Document.FindEntity(other))
                )
                {
                    others.Add(other);
                }
                else
                {
                    discarded++;
                }
            }

            int joined = 0;

            if (others.Count > 0 && c.Document.FindEntity(handle) is DxfSpline sourceSpline)
            {
                // Probe on clones so a 0-joined attempt does not push an empty undo mark, and so planned includes every erased entity.
                var probeSource = (DxfSpline)sourceSpline.Clone();
                List<DxfEntity> probeOthers = others.Select(h => (DxfEntity)c.Document.FindEntity(h).Clone()).ToList();
                IReadOnlyList<int> willTake = probeSource.JoinEntities(probeOthers);

                if (willTake.Count == 0)
                {
                    discarded += others.Count;
                }
                else
                {
                    var joinHandles = willTake.Select(i => others[i]).ToList();
                    var planned = new List<CadEditRecord>
                    {
                        new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Join", null, null),
                    };

                    foreach (string joinedHandle in joinHandles)
                    {
                        planned.Add(new CadEditRecord(CadEditRecordKind.Erased, joinedHandle));
                    }

                    c.OpenUndoStep();
                    CadGroupMark before = c.Document.MarkGroup();
                    CadEditResult result = c.Apply(planned, s =>
                    {
                        var curve = (DxfSpline)s.Document.FindEntity(handle);
                        List<DxfEntity> found = joinHandles.Select(h => s.Document.FindEntity(h)).ToList();
                        IReadOnlyList<int> taken = curve.JoinEntities(found);
                        joined = taken.Count;
                        var joinedAll = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                        foreach (int i in taken)
                        {
                            Gone(s, (DxfCurve)found[i], joinedAll);
                        }
                    });

                    if (result.Succeeded)
                    {
                        marks.Add(before);
                        discarded += others.Count - joined;
                    }
                    else
                    {
                        joined = 0;
                        discarded += others.Count;
                    }
                }
            }

            string told = CadTexts.Plural("cmd.spline-edit.joined-to-source", joined);
            c.Write(
                discarded > 0
                    ? CadTexts.Join(
                        told,
                        ", ",
                        CadTexts.Plural("cmd.spline-edit.discarded-from-the-operation", discarded)
                    )
                    : told
            );
        }

        /// <summary>
        /// Fit data: "Enter a fit data option [Add/Close/Delete/Kink/Move/Purge/Tangents/toLerance/eXit] &lt;eXit&gt;:" until
        /// eXit, with Open in place of Close for a closed spline. Add asks "Specify existing fit point on spline &lt;exit&gt;:"
        /// and then new points ("Specify new fit point to add &lt;exit&gt;:") each put in after the one before; at the first
        /// point it asks "Specify new point or [After/Before] &lt;exit&gt;:", a point typed going before it. Delete takes out
        /// the fit point picked, Kink puts a knot three times at the point of the spline nearest a point picked, so that the
        /// curve bends there with a corner, Move moves the marked fit point and keeps it marked, as Move vertex does, Purge takes
        /// the fit data out and goes back to the top menu, Tangents asks the start and end tangent by a point each ("System
        /// default" at the end taking both away) and toLerance the fit tolerance. A point that is no fit point is "Not a fit
        /// point.". Every change fits the spline through its points anew, as <see cref="DxfSpline.FitData"/> does.
        /// </summary>
        private static IEnumerable<CadPrompt> SplineFitData(
            CadCommandContext c,
            string handle,
            List<CadGroupMark> marks
        )
        {
            while (true)
            {
                if (!(c.Document.FindEntity(handle) is DxfSpline spline))
                {
                    yield break;
                }

                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Get("cmd.spline-edit.enter-a-fit-data-option"),
                        new[]
                        {
                            "Add",
                            spline.Closed ? "Open" : "Close",
                            "Delete",
                            "Kink",
                            "Move",
                            "Purge",
                            "Tangents",
                            "toLerance",
                            "eXit",
                        },
                        "eXit"
                    )
                    .BreakingBeforeKeywords();

                if (c.Input.IsNone || c.Input.Is("eXit"))
                {
                    yield break;
                }

                if (c.Input.Is("Add"))
                {
                    foreach (CadPrompt prompt in SplineFitAdd(c, handle, marks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Close") || c.Input.Is("Open"))
                {
                    SplineCloseOrOpen(c, handle, marks, c.Input.Is("Close"));
                }
                else if (c.Input.Is("Delete"))
                {
                    while (true)
                    {
                        spline = (DxfSpline)c.Document.FindEntity(handle);
                        int minimum = SplineMinFitPoints(spline, c.Session.Tolerance);

                        if (spline.NumFitPoints <= minimum)
                        {
                            c.Write(CadTexts.Get("cmd.spline-edit.cannot-delete-beyond-this"));
                            break;
                        }

                        yield return CadPrompt.ForPoint(
                            CadTexts.Prompt("cmd.spline-edit.specify-existing-fit-point-on-spline", null, "<exit>")
                        );

                        if (!c.Input.IsPoint)
                        {
                            break;
                        }

                        spline = (DxfSpline)c.Document.FindEntity(handle);
                        int index = SplineNearestFit(c, spline, c.Input.Point);

                        if (index < 0)
                        {
                            c.Write(CadTexts.Get("cmd.spline-edit.not-a-fit-point"));
                        }
                        else if (SplineCanRemoveFitPoint(spline, index, c.Session.Tolerance))
                        {
                            Tolerance tol = c.Session.Tolerance;
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Delete fit point", marks, (s, curve) =>
                                SplineRemoveFitPoint((DxfSpline)curve, index, tol)
                            );
                        }
                        else
                        {
                            c.Write(CadTexts.Get("cmd.spline-edit.cannot-delete-beyond-this"));
                        }
                    }
                }
                else if (c.Input.Is("Kink"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Prompt("cmd.spline-edit.specify-a-point-on-the-spline", null, "<exit>")
                        );

                        if (!c.Input.IsPoint)
                        {
                            break;
                        }

                        GeoPoint2 at = c.Input.Point;
                        spline = (DxfSpline)c.Document.FindEntity(handle);

                        if (SplineKinkParam(spline, at, out _, out _))
                        {
                            PeditEach(c, new[] { handle }, "Kink", marks, (s, curve) =>
                                SplineKink((DxfSpline)curve, at)
                            );
                        }
                    }
                }
                else if (c.Input.Is("Move"))
                {
                    foreach (
                        CadPrompt prompt in SplineVertices(
                            c,
                            handle,
                            marks,
                            spline.HasFitData ? SplineVertexKind.MoveFit : SplineVertexKind.MoveControl
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Purge"))
                {
                    PeditEach(c, new[] { handle }, "Purge", marks, (s, curve) => ((DxfSpline)curve).PurgeFitData());
                    yield break;
                }
                else if (c.Input.Is("Tangents"))
                {
                    foreach (CadPrompt prompt in SplineTangents(c, handle, marks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("toLerance"))
                {
                    double currentTol = spline.HasFitData ? spline.FitTolerance : DefaultSplineFitTolerance;

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.spline-edit.enter-fit-tolerance"),
                            null,
                            null,
                            SplineNumber(c, currentTol)
                        );

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            if (c.Input.Number < 0.0)
                            {
                                c.Write(CadTexts.Get("cmd.common.value-positive"));
                                continue;
                            }

                            double tolerance = c.Input.Number;

                            if (spline.HasFitData)
                            {
                                // not translated: the name of an edit, read by programs
                                PeditEach(c, new[] { handle }, "Fit tolerance", marks, (s, curve) =>
                                {
                                    var fit = (DxfSpline)curve;
                                    DxfFitData data = fit.FitData;
                                    data.KnotParam = WritableKnotParam(data.KnotParam);
                                    data.FitTolerance = tolerance;
                                    fit.FitData = data;
                                });
                            }
                        }

                        break;
                    }
                }
            }
        }

        /// <summary>
        /// A number as the prompts of SPLINEDIT show a current value: the decimals of LUPREC, as AutoCAD 2021's, and a tiny one
        /// in powers of ten, 1.0000E-10 at a LUPREC of 4 and 1.00E-10 at 2.
        /// </summary>
        private static string SplineNumber(CadCommandContext c, double value)
        {
            int places = c.Database.Luprec;
            string format = places > 0 ? "0." + new string('0', places) : "0";
            return value.ToString(
                value != 0.0 && Math.Abs(value) < 1E-4 ? format + "E-00" : format,
                CultureInfo.InvariantCulture
            );
        }

        /// <summary>
        /// The fewest fit points a spline keeps on Delete or Move collapse: 2 for an open spline, or 3 distinct points for a
        /// closed one (4 entries where the closing seam repeats the first fit point at the end).
        /// </summary>
        private static int SplineMinFitPoints(DxfSpline spline, Tolerance tolerance)
        {
            if (!spline.Closed)
            {
                return 2;
            }

            int count = spline.NumFitPoints;
            bool repeatsStart =
                count >= 2 && spline.GetFitPointAt(0).IsEqualTo(spline.GetFitPointAt(count - 1), tolerance);
            return repeatsStart ? 4 : 3;
        }

        /// <summary>Whether removing the fit point at <paramref name="index"/> leaves a valid fit spline without adjacent duplicates.</summary>
        private static bool SplineCanRemoveFitPoint(DxfSpline spline, int index, Tolerance tolerance)
        {
            int count = spline.NumFitPoints;

            if (count <= SplineMinFitPoints(spline, tolerance))
            {
                return false;
            }

            if (
                !spline.Closed
                && index > 0
                && index + 1 < count
                && spline.GetFitPointAt(index - 1).IsEqualTo(spline.GetFitPointAt(index + 1), tolerance)
            )
            {
                return false;
            }

            return true;
        }

        /// <summary>Removes a fit point from an open or closed fit spline, dropping both seam entries when deleting the closing point.</summary>
        private static void SplineRemoveFitPoint(DxfSpline spline, int index, Tolerance tolerance)
        {
            if (!spline.Closed)
            {
                spline.RemoveFitPointAt(index);
                return;
            }

            DxfFitData data = spline.FitData;
            List<GeoPoint3> points = data.GetFitPoints().ToList();
            bool repeatsStart = points.Count >= 2 && points[0].IsEqualTo(points[points.Count - 1], tolerance);

            if (repeatsStart && (index == 0 || index == points.Count - 1))
            {
                points.RemoveAt(points.Count - 1);
                points.RemoveAt(0);
            }
            else
            {
                points.RemoveAt(index);
            }

            spline.FitData = RebuildFitData(data, points);
        }

        /// <summary>The index of the fit point nearest a point within the pick aperture; -1 where there is none.</summary>
        private static int SplineNearestFit(CadCommandContext c, DxfSpline spline, GeoPoint2 at)
        {
            int found = -1;
            double best = c.Session.PickAperture;
            int count = spline.NumFitPoints;
            int limit =
                spline.Closed
                && count >= 2
                && spline.GetFitPointAt(0).IsEqualTo(spline.GetFitPointAt(count - 1), c.Session.Tolerance)
                    ? count - 1
                    : count;

            for (int i = 0; i < limit; i++)
            {
                GeoPoint3 p = spline.GetFitPointAt(i);
                double d = new GeoPoint2(p.X, p.Y).DistanceTo(at);

                if (found < 0 ? d <= best : d < best)
                {
                    best = d;
                    found = i;
                }
            }

            return found;
        }

        /// <summary>
        /// Fit data Add: the existing fit point picked, then the points put in after it, each after the one before. At the
        /// first point of an open spline the first answer is "Specify new point or [After/Before] &lt;exit&gt;:", a point
        /// typed going before it and each next before the one before that, After putting them after.
        /// </summary>
        private static IEnumerable<CadPrompt> SplineFitAdd(CadCommandContext c, string handle, List<CadGroupMark> marks)
        {
            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Prompt("cmd.spline-edit.specify-existing-fit-point-on-spline", null, "<exit>")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                var spline = (DxfSpline)c.Document.FindEntity(handle);
                int index = SplineNearestFit(c, spline, c.Input.Point);

                if (index < 0)
                {
                    c.Write(CadTexts.Get("cmd.spline-edit.not-a-fit-point"));
                    continue;
                }

                bool after = true;
                bool pending = false;
                GeoPoint2 first = default;

                if (index == 0 && !spline.Closed)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.spline-edit.specify-new-point"),
                        null,
                        new[] { "After", "Before" },
                        "exit"
                    );

                    if (c.Input.IsPoint)
                    {
                        after = false;
                        pending = true;
                        first = c.Input.Point;
                    }
                    else if (c.Input.Is("After"))
                    {
                        after = true;
                    }
                    else if (c.Input.Is("Before"))
                    {
                        after = false;
                    }
                    else
                    {
                        continue;
                    }
                }

                int at = after ? index + 1 : index;

                while (true)
                {
                    GeoPoint2 point;

                    if (pending)
                    {
                        point = first;
                        pending = false;
                    }
                    else
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Prompt("cmd.spline-edit.specify-new-fit-point-to-add", null, "<exit>")
                        );

                        if (!c.Input.IsPoint)
                        {
                            break;
                        }

                        point = c.Input.Point;
                    }

                    int where = at;
                    spline = (DxfSpline)c.Document.FindEntity(handle);
                    double z = spline.GetFitPointAt(Math.Min(index, spline.NumFitPoints - 1)).Z;
                    var target = new GeoPoint3(point.X, point.Y, z);
                    int fitCount = spline.NumFitPoints;
                    int prev = where > 0 ? where - 1 : (spline.Closed ? fitCount - 1 : -1);
                    int next = where < fitCount ? where : (spline.Closed ? 0 : -1);

                    // AutoCAD 2021 silently ignores a new fit point that lands on an adjacent fit point and re-prompts.
                    if (
                        (prev >= 0 && target.IsEqualTo(spline.GetFitPointAt(prev), c.Session.Tolerance))
                        || (next >= 0 && target.IsEqualTo(spline.GetFitPointAt(next), c.Session.Tolerance))
                    )
                    {
                        continue;
                    }

                    if (
                        // not translated: the name of an edit, read by programs
                        PeditEach(c, new[] { handle }, "Add fit point", marks, (s, curve) =>
                            ((DxfSpline)curve).InsertFitPointAt(where, target)
                        ) && after
                    )
                    {
                        at++;
                    }
                }
            }
        }

        /// <summary>
        /// Kink: a knot put in at the point of the spline nearest a point picked until it stands as many times as the degree
        /// (a knot the spline has already counted in), the curve kept and a corner allowed there, as AutoCAD's: the cubic given
        /// the knot of its fit point 2 had knots 2, 2, 2 and 2 + 1E-8 and the control point there twice, and given a knot that
        /// was none, three of it; the fit data become the points at the knots.
        /// </summary>
        private static bool SplineKinkParam(DxfSpline spline, GeoPoint2 at, out double param, out double knotTolerance)
        {
            GeoPoint3 near = spline.GetClosestPointTo(new GeoPoint3(at.X, at.Y, spline.GetControlPointAt(0).Z), false);
            param = spline.GetParameterAtPoint(near);
            double span = spline.EndParam - spline.StartParam;
            knotTolerance = Math.Min(1E-9, span * 1E-6);

            // A knot the spline has within the knot tolerance is that knot, as the nearest point of the curve is by rounding.
            foreach (double knot in spline.Knots)
            {
                if (Math.Abs(knot - param) <= knotTolerance)
                {
                    param = knot;
                    break;
                }
            }

            return param > spline.StartParam && param < spline.EndParam;
        }

        private static void SplineKink(DxfSpline spline, GeoPoint2 at)
        {
            const double Offset = 1E-8;

            if (!SplineKinkParam(spline, at, out double param, out double knotTolerance))
            {
                return;
            }

            int degree = spline.Degree;

            for (int i = 0; i < degree; i++)
            {
                int stands = spline.Knots.Count(k => Math.Abs(k - param) <= knotTolerance);

                if (stands < degree)
                {
                    spline.InsertKnot(param);
                }
                else
                {
                    double step = Math.Min(Offset, (spline.EndParam - param) * 0.5);
                    double next = param + step;

                    if (next > param && next < spline.EndParam)
                    {
                        spline.InsertKnot(next);
                    }
                }
            }
        }

        /// <summary>
        /// Tangents: "Specify start tangent or [System default]:" and "Specify end tangent or [System default]:", a point
        /// each, the start tangent running from the point to the first fit point and the end from the last fit point to the
        /// point, as the rubber band of AutoCAD's runs. System default at the start leaves the start free; at the end it takes
        /// both tangents away, as AutoCAD 2021 did with a start tangent given.
        /// </summary>
        private static IEnumerable<CadPrompt> SplineTangents(
            CadCommandContext c,
            string handle,
            List<CadGroupMark> marks
        )
        {
            var spline = (DxfSpline)c.Document.FindEntity(handle);
            GeoPoint3 startAt = spline.HasFitData ? spline.GetFitPointAt(0) : spline.GetControlPointAt(0);
            GeoPoint3 endAt = spline.HasFitData
                ? spline.GetFitPointAt(spline.NumFitPoints - 1)
                : spline.GetControlPointAt(spline.NumControlPoints - 1);
            GeoVector3 start = default;
            GeoVector3 end = default;
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.spline-edit.specify-start-tangent"),
                null,
                new[] { "System default" }
            );

            if (c.Input.IsPoint)
            {
                start = new GeoVector3(startAt.X - c.Input.Point.X, startAt.Y - c.Input.Point.Y, 0.0);
            }
            else if (!c.Input.Is("System default"))
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.spline-edit.specify-end-tangent"),
                null,
                new[] { "System default" }
            );

            if (c.Input.IsPoint)
            {
                end = new GeoVector3(c.Input.Point.X - endAt.X, c.Input.Point.Y - endAt.Y, 0.0);
            }
            else if (c.Input.Is("System default"))
            {
                start = default;
            }
            else
            {
                yield break;
            }

            if (!spline.HasFitData)
            {
                yield break;
            }

            PeditEach(c, new[] { handle }, "Tangents", marks, (s, curve) =>
            {
                var tangent = (DxfSpline)curve;
                DxfFitData data = tangent.FitData;
                data.KnotParam = WritableKnotParam(data.KnotParam);
                data.StartTangent = start.Length > 1E-9 ? start / start.Length : default;
                data.EndTangent = end.Length > 1E-9 ? end / end.Length : default;
                data.TangentsExist = start.Length > 1E-9 || end.Length > 1E-9;
                tangent.FitData = data;
            });
        }

        /// <summary>
        /// Edit vertex: "Enter a vertex editing option [Add/Delete/Elevate order/Move/Weight/eXit] &lt;eXit&gt;:" until eXit. The
        /// fit data go with the first change (a spline asked and left alone keeps them). Add asks "Specify a point on the
        /// spline &lt;exit&gt;:"; on a spline that is not periodic the point picked becomes a control point and a knot goes
        /// in at the nearest point of the curve, as AutoCAD 2021 does, so the curve moves towards the point: a cubic with
        /// control points (0,0) (10,20) (30,20) (40,0) picked at (20,15) on it has (20,15) between the second and the third.
        /// On a periodic one see <see cref="SplineAddToPeriod"/>. Delete asks "Specify control vertex to delete:" and takes the vertex picked out (lowering degree by 1 when
        /// NumControlPoints == Degree + 1 down to degree 1 / 2 vertices, "Cannot delete beyond this." at the minimum,
        /// "Not a control vertex." for a pick that is none); Elevate order asks "Enter new order &lt;4&gt;:", the degree and
        /// one, up to 26 as in AutoCAD; Move moves control vertices; Weight says "Spline is not rational. Will make it so."
        /// for one that is not and asks "Enter new weight (current = 1.0000) or [Next/Previous/Select point/eXit] &lt;N&gt;:"
        /// of each vertex.
        /// </summary>
        private static IEnumerable<CadPrompt> SplineRefine(CadCommandContext c, string handle, List<CadGroupMark> marks)
        {
            while (true)
            {
                if (!(c.Document.FindEntity(handle) is DxfSpline spline))
                {
                    yield break;
                }

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.spline-edit.enter-a-vertex-editing-option"),
                    new[] { "Add", "Delete", "Elevate order", "Move", "Weight", "eXit" },
                    "eXit"
                );

                if (c.Input.IsNone || c.Input.Is("eXit"))
                {
                    yield break;
                }

                if (c.Input.Is("Add"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Prompt("cmd.spline-edit.specify-a-point-on-the-spline", null, "<exit>")
                        );

                        if (!c.Input.IsPoint)
                        {
                            break;
                        }

                        GeoPoint2 at = c.Input.Point;
                        var targetSpline = (DxfSpline)c.Document.FindEntity(handle);

                        if (CadGrips.TryPeriod(targetSpline, out _, out _, out _))
                        {
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Add control vertex", marks, (s, curve) =>
                                SplineAddToPeriod((DxfSpline)curve, at)
                            );
                            continue;
                        }

                        GeoPoint3 nearCheck = targetSpline.GetClosestPointTo(
                            new GeoPoint3(at.X, at.Y, targetSpline.GetControlPointAt(0).Z),
                            false
                        );
                        double paramCheck = targetSpline.GetParameterAtPoint(nearCheck);

                        if (!TakesKnot(targetSpline, paramCheck))
                        {
                            continue;
                        }

                        // not translated: the name of an edit, read by programs
                        PeditEach(c, new[] { handle }, "Add control vertex", marks, (s, curve) =>
                            SplineAddVertex((DxfSpline)curve, new GeoPoint3(at.X, at.Y, nearCheck.Z), paramCheck)
                        );
                    }
                }
                else if (c.Input.Is("Delete"))
                {
                    while (true)
                    {
                        spline = (DxfSpline)c.Document.FindEntity(handle);
                        bool periodic = CadGrips.TryPeriod(spline, out _, out List<GeoPoint3> around, out _);

                        // A periodic spline keeps the degree and one points of its period.
                        if (periodic ? around.Count <= spline.Degree + 1 : spline.NumControlPoints <= 2)
                        {
                            c.Write(CadTexts.Get("cmd.spline-edit.cannot-delete-beyond-this"));
                            break;
                        }

                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.spline-edit.specify-control-vertex-to-delete")
                        );

                        if (!c.Input.IsPoint)
                        {
                            break;
                        }

                        spline = (DxfSpline)c.Document.FindEntity(handle);
                        int index = SplineNearestVertex(c, spline, c.Input.Point);

                        if (index < 0)
                        {
                            c.Write(CadTexts.Get("cmd.spline-edit.not-a-control-vertex"));
                        }
                        else if (periodic)
                        {
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Delete control vertex", marks, (s, curve) =>
                            {
                                var refined = (DxfSpline)curve;
                                CadGrips.TryPeriod(
                                    refined,
                                    out List<double> period,
                                    out List<GeoPoint3> points,
                                    out List<double> weights
                                );
                                CadGrips.RemoveFromPeriod(refined, period, points, weights, index);
                            });
                        }
                        else if (spline.NumControlPoints > spline.Degree + 1)
                        {
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Delete control vertex", marks, (s, curve) =>
                            {
                                var refined = (DxfSpline)curve;
                                refined.PurgeFitData();
                                refined.RemoveControlPointAt(index);
                            });
                        }
                        else if (spline.Degree > 1)
                        {
                            // AutoCAD 2021 lowers degree by 1 when deleting a control vertex with NumControlPoints == Degree + 1.
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Delete control vertex", marks, (s, curve) =>
                            {
                                var refined = (DxfSpline)curve;
                                DxfNurbsData data = refined.NurbsData;
                                List<GeoPoint3> pts = data.GetControlPoints().ToList();
                                List<double> knots = data.GetKnots().ToList();
                                List<double> weights = data.Rational ? data.GetWeights().ToList() : null;
                                pts.RemoveAt(index);
                                weights?.RemoveAt(index);
                                knots.RemoveAt(knots.Count - 1);
                                knots.RemoveAt(0);
                                refined.PurgeFitData();
                                refined.NurbsData = new DxfNurbsData(
                                    data.Degree - 1,
                                    data.Rational,
                                    data.Closed,
                                    data.Periodic,
                                    pts,
                                    knots,
                                    weights,
                                    data.ControlPointTolerance,
                                    data.KnotTolerance
                                );
                            });
                        }
                    }
                }
                else if (c.Input.Is("Elevate order"))
                {
                    int order = spline.Degree + 1;

                    while (true)
                    {
                        yield return CadPrompt.ForInteger(
                            CadTexts.Get("cmd.spline-edit.enter-new-order"),
                            null,
                            order.ToString(CultureInfo.InvariantCulture)
                        );

                        int wanted = c.Input.Kind == CadInputKind.Number ? (int)c.Input.Number : order;

                        if (wanted < order || wanted > MostSplineOrder)
                        {
                            c.Write(
                                CadTexts.Format(
                                    "cmd.common.requires-integer-between",
                                    order.ToString(CultureInfo.InvariantCulture),
                                    MostSplineOrder.ToString(CultureInfo.InvariantCulture)
                                )
                            );
                            continue;
                        }

                        if (wanted > order)
                        {
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Elevate order", marks, (s, curve) =>
                            {
                                var refined = (DxfSpline)curve;
                                refined.PurgeFitData();
                                refined.ElevateDegree(wanted - 1);
                            });
                        }

                        break;
                    }
                }
                else if (c.Input.Is("Move"))
                {
                    foreach (CadPrompt prompt in SplineVertices(c, handle, marks, SplineVertexKind.MoveControl))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Weight"))
                {
                    foreach (CadPrompt prompt in SplineVertices(c, handle, marks, SplineVertexKind.Weight))
                    {
                        yield return prompt;
                    }
                }
            }
        }

        // The most order (the degree and one) the presenter raises a spline to: AutoCAD's 26, as the library's DxfSpline.ElevateDegree
        // does, the control points to 1E-7 of AutoCAD's; a spline of degree 25 is a GeoSpline3 like any other, so it is drawn.
        private const int MostSplineOrder = 26;

        /// <summary>The index of the control vertex nearest a point within the pick aperture; -1 where there is none.</summary>
        private static int SplineNearestVertex(CadCommandContext c, DxfSpline spline, GeoPoint2 at)
        {
            int found = -1;
            double best = c.Session.PickAperture;

            // Of a periodic spline the vertices are those of one period.
            IReadOnlyList<GeoPoint3> vertices = SplineControlVertices(spline);

            for (int i = 0; i < vertices.Count; i++)
            {
                GeoPoint3 p = vertices[i];
                double d = new GeoPoint2(p.X, p.Y).DistanceTo(at);

                if (d <= best)
                {
                    best = d;
                    found = i;
                }
            }

            return found;
        }

        /// <summary>
        /// The control vertices SPLINEDIT walks: those of one period of a periodic spline, as AutoCAD 2021's, else its control
        /// points.
        /// </summary>
        private static IReadOnlyList<GeoPoint3> SplineControlVertices(DxfSpline spline) =>
            CadGrips.TryPeriod(spline, out _, out List<GeoPoint3> around, out _) ? around : spline.ControlPoints;

        // Whether Add puts a knot in at a parameter, as AutoCAD 2021 does: not at an end, and not where a knot stands already as
        // many times as the degree, at (10, 20) of a polyline drawn as a spline of degree 1 say. One more there makes a spline
        // that is not one.
        private static bool TakesKnot(DxfSpline spline, double parameter)
        {
            const double near = 1E-9;
            DxfNurbsData data = spline.NurbsData;
            return parameter > spline.StartParam + near
                && parameter < spline.EndParam - near
                && data.GetKnots().Count(k => Math.Abs(k - parameter) <= near) < data.Degree;
        }

        // Edit vertex Add on a spline that is not periodic: the picked point as a control point, the knot at its parameter.
        private static void SplineAddVertex(DxfSpline spline, GeoPoint3 picked, double parameter)
        {
            DxfNurbsData data = spline.NurbsData;
            int degree = data.Degree;
            List<double> knots = data.GetKnots().ToList();
            List<GeoPoint3> points = data.GetControlPoints().ToList();
            List<double> weights = data.Rational ? data.GetWeights().ToList() : null;

            // The point goes after the control points whose place along the curve, the mean of the knots of each, lies before
            // the knot put in, as AutoCAD 2021 puts it: the curve does not keep its shape.
            int index = 0;

            while (index < points.Count && knots.Skip(index + 1).Take(degree).Average() < parameter)
            {
                index++;
            }

            int after = knots.FindIndex(k => k > parameter);
            knots.Insert(after < 0 ? knots.Count : after, parameter);
            points.Insert(index, picked);
            weights?.Insert(index, 1.0);
            spline.PurgeFitData();
            spline.NurbsData = new DxfNurbsData(
                degree,
                data.Rational,
                data.Closed,
                data.Periodic,
                points,
                knots,
                weights,
                data.ControlPointTolerance,
                data.KnotTolerance
            );
        }

        private static void SplineAddToPeriod(DxfSpline spline, GeoPoint2 at)
        {
            CadGrips.TryPeriod(spline, out List<double> period, out List<GeoPoint3> points, out List<double> weights);
            var picked = new GeoPoint3(at.X, at.Y, points[0].Z);
            double parameter = spline.GetParameterAtPoint(spline.GetClosestPointTo(picked, false));
            CadGrips.AddToPeriodAt(spline, period, points, weights, parameter, picked);
        }

        /// <summary>What <see cref="SplineVertices"/> works on: the control vertices to move, the fit points to move, or the weights of the control vertices.</summary>
        private enum SplineVertexKind
        {
            MoveControl,
            MoveFit,
            Weight,
        }

        /// <summary>
        /// The prompts that go from vertex to vertex of a spline, the first at first, the one marked: "Specify new location or
        /// [Next/Previous/Select point/eXit] &lt;N&gt;:" for the control vertices or the fit points, a point moving the vertex
        /// (a control vertex of a spline of fit points taking its fit data away), and "Enter new weight (current = 1.0000) or
        /// [Next/Previous/Select point/eXit] &lt;N&gt;:" for the weights, a number setting the weight (the fit data go, and
        /// "Spline is not rational. Will make it so." is said once for a spline that is not). Next and Previous stop at the last
        /// and the first vertex, as AutoCAD 2021's do, Select point takes the vertex nearest a point picked ("Not a control vertex." or "Not a fit point." where
        /// none is within the pick aperture); the vertex stays marked after a change.
        /// </summary>
        private static IEnumerable<CadPrompt> SplineVertices(
            CadCommandContext c,
            string handle,
            List<CadGroupMark> marks,
            SplineVertexKind kind
        )
        {
            int index = 0;
            bool told = false;

            while (true)
            {
                if (!(c.Document.FindEntity(handle) is DxfSpline spline))
                {
                    yield break;
                }

                bool fit = kind == SplineVertexKind.MoveFit;
                int count = fit ? spline.NumFitPoints : SplineControlVertices(spline).Count;

                if (count == 0)
                {
                    yield break;
                }

                if (index >= count)
                {
                    index = 0;
                }

                GeoPoint3 at = fit ? spline.GetFitPointAt(index) : SplineControlVertices(spline)[index];
                GeoPoint2 mark = new GeoPoint2(at.X, at.Y);

                if (kind == SplineVertexKind.Weight)
                {
                    double held = CadGrips.TryPeriod(spline, out _, out _, out List<double> heavy)
                        ? heavy?[index] ?? 1.0
                        : spline.WeightAt(index);

                    if (!told && !spline.IsRational)
                    {
                        c.Write(CadTexts.Get("cmd.spline-edit.spline-is-not-rational-will-make"));
                        told = true;
                    }

                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Format("cmd.spline-edit.enter-new-weight-current", SplineNumber(c, held)),
                            null,
                            new[] { "Next", "Previous", "Select point", "eXit" },
                            "N"
                        )
                        .Marking(mark);
                }
                else
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.spline-edit.specify-new-location"),
                            mark,
                            new[] { "Next", "Previous", "Select point", "eXit" },
                            "N"
                        )
                        .Marking(mark);
                }

                if (kind != SplineVertexKind.Weight && c.Input.IsPoint)
                {
                    GeoPoint2 to = c.Input.Point;
                    int moving = index;
                    var target = new GeoPoint3(to.X, to.Y, at.Z);

                    if (fit)
                    {
                        bool repeatsStart =
                            spline.Closed
                            && count >= 2
                            && spline.GetFitPointAt(0).IsEqualTo(spline.GetFitPointAt(count - 1), c.Session.Tolerance);
                        int prev =
                            moving > 0 ? moving - 1
                            : !spline.Closed ? -1
                            : repeatsStart ? count - 2
                            : count - 1;
                        int next =
                            moving + 1 < count ? moving + 1
                            : !spline.Closed ? -1
                            : repeatsStart ? 1
                            : 0;
                        bool hitsNeighbor =
                            (
                                prev >= 0
                                && prev != moving
                                && target.IsEqualTo(spline.GetFitPointAt(prev), c.Session.Tolerance)
                            )
                            || (
                                next >= 0
                                && next != moving
                                && target.IsEqualTo(spline.GetFitPointAt(next), c.Session.Tolerance)
                            );

                        if (hitsNeighbor)
                        {
                            if (!SplineCanRemoveFitPoint(spline, moving, c.Session.Tolerance))
                            {
                                c.Write(CadTexts.Get("cmd.spline-edit.cannot-reduce-to-a-point"));
                                continue;
                            }

                            Tolerance tol = c.Session.Tolerance;
                            // not translated: the name of an edit, read by programs
                            PeditEach(c, new[] { handle }, "Move vertex", marks, (s, curve) =>
                                SplineRemoveFitPoint((DxfSpline)curve, moving, tol)
                            );
                            continue;
                        }
                    }

                    Tolerance moveTolerance = c.Session.Tolerance;
                    // not translated: the name of an edit, read by programs
                    PeditEach(c, new[] { handle }, "Move vertex", marks, (s, curve) =>
                    {
                        var moved = (DxfSpline)curve;

                        if (fit)
                        {
                            if (!moved.Closed)
                            {
                                moved.SetFitPointAt(moving, target);
                            }
                            else
                            {
                                DxfFitData data = moved.FitData;
                                List<GeoPoint3> pts = data.GetFitPoints().ToList();
                                bool repeatsStart =
                                    pts.Count >= 2 && pts[0].IsEqualTo(pts[pts.Count - 1], moveTolerance);
                                pts[moving] = target;

                                if (repeatsStart && (moving == 0 || moving == pts.Count - 1))
                                {
                                    pts[0] = target;
                                    pts[pts.Count - 1] = target;
                                }

                                moved.FitData = RebuildFitData(data, pts);
                            }
                        }
                        else if (CadGrips.TryPeriod(moved, out _, out _, out _))
                        {
                            moved.MoveGripPointsAt(new[] { moving }, target - at);
                        }
                        else
                        {
                            moved.SetControlPointAt(moving, target);
                        }
                    });
                }
                else if (kind == SplineVertexKind.Weight && c.Input.Kind == CadInputKind.Number)
                {
                    double weight = c.Input.Number;
                    int weighing = index;

                    if (weight > 0.0)
                    {
                        PeditEach(c, new[] { handle }, "Weight", marks, (s, curve) =>
                        {
                            var weighed = (DxfSpline)curve;
                            weighed.PurgeFitData();

                            if (
                                CadGrips.TryPeriod(
                                    weighed,
                                    out List<double> period,
                                    out List<GeoPoint3> points,
                                    out List<double> weights
                                )
                            )
                            {
                                weights = weights ?? Enumerable.Repeat(1.0, points.Count).ToList();
                                weights[weighing] = weight;
                                CadGrips.SetPeriod(weighed, period, points, weights);
                            }
                            else
                            {
                                weighed.SetWeightAt(weighing, weight);
                            }
                        });
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    }
                }
                else if (c.Input.IsNone || c.Input.Is("Next"))
                {
                    index = Math.Min(index + 1, count - 1);
                }
                else if (c.Input.Is("Previous"))
                {
                    index = Math.Max(index - 1, 0);
                }
                else if (c.Input.Is("Select point"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Prompt("cmd.spline-edit.specify-existing-fit-point-on-spline", null, "<exit>")
                        );

                        if (!c.Input.IsPoint)
                        {
                            break;
                        }

                        int found = fit
                            ? SplineNearestFit(c, spline, c.Input.Point)
                            : SplineNearestVertex(c, spline, c.Input.Point);

                        if (found >= 0)
                        {
                            index = found;
                            break;
                        }

                        c.Write(
                            fit
                                ? CadTexts.Get("cmd.spline-edit.not-a-fit-point")
                                : CadTexts.Get("cmd.spline-edit.not-a-control-vertex")
                        );
                    }
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>Replaces the spline by the polyline that runs along it within a precision, honoring PLINECONVERTMODE and PLINETYPE, as one change.</summary>
        private static void SplineToPolyline(CadCommandContext c, string handle, int precision)
        {
            c.OpenUndoStep();
            c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) }, s =>
            {
                var spline = (DxfSpline)s.Document.FindEntity(handle);
                DxfCurve polyline = SplineAsPolyline(c, spline, precision, false);
                polyline.SetPropertiesFrom(spline);

                if (polyline is DxfPolyline lw)
                {
                    polyline = OfPlineType(c, lw);
                }

                CadSpace where = s.Document.FindSpace(handle);
                spline.Erase();
                s.Append(where, polyline);
            });
        }
    }
}
