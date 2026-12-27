using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A loop of <c>entmod</c> over the lines of a block definition, and one of a layer, on a plan of 300 000 lines with a block
    /// of 1 000 lines placed 10 times and 100 lines on a layer B: each write to a block definition or to a layer record was a
    /// plain change of a table, which dropped the index of handles and drew every space again at the next frame (0.2 s here
    /// after each edit, 3 s on a plan of 309 134 objects). Now the references to the block are drawn again, or the entities on
    /// the layers that draw otherwise, and the handle index and the list of the 300 000 lines are kept. The frame is the display
    /// list and the pick index of model space, as the canvas asks them; the plan is built and drawn before the clock starts. 1 000
    /// edits of the block and the frame took 54 s and take 0.26 s; an edit of a layer and the frame 0.43 s and 0.12 s.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Sp02LispBlockEntmodSpeedTests : IDisposable
    {
        private const int Lines = 300000;
        private const int BlockLines = 1000;

        public void Dispose() => WaitingRoutines.EndAll();

        internal static CadCommandSession Drawn()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "B", ColorIndex = 3 });
            var block = new DxfBlockTableRecord { Name = "BLK", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);

            for (int i = 0; i < BlockLines; i++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 5, 0)));
            }

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0 + 1000.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 1003.0, 0)
                    )
                );
            }

            for (int i = 0; i < 100; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 10.0, -50, 0), new GeoPoint3(i * 10.0 + 8.0, -45, 0)) { Layer = "B" }
                );
            }

            for (int i = 0; i < 10; i++)
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(i * 1200.0, 0, 0), block));
            }

            // Saved and opened again, as a user's drawing is: the first undo state of one made in code is not what is timed.
            var saved = new MemoryStream();
            db.Save(saved);
            saved.Position = 0;
            CadDocument document = CadDocument.From(DxfDatabase.Open(saved), "sp02.dxf");
            Frame(document);
            return Session(document);
        }

        internal static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        internal static void ChangeTheBlockLines(CadCommandSession session)
        {
            Assert.Equal(
                BlockLines.ToString(),
                Value(
                    session,
                    "(progn (setq e (entnext (tblobjname \"BLOCK\" \"BLK\")) i 0)"
                        + " (while (and e (< i "
                        + BlockLines
                        + ")) (entmod (list (cons -1 e) '(62 . 1))) (setq i (1+ i) e (entnext e))) i)"
                )
            );
            Frame(session.Document);
        }

        internal static void ChangeTheLayerColour(CadCommandSession session)
        {
            Value(session, "(setq d (entget (tblobjname \"LAYER\" \"B\")))");
            Assert.NotEqual("nil", Value(session, "(entmod (subst (cons 62 1) (assoc 62 d) d))"));
            Frame(session.Document);
        }

        [Fact]
        public void ThousandEntmodsOfTheLinesOfABlockDefinition_AndTheFrameAfter_DoNotDrawThe300000LinesAgain() =>
            SpeedGuard.AssertWithin(1.0, Drawn, ChangeTheBlockLines);

        [Fact]
        public void AnEntmodOfALayersColour_AndTheFrameAfter_DoNotDrawTheLinesOfTheOtherLayersAgain() =>
            SpeedGuard.AssertWithin(0.3, Drawn, ChangeTheLayerColour);
    }
}
