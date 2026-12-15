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

        [Fact]
        public void TheGlyphsOfAChosenRow_ReachFortyChosenLayersInOneAnnouncement_AndOneUndoStep()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = TestFiles.Room(out _, out _);

                for (int i = 0; i < 40; i++)
                {
                    db.LayerTable.Add(new DxfLayerTableRecord { Name = "B" + i.ToString("D2"), ColorIndex = 7 });
                }

                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("forty.dxf", db)));
                int changes = 0;
                model.Document.Changed += (sender, e) => changes++;

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    string[] names = Enumerable.Range(0, 40).Select(i => "B" + i.ToString("D2")).ToArray();
                    Choose(manager, names);

                    Row(manager, "B07").IsOn = false;
                    Assert.Equal(1, changes);
                    Assert.Equal(40, names.Count(n => Layer(model, n).IsOff));

                    Row(manager, "B07").IsLocked = true;
                    Assert.Equal(2, changes);
                    Assert.Equal(40, names.Count(n => Layer(model, n).IsLocked));

                    Row(manager, "B07").IsFrozen = true;
                    Assert.Equal(3, changes);
                    Assert.Equal(40, names.Count(n => Layer(model, n).IsFrozen));

                    model.Undo();
                    Assert.Equal(0, names.Count(n => Layer(model, n).IsFrozen));
                    Assert.Equal(40, names.Count(n => Layer(model, n).IsLocked));
                }
            }
        }

        [Fact]
        public void FreezingChosenLayersWithTheCurrentOneAmongThem_FreezesTheOthers_AndSaysWhyNotTheCurrent()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.Document.Database.Clayer = "A2";

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2", "A3");
                    Row(manager, "A1").IsFrozen = true;

                    Assert.True(Layer(model, "A1").IsFrozen);
                    Assert.False(Layer(model, "A2").IsFrozen);
                    Assert.True(Layer(model, "A3").IsFrozen);
                    Assert.Contains(model.History, line =>
                        line.Contains("Cannot freeze layer \"A2\".  It is the CURRENT layer.")
                    );
                }
            }
        }
    }
}
