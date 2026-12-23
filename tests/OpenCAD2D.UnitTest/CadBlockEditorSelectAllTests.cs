using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public class CadBlockEditorSelectAllTests
    {
        /// <summary>A block of one line 900 by nought, a parameter Width over it and a stretch of Width, open in the Block Editor.</summary>
        private static CadCommandSession Editor(bool visibility = false)
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(900, 0, 0),
                -90,
                null
            );
            block.AddStretchAction(width, new GeoPoint2(850, -10), new GeoPoint2(950, 60), block);

            if (visibility)
            {
                block.AddVisibilityParameter(
                    "Vis",
                    "",
                    new GeoPoint3(0, 200, 0),
                    new[] { new DxfBlockVisibilityState("One", block.ToList()) }
                );
            }

            CadDocument document = CadDocument.From(database, "door.dxf");
            document.OpenBlockEditor("DOOR");
            return new CadCommandSession(document);
        }

        private static void Type(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.Feed(line);
            }
        }

        private static System.Collections.Generic.IEnumerable<DxfLine> Lines(CadCommandSession session) =>
            session.Document.Database.BlockTable["DOOR"].OfType<DxfLine>();

        [Fact]
        public void EraseAllTakesTheParametersAndActionsToo()
        {
            CadCommandSession session = Editor();
            Assert.Equal(2, session.Document.BlockEditor.Elements.Count);

            Type(session, "ERASE", "ALL", "");

            Assert.Empty(session.Document.BlockEditor.Elements);
            Assert.Empty(Lines(session));
        }

        [Fact]
        public void SelectAllCountsTheParametersAndActions()
        {
            CadCommandSession session = Editor();

            Type(session, "SELECT", "ALL", "");

            Assert.Contains(session.History, l => l.Contains("3 found"));
        }

        [Theory]
        [InlineData("(sslength (ssget \"A\"))", "3")]
        [InlineData("(sslength (ssget \"A\" '((0 . \"LINE\"))))", "1")]
        public void LispsSsgetAllOfTheSpaceHoldsTheParametersAndActions(string expression, string count)
        {
            CadCommandSession session = Editor();

            Type(session, expression);

            Assert.Equal(count, session.History.Last());
        }

        [Theory]
        [InlineData("BVHIDE", "ALL")]
        [InlineData("BVHIDE", "PICK")]
        [InlineData("BVSHOW", "ALL")]
        public void HidingAndShowingObjectsLeavesParametersAndActionsOut(string command, string how)
        {
            CadCommandSession session = Editor(visibility: true);
            var picked = how == "PICK" ? new[] { "450,-90", "451,-89", "450,0" } : new[] { "ALL" };

            Type(session, command);
            Type(session, picked);
            Type(session, "", "Current");

            Assert.Contains(session.History, l => l.Contains("1 found"));
            Assert.DoesNotContain(session.History, l => l.Contains("is not in the block"));
            Assert.Equal(command == "BVSHOW", Lines(session).Single().Visible);
        }

        [Theory]
        [InlineData("-1000,-1000", "2000,1000")]
        [InlineData("2000,1000", "-1000,-1000")]
        public void AWindowAndThePreviousSetTakeObjectsAlone(string first, string second)
        {
            CadCommandSession session = Editor();

            Type(session, "SELECT", first, second, "");
            Type(session, "PICKFIRST", "0", "SELECT", "Previous", "");

            Assert.Equal(2, session.History.Count(l => l.Contains("1 found")));
            Assert.DoesNotContain(session.History, l => l.Contains("3 found"));
        }

        [Theory]
        [InlineData("MOVE", 1, 2)]
        [InlineData("COPY", 2, 4)]
        public void MoveAndCopyOfAll_TakeTheObjectsAndTheParametersAndActions(string command, int lines, int elements)
        {
            CadCommandSession session = Editor();

            Type(session, command, "ALL", "", "0,0", "0,100", "");

            // As AutoCAD 2021's: the line, the parameter and the action are moved or copied together.
            Assert.Equal(lines, Lines(session).Count());
            Assert.Contains(Lines(session), l => l.StartPoint.Y == 100.0);
            Assert.Equal(elements, session.Document.BlockEditor.Elements.Count);
        }
    }
}
