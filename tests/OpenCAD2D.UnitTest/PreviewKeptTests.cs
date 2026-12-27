using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A preview is made once for a cursor that stands still, however often the canvas is drawn again, and anew for another
    /// cursor, view, drawing or answer.
    /// </summary>
    public sealed class PreviewKeptTests
    {
        private static CadPreview CircleAt(CadCommandSession session)
        {
            Run(session, "CIRCLE", P(0, 0));
            return session.Prompt.Preview;
        }

        [Fact]
        public void TheSameCursorIsGivenTheSameItems()
        {
            CadPreview preview = CircleAt(Session(Blank()));

            var first = preview.Items(P(10, 0));

            Assert.NotEmpty(first);
            Assert.Same(first, preview.Items(P(10, 0)));
            Assert.NotSame(first, preview.Items(P(11, 0)));
        }

        [Fact]
        public void AChangeOfTheDrawingMakesThePreviewAnew()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadPreview preview = CircleAt(session);
            var first = preview.Items(P(10, 0));

            document.ApplyEdit("layer", new[] { new CadEditRecord(CadEditRecordKind.Added, null) }, s => { });

            Assert.NotSame(first, preview.Items(P(10, 0)));
        }

        [Fact]
        public void AZoomMakesThePreviewAnew()
        {
            CadCommandSession session = Session(Blank());
            session.View = new CadView(800, 600);
            CadPreview preview = CircleAt(session);
            var first = preview.Items(P(10, 0));

            session.View.Resize(400, 300);

            Assert.NotSame(first, preview.Items(P(10, 0)));
        }

        [Fact]
        public void TheCopiesOfAMoveAreKeptTooAndShiftIsAnswered()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(document);
            Run(session, "ROTATE", new[] { line.Handle }, Enter, P(0, 0));
            CadPreview preview = session.Prompt.Preview;

            var first = preview.Moves(P(5, 5));

            Assert.Single(first);
            Assert.Same(first, preview.Moves(P(5, 5)));
            preview.Shift = true;
            Assert.NotSame(first, preview.Moves(P(5, 5)));
        }

        [Fact]
        public void AHatchSettingWrittenByTheTabMakesThePreviewAnew()
        {
            CadDocument document = Blank();
            CadPreview preview = CircleAt(Session(document));
            var first = preview.Items(P(10, 0));

            document.HatchSettings.Scale = 2.0;

            Assert.NotSame(first, preview.Items(P(10, 0)));
        }
    }
}
