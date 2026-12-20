using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A text style, linetype, layer, layout, table style, multileader style, cell style, multiline style or layer filter made,
    /// renamed or deleted, and a block saved or redefined, draws what a regeneration draws. These edits no longer draw the
    /// drawing again as a whole: a record nothing drawn reads is left out, the entities that name it are the only ones drawn
    /// again, and the display lists, pick indexes and index of handles are kept. Each test gives the same edit to two copies of
    /// a drawing, regenerates one, and compares every item of every space, item by item, the pick order, and that every handle of
    /// the regenerated drawing is found in the other.
    /// </summary>
    public sealed class Sp04TableRecordDisplayTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// A drawing of R2013 with lines, texts, blocks and references in model space, in a block and in a layout: a text style
        /// Foo that the texts are drawn in (a slanted, narrow SHX), one named Spare that none uses, one named Ghost that a text
        /// names and the drawing has not; a linetype DASHED2 a layer and a line use, one named LOADME that a line names and the
        /// drawing has not; layers Steel, Iron, Zinc (lines in model space only) and Spare (none on it); a layout named Layout1.
        /// </summary>
        internal static CadDocument Open()
        {
            var db = new DxfDatabase("AC1027");
            CadLinetypes.Add(db, CadLinetypeFile.ParsePattern("DASHED2", "Dashed", "A,10,-5"));
            CadLinetypes.Add(db, CadLinetypeFile.ParsePattern("LOADME", "Loadme", "A,10,-5"));
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Ghost", FileName = "txt.shx" });
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "Steel",
                    ColorIndex = 3,
                    LinetypeName = "DASHED2",
                }
            );
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Iron", ColorIndex = 5 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Zinc", ColorIndex = 6 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Spare", ColorIndex = 4 });
            db.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "Foo",
                    FileName = "txt.shx",
                    XScale = 0.6,
                    ObliquingAngle = 0.3,
                }
            );
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Spare", FileName = "txt.shx" });
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "Steel" });
            box.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)) { Layer = "Iron" });
            box.AppendEntity(Text("In box", 1, 5, "Foo"));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(50, 100, 0)));
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 110, 0), new GeoPoint3(50, 110, 0)) { Layer = "Steel" }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 120, 0), new GeoPoint3(50, 120, 0)) { Layer = "Zinc" }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 130, 0), new GeoPoint3(50, 130, 0)) { Linetype = "DASHED2" }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 140, 0), new GeoPoint3(50, 140, 0)) { Linetype = "LOADME" }
            );
            db.ModelSpace.AppendEntity(Text("Hello", 0, 150, "Foo"));
            db.ModelSpace.AppendEntity(Text("Boo", 0, 160, "Ghost"));
            var words = new DxfMText
            {
                Contents = "Many words\\Pon two lines",
                TextHeight = 4.0,
                Width = 60.0,
            };
            words.Location = new GeoPoint3(0, 180, 0);
            words.TextStyleName = "Foo";
            db.ModelSpace.AppendEntity(words);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), box));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 0, 0), box) { Layer = "Steel" });
            DxfBlockTableRecord sheet = db.PaperSpace;
            sheet.AppendEntity(new DxfBlockReference(new GeoPoint3(30, 30, 0), box));
            sheet.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(80, 0, 0)) { Layer = "Steel" });
            sheet.AppendEntity(Text("On the sheet", 10, 50, "Foo"));

            // The records of LOADME and of Ghost are taken out of the text: the entities that name them were drawn as the default.
            string text = db.ToText();

            foreach (
                string table in new[]
                {
                    "LTYPE\n(?:(?!  0\n).*\n)*?  2\nLOADME",
                    "STYLE\n(?:(?!  0\n).*\n)*?  2\nGhost",
                }
            )
            {
                text = Regex.Replace(text, "  0\n" + table + "\n(?:(?!  0\n).*\n)*", string.Empty);
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "sp04.dxf");
            Assert.False(document.Database.LinetypeTable.Has("LOADME"));
            Assert.False(document.Database.TextStyleTable.Has("Ghost"));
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
            Frames(document);
            return document;
        }

        private static DxfDBText Text(string words, double x, double y, string style)
        {
            var text = new DxfDBText
            {
                TextString = words,
                Height = 4.0,
                Position = new GeoPoint3(x, y, 0),
            };
            text.TextStyleName = style;
            return text;
        }

        private static void Frames(CadDocument document)
        {
            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
                document.GetPickIndex(space);
            }
        }

        private static string[] Handles(DisplayList2 list)
        {
            var handles = new string[list.RunCount];

            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = list.RunHandle(i);
            }

            return handles;
        }

        /// <summary>Every space of the patched drawing as a regeneration of the whole one draws it: the runs, every item, the pick order, and the handles found.</summary>
        private static void AssertAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();
            Assert.Equal(whole.Spaces.Select(s => s.Name), patched.Spaces.Select(s => s.Name));

            foreach (CadSpace space in patched.Spaces)
            {
                CadSpace other = whole.Spaces.First(s => s.Name == space.Name);
                DisplayList2 expected = whole.GetDisplay(other);
                DisplayList2 got = patched.GetDisplay(space);
                Assert.Equal(Handles(expected), Handles(got));
                List<string> want = DisplayPatchTests.Describe(expected);
                List<string> have = DisplayPatchTests.Describe(got);
                Assert.True(
                    want.Count == have.Count,
                    step + ": " + space.Name + " has " + have.Count + " items, not " + want.Count
                );

                for (int i = 0; i < want.Count; i++)
                {
                    if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                    {
                        Assert.Fail(
                            step
                                + ": "
                                + space.Name
                                + " item "
                                + i
                                + "\n  patched "
                                + have[i]
                                + "\n  regen   "
                                + want[i]
                        );
                    }
                }

                foreach (
                    double[] point in new[]
                    {
                        new[] { 5.0, 0.0 },
                        new[] { 105.0, 5.0 },
                        new[] { 25.0, 100.0 },
                        new[] { 25.0, 110.0 },
                        new[] { 35.0, 30.0 },
                    }
                )
                {
                    Assert.Equal(
                        whole.GetPickIndex(other).Pick(point[0], point[1], 3.0),
                        patched.GetPickIndex(space).Pick(point[0], point[1], 3.0)
                    );
                }

                foreach (DxfEntity entity in other.Block.Where(e => !e.IsErased && !string.IsNullOrEmpty(e.Handle)))
                {
                    DxfEntity found = patched.FindEntity(entity.Handle);
                    Assert.True(found != null, step + ": the handle " + entity.Handle + " is not found");
                    Assert.Equal(entity.GetType(), found.GetType());
                }
            }
        }

        /// <summary>
        /// Gives the same edit to two copies of the drawing and compares them as <see cref="AssertAsRegen"/> says.
        /// </summary>
        /// <param name="step">What the edit is, for a failure.</param>
        /// <param name="edit">The edit, made on each copy; true where it made a change.</param>
        /// <param name="keepsLists">Whether the display lists of every space stay the very lists they were.</param>
        /// <param name="prepare">What is done to each copy first, and drawn, before the lists are taken; it may write outside the undo list.</param>
        /// <param name="undoes">Whether the edit is undone and redone, each compared; false for an edit that writes into the drawing outside the undo list.</param>
        internal static CadDocument Check(
            string step,
            Func<CadDocument, bool> edit,
            bool keepsLists,
            bool undoes = true,
            Action<CadDocument> prepare = null
        )
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            if (prepare != null)
            {
                prepare(patched);
                prepare(whole);
            }

            DisplayList2[] before = patched.Spaces.Select(patched.GetDisplay).ToArray();
            Assert.True(edit(patched), step + ": the edit was refused on the first copy");
            Assert.True(edit(whole), step + ": the edit was refused on the second copy");

            if (keepsLists)
            {
                DisplayList2[] after = patched.Spaces.Select(patched.GetDisplay).ToArray();

                for (int i = 0; i < before.Length; i++)
                {
                    Assert.True(
                        ReferenceEquals(before[i], after[i]),
                        step + ": the list of " + patched.Spaces[i].Name + " was made again"
                    );
                }
            }

            AssertAsRegen(patched, whole, step);

            if (!undoes)
            {
                return patched;
            }

            Assert.True(patched.Undo());
            Assert.True(whole.Undo());
            AssertAsRegen(patched, whole, step + ", undone");
            Assert.True(patched.Redo());
            Assert.True(whole.Redo());
            AssertAsRegen(patched, whole, step + ", redone");
            return patched;
        }

        internal static bool Done(CadEditResult result) => result.Succeeded;

        [Fact]
        public void ANewTextStyleNoTextNames_DrawsNothingAgain_AsARegenerationDraws() =>
            Check("New text style", d => Done(CadTextStyleEditor.Add(d, "Fresh", "Foo")), true);

        [Fact]
        public void ANewTextStyleATextNamedBeforeThereWasOne_DrawsThatTextInIt_AsARegenerationDraws() =>
            Check("New text style Ghost", d => Done(CadTextStyleEditor.Add(d, "Ghost", "Foo")), false);

        [Fact]
        public void ATextStyleRenamed_WhichTheTextsFollow_DrawsThemAsBefore_AsARegenerationDraws() =>
            Check("Rename text style", d => Done(CadTextStyleEditor.Rename(d, "Foo", "Bar")), true);

        [Fact]
        public void ATextStyleRenamedToTheNameATextHadNoStyleOf_DrawsThatTextInIt_AsARegenerationDraws() =>
            Check("Rename text style to Ghost", d => Done(CadTextStyleEditor.Rename(d, "Foo", "Ghost")), false);

        [Fact]
        public void AnUnusedTextStyleDeleted_DrawsNothingAgain_AsARegenerationDraws() =>
            Check("Delete text style", d => Done(CadTextStyleEditor.Delete(d, "Spare")), true);

        [Fact]
        public void ATextStyleRenamedAndRenamedBack_DrawsAsARegenerationDraws() =>
            Check(
                "Rename text style, and back",
                d =>
                    Done(CadTextStyleEditor.Rename(d, "Foo", "Bar"))
                    && Done(CadTextStyleEditor.Rename(d, "Bar", "Foo")),
                false
            );

        [Fact]
        public void ALinetypeLoadedNoEntityNames_DrawsNothingAgain_AsARegenerationDraws() =>
            Check(
                "Load linetype FRESH",
                d =>
                    CadLinetypes
                        .Load(
                            d,
                            new[] { CadLinetypeFile.ParsePattern("FRESH", "Fresh", "A,10,-5") },
                            CadLinetypeFile.BuiltInName
                        )
                        .Result.Succeeded,
                true
            );

        [Fact]
        public void ALinetypeLoadedThatALineNamedBeforeThereWasOne_DrawsThatLineDashed_AsARegenerationDraws() =>
            Check(
                "Load linetype LOADME",
                d =>
                    CadLinetypes
                        .Load(
                            d,
                            new[] { CadLinetypeFile.ParsePattern("LOADME", "Loadme", "A,6,-3") },
                            CadLinetypeFile.BuiltInName
                        )
                        .Result.Succeeded,
                false
            );

        [Fact]
        public void ALinetypeRenamed_WhichTheEntitiesAndLayersFollow_DrawsThemAsBefore_AsARegenerationDraws() =>
            Check("Rename linetype", d => Done(CadLinetypes.Rename(d, "DASHED2", "DASH3")), true);

        [Fact]
        public void ALayerRenamed_DrawsTheEntitiesOnIt_AsARegenerationDraws()
        {
            CadDocument patched = Check("Rename layer", d => Done(CadLayerEditor.Rename(d, "Steel", "Girder")), false);
            Assert.True(patched.Database.LayerTable.Has("Girder"));
        }

        [Fact]
        public void AnEmptyLayerRenamed_DrawsNothingAgain_AsARegenerationDraws() =>
            Check("Rename empty layer", d => Done(CadLayerEditor.Rename(d, "Spare", "Spare2")), false);

        [Fact]
        public void AnEmptyLayerDeleted_DrawsNothingAgain_AsARegenerationDraws() =>
            Check("Delete layer", d => Done(CadLayerEditor.Delete(d, "Spare")), true);

        [Fact]
        public void ALayerDeletedAndAnEntityPutOnItsNameAfter_IsDrawnAsOneOnALayerWithNoRecord()
        {
            Check(
                "Delete layer, then a line on it",
                d =>
                {
                    bool done = CadLayerEditor.Delete(d, "Spare").Succeeded;
                    d.ModelSpace.Block.AppendEntity(
                        new DxfLine(new GeoPoint3(0, 170, 0), new GeoPoint3(50, 170, 0)) { Layer = "Spare" }
                    );
                    d.Regen();
                    Frames(d);
                    return done;
                },
                false,
                false
            );
        }

        [Fact]
        public void LayersMerged_WhoseObjectsAreAllInSpaces_DrawsAsARegenerationDraws() =>
            Check("Merge layers", d => Done(CadLayerEditor.Merge(d, new[] { "Zinc" }, "Steel")), false);

        [Fact]
        public void LayersMerged_WithAnObjectInABlock_DrawsAsARegenerationDraws() =>
            Check("Merge layers with a block", d => Done(CadLayerEditor.Merge(d, new[] { "Iron" }, "Steel")), false);

        [Fact]
        public void LayersDeletedWithTheirObjects_DrawsAsARegenerationDraws() =>
            Check("LAYDEL", d => Done(CadLayerEditor.DeleteWithObjects(d, new[] { "Zinc" })), false);

        [Fact]
        public void ALayerFilterMadeEditedAndDeleted_DrawsNothingAgain_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 model = patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadLayerFilters.AddProperty(d, Array.Empty<string>(), "Steels", "NAME==\"St*\"").Succeeded);
                Assert.True(CadLayerFilters.Rename(d, new[] { "Steels" }, "Iron things").Succeeded);
                Assert.True(CadLayerFilters.Delete(d, new[] { "Iron things" }).Succeeded);
            }

            Assert.Same(model, patched.GetDisplay(patched.ModelSpace));
            AssertAsRegen(patched, whole, "Layer filters");
        }

        [Fact]
        public void ALayoutMade_KeepsTheListsOfTheOtherSpaces_AndDrawsAsARegenerationDraws() =>
            Check("New layout", d => Run(Session(d), "-LAYOUT", "N", "Sheet2") != null, true);

        [Fact]
        public void ALayoutRenamed_KeepsModelSpace_AndDrawsAsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 model = patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument d in new[] { patched, whole })
            {
                Run(Session(d), "-LAYOUT", "Rename", "Layout1", "Plan");
            }

            Assert.Same(model, patched.GetDisplay(patched.ModelSpace));
            Assert.Equal("Plan", patched.Spaces.Last().Name);
            AssertAsRegen(patched, whole, "Rename layout");
        }

        [Fact]
        public void ALayoutCopied_KeepsModelSpace_AndDrawsAsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 model = patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument d in new[] { patched, whole })
            {
                Run(Session(d), "-LAYOUT", "Copy", "Layout1", "Sheet copy");
            }

            Assert.Same(model, patched.GetDisplay(patched.ModelSpace));
            Assert.Equal(3, patched.Spaces.Count);
            AssertAsRegen(patched, whole, "Copy layout");
        }

        [Fact]
        public void ALayoutDeleted_AndLayoutsReordered_KeepModelSpace_AndDrawAsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 model = patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument d in new[] { patched, whole })
            {
                Run(Session(d), "-LAYOUT", "N", "Sheet2");
                Run(Session(d), "-LAYOUT", "N", "Sheet3");
                CadLayouts.Move(d, "Sheet3", "Layout1");
                Run(Session(d), "-LAYOUT", "D", "Sheet2");
            }

            Assert.Same(model, patched.GetDisplay(patched.ModelSpace));
            Assert.Equal(new[] { "Model", "Sheet3", "Layout1" }, patched.Spaces.Select(s => s.Name));
            AssertAsRegen(patched, whole, "Delete and reorder layouts");
        }

        [Fact]
        public void TheShownLayoutRenamed_IsToldTouched_SoThatItIsDrawnFromItsNewList()
        {
            CadDocument document = Open();
            document.ShowSpace(document.Spaces.Last());
            var touched = new List<string>();
            document.Changed += (sender, e) => touched.AddRange(e.Spaces.Select(s => s.Name));
            Run(Session(document), "-LAYOUT", "Rename", "Layout1", "Plan");
            Assert.Contains("Plan", touched);
            Assert.DoesNotContain("Model", touched);
        }

        [Fact]
        public void TableStylesMadeRenamedAndDeleted_DrawNothingAgain_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2[] before = patched.Spaces.Select(patched.GetDisplay).ToArray();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadTableStyleEditor.Add(d, "Plan", null).Succeeded);
                Assert.True(CadTableStyleEditor.Rename(d, "Plan", "Schedule").Succeeded);
                Assert.True(CadTableStyleEditor.Delete(d, "Schedule").Succeeded);
            }

            Assert.True(before.SequenceEqual(patched.Spaces.Select(patched.GetDisplay), ReferenceComparer.Instance));
            AssertAsRegen(patched, whole, "Table styles");
        }

        [Fact]
        public void MultileaderStylesMadeRenamedAndDeleted_DrawNothingAgain_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadMLeaderStyleEditor.AddStandard(d).Succeeded);
            }

            Frames(patched);
            DisplayList2[] before = patched.Spaces.Select(patched.GetDisplay).ToArray();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadMLeaderStyleEditor.Add(d, "Memo", "Standard").Succeeded);
                Assert.True(CadMLeaderStyleEditor.Rename(d, "Memo", "Note").Succeeded);
                Assert.True(CadMLeaderStyleEditor.Delete(d, "Note").Succeeded);
            }

            Assert.True(before.SequenceEqual(patched.Spaces.Select(patched.GetDisplay), ReferenceComparer.Instance));
            AssertAsRegen(patched, whole, "Multileader styles");
        }

        [Fact]
        public void ATableStyleWritten_DrawsTheTablesInIt_AsARegenerationDraws() =>
            Check(
                "Modify table style",
                d =>
                {
                    CadTableStyleSettings settings = CadTableStyleSettings.Of(
                        CadTableStyleEditor.Find(d.Database, "SCHED")
                    );
                    settings.Cell(DxfRowType.DataRow).TextHeight = 9.0;
                    return Done(CadTableStyleEditor.Apply(d, "SCHED", settings));
                },
                false
            );

        [Fact]
        public void ATableStyleRenamedWhichATableIsDrawnIn_DrawsAsARegenerationDraws() =>
            Check("Rename table style", d => Done(CadTableStyleEditor.Rename(d, "SCHED", "SCHED2")), true);

        [Fact]
        public void AMultileaderStyleWritten_DrawsTheMultileadersInIt_AsARegenerationDraws() =>
            Check(
                "Modify multileader style",
                d =>
                {
                    CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(
                        CadMLeaderStyleEditor.Find(d.Database, "CALLOUT")
                    );
                    settings.ArrowSize = 6.0;
                    return Done(CadMLeaderStyleEditor.Apply(d, "CALLOUT", settings));
                },
                false
            );

        [Fact]
        public void AMultileaderStyleRenamedWhichAMultileaderIsDrawnIn_DrawsAsARegenerationDraws() =>
            Check("Rename multileader style", d => Done(CadMLeaderStyleEditor.Rename(d, "CALLOUT", "NOTE")), true);

        [Fact]
        public void CellStylesMadeRenamedAndDeleted_DrawNothingAgain_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadTableStyleEditor.Add(d, "Plan", null).Succeeded);
            }

            Frames(patched);
            DisplayList2[] before = patched.Spaces.Select(patched.GetDisplay).ToArray();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadTableEditor.CreateCellStyle(d, "Plan", "Total", "Data").Succeeded);
                Assert.True(CadTableEditor.RenameCellStyle(d, "Plan", "Total", "Sum").Succeeded);
                Assert.True(CadTableEditor.DeleteCellStyle(d, "Plan", "Sum").Succeeded);
            }

            Assert.True(before.SequenceEqual(patched.Spaces.Select(patched.GetDisplay), ReferenceComparer.Instance));
            AssertAsRegen(patched, whole, "Cell styles");
        }

        [Fact]
        public void MultilineStylesMadeRenamedAndDeleted_DrawNothingAgain_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            // The first style written makes STANDARD, which a multiline of a drawing with none may name: it is drawn again.
            foreach (CadDocument d in new[] { patched, whole })
            {
                Run(Session(d), "MLSTYLE", "N", "WALL", Enter, "C", "WALL", Enter);
            }

            AssertAsRegen(patched, whole, "First multiline style");
            DisplayList2[] before = patched.Spaces.Select(patched.GetDisplay).ToArray();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Run(Session(d), "MLSTYLE", "N", "WALL2", Enter, Enter);
                Run(Session(d), "MLSTYLE", "R", "WALL2", "WALL3", Enter);
                Run(Session(d), "MLSTYLE", "D", "WALL3", Enter);
            }

            Assert.True(before.SequenceEqual(patched.Spaces.Select(patched.GetDisplay), ReferenceComparer.Instance));
            AssertAsRegen(patched, whole, "Multiline styles");
        }

        /// <summary>A multiline of the style WALL2 drawn while the drawing has no such style (the style taken out), model space drawn.</summary>
        private static void MlineOfAMissingStyle(CadDocument d)
        {
            Run(Session(d), "MLSTYLE", "N", "WALL2", Enter, Enter);
            Run(Session(d), "MLINE", "ST", "WALL2", P(0, 600), P(100, 600), Enter);
            d.Database.MLStyleDictionary.Remove("WALL2");
            d.Regen();
            Frames(d);
        }

        [Fact]
        public void AMultilineStyleMadeThatAMultilineNamed_DrawsTheMultiline_AsARegenerationDraws() =>
            Check(
                "MLSTYLE New of a name a multiline has",
                d => Run(Session(d), "MLSTYLE", "N", "WALL2", Enter, Enter) != null,
                false,
                false,
                MlineOfAMissingStyle
            );

        [Fact]
        public void AMultilineStyleRenamedToTheNameAMultilineHas_DrawsTheMultiline_AsARegenerationDraws() =>
            Check(
                "MLSTYLE Rename to a name a multiline has",
                d => Run(Session(d), "MLSTYLE", "R", "WALL3", "WALL2", Enter) != null,
                false,
                false,
                d =>
                {
                    Run(Session(d), "MLSTYLE", "N", "WALL3", Enter, Enter);
                    MlineOfAMissingStyle(d);
                }
            );

        [Fact]
        public void LayersMerged_WhileTheBlockEditorIsOpenOnABlockWithObjectsOnThem_DrawsTheReferences_AsARegenerationDraws() =>
            Check(
                "LAYMRG in the Block Editor",
                d => OpenEditor(d) && Done(CadLayerEditor.Merge(d, new[] { "Iron" }, "Steel")),
                false,
                false
            );

        [Fact]
        public void LayersDeletedWithTheirObjects_WhileTheBlockEditorIsOpenOnABlockWithObjectsOnThem_DrawsTheReferences_AsARegenerationDraws() =>
            Check(
                "LAYDEL in the Block Editor",
                d => OpenEditor(d) && Done(CadLayerEditor.DeleteWithObjects(d, new[] { "Iron" })),
                false,
                false
            );

        private static bool OpenEditor(CadDocument d)
        {
            bool opened = d.OpenBlockEditor("BOX").Succeeded;
            d.GetDisplay(d.BlockEditor.Space);
            return opened;
        }

        [Fact]
        public void TheBlockEditorSavedOnABlock_DrawsTheReferencesAnew_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(d.OpenBlockEditor("BOX").Succeeded);
                d.GetDisplay(d.BlockEditor.Space);
                Run(Session(d), "LINE", P(0, 0), P(10, 10), Enter);
                Assert.True(d.SaveBlock().Succeeded);
                Assert.True(d.CloseBlockEditor(false).Succeeded);
            }

            AssertAsRegen(patched, whole, "BSAVE");
        }

        [Fact]
        public void ABlockRedefined_ByTheBlockCommand_DrawsItsReferencesAnew_AsARegenerationDraws()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument d in new[] { patched, whole })
            {
                string line = d.ModelSpace.Block.First(e => e is DxfLine && e.Layer == "Zinc").Handle;
                Run(Session(d), "-BLOCK", "BOX", "Y", P(0, 120), new[] { line }, Enter);
            }

            AssertAsRegen(patched, whole, "BLOCK redefinition");
        }

        private sealed class ReferenceComparer : IEqualityComparer<DisplayList2>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(DisplayList2 x, DisplayList2 y) => ReferenceEquals(x, y);

            public int GetHashCode(DisplayList2 obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
