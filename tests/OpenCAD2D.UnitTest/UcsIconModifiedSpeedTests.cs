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
    /// How fast <see cref="CadUcsManager.IsModified"/> and <see cref="CadDocument.IsModified"/> stay on drawings with fifty
    /// busy paper layouts (2 000 entities each) and on a 300 000-line model space whose handle index has been dropped: peeking
    /// saved viewport handles when an index exists avoids walking paper blocks twice per layout, and falling back to only the
    /// saved layouts when no index exists avoids building the index across model space.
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

        private static CadDocument LargeModelSpaceWithFiftyLayouts(
            int modelLines,
            int layouts,
            int entitiesPerLayout,
            out string firstSheetHandle
        )
        {
            var database = new DxfDatabase("AC1027");
            DxfBlockTableRecord model = database.ModelSpace;

            for (int i = 0; i < modelLines; i++)
            {
                model.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            firstSheetHandle = null;

            for (int layoutIndex = 1; layoutIndex <= layouts; layoutIndex++)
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

                DxfViewport sheet = layout.Initialize();
                sheet.UcsIconVisible = true;
                sheet.UcsIconAtOrigin = false;

                if (layoutIndex == 1)
                {
                    firstSheetHandle = sheet.Handle;
                }

                DxfBlockTableRecord block = layout.BlockTableRecord;

                for (int i = 0; i < entitiesPerLayout; i++)
                {
                    block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
                }
            }

            return CadDocument.From(database, "large-model.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FiftyLayoutsWithTwoThousandEntitiesEach_IsModifiedStaysFast()
        {
            CadDocument document = FiftyLayoutsWithTwoThousandEntitiesEach(true);
            string firstSheetHandle = document
                .Spaces.First(s => !s.IsModel)
                .Layout.GetViewports()
                .First(v => !v.IsErased && v.Number == 1)
                .Handle;
            // Access Ucs once (as the UI does on open) and build the handle index (steady-state during editing).
            Assert.NotNull(document.FindEntity(firstSheetHandle));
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

        [Fact]
        [Trait("Category", "Timing")]
        public void LargeModelSpaceWithDroppedIndex_FirstIsModifiedStaysFastWithoutIndexing()
        {
            // Warm up JIT on a tiny drawing before timing the first call on the large model space.
            CadDocument warmup = CadDocument.From(new DxfDatabase("AC1027"), "warmup.dxf");
            Assert.False(warmup.Ucs.IsModified);
            Assert.False(warmup.IsModified);

            CadDocument document = LargeModelSpaceWithFiftyLayouts(300_000, 50, 20, out string sheetHandle);
            Assert.NotNull(document.Ucs);
            document.InvalidateHandles();
            Assert.False(document.TryPeekKept(sheetHandle, out _));

            var timer = Stopwatch.StartNew();
            bool modified = document.IsModified;
            timer.Stop();

            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Large model (300 000 model lines, 50 layouts x 20 entities, index dropped): first IsModified in {0:F2} ms",
                    timer.Elapsed.TotalMilliseconds
                )
            );
            Assert.False(modified);
            Assert.False(document.TryPeekKept(sheetHandle, out _));
            Assert.True(
                timer.ElapsedMilliseconds < 20,
                "First IsModified on 300 000-line model space with dropped index took "
                    + timer.ElapsedMilliseconds
                    + " ms."
            );
        }
    }
}
