using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Simultaneous stretching of one or more hot grips on a single entity (<see cref="DragMany"/>) and live deformation
    /// preview (<see cref="StretchPreview"/>), matching AutoCAD 2021's <c>MoveGripPointsAt(indices, offset)</c>.
    /// </summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// Drags one or more hot grips of an entity simultaneously by <paramref name="offset"/>, as AutoCAD 2021's
        /// <c>MoveGripPointsAt</c> does: a circle with centre and quadrant hot translates and keeps its radius regardless of
        /// selection order, a polyline with vertex and segment-middle hot moves each affected vertex once, and an arc with
        /// multiple hot grips computes <c>ArcThrough</c> once from its original grip positions.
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
                return CadEditResult.Refuse("The point is not valid.");
            }

            DxfEntity entity = document.FindEntity(handle);

            if (entity == null)
            {
                return CadEditResult.Refuse("The drawing has no entity " + handle + ".");
            }

            if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return CadEditResult.Refuse("The object is on a locked layer.");
            }

            IReadOnlyList<CadGrip> grips = ShownAt(document, entity, unitsPerPixel);
            var unique = new List<int>(gripIndices.Count);

            for (int i = 0; i < gripIndices.Count; i++)
            {
                int idx = gripIndices[i];

                if (idx < 0 || idx >= grips.Count)
                {
                    return CadEditResult.Refuse("The " + CadDocument.KindName(entity) + " has no grip " + idx + ".");
                }

                if (!unique.Contains(idx))
                {
                    unique.Add(idx);
                }
            }

            if (unique.Count == 0)
            {
                return CadEditResult.Refuse("The " + CadDocument.KindName(entity) + " has no grip to drag.");
            }

            if (unique.Count == 1)
            {
                return Drag(document, handle, unique[0], grips[unique[0]].Point + offset);
            }

            int primary = unique[0];
            CadGrip first = grips[primary];
            GeoPoint2 to = first.Point + offset;
            string property = "Grip " + primary;
            string was = CadCommands.Values(first.Point.X, first.Point.Y);
            string went = CadCommands.Values(to.X, to.Y);
            var shift = new GeoVector3(offset.X, offset.Y, 0.0);
            var hotSet = new HashSet<int>(unique);

            // Viewport: center, all corners or opposite corners translate; two adjacent corners resize the frame.
            if (entity is DxfViewport viewport)
            {
                bool translates =
                    hotSet.Any(i => grips[i].Kind == CadGripKind.Center)
                    || (hotSet.Contains(0) && hotSet.Contains(2))
                    || (hotSet.Contains(1) && hotSet.Contains(3));

                if (translates)
                {
                    int centerIndex = grips.First(g => g.Kind == CadGripKind.Center).Index;
                    return Drag(document, handle, centerIndex, grips[centerIndex].Point + offset);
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

            // Entities where a Center or Insertion grip hot alongside any other grip translates the whole entity.
            if (
                !(entity is DxfMLeader)
                && hotSet.Any(i => grips[i].Kind == CadGripKind.Center || grips[i].Kind == CadGripKind.Insertion)
            )
            {
                return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
            }

            switch (entity)
            {
                case DxfLine _:
                    // Two or more grips on a line (both ends, or middle + an end) translate the whole line once.
                    return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));

                case DxfCircle _:
                    // Center was handled above; multiple quadrants alone change radius by the primary hot grip.
                    return Drag(document, handle, primary, to);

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
                        GeoVector2 shifted = Own(grips[0].Point + offset, below) - Own(grips[0].Point, below);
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

                case DxfSpline spline:
                    if (!ApplySplineMany(spline.Clone(), unique, offset))
                    {
                        return CadEditResult.Refuse("The spline cannot be stretched there.");
                    }

                    return Reshape(document, handle, property, was, went, () =>
                        ApplySplineMany(document.FindEntity(handle), unique, offset)
                    );

                case DxfHatch hatch:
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
                        ApplyLeaderMany((DxfLeader)document.FindEntity(handle), unique, offset);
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
                        return CadEditResult.Refuse("A vertex of a multiline cannot fall on the one beside it.");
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
                    if (unique.Count == grips.Count)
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

                        foreach (int idx in unique)
                        {
                            MoveDimensionPoint(changed, idx, grips[idx].Point + offset);
                        }

                        if (!CadCommands.Redraw(changed))
                        {
                            throw new InvalidOperationException("The dimension cannot be drawn with its grip there.");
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

                case DxfBlockReference insert when unique.All(i => grips[i].Kind == CadGripKind.ClipVertex):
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
                        filter.SetPoints(shape.IsInverted ? Keyhole(written, filter, boundary) : boundary);
                        return true;
                    });
                }

                case DxfEllipse ellipse:
                    if (hotSet.Contains(5) && hotSet.Contains(6) && unique.Count == 2)
                    {
                        // Both ends of an elliptical arc hot: compute both new angles simultaneously.
                        GeoPoint3 c = ellipse.Center;
                        GeoVector3 major = ellipse.MajorAxis;
                        GeoVector3 majorDir = major.Divide(major.Length);
                        GeoVector3 minorDir = ellipse.Normal.CrossProduct(majorDir);
                        GeoPoint2 pStart = grips[5].Point + offset;
                        GeoPoint2 pEnd = grips[6].Point + offset;
                        var dStart = new GeoVector3(pStart.X - c.X, pStart.Y - c.Y, 0.0);
                        var dEnd = new GeoVector3(pEnd.X - c.X, pEnd.Y - c.Y, 0.0);
                        double least = Tolerance.Default.EqualPoint;

                        if (dStart.Length <= least || dEnd.Length <= least)
                        {
                            return CadEditResult.Refuse("An ellipse needs axes above nought.");
                        }

                        double aStart = Normalize(Math.Atan2(dStart.DotProduct(minorDir), dStart.DotProduct(majorDir)));
                        double aEnd = Normalize(Math.Atan2(dEnd.DotProduct(minorDir), dEnd.DotProduct(majorDir)));

                        if (
                            Math.Abs(Normalize(aEnd - aStart)) <= 1E-9
                            || Math.Abs(Normalize(aEnd - aStart) - Turn) <= 1E-9
                        )
                        {
                            return CadEditResult.Refuse("The two ends of an elliptical arc cannot be at one angle.");
                        }

                        return Reshape(document, handle, property, was, went, () =>
                        {
                            var e = (DxfEllipse)document.FindEntity(handle);
                            e.Set(c, ellipse.Normal, major, e.RadiusRatio, aStart, aEnd);
                            return true;
                        });
                    }

                    return Drag(document, handle, primary, to);

                case DxfOle2Frame _
                    when (hotSet.Contains(0) && hotSet.Contains(2)) || (hotSet.Contains(1) && hotSet.Contains(3)):
                    return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));

                default:
                    return Drag(document, handle, primary, to);
            }
        }

        /// <summary>
        /// Applies a live STRETCH deformation of one or more hot grips on a cloned <paramref name="entity"/> inside
        /// <paramref name="previewDatabase"/> for cursor preview, reusing the exact geometry logic of <see cref="Drag"/> and
        /// <see cref="DragMany"/>.
        /// </summary>
        internal static bool StretchPreview(
            DxfEntity entity,
            IReadOnlyList<CadGrip> grips,
            IReadOnlyList<int> gripIndices,
            GeoVector2 offset,
            CadDocument document,
            DxfDatabase previewDatabase
        )
        {
            if (entity == null || grips == null || gripIndices == null || gripIndices.Count == 0)
            {
                return false;
            }

            if (!Guard.IsFinite(offset.X) || !Guard.IsFinite(offset.Y))
            {
                return false;
            }

            if (Math.Abs(offset.X) <= 1E-12 && Math.Abs(offset.Y) <= 1E-12)
            {
                return false;
            }

            var unique = new List<int>(gripIndices.Count);

            for (int i = 0; i < gripIndices.Count; i++)
            {
                int idx = gripIndices[i];

                if (idx >= 0 && idx < grips.Count && !unique.Contains(idx))
                {
                    unique.Add(idx);
                }
            }

            if (unique.Count == 0)
            {
                return false;
            }

            int primary = unique[0];
            CadGrip first = grips[primary];
            GeoPoint2 to = first.Point + offset;
            var shift = new GeoVector3(offset.X, offset.Y, 0.0);
            var hotSet = new HashSet<int>(unique);

            if (
                first.Kind == CadGripKind.ClipFlip
                || first.Kind == CadGripKind.CustomFlip
                || first.Kind == CadGripKind.CustomList
            )
            {
                return false;
            }

            // Dynamic block custom grip (single hot grip).
            if (unique.Count == 1 && first.Custom != null && entity is DxfBlockReference dynBlock)
            {
                Action<DxfBlockReference> write = CadDynamicBlocks.Plan(dynBlock, first, to, out _);
                write?.Invoke(dynBlock);
                return write != null;
            }

            // Viewport: center, opposite corners or all corners move; corner(s) resize with FitFrame.
            if (entity is DxfViewport viewport)
            {
                bool translates =
                    hotSet.Any(i => grips[i].Kind == CadGripKind.Center)
                    || (hotSet.Contains(0) && hotSet.Contains(2))
                    || (hotSet.Contains(1) && hotSet.Contains(3));

                if (translates)
                {
                    viewport.CenterPoint = new GeoPoint3(
                        viewport.CenterPoint.X + offset.X,
                        viewport.CenterPoint.Y + offset.Y,
                        viewport.CenterPoint.Z
                    );
                    return true;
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
                        out _
                    )
                )
                {
                    return false;
                }

                viewport.FitFrame(x0, y0, x1, y1);
                return true;
            }

            // Center or Insertion grip hot translates the whole entity (except MLeader handled below).
            if (
                !(entity is DxfMLeader)
                && hotSet.Any(i => grips[i].Kind == CadGripKind.Center || grips[i].Kind == CadGripKind.Insertion)
            )
            {
                entity.TransformBy(GeoTransform3.Translation(shift));
                return true;
            }

            switch (entity)
            {
                case DxfLine line:
                    if (unique.Count > 1 || first.Kind == CadGripKind.Middle)
                    {
                        line.TransformBy(GeoTransform3.Translation(shift));
                        return true;
                    }

                    return Set(line, primary == 0, to);

                case DxfCircle circle:
                {
                    double radius = (to - new GeoPoint2(circle.Center.X, circle.Center.Y)).Length;

                    if (!(radius > Tolerance.Default.EqualPoint) || !Guard.IsFinite(radius))
                    {
                        return false;
                    }

                    circle.Radius = radius;
                    return true;
                }

                case DxfArc arc:
                    if (hotSet.Contains(0) && hotSet.Contains(1) && hotSet.Contains(2))
                    {
                        arc.TransformBy(GeoTransform3.Translation(shift));
                        return true;
                    }

                    if (
                        !TryPlanArcStretch(
                            arc,
                            grips,
                            hotSet,
                            offset,
                            out GeoPoint2 worldCenter,
                            out double arcRadius,
                            out double fromAngle,
                            out double tillAngle,
                            out _
                        )
                    )
                    {
                        return false;
                    }

                    arc.Center = new GeoPoint3(worldCenter.X, worldCenter.Y, arc.Center.Z);
                    arc.Radius = arcRadius;
                    arc.StartAngle = fromAngle;
                    arc.EndAngle = tillAngle;
                    return true;

                case DxfPolyline polyline:
                    if (CadCommands.RevCloudHasFewGrips(document, polyline))
                    {
                        return CadCommands.RevCloudRegrow(polyline, primary, to, true);
                    }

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
                            out _
                        )
                    )
                    {
                        return false;
                    }

                    ApplyPolylinePlan(polyline, newPts, newBulges);
                    return true;

                case DxfPolyline2d heavy:
                    if (heavy.PolyType != DxfPoly2dType.SimplePoly)
                    {
                        bool below = heavy.Normal.Z < 0.0;
                        GeoVector2 shifted = Own(grips[0].Point + offset, below) - Own(grips[0].Point, below);
                        DxfPoly2dType type = heavy.PolyType;
                        heavy.Straighten();
                        List<DxfVertex2d> verts = VerticesOf(heavy);

                        foreach (int idx in unique)
                        {
                            MoveTo(verts[idx], At(verts[idx]) + shifted);
                        }

                        if (type == DxfPoly2dType.FitCurvePoly)
                        {
                            heavy.CurveFit();
                        }
                        else
                        {
                            heavy.SplineFit();
                        }

                        return true;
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
                            out _
                        )
                    )
                    {
                        return false;
                    }

                    ApplyPolyline2dPlan(heavy, heavyPts, heavyBulges);
                    return true;

                case DxfSpline _:
                    return ApplySplineMany(entity, unique, offset);

                case DxfHatch hatch:
                    if (
                        !TryPlanHatchBoundaryMany(
                            hatch,
                            grips,
                            unique,
                            offset,
                            out List<KeyValuePair<int, DxfHatchLoop>> replacedLoops,
                            out _
                        )
                    )
                    {
                        return false;
                    }

                    foreach (KeyValuePair<int, DxfHatchLoop> pair in replacedLoops)
                    {
                        hatch.RemoveLoopAt(pair.Key);
                        hatch.InsertLoopAt(pair.Key, pair.Value);
                    }

                    return true;

                case DxfDimension dimension:
                    if (unique.Count == grips.Count)
                    {
                        dimension.TransformBy(GeoTransform3.Translation(shift));
                        return true;
                    }

                    if (unique.Count == 1 && !Measures(dimension, primary, to, Tolerance.Default.EqualPoint))
                    {
                        return false;
                    }

                    CadCommands.OwnPicture(previewDatabase, dimension);

                    foreach (int idx in unique)
                    {
                        MoveDimensionPoint(dimension, idx, grips[idx].Point + offset);
                    }

                    return CadCommands.Redraw(dimension);

                case DxfMText mtext:
                    if (first.Kind == CadGripKind.Corner)
                    {
                        if (
                            !TryPlanMTextResize(
                                mtext,
                                primary - (grips.Count - 4),
                                to,
                                out double w,
                                out double h,
                                out bool high,
                                out GeoPoint2 moved,
                                out _
                            )
                        )
                        {
                            return false;
                        }

                        mtext.Width = w;

                        if (high)
                        {
                            mtext.Height = h;
                        }

                        mtext.Location = new GeoPoint3(moved.X, moved.Y, mtext.Location.Z);
                        return true;
                    }

                    if (
                        first.Kind == CadGripKind.MTextColumnWidth
                        || first.Kind == CadGripKind.MTextHeight
                        || first.Kind == CadGripKind.MTextSize
                        || first.Kind == CadGripKind.MTextGutter
                        || first.Kind == CadGripKind.MTextColumnHeight
                    )
                    {
                        if (!TryPlanMTextColumns(mtext, grips, primary, to, out CadMTextFrame frame, out _))
                        {
                            return false;
                        }

                        frame.ApplyTo(mtext);
                        return true;
                    }

                    return false;

                case DxfEllipse ellipse:
                    if (hotSet.Contains(5) && hotSet.Contains(6) && unique.Count == 2)
                    {
                        GeoPoint3 c = ellipse.Center;
                        GeoVector3 major = ellipse.MajorAxis;
                        GeoVector3 majorDir = major.Divide(major.Length);
                        GeoVector3 minorDir = ellipse.Normal.CrossProduct(majorDir);
                        GeoPoint2 pStart = grips[5].Point + offset;
                        GeoPoint2 pEnd = grips[6].Point + offset;
                        var dStart = new GeoVector3(pStart.X - c.X, pStart.Y - c.Y, 0.0);
                        var dEnd = new GeoVector3(pEnd.X - c.X, pEnd.Y - c.Y, 0.0);

                        if (
                            dStart.Length <= Tolerance.Default.EqualPoint
                            || dEnd.Length <= Tolerance.Default.EqualPoint
                        )
                        {
                            return false;
                        }

                        double aStart = Normalize(Math.Atan2(dStart.DotProduct(minorDir), dStart.DotProduct(majorDir)));
                        double aEnd = Normalize(Math.Atan2(dEnd.DotProduct(minorDir), dEnd.DotProduct(majorDir)));

                        if (
                            Math.Abs(Normalize(aEnd - aStart)) <= 1E-9
                            || Math.Abs(Normalize(aEnd - aStart) - Turn) <= 1E-9
                        )
                        {
                            return false;
                        }

                        ellipse.Set(c, ellipse.Normal, major, ellipse.RadiusRatio, aStart, aEnd);
                        return true;
                    }

                    if (
                        !TryPlanEllipseDrag(
                            ellipse,
                            primary,
                            to,
                            out GeoVector3 newMajor,
                            out double ratio,
                            out double startAngle,
                            out double endAngle,
                            out _
                        )
                    )
                    {
                        return false;
                    }

                    ellipse.Set(ellipse.Center, ellipse.Normal, newMajor, ratio, startAngle, endAngle);
                    return true;

                case DxfXline xline:
                {
                    double sign = primary == 2 ? -1.0 : 1.0;
                    var way = new GeoVector3(sign * (to.X - xline.BasePoint.X), sign * (to.Y - xline.BasePoint.Y), 0.0);

                    if (
                        !Guard.IsFinite(way.X)
                        || !Guard.IsFinite(way.Y)
                        || !(way.Length > Tolerance.Default.EqualPoint)
                    )
                    {
                        return false;
                    }

                    xline.UnitDir = way;
                    return true;
                }

                case DxfRay ray:
                {
                    var way = new GeoVector3(to.X - ray.BasePoint.X, to.Y - ray.BasePoint.Y, 0.0);

                    if (
                        !Guard.IsFinite(way.X)
                        || !Guard.IsFinite(way.Y)
                        || !(way.Length > Tolerance.Default.EqualPoint)
                    )
                    {
                        return false;
                    }

                    ray.UnitDir = way;
                    return true;
                }

                case DxfSolid solid:
                    ApplySolidMany(solid, unique, offset, SolidCorners(solid) == 3);
                    return true;

                case DxfLeader leader:
                    ApplyLeaderMany(leader, unique, offset);
                    return true;

                case DxfWipeout wipeout:
                    if (!TryPlanWipeoutMany(wipeout, unique, offset, out List<GeoPoint2> pixels, out _))
                    {
                        return false;
                    }

                    wipeout.SetClipBoundary(DxfClipBoundaryType.Poly, pixels);
                    return true;

                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                {
                    var builder = new DxfMlineBuilder(mline);

                    foreach (int idx in unique)
                    {
                        GeoPoint3 at = builder.Points[idx];
                        builder.MoveVertexAt(idx, new GeoPoint3(at.X + offset.X, at.Y + offset.Y, at.Z));
                    }

                    try
                    {
                        builder.Rebuild(mline);
                        return true;
                    }
                    catch (ArgumentException)
                    {
                        return false;
                    }
                }

                case DxfMLeader mleader:
                {
                    List<MLeaderGrip> list = MLeaderGripList(mleader);

                    if (unique.Count == list.Count)
                    {
                        mleader.TransformBy(GeoTransform3.Translation(shift));
                        return true;
                    }

                    bool movesContent = unique.Any(i =>
                        i < list.Count
                        && (list[i].Role == MLeaderRole.Content || list[i].Role == MLeaderRole.LandingEnd)
                    );
                    ApplyMLeaderMany(mleader, list, unique, offset, movesContent);
                    return true;
                }

                case DxfBlockReference insert when unique.All(i => grips[i].Kind == CadGripKind.ClipVertex):
                {
                    int firstClip = grips.First(g => g.Kind == CadGripKind.ClipVertex).Index;
                    var verts = new List<int>(unique.Count);

                    foreach (int idx in unique)
                    {
                        verts.Add(idx - firstClip);
                    }

                    if (!TryPlanClipVertices(insert, verts, offset, out List<GeoPoint2> boundary, out _))
                    {
                        return false;
                    }

                    ClipShape shape = ReadClip(insert);
                    DxfSpatialFilter filter = insert.SpatialFilter;
                    filter.SetPoints(shape.IsInverted ? Keyhole(insert, filter, boundary) : boundary);
                    return true;
                }

                case DxfOle2Frame frame:
                    if ((hotSet.Contains(0) && hotSet.Contains(2)) || (hotSet.Contains(1) && hotSet.Contains(3)))
                    {
                        frame.TransformBy(GeoTransform3.Translation(shift));
                        return true;
                    }

                    if (!TryPlanOleResize(frame, grips, primary, to, out DxfRectangle3d resized, out _))
                    {
                        return false;
                    }

                    frame.Position3d = resized;
                    return true;

                default:
                    return false;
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
                refusal = "A viewport needs a frame of some width and height.";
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
            GeoPoint2 p1 = Own(hotSet.Contains(0) ? grips[0].Point + offset : grips[0].Point, below);
            GeoPoint2 p2 = Own(hotSet.Contains(2) ? grips[2].Point + offset : grips[2].Point, below);
            GeoPoint2 p3 = Own(hotSet.Contains(1) ? grips[1].Point + offset : grips[1].Point, below);

            if (!ArcThrough(p1, p2, p3, out GeoPoint2 center, out radius, out from, out till))
            {
                refusal = "The three points of the arc lie in a line.";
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

                GeoPoint2 ownMid = Own(grips[n + seg].Point + offset, below);

                if (!BulgeThrough(newPoints[seg], ownMid, newPoints[next], out double bent))
                {
                    refusal = "The three points of the arc lie in a line.";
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

            int count = SplineGripCount(spline);
            var targets = new List<KeyValuePair<int, GeoPoint3>>(unique.Count);

            for (int i = 0; i < unique.Count; i++)
            {
                int idx = unique[i];

                if (idx < 0 || idx >= count)
                {
                    return false;
                }

                GeoPoint3 was = SplinePoint(spline, idx);
                targets.Add(
                    new KeyValuePair<int, GeoPoint3>(idx, new GeoPoint3(was.X + offset.X, was.Y + offset.Y, was.Z))
                );
            }

            try
            {
                foreach (KeyValuePair<int, GeoPoint3> pair in targets)
                {
                    if (spline.HasFitData)
                    {
                        spline.SetFitPointAt(pair.Key, pair.Value);
                    }
                    else
                    {
                        spline.SetControlPointAt(pair.Key, pair.Value);
                    }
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
                    GeoPoint2 target = grips[start + locals[0]].Point + offset;
                    double radius = (target - boundary.Center).Length;

                    if (!(radius > 0.0) || !Guard.IsFinite(radius))
                    {
                        refusal = "A circle needs a radius above nought.";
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

                    GeoPoint2 newMid = grips[start + (2 * seg) + 1].Point + offset;

                    if (!BulgeThrough(points[seg], newMid, points[next], out double bent))
                    {
                        refusal = "The three points of the arc lie in a line.";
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
                    refusal = "The boundary cannot be that shape: its vertices have to stay apart.";
                    return false;
                }
            }

            if (replacedLoops.Count == 0)
            {
                refusal = "The grip cannot be dragged.";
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
                refusal = "The frame of the wipeout has no size.";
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
            }
        }
    }
}
