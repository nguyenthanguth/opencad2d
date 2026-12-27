using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The watch over CAD standards waits a moment, not the 21 seconds of Windows, for a file on a share that is gone.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CadStandardsGoneShareSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void A_standards_file_on_a_share_that_is_gone_does_not_hold_the_watch()
        {
            var drawing = new DxfDatabase("AC1032");
            CadDocument document = CadDocument.From(
                drawing,
                Path.Combine(Path.GetTempPath(), "gk", "gone-share-plan.dxf")
            );
            // An address of no computer (TEST-NET-1): Windows waits some 20 seconds for it.
            string gone = @"\\192.0.2." + (new Random().Next(20, 250)) + @"\share\office.dws";
            Assert.True(CadDwsCheck.SetFiles(document, new[] { gone }).Succeeded);

            var watch = System.Diagnostics.Stopwatch.StartNew();

            using (var live = new CadStandardsWatch(document))
            {
                Assert.True(live.HasStandards);
                drawing.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
                Assert.True(CadLayerEditor.Add(document, "B").Succeeded);
            }

            Assert.True(watch.Elapsed.TotalSeconds < 5, watch.Elapsed.TotalSeconds + " s");
        }
    }
}
