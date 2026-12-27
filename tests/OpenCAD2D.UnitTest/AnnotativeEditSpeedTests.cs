using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>An edit of an object in a drawing of many entities takes no time for the entities it does not touch.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class AnnotativeEditSpeedTests
    {
        // The clipped viewports were looked for in every space after every edit: 300 entmods in a drawing of 24,000 entities
        // took seconds, and about 150 ms once a space of no viewport was not walked again.
        [Fact]
        [Trait("Category", "Timing")]
        public void ThreeHundredEntmodsOfAnnotativeTexts_AmongTwentyFourThousandEntities()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(progn (repeat 8000 (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))) (entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"A\"))) (entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"A\")))) (princ))"
            );
            Run(
                session,
                "(progn (command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"A\" \"X2\" \"1:2\" \"E\") (setvar \"CANNOSCALE\" \"X10\") (setq all (ssadd)) (command \"-STYLE\" \"A1\" \"txt\" \"A\" \"Y\" \"N\" \"2.5\" \"1\" \"0\" \"N\" \"N\" \"N\") (repeat 300 (command \"-TEXT\" \"0,0\" \"0\" \"Plate\") (command \"-OBJECTSCALE\" (entlast) \"\" \"A\" \"X2\" \"\") (ssadd (entlast) all)) (setvar \"CANNOSCALE\" \"X2\") (princ))"
            );
            var watch = Stopwatch.StartNew();
            Run(
                session,
                "(progn (setq i 0) (repeat (sslength all) (setq e (ssname all i) i (1+ i)) (entmod (subst '(1 . \"Plate2\") (assoc 1 (entget e)) (entget e)))) (princ))"
            );
            watch.Stop();

            Assert.Equal(300, document.Database.ModelSpace.OfType<DxfDBText>().Count(t => t.TextString == "Plate2"));
            Assert.InRange(watch.Elapsed.TotalMilliseconds, 0.0, 900.0);
        }

        // A viewport clipped after edits, and one erased, are found: the viewports of a space are read again when it changes.
        [Fact]
        public void AViewportClippedBetweenEdits_StillFollowsItsBoundary()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(progn (setvar \"TILEMODE\" 0) (command \"CIRCLE\" \"100,100\" \"50\") (setq c1 (entlast)) (command \"CIRCLE\" \"300,100\" \"50\") (setq c2 (entlast)) (command \"MVIEW\" \"O\" c1) (princ))"
            );
            Run(session, "(progn (entmod (subst (cons 40 60.0) (assoc 40 (entget c1)) (entget c1))) (princ))");
            DxfViewport first = document.CurrentSpace.Layout.GetViewports().Single(v => v.NonRectClipEntity != null);
            Assert.Equal(120.0, first.Width, 6);

            Run(session, "(progn (command \"MVIEW\" \"O\" c2) (princ))");
            Run(session, "(progn (entmod (subst (cons 40 40.0) (assoc 40 (entget c2)) (entget c2))) (princ))");

            DxfViewport second = document
                .CurrentSpace.Layout.GetViewports()
                .Single(v => v.NonRectClipEntity != null && v.Handle != first.Handle);
            Assert.Equal(80.0, second.Width, 6);
        }
    }
}
