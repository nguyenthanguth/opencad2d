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

        // The frame of a text's words as the current annotation scale shows them; false where it has none (no words, no height).
        private static bool TryWordBox(CadDocument document, DxfEntity entity, out WordBox frame)
        {
            frame = default;

            if (entity is DxfMText held)
            {
                DxfMText words = ShownWords(document, held);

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

            if (!(entity is DxfDBText record))
            {
                return false;
            }

            DxfDBText text = ShownText(document, record);

            if (TryTrueTypeBox(document, text, out frame))
            {
                return true;
            }

            // Words written backward or upside down are measured as written forward, then turned over the text's point.
            bool backward = text.IsMirroredInX;
            bool upsideDown = text.IsMirroredInY;

            if (backward || upsideDown)
            {
                text = (DxfDBText)text.Clone();
                text.IsMirroredInX = false;
                text.IsMirroredInY = false;
            }

            if (
                !Lisp.LispActiveX.TryMeasureTextLocalBox(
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

            // The ink's sides, not the run of the pen, where the font's letters are read, as textbox gives them.
            if (document.TextInk(text, out _, out double left, out double right) && right > left)
            {
                ink = new GeoAabb3(
                    new GeoPoint3(pivot.X + left, ink.Min.Y, ink.Min.Z),
                    new GeoPoint3(pivot.X + right, ink.Max.Y, ink.Max.Z)
                );
            }

            if (backward || upsideDown)
            {
                double minX = backward ? 2.0 * pivot.X - ink.Max.X : ink.Min.X;
                double maxX = backward ? 2.0 * pivot.X - ink.Min.X : ink.Max.X;
                double minY = upsideDown ? 2.0 * pivot.Y - ink.Max.Y : ink.Min.Y;
                double maxY = upsideDown ? 2.0 * pivot.Y - ink.Min.Y : ink.Max.Y;
                ink = new GeoAabb3(new GeoPoint3(minX, minY, ink.Min.Z), new GeoPoint3(maxX, maxY, ink.Max.Z));
            }

            frame = new WordBox(pivot, angle, ink, height, text.Position.Z);
            return true;
        }

        // The frame of a TEXT of a TrueType font: the box textbox gives, set at the insertion point and turned with the words,
        // as AutoCAD 2021's Express Tools take it. "Hello gyp" 5 high of arial.ttf is 0.56 to 28.84 along and -1.47 to 5 up.
        // False for a text of an SHX font, or one mirrored in the plan, which are measured as before.
        private static bool TryTrueTypeBox(CadDocument document, DxfDBText text, out WordBox frame)
        {
            frame = default;
            DxfDBText words = CadDefinitionWords.Shown(text);

            if (
                string.IsNullOrWhiteSpace(words.TextString)
                || !(words.Height > 0.0)
                || CadMTextEdit.FacesDown(words.Normal)
                || !Lisp.LispActiveX.TryMeasureTrueTypeInk(document, words, out GeoAabb3 ink)
            )
            {
                return false;
            }

            GeoPoint3 at = text.Position;
            double angle =
                text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                || text.HorizontalMode == DxfTextHorizontalMode.TextFit
                    ? Math.Atan2(text.AlignmentPoint.Y - at.Y, text.AlignmentPoint.X - at.X)
                    : text.Rotation;
            double minX = at.X + (text.IsMirroredInX ? -ink.Max.X : ink.Min.X);
            double maxX = at.X + (text.IsMirroredInX ? -ink.Min.X : ink.Max.X);
            double minY = at.Y + (text.IsMirroredInY ? -ink.Max.Y : ink.Min.Y);
            double maxY = at.Y + (text.IsMirroredInY ? -ink.Min.Y : ink.Max.Y);
            frame = new WordBox(
                new GeoPoint2(at.X, at.Y),
                angle,
                new GeoAabb3(new GeoPoint3(minX, minY, at.Z), new GeoPoint3(maxX, maxY, at.Z)),
                text.Height,
                at.Z
            );
            return true;
        }

        // The frame of a TEXT as TRIM and EXTEND take it: the box textbox gives of any font, set at the insertion point and
        // turned with the words, as AutoCAD 2021. Words written backward or upside down are turned over that point; those
        // between two points (Align, Fit) run from the first to the second whichever way they are written, and are turned
        // over their baseline where one of the two is set. Words no textbox is measured of are boxed as TryWordBox boxes them.
        private static bool TryTextboxFrame(CadDocument document, DxfDBText record, out WordBox frame)
        {
            DxfDBText text = ShownText(document, record);
            DxfDBText words = CadDefinitionWords.Shown(text);

            if (
                string.IsNullOrWhiteSpace(words.TextString)
                || !(words.Height > 0.0)
                || CadMTextEdit.FacesDown(words.Normal)
                || document.IsVerticalShxText(words)
                || !Lisp.LispActiveX.TryMeasureStandingBox(document, words, out GeoAabb3 ink)
            )
            {
                return TryWordBox(document, record, out frame);
            }

            GeoPoint3 at = text.Position;
            bool between =
                text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                || text.HorizontalMode == DxfTextHorizontalMode.TextFit;
            double angle = between
                ? Math.Atan2(text.AlignmentPoint.Y - at.Y, text.AlignmentPoint.X - at.X)
                : text.Rotation;
            bool alongTurned = !between && text.IsMirroredInX;
            bool acrossTurned = between ? text.IsMirroredInX != text.IsMirroredInY : text.IsMirroredInY;
            double minX = at.X + (alongTurned ? -ink.Max.X : ink.Min.X);
            double maxX = at.X + (alongTurned ? -ink.Min.X : ink.Max.X);
            double minY = at.Y + (acrossTurned ? -ink.Max.Y : ink.Min.Y);
            double maxY = at.Y + (acrossTurned ? -ink.Min.Y : ink.Max.Y);
            frame = new WordBox(
                new GeoPoint2(at.X, at.Y),
                angle,
                new GeoAabb3(new GeoPoint3(minX, minY, at.Z), new GeoPoint3(maxX, maxY, at.Z)),
                text.Height,
                at.Z
            );
            return true;
        }

        // An annotative MTEXT as the current annotation scale shows it: a copy of that height and place, else itself.
        private static DxfMText ShownWords(CadDocument document, DxfMText words)
        {
            DxfAnnotationScale scale =
                words.Annotative == DxfAnnotativeStates.True
                    ? DxfObjectContextCollection.Find(document.Database, CadAnnotationScale.CurrentScaleName(document))
                    : null;
            return scale != null && words.TryFactorAt(scale, true, out double factor)
                ? DisplayBuilder.MTextAtScale(words, scale, true, factor)
                : words;
        }
    }
}
