using System.Collections.Generic;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    public sealed partial class SkiaCanvasRenderer
    {
        // The halo AutoCAD 2021 draws round what the cursor is on: on a black background a red line 1 wide comes out
        // (243,61,61) with grey of about 81 and 36 above it and 90, 54 and 9 below (its window, SELECTIONEFFECT 1). Three
        // strokes under the item, each wider than it by so many pixels at 100 %, their shares laid one over another: 0.04,
        // 0.21 and 0.36 of white, black on a light background.
        private static readonly (float Extra, byte Alpha)[] GlowRings = { (6f, 9), (4f, 46), (2f, 49) };

        // The share of white taken into the colour of the item under the cursor: (255,0,0) comes out (255,61,61).
        private const double GlowLift = 0.24;

        // Past so many items (a large block under the cursor, a box round much of a plan) they are only lifted: the halo
        // draws each three times more (a block of 2,000 lines took 16 ms a move with it, 3 without).
        private const int GlowItemsMost = 1000;

        // The colour and the width added while a ring of the halo is drawn; no colour otherwise.
        private SKColor? _glow;
        private float _glowExtra;

        // Set while a highlight of too many items to ring is drawn: they keep the look without the glow.
        private bool _tooMany;

        private bool Glows(CanvasOptions options) => options.RolloverGlow && !_tooMany && options.IdOf == null;

        private void DrawGlow(
            SKCanvas canvas,
            CadDocument document,
            List<DisplayItem2> items,
            Affine2 m,
            double zoom,
            CanvasOptions options,
            int background,
            DashCache dashes
        )
        {
            int brightness =
                299 * ((background >> 16) & 0xFF) + 587 * ((background >> 8) & 0xFF) + 114 * (background & 0xFF);
            byte tone = brightness < 128000 ? (byte)255 : (byte)0;

            try
            {
                foreach ((float extra, byte alpha) in GlowRings)
                {
                    _glow = new SKColor(tone, tone, tone, alpha);
                    _glowExtra = extra * options.RolloverScale;

                    using (var stroke = NewStroke())
                    using (var fill = NewFill())
                    using (var dots = new Dots(new ClipRun(canvas, m, false)))
                    {
                        stroke.StrokeCap = SKStrokeCap.Round;
                        stroke.StrokeJoin = SKStrokeJoin.Round;

                        foreach (DisplayItem2 item in items)
                        {
                            // A dot has no outline to ring.
                            if (!IsDot(item, options, zoom))
                            {
                                DrawHighlighted(
                                    canvas,
                                    document,
                                    item,
                                    m,
                                    zoom,
                                    options,
                                    stroke,
                                    fill,
                                    dots,
                                    true,
                                    background,
                                    dashes
                                );
                            }
                        }

                        dots.Flush(canvas);
                    }

                    dashes.Clear();
                }
            }
            finally
            {
                _glow = null;
                _glowExtra = 0f;
            }
        }
    }
}
