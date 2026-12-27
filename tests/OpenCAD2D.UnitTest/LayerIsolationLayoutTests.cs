using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The layout LAYISO's state names, which AutoCAD 2021's LAYUNISO shows again: the layout on screen, through a viewport of
    /// it too (accoreconsole, 2026-12-27: Layout1's handle and the viewport's from MSPACE, Model's in model space).
    /// </summary>
    public sealed class LayerIsolationLayoutTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheStateNamesTheLayoutOnScreen(bool throughAViewport)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "layout.dxf");
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            var line = new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(100, 10, 0)) { Layer = "A" };
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Run(Session(document), "TILEMODE", "0");

            if (throughAViewport)
            {
                Run(session, "MVIEW", P(0, 0), P(200, 150), "MSPACE");
                Assert.NotNull(document.ActiveViewport);
            }
            else
            {
                line = new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(100, 10, 0)) { Layer = "A" };
                document.CurrentSpace.Block.AppendEntity(line);
            }

            string layout = document.CurrentSpace.Name;
            Run(session, "LAYISO", new[] { line.Handle }, Enter);

            Assert.Equal(
                document.Database.Layouts.Single(l => l.LayoutName == layout).Handle,
                document
                    .Database.LayerStateManager.LayerStatesDictionary.GetXDataForApplication("AcLayerTools")
                    .First(v => v.TypeCode == 1000)
                    .Value
            );
        }

        // AutoCAD 2021 leaves a layer that was off before LAYISO frozen in the viewport, and thaws the others (accoreconsole).
        [Fact]
        public void ALayerThatWasOffStaysFrozenInTheViewport()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "layout.dxf");

            foreach (string name in new[] { "A", "B", "C" })
            {
                document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
                var line = new DxfLine(new GeoPoint3(10, name[0], 0), new GeoPoint3(100, name[0], 0)) { Layer = name };
                document.Database.ModelSpace.AppendEntity(line);
            }

            document.Database.LayerTable["C"].IsOff = true;
            CadCommandSession session = Run(
                Session(document),
                "TILEMODE",
                "0",
                "MVIEW",
                P(0, 0),
                P(200, 150),
                "MSPACE"
            );
            DxfViewport viewport = document.ActiveViewport;
            string handle = document.Database.ModelSpace.First(e => e.Layer == "A").Handle;

            bool Frozen(string name) => viewport.IsLayerFrozenInViewport(document.Database.LayerTable[name]);

            Run(session, "LAYISO", new[] { handle }, Enter);
            Assert.True(Frozen("B"));
            Assert.True(Frozen("C"));

            Run(session, "LAYUNISO");
            Assert.False(Frozen("B"));
            Assert.True(Frozen("C"));
        }
    }
}
