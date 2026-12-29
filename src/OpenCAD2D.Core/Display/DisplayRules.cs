using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace OpenCAD2D
{
    /// <summary>
    /// The rules of how a display list is shown that do not depend on what draws it, so that the SkiaSharp renderer and the
    /// WPF viewer show the same drawing alike: colour 7, lineweights, dashes, dense hatches, gradients, pictures and the lines
    /// of a text.
    /// </summary>
    internal static class DisplayRules
    {
        /// <summary>The lines of a hatch closer than this many pixels are filled.</summary>
        public const double DenseHatchPixels = 2.0;

        /// <summary>The smallest dash or gap a plot keeps, in millimetres of the sheet: a dot of a plotter at 600 dots an inch.</summary>
        public const double PlotLeastDashMillimetres = 25.4 / 600.0;

        private const int GradientRampSamples = 17;

        private static readonly float[] GradientRampPositions = MakeRampPositions();
        private static readonly float[] CylinderRampT = MakeCylinderRamp(false);
        private static readonly float[] InvCylinderRampT = MakeCylinderRamp(true);
        private static readonly float[] RadialRampT = MakeRadialRamp(false);
        private static readonly float[] InvRadialRampT = MakeRadialRamp(true);

        private static readonly ConditionalWeakTable<DisplaySegments2, PatternSpacings> SpacingsOf =
            new ConditionalWeakTable<DisplaySegments2, PatternSpacings>();

        private static double Luminance(int rgb) =>
            (0.2126 * ((rgb >> 16) & 0xFF) + 0.7152 * ((rgb >> 8) & 0xFF) + 0.0722 * (rgb & 0xFF)) / 255.0;

        /// <summary>
        /// White drawn on a light background would vanish, as would black on a dark one: AutoCAD's colour 7 turns black on
        /// white paper and white on black. Only white and black are turned; yellow on white paper and blue on black stay as
        /// they are, as AutoCAD shows them. On a dark background both are drawn in the colour Global settings gives visible
        /// lines, white by default.
        /// </summary>
        public static int Visible(int rgb, int background, int onDark = 0xFFFFFF)
        {
            if (Luminance(background) > 0.6 && Luminance(rgb) >= 0.98)
            {
                return 0x000000;
            }

            if (
                Luminance(background) < 0.4
                && (Luminance(rgb) <= 0.02 || (Luminance(rgb) >= 0.98 && onDark != 0xFFFFFF))
            )
            {
                return onDark;
            }

            return rgb;
        }

        /// <summary>The width, in pixels, of a line of a line weight in millimetres with line weights shown: 96 pixels to the inch times <paramref name="scale"/>, a pixel at the least.</summary>
        public static double LineweightPixels(double lineWeight, double scale) =>
            Math.Max(1.0, lineWeight * 96.0 / 25.4 * scale);

        /// <summary>
        /// The dashes of a pattern in units of the canvas, on and off in turn, none under half a pixel (a dot) or a gap under
        /// one; null for a line drawn solid: a pattern under 3 pixels long, or one that is not finite.
        /// </summary>
        /// <param name="dashes">The pattern in drawing units.</param>
        /// <param name="zoom">The units of the canvas to one drawing unit.</param>
        /// <param name="total">The sum of the lengths in pixels; nought for a solid line.</param>
        /// <param name="perMillimetre">The units of the canvas a millimetre of the sheet is, for a plot; nought for the screen.</param>
        public static float[] DashIntervals(double[] dashes, double zoom, out double total, double perMillimetre = 0.0)
        {
            total = 0.0;

            if (!IsFinite(zoom) || !(zoom > 0.0))
            {
                return null;
            }

            bool plot = IsFinite(perMillimetre) && perMillimetre > 0.0;
            double leastDash = plot ? PlotLeastDashMillimetres * perMillimetre : 0.5;
            double leastGap = plot ? PlotLeastDashMillimetres * perMillimetre : 1.0;
            var intervals = new float[dashes.Length % 2 == 0 ? dashes.Length : dashes.Length * 2];
            double plotted = 0.0;

            for (int i = 0; i < intervals.Length; i++)
            {
                double length = dashes[i % dashes.Length] * zoom;

                if (!IsFinite(length))
                {
                    total = 0.0;
                    return null;
                }

                float interval = (float)Math.Max(length, i % 2 == 0 ? leastDash : leastGap);

                if (float.IsNaN(interval) || float.IsInfinity(interval))
                {
                    total = 0.0;
                    return null;
                }

                intervals[i] = interval;
                total += interval;
                plotted += length;
            }

            if (!IsFinite(total) || (plot ? plotted < 2.0 * leastDash : total < 3.0))
            {
                total = 0.0;
                return null;
            }

            return intervals;
        }

        /// <summary>
        /// Whether the lines of a hatch's pattern come closer than 2 pixels in every direction they run at a zoom, so that the
        /// hatch's loops are filled instead, and the share of the area the pattern would leave bare with lines of a width in
        /// pixels: lines 1 pixel wide 1.6 apart one way leave 0.375.
        /// </summary>
        public static bool IsDenseHatch(DisplaySegments2 segments, double zoom, double width, out double bare) =>
            IsDenseHatch(segments, zoom, width, false, out bare);

        /// <summary>
        /// As <see cref="IsDenseHatch(DisplaySegments2, double, double, out double)"/>, with <paramref name="pixelDots"/> a dot
        /// covering the one pixel the screen draws it as.
        /// </summary>
        internal static bool IsDenseHatch(
            DisplaySegments2 segments,
            double zoom,
            double width,
            bool pixelDots,
            out double bare
        )
        {
            bare = 1.0;

            if (segments.Rings.Count == 0)
            {
                return false;
            }

            PatternSpacings pattern = Spacings(segments);
            double widest = 0.0;

            foreach (double spacing in pattern.Values)
            {
                double pixels = spacing * zoom;
                widest = Math.Max(widest, pixels);
                double share = pattern.IsDotsOnly
                    ? Math.Min(
                        1.0,
                        (
                            pixelDots ? 1.0
                            : width <= 1.0 ? 3.0 * width
                            : (1.0 + width) * (1.0 + width)
                        ) / (pixels * pixels)
                    )
                    : Math.Min(1.0, width / pixels);
                bare *= 1.0 - share;
            }

            return widest > 0.0 && widest < DenseHatchPixels;
        }

        /// <summary>
        /// The frame a gradient is laid in: its direction, the direction across it, the spans of a box along both and the
        /// middle of the box, the origin the gradient's paint is measured from.
        /// </summary>
        public static void GradientFrame(
            DisplayGradient2 gradient,
            double minX,
            double minY,
            double maxX,
            double maxY,
            out double cos,
            out double sin,
            out double vx,
            out double vy,
            out double spanU,
            out double spanV,
            out double originX,
            out double originY
        )
        {
            cos = Math.Cos(gradient.Angle);
            sin = Math.Sin(gradient.Angle);
            vx = gradient.IsReflected ? sin : -sin;
            vy = gradient.IsReflected ? -cos : cos;

            double minU = double.PositiveInfinity,
                maxU = double.NegativeInfinity,
                minV = double.PositiveInfinity,
                maxV = double.NegativeInfinity;
            double[] cx4 = { minX, maxX, maxX, minX };
            double[] cy4 = { minY, minY, maxY, maxY };

            for (int i = 0; i < 4; i++)
            {
                double pu = cx4[i] * cos + cy4[i] * sin;
                double pv = cx4[i] * vx + cy4[i] * vy;

                if (pu < minU)
                {
                    minU = pu;
                }

                if (pu > maxU)
                {
                    maxU = pu;
                }

                if (pv < minV)
                {
                    minV = pv;
                }

                if (pv > maxV)
                {
                    maxV = pv;
                }
            }

            spanU = maxU - minU;
            spanV = maxV - minV;
            double midU = 0.5 * (minU + maxU);
            double midV = 0.5 * (minV + maxV);
            originX = midU * cos + midV * vx;
            originY = midU * sin + midV * vy;
        }

        /// <summary>
        /// The colours of a gradient and where they lie, from the origin of <see cref="GradientFrame"/>: a ramp along a line,
        /// or one out from the middle of an ellipse.
        /// </summary>
        public static GradientRamp RampOf(
            DisplayGradient2 gradient,
            double cos,
            double sin,
            double vx,
            double vy,
            double spanU,
            double spanV
        )
        {
            double shift = Math.Max(-1.0, Math.Min(1.0, gradient.Shift));
            var ramp = new GradientRamp();

            switch (gradient.Kind)
            {
                case DisplayGradientKind.Linear:
                case DisplayGradientKind.Cylinder:
                case DisplayGradientKind.InvCylinder:
                {
                    double halfU = 0.5 * spanU;
                    ramp.X0 = -halfU * cos;
                    ramp.Y0 = -halfU * sin;
                    ramp.X1 = halfU * cos;
                    ramp.Y1 = halfU * sin;

                    if (gradient.Kind == DisplayGradientKind.Linear && Math.Abs(shift) < 1E-6)
                    {
                        int count = gradient.StopPositions.Count;
                        ramp.Colors = new int[count];
                        ramp.Positions = new float[count];

                        for (int i = 0; i < count; i++)
                        {
                            ramp.Colors[i] = gradient.StopColors[i];
                            ramp.Positions[i] = gradient.StopPositions[i];
                        }

                        return ramp;
                    }

                    ramp.Colors = new int[GradientRampSamples];
                    ramp.Positions = GradientRampPositions;

                    if (gradient.Kind == DisplayGradientKind.Linear)
                    {
                        float midPos = (float)Math.Max(0.05, Math.Min(0.95, 0.5 - 0.2 * shift));

                        for (int i = 0; i < GradientRampSamples; i++)
                        {
                            float x = GradientRampPositions[i];
                            float t = x <= midPos ? 0.5f * x / midPos : 0.5f + 0.5f * (x - midPos) / (1f - midPos);
                            ramp.Colors[i] = gradient.EvaluateRgb(t);
                        }

                        return ramp;
                    }

                    bool inv = gradient.Kind == DisplayGradientKind.InvCylinder;

                    if (Math.Abs(shift) < 1E-6)
                    {
                        float[] ramped = inv ? InvCylinderRampT : CylinderRampT;

                        for (int i = 0; i < GradientRampSamples; i++)
                        {
                            ramp.Colors[i] = gradient.EvaluateRgb(ramped[i]);
                        }
                    }
                    else
                    {
                        double peak = Math.Max(0.05, Math.Min(0.95, 0.5 - 0.2 * shift));

                        for (int i = 0; i < GradientRampSamples; i++)
                        {
                            double x = GradientRampPositions[i];
                            double warped = x <= peak ? 0.5 * x / peak : 0.5 + 0.5 * (x - peak) / (1.0 - peak);
                            float v = (float)Math.Sin(Math.PI * warped);
                            float t = inv ? 1f - v : v;
                            ramp.Colors[i] = gradient.EvaluateRgb(t);
                        }
                    }

                    return ramp;
                }
                default:
                {
                    bool inv =
                        gradient.Kind == DisplayGradientKind.InvSpherical
                        || gradient.Kind == DisplayGradientKind.InvHemispherical
                        || gradient.Kind == DisplayGradientKind.InvCurved;
                    float[] ramped = inv ? InvRadialRampT : RadialRampT;
                    ramp.IsRadial = true;
                    ramp.Colors = new int[GradientRampSamples];
                    ramp.Positions = GradientRampPositions;

                    for (int i = 0; i < GradientRampSamples; i++)
                    {
                        ramp.Colors[i] = gradient.EvaluateRgb(ramped[i]);
                    }

                    double rMax = Math.Max(spanU, spanV) * 0.5;
                    double gx,
                        gy,
                        ru,
                        rv;

                    if (
                        gradient.Kind == DisplayGradientKind.Spherical
                        || gradient.Kind == DisplayGradientKind.InvSpherical
                    )
                    {
                        ru = Math.Max(rMax, 1E-6);
                        rv = ru;
                        gx = (-0.5 * shift * rMax) * cos + (0.5 * shift * rMax) * vx;
                        gy = (-0.5 * shift * rMax) * sin + (0.5 * shift * rMax) * vy;
                    }
                    else if (
                        gradient.Kind == DisplayGradientKind.Hemispherical
                        || gradient.Kind == DisplayGradientKind.InvHemispherical
                    )
                    {
                        ru = Math.Max(2.0 * rMax, 1E-6);
                        rv = ru;
                        gx = (-0.5 * shift * rMax) * cos - rMax * vx;
                        gy = (-0.5 * shift * rMax) * sin - rMax * vy;
                    }
                    else
                    {
                        ru = Math.Max(1.5 * spanU, 1E-6);
                        rv = Math.Max(spanV, 1E-6);
                        gx = (-0.25 * shift * spanU) * cos - (0.5 * spanV) * vx;
                        gy = (-0.25 * shift * spanU) * sin - (0.5 * spanV) * vy;
                    }

                    // The unit circle round the origin laid on the ellipse: x = M11 u + M12 v + Dx, y = M21 u + M22 v + Dy.
                    ramp.M11 = ru * cos;
                    ramp.M12 = rv * vx;
                    ramp.Dx = gx;
                    ramp.M21 = ru * sin;
                    ramp.M22 = rv * vy;
                    ramp.Dy = gy;
                    return ramp;
                }
            }
        }

        /// <summary>
        /// The brightness, contrast and fade of an image as AutoCAD shows them: a channel from 0 to 1 becomes
        /// keep * (factor * channel + shift) + fade * the background's.
        /// </summary>
        public static void PictureTone(
            DisplayImage2 picture,
            out float factor,
            out float shift,
            out float keep,
            out float fade
        )
        {
            factor = picture.Contrast / 50f;
            shift = 0.5f - 0.5f * factor + (picture.Brightness - 50) / 100f;
            fade = Math.Max(0, Math.Min(100, picture.Fade)) / 100f;
            keep = 1f - fade;
        }

        /// <summary>
        /// How far down the first line of a text's baseline is moved for its vertical alignment, 0 the baseline to 3 the top,
        /// from the top of the first line's capitals and the bottom of the last line.
        /// </summary>
        public static double LineShift(int vertical, double top, double bottom) =>
            vertical == 0 ? 0.0
            : vertical == 1 ? -bottom
            : vertical == 2 ? -(top + bottom) / 2.0
            : -top;

        /// <summary>The four corners, as X and Y in turn, of the box that holds a text's lines, turned with it.</summary>
        public static double[] TextCorners(DisplayText2 text)
        {
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);

            if (text.Parts != null)
            {
                double ox = text.X;
                double oy = text.Y;
                double minU = double.MaxValue,
                    minV = double.MaxValue,
                    maxU = double.MinValue,
                    maxV = double.MinValue;
                bool any = false;

                void Project(double wx, double wy)
                {
                    double dx = wx - ox;
                    double dy = wy - oy;
                    double u = dx * cos + dy * sin;
                    double v = -dx * sin + dy * cos;

                    if (u < minU)
                    {
                        minU = u;
                    }

                    if (u > maxU)
                    {
                        maxU = u;
                    }

                    if (v < minV)
                    {
                        minV = v;
                    }

                    if (v > maxV)
                    {
                        maxV = v;
                    }

                    any = true;
                }

                void ProjectPoints(IReadOnlyList<double> pts)
                {
                    for (int i = 0; i + 1 < pts.Count; i += 2)
                    {
                        Project(pts[i], pts[i + 1]);
                    }
                }

                foreach (DisplayItem2 part in text.Parts)
                {
                    if (part is DisplayText2 run)
                    {
                        ProjectPoints(TextCorners(run));
                    }
                    else if (part is DisplayPolyline2 chain)
                    {
                        ProjectPoints(chain.Xy);
                    }
                    else if (part is DisplayFill2 area)
                    {
                        foreach (double[] ring in area.Rings)
                        {
                            ProjectPoints(ring);
                        }
                    }
                    else if (!part.Bounds.IsEmpty)
                    {
                        ProjectPoints(BoxRing(part.Bounds));
                    }
                }

                if (!any)
                {
                    return BoxRing(text.Bounds);
                }

                return new[]
                {
                    ox + minU * cos - minV * sin,
                    oy + minU * sin + minV * cos,
                    ox + maxU * cos - minV * sin,
                    oy + maxU * sin + minV * cos,
                    ox + maxU * cos - maxV * sin,
                    oy + maxU * sin + maxV * cos,
                    ox + minU * cos - maxV * sin,
                    oy + minU * sin + maxV * cos,
                };
            }

            text.GetFrame(out double x0, out double y0, out double x1, out double y1);
            return new[]
            {
                text.X + x0 * cos - y0 * sin,
                text.Y + x0 * sin + y0 * cos,
                text.X + x1 * cos - y0 * sin,
                text.Y + x1 * sin + y0 * cos,
                text.X + x1 * cos - y1 * sin,
                text.Y + x1 * sin + y1 * cos,
                text.X + x0 * cos - y1 * sin,
                text.Y + x0 * sin + y1 * cos,
            };
        }

        /// <summary>The corners of a box, as X and Y in turn.</summary>
        public static double[] BoxRing(DisplayBox box) =>
            new[] { box.MinX, box.MinY, box.MaxX, box.MinY, box.MaxX, box.MaxY, box.MinX, box.MaxY };

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        /// <summary>The lengths of a pattern's segments by the degree they run at, and the count of its dots.</summary>
        internal sealed class PatternTally
        {
            // The way of the last segment whose degree was worked out, and that degree: the dashes of a pattern's line run one
            // way, and the arctangent of each would be a third of the walk.
            private double _lastX;
            private double _lastY;
            private int _last;

            internal double[] Lengths { get; } = new double[180];

            internal double Total { get; private set; }

            internal int Dots { get; private set; }

            /// <summary>Tallies one segment; true, so that a walk goes on.</summary>
            internal bool Add(double x0, double y0, double x1, double y1)
            {
                double dx = x1 - x0;
                double dy = y1 - y0;

                // A dot is a dash of length 0 whose two ends are the same point placed identically, so exact zero holds.
                if (dx == 0.0 && dy == 0.0)
                {
                    Dots++;
                    return true;
                }

                double length = Math.Sqrt(dx * dx + dy * dy);
                int degree = _last;

                // Within 1E-10 radians of the last one, which stood 1E-6 degrees or more from where the rounding turns: the
                // same degree.
                double ahead = dx * _lastX + dy * _lastY;

                if (!(ahead > 0.0 && Math.Abs(dx * _lastY - dy * _lastX) <= 1E-10 * ahead))
                {
                    double angle = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                    double rounded = Math.Round(angle);
                    degree = ((int)rounded % 180 + 180) % 180;
                    bool steady = Math.Abs(angle - rounded) < 0.5 - 1E-6;
                    _lastX = steady ? dx : 0.0;
                    _lastY = steady ? dy : 0.0;
                    _last = degree;
                }

                Lengths[degree] += length;
                Total += length;
                return true;
            }
        }

        /// <summary>
        /// The mean distance between the lines of a hatch's pattern in each direction they run, to the nearest degree, that
        /// holds a twentieth of their length at least: the area of the loops over the length of the lines that way, worked out
        /// once per hatch. A grid of lines 3 apart both ways over a square 300 by 300 gives 3 and 3; a dash of a tenth of the
        /// length gives a direction of its own, as far apart as its dashes are thin. Where no direction qualifies and the
        /// pattern holds zero-length dots (such as DOTS or AR-SAND), returns the mean dot spacing <c>sqrt(area / dots)</c>
        /// marked as dots-only; patterns that mix dots and dashes keep their dash directions.
        /// </summary>
        private static PatternSpacings Spacings(DisplaySegments2 segments)
        {
            return SpacingsOf.GetValue(segments, s =>
            {
                // A large hatch tallied its lines as the walk for its box passed them.
                PatternTally tally = s.Tally;

                if (tally == null)
                {
                    tally = new PatternTally();
                    s.Walk(tally.Add);
                }

                double[] lengths = tally.Lengths;
                double total = tally.Total;
                int dots = tally.Dots;

                double area = RingsArea(s.Rings);
                var spacings = new List<double>();

                for (int degree = 0; degree < 180; degree++)
                {
                    if (lengths[degree] > 0.0 && lengths[degree] >= total / 20.0)
                    {
                        spacings.Add(area / lengths[degree]);
                    }
                }

                if (spacings.Count == 0 && dots > 0 && area > 0.0)
                {
                    return new PatternSpacings(new[] { Math.Sqrt(area / dots) }, true);
                }

                return spacings.Count == 0 ? PatternSpacings.Empty : new PatternSpacings(spacings.ToArray(), false);
            });
        }

        /// <summary>
        /// The area rings fill even-odd: a ring inside an odd number of others is a hole. A square 100 by 100 with a column
        /// 10 by 10 inside it fills 9 900.
        /// </summary>
        private static double RingsArea(IReadOnlyList<double[]> rings)
        {
            int count = rings.Count;

            if (count == 0)
            {
                return 0.0;
            }

            double[] bounds = null;

            if (count > 1)
            {
                bounds = new double[4 * count];

                for (int i = 0; i < count; i++)
                {
                    double[] ring = rings[i];
                    int n = ring.Length / 2;

                    if (n < 3)
                    {
                        bounds[4 * i] = double.PositiveInfinity;
                        bounds[4 * i + 1] = double.PositiveInfinity;
                        bounds[4 * i + 2] = double.NegativeInfinity;
                        bounds[4 * i + 3] = double.NegativeInfinity;
                        continue;
                    }

                    double minX = ring[0];
                    double maxX = ring[0];
                    double minY = ring[1];
                    double maxY = ring[1];

                    for (int k = 1; k < n; k++)
                    {
                        double x = ring[2 * k];
                        double y = ring[2 * k + 1];

                        if (x < minX)
                        {
                            minX = x;
                        }
                        else if (x > maxX)
                        {
                            maxX = x;
                        }

                        if (y < minY)
                        {
                            minY = y;
                        }
                        else if (y > maxY)
                        {
                            maxY = y;
                        }
                    }

                    bounds[4 * i] = minX;
                    bounds[4 * i + 1] = minY;
                    bounds[4 * i + 2] = maxX;
                    bounds[4 * i + 3] = maxY;
                }
            }

            double area = 0.0;

            for (int i = 0; i < count; i++)
            {
                double[] ring = rings[i];
                int n = ring.Length / 2;

                if (n < 3)
                {
                    continue;
                }

                double twice = 0.0;

                for (int k = 0; k < n; k++)
                {
                    int next = (k + 1) % n;
                    twice += ring[2 * k] * ring[2 * next + 1] - ring[2 * next] * ring[2 * k + 1];
                }

                int depth = 0;

                if (count > 1)
                {
                    double px = ring[0];
                    double py = ring[1];

                    for (int j = 0; j < count; j++)
                    {
                        if (j == i)
                        {
                            continue;
                        }

                        int b = 4 * j;

                        if (px < bounds[b] || px > bounds[b + 2] || py < bounds[b + 1] || py > bounds[b + 3])
                        {
                            continue;
                        }

                        if (DisplayItem2.PointInRing(rings[j], px, py))
                        {
                            depth++;
                        }
                    }
                }

                area += (depth % 2 == 0 ? 0.5 : -0.5) * Math.Abs(twice);
            }

            return Math.Max(area, 0.0);
        }

        private static float[] MakeRampPositions()
        {
            var pos = new float[GradientRampSamples];

            for (int i = 0; i < GradientRampSamples; i++)
            {
                pos[i] = i / (float)(GradientRampSamples - 1);
            }

            return pos;
        }

        private static float[] MakeCylinderRamp(bool inverted)
        {
            var t = new float[GradientRampSamples];

            for (int i = 0; i < GradientRampSamples; i++)
            {
                double x = i / (double)(GradientRampSamples - 1);
                float v = (float)Math.Sin(Math.PI * x);
                t[i] = inverted ? 1f - v : v;
            }

            return t;
        }

        private static float[] MakeRadialRamp(bool inverted)
        {
            var t = new float[GradientRampSamples];

            for (int i = 0; i < GradientRampSamples; i++)
            {
                double r = i / (double)(GradientRampSamples - 1);
                float v = (float)Math.Cos(0.5 * Math.PI * r);
                t[i] = inverted ? 1f - v : v;
            }

            return t;
        }

        /// <summary>
        /// The cached spacings of a hatch's pattern: per-direction line spacings, or the single mean dot spacing for a
        /// pattern of dots alone (<see cref="IsDotsOnly"/> true).
        /// </summary>
        private sealed class PatternSpacings
        {
            public static readonly PatternSpacings Empty = new PatternSpacings(Array.Empty<double>(), false);

            public PatternSpacings(double[] values, bool isDotsOnly)
            {
                Values = values;
                IsDotsOnly = isDotsOnly;
            }

            public double[] Values { get; }

            public bool IsDotsOnly { get; }
        }
    }

    /// <summary>The colours of a gradient and where they lie (<see cref="DisplayRules.RampOf"/>).</summary>
    internal sealed class GradientRamp
    {
        public bool IsRadial;
        public int[] Colors;
        public float[] Positions;
        public double X0;
        public double Y0;
        public double X1;
        public double Y1;
        public double M11;
        public double M12;
        public double M21;
        public double M22;
        public double Dx;
        public double Dy;
    }
}
