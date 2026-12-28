using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The words of an MTEXT laid out as AutoCAD 2021 lays them, in the MTEXT's own frame: its location at nought, x along its
    /// direction and y up. What is drawn, picked, gripped and exploded reads this one layout.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Wrapping. A line breaks at spaces only, never after a hyphen, and a word longer than the width stays whole. A word moves
    /// down when the pen at its start and its ink, taken from its own left edge, go past the width; one that ends on it stays.
    /// The spaces at a break are dropped; those inside a line are kept; a hard space (<c>\~</c>) joins its neighbours. A stack
    /// is one word. A width of nought never wraps, and the box is then as wide as the widest line.
    /// </para>
    /// <para>
    /// Across. A line is set by its ink: its first ink at the left edge, its ink centred, or its last ink at the right edge, as
    /// the paragraph says (<c>\pxqc;</c>) or, where it says nothing, as the attachment does. The left edge is the paragraph's
    /// left indent, with the first-line indent on its first line; the right edge the width less the right indent. A justified
    /// line shares what is left over its spaces, but for the paragraph's last; a distributed one after every letter. A tab
    /// moves the pen to the next stop, those of the paragraph and then every four heights of the MTEXT, and the next word
    /// starts, is centred or ends there, or has its decimal point there.
    /// </para>
    /// <para>
    /// Down, "at least" (H the MTEXT's height, f its factor). The first baseline lies the line's top below the top of the
    /// box, the top the greater of its tallest letters' height and their ink; each next line's top lies f times (the box of
    /// the line before, its top and a third of its tallest height, and H / 3) below the top before. Lines of plain letters are
    /// f * 5/3 * H apart, and a taller run pushes its line and the next apart. "Exactly": the first baseline lies H below
    /// the top and the baselines f * 5/3 * H apart whatever the letters. A paragraph may multiply the pitch
    /// (<c>\pxsm2;</c>), fix it (<c>\pxse2;</c>) or bound it from below (<c>\pxsa2;</c>), and stand apart from its
    /// neighbours (<c>\pxb1,a1;</c>).
    /// </para>
    /// <para>
    /// A stack (<c>\S1/2;</c>) is drawn at the height of its run, each part as high as its ink from bottom to top (digits
    /// the height, a hyphen an eighth of it): the lower part on the baseline, the upper part its height and a third of the
    /// run's above it and a bar a sixth above the lower part, as wide as the wider part, both centred on it; a tolerance
    /// (<c>^</c>) the same without the bar, both at the left; a diagonal fraction (<c>#</c>) the upper part raised the
    /// lower part's height, a gap of a third and the lower part on the baseline, with a stroke two heights long leaning
    /// 55 degrees between them.
    /// </para>
    /// <para>
    /// Columns stand a width and a gutter apart. A line stays in its column while its baseline and the ink below it come
    /// inside the column's height; a column break (<c>\N</c>) starts the next. The last of a fixed number takes the rest.
    /// </para>
    /// </remarks>
    internal sealed class CadMTextLayout
    {
        // How far past its ink a stack moves the pen. In an SHX font, AutoCAD 2021 takes the right bearing of the font's 0, one
        // number a font: 2/6 of the height in txt and monotxt, 6/21 in simplex and italic, 3/21 in romans, romand and gdt,
        // 2/21 in gothice, 1.49 of 10 in isocp, a tenth in opencad2d.shx (\SH/H;H 10 high is 12.0 wide); it follows the width
        // factor. A seventh of the height where the font has no 0. A fifteenth in a TrueType one, as AutoCAD sets Arial.
        private const double StackGapShx = 1.0 / 7.0;
        private const double StackGapTrueType = 1.0 / 15.0;

        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<Stroke> _strokes = new List<Stroke>();

        private CadMTextLayout() { }

        /// <summary>The most columns a layout lays out: a drawing that names more (a DXF with a column count of 2 147 483 647) is laid out in this many, not looped over.</summary>
        internal const int MaxColumns = 1000;

        /// <summary>How many columns an MTEXT of static columns or columns of their own heights is laid out in: its column count, 1 at least and <see cref="MaxColumns"/> at most.</summary>
        /// <param name="columnCount">The MTEXT's column count.</param>
        /// <returns>The count.</returns>
        internal static int ColumnsOf(int columnCount) => Math.Min(MaxColumns, Math.Max(1, columnCount));

        /// <summary>The runs of letters, each where its pen starts on its baseline.</summary>
        internal IReadOnlyList<Piece> Pieces => _pieces;

        /// <summary>The lines drawn with the letters: under, over and through them, and the bars of stacks.</summary>
        internal IReadOnlyList<Stroke> Strokes => _strokes;

        /// <summary>How many lines the words make.</summary>
        internal int LineCount { get; private set; }

        /// <summary>How many columns the lines stand in: 1 without columns.</summary>
        internal int ColumnCount { get; private set; }

        /// <summary>
        /// Whether a line of it is justified or distributed, or letters of it are set apart by tracking, which EXPLODE lays out
        /// again (<see cref="Inputs.Exploding"/>).
        /// </summary>
        internal bool HasSpreadLines { get; private set; }

        /// <summary>The width of the widest line's ink, as AutoCAD's ActualWidth.</summary>
        internal double ActualWidth { get; private set; }

        /// <summary>The height of the lines from the top of the first to the ink below the last, of the tallest column, as AutoCAD's ActualHeight.</summary>
        internal double ActualHeight { get; private set; }

        /// <summary>How far the ink of the first line hangs below its baseline.</summary>
        internal double FirstLineDepth { get; private set; }

        /// <summary>How far the ink of the last line hangs below its baseline.</summary>
        internal double LastLineDepth { get; private set; }

        /// <summary>The box of the ink of the lines: left, bottom, right, top.</summary>
        internal double[] Ink { get; private set; }

        /// <summary>The box the words are set in, by the defined width (the widest line with none) and the actual height: left, bottom, right, top. A frame and a mask are this box grown.</summary>
        internal double[] TextBox { get; private set; }

        /// <summary>How high the lines of each column are, from its top to below its last line: one for each column the lines stand in.</summary>
        internal IReadOnlyList<double> ColumnLines { get; private set; }

        /// <summary>
        /// The boxes a mask is drawn in, each left, bottom, right, top: the <see cref="TextBox"/>, and for an MTEXT in columns
        /// one for each column, as wide as the column and as high as the column is set or its lines are, put at the
        /// attachment point as the lines of the column are.
        /// </summary>
        internal IReadOnlyList<double[]> MaskBoxes { get; private set; }

        /// <summary>The box the MTEXT is defined by: its width, all its columns, and the greater of its defined and its actual height, put at the attachment point: left, bottom, right, top.</summary>
        internal double[] Box { get; private set; }

        /// <summary>Lays out an MTEXT's words. The face of a look is asked of <paramref name="faceOf"/>, the style's where the look names no font.</summary>
        internal static CadMTextLayout Of(
            DxfMText text,
            CadMTextContent content,
            Func<CadMTextLook, CadFontFace> faceOf,
            double styleWidth,
            double styleOblique
        )
        {
            return Of(new Inputs(text, null, styleWidth, styleOblique), content, faceOf);
        }

        /// <summary>Lays out the words of an MTEXT read into <paramref name="inputs"/>, as <see cref="Of(DxfMText, CadMTextContent, Func{CadMTextLook, CadFontFace}, double, double)"/> does.</summary>
        internal static CadMTextLayout Of(
            Inputs inputs,
            CadMTextContent content,
            Func<CadMTextLook, CadFontFace> faceOf
        )
        {
            var layout = new CadMTextLayout();
            new Builder(layout, inputs, content, faceOf, false).Build();
            return layout;
        }

        /// <summary>
        /// Lays out the words of an MTEXT being edited as <see cref="Of(DxfMText, CadMTextContent, Func{CadMTextLook, CadFontFace}, double, double)"/>
        /// does, and finds where each place of the editor
        /// (<see cref="CadMTextEditor"/>: a letter, a symbol or a stack one, a paragraph break one) stands: <see cref="Places"/>.
        /// An empty paragraph at the end is a line of its own here, for the caret after the last break to stand on.
        /// </summary>
        internal static CadMTextLayout OfEditor(
            DxfMText text,
            CadMTextContent content,
            Func<CadMTextLook, CadFontFace> faceOf,
            double styleWidth,
            double styleOblique
        )
        {
            var layout = new CadMTextLayout();
            new Builder(layout, new Inputs(text, null, styleWidth, styleOblique), content, faceOf, true).Build();
            return layout;
        }

        /// <summary>
        /// What a layout reads of an MTEXT and its style, each read once: the words as written, the height, the width, the
        /// attachment, the line spacing, the columns and the defined height, with the style's width factor and slant. Laid out
        /// from inputs the same to the bit, in faces drawn alike, an MTEXT comes out the same to the bit, which is what lets a
        /// document keep a layout from one drawing of its MTEXT to the next.
        /// </summary>
        internal sealed class Inputs
        {
            private readonly DxfMText _text;
            private readonly List<double> _columnHeights = new List<double>();

            /// <summary>Reads an MTEXT's inputs; <paramref name="contents"/> its words where they are to be compared, else null.</summary>
            internal Inputs(DxfMText text, string contents, double styleWidth, double styleOblique)
            {
                _text = text;
                Contents = contents;
                StyleWidth = styleWidth;
                StyleOblique = styleOblique;
                TextHeight = text.TextHeight;
                Width = text.Width;
                Attachment = text.Attachment;
                LineSpacingStyle = text.LineSpacingStyle;
                LineSpacingFactor = text.LineSpacingFactor;
                ColumnType = text.ColumnType;
                ColumnWidth = text.ColumnWidth;
                Height = text.Height;

                // The rest of the columns only where there are columns: the layout reads none of it otherwise.
                if (HasColumns)
                {
                    ColumnAutoHeight = text.ColumnAutoHeight;
                    ColumnCount = text.ColumnCount;
                    ColumnGutterWidth = text.ColumnGutterWidth;
                }
            }

            /// <summary>
            /// Gets or sets whether the words are laid out for EXPLODE, which AutoCAD 2021 spreads nothing of: a tracked run
            /// is one TEXT of its words, a justified line
            /// stands as the attachment sets a line (left, centre or right), a distributed one in the middle. A layout so made
            /// is not one to keep.
            /// </summary>
            internal bool Exploding { get; set; }

            /// <summary>Whether the words stand in columns: a kind of columns and a column width.</summary>
            internal bool HasColumns => ColumnType != DxfColumnType.NoColumns && ColumnWidth > 0.0;

            internal string Contents { get; }

            internal double StyleWidth { get; }

            internal double StyleOblique { get; }

            internal double TextHeight { get; }

            internal double Width { get; }

            internal DxfAttachmentPoint Attachment { get; }

            internal DxfLineSpacingStyle LineSpacingStyle { get; }

            internal double LineSpacingFactor { get; }

            internal DxfColumnType ColumnType { get; }

            internal double ColumnWidth { get; }

            internal bool ColumnAutoHeight { get; }

            internal int ColumnCount { get; }

            internal double ColumnGutterWidth { get; }

            internal double Height { get; }

            /// <summary>The height of a column of their own heights, read as the layout comes to it, the columns before it with it.</summary>
            internal double ColumnHeight(int column)
            {
                while (_columnHeights.Count <= column)
                {
                    _columnHeights.Add(_text.GetColumnHeight(_columnHeights.Count));
                }

                return _columnHeights[column];
            }

            /// <summary>
            /// Whether other inputs, read since, are these to the bit: the words, every number and the heights of the columns
            /// these came to. Not a measure of nearness: a layout kept is taken only for inputs that cannot lay out otherwise.
            /// </summary>
            internal bool IsSameAs(Inputs other)
            {
                if (
                    !string.Equals(Contents, other.Contents, StringComparison.Ordinal)
                    || !Bits(StyleWidth, other.StyleWidth)
                    || !Bits(StyleOblique, other.StyleOblique)
                    || !Bits(TextHeight, other.TextHeight)
                    || !Bits(Width, other.Width)
                    || Attachment != other.Attachment
                    || LineSpacingStyle != other.LineSpacingStyle
                    || !Bits(LineSpacingFactor, other.LineSpacingFactor)
                    || ColumnType != other.ColumnType
                    || !Bits(ColumnWidth, other.ColumnWidth)
                    || ColumnAutoHeight != other.ColumnAutoHeight
                    || ColumnCount != other.ColumnCount
                    || !Bits(ColumnGutterWidth, other.ColumnGutterWidth)
                    || !Bits(Height, other.Height)
                )
                {
                    return false;
                }

                for (int i = 0; i < _columnHeights.Count; i++)
                {
                    if (!Bits(_columnHeights[i], other.ColumnHeight(i)))
                    {
                        return false;
                    }
                }

                return true;
            }

            private static bool Bits(double a, double b) =>
                BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
        }

        /// <summary>Where each place of the words stands; null but for a layout made by <see cref="OfEditor"/>.</summary>
        internal PlaceMap Places { get; private set; }

        /// <summary>
        /// Where each place of the words being edited stands, in the frame of the layout: the left and the right of its letter,
        /// and its line. A place the layout does not set, a space dropped at a break or a paragraph break, stands after the
        /// place before it on that place's line, or at the left of its paragraph's first line. The place after the last is
        /// one more, where the caret stands at the end.
        /// </summary>
        internal sealed class PlaceMap
        {
            internal PlaceMap(int count)
            {
                X = new double[count + 1];
                Right = new double[count + 1];
                Line = new int[count + 1];
                EndRight = new double[count + 1];
                EndLine = new int[count + 1];

                for (int i = 0; i <= count; i++)
                {
                    Line[i] = -1;
                    EndLine[i] = -1;
                }
            }

            internal double[] X { get; }

            internal double[] Right { get; }

            internal int[] Line { get; }

            internal double[] EndRight { get; }

            internal int[] EndLine { get; }

            internal List<LineBox> Lines { get; } = new List<LineBox>();
        }

        /// <summary>A line of the words being edited: its baseline, the top of its letters and the foot of its cell, where an empty line's caret stands, and its column.</summary>
        internal sealed class LineBox
        {
            internal double Baseline { get; set; }

            internal double Top { get; set; }

            internal double Bottom { get; set; }

            internal double Left { get; set; }

            internal int Column { get; set; }

            internal double ColumnLeft { get; set; }

            internal double ColumnRight { get; set; }

            internal int FirstPlace { get; set; } = -1;

            internal int LastPlace { get; set; } = -1;
        }

        /// <summary>A run of letters of one look on a line: where its pen starts on its baseline, and how it is drawn.</summary>
        internal sealed class Piece
        {
            internal string Text { get; set; }

            internal double X { get; set; }

            internal double Y { get; set; }

            internal CadMTextLook Look { get; set; }

            internal CadFontFace Face { get; set; }

            internal CadTextInk Ink { get; set; }

            internal double Height { get; set; }

            internal double WidthFactor { get; set; }

            /// <summary>The slant in radians.</summary>
            internal double Slant { get; set; }

            internal bool Bold { get; set; }

            internal bool Italic { get; set; }

            /// <summary>How far the letters move the pen.</summary>
            internal double Advance { get; set; }

            internal int Line { get; set; }

            internal int Column { get; set; }

            /// <summary>Whether it is a half of a stack with nothing in it, which EXPLODE alone is laid out with.</summary>
            internal bool IsEmptyHalf { get; set; }
        }

        /// <summary>A straight line drawn with the letters, in the colour of a look.</summary>
        internal sealed class Stroke
        {
            internal double X0 { get; set; }

            internal double Y0 { get; set; }

            internal double X1 { get; set; }

            internal double Y1 { get; set; }

            internal CadMTextLook Look { get; set; }

            /// <summary>Whether it is the bar of a stack, which EXPLODE makes a LINE of; a line under, over or through letters is written in their TEXT.</summary>
            internal bool IsBar { get; set; }
        }

        private enum Kind
        {
            Word,
            Spaces,
            Tab,
            Stack,
        }

        /// <summary>A piece a line is made of: letters with no space among them, a run of spaces, a tab or a stack.</summary>
        private sealed class Atom
        {
            public Kind Kind;
            public string Text;
            public CadMTextLook Look;
            public CadFontFace Face;
            public CadTextInk Ink;
            public double H;
            public double Wf;
            public double Slant;
            public bool Bold;
            public bool Italic;
            public double Track = 1.0;
            public bool Joins;
            public int Letters;

            // The editor's place of its first letter; the whole atom one place where Single (a stack, a symbol).
            public int Place;
            public bool Single;

            // From the pen at its start, on the baseline, upright.
            public double Advance;
            public double Left;
            public double Right;
            public double Top;
            public double Bottom;
            public bool HasInk;

            // A stack: its parts, where each starts, the bar or the diagonal, and how high it stands.
            public string Upper;

            // Whether the stack is a diagonal fraction (#), its upper part not raised past the lower one's gap.
            public bool Diagonal;
            public string Lower;
            public double UpperX;
            public double UpperY;
            public double LowerX;
            public double UpperAdvance;
            public double LowerAdvance;
            public double[] Bar;
            public double StackHigh;

            // How far the half of a stack of ~ moved to its separator reaches past the stack's width: the pen passes it, the width of the line does not count it.
            public double Overhang;

            // Spaces that are a run of their own, or the atom such a run followed at the end of its paragraph: see End.
            public bool OwnSpace;

            // Placed.
            public double X;
            public double Spread;
        }

        /// <summary>How a paragraph is set, carried on to the paragraphs after it until one changes it.</summary>
        private sealed class Format
        {
            public double Indent;
            public double Left;
            public double Right;
            public double Before;
            public double After;
            public char Mode;
            public double Factor = 1.0;

            // A code after x was read: AutoCAD 2021 reads the codes of later paragraphs in heights too, x or none.
            public bool InHeights;
            public List<KeyValuePair<double, char>> Tabs = new List<KeyValuePair<double, char>>();

            public Format Copy()
            {
                var copy = (Format)MemberwiseClone();
                copy.Tabs = new List<KeyValuePair<double, char>>(Tabs);
                return copy;
            }
        }

        private sealed class Line
        {
            public readonly List<Atom> Atoms = new List<Atom>();
            public Format Format;
            public char Align;
            public bool First;
            public bool Last;
            public bool StartsColumn;
            public bool HasTab;
            public double Left;
            public double InkRight;
            public double Top;
            public double BoxHigh;
            public double Depth;
            public double Baseline;
            public int Column;
            public double Shift;
            public double Lead;
            public double Push;
        }

        private sealed class Builder
        {
            private readonly CadMTextLayout _layout;
            private readonly Inputs _text;
            private readonly CadMTextContent _content;
            private readonly Func<CadMTextLook, CadFontFace> _faceOf;
            private readonly double _styleWidth;
            private readonly double _styleOblique;
            private readonly double _h;
            private readonly double _width;
            private readonly bool _columns;
            private readonly bool _editing;
            private readonly bool _exploding;
            private readonly List<Line> _lines = new List<Line>();
            private readonly List<int> _paragraphPlace = new List<int>();
            private readonly List<int> _paragraphLine = new List<int>();

            public Builder(
                CadMTextLayout layout,
                Inputs text,
                CadMTextContent content,
                Func<CadMTextLook, CadFontFace> faceOf,
                bool editing
            )
            {
                _editing = editing;
                _layout = layout;
                _text = text;
                _content = content;
                _faceOf = faceOf;
                _styleWidth = text.StyleWidth;
                _styleOblique = text.StyleOblique;
                _h = text.TextHeight;
                _columns = text.HasColumns;
                _exploding = text.Exploding;

                // AutoCAD 2021 wraps nothing at a width of at most a tenth of the height, as at none (a width of 1 at a height
                // of 10; 1.0000001 wraps).
                _width =
                    _columns ? text.ColumnWidth
                    : text.Width > _h / 10.0 * (1.0 + 1E-9) ? text.Width
                    : 0.0;
            }

            public void Build()
            {
                int attach = (int)_text.Attachment;
                int across = attach >= 1 && attach <= 9 ? (attach - 1) % 3 : 0;
                int down = attach >= 1 && attach <= 9 ? (attach - 1) / 3 : 0;
                var format = new Format();
                int count = _content.Paragraphs.Count;
                int place = 0;

                for (int p = 0; p < count; p++)
                {
                    CadMTextParagraph paragraph = _content.Paragraphs[p];
                    format = Read(format, paragraph.Codes);
                    _paragraphPlace.Add(place);
                    _paragraphLine.Add(_lines.Count);

                    // An empty paragraph at the end is no line: "ABC\P" is one line, "ABC\P\P" two; in the editor it is the caret's.
                    if (p == count - 1 && p > 0 && paragraph.Runs.Count == 0 && !_editing)
                    {
                        break;
                    }

                    char align = paragraph.Alignment == '\0' ? "lcr"[across] : paragraph.Alignment;
                    Wrap(Atoms(paragraph, place), format, align, paragraph.StartsColumn);

                    foreach (CadMTextRun run in paragraph.Runs)
                    {
                        place += run.Code != null ? 1 : run.Text.Length;
                    }

                    place++;
                }

                if (_editing)
                {
                    _layout.Places = new PlaceMap(Math.Max(0, place - 1));
                }

                // The box the lines are set across: the width, or with none the widest line and its indents.
                double box = _width;

                if (!(box > 0.0))
                {
                    foreach (Line line in _lines)
                    {
                        box = Math.Max(box, line.InkRight + line.Format.Right);
                    }
                }

                foreach (Line line in _lines)
                {
                    Align(line, box, across);
                }

                Place(box, across, down);
            }

            /// <summary>The format a paragraph's codes leave: <c>\pxi-3,l3,t3;</c> an indent, a left edge and a tab stop, in heights of the MTEXT after x and in units without.</summary>
            private Format Read(Format before, string codes)
            {
                if (string.IsNullOrEmpty(codes))
                {
                    return before;
                }

                Format format = before.Copy();

                foreach (string value in CadMTextParagraphFormat.Groups(codes))
                {
                    bool times = value.StartsWith("x", StringComparison.Ordinal);
                    format.InHeights |= times;
                    double unit = format.InHeights ? _h : 1.0;
                    bool tabs = false;

                    // A decimal stop on a comma is written D, before its place, so the items are not split at that comma.
                    foreach (string raw in CadMTextParagraphFormat.Items(times ? value.Substring(1) : value))
                    {
                        string item = raw;

                        if (item.Length == 0)
                        {
                            continue;
                        }

                        if (item[0] == 't' && !tabs)
                        {
                            tabs = true;
                            format.Tabs.Clear();
                            item = item.Substring(1);
                        }

                        if (tabs)
                        {
                            // A decimal stop is kept as the separator it is set on: d and D. as a period, D, as a comma.
                            if (CadMTextParagraphFormat.TryStop(item, unit, out CadMTextTabStop stop))
                            {
                                format.Tabs.RemoveAll(s => CadMTextParagraphFormat.Same(s.Key, stop.Position));
                                format.Tabs.Add(
                                    new KeyValuePair<double, char>(
                                        stop.Position,
                                        stop.Kind == 'd' ? stop.DecimalSeparator : stop.Kind
                                    )
                                );
                            }

                            continue;
                        }

                        string rest = item.Substring(1);
                        bool reset = rest == "*";

                        switch (item[0])
                        {
                            case 'i':
                                if (reset)
                                {
                                    format.Indent = 0.0;
                                }
                                else if (
                                    CadMTextParagraphFormat.Number(rest, out double indent)
                                    && CadMTextParagraphFormat.TryScale(indent, unit, out double scaledIndent)
                                )
                                {
                                    format.Indent = scaledIndent;
                                }

                                break;
                            case 'l':
                                if (reset)
                                {
                                    format.Left = 0.0;
                                }
                                else if (
                                    CadMTextParagraphFormat.Number(rest, out double left)
                                    && CadMTextParagraphFormat.TryScale(left, unit, out double scaledLeft)
                                )
                                {
                                    format.Left = scaledLeft;
                                }

                                break;
                            case 'r':
                                if (reset)
                                {
                                    format.Right = 0.0;
                                }
                                else if (
                                    CadMTextParagraphFormat.Number(rest, out double right)
                                    && CadMTextParagraphFormat.TryScale(right, unit, out double scaledRight)
                                )
                                {
                                    format.Right = scaledRight;
                                }

                                break;
                            case 'b':
                                if (reset)
                                {
                                    format.Before = 0.0;
                                }
                                else if (
                                    CadMTextParagraphFormat.Number(rest, out double b)
                                    && CadMTextParagraphFormat.TryScale(
                                        times ? Math.Min(4.0, Math.Max(0.25, b)) : Math.Max(0.0, b),
                                        unit,
                                        out double scaledBefore
                                    )
                                )
                                {
                                    format.Before = scaledBefore;
                                }

                                break;
                            case 'a':
                                if (reset)
                                {
                                    format.After = 0.0;
                                }
                                else if (
                                    CadMTextParagraphFormat.Number(rest, out double a)
                                    && CadMTextParagraphFormat.TryScale(
                                        times ? Math.Min(4.0, Math.Max(0.25, a)) : Math.Max(0.0, a),
                                        unit,
                                        out double scaledAfter
                                    )
                                )
                                {
                                    format.After = scaledAfter;
                                }

                                break;
                            case 's':
                                if (reset || rest.Length == 0 || "mea".IndexOf(rest[0]) < 0)
                                {
                                    format.Mode = '\0';
                                    format.Factor = 1.0;
                                }
                                else if (
                                    CadMTextParagraphFormat.Number(rest.Substring(1), out double factor)
                                    && factor > 0.0
                                )
                                {
                                    double ratio = times ? factor : factor / _h;

                                    if (rest[0] == 'm')
                                    {
                                        format.Mode = 'm';
                                        format.Factor = factor;
                                    }
                                    else if (!double.IsNaN(ratio) && !double.IsInfinity(ratio))
                                    {
                                        format.Mode = rest[0];
                                        format.Factor = Math.Min(4.0, Math.Max(0.25, ratio));
                                    }
                                }

                                break;
                        }
                    }

                    format.Tabs.Sort((x, y) => x.Key != y.Key ? x.Key.CompareTo(y.Key) : x.Value.CompareTo(y.Value));
                }

                return format;
            }

            /// <summary>The atoms of a paragraph, measured, each given the editor's place of its first letter, the paragraph's first at <paramref name="place"/>.</summary>
            private List<Atom> Atoms(CadMTextParagraph paragraph, int place)
            {
                var atoms = new List<Atom>();
                int previous = ' ';

                foreach (CadMTextRun run in paragraph.Runs)
                {
                    CadMTextLook look = run.Look;
                    string code = run.Code;
                    int runPlace = place;
                    int firstAtom = atoms.Count;
                    place += code != null ? 1 : run.Text.Length;

                    if (
                        code != null
                        && code.Length > 3
                        && code.StartsWith("\\S", StringComparison.Ordinal)
                        && code[code.Length - 1] == ';'
                    )
                    {
                        Atom stack = Stack(look, code.Substring(2, code.Length - 3));
                        stack.Joins = previous != ' ' && previous != '\t';
                        stack.Place = runPlace;
                        stack.Single = true;
                        atoms.Add(stack);
                        previous = '1';
                        continue;
                    }

                    // A code that is not known is drawn as it is written, as AutoCAD draws \M+1A1A.
                    string words =
                        code != null
                        && code.Length == 2
                        && code[0] == '\\'
                        && run.Text.Length == 1
                        && code[1] == run.Text[0]
                            ? code
                            : run.Text;
                    int i = 0;

                    while (i < words.Length)
                    {
                        char c = words[i];
                        int from = i;

                        if (c == '\t')
                        {
                            atoms.Add(New(Kind.Tab, "\t", look));
                            previous = '\t';
                            i++;
                            continue;
                        }

                        if (c == ' ')
                        {
                            while (i < words.Length && words[i] == ' ')
                            {
                                i++;
                            }

                            Atom spaces = New(Kind.Spaces, words.Substring(from, i - from), look);
                            Measure(spaces);
                            atoms.Add(spaces);
                            previous = ' ';
                            continue;
                        }

                        int before = previous;
                        int last = previous;

                        while (i < words.Length && words[i] != ' ' && words[i] != '\t')
                        {
                            int letter =
                                char.IsHighSurrogate(words[i])
                                && i + 1 < words.Length
                                && char.IsLowSurrogate(words[i + 1])
                                    ? char.ConvertToUtf32(words[i], words[i + 1])
                                    : words[i];

                            if (i > from && DxfMTextLayout.Breaks(last, letter))
                            {
                                break;
                            }

                            last = letter;
                            i += letter > 0xFFFF ? 2 : 1;
                        }

                        Atom word = New(Kind.Word, words.Substring(from, i - from), look);
                        int first =
                            char.IsHighSurrogate(words[from])
                            && from + 1 < words.Length
                            && char.IsLowSurrogate(words[from + 1])
                                ? char.ConvertToUtf32(words[from], words[from + 1])
                                : words[from];
                        word.Joins = before != ' ' && before != '\t' && !DxfMTextLayout.Breaks(before, first);
                        Measure(word);
                        atoms.Add(word);
                        previous = last;
                    }

                    // A symbol is one place however many letters it shows; plain letters a place each.
                    int at = 0;

                    for (int n = firstAtom; n < atoms.Count; n++)
                    {
                        atoms[n].Place = code != null ? runPlace : runPlace + at;
                        atoms[n].Single = code != null;
                        atoms[n].OwnSpace =
                            code == null && atoms[n].Kind == Kind.Spaces && atoms[n].Text.Length == run.Text.Length;
                        at += atoms[n].Text.Length;
                    }
                }

                // The spaces a paragraph ends with are not set, though a run of them alone still counts for its line.
                bool own = false;

                while (atoms.Count > 0 && atoms[atoms.Count - 1].Kind == Kind.Spaces)
                {
                    own |= atoms[atoms.Count - 1].OwnSpace;
                    atoms.RemoveAt(atoms.Count - 1);
                }

                if (own && atoms.Count > 0)
                {
                    atoms[atoms.Count - 1].OwnSpace = true;
                }

                LeanPast(atoms);

                return atoms;
            }

            private Atom New(Kind kind, string text, CadMTextLook look)
            {
                CadFontFace face = _faceOf(look);
                bool bold = face.Shx == null && (look.Font == null ? face.Bold || look.Bold : look.Bold);
                bool italic = face.Shx == null && (look.Font == null ? face.Italic || look.Italic : look.Italic);

                return new Atom
                {
                    Kind = kind,
                    Text = text,
                    Look = look,
                    Face = face,
                    Ink = CadTextInk.Of(face, bold, italic),
                    H = look.Height ?? _h,
                    Wf = look.WidthFactor ?? _styleWidth,
                    Slant = look.Oblique.HasValue
                        ? CadMTextContent.ClampObliqueDegrees(look.Oblique.Value) * Math.PI / 180.0
                        : _styleOblique,
                    Bold = bold,
                    Italic = italic,
                    Track = look.Tracking ?? 1.0,
                };
            }

            /// <summary>
            /// Moves the pen past a slanted run of TrueType letters before a stack or a run of another look, by the lean of its
            /// tallest letter, as AutoCAD 2021 sets it: "{\Q15;b}| m" of arial.ttf 2 high writes "| m" 0.54 (2 by the tangent of 15
            /// degrees) further than unslanted, after an a 0.40. A letter is as tall as its ink above the baseline, one wholly
            /// below it has no height. SHX letters and a lean to the left are left as they are.
            /// </summary>
            private static void LeanPast(List<Atom> atoms)
            {
                double high = 0.0;

                for (int i = 0; i < atoms.Count - 1; i++)
                {
                    Atom a = atoms[i];

                    if (!(a.Slant > 0.0) || a.Ink.IsShx)
                    {
                        continue;
                    }

                    if (a.Kind == Kind.Word)
                    {
                        Span(
                            a.Ink,
                            a.Text,
                            a.H,
                            a.Wf,
                            a.Track,
                            0.0,
                            out _,
                            out _,
                            out _,
                            out double bottom,
                            out double top,
                            out bool inked,
                            out _
                        );
                        high = Math.Max(high, !inked ? 0.0 : top - Math.Max(bottom, 0.0));
                    }

                    if (atoms[i + 1].Kind == Kind.Stack || !a.Look.Equals(atoms[i + 1].Look))
                    {
                        a.Advance += high * Math.Tan(a.Slant);
                        high = 0.0;
                    }
                }
            }

            /// <summary>Measures the letters of an atom: its advance and the box of its ink, a line over or under it taken in up and down.</summary>
            private static void Measure(Atom atom)
            {
                Span(
                    atom.Ink,
                    atom.Text,
                    atom.H,
                    atom.Wf,
                    atom.Track,
                    LeanOf(atom),
                    out double advance,
                    out double left,
                    out double right,
                    out double bottom,
                    out double top,
                    out bool inked,
                    out int letters
                );
                atom.Advance = advance;
                atom.Left = left;
                atom.Right = right;
                atom.HasInk = inked;
                atom.Letters = letters;
                atom.Top = Math.Max(atom.H, inked ? top : 0.0);
                atom.Bottom = Math.Min(0.0, inked ? bottom : 0.0);

                if (atom.Look.Overline)
                {
                    atom.Top = Math.Max(atom.Top, 1.2 * atom.H);
                }

                if (atom.Look.Underline)
                {
                    atom.Bottom = Math.Min(atom.Bottom, -0.2 * atom.H);
                }
            }

            private static void Span(
                CadTextInk ink,
                string text,
                double h,
                double wf,
                double track,
                double lean,
                out double advance,
                out double left,
                out double right,
                out double bottom,
                out double top,
                out bool inked,
                out int letters
            )
            {
                advance = 0.0;
                left = right = bottom = top = 0.0;
                inked = false;
                letters = 0;
                double across = h * wf;
                int i = 0;

                while (i < text.Length)
                {
                    int at = i;
                    CadTextInk.Letter letter = ink.Next(text, ref i);
                    letters++;

                    if (letter.HasInk)
                    {
                        double l = letter.Left;
                        double r = letter.Right;

                        if (lean != 0.0)
                        {
                            ink.Lean(text, at, lean, ref l, ref r);
                        }

                        // A tracked TrueType letter's right goes with the pen: "B" of arial.ttf 9 high at \T0.75; is 1.39
                        // narrower in AutoCAD. Nothing is added untracked or in an SHX font.
                        r = Math.Max(l, r + ink.Tracked(0.0, track));

                        l = advance + (l * across);
                        r = advance + (r * across);
                        left = inked ? Math.Min(left, l) : l;
                        right = inked ? Math.Max(right, r) : r;
                        bottom = inked ? Math.Min(bottom, letter.Bottom * h) : letter.Bottom * h;
                        top = inked ? Math.Max(top, letter.Top * h) : letter.Top * h;
                        inked = true;
                    }

                    advance += ink.Tracked(letter.Advance, track) * across;
                }
            }

            // What the pen moves past a stack's ink.
            private static double StackGap(Atom atom)
            {
                if (!atom.Ink.IsShx)
                {
                    return atom.H * StackGapTrueType;
                }

                int i = 0;
                CadTextInk.Letter zero = atom.Ink.Next("0", ref i);
                // Tracked wider, a stack is followed by the 0's added room too: "A\T2;\S1/2;B" in simplex.shx 9 high puts B
                // 8.57, the 0's advance, further than the stack alone would. Tracked narrower is not measured.
                return zero.HasInk
                    ? ((zero.Advance * Math.Max(atom.Track, 1.0)) - zero.Right) * atom.H * atom.Wf
                    : atom.H * StackGapShx;
            }

            /// <summary>A stack measured and set in itself, as the class says.</summary>
            private Atom Stack(CadMTextLook look, string value)
            {
                CadMTextContent.SplitStack(value, out string upper, out string lower, out char sign, out char point);

                Atom atom = New(Kind.Stack, value, look);
                double h = atom.H;
                atom.Upper = upper;
                atom.Lower = lower;
                atom.Diagonal = sign == '#';
                atom.Letters = 1;
                Span(
                    atom.Ink,
                    atom.Upper,
                    h,
                    atom.Wf,
                    atom.Track,
                    LeanOf(atom),
                    out atom.UpperAdvance,
                    out double ul,
                    out double ur,
                    out double ub,
                    out double ut,
                    out bool uInked,
                    out _
                );
                SetInsideSpaces(atom, atom.Upper, atom.UpperAdvance, ref ul, ref ur, out bool uSpaced);
                Span(
                    atom.Ink,
                    atom.Lower,
                    h,
                    atom.Wf,
                    atom.Track,
                    LeanOf(atom),
                    out atom.LowerAdvance,
                    out double ll,
                    out double lr,
                    out double lb,
                    out double lt,
                    out bool lInked,
                    out _
                );
                SetInsideSpaces(atom, atom.Lower, atom.LowerAdvance, ref ll, ref lr, out bool lSpaced);
                // Under tracking the right of a TrueType half goes with the pen, its last letter's added room too, as every
                // letter's does ("\T2;\S1/2;B" of arial.ttf 10 high moves B 6.17 further than tracking B alone, and a diagonal
                // stack's halves 6.17 each).
                double uw = uInked || uSpaced ? ur - ul : 0.0;
                double lw = lInked || lSpaced ? lr - ll : 0.0;
                double wide = Math.Max(uw, lw);

                // Each part is as high as its ink from bottom to top: Arial's 0 a fiftieth over its height, a y as high as a capital, a hyphen an eighth.
                // A part with nothing in it, or spaces alone, has no height: "H\S1/;" 2.5 high is 3.344 high, its bar 0.417 over
                // the baseline, where "H\S1/2;" is 5.854, and "a \Ssup^ ; b" 2 high stands on -2.70, not -4.70 (AutoCAD 2021,
                // / and # as ^).
                double upperTop = HalfHeight(atom, atom.Upper, ub, ut, uInked);
                double lowerTop = HalfHeight(atom, atom.Lower, lb, lt, lInked);
                double end;

                if (sign == '#')
                {
                    // The upper part raised a height, a gap of a third, the lower part on the baseline, and between them a stroke two heights long at 55 degrees.
                    atom.UpperX = -ul;
                    atom.UpperY = lowerTop;
                    atom.LowerX = uw + (h / 3.0) - ll;
                    double cx = uw + (h / 6.0);
                    double dx = h * Math.Cos(55.0 * Math.PI / 180.0);
                    double dy = h * Math.Sin(55.0 * Math.PI / 180.0);
                    atom.Bar = new[] { cx - dx, lowerTop - dy, cx + dx, lowerTop + dy };
                    atom.StackHigh = lowerTop + upperTop;
                    end = uw + (h / 3.0) + lw;
                }
                else if (sign == '/')
                {
                    atom.UpperX = ((wide - uw) / 2.0) - ul;
                    atom.UpperY = lowerTop + (h / 3.0);
                    atom.LowerX = ((wide - lw) / 2.0) - ll;
                    atom.Bar = new[] { 0.0, lowerTop + (h / 6.0), wide, lowerTop + (h / 6.0) };
                    atom.StackHigh = lowerTop + (h / 3.0) + upperTop;
                    end = wide;
                }
                else
                {
                    // A tolerance: both parts at the left; an upper part alone raised a third, a lower part alone on the baseline.
                    atom.UpperX = -ul;
                    atom.UpperY = lowerTop + (h / 3.0);
                    atom.LowerX = -ll;
                    atom.StackHigh = lowerTop + (h / 3.0) + upperTop;
                    end = wide;

                    // A stack of ~ (DIMTALN's) puts the two separators one over the other: the half whose separator stands further
                    // left moves right, as AutoCAD 2021 explodes it; a half with none stays at the left.
                    if (sign == '~')
                    {
                        double? above = SeparatorAt(atom, atom.Upper, point);
                        double? below = SeparatorAt(atom, atom.Lower, point);

                        if (above != null && below != null)
                        {
                            double shift = below.Value - above.Value;
                            atom.UpperX = -ul + Math.Max(shift, 0.0);
                            atom.LowerX = -ll + Math.Max(-shift, 0.0);
                            atom.UpperY = lowerTop + (h / 3.0);
                            end = Math.Max(uw + Math.Max(shift, 0.0), lw + Math.Max(-shift, 0.0));
                            atom.Overhang = end - wide;
                        }
                    }
                }

                atom.Left = 0.0;
                atom.Right = end - atom.Overhang;
                atom.HasInk = uInked || lInked;
                atom.Advance = end + StackGap(atom);
                atom.Top = atom.StackHigh;
                atom.Bottom = 0.0;
                return atom;
            }

            // AutoCAD 2021 sets a half that starts with a space from the pen, not its ink ("a \S^ sub; b" writes " sub" where
            // the pen is), as wide as the pen's move less the stack's gap, or TrueType ink where that reaches further: after
            // "a\S^ 1;" 2 high in arial.ttf an M stands at 3.78, the advance of " 1" past the a, after "a\S^ f;" at 3.10.
            private static void SetInsideSpaces(
                Atom atom,
                string half,
                double advance,
                ref double left,
                ref double right,
                out bool spaced
            )
            {
                spaced = false;

                if (half.Length == 0 || half[0] != ' ')
                {
                    return;
                }

                left = 0.0;
                double reach = advance;

                if (!atom.Ink.IsShx)
                {
                    // Slanted, its upright width and the lean of its tallest ink above the baseline, as after a slanted run:
                    // "{\Q15;a\S^ 1;}{\C1;M}" puts the M 0.54 further past the half than unslanted.
                    double slant = atom.Slant > 0.0 ? atom.Slant : 0.0;
                    double upright = right;
                    double lean = 0.0;

                    if (slant > 0.0)
                    {
                        Span(
                            atom.Ink,
                            half,
                            atom.H,
                            atom.Wf,
                            atom.Track,
                            0.0,
                            out _,
                            out _,
                            out upright,
                            out double bottom,
                            out double top,
                            out bool inked,
                            out _
                        );
                        lean = inked ? (top - Math.Max(bottom, 0.0)) * Math.Tan(slant) : 0.0;
                    }

                    reach = Math.Max(advance, upright) + lean;
                }

                right = Math.Max(0.0, reach - StackGap(atom));
                spaced = true;
            }

            // The height of a half: its ink from bottom to top, nought for none. Under or over a line, and in an SHX font
            // after a space, it is taken from the baseline too: "\La\S2^ ;b" 2 high has a lower half 0.4 high, its line,
            // and in simplex.shx the upper half over "\S^ -;" stands on the hyphen's 0.86.
            private static double HalfHeight(Atom atom, string half, double bottom, double top, bool inked)
            {
                bool under = half.Length > 0 && atom.Look.Underline;
                bool over = half.Length > 0 && atom.Look.Overline;
                bool fromBaseline = under || over || (inked && atom.Ink.IsShx && half[0] == ' ');

                if (!fromBaseline)
                {
                    return inked ? top - bottom : 0.0;
                }

                double high = Math.Max(inked ? top : 0.0, over ? 1.2 * atom.H : 0.0);
                double low = Math.Min(inked ? bottom : 0.0, under ? -0.2 * atom.H : 0.0);
                return Math.Max(high, 0.0) - Math.Min(low, 0.0);
            }

            // How far the separator of a half of a stack stands from where its ink begins, the spaces the half starts with left
            // off; null where the half has none.
            private static double? SeparatorAt(Atom atom, string half, char point)
            {
                string words = half.TrimStart(' ');
                int at = words.IndexOf(point);

                if (at < 0)
                {
                    return null;
                }

                Span(
                    atom.Ink,
                    words,
                    atom.H,
                    atom.Wf,
                    atom.Track,
                    LeanOf(atom),
                    out _,
                    out double left,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _
                );
                Span(
                    atom.Ink,
                    words.Substring(0, at),
                    atom.H,
                    atom.Wf,
                    atom.Track,
                    LeanOf(atom),
                    out double advance,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _
                );
                return advance - left;
            }

            /// <summary>How far a letter of an atom leans along its line for each unit it stands up, over its width.</summary>
            private static double LeanOf(Atom atom)
            {
                if (atom.Slant == 0.0 || !(atom.Wf > 0.0) || double.IsNaN(atom.Slant) || double.IsInfinity(atom.Slant))
                {
                    return 0.0;
                }

                double lean = Math.Tan(atom.Slant) / atom.Wf;
                return double.IsNaN(lean) || double.IsInfinity(lean) ? 0.0 : lean;
            }

            /// <summary>The ink of an atom from its own left edge: ink left of the pen is not counted in a TrueType font.</summary>
            private static double LeftOf(Atom atom) =>
                !atom.HasInk ? 0.0
                : atom.Kind == Kind.Stack ? atom.Left
                : Math.Max(0.0, atom.Left);

            /// <summary>Breaks the atoms of a paragraph into lines.</summary>
            private void Wrap(List<Atom> atoms, Format format, char align, bool startsColumn)
            {
                int firstLine = _lines.Count;

                // As AutoCAD 2021 takes them: an MTEXT of no width has no indents (\pxi3,l3; in one of width 0 sets every line at
                // 0), and a right indent below 0 is 0, though with a first-line indent the words still go in chunks.
                bool chunks = _width > 0.0 && format.Right != 0.0 && format.Indent != 0.0;

                if (format.Right < 0.0 || _width <= 0.0)
                {
                    format = format.Copy();
                    format.Right = 0.0;

                    if (_width <= 0.0)
                    {
                        format.Left = 0.0;
                        format.Indent = 0.0;
                    }
                }

                if (chunks)
                {
                    WrapInChunks(atoms, format, align, startsColumn);
                }
                else
                {
                    Lay(atoms, 0, format, align, startsColumn, true, true, false);
                }

                Line last = _lines[_lines.Count - 1];
                last.Last = true;

                if (firstLine == _lines.Count - 1 && atoms.Count == 0)
                {
                    // An empty paragraph is a line as high as the MTEXT's letters.
                    last.Top = _h;
                    last.BoxHigh = _h + (_h / 3.0);
                }
            }

            /// <summary>
            /// The lines of a paragraph with a right indent and a first-line indent, as AutoCAD 2021 breaks them: after the first
            /// line the words go in chunks, each what a line at the left indent holds, and each chunk is then set as a first line
            /// is, at the first-line indent, what does not fit beside it going to a line at the left indent. 40 wide and 2 high,
            /// <c>\pxi3,r3;</c> and single letters give lines of 7 and 7 at 6, then 2 at 0, 7 at 6, 2 at 0.
            /// </summary>
            private void WrapInChunks(List<Atom> atoms, Format format, char align, bool startsColumn)
            {
                Format unindented = format.Copy();
                unindented.Indent = 0.0;
                int next = Lay(atoms, 0, format, align, startsColumn, true, true, true);

                while (next < atoms.Count)
                {
                    // The chunk is measured by laying one line and taking it out again.
                    int mark = _lines.Count;
                    int end = Math.Max(next + 1, Lay(atoms, next, unindented, align, false, false, false, true));
                    _lines.RemoveRange(mark, _lines.Count - mark);
                    Lay(atoms.GetRange(next, end - next), 0, format, align, false, false, true, false);
                    next = end;
                }
            }

            /// <summary>
            /// Lays the atoms from <paramref name="from"/> into lines, the first at the first-line indent where
            /// <paramref name="indented"/>; with <paramref name="single"/> one line alone. Returns the atom the next line begins with.
            /// </summary>
            private int Lay(
                List<Atom> atoms,
                int from,
                Format format,
                char align,
                bool startsColumn,
                bool first,
                bool indented,
                bool single
            )
            {
                Line line = Start(format, align, first, startsColumn, indented);
                double right = _width - format.Right;
                bool wraps = _width > 0.0;
                double pen = line.Left;
                double origin = line.Left;
                bool any = false;
                int i = from;

                // How far the stacks of ~ set in the line moved the pen past their widths: AutoCAD 2021 breaks as if they had not.
                double moved = 0.0;

                // The tab whose field did not fit the width whole, and is placed word by word.
                int parted = -1;

                while (i < atoms.Count)
                {
                    Atom a = atoms[i];

                    if (a.Kind == Kind.Spaces)
                    {
                        // The spaces after a break are dropped; those a paragraph starts with are set.
                        if (any || line.First)
                        {
                            a.X = pen;
                            pen += a.Advance;
                            line.Atoms.Add(a);
                            any = true;
                        }

                        i++;
                        continue;
                    }

                    // A tab and the word after it, or a word: the atoms up to where a line may break.
                    Atom tab = a.Kind == Kind.Tab ? a : null;
                    int j = tab != null ? i + 1 : i;
                    int k = j;
                    double advance = 0.0;
                    double past = 0.0;
                    double inkLeft = 0.0;
                    double inkRight = 0.0;
                    bool inked = false;
                    double point = double.NaN;
                    KeyValuePair<double, char> stop =
                        tab != null
                            ? Stop(format, pen, wraps ? right : double.PositiveInfinity)
                            : default(KeyValuePair<double, char>);
                    char separator = "., ".IndexOf(stop.Value) >= 0 ? stop.Value : '.';

                    // A right, centre or decimal stop places all that follows its tab, to the next tab or the end of the
                    // paragraph, spaces between words and all, as AutoCAD 2021 does; a left one needs the first word alone.
                    bool whole = tab != null && stop.Value != 'l' && parted != i;
                    int end = j;

                    while (whole && end < atoms.Count && atoms[end].Kind != Kind.Tab)
                    {
                        end++;
                    }

                    while (end > j && atoms[end - 1].Kind == Kind.Spaces)
                    {
                        end--;
                    }

                    while (
                        k < atoms.Count
                        && (
                            whole
                                ? k < end
                                : (atoms[k].Kind == Kind.Word || atoms[k].Kind == Kind.Stack)
                                    && (k == j || atoms[k].Joins)
                        )
                    )
                    {
                        Atom w = atoms[k];

                        if (w.HasInk)
                        {
                            double l = advance + (k == j ? LeftOf(w) : w.Left);
                            double r = advance - past + w.Right;
                            inkLeft = inked ? Math.Min(inkLeft, l) : l;
                            inkRight = inked ? Math.Max(inkRight, r) : r;
                            inked = true;
                        }

                        if (double.IsNaN(point) && w.Kind == Kind.Word && w.Text.IndexOf(separator) >= 0)
                        {
                            Span(
                                w.Ink,
                                w.Text.Substring(0, w.Text.IndexOf(separator)),
                                w.H,
                                w.Wf,
                                w.Track,
                                0.0,
                                out double to,
                                out _,
                                out _,
                                out _,
                                out _,
                                out _,
                                out _
                            );
                            point = advance + to;
                        }

                        advance += w.Advance;
                        past += w.Overhang;
                        k++;
                    }

                    if (!any && tab == null)
                    {
                        // The first ink of a line stands at its left edge.
                        origin = line.Left - inkLeft;
                        line.Lead = inkLeft;
                        pen = origin;
                    }

                    double start = pen;
                    double after = double.NaN;

                    if (tab != null)
                    {
                        // A word at a left stop stands with its ink on the stop, and the pen goes on as if it began there.
                        after = stop.Value == 'l' ? stop.Key + advance : double.NaN;
                        start =
                            stop.Value == 'c' ? stop.Key - ((inkLeft + inkRight) / 2.0)
                            : stop.Value == 'r' ? stop.Key - inkRight
                            : "., ".IndexOf(stop.Value) >= 0 ? stop.Key - (double.IsNaN(point) ? advance : point)
                            : stop.Key - inkLeft;
                    }

                    if (
                        whole
                        && wraps
                        && !((start - origin - moved) + (inkRight - inkLeft) <= right - line.Left + 1E-9)
                    )
                    {
                        parted = i;
                        continue;
                    }

                    // A tab that starts its line keeps it where the word after it does not fit, the word going to the next, and is
                    // left out where its stop is past the width: AutoCAD 2021 lays "\tSteel" 12 wide and 2.5 high on two lines,
                    // the tab to 10 and then "Steel", and 9 wide as "Steel" alone.
                    if (
                        wraps
                        && !any
                        && tab != null
                        && !((start - origin - moved) + (inkRight - inkLeft) <= right - line.Left + 1E-9)
                    )
                    {
                        if (stop.Key <= right + 1E-9)
                        {
                            tab.X = pen;
                            tab.Advance = stop.Key - pen;
                            line.Atoms.Add(tab);
                            line.HasTab = true;
                            moved = 0.0;
                            End(line);

                            if (single)
                            {
                                return j;
                            }

                            line = Start(format, align, false, false, false);
                            pen = line.Left;
                            origin = line.Left;
                        }

                        i = j;
                        continue;
                    }

                    // A word that ends on the width fits, as "with end" 21.62 wide in opencad2d 4.5 high stays one line in AutoCAD 2021 (21.615 gives two).
                    if (wraps && any && !((start - origin - moved) + (inkRight - inkLeft) <= right - line.Left + 1E-9))
                    {
                        moved = 0.0;
                        End(line);

                        if (single)
                        {
                            return i;
                        }

                        line = Start(format, align, false, false, false);
                        pen = line.Left;
                        origin = line.Left;
                        any = false;
                        continue;
                    }

                    if (tab != null)
                    {
                        tab.X = pen;
                        tab.Advance = start - pen;
                        line.Atoms.Add(tab);
                        line.HasTab = true;
                    }

                    pen = start;

                    for (int m = j; m < k; m++)
                    {
                        atoms[m].X = pen;
                        pen += atoms[m].Advance;
                        line.Atoms.Add(atoms[m]);
                    }

                    pen = double.IsNaN(after) ? pen : after;
                    moved += past;
                    any = true;
                    i = k;
                }

                End(line);
                return atoms.Count;
            }

            private Line Start(Format format, char align, bool first, bool startsColumn, bool indented)
            {
                var line = new Line
                {
                    Format = format,
                    Align = align,
                    First = first,
                    StartsColumn = startsColumn,
                };
                double leftEdge = format.Left + (indented ? format.Indent : 0.0);
                // No line starts left of the box: 3 high with \pxi-3,l2; the first line is at 0, not 3 left of it.
                line.Left = Math.Max(
                    0.0,
                    double.IsNaN(leftEdge) || double.IsInfinity(leftEdge) ? format.Left : leftEdge
                );
                line.InkRight = line.Left;
                _lines.Add(line);
                return line;
            }

            /// <summary>
            /// The stop a tab moves the pen to: the next of the paragraph's past the pen and short of
            /// <paramref name="right"/>, then the next of every four heights. AutoCAD 2021 passes over a stop set on or past the
            /// width: 20 wide and 2.5 high, a tab to 37.5 or to 20 goes to 10. Of no width it takes none of its own.
            /// </summary>
            private KeyValuePair<double, char> Stop(Format format, double pen, double right)
            {
                foreach (KeyValuePair<double, char> stop in format.Tabs)
                {
                    // An MTEXT of no width takes none of them (measured: \pxtr8; and \pxt8; alike go as with no code).
                    if (_width > 0.0 && stop.Key > pen + (1E-6 * _h) && stop.Key < right - 1E-9)
                    {
                        return stop;
                    }
                }

                double step = 4.0 * _h;

                if (!(step > 0.0) || double.IsInfinity(step))
                {
                    return new KeyValuePair<double, char>(pen, 'l');
                }

                return new KeyValuePair<double, char>((Math.Floor((pen + (1E-6 * _h)) / step) + 1.0) * step, 'l');
            }

            /// <summary>Ends a line: the spaces it ends with are dropped, and its heights and the right of its ink are taken.</summary>
            private void End(Line line)
            {
                List<Atom> atoms = line.Atoms;

                Atom dropped = null;
                bool ownSpace = atoms.Exists(a => a.OwnSpace);

                while (atoms.Count > 0 && atoms[atoms.Count - 1].Kind == Kind.Spaces && HasWord(atoms))
                {
                    dropped = atoms[atoms.Count - 1];
                    atoms.RemoveAt(atoms.Count - 1);
                }

                // AutoCAD 2021 sets some lines with the pen at their left edge and not their ink, a B there 0.19 of its height
                // further right, whatever the line is aligned by: a line with a run of spaces alone, anywhere in it, wrapped or
                // not ("aaaa{\C1; }bbbb" of arial.ttf 2 high writes aaaa at 0, not -0.10); and in a text that wraps, one whose
                // dropped spaces are of another run than the word before them, after a stack or in another look.
                if (ownSpace)
                {
                    line.Push = line.Lead;
                }
                else if (dropped != null && _width > 0.0 && atoms.Count > 0)
                {
                    Atom last = atoms[atoms.Count - 1];
                    bool own =
                        last.Kind == Kind.Stack
                        || !last.Look.Equals(dropped.Look)
                        || !SameFace(last.Face, dropped.Face)
                        || last.H != dropped.H
                        || last.Wf != dropped.Wf
                        || last.Slant != dropped.Slant
                        || last.Track != dropped.Track
                        || last.Bold != dropped.Bold
                        || last.Italic != dropped.Italic;
                    line.Push = own ? line.Lead : 0.0;
                }

                double textTop = 0.0;
                double textHigh = 0.0;
                double stackHigh = 0.0;
                bool words = false;
                line.InkRight = line.Left;
                double overhang = 0.0;

                foreach (Atom a in atoms)
                {
                    if (a.Kind == Kind.Stack)
                    {
                        stackHigh = Math.Max(stackHigh, a.StackHigh);
                        line.InkRight = Math.Max(line.InkRight, a.X + a.Right - overhang);
                        overhang += a.Overhang;
                        words = true;
                    }
                    else if (a.Kind == Kind.Word)
                    {
                        textTop = Math.Max(textTop, a.Top);
                        textHigh = Math.Max(textHigh, a.H);
                        line.InkRight = Math.Max(
                            line.InkRight,
                            (a.HasInk ? a.X + a.Right : a.X + a.Advance) - overhang
                        );
                        words = true;
                    }
                    else if (a.Kind == Kind.Spaces)
                    {
                        textTop = Math.Max(textTop, a.H);
                        textHigh = Math.Max(textHigh, a.H);
                    }
                }

                if (!words && atoms.Count > 0)
                {
                    Atom last = atoms[atoms.Count - 1];
                    line.InkRight = last.X + last.Advance;
                }

                if (textHigh <= 0.0 && stackHigh <= 0.0)
                {
                    textTop = textHigh = _h;
                }

                line.Top = Math.Max(textTop, stackHigh);
                line.BoxHigh = Math.Max(textHigh > 0.0 ? textTop + (textHigh / 3.0) : 0.0, stackHigh);
            }

            private static bool SameFace(CadFontFace a, CadFontFace b)
            {
                return ReferenceEquals(a, b)
                    || (
                        ReferenceEquals(a.Shx, b.Shx)
                        && ReferenceEquals(a.Big, b.Big)
                        && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)
                    );
            }

            private static bool HasWord(List<Atom> atoms)
            {
                foreach (Atom a in atoms)
                {
                    if (a.Kind != Kind.Spaces)
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>Sets a line across its box, as its paragraph is aligned.</summary>
            private void Align(Line line, double box, int across)
            {
                // Where the indents push a line's start past the right edge, AutoCAD 2021 justifies it to where it starts: 20 wide
                // and 2 high, \pxi6,l3,r3,qr; ends its word at 18, not at 14.
                double right = Math.Max(box - line.Format.Right, line.Left);
                double spare = right - line.InkRight;
                _layout.HasSpreadLines |= line.Align == 'j' || line.Align == 'd';
                char align =
                    !_exploding || (line.Align != 'j' && line.Align != 'd') ? line.Align
                    : line.Align == 'd' && !line.HasTab ? 'c'
                    : "lcr"[across];

                switch (align)
                {
                    case 'c':
                        line.Shift = spare / 2.0;
                        break;
                    case 'r':
                        line.Shift = spare;
                        break;
                    case 'j':
                        if (!line.Last && !line.HasTab && spare > 0.0)
                        {
                            int spaces = 0;

                            foreach (Atom a in line.Atoms)
                            {
                                spaces += a.Kind == Kind.Spaces ? a.Text.Length : 0;
                            }

                            double moved = 0.0;

                            foreach (Atom a in line.Atoms)
                            {
                                a.X += moved;

                                if (a.Kind == Kind.Spaces && spaces > 0)
                                {
                                    a.Spread = spare / spaces;
                                    moved += a.Text.Length * a.Spread;
                                }
                            }

                            line.InkRight += moved;
                        }

                        break;
                    case 'd':
                        if (!line.HasTab && spare > 0.0)
                        {
                            int letters = 0;

                            foreach (Atom a in line.Atoms)
                            {
                                letters += a.Kind == Kind.Stack ? 1 : a.Letters;
                            }

                            if (letters > 1)
                            {
                                double each = spare / (letters - 1);
                                double moved = 0.0;

                                foreach (Atom a in line.Atoms)
                                {
                                    a.X += moved;
                                    a.Spread = each;
                                    moved += (a.Kind == Kind.Stack ? 1 : a.Letters) * each;
                                }

                                line.InkRight += spare;
                            }
                        }

                        break;
                }
            }

            /// <summary>How far below the top of its column the first baseline of a column lies.</summary>
            private double Drop(Line line, bool exactly)
            {
                return Fall(line, exactly) + (line.First ? line.Format.Before : 0.0);
            }

            /// <summary>How far below the baseline before it a line's baseline lies.</summary>
            private double Pitch(Line before, Line line, bool exactly, double factor)
            {
                // Each line has a cell, as high as its own paragraph sets it, and its baseline a drop below the top of it: a
                // line set twice as far apart (8.333 for letters 2.5 high) before one set exactly at 4 (drop 10) is 8.333 - 2.5 + 10.
                Format g = before.Format;
                double third = _h / 3.0;
                double natural = exactly ? factor * 5.0 * third : factor * (before.BoxHigh + third);
                double cell =
                    g.Mode == 'm' ? Multiple(before)
                    : g.Mode == 'e' ? g.Factor * 5.0 * third
                    : g.Mode == 'a' ? 1.25 * AtLeast(before)
                    : natural;
                Format own = line.Format;
                return cell
                    - Fall(before, exactly)
                    + Fall(line, exactly)
                    + (before.Last ? g.After : 0.0)
                    + (line.First ? own.Before : 0.0);
            }

            /// <summary>
            /// The cell of a line set by a multiple (<c>\pxsm2;</c>): the factor times five fourths of its box, the box its
            /// tallest letters and their ink and a third of their height. The MTEXT's own factor and style do not count.
            /// </summary>
            private static double Multiple(Line line) => line.Format.Factor * 1.25 * line.BoxHigh;

            /// <summary>
            /// The box of a line set "at least" (<c>\pxsa2;</c>): as high as the line's own, or four thirds of the MTEXT's height
            /// times the factor, whichever is more. Its cell is five fourths of it.
            /// </summary>
            private double AtLeast(Line line) => Math.Max(line.BoxHigh, line.Format.Factor * 4.0 * _h / 3.0);

            /// <summary>How far below the top of its cell the baseline of a line lies.</summary>
            private double Fall(Line line, bool exactly)
            {
                Format g = line.Format;
                return g.Mode == 'e' ? g.Factor * _h
                    : g.Mode == 'a' ? AtLeast(line) - (line.BoxHigh - line.Top)
                    : g.Mode == 'm' ? line.Top
                    : exactly ? _h
                    : line.Top;
            }

            /// <summary>Sets the lines down their columns, puts the whole at the attachment point and writes the pieces out.</summary>
            private void Place(double box, int across, int down)
            {
                bool exactly = _text.LineSpacingStyle == DxfLineSpacingStyle.Exactly;
                double factor = _text.LineSpacingFactor > 0.0 ? _text.LineSpacingFactor : 1.0;
                DxfColumnType type = _columns ? _text.ColumnType : DxfColumnType.NoColumns;
                bool manual = type == DxfColumnType.DynamicColumns && !_text.ColumnAutoHeight;

                // Columns of their own heights are as many as are set, and one more, as high as its lines, takes what they do not hold.
                int fixedCount =
                    type == DxfColumnType.StaticColumns ? ColumnsOf(_text.ColumnCount)
                    : manual ? ColumnsOf(_text.ColumnCount) + 1
                    : int.MaxValue;
                int column = 0;
                Line before = null;
                var highs = new List<double>();
                double depth = 0.0;

                foreach (Line line in _lines)
                {
                    // How far the ink of the line hangs below its baseline. A run raised by \A counts as one on the baseline:
                    // AutoCAD 2021 gives "H{\H0.5x;g}" 2.5 high the height 2.867 under \A0, \A1 and \A2 alike.
                    line.Depth = 0.0;

                    foreach (Atom a in line.Atoms)
                    {
                        line.Depth = Math.Max(line.Depth, -a.Bottom);
                    }

                    if (_columns && before != null && line.StartsColumn && line.First && column < fixedCount - 1)
                    {
                        highs.Add(High(before, depth, exactly));
                        column++;
                        before = null;
                    }

                    double at = before == null ? Drop(line, exactly) : depth + Pitch(before, line, exactly, factor);
                    double limit = ColumnHigh(type, manual, column);

                    if (
                        _columns
                        && before != null
                        && limit > 0.0
                        && at + line.Depth > limit + 1E-9
                        && column < fixedCount - 1
                    )
                    {
                        highs.Add(High(before, depth, exactly));
                        column++;
                        before = null;
                        at = Drop(line, exactly);
                    }

                    line.Column = column;
                    line.Baseline = -at;
                    depth = at;
                    before = line;
                }

                highs.Add(before == null ? 0.0 : High(before, depth, exactly));
                int count =
                    !_columns ? 1
                    : fixedCount != int.MaxValue && !manual ? fixedCount
                    : highs.Count;
                double gutter = _columns ? Math.Max(0.0, _text.ColumnGutterWidth) : 0.0;
                double total = (count * box) + ((count - 1) * gutter);
                double actualHigh = 0.0;

                foreach (double one in highs)
                {
                    actualHigh = Math.Max(actualHigh, one);
                }

                // The height the block is hung by: of the columns where there are any, else of the lines.
                double defined = 0.0;

                for (int c = 0; c < count && _columns; c++)
                {
                    defined = Math.Max(defined, ColumnHigh(type, manual, c));
                }

                double hung = _columns && defined > 0.0 ? defined : actualHigh;
                double left =
                    across == 0 ? 0.0
                    : across == 1 ? -total / 2.0
                    : -total;
                double top =
                    down == 0 ? 0.0
                    : down == 1 ? hung / 2.0
                    : hung;
                var shifts = new double[highs.Count];

                for (int c = 0; c < highs.Count; c++)
                {
                    // Columns of their own heights hang by the greatest, as those of one height by their own.
                    double room = _columns && defined > 0.0 && !manual ? ColumnHigh(type, manual, c) : hung;
                    room = room > 0.0 ? room : hung;
                    shifts[c] =
                        top
                        - (
                            down == 0 ? 0.0
                            : down == 1 ? (room - highs[c]) / 2.0
                            : room - highs[c]
                        );
                }

                double inkLeft = double.MaxValue;
                double inkRight = double.MinValue;
                double inkBottom = double.MaxValue;
                double inkTop = double.MinValue;
                double widest = 0.0;

                for (int n = 0; n < _lines.Count; n++)
                {
                    Line line = _lines[n];
                    double x = left + (line.Column * (box + gutter)) + line.Shift + line.Push;
                    double y = line.Baseline + shifts[line.Column];
                    double lineHigh = exactly ? _h : line.Top;
                    Write(line, n, x, y, lineHigh);

                    if (_editing)
                    {
                        double columnLeft = left + (line.Column * (box + gutter));
                        Map(line, n, x, y, columnLeft, columnLeft + box);
                    }

                    if (line.Atoms.Count > 0)
                    {
                        inkLeft = Math.Min(inkLeft, x + line.Left);
                        inkRight = Math.Max(inkRight, x + line.InkRight);
                        widest = Math.Max(widest, line.InkRight - line.Left);
                    }

                    inkBottom = Math.Min(inkBottom, y - line.Depth);
                    inkTop = Math.Max(inkTop, y + line.Top);
                }

                if (inkLeft > inkRight)
                {
                    inkLeft = inkRight = left;
                }

                if (inkBottom > inkTop)
                {
                    inkBottom = inkTop = top;
                }

                // AutoCAD's box is as high as the columns are set, as the tallest is where each has a height of its own, and with no columns as the lines or the height given, whichever is more.
                double high =
                    !_columns ? Math.Max(_text.Height, actualHigh)
                    : manual || defined <= 0.0 ? actualHigh
                    : defined;
                double boxTop =
                    down == 0 ? 0.0
                    : down == 1 ? high / 2.0
                    : high;
                _layout.LineCount = _lines.Count;
                _layout.ColumnLines = highs;
                _layout.ColumnCount = count;
                _layout.ActualWidth = widest;
                _layout.ActualHeight = actualHigh;
                _layout.FirstLineDepth = _lines.Count > 0 ? _lines[0].Depth : 0.0;
                _layout.LastLineDepth = _lines.Count > 0 ? _lines[_lines.Count - 1].Depth : 0.0;
                _layout.Ink = new[] { inkLeft, inkBottom, inkRight, inkTop };
                _layout.TextBox = _columns
                    ? new[] { left, top - (defined > 0.0 ? defined : actualHigh), left + total, top }
                    : new[] { left, boxTop - high, left + total, boxTop };
                _layout.Box = new[] { left, boxTop - high, left + total, boxTop };
                _layout.MaskBoxes = _columns
                    ? ColumnBoxes(type, manual, count, highs, left, box, gutter, down)
                    : new[] { _layout.TextBox };

                if (_editing)
                {
                    Fill();
                }
            }

            /// <summary>
            /// The box of each column a mask is drawn in: as wide as the column, as high as it is set or its lines are, whichever is
            /// more (the lines of the column which holds the rest), and at the attachment as the lines of that column are, the top
            /// of it on the location, its middle or its bottom.
            /// </summary>
            private List<double[]> ColumnBoxes(
                DxfColumnType type,
                bool manual,
                int count,
                List<double> highs,
                double left,
                double box,
                double gutter,
                int down
            )
            {
                var boxes = new List<double[]>(count);

                for (int c = 0; c < count; c++)
                {
                    double high = Math.Max(ColumnHigh(type, manual, c), c < highs.Count ? highs[c] : 0.0);
                    double top =
                        down == 0 ? 0.0
                        : down == 1 ? high / 2.0
                        : high;
                    double x = left + (c * (box + gutter));
                    boxes.Add(new[] { x, top - high, x + box, top });
                }

                return boxes;
            }

            /// <summary>Sets where the places of a line's atoms stand, letter by letter, as <see cref="Write"/> sets the letters.</summary>
            private void Map(Line line, int number, double x, double y, double columnLeft, double columnRight)
            {
                PlaceMap map = _layout.Places;
                var lineBox = new LineBox
                {
                    Baseline = y,
                    Top = y + line.Top,
                    Bottom = y - Math.Max(line.Depth, _h / 3.0),
                    Left = x + line.Left,
                    Column = line.Column,
                    ColumnLeft = columnLeft,
                    ColumnRight = columnRight,
                };
                map.Lines.Add(lineBox);
                int lastDistributed = LastDistributedAtom(line);

                for (int idx = 0; idx < line.Atoms.Count; idx++)
                {
                    Atom a = line.Atoms[idx];
                    bool isLastDistributed = idx == lastDistributed;
                    double ax = x + a.X;

                    if (a.Place >= 0 && a.Place < map.Line.Length)
                    {
                        if (lineBox.FirstPlace < 0)
                        {
                            lineBox.FirstPlace = a.Place;
                        }

                        lineBox.LastPlace = Math.Max(lineBox.LastPlace, a.Place);
                    }

                    if (a.Single || a.Kind == Kind.Tab)
                    {
                        int spreadCount = isLastDistributed ? Math.Max(0, a.Letters - 1) : a.Letters;
                        double end = ax + a.Advance + (a.Kind == Kind.Tab ? 0.0 : spreadCount * a.Spread);

                        if (map.Line[a.Place] < 0)
                        {
                            Set(map, a.Place, ax, end, number);
                        }
                        else if (map.Line[a.Place] == number)
                        {
                            map.Right[a.Place] = Math.Max(map.Right[a.Place], end);
                            map.EndRight[a.Place] = Math.Max(map.EndRight[a.Place], end);
                        }
                        else if (number > map.EndLine[a.Place])
                        {
                            map.EndLine[a.Place] = number;
                            map.EndRight[a.Place] = end;
                        }
                        else if (number == map.EndLine[a.Place])
                        {
                            map.EndRight[a.Place] = Math.Max(map.EndRight[a.Place], end);
                        }

                        continue;
                    }

                    double pen = ax;
                    int i = 0;

                    while (i < a.Text.Length)
                    {
                        int from = i;
                        CadTextInk.Letter letter = a.Ink.Next(a.Text, ref i);
                        double step = a.Ink.Tracked(letter.Advance, a.Track) * a.H * a.Wf;
                        double trail = isLastDistributed && i >= a.Text.Length ? 0.0 : a.Spread;

                        for (int k = from; k < i && a.Place + k < map.Line.Length; k++)
                        {
                            Set(map, a.Place + k, k == from ? pen : pen + step, pen + step + trail, number);
                            lineBox.LastPlace = Math.Max(lineBox.LastPlace, a.Place + k);
                        }

                        pen += step + a.Spread;
                    }
                }
            }

            private static int LastDistributedAtom(Line line)
            {
                if (line.Align != 'd')
                {
                    return -1;
                }

                for (int i = line.Atoms.Count - 1; i >= 0; i--)
                {
                    if (line.Atoms[i].Kind != Kind.Tab)
                    {
                        return i;
                    }
                }

                return -1;
            }

            private static void Set(PlaceMap map, int place, double x, double right, int line)
            {
                map.X[place] = x;
                map.Right[place] = right;
                map.Line[place] = line;
                map.EndRight[place] = right;
                map.EndLine[place] = line;
            }

            /// <summary>Puts each place the lines did not set after the place before it, or at the left of its paragraph's first line.</summary>
            private void Fill()
            {
                PlaceMap map = _layout.Places;
                int end = map.Line.Length;

                for (int p = 0; p < _paragraphPlace.Count; p++)
                {
                    int first = _paragraphPlace[p];
                    int last = p + 1 < _paragraphPlace.Count ? _paragraphPlace[p + 1] - 1 : end - 1;

                    for (int q = first; q <= last && q < end; q++)
                    {
                        if (map.Line[q] >= 0)
                        {
                            continue;
                        }

                        if (q > first)
                        {
                            Set(map, q, map.EndRight[q - 1], map.EndRight[q - 1], map.EndLine[q - 1]);
                        }
                        else
                        {
                            int line = Math.Min(_paragraphLine[p], map.Lines.Count - 1);
                            double x = line >= 0 ? map.Lines[line].Left : 0.0;
                            Set(map, q, x, x, Math.Max(0, line));
                        }
                    }
                }
            }

            /// <summary>
            /// How high a column of lines is, from its top to below its last line: the ink below it, or a third of the MTEXT's
            /// height where the lines are set by a rule. Under a paragraph set exactly it is the box of the last line and a third
            /// of the height for each of its factor below the top of the last cell, or the cell where that is less (5.833 for
            /// letters 2.5 high at 3). Under one set by a multiple it is the box of the last line, or its cell where that is
            /// less (a multiple under 0.8); under one set "at least", the third of the last line's tallest letters below its
            /// baseline.
            /// </summary>
            private double High(Line last, double depth, bool exactly)
            {
                Format g = last.Format;

                if (g.Mode == 'e')
                {
                    return depth
                        - (g.Factor * _h)
                        + Math.Min(g.Factor * 5.0 * _h / 3.0, last.BoxHigh + (g.Factor * _h / 3.0));
                }

                if (g.Mode == 'm')
                {
                    return depth - last.Top + Math.Min(last.BoxHigh, Multiple(last));
                }

                if (g.Mode == 'a')
                {
                    return depth + (last.BoxHigh - last.Top);
                }

                return depth + (exactly ? _h / 3.0 : last.Depth);
            }

            /// <summary>The height a column holds its lines in; nought for no bound.</summary>
            private double ColumnHigh(DxfColumnType type, bool manual, int column)
            {
                if (type == DxfColumnType.NoColumns)
                {
                    return 0.0;
                }

                if (manual)
                {
                    // The column past those set has no bound.
                    if (column >= _text.ColumnCount)
                    {
                        return 0.0;
                    }

                    double own = _text.ColumnHeight(column);
                    return own > 0.0 ? own : _text.Height;
                }

                return _text.Height;
            }

            /// <summary>
            /// How far <c>\A1</c> and <c>\A2</c> move a stack from where its lower part stands on the baseline: the words of
            /// the line are raised to the middle or the top of the line, and the stack goes to them by its upper part's
            /// baseline, whatever its letters. Under <c>\A1</c> the middle of the gap between the halves stands at the middle
            /// of the line (a diagonal fraction's upper baseline at it), under <c>\A2</c> the top of the upper part's letters at
            /// its top, as AutoCAD 2021 explodes them: "\A1;H\S+0,1^-2;" 2.5 high has the baselines of +0,1 and -2 at 1.667
            /// above and 1.677 below that of H, and "\A1;H\S+1^-0,2;" at 1.667 above and 2.171 below.
            /// </summary>
            private static double StackRise(Atom a, double lineHigh)
            {
                int align = a.Look.Align ?? 0;

                if (align == 1)
                {
                    double gap = a.Diagonal ? 0.0 : a.H / 6.0;
                    return (lineHigh / 2.0) + gap - a.UpperY;
                }

                return align == 2 ? lineHigh - a.H - a.UpperY : 0.0;
            }

            /// <summary>How far a run stands above the baseline of its line (<c>\A1;</c> centred, <c>\A2;</c> at the top).</summary>
            private static double Rise(Atom a, double lineHigh)
            {
                if (a.Kind == Kind.Stack || a.Kind == Kind.Tab || !a.Look.Align.HasValue)
                {
                    return 0.0;
                }

                return a.Look.Align.Value == 1 ? (lineHigh - a.H) / 2.0
                    : a.Look.Align.Value == 2 ? lineHigh - a.H
                    : 0.0;
            }

            /// <summary>Writes the pieces and strokes of a line, the atoms that follow one another in one look as one piece.</summary>
            private void Write(Line line, int number, double x, double y, double lineHigh)
            {
                Piece open = null;
                Atom openAtom = null;
                int lastDistributed = LastDistributedAtom(line);

                for (int idx = 0; idx < line.Atoms.Count; idx++)
                {
                    Atom a = line.Atoms[idx];
                    bool isLastDistributed = idx == lastDistributed;

                    if (a.Kind == Kind.Tab)
                    {
                        open = null;
                        continue;
                    }

                    double ax = x + a.X;

                    if (a.Kind == Kind.Stack)
                    {
                        open = null;
                        double sy = y + StackRise(a, lineHigh);

                        // AutoCAD 2021 explodes a half with nothing in it too, into an empty TEXT where the half would stand.
                        _layout.HasSpreadLines |= a.Upper.Length == 0 || a.Lower.Length == 0;
                        AddHalf(a, a.Upper, ax + a.UpperX, sy + a.UpperY, number, line.Column, a.UpperAdvance);
                        AddHalf(a, a.Lower, ax + a.LowerX, sy, number, line.Column, a.LowerAdvance);

                        if (a.Bar != null)
                        {
                            _layout._strokes.Add(
                                new Stroke
                                {
                                    X0 = ax + a.Bar[0],
                                    Y0 = sy + a.Bar[1],
                                    X1 = ax + a.Bar[2],
                                    Y1 = sy + a.Bar[3],
                                    Look = a.Look,
                                    IsBar = true,
                                }
                            );
                        }

                        continue;
                    }

                    double ay = y + Rise(a, lineHigh);
                    // AutoCAD 2021 explodes a tracked run, "{\T1.6;a m}", into one TEXT "a m".
                    _layout.HasSpreadLines |= a.Track != 1.0;
                    bool apart = a.Spread != 0.0 || (a.Track != 1.0 && !_exploding);
                    int spreadCount = isLastDistributed ? Math.Max(0, a.Letters - 1) : a.Letters;
                    double end = ax + a.Advance + (spreadCount * a.Spread);

                    if (apart)
                    {
                        // Letters set apart are each a piece of its own.
                        open = null;
                        double pen = ax;
                        int i = 0;

                        while (i < a.Text.Length)
                        {
                            int from = i;
                            CadTextInk.Letter letter = a.Ink.Next(a.Text, ref i);
                            double step = a.Ink.Tracked(letter.Advance, a.Track) * a.H * a.Wf;

                            if (
                                a.Kind == Kind.Word
                                && !(i - from == 1 && a.Text[from] == '\u00A0' && UsesFallbackHardSpace(a))
                            )
                            {
                                Add(a, a.Text.Substring(from, i - from), pen, ay, number, line.Column).Advance = step;
                            }

                            pen += step + a.Spread;
                        }
                    }
                    else if (a.Kind == Kind.Word && a.Text.IndexOf('\u00A0') >= 0 && UsesFallbackHardSpace(a))
                    {
                        open = null;
                        AddWords(a, a.Text, ax, ay, number, line.Column, a.Advance);
                    }
                    else if (
                        open != null
                        && ReferenceEquals(openAtom.Look, a.Look)
                        && ReferenceEquals(openAtom.Face, a.Face)
                        && Math.Abs(open.X + open.Advance - ax) < 1E-9
                        && Math.Abs(open.Y - ay) < 1E-9
                    )
                    {
                        open.Text += a.Text;
                        open.Advance += a.Advance;
                    }
                    else
                    {
                        open = Add(a, a.Text, ax, ay, number, line.Column);
                        open.Advance = a.Advance;
                        openAtom = a;
                    }

                    Marks(a, ax, end, ay);
                }
            }

            private static bool UsesFallbackHardSpace(Atom a) =>
                a.Face.Shx != null && !ShxText.HasOwnGlyph(a.Face.Shx, 0xA0);

            /// <summary>A half of a stack: its words, or for EXPLODE an empty piece where the half has none.</summary>
            private void AddHalf(Atom a, string text, double x, double y, int number, int column, double advance)
            {
                if (text.Length > 0)
                {
                    AddWords(a, text, x, y, number, column, advance);
                }
                else if (_exploding)
                {
                    Add(a, text, x, y, number, column).IsEmptyHalf = true;
                }
            }

            private void AddWords(Atom a, string text, double x, double y, int number, int column, double advance)
            {
                if (text.IndexOf('\u00A0') < 0 || !UsesFallbackHardSpace(a))
                {
                    Add(a, text, x, y, number, column).Advance = advance;
                    return;
                }

                double pen = x;
                int i = 0;

                while (i < text.Length)
                {
                    if (text[i] == '\u00A0')
                    {
                        CadTextInk.Letter space = a.Ink.Next(text, ref i);
                        pen += a.Ink.Tracked(space.Advance, a.Track) * a.H * a.Wf;
                        continue;
                    }

                    int from = i;
                    double segAdvance = 0.0;

                    while (i < text.Length && text[i] != '\u00A0')
                    {
                        CadTextInk.Letter letter = a.Ink.Next(text, ref i);
                        segAdvance += a.Ink.Tracked(letter.Advance, a.Track) * a.H * a.Wf;
                    }

                    Add(a, text.Substring(from, i - from), pen, y, number, column).Advance = segAdvance;
                    pen += segAdvance;
                }
            }

            private Piece Add(Atom a, string text, double x, double y, int line, int column)
            {
                var piece = new Piece
                {
                    Text = text,
                    X = x,
                    Y = y,
                    Look = a.Look,
                    Face = a.Face,
                    Ink = a.Ink,
                    Height = a.H,
                    WidthFactor = a.Wf,
                    Slant = a.Slant,
                    Bold = a.Bold,
                    Italic = a.Italic,
                    Line = line,
                    Column = column,
                };
                _layout._pieces.Add(piece);
                return piece;
            }

            /// <summary>The lines under, through and over an atom, each joined to the one before it where it goes on from it.</summary>
            private void Marks(Atom a, double from, double to, double y)
            {
                CadMTextLook look = a.Look;

                if (!look.Underline && !look.Strikethrough && !look.Overline)
                {
                    return;
                }

                for (int level = 0; level < 3; level++)
                {
                    if (
                        !(
                            level == 0 ? look.Underline
                            : level == 1 ? look.Strikethrough
                            : look.Overline
                        )
                    )
                    {
                        continue;
                    }

                    double at =
                        y
                        + (
                            (
                                level == 0 ? -0.2
                                : level == 1 ? 0.5
                                : 1.2
                            ) * a.H
                        );
                    Stroke joined = null;

                    for (int s = _layout._strokes.Count - 1; s >= 0 && s >= _layout._strokes.Count - 3; s--)
                    {
                        Stroke last = _layout._strokes[s];

                        if (
                            ReferenceEquals(last.Look, look)
                            && Math.Abs(last.Y0 - at) < 1E-9
                            && Math.Abs(last.Y1 - at) < 1E-9
                            && Math.Abs(last.X1 - from) < 1E-9
                        )
                        {
                            joined = last;
                            break;
                        }
                    }

                    if (joined != null)
                    {
                        joined.X1 = to;
                    }
                    else
                    {
                        _layout._strokes.Add(
                            new Stroke
                            {
                                X0 = from,
                                Y0 = at,
                                X1 = to,
                                Y1 = at,
                                Look = look,
                            }
                        );
                    }
                }
            }
        }
    }
}
