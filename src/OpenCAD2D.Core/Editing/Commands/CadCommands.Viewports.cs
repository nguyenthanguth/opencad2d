using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>MSPACE and PSPACE: model space worked in through a viewport of the layout shown, and the paper again; VPSCALE, a viewport's scale; SPACETRANS, a distance from one space to the other.</summary>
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
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            DxfViewport active = c.Document.ActiveViewport;

            if (active != null)
            {
                c.Write(CadTexts.Get("cmd.viewports.already-in-model-space"));
                c.Document.WorkThrough(active.Handle, "MSPACE");
                yield break;
            }

            DxfViewport viewport = c.Document.ViewportToEnter();

            if (viewport == null)
            {
                c.Write(
                    c.Document.HasViewportWithThreeDView
                        ? CadViewports.ThreeDViewRefusal
                        : CadTexts.Get("cmd.viewports.there-are-no-active-model-space")
                );
            }

            c.Document.WorkThrough(viewport?.Handle, "MSPACE");
        }

        /// <summary>
        /// SPACETRANS: says how long a distance of one space is in the other, by the scale of a viewport, as AutoCAD 2021's. On the
        /// paper it asks "Specify model space distance &lt;1.0000&gt;:" and gives the paper distance: 10 through a viewport of
        /// scale 10 is 100. Worked through a viewport it asks the paper space distance and gives the model's. On the paper of a
        /// layout with other than one viewport "Select a viewport:" is asked first. Typed as <c>'SPACETRANS</c> the answer goes
        /// to the prompt of the command it was typed in; typed at a point prompt it takes a distance above nought only, elsewhere 0
        /// and -5 as they are. Refused on the Model tab.
        /// </summary>
        private static IEnumerable<CadPrompt> SpaceTranslate(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            DxfViewport viewport = c.Document.ActiveViewport;
            bool throughModel = viewport != null;

            if (viewport == null)
            {
                List<DxfViewport> held = c
                    .Document.CurrentSpace.Block.OfType<DxfViewport>()
                    .Where(v => !v.IsErased && v.Number != 1)
                    .ToList();
                viewport = held.Count == 1 ? held[0] : null;

                while (viewport == null)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.viewports.select-a-viewport"));

                    if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                    {
                        yield break;
                    }

                    viewport = CadViewportClips.ViewportOf(c.Document, c.Input.Handles[0]);
                }
            }

            double scale = viewport.CustomScale;

            if (!(scale > 0.0) || !Guard.IsFinite(scale))
            {
                yield break;
            }

            double last = c.Remembered("spacetrans", 1.0);
            // At a point prompt the answer is a length along the cursor, which AutoCAD 2021 takes above nought only; typed alone,
            // or at a prompt for a distance, it converts 0 and -5 too.
            bool alongCursor = c.Session.InterruptedPrompt?.Kind == CadPromptKind.Point;

            do
            {
                yield return CadPrompt.ForDistance(
                    throughModel
                        ? CadTexts.Get("cmd.viewports.specify-paper-space-distance")
                        : CadTexts.Get("cmd.viewports.specify-model-space-distance"),
                    defaultValue: CadCommandContext.Length(last)
                );
            } while (alongCursor && NotPositive(c));

            double distance = c.Input.Kind == CadInputKind.Number ? c.Input.Number : last;

            if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Number)
            {
                yield break;
            }

            c.Remember("spacetrans", distance);
            double result = throughModel ? distance / scale : distance * scale;

            if (c.Session.IsTransparent && !c.Session.IsNested)
            {
                c.TransparentResult = CadCalcValue.Real(result).ToTyped();
                yield break;
            }

            c.Write(SixteenDigits(result));
        }

        // Sixteen digits, as AutoCAD 2021 writes them: 100.0000000000000, 0.010000000000000, 1.234567890123456E+16. They are
        // taken from the E format, as .NET Framework keeps only fifteen in the others.
        private static string SixteenDigits(double value)
        {
            string[] parts = value.ToString("E15", CultureInfo.InvariantCulture).Split('E');
            int power = int.Parse(parts[1], CultureInfo.InvariantCulture);

            if (power > 15)
            {
                return parts[0] + "E" + power.ToString("+00;-00", CultureInfo.InvariantCulture);
            }

            decimal digits = decimal.Parse(parts[0], CultureInfo.InvariantCulture);

            for (int i = 0; i < power; i++)
            {
                digits *= 10m;
            }

            for (int i = power; i < 0; i++)
            {
                digits /= 10m;
            }

            return digits.ToString("F" + (15 - Math.Max(0, power)), CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// VPSCALE: reports the scale of the viewport worked through or selected alone, else of one picked, written as AutoCAD's
        /// Express Tools VPSCALE writes it ("PS:MS == 1:20", "Viewport Scale Factor = 0.0500") and ends without prompting for a
        /// new scale.
        /// </summary>
        private static IEnumerable<CadPrompt> ViewportScale(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            DxfViewport viewport = CadViewportLayerEditor.TargetViewport(c.Document);

            if (viewport == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.viewports.select-a-viewport"));
                viewport =
                    c.Input.Kind == CadInputKind.Selection
                        ? CadViewportClips.ViewportOf(c.Document, c.Input.Handles[0])
                        : null;
            }

            if (viewport == null || viewport.Number == 1 || !(viewport.Height > 0.0) || !(viewport.ViewHeight > 0.0))
            {
                c.Write(CadTexts.Get("cmd.viewports.the-object-selected-is-not-a"));
                yield break;
            }

            string name = CadViewports.ScaleName(viewport.CustomScale);
            c.Write(CadTexts.Format("cmd.viewports.ps-ms", name));
            c.Write(
                CadTexts.Format("cmd.viewports.viewport-scale-factor", CadCommandContext.Length(viewport.CustomScale))
            );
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
                c.Write(CadTexts.Get("cmd.viewports.switching-to-paper-space"));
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
                    c.Write(CadTexts.Get("cmd.viewports.switching-to-model-space"));
                    c.Document.EnterViewport(back);
                }
            }
        }

        private static IEnumerable<CadPrompt> ClipViewport(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            DxfViewport viewport = null;

            while (viewport == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.viewports.select-viewport-to-clip"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                foreach (string handle in c.Input.Handles)
                {
                    if (
                        CadViewportClips.ViewportOf(c.Document, handle) is DxfViewport candidate
                        && candidate.Number != 1
                    )
                    {
                        viewport = candidate;
                        break;
                    }
                }

                if (viewport == null)
                {
                    c.Write(CadTexts.Get("cmd.viewports.object-selected-was-not-a-viewport"));
                }
                else if (CadLayerEditor.IsLocked(c.Database, viewport.Layer))
                {
                    // AutoCAD 2021 refuses it with these two lines and asks the viewport again.
                    c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                    c.Write(CadTexts.Get("cmd.viewports.no-object-found"));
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
                        ? CadPrompt.ForEntity(
                            CadTexts.Get("cmd.viewports.select-clipping-object"),
                            new[] { "Polygonal", "Delete" },
                            "Polygonal"
                        )
                        : CadPrompt
                            .ForEntity(
                                CadTexts.Get("cmd.viewports.select-clipping-object"),
                                new[] { "Polygonal" },
                                "Polygonal"
                            )
                            .Hiding("Delete")
                    : CadPrompt.ForEntity(CadTexts.Get("cmd.viewports.select-object-to-clip-viewport"));

                if (first && c.Input.Is("Delete"))
                {
                    DxfEntity boundary = viewport.NonRectClipEntity;

                    if (boundary == null)
                    {
                        c.Write(CadTexts.Get("cmd.viewports.viewport-does-not-have-clip-boundary"));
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
                    picked == null
                        ? CadTexts.Get("cmd.viewports.clip-object-must-be-closed")
                        : CadViewportClips.WhyNotClip(viewport, picked);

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
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-start-point"));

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
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            if (c.Document.ActiveViewport == null)
            {
                c.Write(CadTexts.Get("cmd.viewports.already-in-paper-space"));
            }

            c.Document.WorkThrough(null, "PSPACE");
        }
    }
}
