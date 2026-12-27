using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYUNISO shows the layout its LAYISO was given in, as AutoCAD 2021 (accoreconsole, 2026-12-27): U goes back, REDO
    /// forward, and with the layout deleted there is nothing to restore.
    /// </summary>
    public sealed class LayerUnisolateLayoutTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, string) Isolated()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "layout.dxf");
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });
            CadCommandSession session = Run(Session(document), "TILEMODE", "0");
            var line = new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(100, 10, 0)) { Layer = "A" };
            document.CurrentSpace.Block.AppendEntity(line);
            string layout = document.CurrentSpace.Name;
            Run(session, "LAYISO", new[] { line.Handle }, Enter);
            Run(session, "TILEMODE", "1");
            return (document, session, layout);
        }

        [Fact]
        public void ItGoesBackToTheLayout_AndUAndRedoGoWithIt()
        {
            (CadDocument document, CadCommandSession session, string layout) = Isolated();
            Run(session, "LAYUNISO");

            Assert.Equal(layout, document.CurrentSpace.Name);
            Assert.False(document.Database.LayerTable["B"].IsOff);
            Run(session, "U");
            Assert.Equal("Model", document.CurrentSpace.Name);
            Assert.True(document.Database.LayerTable["B"].IsOff);
            Run(session, "REDO");
            Assert.Equal(layout, document.CurrentSpace.Name);
            Assert.False(document.Database.LayerTable["B"].IsOff);
        }

        [Fact]
        public void WithTheLayoutDeleted_ThereIsNothingToRestore()
        {
            (CadDocument document, CadCommandSession session, string layout) = Isolated();
            Run(session, "-LAYOUT", "N", "Other");
            Run(session, "-LAYOUT", "D", layout);
            Run(session, "LAYUNISO");

            Assert.DoesNotContain(document.Database.Layouts, l => l.LayoutName == layout);
            Assert.True(document.Database.LayerTable["B"].IsOff);
            Assert.Equal("Model", document.CurrentSpace.Name);
        }
    }
}
