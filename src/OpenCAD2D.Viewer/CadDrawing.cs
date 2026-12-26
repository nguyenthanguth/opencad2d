using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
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
        /// the work once for a document. A measure another part of the program has set, as the app's, is left as it is. A
        /// drawing made in memory may be prepared while it is empty, so that its dimensions are measured in those fonts too:
        /// draw those you add with <see cref="CadDimensionPicture.Redraw"/> then, and call <see cref="CadDocument.Regen"/>
        /// once its layers, styles and objects are in.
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
        /// screen, so they are made for one scale: <paramref name="pixelsPerUnit"/>. Past some 400 pixels a unit, where
        /// the drawing is drawn in finer units for its dashes, the group is cut to the extents, 16 pixels round them.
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
        ) => Draw(drawing, pixelsPerUnit, background, null, null, showLineWeights);

        /// <summary>
        /// Draws a part of a display list as a frozen <see cref="DrawingGroup"/>, to be laid where the caller knows its
        /// coordinates: the upper left corner of <paramref name="view"/> is (0, 0), whatever the drawing holds, the group is
        /// cut to the view and its bounds are the view's. A point (x, y) of the drawing lies at
        /// (x - <c>view.MinX</c>, <c>view.MaxY</c> - y). Where the drawing reaches past some two million pixels, its lines
        /// and areas are cut to the view in double precision: a line 200 000 long shown at 1 000 pixels a unit lies where
        /// it is. The rest is as <see cref="ToWpf(DisplayList2, double, Color, bool)"/> says.
        /// </summary>
        /// <param name="drawing">The list, of model space or of a layout.</param>
        /// <param name="pixelsPerUnit">How many WPF units a drawing unit is going to be shown at.</param>
        /// <param name="background">The colour it is going to be shown on.</param>
        /// <param name="view">The part of the drawing shown, in drawing units with y up.</param>
        /// <param name="shows">
        /// Which items are drawn, by their handle or layer for example; null for all of them. To fade some objects make two
        /// groups of one view, one with them and one without, and set <see cref="DrawingGroup.Opacity"/> of a group that
        /// holds the first. A viewport of a layout is one item, drawn with all it shows.
        /// </param>
        /// <param name="showLineWeights">
        /// Whether lines are as wide as their lineweights, as LWDISPLAY says; false draws every line one pixel wide.
        /// </param>
        /// <returns>The group, frozen.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the scale is not above nought and finite.</exception>
        /// <exception cref="ArgumentException">Thrown when the view is not finite or has no width or no height.</exception>
        public static DrawingGroup ToWpf(
            DisplayList2 drawing,
            double pixelsPerUnit,
            Color background,
            DisplayBox view,
            Func<DisplayItem2, bool> shows = null,
            bool showLineWeights = true
        )
        {
            if (!view.IsFinite || !(view.Width > 0.0) || !(view.Height > 0.0))
            {
                throw new ArgumentException("The view is not a finite box with a width and a height.", nameof(view));
            }

            return Draw(drawing, pixelsPerUnit, background, view, shows, showLineWeights);
        }

        private static DrawingGroup Draw(
            DisplayList2 drawing,
            double pixelsPerUnit,
            Color background,
            DisplayBox? view,
            Func<DisplayItem2, bool> shows,
            bool showLineWeights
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

            Func<DisplayItem2, bool> taken = shows;

            if (view != null)
            {
                // A line beside the view reaches into it by half its width, a few pixels.
                DisplayBox kept = view.Value.Inflate(16.0 / pixelsPerUnit);
                taken = item => !ViewerScene.IsOutside(item, kept) && (shows == null || shows(item));
            }

            var scene = new ViewerScene(
                drawing,
                ViewerScene.RgbOf(background),
                showLineWeights,
                ViewerScene.UnitFor(pixelsPerUnit),
                view,
                taken
            );

            // Where the drawing reaches further from the view than WPF's single precision holds, the view's part alone is made,
            // cut to it in double precision, as the control does at a deep zoom.
            if (view != null && IsTooFar(scene, view.Value, pixelsPerUnit))
            {
                var window = new ViewerWindow(view.Value.Inflate(16.0 / pixelsPerUnit), pixelsPerUnit);
                scene = new ViewerScene(drawing, ViewerScene.RgbOf(background), showLineWeights, window, scene, shows);
            }

            var group = new DrawingGroup();

            // The rays are drawn as far as the view, or the extents and a twentieth round them.
            DisplayBox reach = view ?? scene.Extents;

            if (view == null && !reach.IsEmpty)
            {
                double margin = 0.05 * Math.Max(reach.Width, reach.Height);
                reach = new DisplayBox(
                    reach.MinX - margin,
                    reach.MinY - margin,
                    reach.MaxX + margin,
                    reach.MaxY + margin
                );
            }

            // Drawn in finer units where the pens of the drawing's own would be too thin for WPF to dash.
            bool finer = scene.Unit != 1.0;

            using (DrawingContext context = group.Open())
            {
                if (view != null)
                {
                    // Nothing to be seen, it holds the bounds of the group to the view where the drawing does not fill it.
                    context.DrawRectangle(Brushes.Transparent, null, new Rect(0.0, 0.0, reach.Width, reach.Height));
                }

                // A scene of a window is laid out from its middle, not from the view's corner.
                double left = view == null ? 0.0 : scene.OriginX - view.Value.MinX;
                double top = view == null ? 0.0 : view.Value.MaxY - scene.OriginY;
                bool moved = left != 0.0 || top != 0.0;

                if (moved)
                {
                    context.PushTransform(new TranslateTransform(left, top));
                }

                if (finer)
                {
                    context.PushTransform(new ScaleTransform(1.0 / scene.Unit, 1.0 / scene.Unit));
                }

                // A ray beside the view reaches into it by half its width, as a line does.
                scene.Draw(context, pixelsPerUnit, view == null ? reach : view.Value.Inflate(16.0 / pixelsPerUnit));

                if (finer)
                {
                    context.Pop();
                }

                if (moved)
                {
                    context.Pop();
                }
            }

            // WPF finds the bounds of a thin line through such a scale too large, up to the scale's own factor: the group is
            // cut to the extents, a few pixels round them for the widths of its lines, or to the rays' reach where it has any.
            if (view != null || (finer && !scene.Extents.IsEmpty))
            {
                DisplayBox box =
                    view != null || drawing.Items.Any(item => item is DisplayRay2)
                        ? reach
                        : scene.Extents.Inflate(16.0 / pixelsPerUnit);
                double originX = view?.MinX ?? scene.OriginX;
                double originY = view?.MaxY ?? scene.OriginY;
                var clip = new RectangleGeometry(
                    new Rect(
                        new Point(box.MinX - originX, originY - box.MaxY),
                        new Point(box.MaxX - originX, originY - box.MinY)
                    )
                );
                clip.Freeze();
                group.ClipGeometry = clip;
            }

            group.Freeze();
            return group;
        }

        // Whether a scene laid out from the view's corner would hand WPF more pixels than single precision holds.
        private static bool IsTooFar(ViewerScene scene, DisplayBox view, double pixelsPerUnit)
        {
            DisplayBox all = scene.Extents.IsEmpty ? view : view.Union(scene.Extents);
            return Math.Max(scene.Reach, Math.Max(all.Width, all.Height)) * pixelsPerUnit > CadViewer.MostPixels;
        }
    }
}
