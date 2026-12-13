using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Layer manager with several rows chosen, where the row edited already holds the value chosen: the other chosen layers
    /// get it all the same, as AutoCAD 2021's Layer Properties Manager gives it to every layer chosen. A1 is red, 0.35 mm,
    /// off, frozen, locked and not plotted; A2 is blue, 0.18 mm and has none of those; A3 is not chosen.
    /// Driven through the view models; no window shown.
    /// </summary>
    public class LayerManagerSameValueClickedTests
    {
        private static MainViewModel Open(TestFolder folder)
        {
            DxfDatabase db = TestFiles.Room(out _, out _);
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "A1",
                    ColorIndex = 1,
                    LineWeight = DxfLineWeight.LineWeight035,
                    IsOff = true,
                    IsFrozen = true,
                    IsLocked = true,
                    IsPlottable = false,
                }
            );
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "A2",
                    ColorIndex = 5,
                    LineWeight = DxfLineWeight.LineWeight018,
                }
            );
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A3", ColorIndex = 5 });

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
        public void TheColourDialogOfAChosenRowAlreadyThatColour_GivesTheColourToTheOtherChosenLayers()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    manager.PickColor = dialog =>
                    {
                        dialog.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                        return true;
                    };
                    Choose(manager, "A1", "A2");

                    manager.ChooseColor(Row(manager, "A1"));

                    Assert.Equal(1, Layer(model, "A2").ColorIndex);
                    Assert.Equal(5, Layer(model, "A3").ColorIndex);
                }
            }
        }

        [Fact]
        public void TheColourNameOfAChosenRowAlreadyThatColour_GivesTheColourToTheOtherChosenLayers()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2");

                    Row(manager, "A1").ColorName = "Red";

                    Assert.Equal(1, Layer(model, "A2").ColorIndex);
                    Assert.Equal(5, Layer(model, "A3").ColorIndex);
                }
            }
        }

        [Fact]
        public void TheLineweightOfAChosenRowAlreadyThatWidth_GivesTheWidthToTheOtherChosenLayers()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2");

                    Row(manager, "A1").Weight = "0.35";

                    Assert.Equal(DxfLineWeight.LineWeight035, Layer(model, "A2").LineWeight);
                    Assert.Equal(DxfLineWeight.ByLineWeightDefault, Layer(model, "A3").LineWeight);
                }
            }
        }

        [Fact]
        public void TheStateGlyphsOfAChosenRowAlreadyThatState_GiveTheStateToTheOtherChosenLayers()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1", "A2");

                    Row(manager, "A1").IsOn = false;
                    Assert.True(Layer(model, "A2").IsOff);

                    Row(manager, "A1").IsFrozen = true;
                    Assert.True(Layer(model, "A2").IsFrozen);

                    Row(manager, "A1").IsLocked = true;
                    Assert.True(Layer(model, "A2").IsLocked);

                    Row(manager, "A1").IsPlotted = false;
                    Assert.False(Layer(model, "A2").IsPlottable);

                    Assert.False(Layer(model, "A3").IsOff);
                    Assert.False(Layer(model, "A3").IsFrozen);
                    Assert.False(Layer(model, "A3").IsLocked);
                    Assert.True(Layer(model, "A3").IsPlottable);
                }
            }
        }

        [Fact]
        public void ARowAlreadyThatValueAmongNoOtherChosenRow_ChangesNothing()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                using (LayerManagerViewModel manager = model.CreateLayerManager())
                {
                    Choose(manager, "A1");

                    Row(manager, "A1").ColorName = "Red";
                    Row(manager, "A1").Weight = "0.35";

                    Assert.Equal(5, Layer(model, "A2").ColorIndex);
                    Assert.Equal(DxfLineWeight.LineWeight018, Layer(model, "A2").LineWeight);
                }
            }
        }
    }
}
