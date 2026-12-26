using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The rows of Properties on a dimension, as AutoCAD 2021 has them: which kind has which, what each writes as an override,
    /// when it is read only, and the overrides a new dimension style takes away (probed in its console, package dr2).
    /// </summary>
    public class PropertiesDimensionRowsTests
    {
        private static CadDocument Drawing()
        {
            CadDocument document = Blank();
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "D2" });
            return document;
        }

        private static DxfDimension Made(CadDocument document, string kind)
        {
            switch (kind)
            {
                case "linear":
                    Run(Session(document), "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));
                    break;
                case "aligned":
                    Run(Session(document), "DIMALIGNED", P(0, 0), P(40, 30), P(10, 30));
                    break;
                case "radius":
                case "diameter":
                case "jogged":
                case "arc":
                {
                    if (kind == "arc")
                    {
                        Run(Session(document), "ARC", "C", P(0, 0), P(30, 0), P(0, 30));
                    }
                    else
                    {
                        Run(Session(document), "CIRCLE", P(0, 0), "20");
                    }

                    string curve = All<DxfEntity>(document.ModelSpace).Single().Handle;

                    if (kind == "arc")
                    {
                        Run(Session(document), "DIMARC", new[] { curve }, P(30, 30));
                    }
                    else if (kind == "jogged")
                    {
                        Run(Session(document), "DIMJOGGED", new[] { curve }, P(-30, 0), P(30, 15), P(20, 10));
                    }
                    else
                    {
                        Run(
                            Session(document),
                            kind == "radius" ? "DIMRADIUS" : "DIMDIAMETER",
                            new[] { curve },
                            P(40, 15)
                        );
                    }

                    break;
                }

                case "ordinate":
                    Run(Session(document), "DIMORDINATE", P(30, 20), P(30, 40));
                    break;
                case "angular":
                    Run(Session(document), "DIMANGULAR", Enter, P(0, 0), P(40, 0), P(30, 30), P(35, 10));
                    break;
            }

            return Assert.Single(All<DxfDimension>(document.ModelSpace));
        }

        private static DxfDimension Set(CadDocument document, DxfDimension dimension, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { dimension.Handle }, label, value);
            Assert.True(result.Succeeded, label + " = " + value + ": " + result.Message);
            return Entity<DxfDimension>(document, dimension.Handle);
        }

        private static void Refused(CadDocument document, DxfDimension dimension, string label, string value) =>
            Assert.False(
                CadPropertyEditor.Set(document, new[] { dimension.Handle }, label, value).Succeeded,
                label + " = " + value + " was taken."
            );

        private static CadPropertyRow Row(CadDocument document, DxfDimension dimension, string label) =>
            CadProperties
                .Describe(document, null, new[] { dimension.Handle })
                .Groups.SelectMany(g => g.Rows)
                .SingleOrDefault(r => r.Label == label);

        private static string[] Labels(CadDocument document, DxfDimension dimension, string group) =>
            CadProperties
                .Describe(document, null, new[] { dimension.Handle })
                .Groups.Where(g => g.Title == group)
                .SelectMany(g => g.Rows)
                .Select(r => r.Label)
                .ToArray();

        /// <summary>The overrides of a dimension by their group: the list DSTYLE of its data of ACAD.</summary>
        private static Dictionary<int, string> Overrides(DxfDimension dimension)
        {
            var overrides = new Dictionary<int, string>();
            List<DxfTypedValue> data = dimension.GetXDataForApplication("ACAD")?.ToList();

            if (data == null)
            {
                return overrides;
            }

            int i = data.FindIndex(g => g.TypeCode == 1002 && g.Value.Trim() == "{") + 1;

            for (; i > 0 && i + 1 < data.Count && data[i].TypeCode == 1070; i += 2)
            {
                overrides[int.Parse(data[i].Value, CultureInfo.InvariantCulture)] = data[i + 1].Value.Trim();
            }

            return overrides;
        }

        private static double Real(DxfDimension dimension, int code) =>
            double.Parse(Overrides(dimension)[code], CultureInfo.InvariantCulture);

        private static string Words(DxfDimension dimension) =>
            string.Join("|", dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfMText>().Select(t => t.Contents));

        private static readonly string[] Alternate =
        {
            "Alt enabled",
            "Alt format",
            "Alt precision",
            "Alt round",
            "Alt scale factor",
            "Alt suppress leading zeros",
            "Alt suppress trailing zeros",
            "Alt suppress zero feet",
            "Alt suppress zero inches",
            "Alt prefix",
            "Alt suffix",
        };

        private static readonly string[] Tolerances =
        {
            "Tolerance display",
            "Tolerance alignment",
            "Tolerance precision",
            "Tolerance limit upper",
            "Tolerance limit lower",
            "Tolerance pos vert",
            "Tolerance text height",
            "Tolerance suppress leading zeros",
            "Tolerance suppress trailing zeros",
            "Tolerance suppress zero feet",
            "Tolerance suppress zero inches",
        };

        private static readonly string[] AlternateTolerances =
        {
            "Alt Tolerance precision",
            "Alt tolerance suppress leading zeros",
            "Alt tolerance suppress trailing zeros",
            "Alt tolerance suppress zero feet",
            "Alt tolerance suppress zero inches",
        };

        [Theory]
        [InlineData("linear", false, false, false)]
        [InlineData("aligned", false, false, false)]
        [InlineData("arc", false, false, false)]
        [InlineData("ordinate", false, false, false)]
        [InlineData("radius", true, true, true)]
        [InlineData("jogged", true, true, true)]
        [InlineData("diameter", true, false, true)]
        public void ALengthDimension_HasTheUnitsAlternateAndToleranceRows(
            string kind,
            bool mark,
            bool dimLine,
            bool extLine
        )
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, kind);

            // AutoCAD 2021 gives the sub-unit scales of the distances and arc lengths, not of the radial ones.
            bool subUnits = kind == "linear" || kind == "aligned" || kind == "arc" || kind == "ordinate";
            Assert.Equal(
                subUnits ? Alternate.Append("Alt sub-units scale") : Alternate,
                Labels(document, dimension, "Alternate Units")
            );
            Assert.Equal(Tolerances.Concat(AlternateTolerances), Labels(document, dimension, "Tolerances"));
            string[] units = Labels(document, dimension, "Primary Units");
            Assert.Contains("Dim units", units);
            Assert.Contains("Suppress zero feet", units);
            Assert.Contains("Suppress zero inches", units);
            Assert.DoesNotContain("Angle format", units);
            Assert.Equal(mark, Row(document, dimension, "Center mark") != null);
            Assert.Equal(mark, Row(document, dimension, "Center mark size") != null);
            Assert.Equal(dimLine, Row(document, dimension, "Dim line") != null);
            Assert.Equal(extLine, Row(document, dimension, "Show Ext line") != null);
        }

        [Fact]
        public void AnAngularDimension_HasAngleFormatForDimUnits_AndNoAlternateUnits()
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, "angular");

            string[] units = Labels(document, dimension, "Primary Units");
            Assert.Contains("Angle format", units);
            Assert.Contains("Precision", units);
            Assert.DoesNotContain("Dim units", units);
            Assert.DoesNotContain("Suppress zero feet", units);
            Assert.Empty(Labels(document, dimension, "Alternate Units"));
            Assert.Equal(Tolerances, Labels(document, dimension, "Tolerances"));
            Assert.Null(Row(document, dimension, "Center mark"));
            Refused(document, dimension, "Dim units", "Engineering");
            Refused(document, dimension, "Alt enabled", "Yes");

            Assert.Equal("Decimal degrees", Row(document, dimension, "Angle format").Value);
            dimension = Set(document, dimension, "Angle format", "Degrees minutes seconds");

            Assert.Equal("1", Overrides(dimension)[275]);
            Assert.False(Overrides(dimension).ContainsKey(277));
            Assert.Equal(1, dimension.Dimaunit);
            Assert.Contains("°", Words(dimension));
        }

        [Theory]
        [InlineData("linear", "Alt format", "Engineering", 273, "3")]
        [InlineData("linear", "Alt format", "Architectural (Stacked)", 273, "4")]
        [InlineData("linear", "Alt format", "Windows desktop", 273, "8")]
        [InlineData("radius", "Alt precision", "0.0000", 171, "4")]
        [InlineData("linear", "Alt round", "0.5", 148, "0.5")]
        [InlineData("linear", "Alt scale factor", "0.5", 143, "0.5")]
        [InlineData("linear", "Alt suppress leading zeros", "Yes", 285, "4")]
        [InlineData("linear", "Alt suppress trailing zeros", "Yes", 285, "8")]
        [InlineData("linear", "Alt suppress zero feet", "No", 285, "2")]
        [InlineData("linear", "Alt suppress zero inches", "No", 285, "3")]
        [InlineData("linear", "Alt prefix", "mm", 4, "mm[]")]
        [InlineData("linear", "Alt suffix", " in", 4, " in")]
        public void AnAlternateRow_IsWrittenAsItsOverride(
            string kind,
            string label,
            string value,
            int code,
            string written
        )
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, kind);
            Assert.True(Row(document, dimension, label).IsReadOnly);
            Refused(document, dimension, label, value);
            dimension = Set(document, dimension, "Alt enabled", "On");
            Assert.Equal("1", Overrides(dimension)[170]);
            Assert.False(Row(document, dimension, label).IsReadOnly);

            dimension = Set(document, dimension, label, value);

            if (code == 4)
            {
                Assert.Equal(written, dimension.GetDimstyleData().Dimapost);
            }
            else if (code == 143 || code == 148)
            {
                Assert.Equal(double.Parse(written, CultureInfo.InvariantCulture), Real(dimension, code), 12);
            }
            else
            {
                Assert.Equal(written, Overrides(dimension)[code]);
            }

            Assert.Equal(value, Row(document, dimension, label).Value.Replace("0.5000", "0.5"));
            Assert.Contains("[", Words(dimension));
        }

        [Fact]
        public void APrimaryZeroFeetOrInches_WritesDimzin()
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, "linear");

            // The style leaves trailing zeros out (bit 8), which stays; the low bits are those of the feet and inches.
            int zeros = dimension.Dimzin & ~3;

            Assert.Equal("Yes", Row(document, dimension, "Suppress zero feet").Value);
            dimension = Set(document, dimension, "Suppress zero feet", "No");
            Assert.Equal(zeros + 2, dimension.Dimzin);
            dimension = Set(document, dimension, "Suppress zero feet", "Yes");
            dimension = Set(document, dimension, "Suppress zero inches", "No");
            Assert.Equal(zeros + 3, dimension.Dimzin);
        }

        [Theory]
        // Display: DIMTOL (71), DIMLIM (72), the sign of DIMGAP (147), DIMTM less DIMTP.
        [InlineData("Symmetrical", "1", "0", 1)]
        [InlineData("Deviation", "1", "0", 1)]
        [InlineData("Limits", "0", "1", 1)]
        [InlineData("Basic", "0", "0", -1)]
        public void ToleranceDisplay_WritesTheVariablesOfTheMethod(string method, string tol, string lim, int sign)
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, "linear");
            double gap = dimension.Dimgap;

            dimension = Set(document, dimension, "Tolerance display", method);

            Assert.Equal(method, Row(document, dimension, "Tolerance display").Value);
            Assert.Equal(tol, Overrides(dimension)[71]);
            Assert.Equal(lim, Overrides(dimension)[72]);
            Assert.Equal(sign * gap, Real(dimension, 147), 12);
            Assert.Equal(method == "Deviation" ? 1E-9 : 0.0, dimension.Dimtm, 15);

            dimension = Set(document, dimension, "Tolerance display", "None");

            Assert.Equal("None", Row(document, dimension, "Tolerance display").Value);
            Assert.False(dimension.Dimtol);
            Assert.False(dimension.Dimlim);
            Assert.Equal(gap, dimension.Dimgap, 12);
        }

        [Fact]
        public void ADeviationOfEqualLimits_IsHeldApartByAPartInABillion_AndSymmetricalMakesThemOne()
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Set(document, Made(document, "linear"), "Tolerance display", "Symmetrical");
            dimension = Set(document, dimension, "Tolerance limit upper", "0.3");
            Assert.Equal(0.3, Real(dimension, 47), 12);
            Assert.Equal(0.3, Real(dimension, 48), 12);

            dimension = Set(document, dimension, "Tolerance display", "Deviation");

            Assert.Equal(0.3000000003, dimension.Dimtm, 14);
            Assert.Equal("Deviation", Row(document, dimension, "Tolerance display").Value);
            dimension = Set(document, dimension, "Tolerance limit lower", "-0.1");
            Assert.Equal(-0.1, Real(dimension, 48), 12);
            Assert.Equal(0.3, dimension.Dimtp, 12);
            dimension = Set(document, dimension, "Tolerance display", "Symmetrical");
            Assert.Equal(0.3, dimension.Dimtm, 15);
        }

        [Theory]
        [InlineData("linear", "Tolerance precision", "0.000", 272, "3")]
        [InlineData("angular", "Tolerance precision", "0", 272, "0")]
        [InlineData("linear", "Tolerance pos vert", "Top", 283, "2")]
        [InlineData("linear", "Tolerance text height", "0.5", 146, "0.5")]
        [InlineData("linear", "Tolerance suppress leading zeros", "Yes", 284, "12")]
        [InlineData("angular", "Tolerance suppress trailing zeros", "No", 284, "0")]
        public void AToleranceRow_IsWrittenAsItsOverride(
            string kind,
            string label,
            string value,
            int code,
            string written
        )
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Set(document, Made(document, kind), "Tolerance display", "Deviation");

            dimension = Set(document, dimension, label, value);

            Assert.Equal(written, Overrides(dimension)[code].Replace(".0", string.Empty));
        }

        [Fact]
        public void TheRows_AreReadOnlyWhereAutoCadHasThemSo()
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, "linear");

            void Writable(params string[] labels)
            {
                string[] every = Tolerances.Concat(AlternateTolerances).ToArray();
                // Tolerance alignment is written whatever the method, as AutoCAD 2021 takes it.
                string[] writable = labels.Append("Tolerance alignment").ToArray();
                Assert.Equal(every.Where(writable.Contains), every.Where(l => !Row(document, dimension, l).IsReadOnly));
            }

            Writable("Tolerance display", "Tolerance pos vert");
            Refused(document, dimension, "Tolerance limit upper", "1");

            string[] symmetrical =
            {
                "Tolerance display",
                "Tolerance precision",
                "Tolerance limit upper",
                "Tolerance pos vert",
                "Tolerance text height",
                "Tolerance suppress leading zeros",
                "Tolerance suppress trailing zeros",
            };
            dimension = Set(document, dimension, "Tolerance display", "Symmetrical");
            Writable(symmetrical);
            Refused(document, dimension, "Tolerance limit lower", "1");

            dimension = Set(document, dimension, "Tolerance display", "Limits");
            Writable(symmetrical.Append("Tolerance limit lower").ToArray());

            dimension = Set(document, dimension, "Dim units", "Architectural");
            Writable(
                "Tolerance display",
                "Tolerance precision",
                "Tolerance limit upper",
                "Tolerance limit lower",
                "Tolerance pos vert",
                "Tolerance text height",
                "Tolerance suppress zero feet",
                "Tolerance suppress zero inches"
            );

            dimension = Set(document, dimension, "Dim units", "Decimal");
            dimension = Set(document, dimension, "Alt enabled", "On");
            Writable(
                symmetrical
                    .Concat(
                        new[]
                        {
                            "Tolerance limit lower",
                            "Alt Tolerance precision",
                            "Alt tolerance suppress leading zeros",
                            "Alt tolerance suppress trailing zeros",
                        }
                    )
                    .ToArray()
            );
            Assert.Equal("4", Overrides(Set(document, dimension, "Alt Tolerance precision", "0.0000"))[274]);
            Assert.Equal("4", Overrides(Set(document, dimension, "Alt tolerance suppress leading zeros", "Yes"))[286]);

            dimension = Set(document, dimension, "Alt format", "Architectural");
            Assert.True(Row(document, dimension, "Alt tolerance suppress leading zeros").IsReadOnly);
            Assert.False(Row(document, dimension, "Alt tolerance suppress zero feet").IsReadOnly);
        }

        [Theory]
        [InlineData("Tolerance precision", "9")]
        [InlineData("Tolerance text height", "0")]
        [InlineData("Tolerance pos vert", "Above")]
        [InlineData("Alt format", "Binary")]
        [InlineData("Alt precision", "-1")]
        [InlineData("Alt scale factor", "0")]
        [InlineData("Alt round", "-1")]
        public void AValueOutOfBounds_IsRefused(string label, string value)
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Set(document, Made(document, "linear"), "Tolerance display", "Symmetrical");
            dimension = Set(document, dimension, "Alt enabled", "On");

            Refused(document, dimension, label, value);
        }

        [Theory]
        [InlineData("radius")]
        [InlineData("diameter")]
        [InlineData("jogged")]
        public void TheCentreMark_IsDimcenBySignAndSize(string kind)
        {
            CadDocument document = Drawing();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimcen = 2.5;
            StandardCurrent(document.Database);
            DxfDimension dimension = Made(document, kind);
            Assert.Equal("Mark", Row(document, dimension, "Center mark").Value);

            dimension = Set(document, dimension, "Center mark size", "3");
            Assert.Equal(3.0, Real(dimension, 141), 12);
            dimension = Set(document, dimension, "Center mark", "Line");
            Assert.Equal(-3.0, Real(dimension, 141), 12);
            dimension = Set(document, dimension, "Center mark size", "4");
            Assert.Equal(-4.0, Real(dimension, 141), 12);
            Refused(document, dimension, "Center mark size", "0");
            dimension = Set(document, dimension, "Center mark", "None");
            Assert.Equal(0.0, Real(dimension, 141), 12);
            Assert.True(Row(document, dimension, "Center mark size").IsReadOnly);
            Refused(document, dimension, "Center mark size", "3");
            dimension = Set(document, dimension, "Center mark", "Mark");
            Assert.Equal(0.09, Real(dimension, 141), 12);
        }

        [Fact]
        public void DimLineAndShowExtLine_OfARadius_WriteTheSuppressions()
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, "radius");
            Assert.Equal("On", Row(document, dimension, "Dim line").Value);
            Assert.Equal("On", Row(document, dimension, "Show Ext line").Value);

            dimension = Set(document, dimension, "Dim line", "Off");

            Assert.Equal("1", Overrides(dimension)[281]);
            Assert.Equal("1", Overrides(dimension)[282]);
            dimension = Set(document, dimension, "Show Ext line", "Off");
            Assert.Equal("1", Overrides(dimension)[75]);
        }

        [Theory]
        [InlineData("radius", 25.0)]
        [InlineData("radius", 60.0)]
        [InlineData("diameter", 25.0)]
        [InlineData("diameter", 60.0)]
        [InlineData("jogged", 0.0)]
        public void DimLineOff_DrawsNeitherLineNorArrowhead(string kind, double at)
        {
            CadDocument document = Drawing();
            DxfDimension dimension;

            if (kind != "jogged")
            {
                // A circle of 40 and the words inside it (25 out from its centre) or outside (60).
                Run(Session(document), "CIRCLE", P(0, 0), "40");
                string circle = All<DxfCircle>(document.ModelSpace).Single().Handle;
                Run(Session(document), kind == "radius" ? "DIMRADIUS" : "DIMDIAMETER", new[] { circle }, P(at, 0));
                dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            }
            else
            {
                dimension = Made(document, kind);
            }

            // Without its centre mark, every line left would be part of the dimension line.
            dimension = Set(document, dimension, "Center mark", "None");
            Assert.NotEmpty(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfLine>());

            Assert.NotEmpty(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfSolid>());

            if (kind == "diameter")
            {
                dimension = Set(document, dimension, "Dim line 1", "Off");
                dimension = Set(document, dimension, "Dim line 2", "Off");
            }
            else
            {
                dimension = Set(document, dimension, "Dim line", "Off");
            }

            Assert.Empty(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfSolid>());
            Assert.Empty(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfLine>());
            Assert.Single(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfMText>());
        }

        [Theory]
        [InlineData("DIMRADIUS", 35.0, 18.0, "Closed filled")]
        [InlineData("DIMRADIUS", 8.0, 6.0, "Closed filled")]
        [InlineData("DIMDIAMETER", 35.0, 18.0, "Closed filled")]
        [InlineData("DIMDIAMETER", 8.0, 6.0, "Closed filled")]
        [InlineData("DIMRADIUS", 35.0, 18.0, "None")]
        [InlineData("DIMRADIUS", 8.0, 6.0, "None")]
        [InlineData("DIMDIAMETER", 35.0, 18.0, "Oblique")]
        public void DimLineOffAndOnAgain_LeavesTheWordsWhereTheyStood(string command, double x, double y, string arrow)
        {
            // The words after an edit of a harmless row, or after another Dim style, with the dimension line never touched
            // and with it Off before and On after: the same places, and at the end the same lines.
            foreach (bool anotherStyle in new[] { false, true })
            {
                List<string> shown = WordsThroughEdits(command, x, y, arrow, anotherStyle, off: false);
                List<string> suppressed = WordsThroughEdits(command, x, y, arrow, anotherStyle, off: true);

                Assert.Equal(shown, suppressed);
            }
        }

        private static List<string> WordsThroughEdits(
            string command,
            double x,
            double y,
            string arrow,
            bool anotherStyle,
            bool off
        )
        {
            // Level words outside stand beside a landing.
            CadDocument document = Drawing();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            DxfDimStyleTableRecord other = document.Database.DimStyleTable["D2"];

            foreach (DxfDimStyleTableRecord level in new[] { style, other })
            {
                level.Dimtxt = 2.5;
                level.Dimasz = 2.5;
                level.Dimgap = 0.625;
                level.Dimtih = true;
                level.Dimtoh = true;
            }

            StandardCurrent(document.Database);
            Run(Session(document), "CIRCLE", P(0, 0), "20");
            string circle = All<DxfCircle>(document.ModelSpace).Single().Handle;
            Run(Session(document), command, new[] { circle }, P(x, y));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            dimension = Set(document, dimension, "Arrow 1", arrow);
            dimension = Set(document, dimension, "Arrow 2", arrow);
            // Drawn again once by an edit, which may not place the words as the command did.
            dimension = Set(document, dimension, "Dim line color", "2");
            var words = new List<string> { WordsAt(dimension) };
            string[] rows = command == "DIMRADIUS" ? new[] { "Dim line" } : new[] { "Dim line 1", "Dim line 2" };

            foreach (string row in off ? rows : new string[0])
            {
                dimension = Set(document, dimension, row, "Off");
            }

            words.Add(off ? WordsAt(dimension) : words[0]);
            dimension = anotherStyle
                ? Set(document, dimension, "Dim style", "D2")
                : Set(document, dimension, "Dim line color", "1");
            words.Add(WordsAt(dimension));

            foreach (string row in off ? rows : new string[0])
            {
                dimension = Set(document, dimension, row, "On");
            }

            words.Add(Picture(dimension));
            return words;
        }

        private static string WordsAt(DxfDimension dimension)
        {
            DxfMText words = Assert.Single(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfMText>());
            return words.Location.X.ToString("F6", CultureInfo.InvariantCulture)
                + ","
                + words.Location.Y.ToString("F6", CultureInfo.InvariantCulture);
        }

        /// <summary>The words' place, then each line's ends.</summary>
        private static string Picture(DxfDimension dimension) =>
            WordsAt(dimension)
            + ";"
            + string.Join(
                ";",
                dimension
                    .DimBlock.Where(e => !e.IsErased)
                    .OfType<DxfLine>()
                    .Select(l =>
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{0:F6},{1:F6} {2:F6},{3:F6}",
                            l.StartPoint.X,
                            l.StartPoint.Y,
                            l.EndPoint.X,
                            l.EndPoint.Y
                        )
                    )
                    .OrderBy(s => s, System.StringComparer.Ordinal)
            );

        [Theory]
        [InlineData("linear")]
        [InlineData("radius")]
        [InlineData("diameter")]
        [InlineData("angular")]
        [InlineData("ordinate")]
        public void AnotherDimStyle_TakesAwayTheOverrides_AndKeepsTheWords(string kind)
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Made(document, kind);
            dimension = Set(document, dimension, "Arrow size", "5");
            dimension = Set(document, dimension, "Dim line color", "1");
            dimension = Set(document, dimension, "Dim scale overall", "2");
            dimension = Set(document, dimension, "Text override", "A<>");

            dimension = Set(document, dimension, "Dim style", "D2");

            Assert.Equal("D2", dimension.DimensionStyleName);
            Assert.Empty(Overrides(dimension));
            Assert.Equal("A<>", dimension.DimensionText);
            Assert.Contains("A", Words(dimension));
            Assert.True(document.Undo());
            Assert.Equal("5", Overrides(Entity<DxfDimension>(document, dimension.Handle))[41].Replace(".0", ""));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheSameDimStyle_TakesTheOverridesAway(bool lowerCase)
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Set(document, Made(document, "linear"), "Arrow size", "5");
            string name = dimension.DimensionStyleName;

            dimension = Set(document, dimension, "Dim style", lowerCase ? name.ToLowerInvariant() : name);

            Assert.Equal(name, dimension.DimensionStyleName);
            Assert.Empty(Overrides(dimension));
        }

        [Fact]
        public void DimLine_ReadsOffOnlyWithBothSuppressed_SoOffTakesAwayTheLineOfAStyleOfOne()
        {
            CadDocument document = Drawing();
            document.Database.DimStyleTable["Standard"].Dimsd1 = true;
            StandardCurrent(document.Database);
            DxfDimension dimension = Made(document, "radius");
            Assert.Equal("On", Row(document, dimension, "Dim line").Value);

            dimension = Set(document, dimension, "Dim line", "Off");

            Assert.True(dimension.Dimsd1 && dimension.Dimsd2);
            Assert.Equal("Off", Row(document, dimension, "Dim line").Value);
            Assert.Empty(dimension.DimBlock.Where(e => !e.IsErased).OfType<DxfSolid>());
        }

        [Fact]
        public void ARefusalByALaterDimension_GivesItsOwnReason_AndWritesNothing()
        {
            CadDocument document = Drawing();
            DxfDimension first = Set(document, Made(document, "linear"), "Alt enabled", "On");
            Run(Session(document), "DIMLINEAR", P(0, 0), P(60, 10), P(30, 40));
            string second = All<DxfDimension>(document.ModelSpace).Single(d => d.Handle != first.Handle).Handle;
            Dictionary<int, string> before = Overrides(first);

            CadEditResult result = CadPropertyEditor.Set(
                document,
                new[] { first.Handle, second },
                "Alt precision",
                "0.0"
            );

            Assert.False(result.Succeeded);
            Assert.Equal("Alt precision is read only as this dimension is set.", result.Message);
            Assert.Equal(before, Overrides(Entity<DxfDimension>(document, first.Handle)));

            // A row the later object has not at all is still said so.
            result = CadPropertyEditor.Set(document, new[] { first.Handle, second }, "Center mark", "None");
            Assert.False(result.Succeeded);
            Run(Session(document), "CIRCLE", P(100, 0), "20");
            string circle = All<DxfCircle>(document.ModelSpace).Single().Handle;
            result = CadPropertyEditor.Set(document, new[] { first.Handle, circle }, "Alt precision", "0.0");
            Assert.Equal("The selected objects do not all have the property Alt precision.", result.Message);
        }

        [Fact]
        public void AnEmptiedPrefix_KeepsItsBrackets()
        {
            CadDocument document = Drawing();
            DxfDimension dimension = Set(document, Made(document, "linear"), "Alt enabled", "On");
            dimension = Set(document, dimension, "Alt prefix", "a");
            dimension = Set(document, dimension, "Alt suffix", "in");

            dimension = Set(document, dimension, "Alt prefix", "");
            Assert.Equal("[]in", dimension.Dimapost);
            dimension = Set(document, dimension, "Alt suffix", "");
            Assert.Equal("[]", dimension.Dimapost);
            dimension = Set(document, dimension, "Alt suffix", "mm");
            Assert.Equal("[]mm", dimension.Dimapost);
        }

        [Fact]
        public void ARowOfAnAnnotativeDimension_IsWrittenForTheWholeOfIt_AndEveryScaleDrawnAgain()
        {
            CadDocument document = Drawing();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 2.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0", CultureInfo.InvariantCulture),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            document.Database.Cannoscale = "1:1";
            DxfDimension dimension = Set(document, Made(document, "linear"), "Annotative", "Yes");
            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:2", Enter);

            dimension = Set(document, Entity<DxfDimension>(document, dimension.Handle), "Tolerance display", "Limits");

            List<DxfBlockTableRecord> pictures = document
                .Database.BlockTable.Where(block => block.Name.StartsWith("*D", System.StringComparison.Ordinal))
                .ToList();
            Assert.Equal(2, pictures.Count);
            Assert.All(pictures, p =>
                Assert.Contains(@"\S", Assert.Single(p.Where(e => !e.IsErased).OfType<DxfMText>()).Contents)
            );
        }
    }
}
