using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>MOCORO, the Express Tools command: one selection moved, copied, rotated and scaled, one undo step each.</summary>
    public class MocoroTests
    {
        private static DxfLine Line(CadDocument document)
        {
            var line = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0));
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, line));
            return line;
        }

        [Fact]
        public void Mocoro_MovesRotatesAndScalesFromTheBase_EachOneUndoStep()
        {
            CadDocument document = Blank();
            DxfLine line = Line(document);
            CadCommandSession session = Session(document);

            Run(session, "MOCORO", new[] { line.Handle }, Enter);
            Assert.Equal("Base point:", session.PromptText);
            Run(session, "10,0");
            Assert.Equal("Enter an option [Move/Copy/Rotate/Scale/Base/Undo] <eXit>:", session.PromptText);
            Run(session, "Move");
            Assert.Equal("Second point of displacement:", session.PromptText);
            Run(session, "10,5", "Rotate");
            Assert.Equal("Second Point or Rotation angle:", session.PromptText);
            Run(session, "90", "Scale");
            Assert.Equal("Second Point or Scale factor:", session.PromptText);
            Run(session, "2", Enter);

            Assert.False(session.IsRunning);
            Near(new GeoPoint3(10, 5, 0), line.StartPoint);
            Near(new GeoPoint3(10, 25, 0), line.EndPoint);
            AssertReopens(document);
            Assert.True(document.Undo());
            Near(new GeoPoint3(10, 15, 0), ((DxfLine)document.FindEntity(line.Handle)).EndPoint);
            Assert.True(document.Undo());
            Near(new GeoPoint3(20, 5, 0), ((DxfLine)document.FindEntity(line.Handle)).EndPoint);
            Assert.True(document.Undo());
            Near(new GeoPoint3(20, 0, 0), ((DxfLine)document.FindEntity(line.Handle)).EndPoint);
        }

        [Fact]
        public void Mocoro_CopiesAgainAndAgain_UndoTakesTheLastStepBack()
        {
            CadDocument document = Blank();
            DxfLine line = Line(document);
            CadCommandSession session = Session(document);

            Run(session, "MOCORO", new[] { line.Handle }, Enter, "10,0", "Copy", "10,10", "10,20", "U", "10,30", Enter);
            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);
            Run(session, "U", "Base", "0,0", "M", "0,1", "U", "R", "180", Enter);

            var ends = All<DxfLine>(document.ModelSpace).Select(l => l.StartPoint.Y).OrderBy(y => y).ToArray();
            Assert.Equal(2, ends.Length);
            // The line selected turned a half round about (0, 0): the move by (0, 1) was taken back.
            Near(new GeoPoint3(-10, 0, 0), ((DxfLine)document.FindEntity(line.Handle)).StartPoint);
        }

        [Fact]
        public void Mocoro_RunsFromAutoLisp_AndEscEndsIt()
        {
            CadDocument document = Blank();
            DxfLine line = Line(document);
            CadCommandSession session = Session(document);

            Run(session, "(command \"MOCORO\" (ssget \"X\") \"\" \"10,0\" \"M\" \"10,7\" \"\")");
            Near(new GeoPoint3(10, 7, 0), line.StartPoint);
            Run(session, "MOCORO", new[] { line.Handle }, Enter, "0,0", "S", Esc);
            Near(new GeoPoint3(10, 7, 0), line.StartPoint);
            Assert.False(session.IsRunning);
        }
    }
}
