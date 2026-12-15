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
    /// LAYOFF and LAYFRZ on an object of an external reference, as AutoCAD 2021's console took them (2026-12-14, an xref grid
    /// of a line on WALL, a circle on FURN, a circle on layer 0 and a block B on FURN holding a circle on layer 0 and a line
    /// on WALL, attached on the layer HOSTL): the Block nesting level Block (the default) turns off the xref's own layer of the
    /// object picked, <c>grid|FURN</c>, or for an object inside the block B the layer of B, <c>grid|FURN</c>, the circle of B
    /// on layer 0 too (measured again 2026-12-15 on this drawing as the library writes it, AutoCAD reading it in), where an
    /// object of the xref itself on layer 0 is layer 0; Entity the layer of the object itself; None the layer of the
    /// reference, HOSTL.
    /// </summary>
    public class LayerOffXrefTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layoffxref-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffXrefTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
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

        private static readonly GeoVector3 Up = GeoVector3.ZAxis;

        /// <summary>grid.dxf in the folder xref: a line on WALL, a circle on FURN, a circle on layer 0, and a block B on FURN.</summary>
        private string Grid()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "FURN" });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALL" }
            );
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(500, 300, 0), Up, 50) { Layer = "FURN" });
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(800, 300, 0), Up, 50));
            var block = new DxfBlockTableRecord { Name = "B", Origin = new GeoPoint3(300, 300, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(300, 300, 0), Up, 30));
            block.AppendEntity(new DxfLine(new GeoPoint3(300, 200, 0), new GeoPoint3(300, 400, 0)) { Layer = "WALL" });
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(300, 300, 0), block) { Layer = "FURN" }
            );
            string path = Path.Combine(_folder, "xref", "grid.dxf");
            database.Save(path);
            return path;
        }

        /// <summary>A host with layers HOSTL and CUR, grid attached at the origin on HOSTL, CUR current.</summary>
        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "CUR" });
            string path = Path.Combine(_folder, "plans", "host.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            Assert.True(CadLayerEditor.SetCurrent(document, "HOSTL").Succeeded);
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", Grid(), P(0, 0), Enter, Enter, Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "CUR").Succeeded);
            Assert.Equal("HOSTL", All<DxfBlockReference>(document.ModelSpace).Single().Layer);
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
        // Block, the default.
        [InlineData("LAYOFF", "", 500, 0, "grid|WALL")]
        [InlineData("LAYOFF", "", 550, 300, "grid|FURN")]
        [InlineData("LAYOFF", "", 850, 300, "0")]
        [InlineData("LAYOFF", "", 330, 300, "grid|FURN")]
        [InlineData("LAYOFF", "", 300, 360, "grid|FURN")]
        [InlineData("LAYFRZ", "", 500, 0, "grid|WALL")]
        [InlineData("LAYFRZ", "", 300, 360, "grid|FURN")]
        // Entity.
        [InlineData("LAYOFF", "E", 500, 0, "grid|WALL")]
        [InlineData("LAYOFF", "E", 550, 300, "grid|FURN")]
        [InlineData("LAYOFF", "E", 850, 300, "0")]
        [InlineData("LAYOFF", "E", 330, 300, "0")]
        [InlineData("LAYOFF", "E", 300, 360, "grid|WALL")]
        // None.
        [InlineData("LAYOFF", "N", 500, 0, "HOSTL")]
        [InlineData("LAYOFF", "N", 330, 300, "HOSTL")]
        [InlineData("LAYFRZ", "N", 550, 300, "HOSTL")]
        public void ThePickInsideAnExternalReference_TurnsOffTheLayerAutoCadTakes(
            string command,
            string nesting,
            double x,
            double y,
            string layer
        )
        {
            CadDocument document = Host();
            CadCommandSession session = Session(document);

            if (nesting.Length == 0)
            {
                Run(session, command, P(x, y));
            }
            else
            {
                Run(session, command, "S", "B", nesting, P(x, y));
            }

            Assert.Equal(layer, Off(document));
        }

        /// <summary>b.dxf: a line on WALL from (0, 0) to (1 000, 0); a.dxf: a circle on FURN, and b attached at (0, 1 000).</summary>
        private string NestedGrid()
        {
            DxfDatabase b = CadTemplate.CreateMetric();
            b.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            b.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALL" }
            );
            b.Save(Path.Combine(_folder, "xref", "b.dxf"));
            DxfDatabase a = CadTemplate.CreateMetric();
            a.LayerTable.Add(new DxfLayerTableRecord { Name = "FURN" });
            a.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(500, 300, 0), Up, 50) { Layer = "FURN" });
            a.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 1000, 0), a.AttachXref("b.dxf", "b")) { Layer = "FURN" }
            );
            string path = Path.Combine(_folder, "xref", "a.dxf");
            a.Save(path);
            return path;
        }

        /// <summary>
        /// keeps them (dependent, resolved: flag 48), written into the file by hand here so that the pick is tried on its own.
        /// keeps them (dependent, resolved: flag 48), which this program's -XREF does not write for the layer of a nested one.
        /// </summary>
        private CadDocument NestedHost()
        {
            NestedGrid();
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "CUR" });
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), database.AttachXref("..\\xref\\a.dxf", "a"))
                {
                    Layer = "HOSTL",
                }
            );
            string text = database.ToText();
            int table = text.IndexOf("  0\nTABLE\n  2\nLAYER\n", StringComparison.Ordinal);
            int end = text.IndexOf("  0\nENDTAB\n", table, StringComparison.Ordinal);
            const string Records =
                "  0\nLAYER\n  5\nFFF1\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\na|FURN\n 70\n48\n 62\n7\n  6\nContinuous\n370\n-3\n"
                + "  0\nLAYER\n  5\nFFF2\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\nb|WALL\n 70\n48\n 62\n7\n  6\nContinuous\n370\n-3\n";
            string path = Path.Combine(_folder, "plans", "nested.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.Insert(end, Records));
            CadDocument document = CadDocument.Open(path);
            Assert.True(document.Database.LayerTable.Has("b|WALL"));
            Assert.True(CadLayerEditor.SetCurrent(document, "CUR").Succeeded);
            return document;
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole, na.dwg holding a circle on FURNA and nb.dwg attached, nb a line on WALLB): the layer of
        // the nested xref's line is nb|WALLB, named after the xref it is in and not after the one outside it.
        [InlineData("", 500, 1000, "b|WALL")]
        [InlineData("E", 500, 1000, "b|WALL")]
        [InlineData("", 550, 300, "a|FURN")]
        [InlineData("N", 500, 1000, "HOSTL")]
        public void ThePickInsideAnExternalReferenceInAnExternalReference_TurnsOffTheLayerNamedAfterTheInnerOne(
            string nesting,
            double x,
            double y,
            string layer
        )
        {
            CadDocument document = NestedHost();
            CadCommandSession session = Session(document);

            if (nesting.Length == 0)
            {
                Run(session, "LAYOFF", P(x, y));
            }
            else
            {
                Run(session, "LAYOFF", "S", "B", nesting, P(x, y));
            }

            Assert.Equal(layer, Off(document));
        }

        [Fact]
        public void AnXrefLayerTheHostHasNoRecordOf_TurnsOffTheLayerOfTheReference_AndSaysSo()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            grid.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALL" }
            );
            grid.Save(Path.Combine(_folder, "xref", "plain.dxf"));
            DxfDatabase host = CadTemplate.CreateMetric();
            host.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), host.AttachXref("..\\xref\\plain.dxf", "plain"))
                {
                    Layer = "HOSTL",
                }
            );
            string path = Path.Combine(_folder, "plans", "bare.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            host.Save(path);
            CadDocument document = CadDocument.Open(path);
            Assert.False(document.Database.LayerTable.Has("plain|WALL"));
            CadCommandSession session = Session(document);

            Run(session, "LAYOFF", P(500, 0));

            Assert.Equal("HOSTL", Off(document));
            Assert.Contains(
                "Layer \"plain|WALL\" is not in the drawing: the layer of the external reference is used.",
                session.History
            );
        }
    }
}
