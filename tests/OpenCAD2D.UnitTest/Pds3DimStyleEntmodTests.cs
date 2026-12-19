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
    /// A dimension style changed through AutoLISP <c>entmod</c> of its table record, or renamed (RENAME, the ActiveX <c>Name</c>), draws again only the entities that read the
    /// style at display time (the leaders and tolerances drawn in it or in a child style of it, and the INSERTs of a block that
    /// holds one), as DIMSTYLE Modify does (<see cref="Pds1DimStyleDisplayTests"/>), and drops no other list. The pictures of the
    /// dimensions are left as they were: AutoCAD 2021 (accoreconsole, <c>(entmod (append (entget (tblobjname "DIMSTYLE" "B"))
    /// (list (cons 140 5.0))))</c> on a style B with a linear dimension of 0.18 text) gives the record DIMTXT 5.0 and leaves the
    /// text of the dimension at 0.18 after the entmod, after REGEN and after DIMREGEN. This library's ActiveX has no member that
    /// writes a style's variables (IAcadDimStyle has Name), so entmod is the one such write through AutoLISP.
    /// </summary>
    public sealed class Pds3DimStyleEntmodTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// The drawing as a file the app opens it: the journal of Undo begins at the text it was read from, so a drawing built in
        /// code is read again from its text first, or Undo would rewind the blocks, handle seed and extents the test made.
        /// </summary>
        private static CadDocument Opened()
        {
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(Pds1DimStyleDisplayTests.Open().Database.ToText()),
                "pds3.dxf"
            );
            document.Regen();
            Pds1DimStyleDisplayTests.Frames(document);
            return document;
        }

        /// <summary>The entmod of a style's record with a group added after the list entget gives, as a routine appends one.</summary>
        private static void Entmod(CadDocument document, string style, string group)
        {
            CadCommandSession session = Session(document);
            LispEntityTests.Value(session, "(setq e (tblobjname \"DIMSTYLE\" \"" + style + "\"))");
            string answer = LispEntityTests.Value(session, "(entmod (append (entget e) (list " + group + ")))");
            Assert.NotEqual("nil", answer);
        }

        [Fact]
        public void Entmod_OfAStyle_DrawsLeadersTolerancesAndInserts_AsARegenDoes()
        {
            CadDocument patched = Pds1DimStyleDisplayTests.Open();
            CadDocument whole = Pds1DimStyleDisplayTests.Open();
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(patched);
            List<string> was = DisplayPatchTests.Describe(before["Model"]);

            Entmod(patched, "Standard", "(cons 41 6.0)");
            Entmod(whole, "Standard", "(cons 41 6.0)");

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "entmod Standard");
            Assert.NotEqual(was, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));
        }

        [Fact]
        public void Entmod_OfAStylesTextHeight_DrawsTheTolerancesFrameAgain_AsARegenDoes()
        {
            CadDocument patched = Pds1DimStyleDisplayTests.Open();
            CadDocument whole = Pds1DimStyleDisplayTests.Open();
            DisplayList2 before = Pds1DimStyleDisplayTests.Frames(patched)["Model"];
            string tolerance = patched.ModelSpace.Block.OfType<DxfTolerance>().Single().Handle;
            List<string> was = DisplayPatchTests.Describe(before);

            Entmod(patched, "Standard", "(cons 140 5.0)");
            Entmod(whole, "Standard", "(cons 140 5.0)");

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "entmod Standard DIMTXT");
            DisplayList2 after = patched.GetDisplay(patched.ModelSpace);
            Assert.NotEqual(was, DisplayPatchTests.Describe(after));
            DisplayRun run = after.Runs.Single(r => r.Handle == tolerance);

            for (int k = 0; k < run.Count; k++)
            {
                DisplayRun old = before.Runs.Single(r => r.Handle == tolerance);
                Assert.NotSame(before.Items[old.Start + k], after.Items[run.Start + k]);
            }
        }

        [Fact]
        public void Entmod_OfAStyle_KeepsTheItemsOfTheEntitiesThatDoNotReadIt()
        {
            CadDocument document = Pds1DimStyleDisplayTests.Open();
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            string[] left = document
                .ModelSpace.Block.Where(e => e is DxfLine || e is DxfCircle)
                .Select(e => e.Handle)
                .Concat(
                    document
                        .ModelSpace.Block.OfType<DxfDimension>()
                        .Where(d => d.DimensionStyleName == "Other")
                        .Select(d => d.Handle)
                )
                .ToArray();

            Entmod(document, "Standard", "(cons 41 6.0)");

            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.True(Pds1DimStyleDisplayTests.Shared(before, after) >= left.Length);
            Assert.True(Pds1DimStyleDisplayTests.Shared(before, after) < before.Count, "the leader is drawn again");

            foreach (string handle in left)
            {
                DisplayRun was = before.Runs.Single(r => r.Handle == handle);
                DisplayRun now = after.Runs.Single(r => r.Handle == handle);
                Assert.Equal(was.Count, now.Count);

                for (int k = 0; k < was.Count; k++)
                {
                    Assert.Same(before.Items[was.Start + k], after.Items[now.Start + k]);
                }
            }
        }

        [Fact]
        public void Entmod_OfAStyle_LeavesThePicturesOfItsDimensionsAsTheyWere()
        {
            CadDocument document = Pds1DimStyleDisplayTests.Open();
            DxfDimension dimension = document
                .ModelSpace.Block.OfType<DxfDimension>()
                .First(d => d.DimensionStyleName == "Standard");
            DxfBlockTableRecord picture = dimension.DimBlock;
            string was = string.Join(";", picture.Select(e => e.Handle + e.GetType().Name));

            Entmod(document, "Standard", "(cons 140 5.0)");

            Assert.Same(picture, dimension.DimBlock);
            Assert.Equal(was, string.Join(";", picture.Select(e => e.Handle + e.GetType().Name)));
        }

        [Fact]
        public void Entmod_OfAStyleOnlyASheetReads_KeepsTheListsOfEveryOtherSpace()
        {
            CadDocument document = Pds1DimStyleDisplayTests.Open();
            Assert.True(CadDimStyleEditor.Add(document, "SheetOnly", "Standard", null).Succeeded);
            CadSpace second = Pds1DimStyleDisplayTests.Layout(document, 1);
            var leader = new DxfLeader { DimensionStyleName = "SheetOnly" };
            leader.AppendVertex(new GeoPoint3(10, 10, 0));
            leader.AppendVertex(new GeoPoint3(40, 40, 0));
            second.Block.AppendEntity(leader);
            document.Regen();
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(document);
            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Entmod(document, "SheetOnly", "(cons 41 6.0)");

            Assert.Same(before["Model"], document.GetDisplay(document.ModelSpace));
            Assert.Same(
                before[Pds1DimStyleDisplayTests.Layout(document, 0).Name],
                document.GetDisplay(Pds1DimStyleDisplayTests.Layout(document, 0))
            );
            Assert.NotSame(before[second.Name], document.GetDisplay(second));
            Assert.NotNull(seen);
            Assert.True(seen.TablesChanged);
            Assert.Equal(new[] { second.Name }, seen.Spaces.Select(s => s.Name).ToArray());
            Assert.Equal(new[] { leader.Handle }, seen.Handles.ToArray());
        }

        [Fact]
        public void Entmod_OfAStyleNothingReads_DropsNoList()
        {
            CadDocument document = Pds1DimStyleDisplayTests.Open();
            Assert.True(CadDimStyleEditor.Add(document, "Unused", "Standard", null).Succeeded);
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(document);
            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Entmod(document, "Unused", "(cons 140 5.0)");

            foreach (CadSpace space in document.Spaces)
            {
                Assert.Same(before[space.Name], document.GetDisplay(space));
            }

            Assert.NotNull(seen);
            Assert.True(seen.TablesChanged);
            Assert.Empty(seen.Spaces);
            Assert.Empty(seen.Handles);
        }

        [Fact]
        public void Entmod_OfAStyleABlockNestedTwoDeepReads_DrawsTheOuterInsertAgain_AsARegenDoes()
        {
            CadDocument patched = Pds1DimStyleDisplayTests.Open();
            CadDocument whole = Pds1DimStyleDisplayTests.Open();

            foreach (CadDocument document in new[] { patched, whole })
            {
                // Only the leader in BLK reads Wide, and BLK is inserted by OUTER and twice by model space.
                Assert.True(CadDimStyleEditor.Add(document, "Wide", "Standard", null).Succeeded);
                var leader = new DxfLeader { DimensionStyleName = "Wide" };
                leader.AppendVertex(new GeoPoint3(0, 0, 0));
                leader.AppendVertex(new GeoPoint3(20, 20, 0));
                ((DxfBlockTableRecord)document.Database.BlockTable["BLK"]).AppendEntity(leader);
                document.Regen();
            }

            Pds1DimStyleDisplayTests.Frames(patched);
            Entmod(patched, "Wide", "(cons 41 9.0)");
            Entmod(whole, "Wide", "(cons 41 9.0)");

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "entmod Wide");
        }

        [Fact]
        public void Entmod_OfAStyle_ThenUndoAndRedo_IsAsARegenAtEachStep_AndTheTextIsExact()
        {
            CadDocument patched = Opened();
            CadDocument whole = Opened();
            string start = patched.Database.ToText();

            Entmod(patched, "Standard", "(cons 41 6.0)");
            Entmod(whole, "Standard", "(cons 41 6.0)");
            string changed = patched.Database.ToText();
            Pds1DimStyleDisplayTests.Frames(patched);
            Assert.NotEqual(start, changed);
            Assert.True(patched.Undo());
            Assert.True(whole.Undo());
            Assert.Equal(start, patched.Database.ToText());
            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "undo");

            Assert.True(patched.Redo());
            Assert.True(whole.Redo());
            Assert.Equal(changed, patched.Database.ToText());
            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "redo");
        }

        /// <summary>A leader of the style Other in model space, so that a rename of the style has an entity that names it.</summary>
        private static void AddLeaderOfOther(CadDocument document)
        {
            var leader = new DxfLeader { DimensionStyleName = "Other" };
            leader.AppendVertex(new GeoPoint3(10, 500, 0));
            leader.AppendVertex(new GeoPoint3(40, 530, 0));
            document.Database.ModelSpace.AppendEntity(leader);
            document.Regen();
        }

        [Fact]
        public void Entmod_ThatRenamesAStyle_ThenTheActiveXNameOfIt_AreAsARegenAtEachStep()
        {
            CadDocument patched = Pds1DimStyleDisplayTests.Open();
            CadDocument whole = Pds1DimStyleDisplayTests.Open();
            AddLeaderOfOther(patched);
            AddLeaderOfOther(whole);
            Pds1DimStyleDisplayTests.Frames(patched);

            Entmod(patched, "Other", "(cons 2 \"Wider\")");
            Entmod(whole, "Other", "(cons 2 \"Wider\")");
            Assert.True(patched.Database.DimStyleTable.Has("Wider"));
            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "entmod rename");

            Pds1DimStyleDisplayTests.Frames(patched);

            foreach (CadDocument document in new[] { patched, whole })
            {
                CadCommandSession session = Session(document);
                session.Feed("(vl-load-com)");
                session.Feed("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
                session.Feed("(vla-put-Name (vla-Item (vla-get-DimStyles doc) \"Wider\") \"Widest\")");
                Assert.True(document.Database.DimStyleTable.Has("Widest"));
            }

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "ActiveX rename");
        }

        [Fact]
        public void TheActiveXNameOfAStyleNothingReads_DropsNoList()
        {
            CadDocument document = Pds1DimStyleDisplayTests.Open();
            Assert.True(CadDimStyleEditor.Add(document, "Unused", "Standard", null).Succeeded);
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(document);
            CadCommandSession session = Session(document);
            session.Feed("(vl-load-com)");
            session.Feed("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");

            session.Feed("(vla-put-Name (vla-Item (vla-get-DimStyles doc) \"Unused\") \"Unused2\")");

            Assert.True(document.Database.DimStyleTable.Has("Unused2"));

            foreach (CadSpace space in document.Spaces)
            {
                Assert.Same(before[space.Name], document.GetDisplay(space));
            }
        }

        [Fact]
        public void RenameOfAStyleOnlyASheetReads_KeepsTheListsOfEveryOtherSpace()
        {
            CadDocument document = Pds1DimStyleDisplayTests.Open();
            Assert.True(CadDimStyleEditor.Add(document, "SheetOnly", "Standard", null).Succeeded);
            CadSpace second = Pds1DimStyleDisplayTests.Layout(document, 1);
            var leader = new DxfLeader { DimensionStyleName = "SheetOnly" };
            leader.AppendVertex(new GeoPoint3(10, 10, 0));
            leader.AppendVertex(new GeoPoint3(40, 40, 0));
            second.Block.AppendEntity(leader);
            document.Regen();
            Dictionary<string, DisplayList2> before = Pds1DimStyleDisplayTests.Frames(document);

            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Assert.True(CadDimStyleEditor.Rename(document, "SheetOnly", "SheetTwo").Succeeded);

            Assert.Same(before["Model"], document.GetDisplay(document.ModelSpace));
            Assert.Same(
                before[Pds1DimStyleDisplayTests.Layout(document, 0).Name],
                document.GetDisplay(Pds1DimStyleDisplayTests.Layout(document, 0))
            );
            Assert.NotSame(before[second.Name], document.GetDisplay(second));
            Assert.NotNull(seen);
            Assert.Equal(new[] { leader.Handle }, seen.Handles.ToArray());
            Assert.Equal("SheetTwo", leader.DimensionStyleName);
        }

        [Fact]
        public void Rename_OfAStyleToTheNameALeaderAlreadyHad_DrawsThatLeaderFromTheRenamedStyle_AsARegenDoes()
        {
            CadDocument patched = Pds1DimStyleDisplayTests.Open();
            CadDocument whole = Pds1DimStyleDisplayTests.Open();

            foreach (CadDocument document in new[] { patched, whole })
            {
                // Big has the arrow of 12; a leader names Ghost, which the drawing has no style of: it is drawn as the fallback.
                Assert.True(
                    CadDimStyleEditor
                        .Add(document, "Big", "Standard", new Dictionary<string, object> { ["Dimasz"] = 12.0 })
                        .Succeeded
                );
                var leader = new DxfLeader { DimensionStyleName = "Ghost" };
                leader.AppendVertex(new GeoPoint3(10, 600, 0));
                leader.AppendVertex(new GeoPoint3(40, 630, 0));
                document.Database.ModelSpace.AppendEntity(leader);
                document.Regen();
            }

            List<string> was = DisplayPatchTests.Describe(Pds1DimStyleDisplayTests.Frames(patched)["Model"]);

            Assert.True(CadDimStyleEditor.Rename(patched, "Big", "Ghost").Succeeded);
            Assert.True(CadDimStyleEditor.Rename(whole, "Big", "Ghost").Succeeded);

            Pds1DimStyleDisplayTests.AssertEverySpaceAsRegen(patched, whole, "rename to Ghost");
            Assert.NotEqual(was, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));
        }
    }
}
