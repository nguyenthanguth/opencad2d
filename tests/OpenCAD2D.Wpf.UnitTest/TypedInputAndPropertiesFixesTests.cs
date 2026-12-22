using System;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Typed input and Properties: a right-click that is Enter takes what is typed and the field locked by Tab, Select Color on
    /// a colour row opens on the colour the objects have and writes nothing when it is kept, a Properties edit of objects with
    /// some on a locked layer changes the others and says how many were left, Paste To CmdLine runs a blank line as Enter, and
    /// the command line's box keeps Ctrl+A, C, X and V for its text.
    /// </summary>
    public class TypedInputAndPropertiesFixesTests
    {
        private static MainViewModel Room(TestFolder folder, out string bottom)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out bottom, out _))));
            return model;
        }

        /// <summary>Runs a test on an STA thread with the room open in a view model shown by a workspace 1 600 by 960, the canvas giving no menu to a right-click.</summary>
        private static void OnWorkspace(Action<MainViewModel, CadWorkspace> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        _ = PackUriHelper.UriSchemePack;
                        MainViewModel model = Room(folder, out _);
                        var workspace = new CadWorkspace { DataContext = model };
                        Lay(workspace);
                        workspace.DrawingCanvas.ShortcutMenu = 0;
                        test(model, workspace);
                        workspace.DrawingCanvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new InvalidOperationException("The STA thread failed.", failure);
            }
        }

        private static void Lay(CadWorkspace workspace)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                workspace.Measure(new Size(1600, 960));
                workspace.Arrange(new Rect(0, 0, 1600, 960));
                workspace.UpdateLayout();
                workspace.DrawingCanvas.RenderNow();
            }
        }

        private static Point OnScreen(CadCanvas canvas, double x, double y)
        {
            double scale = canvas.PixelWidth / canvas.ActualWidth;
            canvas.View.DrawingToPixel(x, y, out double px, out double py);
            return new Point(px / scale, py / scale);
        }

        [Fact]
        public void ARightClickThatIsEnter_RunsTheRadiusTypedInTheCommandLine_NotTheDefault()
        {
            OnWorkspace(
                (model, workspace) =>
                {
                    CadCanvas canvas = workspace.DrawingCanvas;
                    model.Snap.IsOn = false;
                    model.Execute("CIRCLE");
                    model.Execute("1000,1000");
                    Lay(workspace);

                    model.CommandText = "500";
                    CanvasMouseTests.Click(canvas, OnScreen(canvas, 1200, 1000), MouseButton.Right);

                    DxfCircle circle = model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfCircle>().Last();
                    Assert.False(model.IsCommandRunning);
                    Assert.Equal(500.0, circle.Radius, 6);
                    Assert.Equal(string.Empty, model.CommandText);
                }
            );
        }

        [Fact]
        public void ARightClickThatIsEnter_TakesTheFieldOfDynamicInputLockedByTab()
        {
            OnWorkspace(
                (model, workspace) =>
                {
                    CadCanvas canvas = workspace.DrawingCanvas;
                    model.Snap.IsOn = false;
                    model.Snap.Ortho = false;
                    model.Snap.Polar = false;
                    model.Execute("LINE");
                    model.Execute("1000,1000");
                    Lay(workspace);
                    canvas.MoveCursorTo(4000, 1000);
                    Lay(workspace);

                    model.CommandText = "300";
                    Assert.True(model.TabDynamicInput());
                    CanvasMouseTests.Click(canvas, OnScreen(canvas, 4000, 1000), MouseButton.Right);

                    DxfLine line = model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Last();
                    Assert.Equal(1300.0, line.EndPoint.X, 6);
                    Assert.Equal(1000.0, line.EndPoint.Y, 6);
                }
            );
        }

        [Fact]
        public void SelectColorOnARedLine_OpensOnRed_AndOkWithRedKeptWritesNothing()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder, out string bottom);
                Assert.True(CadPropertyEditor.Set(model.Document, new[] { bottom }, "Color", "Red").Succeeded);
                model.Document.Selection.Set(new[] { bottom });
                PropertyRowViewModel color = model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Color");
                Assert.Equal("Red", color.Value);
                CadUndoStep undo = model.Document.NextUndo;
                DxfColor opened = null;
                model.PickColor = dialog =>
                {
                    opened = dialog.Original;
                    return true;
                };

                color.Value = MainViewModel.SelectColorOption;

                Assert.NotNull(opened);
                Assert.True(opened.IsByAci);
                Assert.Equal(1, opened.ColorIndex);
                DxfEntity line = model.Document.FindEntity(bottom);
                Assert.True(line.Color.IsByAci);
                Assert.Equal(1, line.Color.ColorIndex);
                Assert.Same(undo, model.Document.NextUndo);
                Assert.Equal("Red", model.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Label == "Color").Value);
            }
        }

        [Fact]
        public void AMixedSelection_TakesAPropertiesEditOnTheLinesOnOpenLayers_AndSaysHowManyWereLocked()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", IsLocked = true });
                var free = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                var second = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(100, 10, 0));
                var locked = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0)) { Layer = "Locked" };
                db.ModelSpace.AppendEntity(free);
                db.ModelSpace.AppendEntity(second);
                db.ModelSpace.AppendEntity(locked);
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("mixed.dxf", db)));
                model.Document.Selection.Set(new[] { free.Handle, second.Handle, locked.Handle });
                PropertyRowViewModel color = model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Color");

                color.Value = "Red";

                Assert.Equal(1, model.Document.FindEntity(free.Handle).Color.ColorIndex);
                Assert.Equal(1, model.Document.FindEntity(second.Handle).Color.ColorIndex);
                Assert.True(model.Document.FindEntity(locked.Handle).Color.IsByLayer);
                Assert.Contains("1 was on a locked layer.", model.History);
            }
        }

        [Fact]
        public void ASelectionLockedWhole_IsRefusedByPropertiesWithTheObjectNamed_AndTheRowKeepsItsValue()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", IsLocked = true });
                var locked = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0)) { Layer = "Locked" };
                db.ModelSpace.AppendEntity(locked);
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("locked.dxf", db)));
                model.Document.Selection.Set(new[] { locked.Handle });
                PropertyRowViewModel color = model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Color");

                color.Value = "Red";

                Assert.True(model.Document.FindEntity(locked.Handle).Color.IsByLayer);
                Assert.Contains("The line " + locked.Handle + " is on a locked layer.", model.History);
                Assert.DoesNotContain("1 was on a locked layer.", model.History);
            }
        }

        [Fact]
        public void PasteToCmdLine_RunsABlankLineAsEnter_AndNotTheEndOfTheLastLine()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder, out _);
                int before = model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Count();
                string clipboard = "LINE\n0,0\n100,0\n\n";
                model.ReadClipboardText = () => clipboard;

                model.CommandLineMenu()[6].Command.Execute(null);

                Assert.False(model.IsCommandRunning);
                Assert.Equal(
                    before + 1,
                    model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Count()
                );

                // Text copied with its closing line break only: the last line is not followed by an Enter of its own.
                clipboard = "LINE\n0,0\n100,0\n";
                model.CommandLineMenu()[6].Command.Execute(null);

                Assert.True(model.IsCommandRunning);
            }
        }

        // key, the box has the keyboard, its text, how much of it is selected, a command waits, the clipboard's text, expected
        [Theory]
        [InlineData(Key.V, true, "LIN", 0, false, "", true)]
        [InlineData(Key.V, true, "", 0, true, "1250,800", true)]
        [InlineData(Key.V, true, "", 0, true, "", false)]
        [InlineData(Key.V, true, "", 0, false, "1250,800", false)]
        [InlineData(Key.C, true, "LIN", 2, true, "", true)]
        [InlineData(Key.X, true, "LIN", 2, false, "", true)]
        [InlineData(Key.C, true, "LIN", 0, true, "", false)]
        [InlineData(Key.C, true, "", 0, true, "", false)]
        [InlineData(Key.X, true, "", 0, true, "", false)]
        [InlineData(Key.A, true, "LIN", 0, false, "", true)]
        [InlineData(Key.A, true, "", 0, true, "", false)]
        [InlineData(Key.V, false, "LIN", 0, true, "1250,800", false)]
        [InlineData(Key.Z, true, "LIN", 3, true, "1250,800", false)]
        public void TheCommandBox_KeepsCtrlACXAndV_OnlyWhereTheyEditItsTextOrPasteIntoAPrompt(
            Key key,
            bool boxHasKeyboard,
            string text,
            int selected,
            bool commandRunning,
            string clipboard,
            bool expected
        ) =>
            Assert.Equal(
                expected,
                CadWorkspace.CommandBoxKeepsKey(
                    key,
                    ModifierKeys.Control,
                    boxHasKeyboard,
                    text,
                    selected,
                    commandRunning,
                    () => clipboard
                )
            );
    }
}
