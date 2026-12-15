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
    /// LAYOFF and LAYFRZ on an object of layer 0 inside a block of a reference nested in a reference, as AutoCAD 2021's console
    /// took them (2026-12-15, a drawing b of a block BLK holding a line on layer 0, placed on the layer BL, b attached in a,
    /// a attached in a host on HOSTL, the Block nesting level at Block, the default): <c>b|BL</c>, the layer of the reference
    /// of the block, as for a reference the host attaches itself (<c>grid|FURN</c>) and not layer 0; Entity takes layer 0
    /// and None the layer of the reference picked.
    /// </summary>
    public class LayerOffXrefBlockZeroTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layoffzero-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffXrefBlockZeroTests()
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

        /// <summary>b.dxf: a block BLK of a circle on layer 0 at (500, 300), 50 across, placed on the layer BL.</summary>
        private void B()
        {
            DxfDatabase b = CadTemplate.CreateMetric();
            b.LayerTable.Add(new DxfLayerTableRecord { Name = "BL" });
            var block = new DxfBlockTableRecord { Name = "BLK" };
            b.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(500, 300, 0), GeoVector3.ZAxis, 50));
            b.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "BL" });
            b.Save(PathOf("b"));
        }

        /// <summary>a.dxf: b attached at (0, 1 000) on layer 0.</summary>
        private string A()
        {
            DxfDatabase a = CadTemplate.CreateMetric();
            a.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 1000, 0), a.AttachXref("b.dxf", "b")) { Layer = "0" }
            );
            string path = PathOf("a");
            a.Save(path);
            return path;
        }

        private CadDocument Host(bool direct)
        {
            B();
            string file = direct ? PathOf("b") : A();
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
        [InlineData("LAYOFF", "", true, "b|BL")]
        [InlineData("LAYFRZ", "", true, "b|BL")]
        [InlineData("LAYOFF", "E", true, "0")]
        [InlineData("LAYOFF", "N", true, "HOSTL")]
        [InlineData("LAYOFF", "", false, "b|BL")]
        [InlineData("LAYFRZ", "", false, "b|BL")]
        [InlineData("LAYOFF", "E", false, "0")]
        [InlineData("LAYOFF", "N", false, "HOSTL")]
        public void ALayer0ObjectInABlockOfAReference_TurnsOffTheLayerOfTheBlocksReference(
            string command,
            string nesting,
            bool nestedOnce,
            string layer
        )
        {
            // nestedOnce: the host attaches a, which attaches b; otherwise the host attaches b itself.
            CadDocument document = Host(!nestedOnce);
            CadCommandSession session = Session(document);
            double y = nestedOnce ? 1300 : 300;

            if (nesting.Length == 0)
            {
                Run(session, command, P(550, y));
            }
            else
            {
                Run(session, command, "S", "B", nesting, P(550, y));
            }

            Assert.Equal(layer, Off(document));
        }

        [Fact]
        public void ALayer0ObjectInABlockOnLayer0InABlockOnFurn_TurnsOffLayer0_AsAutoCADDoes()
        {
            // AutoCAD 2021's console (nbM.dwg: BLK1 on BL holding BLK2 on layer 0 holding a line on layer 0, attached): Block turns
            // off the layer of the innermost reference, layer 0, not that of the reference a layer-0 one is in.
            DxfDatabase gz = CadTemplate.CreateMetric();
            gz.LayerTable.Add(new DxfLayerTableRecord { Name = "FURN" });
            var inner = new DxfBlockTableRecord { Name = "B" };
            gz.BlockTable.Add(inner);
            inner.AppendEntity(new DxfCircle(new GeoPoint3(500, 300, 0), GeoVector3.ZAxis, 50));
            var outer = new DxfBlockTableRecord { Name = "A" };
            gz.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner) { Layer = "0" });
            gz.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), outer) { Layer = "FURN" });
            gz.Save(PathOf("gz"));
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "CUR" });
            string path = Path.Combine(_folder, "plans", "host.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            Assert.True(CadLayerEditor.SetCurrent(document, "HOSTL").Succeeded);
            Run(Session(document), "-XREF", "A", PathOf("gz"), P(0, 0), Enter, Enter, Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "CUR").Succeeded);

            Run(Session(document), "LAYOFF", P(550, 300));

            Assert.Equal("0", Off(document));
        }
    }
}
