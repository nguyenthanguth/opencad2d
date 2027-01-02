using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>VPMAX and VPMIN, a viewport of a layout maximized into a temporary model view and back, as AutoCAD 2021's.</summary>
    internal static partial class CadCommands
    {
        /// <summary>How far in from the edge of the canvas a maximized viewport stands, in pixels: AutoCAD 2021 leaves about ten.</summary>
        private const double MaximizedMarginPixels = 10.0;

        internal static void AddViewportMaximizeTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("VPMAX", ViewportMaximize));
            registry.Add(new CadCommand("VPMIN", ViewportMinimize));
        }

        /// <summary>
        /// VPMAX: in a layout, says "No viewports available to maximize." where the layout has no viewports at all; maximizes
        /// the layout's sole viewport directly without asking where there is only one and it can be worked through (or the
        /// viewport already worked through in MSPACE); otherwise asks "Select a viewport to maximize:" (asked again, "Invalid
        /// selection, please select a single viewport.", for anything but a viewport the layout can be worked through; Enter
        /// says it too); "A viewport is currently maximized." where one is. The viewport takes the canvas, a margin of ten
        /// pixels left, at the scale it had, the other viewports of the layout go off, and model space is worked through it. A
        /// viewport whose display is locked is maximized too. On the Model tab it is -VPORTS Toggle, as AutoCAD 2021's is. One
        /// undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ViewportMaximize(CadCommandContext c)
        {
            CadDocument document = c.Document;

            if (document.CurrentSpace.IsModel)
            {
                ToggleTiles(c);
                yield break;
            }

            if (document.IsViewportMaximized)
            {
                c.Write(CadTexts.Get("cmd.viewport-maximize.a-viewport-is-currently-maximized"));
                yield break;
            }

            DxfViewport viewport = document.ActiveViewport;

            if (viewport == null)
            {
                List<DxfViewport> layoutViewports = ViewportsOfLayout(document.CurrentSpace);

                if (layoutViewports.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.viewport-maximize.no-viewports-available-to-maximize"));
                    yield break;
                }

                // AutoCAD 2021: with a single layout viewport that is on and enterable, VPMAX maximizes it directly without
                // prompting; if the sole viewport is off, or when there are two or more layout viewports, AutoCAD prompts.
                IReadOnlyList<DxfViewport> enterable = document.EnterableViewports;

                if (layoutViewports.Count == 1 && enterable.Count == 1)
                {
                    viewport = enterable[0];
                }
            }

            while (viewport == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.viewport-maximize.select-a-viewport-to-maximize"));
                string handle = c.Input.Handles?.FirstOrDefault();
                viewport =
                    handle != null
                    && CadViewportClips.ViewportOf(document, handle) is DxfViewport picked
                    && CadViewports.CanWorkThrough(picked)
                        ? picked
                        : null;

                if (viewport == null)
                {
                    c.Write(CadTexts.Get("cmd.viewport-maximize.invalid-selection-please-select-a-single"));
                }
            }

            c.OpenUndoStep();
            CadEditResult result = document.MaximizeViewport(viewport.Handle, MaximizedWindow(c));

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            document.WorkThrough(viewport.Handle, "VPMAX");
        }

        /// <summary>
        /// VPMIN: the viewport VPMAX maximized put back as it was, its view too (a zoom or a pan made while it was maximized is
        /// given up), the other viewports on again and the paper worked on; "No viewport is currently maximized." where none is.
        /// On the Model tab it is -VPORTS Toggle. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ViewportMinimize(CadCommandContext c)
        {
            CadDocument document = c.Document;

            if (document.CurrentSpace.IsModel)
            {
                ToggleTiles(c);
                yield break;
            }

            if (!document.IsViewportMaximized)
            {
                c.Write(CadTexts.Get("cmd.viewport-maximize.no-viewport-is-currently-maximized"));
                yield break;
            }

            c.OpenUndoStep();
            CadEditResult result = document.MinimizeViewport();

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            document.WorkThrough(null, "VPMIN");
        }

        /// <summary>
        /// -VPORTS Toggle, which VPMAX and VPMIN are on the Model tab: the current tile alone, or the tiles back, or from one tile
        /// with none kept the four AutoCAD 2021 makes (four "Regenerating model." lines, where the others say it once).
        /// </summary>
        private static void ToggleTiles(CadCommandContext c)
        {
            c.OpenUndoStep();
            int regenerations = c.Document.TiledViewports.ToggleMakesFour ? 4 : 1;

            if (c.Document.TiledViewports.Toggle())
            {
                for (int i = 0; i < regenerations; i++)
                {
                    c.Write(CadTexts.Get("cmd.common.regenerating"));
                }
            }
        }

        /// <summary>
        /// The box of the sheet a viewport is maximized into: the canvas's, a margin of ten pixels in from each edge; where there
        /// is no canvas, the sheet's own area.
        /// </summary>
        private static DisplayBox MaximizedWindow(CadCommandContext c)
        {
            CadView view = c.Session.View;

            if (view == null || !(view.PixelsPerUnit > 0.0))
            {
                return c.Document.CurrentSpace.PaperBounds;
            }

            DisplayBox shown = view.VisibleBox;
            double margin = MaximizedMarginPixels / view.PixelsPerUnit;

            return shown.Width > 2.0 * margin && shown.Height > 2.0 * margin ? shown.Inflate(-margin) : shown;
        }
    }
}
