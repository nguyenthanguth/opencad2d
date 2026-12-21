using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Array menu of the Edit menu of one associative array selected, as AutoCAD 2021's menu file gives it (OBJECT_ARRAY,
    /// OBJECT_PATHARRAY and OBJECT_POLARARRAY of PopMenuRoot.cui) after the object items and before Clipboard: each item runs
    /// ARRAYEDIT on the array with the option of its macro (_arrayedit _columns, _arrayedit _method _divide).
    /// </summary>
    public sealed class ArrayMenuTests
    {
        private static readonly string[] Rectangular =
        {
            "Edit Array",
            "-",
            "Reset",
            "Edit Source Objects In-place",
            "Replace Item",
            "-",
            "Base Point",
            "Columns",
            "Rows",
            "Levels",
        };

        private static readonly string[] Polar =
        {
            "Edit Array",
            "-",
            "Reset",
            "Edit Source Objects In-place",
            "Replace Item",
            "-",
            "Angle Between Items",
            "Fill Angle",
            "-",
            "Base Point",
            "Items",
            "Rows",
            "Levels",
            "Rotate Items",
        };

        private static readonly string[] Path =
        {
            "Edit Array",
            "-",
            "Reset",
            "Edit Source Objects In-place",
            "Replace Item",
            "-",
            "Method",
            "-",
            "Base Point",
            "Items",
            "Rows",
            "Levels",
            "Align Items",
            "Z Direction",
        };

        /// <summary>A drawing with a circle arrayed as the kind says, a second circle 500 away, a line 200 long to be the path, and a plain block "DOOR" whose reference is <paramref name="loose"/>.</summary>
        private static MainViewModel Drawing(string kind, out string insert, out string loose)
        {
            var database = new DxfDatabase("AC1027");
            var source = new DxfCircle(new GeoPoint3(10, 10, 0), new GeoVector3(0, 0, 1), 5);
            var other = new DxfCircle(new GeoPoint3(500, 500, 0), new GeoVector3(0, 0, 1), 5);
            var path = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(200, 100, 0));
            database.ModelSpace.AppendEntity(source);
            database.ModelSpace.AppendEntity(other);
            database.ModelSpace.AppendEntity(path);
            var door = new DxfBlockTableRecord { Name = "DOOR" };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10));
            var reference = new DxfBlockReference(new GeoPoint3(300, 300, 0), door);
            database.ModelSpace.AppendEntity(reference);
            loose = reference.Handle;
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "array-menu.dxf"));
            model.Document.Selection.Set(new[] { source.Handle });

            switch (kind)
            {
                case "rectangular":
                    foreach (string input in new[] { "ARRAYRECT", "AS", "Y", "COU", "3", "4", "S", "20", "30", "X" })
                    {
                        model.Execute(input);
                    }

                    break;
                case "polar":
                    model.Execute("ARRAYPOLAR");
                    model.Execute("60,10");

                    foreach (string input in new[] { "AS", "Y", "X" })
                    {
                        model.Execute(input);
                    }

                    break;
                default:
                    model.Execute("ARRAYPATH");
                    model.Session.FeedSelection(new[] { path.Handle });

                    foreach (string input in new[] { "AS", "Y", "X" })
                    {
                        model.Execute(input);
                    }

                    break;
            }

            Assert.False(model.Session.IsRunning);
            insert = model
                .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                .Single(i => i.Name.StartsWith("*U", System.StringComparison.Ordinal))
                .Handle;
            model.Document.Selection.Clear();
            return model;
        }

        private static List<string> Shown(IEnumerable<CadMenuItemViewModel> items) =>
            items.Select(i => i.IsSeparator ? "-" : i.Header).ToList();

        private static CadMenuItemViewModel ArrayItem(MainViewModel model) =>
            model.CanvasMenu().First(i => i.Header == "Array");

        [Theory]
        [InlineData("rectangular")]
        [InlineData("polar")]
        [InlineData("path")]
        public void TheEditMenuOfOneArray_HasTheArrayMenuAfterTheObjectItems_AndBeforeClipboard(string kind)
        {
            MainViewModel model = Drawing(kind, out string insert, out _);
            model.Document.Selection.Set(new[] { insert });

            List<CadMenuItemViewModel> items = model.CanvasMenu().ToList();
            int at = items.FindIndex(i => i.Header == "Array");

            Assert.True(at >= 0);
            Assert.All(items.Take(at), i =>
                Assert.True(i.IsSeparator || i.Header.StartsWith("Repeat", System.StringComparison.Ordinal))
            );
            Assert.True(items[at + 1].IsSeparator);
            Assert.Equal("Clipboard", items[at + 2].Header);
            Assert.True(items[at].IsEnabled);
            Assert.NotNull(items[at].Items);
        }

        [Theory]
        [InlineData("rectangular")]
        [InlineData("polar")]
        [InlineData("path")]
        public void TheArrayMenu_HoldsTheItemsOfTheKindInOrder_AllChoosable(string kind)
        {
            MainViewModel model = Drawing(kind, out string insert, out _);
            model.Document.Selection.Set(new[] { insert });

            CadMenuItemViewModel menu = ArrayItem(model);

            Assert.Equal(
                kind == "rectangular" ? Rectangular
                    : kind == "polar" ? Polar
                    : Path,
                Shown(menu.Items)
            );
            Assert.All(menu.Items.Where(i => !i.IsSeparator), i => Assert.True(i.IsEnabled, i.Header));
            Assert.All(menu.Items.Where(i => !i.IsSeparator), i => Assert.Equal('\0', i.AccessKey));
            CadMenuItemViewModel method = menu.Items.FirstOrDefault(i => i.Header == "Method");
            Assert.Equal(kind == "path", method != null);

            if (method != null)
            {
                Assert.Equal(new[] { "Divide", "Measure" }, Shown(method.Items));
            }
        }

        [Theory]
        [InlineData("rectangular", "Edit Array", "Enter an option")]
        [InlineData("rectangular", "Edit Source Objects In-place", "Select item in array")]
        [InlineData("rectangular", "Replace Item", "Select replacement objects")]
        [InlineData("rectangular", "Base Point", "Specify base point")]
        [InlineData("rectangular", "Columns", "Enter the number of columns")]
        [InlineData("rectangular", "Rows", "Enter the number of rows")]
        [InlineData("rectangular", "Levels", "Enter the number of levels")]
        [InlineData("polar", "Angle Between Items", "Specify angle between items")]
        [InlineData("polar", "Fill Angle", "Specify the angle to fill")]
        [InlineData("polar", "Items", "Enter number of items")]
        [InlineData("polar", "Rotate Items", "Rotate arrayed items")]
        [InlineData("path", "Items", "Specify the distance between items along")]
        [InlineData("path", "Align Items", "Align arrayed items")]
        [InlineData("path", "Z Direction", "Maintain Z direction")]
        public void AnItemOfTheArrayMenu_StartsArrayeditOnTheArray_AtTheOptionOfItsMacro(
            string kind,
            string header,
            string prompt
        )
        {
            MainViewModel model = Drawing(kind, out string insert, out _);
            model.Document.Selection.Set(new[] { insert });

            ArrayItem(model).Items.First(i => i.Header == header).Command.Execute(null);

            Assert.True(model.Session.IsRunning);
            Assert.Equal("ARRAYEDIT", model.Session.Current.Name);
            Assert.StartsWith(prompt, model.Session.PromptText);
        }

        [Fact]
        public void Reset_RemakesTheArrayAtOnce_AndLeavesTheOptionsAsked()
        {
            MainViewModel model = Drawing("rectangular", out string insert, out _);
            model.Document.Selection.Set(new[] { insert });

            ArrayItem(model).Items.First(i => i.Header == "Reset").Command.Execute(null);

            Assert.Equal("ARRAYEDIT", model.Session.Current.Name);
            Assert.StartsWith("Enter an option", model.Session.PromptText);
            model.Execute("X");
            Assert.False(model.Session.IsRunning);
            Assert.Equal("ARRAYEDIT", model.Document.NextUndo.Name);
        }

        [Theory]
        [InlineData("Divide", true)]
        [InlineData("Measure", false)]
        public void MethodOfAPathArray_SetsTheMethodItNames_AndLeavesTheOptionsAsked(string method, bool divide)
        {
            MainViewModel model = Drawing("path", out string insert, out _);
            model.Document.Selection.Set(new[] { insert });
            CadMenuItemViewModel menu = ArrayItem(model).Items.First(i => i.Header == "Method");

            // The other method first, so that the item has a method to change.
            menu.Items.First(i => i.Header == (divide ? "Measure" : "Divide")).Command.Execute(null);
            Assert.Equal(!divide, CadArrays.TryRead(model.Document, insert).Divide);
            model.Execute("X");
            model.Document.Selection.Set(new[] { insert });

            ArrayItem(model)
                .Items.First(i => i.Header == "Method")
                .Items.First(i => i.Header == method)
                .Command.Execute(null);

            Assert.Equal(divide, CadArrays.TryRead(model.Document, insert).Divide);
            Assert.Equal("ARRAYEDIT", model.Session.Current.Name);
            Assert.StartsWith("Enter an option", model.Session.PromptText);
        }

        [Fact]
        public void ColumnsOfTheMenu_ChangesTheColumnsOfTheArraySelected_NotOfAnyOther()
        {
            MainViewModel model = Drawing("rectangular", out string insert, out _);
            model.Document.Selection.Set(new[] { insert });

            ArrayItem(model).Items.First(i => i.Header == "Columns").Command.Execute(null);
            model.Execute("5");
            model.Execute(string.Empty);
            model.Execute("X");

            Assert.False(model.Session.IsRunning);
            Assert.Equal(5, CadArrays.TryRead(model.Document, insert).Columns);
        }

        [Fact]
        public void APlainBlock_HasItsBlockItems_AndNoArrayMenu()
        {
            MainViewModel model = Drawing("rectangular", out _, out string loose);
            model.Document.Selection.Set(new[] { loose });

            IReadOnlyList<CadMenuItemViewModel> items = model.CanvasMenu();

            Assert.Contains(items, i => i.Header == "Reset Block");
            Assert.DoesNotContain(items, i => i.Header == "Array");
        }

        [Fact]
        public void TwoArraysSelected_HaveNoArrayMenu()
        {
            MainViewModel model = Drawing("rectangular", out string first, out _);
            string circle = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single(c => c.Center.X > 400).Handle;
            model.Document.Selection.Set(new[] { circle });

            foreach (string input in new[] { "ARRAYRECT", "AS", "Y", "COU", "2", "2", "S", "20", "20", "X" })
            {
                model.Execute(input);
            }

            string second = model
                .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                .Single(i => i.Name.StartsWith("*U", System.StringComparison.Ordinal) && i.Handle != first)
                .Handle;

            model.Document.Selection.Set(new[] { first });
            Assert.Contains(model.CanvasMenu(), i => i.Header == "Array");

            model.Document.Selection.Set(new[] { first, second });
            Assert.DoesNotContain(model.CanvasMenu(), i => i.Header == "Array");
        }
    }
}
