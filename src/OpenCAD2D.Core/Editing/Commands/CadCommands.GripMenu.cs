using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The items of a multi-functional grip's hover menu (<see cref="CadCommandSession.StartGripAction"/>): the grip edit as a click on
    /// the grip makes it, Add Vertex, Convert to Arc, Convert to Line, Remove Vertex, Lengthen, Radius, the hatch's three and the dimensions' items
    /// (<see cref="GripDimension"/>) with their prompts.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// Runs one item of a grip's menu; all the edits it makes are one undo step. Reached by Ctrl cycling
        /// (<see cref="CadCommandSession.CycleGripOption"/>, <paramref name="cycled"/>), Remove Vertex and Convert to Line wait
        /// for a pick as the grip mode of AutoCAD 2021's table does, so that the next Ctrl press can go on to the next option.
        /// </summary>
        internal static IEnumerable<CadPrompt> GripAction(
            CadCommandContext c,
            string handle,
            int gripIndex,
            CadGripAction action,
            bool cycled = false
        )
        {
            if (
                cycled
                && (
                    action == CadGripAction.RemoveVertex
                    || action == CadGripAction.ConvertToLine
                    || action == CadGripAction.RefineVertices
                )
            )
            {
                foreach (CadPrompt prompt in GripPicked(c, handle, gripIndex, action))
                {
                    yield return prompt;
                }

                yield break;
            }

            switch (action)
            {
                case CadGripAction.Stretch:
                case CadGripAction.StretchVertex:
                    foreach (
                        CadPrompt prompt in GripEdit(c, new[] { new KeyValuePair<string, int>(handle, gripIndex) })
                    )
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.AddVertex:
                    foreach (
                        CadPrompt prompt in c.Document.FindEntity(handle) is DxfSpline
                            ? GripAddSplineVertex(c, handle, gripIndex)
                        : c.Document.FindEntity(handle) is DxfMLeader
                            ? GripMLeader(c, handle, gripIndex, action, cycled)
                        : GripAddVertex(c, handle, gripIndex)
                    )
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.ConvertToArc:
                    foreach (CadPrompt prompt in GripConvertToArc(c, handle, gripIndex))
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.ConvertToLine:
                    GripConvertToLine(c, handle, gripIndex);
                    break;
                case CadGripAction.HatchScale:
                case CadGripAction.HatchSpacing:
                case CadGripAction.HatchAngle:
                case CadGripAction.HatchOrigin:
                    foreach (CadPrompt prompt in GripHatch(c, handle, gripIndex, action))
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.ShowFitPoints:
                case CadGripAction.ShowControlVertices:
                {
                    c.OpenUndoStep();
                    CadEditResult switched = CadGrips.SetSplineMethod(
                        c.Document,
                        handle,
                        action == CadGripAction.ShowFitPoints
                    );

                    if (!switched.Succeeded)
                    {
                        c.Write(switched.Message);
                    }

                    break;
                }
                case CadGripAction.TangentDirection:
                    foreach (CadPrompt prompt in GripSplineTangent(c, handle, gripIndex))
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.RefineVertices:
                    GripRefineSplineVertex(c, handle, gripIndex);
                    break;
                case CadGripAction.Lengthen:
                case CadGripAction.Radius:
                    foreach (CadPrompt prompt in GripLengthen(c, handle, gripIndex, action == CadGripAction.Radius))
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.LengthenLanding:
                case CadGripAction.AddLeader:
                case CadGripAction.RemoveLeader:
                    foreach (CadPrompt prompt in GripMLeader(c, handle, gripIndex, action, cycled))
                    {
                        yield return prompt;
                    }

                    break;
                case CadGripAction.RemoveVertex:
                    GripRemoveVertex(c, handle, gripIndex);
                    break;
                default:
                    foreach (CadPrompt prompt in GripDimension(c, handle, gripIndex, action, cycled))
                    {
                        yield return prompt;
                    }

                    break;
            }
        }

        /// <summary>
        /// Remove Vertex or Convert to Line reached by Ctrl: "** REMOVE VERTEX **" and "Pick to remove vertex:" ("** REMOVE FIT
        /// POINT **" and "Pick to remove fit point:" of a spline's fit point, "** REMOVE CONTROL VERTEX **" of its control
        /// vertex), or "** CONVERT TO LINE **" and "Pick to convert to line segment:", as AutoCAD 2021's string table words them:
        /// any point picked makes the edit, Enter or Esc leaves everything as it was.
        /// </summary>
        private static IEnumerable<CadPrompt> GripPicked(
            CadCommandContext c,
            string handle,
            int gripIndex,
            CadGripAction action
        )
        {
            DxfSpline spline = c.Document.FindEntity(handle) as DxfSpline;
            bool fit = spline != null && spline.HasFitData;

            if (action == CadGripAction.ConvertToLine)
            {
                c.Write(CadTexts.Get("cmd.grip-menu.convert-to-line"));
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.grip-menu.pick-to-convert-to-line-segment"));
            }
            else if (action == CadGripAction.RefineVertices)
            {
                c.Write(CadTexts.Get("cmd.grip-menu.refine-control-vertices"));
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.grip-menu.pick-to-refine-vertices"));
            }
            else
            {
                c.Write(
                    fit ? CadTexts.Get("cmd.grip-menu.remove-fit-point")
                    : spline != null ? CadTexts.Get("cmd.grip-menu.remove-control-vertex")
                    : CadTexts.Get("cmd.grip-menu.remove-vertex")
                );
                yield return CadPrompt.ForPoint(
                    fit
                        ? CadTexts.Get("cmd.grip-menu.pick-to-remove-fit-point")
                        : CadTexts.Get("cmd.grip-menu.pick-to-remove-vertex")
                );
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            if (action == CadGripAction.ConvertToLine)
            {
                GripConvertToLine(c, handle, gripIndex);
            }
            else if (action == CadGripAction.RefineVertices)
            {
                GripRefineSplineVertex(c, handle, gripIndex);
            }
            else
            {
                GripRemoveVertex(c, handle, gripIndex);
            }
        }

        /// <summary>
        /// Takes the vertex of the grip out at once, with no prompt, as the Remove Vertex item of AutoCAD 2021's menu does (a
        /// spline's fit point or control vertex likewise): one undo step, the entity staying selected. Where it cannot lose
        /// the vertex the item is grey and never gets here.
        /// </summary>
        private static void GripRemoveVertex(CadCommandContext c, string handle, int gripIndex)
        {
            c.OpenUndoStep();
            CadEditResult result = CadGrips.RemoveVertex(c.Document, handle, gripIndex);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>Refines a spline control vertex by inserting a knot around the grip's control point, as one undo step.</summary>
        private static void GripRefineSplineVertex(CadCommandContext c, string handle, int gripIndex)
        {
            c.OpenUndoStep();
            CadEditResult result = CadGrips.RefineSplineVertex(c.Document, handle, gripIndex);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>"** TANGENT DIRECTION **" and "Specify tangent direction:", setting the start or end fit tangent of a spline.</summary>
        private static IEnumerable<CadPrompt> GripSplineTangent(CadCommandContext c, string handle, int gripIndex)
        {
            var spline = (DxfSpline)c.Document.FindEntity(handle);
            return GripAskPoint(
                c,
                handle,
                gripIndex,
                CadTexts.Get("cmd.grip-menu.tangent-direction"),
                CadTexts.Get("cmd.grip-menu.specify-tangent-direction"),
                CadGrips.Of(spline)[gripIndex].Point,
                (e, target) => CadGrips.SplineTangentAt(e, gripIndex, target),
                (edited, target) => CadGrips.SetSplineTangent(c.Document, edited, gripIndex, target),
                false
            );
        }

        /// <summary>
        /// "** ADD VERTEX **" and "Specify new vertex point or [Base point/Copy/Undo/eXit]:", the polyline previewed with the
        /// vertex at the cursor. A point puts the vertex after the grip's vertex and ends; with Copy on, each next vertex goes
        /// after the one just made, until eXit, Enter or Esc, and Undo takes the last vertex made back, the segment it split
        /// given back as it was. With a Base point given the vertex goes where the point lies from the base as the grip lies
        /// from where it was.
        /// </summary>
        private static IEnumerable<CadPrompt> GripAddVertex(CadCommandContext c, string handle, int gripIndex)
        {
            DxfEntity polyline = c.Document.FindEntity(handle);
            CadGrip grip = CadGrips.FindShown(c.Document, polyline, gripIndex);
            int after = CadGrips.VertexAfter(c.Document, polyline, grip, gripIndex);
            GeoPoint2 origin = grip.Point;
            GeoPoint2 basePoint = origin;
            int at = gripIndex;
            bool multiple = false;
            var made = new List<AddedVertex>();
            CadPreview preview = CadPreview.Reshaping(c, handle, (entity, point) =>
                CadGrips.InsertVertexAfterAt(c.Document, entity, after, origin + (point - basePoint))
            );

            while (true)
            {
                string added = CadTexts.Get("cmd.grip-menu.add-vertex");
                c.Write(
                    multiple
                        ? CadTexts.Format("cmd.grip-menu.header-multiple", added)
                        : CadTexts.Format("cmd.grip-menu.header", added)
                );
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.grip-menu.specify-new-vertex-point"),
                        basePoint,
                        new[] { "Base point", "Copy", "Undo", "eXit" }
                    )
                    .Hiding(GripModeWords)
                    .Previewing(preview);
                CadInput input = c.Input;

                if (input.IsNone)
                {
                    yield break;
                }

                if (input.Kind == CadInputKind.Keyword)
                {
                    int jumped = Array.FindIndex(GripModeWords, w => input.Is(w));

                    if (jumped >= 0)
                    {
                        foreach (
                            CadPrompt prompt in GripEdit(
                                c,
                                new[] { new KeyValuePair<string, int>(handle, gripIndex) },
                                jumped
                            )
                        )
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    if (input.Is("eXit"))
                    {
                        yield break;
                    }

                    if (input.Is("Copy"))
                    {
                        multiple = true;
                    }
                    else if (input.Is("Undo"))
                    {
                        // The vertex made last goes, the drawing read back to before it, and the next one is asked as it was then.
                        if (made.Count > 0)
                        {
                            AddedVertex last = made[made.Count - 1];
                            made.RemoveAt(made.Count - 1);
                            c.Document.BackTo(last.Mark);
                            after = last.After;
                            at = last.At;
                            origin = last.Origin;
                            basePoint = last.BasePoint;
                            preview.Forget();
                        }
                    }
                    else if (input.Is("Base point"))
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point"));

                        if (c.Input.IsPoint)
                        {
                            basePoint = c.Input.Point;
                            preview.Forget();
                        }
                    }

                    continue;
                }

                if (input.Kind != CadInputKind.Point && input.Kind != CadInputKind.Number)
                {
                    continue;
                }

                GeoPoint2 target = origin + (input.Point - basePoint);
                c.OpenUndoStep();
                CadGroupMark mark = c.Document.MarkGroup();
                CadEditResult result = CadGrips.AddVertex(c.Document, handle, at, target);

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                    continue;
                }

                made.Add(new AddedVertex(mark, after, at, origin, basePoint));

                if (!multiple)
                {
                    yield break;
                }

                // The next vertex goes after the one just made, rubber-banded from it.
                if (polyline is DxfHatch)
                {
                    int step = grip.Kind == CadGripKind.Vertex ? 2 : 1;
                    after += step;
                    at = after;
                }
                else if (polyline is DxfPolyline cloud && CadCommands.RevCloudHasFewGrips(c.Document, cloud))
                {
                    after = (after / 2 + 1) * 2;
                    at = after;
                }
                else
                {
                    after++;
                    at = after;
                }
                preview.Forget();
                origin = target;
                basePoint = target;
            }
        }

        /// <summary>
        /// Add Vertex of a spline point: "** ADD FIT POINT **" and "Specify new fit point:", or "** ADD CONTROL VERTEX **" and
        /// "Specify new vertex point:", the spline previewed with the point at the cursor; a point puts it in and ends.
        /// </summary>
        private static IEnumerable<CadPrompt> GripAddSplineVertex(CadCommandContext c, string handle, int gripIndex)
        {
            var spline = (DxfSpline)c.Document.FindEntity(handle);
            bool fit = spline.HasFitData;
            return GripAskPoint(
                c,
                handle,
                gripIndex,
                fit ? CadTexts.Get("cmd.grip-menu.add-fit-point") : CadTexts.Get("cmd.grip-menu.add-control-vertex"),
                fit
                    ? CadTexts.Get("cmd.grip-menu.specify-new-fit-point")
                    : CadTexts.Get("cmd.grip-menu.specify-new-vertex-point"),
                CadGrips.Of(spline)[gripIndex].Point,
                (e, target) => CadGrips.SplineAddAt(e, gripIndex, target),
                (edited, target) => CadGrips.AddVertex(c.Document, edited, gripIndex, target),
                false
            );
        }

        /// <summary>A vertex Add Vertex has made: the savepoint before it and where the next vertex was to go then, for Undo.</summary>
        private sealed class AddedVertex
        {
            internal AddedVertex(CadGroupMark mark, int after, int at, GeoPoint2 origin, GeoPoint2 basePoint)
            {
                Mark = mark;
                After = after;
                At = at;
                Origin = origin;
                BasePoint = basePoint;
            }

            internal CadGroupMark Mark { get; }

            internal int After { get; }

            internal int At { get; }

            internal GeoPoint2 Origin { get; }

            internal GeoPoint2 BasePoint { get; }
        }

        // Hidden keywords accepted on plain grip-menu prompts (Convert to Arc, Hatch Scale/Angle/Origin): the grip mode
        // words plus Base point, Copy, Undo and eXit, matching AutoCAD 2021's hidden keyword list without adding brackets.
        private static readonly string[] GripMenuHiddenWords =
        {
            "STretch",
            "MOve",
            "ROtate",
            "SCale",
            "MIrror",
            "Base point", // not translated: keywords
            "Copy",
            "Undo",
            "eXit",
        };

        /// <summary>
        /// The hatch menu items that ask for a value, with plain prompt text:
        /// "** HATCH SCALE **" and "Specify hatch scale:" (a number, or a point whose distance from the base is the scale),
        /// "** HATCH SPACING **" and "Specify hatch spacing:" (for user-defined patterns; presenter's reading),
        /// "** HATCH ANGLE **" and "Specify hatch angle:" (an angle, or a point whose direction from the base is the angle),
        /// "** HATCH ORIGIN **" and "Specify origin point:". Hidden mode keywords plus Base point, Copy, Undo and eXit are
        /// accepted without brackets (hatch Base point/Copy/Undo behaviour is not measured against AutoCAD).
        /// </summary>
        private static IEnumerable<CadPrompt> GripHatch(
            CadCommandContext c,
            string handle,
            int gripIndex,
            CadGripAction action
        )
        {
            GeoPoint2 centre = CadGrips.Of(c.Document.FindEntity(handle))[gripIndex].Point;
            GeoPoint2 basePoint = centre;
            bool scale = action == CadGripAction.HatchScale;
            bool spacing = action == CadGripAction.HatchSpacing;
            bool angle = action == CadGripAction.HatchAngle;
            // The pattern file is read once for the command, not at every cursor move of the preview.
            CadHatchPattern pattern =
                scale || spacing || angle ? null : CadGrips.HatchPatternOf(c.Document.FindEntity(handle), c.Document);
            CadPreview preview = CadPreview.Reshaping(c, handle, (e, point) =>
            {
                GeoVector2 way = point - basePoint;
                return scale ? CadGrips.HatchScaleAt(e, way.Length)
                    : spacing ? CadGrips.HatchSpacingAt(e, way.Length)
                    : angle ? CadGrips.HatchAngleAt(e, Math.Atan2(way.Y, way.X))
                    : CadGrips.HatchOriginAt(e, centre + way, pattern);
            });
            string header =
                scale ? CadTexts.Get("cmd.grip-menu.hatch-scale")
                : spacing ? CadTexts.Get("cmd.grip-menu.hatch-spacing")
                : angle ? CadTexts.Get("cmd.grip-menu.hatch-angle")
                : CadTexts.Get("cmd.grip-menu.hatch-origin");
            var undoStack = new List<GripUndoStep>();
            bool copy = false;
            c.Write(CadTexts.Format("cmd.grip-menu.header", header));

            while (true)
            {
                CadPrompt asked =
                    scale ? CadPrompt.ForDistance(CadTexts.Get("cmd.grip-menu.specify-hatch-scale"), basePoint)
                    : spacing ? CadPrompt.ForDistance(CadTexts.Get("cmd.grip-menu.specify-hatch-spacing"), basePoint)
                    : angle ? CadPrompt.ForAngle(CadTexts.Get("cmd.grip-menu.specify-hatch-angle"), basePoint)
                    : CadPrompt.ForPoint(CadTexts.Get("cmd.grip-menu.specify-origin-point"), basePoint);
                yield return asked.Hiding(GripMenuHiddenWords).Previewing(preview);
                CadInput input = c.Input;

                if (input.IsNone)
                {
                    yield break;
                }

                if (input.Kind == CadInputKind.Keyword)
                {
                    int jumped = Array.FindIndex(GripModeWords, w => input.Is(w));

                    if (jumped >= 0)
                    {
                        foreach (
                            CadPrompt prompt in GripEdit(
                                c,
                                new[] { new KeyValuePair<string, int>(handle, gripIndex) },
                                jumped
                            )
                        )
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    if (input.Is("eXit"))
                    {
                        yield break;
                    }

                    if (input.Is("Base point"))
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point"));

                        if (c.Input.IsPoint)
                        {
                            undoStack.Add(new GripUndoStep(GripUndoKind.BasePoint, null, basePoint, copy, false));
                            basePoint = c.Input.Point;
                            preview.Forget();
                        }
                    }
                    else if (input.Is("Copy"))
                    {
                        if (!copy)
                        {
                            undoStack.Add(new GripUndoStep(GripUndoKind.Copy, null, basePoint, false, false));
                            copy = true;
                        }

                        c.Write(CadTexts.Format("cmd.grip-menu.header-multiple", header));
                    }
                    else if (input.Is("Undo") && undoStack.Count > 0)
                    {
                        GripUndoStep last = undoStack[undoStack.Count - 1];
                        undoStack.RemoveAt(undoStack.Count - 1);

                        switch (last.Kind)
                        {
                            case GripUndoKind.BasePoint:
                                basePoint = last.PreviousBase;
                                preview.Forget();
                                break;
                            case GripUndoKind.Copy:
                                copy = last.PreviousCopy;
                                c.Write(CadTexts.Format("cmd.grip-menu.header", header));
                                break;
                            case GripUndoKind.Placed:
                                c.Document.BackTo(last.Mark);
                                preview.Forget();
                                break;
                        }
                    }

                    continue;
                }

                if (input.Kind != CadInputKind.Point && input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                c.OpenUndoStep();
                CadGroupMark mark = copy ? c.Document.MarkGroup() : null;
                string edited = handle;

                if (copy)
                {
                    List<string> copied = Transform(
                        c,
                        new[] { handle },
                        GeoTransform3.Translation(new GeoVector3(0.0, 0.0, 0.0)),
                        true
                    );

                    if (copied.Count == 0)
                    {
                        yield break;
                    }

                    edited = copied[0];
                }

                CadEditResult result =
                    scale ? CadGrips.ChangeHatchScale(c.Document, edited, input.Number)
                    : spacing ? CadGrips.ChangeHatchSpacing(c.Document, edited, input.Number)
                    : angle ? CadGrips.ChangeHatchAngle(c.Document, edited, c.Session.Ucs.AngleToWorld(input.Number))
                    : CadGrips.SetHatchOrigin(c.Document, edited, centre + (input.Point - basePoint));

                if (result.Succeeded)
                {
                    if (!copy)
                    {
                        yield break;
                    }

                    undoStack.Add(new GripUndoStep(GripUndoKind.Placed, mark, basePoint, copy, false));
                    continue;
                }

                c.Write(result.Message);

                if (mark != null)
                {
                    c.Document.BackTo(mark);
                }
            }
        }

        /// <summary>
        /// Lengthen of an end of a line or an arc, or Radius of the middle of an arc, as AutoCAD 2021's string table words
        /// them: "** LENGTHEN **" and "Specify end point:" ("Specify end point of arc:" for an arc), "** RADIUS **" and "Specify
        /// radius:", the entity previewed with the cursor, with Base point (the point is then taken as far from the base as the
        /// grip is from where it stands), Copy, Undo and eXit, as the stretch of a grip has them. A point makes the edit and
        /// ends; with Copy on each point makes a copy of the entity with the edit and asks again (the original stays, Undo takes
        /// the last copy back). Enter or Esc leaves the entity as it was.
        /// </summary>
        private static IEnumerable<CadPrompt> GripLengthen(
            CadCommandContext c,
            string handle,
            int gripIndex,
            bool radius
        )
        {
            DxfEntity entity = c.Document.FindEntity(handle);
            string message =
                radius ? CadTexts.Get("cmd.grip-menu.specify-radius")
                : entity is DxfArc ? CadTexts.Get("cmd.grip-menu.specify-end-point-of-arc")
                : CadTexts.Get("cmd.grip-menu.specify-end-point");

            return GripAskPoint(
                c,
                handle,
                gripIndex,
                radius ? CadTexts.Get("cmd.grip-menu.radius") : CadTexts.Get("cmd.grip-menu.lengthen"),
                message,
                CadGrips.Of(entity)[gripIndex].Point,
                (e, target) => radius ? CadGrips.RadiusAt(e, target) : CadGrips.LengthenAt(e, gripIndex, target),
                (edited, target) =>
                    radius
                        ? CadGrips.ChangeRadius(c.Document, edited, gripIndex, target)
                        : CadGrips.Lengthen(c.Document, edited, gripIndex, target),
                true,
                radiusCentre: radius && entity is DxfArc arc
                    ? new GeoPoint2(arc.Center.X, arc.Center.Y)
                    : (GeoPoint2?)null
            );
        }

        /// <summary>
        /// A menu item that asks for one point, with Base point and eXit (and hidden STretch/MOve/ROtate/SCale/MIrror mode
        /// keywords): the command line says the header, the entity is previewed with the point at the cursor
        /// (<paramref name="preview"/> makes the edit on a copy), and a point makes the edit (<paramref name="apply"/>, given
        /// the handle to edit) and ends. With a Base point given the point is taken as far from the base as the grip is from
        /// where it stands (<paramref name="origin"/>). With <paramref name="radiusCentre"/> the prompt asks for a distance from
        /// that centre, as the Radius of an arc does: a number typed is the distance itself (the radius), and a point is as far
        /// from the centre as the distance it makes (a Base point moves the centre as it moves the point). Where
        /// <paramref name="copying"/> says so it also has Copy and Undo, as
        /// a grip's stretch has: with Copy on a point edits a copy of the entity, leaves the original and asks again, with the
        /// header saying "(multiple)", and Undo reverses placed copies cleanly via <see cref="CadDocument.BackTo"/> as well as
        /// Base point and Copy changes. An edit that is refused says why and asks again; Enter, Esc and eXit leave the entity
        /// as it was.
        /// </summary>
        private static IEnumerable<CadPrompt> GripAskPoint(
            CadCommandContext c,
            string handle,
            int gripIndex,
            string header,
            string message,
            GeoPoint2 origin,
            Func<DxfEntity, GeoPoint2, bool> preview,
            Func<string, GeoPoint2, CadEditResult> apply,
            bool copying,
            bool showKeywords = true,
            GeoPoint2? radiusCentre = null
        )
        {
            GeoPoint2 basePoint = origin;
            CadPreview shown = CadPreview.Reshaping(c, handle, (e, point) => preview(e, origin + (point - basePoint)));
            string[] visible =
                !showKeywords ? null
                : copying ? new[] { "Base point", "Copy", "Undo", "eXit" } // not translated: keywords
                : new[] { "Base point", "eXit" }; // not translated: keywords
            string[] hidden = showKeywords ? GripModeWords : GripMenuHiddenWords;
            var undoStack = new List<GripUndoStep>();
            bool copy = false;
            c.Write(CadTexts.Format("cmd.grip-menu.header", header));

            while (true)
            {
                yield return (
                    radiusCentre.HasValue
                        ? CadPrompt
                            .ForDistance(message, radiusCentre.Value + (basePoint - origin), visible)
                            .PositiveOnly()
                        : CadPrompt.ForPoint(message, basePoint, visible)
                )
                    .Hiding(hidden)
                    .Previewing(shown);
                CadInput input = c.Input;

                if (input.IsNone)
                {
                    yield break;
                }

                if (input.Kind == CadInputKind.Keyword)
                {
                    int jumped = Array.FindIndex(GripModeWords, w => input.Is(w));

                    if (jumped >= 0)
                    {
                        foreach (
                            CadPrompt prompt in GripEdit(
                                c,
                                new[] { new KeyValuePair<string, int>(handle, gripIndex) },
                                jumped
                            )
                        )
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    if (input.Is("eXit"))
                    {
                        yield break;
                    }

                    if (input.Is("Base point"))
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point"));

                        if (c.Input.IsPoint)
                        {
                            undoStack.Add(new GripUndoStep(GripUndoKind.BasePoint, null, basePoint, copy, false));
                            basePoint = c.Input.Point;
                            shown.Forget();
                        }
                    }
                    else if (copying && input.Is("Copy"))
                    {
                        if (!copy)
                        {
                            undoStack.Add(new GripUndoStep(GripUndoKind.Copy, null, basePoint, false, false));
                            copy = true;
                        }

                        c.Write(CadTexts.Format("cmd.grip-menu.header-multiple", header));
                    }
                    else if (copying && input.Is("Undo") && undoStack.Count > 0)
                    {
                        GripUndoStep last = undoStack[undoStack.Count - 1];
                        undoStack.RemoveAt(undoStack.Count - 1);

                        switch (last.Kind)
                        {
                            case GripUndoKind.BasePoint:
                                basePoint = last.PreviousBase;
                                shown.Forget();
                                break;
                            case GripUndoKind.Copy:
                                copy = last.PreviousCopy;
                                c.Write(CadTexts.Format("cmd.grip-menu.header", header));
                                break;
                            case GripUndoKind.Placed:
                                c.Document.BackTo(last.Mark);
                                shown.Forget();
                                break;
                        }
                    }

                    continue;
                }

                if (input.Kind != CadInputKind.Point && input.Kind != CadInputKind.Number)
                {
                    continue;
                }

                c.OpenUndoStep();
                CadGroupMark mark = copy ? c.Document.MarkGroup() : null;
                string edited = handle;

                if (copy)
                {
                    List<string> copied = Transform(
                        c,
                        new[] { handle },
                        GeoTransform3.Translation(new GeoVector3(0.0, 0.0, 0.0)),
                        true
                    );

                    if (copied.Count == 0)
                    {
                        yield break;
                    }

                    edited = copied[0];
                }

                // A distance is made a point as far from the centre as it is long, which is what the edit takes.
                GeoPoint2 target = radiusCentre.HasValue
                    ? radiusCentre.Value + new GeoVector2(input.Number, 0.0)
                    : origin + (input.Point - basePoint);
                CadEditResult result = apply(edited, target);

                if (result.Succeeded)
                {
                    if (!copy)
                    {
                        yield break;
                    }

                    undoStack.Add(new GripUndoStep(GripUndoKind.Placed, mark, basePoint, copy, false));
                    continue;
                }

                c.Write(result.Message);

                // A copy whose edit was refused is rolled back cleanly.
                if (mark != null)
                {
                    c.Document.BackTo(mark);
                }
            }
        }

        /// <summary>
        /// Makes the arc segment of the grip straight at once, asking nothing, as the Convert to Line item of AutoCAD 2021's
        /// menu does: the bulge goes to 0 and the vertices stay, one undo step, the polyline staying selected.
        /// </summary>
        private static void GripConvertToLine(CadCommandContext c, string handle, int gripIndex)
        {
            c.OpenUndoStep();
            CadEditResult result = CadGrips.ConvertToLine(c.Document, handle, gripIndex);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>
        /// "** CONVERT TO ARC **" and "Specify midpoint of arc segment:" (AutoCAD 2021's plain prompt text with Base point,
        /// Copy, Undo, eXit and the grip-mode words accepted as hidden keywords), the polyline previewed bent through the
        /// cursor, reusing <see cref="GripAskPoint"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> GripConvertToArc(CadCommandContext c, string handle, int gripIndex)
        {
            DxfEntity polyline = c.Document.FindEntity(handle);
            CadGrip grip = CadGrips.FindShown(c.Document, polyline, gripIndex);
            int segment = CadGrips.VertexAfter(c.Document, polyline, grip, gripIndex);
            return GripAskPoint(
                c,
                handle,
                gripIndex,
                CadTexts.Get("cmd.grip-menu.convert-to-arc"),
                CadTexts.Get("cmd.grip-menu.specify-midpoint-of-arc-segment"),
                grip.Point,
                (entity, target) => CadGrips.BendIntoAt(c.Document, entity, segment, target),
                (edited, target) => CadGrips.ConvertToArc(c.Document, edited, gripIndex, target),
                true,
                showKeywords: false
            );
        }

        /// <summary>
        /// The items of a multileader grip's hover menu, with AutoCAD 2021's <c>acdb24res.dll</c> wording:
        /// Lengthen Landing ("** LENGTHEN LEADER LANDING **" / "Specify leader landing endpoint:"),
        /// Add Leader ("** ADD LEADER **" / "Specify leader arrowhead location:"), and
        /// Remove Leader ("** REMOVE LEADER **" / "Pick to remove leader:"), reusing MLEADEREDIT's leader helpers.
        /// </summary>
        private static IEnumerable<CadPrompt> GripMLeader(
            CadCommandContext c,
            string handle,
            int gripIndex,
            CadGripAction action,
            bool cycled
        )
        {
            if (!(c.Document.FindEntity(handle) is DxfMLeader mleader))
            {
                yield break;
            }

            CadGrips.MLeaderGrip grip = CadGrips.MLeaderGripAt(mleader, gripIndex);

            if (grip == null)
            {
                yield break;
            }

            if (action == CadGripAction.AddVertex)
            {
                if (grip.Role != CadGrips.MLeaderRole.Vertex)
                {
                    yield break;
                }

                foreach (
                    CadPrompt prompt in GripAskPoint(
                        c,
                        handle,
                        gripIndex,
                        CadTexts.Get("cmd.grip-menu.add-vertex"),
                        CadTexts.Get("cmd.grip-menu.specify-new-vertex-point"),
                        new GeoPoint2(grip.Point.X, grip.Point.Y),
                        (e, target) => CadGrips.AddMLeaderVertexAt(e, gripIndex, target),
                        (edited, target) => CadGrips.AddVertex(c.Document, edited, gripIndex, target),
                        false
                    )
                )
                {
                    yield return prompt;
                }

                yield break;
            }

            if (action == CadGripAction.LengthenLanding)
            {
                foreach (
                    CadPrompt prompt in GripAskPoint(
                        c,
                        handle,
                        gripIndex,
                        CadTexts.Get("cmd.grip-menu.lengthen-leader-landing"),
                        CadTexts.Get("cmd.grip-menu.specify-leader-landing-endpoint"),
                        new GeoPoint2(grip.Point.X, grip.Point.Y),
                        (e, target) => CadGrips.LengthenLandingAt(e, gripIndex, target),
                        (edited, target) => CadGrips.LengthenLanding(c.Document, edited, gripIndex, target),
                        false
                    )
                )
                {
                    yield return prompt;
                }

                yield break;
            }

            if (action == CadGripAction.AddLeader)
            {
                GeoPoint3 landing3 =
                    grip.Line >= 0 && mleader.VerticesCount(grip.Line) > 0
                        ? mleader.GetVertex(grip.Line, mleader.VerticesCount(grip.Line) - 1)
                        : grip.Point;
                var landing = new GeoPoint2(landing3.X, landing3.Y);
                c.Write(CadTexts.Get("cmd.grip-menu.add-leader"));

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.grip-menu.specify-leader-arrowhead-location"),
                        landing
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 point = c.Input.Point;
                    c.OpenUndoStep();
                    ChangeLeaderLines(c, handle, "Leader line added", point, m => m.AddLeaderLine(P3(point)), true); // not translated: the name of an edit, read by programs
                }
            }

            // Remove Leader: from the hover menu on a leader arrowhead grip, remove that leader directly without prompting;
            // from a landing grip or when reached via Ctrl cycling, prompt to pick the leader to remove.
            if (!cycled && grip.Role == CadGrips.MLeaderRole.Vertex && grip.Vertex == 0 && grip.Line >= 0)
            {
                if (mleader.LeaderLineCount <= 1)
                {
                    c.Write(CadTexts.Get("cmd.grip-menu.a-multileader-keeps-at-least-one"));
                    yield break;
                }

                c.OpenUndoStep();
                ChangeLeaderLines(c, handle, "Leader line removed", new GeoPoint2(grip.Point.X, grip.Point.Y), m => // not translated: the name of an edit, read by programs
                    m.RemoveLeaderLine(grip.Line)
                );
                yield break;
            }

            c.Write(CadTexts.Get("cmd.grip-menu.remove-leader"));

            while (true)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.grip-menu.pick-to-remove-leader"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                var current = c.Document.FindEntity(handle) as DxfMLeader;

                if (current == null || current.LeaderLineCount <= 1)
                {
                    c.Write(CadTexts.Get("cmd.grip-menu.a-multileader-keeps-at-least-one"));
                    yield break;
                }

                GeoPoint2 point = c.Input.Point;
                int line = NearestLeaderLine(current, point, c.Session.PickAperture);

                if (
                    line < 0
                    && cycled
                    && grip.Role == CadGrips.MLeaderRole.Vertex
                    && grip.Vertex == 0
                    && grip.Line >= 0
                )
                {
                    line = grip.Line;
                }

                if (line < 0)
                {
                    c.Write(CadTexts.Get("cmd.grip-menu.no-leader-line-there"));
                    continue;
                }

                c.OpenUndoStep();
                ChangeLeaderLines(c, handle, "Leader line removed", point, m => m.RemoveLeaderLine(line)); // not translated: the name of an edit, read by programs
                yield break;
            }
        }
    }
}
