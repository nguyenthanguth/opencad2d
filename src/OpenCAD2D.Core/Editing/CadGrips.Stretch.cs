using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Simultaneous stretching of multiple hot grips on a single entity (<see cref="DragMany"/>): entities with interacting
    /// grips (circle, arc, line, polyline, viewport, spline, hatch boundary, solid, leader, wipeout, multiline, dimension,
    /// multileader, clip boundary, elliptical arc ends) compute the combined edit from the original grip positions; other
    /// multi-grip combinations drag each hot grip in order through <see cref="Drag"/>.
    /// </summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// Drags one or more hot grips of an entity by <paramref name="offset"/> in one undo step: a circle with centre and
        /// quadrant hot translates and keeps its radius regardless of selection order, a polyline or hatch boundary with
        /// vertex and segment-middle hot moves each affected vertex once, and an arc with multiple hot grips computes
        /// <c>ArcThrough</c> once from its original grip positions. Unmodelled multi-grip combinations drag every hot grip
        /// in order so no hot grip is dropped.
        /// </summary>
        internal static CadEditResult DragMany(
            CadDocument document,
            string handle,
            IReadOnlyList<int> gripIndices,
            GeoVector2 offset,
            double unitsPerPixel = 0.0
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (!Guard.IsFinite(offset.X) || !Guard.IsFinite(offset.Y))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-point-is-not-valid"));
            }

            DxfEntity entity = document.FindEntity(handle);

            if (entity == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-drawing-has-no-entity", handle));
            }

            if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            IReadOnlyList<CadGrip> grips = ShownAt(document, entity, unitsPerPixel);
            var unique = new List<int>(gripIndices.Count);

            for (int i = 0; i < gripIndices.Count; i++)
            {
                int idx = gripIndices[i];

                if (FindByIndex(grips, idx) == null)
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.grips.the-has-no-grip", CadDocument.KindName(entity), idx)
                    );
                }

                if (!unique.Contains(idx))
                {
                    unique.Add(idx);
                }
            }

            if (unique.Count == 0)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.grips.the-has-no-grip-to-drag", CadDocument.KindName(entity))
                );
            }

            if (FindByIndex(grips, unique[0]).Tool != null)
            {
                return DragTool(document, handle, unique.Select(i => FindByIndex(grips, i)).ToList(), offset);
            }

            if (unique.Count == 1)
            {
                return DragAt(document, handle, unique[0], FindByIndex(grips, unique[0]).Point + offset, unitsPerPixel);
            }

            int primary = unique[0];
            CadGrip first = FindByIndex(grips, primary);
            GeoPoint2 to = first.Point + offset;
            string property = "Grip " + primary; // not translated: the name of an edit, read by programs
            string was = CadCommands.Values(first.Point.X, first.Point.Y);
            string went = CadCommands.Values(to.X, to.Y);
            var shift = new GeoVector3(offset.X, offset.Y, 0.0);
            var hotSet = new HashSet<int>(unique);

            // Viewport: center, all corners or opposite corners translate; two adjacent corners resize the frame.
            if (entity is DxfViewport viewport)
            {
                bool translates =
                    hotSet.Any(i => FindByIndex(grips, i)?.Kind == CadGripKind.Center)
                    || (hotSet.Contains(0) && hotSet.Contains(2))
                    || (hotSet.Contains(1) && hotSet.Contains(3));

                if (translates)
                {
                    CadGrip centerGrip = grips.First(g => g.Kind == CadGripKind.Center);
                    return DragAt(document, handle, centerGrip.Index, centerGrip.Point + offset, unitsPerPixel);
                }

                if (
                    !TryPlanViewportCorners(
                        viewport,
                        hotSet,
                        offset,
                        out double x0,
                        out double y0,
                        out double x1,
                        out double y1,
                        out string vpRefusal
                    )
                )
                {
                    return CadEditResult.Refuse(vpRefusal);
                }

                return Reshape(document, handle, property, was, went, () =>
                {
                    ((DxfViewport)document.FindEntity(handle)).FitFrame(x0, y0, x1, y1);
                    return true;
                });
            }

            // Entities where a Center or Insertion grip hot alongside any other grip translates the whole entity; the grip of an
            // attribute of a block reference, which is an Insertion grip of the attribute's own, moves that attribute alone.
            if (
                !(entity is DxfMLeader)
                && hotSet.Any(i =>
                {
                    CadGrip g = FindByIndex(grips, i);
                    return g != null
                        && (g.Kind == CadGripKind.Center || g.Kind == CadGripKind.Insertion)
                        && g.Role != CadGripRole.BlockAttribute
                        && g.Role != CadGripRole.BlockAttributeSecondPoint;
                })
            )
            {
                return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
            }

            switch (entity)
            {
                case DxfLine _:
                    // Two or more grips on a line (both ends, or middle + an end) translate the whole line once.
                    return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));

                case DxfArc arc:
                    if (hotSet.Contains(0) && hotSet.Contains(1) && hotSet.Contains(2))
                    {
                        return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
                    }

                    if (
                        !TryPlanArcStretch(
                            arc,
                            grips,
                            hotSet,
                            offset,
                            out GeoPoint2 worldCenter,
                            out double radius,
                            out double fromAngle,
                            out double tillAngle,
                            out string arcRefusal
                        )
                    )
                    {
                        return CadEditResult.Refuse(arcRefusal);
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var a = (DxfArc)document.FindEntity(handle);
                        a.Center = new GeoPoint3(worldCenter.X, worldCenter.Y, a.Center.Z);
                        a.Radius = radius;
                        a.StartAngle = fromAngle;
                        a.EndAngle = tillAngle;
                        return true;
                    });

                case DxfPolyline polyline when !CadCommands.RevCloudHasFewGrips(document, polyline):
                    if (
                        !TryPlanPolylineStretch(
                            polyline.NumberOfVertices,
                            polyline.Normal.Z < 0.0,
                            polyline.GetPoint2dAt,
                            polyline.GetBulgeAt,
                            grips,
                            unique,
                            offset,
                            out GeoPoint2[] newPts,
                            out Dictionary<int, double> newBulges,
                            out string polyRefusal
                        )
                    )
                    {
                        return CadEditResult.Refuse(polyRefusal);
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var p = (DxfPolyline)document.FindEntity(handle);
                        ApplyPolylinePlan(p, newPts, newBulges);
                        return true;
                    });

                case DxfPolyline2d heavy:
                    if (heavy.PolyType != DxfPoly2dType.SimplePoly)
                    {
                        bool below = heavy.Normal.Z < 0.0;
                        GeoVector2 shifted = Own(first.Point + offset, below) - Own(first.Point, below);
                        return Reshape(document, handle, property, was, went, () =>
                        {
                            var fitted = (DxfPolyline2d)document.FindEntity(handle);
                            DxfPoly2dType type = fitted.PolyType;
                            fitted.Straighten();
                            List<DxfVertex2d> verts = VerticesOf(fitted);

                            foreach (int idx in unique)
                            {
                                MoveTo(verts[idx], At(verts[idx]) + shifted);
                            }

                            if (type == DxfPoly2dType.FitCurvePoly)
                            {
                                fitted.CurveFit();
                            }
                            else
                            {
                                fitted.SplineFit();
                            }

                            return true;
                        });
                    }

                    List<DxfVertex2d> heavyVerts = VerticesOf(heavy);

                    if (
                        !TryPlanPolylineStretch(
                            heavyVerts.Count,
                            heavy.Normal.Z < 0.0,
                            i => At(heavyVerts[i]),
                            i => heavyVerts[i].Bulge,
                            grips,
                            unique,
                            offset,
                            out GeoPoint2[] heavyPts,
                            out Dictionary<int, double> heavyBulges,
                            out string heavyRefusal
                        )
                    )
                    {
                        return CadEditResult.Refuse(heavyRefusal);
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ApplyPolyline2dPlan((DxfPolyline2d)document.FindEntity(handle), heavyPts, heavyBulges);
                        return true;
                    });

                case DxfHelix helix:
                {
                    var by = new GeoVector3(offset.X, offset.Y, 0.0);

                    if (!CanStretch((DxfHelix)helix.Clone(), unique, by))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-helix-cannot-be-stretched-there"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                        CanStretch((DxfHelix)document.FindEntity(handle), unique, by)
                    );
                }
                case DxfSpline spline:
                    if (!ApplySplineMany(spline.Clone(), unique, offset))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-spline-cannot-be-stretched-there"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                        ApplySplineMany(document.FindEntity(handle), unique, offset)
                    );

                case DxfHatch hatch:
                    if (ShouldDragHatchEachInOrder(hatch, unique))
                    {
                        return DragEachInOrder(document, handle, grips, unique, offset, unitsPerPixel);
                    }

                    if (
                        !TryPlanHatchBoundaryMany(
                            hatch,
                            grips,
                            unique,
                            offset,
                            out List<KeyValuePair<int, DxfHatchLoop>> replacedLoops,
                            out string hatchRefusal
                        )
                    )
                    {
                        return CadEditResult.Refuse(hatchRefusal);
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var edited = (DxfHatch)document.FindEntity(handle);

                        foreach (KeyValuePair<int, DxfHatchLoop> pair in replacedLoops)
                        {
                            edited.RemoveLoopAt(pair.Key);
                            edited.InsertLoopAt(pair.Key, pair.Value);
                        }

                        return true;
                    });

                case DxfSolid solid:
                {
                    bool triangle = SolidCorners(solid) == 3;
                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ApplySolidMany((DxfSolid)document.FindEntity(handle), unique, offset, triangle);
                        return true;
                    });
                }

                case DxfLeader _:
                    return Reshape(document, handle, property, was, went, () =>
                    {
                        CadAnnotativeLeaders.Edit((DxfLeader)document.FindEntity(handle), l =>
                        {
                            ApplyLeaderMany(l, unique, offset);
                            return true;
                        });
                        return true;
                    });

                case DxfWipeout wipeout:
                    if (
                        !TryPlanWipeoutMany(wipeout, unique, offset, out List<GeoPoint2> pixels, out string wipeRefusal)
                    )
                    {
                        return CadEditResult.Refuse(wipeRefusal);
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ((DxfWipeout)document.FindEntity(handle)).SetClipBoundary(DxfClipBoundaryType.Poly, pixels);
                        return true;
                    });

                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                {
                    var builder = new DxfMlineBuilder(mline);
                    var movedPoints = new List<KeyValuePair<int, GeoPoint3>>(unique.Count);

                    foreach (int idx in unique)
                    {
                        GeoPoint3 at = builder.Points[idx];
                        var next = new GeoPoint3(at.X + offset.X, at.Y + offset.Y, at.Z);
                        movedPoints.Add(new KeyValuePair<int, GeoPoint3>(idx, next));
                        builder.MoveVertexAt(idx, next);
                    }

                    try
                    {
                        builder.Build();
                    }
                    catch (ArgumentException)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.a-vertex-of-a-multiline-cannot"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var target = (DxfUnknownEntity)document.FindEntity(handle);
                        var again = new DxfMlineBuilder(target);

                        foreach (KeyValuePair<int, GeoPoint3> pair in movedPoints)
                        {
                            again.MoveVertexAt(pair.Key, pair.Value);
                        }

                        again.Rebuild(target);
                        return true;
                    });
                }

                case DxfDimension dimension:
                    // As one grip does, several clicked and let go change nothing.
                    if (offset.Length <= Tolerance.Default.EqualPoint)
                    {
                        return CadEditResult.Done(Array.Empty<CadEditRecord>());
                    }

                    // Any two grips of a radius or a diameter hot move it whole, as AutoCAD 2021 does.
                    if (
                        unique.Count == grips.Count
                        || dimension is DxfRadialDimension
                        || dimension is DxfDiametricDimension
                    )
                    {
                        return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
                    }

                    var dimRecord = new CadEditRecord(CadEditRecordKind.Reshaped, handle, property, was, went);
                    return document.ApplyEdit("GRIP", new[] { dimRecord }, s =>
                    {
                        if (s.IsHandled(handle))
                        {
                            return;
                        }

                        var changed = (DxfDimension)s.Document.FindEntity(handle);
                        CadCommands.OwnPicture(s.Database, changed);
                        CadCommands.AtShownScale(s.Document, changed, () =>
                        {
                            foreach (int idx in unique)
                            {
                                // The two ends of a linear dimension's line are one move of it: the words go with it once.
                                if (
                                    idx == 3
                                    && unique.Contains(2)
                                    && (changed is DxfRotatedDimension || changed is DxfAlignedDimension)
                                )
                                {
                                    continue;
                                }

                                CadGrip dg = FindByIndex(grips, idx);

                                if (dg != null)
                                {
                                    MoveDimensionPoint(changed, idx, dg.Point + offset, grip: true);
                                    CadCommands.LeadOrdinate(changed, idx);
                                }
                            }
                        });

                        if (!CadCommands.Redraw(changed))
                        {
                            throw new InvalidOperationException(
                                CadTexts.Get("cmd.grips.the-dimension-cannot-be-drawn-with")
                            );
                        }

                        // What a single grip leaves written, several leave too: an angle's arc point a third round.
                        foreach (int idx in unique)
                        {
                            CadCommands.SettleDragged(changed, idx);
                        }
                    });

                case DxfMLeader mleader:
                {
                    List<MLeaderGrip> list = MLeaderGripList(mleader);
                    bool movesContent = unique.Any(i =>
                        i < list.Count
                        && (list[i].Role == MLeaderRole.Content || list[i].Role == MLeaderRole.LandingEnd)
                    );
                    bool movesAll = unique.Count == list.Count;

                    if (movesAll)
                    {
                        return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ApplyMLeaderMany((DxfMLeader)document.FindEntity(handle), list, unique, offset, movesContent);
                        return true;
                    });
                }

                case DxfBlockReference insert
                    when unique.All(i => FindByIndex(grips, i)?.Kind == CadGripKind.ClipVertex):
                {
                    int firstClip = grips.First(g => g.Kind == CadGripKind.ClipVertex).Index;
                    var verts = new List<int>(unique.Count);

                    foreach (int idx in unique)
                    {
                        verts.Add(idx - firstClip);
                    }

                    if (
                        !TryPlanClipVertices(
                            insert,
                            verts,
                            offset,
                            out List<GeoPoint2> boundary,
                            out string clipRefusal
                        )
                    )
                    {
                        return CadEditResult.Refuse(clipRefusal);
                    }

                    ClipShape shape = ReadClip(insert);
                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var written = (DxfBlockReference)document.FindEntity(handle);
                        DxfSpatialFilter filter = written.SpatialFilter;
                        SetClipBoundary(document, written, filter, boundary, shape.IsInverted);
                        return true;
                    });
                }

                case DxfEllipse ellipse when hotSet.Contains(5) && hotSet.Contains(6) && unique.Count == 2:
                {
                    // Both ends of an elliptical arc hot: compute both new angles simultaneously.
                    CadGrip startGrip = FindByIndex(grips, 5);
                    CadGrip endGrip = FindByIndex(grips, 6);

                    if (startGrip == null || endGrip == null)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-ellipse-does-not-have-both"));
                    }

                    GeoPoint3 c = ellipse.Center;
                    GeoVector3 major = ellipse.MajorAxis;
                    GeoVector3 majorDir = major.Divide(major.Length);
                    GeoVector3 minorDir = ellipse.Normal.CrossProduct(majorDir);
                    GeoPoint2 pStart = startGrip.Point + offset;
                    GeoPoint2 pEnd = endGrip.Point + offset;
                    var dStart = new GeoVector3(pStart.X - c.X, pStart.Y - c.Y, 0.0);
                    var dEnd = new GeoVector3(pEnd.X - c.X, pEnd.Y - c.Y, 0.0);
                    double least = Tolerance.Default.EqualPoint;

                    if (dStart.Length <= least || dEnd.Length <= least)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.an-ellipse-needs-axes-above-nought"));
                    }

                    double aStart = Normalize(Math.Atan2(dStart.DotProduct(minorDir), dStart.DotProduct(majorDir)));
                    double aEnd = Normalize(Math.Atan2(dEnd.DotProduct(minorDir), dEnd.DotProduct(majorDir)));

                    if (Math.Abs(Normalize(aEnd - aStart)) <= 1E-9 || Math.Abs(Normalize(aEnd - aStart) - Turn) <= 1E-9)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-two-ends-of-an-elliptical"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var e = (DxfEllipse)document.FindEntity(handle);
                        e.Set(c, ellipse.Normal, major, e.RadiusRatio, aStart, aEnd);
                        return true;
                    });
                }

                case DxfOle2Frame _
                    when (hotSet.Contains(0) && hotSet.Contains(2)) || (hotSet.Contains(1) && hotSet.Contains(3)):
                    return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));

                default:
                    // Other multi-grip combinations (e.g. MTEXT corners/columns, table grips, custom block grips,
                    // ellipse/circle quadrants without centre) drag every hot grip in order so no grip is dropped.
                    return DragEachInOrder(document, handle, grips, unique, offset, unitsPerPixel);
            }
        }

        /// <summary>Drags each hot grip in order by <paramref name="offset"/> from its original position, in one undo group.</summary>
        private static CadEditResult DragEachInOrder(
            CadDocument document,
            string handle,
            IReadOnlyList<CadGrip> originalGrips,
            IReadOnlyList<int> unique,
            GeoVector2 offset,
            double unitsPerPixel = 0.0
        )
        {
            document.BeginGroup("GRIP");

            try
            {
                CadEditResult last = null;
                bool any = false;

                for (int i = 0; i < unique.Count; i++)
                {
                    int idx = unique[i];
                    CadGrip original = FindByIndex(originalGrips, idx);

                    if (original == null)
                    {
                        continue;
                    }

                    CadEditResult result = DragAt(document, handle, idx, original.Point + offset, unitsPerPixel);

                    if (result.Succeeded)
                    {
                        any = true;
                        last = result;
                    }
                    else if (!any)
                    {
                        last = result;
                    }
                }

                return last ?? CadEditResult.Refuse(CadTexts.Get("error.grips.the-grip-cannot-be-dragged"));
            }
            finally
            {
                document.EndGroup();
            }
        }

        private static bool TryPlanViewportCorners(
            DxfViewport viewport,
            HashSet<int> hotCorners,
            GeoVector2 offset,
            out double x0,
            out double y0,
            out double x1,
            out double y1,
            out string refusal
        )
        {
            x0 = 0.0;
            y0 = 0.0;
            x1 = 0.0;
            y1 = 0.0;
            refusal = null;
            GeoPoint3 c = viewport.CenterPoint;
            double hw = viewport.Width / 2.0;
            double hh = viewport.Height / 2.0;
            bool leftMoved = hotCorners.Contains(0) || hotCorners.Contains(3);
            bool rightMoved = hotCorners.Contains(1) || hotCorners.Contains(2);
            bool bottomMoved = hotCorners.Contains(0) || hotCorners.Contains(1);
            bool topMoved = hotCorners.Contains(2) || hotCorners.Contains(3);
            double left = c.X - hw + (leftMoved ? offset.X : 0.0);
            double right = c.X + hw + (rightMoved ? offset.X : 0.0);
            double bottom = c.Y - hh + (bottomMoved ? offset.Y : 0.0);
            double top = c.Y + hh + (topMoved ? offset.Y : 0.0);
            double width = Math.Abs(right - left);
            double height = Math.Abs(top - bottom);
            double least = Tolerance.Default.EqualPoint;

            if (
                !(width > least)
                || !Guard.IsFinite(width)
                || !(height > least)
                || !Guard.IsFinite(height)
                || viewport.Height <= 0.0
            )
            {
                refusal = CadTexts.Get("error.grips.a-viewport-needs-a-frame-of");
                return false;
            }

            x0 = Math.Min(left, right);
            y0 = Math.Min(bottom, top);
            x1 = Math.Max(left, right);
            y1 = Math.Max(bottom, top);
            return true;
        }

        private static bool TryPlanArcStretch(
            DxfArc arc,
            IReadOnlyList<CadGrip> grips,
            HashSet<int> hotSet,
            GeoVector2 offset,
            out GeoPoint2 worldCenter,
            out double radius,
            out double from,
            out double till,
            out string refusal
        )
        {
            worldCenter = default;
            radius = 0.0;
            from = 0.0;
            till = 0.0;
            refusal = null;
            bool below = arc.Normal.Z < 0.0;
            CadGrip g0 = FindByIndex(grips, 0);
            CadGrip g1 = FindByIndex(grips, 1);
            CadGrip g2 = FindByIndex(grips, 2);

            if (g0 == null || g1 == null || g2 == null)
            {
                refusal = CadTexts.Get("error.grips.the-arc-does-not-have-the");
                return false;
            }

            GeoPoint2 p1 = Own(hotSet.Contains(0) ? g0.Point + offset : g0.Point, below);
            GeoPoint2 p2 = Own(hotSet.Contains(2) ? g2.Point + offset : g2.Point, below);
            GeoPoint2 p3 = Own(hotSet.Contains(1) ? g1.Point + offset : g1.Point, below);

            if (!ArcThrough(p1, p2, p3, out GeoPoint2 center, out radius, out from, out till))
            {
                refusal = CadTexts.Get("error.grips.the-three-points-of-the-arc");
                return false;
            }

            worldCenter = Own(center, below);
            return true;
        }

        private static bool TryPlanPolylineStretch(
            int n,
            bool below,
            Func<int, GeoPoint2> pointAt,
            Func<int, double> bulgeAt,
            IReadOnlyList<CadGrip> grips,
            IReadOnlyList<int> unique,
            GeoVector2 offset,
            out GeoPoint2[] newPoints,
            out Dictionary<int, double> newBulges,
            out string refusal
        )
        {
            newPoints = new GeoPoint2[n];
            newBulges = new Dictionary<int, double>();
            refusal = null;
            GeoVector2 shifted = Own(grips[0].Point + offset, below) - Own(grips[0].Point, below);
            var movedVertices = new HashSet<int>();
            var arcSegments = new List<int>();

            for (int i = 0; i < unique.Count; i++)
            {
                int idx = unique[i];

                if (idx < n)
                {
                    movedVertices.Add(idx);
                }
                else
                {
                    int seg = idx - n;
                    int next = (seg + 1) % n;

                    if (Math.Abs(bulgeAt(seg)) < 1E-12)
                    {
                        movedVertices.Add(seg);
                        movedVertices.Add(next);
                    }
                    else
                    {
                        arcSegments.Add(seg);
                    }
                }
            }

            for (int v = 0; v < n; v++)
            {
                GeoPoint2 orig = pointAt(v);
                newPoints[v] = movedVertices.Contains(v) ? orig + shifted : orig;
            }

            for (int i = 0; i < arcSegments.Count; i++)
            {
                int seg = arcSegments[i];
                int next = (seg + 1) % n;

                if (movedVertices.Contains(seg) && movedVertices.Contains(next))
                {
                    continue;
                }

                CadGrip midGrip = FindByIndex(grips, n + seg);

                if (midGrip == null)
                {
                    refusal = CadTexts.Get("error.grips.the-grip-cannot-be-dragged");
                    return false;
                }

                GeoPoint2 ownMid = Own(midGrip.Point + offset, below);

                if (!BulgeThrough(newPoints[seg], ownMid, newPoints[next], out double bent))
                {
                    refusal = CadTexts.Get("error.grips.the-three-points-of-the-arc");
                    return false;
                }

                newBulges[seg] = bent;
            }

            return true;
        }

        private static void ApplyPolylinePlan(
            DxfPolyline polyline,
            GeoPoint2[] newPoints,
            Dictionary<int, double> newBulges
        )
        {
            for (int i = 0; i < newPoints.Length; i++)
            {
                polyline.SetPointAt(i, newPoints[i]);
            }

            foreach (KeyValuePair<int, double> pair in newBulges)
            {
                polyline.SetBulgeAt(pair.Key, pair.Value);
            }
        }

        private static void ApplyPolyline2dPlan(
            DxfPolyline2d heavy,
            GeoPoint2[] newPoints,
            Dictionary<int, double> newBulges
        )
        {
            List<DxfVertex2d> vertices = VerticesOf(heavy);

            for (int i = 0; i < newPoints.Length; i++)
            {
                MoveTo(vertices[i], newPoints[i]);
            }

            foreach (KeyValuePair<int, double> pair in newBulges)
            {
                vertices[pair.Key].Bulge = pair.Value;
            }
        }

        private static bool ApplySplineMany(DxfEntity entity, IReadOnlyList<int> unique, GeoVector2 offset)
        {
            if (!(entity is DxfSpline spline))
            {
                return false;
            }

            IReadOnlyList<GeoPoint3> points = spline.GetGripPoints();

            if (unique.Any(i => i < 0 || i >= points.Count))
            {
                return false;
            }

            var step = new GeoVector3(offset.X, offset.Y, 0.0);

            try
            {
                if (spline.HasFitData && !MovesByTheLibrary(spline, points))
                {
                    foreach (int index in unique)
                    {
                        spline.SetFitPointAt(index, points[index] + step);
                    }
                }
                else
                {
                    spline.MoveGripPointsAt(unique, step);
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
        /// Whether multi-grip hatch stretching must fall back to <see cref="DragEachInOrder"/>: inverted-normal hatches
        /// (<c>Normal.Z &lt; 0</c>) and any hot ellipse or spline loop (which <see cref="TryPlanHatchBoundaryMany"/> does not
        /// model as polyline/circle loops).
        /// </summary>
        private static bool ShouldDragHatchEachInOrder(DxfHatch hatch, IReadOnlyList<int> unique)
        {
            if (hatch.Normal.Z < 0.0)
            {
                return true;
            }

            int first = 1;

            foreach (HatchBoundary boundary in HatchBoundaries(hatch))
            {
                int start = first;
                int end = first + boundary.GripCount;
                first = end;

                if (!boundary.IsEllipse && !boundary.IsSpline && !boundary.Below)
                {
                    continue;
                }

                for (int i = 0; i < unique.Count; i++)
                {
                    int idx = unique[i];

                    if (idx >= start && idx < end)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryPlanHatchBoundaryMany(
            DxfHatch hatch,
            IReadOnlyList<CadGrip> grips,
            IReadOnlyList<int> unique,
            GeoVector2 offset,
            out List<KeyValuePair<int, DxfHatchLoop>> replacedLoops,
            out string refusal
        )
        {
            replacedLoops = new List<KeyValuePair<int, DxfHatchLoop>>();
            refusal = null;
            int first = 1;

            foreach (HatchBoundary boundary in HatchBoundaries(hatch))
            {
                int start = first;
                int end = first + boundary.GripCount;
                first = end;
                var locals = new List<int>();

                for (int i = 0; i < unique.Count; i++)
                {
                    int idx = unique[i];

                    if (idx >= start && idx < end)
                    {
                        locals.Add(idx - start);
                    }
                }

                if (locals.Count == 0)
                {
                    continue;
                }

                if (boundary.IsCircle)
                {
                    CadGrip circleGrip = FindByIndex(grips, start + locals[0]);

                    if (circleGrip == null)
                    {
                        refusal = CadTexts.Get("error.grips.the-grip-cannot-be-dragged");
                        return false;
                    }

                    GeoPoint2 target = circleGrip.Point + offset;
                    double radius = (target - boundary.Center).Length;

                    if (!(radius > 0.0) || !Guard.IsFinite(radius))
                    {
                        refusal = CadTexts.Get("error.grips.a-circle-needs-a-radius-above");
                        return false;
                    }

                    replacedLoops.Add(
                        new KeyValuePair<int, DxfHatchLoop>(
                            boundary.Loop,
                            new DxfHatchLoop(
                                boundary.Type,
                                new object[]
                                {
                                    new GeoCircle3(
                                        new GeoPoint3(boundary.Center.X, boundary.Center.Y, boundary.Elevation),
                                        new GeoVector3(0.0, 0.0, 1.0),
                                        radius
                                    ),
                                }
                            )
                        )
                    );
                    continue;
                }

                int n = boundary.Points.Count;
                var movedVertices = new HashSet<int>();
                var arcSegments = new List<int>();

                for (int i = 0; i < locals.Count; i++)
                {
                    int local = locals[i];
                    int seg = local / 2;

                    if (local % 2 == 0)
                    {
                        movedVertices.Add(seg);
                    }
                    else if (Math.Abs(boundary.Bulges[seg]) < 1E-12)
                    {
                        movedVertices.Add(seg);
                        movedVertices.Add((seg + 1) % n);
                    }
                    else
                    {
                        arcSegments.Add(seg);
                    }
                }

                var points = new List<GeoPoint2>(n);
                var bulges = new List<double>(boundary.Bulges);

                for (int v = 0; v < n; v++)
                {
                    points.Add(movedVertices.Contains(v) ? boundary.Points[v] + offset : boundary.Points[v]);
                }

                for (int i = 0; i < arcSegments.Count; i++)
                {
                    int seg = arcSegments[i];
                    int next = (seg + 1) % n;

                    if (movedVertices.Contains(seg) && movedVertices.Contains(next))
                    {
                        continue;
                    }

                    CadGrip midGrip = FindByIndex(grips, start + (2 * seg) + 1);

                    if (midGrip == null)
                    {
                        refusal = CadTexts.Get("error.grips.the-grip-cannot-be-dragged");
                        return false;
                    }

                    GeoPoint2 newMid = midGrip.Point + offset;

                    if (!BulgeThrough(points[seg], newMid, points[next], out double bent))
                    {
                        refusal = CadTexts.Get("error.grips.the-three-points-of-the-arc");
                        return false;
                    }

                    bulges[seg] = bent;
                }

                try
                {
                    replacedLoops.Add(
                        new KeyValuePair<int, DxfHatchLoop>(boundary.Loop, HatchLoopOf(boundary, points, bulges))
                    );
                }
                catch (ArgumentException)
                {
                    refusal = CadTexts.Get("error.grips.the-boundary-cannot-be-that-shape");
                    return false;
                }
            }

            if (replacedLoops.Count == 0)
            {
                refusal = CadTexts.Get("error.grips.the-grip-cannot-be-dragged");
                return false;
            }

            return true;
        }

        private static void ApplySolidMany(DxfSolid solid, IReadOnlyList<int> unique, GeoVector2 offset, bool triangle)
        {
            for (int i = 0; i < unique.Count; i++)
            {
                int idx = unique[i];
                GeoPoint3 old = solid.GetPointAt((short)idx);
                var moved = new GeoPoint3(old.X + offset.X, old.Y + offset.Y, old.Z);
                solid.SetPointAt((short)idx, moved);

                if (triangle && idx == 2)
                {
                    solid.SetPointAt(3, moved);
                }
            }
        }

        private static void ApplyLeaderMany(DxfLeader leader, IReadOnlyList<int> unique, GeoVector2 offset)
        {
            for (int i = 0; i < unique.Count; i++)
            {
                int idx = unique[i];
                GeoPoint3 old = leader.VertexAt(idx);
                leader.SetVertexAt(idx, new GeoPoint3(old.X + offset.X, old.Y + offset.Y, old.Z));
            }
        }

        private static bool TryPlanWipeoutMany(
            DxfWipeout wipeout,
            IReadOnlyList<int> unique,
            GeoVector2 offset,
            out List<GeoPoint2> pixels,
            out string refusal
        )
        {
            refusal = null;
            List<GeoPoint3> corners = WipeoutCorners(wipeout, out pixels);

            if (!wipeout.PixelToModelTransform.TryGetInverse(out GeoTransform3 toPixel, Tolerance.Default))
            {
                refusal = CadTexts.Get("error.grips.the-frame-of-the-wipeout-has");
                return false;
            }

            for (int i = 0; i < unique.Count; i++)
            {
                int idx = unique[i];
                GeoPoint3 c = corners[idx];
                GeoPoint3 moved = toPixel.Transform(new GeoPoint3(c.X + offset.X, c.Y + offset.Y, c.Z));
                pixels[idx] = new GeoPoint2(moved.X, moved.Y);
            }

            pixels.Add(pixels[0]);
            return true;
        }

        private static void ApplyMLeaderMany(
            DxfMLeader mleader,
            List<MLeaderGrip> list,
            IReadOnlyList<int> unique,
            GeoVector2 offset,
            bool movesContent
        )
        {
            if (movesContent)
            {
                mleader.MoveMLeader(new GeoVector3(offset.X, offset.Y, 0.0), DxfMoveType.MoveContentAndDoglegPoints);
            }

            for (int i = 0; i < unique.Count; i++)
            {
                int idx = unique[i];

                if (idx >= list.Count)
                {
                    continue;
                }

                MLeaderGrip g = list[idx];

                if (g.Role == MLeaderRole.Vertex || (g.Role == MLeaderRole.Landing && !movesContent))
                {
                    mleader.SetVertex(
                        g.Line,
                        g.Vertex,
                        new GeoPoint3(g.Point.X + offset.X, g.Point.Y + offset.Y, g.Point.Z)
                    );
                }
                else if (
                    g.Role == MLeaderRole.TextWidth
                    && TryComputeMLeaderTextWidth(
                        mleader,
                        g,
                        new GeoPoint2(g.Point.X + offset.X, g.Point.Y + offset.Y),
                        out double newWidth,
                        out _
                    )
                )
                {
                    SetMLeaderTextWidth(mleader, newWidth);
                }
            }
        }
    }
}
