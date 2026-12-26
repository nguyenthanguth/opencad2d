using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entget</c> and <c>entmod</c> of annotative objects made at 1:10 and shown at 1:2, as AutoCAD 2021 has them
    /// (accoreconsole): the groups of the current scale are read and written, a height given there counts at every scale, and
    /// a list given back unchanged changes nothing.
    /// </summary>
    public class AnnotativeScaleEntityListTests
    {
        private static CadDocument Scaled(string make, out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(
                session,
                "(progn (command \"-STYLE\" \"A1\" \"txt\" \"A\" \"Y\" \"N\" \"2.5\" \"1\" \"0\" \"N\" \"N\" \"N\") "
                    + "(command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"A\" \"X2\" \"1:2\" \"E\") (setvar \"CANNOSCALE\" \"X10\") (princ))",
                make,
                "(progn (setq e (entlast)) (command \"-OBJECTSCALE\" e \"\" \"A\" \"X2\" \"\") (princ))"
            );
            return document;
        }

        private const string TextMade = "(command \"-TEXT\" \"0,0\" \"0\" \"Plate\")";
        private const string MTextMade = "(command \"-MTEXT\" \"0,100\" \"100,80\" \"WORLD\" \"\")";
        private const string InsertMade =
            "(progn (command \"LINE\" \"0,0\" \"5,0\" \"\") (command \"-BLOCK\" \"BA\" \"A\" \"Y\" \"N\" \"0,0\" (entlast) \"\") "
            + "(command \"-INSERT\" \"BA\" \"500,0\" \"1\" \"1\" \"0\") (princ))";
        private const string AttdefMade = "(command \"-ATTDEF\" \"\" \"TAG1\" \"Prompt\" \"DEF\" \"0,300\" \"0\")";
        private const string LeaderMade =
            "(progn (command \"MLEADER\" \"600,100\" \"700,200\" \"NOTE\") (command \"CHPROP\" (entlast) \"\" \"A\" \"Y\" \"\") (princ))";

        private static void At(CadCommandSession session, string scale) =>
            Run(session, "(progn (setvar \"CANNOSCALE\" \"" + scale + "\") (princ))");

        private static string Value(CadCommandSession session, int code)
        {
            Run(session, "(vl-prin1-to-string (cdr (assoc " + code + " (entget e))))");
            return session.History.Last();
        }

        private static void Put(CadCommandSession session, int code, string value) =>
            Run(
                session,
                "(progn (setq l (entget e)) (setq l (subst (cons "
                    + code
                    + " "
                    + value
                    + ") (assoc "
                    + code
                    + " l) l)) (entmod l) (princ))"
            );

        [Theory]
        [InlineData(TextMade, 40, "5.0", "25.0")]
        [InlineData(MTextMade, 40, "5.0", "25.0")]
        [InlineData(MTextMade, 41, "20.0", "100.0")]
        [InlineData(AttdefMade, 40, "5.0", "25.0")]
        [InlineData(InsertMade, 41, "2.0", "10.0")]
        [InlineData(LeaderMade, 40, "2.0", "1.0")]
        public void Entget_ListsWhatTheCurrentScaleShows(string make, int code, string atHalf, string atTenth)
        {
            Scaled(make, out CadCommandSession session);
            string first = Value(session, code);

            At(session, "X2");

            Assert.Equal("\"" + atHalf + "\"", Value(session, code));
            At(session, "X10");
            Assert.Equal("\"" + atTenth + "\"", first);
            Assert.Equal(first, Value(session, code));
        }

        [Theory]
        [InlineData(TextMade)]
        [InlineData(MTextMade)]
        [InlineData(InsertMade)]
        [InlineData(AttdefMade)]
        [InlineData(LeaderMade)]
        public void Entmod_OfTheListAsItIs_ChangesNothing_AtEitherScale(string make)
        {
            CadDocument document = Scaled(make, out CadCommandSession session);

            foreach (string scale in new[] { "X2", "X10" })
            {
                At(session, scale);
                string before = document.Database.ToText();

                Run(session, "(progn (entmod (entget e)) (princ))");

                Assert.Equal(before, document.Database.ToText());
            }
        }

        [Theory]
        [InlineData(TextMade, 10, "'(7.0 7.0 0.0)", "(7.0 7.0 0.0)")]
        [InlineData(TextMade, 50, "0.5", "0.5")]
        [InlineData(MTextMade, 10, "'(7.0 107.0 0.0)", "(7.0 107.0 0.0)")]
        [InlineData(MTextMade, 71, "5", "5")]
        [InlineData(AttdefMade, 10, "'(7.0 307.0 0.0)", "(7.0 307.0 0.0)")]
        [InlineData(InsertMade, 10, "'(507.0 7.0 0.0)", "(507.0 7.0 0.0)")]
        [InlineData(InsertMade, 41, "3.0", "3.0")]
        [InlineData(LeaderMade, 40, "3.0", "3.0")]
        [InlineData(LeaderMade, 304, "\"XY\"", "\"XY\"")]
        public void Entmod_AtTheOtherScale_ChangesThatScaleAlone(string make, int code, string value, string listed)
        {
            CadDocument document = Scaled(make, out CadCommandSession session);
            string tenth = Value(session, code);
            At(session, "X2");
            string half = Value(session, code);

            Run(session, "UNDO", "M");
            Put(session, code, value);

            string expected = listed.StartsWith("\"") ? "\"\\\"" + listed.Trim('"') + "\\\"\"" : "\"" + listed + "\"";
            Assert.Equal(expected, Value(session, code));
            At(session, "X10");
            Assert.Equal(tenth, Value(session, code));

            Run(session, "UNDO", "B");
            At(session, "X2");
            Assert.Equal(half, Value(session, code));
            AssertReopens(document);
        }

        [Theory]
        [InlineData(TextMade)]
        [InlineData(MTextMade)]
        [InlineData(AttdefMade)]
        public void AHeightGivenAtTheOtherScale_CountsAtEveryScale(string make)
        {
            Scaled(make, out CadCommandSession session);
            At(session, "X2");

            Put(session, 40, "7.0");

            Assert.Equal("\"7.0\"", Value(session, 40));
            At(session, "X10");
            Assert.Equal("\"35.0\"", Value(session, 40));
        }

        [Fact]
        public void AWidthGivenAnMTextGoesToTheScalesContext_AndTheListKeepsTheRecords()
        {
            CadDocument document = Scaled(MTextMade, out CadCommandSession session);
            At(session, "X2");

            Put(session, 41, "30.0");

            // AutoCAD 2021 writes 40 of the context of 1:2 and lists the width of the record at that scale.
            Assert.Equal("\"20.0\"", Value(session, 41));
            DxfMText text = All<DxfMText>(document.ModelSpace).Single();
            Assert.Equal(100.0, text.Width, 9);
            Assert.Contains(CadCommands.ReadAnnotationScaleContexts(text), c =>
                !c.IsDefault
                && CadCommands.ReadContextValues(c.Item, "AcDbAnnotScaleObjectContextData", new[] { 40 })[40] == "30"
            );
        }

        [Fact]
        public void Entmod_OfAnInsertAtItsDefaultScale_MovesWhatThatScaleDraws()
        {
            CadDocument document = Scaled(InsertMade, out CadCommandSession session);

            Put(session, 10, "'(507.0 7.0 0.0)");

            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();
            CadCommands.AnnotationScaleContextInfo own = CadCommands
                .ReadAnnotationScaleContexts(insert)
                .Single(c => c.IsDefault);
            Assert.Equal(
                "507",
                CadCommands.ReadContextValues(own.Item, "AcDbAnnotScaleObjectContextData", new[] { 10 })[10]
            );
        }

        [Fact]
        public void AHatchsLinesAreThoseOfTheCurrentScale_AndAnAngleOfThemIsWrittenThereAlone()
        {
            Scaled(
                "(progn (command \"CIRCLE\" \"300,0\" \"50\") (command \"-HATCH\" \"AN\" \"Y\" \"P\" \"ANSI31\" \"1\" \"0\" \"300,0\" \"\") (princ))",
                out CadCommandSession session
            );
            string tenth = Value(session, 53);
            At(session, "X2");

            Put(session, 53, "0.5");

            Assert.Equal("\"0.5\"", Value(session, 53));
            At(session, "X10");
            Assert.Equal(tenth, Value(session, 53));
        }

        // AutoCAD 2021 saves a hatch's record with the lines of the scale current then, as the palette writes it here.
        [Fact]
        public void AHatchWhoseRecordHoldsAnotherScalesLines_ListsThoseOfTheCurrentScale()
        {
            CadDocument document = Scaled(
                "(progn (command \"CIRCLE\" \"300,0\" \"50\") (command \"-HATCH\" \"AN\" \"Y\" \"P\" \"ANSI31\" \"1\" \"0\" \"300,0\" \"\") (princ))",
                out CadCommandSession session
            );
            At(session, "X2");
            DxfHatch hatch = All<DxfHatch>(document.ModelSpace).Single();
            CadPropertyEditor.Set(document, new[] { hatch.Handle }, "Scale", "2");
            double half = double.Parse(Value(session, 45).Trim('"'), System.Globalization.CultureInfo.InvariantCulture);

            At(session, "X10");
            double tenth = double.Parse(
                Value(session, 45).Trim('"'),
                System.Globalization.CultureInfo.InvariantCulture
            );

            Assert.Equal(5.0 * half, tenth, 4);
            Run(session, "(progn (entmod (entget e)) (princ))");
            At(session, "X2");
            Assert.Equal(
                half,
                double.Parse(Value(session, 45).Trim('"'), System.Globalization.CultureInfo.InvariantCulture)
            );
        }
    }
}
