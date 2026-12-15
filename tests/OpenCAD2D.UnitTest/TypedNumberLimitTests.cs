using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The limit AutoCAD 2021 puts on a number typed at a prompt (measured in accoreconsole, en-US, blank drawing): a number in
    /// scientific notation is read only with an exponent from -99 to 99 (9E99 and 10E99 are taken, 1E100 and 1E-100 are not,
    /// whatever the value: 0E100 is refused too), a number written in digits has no such limit (a one and a hundred noughts is
    /// taken) and an angle is taken only up to 1E8 radians (5729577951 degrees and no more).
    /// </summary>
    public class TypedNumberLimitTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static DxfLine OnlyLine(CadDocument document) => Assert.Single(All<DxfLine>(document.ModelSpace));

        [Theory]
        [InlineData("1E100,0")]
        [InlineData("-1E100,0")]
        [InlineData("0,1E100")]
        [InlineData("1E+100,0")]
        [InlineData("1E0100,0")]
        [InlineData("0E100,0")]
        [InlineData("0E-100,0")]
        [InlineData("1E-100,0")]
        [InlineData("0.1E101,0")]
        [InlineData("1e999,0")]
        [InlineData("1E100000000000,0")]
        [InlineData("1,1,1E100")]
        [InlineData("1E100")]
        [InlineData("@1E100,0")]
        [InlineData("@5<1E100")]
        public void ANumberWithAnExponentOutsideMinus99To99_IsRefusedAtAPointPrompt(string typed)
        {
            // AutoCAD 2021: "Point or option keyword required." and the prompt asked again, every one of these.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0");

            Run(session, typed);

            Assert.Equal("Point or option keyword required.", session.History.Last());
            Assert.StartsWith("Specify next point", session.PromptText);
            Assert.True(session.IsRunning);

            Run(session, "10,0", Enter);
            Assert.Equal(10.0, OnlyLine(document).EndPoint.X, 9);
        }

        [Theory]
        [InlineData("9E99,0", 9E99)]
        [InlineData("1E99,0", 1E99)]
        [InlineData("10E99,0", 1E100)]
        [InlineData("1E099,0", 1E99)]
        [InlineData("1E+0099,0", 1E99)]
        [InlineData("1E-99,0", 1E-99)]
        [InlineData("1E-0099,0", 1E-99)]
        [InlineData("99999E99,0", 9.9999E103)]
        [InlineData(".5E1,0", 5.0)]
        [InlineData("5.E1,0", 50.0)]
        public void ANumberWithAnExponentFromMinus99To99_IsTakenAtAPointPrompt_WhateverItsSize(string typed, double x)
        {
            CadDocument document = Blank();

            Start(document, "LINE", "0,0", typed, Enter);

            double got = OnlyLine(document).EndPoint.X;
            Assert.Equal(1.0, got / x, 9);
        }

        [Fact]
        public void ANumberWrittenInDigitsHasNoLimitOfItsExponent()
        {
            // AutoCAD 2021: a one and a hundred noughts is taken at a point prompt; a one and 309 noughts is past a double.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "1" + new string('0', 100) + ",0");

            Assert.DoesNotContain("Point or option keyword required.", session.History);
            Run(session, "1" + new string('0', 309) + ",0");
            Assert.Equal("Point or option keyword required.", session.History.Last());

            Run(session, Enter);
            Assert.Equal(1.0, OnlyLine(document).EndPoint.X / 1E100, 9);
        }

        [Fact]
        public void AFirstPointWithAnExponentPast99_IsInvalid()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "1E100,0");

            Assert.Equal("Invalid point.", session.History.Last());
            Assert.StartsWith("Specify first point", session.PromptText);

            Run(session, "1E-100,5");
            Assert.Equal("Invalid point.", session.History.Last());

            Run(session, "1E99,0", "2E99,0", Enter);
            Assert.Equal(1.0, OnlyLine(document).StartPoint.X / 1E99, 9);
        }

        [Fact]
        public void ACenterWithAnExponentPast99_IsRefusedAtCircle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", "1E100,0");

            Assert.Equal("Point or option keyword required.", session.History.Last());

            Run(session, "5,5", "5");
            Assert.Equal(5.0, Assert.Single(All<DxfCircle>(document.ModelSpace)).Radius, 9);
        }

        [Fact]
        public void ARadiusWithAnExponentPast99_IsRefusedAtCircle_AndOneBelowIsTaken()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", "0,0", "1E100");

            Assert.Equal("Requires numeric radius, point on circumference, or \"D\".", session.History.Last());
            Assert.StartsWith("Specify radius of circle", session.PromptText);

            Run(session, "1E99");
            Assert.False(session.IsRunning);
            Assert.Equal(1.0, Assert.Single(All<DxfCircle>(document.ModelSpace)).Radius / 1E99, 9);
        }

        [Fact]
        public void ADiameterWithAnExponentPast99_IsRefusedAtCircle()
        {
            CadCommandSession session = Start(Blank(), "CIRCLE", "0,0", "D", "1E100");

            Assert.Equal("Requires numeric distance or second point.", session.History.Last());
            Assert.StartsWith("Specify diameter of circle", session.PromptText);
        }

        [Fact]
        public void AnOffsetDistanceWithAnExponentPast99_IsRefused()
        {
            CadCommandSession session = Start(Blank(), "OFFSET", "1E100");

            Assert.Equal("Requires numeric distance, two points, or option keyword.", session.History.Last());
            Assert.StartsWith("Specify offset distance", session.PromptText);
        }

        [Fact]
        public void AFilletRadiusWithAnExponentPast99_IsRefused()
        {
            CadCommandSession session = Start(Blank(), "FILLET", "R", "1E100");

            Assert.Equal("Requires numeric distance or two points.", session.History.Last());

            Run(session, "1E-100");
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.StartsWith("Specify fillet radius", session.PromptText);
        }

        [Fact]
        public void ARealSystemVariableGivenAnExponentPast99_IsRefusedAndOneInRangeIsTaken()
        {
            CadCommandSession session = Start(Blank(), "SETVAR", "FILLETRAD", "1E100");

            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Run(session, "1E308");
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Run(session, "1E-100");
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.True(session.IsRunning);

            Run(session, "9E99");
            Assert.False(session.IsRunning);
            Assert.Equal("9E+99", Value(session, "(rtos (getvar \"FILLETRAD\") 2 0)").Trim('"').Replace(".00E", "E"));
        }

        [Fact]
        public void TheLinetypeScaleGivenAnExponentPast99_IsRefused()
        {
            CadCommandSession session = Start(Blank(), "LTSCALE", "1E100");

            Assert.Equal("Requires numeric value.", session.History.Last());
            Assert.True(session.IsRunning);

            Run(session, "1E-100");
            Assert.Equal("Requires numeric value.", session.History.Last());

            Run(session, "9E99");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AZoomScaleWithAnExponentPast99_IsRefused()
        {
            CadCommandSession session = Start(Blank(), "ZOOM", "S", "1E100");

            Assert.Equal("Requires a distance (or numberX).", session.History.Last());
            Assert.True(session.IsRunning);
        }

        [Fact]
        public void ASecondPointWithAnExponentPast99_IsRefusedAtMove()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "5,0", Enter);
            Run(session, "MOVE", "L", Enter, "0,0", "1E100,0");

            Assert.Equal("Invalid point.", session.History.Last());
            Assert.StartsWith("Specify second point", session.PromptText);
        }

        [Theory]
        [InlineData("1E9")]
        [InlineData("360000")]
        [InlineData("-1E5")]
        [InlineData("1E-99")]
        [InlineData("5729577951")]
        [InlineData("5729577951.308")]
        public void AnAngleUpTo1E8Radians_IsTakenAtRotate(string typed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "5,0", Enter);

            Run(session, "ROTATE", "L", Enter, "0,0", typed);

            Assert.False(session.IsRunning);
        }

        [Theory]
        [InlineData("1E10")]
        [InlineData("1E15")]
        [InlineData("1E100")]
        [InlineData("-1E10")]
        [InlineData("5729577952")]
        [InlineData("-5729577952")]
        [InlineData("5729577951.309")]
        [InlineData("1E-100")]
        public void AnAngleBeyond1E8RadiansOrWithAnExponentOutside99_IsRefusedAtRotate(string typed)
        {
            // AutoCAD 2021: Requires valid numeric angle, second point, or option keyword.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "5,0", Enter);

            Run(session, "ROTATE", "L", Enter, "0,0", typed);

            Assert.Equal("Requires valid numeric angle, second point, or option keyword.", session.History.Last());
            Assert.True(session.IsRunning);
        }

        [Theory]
        [InlineData("5<1E9", true)]
        [InlineData("5<4294967296", true)]
        [InlineData("5<5729577951", true)]
        [InlineData("5<-5729577951.3", true)]
        [InlineData("5<5729577952", false)]
        [InlineData("5<-5729577952", false)]
        [InlineData("5<5.8E9", false)]
        [InlineData("5<1E10", false)]
        [InlineData("5<1E20", false)]
        [InlineData("5<1E100", false)]
        [InlineData("5<1E-100", false)]
        [InlineData("@5<1E10", false)]
        [InlineData("@5<5729577951", true)]
        public void ThePolarAngleOfAPointIsTakenUpTo1E8Radians(string typed, bool taken)
        {
            CadCommandSession session = Start(Blank(), "LINE", "0,0", typed);
            session.Tolerance = Tolerance.Default;

            if (taken)
            {
                Assert.DoesNotContain("Point or option keyword required.", session.History);
            }
            else
            {
                Assert.Equal("Point or option keyword required.", session.History.Last());
                Assert.Equal("Specify next point or [Undo]:", session.PromptText);
            }
        }

        [Theory]
        [InlineData(3, "1E8", true)]
        [InlineData(3, "99999999", true)]
        [InlineData(3, "-1E8", true)]
        [InlineData(3, "100000001", false)]
        [InlineData(3, "1.0001E8", false)]
        [InlineData(3, "-1.0001E8", false)]
        [InlineData(3, "1E9", false)]
        [InlineData(3, "1E8r", true)]
        [InlineData(3, "1.0001E8r", false)]
        [InlineData(2, "6.3661977E9", true)]
        [InlineData(2, "6.3661978E9", false)]
        [InlineData(0, "6.3661977E9g", true)]
        [InlineData(0, "6.3661978E9g", false)]
        [InlineData(0, "1E8r", true)]
        [InlineData(0, "1.0001E8r", false)]
        public void TheLimitOfAnAngleIs1E8Radians_WhateverTheUnitsItIsTypedIn(int aunits, string typed, bool taken)
        {
            CadDocument document = Blank();
            document.Database.Aunits = aunits;
            CadCommandSession session = Start(document, "LINE", "0,0", "5<" + typed);

            if (taken)
            {
                Assert.DoesNotContain("Point or option keyword required.", session.History);
            }
            else
            {
                Assert.Equal("Point or option keyword required.", session.History.Last());
            }
        }

        [Fact]
        public void AnAngleSystemVariableGivenMoreThan1E8Radians_IsRefused()
        {
            CadCommandSession session = Start(Blank(), "SETVAR", "ANGBASE", "1E10");

            Assert.Equal("Requires valid numeric angle or two points.", session.History.Last());
            Run(session, "9E99");
            Assert.Equal("Requires valid numeric angle or two points.", session.History.Last());
            Run(session, "1E-100");
            Assert.Equal("Requires valid numeric angle or two points.", session.History.Last());
            Assert.True(session.IsRunning);

            Run(session, "1E9");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AnIntegerTypedInScientificNotation_IsStillRefused()
        {
            // AutoCAD 2021: 1E1 and 1E100 are both "Requires an integer between 3 and 1024." at POLYGON.
            CadCommandSession session = Start(Blank(), "POLYGON", "1E1");

            Assert.Equal("Requires an integer between 3 and 1024.", session.History.Last());
            Run(session, "1E100");
            Assert.Equal("Requires an integer between 3 and 1024.", session.History.Last());
        }

        [Theory]
        [InlineData("(distof \"1e99\")", "1.0e+99")]
        [InlineData("(distof \"9.9e99\")", "9.9e+99")]
        [InlineData("(distof \"10e99\")", "1.0e+100")]
        [InlineData("(distof \"1e0099\")", "1.0e+99")]
        [InlineData("(distof \"1e-99\")", "1.0e-99")]
        [InlineData("(distof \"1e100\")", "nil")]
        [InlineData("(distof \"-1e100\")", "nil")]
        [InlineData("(distof \"1e-100\")", "nil")]
        [InlineData("(distof \"1e0100\")", "nil")]
        [InlineData("(distof \"1e308\")", "nil")]
        [InlineData("(distof \"0.1e101\")", "nil")]
        [InlineData("(distof \"1e100\" 1)", "nil")]
        [InlineData("(angtof \"1e9\")", "4.88692")]
        [InlineData("(angtof \"5729577951\")", "1.93732")]
        [InlineData("(angtof \"5729577952\")", "nil")]
        [InlineData("(angtof \"1e10\")", "nil")]
        [InlineData("(angtof \"1e100\")", "nil")]
        [InlineData("(angtof \"1e-100\")", "nil")]
        [InlineData("(angtof \"1e-99\")", "1.74533e-101")]
        [InlineData("(angtof \"1e8\" 3)", "1.9427")]
        [InlineData("(angtof \"1.0001e8\" 3)", "nil")]
        [InlineData("(angtof \"1e8r\")", "1.9427")]
        [InlineData("(angtof \"1.0001e8r\")", "nil")]
        [InlineData("(angtof \"6.3661977E9g\")", "1.5708")]
        [InlineData("(angtof \"6.3661978E9g\")", "nil")]
        public void DistofAndAngtof_ReadWhatAutoCADReads(string form, string expected)
        {
            // AutoCAD 2021 (accoreconsole): the values are what it printed.
            CadCommandSession session = Session(Blank());

            Assert.Equal(expected, Value(session, form));
        }

        [Theory]
        [InlineData("(atof \"1e100\")", "1.0e+100")]
        [InlineData("(read \"1e200\")", "1.0e+200")]
        [InlineData("(setvar \"FILLETRAD\" 1e100)", "1.0e+100")]
        [InlineData("(setvar \"LTSCALE\" 1e-200)", "1.0e-200")]
        [InlineData("(setvar \"ANGBASE\" 1e10)", "1.0e+10")]
        public void TheLispFunctionsThatTakeNoTypedText_KeepTheirNumbers(string form, string expected)
        {
            // AutoCAD 2021 (accoreconsole): a real given to atof, read or setvar is not typed at a prompt and has no limit.
            CadCommandSession session = Session(Blank());

            Assert.Equal(expected, Value(session, form));
        }

        [Fact]
        public void ARealPastTheLimitGivenToCommand_IsRefusedAtThePrompt_AsTheTextOfItIs()
        {
            // AutoCAD 2021: (command "_.CIRCLE" "0,0" 1e200) writes "Requires numeric radius, point on circumference, or "D"."
            // and then "; error: Function cancelled"; 1e99 draws the circle.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            session.Feed("(command \"_.CIRCLE\" \"0,0\" 1e200)");
            Assert.Contains("Requires numeric radius, point on circumference, or \"D\".", session.History);
            Assert.Empty(All<DxfCircle>(document.ModelSpace));

            session.Feed("(command \"_.CIRCLE\" \"0,0\" \"1e200\")");
            Assert.Empty(All<DxfCircle>(document.ModelSpace));

            session.Escape();
            session.Feed("(command \"_.CIRCLE\" \"0,0\" 1e99)");
            Assert.Equal(1.0, Assert.Single(All<DxfCircle>(document.ModelSpace)).Radius / 1E99, 9);
        }

        [Fact]
        public void APointGivenToCommandAsAList_HasNoLimit_AsTheTextOfItHas()
        {
            // AutoCAD 2021 (accoreconsole): (command "_.LINE" '(0 0) '(1e100 0) "") draws the line, "1e100,0" typed is refused.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            session.Feed("(command \"_.LINE\" '(0 0) '(1e100 0) \"\")");

            Assert.Equal(1.0, OnlyLine(document).EndPoint.X / 1E100, 9);
        }

        [Fact]
        public void WhiteSpaceAfterTheExponent_IsKeptAsItIsAfterAnyNumber()
        {
            // The number is read as it was before the limit: trailing white is allowed ("5 " and "1E5 " are numbers, "2 X" and "1E2 X" too).
            Assert.True(CadUnits.TryLength(" 5 ", 2, out double plain));
            Assert.Equal(5.0, plain, 9);
            Assert.True(CadUnits.TryLength("1E5 ", 2, out double scientific));
            Assert.Equal(1E5, scientific, 9);
            Assert.True(CadUnits.TryAngle("1e2 r", 3, out double angle));
            Assert.Equal(100.0, angle, 9);
            Assert.True(CadUnits.TryAngle("5 r", 3, out _));

            CadCommandSession session = Start(Blank(), "ZOOM", "S", "1E2 X");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Requires a distance (or numberX).", session.History);

            Assert.False(CadUnits.TryLength("1E100 ", 2, out _));
        }

        [Fact]
        public void TransparentCal_AnAnswerWithAnExponentPast99_IsTakenAtADistancePrompt()
        {
            // 1e60*1e60 is 1E+120: typed it would be refused, so the calculator writes it in digits as a point of a list is written.
            CadCommandSession session = Start(Blank(), "CIRCLE", P(0, 0), "'CAL");
            Run(session, "1e60*1e60");

            Assert.False(session.IsRunning);
            Assert.Equal(1.0, Assert.Single(All<DxfCircle>(session.Document.ModelSpace)).Radius / 1E120, 9);
        }
    }
}
