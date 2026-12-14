using System;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// How the pattern of one item is drawn in a layout viewport: the dashes to draw, what they are multiplied by, where along the
    /// pattern the item starts and how much of each end is drawn on. The lengths are in model units, as the display list keeps
    /// them; a viewport that draws a pattern as the list laid it out gives the list's own.
    /// </summary>
    internal readonly struct ViewportDashLayout
    {
        public ViewportDashLayout(
            double[] dashes,
            double scale,
            double phase,
            double extendStart,
            double extendEnd,
            bool shared
        )
        {
            Dashes = dashes;
            Scale = scale;
            Phase = phase;
            ExtendStart = extendStart;
            ExtendEnd = extendEnd;
            Shared = shared;
        }

        /// <summary>The dashes, on and off in turn, in model units; null where the item is drawn continuous.</summary>
        public double[] Dashes { get; }

        /// <summary>What the dashes are multiplied by (and the phase) to be as long in model units as the viewport draws them: its factor and the squeeze of a closed curve.</summary>
        public double Scale { get; }

        /// <summary>How far along the dashes, in their own units, the item starts.</summary>
        public double Phase { get; }

        /// <summary>The length at the start of the item that is drawn on, in model units; nought for none.</summary>
        public double ExtendStart { get; }

        /// <summary>The length at the end of the item that is drawn on, in model units; nought for none.</summary>
        public double ExtendEnd { get; }

        /// <summary>Whether the layout is the one the display list's style carries, which items of a style share, and not one made for this item.</summary>
        public bool Shared { get; }
    }

    /// <summary>
    /// The patterns of model space as a layout viewport draws them. AutoCAD 2021 lays a pattern out along each line and curve at the
    /// length it has in the viewport (with PSLTSCALE on, the dashes of a linetype are as long on the sheet whatever the viewport's
    /// scale), so a line that fills 4 patterns of the display list may fill 9 there and start its first dash elsewhere. The canvas, the
    /// PDF writer and the picture of the vector writers all take the layout from here.
    /// </summary>
    internal static class ViewportDashes
    {
        private static readonly Tolerance s_dashTolerance = Tolerance.Default;

        /// <summary>What the patterns of model space are multiplied by in a viewport: 1 / its scale with PSLTSCALE 1, less the factor MSLTSCALE baked into the list.</summary>
        public static double FactorOf(DisplayViewport2 viewport)
        {
            double modelMsLtScale = viewport.Model.ModelSpaceLinetypeScale;
            double baseFactor = viewport.PaperSpaceLinetypeScale ? (1.0 / viewport.Scale) : 1.0;
            return modelMsLtScale > 0.0 ? (baseFactor / modelMsLtScale) : baseFactor;
        }

        /// <summary>Whether a viewport of this factor draws the patterns as the display list laid them out: it does not scale them.</summary>
        public static bool IsLaidOut(double factor) => Math.Abs(factor - 1.0) <= 1E-9;

        /// <summary>
        /// The pattern of an item as a viewport whose factor is <paramref name="factor"/> draws it. In a viewport that does not scale
        /// the pattern (a factor of 1), or for an item with no pattern of its own to lay out again, it is the style's; otherwise the
        /// pattern is laid out again along the item at the length it has there, an item with no stretch to lay it along starting it at
        /// its start.
        /// </summary>
        /// <param name="item">The item.</param>
        /// <param name="style">The style of the item; not null.</param>
        /// <param name="factor">The factor of the viewport, <see cref="FactorOf"/>.</param>
        public static ViewportDashLayout Of(DisplayItem2 item, DisplayStyle style, double factor)
        {
            if (style.ViewportDashes == null || IsLaidOut(factor))
            {
                return new ViewportDashLayout(
                    style.Dashes,
                    factor,
                    style.DashPhase,
                    style.DashExtendStart,
                    style.DashExtendEnd,
                    true
                );
            }

            double[] dashes = style.ViewportDashes;
            DashSpan span = style.Span;

            if (
                span == null
                || !(item is DisplayPolyline2 || item is DisplayArc2)
                || !(factor > 0.0)
                || double.IsInfinity(factor)
            )
            {
                return new ViewportDashLayout(dashes, factor, 0.0, 0.0, 0.0, false);
            }

            double length = DashPlacement.LengthOf(item);
            double total = double.IsNaN(span.Total) ? length : span.Total;
            double origin = double.IsNaN(span.Origin) ? DashPlacement.FirstSegmentOf(item, -1) : span.Origin;
            DashItemLayout layout = DashPlacement.Item(
                dashes,
                span.Closed,
                total,
                span.Along,
                origin,
                length,
                factor,
                s_dashTolerance
            );

            if (layout.Continuous)
            {
                return new ViewportDashLayout(null, factor, 0.0, 0.0, 0.0, false);
            }

            // The dashes stay the display list's own and the scale takes the factor and the squeeze of a closed curve, so that the phase
            // is in their units: nought to a pattern's length and kept to 1/4096 of it.
            double scale = factor * layout.Scale;
            double period = DashPlacement.PeriodOf(dashes) * scale;
            return new ViewportDashLayout(
                dashes,
                scale,
                DashPlacement.Settle(layout.Phase, period) / scale,
                layout.ExtendStart,
                layout.ExtendEnd,
                false
            );
        }

        /// <summary>The words of the complex linetypes of a viewport's model space set for its factor, made once for each factor (null for none).</summary>
        /// <param name="document">The document, which the text styles are read from.</param>
        /// <param name="viewport">The viewport.</param>
        /// <param name="factor">The factor of the viewport.</param>
        /// <param name="isPlot">Whether the words are drawn for a plot.</param>
        /// <param name="resolveAlpha">Whether the transparency of the items is resolved, as a plot with transparency does.</param>
        public static DisplayList2 LinetypeTextsOf(
            CadDocument document,
            DisplayViewport2 viewport,
            double factor,
            bool isPlot,
            bool resolveAlpha
        ) =>
            viewport.Model.LinetypeTextsAt(factor, () =>
                DisplayBuilder.LinetypeTextsOf(viewport.Model, factor, document, isPlot, resolveAlpha)
            );
    }
}
