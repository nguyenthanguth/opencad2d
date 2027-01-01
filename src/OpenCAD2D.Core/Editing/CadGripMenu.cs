using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>What an item of a multi-functional grip's hover menu does.</summary>
    public enum CadGripAction
    {
        /// <summary>The middle of a segment: stretches it, as a click on the grip does ("** STRETCH **").</summary>
        Stretch,

        /// <summary>A polyline's vertex: stretches the vertex, as a click on the grip does ("** STRETCH **").</summary>
        StretchVertex,

        /// <summary>A polyline's vertex or segment middle: asks for a new vertex, put after the vertex of the grip.</summary>
        AddVertex,

        /// <summary>A polyline's or spline's vertex: takes the vertex out at once, with no prompt, as AutoCAD 2021 does.</summary>
        RemoveVertex,

        /// <summary>The middle of a straight segment: asks for the arc's middle and makes the segment an arc.</summary>
        ConvertToArc,

        /// <summary>The middle of an arc segment: makes it straight at once, with no prompt, as AutoCAD 2021 does.</summary>
        ConvertToLine,

        /// <summary>An end of a line or an arc: asks for the new end, which keeps the line's way or the arc's centre and radius.</summary>
        Lengthen,

        /// <summary>The middle of an arc: asks for a radius, the centre and the angles kept.</summary>
        Radius,

        /// <summary>A hatch's grip: asks for the scale of its pattern.</summary>
        HatchScale,

        /// <summary>A hatch's grip: asks for the angle of its pattern.</summary>
        HatchAngle,

        /// <summary>A hatch's grip: asks for the point its pattern is laid from.</summary>
        HatchOrigin,

        /// <summary>A linear dimension's grip: goes on in a row from the extension line origin beside the grip, as DIMCONTINUE does.</summary>
        ContinueDimension,

        /// <summary>A linear dimension's grip: goes on from the extension line origin beside the grip, each dimension further out, as DIMBASELINE does.</summary>
        BaselineDimension,

        /// <summary>The arrowhead grip of a linear dimension: asks for a pick and flips that arrowhead, inside the extension lines to outside or the reverse.</summary>
        FlipArrow,

        /// <summary>A dimension's text grip: asks where to move the words, which move alone with no leader (DIMTMOVE 2).</summary>
        MoveTextOnly,

        /// <summary>A dimension's text grip: asks where to move the words, which move with a leader drawn to them (DIMTMOVE 1).</summary>
        MoveWithLeader,

        /// <summary>A dimension's text grip: asks where to move the words, the dimension line moving with them (DIMTMOVE 0).</summary>
        MoveWithDimLine,

        /// <summary>A dimension's text grip: asks for a pick and puts the words above the dimension line (DIMTAD 1).</summary>
        AboveDimLine,

        /// <summary>A dimension's text grip: asks for a pick and centres the words on the dimension line (DIMTAD 0).</summary>
        CenterVertically,

        /// <summary>A dimension's text grip: asks for a pick and puts the words back where the style puts them.</summary>
        ResetTextPosition,

        /// <summary>A multileader's landing grip: asks for the new landing endpoint and sets the dogleg length.</summary>
        LengthenLanding,

        /// <summary>A multileader's landing or leader-end grip: asks for arrowhead points and adds leader lines.</summary>
        AddLeader,

        /// <summary>A multileader's landing or leader-end grip: asks for a pick and removes a leader line.</summary>
        RemoveLeader,

        /// <summary>A spline's method grip: shows the spline's fit points.</summary>
        ShowFitPoints,

        /// <summary>A spline's method grip: shows the spline's control vertices.</summary>
        ShowControlVertices,

        /// <summary>A fit spline's start or end grip: asks for a tangent direction and updates the end tangent.</summary>
        TangentDirection,

        /// <summary>A control-vertex spline's grip: refines control vertices while retaining the curve's shape.</summary>
        RefineVertices,

        /// <summary>A user-defined hatch's grip: asks for the spacing between its lines.</summary>
        HatchSpacing,

        /// <summary>An item a tool gave its own grip: a mode of the grip, or a choice of the tool's menu.</summary>
        Tool,
    }

    /// <summary>One item of a multi-functional grip's hover menu.</summary>
    public sealed class CadGripMenuItem
    {
        internal CadGripMenuItem(CadGripAction action, string text, bool enabled)
        {
            Action = action;
            Text = text;
            Enabled = enabled;
        }

        // A tool's item and its place in the menu, which names it among the others of Tool.
        internal CadToolGripItem Item { get; set; }

        internal int Place { get; set; } = -1;

        /// <summary>Gets what choosing the item does.</summary>
        public CadGripAction Action { get; }

        /// <summary>Gets the words of the item, as AutoCAD 2021 writes them: "Stretch Vertex", "Convert to Arc".</summary>
        public string Text { get; }

        /// <summary>Gets whether the item can be chosen; false for it drawn grey, as Remove Vertex on a polyline of two vertices.</summary>
        public bool Enabled { get; }

        /// <inheritdoc/>
        public override string ToString() => Text + (Enabled ? string.Empty : " (grey)");
    }

    /// <summary>
    /// The hover menus of the multi-functional grips, as AutoCAD 2021 gives a polyline's: the grip on a vertex offers Stretch
    /// Vertex, Add Vertex and Remove Vertex; the grip in the middle of a straight segment Stretch, Add Vertex and Convert to
    /// Arc, in the middle of an arc segment Stretch, Add Vertex and Convert to Line. An end of a line or of an arc offers
    /// Stretch and Lengthen, the middle of an arc Stretch and Radius, the grip of a hatch Stretch, Hatch Scale, Hatch Angle and
    /// Origin Point. A linear dimension's extension line origins offer Stretch, Continue Dimension and Baseline Dimension, its
    /// arrowheads those and Flip Arrow, and the grip of the words of a dimension Stretch and the six ways to move them. The
    /// other entities' grips have none, nor have the boundary grips of a hatch or the frame grips of a fitted 2D polyline.
    /// </summary>
    public static class CadGripMenus
    {
        /// <summary>Gets the items of the menu a grip shows when the cursor rests on it.</summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <returns>The items in the order they are listed; empty for a grip with no menu, no such entity or grip, or an entity that shows no grips (GRIPS 0, or its layer locked).</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static IReadOnlyList<CadGripMenuItem> Of(CadDocument document, string handle, int gripIndex)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            var items = new List<CadGripMenuItem>();
            DxfEntity entity = document.FindEntity(handle);

            // No grip is shown where CadGrips.Shown gives none (GRIPS 0, a locked layer), so none has a menu.
            if (entity != null && CadGrips.ShowsNoGrips(document, entity))
            {
                return items;
            }

            // The grips of a tool's GripOverrule have the menu the tool gives them and no other.
            if (entity != null && CadObjectOverrules.Current != null)
            {
                CadGrip grip = CadGrips.FindByIndex(CadGrips.ShownAt(document, entity, 0.0), gripIndex);

                if (grip?.Tool != null)
                {
                    foreach (CadToolGripItem item in grip.Tool.Menu(document))
                    {
                        items.Add(
                            new CadGripMenuItem(CadGripAction.Tool, item.Text, true)
                            {
                                Place = items.Count,
                                Item = item,
                            }
                        );
                    }

                    return items;
                }
            }

            if (entity is DxfLine || entity is DxfArc)
            {
                IReadOnlyList<CadGrip> own = CadGrips.Of(entity);

                if (gripIndex < 0 || gripIndex >= own.Count)
                {
                    return items;
                }

                // An end offers Stretch and Lengthen, the middle of an arc Stretch and Radius; a line's middle, which moves it, and an arc's centre have none.
                if (own[gripIndex].Kind == CadGripKind.End)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(CadGripAction.Lengthen, CadTexts.Get("cmd.grip-menu.lengthen-2"), true)
                    );
                }
                else if (own[gripIndex].Kind == CadGripKind.Middle && entity is DxfArc)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(new CadGripMenuItem(CadGripAction.Radius, CadTexts.Get("cmd.grip-menu.radius-2"), true));
                }

                return items;
            }

            if (entity is DxfDimension dimension)
            {
                IReadOnlyList<CadGrip> own = CadGrips.Of(dimension);

                if (gripIndex < 0 || gripIndex >= own.Count)
                {
                    return items;
                }

                bool linear = dimension is DxfRotatedDimension || dimension is DxfAlignedDimension;
                bool angular = dimension is DxfPoint3AngularDimension || dimension is DxfLineAngularDimension2;
                bool ordinate = dimension is DxfOrdinateDimension;
                bool radialOrDiam = dimension is DxfRadialDimension || dimension is DxfDiametricDimension;
                bool joggedChord = dimension is DxfRadialDimensionLarge && gripIndex == 0;
                bool angularOrigin =
                    (dimension is DxfPoint3AngularDimension && (gripIndex == 1 || gripIndex == 2))
                    || dimension is DxfLineAngularDimension2;
                CadGripKind kind = own[gripIndex].Kind;

                if ((linear || ordinate || angularOrigin) && kind == CadGripKind.DefinitionPoint)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.ContinueDimension,
                            CadTexts.Get("cmd.grip-menu.continue-dimension"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.BaselineDimension,
                            CadTexts.Get("cmd.grip-menu.baseline-dimension"),
                            true
                        )
                    );
                }
                else if ((radialOrDiam || joggedChord) && kind == CadGripKind.DefinitionPoint)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(CadGripAction.FlipArrow, CadTexts.Get("cmd.grip-menu.flip-arrow"), true)
                    );
                }
                else if ((linear || angular) && kind == CadGripKind.DimensionLine)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.ContinueDimension,
                            CadTexts.Get("cmd.grip-menu.continue-dimension"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.BaselineDimension,
                            CadTexts.Get("cmd.grip-menu.baseline-dimension"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(CadGripAction.FlipArrow, CadTexts.Get("cmd.grip-menu.flip-arrow"), true)
                    );
                }
                else if (dimension is DxfArcDimension && kind == CadGripKind.DimensionLine)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(CadGripAction.FlipArrow, CadTexts.Get("cmd.grip-menu.flip-arrow"), true)
                    );
                }
                else if (kind == CadGripKind.Text)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.MoveTextOnly,
                            CadTexts.Get("cmd.grip-menu.move-text-only"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.MoveWithLeader,
                            CadTexts.Get("cmd.grip-menu.move-with-leader"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.MoveWithDimLine,
                            CadTexts.Get("cmd.grip-menu.move-with-dim-line"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.AboveDimLine,
                            CadTexts.Get("cmd.grip-menu.above-dim-line"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.CenterVertically,
                            CadTexts.Get("cmd.grip-menu.center-vertically"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.ResetTextPosition,
                            CadTexts.Get("cmd.grip-menu.reset-text-position"),
                            true
                        )
                    );
                }

                return items;
            }

            if (entity is DxfSpline spline)
            {
                IReadOnlyList<CadGrip> own = CadGrips.Of(spline);

                if (gripIndex < 0 || gripIndex >= own.Count)
                {
                    return items;
                }

                if (own[gripIndex].Kind == CadGripKind.SplineMethod)
                {
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.ShowFitPoints,
                            CadTexts.Get("cmd.grip-menu.show-fit-points"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.ShowControlVertices,
                            CadTexts.Get("cmd.grip-menu.show-control-vertices"),
                            true
                        )
                    );
                    return items;
                }

                // A point of a spline: stretch it, add one after it, take it out (not below the least a spline can keep).
                bool fit = spline.HasFitData;
                items.Add(
                    new CadGripMenuItem(
                        CadGripAction.StretchVertex,
                        fit
                            ? CadTexts.Get("cmd.grip-menu.stretch-fit-point")
                            : CadTexts.Get("cmd.grip-menu.stretch-vertex"),
                        true
                    )
                );
                items.Add(
                    new CadGripMenuItem(
                        CadGripAction.AddVertex,
                        fit
                            ? CadTexts.Get("cmd.grip-menu.add-fit-point-2")
                            : CadTexts.Get("cmd.grip-menu.add-vertex-2"),
                        true
                    )
                );

                if (!fit)
                {
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.RefineVertices,
                            CadTexts.Get("cmd.grip-menu.refine-vertices"),
                            true
                        )
                    );
                }

                items.Add(
                    new CadGripMenuItem(
                        CadGripAction.RemoveVertex,
                        fit
                            ? CadTexts.Get("cmd.grip-menu.remove-fit-point-2")
                            : CadTexts.Get("cmd.grip-menu.remove-vertex-2"),
                        CadGrips.SplineCanLoseAPoint(spline)
                    )
                );

                if (fit && !spline.Closed && (gripIndex == 0 || gripIndex == spline.NumFitPoints - 1))
                {
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.TangentDirection,
                            CadTexts.Get("cmd.grip-menu.tangent-direction-2"),
                            true
                        )
                    );
                }

                return items;
            }

            if (entity is DxfMLeader mleader)
            {
                CadGrips.MLeaderGrip grip = CadGrips.MLeaderGripAt(mleader, gripIndex);

                if (grip == null)
                {
                    return items;
                }

                bool canRemove = mleader.LeaderLineCount > 1;
                bool canLengthen =
                    mleader.EnableLanding
                    && mleader.EnableDogleg
                    && mleader.LeaderLineType != DxfLeaderType.SplineLeader;

                if (grip.Role == CadGrips.MLeaderRole.Landing || grip.Role == CadGrips.MLeaderRole.LandingEnd)
                {
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.LengthenLanding,
                            CadTexts.Get("cmd.grip-menu.lengthen-landing"),
                            canLengthen
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(CadGripAction.AddLeader, CadTexts.Get("cmd.grip-menu.add-leader-2"), true)
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.RemoveLeader,
                            CadTexts.Get("cmd.grip-menu.remove-leader-2"),
                            canRemove
                        )
                    );
                }
                else if (grip.Role == CadGrips.MLeaderRole.Vertex)
                {
                    bool canRemoveVertex = grip.Line >= 0 && mleader.VerticesCount(grip.Line) > 2;
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(CadGripAction.AddVertex, CadTexts.Get("cmd.grip-menu.add-vertex-2"), true)
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.RemoveVertex,
                            CadTexts.Get("cmd.grip-menu.remove-vertex-2"),
                            canRemoveVertex
                        )
                    );

                    if (grip.Vertex == 0)
                    {
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.AddLeader,
                                CadTexts.Get("cmd.grip-menu.add-leader-2"),
                                true
                            )
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.RemoveLeader,
                                CadTexts.Get("cmd.grip-menu.remove-leader-2"),
                                canRemove
                            )
                        );
                    }
                }

                return items;
            }

            if (entity is DxfHatch hatch)
            {
                IReadOnlyList<CadGrip> own = CadGrips.Of(hatch);

                if (gripIndex < 0 || gripIndex >= own.Count)
                {
                    return items;
                }

                if (gripIndex == 0)
                {
                    // Stretch, then what the pattern lets change; a solid fill has Stretch alone, which is no menu.
                    CadGrips.HatchMenuAllows(hatch, out bool scale, out bool spacing, out bool angle, out bool origin);

                    if (scale || spacing || angle || origin)
                    {
                        items.Add(
                            new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true)
                        );
                    }

                    if (scale)
                    {
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.HatchScale,
                                CadTexts.Get("cmd.grip-menu.hatch-scale-2"),
                                true
                            )
                        );
                    }

                    if (spacing)
                    {
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.HatchSpacing,
                                CadTexts.Get("cmd.grip-menu.hatch-spacing-2"),
                                true
                            )
                        );
                    }

                    if (angle)
                    {
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.HatchAngle,
                                CadTexts.Get("cmd.grip-menu.hatch-angle-2"),
                                true
                            )
                        );
                    }

                    if (origin)
                    {
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.HatchOrigin,
                                CadTexts.Get("cmd.grip-menu.origin-point"),
                                true
                            )
                        );
                    }

                    return items;
                }

                // Non-associative polyline/edge boundary grip hover menu (same options as a polyline).
                if (
                    CadGrips.TryHatchBoundaryGrip(hatch, gripIndex, out CadGrips.HatchBoundary boundary, out int local)
                    && !boundary.IsCircle
                    && !boundary.IsEllipse
                    && !boundary.IsSpline
                )
                {
                    if (local % 2 == 0)
                    {
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.StretchVertex,
                                CadTexts.Get("cmd.grip-menu.stretch-vertex"),
                                true
                            )
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.AddVertex,
                                CadTexts.Get("cmd.grip-menu.add-vertex-2"),
                                true
                            )
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.RemoveVertex,
                                CadTexts.Get("cmd.grip-menu.remove-vertex-2"),
                                CadGrips.HatchBoundaryCanRemoveVertex(boundary)
                            )
                        );
                    }
                    else
                    {
                        bool arc = Math.Abs(boundary.Bulges[local / 2]) >= 1E-12;
                        items.Add(
                            new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true)
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.AddVertex,
                                CadTexts.Get("cmd.grip-menu.add-vertex-2"),
                                true
                            )
                        );
                        items.Add(
                            arc
                                ? new CadGripMenuItem(
                                    CadGripAction.ConvertToLine,
                                    CadTexts.Get("cmd.grip-menu.convert-to-line-2"),
                                    true
                                )
                                : new CadGripMenuItem(
                                    CadGripAction.ConvertToArc,
                                    CadTexts.Get("cmd.grip-menu.convert-to-arc-2"),
                                    true
                                )
                        );
                    }
                }

                return items;
            }

            if (entity is DxfPolyline cloud && CadCommands.RevCloudHasFewGrips(document, cloud))
            {
                CadCommands.RevCloudShape shape = CadCommands.RevCloudShapeOf(cloud);

                if (shape == null || shape.IsCircle)
                {
                    return items;
                }

                // GRIPS 1 leaves out the middle grips, the others keeping their index: the grip is found by it, not by place.
                CadGrip cloudGrip = CadGrips.FindByIndex(CadGrips.Shown(document, cloud), gripIndex);

                if (cloudGrip == null)
                {
                    return items;
                }

                switch (cloudGrip.Kind)
                {
                    case CadGripKind.Vertex:
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.StretchVertex,
                                CadTexts.Get("cmd.grip-menu.stretch-vertex"),
                                true
                            )
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.AddVertex,
                                CadTexts.Get("cmd.grip-menu.add-vertex-2"),
                                true
                            )
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.RemoveVertex,
                                CadTexts.Get("cmd.grip-menu.remove-vertex-2"),
                                shape.Corners.Count > 3
                            )
                        );
                        break;
                    case CadGripKind.SegmentMiddle:
                        items.Add(
                            new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true)
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.AddVertex,
                                CadTexts.Get("cmd.grip-menu.add-vertex-2"),
                                true
                            )
                        );
                        items.Add(
                            new CadGripMenuItem(
                                CadGripAction.ConvertToArc,
                                CadTexts.Get("cmd.grip-menu.convert-to-arc-2"),
                                true
                            )
                        );
                        break;
                }

                return items;
            }

            if (
                !(entity is DxfPolyline || entity is DxfPolyline2d)
                || (entity is DxfPolyline2d fitted && fitted.PolyType != DxfPoly2dType.SimplePoly)
            )
            {
                return items;
            }

            IReadOnlyList<CadGrip> grips = CadGrips.Of(entity);

            // The vertices of the polyline of either kind: how many, and the bulge of each segment.
            int vertices = entity is DxfPolyline polyline ? polyline.NumberOfVertices : CadGrips.VertexCount(entity);
            double Bulge(int segment) =>
                entity is DxfPolyline light ? light.GetBulgeAt(segment) : CadGrips.BulgeOf(entity, segment);

            if (gripIndex < 0 || gripIndex >= grips.Count)
            {
                return items;
            }

            switch (grips[gripIndex].Kind)
            {
                case CadGripKind.Vertex:
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.StretchVertex,
                            CadTexts.Get("cmd.grip-menu.stretch-vertex"),
                            true
                        )
                    );
                    items.Add(
                        new CadGripMenuItem(CadGripAction.AddVertex, CadTexts.Get("cmd.grip-menu.add-vertex-2"), true)
                    );
                    items.Add(
                        new CadGripMenuItem(
                            CadGripAction.RemoveVertex,
                            CadTexts.Get("cmd.grip-menu.remove-vertex-2"),
                            vertices > 2
                        )
                    );
                    break;
                case CadGripKind.SegmentMiddle:
                    bool arc = Math.Abs(Bulge(gripIndex - vertices)) >= 1E-12;
                    items.Add(new CadGripMenuItem(CadGripAction.Stretch, CadTexts.Get("cmd.grip-menu.stretch"), true));
                    items.Add(
                        new CadGripMenuItem(CadGripAction.AddVertex, CadTexts.Get("cmd.grip-menu.add-vertex-2"), true)
                    );
                    items.Add(
                        arc
                            ? new CadGripMenuItem(
                                CadGripAction.ConvertToLine,
                                CadTexts.Get("cmd.grip-menu.convert-to-line-2"),
                                true
                            )
                            : new CadGripMenuItem(
                                CadGripAction.ConvertToArc,
                                CadTexts.Get("cmd.grip-menu.convert-to-arc-2"),
                                true
                            )
                    );
                    break;
            }

            return items;
        }
    }
}
