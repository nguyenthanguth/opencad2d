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
    /// VPLAYER's Current in paper space is the sheet's own viewport, as AutoCAD 2021 writes it (group 331 on viewport 1), and
    /// the paper's objects on a layer frozen there are not shown.
    /// </summary>
    public class PaperSpaceViewportLayerTests
    {
        [Fact]
        public void FreezeCurrentInPaperSpace_HidesThePapersObjects_UntilThawed()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "New", "A", Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "A");
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string line = All<DxfLine>(document.CurrentSpace).Single().Handle;
            bool Shown() => document.GetDisplay(document.CurrentSpace).Items.Any(i => i.Handle == line);
            Assert.True(Shown());

            Run(session, "VPLAYER", "Freeze", "A", "Current", Enter);

            DxfViewport sheet = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1);
            Assert.Equal("A", Assert.Single(sheet.GetFrozenLayers()).Name);
            Assert.False(Shown());
            Assert.True(document.Undo());
            Assert.True(Shown());
            Assert.True(document.Redo());
            Assert.False(Shown());
            Run(session, "VPLAYER", "Thaw", "A", "Current", Enter);
            Assert.True(Shown());
        }

        /// <summary>The layer of a referenced drawing, GRID|G here, is frozen on the sheet like any other.</summary>
        [Fact]
        public void ALayerOfAnExternalReferenceFrozenOnTheSheetHidesWhatIsOnIt()
        {
            string folder = Path.Combine(Path.GetTempPath(), "opencad2d-xref-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var grid = new DxfDatabase("AC1032");
                grid.LayerTable.Add(new DxfLayerTableRecord { Name = "G" });
                grid.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "G" }
                );
                grid.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));
                CadDrawingFile.Save(grid, Path.Combine(folder, "grid.dxf"), null, null, null);
                var host = new DxfDatabase("AC1032");
                DxfBlockTableRecord xref = host.AttachXref("grid.dxf", "grid");
                host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xref));
                string path = Path.Combine(folder, "host.dxf");
                CadDrawingFile.Save(host, path, null, null, null);
                CadDocument document = CadDocument.Open(path);
                CadCommandSession session = Session(document);
                document.CurrentSpace = document.Spaces[1];
                Run(session, "MV", P(100, 100), P(150, 150));
                Run(session, "-XREF", "R", "grid");
                Run(session, "-INSERT", "grid", "20,20", "1", "1", "0");
                int Lines() =>
                    document
                        .GetDisplay(document.CurrentSpace)
                        .Items.OfType<DisplayPolyline2>()
                        .Count(l => l.Count == 2);
                Assert.Equal(2, Lines());

                Run(session, "VPLAYER", "Freeze", "grid|G", "Current", Enter);

                Assert.Contains(
                    "grid|G",
                    All<DxfViewport>(document.CurrentSpace)
                        .Single(v => v.Number == 1)
                        .GetFrozenLayers()
                        .Select(l => l.Name)
                );
                Assert.Equal(1, Lines());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
