using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>getpropertyvalue</c>, <c>setpropertyvalue</c>, <c>ispropertyreadonly</c> and <c>dumpallproperties</c> as AutoCAD 2021
    /// answers them (accoreconsole with <c>AcApp.crx</c>).
    /// </summary>
    public class LispPropertyValuesTests
    {
        private const string Made =
            "(progn (command \"LINE\" \"0,0\" \"10,0\" \"\") (setq l (entlast)) "
            + "(command \"CIRCLE\" \"20,0\" \"5\") (setq ci (entlast)) "
            + "(command \"PLINE\" \"0,60\" \"10,60\" \"10,70\" \"\") (setq pl (entlast)) "
            + "(command \"ARC\" \"0,20\" \"5,25\" \"10,20\") (setq ar (entlast)) "
            + "(command \"-TEXT\" \"0,80\" \"2.5\" \"0\" \"Hello\") (setq tx (entlast)) "
            + "(command \"-MTEXT\" \"0,100\" \"50,90\" \"World\" \"\") (setq mt (entlast)) "
            + "(command \"-ATTDEF\" \"\" \"TAG\" \"Prompt\" \"Val\" \"0,120\" \"2.5\" \"0\") "
            + "(command \"-BLOCK\" \"BA\" \"0,120\" (entlast) \"\") "
            + "(command \"-INSERT\" \"BA\" \"100,100\" \"1\" \"1\" \"0\" \"Val\") (setq in (entlast)) "
            + "(command \"DIMLINEAR\" \"0,20\" \"10,20\" \"5,45\") (setq dm (entlast)) "
            + "(command \"-LAYER\" \"N\" \"walls\" \"\") (princ))";

        private static CadDocument Drawn(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, Made);
            return document;
        }

        // What an expression gives, as prin1 writes it, or the words of its error.
        private static string Value(CadCommandSession session, string expression)
        {
            Run(
                session,
                "(progn (setq r (vl-catch-all-apply (function (lambda () "
                    + expression
                    + ")))) (if (vl-catch-all-error-p r) (vl-catch-all-error-message r) (vl-prin1-to-string r)))"
            );
            string printed = session.History.Last();

            // A string is echoed as a string of LISP, with quotes and backslashes of its own.
            return printed.Length > 1 && printed[0] == '"'
                ? printed.Substring(1, printed.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\")
                : printed;
        }

        private static string Get(CadCommandSession session, string arguments) =>
            Value(session, "(getpropertyvalue " + arguments + ")");

        [Theory]
        [InlineData("l \"length\"", "10.0")]
        [InlineData("l \"StartPoint\"", "(0.0 0.0 0.0)")]
        [InlineData("l \"STARTPOINT/x\"", "0.0")]
        [InlineData("l \"Delta/X\"", "10.0")]
        [InlineData("l \"Color\"", "\"256\"")]
        [InlineData("l \"LineWeight\"", "-1")]
        [InlineData("l \"LinetypeScale\"", "1.0")]
        [InlineData("l \"Transparency\"", "-1")]
        [InlineData("l \"Visible\"", "0")]
        [InlineData("l \"ClassName\"", "\"\"")]
        [InlineData("l \"Handle\"", "nil")]
        [InlineData("l \"LocalizedName\"", "\"Line\"")]
        [InlineData("ci \"Radius\"", "5.0")]
        [InlineData("ci \"Diameter\"", "10.0")]
        [InlineData("pl \"Closed\"", "0")]
        [InlineData("pl \"Length\"", "20.0")]
        [InlineData("pl \"Vertices\" 0 \"Position\"", "(0.0 60.0 0.0)")]
        [InlineData("pl \"Vertices\" 1 \"Bulge\"", "0.0")]
        [InlineData("tx \"TextString\"", "\"Hello\"")]
        [InlineData("tx \"Height\"", "2.5")]
        [InlineData("tx \"Justify\"", "0")]
        [InlineData("mt \"Contents\"", "\"World\"")]
        [InlineData("mt \"Width\"", "50.0")]
        [InlineData("in \"ScaleFactors\"", "(1.0 1.0 1.0)")]
        [InlineData("in \"BlockTableRecord/Name\"", "\"BA\"")]
        [InlineData("in \"tag\"", "\"Val\"")]
        [InlineData("dm \"Measurement\"", "10.0")]
        [InlineData("dm \"Dimtxt\"", "2.5")]
        [InlineData("dm \"DimensionText\"", "\"\"")]
        [InlineData("(tblobjname \"LAYER\" \"walls\") \"Name\"", "\"walls\"")]
        [InlineData("(tblobjname \"LAYER\" \"walls\") \"Color\"", "\"7\"")]
        [InlineData("(tblobjname \"STYLE\" \"Standard\") \"XScale\"", "1.0")]
        [InlineData("(tblobjname \"LTYPE\" \"Continuous\") \"Name\"", "\"Continuous\"")]
        public void Get_GivesWhatAutoCadGives(string arguments, string expected)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal(expected, Get(session, arguments));
        }

        [Theory]
        [InlineData("(getpropertyvalue l \"Nope\")")]
        [InlineData("(getpropertyvalue nil \"Color\")")]
        [InlineData("(getpropertyvalue l 5)")]
        [InlineData("(getpropertyvalue pl \"Vertices\" 9 \"Bulge\")")]
        [InlineData("(getpropertyvalue pl \"Vertices\" -1 \"Bulge\")")]
        [InlineData("(getpropertyvalue pl \"Vertices\")")]
        [InlineData("(setpropertyvalue l \"Length\" 3)")]
        [InlineData("(setpropertyvalue ci \"Area\" 3.0)")]
        [InlineData("(setpropertyvalue ci \"Radius\" -1.0)")]
        [InlineData("(setpropertyvalue ci \"Radius\" \"3\")")]
        [InlineData("(setpropertyvalue l \"Color\" \"300\")")]
        [InlineData("(setpropertyvalue l \"Color\" 1.5)")]
        [InlineData("(setpropertyvalue l \"LineWeight\" 31)")]
        [InlineData("(setpropertyvalue l \"Visible\" 2)")]
        [InlineData("(setpropertyvalue l \"LayerId\" \"walls\")")]
        [InlineData("(setpropertyvalue l \"LayerId\" (tblobjname \"STYLE\" \"Standard\"))")]
        [InlineData("(setpropertyvalue l \"StartPoint\" '(3 4))")]
        [InlineData("(setpropertyvalue tx \"Height\" 0)")]
        [InlineData("(setpropertyvalue l \"LinetypeScale\")")]
        [InlineData("(ispropertyreadonly l \"Nope\")")]
        [InlineData("(dumpallproperties nil)")]
        public void EveryFailure_IsAnAdsRequestError_AndChangesNothing(string expression)
        {
            CadDocument document = Drawn(out CadCommandSession session);
            string before = document.Database.ToText();

            Assert.Equal("ADS request error", Value(session, expression));
            Assert.Equal(before, document.Database.ToText());
        }

        [Theory]
        [InlineData("l \"StartPoint\" '(1.0 2.0 0.0)", "l \"StartPoint\"", "(1.0 2.0 0.0)")]
        [InlineData("l \"EndPoint/Y\" 5", "l \"EndPoint\"", "(10.0 5.0 0.0)")]
        [InlineData("l \"Color\" \"1\"", "l \"Color\"", "\"1\"")]
        [InlineData("l \"Color\" 2", "l \"Color\"", "\"2\"")]
        [InlineData("l \"Color\" \"red\"", "l \"Color\"", "\"0\"")]
        [InlineData("l \"Color\" \"10,20,30\"", "l \"Color\"", "\"10,20,30\"")]
        [InlineData("l \"LineWeight\" 30", "l \"LineWeight\"", "30")]
        [InlineData("l \"LineWeight\" 30.0", "l \"LineWeight\"", "0")]
        [InlineData("l \"Transparency\" 50", "l \"Transparency\"", "50")]
        [InlineData("l \"Visible\" 1", "l \"Visible\"", "1")]
        [InlineData("ci \"Diameter\" 8", "ci \"Radius\"", "4.0")]
        [InlineData("ci \"Center/X\" 4", "ci \"Center\"", "(4.0 0.0 0.0)")]
        [InlineData("ar \"StartAngle\" -1.0", "ar \"StartAngle\"", "5.28319")]
        [InlineData("pl \"Vertices\" 1 \"Bulge\" 0.5", "pl \"Vertices\" 1 \"Bulge\"", "0.5")]
        [InlineData(
            "pl \"Vertices\" 0 \"Position\" '(2.0 62.0 5.0)",
            "pl \"Vertices\" 0 \"Position\"",
            "(2.0 62.0 0.0)"
        )]
        [InlineData("pl \"Closed\" 1", "pl \"Closed\"", "1")]
        [InlineData("tx \"TextString\" \"Bye\"", "tx \"TextString\"", "\"Bye\"")]
        [InlineData("tx \"Justify\" 10", "tx \"HorizontalMode\"", "1")]
        [InlineData("tx \"Justify\" 10", "tx \"VerticalMode\"", "2")]
        [InlineData("mt \"Attachment\" 5", "mt \"Attachment\"", "5")]
        [InlineData("mt \"TextHeight\" 5", "mt \"Height\"", "5.0")]
        [InlineData("in \"TAG\" \"New\"", "in \"TAG\"", "\"New\"")]
        [InlineData("in \"ScaleFactors/X\" -2", "in \"ScaleFactors\"", "(-2.0 1.0 1.0)")]
        [InlineData("dm \"Dimtxt\" 1.0", "dm \"Dimtxt\"", "1.0")]
        [InlineData("dm \"DimensionText\" \"<> mm\"", "dm \"DimensionText\"", "\"<> mm\"")]
        [InlineData("dm \"Dimclrt\" \"1\"", "dm \"Dimclrt\"", "\"1\"")]
        [InlineData(
            "(tblobjname \"LAYER\" \"walls\") \"Color\" \"3\"",
            "(tblobjname \"LAYER\" \"walls\") \"Color\"",
            "\"3\""
        )]
        [InlineData("(tblobjname \"LAYER\" \"walls\") \"IsOff\" 1", "(tblobjname \"LAYER\" \"walls\") \"IsOff\"", "1")]
        public void Set_WritesWhatGetThenGives(string set, string get, string expected)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("nil", Value(session, "(setpropertyvalue " + set + ")"));

            Assert.Equal(expected, Get(session, get));
        }

        [Fact]
        public void Set_TakesTheFirstPairAlone()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal(
                "nil",
                Value(session, "(setpropertyvalue l \"LinetypeScale\" 6.0 \"Color\" \"3\" \"Nope\" 1)")
            );

            Assert.Equal("6.0", Get(session, "l \"LinetypeScale\""));
            Assert.Equal("\"256\"", Get(session, "l \"Color\""));
        }

        [Fact]
        public void Set_IsOneStepOfUndo()
        {
            Drawn(out CadCommandSession session);
            Run(session, "(command \"UNDO\" \"M\")", "(setpropertyvalue dm \"Dimtxt\" 2.0)");

            Run(session, "(command \"UNDO\" \"B\")");

            Assert.Equal("2.5", Get(session, "dm \"Dimtxt\""));
        }

        [Fact]
        public void Set_OnALockedLayer_IsRefused()
        {
            Drawn(out CadCommandSession session);
            Run(session, "(command \"-LAYER\" \"LO\" \"0\" \"\")");

            Assert.Equal("ADS request error", Value(session, "(setpropertyvalue l \"Color\" \"5\")"));
            Assert.Equal("0", Value(session, "(ispropertyreadonly l \"Color\")"));
        }

        [Theory]
        [InlineData("l \"Length\"", "1")]
        [InlineData("l \"Color\"", "0")]
        [InlineData("tx \"AlignmentPoint\"", "1")]
        [InlineData("tx \"Position\"", "0")]
        public void IsPropertyReadOnly_SaysSo(string arguments, string expected)
        {
            Drawn(out CadCommandSession session);

            Assert.Equal(expected, Value(session, "(ispropertyreadonly " + arguments + ")"));
        }

        [Fact]
        public void AJustifiedText_HasItsSecondPointToSet_AndNotItsFirst()
        {
            Drawn(out CadCommandSession session);
            Value(session, "(setpropertyvalue tx \"Justify\" 1)");

            Assert.Equal("1", Value(session, "(ispropertyreadonly tx \"Position\")"));
            Assert.Equal("ADS request error", Value(session, "(setpropertyvalue tx \"Position\" '(5.0 55.0 0.0))"));
            Assert.Equal("nil", Value(session, "(setpropertyvalue tx \"AlignmentPoint\" '(5.0 55.0 0.0))"));
            Assert.Equal("(5.0 55.0 0.0)", Get(session, "tx \"AlignmentPoint\""));
        }

        [Fact]
        public void DumpAllProperties_ListsAsAutoCadPrints()
        {
            Drawn(out CadCommandSession session);
            int from = session.History.Count;

            Run(session, "(dumpallproperties l)");

            string printed = string.Join("\n", session.History.Skip(from));
            Assert.Contains("Begin dumping object (class: AcDbLine)\n", printed);
            Assert.Contains("Color (type: AcCmColor)  (LocalName: Color) = BYLAYER\n", printed);
            Assert.Contains("Length (type: double)  (RO)  (LocalName: Length) = 10.000000\n", printed);
            Assert.Contains("StartPoint/X (type: double)  (LocalName: Start X) = 0.000000\n", printed);
            Assert.Contains("ClassName (type: AcString)  (RO) = \n", printed);
            Assert.Contains("End object dump", printed);
            Assert.DoesNotContain("\nStartPoint (", printed);
            Assert.True(printed.IndexOf("Angle (") < printed.IndexOf("Color ("));
        }

        [Fact]
        public void DumpAllProperties_ListsAPolylinesVerticesAsACollection()
        {
            Drawn(out CadCommandSession session);
            int from = session.History.Count;

            Run(session, "(dumpallproperties pl)");

            string printed = string.Join("\n", session.History.Skip(from));
            Assert.Contains("Vertices (type: AcDbPolylineVertex)  (RO)\nItem 0:\n    Bulge (type: double)", printed);
            Assert.Contains("Item 2:\n", printed);
        }

        [Fact]
        public void AnAnnotativeText_HasPaperAndModelHeights_AndNoHeight()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(progn (command \"-STYLE\" \"A1\" \"txt\" \"A\" \"Y\" \"N\" \"2.5\" \"1\" \"0\" \"N\" \"N\" \"N\") "
                    + "(command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"A\" \"X2\" \"1:2\" \"E\") (setvar \"CANNOSCALE\" \"X10\") (princ))",
                "(command \"-TEXT\" \"0,0\" \"0\" \"Plate\")",
                "(progn (setq e (entlast)) (command \"-OBJECTSCALE\" e \"\" \"A\" \"X2\" \"\") (setvar \"CANNOSCALE\" \"X2\") (princ))"
            );

            Assert.Equal("ADS request error", Get(session, "e \"Height\""));
            Assert.Equal("2.5", Get(session, "e \"PaperTextHeight\""));
            Assert.Equal("5.0", Get(session, "e \"ModelTextHeight\""));
            Value(session, "(setpropertyvalue e \"Height\" 7.0)");
            Assert.Equal("7.0", Value(session, "(cdr (assoc 40 (entget e)))"));
            Run(session, "(setvar \"CANNOSCALE\" \"X10\")");
            Assert.Equal("35.0", Value(session, "(cdr (assoc 40 (entget e)))"));
        }

        [Fact]
        public void ArxloadOfAcApp_AnswersItsName()
        {
            Drawn(out CadCommandSession session);

            Assert.Equal("\"AcApp.crx\"", Value(session, "(arxload \"AcApp.crx\")"));
        }
    }
}
