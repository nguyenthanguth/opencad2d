using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>U of a layer change costs a fraction of reading the drawing again.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class UndoLayersPutBackSpeedTests
    {
        // 150 000 lines of model space, each an object a reading makes: 25 MB of text.
        private static CadDocument Make()
        {
            var database = new DxfDatabase("AC1032");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });

            for (int i = 0; i < 150000; i++)
            {
                double x = 10 * (i % 500);
                double y = 10 * (i / 500);
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 7, y + 5, 0)) { Layer = "A" }
                );
            }

            return CadDocument.From(database, "speed.dxf");
        }

        // The least of five U of a colour, each with no drawing read ahead for it.
        private static double UndoOfAColour(CadDocument document, bool putsBack)
        {
            MethodInfo drop = typeof(CadDocument).GetMethod(
                "DropReads",
                BindingFlags.NonPublic | BindingFlags.Instance
            );
            document.PutsLayersBack = putsBack;
            var times = new double[5];

            for (int i = 0; i < times.Length; i++)
            {
                Assert.True(CadLayerEditor.SetColor(document, "A", 1 + i).Succeeded);
                drop.Invoke(document, null);
                var watch = Stopwatch.StartNew();
                Assert.True(document.Undo());
                times[i] = watch.Elapsed.TotalMilliseconds;
            }

            return times.Min();
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void UOfALayersColour_IsUnderHalfOfReadingTheDrawingAgain()
        {
            CadDocument document = Make();
            double read = UndoOfAColour(document, false);
            int before = document.LayersPutBack;
            double back = UndoOfAColour(document, true);

            Assert.Equal(before + 5, document.LayersPutBack);
            Assert.True(back < read / 2, $"written back in {back:F0} ms, read in {read:F0} ms");
        }
    }
}
