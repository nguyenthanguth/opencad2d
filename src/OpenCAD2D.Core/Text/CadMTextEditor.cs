using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The words of an MTEXT being edited in place, as AutoCAD's text editor holds them: letters of a look each, paragraphs, a
    /// caret and a selection, and what the Text Editor tab does to them, each written back by <see cref="Contents"/> in AutoCAD's
    /// codes (<see cref="CadMTextContent"/>). It knows no window: the editor on the canvas and a test call it the same way.
    /// </summary>
    /// <remarks>
    /// Places are counted in letters from the start, a paragraph break one, a symbol or a stack one. A look set with nothing
    /// selected is the look of the letters typed next, as in AutoCAD; with letters selected it is theirs. "AB CD" with CD
    /// selected and made bold, in an MTEXT 2.5 high of a style in Arial, writes <c>AB {\fArial|b1|i0|c0|p34;CD}</c>. Bold and
    /// italic need a TrueType font: on letters of an SHX font they do nothing (<see cref="CanBold"/>). Each change can be
    /// taken back by <see cref="Undo"/> while the editor is open; closing it is one undo step of the drawing.
    /// </remarks>
    public sealed class CadMTextEditor
    {
        // The look of a list's bullet, as AutoCAD 2021's Bullets and Numbering writes it: the Symbol font, its symbol character set.
        private static readonly CadMTextLook BulletLook = CadMTextContent
            .Parse("{\\fSymbol|b0|i0|c2|p18;x}", 1.0)
            .Paragraphs[0]
            .Runs[0]
            .Look;

        private readonly Stack<State> _undo = new Stack<State>();
        private readonly Stack<State> _redo = new Stack<State>();
        private List<Cell> _cells = new List<Cell>();
        private List<char> _alignments = new List<char>();
        private List<string> _paragraphCodes = new List<string>();
        private CadMTextLook _pending;
        private readonly IReadOnlyList<string> _fieldShown;
        private CadMTextLook _matchLook;
        private State _changeStart;
        private bool _changed;

        /// <summary>Opens the words of an MTEXT for editing.</summary>
        /// <param name="contents">The words with their codes.</param>
        /// <param name="height">The MTEXT's height.</param>
        /// <param name="styleFont">The font of the MTEXT's style: a TrueType family (Arial) or an SHX file (romans); null for none known.</param>
        /// <param name="styleIsShx">Whether the style's font is an SHX file, whose letters cannot be bold or italic.</param>
        /// <param name="defaultAlignment">How a paragraph with no alignment code is aligned, l, c or r, as the MTEXT's attachment says.</param>
        public CadMTextEditor(
            string contents,
            double height,
            string styleFont = null,
            bool styleIsShx = false,
            char defaultAlignment = 'l'
        )
            : this(contents, height, CadMTextFrame.Of(0.0), styleFont, styleIsShx, defaultAlignment) { }

        /// <summary>Opens the words of an MTEXT for editing in its box: the width, height and columns the ruler and Column Settings change.</summary>
        /// <param name="contents">The words with their codes.</param>
        /// <param name="height">The MTEXT's height.</param>
        /// <param name="frame">The MTEXT's box as it is (<see cref="CadMTextFrame.Of(DxfMText)"/>); null for none.</param>
        /// <param name="styleFont">The font of the MTEXT's style: a TrueType family (Arial) or an SHX file (romans); null for none known.</param>
        /// <param name="styleIsShx">Whether the style's font is an SHX file, whose letters cannot be bold or italic.</param>
        /// <param name="defaultAlignment">How a paragraph with no alignment code is aligned, l, c or r, as the MTEXT's attachment says.</param>
        public CadMTextEditor(
            string contents,
            double height,
            CadMTextFrame frame,
            string styleFont = null,
            bool styleIsShx = false,
            char defaultAlignment = 'l'
        )
            : this(contents, height, frame, 1.0, styleFont, styleIsShx, defaultAlignment) { }

        /// <summary>
        /// Opens the words of an MTEXT in a style of letters of another width for editing in its box: a width in times of the
        /// style's (<c>{\W1.2x;ABC}</c>) is read as times that width, 0.96 in a style of 0.8, as AutoCAD 2021 draws it, and
        /// written back as that width (<c>\W0.9600;</c>).
        /// </summary>
        /// <param name="contents">The words with their codes.</param>
        /// <param name="height">The MTEXT's height.</param>
        /// <param name="frame">The MTEXT's box as it is (<see cref="CadMTextFrame.Of(DxfMText)"/>); null for none.</param>
        /// <param name="styleWidth">The width factor of the MTEXT's style; 1 where it is not above nought.</param>
        /// <param name="styleFont">The font of the MTEXT's style: a TrueType family (Arial) or an SHX file (romans); null for none known.</param>
        /// <param name="styleIsShx">Whether the style's font is an SHX file, whose letters cannot be bold or italic.</param>
        /// <param name="defaultAlignment">How a paragraph with no alignment code is aligned, l, c or r, as the MTEXT's attachment says.</param>
        /// <param name="fieldShown">The words each field written among the words as <c>%&lt;\AcVar Date&gt;%</c> came to, in the order of the fields: each is one place, shown as its words and written as its code.</param>
        public CadMTextEditor(
            string contents,
            double height,
            CadMTextFrame frame,
            double styleWidth,
            string styleFont = null,
            bool styleIsShx = false,
            char defaultAlignment = 'l',
            IReadOnlyList<string> fieldShown = null
        )
        {
            _fieldShown = fieldShown;
            StyleWidth = styleWidth > 0.0 && !double.IsInfinity(styleWidth) ? styleWidth : 1.0;
            Height = height;
            StyleFont = styleFont;
            StyleIsShx = styleIsShx;
            DefaultAlignment = defaultAlignment == '\0' ? 'l' : defaultAlignment;
            Original = contents ?? string.Empty;
            OriginalFrame = frame ?? CadMTextFrame.Of(0.0);
            Frame = OriginalFrame;
            Load(CadMTextContent.Parse(Original, height, StyleWidth, fieldShown));
        }

        /// <summary>Raised when the words, the looks, the caret or the selection change.</summary>
        public event EventHandler Changed;

        /// <summary>
        /// Gets a number that goes up with every change of the words, their looks or the box, and stays where it is when only the
        /// caret or the selection moves: what was laid out at one revision is still right at it.
        /// </summary>
        internal int Revision { get; private set; }

        /// <summary>Gets the words as they were when the editor opened.</summary>
        public string Original { get; }

        /// <summary>Gets the MTEXT's height, of which a run's height is written as a factor.</summary>
        public double Height { get; }

        /// <summary>Gets the width factor of the MTEXT's style, of which a width in times (<c>\W1.2x;</c>) is read; 1 for none given.</summary>
        public double StyleWidth { get; }

        /// <summary>Gets the font of the MTEXT's style.</summary>
        public string StyleFont { get; }

        /// <summary>Gets whether the style's font is an SHX file.</summary>
        public bool StyleIsShx { get; }

        /// <summary>Gets how a paragraph with no alignment code is aligned.</summary>
        public char DefaultAlignment { get; }

        /// <summary>Gets the number of places: letters, symbols and paragraph breaks.</summary>
        public int Length => _cells.Count;

        /// <summary>Gets the place of the caret, 0 to <see cref="Length"/>.</summary>
        public int Caret { get; private set; }

        /// <summary>Gets the other end of the selection; the caret where nothing is selected.</summary>
        public int Anchor { get; private set; }

        /// <summary>Gets where the selection starts.</summary>
        public int SelectionStart => Math.Min(Caret, Anchor);

        /// <summary>Gets how many places are selected.</summary>
        public int SelectionLength => Math.Abs(Caret - Anchor);

        /// <summary>Gets the words as shown, a line feed for each paragraph break, a symbol as its letter (° for <c>%%d</c>).</summary>
        public string Text
        {
            get
            {
                var builder = new StringBuilder();

                foreach (Cell cell in _cells)
                {
                    builder.Append(cell.Break ? "\n" : cell.Text);
                }

                return builder.ToString();
            }
        }

        /// <summary>Gets the selected words as shown.</summary>
        public string SelectedText
        {
            get
            {
                var builder = new StringBuilder();

                for (int i = SelectionStart; i < SelectionStart + SelectionLength; i++)
                {
                    builder.Append(_cells[i].Break ? "\n" : _cells[i].Text);
                }

                return builder.ToString();
            }
        }

        /// <summary>Gets the look the ribbon shows: of the letters typed next where nothing is selected, else of the first selected.</summary>
        public CadMTextLook CurrentLook
        {
            get
            {
                if (SelectionLength > 0)
                {
                    int at = SelectionStart;

                    while (at < SelectionStart + SelectionLength && at < _cells.Count && _cells[at].Break)
                    {
                        at++;
                    }

                    if (at < SelectionStart + SelectionLength && at < _cells.Count && !_cells[at].Break)
                    {
                        return _cells[at].Look;
                    }

                    return SelectionStart > 0 && !_cells[SelectionStart - 1].Break
                        ? _cells[SelectionStart - 1].Look
                        : CadMTextLook.Plain;
                }

                return TypingLook;
            }
        }

        /// <summary>Gets whether bold and italic can be given to the look shown: its font, or the style's, is a TrueType font.</summary>
        public bool CanBold => CurrentLook.Font != null ? !CurrentLook.IsShx : !StyleIsShx;

        /// <summary>Gets the alignment of the paragraph the caret is in: l, c, r, j or d.</summary>
        public char Alignment
        {
            get
            {
                char alignment = _alignments[ParagraphOf(Caret)];
                return alignment == '\0' ? DefaultAlignment : alignment;
            }
        }

        /// <summary>Gets the alignment a paragraph carries of its own: l, c, r, j or d; nought where it follows the MTEXT's attachment.</summary>
        /// <param name="paragraph">The paragraph, from nought.</param>
        /// <returns>Its own alignment.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when there is no such paragraph.</exception>
        public char OwnAlignmentOf(int paragraph)
        {
            if (paragraph < 0 || paragraph >= _alignments.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(paragraph),
                    paragraph,
                    "The words have " + _alignments.Count + " paragraphs, counted from nought."
                );
            }

            return _alignments[paragraph];
        }

        /// <summary>Gets whether a change can be taken back.</summary>
        public bool CanUndo => _undo.Count > 0;

        /// <summary>Gets whether a change taken back can be made again.</summary>
        public bool CanRedo => _redo.Count > 0;

        /// <summary>Gets the MTEXT's box as it was when the editor opened.</summary>
        public CadMTextFrame OriginalFrame { get; }

        /// <summary>Gets the MTEXT's box as the ruler and Column Settings have it now.</summary>
        public CadMTextFrame Frame { get; private set; }

        /// <summary>Gets whether a ruler drag is going on (<see cref="BeginChange"/>): its changes are one undo step when it ends.</summary>
        public bool IsChanging => _changeStart != null;

        /// <summary>Gets how many paragraphs the words make, at least one.</summary>
        public int ParagraphCount => _paragraphCodes.Count;

        /// <summary>Gets the first and the last paragraph the selection, or the caret, is in.</summary>
        public (int First, int Last) SelectedParagraphs =>
            (ParagraphOf(SelectionStart), ParagraphOf(SelectionStart + SelectionLength));

        /// <summary>Gets how the caret's paragraph is set, or the first selected one's, as the ruler shows it.</summary>
        public CadMTextParagraphFormat CurrentFormat => FormatOf(SelectedParagraphs.First);

        /// <summary>
        /// Gets how a paragraph is set: its own codes over those of the paragraphs before it, as AutoCAD carries them on. In an
        /// MTEXT 2.5 high, <c>\pxt4;A\PB</c> has a tab stop at 10 in both paragraphs.
        /// </summary>
        /// <param name="paragraph">The paragraph, from nought.</param>
        /// <returns>Its format.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when there is no such paragraph.</exception>
        public CadMTextParagraphFormat FormatOf(int paragraph)
        {
            if (paragraph < 0 || paragraph >= _paragraphCodes.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(paragraph),
                    paragraph,
                    "The words have " + _paragraphCodes.Count + " paragraphs, counted from nought."
                );
            }

            CadMTextParagraphFormat format = CadMTextParagraphFormat.Default;

            for (int p = 0; p <= paragraph; p++)
            {
                format = CadMTextParagraphFormat.Read(format, _paragraphCodes[p], Height);
            }

            return format;
        }

        /// <summary>
        /// Changes how the selected paragraphs, or the caret's, are set: their indents, tab stops and spacing, one undo step.
        /// Each is written as AutoCAD writes it, what differs from the paragraph before, and the paragraph after them is
        /// written back to how it was: a tab stop at 10 set on the first of "A", "B" in an MTEXT 2.5 high writes
        /// <c>\pxt4;A\P\ptz;B</c>.
        /// </summary>
        /// <param name="change">What becomes of each paragraph's format.</param>
        /// <exception cref="ArgumentNullException">Thrown when the change is null.</exception>
        public void SetFormat(Func<CadMTextParagraphFormat, CadMTextParagraphFormat> change)
        {
            if (change == null)
            {
                throw new ArgumentNullException(nameof(change));
            }

            (int first, int last) = SelectedParagraphs;
            string[] codes = FormatCodes(change, first, last);

            if (codes == null)
            {
                return;
            }

            Save();
            _paragraphCodes = new List<string>(codes);
            Raise();
        }

        /// <summary>
        /// Labels the selected paragraphs, or the caret's, as a list, as AutoCAD 2021's Bullets and Numbering does, one undo
        /// step: each opens with its label and a tab, the paragraphs hanging 3 heights in with a tab stop there, and a label one
        /// had is replaced. In an MTEXT 2.5 high, "Plate", "Beam" numbered is written <c>\pxi-3,l3,t3;1.\tPlate\P2.\tBeam</c>
        /// and bulleted <c>\pxi-3,l3,t3;{\fSymbol|b0|i0|c2|p18;·\t}Plate\P{\fSymbol|b0|i0|c2|p18;·\t}Beam</c>, as AutoCAD's
        /// TextEditor writes them (probed). <see cref="CadMTextNumbering.Off"/> takes the labels, the indent and the stop away.
        /// </summary>
        /// <param name="numbering">The labels.</param>
        public void SetNumbering(CadMTextNumbering numbering)
        {
            (int first, int last) = SelectedParagraphs;
            double hang = 3.0 * Height;
            bool listed = numbering != CadMTextNumbering.Off;
            string[] codes = FormatCodes(
                f =>
                    listed
                        ? f.WithIndents(0.0, hang, f.RightIndent)
                            .WithTabStops(
                                new[] { new CadMTextTabStop(hang) }.Concat(
                                    f.TabStops.Where(t => t.Position > hang + 1E-9)
                                )
                            )
                        : f.WithIndents(0.0, 0.0, f.RightIndent)
                            .WithTabStops(f.TabStops.Where(t => Math.Abs(t.Position - hang) > 1E-9)),
                first,
                last
            );
            var starts = new List<int>();
            int at = 0;

            for (int p = 0; p <= last; p++)
            {
                if (p >= first)
                {
                    starts.Add(at);
                }

                while (at < _cells.Count && !_cells[at].Break)
                {
                    at++;
                }

                at++;
            }

            bool any = codes != null;

            for (int k = starts.Count - 1; k >= 0 && !any; k--)
            {
                any = LabelLength(starts[k]) > 0;
            }

            if (!any && !listed)
            {
                return;
            }

            Save();

            if (codes != null)
            {
                _paragraphCodes = new List<string>(codes);
            }

            // From the last paragraph back, so that the places of those before stay as they were.
            for (int k = starts.Count - 1; k >= 0; k--)
            {
                int start = starts[k];
                int removed = LabelLength(start);
                _cells.RemoveRange(start, removed);
                List<Cell> label = listed ? Label(numbering, k, start) : new List<Cell>();
                _cells.InsertRange(start, label);
                Caret = Shifted(Caret, start, removed, label.Count);
                Anchor = Shifted(Anchor, start, removed, label.Count);
            }

            _pending = null;
            Raise();
        }

        /// <summary>
        /// Starts or continues the numbering of the list the first selected paragraph is in, as the Start and Continue items of
        /// Bullets and Numbering do, one undo step: Start numbers that paragraph 1 (or a, A) and the paragraphs of the same list
        /// after it from there, so that with the caret in Beam, <c>1.\tPlate\P2.\tBeam\P3.\tColumn</c> becomes
        /// <c>1.\tPlate\P1.\tBeam\P2.\tColumn</c>; Continue numbers it on from the paragraph before, which puts the second
        /// back. A list is the run of paragraphs with the same kind of label. Nothing is done, and false answered, for a
        /// paragraph with no number or letter label (none, or a bullet), or for Continue where the paragraph before has not the
        /// same kind of label.
        /// </summary>
        /// <param name="continuePrevious">True for Continue, false for Start.</param>
        /// <returns>Whether any label changed.</returns>
        public bool RenumberList(bool continuePrevious)
        {
            var starts = new List<int>();
            int at = 0;

            for (int p = 0; p < _paragraphCodes.Count; p++)
            {
                starts.Add(at);

                while (at < _cells.Count && !_cells[at].Break)
                {
                    at++;
                }

                at++;
            }

            int first = SelectedParagraphs.First;
            LabelLength(starts[first], out CadMTextNumbering numbering);

            if (numbering == CadMTextNumbering.Off || numbering == CadMTextNumbering.Bullet)
            {
                return false;
            }

            long from = 0;

            if (continuePrevious)
            {
                if (
                    first == 0
                    || LabelLength(starts[first - 1], out CadMTextNumbering before) == 0
                    || before != numbering
                )
                {
                    return false;
                }

                long previous = LabelIndex(starts[first - 1], numbering);

                if (previous < 0 || previous >= int.MaxValue - 1)
                {
                    return false;
                }

                from = previous + 1;
            }

            int last = first;

            while (
                last + 1 < starts.Count
                && LabelLength(starts[last + 1], out CadMTextNumbering next) > 0
                && next == numbering
            )
            {
                last++;
            }

            if (from + (last - first) >= int.MaxValue)
            {
                return false;
            }

            var changes = new List<int>();

            for (int p = first; p <= last; p++)
            {
                if (LabelIndex(starts[p], numbering) != from + (p - first))
                {
                    changes.Add(p);
                }
            }

            if (changes.Count == 0)
            {
                return false;
            }

            Save();

            for (int k = changes.Count - 1; k >= 0; k--)
            {
                int p = changes[k];
                int start = starts[p];
                int removed = LabelLength(start);
                _cells.RemoveRange(start, removed);
                List<Cell> label = Label(numbering, (int)(from + (p - first)), start);
                _cells.InsertRange(start, label);
                Caret = Shifted(Caret, start, removed, label.Count);
                Anchor = Shifted(Anchor, start, removed, label.Count);
            }

            _pending = null;
            Raise();
            return true;
        }

        /// <summary>The place in its list, from nought, of the label a paragraph opens with: 3. is 2, c. is 2, ab. is 27; -1 if out of range.</summary>
        private long LabelIndex(int start, CadMTextNumbering numbering)
        {
            int length = LabelLength(start) - 2;
            var text = new StringBuilder();

            for (int k = 0; k < length; k++)
            {
                text.Append(_cells[start + k].Text);
            }

            string mark = text.ToString();

            if (numbering == CadMTextNumbering.Number)
            {
                return int.TryParse(mark, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed > 0
                    ? parsed - 1L
                    : -1L;
            }

            long n = 0;
            char baseLetter = numbering == CadMTextNumbering.LetterUpper ? 'A' : 'a';

            foreach (char letter in mark)
            {
                n = (n * 26) + (letter - baseLetter + 1);

                if (n > int.MaxValue)
                {
                    return -1L;
                }
            }

            return n - 1;
        }

        /// <summary>
        /// Gets the label a paragraph opens with, as <see cref="SetNumbering"/> writes them: in <c>1.\tPlate\Pb.\tBeam\PColumn</c>
        /// the first is <see cref="CadMTextNumbering.Number"/>, the second <see cref="CadMTextNumbering.LetterLower"/> and the
        /// third <see cref="CadMTextNumbering.Off"/>.
        /// </summary>
        /// <param name="paragraph">The paragraph, from nought.</param>
        /// <returns>Its label; <see cref="CadMTextNumbering.Off"/> for none.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when there is no such paragraph.</exception>
        public CadMTextNumbering NumberingOf(int paragraph)
        {
            if (paragraph < 0 || paragraph >= _paragraphCodes.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(paragraph),
                    paragraph,
                    "The words have " + _paragraphCodes.Count + " paragraphs, counted from nought."
                );
            }

            int at = 0;

            for (int p = 0; p < paragraph; p++)
            {
                while (at < _cells.Count && !_cells[at].Break)
                {
                    at++;
                }

                at++;
            }

            LabelLength(at, out CadMTextNumbering numbering);
            return numbering;
        }

        /// <summary>Whether the box takes no other defined height than it has, as the words of a multileader, which have none.</summary>
        internal bool KeepsHeight { get; set; }

        /// <summary>Changes the MTEXT's box: its width, defined height or columns, one undo step.</summary>
        /// <param name="frame">The box.</param>
        /// <exception cref="ArgumentNullException">Thrown when the frame is null.</exception>
        public void SetFrame(CadMTextFrame frame)
        {
            if (frame == null)
            {
                throw new ArgumentNullException(nameof(frame));
            }

            if (KeepsHeight)
            {
                frame = frame.WithHeight(Frame.Height);
            }

            if (frame.Equals(Frame))
            {
                return;
            }

            Save();
            Frame = frame;
            Raise();
        }

        /// <summary>
        /// Starts a drag of the ruler: what changes until <see cref="EndChange"/> is shown at once but makes one undo step at
        /// the end, or none where the drag is put back.
        /// </summary>
        public void BeginChange()
        {
            if (_changeStart == null)
            {
                _changeStart = Capture();
                _changed = false;
            }
        }

        /// <summary>Ends a drag of the ruler: its changes kept as one undo step (the release), or put back (Esc).</summary>
        /// <param name="keep">Whether to keep the changes.</param>
        public void EndChange(bool keep)
        {
            State start = _changeStart;

            if (start == null)
            {
                return;
            }

            _changeStart = null;

            if (!keep)
            {
                if (_changed)
                {
                    Restore(start);
                }

                return;
            }

            if (_changed)
            {
                _undo.Push(start);
                _redo.Clear();
                Raise();
            }
        }

        /// <summary>Puts a column break at the caret (Alt+Enter), over the selection: the words after it start the next column.</summary>
        public void InsertColumnBreak()
        {
            Save();
            RemoveSelection();
            InsertBreak(true);
            Anchor = Caret;
            Raise();
        }

        /// <summary>Gets whether the words differ from what they were when the editor opened.</summary>
        public bool IsModified =>
            !string.Equals(Contents, Original, StringComparison.Ordinal)
            && !string.Equals(
                Contents,
                CadMTextContent.Parse(Original, Height, StyleWidth, _fieldShown).Write(Height, DefaultAlignment),
                StringComparison.Ordinal
            );

        /// <summary>Gets the words with their codes, as AutoCAD writes them.</summary>
        public string Contents => Content.Write(Height, DefaultAlignment);

        /// <summary>Gets the words as paragraphs of runs, for drawing them.</summary>
        public CadMTextContent Content
        {
            get
            {
                var paragraphs = new List<CadMTextParagraph>();
                var runs = new List<CadMTextRun>();
                int paragraph = 0;
                bool startsColumn = false;

                // Plain letters of one look run on into one run: the letters gather in a builder until the look changes.
                StringBuilder open = null;
                CadMTextLook openLook = null;

                foreach (Cell cell in _cells)
                {
                    if (cell.Break)
                    {
                        CloseRun(runs, ref open, openLook);
                        paragraphs.Add(
                            new CadMTextParagraph(runs, _alignments[paragraph], _paragraphCodes[paragraph])
                            {
                                StartsColumn = startsColumn,
                            }
                        );
                        runs = new List<CadMTextRun>();
                        paragraph++;
                        startsColumn = cell.Column;
                        continue;
                    }

                    if (cell.Code == null && open != null && openLook.Equals(cell.Look))
                    {
                        open.Append(cell.Text);
                        continue;
                    }

                    CloseRun(runs, ref open, openLook);

                    if (cell.Code == null)
                    {
                        open = new StringBuilder(cell.Text);
                        openLook = cell.Look;
                    }
                    else
                    {
                        runs.Add(new CadMTextRun(cell.Text, cell.Look, cell.Code));
                    }
                }

                CloseRun(runs, ref open, openLook);
                paragraphs.Add(
                    new CadMTextParagraph(runs, _alignments[paragraph], _paragraphCodes[paragraph])
                    {
                        StartsColumn = startsColumn,
                    }
                );
                return CadMTextContent.Of(paragraphs);
            }
        }

        private static void CloseRun(List<CadMTextRun> runs, ref StringBuilder open, CadMTextLook look)
        {
            if (open != null)
            {
                runs.Add(new CadMTextRun(open.ToString(), look));
                open = null;
            }
        }

        /// <summary>Gets the look of a place: of its letter, the look the letters typed there take for a break.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The look.</returns>
        public CadMTextLook LookAt(int index) =>
            index >= 0 && index < _cells.Count ? _cells[index].Look : CadMTextLook.Plain;

        /// <summary>Gets the letters a place shows: a line feed for a paragraph break.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The letters.</returns>
        public string TextAt(int index) => _cells[index].Break ? "\n" : _cells[index].Text;

        /// <summary>Moves the caret, the selection grown from its other end where <paramref name="extend"/>, as Shift does.</summary>
        /// <param name="place">The place, kept within 0 and <see cref="Length"/>.</param>
        /// <param name="extend">Whether the selection grows to it.</param>
        public void MoveTo(int place, bool extend = false)
        {
            Caret = Math.Max(0, Math.Min(_cells.Count, place));

            if (!extend)
            {
                Anchor = Caret;
            }

            _pending = null;
            RaiseMoved();
        }

        /// <summary>Selects places.</summary>
        /// <param name="start">The first.</param>
        /// <param name="length">How many.</param>
        public void Select(int start, int length)
        {
            Anchor = Math.Max(0, Math.Min(_cells.Count, start));
            Caret = Math.Max(0, Math.Min(_cells.Count, start + length));
            _pending = null;
            RaiseMoved();
        }

        /// <summary>Selects every place, as Ctrl+A.</summary>
        public void SelectAll() => Select(0, _cells.Count);

        /// <summary>Gets the letters being composed by an input method, shown at the caret and not yet kept; empty with none.</summary>
        public string Composing { get; private set; } = string.Empty;

        /// <summary>Gets where the caret stands among the letters being composed, 0 to their number.</summary>
        public int ComposingCaret { get; private set; }

        /// <summary>
        /// Shows letters an input method is composing at the caret, in the look the letters typed there take, over the
        /// selection. They are no part of the words, their undo or their spelling until kept (<see cref="Type"/> with what the
        /// input method finishes, or <see cref="CommitComposition"/>): composing "にほん" after "A" leaves <see cref="Contents"/>
        /// "A". Each call replaces what the one before showed; empty letters drop them.
        /// </summary>
        /// <param name="text">The letters composed so far; null or empty drops them.</param>
        /// <param name="caret">Where the caret stands among them.</param>
        public void Compose(string text, int caret)
        {
            text = text ?? string.Empty;
            caret = Math.Max(0, Math.Min(text.Length, caret));

            if (text == Composing && caret == ComposingCaret)
            {
                return;
            }

            Composing = text;
            ComposingCaret = caret;
            Raise();
        }

        /// <summary>Keeps the letters being composed as they stand, as a click elsewhere does; nothing with none.</summary>
        /// <returns>Whether there were letters.</returns>
        public bool CommitComposition()
        {
            if (Composing.Length == 0)
            {
                return false;
            }

            Type(Composing);
            return true;
        }

        /// <summary>The words as they are shown: <see cref="Content"/>, the letters being composed in it at the caret.</summary>
        internal CadMTextContent ShownContent => ShownContentIn(null);

        /// <summary>
        /// <see cref="ShownContent"/>, the letters being composed in the look <paramref name="drawn"/> gives for them and the
        /// look they would be typed in, as one that draws them where that font has no shapes for them.
        /// </summary>
        internal CadMTextContent ShownContentIn(Func<string, CadMTextLook, CadMTextLook> drawn)
        {
            if (Composing.Length == 0)
            {
                return Content;
            }

            List<Cell> kept = _cells;
            List<char> alignments = _alignments;
            List<string> codes = _paragraphCodes;
            int caret = Caret;
            int anchor = Anchor;
            CadMTextLook look = TypingLook;
            _cells = new List<Cell>(kept);
            _alignments = new List<char>(alignments);
            _paragraphCodes = new List<string>(codes);

            try
            {
                RemoveSelection();
                string letters = AutoCaps ? Composing.ToUpperInvariant() : Composing;
                InsertPlain(letters, drawn?.Invoke(letters, look) ?? look);
                return Content;
            }
            finally
            {
                _cells = kept;
                _alignments = alignments;
                _paragraphCodes = codes;
                Caret = caret;
                Anchor = anchor;
            }
        }

        /// <summary>Types letters over the selection, each line feed a new paragraph, in the look of the letters typed there.</summary>
        /// <param name="text">The letters.</param>
        public void Type(string text)
        {
            // What the input method finished takes the place of what it showed.
            bool composed = Composing.Length > 0;
            Composing = string.Empty;
            ComposingCaret = 0;

            if (composed && string.IsNullOrEmpty(text))
            {
                Raise();
            }

            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            Save();
            CadMTextLook look = TypingLook;
            RemoveSelection();
            if (AutoCaps)
            {
                text = text.ToUpperInvariant();
            }

            InsertPlain(text, look);
            Anchor = Caret;
            _pending = look;
            Raise();
        }

        private void InsertPlain(string text, CadMTextLook look)
        {
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');

            foreach (char c in text)
            {
                if (c == '\n')
                {
                    InsertBreak();
                }
                else if (c == '\t' || !char.IsControl(c))
                {
                    _cells.Insert(Caret, new Cell(c.ToString(), look, null));
                    Caret++;
                }
            }
        }

        /// <summary>Inserts a symbol as AutoCAD's Symbol menu writes it: shown as its letter, written as its code (<c>%%d</c>, <c>\U+2248</c>).</summary>
        /// <param name="shown">The letter shown, as °.</param>
        /// <param name="code">The code written.</param>
        /// <exception cref="ArgumentException">Thrown when either is empty.</exception>
        public void InsertSymbol(string shown, string code)
        {
            if (string.IsNullOrEmpty(shown) || string.IsNullOrEmpty(code))
            {
                throw new ArgumentException(
                    "A symbol has a letter and a code.",
                    string.IsNullOrEmpty(shown) ? nameof(shown) : nameof(code)
                );
            }

            Save();
            CadMTextLook look = TypingLook;
            RemoveSelection();
            _cells.Insert(Caret, new Cell(shown, look, code));
            Caret++;
            Anchor = Caret;
            Raise();
        }

        /// <summary>
        /// Inserts a field as AutoCAD's Insert Field does: one place, shown as the words the field came to and written as its code
        /// in markers (<c>%&lt;\AcVar Date \f "dd/MM/yyyy"&gt;%</c>), in the look of the letters typed there.
        /// </summary>
        /// <param name="shown">The words the field shows.</param>
        /// <param name="code">The field in its markers.</param>
        /// <exception cref="ArgumentException">Thrown when the code is not one in markers, or there are no words to show.</exception>
        public void InsertField(string shown, string code)
        {
            if (
                string.IsNullOrEmpty(code)
                || !code.StartsWith("%<", StringComparison.Ordinal)
                || !code.EndsWith(">%", StringComparison.Ordinal)
            )
            {
                throw new ArgumentException("A field is its code in the markers %< and >%.", nameof(code));
            }

            InsertSymbol(string.IsNullOrEmpty(shown) ? code : shown, code);
        }

        /// <summary>Gets the code of the field a place holds, in its markers; null where the place holds none.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The code.</returns>
        public string FieldCodeAt(int index) =>
            index >= 0
            && index < _cells.Count
            && _cells[index].Code != null
            && _cells[index].Code.StartsWith("%<", StringComparison.Ordinal)
                ? _cells[index].Code
                : null;

        /// <summary>Gets whether any place holds a field.</summary>
        public bool HasFields
        {
            get
            {
                foreach (Cell cell in _cells)
                {
                    if (cell.Code != null && cell.Code.StartsWith("%<", StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// Makes the field a place holds words, as Convert Field To Text does: the words it showed, each letter a place of the look
        /// the field had, written as they are and no longer as a code.
        /// </summary>
        /// <param name="index">The place, of a field.</param>
        /// <exception cref="ArgumentException">Thrown when the place holds no field.</exception>
        public void ConvertFieldToText(int index)
        {
            if (FieldCodeAt(index) == null)
            {
                throw new ArgumentException("The place holds no field.", nameof(index));
            }

            Save();
            Cell field = _cells[index];
            _cells.RemoveAt(index);
            Caret = index;
            InsertPlain(field.Text, field.Look);
            Anchor = Caret;
            Raise();
        }

        /// <summary>Gives the field a place holds another code and words, as Edit Field does; its look kept.</summary>
        /// <param name="index">The place, of a field.</param>
        /// <param name="shown">The words the new field shows.</param>
        /// <param name="code">The field in its markers.</param>
        /// <exception cref="ArgumentException">Thrown when the place holds no field or the code is not one in markers.</exception>
        public void ReplaceField(int index, string shown, string code)
        {
            if (FieldCodeAt(index) == null)
            {
                throw new ArgumentException("The place holds no field.", nameof(index));
            }

            if (
                string.IsNullOrEmpty(code)
                || !code.StartsWith("%<", StringComparison.Ordinal)
                || !code.EndsWith(">%", StringComparison.Ordinal)
            )
            {
                throw new ArgumentException("A field is its code in the markers %< and >%.", nameof(code));
            }

            Save();
            _cells[index] = new Cell(string.IsNullOrEmpty(shown) ? code : shown, _cells[index].Look, code);
            Caret = index + 1;
            Anchor = Caret;
            Raise();
        }

        /// <summary>Backspace: the selection taken out, or the place before the caret.</summary>
        public void Backspace()
        {
            if (SelectionLength == 0 && Caret == 0)
            {
                return;
            }

            Save();

            if (SelectionLength == 0)
            {
                Anchor = Caret - 1;
            }

            RemoveSelection();
            Raise();
        }

        /// <summary>Delete: the selection taken out, or the place after the caret.</summary>
        public void Delete()
        {
            if (SelectionLength == 0 && Caret >= _cells.Count)
            {
                return;
            }

            Save();

            if (SelectionLength == 0)
            {
                Anchor = Caret + 1;
            }

            RemoveSelection();
            Raise();
        }

        /// <summary>Makes the letters bold or not (Ctrl+B); nothing on letters of an SHX font.</summary>
        /// <param name="on">Whether bold.</param>
        public void SetBold(bool on) => Restyle(l => Face(l, on, l.Italic));

        /// <summary>Makes the letters italic or not (Ctrl+I); nothing on letters of an SHX font.</summary>
        /// <param name="on">Whether italic.</param>
        public void SetItalic(bool on) => Restyle(l => Face(l, l.Bold, on));

        /// <summary>Underlines the letters or not (Ctrl+U).</summary>
        /// <param name="on">Whether underlined.</param>
        public void SetUnderline(bool on) => Restyle(l => l.WithUnderline(on));

        /// <summary>Overlines the letters or not.</summary>
        /// <param name="on">Whether overlined.</param>
        public void SetOverline(bool on) => Restyle(l => l.WithOverline(on));

        /// <summary>Strikes the letters through or not.</summary>
        /// <param name="on">Whether struck through.</param>
        public void SetStrikethrough(bool on) => Restyle(l => l.WithStrikethrough(on));

        /// <summary>Gives the letters a font: a TrueType family keeping bold and italic, or an SHX file; null for the style's.</summary>
        /// <param name="font">The family or file.</param>
        /// <param name="shx">Whether it is an SHX file.</param>
        public void SetFont(string font, bool shx) =>
            Restyle(l =>
                shx ? l.WithShx(font)
                : font == null ? Face(l.WithTrueType(null, false, false), l.Bold, l.Italic)
                : l.WithTrueType(font, l.Bold, l.Italic)
            );

        /// <summary>Gives the letters a colour of the index: 256 ByLayer, 0 ByBlock; null for the MTEXT's own.</summary>
        /// <param name="index">The index.</param>
        public void SetColorIndex(int? index) => Restyle(l => l.WithColorIndex(index));

        /// <summary>Gives the letters a height in drawing units; the MTEXT's own height or less than nought is none of their own.</summary>
        /// <param name="height">The height.</param>
        public void SetHeight(double height)
        {
            if (double.IsNaN(height) || double.IsInfinity(height))
            {
                return;
            }

            Restyle(l => l.WithHeight(height > 0.0 && height != Height ? (double?)height : null));
        }

        /// <summary>Slants the letters by degrees; nought is none of their own.</summary>
        /// <param name="degrees">The slant.</param>
        public void SetOblique(double degrees)
        {
            if (double.IsNaN(degrees) || double.IsInfinity(degrees))
            {
                return;
            }

            Restyle(l => l.WithOblique(degrees == 0.0 ? (double?)null : degrees));
        }

        /// <summary>Spaces the letters by a factor of their usual spacing; 1 is none of their own.</summary>
        /// <param name="factor">The factor, above nought.</param>
        public void SetTracking(double factor)
        {
            if (double.IsNaN(factor) || double.IsInfinity(factor))
            {
                return;
            }

            Restyle(l => l.WithTracking(factor > 0.0 && factor != 1.0 ? (double?)factor : null));
        }

        /// <summary>Widens or narrows the letters by a factor; the style's width is none of their own.</summary>
        /// <param name="factor">The factor, above nought.</param>
        public void SetWidthFactor(double factor)
        {
            if (double.IsNaN(factor) || double.IsInfinity(factor))
            {
                return;
            }

            Restyle(l =>
                l.WithWidthFactor(factor > 0.0 && Math.Abs(factor - StyleWidth) > 1E-12 ? (double?)factor : null)
            );
        }

        /// <summary>Clears the codes of the selected letters (Clear formatting), as AutoCAD's Remove Character Formatting.</summary>
        public void ClearFormatting() => Restyle(l => CadMTextLook.Plain);

        /// <summary>Changes the selected letters to capitals or to small letters, as AutoCAD's Change Case.</summary>
        /// <param name="upper">Whether to capitals.</param>
        public void ChangeCase(bool upper)
        {
            if (SelectionLength == 0)
            {
                return;
            }

            Save();

            for (int i = SelectionStart; i < SelectionStart + SelectionLength; i++)
            {
                Cell cell = _cells[i];

                if (!cell.Break && cell.Code == null)
                {
                    _cells[i] = new Cell(
                        upper ? cell.Text.ToUpperInvariant() : cell.Text.ToLowerInvariant(),
                        cell.Look,
                        null
                    );
                }
            }

            Raise();
        }

        /// <summary>Aligns the paragraphs the selection or the caret is in: l, c, r, j or d.</summary>
        /// <param name="alignment">The alignment.</param>
        /// <exception cref="ArgumentException">Thrown when the alignment is none of l, c, r, j and d.</exception>
        public void SetAlignment(char alignment)
        {
            if ("lcrjd".IndexOf(alignment) < 0)
            {
                throw new ArgumentException("An alignment is l, c, r, j or d.", nameof(alignment));
            }

            Save();
            int first = ParagraphOf(SelectionStart);
            int last = ParagraphOf(SelectionStart + SelectionLength);

            for (int p = first; p <= last; p++)
            {
                _alignments[p] = alignment;
            }

            Raise();
        }

        /// <summary>Finds words after the caret, the search going round to the start, and selects them.</summary>
        /// <param name="find">The words.</param>
        /// <param name="matchCase">Whether capitals must match.</param>
        /// <returns>Whether they were found.</returns>
        public bool FindNext(string find, bool matchCase) =>
            FindNext(find, new CadMTextFindOptions { MatchCase = matchCase });

        /// <summary>
        /// Finds the next match of words after the selection, or the caret, the search going round to the start, and selects it:
        /// Find and Replace's Find Next. A symbol or a stack counts as one place, which no words match.
        /// </summary>
        /// <param name="find">The words, or a wildcard pattern where <see cref="CadMTextFindOptions.UseWildcards"/> is set.</param>
        /// <param name="options">How they are matched.</param>
        /// <returns>Whether a match was found; false for no words, or a pattern that cannot be read.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the options are null.</exception>
        public bool FindNext(string find, CadMTextFindOptions options)
        {
            Regex pattern = FindPattern(find, options, out string places);

            if (pattern == null)
            {
                return false;
            }

            int from = Math.Min(places.Length, SelectionStart + SelectionLength);

            if (
                !FindFrom(places, pattern, from, out int start, out int length)
                && !FindFrom(places, pattern, 0, out start, out length)
            )
            {
                return false;
            }

            Select(start, length);
            return true;
        }

        /// <summary>
        /// Find and Replace's Replace: where the selection is a match of the words it is replaced, in the look of its first
        /// letter and as one undo step, and the next match is selected; else the next match is selected, as Find Next does,
        /// and nothing is replaced.
        /// </summary>
        /// <param name="find">The words, or a wildcard pattern where <see cref="CadMTextFindOptions.UseWildcards"/> is set.</param>
        /// <param name="replace">What they become; null is nothing.</param>
        /// <param name="options">How they are matched.</param>
        /// <returns>Whether a match was replaced.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the options are null.</exception>
        public bool Replace(string find, string replace, CadMTextFindOptions options)
        {
            Regex pattern = FindPattern(find, options, out string places);

            if (pattern == null)
            {
                return false;
            }

            Match selected = Match.Empty;

            try
            {
                selected = SelectionLength > 0 ? pattern.Match(places, SelectionStart) : Match.Empty;
            }
            catch (RegexMatchTimeoutException)
            {
                // A wild-card pattern that backtracks past a second on the text matches nothing in it.
            }

            bool replaced = selected.Success && selected.Index == SelectionStart && selected.Length == SelectionLength;

            if (replaced)
            {
                Save();
                ReplaceRange(SelectionStart, SelectionLength, replace);
                Raise();
            }

            FindNext(find, options);
            return replaced;
        }

        /// <summary>Replaces every match of words with others, each in the look of the letter it starts at, as one change; Find and Replace's Replace All.</summary>
        /// <param name="find">The words.</param>
        /// <param name="replace">What they become; null is nothing.</param>
        /// <param name="matchCase">Whether capitals must match.</param>
        /// <returns>How many were replaced.</returns>
        public int ReplaceAll(string find, string replace, bool matchCase) =>
            ReplaceAll(find, replace, new CadMTextFindOptions { MatchCase = matchCase });

        /// <summary>
        /// Replaces every match of words with others, each in the look of the letter it starts at, as one undo step: Find and
        /// Replace's Replace All. The text put in is not searched again, so that replacing "a" with "aa" ends.
        /// </summary>
        /// <param name="find">The words, or a wildcard pattern where <see cref="CadMTextFindOptions.UseWildcards"/> is set.</param>
        /// <param name="replace">What they become; null is nothing.</param>
        /// <param name="options">How they are matched.</param>
        /// <returns>How many were replaced.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the options are null.</exception>
        public int ReplaceAll(string find, string replace, CadMTextFindOptions options)
        {
            int count = 0;
            int from = 0;
            bool saved = false;

            while (true)
            {
                Regex pattern = FindPattern(find, options, out string places);

                if (pattern == null || !FindFrom(places, pattern, from, out int start, out int length))
                {
                    break;
                }

                if (!saved)
                {
                    Save();
                    saved = true;
                }

                ReplaceRange(start, length, replace);
                from = Caret;
                count++;
            }

            if (count > 0)
            {
                Raise();
            }

            return count;
        }

        /// <summary>
        /// Gets whether Match Text Formatting waits for letters to give a look to: <see cref="BeginMatch"/> was called and
        /// neither <see cref="ApplyMatch"/> nor <see cref="CancelMatch"/> has ended it.
        /// </summary>
        public bool IsMatching => _matchLook != null;

        /// <summary>
        /// Starts Match Text Formatting, the brush of the Formatting panel: takes the look of the selected letters, or of the
        /// letters typed next where none are selected, for <see cref="ApplyMatch"/> to give to the letters selected next.
        /// </summary>
        public void BeginMatch()
        {
            _matchLook = CurrentLook;
            Raise();
        }

        /// <summary>Ends Match Text Formatting with nothing given.</summary>
        public void CancelMatch()
        {
            if (_matchLook != null)
            {
                _matchLook = null;
                Raise();
            }
        }

        /// <summary>
        /// Gives the look <see cref="BeginMatch"/> took to the selected letters, all of it (the font, bold, italic, underline,
        /// overline, strikethrough, colour, height, slant, tracking and width), one undo step, and ends Match Text Formatting.
        /// Nothing is done where no letters are selected, and the brush waits.
        /// </summary>
        /// <returns>Whether a look was given.</returns>
        public bool ApplyMatch()
        {
            if (_matchLook == null || SelectionLength == 0)
            {
                return false;
            }

            CadMTextLook look = _matchLook;
            _matchLook = null;
            Restyle(l => look);
            return true;
        }

        /// <summary>
        /// Gets or sets AutoCAPS: while on, letters typed, pasted or imported go in as capitals. Letters already there are not
        /// changed (Change Case does that); the setting is not an undo step.
        /// </summary>
        public bool AutoCaps { get; set; }

        /// <summary>
        /// Puts the words of a file at the caret, over the selection, in the looks they come with: Import Text. The paragraphs
        /// and runs are those <see cref="CadMTextImport"/> reads from a text or an RTF file; a run with no look of its own takes
        /// the look of the letters typed there. One undo step.
        /// </summary>
        /// <param name="content">The words, as <see cref="CadMTextImport"/> reads them.</param>
        /// <exception cref="ArgumentNullException">Thrown when the content is null.</exception>
        public void InsertContent(CadMTextContent content)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (
                content.Paragraphs.Count == 0
                || (content.Paragraphs.Count == 1 && content.Paragraphs[0].Runs.Count == 0)
            )
            {
                return;
            }

            Save();
            CadMTextLook typing = TypingLook;
            RemoveSelection();

            for (int p = 0; p < content.Paragraphs.Count; p++)
            {
                if (p > 0)
                {
                    InsertBreak();
                }

                foreach (CadMTextRun run in content.Paragraphs[p].Runs)
                {
                    string text = AutoCaps && run.Code == null ? run.Text.ToUpperInvariant() : run.Text;
                    CadMTextLook runLook = run.Look.IsPlain
                        ? typing
                        : (
                            run.Look.Font == null && (run.Look.Bold || run.Look.Italic)
                                ? Face(run.Look, run.Look.Bold, run.Look.Italic)
                                : run.Look
                        );

                    if (run.Code != null)
                    {
                        _cells.Insert(Caret, new Cell(text, runLook, run.Code));
                        Caret++;
                        continue;
                    }

                    foreach (char c in text)
                    {
                        if (c == '\t' || !char.IsControl(c))
                        {
                            _cells.Insert(Caret, new Cell(c.ToString(), runLook, null));
                            Caret++;
                        }
                    }
                }
            }

            Anchor = Caret;
            _pending = null;
            Raise();
        }

        /// <summary>
        /// Puts words in the place of some places, in the look of the first of them, as one undo step, the caret after the
        /// words: a suggestion of the spell check picked from the menu. AutoCAPS does not change them.
        /// </summary>
        /// <param name="start">The first place.</param>
        /// <param name="length">How many places.</param>
        /// <param name="text">The words; a line feed is a new paragraph; null is nothing.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the places are not all among the words'.</exception>
        public void ReplaceText(int start, int length, string text)
        {
            if (start < 0 || length < 0 || start + length > _cells.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(start),
                    start,
                    "The words have "
                        + _cells.Count
                        + " places; "
                        + length
                        + " from "
                        + start
                        + " are not all among them."
                );
            }

            Save();
            ReplaceRange(start, length, text);
            _pending = null;
            Raise();
        }

        /// <summary>Whether a place holds a symbol or a stack, written as a code of its own.</summary>
        internal bool HasCodeAt(int index) => index >= 0 && index < _cells.Count && _cells[index].Code != null;

        /// <summary>The words as one letter to a place, a line feed for a break and a placeholder for a symbol or stack of more than one letter, so that an index into it is a place.</summary>
        private string Places()
        {
            var builder = new StringBuilder(_cells.Count);

            foreach (Cell cell in _cells)
            {
                builder.Append(
                    cell.Break ? '\n'
                    : cell.Text.Length == 1 ? cell.Text[0]
                    : '\uFFFC'
                );
            }

            return builder.ToString();
        }

        /// <summary>The expression a search looks for, over the words folded as the options say; null for no words or a pattern that cannot be read.</summary>
        private Regex FindPattern(string find, CadMTextFindOptions options, out string places)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            places = Fold(Places(), options);

            if (string.IsNullOrEmpty(find))
            {
                return null;
            }

            try
            {
                return CadFind.Pattern(
                    Fold(find, options),
                    new CadFindOptions
                    {
                        MatchCase = options.MatchCase,
                        WholeWords = options.WholeWords,
                        UseWildcards = options.UseWildcards,
                    }
                );
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>The first match from a place that is not empty.</summary>
        private static bool FindFrom(string places, Regex pattern, int from, out int start, out int length)
        {
            try
            {
                for (
                    Match match = pattern.Match(places, Math.Min(from, places.Length));
                    match.Success;
                    match = match.NextMatch()
                )
                {
                    if (match.Length > 0)
                    {
                        start = match.Index;
                        length = match.Length;
                        return true;
                    }
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // A wild-card pattern that backtracks past a second on the text finds nothing in it.
            }

            start = 0;
            length = 0;
            return false;
        }

        /// <summary>The words with each letter folded as the options say, one for one: an accented letter as its plain one unless diacritics match, a full-width or half-width form as its ordinary one unless those match.</summary>
        private static string Fold(string text, CadMTextFindOptions options)
        {
            if (options.MatchDiacritics && options.MatchHalfFullWidth)
            {
                return text;
            }

            var folded = new StringBuilder(text.Length);

            foreach (char c in text)
            {
                char f = c;

                if (!options.MatchHalfFullWidth && (c == '\u3000' || (c >= '\uFF01' && c <= '\uFFEE')))
                {
                    string wide = c.ToString().Normalize(NormalizationForm.FormKC);
                    f = wide.Length == 1 ? wide[0] : c;
                }

                if (!options.MatchDiacritics && f >= '\u00C0' && !char.IsSurrogate(f))
                {
                    string plain = f.ToString().Normalize(NormalizationForm.FormD);
                    f =
                        plain.Length > 1
                        && CharUnicodeInfo.GetUnicodeCategory(plain[1]) == UnicodeCategory.NonSpacingMark
                            ? plain[0]
                            : f;
                }

                folded.Append(f);
            }

            return folded.ToString();
        }

        /// <summary>Takes the places out and puts the words in their place, each line feed a new paragraph, in the look of the first place taken out; the caret after them.</summary>
        private void ReplaceRange(int start, int length, string replace)
        {
            CadMTextLook look = start < _cells.Count && !_cells[start].Break ? _cells[start].Look : CadMTextLook.Plain;
            Anchor = start;
            Caret = start + length;
            RemoveSelection();

            string normalized = (replace ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');

            foreach (char c in normalized)
            {
                if (c == '\n')
                {
                    InsertBreak();
                }
                else if (c == '\t' || !char.IsControl(c))
                {
                    _cells.Insert(Caret, new Cell(c.ToString(), look, null));
                    Caret++;
                }
            }

            Anchor = Caret;
        }

        /// <summary>Takes the last change back.</summary>
        /// <returns>Whether there was one.</returns>
        public bool Undo()
        {
            if (_undo.Count == 0)
            {
                return false;
            }

            _redo.Push(Capture());
            Restore(_undo.Pop());
            return true;
        }

        /// <summary>Makes the last change taken back again.</summary>
        /// <returns>Whether there was one.</returns>
        public bool Redo()
        {
            if (_redo.Count == 0)
            {
                return false;
            }

            _undo.Push(Capture());
            Restore(_redo.Pop());
            return true;
        }

        /// <summary>The paragraph a place is in, counted from nought.</summary>
        /// <param name="place">The place.</param>
        /// <returns>The paragraph.</returns>
        public int ParagraphOf(int place)
        {
            int paragraph = 0;

            for (int i = 0; i < place && i < _cells.Count; i++)
            {
                if (_cells[i].Break)
                {
                    paragraph++;
                }
            }

            return paragraph;
        }

        private CadMTextLook TypingLook
        {
            get
            {
                if (_pending != null)
                {
                    return _pending;
                }

                // The look of the letter before the caret, or after it at the start of a paragraph, as AutoCAD types on.
                if (Caret > 0 && !_cells[Caret - 1].Break)
                {
                    return _cells[Caret - 1].Look;
                }

                return Caret < _cells.Count && !_cells[Caret].Break ? _cells[Caret].Look : CadMTextLook.Plain;
            }
        }

        /// <summary>
        /// A look made bold or italic, or not, in its TrueType font or the style's; nothing for an SHX font. Letters of the
        /// style's own font neither bold nor italic take no font code, so that bold set and taken off again writes nothing.
        /// </summary>
        private CadMTextLook Face(CadMTextLook look, bool bold, bool italic)
        {
            if (look.Font != null ? look.IsShx : StyleIsShx)
            {
                return look.Font == null && (look.Bold || look.Italic) ? look.WithTrueType(null, false, false) : look;
            }

            string font = look.Font ?? StyleFont;

            if (font == null)
            {
                return look.WithTrueType(null, false, false);
            }

            bool own = string.Equals(font, StyleFont, StringComparison.OrdinalIgnoreCase);
            return !bold && !italic && own
                ? look.WithTrueType(null, false, false)
                : look.WithTrueType(font, bold, italic);
        }

        private void Restyle(Func<CadMTextLook, CadMTextLook> change)
        {
            if (SelectionLength == 0)
            {
                _pending = change(TypingLook);
                Raise();
                return;
            }

            Save();

            for (int i = SelectionStart; i < SelectionStart + SelectionLength; i++)
            {
                Cell cell = _cells[i];

                if (!cell.Break)
                {
                    _cells[i] = new Cell(cell.Text, change(cell.Look), cell.Code);
                }
            }

            Raise();
        }

        private void RemoveSelection()
        {
            int start = SelectionStart;
            int count = SelectionLength;

            if (count == 0)
            {
                return;
            }

            // The paragraphs a removed break joined: the first keeps its alignment and format, and any following paragraph keeps its own effective format.
            int paragraph = ParagraphOf(start);
            int removedBreaks = 0;

            for (int i = start; i < start + count; i++)
            {
                if (_cells[i].Break)
                {
                    removedBreaks++;
                }
            }

            if (removedBreaks > 0)
            {
                CadMTextParagraphFormat mergedFormat = FormatOf(paragraph);
                int nextOld = paragraph + removedBreaks + 1;
                CadMTextParagraphFormat followingFormat = nextOld < _paragraphCodes.Count ? FormatOf(nextOld) : null;

                for (int b = 0; b < removedBreaks; b++)
                {
                    _alignments.RemoveAt(paragraph + 1);
                    _paragraphCodes.RemoveAt(paragraph + 1);
                }

                if (followingFormat != null && paragraph + 1 < _paragraphCodes.Count)
                {
                    if (followingFormat.Equals(mergedFormat))
                    {
                        string kept = OtherCodes(_paragraphCodes[paragraph + 1]);
                        _paragraphCodes[paragraph + 1] = kept.Length == 0 ? null : kept;
                    }
                    else if (Height > 0.0 && !double.IsInfinity(Height))
                    {
                        string rewritten =
                            followingFormat.WriteAfter(mergedFormat, Height)
                            + OtherCodes(_paragraphCodes[paragraph + 1]);
                        _paragraphCodes[paragraph + 1] = rewritten.Length == 0 ? null : rewritten;
                    }
                }
            }

            _cells.RemoveRange(start, count);
            Caret = start;
            Anchor = start;
        }

        private void InsertBreak(bool column = false)
        {
            int paragraph = ParagraphOf(Caret);
            _cells.Insert(Caret, column ? Cell.ColumnBreak : Cell.ParagraphBreak);
            _alignments.Insert(paragraph + 1, _alignments[paragraph]);
            _paragraphCodes.Insert(paragraph + 1, _paragraphCodes[paragraph]);
            Caret++;
        }

        /// <summary>The codes of a paragraph that are not its indents, stops or spacing, kept as they were (\pn... and the like).</summary>
        /// <summary>
        /// The paragraph codes with the paragraphs from <paramref name="first"/> to <paramref name="last"/> changed, each written
        /// as what differs from the paragraph before and the paragraph after them written back to how it was; null where no
        /// format changes.
        /// </summary>
        private string[] FormatCodes(Func<CadMTextParagraphFormat, CadMTextParagraphFormat> change, int first, int last)
        {
            int count = _paragraphCodes.Count;
            var formats = new CadMTextParagraphFormat[count];
            CadMTextParagraphFormat format = CadMTextParagraphFormat.Default;

            for (int p = 0; p < count; p++)
            {
                format = CadMTextParagraphFormat.Read(format, _paragraphCodes[p], Height);
                formats[p] = format;
            }

            var wanted = (CadMTextParagraphFormat[])formats.Clone();
            bool changed = false;

            for (int p = first; p <= last; p++)
            {
                wanted[p] = change(formats[p]) ?? formats[p];
                changed |= !wanted[p].Equals(formats[p]);
            }

            if (!changed)
            {
                return null;
            }

            string[] codes = _paragraphCodes.ToArray();

            for (int p = first; p <= Math.Min(last + 1, count - 1); p++)
            {
                CadMTextParagraphFormat before = p == 0 ? CadMTextParagraphFormat.Default : wanted[p - 1];
                string written = wanted[p].WriteAfter(before, Height) + OtherCodes(_paragraphCodes[p]);
                codes[p] = written.Length == 0 ? null : written;
            }

            return codes;
        }

        /// <summary>
        /// How many places a list's label takes at the start of a paragraph, its tab with it: a bullet, a number or letters and
        /// a full stop, then a tab; nought where the paragraph opens with none.
        /// </summary>
        private int LabelLength(int start) => LabelLength(start, out _);

        /// <summary>How many places a list's label takes at the start of a paragraph, as <see cref="LabelLength(int)"/>, and what the label is: <see cref="CadMTextNumbering.Off"/> for none.</summary>
        private int LabelLength(int start, out CadMTextNumbering numbering)
        {
            numbering = CadMTextNumbering.Off;
            int i = start;

            while (i < _cells.Count && !_cells[i].Break && _cells[i].Code == null && _cells[i].Text != "\t")
            {
                i++;
            }

            if (i >= _cells.Count || _cells[i].Break || _cells[i].Code != null || i == start)
            {
                return 0;
            }

            var label = new StringBuilder();

            for (int k = start; k < i; k++)
            {
                label.Append(_cells[k].Text);
            }

            string text = label.ToString();
            bool dotted = text.Length >= 2 && text[text.Length - 1] == '.';

            if (text == "·" || text == "•")
            {
                numbering = CadMTextNumbering.Bullet;
            }
            else if (dotted && text.Take(text.Length - 1).All(c => c >= '0' && c <= '9'))
            {
                numbering = CadMTextNumbering.Number;
            }
            else if (dotted && text.Take(text.Length - 1).All(c => c >= 'a' && c <= 'z'))
            {
                numbering = CadMTextNumbering.LetterLower;
            }
            else if (dotted && text.Take(text.Length - 1).All(c => c >= 'A' && c <= 'Z'))
            {
                numbering = CadMTextNumbering.LetterUpper;
            }

            return numbering != CadMTextNumbering.Off ? i - start + 1 : 0;
        }

        /// <summary>The label of the <paramref name="index"/>th paragraph of a list, from nought, its tab after it, in the look of the paragraph's first letter.</summary>
        private List<Cell> Label(CadMTextNumbering numbering, int index, int start)
        {
            if (numbering == CadMTextNumbering.Bullet)
            {
                return new List<Cell> { new Cell("·", BulletLook, null), new Cell("\t", BulletLook, null) };
            }

            string mark;

            if (numbering == CadMTextNumbering.Number)
            {
                mark = (index + 1).ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                // a to z, then aa, ab and on as the columns of a sheet are named.
                var letters = new StringBuilder();

                for (int n = index; n >= 0; n = (n / 26) - 1)
                {
                    letters.Insert(0, (char)((numbering == CadMTextNumbering.LetterUpper ? 'A' : 'a') + (n % 26)));
                }

                mark = letters.ToString();
            }

            CadMTextLook look = start < _cells.Count && !_cells[start].Break ? _cells[start].Look : CadMTextLook.Plain;
            return (mark + ".\t").Select(c => new Cell(c.ToString(), look, null)).ToList();
        }

        /// <summary>A place moved by a label of <paramref name="removed"/> places at <paramref name="start"/> replaced by one of <paramref name="added"/>: one inside the old label goes after the new.</summary>
        private static int Shifted(int place, int start, int removed, int added) =>
            place >= start + removed ? place + added - removed
            : place > start ? start + added
            : place;

        private static string OtherCodes(string codes)
        {
            if (string.IsNullOrEmpty(codes))
            {
                return string.Empty;
            }

            var builder = new StringBuilder();

            foreach (string group in CadMTextParagraphFormat.Groups(codes))
            {
                bool times = group.StartsWith("x", StringComparison.Ordinal);
                var kept = new List<string>();
                bool tabbing = false;

                foreach (string item in CadMTextParagraphFormat.Items(times ? group.Substring(1) : group))
                {
                    if (item.Length == 0)
                    {
                        continue;
                    }

                    tabbing |= item[0] == 't';

                    if (!tabbing && "ilrbas".IndexOf(item[0]) < 0)
                    {
                        kept.Add(item);
                    }
                }

                if (kept.Count > 0)
                {
                    builder.Append("\\p").Append(times ? "x" : string.Empty).Append(string.Join(",", kept)).Append(';');
                }
            }

            return builder.ToString();
        }

        private void Load(CadMTextContent content)
        {
            _cells = new List<Cell>();
            _alignments = new List<char>();
            _paragraphCodes = new List<string>();

            for (int p = 0; p < content.Paragraphs.Count; p++)
            {
                CadMTextParagraph paragraph = content.Paragraphs[p];

                if (p > 0)
                {
                    _cells.Add(paragraph.StartsColumn ? Cell.ColumnBreak : Cell.ParagraphBreak);
                }

                _alignments.Add(paragraph.Alignment);
                _paragraphCodes.Add(paragraph.Codes);

                foreach (CadMTextRun run in paragraph.Runs)
                {
                    if (run.Code != null)
                    {
                        _cells.Add(new Cell(run.Text, run.Look, run.Code));
                        continue;
                    }

                    foreach (char c in run.Text)
                    {
                        _cells.Add(new Cell(c.ToString(), run.Look, null));
                    }
                }
            }
        }

        private void Save()
        {
            // A drag of the ruler is one step, taken when it ends.
            if (_changeStart != null)
            {
                _changed = true;
                return;
            }

            _undo.Push(Capture());
            _redo.Clear();
        }

        private State Capture() =>
            new State(
                new List<Cell>(_cells),
                new List<char>(_alignments),
                new List<string>(_paragraphCodes),
                Caret,
                Anchor,
                Frame
            );

        private void Restore(State state)
        {
            _cells = new List<Cell>(state.Cells);
            _alignments = new List<char>(state.Alignments);
            _paragraphCodes = new List<string>(state.Codes);
            Caret = state.Caret;
            Anchor = state.Anchor;
            Frame = state.Frame;
            _pending = null;
            Raise();
        }

        private void Raise()
        {
            Revision++;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void RaiseMoved() => Changed?.Invoke(this, EventArgs.Empty);

        /// <summary>A place of the words: a letter, a symbol kept as its code, or a paragraph or column break.</summary>
        private sealed class Cell
        {
            public static readonly Cell ParagraphBreak = new Cell("\n", CadMTextLook.Plain, null, true);

            public static readonly Cell ColumnBreak = new Cell("\n", CadMTextLook.Plain, null, true, true);

            public Cell(string text, CadMTextLook look, string code, bool isBreak = false, bool isColumn = false)
            {
                Text = text;
                Look = look;
                Code = code;
                Break = isBreak;
                Column = isColumn;
            }

            public string Text { get; }

            public CadMTextLook Look { get; }

            public string Code { get; }

            public bool Break { get; }

            /// <summary>Whether a break starts the next column (<c>\N</c>).</summary>
            public bool Column { get; }
        }

        private sealed class State
        {
            public State(
                List<Cell> cells,
                List<char> alignments,
                List<string> codes,
                int caret,
                int anchor,
                CadMTextFrame frame
            )
            {
                Cells = cells;
                Alignments = alignments;
                Codes = codes;
                Caret = caret;
                Anchor = anchor;
                Frame = frame;
            }

            public List<Cell> Cells { get; }

            public List<char> Alignments { get; }

            public List<string> Codes { get; }

            public int Caret { get; }

            public int Anchor { get; }

            public CadMTextFrame Frame { get; }
        }
    }
}
