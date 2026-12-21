using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A table style or multileader style modified applies to every table or multileader written in it, those inside block
    /// definitions too, as AutoCAD applies it: the references to the block show the change, one undo takes it back, one redo
    /// makes it again, and every space is drawn as a regeneration draws it. A handle the drawing has not is still refused.
    /// </summary>
    public sealed class Tsb1StyleModifyInBlockTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// A drawing with a table in style SCHED and a multileader in style CALLOUT in model space, and a second pair in each
        /// style; the first pair is made a block named PACK with -BLOCK (so the block definition holds them) and the block is
        /// placed in model space and in a layout.
        /// </summary>
        internal static CadDocument Open(bool inBlock)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "tsb1.dxf");
            CadMake.Run(
                document,
                "add_table_style",
                new CadMakeArgs().Set("name", "SCHED").Set("title_height", 12.0).Set("data_height", 6.0)
            );
            CadMake.Run(
                document,
                "add_mleader_style",
                new CadMakeArgs().Set("name", "CALLOUT").Set("text_height", 3.5).Set("arrow_size", 3.0)
            );
            AddPair(document, 0.0);
            AddPair(document, 300.0);
            CadLayouts.Add(document, "Sheet", "A4", true);

            if (inBlock)
            {
                string[] first =
                {
                    document.ModelSpace.Block.OfType<DxfTable>().First().Handle,
                    document.ModelSpace.Block.OfType<DxfMLeader>().First().Handle,
                };
                CadCommandSession session = Session(document);
                Run(session, "-BLOCK", "PACK", "0,0", first, Enter);
                DxfBlockTableRecord pack = document.Database.BlockTable["PACK"];
                Assert.Single(pack.OfType<DxfTable>());
                Assert.Single(pack.OfType<DxfMLeader>());
                CadSpace sheet = document.Spaces.First(s => !s.IsModel);
                Assert.True(
                    document
                        .ApplyEdit("INSERT", null, s =>
                        {
                            s.Append(document.ModelSpace, new DxfBlockReference(new GeoPoint3(0, 0, 0), pack));
                            s.Append(document.ModelSpace, new DxfBlockReference(new GeoPoint3(0, -200, 0), pack));
                            s.Append(sheet, new DxfBlockReference(new GeoPoint3(20, 20, 0), pack));
                        })
                        .Succeeded
                );
            }

            document.Regen();
            Frames(document);
            return document;
        }

        private static void AddPair(CadDocument document, double x)
        {
            CadMake.Run(
                document,
                "add_table",
                new CadMakeArgs()
                    .Set("at", new[] { x, 200.0 })
                    .Set("columns", 2.0)
                    .Set("rows", 2.0)
                    .Set("style", "SCHED")
            );
            CadMake.Run(
                document,
                "add_mleader",
                new CadMakeArgs()
                    .Set("arrow", new[] { x + 10.0, 20.0 })
                    .Set("landing", new[] { x + 60.0, 80.0 })
                    .Set("text", "STEEL PLATE")
                    .Set("style", "CALLOUT")
            );
        }

        private static void Frames(CadDocument document)
        {
            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
                document.GetPickIndex(space);
            }
        }

        private static List<List<string>> Drawn(CadDocument document) =>
            document.Spaces.Select(s => DisplayPatchTests.Describe(document.GetDisplay(s))).ToList();

        private static void AssertDrawnAs(CadDocument shown, CadDocument whole, string step)
        {
            whole.Regen();

            foreach (CadSpace space in shown.Spaces)
            {
                CadSpace other = whole.Spaces.First(s => s.Name == space.Name);
                List<string> want = DisplayPatchTests.Describe(whole.GetDisplay(other));
                List<string> have = DisplayPatchTests.Describe(shown.GetDisplay(space));
                Assert.True(
                    want.Count == have.Count,
                    step + ": " + space.Name + " has " + have.Count + " items, not " + want.Count
                );

                for (int i = 0; i < want.Count; i++)
                {
                    Assert.True(
                        string.Equals(want[i], have[i], StringComparison.Ordinal),
                        step + ": " + space.Name + " item " + i + "\n  shown " + have[i] + "\n  regen " + want[i]
                    );
                }
            }
        }

        internal static CadEditResult Taller(CadDocument document)
        {
            CadTableStyleSettings settings = CadTableStyleSettings.Of(
                CadTableStyleEditor.Find(document.Database, "SCHED")
            );
            settings.Data.TextHeight = 9.0;
            settings.Title.TextHeight = 15.0;
            return CadTableStyleEditor.Apply(document, "SCHED", settings);
        }

        internal static CadEditResult Bigger(CadDocument document)
        {
            CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "CALLOUT")
            );
            settings.TextHeight = 6.0;
            settings.ArrowSize = 5.0;
            return CadMLeaderStyleEditor.Apply(document, "CALLOUT", settings);
        }

        private static void Modify(Func<CadDocument, CadEditResult> modify, Func<DxfBlockTableRecord, double> measure)
        {
            CadDocument shown = Open(true);
            CadDocument whole = Open(true);
            List<List<string>> before = Drawn(shown);
            double measuredBefore = measure(shown.Database.BlockTable["PACK"]);

            foreach (CadDocument document in new[] { shown, whole })
            {
                CadEditResult result = modify(document);
                Assert.True(result.Succeeded, result.Message);
            }

            AssertDrawnAs(shown, whole, "modified");
            List<List<string>> after = Drawn(shown);
            Assert.NotEqual(before[0], after[0]);

            // The reference placed in the layout shows it too.
            Assert.NotEqual(before[1], after[1]);
            double measuredAfter = measure(shown.Database.BlockTable["PACK"]);
            Assert.NotEqual(measuredBefore, measuredAfter);

            Assert.True(shown.Undo());
            Assert.True(whole.Undo());
            Assert.Equal(measuredBefore, measure(shown.Database.BlockTable["PACK"]));
            AssertDrawnAs(shown, whole, "undone");
            Assert.Equal(before, Drawn(shown));

            Assert.True(shown.Redo());
            Assert.True(whole.Redo());
            Assert.Equal(measuredAfter, measure(shown.Database.BlockTable["PACK"]));
            AssertDrawnAs(shown, whole, "redone");
            Assert.Equal(after, Drawn(shown));
        }

        [Fact]
        public void TableStyleModified_WithATableInABlock_AppliesToItAndDrawsTheReferencesAsARegenerationDoes() =>
            Modify(Taller, pack => pack.OfType<DxfTable>().Single().Height);

        [Fact]
        public void MultileaderStyleModified_WithAMultileaderInABlock_AppliesToItAndDrawsTheReferencesAsARegenerationDoes() =>
            Modify(Bigger, pack => pack.OfType<DxfMLeader>().Single().TextHeight);

        [Fact]
        public void TableStyleModified_WithNothingInABlock_StillDrawsAsARegenerationDoes()
        {
            CadDocument shown = Open(false);
            CadDocument whole = Open(false);

            foreach (CadDocument document in new[] { shown, whole })
            {
                Assert.True(Taller(document).Succeeded);
                Assert.True(Bigger(document).Succeeded);
            }

            AssertDrawnAs(shown, whole, "modified");
        }

        [Fact]
        public void AnEditOfAHandleTheDrawingHasNot_IsStillRefused()
        {
            CadDocument document = Open(true);
            CadEditResult result = document.ApplyEdit(
                "TEST",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, "FFFFF", "Table style", "SCHED", "SCHED"),
                },
                s => { }
            );
            Assert.False(result.Succeeded);
            Assert.Equal("The drawing has no entity FFFFF.", result.Message);
        }
    }
}
