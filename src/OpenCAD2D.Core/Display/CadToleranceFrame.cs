using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A TOLERANCE laid out as AutoCAD 2021 lays out its feature control frame, and the parts the canvas draws it with: the
    /// rectangle of each row, the walls between its cells, the symbols of <see cref="CadGdtGlyphs"/> and the words between
    /// them as TEXTs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Measured in AutoCAD 2021's console (probes GHTOL1 and GHTOL3, frames of DIMTXT 0.18 and 2.5, DIMGAP 0, 0.09, 0.625 and
    /// 2): every row is twice the text height high (DIMTXT times DIMSCALE), whatever DIMGAP; the insertion point is the middle
    /// of the left side of the first row; each next row stands under the one before on the same left side, its own width;
    /// each cell is as wide as its ink and the text height, half of it either side; a cell of nothing takes no room, and a row
    /// of nothing keeps its height. <c>{\Fgdt;j}%%v0.1</c> at 0.18 is 0.92296 wide in Arial: the position 0.27 and 0.18, the
    /// value 0.29296 and 0.18.
    /// </para>
    /// <para>
    /// A cell's ink runs from the first ink of its first letter to the last of its last, the letters between taking their
    /// advances, as AutoCAD measures an MTEXT: the words in the dimension style's text style, each symbol of the gdt font the
    /// width AutoCAD gives it (<see cref="CadGdtGlyphs.InkWidth"/>) with room of its own either side, 2/21 of the height for
    /// most, 1.5/21 for the diameter and 2.25/21 on the right of the runouts (probe GHTQ2), so that
    /// <c>{\Fgdt;n}0.1{\Fgdt;m}</c> at 0.18 is 1.009563 wide. A symbol is drawn centred in its room, its box of 24 four
    /// thirds of the height; the words on a baseline half the height below the middle of their row. The lines are in DIMCLRD
    /// and the words and symbols in DIMCLRT, each the frame's own colour where it is BYBLOCK.
    /// </para>
    /// </remarks>
    internal sealed class CadToleranceFrame
    {
        private readonly List<DxfEntity> _parts = new List<DxfEntity>();
        private readonly List<double> _widths = new List<double>();

        private CadToleranceFrame() { }

        /// <summary>
        /// The parts the frame is drawn with, in the world, each of the frame's look and its colour as the class says: the
        /// rectangle of each row first (<see cref="OutlineCount"/> of them), then the walls, the symbols and the words.
        /// </summary>
        internal IReadOnlyList<DxfEntity> Parts => _parts;

        /// <summary>
        /// How many of the <see cref="Parts"/> are the rectangles of the rows, one closed polyline a row: the snaps End and Mid
        /// take their corners and the middles of their sides alone, as AutoCAD 2021 gives them (probe GHTQ2).
        /// </summary>
        internal int OutlineCount { get; private set; }

        /// <summary>The width of each row, the first on top.</summary>
        internal IReadOnlyList<double> RowWidths => _widths;

        /// <summary>The height of a row: twice the text height.</summary>
        internal double RowHeight { get; private set; }

        /// <summary>
        /// The width of the frame, that of its widest row, which a leader on its left sets it back by and writes as its group 40
        /// (probe GHTQ2: a frame of rows 0.55286 and 1.27105 wide stands 1.27105 to the left of the leader's end); nought for a
        /// frame of none.
        /// </summary>
        internal double Width
        {
            get
            {
                double widest = 0.0;

                foreach (double width in _widths)
                {
                    widest = Math.Max(widest, width);
                }

                return widest;
            }
        }

        /// <summary>The height of the frame, its rows', which a leader writes as its group 41: 0.72 for two rows 0.18 high.</summary>
        internal double Height => _widths.Count * RowHeight;

        /// <summary>
        /// Lays out a TOLERANCE by its own words, place and dimension style. <paramref name="layoutOf"/> lays out the words of
        /// an MTEXT in the drawing's fonts, as the canvas draws them.
        /// </summary>
        internal static CadToleranceFrame Of(DxfTolerance tolerance, Func<DxfMText, CadMTextLayout> layoutOf) =>
            Of(
                tolerance.Text,
                tolerance.Location,
                tolerance.Direction,
                tolerance.Normal,
                tolerance.GetDimstyleData(),
                tolerance,
                layoutOf
            );

        /// <summary>
        /// Lays out the words of a frame at a point along a direction in the plane of a normal, drawn by the variables of a
        /// dimension style; the parts take the look of <paramref name="look"/>, none where it is null.
        /// </summary>
        internal static CadToleranceFrame Of(
            string text,
            GeoPoint3 at,
            GeoVector3 direction,
            GeoVector3 normal,
            DxfDimStyleTableRecord style,
            DxfEntity look,
            Func<DxfMText, CadMTextLayout> layoutOf
        )
        {
            var frame = new CadToleranceFrame();
            double scale = style.Dimscale > 0.0 && !double.IsInfinity(style.Dimscale) ? style.Dimscale : 1.0;
            double h = style.Dimtxt * scale;

            if (string.IsNullOrEmpty(text) || !(h > 0.0) || double.IsInfinity(2.0 * h))
            {
                return frame;
            }

            frame.RowHeight = 2.0 * h;
            double pointTolerance = Math.Min(Tolerance.Default.EqualPoint, h * 1E-4);
            string font = style.Dimtxsty?.Name ?? "Standard";
            GeoVector3 z =
                normal.IsValid && normal.Length > Tolerance.Default.EqualVector
                    ? DxfOcsTransform.Normalized(normal)
                    : GeoVector3.ZAxis;
            GeoVector3 inPlane = direction.IsValid
                ? direction - z.Multiply(direction.DotProduct(z))
                : default(GeoVector3);

            if (!inPlane.IsValid || inPlane.Length <= Tolerance.Default.EqualVector)
            {
                inPlane = new DxfOcsTransform.Axes(z).ToWorld(GeoVector3.XAxis);
            }

            GeoVector3 x = DxfOcsTransform.Normalized(inPlane);
            GeoVector3 y = DxfOcsTransform.Normalized(z.CrossProduct(x));
            GeoPoint3 World(double u, double v) => at.Add(x.Multiply(u)).Add(y.Multiply(v));
            var outlines = new List<DxfEntity>();
            var lines = new List<DxfEntity>();
            var marks = new List<DxfEntity>();
            string[] rows = DxfFeatureFrameLayout.Rows(text);

            for (int r = 0; r < rows.Length; r++)
            {
                double middle = -r * frame.RowHeight;
                double top = middle + h;
                double bottom = middle - h;
                double left = 0.0;
                var walls = new List<double>();

                foreach (string cell in DxfFeatureFrameLayout.Cells(rows[r]))
                {
                    double width = Cell(cell, left, middle, h, pointTolerance, font, World, x, z, layoutOf, marks);

                    if (width > 0.0)
                    {
                        left += width;
                        walls.Add(left);
                    }
                }

                frame._widths.Add(left);

                // The rectangle of the row, and the walls between its cells; blank rows keep their height without a 0-width outline.
                if (left > 0.0)
                {
                    DxfPolyline outline = DxfLeader.PlanePolyline(
                        new List<GeoPoint3>
                        {
                            World(0.0, top),
                            World(left, top),
                            World(left, bottom),
                            World(0.0, bottom),
                        },
                        z,
                        pointTolerance
                    );

                    if (outline != null)
                    {
                        outline.Closed = true;
                        outlines.Add(outline);
                    }
                }

                for (int w = 0; w + 1 < walls.Count; w++)
                {
                    AddLine(lines, World(walls[w], top), World(walls[w], bottom), pointTolerance);
                }
            }

            // A frame of no ink is drawn by nothing.
            if (frame._widths.TrueForAll(w => !(w > 0.0)))
            {
                frame._widths.Clear();
                return frame;
            }

            Finish(frame, outlines, style.Dimclrd, look);
            frame.OutlineCount = frame._parts.Count;
            Finish(frame, lines, style.Dimclrd, look);
            Finish(frame, marks, style.Dimclrt, look);
            return frame;
        }

        private static void AddLine(List<DxfEntity> lines, GeoPoint3 from, GeoPoint3 to, double pointTolerance)
        {
            if (from.DistanceTo(to) > pointTolerance)
            {
                lines.Add(new DxfLine(from, to));
            }
        }

        /// <summary>Gives each part the frame's look and the colour of the style where it is not BYBLOCK.</summary>
        private static void Finish(CadToleranceFrame frame, List<DxfEntity> parts, DxfColor color, DxfEntity look)
        {
            foreach (DxfEntity part in parts)
            {
                if (look != null)
                {
                    part.SetPropertiesFrom(look);
                }

                if (color != null && !color.IsByBlock)
                {
                    part.Color = color;
                }

                frame._parts.Add(part);
            }
        }

        /// <summary>
        /// Lays out a cell from its left side, its marks added; its width, its ink and the text height, nought for a cell of
        /// no ink.
        /// </summary>
        private static double Cell(
            string cell,
            double left,
            double middle,
            double h,
            double pointTolerance,
            string font,
            Func<double, double, GeoPoint3> world,
            GeoVector3 x,
            GeoVector3 z,
            Func<DxfMText, CadMTextLayout> layoutOf,
            List<DxfEntity> marks
        )
        {
            var placed = new List<KeyValuePair<double, object>>();
            double width = DxfFeatureFrameLayout.Cell(
                cell,
                h,
                words => Measure(words, h, font, layoutOf),
                placed,
                out double first
            );

            if (double.IsNaN(first))
            {
                return 0.0;
            }

            // The cell's ink starts half the text height in from its left side.
            double shift = left + h / 2.0 - first;

            foreach (KeyValuePair<double, object> mark in placed)
            {
                if (mark.Value is char code)
                {
                    Glyph(code, shift + mark.Key, middle, h, pointTolerance, font, world, x, z, marks);
                }
                else
                {
                    marks.Add(Words((string)mark.Value, world(shift + mark.Key, middle - h / 2.0), h, font, x, z));
                }
            }

            return width;
        }

        /// <summary>
        /// A run of words of a cell laid out as an MTEXT of the canvas: the left and right of its ink (NaN for none), the
        /// pen's last place and its first; null where it lays out no letter.
        /// </summary>
        private static double[] Measure(string words, double h, string font, Func<DxfMText, CadMTextLayout> layoutOf)
        {
            var text = new DxfMText { Contents = words, TextHeight = h };
            text.TextStyleName = font;
            CadMTextLayout layout = layoutOf(text);

            if (layout == null || layout.Pieces.Count == 0)
            {
                return null;
            }

            double start = layout.Pieces[0].X;
            double advance = start;

            foreach (CadMTextLayout.Piece run in layout.Pieces)
            {
                advance = Math.Max(advance, run.X + run.Advance);
            }

            double[] box = layout.Ink;
            bool inked = box != null && box[2] > box[0];
            return new[] { inked ? box[0] : double.NaN, inked ? box[2] : double.NaN, advance, start };
        }

        /// <summary>A symbol centred on a point of the frame: its strokes as polylines, its filled parts as SOLIDs, its letter as a TEXT.</summary>
        private static void Glyph(
            char code,
            double centre,
            double middle,
            double h,
            double pointTolerance,
            string font,
            Func<double, double, GeoPoint3> world,
            GeoVector3 x,
            GeoVector3 z,
            List<DxfEntity> marks
        )
        {
            // The box of 24 is four thirds of the text height, centred on the point, its y down.
            double unit = h * 4.0 / 3.0 / 24.0;
            GeoPoint3 Box(double[] p) => world(centre + (p[0] - 12.0) * unit, middle - (p[1] - 12.0) * unit);

            foreach (List<double[]> figure in CadGdtGlyphs.Figures(CadGdtGlyphs.StrokeOf(code)))
            {
                List<GeoPoint3> points = figure.ConvertAll(Box);
                DxfPolyline polyline = DxfLeader.PlanePolyline(points, z, pointTolerance);

                if (polyline != null)
                {
                    marks.Add(polyline);
                }
            }

            string fill = CadGdtGlyphs.FillOf(code);

            if (fill.Length > 0)
            {
                foreach (List<double[]> figure in CadGdtGlyphs.Figures(fill))
                {
                    if (figure.Count >= 3)
                    {
                        var solid = new DxfSolid { Normal = z };
                        GeoPoint3 p2 = Box(figure[2]);
                        solid.SetPointAt(0, Box(figure[0]));
                        solid.SetPointAt(1, Box(figure[1]));
                        solid.SetPointAt(2, p2);
                        solid.SetPointAt(3, p2);
                        marks.Add(solid);
                    }
                }
            }

            string letter = CadGdtGlyphs.LetterOf(code);

            if (letter != null)
            {
                DxfDBText words = Words(letter, world(centre, middle), h * 8.0 / 18.0, font, x, z);
                words.Justify = DxfAttachmentPoint.MiddleCenter;
                words.AlignmentPoint = world(centre, middle);
                marks.Add(words);
            }
        }

        /// <summary>A TEXT of words on a baseline from a point along the frame's x, in its plane.</summary>
        private static DxfDBText Words(
            string words,
            GeoPoint3 at,
            double height,
            string font,
            GeoVector3 x,
            GeoVector3 z
        )
        {
            var text = new DxfDBText { Normal = z };
            text.TextString = words;
            text.Height = height;
            text.TextStyleName = font;
            text.Position = at;
            var axes = new DxfOcsTransform.Axes(z);
            GeoVector3 flat = axes.FromWorld(x);
            text.Rotation = Math.Atan2(flat.Y, flat.X);
            return text;
        }
    }
}
