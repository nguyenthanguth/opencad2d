using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The rows of a dimension, as AutoCAD's palette heads them: Misc, Lines &amp; Arrows, Text, Fit and Primary Units.</summary>
    public static partial class CadProperties
    {
        private static readonly string[] OnOffChoices = { Word.On, Word.Off };
        internal static readonly string[] VerticalChoices =
        {
            Word.Centered,
            Word.Above,
            Word.Outside,
            "JIS",
            Word.Below,
        };

        /// <summary>DIMTAD as the Text pos vert row words it.</summary>
        private static string VerticalText(int tad) => VerticalChoices[Math.Max(0, Math.Min(tad, 4))];

        private static readonly string[] HorizontalChoices =
        {
            Word.Centered,
            Word.AtExtLine1,
            Word.AtExtLine2,
            Word.OverExtLine1,
            Word.OverExtLine2,
        };
        private static readonly string[] FitChoices = { Word.BothTextAndArrows, Word.Arrows, Word.Text, Word.BestFit };
        private static readonly string[] MovementChoices =
        {
            Word.MoveDimLineWithText,
            Word.MoveTextAddLeader,
            Word.MoveTextNoLeader,
        };
        private static readonly string[] UnitChoices =
        {
            Word.Scientific,
            Word.Decimal,
            Word.Engineering,
            Word.Architectural,
            Word.Fractional,
            Word.WindowsDesktop,
        };
        private static readonly string[] FractionChoices = { Word.Horizontal, Word.Diagonal, Word.NotStacked };
        private static readonly string[] ViewDirectionChoices = { Word.LeftToRight, Word.RightToLeft };

        /// <summary>Reads a dimension's row as text.</summary>
        internal delegate string DimensionRead(DxfDimension dimension, Func<double, string> angle);

        /// <summary>Works out how a value typed into a dimension's row is written: null and the writer, or the reason it cannot be.</summary>
        internal delegate string DimensionParse(DxfDatabase database, string text, out Action<DxfDimension> write);

        /// <summary>One row of a dimension: its group, label, how it is read and written, and the values it offers.</summary>
        internal sealed class DimensionRow
        {
            public DimensionRow(
                string group,
                string label,
                DimensionRead read,
                DimensionParse parse,
                IReadOnlyList<string> choices = null
            )
            {
                Group = group;
                Label = label;
                Read = read;
                Parse = parse;
                Choices = choices;
            }

            public string Group { get; }

            public string Label { get; }

            public DimensionRead Read { get; }

            /// <summary>Null for a row that is read only.</summary>
            public DimensionParse Parse { get; }

            public IReadOnlyList<string> Choices { get; }

            private Func<DxfDimension, bool> _kinds;
            private Func<DxfDimension, bool> _writable;

            /// <summary>The row on the kinds of dimension that have it alone.</summary>
            public DimensionRow On(Func<DxfDimension, bool> kinds)
            {
                _kinds = kinds;
                return this;
            }

            /// <summary>The row read only but where the dimension's variables let it be set.</summary>
            public DimensionRow While(Func<DxfDimension, bool> writable)
            {
                _writable = writable;
                return this;
            }

            public bool IsOn(DxfDimension dimension) => _kinds == null || _kinds(dimension);

            public bool CanWrite(DxfDimension dimension) =>
                _writable == null || CadProperties.Read(() => _writable(dimension), false);
        }

        /// <summary>
        /// The rows of a dimension the palette shows and the Dimension Style dialog's tabs hold, each on the kinds that have it
        /// (<see cref="DimensionRow.IsOn"/>), each read from the dimension's
        /// override of a variable, else its style's, and written as an override of it (<see cref="CadDimStyleEditor.Override"/>).
        /// </summary>
        internal static IReadOnlyList<DimensionRow> DimensionRows => LazyRows.Value;

        // Made on first use, after the lists of choices of both files of the class are.
        private static readonly Lazy<DimensionRow[]> LazyRows = new Lazy<DimensionRow[]>(() => new[]
            {
                new DimensionRow(Word.Misc, Word.DimStyle, (d, a) => d.DimensionStyleName, ParseStyle),
                new DimensionRow(
                    Word.Misc,
                    Word.Associative,
                    (d, a) => YesNo(CadDimAssociation.IsAssociative(d)),
                    null
                ),
                new DimensionRow(
                    Word.LinesArrows,
                    Word.Arrow1,
                    (d, a) => CadArrowheads.NameOf(d.Dimsah ? d.Dimblk1 : d.Dimblk),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) => ParseArrow(db, t, true, out w),
                    CadArrowheads.Names
                ),
                new DimensionRow(
                    Word.LinesArrows,
                    Word.Arrow2,
                    (d, a) => CadArrowheads.NameOf(d.Dimsah ? d.Dimblk2 : d.Dimblk),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) => ParseArrow(db, t, false, out w),
                    CadArrowheads.Names
                ),
                Distance(Word.LinesArrows, Word.ArrowSize, d => d.Dimasz, (d, v) => d.Dimasz = v),
                new DimensionRow(
                    Word.LinesArrows,
                    Word.DimLineLineweight,
                    (d, a) => LineWeightText(d.Dimlwd),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) => Weight(t, (d, v) => d.Dimlwd = v, out w)
                ),
                new DimensionRow(
                    Word.LinesArrows,
                    Word.ExtLineLineweight,
                    (d, a) => LineWeightText(d.Dimlwe),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) => Weight(t, (d, v) => d.Dimlwe = v, out w)
                ),
                Switch(Word.LinesArrows, Word.DimLine1, d => !d.Dimsd1, (d, v) => d.Dimsd1 = !v),
                Switch(Word.LinesArrows, Word.DimLine2, d => !d.Dimsd2, (d, v) => d.Dimsd2 = !v),
                Switch(
                        Word.LinesArrows,
                        Word.DimLine,
                        d => !(d.Dimsd1 && d.Dimsd2),
                        (d, v) =>
                        {
                            d.Dimsd1 = !v;
                            d.Dimsd2 = !v;
                        }
                    )
                    .On(IsRadius),
                Colour(Word.LinesArrows, Word.DimLineColor, d => d.Dimclrd, (d, v) => d.Dimclrd = v),
                Linetype(Word.LinesArrows, Word.DimLineLinetype, d => d.Dimltype, (d, v) => d.Dimltype = v),
                Distance(Word.LinesArrows, Word.DimLineExt, d => d.Dimdle, (d, v) => d.Dimdle = v),
                Switch(Word.LinesArrows, Word.ExtLineFixed, d => d.DimfxlenOn, (d, v) => d.DimfxlenOn = v),
                Distance(Word.LinesArrows, Word.ExtLineFixedLength, d => d.Dimfxlen, (d, v) => d.Dimfxlen = v),
                Linetype(Word.LinesArrows, Word.ExtLine1Linetype, d => d.Dimltex1, (d, v) => d.Dimltex1 = v),
                Linetype(Word.LinesArrows, Word.ExtLine2Linetype, d => d.Dimltex2, (d, v) => d.Dimltex2 = v),
                Switch(Word.LinesArrows, Word.ExtLine1, d => !d.Dimse1, (d, v) => d.Dimse1 = !v),
                Switch(Word.LinesArrows, Word.ExtLine2, d => !d.Dimse2, (d, v) => d.Dimse2 = !v),
                Switch(Word.LinesArrows, Word.ShowExtLine, d => !d.Dimse1, (d, v) => d.Dimse1 = !v).On(HasCentre),
                Colour(Word.LinesArrows, Word.ExtLineColor, d => d.Dimclre, (d, v) => d.Dimclre = v),
                Distance(Word.LinesArrows, Word.ExtLineExt, d => d.Dimexe, (d, v) => d.Dimexe = v),
                Distance(Word.LinesArrows, Word.ExtLineOffset, d => d.Dimexo, (d, v) => d.Dimexo = v),
                CentreMarkRow(),
                CentreMarkSizeRow(),
                Choice(
                        Word.LinesArrows,
                        Word.ArcLengthSymbol,
                        ArcSymbolChoices,
                        0,
                        d => d.Dimarcsym,
                        (d, v) => d.Dimarcsym = v
                    )
                    .On(d => d is DxfArcDimension),
                JogAngleRow(),
                JogPointRow(Word.JogLocationX, d => d.JogPoint, (d, p) => d.JogPoint = p, true),
                JogPointRow(Word.JogLocationY, d => d.JogPoint, (d, p) => d.JogPoint = p, false),
                JogPointRow(Word.CenterLocationOverrideX, d => d.OverrideCenter, (d, p) => d.OverrideCenter = p, true),
                JogPointRow(Word.CenterLocationOverrideY, d => d.OverrideCenter, (d, p) => d.OverrideCenter = p, false),
                new DimensionRow(Word.Text, Word.FillColor, (d, a) => FillText(d), ParseFill),
                Choice(Word.Text, Word.FractionalType, FractionChoices, 0, d => d.Dimfrac, (d, v) => d.Dimfrac = v),
                Colour(Word.Text, Word.TextColor, d => d.Dimclrt, (d, v) => d.Dimclrt = v),
                new DimensionRow(
                    Word.Text,
                    Word.TextHeight,
                    (d, a) => Length(d.Dimtxt),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                        Real(t, true, true, (d, v) => d.Dimtxt = v, out w, Word.TextHeight)
                ),
                new DimensionRow(
                    Word.Text,
                    Word.TextOffset,
                    (d, a) => Length(d.Dimgap),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                        Real(t, false, false, (d, v) => d.Dimgap = v, out w, Word.TextOffset)
                ),
                Switch(Word.Text, Word.TextOutsideAlign, d => d.Dimtoh, (d, v) => d.Dimtoh = v),
                Choice(Word.Text, Word.TextPosHor, HorizontalChoices, 0, d => d.Dimjust, (d, v) => d.Dimjust = v),
                Choice(Word.Text, Word.TextPosVert, VerticalChoices, 0, d => d.Dimtad, (d, v) => d.Dimtad = v),
                new DimensionRow(Word.Text, Word.TextStyle, (d, a) => d.TextStyle?.Name ?? "Standard", ParseTextStyle),
                Switch(Word.Text, Word.TextInsideAlign, d => d.Dimtih, (d, v) => d.Dimtih = v),
                Position(Word.TextPositionX, true),
                Position(Word.TextPositionY, false),
                new DimensionRow(
                    Word.Text,
                    Word.TextRotation,
                    (d, a) => a(d.TextRotation),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                        Real(
                            t,
                            false,
                            false,
                            (d, v) =>
                                d.TextRotation = CadPropertyEditor.Turn(
                                    CadUnits.ToDirection(v * Math.PI / 180.0, db.Angbase, db.Angdir) * 180.0 / Math.PI
                                ),
                            out w,
                            Word.TextRotation
                        )
                ),
                new DimensionRow(
                    Word.Text,
                    Word.TextViewDirection,
                    (d, a) => ViewDirectionChoices[d.Dimtxtdirection ? 1 : 0],
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                    {
                        int index = Array.FindIndex(ViewDirectionChoices, x =>
                            string.Equals(x, t, StringComparison.OrdinalIgnoreCase)
                        );
                        w = d => d.Dimtxtdirection = index == 1;
                        return index >= 0 ? null : Word.TextViewDirectionIsLeftTo;
                    },
                    ViewDirectionChoices
                ),
                new DimensionRow(
                    Word.Text,
                    Word.Measurement,
                    (d, a) => IsAngular(d) ? a(d.Measurement) : Length(d.Measurement),
                    null
                ),
                Switch(Word.Fit, Word.DimLineForced, d => d.Dimtofl, (d, v) => d.Dimtofl = v),
                Switch(Word.Fit, Word.DimLineInside, d => d.Dimsoxd, (d, v) => d.Dimsoxd = v),
                new DimensionRow(
                    Word.Fit,
                    Word.DimScaleOverall,
                    (d, a) => Factor(d.Dimscale),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                        Real(t, false, true, (d, v) => d.Dimscale = v, out w, Word.DimScaleOverall)
                ),
                Choice(Word.Fit, Word.Fit, FitChoices, 0, d => d.Dimatfit, (d, v) => d.Dimatfit = v),
                Switch(Word.Fit, Word.TextInside, d => d.Dimtix, (d, v) => d.Dimtix = v),
                Choice(Word.Fit, Word.TextMovement, MovementChoices, 0, d => d.Dimtmove, (d, v) => d.Dimtmove = v),
                new DimensionRow(
                    Word.PrimaryUnits,
                    Word.DecimalSeparator,
                    (d, a) =>
                        d.Dimdsep == ' ' ? Word.Space
                        : d.Dimdsep == '\0' ? "."
                        : d.Dimdsep.ToString(),
                    ParseSeparator
                ),
                new DimensionRow(
                    Word.PrimaryUnits,
                    Word.DimPrefix,
                    (d, a) => Prefix(d.Dimpost),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) => Post(t, true, out w)
                ),
                new DimensionRow(
                    Word.PrimaryUnits,
                    Word.DimSuffix,
                    (d, a) => Suffix(d.Dimpost),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) => Post(t, false, out w)
                ),
                // Read only, as AutoCAD 2021 gives it: the factor of DIMMZF.
                new DimensionRow(Word.PrimaryUnits, Word.DimSubUnitsScale, (d, a) => Factor(d.Dimmzf), null).On(
                    HasSubUnits
                ),
                Distance(Word.PrimaryUnits, Word.DimRoundoff, d => d.Dimrnd, (d, v) => d.Dimrnd = v),
                new DimensionRow(Word.PrimaryUnits, Word.DimScaleLinear, (d, a) => Factor(d.Dimlfac), ParseLinearScale),
                Choice(Word.PrimaryUnits, Word.DimUnits, UnitChoices, 1, d => d.Dimlunit, (d, v) => d.Dimlunit = v)
                    .On(IsLength),
                Choice(Word.PrimaryUnits, Word.AngleFormat, AngleChoices, 0, d => d.Dimaunit, (d, v) => d.Dimaunit = v)
                    .On(IsAngular),
                Switch(
                    Word.PrimaryUnits,
                    Word.SuppressLeadingZeros,
                    d => (d.Dimzin & 4) != 0,
                    (d, v) => d.Dimzin = v ? d.Dimzin | 4 : d.Dimzin & ~4,
                    true
                ),
                Switch(
                    Word.PrimaryUnits,
                    Word.SuppressTrailingZeros,
                    d => (d.Dimzin & 8) != 0,
                    (d, v) => d.Dimzin = v ? d.Dimzin | 8 : d.Dimzin & ~8,
                    true
                ),
                Switch(
                        Word.PrimaryUnits,
                        Word.SuppressZeroFeet,
                        d => d.SuppressZeroFeet,
                        (d, v) => d.SuppressZeroFeet = v,
                        true
                    )
                    .On(IsLength),
                Switch(
                        Word.PrimaryUnits,
                        Word.SuppressZeroInches,
                        d => d.SuppressZeroInches,
                        (d, v) => d.SuppressZeroInches = v,
                        true
                    )
                    .On(IsLength),
                new DimensionRow(
                    Word.PrimaryUnits,
                    Word.Precision,
                    (d, a) => PrecisionText(IsAngular(d) && d.Dimadec >= 0 ? d.Dimadec : d.Dimdec),
                    ParsePrecision,
                    PrecisionChoices()
                ),
            }.Concat(AlternateRows()).Concat(ToleranceRows()).ToArray());

        /// <summary>The groups of a dimension: those of <see cref="DimensionRows"/> and its text override, in AutoCAD's order.</summary>
        private static IEnumerable<CadPropertyGroup> DimensionGroups(DxfDimension dimension, Formats f)
        {
            var groups = new List<CadPropertyGroup>();
            var rows = new List<CadPropertyRow>();
            string title = null;

            // The words of an annotative dimension are those the current scale's context holds.
            var words = new Lazy<CadCommands.DimensionWords?>(() =>
                f.Document == null ? null : Read(() => CadCommands.ShownWords(f.Document, dimension), null)
            );

            foreach (DimensionRow row in DimensionRows.Where(r => r.IsOn(dimension)))
            {
                if (row.Group != title && rows.Count > 0)
                {
                    groups.Add(new CadPropertyGroup(title, rows));
                    rows = new List<CadPropertyRow>();
                }

                title = row.Group;
                IReadOnlyList<string> choices =
                    _only != null && _only != row.Label ? row.Choices
                    : row.Label == "Dim style" ? f.DimStyles(dimension.DimensionStyleName)
                    : row.Label == "Text style" ? TextStyles(f.Database)
                    : row.Choices;
                rows.Add(
                    new CadPropertyRow(
                        row.Label,
                        // The words' rotation is a direction, counted from ANGBASE as DIMEDIT Rotate takes it; the angle
                        // an angular dimension measures is not.
                        RowText(row.Label, () =>
                            ShownWordsText(row.Label, words, f)
                            ?? row.Read(
                                dimension,
                                row.Label == "Text rotation" ? f.Angle : (Func<double, string>)f.Plain
                            )
                        ),
                        row.Parse == null
                            || !row.CanWrite(dimension)
                            || row.Label == "Dim scale overall"
                                && Read(() => dimension.Annotative == DxfAnnotativeStates.True, false),
                        choices
                    )
                );

                if (row.Label == "Measurement")
                {
                    rows.Add(
                        new CadPropertyRow(
                            Word.TextOverride,
                            RowText(Word.TextOverride2, () => dimension.DimensionText),
                            false
                        )
                    );
                }
            }

            groups.Add(new CadPropertyGroup(title, rows));
            return groups;
        }

        /// <summary>A row of the words as the current scale's context holds them; null for any other row or dimension.</summary>
        private static string ShownWordsText(string label, Lazy<CadCommands.DimensionWords?> words, Formats f)
        {
            bool row = label == "Text position X" || label == "Text position Y" || label == "Text rotation";

            if (!row || !(words.Value is CadCommands.DimensionWords held))
            {
                return null;
            }

            switch (label)
            {
                case "Text position X":
                    return Length(held.At.X);
                case "Text position Y":
                    return Length(held.At.Y);
                case "Text rotation":
                    return f.Angle(held.Rotation);
                default:
                    return null;
            }
        }

        private static DimensionRow Distance(
            string group,
            string label,
            Func<DxfDimension, double> get,
            Action<DxfDimension, double> set
        ) =>
            new DimensionRow(
                group,
                label,
                (d, a) => Length(get(d)),
                (DxfDatabase db, string t, out Action<DxfDimension> w) => Real(t, false, true, set, out w, label)
            );

        private static DimensionRow Switch(
            string group,
            string label,
            Func<DxfDimension, bool> get,
            Action<DxfDimension, bool> set,
            bool yesNo = false
        )
        {
            string[] words = yesNo ? YesNoChoices : OnOffChoices;
            return new DimensionRow(
                group,
                label,
                (d, a) => get(d) ? words[0] : words[1],
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    bool on = string.Equals(t, words[0], StringComparison.OrdinalIgnoreCase);
                    w = d => set(d, on);
                    return on || string.Equals(t, words[1], StringComparison.OrdinalIgnoreCase)
                        ? null
                        : CadTexts.Format("cmd.properties.is-or", label, words[0], words[1]);
                },
                words
            );
        }

        private static DimensionRow Choice(
            string group,
            string label,
            string[] words,
            int first,
            Func<DxfDimension, int> get,
            Action<DxfDimension, int> set
        ) =>
            new DimensionRow(
                group,
                label,
                (d, a) =>
                {
                    int index = get(d) - first;
                    return index >= 0 && index < words.Length
                        ? words[index]
                        : get(d).ToString(CultureInfo.InvariantCulture);
                },
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    // A word in brackets is taken without them too: "Architectural stacked" is "Architectural (Stacked)".
                    int index = Array.FindIndex(words, x =>
                        string.Equals(x, t, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.Replace("(", "").Replace(")", ""), t, StringComparison.OrdinalIgnoreCase)
                    );
                    w = d => set(d, index + first);
                    return index >= 0
                        ? null
                        : CadTexts.Format("cmd.properties.is-one-of", label, string.Join(", ", words));
                },
                words
            );

        private static DimensionRow Colour(
            string group,
            string label,
            Func<DxfDimension, DxfColor> get,
            Action<DxfDimension, DxfColor> set
        ) =>
            new DimensionRow(
                group,
                label,
                (d, a) => ColorText(get(d)),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    string error = CadPropertyEditor.ParseColor(t, out DxfColor color);
                    w = d => set(d, color);
                    return error;
                }
            );

        private static DimensionRow Linetype(
            string group,
            string label,
            Func<DxfDimension, DxfLinetypeTableRecord> get,
            Action<DxfDimension, DxfLinetypeTableRecord> set
        ) =>
            new DimensionRow(
                group,
                label,
                (d, a) => get(d)?.Name ?? "ByBlock",
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    w = null;

                    if (t.Length == 0 || !db.LinetypeTable.Has(t))
                    {
                        return CadTexts.Format("cmd.properties.the-drawing-has-no-linetype", t);
                    }

                    string name = db.LinetypeTable[t].Name;
                    w = d => set(d, db.LinetypeTable[name]);
                    return null;
                }
            );

        /// <summary>
        /// A coordinate of the middle of the words (group 11): set, the words moved there along one axis and the dimension no
        /// longer at its default place, as AutoCAD's palette moves them, by DIMTMOVE as DIMTEDIT moves them (see
        /// <see cref="CadCommands.MoveWords"/>): under 0 a linear dimension's line moves to run through the point, as AutoCAD 2021
        /// moves it, and an angular one's arc. With ISO-25's sizes, words of DIMTAD 1 at 50, 21.875, above a line at 20, set
        /// to X 30 keep their Y, so the line moves up to 21.875 and the words stand above it again; under 1 and 2 the line
        /// stays. A radius's or a diameter's words keep the point typed. Words typed on or just past an extension line are
        /// pushed off it as DIMTEDIT pushes them: "40.00" set to X -1 on a line 40 long stands at -7.5.
        /// </summary>
        private static DimensionRow Position(string label, bool x) =>
            new DimensionRow(
                Word.Text,
                label,
                (d, a) => Length(x ? d.TextPosition.X : d.TextPosition.Y),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                    Real(
                        t,
                        false,
                        false,
                        (d, v) =>
                        {
                            GeoPoint3 at = d.TextPosition;

                            // A radius's or a diameter's words keep the point typed, as AutoCAD's palette keeps it.
                            if (d is DxfRadialDimension || d is DxfDiametricDimension)
                            {
                                d.TextPosition = x ? new GeoPoint3(v, at.Y, at.Z) : new GeoPoint3(at.X, v, at.Z);
                            }
                            else
                            {
                                // Words typed onto an extension line are pushed off it, as AutoCAD 2021's palette pushes them.
                                CadCommands.MoveWords(
                                    d,
                                    CadCommands.OffExtensionLines(
                                        d,
                                        x ? new GeoPoint2(v, at.Y) : new GeoPoint2(at.X, v)
                                    )
                                );
                            }
                        },
                        out w,
                        label
                    )
            );

        /// <summary>The fill behind the words, as the palette writes it: None (DIMTFILL 0), Background (1), or the colour of DIMTFILLCLR (2).</summary>
        private static string FillText(DxfDimension dimension) =>
            dimension.Dimtfill == 1 ? Word.Background
            : dimension.Dimtfill == 2 ? ColorText(dimension.Dimtfillclr)
            : Word.None;

        /// <summary>A fill typed into the palette: None and Background set DIMTFILL alone; a colour sets DIMTFILL 2 and DIMTFILLCLR.</summary>
        private static string ParseFill(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            if (string.Equals(text, "None", StringComparison.OrdinalIgnoreCase))
            {
                write = d => d.Dimtfill = 0;
                return null;
            }

            if (string.Equals(text, "Background", StringComparison.OrdinalIgnoreCase))
            {
                write = d => d.Dimtfill = 1;
                return null;
            }

            string error = CadPropertyEditor.ParseColor(text, out DxfColor color);
            write = d =>
            {
                d.Dimtfill = 2;
                d.Dimtfillclr = color;
            };
            return error;
        }

        private static string ParseLinearScale(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            bool number =
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                && Guard.IsFinite(value);
            write = d => d.Dimlfac = value;

            if (!number)
            {
                return Word.DimScaleLinearIsANumber;
            }

            return Math.Abs(value) > 0.0 ? null : Word.DimScaleLinearIsANon;
        }

        private static string Real(
            string text,
            bool positive,
            bool notNegative,
            Action<DxfDimension, double> set,
            out Action<DxfDimension> write,
            string label
        )
        {
            bool number = CadPropertyEditor.Number(label, text, out double value);
            write = d => set(d, value);

            if (!number)
            {
                return CadTexts.Format("cmd.properties.is-a-number", label);
            }

            if (positive && !(value > 0.0))
            {
                return CadTexts.Format("cmd.properties.is-a-number-above-nought", label);
            }

            return notNegative && value < 0.0
                ? CadTexts.Format("cmd.properties.is-a-number-nought-or-more", label)
                : null;
        }

        private static string Weight(
            string text,
            Action<DxfDimension, DxfLineWeight> set,
            out Action<DxfDimension> write
        )
        {
            string error = CadPropertyEditor.ParseLineWeight(text, out DxfLineWeight weight);
            write = d => set(d, weight);
            return error;
        }

        private static string ParseStyle(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            write = null;

            if (text.Length == 0 || !db.DimStyleTable.Has(text))
            {
                return CadTexts.Format("cmd.properties.dimension-style-not-found", text);
            }

            string name = db.DimStyleTable[text].Name;

            // Another style takes the dimension's overrides of the one it leaves, as AutoCAD 2021 does: all of them, an arrow
            // size, a colour or a radius's DIMUPT, while its words, their place and their rotation stay.
            write = d =>
            {
                d.DimensionStyleName = name;
                d.SetFromStyle();
            };
            return null;
        }

        private static string ParseTextStyle(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            write = null;

            if (text.Length == 0 || !db.TextStyleTable.Has(text))
            {
                return CadTexts.Format("cmd.properties.the-drawing-has-no-text-style", text);
            }

            string name = db.TextStyleTable[text].Name;
            write = d => d.TextStyle = db.TextStyleTable[name];
            return null;
        }

        /// <summary>
        /// An arrowhead of one end, as the palette sets it: the arrows made separate (DIMSAH), the other end keeping the arrow it
        /// showed, as AutoCAD sets them.
        /// </summary>
        private static string ParseArrow(DxfDatabase db, string text, bool first, out Action<DxfDimension> write)
        {
            write = null;
            string name = CadArrowheads.Names.FirstOrDefault(n =>
                string.Equals(n, text, StringComparison.OrdinalIgnoreCase)
            );

            if (
                name == null
                && text.Length > 0
                && !text.StartsWith("*", StringComparison.Ordinal)
                && db.BlockTable.Has(text)
            )
            {
                name = db.BlockTable[text].Name;
            }

            if (name == null)
            {
                return CadTexts.Format("cmd.properties.the-drawing-has-no-arrowhead", text);
            }

            write = d =>
            {
                string other = CadArrowheads.NameOf(d.Dimsah ? (first ? d.Dimblk2 : d.Dimblk1) : d.Dimblk);
                DxfBlockTableRecord block = CadArrowheads.Ensure(db, name);
                DxfBlockTableRecord kept = CadArrowheads.Ensure(db, other);
                d.Dimsah = true;
                d.Dimblk1 = first ? block : kept;
                d.Dimblk2 = first ? kept : block;
            };
            return null;
        }

        private static string ParseSeparator(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            char separator =
                string.Equals(text, "Space", StringComparison.OrdinalIgnoreCase) ? ' '
                : text.Length == 1 ? text[0]
                : '\0';
            write = d => d.Dimdsep = separator;
            return separator == '.' || separator == ',' || separator == ' ' ? null : Word.DecimalSeparatorIsAPeriodA;
        }

        private static string Prefix(string post)
        {
            int at = (post ?? string.Empty).IndexOf("<>", StringComparison.Ordinal);
            return at < 0 ? string.Empty : post.Substring(0, at);
        }

        private static string Suffix(string post)
        {
            post = post ?? string.Empty;
            int at = post.IndexOf("<>", StringComparison.Ordinal);
            return at < 0 ? post : post.Substring(at + 2);
        }

        /// <summary>A prefix or suffix written into DIMPOST about its &lt;&gt;, as the palette writes them: "Ø" and " TYP" make "Ø&lt;&gt; TYP".</summary>
        private static string Post(string text, bool prefix, out Action<DxfDimension> write)
        {
            write = d =>
            {
                string before = prefix ? text : Prefix(d.Dimpost);
                string after = prefix ? Suffix(d.Dimpost) : text;
                d.Dimpost = before.Length == 0 ? after : before + "<>" + after;
            };
            return text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0 ? Word.APrefixOrSuffixIsOn : null;
        }

        private static string PrecisionText(int places) =>
            places <= 0 ? "0" : "0." + new string('0', Math.Min(8, places));

        private static IReadOnlyList<string> PrecisionChoices()
        {
            var choices = new List<string>();

            for (int i = 0; i <= 8; i++)
            {
                choices.Add(PrecisionText(i));
            }

            return choices;
        }

        private static string ParsePrecision(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            string error = ParsePlaces(text, Word.Precision, out int places);
            write = d =>
            {
                if (IsAngular(d))
                {
                    d.Dimadec = places;
                }
                else
                {
                    d.Dimdec = places;
                }
            };
            return error;
        }

        /// <summary>A precision as the palette writes it, 0.00, or as a number of places.</summary>
        private static string ParsePlaces(string text, string label, out int places)
        {
            places =
                text == "0" ? 0
                : text.Length > 2
                && text.StartsWith("0.", StringComparison.Ordinal)
                && text.Substring(2).All(c => c == '0')
                    ? text.Length - 2
                : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int typed) ? typed
                : -1;
            return places >= 0 && places <= 8 ? null : CadTexts.Format("cmd.properties.is-0-to-8-places-as", label);
        }
    }
}
