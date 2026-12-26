using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BREAKLINE's Block option: a block of the user's as the break symbol, as AutoCAD 2021 draws it.</summary>
    public partial class ExpressToolsTests
    {
        private const string BreakBlockName = "ZZ";

        // The probe's block: points 2 apart on Defpoints, a zigzag between them and a circle of 0.25, base point (1, 0).
        private static void MakeBreakSymbol(CadCommandSession session)
        {
            Run(session, "(command \"LAYER\" \"M\" \"Defpoints\" \"S\" \"0\" \"\")");
            Run(session, "(command \"POINT\" \"0,0\")", "(command \"CHPROP\" \"L\" \"\" \"LA\" \"Defpoints\" \"\")");
            Run(session, "(command \"POINT\" \"2,0\")", "(command \"CHPROP\" \"L\" \"\" \"LA\" \"Defpoints\" \"\")");
            Run(session, "(command \"PLINE\" \"0,0\" \"0.5,1\" \"1.5,-1\" \"2,0\" \"\")");
            Run(session, "(command \"CIRCLE\" \"1,0\" \"0.25\")");
            Run(session, "(command \"-BLOCK\" \"ZZ\" \"1,0\" \"W\" \"-10,-10\" \"10,10\" \"\")");
        }

        private static double[][] Vertices(DxfPolyline line) =>
            Enumerable
                .Range(0, line.NumberOfVertices)
                .Select(i => line.GetPoint2dAt(i))
                .Select(p => new[] { System.Math.Round(p.X, 6), System.Math.Round(p.Y, 6) })
                .ToArray();

        [Fact]
        public void BreakLine_Block_JoinsItsPiecesIntoTheLine_AndGroupsTheRest()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            MakeBreakSymbol(session);

            Run(session, "BREAKLINE");
            Assert.Contains(session.History, h =>
                h.StartsWith("Block= BRKLINE.DWG, Size= 0.5000, Extension= ", System.StringComparison.Ordinal)
            );
            Assert.Equal("Specify first point for breakline or [Block/Size/Extension]:", session.PromptText);
            Run(session, "Block");
            Assert.Equal("Block or drawing file for the break symbol <BRKLINE.DWG>:", session.PromptText);
            Run(session, BreakBlockName, "Size", "5", "Extension", "1", "0,0", "100,0", Enter);

            Assert.False(session.IsRunning);
            DxfPolyline line = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(
                new[]
                {
                    new[] { -1.0, 0.0 },
                    new[] { 47.5, 0.0 },
                    new[] { 48.75, 2.5 },
                    new[] { 51.25, -2.5 },
                    new[] { 52.5, 0.0 },
                    new[] { 101.0, 0.0 },
                },
                Vertices(line)
            );
            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(50, 0, 0), circle.Center);
            Assert.Equal(0.625, circle.Radius, 9);
            Assert.Empty(All<DxfDBPoint>(document.ModelSpace));
            DxfGroup group = Assert.Single(document.Groups());
            Assert.Equal("BREAKLINE", group.Description);
            Assert.StartsWith("*A", group.Name);
            Assert.Equal(2, group.GetAllEntityIds().Length);
            Assert.True(document.Undo());
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
            Assert.Empty(document.Groups());
            Assert.True(document.Redo());
            Assert.Single(All<DxfPolyline>(document.ModelSpace));
            AssertReopens(document);

            // The name is kept for the next one, turned with the line.
            Run(session, "BREAKLINE", "0,0", "0,100", Enter);
            DxfPolyline upright = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(new[] { -2.5, 48.75 }, Vertices(upright)[2]);
        }

        [Fact]
        public void BreakLine_Block_RefusesOneWithoutTwoDefpoints_AndTakesAFile()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(command \"LINE\" \"0,0\" \"1,0\" \"\")");
            Run(session, "(command \"-BLOCK\" \"BARE\" \"0,0\" \"L\" \"\")");

            Run(session, "BREAKLINE", "Block", "NOSUCH");
            Assert.Contains("Cannot find block NOSUCH.", session.History);
            Run(session, "BARE", "0,0");
            Assert.Contains(
                "That block cannot be a break symbol: it needs two points apart on the layer Defpoints.",
                session.History
            );
            Assert.Equal("Block or drawing file for the break symbol <BARE>:", session.PromptText);
            Run(session, "BRKLINE.DWG", "100,0", Enter);
            Assert.Equal(6, All<DxfPolyline>(document.ModelSpace).Single().NumberOfVertices);
            Assert.Empty(document.Groups());

            // A drawing file, taken in as a block of its name.
            string file = Path.Combine(Path.GetTempPath(), "c9sym" + System.Guid.NewGuid().ToString("N") + ".dxf");
            CadDocument symbol = Blank();
            MakeBreakSymbol(Session(symbol));
            var source = (DxfBlockTableRecord)symbol.Database.BlockTable[BreakBlockName];
            var drawing = Blank();

            foreach (DxfEntity entity in source)
            {
                var copy = (DxfEntity)entity.Clone();
                drawing.Database.ModelSpace.AppendEntity(copy);
            }

            File.WriteAllText(file, drawing.Database.ToText());

            try
            {
                Run(
                    session,
                    "BREAKLINE",
                    "Block",
                    "SYM=" + file,
                    "Size",
                    "5",
                    "Extension",
                    "0",
                    "0,20",
                    "100,20",
                    Enter
                );
                Assert.True(document.Database.BlockTable.Has("SYM"));
                Assert.Equal(2, All<DxfPolyline>(document.ModelSpace).Count);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
