using System;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace OpenCAD2D.Viewer
{
    /// <summary>
    /// Shows a drawing with WPF's own drawing, with no SkiaSharp: a display list of <see cref="CadDocument.GetDisplay"/> as a
    /// frozen <see cref="DrawingGroup"/>. <see cref="CadViewer"/> is a control that shows one with pan and zoom.
    /// </summary>
    public static class CadDrawing
    {
        private static readonly object Preparing = new object();

        private static readonly ConditionalWeakTable<CadDocument, object> Prepared =
            new ConditionalWeakTable<CadDocument, object>();

        /// <summary>
        /// Readies a drawing just opened to be shown: its words are measured with the fonts of Windows and drawn in them, so
        /// that an MTEXT 100 wide breaks its lines where the app breaks them. Call it before
        /// <see cref="CadDocument.GetDisplay"/>; without it the words are laid out as 0.6 of their height a letter. It does
        /// the work once for a document. A measure another part of the program has set, as the app's, is left as it is.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static void Prepare(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            lock (Preparing)
            {
                bool measured = CadTrueTypeFonts.MeasureWidth != null;

                if (!measured)
                {
                    CadTrueTypeFonts.MeasureWidth = ViewerFonts.MeasureWidth;
                }

                CadTextInk.CanvasEm ??= ViewerFonts.EmPerHeight;

                if (Prepared.TryGetValue(document, out _))
                {
                    return;
                }

                Prepared.Add(document, null);
                var settings = new GlobalSettings();
                CadFonts fonts = settings.ToFonts(ViewerFonts.HasFamily);
                bool laidOut = !fonts.IsSetAs(document.Fonts);
                document.SupportFolders = settings.SupportSearchFolders;
                document.DefaultLineWeight = settings.DefaultLineweight / 100.0;
                document.Fonts = fonts;

                // Fonts that change lay every space out again as they are set; the same ones do not.
                if (!laidOut && !measured)
                {
                    document.Regen();
                }
            }
        }

        /// <summary>
        /// Draws a display list as a frozen <see cref="DrawingGroup"/>, which may be shown on any thread. Its units are
        /// drawing units with y down: the upper left corner of the drawing's extents is (0, 0), so a line from (10, 20) to
        /// (110, 20) of a drawing 0 to 200 by 0 to 100 runs from (10, 80) to (110, 80). Lines keep the width they have on a
        /// screen, so they are made for one scale: <paramref name="pixelsPerUnit"/>.
        /// </summary>
        /// <param name="drawing">The list, of model space or of a layout.</param>
        /// <param name="pixelsPerUnit">
        /// How many WPF units a drawing unit is going to be shown at: 2 for a drawing 400 wide shown 800 wide. A line a pixel
        /// wide is made half a drawing unit thick then.
        /// </param>
        /// <param name="background">
        /// The colour it is going to be shown on: colour 7 is black on a light one and white on a dark one, and a wipeout is
        /// filled with it. The group itself has no ground.
        /// </param>
        /// <param name="showLineWeights">
        /// Whether lines are as wide as their lineweights, as LWDISPLAY says; false draws every line one pixel wide.
        /// </param>
        /// <returns>The group, frozen.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the scale is not above nought and finite.</exception>
        public static DrawingGroup ToWpf(
            DisplayList2 drawing,
            double pixelsPerUnit,
            Color background,
            bool showLineWeights = true
        )
        {
            if (drawing == null)
            {
                throw new ArgumentNullException(nameof(drawing));
            }

            if (!(pixelsPerUnit > 0.0) || double.IsInfinity(pixelsPerUnit))
            {
                throw new ArgumentOutOfRangeException(nameof(pixelsPerUnit));
            }

            var scene = new ViewerScene(
                drawing,
                ViewerScene.RgbOf(background),
                showLineWeights,
                ViewerScene.UnitFor(pixelsPerUnit)
            );
            var group = new DrawingGroup();

            // The rays are drawn as far as the extents and a twentieth round them.
            DisplayBox reach = scene.Extents;

            if (!reach.IsEmpty)
            {
                double margin = 0.05 * Math.Max(reach.Width, reach.Height);
                reach = new DisplayBox(
                    reach.MinX - margin,
                    reach.MinY - margin,
                    reach.MaxX + margin,
                    reach.MaxY + margin
                );
            }

            using (DrawingContext context = group.Open())
            {
                // Drawn in finer units where the pens of the drawing's own would be too thin for WPF to dash.
                context.PushTransform(new ScaleTransform(1.0 / scene.Unit, 1.0 / scene.Unit));
                scene.Draw(context, pixelsPerUnit, reach);
                context.Pop();
            }

            group.Freeze();
            return group;
        }
    }
}
