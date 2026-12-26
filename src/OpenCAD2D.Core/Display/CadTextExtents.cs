using System;

namespace OpenCAD2D
{
    /// <summary>
    /// What the extents of a drawing take of a display item: its box, except of a text, taken as AutoCAD 2021 takes it for
    /// EXTMIN, EXTMAX and a plot of Extents (measured in its console). An SHX text is the box of its strokes, without the
    /// room its advances and its font's depth leave: "H " of txt.shx 10 high is 6.667 wide, not 10. A TrueType text, whose
    /// box in the display is a guess of 0.6 of its height a letter from its baseline to its height, goes along the baseline
    /// from its start, or from the ink left of it, to the end of its advances, or of the ink past them; up and down its
    /// font's cell (<see cref="CadTextInk.Cell"/>), widened by any ink outside it; leaned, turned and mirrored as the text
    /// is. Its letters and face are measured by <see cref="CadTextInk"/>.
    /// </summary>
    internal static class CadTextExtents
    {
        /// <summary>The box an item gives the extents: empty for a line without end.</summary>
        /// <param name="item">The item.</param>
        internal static DisplayBox Of(DisplayItem2 item) => Of(item, item.BlockClip);

        private static DisplayBox Of(DisplayItem2 item, DisplayClipRegion clip, bool part = false)
        {
            if (item is DisplayRay2)
            {
                return DisplayBox.Empty;
            }

            if (!(item is DisplayText2 text) || text.IsQuick)
            {
                return item.VisibleBoundsIn(clip);
            }

            if (text.Parts != null)
            {
                DisplayBox all = DisplayBox.Empty;

                foreach (DisplayItem2 one in text.Parts)
                {
                    all = all.Union(Of(one, one.BlockClip ?? clip, part: true));
                }

                return all;
            }

            if (!(text.Strokes == null ? TryLetters(text, part, out DisplayBox box) : TryStrokes(text, out box)))
            {
                return text.VisibleBoundsIn(clip);
            }

            if (clip == null || box.IsEmpty)
            {
                return box;
            }

            DisplayBox c = clip.Bounds;
            return c.IsEmpty || !clip.Meets(box)
                ? DisplayBox.Empty
                : new DisplayBox(
                    Math.Max(box.MinX, c.MinX),
                    Math.Max(box.MinY, c.MinY),
                    Math.Min(box.MaxX, c.MaxX),
                    Math.Min(box.MaxY, c.MaxY)
                );
        }

        // The box of the strokes of an SHX text, empty for one with none, as of spaces alone, which takes no room: false
        // where the numbers are not finite.
        private static bool TryStrokes(DisplayText2 text, out DisplayBox box)
        {
            box = DisplayBox.Empty;

            foreach (double[] stroke in text.Strokes)
            {
                for (int i = 0; i + 1 < stroke.Length; i += 2)
                {
                    box = box.Add(stroke[i], stroke[i + 1]);
                }
            }

            return box.IsEmpty || CadPlotPage.IsFiniteBox(box);
        }

        // The box of a TrueType text laid out as the canvas lays it out (SkiaCanvasRenderer.DrawLetters): false for a text
        // of no height or no letters, one of a font of strokes, or whose numbers are not finite.
        private static bool TryLetters(DisplayText2 text, bool part, out DisplayBox box)
        {
            box = DisplayBox.Empty;

            // Spaces alone take room as a TEXT of them does; a run of an MTEXT of them keeps the display's box.
            if (
                !(text.Height > 0.0)
                || string.IsNullOrEmpty(text.Text)
                || (part && string.IsNullOrWhiteSpace(text.Text))
            )
            {
                return false;
            }

            string name = string.IsNullOrEmpty(text.FontName) ? "Arial" : text.FontName;
            CadFontFace face = CadSpatialIndex.FaceNamed(name);

            if (face.Shx != null)
            {
                return false;
            }

            CadTextInk ink = CadTextInk.Of(face, text.IsBold, text.IsItalic, text.IsOfText);

            if (!CadTextInk.Cell(name, text.IsBold, text.IsItalic, out double ascent, out double descent))
            {
                ascent = 1.0;
                descent = 0.0;
            }

            string words = text.Text;
            double height = text.Height;
            double across = height * text.WidthFactor / ink.DrawFactor;
            double lean = Math.Tan(text.Oblique);
            double step = 1.25 * height;
            int lines = text.LineCount;
            double bottom = -(lines - 1) * step;
            double shift =
                text.Vertical == 0 ? 0.0
                : text.Vertical == 1 ? -bottom
                : text.Vertical == 2 ? -(height + bottom) / 2.0
                : -height;
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);
            double mirror = text.IsBackward ? -1.0 : 1.0;
            int at = 0;

            for (int line = 0; line < lines; line++)
            {
                double pen = 0.0;
                double left = 0.0;
                double right = 0.0;
                double low = -descent;
                double high = ascent;

                while (at < words.Length && words[at] != '\n')
                {
                    CadTextInk.Letter letter = ink.Next(words, ref at);

                    if (letter.HasInk)
                    {
                        left = Math.Min(left, pen + letter.Left);
                        right = Math.Max(right, pen + letter.Right);
                        low = Math.Min(low, letter.Bottom);
                        high = Math.Max(high, letter.Top);
                    }

                    pen += letter.Advance;
                }

                at++;
                right = Math.Max(right, pen);

                // A run the MTEXT layout set by another width than its letters' advances, by tracking, reaches as much further,
                // or less far, as that width differs.
                double width = text.MeasuredWidth;

                if (lines == 1 && Math.Abs(width - (pen * across)) > 1E-9 * pen * across)
                {
                    right += (width / across) - pen;
                }
                double start = text.Horizontal == 0 ? 0.0 : (text.Horizontal == 1 ? -pen / 2.0 : -pen) * across;
                double baseline = shift - (line * step);

                for (int corner = 0; corner < 4; corner++)
                {
                    // An oblique text's letters lean about their own baseline, and its cell with them.
                    double up = (corner < 2 ? low : high) * height;
                    double along = mirror * (start + ((corner % 2 == 0 ? left : right) * across) + (up * lean));
                    double y = baseline + up;
                    box = box.Add(text.X + (along * cos) - (y * sin), text.Y + (along * sin) + (y * cos));
                }
            }

            return CadPlotPage.IsFiniteBox(box);
        }
    }
}
