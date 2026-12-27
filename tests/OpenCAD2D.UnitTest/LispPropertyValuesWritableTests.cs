using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The properties <c>setpropertyvalue</c> writes, and the values it takes, as AutoCAD 2021 answers them (accoreconsole with
    /// <c>AcApp.crx</c>).
    /// </summary>
    public class LispPropertyValuesWritableTests
    {
        private const string Failed = "ADS request error";

        private const string Made =
            "(progn (command \"LINE\" \"0,0\" \"10,0\" \"\") (setq l (entlast)) "
            + "(command \"CIRCLE\" \"300,0\" \"50\") (setq ci (entlast)) "
            + "(command \"-HATCH\" \"P\" \"ANSI31\" \"1\" \"0\" \"300,0\" \"\") (setq ha (entlast)) "
            + "(command \"PLINE\" \"0,60\" \"10,60\" \"20,70\" \"\") (setq pl (entlast)) "
            + "(command \"-TEXT\" \"10,20\" \"2.5\" \"0\" \"Hello\") (setq tx (entlast)) "
            + "(command \"-MTEXT\" \"0,100\" \"50,90\" \"World\" \"\") (setq mt (entlast)) "
            + "(command \"-ATTDEF\" \"\" \"TAG\" \"Prompt\" \"Val\" \"0,300\" \"2.5\" \"0\") (setq ad (entlast)) "
            + "(command \"MLEADER\" \"600,100\" \"700,200\" \"NOTE\") (setq ml (entlast)) "
            + "(command \"DIMLINEAR\" \"0,500\" \"100,500\" \"50,530\") (setq dr (entlast)) "
            + "(command \"DIMALIGNED\" \"0,600\" \"100,650\" \"40,660\") (setq da (entlast)) "
            + "(command \"-STYLE\" \"ZZ\" \"txt\" \"2\" \"1\" \"0\" \"N\" \"N\" \"N\") (setq st (tblobjname \"STYLE\" \"ZZ\")) "
            + "(command \"-DIMSTYLE\" \"S\" \"DS1\") (setq ds (tblobjname \"DIMSTYLE\" \"DS1\")) "
            + "(princ))";

        private static CadDocument Drawn(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, Made);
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

        private static string Set(CadCommandSession session, string arguments) =>
            Value(session, "(setpropertyvalue " + arguments + ")");

        private static string Get(CadCommandSession session, string arguments) =>
            Value(session, "(getpropertyvalue " + arguments + ")");

        private static string Readonly(CadCommandSession session, string arguments) =>
            Value(session, "(ispropertyreadonly " + arguments + ")");

        // A group of the record of the object a LISP symbol names.
        private static string Group(CadCommandSession session, string symbol, int code) =>
            Value(session, "(cdr (assoc " + code + " (entget " + symbol + ")))");

        [Theory]
        [InlineData("tx")]
        [InlineData("mt")]
        [InlineData("ha")]
        [InlineData("ad")]
        [InlineData("ml")]
        [InlineData("dr")]
        public void Annotative_IsSetAndTakenOff_WithTheRecordHeightLeft(string symbol)
        {
            CadDocument document = Drawn(out CadCommandSession session);
            Run(
                session,
                "(progn (command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"E\") (setvar \"CANNOSCALE\" \"X10\") (princ))"
            );
            string height = Group(session, symbol, 40);

            Assert.Equal("0", Readonly(session, symbol + " \"Annotative\""));
            Assert.Equal("nil", Set(session, symbol + " \"Annotative\" 1"));
            Assert.Equal("1", Get(session, symbol + " \"Annotative\""));
            Assert.Equal(height, Group(session, symbol, 40));

            Assert.Equal("nil", Set(session, symbol + " \"Annotative\" 0"));
            Assert.Equal("0", Get(session, symbol + " \"Annotative\""));
        }

        [Fact]
        public void Annotative_OfABlockReference_IsReadOnly()
        {
            CadCommandSession session = Session(Blank());
            Run(
                session,
                "(progn (command \"LINE\" \"0,0\" \"1,0\" \"\") (command \"-BLOCK\" \"B\" \"0,0\" (entlast) \"\") (command \"-INSERT\" \"B\" \"5,5\" \"1\" \"1\" \"0\") (setq in (entlast)) (princ))"
            );

            Assert.Equal("1", Readonly(session, "in \"Annotative\""));
        }

        [Theory]
        [InlineData("tx", 10)]
        [InlineData("mt", 10)]
        [InlineData("l", 11)]
        [InlineData("pl", 10)]
        [InlineData("ha", 10)]
        public void Normal_IsWritten_AndTheOtherNumbersStay(string symbol, int point)
        {
            CadDocument document = Drawn(out CadCommandSession session);
            string before = Group(session, symbol, point);

            Assert.Equal("0", Readonly(session, symbol + " \"Normal\""));
            Assert.Equal("nil", Set(session, symbol + " \"Normal\" '(0.0 0.0 -1.0)"));
            Assert.Equal("(0.0 0.0 -1.0)", Group(session, symbol, 210));
            Assert.Equal(before, Group(session, symbol, point));
            Assert.Equal(Failed, Set(session, symbol + " \"Normal\" '(0.0 0.0 0.0)"));
        }

        [Fact]
        public void OneNumberOfANormal_IsWritten_AndTheWholeNormalized()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "tx \"Normal/X\" 1.0"));
            Assert.Equal("(0.707107 0.0 0.707107)", Group(session, "tx", 210));
        }

        [Theory]
        [InlineData("ci")]
        public void Normal_OfACircle_IsReadOnly(string symbol)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("1", Readonly(session, symbol + " \"Normal\""));
            Assert.Equal(Failed, Set(session, symbol + " \"Normal\" '(0.0 0.0 -1.0)"));
        }

        [Theory]
        [InlineData("Constant", "2")]
        [InlineData("Invisible", "1")]
        [InlineData("Preset", "8")]
        [InlineData("Verifiable", "4")]
        public void TheFlagsOfAnAttributeDefinition_AreWritten(string name, string flags)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "ad \"" + name + "\" 1"));
            Assert.Equal("1", Get(session, "ad \"" + name + "\""));
            Assert.Equal(flags, Group(session, "ad", 70));
            Assert.Equal("nil", Set(session, "ad \"" + name + "\" 0"));
            Assert.Equal("0", Group(session, "ad", 70));
        }

        [Fact]
        public void LockPositionInBlock_IsWritten()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "ad \"LockPositionInBlock\" 1"));
            Assert.Equal("1", Get(session, "ad \"LockPositionInBlock\""));
        }

        [Theory]
        [InlineData("A b c")]
        [InlineData("abc")]
        public void ATag_IsKeptAsTyped(string tag)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "ad \"Tag\" \"" + tag + "\""));
            Assert.Equal("\"" + tag + "\"", Get(session, "ad \"Tag\""));
        }

        [Theory]
        [InlineData("1")]
        [InlineData("3")]
        [InlineData("5")]
        public void FlowDirection_OfAnMText_IsWritten(string direction)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "mt \"FlowDirection\" " + direction));
            Assert.Equal(direction, Group(session, "mt", 72));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("2")]
        public void FlowDirection_Refused(string direction)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal(Failed, Set(session, "mt \"FlowDirection\" " + direction));
        }

        [Fact]
        public void TheElevationOfAHatch_IsWritten()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "ha \"Elevation\" 5.0"));
            Assert.Equal("5.0", Get(session, "ha \"Elevation\""));
            Assert.Equal("(0.0 0.0 5.0)", Group(session, "ha", 10));
        }

        [Fact]
        public void AMultileader_TakesItsContents_ItsScaleAndTheTextLocation()
        {
            CadDocument document = Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "ml \"MText/Contents\" \"NEW TEXT\""));
            Assert.Equal("\"NEW TEXT\"", Get(session, "ml \"MText/Contents\""));
            Assert.Equal("nil", Set(session, "ml \"ScaleFactor\" 2.0"));
            Assert.Equal("2.0", Get(session, "ml \"ScaleFactor\""));
            Assert.Equal(Failed, Set(session, "ml \"ScaleFactor\" 0.0"));
            Assert.Equal(Failed, Set(session, "ml \"ScaleFactor\" -1.0"));
            Assert.Equal("nil", Set(session, "ml \"TextLocation\" '(800.0 300.0 0.0)"));
            Assert.Equal("(800.0 300.0 0.0)", Get(session, "ml \"TextLocation\""));
            var leader = document.Database.ModelSpace.OfType<DxfMLeader>().Single();
            Assert.True(leader.TextLocation.DistanceTo(new GeoPoint3(800.0, 300.0, 0.0)) < 1E-9);
        }

        [Theory]
        [InlineData("FileName", "\"simplex.shx\"", "\"simplex.shx\"")]
        [InlineData("FileName", "\"nofont.shx\"", "\"nofont.shx\"")]
        [InlineData("TextSize", "3.0", "3.0")]
        [InlineData("XScale", "0.8", "0.8")]
        [InlineData("XScale", "100.0", "100.0")]
        [InlineData("ObliquingAngle", "0.2", "0.2")]
        [InlineData("PriorSize", "4.0", "4.0")]
        [InlineData("Name", "\"ZZ2\"", "\"ZZ2\"")]
        [InlineData("FlagBits", "4", "4")]
        public void ATextStyle_IsWritten(string name, string given, string read)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "st \"" + name + "\" " + given));
            Assert.Equal(read, Get(session, "st \"" + name + "\""));
        }

        [Theory]
        [InlineData("TextSize", "-1.0")]
        [InlineData("XScale", "0.0")]
        [InlineData("XScale", "0.009")]
        [InlineData("XScale", "101.0")]
        [InlineData("ObliquingAngle", "1.6")]
        [InlineData("PriorSize", "-1.0")]
        [InlineData("PriorSize", "0.0")]
        [InlineData("Name", "\"\"")]
        public void ATextStyle_RefusesAsAutoCad(string name, string given)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal(Failed, Set(session, "st \"" + name + "\" " + given));
        }

        // AutoCAD 2021: -0.3 reads 5.9832. The library keeps a slant within 85 degrees of nought, not of a turn.
        [Theory]
        [InlineData("-0.3", 6.283185307179586 - 0.3)]
        [InlineData("6.1", 6.1)]
        [InlineData("-1.4835298641951802", 6.283185307179586 - 1.4835298641951802)]
        public void ATextStyle_TakesASlantToTheLeft_AndTheRoutineGoesOn(string given, double read)
        {
            CadDocument document = Drawn(out CadCommandSession session);

            Run(
                session,
                "(progn (setpropertyvalue st \"TextSize\" 3.0) (setpropertyvalue st \"ObliquingAngle\" "
                    + given
                    + ") (setpropertyvalue st \"XScale\" 0.8) (setq got (getpropertyvalue st \"ObliquingAngle\")) (princ))"
            );

            DxfTextStyleTableRecord style = document.Database.TextStyleTable["ZZ"];
            Assert.Equal(3.0, style.TextSize);
            Assert.Equal(0.8, style.XScale);
            Assert.Equal(read, CadUnits.NormalizeAngle(style.ObliquingAngle), 9);
            Assert.Equal(
                Value(session, given.StartsWith("-") ? "(+ (* 2 pi) " + given + ")" : given),
                Value(session, "got")
            );
        }

        // A value the library refuses took the whole step of the routine back and refused every edit after it.
        [Fact]
        public void ARefusedPriorSize_LeavesWhatTheRoutineDid()
        {
            CadDocument document = Drawn(out CadCommandSession session);

            Run(
                session,
                "(progn (setpropertyvalue st \"TextSize\" 3.0) (vl-catch-all-apply 'setpropertyvalue (list st \"PriorSize\" 0.0)) "
                    + "(setpropertyvalue st \"XScale\" 0.8) (princ))"
            );

            Assert.Equal(3.0, document.Database.TextStyleTable["ZZ"].TextSize);
            Assert.Equal(0.8, document.Database.TextStyleTable["ZZ"].XScale);
        }

        // The library holds the flags of text generation alone, 2 and 4; another number took the routine's step back.
        [Fact]
        public void RefusedFlagBits_LeaveWhatTheRoutineDid()
        {
            CadDocument document = Drawn(out CadCommandSession session);

            Run(
                session,
                "(progn (setpropertyvalue st \"TextSize\" 3.0) (vl-catch-all-apply 'setpropertyvalue (list st \"FlagBits\" 255)) "
                    + "(setpropertyvalue st \"XScale\" 0.8) (princ))"
            );

            Assert.Equal(3.0, document.Database.TextStyleTable["ZZ"].TextSize);
            Assert.Equal(0.8, document.Database.TextStyleTable["ZZ"].XScale);
        }

        [Fact]
        public void AStyleWritten_IsOneUndoStep()
        {
            CadDocument document = Drawn(out CadCommandSession session);

            Set(session, "st \"TextSize\" 7.0");
            Run(session, "U");

            Assert.Equal(2.0, document.Database.TextStyleTable["ZZ"].TextSize);
        }

        [Fact]
        public void ALinetype_IsRenamedAndDescribed()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var dashed = new DxfLinetypeTableRecord { Name = "MYLT", Comments = "Mine" };
            document.Database.LinetypeTable.Add(dashed);
            Run(session, "(progn (setq lt (tblobjname \"LTYPE\" \"MYLT\")) (princ))");

            Assert.Equal("nil", Set(session, "lt \"Comments\" \"New words\""));
            Assert.Equal("\"New words\"", Get(session, "lt \"Comments\""));
            Assert.Equal("nil", Set(session, "lt \"PatternLength\" 2.0"));
            Assert.Equal("2.0", Get(session, "lt \"PatternLength\""));
            Assert.Equal("nil", Set(session, "lt \"Name\" \"MY2\""));
            Assert.True(document.Database.LinetypeTable.Has("MY2"));
        }

        [Theory]
        [InlineData("Dimtxt", "3.5", "3.5")]
        [InlineData("Dimscale", "2.0", "2.0")]
        [InlineData("Dimpost", "\"<> mm\"", "\"<> mm\"")]
        [InlineData("Dimclrd", "1", "\"1\"")]
        [InlineData("Name", "\"DS2\"", "\"DS2\"")]
        public void ADimensionStyle_IsWritten_AndTheHeaderLeft(string name, string given, string read)
        {
            CadDocument document = Drawn(out CadCommandSession session);
            double header = document.Database.Dimtxt;

            Assert.Equal("nil", Set(session, "ds \"" + name + "\" " + given));
            Assert.Equal(read, Get(session, "ds \"" + name + "\""));
            Assert.Equal(header, document.Database.Dimtxt);
        }

        // AutoCAD 2021: with DIMTMOVE 0 the dimension line follows the words put across it; group 10 is the second extension
        // line's foot moved by the text's offset from the line.
        [Theory]
        [InlineData("dr", "'(70.0 560.0 0.0)", "(100.0 560.0 0.0)")]
        [InlineData("da", "'(20.0 700.0 0.0)", "(64.0 722.0 0.0)")]
        public void TextPosition_TakesTheDimensionLineAlong(string symbol, string at, string line)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, symbol + " \"TextPosition\" " + at));
            Assert.Equal(line, Group(session, symbol, 10));
        }

        [Theory]
        [InlineData("1")]
        [InlineData("2")]
        public void TextPosition_LeavesTheDimensionLine_WithDimtmove(string move)
        {
            Drawn(out CadCommandSession session);
            Run(session, "(progn (setpropertyvalue dr \"Dimtmove\" " + move + ") (princ))");

            Set(session, "dr \"TextPosition\" '(70.0 560.0 0.0)");

            Assert.Equal("(100.0 530.0 0.0)", Group(session, "dr", 10));
        }

        [Theory]
        [InlineData("dr", "'(0.0 545.0 0.0)", "(100.0 545.0 0.0)")]
        [InlineData("da", "'(0.0 700.0 0.0)", "(60.0 730.0 0.0)")]
        public void DimLinePoint_IsProjectedOntoTheSecondExtensionLine(string symbol, string at, string read)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, symbol + " \"DimLinePoint\" " + at));
            Assert.Equal(read, Group(session, symbol, 10));
        }

        [Fact]
        public void ALinetypeScale_OfNought_IsTaken()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "l \"LinetypeScale\" 0.0"));
            Assert.Equal("0.0", Get(session, "l \"LinetypeScale\""));
            Assert.Equal(Failed, Set(session, "l \"LinetypeScale\" -1.0"));
        }

        [Theory]
        [InlineData(-3)]
        [InlineData(-4)]
        [InlineData(91)]
        [InlineData(255)]
        public void ATransparencyOutOfRange_IsFullyTransparent(int given)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "l \"Transparency\" " + given));
            Assert.Equal("100", Get(session, "l \"Transparency\""));
        }

        [Theory]
        [InlineData("300,1,1", "44,1,1")]
        [InlineData("-1,1,1", "255,1,1")]
        [InlineData("1,2,3,4", "1,2,3")]
        public void ATrueColour_IsTakenModulo256_AndExtraNumbersIgnored(string given, string read)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "l \"Color\" \"" + given + "\""));
            Assert.Equal("\"" + read + "\"", Get(session, "l \"Color\""));
        }

        [Fact]
        public void ATrueColour_OfTwoNumbers_IsRefused()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal(Failed, Set(session, "l \"Color\" \"1,2\""));
        }

        [Fact]
        public void ANegativeWidthOfAVertex_IsKept()
        {
            CadDocument document = Drawn(out CadCommandSession session);

            Assert.Equal("nil", Set(session, "pl \"Vertices\" 0 \"StartWidth\" -2.0"));
            Assert.Equal("nil", Set(session, "pl \"Vertices\" 0 \"EndWidth\" -3.0"));
            var polyline = document.Database.ModelSpace.OfType<DxfPolyline>().First(p => p.NumberOfVertices == 3);
            Assert.Equal(-2.0, polyline.GetStartWidthAt(0));
            Assert.Equal(-3.0, polyline.GetEndWidthAt(0));
        }

        // The global width of a polyline is that of its vertices; -2 given to one of them leaves it a group of its own.
        [Fact]
        public void ANegativeWidth_OfAVertexThatHasThatGlobalWidth_IsKept()
        {
            CadDocument document = Drawn(out CadCommandSession session);
            Assert.Equal("nil", Set(session, "pl \"ConstantWidth\" 2.0"));

            Assert.Equal("nil", Set(session, "pl \"Vertices\" 1 \"StartWidth\" -2.0"));
            var polyline = document.Database.ModelSpace.OfType<DxfPolyline>().First(p => p.NumberOfVertices == 3);
            Assert.Equal(-2.0, polyline.GetStartWidthAt(1));
            Assert.Equal(2.0, polyline.GetStartWidthAt(0));
        }
    }
}
