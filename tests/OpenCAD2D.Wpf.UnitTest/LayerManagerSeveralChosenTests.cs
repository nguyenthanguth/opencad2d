using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Layer manager with several rows chosen, as AutoCAD 2021's Layer Properties Manager acts: a click on the state glyph or
    /// a change of the colour, linetype or lineweight of a chosen row reaches every chosen layer, and Delete Layer deletes every
    /// chosen layer it can, each as one undo step. A row not among the chosen is changed alone. Driven through the view models;
    /// no window shown.
    /// </summary>
    public class LayerManagerSeveralChosenTests
    {
        private static MainViewModel Open(TestFolder folder)
        {
            DxfDatabase db = TestFiles.Room(out _, out _);

            foreach (string name in new[] { "A1", "A2", "A3" })
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name, ColorIndex = 7 });
            }

            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("layers.dxf", db)));
            return model;
        }

        private static LayerRowViewModel Row(LayerManagerViewModel manager, string name) =>
            manager.Rows.Single(r => r.Name == name);

        private static void Choose(LayerManagerViewModel manager, params string[] names)
        {
            foreach (LayerRowViewModel row in manager.Rows)
            {
                row.IsChosen = names.Contains(row.Name);
            }
        }

        private static DxfLayerTableRecord Layer(MainViewModel model, string name) =>
            model.Document.Database.LayerTable[name];

        [Fact]
        public void TheBulbOfAChosenRow_SwitchesEveryChosenLayerOff_AsOneUndoStep()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2");
                    Row(manager, "A2").IsOn = false;

                    Assert.True(Layer(model, "A1").IsOff);
                    Assert.True(Layer(model, "A2").IsOff);
                    Assert.False(Layer(model, "A3").IsOff);

                    model.Undo();

                    Assert.False(Layer(model, "A1").IsOff);
                    Assert.False(Layer(model, "A2").IsOff);
                }
            }
        }

        [Fact]
        public void TheGlyphsAndCellsOfAChosenRow_ReachEveryChosenLayer_ARowNotChosenIsChangedAlone()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2");
                    Row(manager, "A1").IsFrozen = true;
                    Assert.True(Layer(model, "A1").IsFrozen);
                    Assert.True(Layer(model, "A2").IsFrozen);

                    Row(manager, "A2").IsLocked = true;
                    Assert.True(Layer(model, "A1").IsLocked);
                    Assert.True(Layer(model, "A2").IsLocked);

                    Row(manager, "A1").ColorName = "Red";
                    Assert.Equal(1, Layer(model, "A1").ColorIndex);
                    Assert.Equal(1, Layer(model, "A2").ColorIndex);

                    Row(manager, "A1").Weight = "0.35";
                    Assert.Equal(DxfLineWeight.LineWeight035, Layer(model, "A2").LineWeight);

                    // A row outside the chosen ones is changed alone.
                    Row(manager, "A3").IsOn = false;
                    Assert.True(Layer(model, "A3").IsOff);
                    Assert.False(Layer(model, "A1").IsOff);
                    Assert.False(Layer(model, "A2").IsOff);

                    // One chosen row alone acts as it always did.
                    Choose(manager, "A1");
                    Row(manager, "A1").IsOn = false;
                    Assert.True(Layer(model, "A1").IsOff);
                    Assert.False(Layer(model, "A2").IsOff);
                }
            }
        }

        [Fact]
        public void DeleteLayer_DeletesEveryChosenLayerItCan_AsOneUndoStep_AndSaysWhyItKeptTheOthers()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2", "COLUMNS");
                    manager.SelectedRow = Row(manager, "A2");

                    bool all = manager.Delete();

                    Assert.False(all);
                    Assert.False(model.Document.Database.LayerTable.Has("A1"));
                    Assert.False(model.Document.Database.LayerTable.Has("A2"));
                    Assert.True(model.Document.Database.LayerTable.Has("A3"));
                    Assert.True(model.Document.Database.LayerTable.Has("COLUMNS"));
                    Assert.Contains(model.History, line =>
                        line.Contains("COLUMNS") && line.Contains("cannot be deleted")
                    );

                    model.Undo();

                    Assert.True(model.Document.Database.LayerTable.Has("A1"));
                    Assert.True(model.Document.Database.LayerTable.Has("A2"));
                }
            }
        }
    }
}
