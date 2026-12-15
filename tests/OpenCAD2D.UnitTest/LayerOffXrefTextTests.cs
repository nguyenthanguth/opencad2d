using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYOFF and LAYFRZ on text in a reference, as AutoCAD 2021 takes a text: anywhere on its box, not at its point alone. A
    /// TEXT "ABCDEF" 50 high at (500, 300) in a drawing grid is 180 across in its default font, so (580, 325), a point on its
    /// words 80 right of where it is placed, picks it (<c>grid|TXT</c>); so does one on a MTEXT 400 wide, and one on a text of
    /// a block inside the reference or in a reference nested in it. A point beside the box, 100 above it, picks no text.
    /// </summary>
    public class LayerOffXrefTextTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layoffxreftext-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffXrefTextTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private string PathOf(string name) => Path.Combine(_folder, "xref", name + ".dxf");

        /// <summary>grid.dxf: a TEXT on TXT at (500, 300), and where asked a MTEXT at (500, 600) or a block T of a text placed on BLK.</summary>
        private string Grid(bool mtext, bool inBlock)
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "TXT" });
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "BLK" });

            if (mtext)
            {
                grid.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Contents = "ABC DEF",
                        Location = new GeoPoint3(500, 600, 0),
                        TextHeight = 50,
                        Width = 400,
                        Layer = "TXT",
                    }
                );
            }
            else if (inBlock)
            {
                var block = new DxfBlockTableRecord { Name = "T" };
                grid.BlockTable.Add(block);
                block.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "ABCDEF",
                        Position = new GeoPoint3(500, 300, 0),
                        Height = 50,
                    }
                );
                grid.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "BLK" });
            }
            else
            {
                grid.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "ABCDEF",
                        Position = new GeoPoint3(500, 300, 0),
                        Height = 50,
                        Layer = "TXT",
                    }
                );
            }

            string file = PathOf("grid");
            grid.Save(file);
            return file;
        }

        private CadDocument Host(string file)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "CUR" });
            string path = Path.Combine(_folder, "plans", "host.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            Assert.True(CadLayerEditor.SetCurrent(document, "HOSTL").Succeeded);
            Run(Session(document), "-XREF", "A", file, P(0, 0), Enter, Enter, Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "CUR").Succeeded);
            return document;
        }

        private static string Off(CadDocument document) =>
            string.Join(
                " ",
                document
                    .Database.LayerTable.Cast<DxfLayerTableRecord>()
                    .Where(l => l.IsOff || l.IsFrozen)
                    .Select(l => l.Name)
                    .OrderBy(n => n, StringComparer.Ordinal)
            );

        [Theory]
        [InlineData(580, 325)]
        [InlineData(500, 300)]
        [InlineData(640, 310)]
        public void ATextInAReference_IsPickedAnywhereOnItsBox(double x, double y)
        {
            CadDocument document = Host(Grid(false, false));

            Run(Session(document), "LAYOFF", P(x, y));

            Assert.Equal("grid|TXT", Off(document));
        }

        [Fact]
        public void AMTextInAReference_IsPickedAnywhereOnItsBox()
        {
            CadDocument document = Host(Grid(true, false));

            Run(Session(document), "LAYOFF", P(800, 575));

            Assert.Equal("grid|TXT", Off(document));
        }

        [Fact]
        public void ATextOfABlockInAReference_IsPickedAnywhereOnItsBox_ToTurnOffTheLayerOfTheBlock()
        {
            CadDocument document = Host(Grid(false, true));

            Run(Session(document), "LAYOFF", P(580, 325));

            Assert.Equal("grid|BLK", Off(document));
        }

        [Fact]
        public void APointAboveTheBoxOfAText_PicksNoTextOfTheReference()
        {
            CadDocument document = Host(Grid(false, false));
            CadCommandSession session = Session(document);

            Run(session, "LAYOFF", P(580, 460));

            Assert.Equal("", Off(document));
        }

        [Fact]
        public void ATextFiveBlocksDown_IsFoundThroughTheBlockOfFourWhateverReferenceWasMetFirst()
        {
            // A holds B holds C holds D holds E holds the text; D holds it three blocks down, which the pick finds, but A holds it five
            // down, past the four levels the pick keeps in mind. A is placed first: what is known of D from walking A must
            // not be taken for what D holds from its own.
            DxfDatabase grid = CadTemplate.CreateMetric();

            foreach (string name in new[] { "AL", "DL", "EL" })
            {
                grid.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            var e = new DxfBlockTableRecord { Name = "E" };
            grid.BlockTable.Add(e);
            e.AppendEntity(
                new DxfDBText
                {
                    TextString = "ABCDEF",
                    Position = new GeoPoint3(500, 300, 0),
                    Height = 50,
                }
            );
            DxfBlockTableRecord inner = e;

            foreach (string name in new[] { "D", "C", "B", "A" })
            {
                var block = new DxfBlockTableRecord { Name = name };
                grid.BlockTable.Add(block);
                block.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), inner) { Layer = name == "D" ? "EL" : "0" }
                );
                inner = block;
            }

            grid.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 5000, 0), grid.BlockTable["A"]) { Layer = "AL" }
            );
            grid.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), grid.BlockTable["D"]) { Layer = "DL" }
            );
            string file = PathOf("grid");
            grid.Save(file);
            CadDocument document = Host(file);

            Run(Session(document), "LAYOFF", P(640, 310));

            Assert.Equal("grid|EL", Off(document));
        }
    }
}
