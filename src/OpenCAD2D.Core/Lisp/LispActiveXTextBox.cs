using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>textbox</c>, which AutoCAD has before <c>vl-load-com</c>: the box of a text's words in the document's fonts, as
    /// AutoCAD 2021 takes it, the ink of the letters of a TrueType font and the strokes and lines of an SHX one, and a box
    /// of nothing for spaces alone.
    /// </summary>
    internal sealed partial class LispActiveX
    {
        private void RegisterTextBox() => Lisp.Define("TEXTBOX", 1, 1, a => Lisp.OnOwner(() => TextBox(a[0])));

        /// <summary>
        /// <c>(textbox elist)</c> of a TEXT, ATTRIB, ATTDEF or MTEXT (AutoCAD 2021, GUI g2, probe3-details and probe8-r19-r112):
        /// the lower left and upper right corners of its words (an ATTDEF's tag, group 2) as though it stood unturned at its
        /// insertion point, relative to that point. Respects group overrides in <paramref name="list"/> and finds entities inside
        /// block definitions as well as model and paper space. Non-lists throw <c>bad argument type: consp</c>; lists with
        /// invalid DXF groups throw <c>bad DXF group</c>.
        /// </summary>
        private object TextBox(object list)
        {
            if (!(list is LispCons))
            {
                throw LispInterpreter.TypeError("consp", list);
            }

            if (!LispEntityData.TryRead(list, out List<KeyValuePair<int, object>> groups))
            {
                object cell = list;

                while (cell is LispCons item)
                {
                    if (!(item.Car is LispCons pair) || !(pair.Car is int))
                    {
                        throw new LispException("bad DXF group: " + LispInterpreter.Print(item.Car, true));
                    }

                    if (!LispEntityData.TryRead(new LispCons(item.Car, null), out _))
                    {
                        throw new LispException("bad DXF group: " + LispInterpreter.Print(item.Car, true));
                    }

                    cell = item.Cdr;
                }

                throw new LispException("bad DXF group: " + LispInterpreter.Print(cell, true));
            }

            GeoPoint3 at;
            DxfDBText copy;
            int generationFlags = 0;

            if (groups.Where(g => g.Key == -1).Select(g => g.Value).FirstOrDefault() is LispEntityName name)
            {
                string handle = State.Resolve(name.Handle);
                DxfItem found = LispDrawing.FindItem(Document, handle);

                if (found == null || IsNonEntityObject(handle, found))
                {
                    return null;
                }

                DxfEntity entity = DxfEntity.Of(found);

                // The words are measured on a copy turned back to nought with any alist overrides applied, as the entity is not touched.
                // AutoCAD 2021 returns nil for MTEXT (03a-mtext-format.txt:73).
                try
                {
                    if (entity?.Clone() is DxfDBText text)
                    {
                        generationFlags = (text.IsMirroredInX ? 2 : 0) | (text.IsMirroredInY ? 4 : 0);
                        ApplyTextOverrides(text, groups, ref generationFlags);
                        NormalizeForTextBox(text);
                        copy = text;
                        at = GeoPoint3.Origin;
                    }
                    else
                    {
                        return null;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    return null;
                }
            }
            else if (!TryBuildSyntheticText(groups, out copy, out at, out generationFlags))
            {
                return null;
            }

            // AutoCAD 2021 boxes the ink, not the pen's run GeometricExtents gives of a TrueType font, and measures words of
            // spaces alone as nothing.
            if (!TryMeasureInk(Document, copy, out GeoAabb3 box))
            {
                // The drawing's font entities measure no font of symbols and no words with a letter their TrueType font
                // lacks, of which AutoCAD 2021 gives a box: those are measured as the picture is.
                if (
                    !TryMeasureBox(Document, copy, out box)
                    && !(
                        Document.IsTrueTypeText(copy)
                        && TryMeasureTextLocalBox(Document, PlainText(copy), out box, out _, out _, out _)
                    )
                )
                {
                    return null;
                }
            }

            double minX = box.Min.X - at.X;
            double minY = box.Min.Y - at.Y;
            double minZ = box.Min.Z - at.Z;
            double maxX = box.Max.X - at.X;
            double maxY = box.Max.Y - at.Y;
            double maxZ = box.Max.Z - at.Z;

            // Group 71 flags: 2 = backwards (reflected across X=0), 4 = upside-down (reflected across Y=0) (AutoCAD 2021, 05a-textbox-mtext-edges.txt:50-66).
            if ((generationFlags & 2) != 0)
            {
                double x0 = -maxX;
                double x1 = -minX;
                minX = x0;
                maxX = x1;
            }

            if ((generationFlags & 4) != 0)
            {
                double y0 = -maxY;
                double y1 = -minY;
                minY = y0;
                maxY = y1;
            }

            return LispInterpreter.ListOf(
                new object[]
                {
                    LispInterpreter.ListOf(new object[] { minX + 0.0, minY + 0.0, minZ + 0.0 }),
                    LispInterpreter.ListOf(new object[] { maxX + 0.0, maxY + 0.0, maxZ + 0.0 }),
                }
            );
        }

        /// <summary>
        /// The box <c>(textbox)</c> gives of a TEXT of a TrueType font, of its words standing unturned and written forward at
        /// the origin, its insertion point: "AB" 5 high of arial.ttf is (-0.01, 0) to (8.95, 5). False for words an SHX font
        /// draws, and where the font's letters are not read.
        /// </summary>
        internal static bool TryMeasureTrueTypeInk(CadDocument document, DxfDBText text, out GeoAabb3 box)
        {
            box = default;

            if (!document.IsTrueTypeText(text) || !(text.Clone() is DxfDBText level))
            {
                return false;
            }

            NormalizeForTextBox(level);
            return TryMeasureInk(document, level, out box) && box.Max.X > box.Min.X;
        }

        /// <summary>
        /// The box <c>(textbox)</c> gives of a TEXT of any font: of its words standing unturned and written forward at the
        /// origin, its insertion point, the oblique angle kept. False where nothing with a width is measured.
        /// </summary>
        internal static bool TryMeasureStandingBox(CadDocument document, DxfDBText text, out GeoAabb3 box)
        {
            box = default;

            if (!(text.Clone() is DxfDBText level))
            {
                return false;
            }

            NormalizeForTextBox(level);
            return (TryMeasureInk(document, level, out box) || TryMeasureBox(document, level, out box))
                && box.Max.X > box.Min.X;
        }

        // What textbox gives of words standing unturned at the origin, where it is not the library's GeometricExtents: the box
        // of the ink of a TrueType font's letters without the spaces at either end (AutoCAD 2021: " AB " of arial.ttf 5 high
        // from -0.0102 to 8.9461, as "AB"), from the left of the first letter to the right of the last, the four corners
        // leaned by the oblique angle; of an SHX font's letters leaned
        // point by point, with the lines of %%u, %%o and %%k; nought for spaces alone. False where the library's box is it,
        // or where no font is read.
        private static bool TryMeasureInk(CadDocument document, DxfDBText text, out GeoAabb3 box)
        {
            box = default;

            if (
                (text is DxfAttributeReference { IsMTextAttribute: true })
                || (text is DxfAttributeDefinition { IsMTextAttributeDefinition: true })
                || !document.Database.TextStyleTable.Has(text.TextStyleName)
            )
            {
                return false;
            }

            DxfTextStyleTableRecord style = document.Database.TextStyleTable[text.TextStyleName];
            string words = text.TextString;

            if (style.IsVertical)
            {
                return false;
            }

            if (document.IsTrueTypeText(text))
            {
                CadFontFace face = document.FaceOfStyle(text.TextStyleName);
                DxfTrueTypeFont file = CadTextInk.Of(face, face.Bold, face.Italic).TrueType;
                return file != null && TryMeasureLetters(text, file, face, words, out box);
            }

            using (new MeasuringScope(document))
            {
                DxfFonts.Big big = null;
                DxfFont font = document.Database.Fonts?.FontOf(style, out big);

                if (!(font is DxfShxFont))
                {
                    return false;
                }

                bool plain = words.IndexOf("%%", StringComparison.Ordinal) < 0 && text.Oblique == 0.0;

                if (plain && words.Trim(' ').Length > 0)
                {
                    return false;
                }

                // Words the style's font draws all by itself are measured as with no big font beside it.
                return DxfFonts.HasBigLetter(font, big, words)
                    ? TryMeasureStrokes(document, text, out box)
                    : TryMeasureLetters(text, font, null, words, out box);
            }
        }

        // Words with letters of a big font, boxed by the strokes they are drawn with: leaned point by point as AutoCAD 2021
        // boxes them, the lines of %%u, %%o and %%k among them. False where nothing of them is drawn.
        private static bool TryMeasureStrokes(CadDocument document, DxfDBText text, out GeoAabb3 box)
        {
            box = default;
            string words = DisplayBuilder.DecodeDbText(text.TextString, out byte[] marks);
            CadFontFace face = document.FaceOfStyle(text.TextStyleName);

            if (face.Shx == null)
            {
                return false;
            }

            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;

            foreach (
                double[] stroke in ShxText.Strokes(
                    face,
                    words,
                    0.0,
                    0.0,
                    text.Height,
                    0.0,
                    text.WidthFactor,
                    0,
                    0,
                    text.Oblique,
                    false,
                    0.0,
                    out _,
                    marks
                )
            )
            {
                for (int i = 0; i + 1 < stroke.Length; i += 2)
                {
                    minX = Math.Min(minX, stroke[i]);
                    maxX = Math.Max(maxX, stroke[i]);
                    minY = Math.Min(minY, stroke[i + 1]);
                    maxY = Math.Max(maxY, stroke[i + 1]);
                }
            }

            if (!(minX <= maxX))
            {
                return false;
            }

            box = new GeoAabb3(new GeoPoint3(minX, minY, 0.0), new GeoPoint3(maxX, maxY, 0.0));
            return true;
        }

        // The letters of TEXT words one by one, its %% codes read as the library reads them (DxfFonts.Text), and the box of
        // their ink. A letter a TrueType font lacks is boxed from the pen to the pen past it, as high as the font's glyph for a
        // missing letter (.notdef), as AutoCAD 2021 boxes it: arial.ttf 5 high gives U+2205 (0, 0) to (5.2387, 4.3656). The
        // face is given for a TrueType font, null for an SHX one, whose lines under and over letters are boxed.
        private static bool TryMeasureLetters(
            DxfDBText text,
            DxfFont font,
            CadFontFace face,
            string words,
            out GeoAabb3 box
        )
        {
            box = default;
            bool strokes = face == null;
            double height = text.Height;
            double widthFactor = text.WidthFactor;
            double slant = Math.Tan(text.Oblique);
            var numbers = new List<KeyValuePair<int, int>>();
            int marks = 0;
            int i = 0;

            while (i < words.Length)
            {
                int number;

                if (words[i] == '%' && i + 1 < words.Length && words[i + 1] == '%')
                {
                    if (i + 2 >= words.Length)
                    {
                        break;
                    }

                    char code = char.ToLowerInvariant(words[i + 2]);
                    int mark =
                        code == 'u' ? 1
                        : code == 'k' ? 2
                        : code == 'o' ? 4
                        : 0;

                    if (mark != 0)
                    {
                        marks ^= mark;
                        i += 3;
                        continue;
                    }

                    if (code == 'c' || code == 'd' || code == 'p' || code == '%')
                    {
                        bool unicode = !(font is DxfShxFont shx) || shx.IsUnifont;
                        number =
                            code == '%' ? '%'
                            : code == 'd' ? (unicode ? 0xB0 : 127)
                            : code == 'p' ? (unicode ? 0xB1 : 128)
                            : !strokes && ((DxfTrueTypeFont)font).TextGlyphOf(0x2205) == null ? 0xD8
                            : unicode ? 0x2205
                            : 129;
                        i += 3;
                    }
                    else if (DxfReader.TryReadControlCodeNumber(words, i, out number, out int consumed))
                    {
                        i += consumed;

                        if (number == 0 && strokes)
                        {
                            continue;
                        }
                    }
                    else
                    {
                        i += 2;
                        continue;
                    }
                }
                else
                {
                    number = CadTextInk.CodePointAt(words, i, out int units);
                    i += units;
                }

                numbers.Add(new KeyValuePair<int, int>(number, marks));
            }

            int from = 0;
            int to = numbers.Count;

            // TrueType: the spaces at either end are as if they were not there.
            while (!strokes && from < to && numbers[from].Key == ' ')
            {
                from++;
            }

            while (!strokes && to > from && numbers[to - 1].Key == ' ')
            {
                to--;
            }

            var line = new DxfTextLine(font);
            bool lined = false;
            bool first = true;
            double start = 0.0;
            double end = 0.0;

            for (int k = from; k < to; k++)
            {
                int number = numbers[k].Key;
                double pen = line.Advance;

                DxfFont.Glyph glyph = null;

                if (!line.Add(number, widthFactor, height, false, slant: strokes ? slant : 0.0))
                {
                    if (!TryMissingLetter((DxfTrueTypeFont)font, face, number, out glyph))
                    {
                        return false;
                    }

                    line.Add(font, glyph, number, widthFactor, height);
                }
                else if (
                    !strokes
                    && font.GlyphOf(number) == null
                    && ((DxfTrueTypeFont)font).TextGlyphOf(number) is DxfFont.Glyph linked
                )
                {
                    // A letter of a font linked to the face is boxed as one the face lacks, from the pen to the pen past it:
                    // "%%c" of tahoma.ttf 100 high is (0, 0) to (68.771, 60.175).
                    glyph = new DxfFont.Glyph(linked.Advance, new[] { 0.0, linked.Advance }, linked.Ys);
                }

                // The sides of a TrueType box are those of the first and the last letter with ink, not of one that reaches
                // farther: "f." of timesi.ttf ends at its dot, though the f reaches past it.
                if (!strokes && (glyph ?? font.GlyphOf(number)) is DxfFont.Glyph drawn && drawn.HasInk)
                {
                    double across = height * widthFactor / font.Above;
                    start = first ? pen + (across * drawn.Xs.Min()) : start;
                    end = pen + (across * drawn.Xs.Max());
                    first = false;
                }

                if (!strokes || numbers[k].Value == 0)
                {
                    continue;
                }

                // The lines of %%u, %%k and %%o: along the pens of the letters, 0.15 of the height left of them (ShxText).
                double shift = 0.15 * height * widthFactor;

                foreach (int mark in new[] { 1, 2, 4 })
                {
                    if ((numbers[k].Value & mark) == 0)
                    {
                        continue;
                    }

                    double y =
                        (
                            mark == 1 ? -0.2
                            : mark == 2 ? 0.5
                            : 1.2
                        ) * height;
                    line.Dot(pen - shift + (y * slant), y);
                    line.Dot(line.Advance - shift + (y * slant), y);
                    lined = true;
                }
            }

            // Words that are lined and end in a space reach to their last pen.
            if (lined && line.EndsWithSpace)
            {
                line.Dot(line.Advance, 0.0);
            }

            if (!line.HasInk)
            {
                box = new GeoAabb3(GeoPoint3.Origin, GeoPoint3.Origin);
                return true;
            }

            // A TrueType font's box leans by its corners.
            double lean = strokes ? 0.0 : slant;
            double low = line.InkBottom * lean;
            double high = line.InkTop * lean;
            box = new GeoAabb3(
                new GeoPoint3((strokes ? line.InkLeft : start) + Math.Min(low, high), line.InkBottom, 0.0),
                new GeoPoint3((strokes ? line.InkRight : end) + Math.Max(low, high), line.InkTop, 0.0)
            );
            return true;
        }

        // The box of a letter the font lacks, in the font's units: Chinese, Japanese and Korean letters, which Windows draws
        // from another font, move the pen by an em (AutoCAD's 6.89 for U+4E2D of arial.ttf 5 high, an em 6.98); symbols and
        // private letters, and every letter of a font of symbols, by the advance of the glyph for a missing letter. False for
        // the letters of other scripts, whose width is that of the font Windows links, which is not known here.
        private static bool TryMissingLetter(
            DxfTrueTypeFont font,
            CadFontFace face,
            int number,
            out DxfFont.Glyph missing
        )
        {
            missing = null;
            bool wide =
                !font.IsSymbols
                && (
                    (number >= 0x2E80 && number <= 0x9FFF)
                    || (number >= 0xAC00 && number <= 0xD7AF)
                    || (number >= 0xF900 && number <= 0xFAFF)
                    || (number >= 0xFF00 && number <= 0xFF60)
                    || number >= 0x20000
                );
            bool symbol = (number >= 0x2000 && number < 0x2E80) || (number >= 0xE000 && number <= 0xF8FF);

            if (!wide && !symbol && !font.IsSymbols)
            {
                return false;
            }

            string path = CadTrueTypeFonts.FaceFileOf(face.Name, face.Bold, face.Italic, out int index);
            CadFontMetrics metrics = path == null ? null : CadFontMetrics.OfFace(path, index);

            if (metrics == null)
            {
                return false;
            }

            double advance = (wide ? 1.0 : metrics.NotdefAdvance) * metrics.UnitsPerEm;
            double top = metrics.NotdefTop * metrics.UnitsPerEm;
            missing = new DxfFont.Glyph(advance, new[] { 0.0, advance }, new[] { 0.0, top });
            return true;
        }

        /// <summary>
        /// Measures the tight glyph/ink extents of a prepared (unrotated) TEXT or MTEXT copy inside
        /// <see cref="MeasuringScope"/>, shared by AutoLISP <c>(textbox)</c> and HATCH text-island detection.
        /// </summary>
        internal static bool TryMeasureBox(CadDocument document, DxfEntity copy, out GeoAabb3 box)
        {
            box = default;

            try
            {
                using (new MeasuringScope(document))
                {
                    box = copy.GeometricExtents;
                }
            }
            catch (InvalidOperationException)
            {
                return false;
            }

            return !box.IsEmpty && (box.Max - box.Min).Length > Tolerance.Default.EqualPoint;
        }

        /// <summary>
        /// Measures the unrotated bounding box of a <see cref="DxfDBText"/> or <see cref="DxfMText"/> (including copies
        /// exploded out of blocks) in the entity's local frame around <paramref name="pivot"/>, reusing the exact font
        /// measurement of <c>(textbox)</c>. The box turned by <paramref name="angle"/> about the pivot is where the words
        /// lie in the plan: of words mirrored there, normal (0, 0, -1), it is measured as of the upright ones and turned over
        /// the line they run along.
        /// </summary>
        internal static bool TryMeasureTextLocalBox(
            CadDocument document,
            DxfEntity entity,
            out GeoAabb3 box,
            out GeoPoint2 pivot,
            out double angle,
            out double height
        )
        {
            if (
                !(entity is DxfDBText && CadMTextEdit.FacesDown(((DxfDBText)entity).Normal))
                && !(entity is DxfMText && CadMTextEdit.FacesDown(((DxfMText)entity).Normal))
            )
            {
                return TryMeasureSeenFromAbove(document, entity, out box, out pivot, out angle, out height);
            }

            box = default;
            pivot = default;
            angle = 0.0;
            height = 0.0;
            DxfEntity upright;
            double turn;

            try
            {
                upright = DxfEntity.Of(document.Database.File.CopyOf(entity.Item));

                if (entity is DxfDBText text)
                {
                    bool spans =
                        text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                        || text.HorizontalMode == DxfTextHorizontalMode.TextFit;
                    bool useAlign =
                        !spans
                        && (
                            text.HorizontalMode != DxfTextHorizontalMode.TextLeft
                            || text.VerticalMode != DxfTextVerticalMode.TextBase
                        );
                    GeoPoint3 anchor = useAlign ? text.AlignmentPoint : text.Position;
                    turn = spans
                        ? Math.Atan2(text.AlignmentPoint.Y - text.Position.Y, text.AlignmentPoint.X - text.Position.X)
                        : Math.PI - text.Rotation;
                    double cos = Math.Cos(turn);
                    double sin = Math.Sin(turn);

                    // A point as far along the words and above them from the anchor, the words level and upright.
                    GeoPoint3 Level(GeoPoint3 p)
                    {
                        double dx = p.X - anchor.X;
                        double dy = p.Y - anchor.Y;
                        return new GeoPoint3(anchor.X + dx * cos + dy * sin, anchor.Y + dx * sin - dy * cos, p.Z);
                    }

                    GeoPoint3 position = Level(text.Position);
                    GeoPoint3 alignment = Level(text.AlignmentPoint);
                    var level = (DxfDBText)upright;
                    level.Normal = GeoVector3.ZAxis;
                    level.Rotation = 0.0;
                    level.Position = position;

                    if (spans || useAlign)
                    {
                        level.AlignmentPoint = alignment;
                    }
                }
                else
                {
                    var mtext = (DxfMText)entity;
                    turn = Math.Atan2(mtext.ReadingDirection.Y, mtext.ReadingDirection.X);
                    var level = (DxfMText)upright;
                    level.Normal = GeoVector3.ZAxis;
                    level.Location = mtext.Location;
                    level.Direction = GeoVector3.XAxis;
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return false;
            }

            if (!TryMeasureSeenFromAbove(document, upright, out GeoAabb3 above, out pivot, out _, out height))
            {
                return false;
            }

            angle = turn;
            box = new GeoAabb3(
                new GeoPoint3(above.Min.X, 2.0 * pivot.Y - above.Max.Y, above.Min.Z),
                new GeoPoint3(above.Max.X, 2.0 * pivot.Y - above.Min.Y, above.Max.Z)
            );
            return true;
        }

        /// <summary>What <see cref="TryMeasureTextLocalBox"/> measures of words that are not mirrored in the plan.</summary>
        private static bool TryMeasureSeenFromAbove(
            CadDocument document,
            DxfEntity entity,
            out GeoAabb3 box,
            out GeoPoint2 pivot,
            out double angle,
            out double height
        )
        {
            box = default;
            pivot = default;
            angle = 0.0;
            height = 0.0;

            DxfEntity copy;

            try
            {
                if (entity is DxfDBText held)
                {
                    DxfDBText text = CadDefinitionWords.Shown(held);

                    if (string.IsNullOrWhiteSpace(text.TextString) || !(text.Height > 0.0))
                    {
                        return false;
                    }

                    height = text.Height;

                    if (
                        text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                        || text.HorizontalMode == DxfTextHorizontalMode.TextFit
                    )
                    {
                        pivot = new GeoPoint2(text.Position.X, text.Position.Y);
                        angle = Math.Atan2(
                            text.AlignmentPoint.Y - text.Position.Y,
                            text.AlignmentPoint.X - text.Position.X
                        );
                    }
                    else
                    {
                        bool useAlign =
                            text.HorizontalMode != DxfTextHorizontalMode.TextLeft
                            || text.VerticalMode != DxfTextVerticalMode.TextBase;
                        GeoPoint3 anchor = useAlign ? text.AlignmentPoint : text.Position;
                        pivot = new GeoPoint2(anchor.X, anchor.Y);
                        angle = text.Rotation;
                    }

                    copy = DxfEntity.Of(document.Database.File.CopyOf(text.Item));

                    if (Math.Abs(angle) > 1E-12)
                    {
                        copy.TransformBy(
                            GeoTransform3.RotationAxis(new GeoPoint3(pivot.X, pivot.Y, 0.0), GeoVector3.ZAxis, -angle)
                        );
                    }
                }
                else if (entity is DxfMText mtext)
                {
                    if (string.IsNullOrWhiteSpace(mtext.Contents) || !(mtext.TextHeight > 0.0))
                    {
                        return false;
                    }

                    height = mtext.TextHeight;
                    pivot = new GeoPoint2(mtext.Location.X, mtext.Location.Y);
                    angle = mtext.Rotation;
                    copy = DxfEntity.Of(document.Database.File.CopyOf(mtext.Item));

                    if (copy is DxfMText copyMText && Math.Abs(angle) > 1E-12)
                    {
                        copyMText.Rotation = 0.0;
                    }
                }
                else
                {
                    return false;
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return false;
            }

            if (TryMeasureBox(document, copy, out box))
            {
                return true;
            }

            // When no external SHX font file is on disk, GeometricExtents collapses to a single point;
            // fall back to the document's built-in font measurers (TextInk / TextInkHeight / TextWidth / LayoutOf).
            if (entity is DxfDBText fallbackText)
            {
                bool verticalStyle = document.IsVerticalShxText(fallbackText);
                double left;
                double right;

                if (verticalStyle)
                {
                    if (
                        !document.VerticalShxLocalBox(
                            fallbackText,
                            out left,
                            out right,
                            out double vBottom,
                            out double vTop
                        )
                    )
                    {
                        double width = document.TextWidth(fallbackText);

                        if (!(width > 0.0))
                        {
                            return false;
                        }

                        left = -width / 2.0;
                        right = width / 2.0;
                        vBottom = -height;
                        vTop = 0.0;

                        if (
                            fallbackText.HorizontalMode == DxfTextHorizontalMode.TextCenter
                            || fallbackText.HorizontalMode == DxfTextHorizontalMode.TextMid
                        )
                        {
                            double mid = (vBottom + vTop) / 2.0;
                            vBottom -= mid;
                            vTop -= mid;
                        }
                        else if (fallbackText.HorizontalMode == DxfTextHorizontalMode.TextRight)
                        {
                            double shift = vBottom;
                            vBottom -= shift;
                            vTop -= shift;
                        }
                    }

                    if (fallbackText.IsMirroredInX)
                    {
                        double x0 = -right;
                        right = -left;
                        left = x0;
                    }

                    if (fallbackText.IsMirroredInY)
                    {
                        double y0 = -vTop;
                        vTop = -vBottom;
                        vBottom = y0;
                    }

                    box = new GeoAabb3(
                        new GeoPoint3(pivot.X + left, pivot.Y + vBottom, 0.0),
                        new GeoPoint3(pivot.X + right, pivot.Y + vTop, 0.0)
                    );
                    return true;
                }

                if (
                    fallbackText.HorizontalMode == DxfTextHorizontalMode.TextAlign
                    || fallbackText.HorizontalMode == DxfTextHorizontalMode.TextFit
                )
                {
                    double dx = fallbackText.AlignmentPoint.X - fallbackText.Position.X;
                    double dy = fallbackText.AlignmentPoint.Y - fallbackText.Position.Y;
                    left = 0.0;
                    right = Math.Sqrt(dx * dx + dy * dy);
                }
                else if (!document.TextInk(fallbackText, out _, out left, out right) || right <= left)
                {
                    double width = document.TextWidth(fallbackText);

                    if (!(width > 0.0))
                    {
                        return false;
                    }

                    if (
                        fallbackText.HorizontalMode == DxfTextHorizontalMode.TextCenter
                        || fallbackText.HorizontalMode == DxfTextHorizontalMode.TextMid
                    )
                    {
                        left = -width / 2.0;
                        right = width / 2.0;
                    }
                    else if (fallbackText.HorizontalMode == DxfTextHorizontalMode.TextRight)
                    {
                        left = -width;
                        right = 0.0;
                    }
                    else
                    {
                        left = 0.0;
                        right = width;
                    }
                }

                if (!document.TextInkHeight(fallbackText, out double bottom, out double top) || top <= bottom)
                {
                    bottom = 0.0;
                    top = height;
                }

                if (fallbackText.VerticalMode == DxfTextVerticalMode.TextTop)
                {
                    double shift = top;
                    bottom -= shift;
                    top -= shift;
                }
                else if (
                    fallbackText.VerticalMode == DxfTextVerticalMode.TextVerticalMid
                    || fallbackText.HorizontalMode == DxfTextHorizontalMode.TextMid
                )
                {
                    double mid = (bottom + top) / 2.0;
                    bottom -= mid;
                    top -= mid;
                }

                box = new GeoAabb3(
                    new GeoPoint3(pivot.X + left, pivot.Y + bottom, 0.0),
                    new GeoPoint3(pivot.X + right, pivot.Y + top, 0.0)
                );
                return true;
            }

            if (entity is DxfMText fallbackMText)
            {
                CadMTextLayout layout = document.LayoutOf(fallbackMText);
                double[] tb =
                    layout?.Ink != null
                    && layout.Ink.Length >= 4
                    && layout.Ink[2] > layout.Ink[0]
                    && layout.Ink[3] > layout.Ink[1]
                        ? layout.Ink
                        : layout?.TextBox;

                if (tb == null || tb.Length < 4 || tb[2] <= tb[0] || tb[3] <= tb[1])
                {
                    return false;
                }

                box = new GeoAabb3(
                    new GeoPoint3(pivot.X + tb[0], pivot.Y + tb[1], 0.0),
                    new GeoPoint3(pivot.X + tb[2], pivot.Y + tb[3], 0.0)
                );
                return true;
            }

            return false;
        }

        // The words to be measured as a plain text of the same look. The picture of an attribute definition is of its tag, which
        // takes no space, where the words to be measured, a list's tag, may have one.
        private DxfDBText PlainText(DxfDBText words)
        {
            if (!(words is DxfAttributeDefinition))
            {
                return words;
            }

            var plain = (DxfDBText)DxfEntity.Of(Document.Database.File.CopyOf(new DxfDBText().Item));
            plain.TextString = words.TextString;
            plain.Height = words.Height;
            plain.TextStyleName = words.TextStyleName;
            plain.WidthFactor = words.WidthFactor;
            plain.Oblique = words.Oblique;
            plain.Normal = words.Normal;
            plain.Position = words.Position;
            return plain;
        }

        private static void NormalizeForTextBox(DxfDBText text)
        {
            text.Rotation = 0.0;
            text.IsMirroredInX = false;
            text.IsMirroredInY = false;
            text.HorizontalMode = DxfTextHorizontalMode.TextLeft;
            text.VerticalMode = DxfTextVerticalMode.TextBase;
            text.Position = GeoPoint3.Origin;
        }

        private bool TryBuildSyntheticText(
            List<KeyValuePair<int, object>> groups,
            out DxfDBText copy,
            out GeoPoint3 at,
            out int generationFlags
        )
        {
            copy = null;
            at = GeoPoint3.Origin;
            generationFlags = 0;
            string kind = null;
            string explicitStyle = null;

            foreach (KeyValuePair<int, object> group in groups)
            {
                if (group.Key == 0 && group.Value is string typeName)
                {
                    kind = typeName.Trim().ToUpperInvariant();
                }
                else if (group.Key == 7 && group.Value is string styleName)
                {
                    explicitStyle = styleName;
                }
            }

            if (explicitStyle != null && !Document.Database.TextStyleTable.Has(explicitStyle))
            {
                return false;
            }

            if (kind != null && kind != "TEXT" && kind != "ATTRIB" && kind != "ATTDEF")
            {
                return false;
            }

            double defaultHeight = Document.Database.Textsize > 0.0 ? Document.Database.Textsize : 2.5;
            string defaultStyle = Document.Database.Textstyle;

            if (string.IsNullOrEmpty(defaultStyle) || !Document.Database.TextStyleTable.Has(defaultStyle))
            {
                defaultStyle = "Standard";
            }

            try
            {
                DxfDBText template = kind == "ATTDEF" ? (DxfDBText)new DxfAttributeDefinition() : new DxfDBText();
                var text = (DxfDBText)DxfEntity.Of(Document.Database.File.CopyOf(template.Item));
                text.Height = defaultHeight;
                text.TextStyleName = defaultStyle;
                ApplyTextOverrides(text, groups, ref generationFlags);

                if (string.IsNullOrEmpty(text.TextString))
                {
                    return false;
                }

                NormalizeForTextBox(text);
                copy = text;
                at = GeoPoint3.Origin;
                return true;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return false;
            }
        }

        private void ApplyTextOverrides(DxfDBText text, List<KeyValuePair<int, object>> groups, ref int generationFlags)
        {
            // AutoCAD 2021 (probe8-r19-r112): textbox on an ATTDEF measures its tag (group 2), not its default value (group 1).
            bool isAttDef = text is DxfAttributeDefinition;
            string tag = text is DxfAttributeDefinition attdef ? attdef.Tag : null;

            foreach (KeyValuePair<int, object> group in groups)
            {
                switch (group.Key)
                {
                    case 1 when !isAttDef && group.Value is string words:
                        text.TextString = words;
                        break;
                    case 2 when isAttDef && group.Value is string tagWords:
                        tag = tagWords;
                        break;
                    case 40 when TryFiniteDouble(group.Value, out double height) && height > 0.0:
                        text.Height = height;
                        break;
                    case 41 when TryFiniteDouble(group.Value, out double width) && width > 0.0:
                        text.WidthFactor = width;
                        break;
                    case 51 when TryFiniteDouble(group.Value, out double oblique):
                        text.Oblique = oblique;
                        break;
                    case 7 when group.Value is string style && Document.Database.TextStyleTable.Has(style):
                        text.TextStyleName = Document.Database.TextStyleTable[style].Name;
                        break;
                    case 71 when TryFiniteDouble(group.Value, out double flags):
                        generationFlags = (int)flags;
                        break;
                }
            }

            if (isAttDef)
            {
                text.TextString = tag ?? string.Empty;
            }
        }

        private static bool TryFiniteDouble(object value, out double number)
        {
            number =
                value is double real ? real
                : value is int whole ? whole
                : double.NaN;
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }
    }
}
