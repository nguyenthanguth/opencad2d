using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A table a block was made of with Retain: the table that stays and the block's copy are apart.</summary>
    public class BlockRetainTableTests
    {
        private static string Texts(DxfTable table) =>
            string.Join("|", table.BlockTableRecord.OfType<DxfMText>().Select(t => t.Contents));

        private static string Lines(DxfTable table) =>
            string.Join("|", table.BlockTableRecord.OfType<DxfLine>().Select(l => l.StartPoint + ">" + l.EndPoint));

        [Theory]
        [InlineData("ROTATE", "90")]
        [InlineData("SCALE", "2")]
        public void TurningOrScalingTheTableThatStayed_LeavesTheBlocksTableAsItWas(string command, string by)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TABLE", "3", "2", "10,10");
            session.Escape();
            DxfTable table = All<DxfTable>(document.ModelSpace).Single();
            Pdo1DrawOrderDisplayTests.MakeBlock(session, "B", CadBlockObjectAction.Retain, false, table.Handle);
            DxfTable copy = document.Database.BlockTable["B"].OfType<DxfTable>().Single();
            string before = Lines(copy);

            Run(session, command);
            session.FeedSelection(new[] { table.Handle });
            session.Enter();
            Run(session, "0,0", by);

            Assert.NotEqual(before, Lines(All<DxfTable>(document.ModelSpace).Single()));
            Assert.Equal(before, Lines(copy));
        }

        [Fact]
        public void EditingTheTableThatStayed_LeavesTheBlocksTableAsItWas()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TABLE", "3", "2", "10,10");
            session.Escape();
            DxfTable table = All<DxfTable>(document.ModelSpace).Single();
            Assert.True(CadTableEditor.SetText(document, table.Handle, 0, 0, "BEFORE").Succeeded);

            Pdo1DrawOrderDisplayTests.MakeBlock(session, "B", CadBlockObjectAction.Retain, false, table.Handle);
            DxfTable copy = document.Database.BlockTable["B"].OfType<DxfTable>().Single();
            Assert.Contains("BEFORE", Texts(copy));

            Assert.True(CadTableEditor.SetText(document, table.Handle, 0, 0, "AFTER").Succeeded);

            Assert.Contains("AFTER", Texts(All<DxfTable>(document.ModelSpace).Single()));
            Assert.Contains("BEFORE", Texts(copy));
            Assert.DoesNotContain("AFTER", Texts(copy));
        }
    }
}
