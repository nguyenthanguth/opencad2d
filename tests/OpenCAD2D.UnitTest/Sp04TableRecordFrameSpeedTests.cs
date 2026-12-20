using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after a named object is made, renamed or deleted that nothing drawn reads (a text style, a linetype, a
    /// layer with nothing on it, a layer filter, a layout): on a plan of 300 000 lines with a text in a style, a block placed
    /// once, a table and a multileader, each of these edits wrote a plain change of a table, which dropped the index of handles
    /// and drew every space again at the next frame (0.2 s here, 3 s on a plan of 309 134 objects). Now no list is dropped:
    /// the frame is the display list and the pick index of model space, as the canvas asks them, and takes the list it had.
    /// The plan is built and drawn, and the edit made, before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Sp04TableRecordFrameSpeedTests : IDisposable
    {
        internal const int Lines = 300000;

        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>The plan: 300 000 lines on layer 0, a text style Foo with a text in it, a style Spare and a layer Empty with nothing, a block BOX of two lines placed once, a table and a multileader; drawn once.</summary>
        internal static CadDocument Drawn()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Empty", ColorIndex = 4 });
            db.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "Foo",
                    FileName = "txt.shx",
                    XScale = 0.6,
                }
            );
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Spare", FileName = "txt.shx" });
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            box.AppendEntity(new DxfCircle(new GeoPoint3(50, 30, 0), new GeoVector3(0, 0, 1), 10.0));

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0 + 1000.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 1003.0, 0)
                    )
                );
            }

            var text = new DxfDBText
            {
                TextString = "Hello",
                Height = 4.0,
                Position = new GeoPoint3(0, 500, 0),
            };
            text.TextStyleName = "Foo";
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), box));
            CadDocument document = CadDocument.From(db, "sp04-speed.dxf");
            CadMake.Run(
                document,
                "add_table_style",
                new CadMakeArgs().Set("name", "SCHED").Set("title_height", 12.0).Set("data_height", 6.0)
            );
            CadMake.Run(
                document,
                "add_table",
                new CadMakeArgs()
                    .Set("at", new[] { 200.0, 200.0 })
                    .Set("columns", 2.0)
                    .Set("rows", 2.0)
                    .Set("style", "SCHED")
            );
            CadMake.Run(
                document,
                "add_mleader_style",
                new CadMakeArgs().Set("name", "CALLOUT").Set("text_height", 3.5).Set("arrow_size", 3.0)
            );
            CadMake.Run(
                document,
                "add_mleader",
                new CadMakeArgs()
                    .Set("arrow", new[] { 10.0, 20.0 })
                    .Set("landing", new[] { 60.0, 80.0 })
                    .Set("text", "STEEL PLATE")
                    .Set("style", "CALLOUT")
            );
            document.Regen();
            Frame(document);
            return document;
        }

        internal static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        /// <summary>Makes the edit before the clock starts, then times the frame, which must take the list drawn before (or, where <paramref name="keepsList"/> is false, a list patched from it).</summary>
        private static void FrameAfter(double seconds, Func<CadDocument, bool> edit, bool keepsList = true)
        {
            SpeedGuard.AssertWithin(
                seconds,
                () =>
                {
                    CadDocument document = Drawn();
                    DisplayList2 list = document.GetDisplay(document.ModelSpace);
                    Assert.True(edit(document));
                    return new { Document = document, List = list };
                },
                state =>
                {
                    Frame(state.Document);

                    if (keepsList)
                    {
                        Assert.Same(state.List, state.Document.GetDisplay(state.Document.ModelSpace));
                    }
                }
            );
        }

        [Fact]
        public void TheFrameAfterANewTextStyle_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => CadTextStyleEditor.Add(d, "Fresh", "Foo").Succeeded);

        [Fact]
        public void TheFrameAfterATextStyleIsRenamed_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => CadTextStyleEditor.Rename(d, "Foo", "Bar").Succeeded);

        [Fact]
        public void TheFrameAfterALinetypeIsLoaded_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d =>
                CadLinetypes
                    .Load(
                        d,
                        new[] { CadLinetypeFile.ParsePattern("FRESH", "Fresh", "A,10,-5") },
                        CadLinetypeFile.BuiltInName
                    )
                    .Result.Succeeded
            );

        [Fact]
        public void TheFrameAfterALayerWithNothingOnItIsDeleted_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => CadLayerEditor.Delete(d, "Empty").Succeeded);

        [Fact]
        public void TheFrameAfterALayerWithNothingOnItIsRenamed_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => CadLayerEditor.Rename(d, "Empty", "Empty2").Succeeded, false);

        [Fact]
        public void TheFrameAfterALayerFilterIsMadeAndDeleted_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d =>
                CadLayerFilters.AddProperty(d, Array.Empty<string>(), "Empties", "NAME==\"Em*\"").Succeeded
                && CadLayerFilters.Delete(d, new[] { "Empties" }).Succeeded
            );

        [Fact]
        public void TheFrameAfterATableStyleIsRenamed_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => CadTableStyleEditor.Rename(d, "SCHED", "SCHED2").Succeeded);

        [Fact]
        public void TheFrameAfterALayoutIsMade_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => Run(Session(d), "-LAYOUT", "N", "Sheet2") != null);

        [Fact]
        public void TheFrameAfterALayoutIsRenamed_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => Run(Session(d), "-LAYOUT", "Rename", "Layout1", "Plan") != null);

        [Fact]
        public void TheFrameAfterLayoutsAreMovedAndCopied_DoesNotDrawThe300000LinesAgain() => FrameAfter(0.07, d =>
            {
                Run(Session(d), "-LAYOUT", "N", "Sheet2");
                CadLayouts.Move(d, "Sheet2", "Layout1");
                CadLayouts.Copy(d, new[] { "Layout1" }, null);
                return d.Spaces.Count == 4;
            });
    }
}
