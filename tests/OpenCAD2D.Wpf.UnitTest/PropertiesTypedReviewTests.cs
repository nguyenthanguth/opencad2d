using System;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>What the window types: rows of Properties in the drawing's units, and the two fields of dynamic input.</summary>
    public sealed class PropertiesTypedReviewTests
    {
        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private static MainViewModel Window(DxfDatabase database)
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "typed.dxf"));
            return model;
        }

        [Fact]
        public void ABareNumberTypedIntoAnAngleRow_IsInTheDrawingsAngleUnits() =>
            OnSta(() =>
            {
                var database = new DxfDatabase("AC1027") { Aunits = 3 };
                var arc = new DxfArc
                {
                    Center = new GeoPoint3(0, 0, 0),
                    Radius = 10,
                    StartAngle = 0.5,
                    EndAngle = 2.0,
                };
                database.ModelSpace.AppendEntity(arc);
                MainViewModel model = Window(database);
                model.Document.Selection.Set(new[] { arc.Handle });

                model.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Label == "Start angle").Value = "1";

                Assert.Equal(1.0, arc.StartAngle, 9);
            });

        [Fact]
        public void ThePickOfACoordinate_InAnArchitecturalDrawing_RunsItsBandFromThePointShown() =>
            OnSta(() =>
            {
                var database = new DxfDatabase("AC1027") { Lunits = 4 };
                var circle = new DxfCircle(new GeoPoint3(30, 40, 0), GeoVector3.ZAxis, 5);
                database.ModelSpace.AppendEntity(circle);
                MainViewModel model = Window(database);
                model.Document.Selection.Set(new[] { circle.Handle });

                model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Center X")
                    .PickPointCommand.Execute(null);

                Assert.Equal(new GeoPoint2(30, 40), model.Session.Prompt.BasePoint);
            });

        [Fact]
        public void BothFieldsTyped_GiveAPlotWindowCornersOfThePaper() =>
            OnSta(() =>
            {
                MainViewModel model = Window(new DxfDatabase("AC1027"));
                CadDocument document = model.Document;
                document.CurrentSpace = document.Spaces[1];
                model.Execute("MV");
                model.Execute("10,10");
                model.Execute("210,110");
                DxfViewport frame = document.CurrentSpace.Block.OfType<DxfViewport>().Last();
                frame.ViewHeight = 100;
                frame.ViewCenter = new GeoPoint2(0, 0);
                Assert.True(document.EnterViewport(frame.Handle));
                document.Regen();
                CadPlotJob job = null;
                int shown = 0;
                model.Session.UiRequested += (sender, e) =>
                {
                    job = e.Plot;
                    e.Plot.PicksWindow = shown++ == 0;
                    e.Handled = true;
                };
                model.Execute("PLOT");

                model.SetCursor(1, 1);
                Assert.True(model.IsDynamicInputFields);
                model.CommandText = "15";
                Assert.True(model.TabDynamicInput());
                model.CommandText = "25";
                model.SubmitCommand();
                model.SetCursor(50, 50);
                Assert.True(model.IsDynamicInputFields);
                model.CommandText = "95";
                Assert.True(model.TabDynamicInput());
                model.CommandText = "0";
                model.SubmitCommand();

                Assert.Equal(2, shown);
                Assert.Equal(CadPlotArea.Window, job.Settings.Area);
                Assert.Equal(15.0, job.Settings.Window.MinX, 6);
                Assert.Equal(25.0, job.Settings.Window.MinY, 6);
                Assert.True(job.Settings.Window.MaxX > 100.0);
            });
    }
}
