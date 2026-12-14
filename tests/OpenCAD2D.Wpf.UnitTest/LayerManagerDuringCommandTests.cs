using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// USE-01: the Layer Properties Manager changes layers while a command runs, as AutoCAD's palette does. A change applies at
    /// once and the command goes on; it joins the step of the command like a transparent 'LAYER does (one U takes both back);
    /// freezing the current layer is refused as everywhere; deleting, renaming and the layer states wait until the command
    /// ends. Driven through the view models; no window shown.
    /// </summary>
    public sealed class LayerManagerDuringCommandTests
    {
        private static MainViewModel Open(TestFolder folder)
        {
            DxfDatabase db = TestFiles.Room(out _, out _);
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("during.dxf", db)));
            return model;
        }

        private static LayerRowViewModel Row(LayerManagerViewModel manager, string name) =>
            manager.Rows.Single(r => r.Name == name);

        private static bool IsOff(MainViewModel model, string layer) => model.Document.Database.LayerTable[layer].IsOff;

        [Fact]
        public void TurningALayerOffInTheManager_WhileLineWaitsForItsNextPoint_AppliesAtOnceAndLineGoesOn()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    string current = model.Document.Database.Clayer;
                    model.Execute("LINE");
                    model.Execute("0,0");
                    Assert.True(model.IsCommandRunning);

                    Row(manager, "COLUMNS").IsOn = false;

                    Assert.True(IsOff(model, "COLUMNS"));
                    Assert.False(Row(manager, "COLUMNS").IsOn);
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal("LINE", model.Session.Current?.Name);

                    model.Execute("10,0");
                    model.Escape();

                    Assert.Single(model.Document.Database.ModelSpace.OfType<DxfLine>(), l =>
                        l.Layer == current && System.Math.Abs(l.EndPoint.X - 10.0) < 1E-6
                    );
                }
            }
        }

        [Fact]
        public void ALayerChangedInTheManagerDuringALine_IsOneUndoStepWithTheLine()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    int lines = model.Document.Database.ModelSpace.OfType<DxfLine>().Count();
                    model.Execute("LINE");
                    model.Execute("0,0");
                    model.Execute("10,0");
                    Row(manager, "COLUMNS").IsOn = false;
                    model.Escape();

                    Assert.True(IsOff(model, "COLUMNS"));
                    Assert.Equal(lines + 1, model.Document.Database.ModelSpace.OfType<DxfLine>().Count());

                    Assert.True(model.Undo());

                    Assert.False(IsOff(model, "COLUMNS"));
                    Assert.Equal(lines, model.Document.Database.ModelSpace.OfType<DxfLine>().Count());
                }
            }
        }

        [Fact]
        public void ALayerChangedInTheManagerBeforeTheFirstPointOfALine_IsOneUndoStepWithTheLine()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    int lines = model.Document.Database.ModelSpace.OfType<DxfLine>().Count();
                    model.Execute("LINE");
                    Row(manager, "COLUMNS").IsOn = false;
                    model.Execute("0,0");
                    model.Execute("10,0");
                    model.Escape();

                    Assert.True(IsOff(model, "COLUMNS"));
                    Assert.True(model.Undo());

                    Assert.False(IsOff(model, "COLUMNS"));
                    Assert.Equal(lines, model.Document.Database.ModelSpace.OfType<DxfLine>().Count());
                }
            }
        }

        [Fact]
        public void ALayerChangedInTheManagerDuringACommandThatDrawsNothing_StaysAfterEscAndUndoTakesItBack()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    model.Execute("LINE");
                    Row(manager, "COLUMNS").IsOn = false;
                    model.Escape();

                    Assert.False(model.IsCommandRunning);
                    Assert.True(IsOff(model, "COLUMNS"));

                    Assert.True(model.Undo());

                    Assert.False(IsOff(model, "COLUMNS"));
                }
            }
        }

        [Fact]
        public void FreezingTheCurrentLayerInTheManager_DuringACommand_IsRefusedAndTheCommandGoesOn()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    string current = model.Document.Database.Clayer;
                    model.Execute("LINE");
                    model.Execute("0,0");
                    int said = model.History.Count;

                    Row(manager, current).IsFrozen = true;

                    Assert.False(model.Document.Database.LayerTable[current].IsFrozen);
                    Assert.Contains(model.History.Skip(said), line =>
                        line.StartsWith("Cannot freeze layer", System.StringComparison.Ordinal)
                    );
                    Assert.True(model.IsCommandRunning);
                    model.Escape();
                }
            }
        }

        [Fact]
        public void SetCurrentAndLockAndColourInTheManager_DuringACommand_ApplyAtOnce()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    manager.PickColor = dialog =>
                    {
                        dialog.PickIndex(30);
                        return true;
                    };
                    model.Execute("LINE");
                    model.Execute("0,0");

                    manager.SelectedRow = Row(manager, "COLUMNS");
                    Assert.True(manager.SetCurrentCommand.CanExecute(null));
                    manager.SetCurrentCommand.Execute(null);
                    Row(manager, "WALLS").IsLocked = true;
                    Row(manager, "WALLS").ChooseColorCommand.Execute(null);

                    Assert.Equal("COLUMNS", model.Document.Database.Clayer);
                    Assert.True(model.Document.Database.LayerTable["WALLS"].IsLocked);
                    Assert.Equal(30, model.Document.Database.LayerTable["WALLS"].ColorIndex);
                    Assert.True(model.IsCommandRunning);

                    // The segment goes on the layer that became current.
                    model.Execute("10,0");
                    model.Escape();
                    Assert.Single(model.Document.Database.ModelSpace.OfType<DxfLine>(), l =>
                        l.Layer == "COLUMNS" && l.EndPoint.X < 20.0
                    );
                }
            }
        }

        [Fact]
        public void ANewLayerInTheManager_DuringACommand_IsMade()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    model.Execute("LINE");
                    model.Execute("0,0");

                    Assert.True(manager.NewLayerCommand.CanExecute(null));
                    string name = manager.NewLayer();

                    Assert.NotNull(name);
                    Assert.True(model.Document.Database.LayerTable.Has(name));
                    Assert.True(model.IsCommandRunning);
                    model.Escape();
                }
            }
        }

        [Fact]
        public void DeleteRenameAndLayerStates_StayPausedInTheManager_WhileACommandRuns()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    manager.SelectedRow = Row(manager, "COLUMNS");
                    Assert.True(manager.DeleteCommand.CanExecute(null));

                    model.Execute("LINE");
                    model.Execute("0,0");

                    Assert.False(manager.DeleteCommand.CanExecute(null));
                    Assert.False(manager.RenameCommand.CanExecute(null));
                    Assert.False(manager.LayerStatesCommand.CanExecute(null));
                    Assert.False(manager.Delete());
                    Assert.True(model.Document.Database.LayerTable.Has("COLUMNS"));
                    Assert.Equal(
                        "LINE is running. Layers can be changed; Delete, Rename and Layer states wait until it ends (Esc ends it).",
                        manager.RunningCommandBanner
                    );
                    model.Escape();
                    Assert.True(manager.DeleteCommand.CanExecute(null));
                }
            }
        }

        [Fact]
        public void ALayerChangedInTheManager_WhileALispCommandWaits_AppliesAndTheRoutineGoesOn()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    string current = model.Document.Database.Clayer;
                    model.Execute("(command \"_.LINE\" \"0,0\")");
                    Assert.True(model.IsCommandRunning);

                    Row(manager, "COLUMNS").IsOn = false;

                    Assert.True(IsOff(model, "COLUMNS"));
                    Assert.True(model.IsCommandRunning);

                    model.Execute("10,0");
                    model.Escape();

                    Assert.Single(model.Document.Database.ModelSpace.OfType<DxfLine>(), l =>
                        l.Layer == current && System.Math.Abs(l.EndPoint.X - 10.0) < 1E-6
                    );
                }
            }
        }
    }
}
