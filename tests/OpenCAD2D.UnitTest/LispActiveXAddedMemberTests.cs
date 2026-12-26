using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the objects ActiveX adds are read and filled by, and MOCORO's eXit typed.</summary>
    public class LispActiveXAddedMemberTests
    {
        private const string ModelSpace =
            "(progn (vl-load-com) (setq ms (vla-get-ModelSpace (vla-get-ActiveDocument (vlax-get-acad-object)))) (princ))";

        private static CadCommandSession Start(out CadDocument document)
        {
            document = CadDocument.From(CadTemplate.CreateMetric(), "c9.dxf");
            CadCommandSession session = Session(document);
            Run(session, ModelSpace);
            return session;
        }

        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, "(strcat \"<\" (vl-princ-to-string " + expression + ") \">\")");
            return session.History[session.History.Count - 1].Trim('"');
        }

        [Fact]
        public void ATableAddedIsReadAndFilled_AndUTakesACellBack()
        {
            CadCommandSession session = Start(out CadDocument document);
            Run(session, "(progn (setq o (vla-AddTable ms (vlax-3d-point 0 0) 3 4 5.0 20.0)) (princ))");

            Assert.Equal("<3>", Value(session, "(vla-get-Rows o)"));
            Assert.Equal("<4>", Value(session, "(vla-get-Columns o)"));
            Run(session, "(progn (vla-SetText o 1 2 \"Parts\") (princ))");
            Assert.Equal("<Parts>", Value(session, "(vla-GetText o 1 2)"));
            Assert.Equal("Parts", All<DxfTable>(document.ModelSpace).Single().TextString(1, 2));
            Run(session, "(vla-SetText o 3 0 \"x\")");
            Assert.Contains(session.History, h => h.Contains("Invalid argument") || h.Contains("no cell"));
            AssertReopens(document);
        }

        [Theory]
        [InlineData(
            "(vla-AddDimAngular ms (vlax-3d-point 0 0) (vlax-3d-point 10 0) (vlax-3d-point 0 10) (vlax-3d-point 7 7))",
            "<1.5708>"
        )]
        [InlineData("(vla-AddDimOrdinate ms (vlax-3d-point 10 10) (vlax-3d-point 10 20) :vlax-true)", "<10.0>")]
        [InlineData(
            "(vla-AddDimArc ms (vlax-3d-point 0 0) (vlax-3d-point 10 0) (vlax-3d-point 0 10) (vlax-3d-point 12 12))",
            "<15.708>"
        )]
        public void AnAddedDimensionGivesItsMeasurement(string add, string expected)
        {
            CadCommandSession session = Start(out _);
            Run(session, "(progn (setq o " + add + ") (princ))");
            Assert.Equal(expected, Value(session, "(vla-get-Measurement o)"));
        }

        [Fact]
        public void AJoggedRadiusDimensionGivesItsMeasurement()
        {
            CadCommandSession session = Start(out _);
            Run(session, "(progn (command \"CIRCLE\" \"0,0\" \"5\") (setq c (entlast)) (princ))");
            Run(session, "(command \"DIMJOGGED\" (list c (list 5.0 0.0 0.0)) \"10,10\" \"8,8\" \"6,6\")");
            Run(session, "(progn (setq o (vlax-ename->vla-object (entlast))) (princ))");
            Assert.Equal("<5.0>", Value(session, "(vla-get-Measurement o)"));
        }

        [Fact]
        public void AnAddedHatchCountsItsLoops()
        {
            CadCommandSession session = Start(out _);
            Run(
                session,
                "(progn (command \"CIRCLE\" \"0,0\" \"5\") (setq c (entlast)) (setq o (vla-AddHatch ms 1 \"ANSI31\" :vlax-true)) (princ))"
            );
            Assert.Equal("<0>", Value(session, "(vla-get-NumberOfLoops o)"));
            Run(
                session,
                "(progn (setq s (vlax-make-safearray vlax-vbObject (cons 0 0))) "
                    + "(vlax-safearray-put-element s 0 (vlax-ename->vla-object c)) (vla-AppendOuterLoop o s) (princ))"
            );
            Assert.Equal("<1>", Value(session, "(vla-get-NumberOfLoops o)"));

            // A circle of radius 5.
            Assert.Equal("<78.5398>", Value(session, "(vla-get-Area o)"));
        }

        [Theory]
        [InlineData("eXit")]
        [InlineData("_eXit")]
        [InlineData("X")]
        public void Mocoro_EndsOnItsDefaultTyped(string word)
        {
            CadCommandSession session = Start(out _);
            Run(session, "(progn (command \"LINE\" \"0,0\" \"10,0\" \"\") (setq l (entlast)) (princ))");
            Run(session, "(command \"MOCORO\" l \"\" \"0,0\" \"Move\" \"5,5\" \"" + word + "\")");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid option keyword.", session.History);
        }
    }
}
