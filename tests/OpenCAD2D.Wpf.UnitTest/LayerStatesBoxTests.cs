using System;
using System.ComponentModel;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Layer State box reads the saved layer states against the layers again once the edits that follow one another have run,
    /// not after each: on a drawing of 355 layers with a saved state each read took 180 ms, so 100 single-layer edits made by a
    /// routine waited 18 s for it. What it shows is what the layers are then.
    /// </summary>
    public sealed class LayerStatesBoxTests
    {
        private const string Unsaved = "Unsaved Layer State";

        private static CadDocument Drawing()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument document = CadDocument.From(db, "states.dxf");

            for (int i = 0; i < 40; i++)
            {
                Assert.True(CadLayerEditor.Add(document, "L" + i.ToString("D2")).Succeeded);
            }

            return document;
        }

        [Fact]
        public void FortySingleLayerEdits_RaiseTheLayerStateBoxOnce_AndItShowsTheLayersAsTheyAre()
        {
            var model = new MainViewModel();
            CadDocument document = Drawing();
            model.OpenDocument(document);
            model.Execute("-LAYER");
            model.Execute("stAte");
            model.Execute("Save");
            model.Execute("Plan");
            model.Execute("");
            model.Execute("");
            model.Execute("");
            Assert.False(model.Session.IsRunning);
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            Assert.Equal("Plan", model.SelectedLayerState);

            int items = 0;
            int selected = 0;
            model.PropertyChanged += (sender, e) =>
            {
                items += e.PropertyName == nameof(MainViewModel.LayerStateItems) ? 1 : 0;
                selected += e.PropertyName == nameof(MainViewModel.SelectedLayerState) ? 1 : 0;
            };

            for (int i = 0; i < 40; i++)
            {
                Assert.True(CadLayerEditor.SetOn(document, "L" + i.ToString("D2"), false).Succeeded);
            }

            // Read in between, the box is what the layers are: no saved state matches them now.
            Assert.Equal(Unsaved, model.SelectedLayerState);
            Assert.Equal(Unsaved, model.LayerStateItems[0]);
            Assert.Equal(0, items);

            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));

            Assert.Equal(1, items);
            Assert.Equal(1, selected);

            Assert.True(model.Undo());
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            Assert.Equal(2, items);
        }
    }
}
