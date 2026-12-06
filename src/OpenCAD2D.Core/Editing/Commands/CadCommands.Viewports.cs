using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>MSPACE and PSPACE: model space worked in through a viewport of the layout shown, and the paper again; VPSCALE, a viewport's scale.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// MSPACE (MS): works in model space through the viewport last worked through, else the layout's newest, as AutoCAD's;
        /// refused on the Model tab; in a layout with no viewport to work through it says "There are no active Model space
        /// viewports.", and worked through one already "Already in model space." Each is one undo step, an empty one for the
        /// two that say so, as AutoCAD 2021's console records them.
        /// </summary>
        private static IEnumerable<CadPrompt> ModelSpaceThrough(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write("** Command not allowed in Model Tab **");
                yield break;
            }

            DxfViewport active = c.Document.ActiveViewport;

            if (active != null)
            {
                c.Write("Already in model space.");
                c.Document.WorkThrough(active.Handle, "MSPACE");
                yield break;
            }

            DxfViewport viewport = c.Document.ViewportToEnter();

            if (viewport == null)
            {
                c.Write(
                    c.Document.HasViewportWithThreeDView
                        ? CadViewports.ThreeDViewRefusal
                        : "There are no active Model space viewports."
                );
            }

            c.Document.WorkThrough(viewport?.Handle, "MSPACE");
        }

        /// <summary>
        /// VPSCALE: the scale of the viewport worked through or selected alone, else of one picked, written as AutoCAD writes it
        /// ("PS:MS == 1:20", "Viewport Scale Factor = 0.0500"); then a new scale asked, as 1:50 or 2:1, Enter keeping it, one
        /// undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ViewportScale(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write("** Command not allowed in Model Tab **");
                yield break;
            }

            DxfViewport viewport = CadViewportLayerEditor.TargetViewport(c.Document);

            if (viewport == null)
            {
                yield return CadPrompt.ForEntity("Select a viewport");
                viewport =
                    c.Input.Kind == CadInputKind.Selection
                        ? c.Document.FindEntity(c.Input.Handles[0]) as DxfViewport
                        : null;
            }

            if (viewport == null || viewport.Number == 1 || !(viewport.Height > 0.0) || !(viewport.ViewHeight > 0.0))
            {
                c.Write("The object selected is not a viewport.");
                yield break;
            }

            string name = CadViewports.ScaleName(viewport.CustomScale);
            c.Write("PS:MS == " + name);
            c.Write("Viewport Scale Factor = " + CadCommandContext.Length(viewport.CustomScale));
            yield return CadPrompt.ForString("Enter a new viewport scale (1:50, 2:1)", name);
            string typed = (c.Input.Text ?? string.Empty).Trim();

            if (c.Input.IsNone || typed.Length == 0 || string.Equals(typed, name, StringComparison.Ordinal))
            {
                yield break;
            }

            if (!CadViewports.TryReadScale(typed, out double scale))
            {
                c.Write("A scale is written as 1:50 or 2:1.");
                yield break;
            }

            c.OpenUndoStep();
            CadEditResult result = CadPropertyEditor.Set(
                c.Document,
                new[] { viewport.Handle },
                "Custom scale",
                scale.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>
        /// VPCLIP: clips a viewport to an object or a polygon, as AutoCAD 2021's. "Select viewport to clip:", then "Select
        /// clipping object or [Polygonal] &lt;Polygonal&gt;:": a closed polyline, circle, ellipse or closed spline picked becomes the
        /// viewport's border and its frame the box of it; Polygonal asks the points of a polygon as PLINE does, with its Arc,
        /// Length and Undo, Enter or Close ending it, and makes a closed polyline on the current layer; Delete, taken for a
        /// viewport that is clipped, erases the boundary and leaves the frame. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ViewportClip(CadCommandContext c) => OnThePaper(c, ClipViewport(c));

        /// <summary>
        /// The prompts of a command that works on the paper of a layout: worked through a viewport (MSPACE), AutoCAD says
        /// "Switching to Paper space.", asks on the paper, and goes back into the viewport where it ends, however it ends, saying
        /// "Switching to Model space.". VPCLIP, MVIEW, VPORTS and -VPORTS work so.
        /// </summary>
        private static IEnumerable<CadPrompt> OnThePaper(CadCommandContext c, IEnumerable<CadPrompt> prompts)
        {
            string back = c.Document.ActiveViewport?.Handle;

            if (back != null)
            {
                c.Write("Switching to Paper space.");
                c.Document.LeaveViewport();
            }

            try
            {
                foreach (CadPrompt prompt in prompts)
                {
                    yield return prompt;
                }
            }
            finally
            {
                if (back != null)
                {
                    c.Write("Switching to Model space.");
                    c.Document.EnterViewport(back);
                }
            }
        }

        private static IEnumerable<CadPrompt> ClipViewport(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write("** Command not allowed in Model Tab **");
                yield break;
            }

            DxfViewport viewport = null;

            while (viewport == null)
            {
                yield return CadPrompt.ForEntity("Select viewport to clip");

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                foreach (string handle in c.Input.Handles)
                {
                    if (c.Document.FindEntity(handle) is DxfViewport candidate && candidate.Number != 1)
                    {
                        viewport = candidate;
                        break;
                    }
                }

                if (viewport == null)
                {
                    c.Write("Object selected was not a viewport.");
                }
                else if (CadLayerEditor.IsLocked(c.Database, viewport.Layer))
                {
                    // AutoCAD 2021 refuses it with these two lines and asks the viewport again.
                    c.Write("The object is on a locked layer.");
                    c.Write("No object found.");
                    viewport = null;
                }
            }

            string name = viewport.Handle;
            bool clipped = viewport.NonRectClipEntity != null;
            bool first = true;

            while (true)
            {
                yield return first
                    ? clipped
                        ? CadPrompt.ForEntity("Select clipping object", new[] { "Polygonal", "Delete" }, "Polygonal")
                        : CadPrompt
                            .ForEntity("Select clipping object", new[] { "Polygonal" }, "Polygonal")
                            .Hiding("Delete")
                    : CadPrompt.ForEntity("Select object to clip viewport");

                if (first && c.Input.Is("Delete"))
                {
                    DxfEntity boundary = viewport.NonRectClipEntity;

                    if (boundary == null)
                    {
                        c.Write("Viewport does not have clip boundary associated.");
                        yield break;
                    }

                    string boundaryName = boundary.Handle;
                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.Reshaped, name),
                            new CadEditRecord(CadEditRecordKind.Erased, boundaryName),
                        },
                        s => ((DxfViewport)s.Document.FindEntity(name)).RemoveClip()
                    );
                    yield break;
                }

                if (first && (c.Input.IsNone || c.Input.Is("Polygonal")))
                {
                    var polygon = new List<GeoPoint2>();
                    var bulges = new List<double>();

                    foreach (CadPrompt prompt in ClipPolygon(c, polygon, bulges))
                    {
                        yield return prompt;
                    }

                    if (polygon.Count >= 3)
                    {
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, name) }, s =>
                        {
                            var made = new DxfPolyline();

                            for (int i = 0; i < polygon.Count; i++)
                            {
                                made.AddVertexAt(i, polygon[i], bulges[i], 0.0, 0.0);
                            }

                            made.Closed = true;
                            DxfPolyline added = s.Append(c.Space, Current(c, made));
                            ((DxfViewport)s.Document.FindEntity(name)).ClipTo(added);
                        });
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);
                string why =
                    picked == null ? "Clip object must be closed." : CadViewportClips.WhyNotClip(viewport, picked);

                if (why != null)
                {
                    c.Write(why);
                    first = false;
                    continue;
                }

                string clip = picked.Handle;
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, name) }, s =>
                    ((DxfViewport)s.Document.FindEntity(name)).ClipTo(s.Document.FindEntity(clip))
                );
                yield break;
            }
        }

        /// <summary>
        /// The points of the polygon VPCLIP's and MVIEW's Polygonal ask, through <see cref="TracePolylineBoundary"/>:
        /// "Specify next point or [Arc/Length/Undo]:" (Close from the second segment on), arc segments by their end point or
        /// Angle, CEnter, Direction, Radius or Second pt; Enter closes with a straight edge in line mode or the tangent arc in
        /// arc mode. The vertices and the bulges of the edges leaving them are left in the lists, none where the polygon was
        /// given up for want of three vertices.
        /// </summary>
        private static IEnumerable<CadPrompt> ClipPolygon(
            CadCommandContext c,
            List<GeoPoint2> points,
            List<double> bulges
        )
        {
            yield return CadPrompt.ForPoint("Specify start point");

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            foreach (
                CadPrompt prompt in TracePolylineBoundary(
                    c,
                    c.Input.Point,
                    points,
                    bulges,
                    requireThreeVertices: true,
                    preview: true
                )
            )
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// PSPACE (PS): works on the paper of the layout shown again; refused on the Model tab; on the paper already it says
        /// "Already in paper space." One undo step, an empty one where it says so.
        /// </summary>
        private static IEnumerable<CadPrompt> PaperSpace(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write("** Command not allowed in Model Tab **");
                yield break;
            }

            if (c.Document.ActiveViewport == null)
            {
                c.Write("Already in paper space.");
            }

            c.Document.WorkThrough(null, "PSPACE");
        }
    }
}
