using System;
using System.Collections.Generic;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The words of an MTEXT drawn as AutoCAD lays them out (<see cref="CadMTextLayout"/>).</summary>
    internal sealed partial class DisplayBuilder
    {
        /// <summary>How far past the words the frame of an MTEXT with no mask stands, over its height, less one: AutoCAD's 1.5.</summary>
        private const double FrameFactor = 1.5;

        /// <summary>
        /// The frame round the words of a multileader of Frame text, as AutoCAD 2021 plots it: the landing gap off their ink on
        /// every side. The ink is that of the letters as <paramref name="layout"/> sets them, in whatever font they are drawn,
        /// and of the bars of stacks; the lines under, over and through words count up and down only. Words of spaces alone are
        /// framed by their advances. "Hello" 0.18 high with a
        /// gap of 0.09 has a frame 0.36 high. It is of the colour ByBlock, as EXPLODE gives it, the words' linetype, and the
        /// lineweight of the leader lines. Null where the words are empty. The caller has found Frame text on: each read of a
        /// multileader's record parses the whole of it, so it is read no more than it has to be.
        /// </summary>
        internal static DxfPolyline TextFrame(
            DxfMText words,
            CadMTextLayout layout,
            DxfMLeader mleader,
            Func<DxfMText, CadMTextLayout> lay
        )
        {
            double left = double.PositiveInfinity;
            double right = double.NegativeInfinity;
            double bottom = double.PositiveInfinity;
            double top = double.NegativeInfinity;

            foreach (CadMTextLayout.Piece piece in layout.Pieces)
            {
                double across = piece.Height * piece.WidthFactor;
                double lean = Math.Tan(piece.Slant) / piece.WidthFactor;
                double pen = piece.X;
                int i = 0;

                while (i < piece.Text.Length)
                {
                    int at = i;
                    CadTextInk.Letter letter = piece.Ink.Next(piece.Text, ref i);

                    if (letter.HasInk)
                    {
                        double from = letter.Left;
                        double to = letter.Right;

                        if (lean != 0.0)
                        {
                            piece.Ink.Lean(piece.Text, at, lean, ref from, ref to);
                        }

                        left = Math.Min(left, pen + (from * across));
                        right = Math.Max(right, pen + (to * across));
                        bottom = Math.Min(bottom, piece.Y + (letter.Bottom * piece.Height));
                        top = Math.Max(top, piece.Y + (letter.Top * piece.Height));
                    }
                    else
                    {
                        // Spaces before the first letter of a line are in the frame, as AutoCAD 2021 has them; those after the last are not.
                        left = Math.Min(left, pen);
                    }

                    pen += letter.Advance * across;
                }
            }

            foreach (CadMTextLayout.Stroke stroke in layout.Strokes)
            {
                if (stroke.IsBar)
                {
                    left = Math.Min(left, Math.Min(stroke.X0, stroke.X1));
                    right = Math.Max(right, Math.Max(stroke.X0, stroke.X1));
                }

                bottom = Math.Min(bottom, Math.Min(stroke.Y0, stroke.Y1));
                top = Math.Max(top, Math.Max(stroke.Y0, stroke.Y1));
            }

            if (left > right && bottom > top && !SpacesBox(words, lay, out left, out right, out bottom, out top))
            {
                return null;
            }

            if (left > right || bottom > top)
            {
                return null;
            }

            // The gap read is unscaled; the gap drawn is that times the scale.
            double scale = mleader.Scale;
            double gap = mleader.LandingGap * (Math.Abs(scale) > 1E-9 ? scale : 1.0);
            GeoVector3 along = words.ReadingDirection;
            GeoVector3 up = words.Normal.CrossProduct(along);

            if (!(along.Length > 0.0) || !(up.Length > 0.0))
            {
                return null;
            }

            along = along.Multiply(1.0 / along.Length);
            up = up.Multiply(1.0 / up.Length);
            GeoPoint3 location = words.Location;

            GeoPoint3 Corner(double x, double y) => location.Add(along.Multiply(x)).Add(up.Multiply(y));

            DxfPolyline frame = DxfLeader.PlanePolyline(
                new List<GeoPoint3>
                {
                    Corner(left - gap, top + gap),
                    Corner(right + gap, top + gap),
                    Corner(right + gap, bottom - gap),
                    Corner(left - gap, bottom - gap),
                    Corner(left - gap, top + gap),
                },
                mleader.Normal,
                GeometryHelper.Tolerance.Default.EqualPoint
            );

            if (frame != null)
            {
                frame.SetPropertiesFrom(words);
                frame.Color = DxfColor.ByBlock;
                frame.LineWeight = mleader.LeaderLineWeight;
                frame.LinetypeScale = mleader.LinetypeScale;
            }

            return frame;
        }

        /// <summary>
        /// The box of words that are spaces alone, which the layout sets no pieces for: their advances, one line high, held at
        /// the attachment point, as AutoCAD 2021 frames a single space. False for words that are not spaces alone.
        /// </summary>
        private static bool SpacesBox(
            DxfMText words,
            Func<DxfMText, CadMTextLayout> lay,
            out double left,
            out double right,
            out double bottom,
            out double top
        )
        {
            left = right = bottom = top = 0.0;
            string spaces = words.Contents;

            if (string.IsNullOrEmpty(spaces) || spaces.Trim(' ').Length > 0)
            {
                return false;
            }

            // The spaces take their font, height and place from a letter set in their stead.
            var probe = (DxfMText)words.Clone();
            probe.Contents = "x";
            IReadOnlyList<CadMTextLayout.Piece> pieces = lay(probe).Pieces;

            if (pieces.Count == 0)
            {
                return false;
            }

            CadMTextLayout.Piece letter = pieces[0];
            double across = letter.Height * letter.WidthFactor;
            int x = 0;
            int space = 0;
            double one = letter.Ink.Next(letter.Text, ref x).Advance * across;
            double all = letter.Ink.Next(" ", ref space).Advance * across * spaces.Length;

            // 1 to 9 in rows of three: left, centre, right.
            double held = (((int)words.Attachment - 1) % 3) / 2.0;
            left = letter.X + ((one - all) * held);
            right = left + all;
            bottom = letter.Y;
            top = letter.Y + letter.Height;
            return true;
        }

        /// <summary>
        /// The colour a multileader's text frame is drawn and plotted in, as AutoCAD 2021's plots have it: that of the leader
        /// lines (91), the multileader's own where that is ByBlock or ByLayer. EXPLODE gives the frame ByBlock all the same.
        /// </summary>
        internal static DxfColor TextFrameColour(DxfMLeader mleader)
        {
            DxfColor lines = mleader.LeaderLineColor;
            return lines.ColorMethod == DxfColorMethod.ByAci || lines.ColorMethod == DxfColorMethod.ByColor
                ? lines
                : mleader.Color;
        }

        /// <summary>
        /// The layout of an MTEXT's words in its own frame, in the fonts of the drawing: wrapped at its width, set down its
        /// lines and columns and put at its attachment point. What draws, grips and explodes an MTEXT reads it.
        /// </summary>
        internal CadMTextLayout LayoutOf(DxfMText text) => LayoutOf(text, text, true);

        /// <summary>
        /// The layout of an MTEXT's words, optionally keyed in the document's layout cache under <paramref name="cacheKey"/>
        /// (so a scaled annotative clone shares the original entity's cache slot) or computed without caching (for throwaway
        /// tolerance-cell MTEXTs).
        /// </summary>
        internal CadMTextLayout LayoutOf(DxfMText text, DxfMText cacheKey, bool cache, bool exploding = false)
        {
            string styleName = text.TextStyleName;
            double styleWidth = WidthFactorOf(styleName);
            CadFontFace styleFace = FaceOf(styleName);
            var inputs = new CadMTextLayout.Inputs(text, text.Contents, styleWidth, ObliqueOf(styleName))
            {
                Exploding = exploding,
            };
            KeptLayout kept = cache && cacheKey != null ? _document?.KeptLayoutOf(cacheKey) : null;
            KeptLayout.Entry entry = kept?.Last;

            // Read before the words are laid out: a measure set from another thread meanwhile leaves the layout kept under the
            // old one, and it is laid out again.
            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;

            if (entry != null && entry.IsFor(inputs, measure, (font, shx) => FaceOf(styleFace, font, shx)))
            {
                return entry.Layout;
            }

            CadMTextContent content = CadMTextContent.Parse(inputs.Contents, inputs.TextHeight, styleWidth);
            var faces = new List<KeptLayout.Face>();
            CadMTextLayout layout = CadMTextLayout.Of(inputs, content, look =>
            {
                CadFontFace face = FaceOf(styleFace, look.Font, look.IsShx);
                KeptLayout.Note(faces, look.Font, look.IsShx, face);
                return face;
            });

            if (kept != null)
            {
                kept.Last = new KeptLayout.Entry(inputs, measure, faces, layout);
            }

            return layout;
        }

        /// <summary>The face a look of an MTEXT is drawn in: the style's where the look names no font.</summary>
        private CadFontFace FaceOf(CadFontFace styleFace, string font, bool shx) =>
            font == null ? styleFace : FaceOfFont(font, shx);

        /// <summary>
        /// The layout of the words of an MTEXT being edited, as <see cref="LayoutOf(DxfMText)"/> lays out the MTEXT's own, with where
        /// each place of the editor stands (<see cref="CadMTextLayout.OfEditor"/>).
        /// </summary>
        internal CadMTextLayout EditorLayoutOf(DxfMText text, CadMTextContent content)
        {
            CadFontFace styleFace = FaceOf(text.TextStyleName);
            return CadMTextLayout.OfEditor(
                text,
                content,
                look => look.Font == null ? styleFace : FaceOfFont(look.Font, look.IsShx),
                WidthFactorOf(text.TextStyleName),
                ObliqueOf(text.TextStyleName)
            );
        }

        // The TrueType font that shows letters being composed an SHX font has no shapes for; the canvas links to another
        // for the letters it lacks itself, as kana.
        private const string ComposingFont = "Arial";

        /// <summary>
        /// The look letters being composed are shown in: their own, but in a TrueType font where their SHX font would draw one
        /// of them as a question mark, so that the user reads what is composed. What is kept once they are finished is the
        /// letters alone, in the font they were typed in.
        /// </summary>
        internal CadMTextLook LookOfComposed(DxfMText text, string letters, CadMTextLook look)
        {
            CadFontFace face = look.Font == null ? FaceOf(text.TextStyleName) : FaceOfFont(look.Font, look.IsShx);
            return face.Shx == null || ShxText.Draws(face, letters)
                ? look
                : look.WithTrueType(ComposingFont, false, false);
        }

        /// <summary>
        /// The parts of a layout of an MTEXT being edited, as the canvas draws an MTEXT (<see cref="MTextParts"/>), in the
        /// MTEXT's own frame: its location at nought, x along its direction and y up. Letters of no colour of their own are
        /// <paramref name="rgb"/>, those coded ByLayer <paramref name="layerRgb"/>.
        /// </summary>
        internal List<DisplayItem2> EditorParts(DxfMText text, CadMTextLayout layout, int rgb, int layerRgb)
        {
            GeoPoint3 at = text.Location;
            GeoVector3 direction = text.ReadingDirection;
            double turn = Math.Atan2(direction.Y, direction.X);
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            var own = new Affine2(cos, -sin, sin, cos, -((cos * at.X) + (sin * at.Y)), (sin * at.X) - (cos * at.Y));
            return MTextParts(
                text,
                layout,
                new Frame(own, _defaultWeight),
                new DisplayStyle(rgb, 0.25, null),
                null,
                null,
                layerRgb
            );
        }

        /// <summary>
        /// The parts an MTEXT is drawn as (<see cref="DisplayText2.Parts"/>): its mask first, its frame, then each run of each
        /// line a text of its own where the layout puts it, in its font (bold and italic faces of a TrueType font), height,
        /// width factor, slant and colour, and the lines under, over and through the runs and of the stacks. Where
        /// <paramref name="below"/> says the MTEXT is seen from below (its normal points down, as MIRROR with MIRRTEXT 1 leaves
        /// it), its lines run down to the other side of its direction and its letters come out mirrored.
        /// </summary>
        private List<DisplayItem2> MTextParts(
            DxfMText text,
            CadMTextLayout layout,
            Frame frame,
            DisplayStyle style,
            string handle,
            string layerName,
            int? layerRgb = null,
            double rotationOffset = 0.0,
            bool below = false
        )
        {
            var parts = new List<DisplayItem2>(layout.Pieces.Count + layout.Strokes.Count + 2);
            Affine2 m = frame.Matrix;
            double scale = m.Scale;
            GeoVector3 direction = text.ReadingDirection;
            double angle = Math.Atan2(direction.Y, direction.X) + rotationOffset;
            double turn = Orient(m, angle, false, below, out bool backward);
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            GeoPoint3 at = text.Location;
            double ox = m.X(at.X, at.Y);
            double oy = m.Y(at.X, at.Y);
            double flip = backward ? -scale : scale;

            // Under a frame that stretches X and Y unevenly (a block inserted 2 along X and 1 along Y) a place of the text's own
            // plane goes through the frame, not through one scale and a turn, and each run is set as OrientStretched says.
            bool stretched = !m.IsSimilarity;
            double ownCos = Math.Cos(angle);
            double ownSin = Math.Sin(angle);

            void Place(double x, double y, out double wx, out double wy)
            {
                if (stretched)
                {
                    double up = below ? -y : y;
                    double vx = (x * ownCos) - (up * ownSin);
                    double vy = (x * ownSin) + (up * ownCos);
                    wx = ox + (m.A * vx) + (m.C * vy);
                    wy = oy + (m.B * vx) + (m.D * vy);
                    return;
                }

                double px = x * flip;
                double py = y * scale;
                wx = ox + (px * cos) - (py * sin);
                wy = oy + (px * sin) + (py * cos);
            }
            DisplayStyle plain = WithPlotStyle(
                PlainStyleOf(style.Rgb, style.LineWeight, style.ColorIndex, style.Alpha),
                style.PlotStyle
            );

            bool framed = text.ShowBorders;

            if (text.BackgroundFill || framed)
            {
                double grow =
                    (
                        (
                            text.BackgroundFill && text.BackgroundScaleFactor > 0.0
                                ? text.BackgroundScaleFactor
                                : FrameFactor
                        ) - 1.0
                    ) * text.TextHeight;

                double[] Ring(double[] box)
                {
                    double x0 = box[0] - grow;
                    double x1 = box[2] + grow;
                    double y0 = box[1] - grow;
                    double y1 = box[3] + grow;
                    Place(x0, y0, out double ax, out double ay);
                    Place(x1, y0, out double bx, out double by);
                    Place(x1, y1, out double cx, out double cy);
                    Place(x0, y1, out double dx, out double dy);
                    return new[] { ax, ay, bx, by, cx, cy, dx, dy };
                }

                if (text.BackgroundFill)
                {
                    DisplayStyle mask = plain;

                    if (!text.UseBackgroundColor)
                    {
                        // ByLayer takes the layer's colour and ByBlock the block's, as the mask of a dimension's words does.
                        ResolveColor(
                            text.BackgroundFillColor,
                            frame,
                            LayerNamed(layerName ?? "0"),
                            out int fillRgb,
                            out int fillIndex
                        );

                        // An editor names no layer and gives the colour of the MTEXT's own.
                        if (layerRgb.HasValue && text.BackgroundFillColor?.IsByLayer != false)
                        {
                            fillRgb = layerRgb.Value;
                            fillIndex = 0;
                        }

                        mask = WithPlotStyle(
                            PlainStyleOf(fillRgb, style.LineWeight, fillIndex, style.Alpha),
                            style.PlotStyle
                        );
                    }

                    // A fill of its own for each column: the rings of one fill would cancel where two columns' masks overlap.
                    foreach (double[] box in layout.MaskBoxes)
                    {
                        parts.Add(
                            new DisplayFill2(new[] { Ring(box) }, text.UseBackgroundColor, mask, handle, layerName)
                        );
                    }
                }

                if (framed)
                {
                    parts.Add(new DisplayPolyline2(Ring(layout.TextBox), true, plain, handle, layerName));
                }
            }

            CadMTextLook last = null;
            DisplayStyle lastStyle = plain;

            foreach (CadMTextLayout.Piece piece in layout.Pieces)
            {
                if (!ReferenceEquals(piece.Look, last))
                {
                    last = piece.Look;
                    lastStyle = StyleForRun(last, style, plain, layerName, layerRgb);
                }

                Place(piece.X, piece.Y, out double wx, out double wy);
                double h = piece.Height * scale;
                double pieceTurn = turn;
                bool pieceBackward = backward;
                double pieceWidthFactor = piece.WidthFactor;
                double slant = piece.Slant;
                double advance = scale;

                if (stretched)
                {
                    pieceTurn = OrientStretched(
                        m,
                        angle,
                        false,
                        below,
                        piece.Slant,
                        out pieceBackward,
                        out double stretchedHeight,
                        out double widthRatio,
                        out slant
                    );
                    h = piece.Height * stretchedHeight;
                    pieceWidthFactor *= widthRatio;
                    advance = stretchedHeight * widthRatio;
                }

                DisplayText2 drawn;

                if (piece.Face.Shx != null)
                {
                    drawn = Text(
                        piece.Face,
                        piece.Text,
                        wx,
                        wy,
                        h,
                        pieceTurn,
                        pieceWidthFactor,
                        0,
                        0,
                        lastStyle,
                        handle,
                        layerName,
                        slant,
                        pieceBackward
                    );
                }
                else
                {
                    // The canvas sets its letters by the em, the layout by the file's capital: the width factor makes the two one width.
                    drawn = new DisplayText2(
                        piece.Text,
                        wx,
                        wy,
                        h,
                        pieceTurn,
                        pieceWidthFactor * piece.Ink.DrawFactor,
                        0,
                        0,
                        lastStyle,
                        handle,
                        layerName,
                        piece.Face.Name,
                        slant,
                        pieceBackward
                    );
                    drawn.IsBold = piece.Bold;
                    drawn.IsItalic = piece.Italic;

                    // The width the layout set the run by, whether its letters come from the file or from the canvas's measure
                    // (a face whose file is not read, a .ttc collection as Gulim is): else the run is picked as 0.6 of its height a letter.
                    if (piece.Advance > 0.0)
                    {
                        drawn.SetMeasure(piece.Advance * advance, 0.0);
                    }
                }

                parts.Add(drawn);
            }

            last = null;

            foreach (CadMTextLayout.Stroke stroke in layout.Strokes)
            {
                if (!ReferenceEquals(stroke.Look, last))
                {
                    last = stroke.Look;
                    lastStyle = StyleForRun(last, style, plain, layerName, layerRgb);
                }

                Place(stroke.X0, stroke.Y0, out double sx0, out double sy0);
                Place(stroke.X1, stroke.Y1, out double sx1, out double sy1);
                parts.Add(new DisplayPolyline2(new[] { sx0, sy0, sx1, sy1 }, false, lastStyle, handle, layerName));
            }

            return parts;
        }

        private DisplayStyle StyleForRun(
            CadMTextLook look,
            DisplayStyle style,
            DisplayStyle plain,
            string layerName,
            int? layerRgb
        )
        {
            int rgb =
                layerRgb.HasValue && look.ColorIndex >= 256 && !look.TrueColor.HasValue
                    ? layerRgb.Value
                    : RgbOf(look, style, layerName);
            int index = IndexOfRun(look, style, layerName, layerRgb);
            return rgb == style.Rgb && index == style.ColorIndex
                ? plain
                : WithPlotStyle(PlainStyleOf(rgb, style.LineWeight, index, style.Alpha), style.PlotStyle);
        }

        /// <summary>The colour index an MTEXT run is set by, as <see cref="RgbOf"/> finds its colour: nought for a true colour, and where an editor gives the layer's colour in place of the layer's own.</summary>
        private int IndexOfRun(CadMTextLook look, DisplayStyle style, string layerName, int? layerRgb)
        {
            if (look.TrueColor.HasValue)
            {
                return 0;
            }

            if (!look.ColorIndex.HasValue || look.ColorIndex.Value == 0)
            {
                return style.ColorIndex;
            }

            if (look.ColorIndex.Value >= 256)
            {
                if (layerRgb.HasValue)
                {
                    return 0;
                }

                LayerState layer = LayerNamed(layerName ?? "0");
                return layer != null ? layer.ColorIndex : style.ColorIndex;
            }

            return IndexOfColor(DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)look.ColorIndex.Value));
        }

        /// <summary>The colour of a run: its true colour or colour of the index, ByLayer the layer's and ByBlock the MTEXT's; the MTEXT's where it gives none.</summary>
        private int RgbOf(CadMTextLook look, DisplayStyle style, string layerName)
        {
            if (look.TrueColor.HasValue)
            {
                return look.TrueColor.Value;
            }

            if (!look.ColorIndex.HasValue || look.ColorIndex.Value == 0)
            {
                return style.Rgb;
            }

            if (look.ColorIndex.Value >= 256)
            {
                LayerState layer = LayerNamed(layerName ?? "0");
                return layer != null ? layer.Rgb : style.Rgb;
            }

            return SafeRgb(DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)look.ColorIndex.Value));
        }

        /// <summary>The face of a font an MTEXT's code switches to, found as a style's font is.</summary>
        private CadFontFace FaceOfFont(string font, bool shx)
        {
            string key = "\\" + (shx ? "F" : "f") + font;

            if (!_fonts.TryGetValue(key, out TextFont found))
            {
                found = new TextFont(shx ? Resolve(font, null, null) : Resolve(null, null, font), 0.0, 1.0);
                _fonts[key] = found;
            }

            return found.Face;
        }

        /// <summary>
        /// The layout an MTEXT was last laid out with, with what it was laid out from: its inputs, the canvas's measure of
        /// letters, and the face each font of its looks came to. A display drawn again from the start (REGEN) makes its faces
        /// again; a face made again of the same font, big font, code page and name draws alike.
        /// </summary>
        internal sealed class KeptLayout
        {
            private Entry _last;

            /// <summary>The layout last made; null until one is.</summary>
            internal Entry Last
            {
                get => Volatile.Read(ref _last);
                set => Volatile.Write(ref _last, value);
            }

            /// <summary>Notes the face a font of a look came to, once a font; null the style's font.</summary>
            internal static void Note(List<Face> faces, string font, bool shx, CadFontFace face)
            {
                foreach (Face noted in faces)
                {
                    if (noted.Shx == shx && string.Equals(noted.Font, font, StringComparison.Ordinal))
                    {
                        return;
                    }
                }

                faces.Add(new Face(font, shx, face));
            }

            /// <summary>A layout and what it was laid out from.</summary>
            internal sealed class Entry
            {
                private readonly CadMTextLayout.Inputs _inputs;
                private readonly Func<string, bool, bool, string, double> _measure;
                private readonly List<Face> _faces;

                internal Entry(
                    CadMTextLayout.Inputs inputs,
                    Func<string, bool, bool, string, double> measure,
                    List<Face> faces,
                    CadMTextLayout layout
                )
                {
                    _inputs = inputs;
                    _measure = measure;
                    _faces = faces;
                    Layout = layout;
                }

                internal CadMTextLayout Layout { get; }

                /// <summary>Whether the layout is the one inputs read since would make, each font of its looks asked of <paramref name="faceOf"/> again.</summary>
                internal bool IsFor(
                    CadMTextLayout.Inputs inputs,
                    Func<string, bool, bool, string, double> measure,
                    Func<string, bool, CadFontFace> faceOf
                )
                {
                    if (!Equals(_measure, measure) || !_inputs.IsSameAs(inputs))
                    {
                        return false;
                    }

                    foreach (Face face in _faces)
                    {
                        CadFontFace now = faceOf(face.Font, face.Shx);

                        if (
                            !ReferenceEquals(now, face.Drawn)
                            && (
                                !string.Equals(now.Name, face.Drawn.Name, StringComparison.Ordinal)
                                || !ReferenceEquals(now.Shx, face.Drawn.Shx)
                                || !ReferenceEquals(now.Big, face.Drawn.Big)
                                || !Equals(now.Page, face.Drawn.Page)
                                || now.Bold != face.Drawn.Bold
                                || now.Italic != face.Drawn.Italic
                            )
                        )
                        {
                            return false;
                        }
                    }

                    return true;
                }
            }

            /// <summary>A font of a look, null the style's, and the face it came to.</summary>
            internal sealed class Face
            {
                internal Face(string font, bool shx, CadFontFace drawn)
                {
                    Font = font;
                    Shx = shx;
                    Drawn = drawn;
                }

                internal string Font { get; }

                internal bool Shx { get; }

                internal CadFontFace Drawn { get; }
            }
        }
    }
}
