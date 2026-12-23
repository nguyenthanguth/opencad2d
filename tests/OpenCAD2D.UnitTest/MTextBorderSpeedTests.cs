using System.Diagnostics;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The border polylines of framed MTEXTs are read once: an edit that brings a block reads that block alone, not the drawing.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class MTextBorderSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public MTextBorderSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void ABlockAddedToADrawingOfManyTexts_TakesAboutWhatItTakesInOneOfFew()
        {
            // The first run of each is not counted: it compiles.
            Blocks(100);
            double few = Blocks(100);
            double many = Blocks(40000);

            _output.WriteLine("200 blocks added: {0:0} ms with 100 texts, {1:0} ms with 40 000", few, many);

            // Read again for each block, the drawing of 40 000 texts took some hundred times as long.
            Assert.True(many < (4 * few) + 100, many + " ms against " + few + " ms");
        }

        private static double Blocks(int texts)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < texts; i++)
            {
                db.ModelSpace.AppendEntity(new DxfMText { Contents = "A", Location = new GeoPoint3(i * 10, 0, 0) });
            }

            CadDocument document = CadDocument.From(db);
            var added = new[]
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Block", null, "b") { AddsBlock = true },
            };
            CadTextBorders.HandlesOf(db);
            double best = double.MaxValue;

            // What the edit that added the block costs besides is left out: it grows with the drawing by itself.
            for (int run = 0; run < 3; run++)
            {
                var watch = new Stopwatch();

                for (int i = 0; i < 200; i++)
                {
                    db.BlockTable.Add(new DxfBlockTableRecord { Name = "b" + run + "-" + i });
                    watch.Start();
                    CadTextBorders.Note(document, added, null);
                    CadTextBorders.HandlesOf(db);
                    watch.Stop();
                }

                best = System.Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }

            return best;
        }
    }
}
