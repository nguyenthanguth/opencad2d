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
        private static CadDocument Opened(Action<CadDocument> prepare)
        {
            CadDocument source = Pds1DimStyleDisplayTests.Open();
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
        private static void Check(
            string step,
            Action<CadDocument> prepare,
            Action<CadDocument> edit,
            bool keeps,
            bool changesText = true
        )
        {
            CadDocument patched = Opened(prepare);
            CadDocument whole = Opened(prepare);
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
