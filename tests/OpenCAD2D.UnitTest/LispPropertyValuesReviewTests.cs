using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The property functions on annotative objects shown at another scale than their default, on objects of a tilted plane,
    /// and the answers of AutoCAD 2021 (accoreconsole) the review measured.
    /// </summary>
    public class LispPropertyValuesReviewTests
    {
        private const string Scales =
            "(progn (command \"-STYLE\" \"A1\" \"txt\" \"A\" \"Y\" \"N\" \"2.5\" \"1\" \"0\" \"N\" \"N\" \"N\") "
            + "(command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"A\" \"X2\" \"1:2\" \"E\") (setvar \"CANNOSCALE\" \"X10\") (princ))";

        private const string Added =
            "(progn (setq e (entlast)) (command \"-OBJECTSCALE\" e \"\" \"A\" \"X2\" \"\") (princ))";

        private const string TextMade = "(command \"-TEXT\" \"0,0\" \"0\" \"Plate\")";
        private const string MTextMade = "(command \"-MTEXT\" \"0,100\" \"100,80\" \"WORLD\" \"\")";
        private const string DimensionMade =
            "(progn (command \"-DIMSTYLE\" \"AN\" \"Y\" \"AD\") (if (> (getvar \"CMDACTIVE\") 0) (command)) "
            + "(command \"DIMLINEAR\" \"800,0\" \"900,0\" \"850,100\"))";

        private static CadDocument Drawn(string make, out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "(progn (command \"LINE\" \"0,0\" \"1,0\" \"\") (princ))", Scales, make, Added);
            return document;
        }

        private static string Value(CadCommandSession session, string expression)
        {
            Run(
                session,
                "(progn (setq r (vl-catch-all-apply (function (lambda () "
                    + expression
                    + ")))) (if (vl-catch-all-error-p r) (vl-catch-all-error-message r) (vl-prin1-to-string r)))"
            );
            string printed = session.History.Last();
            return printed.Length > 1 && printed[0] == '"'
                ? printed.Substring(1, printed.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\")
                : printed;
        }

        private static string Get(CadCommandSession session, string name) =>
            Value(session, "(getpropertyvalue e \"" + name + "\")");

        private static double Real(CadCommandSession session, string name) =>
            double.Parse(Get(session, name), CultureInfo.InvariantCulture);

        private static void Set(CadCommandSession session, string name, string value) =>
            Run(session, "(progn (setpropertyvalue e \"" + name + "\" " + value + ") (princ))");

        private static void At(CadCommandSession session, string scale) =>
            Run(session, "(progn (setvar \"CANNOSCALE\" \"" + scale + "\") (princ))");

        private static string Listed(CadCommandSession session, int code) =>
            Value(session, "(cdr (assoc " + code + " (entget e)))");

        // Before the review the property functions took a dimension by the rule of the other objects: what AutoCAD keeps for
        // one scale alone was written into the record, and read from the record.
        [Fact]
        public void ADimensionsWords_AreReadAndTurnedAtTheCurrentScaleAlone()
        {
            Drawn(DimensionMade, out CadCommandSession session);
            string tenth = Listed(session, 11);
            At(session, "X2");

            Set(session, "TextPosition", "'(850.0 130.0 0.0)");

            Assert.Equal("(850.0 130.0 0.0)", Listed(session, 11));
            Assert.Equal("(850.0 130.0 0.0)", Get(session, "TextPosition"));
            Set(session, "TextRotation", "0.5");
            Assert.Equal(0.5, Real(session, "TextRotation"), 9);
            At(session, "X10");
            Assert.Equal(tenth, Listed(session, 11));
            Assert.Equal(tenth, Get(session, "TextPosition"));
            Assert.Equal(0.0, Real(session, "TextRotation"), 9);
        }

        // A turn set at 1:2 came out as the height of the words, and was the turn of every scale.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ATurnOfAnAnnotativeText_IsTheCurrentScalesAlone(bool withOneToOne)
        {
            Drawn(TextMade, out CadCommandSession session);

            if (withOneToOne)
            {
                Run(session, "(progn (command \"-OBJECTSCALE\" e \"\" \"A\" \"1:1\" \"\") (princ))");
            }

            At(session, "X2");

            Set(session, "Rotation", "0.5");
            Set(session, "Position", "'(7.0 7.0 0.0)");

            Assert.Equal("5.0", Listed(session, 40));
            Assert.Equal(0.5, Real(session, "Rotation"), 9);
            Assert.Equal("(7.0 7.0 0.0)", Get(session, "Position"));
            At(session, "X10");
            Assert.Equal("25.0", Listed(session, 40));
            Assert.Equal(0.0, Real(session, "Rotation"), 9);
            Assert.Equal("(0.0 0.0 0.0)", Get(session, "Position"));
        }

        [Fact]
        public void AHeightOfAnAnnotativeText_CountsAtEveryScale()
        {
            CadDocument document = Drawn(TextMade, out CadCommandSession session);
            At(session, "X2");
            Set(session, "Rotation", "0.5");

            Set(session, "ModelTextHeight", "7.0");

            Assert.Equal(7.0, Real(session, "ModelTextHeight"), 9);
            Assert.Equal("7.0", Listed(session, 40));
            At(session, "X10");
            Assert.Equal("35.0", Listed(session, 40));
            AssertReopens(document);
        }

        [Fact]
        public void APlaceOfAnAnnotativeMText_LeavesItsHeightAndWidth()
        {
            Drawn(MTextMade, out CadCommandSession session);
            At(session, "X2");

            Set(session, "Location", "'(7.0 107.0 0.0)");
            Set(session, "Rotation", "0.5");

            Assert.Equal("5.0", Listed(session, 40));
            Assert.Equal("20.0", Listed(session, 41));
            Assert.Equal("(7.0 107.0 0.0)", Get(session, "Location"));
            At(session, "X10");
            Assert.Equal("(0.0 100.0 0.0)", Get(session, "Location"));
            Assert.Equal("25.0", Listed(session, 40));
            Assert.Equal(0.0, Real(session, "Rotation"), 9);
        }

        private static CadCommandSession Made(string make)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(progn " + make + " (setq e (entlast)) (princ))");
            return session;
        }

        private const string Line = "(command \"LINE\" \"0,0\" \"1,0\" \"\") ";

        // entmake takes group 10 in the object's plane; AutoCAD gives the position in the world.
        [Theory]
        [InlineData("(entmake '((0 . \"TEXT\") (10 100.0 80.0 5.0) (40 . 2.5) (1 . \"Hello\") (210 0.0 0.0 -1.0)))")]
        [InlineData(
            Line
                + "(command \"-BLOCK\" \"BB\" \"0,0\" (entlast) \"\") "
                + "(entmake '((0 . \"INSERT\") (2 . \"BB\") (10 100.0 80.0 5.0) (210 0.0 0.0 -1.0)))"
        )]
        public void APositionInATiltedPlane_IsGivenAndTakenInTheWorld(string make)
        {
            CadCommandSession session = Made(make);

            Assert.Equal("(-100.0 80.0 -5.0)", Get(session, "Position"));
            Set(session, "Position", "'(10.0 20.0 5.0)");

            Assert.Equal("(-10.0 20.0 -5.0)", Listed(session, 10));
            Assert.Equal("(10.0 20.0 5.0)", Get(session, "Position"));
        }

        [Theory]
        [InlineData("(entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"A\")))", "Rotation", 7.0, 0.716815)]
        [InlineData("(entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"A\")))", "Rotation", -1.0, 5.283185)]
        [InlineData("(entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"A\")))", "Oblique", -0.5, 5.783185)]
        [InlineData(
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"A\")))",
            "Rotation",
            -1.0,
            5.283185
        )]
        [InlineData(
            Line
                + "(command \"-BLOCK\" \"BB\" \"0,0\" (entlast) \"\") (entmake '((0 . \"INSERT\") (2 . \"BB\") (10 0.0 0.0 0.0)))",
            "Rotation",
            7.0,
            0.716815
        )]
        public void ATurnIsKeptWithinAWholeOne(string make, string name, double given, double kept)
        {
            CadCommandSession session = Made(make);

            Set(session, name, given.ToString("0.0", CultureInfo.InvariantCulture));

            Assert.Equal(kept, Real(session, name), 4);
        }

        private const string Paragraph =
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 0.0 0.0) (40 . 2.5) (41 . 80.0) (1 . \"A\")))";

        [Fact]
        public void ANegativeWidthOfAnMText_IsNone()
        {
            CadCommandSession session = Made(Paragraph);

            Assert.Equal("nil", Value(session, "(setpropertyvalue e \"Width\" -5.0)"));
            Assert.Equal("0.0", Get(session, "Width"));
            Assert.Equal("1", Value(session, "(ispropertyreadonly e \"ModelTextHeight\")"));
        }

        private const string Failed = "ADS request error";

        [Fact]
        public void APolyline_GivesNoWidthWhereItsWidthsVary_AndItsVerticesInItsPlane()
        {
            CadCommandSession session = Made(
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (38 . 4.0) "
                    + "(10 0.0 0.0) (40 . 1.0) (41 . 2.0) (10 10.0 5.0)))"
            );

            Assert.Equal(Failed, Get(session, "ConstantWidth"));
            Assert.Equal("(10.0 5.0 0.0)", Value(session, "(getpropertyvalue e \"Vertices\" 1 \"Position\")"));
        }

        [Fact]
        public void ASpline_GivesNoAreaWhereItIsOpen_AndNoFitDataItHasNot()
        {
            CadCommandSession session = Made(
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4) "
                    + "(40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) "
                    + "(10 0.0 0.0 0.0) (10 3.0 9.0 0.0) (10 6.0 9.0 0.0) (10 9.0 0.0 0.0)))"
            );

            Assert.Equal(Failed, Get(session, "Area"));
            Assert.Equal(Failed, Get(session, "NumFitPoints"));
            Assert.Equal(Failed, Get(session, "FitTolerance"));
        }

        private const string Aligned = "(command \"DIMALIGNED\" \"0,20\" \"10,30\" \"0,35\")";

        [Fact]
        public void AnAlignedDimension_HasItsPoints_AndItsName()
        {
            CadCommandSession session = Made(Aligned);

            Assert.Equal("(0.0 20.0 0.0)", Get(session, "XLine1Point"));
            Assert.Equal("(10.0 30.0 0.0)", Get(session, "XLine2Point"));
            Set(session, "XLine2Point", "'(12.0 30.0 0.0)");
            Assert.Equal("(12.0 30.0 0.0)", Get(session, "XLine2Point"));
        }

        [Theory]
        [InlineData("Dimtxt", "-1.0")]
        [InlineData("Dimtxt", "0.0")]
        [InlineData("Dimasz", "-1.0")]
        [InlineData("Dimscale", "-1.0")]
        public void ADimensionVariableOutOfRange_IsRefused(string name, string value)
        {
            CadCommandSession session = Made(Aligned);
            string before = Get(session, name);

            Assert.Equal(Failed, Value(session, "(setpropertyvalue e \"" + name + "\" " + value + ")"));
            Assert.Equal(before, Get(session, name));
        }

        [Fact]
        public void ARadialDimensionAndATable_AreNamedAsAutoCadNamesThem_AndAnAngleIsNotMeasured()
        {
            CadCommandSession session = Made(
                "(command \"CIRCLE\" \"300,300\" \"10\") (command \"DIMRADIUS\" (list (entlast) '(310.0 300.0 0.0)) \"320,310\")"
            );
            Assert.Equal("Radial Dimension", Get(session, "LocalizedName").Trim('"'));

            Run(
                session,
                "(progn (command \"DIMANGULAR\" \"\" \"0,0\" \"10,0\" \"0,10\" \"5,5\") (setq e (entlast)) (princ))"
            );
            Assert.Equal("3 Point Angular Dimension", Get(session, "LocalizedName").Trim('"'));
            Assert.Equal(Failed, Get(session, "Measurement"));

            Run(session, "(progn (command \"-TABLE\" \"3\" \"2\" \"0,-300\") (setq e (entlast)) (princ))");
            Assert.Equal("Table", Get(session, "LocalizedName").Trim('"'));
            Assert.Equal("nil", Value(session, "(getpropertyvalue e \"Rows\" 9 \"Height\")"));
        }

        [Theory]
        [InlineData("(1 . \"Hello\")", "1", "")]
        [InlineData("(1 . \"\")", "1", "10.0")]
        public void AnMTextMadeWithNoAttachment_ListsTopLeft_AndAnEmptyOneItsHeight(
            string words,
            string attachment,
            string actualHeight
        )
        {
            CadCommandSession session = Made(
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 50.0 0.0) (40 . 10.0) "
                    + words
                    + "))"
            );

            Assert.Equal(attachment, Listed(session, 71));

            if (actualHeight.Length > 0)
            {
                Assert.Equal(actualHeight, Listed(session, 43));
            }
        }

        [Fact]
        public void Ortho_TakesOneAndNought_AndElevRunsInsideACommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "ORTHO", "1");
            Assert.True(document.Database.Orthomode);
            Run(session, "ORTHO", "0");
            Assert.False(document.Database.Orthomode);
            Run(session, "LINE", "'ELEV", "3", "0", "0,0", "10,0", Enter);
            Assert.Equal(3.0, document.Database.Elevation);
        }

        // A list given back unchanged writes nothing: the numbers of a list are off those of the record in their last digits,
        // which was taken for a change, and a justified text written backwards and upside down was then placed anew.
        [Theory]
        [InlineData(
            "(progn (entmake '((0 . \"TEXT\") (10 3000.0 9000.0 0.0) (11 3050.0 9020.0 0.0) (40 . 17.0) (1 . \"W3398 gj\") "
                + "(50 . 5.2993) (71 . 6) (72 . 0) (73 . 2) (210 0.0 0.0 -1.0))) (command \"CHPROP\" (entlast) \"\" \"A\" \"Y\" \"\"))"
        )]
        [InlineData(
            "(progn (command \"CIRCLE\" \"0,0\" \"45\") (command \"ZOOM\" \"W\" \"-100,-100\" \"100,100\") "
                + "(command \"-HATCH\" \"AN\" \"Y\" \"P\" \"ANSI31\" \"1\" \"69\" \"0,0\" \"\"))"
        )]
        public void Entmod_OfTheListAsItIs_WritesNothing_WhereItsNumbersAreNotWhole(string make)
        {
            CadDocument document = Drawn(make, out CadCommandSession session);

            foreach (string scale in new[] { "X10", "X2" })
            {
                At(session, scale);
                string before = document.Database.ToText();

                Run(session, "(progn (entmod (entget e)) (princ))");

                AssertSameText(before, document.Database.ToText());
            }
        }

        // Line by line, a number the same where only its last digits are written otherwise.
        private static void AssertSameText(string expected, string actual)
        {
            string[] was = expected.Split('\n');
            string[] now = actual.Split('\n');
            Assert.Equal(was.Length, now.Length);

            for (int i = 0; i < was.Length; i++)
            {
                if (
                    double.TryParse(was[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                    && double.TryParse(now[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double b)
                )
                {
                    Assert.Equal(a, b, 9);
                }
                else
                {
                    Assert.Equal(was[i], now[i]);
                }
            }
        }

        // The hatch of one view (that of its default scale) keeps its lines when another scale's are changed.
        [Fact]
        public void AHatchsViewOfAnotherScale_KeepsItsLines()
        {
            CadDocument document = Drawn(
                "(progn (command \"CIRCLE\" \"300,0\" \"50\") (command \"-HATCH\" \"AN\" \"Y\" \"P\" \"ANSI31\" \"1\" \"0\" \"300,0\" \"\"))",
                out CadCommandSession session
            );
            DxfHatch hatch = All<DxfHatch>(document.ModelSpace).Single();

            string View() =>
                string.Join(
                    " ",
                    CadCommands
                        .ReadAnnotationScaleContexts(hatch, "ACDB_ANNOTATIONSCALE_VIEW_COLLECTION")
                        .Select(c =>
                            CadCommands.ReadContextValues(c.Item, "AcDbHatchObjectContextData", new[] { 53 })[53]
                        )
                );

            string before = View();
            At(session, "X2");

            Run(session, "(progn (setq l (entget e)) (entmod (subst (cons 53 1.0) (assoc 53 l) l)) (princ))");

            Assert.Equal("1.0", Listed(session, 53));
            Assert.Equal(before, View());
        }

        // The second point a justification brings is taken out of the record again at a scale other than the default: its
        // third number (31) stayed alone, a DXF AutoCAD 2021 throws away.
        [Theory]
        [InlineData("(setpropertyvalue e \"Justify\" 1)")]
        [InlineData(
            "(progn (setq l (entget e)) (entmod (subst '(72 . 1) (assoc 72 l) (subst '(11 7.0 7.0 0.0) (assoc 11 l) l))))"
        )]
        public void AJustificationGivenAtTheOtherScale_LeavesNoHalfOfASecondPoint(string given)
        {
            CadDocument document = Drawn(TextMade, out CadCommandSession session);
            At(session, "X2");

            Run(session, "(progn " + given + " (princ))");

            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            int start = System.Array.IndexOf(lines, "TEXT");
            var codes = new System.Collections.Generic.List<string>();

            for (int i = start + 1; i + 1 < lines.Length && lines[i].Trim() != "0"; i += 2)
            {
                codes.Add(lines[i].Trim());
            }

            Assert.Equal(codes.Contains("11"), codes.Contains("31"));
        }

        // AutoCAD 2021 (accoreconsole): a text at (1, 1) given Justify 1, 2 or 4 is held by (1, 1); ours left it held by the
        // origin, and the words went there.
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(7)]
        public void Justify_OfATextLeftOnItsBaseline_HoldsItWhereItStarted(int justify)
        {
            CadCommandSession session = Made(
                "(entmake '((0 . \"TEXT\") (10 100.0 50.0 0.0) (40 . 5.0) (1 . \"Hello\")))"
            );

            Set(session, "Justify", justify.ToString(CultureInfo.InvariantCulture));

            Assert.Equal("(100.0 50.0 0.0)", Get(session, "AlignmentPoint"));
            Set(session, "Justify", "0");
            Assert.Equal("(100.0 50.0 0.0)", Get(session, "Position"));
        }

        [Fact]
        public void Justify_Fit_KeepsTheWordsBetweenWhereTheyStood()
        {
            CadCommandSession session = Made(
                "(entmake '((0 . \"TEXT\") (10 100.0 50.0 0.0) (40 . 5.0) (1 . \"Hello\")))"
            );

            Set(session, "Justify", "5");

            Assert.Equal("(100.0 50.0 0.0)", Get(session, "Position"));
            Assert.Equal(1.0, Real(session, "WidthFactor"), 6);
            Assert.Equal(5.0, Real(session, "Height"), 6);
        }

        [Fact]
        public void Justify_OfAnAnnotativeText_IsReadAndPlacedAtTheCurrentScale()
        {
            // A TrueType font, which every machine measures.
            Drawn(
                "(progn (command \"-STYLE\" \"A2\" \"tahoma.ttf\" \"A\" \"Y\" \"N\" \"2.5\" \"1\" \"0\" \"N\" \"N\") "
                    + TextMade
                    + ")",
                out CadCommandSession session
            );
            At(session, "X2");

            Set(session, "Justify", "1");

            Assert.Equal("1", Get(session, "Justify"));
            Assert.Equal("(0.0 0.0 0.0)", Listed(session, 11));
            Assert.NotEqual("(0.0 0.0 0.0)", Listed(session, 10));
            At(session, "X10");
            Assert.Equal("0", Get(session, "Justify"));
            Assert.Equal("(0.0 0.0 0.0)", Listed(session, 10));
        }

        // The two points of a text of a tilted plane are both of it.
        [Fact]
        public void AnAlignmentPointOfATiltedText_TakesTheFirstPointToItsPlane()
        {
            CadCommandSession session = Made(
                "(entmake '((0 . \"TEXT\") (10 100.0 80.0 5.0) (11 120.0 80.0 5.0) (72 . 1) (40 . 2.5) (1 . \"Hello\") (210 0.0 0.6 0.8)))"
            );

            Set(session, "AlignmentPoint", "'(10.0 20.0 5.0)");

            Assert.EndsWith(" 16.0)", Listed(session, 11));
            Assert.EndsWith(" 16.0)", Listed(session, 10));
        }

        // A font not found: the first point is worked out from the words as they are drawn, in the plane of the text. How wide
        // the words are drawn is the machine's, so the same words upright say where the first point stands across.
        [Theory]
        [InlineData("(72 . 1)", " -13.0 16.0)")]
        [InlineData("(72 . 1) (73 . 2)", " -14.25 16.0)")]
        [InlineData("(72 . 1) (73 . 2) (71 . 4)", " -11.75 16.0)")]
        public void AnAlignmentPointOfATiltedText_TakesTheFirstPointWithIt_WhereTheFontIsNotFound(
            string held,
            string rest
        )
        {
            string Placed(string normal, out string alignment)
            {
                CadCommandSession session = Made(
                    "(entmake '((0 . \"TEXT\") (10 100.0 80.0 5.0) (11 120.0 80.0 5.0) (40 . 2.5) (1 . \"Hello\") (210 "
                        + normal
                        + ") "
                        + held
                        + "))"
                );
                NoFont(session.Document);
                Set(session, "AlignmentPoint", "'(10.0 20.0 5.0)");
                alignment = Listed(session, 11);
                return Listed(session, 10);
            }

            string upright = Placed("0.0 0.0 1.0", out _);
            string tilted = Placed("0.0 0.6 0.8", out string alignment);

            // Held at (-10, -13, 16) in its plane: the world's X is the plane's.
            Assert.Equal("(-10.0 -13.0 16.0)", alignment);
            Assert.EndsWith(rest, tilted);
            double across = double.Parse(
                upright.Substring(1).Split(' ')[0],
                System.Globalization.CultureInfo.InvariantCulture
            );
            double first = double.Parse(
                tilted.Substring(1).Split(' ')[0],
                System.Globalization.CultureInfo.InvariantCulture
            );
            Assert.True(first < 10.0 - 1.0, tilted);
            Assert.Equal(across - 20.0, first, 3);
        }
    }
}
