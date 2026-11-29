using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The layout that holds <c>*Paper_Space</c> deleted (-LAYOUT Delete Layout1 of a drawing of Layout1 and Layout2): the layout
    /// that takes the block keeps its own handle, as AutoCAD 2021 leaves Layout2 (probed in accoreconsole: Layout2 handle 5E before
    /// and after, Layout1's 59 gone), so that a sheet of a sheet set that names the deleted layout by its handle finds nothing
    /// and is told missing, where it used to find Layout2 and a publish printed that layout twice.
    /// </summary>
    public class DeletedPaperSpaceLayoutTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "deletedpaperspace-" + Guid.NewGuid().ToString("N")
        );

        public DeletedPaperSpaceLayoutTests()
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

        [Fact]
        public void MinusLayout_DeleteOfTheLayoutHoldingPaperSpace_LeavesTheNextLayoutItsOwnHandle_AndItsBlockIsPaperSpace()
        {
            CadDocument document = CadDocument.From(SheetSetTestDrawings.Build("Layout1", "Layout2"), "pair.dwg");
            string layout1 = document.Database.Layouts.Single(l => l.LayoutName == "Layout1").Handle;
            string layout2 = document.Database.Layouts.Single(l => l.LayoutName == "Layout2").Handle;
            Assert.Equal("*Paper_Space", document.Spaces[1].Layout.BlockTableRecord.Name);

            CadCommandSession session = Session(document);
            Run(session, "-LAYOUT", "S", "Layout1");
            Assert.Equal("Layout1", document.CurrentSpace.Name);
            Run(session, "-LAYOUT", "D", "Layout1");

            Assert.Equal(new[] { "Model", "Layout2" }, document.Spaces.Select(s => s.Name));
            DxfLayout left = document.Spaces[1].Layout;
            Assert.Equal(layout2, left.Handle);
            Assert.NotEqual(layout1, left.Handle);
            Assert.Equal("*Paper_Space", left.BlockTableRecord.Name);
            Assert.Same(left.BlockTableRecord, document.Spaces[1].Block);
            Assert.Same(left, document.Database.Layouts.Single(l => l.LayoutName == "Layout2"));
            Assert.DoesNotContain(document.Database.Layouts, l => l.Handle == layout1);
            Assert.Same(document.Spaces[1], document.CurrentSpace);

            // Layout2's own line (the second, at x 20), and the one viewport that shows its sheet.
            DxfLine line = Assert.Single(All<DxfLine>(document.Spaces[1]));
            Assert.Equal(20.0, line.StartPoint.X, 9);
            Assert.Equal(1, left.GetViewports().Count(v => v.Number == 1));
        }

        [Fact]
        public void ASheetOfTheDeletedLayoutHoldingPaperSpace_IsMissingInAPublish_AndTheOtherSheetIsPublishedOnce()
        {
            string drawing = SheetSetTestDrawings.Write(_folder, "pair.dwg", "Layout1", "Layout2");
            CadSheetSetFile file = CadSheetSetFile.Create(
                Path.Combine(_folder, "Pair.dst"),
                "Pair",
                null,
                SheetSetFileTests.Counter()
            );
            file.Change(set =>
            {
                CadSheetSetSheet[] sheets = set.ImportLayouts(drawing, new[] { "Layout1", "Layout2" }, false).ToArray();
                sheets[0].Number = "A-1";
                sheets[0].Title = "First";
                sheets[1].Number = "A-2";
                sheets[1].Title = "Second";
            });
            SheetSetTestDrawings.Edit(drawing, database =>
                CadCommands.RemoveLayout(database, database.Layouts.Single(l => l.LayoutName == "Layout1"))
            );
            Assert.Equal(new[] { "Layout2" }, SheetSetTestDrawings.LayoutNames(drawing));

            CadSheetSetPublish publish = CadSheetSetPublish.Create(file.SheetSet, null, null, null, null);

            Assert.Equal(new[] { "A-1 First", "A-2 Second" }, publish.List.Sheets.Select(s => s.Name));
            CadPublishSheet first = publish.List.Sheets[0];
            Assert.Equal(CadPublishSheet.LayoutNotFound, first.Status);
            Assert.False(first.IsLoaded);
            CadPublishSheet second = publish.List.Sheets[1];
            Assert.Equal("Layout2", second.LayoutName);
            Assert.True(second.IsLoaded);
            Assert.Single(publish.List.Plan(null), p => p.Skipped == null);
        }
    }
}
