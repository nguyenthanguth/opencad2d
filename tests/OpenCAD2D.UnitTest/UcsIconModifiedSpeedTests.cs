using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// How fast <see cref="CadUcsManager.IsModified"/> and <see cref="CadDocument.IsModified"/> stay on a drawing with fifty
    /// busy paper layouts (2 000 entities each): checking saved viewport handles through the handle index avoids walking every
    /// paper block twice per layout on every change.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class UcsIconModifiedSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public UcsIconModifiedSpeedTests(ITestOutputHelper output) => _output = output;

        private static CadDocument FiftyLayoutsWithTwoThousandEntitiesEach(bool initializeSheetViewports)
        {
            var database = new DxfDatabase("AC1027");

            for (int layoutIndex = 1; layoutIndex <= 50; layoutIndex++)
            {
                DxfLayout layout;

                if (layoutIndex == 1)
                {
                    layout = database.Layouts.Single(l => l.LayoutName == "Layout1");
                }
                else
                {
                    layout = new DxfLayout
                    {
                        LayoutName = "Sheet" + layoutIndex.ToString(CultureInfo.InvariantCulture),
                    };
                    layout.AddToLayoutDictionary(database, null);
                }

                if (initializeSheetViewports)
                {
                    DxfViewport sheet = layout.Initialize();
                    sheet.UcsIconVisible = true;
                    sheet.UcsIconAtOrigin = false;
                }

                DxfBlockTableRecord block = layout.BlockTableRecord;

                for (int i = 0; i < 2000; i++)
                {
                    block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
                }
            }

            return CadDocument.From(database, "fifty-layouts.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FiftyLayoutsWithTwoThousandEntitiesEach_IsModifiedStaysFast()
        {
            CadDocument document = FiftyLayoutsWithTwoThousandEntitiesEach(true);
            // Access Ucs once (as the UI does on open) and warm up handle lookup.
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.IsModified);

            const int calls = 200;
            var timer = Stopwatch.StartNew();

            for (int i = 0; i < calls; i++)
            {
                Assert.False(document.IsModified);
            }

            timer.Stop();
            double perCallMs = timer.Elapsed.TotalMilliseconds / calls;
            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Initialized (50 layouts x 2000 entities): {0} calls in {1:F2} ms ({2:F4} ms/call)",
                    calls,
                    timer.Elapsed.TotalMilliseconds,
                    perCallMs
                )
            );
            Assert.True(
                timer.ElapsedMilliseconds < 1000,
                "200 IsModified calls on 50 x 2000-entity layouts took " + timer.ElapsedMilliseconds + " ms."
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FiftyUninitializedLayoutsWithTwoThousandEntitiesEach_IsModifiedStaysFast()
        {
            CadDocument document = FiftyLayoutsWithTwoThousandEntitiesEach(false);
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.IsModified);

            const int calls = 200;
            var timer = Stopwatch.StartNew();

            for (int i = 0; i < calls; i++)
            {
                Assert.False(document.IsModified);
            }

            timer.Stop();
            double perCallMs = timer.Elapsed.TotalMilliseconds / calls;
            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Uninitialized (50 layouts x 2000 entities): {0} calls in {1:F2} ms ({2:F4} ms/call)",
                    calls,
                    timer.Elapsed.TotalMilliseconds,
                    perCallMs
                )
            );
            Assert.True(
                timer.ElapsedMilliseconds < 1000,
                "200 IsModified calls on 50 x 2000-entity uninitialized layouts took "
                    + timer.ElapsedMilliseconds
                    + " ms."
            );
        }
    }
}
