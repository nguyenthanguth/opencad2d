using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// A writer of SVG for SVGOUT (a command of the presenter's own: AutoCAD 2021 writes none): a <see cref="CadVectorPicture"/>
    /// as a standalone SVG 1.1 file in UTF-8, its viewBox the picture's box in drawing units with y turned down, and its width and
    /// height in pixels the longer side 1 333.33 of them (13.9 inches at 96 to the inch, as the metafile's 20 000 units are at
    /// 1 440). A line is a polyline or polygon of its colour with a stroke as wide as its line weight would be on that page
    /// (0.25 millimetres is 0.94 pixel), its dashes in drawing units; a fill is a path of its rings with the even-odd rule; a text is a
    /// text element on its baseline with its font family, size, weight, style, anchor, angle, width factor and slant. The items of a
    /// viewport of a layout sit in a group (<c>g</c>) whose <c>clip-path</c> is a <c>clipPath</c> of the frame (a <c>rect</c>) or of the
    /// outline VPCLIP gave it (a path of the even-odd rule).
    /// </summary>
    internal static class CadSvgWriter
    {
        /// <summary>The length of the longer side of the page, in pixels.</summary>
        internal const double LongerPixels = 20000.0 / 1440.0 * 96.0;

        /// <summary>Writes a picture as an SVG file.</summary>
        /// <param name="picture">The picture.</param>
        /// <returns>The bytes of the file, UTF-8 with no byte order mark.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the picture is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the picture is empty.</exception>
        public static byte[] Write(CadVectorPicture picture)
        {
            if (picture == null)
            {
                throw new ArgumentNullException(nameof(picture));
            }

            if (picture.IsEmpty)
            {
                throw new ArgumentException("An SVG of nothing is not written.", nameof(picture));
            }

            DisplayBox box = picture.Box;
            double longer = Math.Max(Math.Max(box.Width, box.Height), 1E-9);
            double pixelsPerUnit = LongerPixels / longer;
            double minUnit = 1.0 / pixelsPerUnit;
            double padX = 0.0;
            double padY = 0.0;

            if (box.Width < minUnit || box.Height < minUnit)
            {
                double maxStroke = 0.0;

                foreach (CadVectorItem item in picture.Items)
                {
                    if (item is CadVectorStroke stroke)
                    {
                        maxStroke = Math.Max(maxStroke, StrokeWidth(stroke, pixelsPerUnit));
                    }
                }

                double minSpan = Math.Max(minUnit, maxStroke);

                if (box.Width < minUnit)
                {
                    padX = Math.Max(maxStroke / 2.0, (minSpan - box.Width) / 2.0);
                }

                if (box.Height < minUnit)
                {
                    padY = Math.Max(maxStroke / 2.0, (minSpan - box.Height) / 2.0);
                }
            }

            DisplayBox renderBox =
                padX > 0.0 || padY > 0.0
                    ? new DisplayBox(box.MinX - padX, box.MinY - padY, box.MaxX + padX, box.MaxY + padY)
                    : box;
            double width = renderBox.Width;
            double height = renderBox.Height;
            int places = PlacesFor(pixelsPerUnit);
            var svg = new StringBuilder();
            svg.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
            svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" version=\"1.1\" width=\"") // not translated: written into the file
                .Append(Positive(width * pixelsPerUnit))
                .Append("\" height=\"")
                .Append(Positive(height * pixelsPerUnit))
                .Append("\" viewBox=\"0 0 ")
                .Append(Positive(width))
                .Append(' ')
                .Append(Positive(height))
                .Append("\">\n");

            // The items of a viewport sit in a group of the clip of its frame or its outline, a clip put in the file where it is first used.
            var clips = new Dictionary<CadVectorClip, int>();
            CadVectorClip open = null;

            foreach (CadVectorItem item in picture.Items)
            {
                if (!ReferenceEquals(item.Clip, open))
                {
                    if (open != null)
                    {
                        svg.Append("</g>\n");
                    }

                    open = item.Clip;

                    if (open != null)
                    {
                        if (!clips.TryGetValue(open, out int id))
                        {
                            id = clips.Count + 1;
                            clips[open] = id;
                            WriteClipPath(svg, open, id, renderBox, places);
                        }

                        svg.Append("<g clip-path=\"url(#clip")
                            .Append(id.ToString(CultureInfo.InvariantCulture))
                            .Append(")\">\n");
                    }
                }

                switch (item)
                {
                    case CadVectorStroke stroke:
                        WriteStroke(svg, stroke, renderBox, pixelsPerUnit, places);
                        break;
                    case CadVectorFill fill:
                        WriteFill(svg, fill, renderBox, places);
                        break;
                    case CadVectorText text:
                        WriteText(svg, text, renderBox, places);
                        break;
                }
            }

            if (open != null)
            {
                svg.Append("</g>\n");
            }

            svg.Append("</svg>\n");
            return new UTF8Encoding(false).GetBytes(svg.ToString());
        }

        /// <summary>A number with at most four decimals, never in the exponent form.</summary>
        private static string N(double value) => N(value, 4);

        /// <summary>A number with at most <paramref name="places"/> decimals (15 at most), never in the exponent form.</summary>
        private static string N(double value, int places)
        {
            string text =
                places == 4
                    ? Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture)
                    : Math.Round(value, places).ToString("0." + new string('#', places), CultureInfo.InvariantCulture);
            return text == "-0" ? "0" : text;
        }

        /// <summary>
        /// The decimals the coordinates of a picture are written with: four, as always, until a pixel is under a hundredth of a
        /// drawing unit, and then two more than the page needs to tell a hundredth of a pixel, so that a detail 0.00004 units
        /// across (13 333 333 pixels to the unit) keeps its shape at ten decimals and does not fall to a point.
        /// </summary>
        private static int PlacesFor(double pixelsPerUnit) =>
            Math.Max(4, Math.Min(15, (int)Math.Ceiling(Math.Log10(Math.Max(pixelsPerUnit, 1E-9))) + 2));

        /// <summary>
        /// A strictly positive number formatted like <see cref="N(double)"/>, keeping up to four significant digits when below
        /// 0.00005 so dimensions, viewBox sizes and stroke widths never round down to zero.
        /// </summary>
        private static string Positive(double value)
        {
            if (value >= 5E-5)
            {
                return N(value);
            }

            if (!(value > 0.0) || !Guard.IsFinite(value))
            {
                return "0.0001";
            }

            int decimals = Math.Min(15, (int)Math.Ceiling(-Math.Log10(value)) + 3);
            string format = "0." + new string('#', decimals);
            string text = Math.Round(value, decimals).ToString(format, CultureInfo.InvariantCulture);
            return text == "0" || text == "-0" ? "0.000000000000001" : text;
        }

        private static string Colour(int rgb) => "#" + (rgb & 0xFFFFFF).ToString("x6", CultureInfo.InvariantCulture);

        private static string Escape(string text)
        {
            var escaped = new StringBuilder();

            foreach (char letter in text)
            {
                switch (letter)
                {
                    case '&':
                        escaped.Append("&amp;");
                        break;
                    case '<':
                        escaped.Append("&lt;");
                        break;
                    case '>':
                        escaped.Append("&gt;");
                        break;
                    case '"':
                        escaped.Append("&quot;");
                        break;
                    default:
                        // A control character other than the tab has no place in XML 1.0.
                        escaped.Append(letter < ' ' && letter != '\t' ? ' ' : letter);
                        break;
                }
            }

            return escaped.ToString();
        }

        private static double StrokeWidth(CadVectorStroke stroke, double pixelsPerUnit) =>
            Math.Max(stroke.Weight / 25.4 * 96.0, 0.5) / pixelsPerUnit;

        private static void WriteStroke(
            StringBuilder svg,
            CadVectorStroke stroke,
            DisplayBox box,
            double pixelsPerUnit,
            int places
        )
        {
            double weight = StrokeWidth(stroke, pixelsPerUnit);
            svg.Append(stroke.Closed ? "<polygon points=\"" : "<polyline points=\""); // not translated: written into the file

            for (int i = 0; i + 1 < stroke.Xy.Length; i += 2)
            {
                svg.Append(i == 0 ? string.Empty : " ")
                    .Append(N(stroke.Xy[i] - box.MinX, places))
                    .Append(',')
                    .Append(N(box.MaxY - stroke.Xy[i + 1], places));
            }

            svg.Append("\" fill=\"none\" stroke=\"").Append(Colour(stroke.Rgb)).Append("\" stroke-width=\""); // not translated: written into the file
            svg.Append(Positive(weight)).Append('"');

            if (stroke.Dashes != null && stroke.Dashes.Length > 0)
            {
                svg.Append(" stroke-dasharray=\"");

                for (int i = 0; i < stroke.Dashes.Length; i++)
                {
                    svg.Append(i == 0 ? string.Empty : ",").Append(Positive(Math.Max(stroke.Dashes[i], weight / 10.0)));
                }

                svg.Append('"');

                if (stroke.DashPhase > 0.0)
                {
                    svg.Append(" stroke-dashoffset=\"").Append(Positive(stroke.DashPhase)).Append('"');
                }
            }

            svg.Append("/>\n");
        }

        /// <summary>The definition of a clip: a rectangle for the frame of a viewport, a path of the even-odd rule for its outline.</summary>
        private static void WriteClipPath(StringBuilder svg, CadVectorClip clip, int id, DisplayBox box, int places)
        {
            svg.Append("<clipPath id=\"clip").Append(id.ToString(CultureInfo.InvariantCulture)).Append("\">"); // not translated: written into the file

            if (clip.IsRectangle)
            {
                DisplayBox frame = clip.Box;
                svg.Append("<rect x=\"")
                    .Append(N(frame.MinX - box.MinX, places))
                    .Append("\" y=\"")
                    .Append(N(box.MaxY - frame.MaxY, places))
                    .Append("\" width=\"")
                    .Append(Positive(frame.Width))
                    .Append("\" height=\"")
                    .Append(Positive(frame.Height))
                    .Append("\"/>");
            }
            else
            {
                svg.Append("<path d=\"");

                foreach (double[] ring in clip.Rings)
                {
                    for (int i = 0; i + 1 < ring.Length; i += 2)
                    {
                        svg.Append(i == 0 ? "M" : " L")
                            .Append(N(ring[i] - box.MinX, places))
                            .Append(' ')
                            .Append(N(box.MaxY - ring[i + 1], places));
                    }

                    svg.Append(" Z ");
                }

                svg.Append("\" clip-rule=\"evenodd\"/>");
            }

            svg.Append("</clipPath>\n");
        }

        private static void WriteFill(StringBuilder svg, CadVectorFill fill, DisplayBox box, int places)
        {
            svg.Append("<path d=\"");

            foreach (double[] ring in fill.Rings)
            {
                if (ring.Length < 6)
                {
                    continue;
                }

                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    svg.Append(i == 0 ? "M" : " L")
                        .Append(N(ring[i] - box.MinX, places))
                        .Append(' ')
                        .Append(N(box.MaxY - ring[i + 1], places));
                }

                svg.Append(" Z ");
            }

            svg.Append("\" fill=\"").Append(Colour(fill.Rgb)).Append("\" fill-rule=\"evenodd\" stroke=\"none\"/>\n"); // not translated: written into the file
        }

        private static void WriteText(StringBuilder svg, CadVectorText text, DisplayBox box, int places)
        {
            svg.Append("<text transform=\"translate(") // not translated: written into the file
                .Append(N(text.X - box.MinX, places))
                .Append(' ')
                .Append(N(box.MaxY - text.Y, places))
                .Append(") rotate(")
                .Append(N(-text.Rotation * 180.0 / Math.PI))
                .Append(')');

            // The slant is put on after the squeeze (the transforms of a list act on the point right to left), so that it is the
            // angle the text carries whatever its width factor, as the EPS writer's matrix has it.
            if (Math.Abs(text.Oblique) > 1E-9)
            {
                svg.Append(" skewX(").Append(N(-text.Oblique * 180.0 / Math.PI)).Append(')');
            }

            if (Math.Abs(text.WidthFactor - 1.0) > 1E-9)
            {
                svg.Append(" scale(").Append(N(text.WidthFactor)).Append(" 1)");
            }

            svg.Append("\" font-family=\"")
                .Append(Escape(text.Face))
                .Append("\" font-size=\"")
                .Append(Positive(text.Em))
                .Append('"');

            if (text.Bold)
            {
                svg.Append(" font-weight=\"bold\"");
            }

            if (text.Italic)
            {
                svg.Append(" font-style=\"italic\"");
            }

            svg.Append(" text-anchor=\"")
                .Append(
                    text.Align == 1 ? "middle"
                    : text.Align == 2 ? "end"
                    : "start"
                )
                .Append("\" fill=\"")
                .Append(Colour(text.Rgb))
                .Append("\" xml:space=\"preserve\">")
                .Append(Escape(Drawn(text)))
                .Append("</text>\n");
        }

        // The letters as the face draws them (CadTextInk.DrawnDot): a viewer draws U+00B7 of a TCVN font, and U+2205 of a
        // font without it, from another font.
        private static string Drawn(CadVectorText text)
        {
            if (text.Text.IndexOfAny(CadTextInk.Redrawn) < 0)
            {
                return text.Text;
            }

            string path = CadTrueTypeFonts.FaceFileOf(text.Face, text.Bold, text.Italic, out int face);
            CadFontMetrics metrics = CadFontMetrics.OfFace(path, face);
            return metrics == null ? text.Text : CadTextInk.DrawnDot(text.Text, metrics.Maps);
        }
    }
}
