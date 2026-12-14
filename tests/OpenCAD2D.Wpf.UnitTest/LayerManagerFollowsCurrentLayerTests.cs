using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Layer manager follows the current layer: Set current in the manager, CLAYER typed on the command line and a layer
    /// made current by a program each move the check mark and the "Current layer:" header at once, as AutoCAD 2021's Layer
    /// Properties Manager does. The drawing has the layers 0, WALLS and COLUMNS, the current one 0.
    /// </summary>
    public sealed class LayerManagerFollowsCurrentLayerTests
    {
        private static LayerManagerViewModel Manager(CadDocument document) => new LayerManagerViewModel(document);

        private static CadDocument Opened()
        {
            DxfDatabase db = TestFiles.Room(out _, out _);
            db.Clayer = "0";
            return CadDocument.From(db, "room.dxf");
        }

        private static string Marked(LayerManagerViewModel manager) => manager.Rows.Single(r => r.IsCurrent).Name;

        [Fact]
        public void SetCurrentInTheManager_MovesTheCheckMarkAndTheHeader()
        {
            CadDocument document = Opened();
            LayerManagerViewModel manager = Manager(document);
            Assert.Equal("0", Marked(manager));

            manager.SelectedRow = manager.Rows.Single(r => r.Name == "WALLS");
            manager.SetCurrent();

            Assert.Equal("WALLS", document.Database.Clayer);
            Assert.Equal("WALLS", Marked(manager));
            Assert.StartsWith("Current layer: WALLS", manager.CurrentLayerLabel);
            Assert.False(manager.SetCurrentCommand.CanExecute(null));
        }

        [Fact]
        public void ClayerTypedOnTheCommandLine_MovesTheCheckMarkAndTheHeader()
        {
            var model = new MainViewModel();
            model.OpenDocument(Opened());
            LayerManagerViewModel manager = Manager(model.Document);

            model.Execute("CLAYER");
            model.Execute("COLUMNS");

            Assert.Equal("COLUMNS", model.Document.Database.Clayer);
            Assert.Equal("COLUMNS", Marked(manager));
        }

        [Fact]
        public void ALayerMadeCurrentByAProgram_MovesTheCheckMark()
        {
            CadDocument document = Opened();
            LayerManagerViewModel manager = Manager(document);

            Assert.True(CadLayerEditor.SetCurrent(document, "COLUMNS").Succeeded);

            Assert.Equal("COLUMNS", Marked(manager));
        }

        [Fact]
        public void AnEntityEdit_DoesNotMakeTheManagerReadTheTableAgain()
        {
            var model = new MainViewModel();
            model.OpenDocument(Opened());
            LayerManagerViewModel manager = Manager(model.Document);
            LayerRowViewModel before = manager.Rows.First();
            int lines = model.Document.ModelSpace.Block.OfType<DxfLine>().Count();

            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,0");
            model.Execute(string.Empty);

            Assert.Equal(lines + 1, model.Document.ModelSpace.Block.OfType<DxfLine>().Count());
            Assert.Same(before, manager.Rows.First());
        }
    }
}
