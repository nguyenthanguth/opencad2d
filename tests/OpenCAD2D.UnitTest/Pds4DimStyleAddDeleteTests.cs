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
    /// A dimension style added (DIMSTYLE New, -DIMSTYLE Save, an <c>entmake</c> of a DIMSTYLE, the ActiveX <c>DimStyles.Add</c>, the
    /// MCP tool add_dimension_style) or deleted (the Manager's Delete, PURGE and -PURGE of an unused style) draws again only the
    /// entities that read the style's name, as DIMSTYLE Modify does (<see cref="Pds1DimStyleDisplayTests"/>): a new style is read by
    /// no entity of the drawing unless one already names it, a deleted one was read by none, so no display list of any space is
    /// dropped. Making a style current changes no list either, since nothing drawn is read from the header's copy of it.
    /// </summary>
    public sealed class Pds4DimStyleAddDeleteTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// The drawing as a file the app opens it: the journal of Undo begins at the text it was read from, so a drawing built in
        /// code is read again from its text first, or Undo would rewind the blocks, handle seed and extents the test made.
        /// </summary>
        private static CadDocument Opened(Action<CadDocument> prepare, Func<CadDocument> start = null)
        {
            CadDocument source = start?.Invoke() ?? Pds1DimStyleDisplayTests.Open();
            prepare?.Invoke(source);
            CadDocument document = CadDocument.From(DxfDatabase.Parse(source.Database.ToText()), "pds4.dxf");
            document.Regen();
            Pds1DimStyleDisplayTests.Frames(document);
            return document;
        }

        /// <summary>
        /// Makes an edit in two copies of a drawing, one whose lists were made before it and one regenerated after it; no list of
        /// the first is dropped (<paramref name="keeps"/>) and every list of it is what the second draws, and Undo and Redo give the
        /// text before and after exactly, each step drawing as a regeneration does.
        /// </summary>
        internal static void Check(
            string step,
            Action<CadDocument> prepare,
            Action<CadDocument> edit,
            bool keeps,
            bool changesText = true,
            Func<CadDocument> from = null
        )
        {
            CadDocument patched = Opened(prepare, from);
            CadDocument whole = Opened(prepare, from);
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(patched);
            string start = patched.Database.ToText();
            string wholeStart = whole.Database.ToText();
            Assert.Equal(wholeStart, start);

            edit(patched);
            edit(whole);

            string changed = patched.Database.ToText();
            Assert.Equal(whole.Database.ToText(), changed);

            if (changesText)
            {
                Assert.NotEqual(start, changed);
            }

            if (keeps)
            {
                foreach (CadSpace space in patched.Spaces)
                {
                    Assert.True(
                        ReferenceEquals(before[space.Name], patched.GetDisplay(space)),
                        step + ": the list of " + space.Name + " was dropped"
                    );
                }
            }

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, step);

            Pds1DimStyleDisplayTests.Frames(patched);
            Assert.True(patched.Undo());
            Assert.True(whole.Undo());
            Assert.Equal(start, patched.Database.ToText());
            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, step + ", undo");

            Assert.True(patched.Redo());
            Assert.True(whole.Redo());
            Assert.Equal(changed, patched.Database.ToText());
            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, step + ", redo");
        }

        private static void Unused(CadDocument document)
        {
            Assert.True(CadDimStyleEditor.Add(document, "Unused", "Standard", null).Succeeded);
            Assert.True(CadDimStyleEditor.Add(document, "Spare", "Standard", null).Succeeded);
        }

        [Fact]
        public void New_OfAStyleThroughTheEditor_DropsNoList()
        {
            Check(
                "DIMSTYLE New",
                null,
                d =>
                    Assert.True(
                        CadDimStyleEditor
                            .Add(d, "Fresh", "Other", new Dictionary<string, object> { ["Dimtxt"] = 7.0 })
                            .Succeeded
                    ),
                true
            );
        }

        [Fact]
        public void Save_OfAStyleThroughTheDimstyleCommand_DropsNoList()
        {
            Check(
                "-DIMSTYLE Save",
                null,
                d =>
                {
                    CadCommandSession session = Session(d);
                    Run(session, "-DIMSTYLE", "S", "Fresh");
                    Assert.False(session.IsRunning);
                    Assert.True(d.Database.DimStyleTable.Has("Fresh"));
                },
                true
            );
        }

        [Fact]
        public void Entmake_OfADimstyle_DropsNoList()
        {
            Check(
                "entmake DIMSTYLE",
                null,
                d =>
                {
                    CadCommandSession session = Session(d);
                    string made = LispEntityTests.Value(
                        session,
                        "(entmake '((0 . \"DIMSTYLE\") (100 . \"AcDbSymbolTableRecord\") "
                            + "(100 . \"AcDbDimStyleTableRecord\") (2 . \"Made\") (70 . 0) (140 . 6.0)))"
                    );
                    Assert.NotEqual("nil", made);
                    Assert.True(d.Database.DimStyleTable.Has("Made"));
                },
                true
            );
        }

        [Fact]
        public void Add_OfAStyleThroughTheActiveX_DropsNoList()
        {
            Check(
                "DimStyles.Add",
                null,
                d =>
                {
                    CadCommandSession session = Session(d);
                    session.Feed("(vl-load-com)");
                    session.Feed("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
                    string made = LispEntityTests.Value(session, "(vla-Add (vla-get-DimStyles doc) \"ByAx\")");
                    Assert.Contains("IAcadDimStyle", made);
                    Assert.True(d.Database.DimStyleTable.Has("ByAx"));
                },
                true
            );
        }

        [Fact]
        public void Add_OfAStyleThroughTheMcpTool_DropsNoList()
        {
            Check(
                "add_dim_style",
                null,
                d =>
                    CadMake.Run(
                        d,
                        "add_dim_style",
                        new CadMakeArgs().Set("name", "ByTool").Set("scale", 2.0).Set("text_height", 3.5)
                    ),
                true
            );
        }

        [Fact]
        public void Delete_OfAnUnusedStyleThroughTheEditor_DropsNoList()
        {
            Check("DIMSTYLE Delete", Unused, d => Assert.True(CadDimStyleEditor.Delete(d, "Unused").Succeeded), true);
        }

        [Fact]
        public void Purge_OfAnUnusedStyle_DropsNoList()
        {
            Check(
                "-PURGE Dimstyles",
                Unused,
                d =>
                {
                    CadCommandSession session = Session(d);
                    Run(session, "-PURGE", "D", "Un*", "N");
                    Assert.False(session.IsRunning);
                    Assert.False(d.Database.DimStyleTable.Has("Unused"));
                    Assert.True(d.Database.DimStyleTable.Has("Spare"));
                },
                true
            );
        }

        [Fact]
        public void Purge_OfAllUnusedStyles_DropsNoListOfADrawingThatHasNoOtherUnusedObject()
        {
            Check(
                "-PURGE Dimstyles *",
                Unused,
                d =>
                {
                    CadCommandSession session = Session(d);
                    Run(session, "-PURGE", "D", "*", "N");
                    Assert.False(session.IsRunning);
                    Assert.False(d.Database.DimStyleTable.Has("Unused"));
                    Assert.False(d.Database.DimStyleTable.Has("Spare"));
                },
                true
            );
        }

        private static readonly Dictionary<string, object> Dot = new Dictionary<string, object> { ["Dimblk"] = "Dot" };

        [Fact]
        public void New_OfAStyleThatMakesAnArrowheadBlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Check(
                "DIMSTYLE New, Dimblk Dot",
                null,
                d =>
                {
                    Assert.False(d.Database.BlockTable.Has("_Dot"));
                    Assert.True(CadDimStyleEditor.Add(d, "Arrow", "Standard", Dot).Succeeded);
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void New_OfAStyleThatMakesAnArrowheadBlockNoInsertNames_DropsNoList()
        {
            Check(
                "DIMSTYLE New, Dimblk Dot, no insert",
                null,
                d =>
                {
                    Assert.True(CadDimStyleEditor.Add(d, "Arrow", "Standard", Dot).Succeeded);
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                true
            );
        }

        [Fact]
        public void DesignCenter_CopyOfAStyleWithAnArrowheadAnInsertAlreadyNames_DrawsItAgain_AsARegenDoes()
        {
            CadDocument library = Blank();
            Assert.True(CadDimStyleEditor.Add(library, "Arrow", "Standard", Dot).Succeeded);
            Check(
                "Design Center, Dimblk Dot",
                null,
                d =>
                {
                    CadDesignCenterResult result = CadDesignCenter.Add(
                        d,
                        CadDesignCenterDrawing.Of(library, "library.dxf"),
                        CadDesignCenterKind.Dimstyles,
                        new[] { "Arrow" }
                    );
                    Assert.True(result.Succeeded, string.Concat(result.Failed));
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        /// <summary>Why a Remote commit that adds a style needs no check for a block made: the blocks it adds are the ones it lists.</summary>
        [Fact]
        public void TableRecordsAdd_OfAStyle_BringsNoArrowheadBlockItDoesNotList()
        {
            CadDocument target = Blank();
            var fragment = new DxfDatabase("AC1027");
            var arrow = new DxfDimStyleTableRecord { Name = "Arrow" };
            fragment.DimStyleTable.Add(arrow);
            arrow.Dimblk = CadArrowheads.Ensure(fragment, "Dot");

            CadTableRecords.Add(
                target.Database,
                fragment,
                new string[0],
                new string[0],
                new string[0],
                new[] { "Arrow" }
            );

            Assert.True(target.Database.DimStyleTable.Has("Arrow"));
            Assert.False(target.Database.BlockTable.Has("_Dot"));
        }

        /// <summary>A style Par with a child Par$0 that a dimension and a leader are drawn in.</summary>
        private static void ParentAndChild(CadDocument document)
        {
            DxfDatabase db = document.Database;
            Assert.True(CadDimStyleEditor.Add(document, "Par", "Standard", null).Succeeded);
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Par$0" });
            db.ModelSpace.AppendEntity(Pds1DimStyleDisplayTests.Dimension(db, 0, 700, "Par$0"));
            var leader = new DxfLeader { DimensionStyleName = "Par$0" };
            leader.AppendVertex(new GeoPoint3(10, 800, 0));
            leader.AppendVertex(new GeoPoint3(40, 830, 0));
            db.ModelSpace.AppendEntity(leader);
        }

        [Fact]
        public void Purge_OfAParentStyleWhoseChildIsUsed_KeepsBoth_AsAutoCAD2021Does()
        {
            Check(
                "-PURGE Par",
                ParentAndChild,
                d =>
                {
                    CadCommandSession session = Session(d);
                    Run(session, "-PURGE", "D", "Par", "N");
                    Assert.False(session.IsRunning);
                    Assert.True(d.Database.DimStyleTable.Has("Par"));
                    Assert.True(d.Database.DimStyleTable.Has("Par$0"));
                },
                true,
                changesText: false
            );
        }

        /// <summary>A leader of a style the drawing has none of: it is drawn as the fallback, and from the style once there is one.</summary>
        private static void LeaderOfGhost(CadDocument document)
        {
            var leader = new DxfLeader { DimensionStyleName = "Ghost" };
            leader.AppendVertex(new GeoPoint3(10, 600, 0));
            leader.AppendVertex(new GeoPoint3(40, 630, 0));
            document.Database.ModelSpace.AppendEntity(leader);
        }

        [Fact]
        public void New_OfAStyleALeaderAlreadyNames_DrawsThatLeaderAgain_AsARegenDoes_AndKeepsTheRest()
        {
            CadDocument patched = Opened(LeaderOfGhost);
            CadDocument whole = Opened(LeaderOfGhost);
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(patched);
            List<string> was = DisplayPatchTests.Describe(before["Model"]);
            var big = new Dictionary<string, object> { ["Dimasz"] = 12.0 };

            Assert.True(CadDimStyleEditor.Add(patched, "Ghost", "Standard", big).Succeeded);
            Assert.True(CadDimStyleEditor.Add(whole, "Ghost", "Standard", big).Succeeded);

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "New Ghost");
            Assert.NotEqual(was, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));

            // A layout with a viewport shows model space, so its viewport is drawn again; one with none keeps its list.
            foreach (CadSpace space in patched.Spaces.Where(s => !s.IsModel && !s.Block.OfType<DxfViewport>().Any()))
            {
                Assert.Same(before[space.Name], patched.GetDisplay(space));
            }

            Assert.True(
                Pds1DimStyleDisplayTests.Shared(before["Model"], patched.GetDisplay(patched.ModelSpace))
                    >= before["Model"].Count - 3,
                "only the leader and what draws it is drawn again"
            );
        }

        [Fact]
        public void SetCurrent_OfAStyle_DropsNoList_AndRestoreDrawsAsARegenDoes()
        {
            Check(
                "SetCurrent",
                null,
                d =>
                {
                    Assert.True(CadDimStyleEditor.SetCurrent(d, "Other").Succeeded);
                    Assert.Equal("Other", CadDimStyleEditor.Current(d.Database));
                },
                true
            );
            Check(
                "-DIMSTYLE Restore",
                null,
                d =>
                {
                    CadCommandSession session = Session(d);
                    Run(session, "-DIMSTYLE", "Restore", "Other");
                    Assert.False(session.IsRunning);
                    Assert.Equal("Other", CadDimStyleEditor.Current(d.Database));
                },
                true
            );
        }
    }
}
