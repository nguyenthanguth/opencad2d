using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>DIMJOGLINE: a jog in the line of a linear dimension, as a measurement not drawn to scale is marked.</summary>
    /// <remarks>
    /// AutoCAD keeps the jog in the dimension's extended data, as the AutoCAD .NET Developer's Guide sets it out ("Dimension
    /// joglines"): the application ACAD_DSTYLE_DIMJAG_POSITION, then 1070 387, 1070 3, 1070 389 and the point of the jog as a
    /// 1010. Its height is the style's jog height factor (ACAD_DSTYLE_DIMJAG, 1070 388 then a 1040, 1.5 where none is
    /// given), times the height of the words: 3.75 for words 2.5 high.
    /// </remarks>
    internal static partial class CadCommands
    {
        private const string JogApplication = "ACAD_DSTYLE_DIMJAG_POSITION";

        /// <summary>
        /// DIMJOGLINE: a linear or aligned dimension selected, then the point of the jog on its line, or Enter for halfway
        /// between its first extension line and its words; Remove takes the jog of a dimension out. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> DimJogLine(CadCommandContext c)
        {
            bool remove = false;
            DxfDimension dimension;

            while (true)
            {
                yield return remove
                    ? CadPrompt.ForEntity(CadTexts.Get("cmd.dimension-jog.select-jog-to-remove"))
                    : CadPrompt.ForEntity(
                        CadTexts.Get("cmd.dimension-jog.select-dimension-to-add-jog"),
                        new[] { "Remove" }
                    );

                if (!remove && c.Input.Is("Remove"))
                {
                    remove = true;
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfDimension picked = c.Document.FindEntity(c.Input.Handles[0]) as DxfDimension;

                if (!(picked is DxfRotatedDimension) && !(picked is DxfAlignedDimension))
                {
                    c.Write(CadTexts.Get("cmd.dimension-jog.object-selected-is-not-a-linear"));
                    continue;
                }

                if (remove && JogOf(picked) == null)
                {
                    continue;
                }

                dimension = picked;
                break;
            }

            List<DxfDimension> only = Changeable(c, new[] { dimension.Handle }, "Jog", d => true);

            if (only.Count == 0)
            {
                yield break;
            }

            if (remove)
            {
                TryReadJog(dimension, out int oldFlags, out GeoPoint2 saved);
                int hiddenFlags = oldFlags & ~1;
                ChangeDimensions(c, only, "Jog", "Remove", d => d.XData = JogXData(hiddenFlags, saved, d.Elevation));
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-jog.specify-jog-location-or-press-enter"));
            GeoPoint2 at;
            int flags;

            if (c.Input.IsPoint)
            {
                at = c.Input.Point;
                flags = 3;
            }
            else if (c.Input.IsNone)
            {
                if (TryReadJog(dimension, out int priorFlags, out GeoPoint2 saved) && (priorFlags & 2) != 0)
                {
                    at = saved;
                    flags = priorFlags | 1;
                }
                else
                {
                    at = DefaultJog(dimension);
                    flags = 1;
                }
            }
            else
            {
                yield break;
            }

            LinearPoints(dimension, out GeoPoint2 q1, out GeoPoint2 q2);
            double span = (q2 - q1).Length;

            // Two points on the same spot give no direction, and a NaN would be written into the jog's extended data.
            GeoVector2 along = span > 0.0 ? (q2 - q1) / span : new GeoVector2(1.0, 0.0);
            GeoPoint2 on = Foot(at, q1, along, 0.0);
            ChangeDimensions(c, only, "Jog", Values(on.X, on.Y), d => d.XData = JogXData(flags, on, d.Elevation));
        }

        /// <summary>Builds the <c>ACAD_DSTYLE_DIMJAG_POSITION</c> XDATA sequence for a jog's flags and position.</summary>
        private static DxfTypedValue[] JogXData(int flags, GeoPoint2 point, double elevation) =>
            new[]
            {
                new DxfTypedValue(1001, JogApplication),
                new DxfTypedValue(1070, "387"),
                new DxfTypedValue(1070, flags.ToString(CultureInfo.InvariantCulture)),
                new DxfTypedValue(1070, "389"),
                new DxfTypedValue(1010, point.X.ToString("R", CultureInfo.InvariantCulture)),
                new DxfTypedValue(1020, point.Y.ToString("R", CultureInfo.InvariantCulture)),
                new DxfTypedValue(1030, elevation.ToString("R", CultureInfo.InvariantCulture)),
            };

        /// <summary>Where a linear dimension's extension lines meet its line: its first, and its second.</summary>
        private static void LinearPoints(DxfDimension dimension, out GeoPoint2 q1, out GeoPoint2 q2)
        {
            GeoPoint2 p1;
            GeoPoint2 p2;
            GeoPoint2 onLine;

            if (dimension is DxfRotatedDimension rotated)
            {
                p1 = P2(rotated.XLine1Point);
                p2 = P2(rotated.XLine2Point);
                onLine = P2(rotated.DimLinePoint);
            }
            else
            {
                var aligned = (DxfAlignedDimension)dimension;
                p1 = P2(aligned.XLine1Point);
                p2 = P2(aligned.XLine2Point);
                onLine = P2(aligned.DimLinePoint);
            }

            double angle = LineAngleOf(dimension);
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            double oblique = ObliqueOf(dimension);
            q1 = Foot(p1, onLine, along, oblique);
            q2 = Foot(p2, onLine, along, oblique);
        }

        /// <summary>
        /// Where AutoCAD puts a jog when Enter is pressed. With the words on the line (DIMTAD 0): halfway between the back of
        /// the first arrowhead and the gap about the words, or between the gap and the second arrowhead where the first stretch
        /// has no room; halfway along where the words stand off it. With the words over the line: halfway between the first
        /// arrowhead and the middle of the line, wherever they were put, or between the middle and the second arrowhead for
        /// words past the first end. On a line 105.43 long with "105.43" on it that is 24.76 from the first extension line.
        /// </summary>
        private static GeoPoint2 DefaultJog(DxfDimension dimension)
        {
            LinearPoints(dimension, out GeoPoint2 q1, out GeoPoint2 q2);
            double length = (q2 - q1).Length;

            if (!(length > 0.0))
            {
                return q1;
            }

            GeoVector2 along = (q2 - q1) / length;
            DxfBlockTableRecord block = dimension.DimBlock;
            List<DxfEntity> picture = block?.ToList() ?? new List<DxfEntity>();
            DxfMText words = picture.OfType<DxfMText>().FirstOrDefault();

            if (words == null)
            {
                return q1 + along * (length / 2.0);
            }

            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            double height = WordsHeight(data, data.Dimtxt, scale);
            GeoPoint2 middle = P2(dimension.PicturePlacing(block).Transform(words.Location));
            double t = (middle - q1).X * along.X + (middle - q1).Y * along.Y;
            double arrow = ArrowSize(data, scale);
            double first = Room(data, 0, arrow);
            double second = Room(data, 1, arrow);

            if (data.Dimtad != 0)
            {
                double other = t < 0.0 ? length - second : first;
                return q1 + along * ((other + length / 2.0) / 2.0);
            }

            double half = WordsWidth(data, words.Contents, height, out _) / 2.0 + Math.Abs(data.Dimgap) * scale;

            if (t <= 0.0 || t >= length)
            {
                return q1 + along * ((first + length - second) / 2.0);
            }

            double before = (first + t - half) / 2.0;
            // The jog is 1.5 times as high as the words.
            bool room = before >= first + JogHeight(dimension, data, data.Dimtxt) / 2.0 - NearZero;
            return q1 + along * (room ? before : (t + half + length - second) / 2.0);
        }

        /// <summary>The point of a dimension's active jog, from its extended data (ACAD_DSTYLE_DIMJAG_POSITION); null where it has none or its jog is hidden (bit 0 clear).</summary>
        private static GeoPoint2? JogOf(DxfDimension dimension) =>
            TryReadJog(dimension, out int flags, out GeoPoint2 point) && (flags & 1) != 0 ? (GeoPoint2?)point : null;

        /// <summary>Reads the flags (code 387) and position (code 389 / 1010) stored under <c>ACAD_DSTYLE_DIMJAG_POSITION</c>.</summary>
        private static bool TryReadJog(DxfDimension dimension, out int flags, out GeoPoint2 point)
        {
            flags = 0;
            point = default;
            IReadOnlyList<DxfTypedValue> stored;

            try
            {
                stored = dimension.GetXDataForApplication(JogApplication);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
            {
                return false;
            }

            bool hasFlags = false;

            for (int i = 0; stored != null && i + 1 < stored.Count; i++)
            {
                string code = (stored[i].Value ?? string.Empty).Trim();

                if (
                    stored[i].TypeCode == 1070
                    && code == "387"
                    && stored[i + 1].TypeCode == 1070
                    && int.TryParse(
                        (stored[i + 1].Value ?? string.Empty).Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int parsedFlags
                    )
                )
                {
                    flags = parsedFlags;
                    hasFlags = true;
                }

                if (
                    hasFlags
                    && stored[i].TypeCode == 1070
                    && code == "389"
                    && i + 3 < stored.Count
                    && stored[i + 1].TypeCode == 1010
                    && stored[i + 2].TypeCode == 1020
                    && double.TryParse(
                        stored[i + 1].Value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double x
                    )
                    && double.TryParse(
                        stored[i + 2].Value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double y
                    )
                    && IsFiniteNumber(x)
                    && IsFiniteNumber(y)
                )
                {
                    point = new GeoPoint2(x, y);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// How high a dimension's jog is drawn: the jog height factor (ACAD_DSTYLE_DIMJAG, 1070 388, of the dimension's
        /// overrides, else of its style; 1.5 where neither gives one) times the height of its words.
        /// </summary>
        private static double JogHeight(DxfDimension dimension, DxfDimStyleTableRecord style, double textHeight)
        {
            double factor = 1.5;

            foreach (DxfDBObject holder in new DxfDBObject[] { dimension.DimensionStyle, dimension })
            {
                try
                {
                    IReadOnlyList<DxfTypedValue> stored = holder?.GetXDataForApplication("ACAD_DSTYLE_DIMJAG");

                    for (int i = 0; stored != null && i + 1 < stored.Count; i++)
                    {
                        if (
                            stored[i].TypeCode == 1070
                            && (stored[i].Value ?? string.Empty).Trim() == "388"
                            && stored[i + 1].TypeCode == 1040
                            && double.TryParse(
                                stored[i + 1].Value,
                                NumberStyles.Float,
                                CultureInfo.InvariantCulture,
                                out double value
                            )
                            && IsFiniteNumber(value)
                            && value > 0.0
                        )
                        {
                            factor = value;
                        }
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
                {
                    // Data that cannot be read leaves the factor as it was.
                }
            }

            return factor * WordsHeight(style, textHeight, style.Dimscale > 0.0 ? style.Dimscale : 1.0);
        }
    }
}
