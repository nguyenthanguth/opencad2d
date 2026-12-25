using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The box of a text's words in the text's own turn, as the Express Tools measure texts with <c>textbox</c>.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// The box of the words of a TEXT, attribute definition or MTEXT, unturned about a point of the text, then turned by
        /// <see cref="Angle"/>: of a TEXT the ink of its letters (a g below the line), of an MTEXT its actual width and height
        /// set about its location as its attachment says.
        /// </summary>
        private readonly struct WordBox
        {
            internal WordBox(GeoPoint2 pivot, double angle, GeoAabb3 box, double height, double elevation)
            {
                Pivot = pivot;
                Angle = angle;
                MinX = box.Min.X;
                MinY = box.Min.Y;
                MaxX = box.Max.X;
                MaxY = box.Max.Y;
                Height = height;
                Elevation = elevation;
            }

            internal GeoPoint2 Pivot { get; }

            internal double Angle { get; }

            internal double MinX { get; }

            internal double MinY { get; }

            internal double MaxX { get; }

            internal double MaxY { get; }

            /// <summary>Gets the height of the letters, which the offset of a frame is a factor of.</summary>
            internal double Height { get; }

            internal double Elevation { get; }

            internal double Width => MaxX - MinX;

            internal double Tall => MaxY - MinY;

            /// <summary>The corners lower left, lower right, upper right and upper left of the box widened by these on each side.</summary>
            internal GeoPoint2[] Corners(double sideways, double upward) =>
                new[]
                {
                    ToDrawing(MinX - sideways, MinY - upward),
                    ToDrawing(MaxX + sideways, MinY - upward),
                    ToDrawing(MaxX + sideways, MaxY + upward),
                    ToDrawing(MinX - sideways, MaxY + upward),
                };

            internal GeoPoint2 Middle() => ToDrawing((MinX + MaxX) / 2.0, (MinY + MaxY) / 2.0);

            private GeoPoint2 ToDrawing(double x, double y)
            {
                double dx = x - Pivot.X;
                double dy = y - Pivot.Y;
                double cos = Math.Cos(Angle);
                double sin = Math.Sin(Angle);
                return new GeoPoint2(Pivot.X + dx * cos - dy * sin, Pivot.Y + dx * sin + dy * cos);
            }
        }

        // The frame of a text's words; false where it has none (no words, no height).
        private static bool TryWordBox(CadDocument document, DxfEntity entity, out WordBox frame)
        {
            frame = default;

            if (entity is DxfMText words)
            {
                // The box as the Properties and the alignment commands take it: from its lower left, along its direction.
                TextFrame laid = string.IsNullOrWhiteSpace(words.Contents) ? null : FrameOf(document, words);

                if (laid == null || !(laid.Width > 0.0) || !(laid.Height > 0.0))
                {
                    return false;
                }

                var box = new GeoAabb3(
                    new GeoPoint3(laid.StartX, laid.StartY, 0.0),
                    new GeoPoint3(laid.StartX + laid.Width, laid.StartY + laid.Height, 0.0)
                );
                frame = new WordBox(
                    new GeoPoint2(laid.StartX, laid.StartY),
                    Math.Atan2(laid.AlongY, laid.AlongX),
                    box,
                    words.TextHeight,
                    words.Location.Z
                );
                return true;
            }

            if (
                !(entity is DxfDBText text)
                || !Lisp.LispActiveX.TryMeasureTextLocalBox(
                    document,
                    text,
                    out GeoAabb3 ink,
                    out GeoPoint2 pivot,
                    out double angle,
                    out double height
                )
            )
            {
                return false;
            }

            // textbox gives the ink of a TrueType text from side to side, not the run of its pen: "AB" of arial.ttf 5 high is
            // -0.01 to 8.95 in AutoCAD 2021, its pen's run 0 to 9.32.
            if (!text.IsMirroredInX && document.TextInk(text, out _, out double left, out double right) && right > left)
            {
                ink = new GeoAabb3(
                    new GeoPoint3(pivot.X + left, ink.Min.Y, ink.Min.Z),
                    new GeoPoint3(pivot.X + right, ink.Max.Y, ink.Max.Z)
                );
            }

            frame = new WordBox(pivot, angle, ink, height, text.Position.Z);
            return true;
        }
    }
}
