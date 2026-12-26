using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public partial class ExpressToolsTests
    {
        // A pick that only adds its copy is taken back by erasing it, one that erases by the savepoint; in either order.
        [Fact]
        public void ExOffset_Undo_TakesBackPicksOfBothKinds()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 100, 0));
            CadCommandSession session = Session(document);
            Run(session, "EXOFFSET", "5", new[] { line.Handle }, Enter, "Multiple");

            Assert.True(session.Feed(new GeoPoint2(50, 10), false, false));
            Assert.True(session.Feed(new GeoPoint2(50, 20), false, true));
            Assert.True(session.Feed(new GeoPoint2(50, 30), false, false));
            Assert.Equal(new[] { 0.0, 10.0, 15.0 }, OffsetHeights(document));

            Run(session, "Undo");
            Assert.Equal(new[] { 0.0, 10.0 }, OffsetHeights(document));
            Run(session, "Undo");
            Assert.Equal(new[] { 0.0, 5.0 }, OffsetHeights(document));
            Run(session, "Undo");
            Assert.Equal(new[] { 0.0 }, OffsetHeights(document));
        }

        // A pick taken back by erasing its copy keeps the handle taken: U and REDO of the command and a save stand it.
        [Fact]
        public void ExOffset_AfterAPickTakenBack_UndoRedoesAndSaves_AndNoHandleIsGivenTwice()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "100,0", Enter);
            string line = document.Database.ModelSpace.Cast<DxfEntity>().Single().Handle;
            Run(session, "EXOFFSET", "5", new[] { line }, Enter, "Multiple");
            Assert.True(session.Feed(new GeoPoint2(50, 10), false, false));
            Run(session, "Undo");
            Assert.True(session.Feed(new GeoPoint2(50, 20), false, false));
            Run(session, Enter, Enter);
            Assert.Equal(new[] { 0.0, 5.0 }, OffsetHeights(document));

            Run(session, "U");
            Assert.Equal(new[] { 0.0 }, OffsetHeights(document));
            Run(session, "REDO");
            Assert.Equal(new[] { 0.0, 5.0 }, OffsetHeights(document));
            Run(session, "LINE", "0,50", "100,50", Enter);

            string[] handles = document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToArray();
            Assert.Equal(3, handles.Distinct().Count());
            AssertReopens(document);
        }
    }

    /// <summary>The picks of EXOFFSET cost what they add, not a copy of the whole drawing each.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ExpressExOffsetPickSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void FourThousandPicksDoNotSaveTheDrawingForEach()
        {
            CadDocument document = Blank();
            DxfLine[] lines = Enumerable
                .Range(0, 4000)
                .Select(i => new DxfLine(new GeoPoint3(0, i * 20, 0), new GeoPoint3(100, i * 20, 0)))
                .ToArray();
            document.ApplyEdit("draw", null, s =>
            {
                foreach (DxfLine line in lines)
                {
                    s.Append(document.ModelSpace, line);
                }
            });
            CadCommandSession session = Session(document);
            Run(session, "EXOFFSET", "5", lines.Select(l => l.Handle).ToArray(), Enter);
            var watch = Stopwatch.StartNew();

            for (int i = 0; i < lines.Length; i++)
            {
                session.Feed(new GeoPoint2(50, 1e7));
            }

            Run(session, Enter);

            // 6 s and more when each pick saved the drawing; under 1 s now.
            Assert.Equal(8000, document.Database.ModelSpace.Count());
            Assert.True(watch.Elapsed.TotalSeconds < 4.0, "Took " + watch.Elapsed);
        }
    }
}
