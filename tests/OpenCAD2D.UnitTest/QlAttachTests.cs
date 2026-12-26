using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>QLATTACH, QLATTACHSET and QLDETACHSET, the Express Tools commands: leaders and their annotations.</summary>
    public partial class ExpressToolsTests
    {
        private static DxfLeader Leader(CadDocument document, double x, double y)
        {
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(x, y, 0));
            leader.AppendVertex(new GeoPoint3(x + 10, y + 10, 0));
            return Add(document, leader);
        }

        private static DxfMText Note(CadDocument document, double x, double y) =>
            Add(
                document,
                new DxfMText
                {
                    Contents = "n",
                    Location = new GeoPoint3(x, y, 0),
                    TextHeight = 2.5,
                }
            );

        [Fact]
        public void QlAttach_AndDetach_OneUndoStep()
        {
            CadDocument document = Blank();
            DxfLeader leader = Leader(document, 0, 0);
            DxfMText note = Note(document, 40, 40);
            DxfLine line = Add(document, Line(0, 30, 10, 30));
            CadCommandSession session = Session(document);

            Run(session, "QLATTACH");
            Assert.Equal("Select Leader:", session.PromptText);
            Run(session, P(5, 30));
            Assert.Contains("Wrong object type!", session.History);
            Run(session, "QLATTACH", P(5, 5));
            Assert.Equal("Select Annotation:", session.PromptText);
            Run(session, P(40.5, 39));

            Assert.Same(note, leader.Annotation);
            Assert.Equal("QLATTACH", document.NextUndo.Name);
            AssertReopens(document);

            Run(session, "QLDETACHSET", P(5, 5), Enter);
            Assert.Contains("Number with annotation detached = 1.", session.History);
            Assert.Null(leader.Annotation);
            Assert.True(document.Undo());
            Assert.NotNull(((DxfLeader)document.FindEntity(leader.Handle)).Annotation);
        }

        [Fact]
        public void QlAttachSet_TiesEachLeaderToTheNearestAnnotation()
        {
            CadDocument document = Blank();
            DxfLeader first = Leader(document, 0, 0);
            DxfLeader second = Leader(document, 100, 0);
            DxfMText far = Note(document, 112, 13);
            DxfMText near = Note(document, 12, 13);
            CadCommandSession session = Session(document);

            Run(session, "(command \"QLATTACHSET\" (ssget \"X\") \"\")");

            Assert.Contains("Number of unlocked leaders = 2.", session.History);
            Assert.Contains("Number with annotation attached = 2.", session.History);
            Assert.Same(near, first.Annotation);
            Assert.Same(far, second.Annotation);
        }
    }
}
