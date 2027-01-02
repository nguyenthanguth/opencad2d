using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The contextual Array tab: shown while one associative array is selected, its values those of the array's parameters, and
    /// each value written one undo step named ARRAYEDIT that makes the items again.
    /// </summary>
    public sealed class ArrayTabTests
    {
        /// <summary>A drawing of R2013 with a rectangular associative array of a circle: 3 columns 20 apart, 4 rows 30 apart.</summary>
        internal static MainViewModel WithArray(out string insert, out string loose)
        {
            var database = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(10, 10, 0), new GeoVector3(0, 0, 1), 5);
            var other = new DxfCircle(new GeoPoint3(500, 500, 0), new GeoVector3(0, 0, 1), 5);
            database.ModelSpace.AppendEntity(circle);
            database.ModelSpace.AppendEntity(other);
            loose = other.Handle;
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "array.dxf"));
            model.Document.Selection.Set(new[] { circle.Handle });

            foreach (string input in new[] { "ARRAYRECT", "AS", "Y", "COU", "3", "4", "S", "20", "30", "X" })
            {
                model.Execute(input);
            }

            insert = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            model.Document.Selection.Clear();
            return model;
        }

        [Fact]
        public void TheArrayTabIsShownWhileOneAssociativeArrayIsSelected_AndHiddenForAnyOtherObject()
        {
            MainViewModel model = WithArray(out string insert, out string loose);
            Assert.False(model.ArrayTab.IsTabVisible);
            Assert.Null(model.ArrayEditor);

            model.Document.Selection.Set(new[] { insert });

            Assert.True(model.ArrayTab.IsTabVisible);
            Assert.Equal("Array", model.ArrayTab.TabHeader);
            Assert.Same(model.ArrayTab, model.SelectedTab);
            ArrayTabViewModel tab = model.ArrayEditor;
            Assert.NotNull(tab);
            Assert.Equal("Rectangular", tab.TypeName);
            Assert.True(tab.IsRectangular);
            Assert.Equal("Columns", tab.ItemsTitle);
            Assert.Equal(3, tab.Items);
            Assert.Equal(20.0, tab.Between, 9);
            Assert.Equal(40.0, tab.Total, 9);
            Assert.Equal(4, tab.Rows);
            Assert.Equal(30.0, tab.RowBetween, 9);
            Assert.Equal(90.0, tab.RowTotal, 9);
            Assert.Equal(1, tab.Levels);

            model.Document.Selection.Set(new[] { loose });

            Assert.False(model.ArrayTab.IsTabVisible);
            Assert.Null(model.ArrayEditor);
        }

        [Fact]
        public void AValueWrittenInTheTab_ChangesTheArray_OneUndoStepNamedArrayEdit()
        {
            MainViewModel model = WithArray(out string insert, out _);
            model.Document.Selection.Set(new[] { insert });
            ArrayTabViewModel tab = model.ArrayEditor;
            string start = model.Document.Database.ToText();

            tab.Items = 5;
            Assert.Equal("ARRAYEDIT", model.Document.NextUndo.Name);
            Assert.Equal(5, tab.Items);
            tab.Total = 160.0;
            Assert.Equal(40.0, tab.Between, 9);
            tab.Rows = 2;
            tab.RowBetween = 25.0;
            tab.Levels = 2;
            tab.LevelBetween = 7.0;

            Assert.Equal(5, tab.Items);
            Assert.Equal(40.0, tab.Between, 9);
            Assert.Equal(2, tab.Rows);
            Assert.Equal(25.0, tab.RowBetween, 9);
            Assert.Equal(2, tab.Levels);
            Assert.Equal(7.0, tab.LevelBetween, 9);

            // 5 columns, 2 rows and 2 levels: 20 items in the block of the INSERT.
            Assert.Equal(
                20,
                model
                    .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                    .Single()
                    .BlockTableRecord.OfType<DxfBlockReference>()
                    .Count()
            );
            Assert.Equal(insert, model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle);

            while (model.Document.CanUndo && model.Document.NextUndo.Name == "ARRAYEDIT")
            {
                Assert.True(model.Document.Undo());
            }

            Assert.Equal(start, model.Document.Database.ToText());
        }

        [Fact]
        public void ResetArrayMakesTheItemsAgain_AndAnUndoneArrayLeavesTheTab()
        {
            MainViewModel model = WithArray(out string insert, out _);
            model.Document.Selection.Set(new[] { insert });
            ArrayTabViewModel tab = model.ArrayEditor;

            tab.ResetCommand.Execute(null);

            Assert.Equal("ARRAYEDIT", model.Document.NextUndo.Name);
            Assert.Equal(3, tab.Items);
            Assert.Equal(
                12,
                model
                    .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                    .Single()
                    .BlockTableRecord.OfType<DxfBlockReference>()
                    .Count()
            );
        }

        [Fact]
        public void EditingPathArrayItemsOrSpacingInTheTab_ClearsStoredFillPath_SoLaterArrayEditOffersCurrentCount()
        {
            var database = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 1, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(src);
            database.ModelSpace.AppendEntity(path);
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "path-array.dxf"));

            // Create a filled associative path array (path 100, spacing 20, F -> 6 items, FillPath = true).
            model.Document.Selection.Set(new[] { src.Handle });
            model.Execute("ARRAYPATH");
            model.Session.FeedSelection(new[] { path.Handle });

            foreach (string input in new[] { "I", "20", "F", "X" })
            {
                model.Execute(input);
            }

            string insert = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            Assert.True(CadArrays.TryRead(model.Document, insert).FillPath);

            // Ribbon Items = 3 must clear FillPath so ARRAYEDIT I 20 offers <3> (not <6>) and Enter keeps 3.
            model.Document.Selection.Set(new[] { insert });
            ArrayTabViewModel tab = model.ArrayEditor;
            Assert.NotNull(tab);
            Assert.True(tab.IsPath);
            tab.Items = 3;
            Assert.Equal(3, tab.Items);
            Assert.False(CadArrays.TryRead(model.Document, insert).FillPath);

            model.Document.Selection.Clear();
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });
            model.Execute("I");
            model.Execute("20");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <3>:", model.Session.PromptText);
            model.Session.Enter();
            model.Execute("X");
            Assert.Equal(3, CadArrays.TryRead(model.Document, insert).Items);

            // Re-fill (I 20 F -> 6 items), then shrink spacing in the ribbon (Between = 10 -> fit 11, Items stays 6):
            // FillPath must be cleared (no refill) so ARRAYEDIT I 10 offers <6> (not <11>).
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });

            foreach (string input in new[] { "I", "20", "F", "X" })
            {
                model.Execute(input);
            }

            Assert.True(CadArrays.TryRead(model.Document, insert).FillPath);
            Assert.Equal(6, CadArrays.TryRead(model.Document, insert).Items);

            model.Document.Selection.Set(new[] { insert });
            tab = model.ArrayEditor;
            tab.Between = 10.0;
            Assert.Equal(10.0, tab.Between, 9);
            Assert.Equal(6, tab.Items);
            Assert.False(CadArrays.TryRead(model.Document, insert).FillPath);

            model.Document.Selection.Clear();
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });
            model.Execute("I");
            model.Execute("10");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", model.Session.PromptText);
            model.Session.Enter();
            model.Execute("X");
            Assert.Equal(6, CadArrays.TryRead(model.Document, insert).Items);

            // Re-fill (I 20 F -> 6 items, Total = 100), then edit Total = 50 (spacing becomes 10, Items stays 6):
            // FillPath must also be cleared so ARRAYEDIT I 10 offers <6>.
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });

            foreach (string input in new[] { "I", "20", "F", "X" })
            {
                model.Execute(input);
            }

            Assert.True(CadArrays.TryRead(model.Document, insert).FillPath);

            model.Document.Selection.Set(new[] { insert });
            tab = model.ArrayEditor;
            tab.Total = 50.0;
            Assert.Equal(10.0, tab.Between, 9);
            Assert.Equal(6, tab.Items);
            Assert.False(CadArrays.TryRead(model.Document, insert).FillPath);

            model.Document.Selection.Clear();
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });
            model.Execute("I");
            model.Execute("10");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", model.Session.PromptText);
            model.Session.Enter();
            model.Execute("X");
            Assert.Equal(6, CadArrays.TryRead(model.Document, insert).Items);
        }

        [Fact]
        public void EditReferencePanelSaveAndDiscardButtons_CloseArrayEditSourceWithoutRefusal()
        {
            MainViewModel model = WithArray(out string insert, out _);

            // Enter ARRAYEDIT Source on item (0, 0) (circle centred at (10, 10), radius 5 -> pick (15, 10)).
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });
            model.Execute("S");
            model.Execute("15,10");
            Assert.True(model.IsRefEditOpen);
            Assert.True(model.Document.RefEdit.IsArraySource);

            // Draw a new line inside source edit, then press Discard Changes ("REFCLOSE Discard").
            model.Execute("LINE");
            model.Execute("10,10");
            model.Execute("10,18");
            model.Session.Enter();

            model.StartCommandWithOptionCommand.Execute("REFCLOSE Discard");
            Assert.False(model.IsRefEditOpen);
            Assert.Null(model.Document.RefEdit);
            Assert.DoesNotContain(model.Session.History, h => h.Contains("Command not allowed"));
            Assert.Single(
                CadArrays.SourcesOf(
                    model.Document.Database,
                    CadArrays.Find(model.Document.Database, model.Document.FindEntity(insert)),
                    (DxfBlockReference)model.Document.FindEntity(insert)
                )
            );

            // Enter ARRAYEDIT Source again, draw a line, then press Save Changes ("REFCLOSE Save").
            model.Execute("ARRAYEDIT");
            model.Session.FeedSelection(new[] { insert });
            model.Execute("S");
            model.Execute("15,10");
            Assert.True(model.IsRefEditOpen);

            model.Execute("LINE");
            model.Execute("10,10");
            model.Execute("10,18");
            model.Session.Enter();

            model.StartCommandWithOptionCommand.Execute("REFCLOSE Save");
            Assert.False(model.IsRefEditOpen);
            Assert.Null(model.Document.RefEdit);
            Assert.DoesNotContain(model.Session.History, h => h.Contains("Command not allowed"));
            Assert.Equal(
                2,
                CadArrays
                    .SourcesOf(
                        model.Document.Database,
                        CadArrays.Find(model.Document.Database, model.Document.FindEntity(insert)),
                        (DxfBlockReference)model.Document.FindEntity(insert)
                    )
                    .Count
            );
        }
    }
}
