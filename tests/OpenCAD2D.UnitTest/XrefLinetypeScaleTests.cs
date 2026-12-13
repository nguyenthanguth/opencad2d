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
    /// The dashes of an external reference are scaled by the LTSCALE of the drawing that shows it, not by the one the
    /// referenced drawing was saved with, as AutoCAD 2021 draws them; the linetype scale of the object (CELTSCALE, group 48)
    /// still applies on top of it.
    /// </summary>
    public sealed class XrefLinetypeScaleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefltscale-" + Guid.NewGuid().ToString("N")
        );

        public XrefLinetypeScaleTests()
        {
            Directory.CreateDirectory(_folder);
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

        /// <summary>
        /// grid.dxf saved with LTSCALE 100: a line from (0, 0) to (1 000, 0) of the linetype DASHED (12.7 and 6.35) whose linetype
        /// scale is the one given. The host has a line of its own of the same linetype at the same scale, and attaches grid.dxf
        /// at the origin; the host's LTSCALE is the one given. Opened.
        /// </summary>
        private CadDocument Host(double hostLtscale, double entityScale, out string own)
        {
            CadDocument grid = CadDocument.From(CadTemplate.CreateMetric(), "grid.dxf");
            CadLinetypes.Load(
                grid,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHED"),
                CadLinetypeFile.BuiltInName
            );
            grid.Database.Ltscale = 100.0;
            grid.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0))
                {
                    Linetype = "DASHED",
                    LinetypeScale = entityScale,
                }
            );
            grid.SaveAs(Path.Combine(_folder, "grid.dxf"));

            CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), "host.dxf");
            CadLinetypes.Load(
                host,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHED"),
                CadLinetypeFile.BuiltInName
            );
            host.Database.Ltscale = hostLtscale;
            var line = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(1000, 50, 0))
            {
                Linetype = "DASHED",
                LinetypeScale = entityScale,
            };
            host.Database.ModelSpace.AppendEntity(line);
            own = line.Handle;
            host.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), host.Database.AttachXref(".\\grid.dxf", "grid"))
            );
            string path = Path.Combine(_folder, "host.dxf");
            host.SaveAs(path);
            return CadDocument.Open(path);
        }

        private static DisplayItem2 Referenced(DisplayList2 list) =>
            Assert.Single(list.Items, i => i.IsXref && i.Style.Dashes != null);

        private static DisplayItem2 Own(DisplayList2 list, string handle) =>
            Assert.Single(list.Items, i => i.Handle == handle);

        [Fact]
        public void TheDashesOfAnExternalReference_AreScaledByTheHostsLtscale_NotTheOneItWasSavedWith()
        {
            CadDocument document = Host(1.0, 1.0, out string own);

            DisplayList2 screen = document.GetDisplay(document.ModelSpace);

            Assert.Equal(12.7, Own(screen, own).Style.Dashes[0], 6);
            Assert.Equal(12.7, Referenced(screen).Style.Dashes[0], 6);
            Assert.Equal(6.35, Referenced(screen).Style.Dashes[1], 6);
        }

        [Fact]
        public void TheDashesOfAnExternalReferenceInAPlot_AreScaledByTheHostsLtscale_NotTheOneItWasSavedWith()
        {
            CadDocument document = Host(1.0, 1.0, out string own);

            DisplayList2 plot = document.GetPlotDisplay(document.ModelSpace);

            Assert.Equal(12.7, Own(plot, own).Style.Dashes[0], 6);
            Assert.Equal(12.7, Referenced(plot).Style.Dashes[0], 6);
        }

        [Fact]
        public void AHostLtscaleOfFive_ScalesTheDashesOfTheExternalReferenceByFive_AndTheObjectsOwnScaleStillApplies()
        {
            CadDocument document = Host(5.0, 2.0, out string own);

            DisplayList2 screen = document.GetDisplay(document.ModelSpace);

            // 12.7 by the host's 5 by the line's own 2.
            Assert.Equal(127.0, Own(screen, own).Style.Dashes[0], 6);
            Assert.Equal(127.0, Referenced(screen).Style.Dashes[0], 6);
            Assert.Equal(63.5, Referenced(screen).Style.Dashes[1], 6);
        }
    }
}
