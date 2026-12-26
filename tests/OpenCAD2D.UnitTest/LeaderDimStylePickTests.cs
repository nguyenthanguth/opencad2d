using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Dim style of a leader picked in the palette, and the unit lists in AutoCAD's spellings. A leader keeps its
    /// overrides: AutoCAD 2021's ARX, setting DimensionStyle, keeps a leader's and drops a dimension's (measured).
    /// </summary>
    public class LeaderDimStylePickTests
    {
        [Theory]
        [InlineData("Standard")]
        [InlineData("OTHER")]
        public void AStylePicked_LeavesTheLeaderItsOverrides(string style)
        {
            var database = new DxfDatabase("AC1027");
            database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "OTHER" });
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 0, 0));
            leader.AppendVertex(new GeoPoint3(10, 10, 0));
            database.ModelSpace.AppendEntity(leader);
            leader.DimensionStyleName = "Standard";
            CadDocument document = CadDocument.From(database, "leader.dxf");
            string[] handles = { leader.Handle };
            Assert.True(CadPropertyEditor.Set(document, handles, "Arrow size", "5").Succeeded);
            Assert.Equal(5.0, leader.Dimasz, 9);

            Assert.True(CadPropertyEditor.Set(document, handles, "Dim style", style).Succeeded);

            var after = (DxfLeader)document.FindEntity(handles[0]);
            Assert.Equal(style, after.DimensionStyleName);
            Assert.Equal(5.0, after.Dimasz, 9);
        }

        [Fact]
        public void TheAlternateFormatsAreSpelledAsAutoCadsAndTheOldSpellingsAreStillTaken()
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "units.dxf");
            EditingDrawings.Run(
                EditingDrawings.Session(document),
                "DIMLINEAR",
                EditingDrawings.P(0, 0),
                EditingDrawings.P(10, 0),
                EditingDrawings.P(5, 4)
            );
            string[] handles = { database.ModelSpace.OfType<DxfDimension>().Single().Handle };
            Assert.True(CadPropertyEditor.Set(document, handles, "Alt enabled", "On").Succeeded);

            foreach (
                (string typed, string shown) in new[]
                {
                    ("Architectural (Stacked)", "Architectural (Stacked)"),
                    ("Fractional stacked", "Fractional (Stacked)"),
                    ("architectural stacked", "Architectural (Stacked)"),
                }
            )
            {
                Assert.True(CadPropertyEditor.Set(document, handles, "Alt format", typed).Succeeded);
                CadPropertyRow row = CadProperties
                    .Describe(document, null, handles)
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Alt format");
                Assert.Equal(shown, row.Value);
            }
        }
    }
}
