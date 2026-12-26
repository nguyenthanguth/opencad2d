using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary><c>entmod</c> of an annotative text whose current scale is its default one, as AutoCAD 2021 does.</summary>
    public class AnnotativeEntmodFitTests
    {
        private static readonly string Scales =
            "(progn (command \"-STYLE\" \"A1\" \"txt\" \"A\" \"Y\" \"N\" \"2.5\" \"1\" \"0\" \"N\" \"N\" \"N\") "
            + "(command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"A\" \"X2\" \"1:2\" \"E\") (setvar \"CANNOSCALE\" \"X10\") (princ))";

        [Theory]
        [InlineData("(command \"-TEXT\" \"0,0\" \"2.5\" \"0\" \"Plate\")")]
        [InlineData("(command \"-ATTDEF\" \"\" \"TAG1\" \"Prompt\" \"Default\" \"0,0\" \"0\")")]
        public void Entmod_ToFit_PlacesTheTextAtTheCurrentScale_AndLeavesTheOtherScales(string make)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, Scales, make);
            Run(session, "(progn (setq e (entlast)) (command \"-OBJECTSCALE\" e \"\" \"A\" \"X2\" \"\") (princ))");
            Run(
                session,
                "(progn (setq l (entget e)) (setq l (subst '(72 . 5) (assoc 72 l) l)) "
                    + "(setq l (subst '(10 0.0 0.0 0.0) (assoc 10 l) l)) (setq l (subst '(11 300.0 0.0 0.0) (assoc 11 l) l)) (entmod l) (princ))"
            );

            DxfDBText text = All<DxfDBText>(document.ModelSpace).Single();
            DxfDBText shown = CadCommands.ShownText(document, text);
            Assert.Equal(DxfTextHorizontalMode.TextFit, shown.HorizontalMode);
            Near(new GeoPoint3(300, 0, 0), shown.AlignmentPoint);
            Assert.Equal(text.WidthFactor, shown.WidthFactor, 9);
            Assert.NotEqual(1.0, shown.WidthFactor, 3);

            Run(session, "(setvar \"CANNOSCALE\" \"X2\")");
            Assert.Equal(DxfTextHorizontalMode.TextLeft, CadCommands.ShownText(document, text).HorizontalMode);

            Run(session, "U");
            Run(session, "(setvar \"CANNOSCALE\" \"X10\")");
            Assert.Equal(
                DxfTextHorizontalMode.TextLeft,
                CadCommands.ShownText(document, All<DxfDBText>(document.ModelSpace).Single()).HorizontalMode
            );
            AssertReopens(document);
        }
    }
}
