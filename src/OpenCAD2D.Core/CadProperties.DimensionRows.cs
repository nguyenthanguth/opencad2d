using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of a dimension's centre mark, alternate units and tolerances: which kinds have them, when each is read only and
    /// what it writes, as AutoCAD 2021 has them (probed in its console, package dr2).
    /// </summary>
    public static partial class CadProperties
    {
        private static readonly string[] AngleChoices =
        {
            Word.DecimalDegrees,
            Word.DegreesMinutesSeconds,
            Word.Gradians,
            Word.Radians,
        };
        private static readonly string[] CentreChoices = { Word.Mark, Word.CentreLine, Word.None };
        private static readonly string[] AlternateUnitChoices =
        {
            Word.Scientific,
            Word.Decimal,
            Word.Engineering,
            Word.ArchitecturalStacked,
            Word.FractionalStacked,
            Word.Architectural,
            Word.Fractional,
            Word.WindowsDesktop,
        };
        private static readonly string[] ToleranceChoices =
        {
            Word.None,
            Word.Symmetrical,
            Word.Deviation,
            Word.Limits,
            Word.Basic,
        };
        private static readonly string[] TolerancePlaceChoices = { Word.Bottom, Word.Middle, Word.Top };

        /// <summary>AutoCAD's own size of a centre mark, which one turned on again from none has.</summary>
        private const double CentreSize = 0.09;

        /// <summary>Whether a row of a dimension is one of the texts about its words, whose spaces are kept as typed.</summary>
        internal static bool IsAffixRow(string label) =>
            label == "Dim prefix" || label == "Dim suffix" || label == "Alt prefix" || label == "Alt suffix";

        private static bool IsLength(DxfDimension d) => !IsAngular(d);

        private static bool IsRadius(DxfDimension d) => d is DxfRadialDimension || d is DxfRadialDimensionLarge;

        private static bool HasCentre(DxfDimension d) => IsRadius(d) || d is DxfDiametricDimension;

        // DIMTALN: tolerances lined up at their signs or at their decimal separators.
        private static readonly string[] AlignmentChoices = { Word.OperationalSymbols, Word.DecimalSeparators };

        private static readonly string[] ArcSymbolChoices =
        {
            Word.PrecedingDimensionText,
            Word.AboveDimensionText,
            Word.None,
        };

        // The turn of a jogged radius's cross line, DIMJOGANG, from 5 to 90 degrees as AutoCAD 2021 takes it.
        private static DimensionRow JogAngleRow() =>
            new DimensionRow(
                Word.LinesArrows,
                Word.JogAngle,
                (d, a) => a(d.Dimjogang),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    bool number = CadPropertyEditor.Number(Word.JogAngle, t, out double degrees);
                    w = d => d.Dimjogang = degrees * Math.PI / 180.0;
                    return number && degrees >= 5.0 - 1E-9 && degrees <= 90.0 + 1E-9 ? null : Word.JogAngleIsFrom5To;
                }
            ).On(d => d is DxfRadialDimensionLarge);

        // The distances and arc lengths, which have the sub-units of the Primary and Alternate Units.
        private static bool HasSubUnits(DxfDimension d) =>
            d is DxfRotatedDimension || d is DxfAlignedDimension || d is DxfOrdinateDimension || d is DxfArcDimension;

        // A coordinate of one of a jogged radius's two places: where it jogs, and the centre it is drawn from.
        private static DimensionRow JogPointRow(
            string label,
            Func<DxfRadialDimensionLarge, GeoPoint3> read,
            Action<DxfRadialDimensionLarge, GeoPoint3> write,
            bool x
        ) =>
            new DimensionRow(
                Word.LinesArrows,
                label,
                (d, a) => Length(x ? read((DxfRadialDimensionLarge)d).X : read((DxfRadialDimensionLarge)d).Y),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                    Real(
                        t,
                        false,
                        false,
                        (d, v) =>
                        {
                            var large = (DxfRadialDimensionLarge)d;
                            GeoPoint3 at = read(large);
                            write(large, x ? new GeoPoint3(v, at.Y, at.Z) : new GeoPoint3(at.X, v, at.Z));
                        },
                        out w,
                        label
                    )
            ).On(d => d is DxfRadialDimensionLarge);

        private static DimensionRow CentreMarkRow() =>
            new DimensionRow(
                Word.LinesArrows,
                Word.CenterMark,
                (d, a) => d.CenterMarkType.ToString(),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    int index = Array.FindIndex(CentreChoices, x =>
                        string.Equals(x, t, StringComparison.OrdinalIgnoreCase)
                    );

                    // DIMCEN holds both: a mark above nought, a line below, none at nought. One turned on again from none
                    // has 0.09, whatever its style has, as AutoCAD 2021 gives it.
                    w = d =>
                    {
                        double size = d.CenterMarkSize > 0.0 ? d.CenterMarkSize : CentreSize;

                        d.Dimcen =
                            index == 0 ? size
                            : index == 1 ? -size
                            : 0.0;
                    };
                    return index >= 0
                        ? null
                        : CadTexts.Format("cmd.properties.center-mark-is-one-of", string.Join(", ", CentreChoices));
                },
                CentreChoices
            ).On(HasCentre);

        private static DimensionRow CentreMarkSizeRow() =>
            new DimensionRow(
                Word.LinesArrows,
                Word.CenterMarkSize,
                (d, a) => Length(d.CenterMarkSize),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                    Real(t, true, true, (d, v) => d.Dimcen = d.Dimcen < 0.0 ? -v : v, out w, Word.CenterMarkSize)
            )
                .On(HasCentre)
                .While(d => d.CenterMarkSize > 0.0);

        private static IEnumerable<DimensionRow> AlternateRows()
        {
            string group = Word.AlternateUnits;
            Func<DxfDimension, bool> on = d => d.Dimalt;
            var rows = new[]
            {
                Switch(group, Word.AltEnabled, d => d.Dimalt, (d, v) => d.Dimalt = v),
                Choice(group, Word.AltFormat, AlternateUnitChoices, 1, d => d.Dimaltu, (d, v) => d.Dimaltu = v)
                    .While(on),
                Places(group, Word.AltPrecision, d => d.Dimaltd, (d, v) => d.Dimaltd = v).While(on),
                Number(group, Word.AltRound, "Dimaltrnd", d => d.Dimaltrnd, (d, v) => d.Dimaltrnd = v).While(on),
                Number(group, Word.AltScaleFactor, "Dimaltf", d => d.Dimaltf, (d, v) => d.Dimaltf = v).While(on),
                Zeros(
                        group,
                        Word.AltSuppressLeadingZeros,
                        d => d.AltSuppressLeadingZeros,
                        (d, v) => d.AltSuppressLeadingZeros = v
                    )
                    .While(on),
                Zeros(
                        group,
                        Word.AltSuppressTrailingZeros,
                        d => d.AltSuppressTrailingZeros,
                        (d, v) => d.AltSuppressTrailingZeros = v
                    )
                    .While(on),
                Zeros(group, Word.AltSuppressZeroFeet, d => d.AltSuppressZeroFeet, (d, v) => d.AltSuppressZeroFeet = v)
                    .While(on),
                Zeros(
                        group,
                        Word.AltSuppressZeroInches,
                        d => d.AltSuppressZeroInches,
                        (d, v) => d.AltSuppressZeroInches = v
                    )
                    .While(on),
                Affix(group, Word.AltPrefix, true).While(on),
                Affix(group, Word.AltSuffix, false).While(on),
            };
            // Read only, as AutoCAD 2021 gives it: the factor of DIMALTMZF.
            return rows.Select(r => r.On(IsLength))
                .Concat(
                    new[]
                    {
                        new DimensionRow(group, Word.AltSubUnitsScale, (d, a) => Factor(d.Dimaltmzf), null).On(
                            HasSubUnits
                        ),
                    }
                );
        }

        private static IEnumerable<DimensionRow> ToleranceRows()
        {
            string group = Word.Tolerances;

            // Tolerances beside the measurement or limits in its place are written; Basic only boxes the words.
            Func<DxfDimension, bool> shown = d => d.Dimlim || d.Dimtol;
            Func<DxfDimension, bool> lower = d => ToleranceMethod(d) == "Deviation" || ToleranceMethod(d) == "Limits";

            // Zeros go with the units: feet and inches in Engineering (3) and Architectural (4), decimals in all but the latter.
            Func<DxfDimension, bool> feet = d => shown(d) && IsLength(d) && (d.Dimlunit == 3 || d.Dimlunit == 4);
            Func<DxfDimension, bool> decimals = d => shown(d) && (IsAngular(d) || d.Dimlunit != 4);
            Func<DxfDimension, bool> alternate = d => d.Dimalt && shown(d);

            // The same of the alternate units, whose Architectural is 4 stacked and 6.
            Func<DxfDimension, bool> alternateFeet = d =>
                alternate(d) && (d.Dimaltu == 3 || d.Dimaltu == 4 || d.Dimaltu == 6);
            Func<DxfDimension, bool> alternateDecimals = d => alternate(d) && d.Dimaltu != 4 && d.Dimaltu != 6;

            var rows = new[]
            {
                new DimensionRow(
                    group,
                    Word.ToleranceDisplay,
                    (d, a) => ToleranceMethod(d),
                    ParseTolerance,
                    ToleranceChoices
                ),
                Choice(group, Word.ToleranceAlignment, AlignmentChoices, 0, d => d.Dimtaln, (d, v) => d.Dimtaln = v),
                Places(group, Word.TolerancePrecision, d => d.Dimtdec, (d, v) => d.Dimtdec = v).While(shown),
                new DimensionRow(
                    group,
                    Word.ToleranceLimitUpper,
                    (d, a) => Length(d.Dimtp),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                        Real(
                            t,
                            false,
                            false,
                            (d, v) =>
                            {
                                // A symmetrical tolerance has the one value for both.
                                bool both = ToleranceMethod(d) == "Symmetrical";
                                d.Dimtp = v;

                                if (both)
                                {
                                    d.Dimtm = v;
                                }
                            },
                            out w,
                            Word.ToleranceLimitUpper
                        )
                ).While(shown),
                new DimensionRow(
                    group,
                    Word.ToleranceLimitLower,
                    (d, a) => Length(d.Dimtm),
                    (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                        Real(t, false, false, (d, v) => d.Dimtm = v, out w, Word.ToleranceLimitLower)
                ).While(lower),
                Choice(group, Word.TolerancePosVert, TolerancePlaceChoices, 0, d => d.Dimtolj, (d, v) => d.Dimtolj = v),
                Number(group, Word.ToleranceTextHeight, "Dimtfac", d => d.Dimtfac, (d, v) => d.Dimtfac = v)
                    .While(shown),
                Zeros(
                        group,
                        Word.ToleranceSuppressLeadingZeros,
                        d => d.ToleranceSuppressLeadingZeros,
                        (d, v) => d.ToleranceSuppressLeadingZeros = v
                    )
                    .While(decimals),
                Zeros(
                        group,
                        Word.ToleranceSuppressTrailingZeros,
                        d => d.ToleranceSuppressTrailingZeros,
                        (d, v) => d.ToleranceSuppressTrailingZeros = v
                    )
                    .While(decimals),
                Zeros(
                        group,
                        Word.ToleranceSuppressZeroFeet,
                        d => d.ToleranceSuppressZeroFeet,
                        (d, v) => d.ToleranceSuppressZeroFeet = v
                    )
                    .While(feet),
                Zeros(
                        group,
                        Word.ToleranceSuppressZeroInches,
                        d => d.ToleranceSuppressZeroInches,
                        (d, v) => d.ToleranceSuppressZeroInches = v
                    )
                    .While(feet),
                Places(group, Word.AltTolerancePrecision, d => d.Dimalttd, (d, v) => d.Dimalttd = v)
                    .On(IsLength)
                    .While(alternate),
                Zeros(
                        group,
                        Word.AltToleranceSuppressLeadingZeros,
                        d => d.AltToleranceSuppressLeadingZeros,
                        (d, v) => d.AltToleranceSuppressLeadingZeros = v
                    )
                    .On(IsLength)
                    .While(alternateDecimals),
                Zeros(
                        group,
                        Word.AltToleranceSuppressTrailingZeros,
                        d => d.AltToleranceSuppressTrailingZeros,
                        (d, v) => d.AltToleranceSuppressTrailingZeros = v
                    )
                    .On(IsLength)
                    .While(alternateDecimals),
                Zeros(
                        group,
                        Word.AltToleranceSuppressZeroFeet,
                        d => d.AltToleranceSuppressZeroFeet,
                        (d, v) => d.AltToleranceSuppressZeroFeet = v
                    )
                    .On(IsLength)
                    .While(alternateFeet),
                Zeros(
                        group,
                        Word.AltToleranceSuppressZeroInches,
                        d => d.AltToleranceSuppressZeroInches,
                        (d, v) => d.AltToleranceSuppressZeroInches = v
                    )
                    .On(IsLength)
                    .While(alternateFeet),
            };
            return rows;
        }

        /// <summary>
        /// The tolerance method the variables make: DIMLIM limits; DIMTOL a tolerance, symmetrical where DIMTM is DIMTP
        /// exactly; else a negative DIMGAP the box of a basic dimension.
        /// </summary>
        private static string ToleranceMethod(DxfDimension d) =>
            d.Dimlim ? Word.Limits
            : d.Dimtol
                ? d.Dimtm.Equals(d.Dimtp) ? Word.Symmetrical
                    : Word.Deviation
            : d.Dimgap < 0.0 ? Word.Basic
            : Word.None;

        private static string ParseTolerance(DxfDatabase db, string text, out Action<DxfDimension> write)
        {
            string method = ToleranceChoices.FirstOrDefault(x =>
                string.Equals(x, text, StringComparison.OrdinalIgnoreCase)
            );
            write = d =>
            {
                double gap = Math.Abs(d.Dimgap);
                d.Dimgap = method == "Basic" ? -gap : gap;

                if (method == "Symmetrical")
                {
                    d.Dimtm = d.Dimtp;
                }
                else if (method == "Deviation" && d.Dimtm.Equals(d.Dimtp))
                {
                    // Two equal limits are held a part in a billion apart, as AutoCAD 2021 holds them, or they read as
                    // symmetrical: 0.3 and 0.3000000003, 0 and 0.000000001.
                    d.Dimtm = d.Dimtp.Equals(0.0) ? 1E-9 : d.Dimtp * (1.0 + 1E-9);
                }

                d.Dimlim = method == "Limits";
                d.Dimtol = method == "Symmetrical" || method == "Deviation";
            };
            return method != null
                ? null
                : CadTexts.Format("cmd.properties.tolerance-display-is-one-of", string.Join(", ", ToleranceChoices));
        }

        private static DimensionRow Places(
            string group,
            string label,
            Func<DxfDimension, int> get,
            Action<DxfDimension, int> set
        ) =>
            new DimensionRow(
                group,
                label,
                (d, a) => PrecisionText(get(d)),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    string error = ParsePlaces(t, label, out int places);
                    w = d => set(d, places);
                    return error;
                },
                PrecisionChoices()
            );

        /// <summary>A number of a variable, refused where DIMOVERRIDE refuses it.</summary>
        private static DimensionRow Number(
            string group,
            string label,
            string variable,
            Func<DxfDimension, double> get,
            Action<DxfDimension, double> set
        ) =>
            new DimensionRow(
                group,
                label,
                (d, a) => Factor(get(d)),
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    string error = Real(t, false, false, set, out w, label);

                    if (error != null)
                    {
                        return error;
                    }

                    CadPropertyEditor.Number(t, out double value);
                    return CadCommands.DimRealRefusal(variable, value);
                }
            );

        private static DimensionRow Zeros(
            string group,
            string label,
            Func<DxfDimension, bool> get,
            Action<DxfDimension, bool> set
        ) => Switch(group, label, get, set, true);

        /// <summary>
        /// A prefix or suffix of the alternate units, written into DIMAPOST about its [] as AutoCAD 2021 writes them: "mm[]",
        /// "a[]in", and a suffix alone as it is, "in"; the [] stays once it is there, "[]in" and "[]" for an emptied prefix.
        /// </summary>
        private static DimensionRow Affix(string group, string label, bool prefix) =>
            new DimensionRow(
                group,
                label,
                (d, a) => prefix ? d.AlternatePrefix : d.AlternateSuffix,
                (DxfDatabase db, string t, out Action<DxfDimension> w) =>
                {
                    w = d =>
                    {
                        string before = prefix ? t : d.AlternatePrefix;
                        string after = prefix ? d.AlternateSuffix : t;
                        bool marked = prefix || before.Length > 0 || d.Dimapost?.Contains("[]") == true;
                        d.Dimapost = marked ? before + "[]" + after : after;
                    };
                    return t.IndexOf('\n') >= 0 || t.IndexOf('\r') >= 0 ? Word.APrefixOrSuffixIsOn : null;
                }
            );
    }
}
