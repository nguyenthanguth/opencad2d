using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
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

        /// <summary>Layout2 of a pair, with its sheet viewport moved to a view of its own, a second viewport and a circle, to be told apart after the delete.</summary>
        private static DxfDatabase Pair()
        {
            DxfDatabase database = SheetSetTestDrawings.Build("Layout1", "Layout2");
            DxfLayout layout2 = database.Layouts.Single(l => l.LayoutName == "Layout2");
            layout2.GetViewports().Single(v => v.Number == 1).ViewCenter = new GeoPoint2(77, 33);
            var detail = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 50,
                Height = 40,
                ViewHeight = 200,
            };
            layout2.BlockTableRecord.AppendEntity(detail);
            detail.On = true;
            layout2.BlockTableRecord.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), GeoVector3.ZAxis, 3));
            return database;
        }

        /// <summary>
        /// What a layout holds, by handle: the layout, its viewport 1 and that viewport's view centre, its other viewports, its
        /// circles, and its last active viewport (group 331). The drawing's text is read as pairs of lines, a code and a value,
        /// trimmed, as a drawing read from a DWG writes its group codes without the padding a DXF has.
        /// </summary>
        private static string[] Paper(DxfDatabase database, string layout)
        {
            DxfLayout found = database.Layouts.Single(l => l.LayoutName == layout);
            DxfViewport sheet = found.GetViewports().Single(v => v.Number == 1);
            string[] lines = database.ToText().Split('\n').Select(l => l.Trim()).ToArray();
            string active = "none";
            bool inside = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i] == "0")
                {
                    inside = lines[i + 1] == "LAYOUT" && i + 3 < lines.Length && lines[i + 3] == found.Handle;
                }
                else if (inside && lines[i] == "331")
                {
                    active = lines[i + 1];
                    break;
                }
            }

            return new[]
            {
                found.Handle,
                sheet.Handle,
                sheet.ViewCenter.X.ToString("R", CultureInfo.InvariantCulture)
                    + ","
                    + sheet.ViewCenter.Y.ToString("R", CultureInfo.InvariantCulture),
                string.Join(" ", found.GetViewports().Where(v => v.Number != 1).Select(v => v.Handle)),
                string.Join(" ", found.BlockTableRecord.OfType<DxfCircle>().Select(c => c.Handle)),
                active,
            };
        }

        [Fact]
        public void MinusLayout_DeleteOfTheLayoutHoldingPaperSpace_LeavesTheNextLayoutItsOwnViewportsAndEntitiesWithTheirHandles()
        {
            CadDocument document = CadDocument.From(Pair(), "pair.dwg");
            string[] before = Paper(document.Database, "Layout2");
            Assert.Equal("77,33", before[2]);
            Assert.NotEqual(string.Empty, before[3]);
            Assert.NotEqual(string.Empty, before[4]);
            Assert.Equal(before[1], before[5]);

            Run(Session(document), "-LAYOUT", "D", "Layout1");

            Assert.Equal(before, Paper(document.Database, "Layout2"));
            Assert.Single(document.Spaces[1].Layout.GetViewports(), v => v.Number == 1);
            Assert.Single(All<DxfLine>(document.Spaces[1]));

            // Saved and read again as a DXF, and as a DWG.
            string dxf = Path.Combine(_folder, "after.dxf");
            document.SaveAs(dxf);
            Assert.Equal(before, Paper(CadDrawingFile.Open(dxf), "Layout2"));
            string dwg = Path.Combine(_folder, "after.dwg");
            document.SaveAs(dwg);
            Assert.Equal(before, Paper(CadDrawingFile.Open(dwg), "Layout2"));
        }

        [Fact]
        public void MinusLayout_DeleteOfTheOnlySheet_LeavesANewLayoutNamedByTheNextNumberOnTheNextTab()
        {
            CadDocument document = CadDocument.From(SheetSetTestDrawings.Build("Layout1"), "one.dwg");
            CadCommandSession session = Session(document);

            Run(session, "-LAYOUT", "D", "Layout1");

            Assert.Equal(new[] { "Model", "Layout2" }, document.Spaces.Select(s => s.Name));
            Assert.Equal(2, document.Spaces[1].Layout.TabOrder);
            Assert.Equal("*Paper_Space", document.Spaces[1].Layout.BlockTableRecord.Name);

            Run(session, "-LAYOUT", "D", "Layout2");

            Assert.Equal(new[] { "Model", "Layout3" }, document.Spaces.Select(s => s.Name));
            Assert.Equal(3, document.Spaces[1].Layout.TabOrder);
        }

        /// <summary>
        /// Replays what AutoCAD 2021 was probed with in accoreconsole, from a drawing of Layout1 alone: the steps (N name, D name, R
        /// old new, U to undo, REDO to redo), then the one layout left is named by the first LayoutN that no layout has carried (the
        /// ones deleted earlier and the one being deleted counted, by the names they had when they went, a delete that is undone
        /// not counted, and not counted again when it is redone, probe p), on the tab after the highest.
        /// </summary>
        [Theory]
        [InlineData("D Layout1", "Layout2", 2)]
        [InlineData("N Layout2;D Layout1;D Layout2", "Layout3", 3)]
        [InlineData("N B;N C;N D;D B;D D;D Layout1;D C", "Layout2", 4)]
        [InlineData("N X;N Y;D Y;D Layout1;D X", "Layout2", 3)]
        [InlineData("N B;D Layout1;D B", "Layout2", 3)]
        [InlineData("R Layout1 Plan;D Plan", "Layout1", 2)]
        [InlineData("N Layout2;R Layout2 Foo;D Layout1;D Foo", "Layout2", 3)]
        [InlineData("R Layout1 Plan;N Layout1;D Layout1;U;R Layout1 Q;D Plan;D Q", "Layout1", 3)]
        [InlineData("R Layout1 Plan;N Layout1;D Layout1;U;REDO;D Plan", "Layout1", 2)]
        public void MinusLayout_DeleteOfTheOnlySheet_NamesTheNewLayoutByTheFirstLayoutNNoLayoutCarried(
            string steps,
            string name,
            int tab
        )
        {
            CadDocument document = CadDocument.From(SheetSetTestDrawings.Build("Layout1"), "one.dwg");
            CadCommandSession session = Session(document);

            foreach (string step in steps.Split(';'))
            {
                if (step == "U" || step == "REDO")
                {
                    Assert.True(step == "U" ? document.Undo() : document.Redo());
                    continue;
                }

                string[] words = step.Split(' ');
                Run(
                    session,
                    new object[] { "-LAYOUT" }
                        .Concat(words)
                        .ToArray()
                );
            }

            Assert.Equal(new[] { "Model", name }, document.Spaces.Select(s => s.Name));
            Assert.Equal(tab, document.Spaces[1].Layout.TabOrder);
            Assert.Equal("*Paper_Space", document.Spaces[1].Layout.BlockTableRecord.Name);
        }

        [Fact]
        public void MinusLayout_DeleteOfTheLayoutHoldingPaperSpace_GivesANextLayoutWithNoSheetViewportANewOneOfItsOwn()
        {
            DxfDatabase database = SheetSetTestDrawings.Build("Layout1");
            DxfLayout layout1 = database.Layouts.Single(l => l.LayoutName == "Layout1");
            DxfViewport old = layout1.Initialize();
            old.ViewCenter = new GeoPoint2(77, 33);
            string oldHandle = old.Handle;

            // A layout added in code and never given its sheet viewport, as one read from a file where it was never shown.
            var bare = new DxfLayout { LayoutName = "Bare" };
            bare.AddToLayoutDictionary(database, null);
            bare.BlockTableRecord.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), GeoVector3.ZAxis, 3));
            Assert.Empty(bare.GetViewports());
            CadDocument document = CadDocument.From(database, "bare.dwg");
            string circle = All<DxfCircle>(document.Spaces.Single(s => s.Name == "Bare")).Single().Handle;

            Run(Session(document), "-LAYOUT", "D", "Layout1");

            string[] after = Paper(document.Database, "Bare");
            Assert.NotEqual(oldHandle, after[1]);
            Assert.Equal("202.5,128.5", after[2]);
            Assert.Equal(after[1], after[5]);
            Assert.Equal(circle, after[4]);
            Assert.DoesNotContain(document.Database.Layouts.SelectMany(l => l.GetViewports()), v =>
                v.Handle == oldHandle
            );
        }

        [Fact]
        public void MinusLayout_DeleteOfTheLayoutHoldingPaperSpace_KeepsTheDrawOrderOfTheNextLayout_AndNoneOfTheDeletedOne()
        {
            DxfDatabase database = SheetSetTestDrawings.Build("Layout1", "Layout2");
            DxfLayout layout1 = database.Layouts.Single(l => l.LayoutName == "Layout1");
            DxfLayout layout2 = database.Layouts.Single(l => l.LayoutName == "Layout2");
            layout2.BlockTableRecord.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), GeoVector3.ZAxis, 3));
            DxfLine line1 = layout1.BlockTableRecord.OfType<DxfLine>().Single();
            layout1.BlockTableRecord.CreateDrawOrderTable().MoveToTop(new[] { line1 });

            // The line of Layout2 on top of its circle, which was appended after it.
            DxfLine line2 = layout2.BlockTableRecord.OfType<DxfLine>().Single();
            DxfCircle circle = layout2.BlockTableRecord.OfType<DxfCircle>().Single();
            DxfViewport sheet = layout2.GetViewports().Single(v => v.Number == 1);
            DxfDrawOrderTable table = layout2.BlockTableRecord.CreateDrawOrderTable();
            table.MoveToTop(new DxfEntity[] { line2 });
            string[] before = table.GetFullDrawOrder().Select(e => e.Handle).ToArray();
            Assert.Equal(new[] { sheet.Handle, circle.Handle, line2.Handle }, before);
            CadDocument document = CadDocument.From(database, "order.dwg");

            Run(Session(document), "-LAYOUT", "D", "Layout1");

            string[] After(DxfDatabase read) =>
                read
                    .Layouts.Single(l => l.LayoutName == "Layout2")
                    .BlockTableRecord.DrawOrderTable.GetFullDrawOrder()
                    .Select(e => e.Handle)
                    .ToArray();
            Assert.Equal(before, After(document.Database));
            Assert.DoesNotContain(line1.Handle, After(document.Database));

            string dxf = Path.Combine(_folder, "order.dxf");
            document.SaveAs(dxf);
            Assert.Equal(before, After(CadDrawingFile.Open(dxf)));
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
                CadCommands.RemoveLayout(
                    database,
                    database.Layouts.Single(l => l.LayoutName == "Layout1"),
                    new HashSet<string>()
                )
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
