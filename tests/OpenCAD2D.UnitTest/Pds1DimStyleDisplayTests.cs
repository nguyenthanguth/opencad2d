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
    /// A dimension style written (DIMSTYLE Modify, the same through the -DIMSTYLE command) draws again only the entities that
    /// read the style: the dimensions drawn in it or in a child style of it, the INSERTs of a block that holds such a
    /// dimension, and the leaders and tolerances that name it. Every other item of the list is kept, no space that holds none
    /// of them is touched, and the list is the one a REGEN would make, item by item. On a plan of 288 087 display items with 240
    /// dimensions of one style, the frame after the change took 1.2 s, all of it drawn again. Each test checks the list against
    /// a drawing that gets the same edits and is regenerated after each of them.
    /// </summary>
    public sealed class Pds1DimStyleDisplayTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        /// <summary>The handles of the dimensions of the style Standard and of the style Other, in model space, as the last drawing made gave them.</summary>
        private static string[] _standard;

        private static string[] _other;

        /// <summary>
        /// A drawing of R2013 with the styles Standard and Other and a child style Standard$0: model space holds 20 lines, a
        /// circle, three dimensions of Standard, one of Other, one of Standard$0, a leader and a tolerance of Standard, two
        /// INSERTs of the block BLK (a box and a dimension of Standard) and one of OUTER (an INSERT of BLK); the first layout holds
        /// two dimensions of Standard, an INSERT of BLK, a floating viewport and a line, the second one line and a dimension of Other.
        /// </summary>
        internal static CadDocument Open(bool drawOrder = false)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            Assert.True(CadDimStyleEditor.Add(document, "Other", "Standard", null).Succeeded);
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Standard$0" });
            Run(Session(document), "-LAYOUT", "New", "Sheet2");

            var box = new DxfBlockTableRecord { Name = "BLK" };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(30, 0, 0), new GeoPoint3(30, 20, 0)));
            box.AppendEntity(Dimension(db, 0, -15, "Standard"));
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(5, 5, 0), box));
            outer.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), Up, 4));

            for (int i = 0; i < 20; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i * 20, 0, 0), new GeoPoint3(i * 20 + 15, 10, 0)));
            }

            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(100, 100, 0), Up, 8));
            var standard = new List<string>();

            for (int i = 0; i < 3; i++)
            {
                DxfRotatedDimension d = Dimension(db, i * 60, 200, "Standard");
                db.ModelSpace.AppendEntity(d);
                standard.Add(d.Handle);
            }

            DxfRotatedDimension other = Dimension(db, 0, 300, "Other");
            db.ModelSpace.AppendEntity(other);
            DxfRotatedDimension child = Dimension(db, 100, 300, "Standard");
            db.ModelSpace.AppendEntity(child);
            child.DimensionStyleName = "Standard$0";
            standard.Add(child.Handle);
            var leader = new DxfLeader { DimensionStyleName = "Standard" };
            leader.AppendVertex(new GeoPoint3(300, 0, 0));
            leader.AppendVertex(new GeoPoint3(330, 30, 0));
            db.ModelSpace.AppendEntity(leader);
            var tolerance = new DxfTolerance
            {
                Location = new GeoPoint3(300, 100, 0),
                Text = "A",
                DimensionStyleName = "Standard",
            };
            db.ModelSpace.AppendEntity(tolerance);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 400, 0), box));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 400, 0), box));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(200, 400, 0), outer));
            _other = new[] { other.Handle };
            _standard = standard.ToArray();

            CadSpace first = Layout(document, 0);
            first.Block.AppendEntity(Dimension(db, 0, 0, "Standard"));
            first.Block.AppendEntity(Dimension(db, 0, 50, "Standard"));
            first.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 150, 0), box));
            first.Block.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(60, 100, 0)));
            first.Block.AppendEntity(
                new DxfViewport
                {
                    CenterPoint = new GeoPoint3(150, 100, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = new GeoPoint2(100, 100),
                    ViewHeight = 200,
                    On = true,
                }
            );
            CadSpace second = Layout(document, 1);
            second.Block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(60, 60, 0)));
            second.Block.AppendEntity(Dimension(db, 0, 70, "Other"));

            if (drawOrder)
            {
                db.ModelSpace.CreateDrawOrderTable()
                    .MoveToBottom(new[] { db.ModelSpace.First(e => e.Handle == standard[0]), db.ModelSpace.First() });
            }

            document.Regen();
            Frames(document);
            return document;
        }

        /// <summary>A dimension of a style whose picture is a block of its own, as the DIM commands draw one; the first Modify draws it as the style says.</summary>
        internal static DxfRotatedDimension Dimension(DxfDatabase db, double x, double y, string style)
        {
            var dimension = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(x, y, 0),
                new GeoPoint3(x + 40, y, 0),
                new GeoPoint3(x + 40, y + 10, 0),
                string.Empty,
                db.DimStyleTable[style]
            );
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(x, y + 10, 0), new GeoPoint3(x + 40, y + 10, 0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x, y + 12, 0)));
            dimension.DimBlock = picture;
            return dimension;
        }

        internal static CadSpace Layout(CadDocument document, int at) =>
            document.Spaces.Where(s => !s.IsModel).ElementAt(at);

        /// <summary>Reads the display list of every space, so that each is made and can be told apart from a new one.</summary>
        internal static Dictionary<string, DisplayList2> Frames(CadDocument document)
        {
            var lists = new Dictionary<string, DisplayList2>(StringComparer.Ordinal);

            foreach (CadSpace space in document.Spaces)
            {
                lists[space.Name] = document.GetDisplay(space);
                document.GetPickIndex(space);
            }

            return lists;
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

        /// <summary>Every item of the list of a space, as a regeneration of a drawing that got the same edits gives them.</summary>
        internal static void AssertAsRegen(CadDocument patched, CadDocument whole, string space, string step)
        {
            whole.Regen();
            DisplayList2 expected = whole.GetDisplay(whole.Spaces.First(s => s.Name == space));
            DisplayList2 got = patched.GetDisplay(patched.Spaces.First(s => s.Name == space));
            Assert.Equal(Handles(expected), Handles(got));
            List<string> want = DisplayPatchTests.Describe(expected);
            List<string> have = DisplayPatchTests.Describe(got);
            Assert.Equal(want.Count, have.Count);

            for (int i = 0; i < want.Count; i++)
            {
                if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                {
                    Assert.Fail(
                        step + ", " + space + ": line " + i + "\n  patched " + have[i] + "\n  regen   " + want[i]
                    );
                }
            }
        }

        internal static void AssertEverySpaceAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            foreach (string space in patched.Spaces.Select(s => s.Name).ToList())
            {
                AssertAsRegen(patched, whole, space, step);
            }
        }

        /// <summary>How many items the list holds that the other list holds the very same object of: the entities drawn again make new ones.</summary>
        internal static int Shared(DisplayList2 before, DisplayList2 after)
        {
            var kept = new HashSet<DisplayItem2>(before.Items);
            return after.Items.Count(kept.Contains);
        }

        private static IDictionary<string, object> Wider(CadDocument document, string style, double factor)
        {
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(document.Database.DimStyleTable[style]);
            values["Dimtxt"] = Convert.ToDouble(values["Dimtxt"]) * factor;
            values["Dimasz"] = Convert.ToDouble(values["Dimasz"]) * factor;
            return values;
        }

        private static void Modify(CadDocument document, string style, double factor)
        {
            Assert.True(CadDimStyleEditor.Apply(document, style, Wider(document, style, factor)).Succeeded);
        }

        [Fact]
        public void Modify_OfAStyle_DrawsItsDimensionsLeadersTolerancesAndInserts_AsARegenDoes()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            Dictionary<string, DisplayList2> before = Frames(patched);
            List<string> was = DisplayPatchTests.Describe(before["Model"]);

            Modify(patched, "Standard", 2.0);
            Modify(whole, "Standard", 2.0);

            AssertEverySpaceAsRegen(patched, whole, "Modify Standard");
            Assert.NotEqual(was, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));
        }

        [Fact]
        public void Modify_OfAStyle_KeepsTheItemsOfTheEntitiesThatDoNotReadIt()
        {
            CadDocument document = Open();
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            int items = before.Count;

            string[] left = document
                .ModelSpace.Block.Where(e => e is DxfLine || e is DxfCircle)
                .Select(e => e.Handle)
                .Concat(_other)
                .ToArray();

            Modify(document, "Standard", 2.0);

            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.True(Shared(before, after) >= left.Length, "the entities left alone are not drawn again");
            Assert.True(Shared(before, after) < items, "the dimensions of the style are drawn again");

            // The 20 lines, the circle and the dimension of Other keep every item they had, the very same objects.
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
        public void Modify_OfAStyleOnlyASheetReads_KeepsTheListsOfEveryOtherSpace()
        {
            CadDocument document = Open();
            Assert.True(CadDimStyleEditor.Add(document, "SheetOnly", "Standard", null).Succeeded);
            CadSpace second = Layout(document, 1);
            DxfRotatedDimension dimension = Dimension(document.Database, 0, 90, "SheetOnly");
            second.Block.AppendEntity(dimension);
            document.Regen();
            Dictionary<string, DisplayList2> before = Frames(document);
            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Modify(document, "SheetOnly", 2.0);

            Assert.Same(before["Model"], document.GetDisplay(document.ModelSpace));
            Assert.Same(before[Layout(document, 0).Name], document.GetDisplay(Layout(document, 0)));
            Assert.NotSame(before[second.Name], document.GetDisplay(second));
            Assert.NotNull(seen);
            Assert.True(seen.TablesChanged);
            Assert.Equal(new[] { second.Name }, seen.Spaces.Select(s => s.Name).ToArray());
            Assert.Equal(new[] { dimension.Handle }, seen.Handles.ToArray());
        }

        [Fact]
        public void Modify_OfAStyleNothingReads_DropsNoList()
        {
            CadDocument document = Open();
            Assert.True(CadDimStyleEditor.Add(document, "Unused", "Standard", null).Succeeded);
            Dictionary<string, DisplayList2> before = Frames(document);
            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Modify(document, "Unused", 2.0);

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
        public void Modify_OfAStyleOnlyABlockNobodyInsertsReads_DropsNoList()
        {
            CadDocument document = Open();
            Assert.True(CadDimStyleEditor.Add(document, "InOrphan", "Standard", null).Succeeded);
            var orphan = new DxfBlockTableRecord { Name = "ORPHAN" };
            document.Database.BlockTable.Add(orphan);
            orphan.AppendEntity(Dimension(document.Database, 0, 0, "InOrphan"));
            document.Regen();
            Dictionary<string, DisplayList2> before = Frames(document);

            Modify(document, "InOrphan", 2.0);

            foreach (CadSpace space in document.Spaces)
            {
                Assert.Same(before[space.Name], document.GetDisplay(space));
            }
        }

        [Fact]
        public void Modify_OfAStyleABlockNestedTwoDeepReads_DrawsTheOuterInsertAgain_AsARegenDoes()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument document in new[] { patched, whole })
            {
                // Only the dimension in BLK reads Wide, and BLK is inserted by OUTER and twice by model space.
                Assert.True(CadDimStyleEditor.Add(document, "Wide", "Standard", null).Succeeded);
                DxfBlockTableRecord block = (DxfBlockTableRecord)document.Database.BlockTable["BLK"];
                DxfDimension dimension = block.OfType<DxfDimension>().Single();
                dimension.DimensionStyleName = "Wide";
                document.Regen();
            }

            Frames(patched);
            Modify(patched, "Wide", 3.0);
            Modify(whole, "Wide", 3.0);

            AssertEverySpaceAsRegen(patched, whole, "Modify Wide");
        }

        [Fact]
        public void Modify_OfAStyleABlockHoldsADimensionOf_WhenADimensionPictureHoldsTheBlock_IsAsARegen()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument document in new[] { patched, whole })
            {
                // MYARROW holds a dimension of Standard; the picture of a dimension of Other holds an INSERT of MYARROW, as a
                // custom arrowhead block does.
                DxfDatabase db = document.Database;
                var arrow = new DxfBlockTableRecord { Name = "MYARROW" };
                db.BlockTable.Add(arrow);
                arrow.AppendEntity(Dimension(db, 0, -15, "Standard"));
                DxfRotatedDimension other = Dimension(db, 0, 500, "Other");
                db.ModelSpace.AppendEntity(other);
                other.DimBlock.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 500, 0), arrow));
                document.Regen();
            }

            Frames(patched);
            Modify(patched, "Standard", 2.0);
            Modify(whole, "Standard", 2.0);

            AssertEverySpaceAsRegen(patched, whole, "Modify Standard, arrow block");
        }

        [Fact]
        public void Modify_OfAStyleABlockHoldsADimensionOf_WithTheBlockEditorOpenOnTheBlock_DrawsItsInsertsAgain()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            foreach (CadDocument document in new[] { patched, whole })
            {
                DxfDatabase db = document.Database;
                var outer = new DxfBlockTableRecord { Name = "OUT" };
                db.BlockTable.Add(outer);
                outer.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), (DxfBlockTableRecord)db.BlockTable["BLK"])
                );
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(300, 600, 0), outer));
                document.Regen();
                Assert.True(document.OpenBlockEditor("BLK").Succeeded);
                document.GetDisplay(document.CurrentSpace);
            }

            Frames(patched);
            Modify(patched, "Standard", 2.0);
            Modify(whole, "Standard", 2.0);

            AssertEverySpaceAsRegen(patched, whole, "Modify Standard, Block Editor open");
            Assert.True(patched.CloseBlockEditor(true).Succeeded);
            Assert.True(whole.CloseBlockEditor(true).Succeeded);
            AssertEverySpaceAsRegen(patched, whole, "after BCLOSE");
        }

        /// <summary>The drawing with an INSERT of a block _Dot that the drawing does not have, which draws nothing, read from the text.</summary>
        internal static CadDocument WithAnInsertOfAMissingBlock()
        {
            CadDocument document = Open();
            DxfDatabase db = document.Database;
            var stand = new DxfBlockTableRecord { Name = "STANDIN" };
            db.BlockTable.Add(stand);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(500, 500, 0), stand));
            string text = Regex.Replace(db.ToText(), "(AcDbBlockReference\r?\n\\s*2\r?\n)STANDIN", "$1_Dot");
            CadDocument made = CadDocument.From(DxfDatabase.Parse(text), "pds1-missing.dxf");
            made.Regen();
            Frames(made);
            return made;
        }

        [Fact]
        public void Modify_ThatMakesAnArrowheadBlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            CadDocument patched = WithAnInsertOfAMissingBlock();
            CadDocument whole = WithAnInsertOfAMissingBlock();
            Assert.False(patched.Database.BlockTable.Has("_Dot"));
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                patched.Database.DimStyleTable["Standard"]
            );
            values["Dimblk"] = "Dot";

            Assert.True(CadDimStyleEditor.Apply(patched, "Standard", values).Succeeded);
            Assert.True(CadDimStyleEditor.Apply(whole, "Standard", values).Succeeded);

            Assert.True(patched.Database.BlockTable.Has("_Dot"));
            AssertEverySpaceAsRegen(patched, whole, "Modify Standard, Dimblk Dot");
        }

        [Fact]
        public void Modify_ThatMakesAnArrowheadBlockNoInsertNames_KeepsTheItemsOfTheOtherEntities()
        {
            CadDocument document = Open();
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable["Standard"]
            );
            values["Dimblk"] = "Dot";

            Assert.True(CadDimStyleEditor.Apply(document, "Standard", values).Succeeded);

            Assert.True(document.Database.BlockTable.Has("_Dot"));
            Assert.True(Shared(before, document.GetDisplay(document.ModelSpace)) >= 21);
        }

        [Fact]
        public void Modify_OfTheCurrentStyle_AndOfAStyleWithADrawOrderTable_AreAsARegen()
        {
            CadDocument patched = Open(true);
            CadDocument whole = Open(true);
            string current = CadDimStyleEditor.Current(patched.Database);

            foreach (CadDocument document in new[] { patched, whole })
            {
                // A dimension of the current style, whose variables the header holds too.
                document.Database.ModelSpace.AppendEntity(Dimension(document.Database, 200, 300, current));
                document.Regen();
            }

            Frames(patched);
            Modify(patched, current, 0.5);
            Modify(whole, current, 0.5);

            AssertEverySpaceAsRegen(patched, whole, "Modify Standard, draw order table");
        }

        [Fact]
        public void Modify_OfAStyle_ThenUndoAndRedo_IsAsARegenAtEachStep()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            Frames(patched);

            Modify(patched, "Standard", 2.0);
            Modify(whole, "Standard", 2.0);
            Frames(patched);
            Assert.True(patched.Undo());
            Assert.True(whole.Undo());
            AssertEverySpaceAsRegen(patched, whole, "undo");

            Assert.True(patched.Redo());
            Assert.True(whole.Redo());
            AssertEverySpaceAsRegen(patched, whole, "redo");

            Modify(patched, "Other", 2.0);
            Modify(whole, "Other", 2.0);
            AssertEverySpaceAsRegen(patched, whole, "Modify Other");
        }

        [Fact]
        public void Modify_OfAnAnnotativeStyle_DrawsThePictureOfEveryScaleAgain_AsARegenDoes()
        {
            CadDocument patched = Annotative();
            CadDocument whole = Annotative();
            Frames(patched);

            Modify(patched, "Annotative", 2.0);
            Modify(whole, "Annotative", 2.0);

            AssertEverySpaceAsRegen(patched, whole, "annotative");
        }

        private static CadDocument Annotative()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension dimension = AnnotativeDimensionTests.Linear(document);
            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100", Enter);
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            document.Regen();
            document.GetDisplay(document.ModelSpace);
            return document;
        }

        [Fact]
        public void Modify_OfAStyle_LeavesThePicksOfTheDrawingAsARegenGivesThem()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            Frames(patched);

            Modify(patched, "Standard", 2.0);
            Modify(whole, "Standard", 2.0);
            whole.Regen();

            foreach (double[] point in new[] { new[] { 20.0, 205.0 }, new[] { 330.0, 30.0 }, new[] { 10.0, 5.0 } })
            {
                Assert.Equal(
                    whole.GetPickIndex(whole.ModelSpace).Pick(point[0], point[1], 6.0),
                    patched.GetPickIndex(patched.ModelSpace).Pick(point[0], point[1], 6.0)
                );
            }
        }
    }
}
