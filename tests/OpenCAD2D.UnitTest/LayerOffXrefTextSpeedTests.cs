using System;
using System.Diagnostics;
using System.IO;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYOFF on an object of an external reference that places a block of a text and twenty lines 20 000 times: each pick
    /// takes the box of the block once, the text measured in its fonts, and sifts the 20 000 references by that box moved to
    /// where each is placed, so that it costs a fraction of a second and not a measure of every reference's text (3.6 s).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class LayerOffXrefTextSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layoffxreftextspeed-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffXrefTextSpeedTests(ITestOutputHelper output)
        {
            _output = output;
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

        /// <summary>A drawing of 20 000 references, 1 000 apart in 200 columns, to the block TAG on the layers T0 to T4 by column: a text "Beam 12" and twenty lines.</summary>
        private string Plan()
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int k = 0; k < 5; k++)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "T" + k });
            }

            var block = new DxfBlockTableRecord { Name = "TAG" };
            database.BlockTable.Add(block);
            block.AppendEntity(
                new DxfDBText
                {
                    TextString = "Beam 12",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 50,
                }
            );

            for (int k = 0; k < 20; k++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 100 + k * 10, 0), new GeoPoint3(300, 100 + k * 10, 0)));
            }

            for (int i = 0; i < 20000; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(1000.0 * (i % 200), 1000.0 * (i / 200), 0), block)
                    {
                        Layer = "T" + (i % 200 % 5),
                    }
                );
            }

            string path = Path.Combine(_folder, "xref", "plan.dxf");
            database.Save(path);
            return path;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void LayoffOnAnXrefOf20000BlocksOfAText_TakesUnderAThirdOfASecondAPick_AfterTheFirst()
        {
            string plan = Plan();
            DxfDatabase host = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "host.dxf");
            host.Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", plan, P(0, 0), Enter, Enter, Enter);
            session = Session(document);
            Run(session, "LAYOFF");

            var watch = Stopwatch.StartNew();
            Run(session, P(100, 0));
            double first = watch.Elapsed.TotalMilliseconds;
            Assert.True(document.Database.LayerTable["plan|T0"].IsOff);

            watch.Restart();

            for (int k = 1; k <= 4; k++)
            {
                Run(session, P(1000.0 * k + 100, 0));
                Assert.True(document.Database.LayerTable["plan|T" + k].IsOff);
            }

            double each = watch.Elapsed.TotalMilliseconds / 4;
            _output.WriteLine(
                "LAYOFF in an xref of 20 000 blocks of a text: first pick "
                    + first.ToString("0")
                    + " ms, each after "
                    + each.ToString("0.0")
                    + " ms"
            );
            Assert.True(each < 330, "a pick took " + each.ToString("0") + " ms, the limit being 330");
        }
    }
}
